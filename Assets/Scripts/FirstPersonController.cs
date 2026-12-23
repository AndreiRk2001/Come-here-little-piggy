using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Base first-person controller: walk (WASD), sprint (Shift), crouch (Left Ctrl / C),
/// jump (Space) and mouse look. One instance lives on every player prefab. Only the
/// owning client reads input and uses a camera; every other copy mirrors the owner
/// through the ClientNetworkTransform (position/rotation) and a NetworkVariable (crouch).
/// If a PlayerCharacter is present, the player cannot move until a character is chosen.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : NetworkBehaviour
{
    [Header("References")]
    [Tooltip("Pivot at eye height that pitches up/down. The camera is its child.")]
    [SerializeField] private Transform cameraRoot;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private AudioListener audioListener;
    [Tooltip("Visual body (child). Scaled down while crouching so everyone sees it.")]
    [SerializeField] private Transform bodyVisual;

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
    [Tooltip("Speed multiplier while crouching (0.8 = -20%).")]
    [SerializeField] private float crouchSpeedMultiplier = 0.8f;
    [Tooltip("Fraction of the standing height while crouched (0.5 = half size).")]
    [SerializeField] private float crouchHeightFactor = 0.5f;
    [SerializeField] private float crouchTransitionSpeed = 10f;

    [Header("Look")]
    [Tooltip("Degrees of rotation per pixel of mouse movement.")]
    [SerializeField] private float mouseSensitivity = 0.1f;
    [SerializeField] private float maxLookAngle = 85f;

    [Header("Spawn")]
    [Tooltip("Players spawn on a circle of this radius around the world origin, one slot per client.")]
    [SerializeField] private float spawnRadius = 3f;
    [SerializeField] private float spawnHeight = 1.05f;

    [Header("Control")]
    [SerializeField] private bool lockCursor = true;

    // Owner writes, everyone reads, so remote players visibly crouch too.
    private readonly NetworkVariable<bool> netCrouching = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Look pitch in whole degrees (owner writes), so the head of remote players looks up and down with their camera.
    private readonly NetworkVariable<sbyte> netPitch = new NetworkVariable<sbyte>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    /// <summary>Look pitch in degrees on every peer: positive = looking down.</summary>
    public float SyncedPitch => IsOwner ? pitch : netPitch.Value;

    private CharacterController controller;
    private PlayerCharacter character;
    [Header("Stones (slot 3)")]
    [SerializeField] private int stoneCost = 3;
    [Tooltip("Seconds between two throws of the same Pig.")]
    [SerializeField] private float throwCooldown = 5f;
    [Tooltip("Start speed of a thrown stone, m/s. With the gravity below a far target needs an aim above it.")]
    [SerializeField] private float throwSpeed = 22f;
    [SerializeField] private float stoneGravity = 14f;
    [SerializeField] private int stoneDamage = 5;
    [Tooltip("The Wolf is slowed to this share of its speed (0.6 = -40%) for slowSeconds.")]
    [SerializeField] private float stoneSlowFactor = 0.6f;
    [SerializeField] private float stoneSlowSeconds = 1f;
    [Header("Zoom (hold the right mouse button with the stones)")]
    [SerializeField, Range(0.3f, 1f)] private float zoomFovFactor = 0.6f;
    [SerializeField, Range(0.2f, 1f)] private float zoomLookFactor = 0.6f;
    [Header("Being pushed (the Wolf's blow)")]
    [SerializeField] private float pushDeceleration = 14f;

    /// <summary>Owner: the right mouse button zoom is held (set by the Hotbar).</summary>
    public bool ZoomHeld { get; set; }
    public int StoneCost => stoneCost;
    public float ThrowCooldown => throwCooldown;
    private Vector3 pushVelocity;
    private float lastThrowServer = -99f;
    private GameObject lobbyCamera;
    private bool isLocalPlayer;
    private bool cursorLockedOnce;
    private float pitch;
    private float verticalVelocity;

    // Standing values captured at startup.
    private float standHeight;
    private float standCenterY;
    private float standEyeY;
    private float baseFov;
    private float crouchAmount; // 0 = standing, 1 = fully crouched (smoothed)
    public float CrouchAmount => crouchAmount;

    // A dead player cannot move, jump, sprint or crouch (the death screen takes over).
    private MatchState match;
    private bool MatchOver { get { if (match == null) match = FindAnyObjectByType<MatchState>(); return match != null && match.IsOver; } }
    private bool CanControl => (character == null || character.HasChosen) && (health == null || health.IsAlive) && !MatchOver;   // frozen once the match is decided
    private Health health;

    public Transform BodyVisual => bodyVisual;

    /// <summary>Owner only: puts the player back on their designated spawn point (used by revive).</summary>
    public void RespawnAtSpawnPoint()
    {
        if (!IsOwner) return;
        MoveToSpawnPoint();
        verticalVelocity = 0f;
    }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        character = GetComponent<PlayerCharacter>();
        health = GetComponent<Health>();

        standHeight = controller.height;
        standCenterY = controller.center.y;
        if (cameraRoot != null) standEyeY = cameraRoot.localPosition.y;
        if (playerCamera != null) baseFov = playerCamera.fieldOfView;

        ApplyControlState(false);
    }

    public override void OnNetworkSpawn()
    {
        hiddenBush.OnValueChanged += OnHiddenChanged;
        if (IsOwner)
            MoveToSpawnPoint();

        ApplyControlState(IsOwner);
    }

    public override void OnNetworkDespawn()
    {
        hiddenBush.OnValueChanged -= OnHiddenChanged;
        if (isLocalPlayer && lobbyCamera != null)
            lobbyCamera.SetActive(true);
    }

    private void MoveToSpawnPoint()
    {
        // 4 slots at 90 degrees apart, picked by client id.
        float angle = (OwnerClientId % 4) * 90f * Mathf.Deg2Rad;
        var pos = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * spawnRadius;
        pos.y = spawnHeight;

        controller.enabled = false; // a CharacterController ignores direct position changes while enabled
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-new Vector3(pos.x, 0f, pos.z)));
        controller.enabled = true;
    }

    private void ApplyControlState(bool local)
    {
        isLocalPlayer = local;

        if (playerCamera != null) playerCamera.enabled = local;
        if (audioListener != null) audioListener.enabled = local;

        // The CharacterController stays enabled on every copy: it is the player's physical collider,
        // so remote players block movement and can be hit by raycasts. Only the owner calls Move();
        // remote copies are positioned by the network transform and the collider simply follows.

        if (local)
        {
            // Hide the pre-game "lobby" camera so it doesn't render alongside ours.
            var main = Camera.main;
            if (main != null && main != playerCamera)
            {
                lobbyCamera = main.gameObject;
                lobbyCamera.SetActive(false);
            }
        }
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void Update()
    {
        // a Pig that dies (or loses its character) stops hiding
        if (IsServer && IsSpawned && hiddenBush.Value >= 0 && (health == null || !health.IsAlive || character == null || !character.HasChosen)) hiddenBush.Value = -1;
        UpdateCrouchVisuals(); // runs for every player so remote crouching is visible

        if (!isLocalPlayer || !CanControl) return;

        // Lock the cursor the first time the player is allowed to move (after picking a character).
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

        // Esc toggles the pause menu (drawn by NetworkMenu). A click no longer re-locks the cursor,
        // otherwise clicking the menu's buttons would lock the cursor before the click registered;
        // the menu's Resume button (or Esc again) locks it.
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            SetCursorLocked(Cursor.lockState != CursorLockMode.Locked);
    }

    private void HandleLook()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity * (ZoomHeld ? zoomLookFactor : 1f);

        transform.Rotate(Vector3.up, delta.x);

        pitch = Mathf.Clamp(pitch - delta.y, -maxLookAngle, maxLookAngle);
        sbyte quantised = (sbyte)Mathf.RoundToInt(pitch);
        if (IsSpawned && netPitch.Value != quantised) netPitch.Value = quantised;
        if (cameraRoot != null)
            cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    // ------------------------------------------------------------------ hiding in a bush (press E at a bush)

    // The bush this Pig hides in (-1 = not hiding). Only the server writes it; every peer reads it (the ears, the veil, the crouch).
    // The slot the Pig has selected (0 build hammer, 1 demolition sledgehammer, 2 stones): the owner writes it, everybody sees the tool in its hands.
    private readonly NetworkVariable<byte> netHeldSlot = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public int HeldSlot => netHeldSlot.Value;
    public void SetHeldSlot(int slot) { if (IsSpawned && IsOwner && netHeldSlot.Value != (byte)slot) netHeldSlot.Value = (byte)slot; }

    private readonly NetworkVariable<int> hiddenBush = new NetworkVariable<int>(-1);
    private BushField bushes;
    private bool moveReleased; private float leaveSentAt = -10f;

    public bool IsHiding => IsSpawned && hiddenBush.Value >= 0;

    // ---- throwing stones (slot 3): the owner asks, the server checks the cost, the cooldown and the aim, then every peer shows the same flight
    public void RequestThrow(Vector3 origin, Vector3 direction) { if (IsOwner) ThrowRpc(origin, direction); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ThrowRpc(Vector3 origin, Vector3 direction)
    {
        if (!enabled || (character != null && !character.HasChosen) || (health != null && !health.IsAlive) || IsHiding) return;
        if (netHeldSlot.Value != 2) return;                                  // the stones must be in the hand
        if (Time.time - lastThrowServer < throwCooldown - 0.25f) return;     // a little tolerance for network jitter
        if (float.IsNaN(direction.x) || float.IsNaN(origin.x) || direction.sqrMagnitude < 0.25f) return;
        direction.Normalize();
        Vector3 chest = transform.position + Vector3.up * 1.4f;
        if ((origin - chest).magnitude > 3f) origin = chest + direction * 0.6f;   // implausible: start from where the server sees the Pig
        if (!TryGetComponent(out Inventory inventory) || !inventory.ServerTrySpend(0, stoneCost, 0)) return;   // 3 stones, all gone even if it misses
        lastThrowServer = Time.time;
        StoneThrownRpc(origin, direction * throwSpeed);
    }

    [Rpc(SendTo.Everyone)]
    private void StoneThrownRpc(Vector3 origin, Vector3 velocity)
    {
        StoneProjectile.Launch(origin, velocity, stoneGravity, IsServer, OwnerClientId, stoneDamage, stoneSlowSeconds, stoneSlowFactor);
    }

    /// <summary>Server: pushes this Pig sideways/away (a horizontal velocity that fades out). No damage, no ragdoll.</summary>
    public void ServerPush(Vector3 velocity) { if (IsServer) PushRpc(velocity); }

    [Rpc(SendTo.Owner)]
    private void PushRpc(Vector3 velocity)
    {
        velocity.y = 0f;
        pushVelocity = Vector3.ClampMagnitude(pushVelocity + velocity, 18f);
    }
    public int HiddenBush => hiddenBush.Value;
    public BushField Bushes { get { if (bushes == null) bushes = FindAnyObjectByType<BushField>(); return bushes; } }

    /// <summary>Owner: ask to hide in this bush.</summary>
    public void RequestHide(int bushIndex) { if (IsOwner && IsSpawned && !IsHiding) HideRpc(bushIndex); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void HideRpc(int bushIndex)
    {
        var field = Bushes;
        if (field == null || bushIndex < 0 || bushIndex >= field.BushCount) return;
        if (!enabled || health == null || !health.IsAlive || character == null || !character.HasChosen || hiddenBush.Value >= 0) return;
        var centre = field.Centres[bushIndex];
        if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), centre) > field.InteractDistance + 5f) return;   // too far (the preview used the camera ray; this is a loose server check)
        foreach (var other in FindObjectsByType<FirstPersonController>())
            if (other != this && other.hiddenBush.Value == bushIndex) return;                                                          // one Pig per bush
        hiddenBush.Value = bushIndex;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void LeaveBushRpc() { hiddenBush.Value = -1; }

    private void OnHiddenChanged(int previous, int current)
    {
        if (!IsOwner || current < 0 || Bushes == null || current >= Bushes.BushCount) return;
        // the hiding Pig steps to the middle of the bush and stays there
        var c = Bushes.Centres[current];
        controller.enabled = false;
        transform.position = new Vector3(c.x, transform.position.y, c.y);
        controller.enabled = true;
        verticalVelocity = 0f; moveReleased = false;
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

        // Hiding: crouched, nothing moves; any movement key (pressed after the earlier ones were released) leaves the bush.
        if (IsHiding)
        {
            if (!netCrouching.Value) netCrouching.Value = true;
            bool anyMove = keyboard != null && (keyboard.wKey.isPressed || keyboard.aKey.isPressed || keyboard.sKey.isPressed || keyboard.dKey.isPressed || keyboard.spaceKey.isPressed || keyboard.leftShiftKey.isPressed);
            if (!anyMove) moveReleased = true;
            else if (moveReleased && Time.time - leaveSentAt > 0.4f) { leaveSentAt = Time.time; LeaveBushRpc(); }
            return;
        }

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
            float targetFov = (baseFov + (sprinting ? sprintFovBoost : 0f)) * (ZoomHeld ? zoomFovFactor : 1f);
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, fovChangeSpeed * Time.deltaTime);
        }

        bool grounded = controller.isGrounded;
        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -2f; // keep the controller pressed to the ground

        if (grounded && jumpPressed)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        verticalVelocity += gravity * (verticalVelocity < 0f ? fallGravityMultiplier : 1f) * Time.deltaTime;

        Vector3 horizontal = (transform.right * input.x + transform.forward * input.y) * speed;
        horizontal += pushVelocity;   // the Wolf's blow carries a Pig for a moment (no ragdoll, no damage)
        pushVelocity = Vector3.MoveTowards(pushVelocity, Vector3.zero, pushDeceleration * Time.deltaTime);
        Vector3 velocity = horizontal + Vector3.up * verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    /// <summary>Smoothly applies the crouch pose to the collider, eye height and body mesh.</summary>
    private void UpdateCrouchVisuals()
    {
        float target = netCrouching.Value ? 1f : 0f;
        crouchAmount = Mathf.MoveTowards(crouchAmount, target, crouchTransitionSpeed * Time.deltaTime);

        float factor = Mathf.Lerp(1f, crouchHeightFactor, crouchAmount);
        float height = standHeight * factor;
        float drop = (standHeight - height) * 0.5f; // keeps the feet where they are

        // Resize the collider on every copy (not just the owner's) so remote hitboxes crouch too.
        // Skip the write when nothing changed to avoid touching physics every frame.
        if (controller != null && !Mathf.Approximately(controller.height, height))
        {
            controller.height = height;
            controller.center = new Vector3(controller.center.x, standCenterY - drop, controller.center.z);
        }

        if (cameraRoot != null)
        {
            var p = cameraRoot.localPosition;
            // Eye height shrinks with the body.
            float eyeAboveFeet = (standEyeY - standCenterY + standHeight * 0.5f) * factor;
            p.y = standCenterY - standHeight * 0.5f + eyeAboveFeet;
            cameraRoot.localPosition = p;
        }

        if (bodyVisual != null)
        {
            // With the two-legged model the body is never squashed: it stays full size and bends its knees (CharacterAnimator).
            bool modelBuilt = TryGetComponent(out CharacterModel model) && model.Active;
            bodyVisual.localScale = modelBuilt ? Vector3.one : new Vector3(1f, factor, 1f);
            bodyVisual.localPosition = new Vector3(0f, modelBuilt ? standCenterY : standCenterY - drop, 0f);
        }
    }
}
