using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controller for the Wolf. It is a separate component from FirstPersonController (the pigs'
/// controller, which has no Wolf-specific code). PlayerCharacter enables this one and disables the
/// pig controller on every copy of a player that chose the Wolf, so exactly one controller is ever
/// running per player.
///
/// What it owns: the Wolf's body size (2x taller, ~15% bulkier: collider, body mesh and eye height),
/// walking, sprinting, jumping, crouching and mouse look, and its own replicated crouch flag.
///
/// What it deliberately does NOT do (FirstPersonController keeps doing these for every player, whichever
/// controller is enabled, because NGO calls OnNetworkSpawn/OnNetworkDespawn on disabled components too):
/// spawn-point placement, enabling the owner's camera/audio listener and hiding/restoring the lobby camera.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class WolfController : NetworkBehaviour
{
    [Header("References")]
    [Tooltip("Pivot at eye height that pitches up/down. The camera is its child.")]
    [SerializeField] private Transform cameraRoot;
    [SerializeField] private Camera playerCamera;
    [Tooltip("Visual body (child). Scaled to the Wolf's size and squashed while crouching.")]
    [SerializeField] private Transform bodyVisual;

    [Header("Body")]
    [Tooltip("Height multiplier relative to the pig body (collider height, mesh and eye height).")]
    [SerializeField] private float heightScale = 1.7f;   // was 2.0; reduced by 15% (2.0 x 0.85)
    [Tooltip("Thickness multiplier relative to the pig body (collider radius and mesh).")]
    [SerializeField] private float widthScale = 0.9775f;   // was 1.15; reduced by 15% (1.15 x 0.85)

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float jumpHeight = 1.2f;
    [SerializeField] private float gravity = -20f;
    [Tooltip("Gravity is this many times stronger while falling than while rising. Makes the jump snappy instead of floaty (1 = off).")]
    [SerializeField] private float fallGravityMultiplier = 2.2f;

    [Header("Sprint")]
    [Tooltip("Speed multiplier while Shift is held (1.25 = +25%).")]
    [SerializeField] private float sprintMultiplier = 1.25f;
    [Tooltip("Degrees added to the camera FOV while sprinting.")]
    [SerializeField] private float sprintFovBoost = 12f;
    [SerializeField] private float fovChangeSpeed = 8f;

    [Header("Crouch")]
    [Tooltip("Speed multiplier while crouching (0.85 = -15%).")]
    [SerializeField] private float crouchSpeedMultiplier = 0.85f;
    [Tooltip("Fraction of the standing height while crouched (0.5 = half size).")]
    [SerializeField] private float crouchHeightFactor = 0.5f;
    [SerializeField] private float crouchTransitionSpeed = 10f;

    [Header("Look")]
    [Tooltip("Degrees of rotation per pixel of mouse movement.")]
    [SerializeField] private float mouseSensitivity = 0.1f;
    [SerializeField] private float maxLookAngle = 85f;

    [Header("Control")]
    [SerializeField] private bool lockCursor = true;

    // Owner writes, everyone reads, so remote copies of the Wolf visibly crouch too.
    private readonly NetworkVariable<bool> netCrouching = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Look pitch in whole degrees (owner writes), so the head of remote players looks up and down with their camera.
    private readonly NetworkVariable<sbyte> netPitch = new NetworkVariable<sbyte>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    /// <summary>Look pitch in degrees on every peer: positive = looking down.</summary>
    public float SyncedPitch => IsOwner ? pitch : netPitch.Value;

    private CharacterController controller;
    private PlayerCharacter character;
    private bool cursorLockedOnce;
    private float pitch;
    private float verticalVelocity;
    private float crouchAmount; // 0 = standing, 1 = fully crouched (smoothed)
    public float CrouchAmount => crouchAmount;

    // The prefab's pig-sized body, captured once so the Wolf's size is always derived from it.
    private float baseHeight, baseCenterY, baseEyeY, baseRadius, baseFov;
    // The Wolf's standing body.
    private float standHeight, standCenterY, standEyeY;

    private MatchState match;
    private bool MatchOver { get { if (match == null) match = FindAnyObjectByType<MatchState>(); return match != null && match.IsOver; } }
    private bool CanControl => (character == null || character.HasChosen) && (health == null || health.IsAlive) && !MatchOver;   // frozen once the match is decided
    private Health health;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        character = GetComponent<PlayerCharacter>();
        health = GetComponent<Health>();

        baseHeight = controller.height;
        baseCenterY = controller.center.y;
        baseRadius = controller.radius;
        if (cameraRoot != null) baseEyeY = cameraRoot.localPosition.y;
        if (playerCamera != null) baseFov = playerCamera.fieldOfView;
    }

    private void OnEnable()
    {
        // Becoming active (the player chose the Wolf): switch to the Wolf's body.
        crouchAmount = 0f;
        verticalVelocity = 0f;
        ApplyStandingBody();
    }

    private void OnDisable()
    {
        // Stopped being the active controller: hand a pig-sized body back.
        if (controller == null) return;

        controller.radius = baseRadius;
        controller.height = baseHeight;
        controller.center = new Vector3(controller.center.x, baseCenterY, controller.center.z);

        if (bodyVisual != null)
        {
            bodyVisual.localScale = Vector3.one;
            bodyVisual.localPosition = new Vector3(0f, baseCenterY, 0f);
        }
        if (cameraRoot != null)
        {
            var p = cameraRoot.localPosition;
            p.y = baseEyeY;
            cameraRoot.localPosition = p;
        }
    }

    /// <summary>Computes the Wolf's standing dimensions from the pig body and applies them to the collider.</summary>
    private void ApplyStandingBody()
    {
        float feetY = baseCenterY - baseHeight * 0.5f; // local feet position never changes
        standHeight = baseHeight * heightScale;
        standCenterY = feetY + standHeight * 0.5f;
        standEyeY = feetY + (baseEyeY - feetY) * heightScale;

        controller.radius = baseRadius * widthScale;
        controller.height = standHeight;
        controller.center = new Vector3(controller.center.x, standCenterY, controller.center.z);
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void Update()
    {
        if (!IsSpawned) return;

        UpdateCrouchVisuals(); // every copy, so remote Wolves are sized and crouch correctly

        if (!IsOwner || !CanControl) return;

        // Lock the cursor the first time the player is allowed to move (after picking the Wolf).
        if (lockCursor && !cursorLockedOnce)
        {
            SetCursorLocked(true);
            cursorLockedOnce = true;
        }

        HandleCursorToggle();
        if (Cursor.lockState == CursorLockMode.Locked) HandleLook();
        HandleMovement();
    }

    private void HandleCursorToggle()
    {
        if (!lockCursor) return;
        var keyboard = Keyboard.current;

        // Esc toggles the pause menu (drawn by NetworkMenu).
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            SetCursorLocked(Cursor.lockState != CursorLockMode.Locked);
    }

    private void HandleLook()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        if (Time.time < lookFrozenUntil) return;   // hit-stop: the view holds still for a few hundredths of a second

        Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;

        transform.Rotate(Vector3.up, delta.x);

        pitch = Mathf.Clamp(pitch - delta.y, -maxLookAngle, maxLookAngle);
        sbyte quantised = (sbyte)Mathf.RoundToInt(pitch);
        if (IsSpawned && netPitch.Value != quantised) netPitch.Value = quantised;
        if (cameraRoot != null)
            cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private void HandleMovement()
    {
        var keyboard = Keyboard.current;

        Vector2 input = Vector2.zero;
        bool jumpPressed = false;
        bool sprintHeld = false;
        bool crouchHeld = false;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            jumpPressed = keyboard.spaceKey.wasPressedThisFrame;
            sprintHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            crouchHeld = keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed;
        }
        input = Vector2.ClampMagnitude(input, 1f);

        // Crouch (hold). Sync to other players only when it changes.
        if (netCrouching.Value != crouchHeld)
            netCrouching.Value = crouchHeld;

        bool crouching = crouchHeld;
        bool sprinting = sprintHeld && !crouching && input.sqrMagnitude > 0.01f;

        float speed = walkSpeed;
        if (crouching) speed *= crouchSpeedMultiplier;
        else if (sprinting) speed *= sprintMultiplier;

        // FOV widens while sprinting.
        if (playerCamera != null)
        {
            float punch = Time.time < fovPunchUntil ? fovPunch * ((fovPunchUntil - Time.time) / fovPunchTotal) : 0f;   // the swing kick fades out
            float targetFov = baseFov + (sprinting ? sprintFovBoost : 0f) + punch;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, fovChangeSpeed * Time.deltaTime);
        }

        bool grounded = controller.isGrounded;
        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -2f; // keep the controller pressed to the ground

        if (grounded && jumpPressed)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        verticalVelocity += gravity * (verticalVelocity < 0f ? fallGravityMultiplier : 1f) * Time.deltaTime;

        Vector3 horizontal = (transform.right * input.x + transform.forward * input.y) * speed;
        Vector3 velocity = horizontal + Vector3.up * verticalVelocity;
        Vector3 delta = velocity * Time.deltaTime;

        // DAY: the Wolf slides along the edge of the Forest Zone instead of crossing it (no snapping back, so no
        // rubber-banding). If it is already outside (e.g. day just began) it is left alone: the server relocates it.
        if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();
        if (cycle != null && cycle.WolfRestricted && cycle.Zone != null && cycle.Zone.Contains(transform.position, 0.01f))
        {
            var clamped = cycle.Zone.Clamp(transform.position + delta);
            delta.x = clamped.x - transform.position.x;
            delta.z = clamped.z - transform.position.z;
        }
        controller.Move(delta);
    }

    private DayNightCycle cycle;

    /// <summary>Look pitch in degrees: positive = looking down, negative = up (the same value the camera uses). Owner only.</summary>
    public float Pitch => pitch;

    // ---- attack feel (owner only, camera only: nothing here ever moves or slows the Wolf)
    private float shakeUntil, shakeTotal, shakeMagnitude;
    private float fovPunch, fovPunchUntil, fovPunchTotal;
    private Vector3 cameraBaseLocal;
    private bool cameraBaseKnown, shaking;

    private float lookFrozenUntil;

    public Transform BodyVisual => bodyVisual;

    /// <summary>Owner only: where the camera is looking right now (world space). The attack is aimed with this.</summary>
    public Vector3 LookDirection => cameraRoot != null ? cameraRoot.forward : transform.forward;

    /// <summary>Owner only: ignores mouse look for "seconds" (a tiny hit-stop). Movement is not touched.</summary>
    public void FreezeLook(float seconds) { if (IsOwner && seconds > 0f) lookFrozenUntil = Time.time + seconds; }

    /// <summary>Owner only: the field of view opens by "degrees" and settles back over "seconds" (a swing "kick").</summary>
    public void PunchFov(float degrees, float seconds)
    {
        if (!IsOwner || degrees <= 0f || seconds <= 0f) return;
        fovPunch = degrees; fovPunchTotal = seconds; fovPunchUntil = Time.time + seconds;
    }

    /// <summary>Owner only: a small camera shake (a hit).</summary>
    public void Shake(float magnitude, float seconds) { if (!IsOwner) return; shakeMagnitude = magnitude; shakeTotal = Mathf.Max(0.01f, seconds); shakeUntil = Time.time + seconds; }

    private void LateUpdate()
    {
        if (!IsSpawned || !IsOwner || playerCamera == null) return;
        if (!cameraBaseKnown) { cameraBaseLocal = playerCamera.transform.localPosition; cameraBaseKnown = true; }
        if (Time.time < shakeUntil)
        {
            float k = (shakeUntil - Time.time) / shakeTotal;
            playerCamera.transform.localPosition = cameraBaseLocal + Random.insideUnitSphere * (shakeMagnitude * k);
            shaking = true;
        }
        else if (shaking) { playerCamera.transform.localPosition = cameraBaseLocal; shaking = false; }
    }

    /// <summary>The Wolf's eye (camera pivot) in world space. Kept up to date on every peer (also on the server).</summary>
    public Vector3 EyePosition => cameraRoot != null ? cameraRoot.position : transform.position + Vector3.up * 2.5f;

    /// <summary>True while this player is the Wolf (the player has chosen it and this controller is the active one).</summary>
    public bool IsActiveWolf => enabled && character != null && character.HasChosen;

    /// <summary>Server only: moves the Wolf to a safe spot (the owner moves itself; its transform then syncs to everyone).</summary>
    public void ServerTeleport(Vector3 position) { if (IsServer) TeleportRpc(position); }

    [Rpc(SendTo.Owner)]
    private void TeleportRpc(Vector3 position)
    {
        controller.enabled = false;   // a CharacterController ignores direct position changes while enabled
        transform.position = position;
        controller.enabled = true;
        verticalVelocity = 0f;
        if (TryGetComponent(out Unity.Netcode.Components.NetworkTransform nt)) nt.Teleport(position, transform.rotation, transform.localScale);
    }

    /// <summary>Applies the crouch pose on top of the Wolf's standing body: collider, eye height and mesh.</summary>
    private void UpdateCrouchVisuals()
    {
        float target = netCrouching.Value ? 1f : 0f;
        crouchAmount = Mathf.MoveTowards(crouchAmount, target, crouchTransitionSpeed * Time.deltaTime);

        float factor = Mathf.Lerp(1f, crouchHeightFactor, crouchAmount);
        float height = standHeight * factor;
        float drop = (standHeight - height) * 0.5f; // keeps the feet where they are

        // Every copy resizes its collider so remote Wolves can be hit/blocked at the right height.
        if (!Mathf.Approximately(controller.height, height))
        {
            controller.height = height;
            controller.center = new Vector3(controller.center.x, standCenterY - drop, controller.center.z);
        }

        if (cameraRoot != null)
        {
            var p = cameraRoot.localPosition;
            float eyeAboveFeet = (standEyeY - standCenterY + standHeight * 0.5f) * factor;
            p.y = standCenterY - standHeight * 0.5f + eyeAboveFeet;
            cameraRoot.localPosition = p;
        }

        if (bodyVisual != null)
        {
            // The Wolf model is built at its real size; only the old capsule needs stretching.
            bool modelBuilt = TryGetComponent(out CharacterModel model) && model.Active;
            bodyVisual.localScale = modelBuilt ? Vector3.one : new Vector3(widthScale, heightScale * factor, widthScale);   // the model keeps its size and bends its knees
            bodyVisual.localPosition = new Vector3(0f, modelBuilt ? standCenterY : standCenterY - drop, 0f);
        }
    }
}
