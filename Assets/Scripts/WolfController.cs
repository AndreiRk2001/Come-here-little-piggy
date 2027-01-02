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
public partial class WolfController : NetworkBehaviour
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

    [Header("Super sprint (day, in the forest)")]
    [Tooltip("Speed of the super sprint in metres per second (before the speed perks).")]
    [SerializeField] private float superRunSpeed = 12f;
    [Tooltip("Seconds the bar lasts while running.")]
    [SerializeField] private float superSeconds = 7f;
    [Tooltip("Seconds to fill the empty bar again. It must be full before the next use.")]
    [SerializeField] private float superRefillSeconds = 20f;
    [Tooltip("When the day ends in the middle of a super sprint the bar empties in this many seconds.")]
    [SerializeField] private float superNightDrainSeconds = 1f;
    [Tooltip("Two presses of Shift within this time start it.")]
    [SerializeField] private float superDoubleTapSeconds = 0.3f;
    [SerializeField] private float superFovBoost = 14f;
    [Tooltip("After the super sprint ends the speed falls to the normal one over about this many seconds, and the body rises slowly.")]
    [SerializeField] private float superEaseTime = 0.47f;
    [Tooltip("While the breath bar fills (blow) the Wolf walks at this share of its speed (0.1 = -90%).")]
    [SerializeField] private float blowWalkFactor = 0.1f;
    [Header("After a landed hit")]
    [Tooltip("The Wolf is slowed for this many seconds after hitting a Pig (it cannot sprint meanwhile).")]
    [SerializeField] private float hitSlowSeconds = 1.5f;
    [Tooltip("Speed multiplier while slowed (0.5 = half).")]
    [SerializeField] private float hitSlowFactor = 0.5f;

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
    // The super sprint (owner writes) so everyone sees the Wolf run on four legs.
    private readonly NetworkVariable<bool> netSuper = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public bool IsSuper => netSuper.Value;
    private float superBar = 1f, lastShiftTap = -9f, slowUntil;
    private bool superActive, superRecharging;
    private float superStartedAt;
    [Tooltip("The super sprint cannot be cancelled in its first moments (seconds).")]
    [SerializeField] private float superMinSeconds = 0.1f;
    private float smoothSpeed;
    /// <summary>Server: how the Wolf moved recently (a client-owned Wolf is only seen through its network updates).</summary>
    public Vector3 ServerVelocity { get; private set; }
    private Vector3 lastServerPosition; private bool haveServerPosition;
    private bool lastWasSuper;
    private WolfAttack attack;
    private bool wasSuperNet; private float riseSlowUntil;
    /// <summary>0..1: how full the super-sprint bar is (owner).</summary>
    public float SuperBar => superBar;
    /// <summary>Owner: slows the Wolf for a moment (after it hit a Pig).</summary>
    private float slowFactorNow = 0.5f;
    private float stunUntil;
    /// <summary>True while the Wolf is stunned (a stone hit it): it cannot move, look or attack.</summary>
    public bool IsStunned => IsOwner && Time.time < stunUntil;
    /// <summary>Server: stuns the Wolf for "seconds" and shows the dizzy birds to everybody.</summary>
    public void ServerStun(float seconds) { if (IsServer && seconds > 0f) { StunRpc(seconds); StunVisualRpc(seconds); } }
    [Rpc(SendTo.Owner)]
    private void StunRpc(float seconds) { stunUntil = Time.time + seconds; }
    [Rpc(SendTo.Everyone)]
    private void StunVisualRpc(float seconds)
    {
        if (TryGetComponent(out CharacterAnimator anim)) StunBirds.Spawn(anim.HeadTransform, seconds);
    }
    private float rootUntil;
    /// <summary>Owner: a trap holds the feet: no walking or jumping, but it can still look and slash.</summary>
    public bool IsRooted => IsOwner && Time.time < rootUntil;
    /// <summary>Server: a trap holds the Wolf for "seconds".</summary>
    public void ServerRoot(float seconds) { if (IsServer && seconds > 0f) RootRpc(seconds); }
    [Rpc(SendTo.Owner)]
    private void RootRpc(float seconds) { rootUntil = Time.time + seconds; superActive = false; }
    public void SlowDown() { if (IsOwner) { slowUntil = Time.time + hitSlowSeconds; slowFactorNow = hitSlowFactor; } }
    /// <summary>Server: slows the Wolf (a stone hit it): speed multiplier "factor" for "seconds".</summary>
    public void ServerSlow(float seconds, float factor) { if (IsServer) SlowRpc(seconds, factor); }
    [Rpc(SendTo.Owner)]
    private void SlowRpc(float seconds, float factor) { slowUntil = Time.time + seconds; slowFactorNow = factor; }
    private SquirrelManager squirrels;
    private SquirrelManager Squirrels { get { if (squirrels == null) squirrels = FindAnyObjectByType<SquirrelManager>(); return squirrels; } }
    private readonly NetworkVariable<sbyte> netPitch = new NetworkVariable<sbyte>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    /// <summary>Look pitch in degrees on every peer: positive = looking down.</summary>
    public float SyncedPitch => IsOwner ? pitch : netPitch.Value;
    /// <summary>Where the Wolf looks, on every peer (its yaw and the synchronised pitch).</summary>
    public Vector3 SyncedLookDirection => transform.rotation * Quaternion.Euler(SyncedPitch, 0f, 0f) * Vector3.forward;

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
        if (GetComponent<TrunkSlide>() == null) gameObject.AddComponent<TrunkSlide>();   // nobody stays on top of a tree trunk
        controller = GetComponent<CharacterController>();
        character = GetComponent<PlayerCharacter>();
        health = GetComponent<Health>();
        attack = GetComponent<WolfAttack>();

        // the prefab body: the Pig may already have shrunk the collider (FirstPersonController.AppliedScale), so undo that first
        float pigApplied = TryGetComponent(out FirstPersonController pigBody) ? Mathf.Max(0.1f, pigBody.AppliedScale) : 1f;
        float feetNow = controller.center.y - controller.height * 0.5f;
        baseHeight = controller.height / pigApplied;
        baseCenterY = feetNow + baseHeight * 0.5f;
        baseRadius = controller.radius / pigApplied;
        if (cameraRoot != null) baseEyeY = feetNow + (cameraRoot.localPosition.y - feetNow) / pigApplied;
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
        if (IsOwner) Shader.SetGlobalFloat("_CollectSparkleHide", 0f);
        // Stopped being the active controller: hand a pig-sized body back.
        if (controller == null) return;

        float ps = TryGetComponent(out FirstPersonController pigScaleSource) ? pigScaleSource.PigScale : 1f;
        float feet = baseCenterY - baseHeight * 0.5f, pigHeight = baseHeight * ps, pigCenterY = feet + pigHeight * 0.5f;
        controller.radius = baseRadius * ps;
        controller.height = pigHeight;
        controller.center = new Vector3(controller.center.x, pigCenterY, controller.center.z);

        if (bodyVisual != null)
        {
            bodyVisual.localScale = Vector3.one * ps;
            bodyVisual.localPosition = new Vector3(0f, pigCenterY, 0f);
        }
        if (cameraRoot != null)
        {
            var p = cameraRoot.localPosition;
            p.y = feet + (baseEyeY - feet) * ps;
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
        if (IsServer && !IsOwner)
        {
            var now = transform.position;
            if (haveServerPosition && Time.deltaTime > 0f) ServerVelocity = Vector3.Lerp(ServerVelocity, (now - lastServerPosition) / Time.deltaTime, 0.3f);
            lastServerPosition = now; haveServerPosition = true;
        }
        if (IsOwner) Shader.SetGlobalFloat("_CollectSparkleHide", character != null && character.HasChosen ? 1f : 0f);   // the Wolf does not see the collectable stars: they are for the Pigs

        if (!IsOwner || !CanControl) return;

        // Lock the cursor the first time the player is allowed to move (after picking the Wolf).
        if (lockCursor && !cursorLockedOnce)
        {
            SetCursorLocked(true);
            cursorLockedOnce = true;
        }

        HandleCursorToggle();
        if (Cursor.lockState == CursorLockMode.Locked) HandleLook();
        UpdateCarry();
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
        if (Squirrels != null && Squirrels.LocalOfferOpen) return;   // choosing a perk: the view holds still too
        if (Time.time < stunUntil) return;   // stunned: the view holds still too

        Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity * GameSettings.MouseSensitivity;

        transform.Rotate(Vector3.up, delta.x);

        pitch = Mathf.Clamp(pitch - delta.y, -maxLookAngle, maxLookAngle);
        sbyte quantised = (sbyte)Mathf.RoundToInt(pitch);
        if (IsSpawned && netPitch.Value != quantised) netPitch.Value = quantised;
        if (cameraRoot != null)
            cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private bool airJumpUsed;
    private DayNightCycle lobbyCycle;
    /// <summary>True while the lobby still waits (the match has not started): nobody walks yet.</summary>
    private bool LobbyFrozen { get { if (lobbyCycle == null) lobbyCycle = FindAnyObjectByType<DayNightCycle>(); return lobbyCycle != null && lobbyCycle.IsSpawned && !lobbyCycle.MatchStarted; } }

    private void HandleMovement()
    {
        var keyboard = IntroPopup.IsOpen || LobbyFrozen ? null : Keyboard.current;   // nothing moves while the welcome pop-up is open or the lobby is still waiting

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
        var perks = Squirrels;
        bool stunned = Time.time < stunUntil;
        bool offerOpen = perks != null && perks.LocalOfferOpen;   // choosing a perk card: the Wolf stands still
        bool breathing = attack != null && (attack.IsBlowing || attack.IsChargingBlow);   // filling the breath or blowing: slow walk only
        if (offerOpen || stunned) { input = Vector2.zero; jumpPressed = false; sprintHeld = false; crouchHeld = false; }
        if (Time.time < rootUntil) { input = Vector2.zero; jumpPressed = false; sprintHeld = false; }   // in a trap
        if (breathing || IsCarrying) sprintHeld = false;
        input = Vector2.ClampMagnitude(input, 1f);

        // SUPER SPRINT: double-tap Shift, by day, in the forest, with a full bar. Once started it cannot be stopped: only an empty bar ends it.
        if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();
        bool day = cycle != null && cycle.WolfRestricted;
        if (keyboard != null && !offerOpen && (keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame))
        {
            if (superActive)
            {
                if (Time.time - superStartedAt >= superMinSeconds) { superActive = false; superRecharging = true; lastShiftTap = -9f; }   // Shift again: stop the super sprint (not in its very first moment)
            }
            else if (!breathing && !IsCarrying && Time.time - lastShiftTap < superDoubleTapSeconds && day && !superRecharging && superBar >= 0.999f) { superActive = true; superStartedAt = Time.time; lastShiftTap = -9f; }
            else lastShiftTap = Time.time;
        }
        if (superActive)
        {
            superBar -= Time.deltaTime / Mathf.Max(0.05f, day ? superSeconds : superNightDrainSeconds);   // at dusk the bar runs out at once
            if (superBar <= 0f) { superBar = 0f; superActive = false; superRecharging = true; }
        }
        else if (superRecharging)
        {
            superBar += Time.deltaTime / Mathf.Max(0.1f, superRefillSeconds);
            if (superBar >= 1f) { superBar = 1f; superRecharging = false; }
        }
        if (netSuper.Value != superActive) netSuper.Value = superActive;
        bool slowed = Time.time < slowUntil;

        if (!crouchHeld && netCrouching.Value && HeadroomBlocked()) crouchHeld = true;   // stay crouched under a roof
        // Crouch (hold). Sync to other players only when it changes.
        if (netCrouching.Value != crouchHeld)
            netCrouching.Value = crouchHeld;

        bool crouching = crouchHeld;
        bool sprinting = sprintHeld && !crouching && !slowed && input.sqrMagnitude > 0.01f;

        float speed = walkSpeed;
        if (superActive) speed = superRunSpeed;
        else if (crouching) speed *= crouchSpeedMultiplier;
        else if (sprinting) speed *= sprintMultiplier * (perks != null ? perks.PerkSprintMultiplier : 1f);
        if (perks != null) speed *= perks.PerkSpeedMultiplier;
        if (IsCarrying) speed *= carrySpeedFactor;
        if (slowed) speed *= slowFactorNow;
        if (breathing && !superActive) speed = walkSpeed * blowWalkFactor;   // 10% of the normal walk: slow, but never stuck
        // coming out of the super sprint the speed falls gradually instead of dropping to the sprint at once
        if (speed >= smoothSpeed) smoothSpeed = speed;
        else smoothSpeed = Mathf.MoveTowards(smoothSpeed, speed, ((superRunSpeed - walkSpeed * sprintMultiplier) / Mathf.Max(0.2f, superEaseTime)) * Time.deltaTime);
        if (!lastWasSuper && !superActive) smoothSpeed = speed;   // only the super sprint is eased out; everything else changes at once, as before
        lastWasSuper = superActive || (lastWasSuper && smoothSpeed > speed + 0.05f);
        speed = smoothSpeed;

        // FOV widens while sprinting.
        if (playerCamera != null)
        {
            float punch = Time.time < fovPunchUntil ? fovPunch * ((fovPunchUntil - Time.time) / fovPunchTotal) : 0f;   // the swing kick fades out
            float targetFov = baseFov + (superActive ? superFovBoost : sprinting ? sprintFovBoost : 0f) + punch;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, fovChangeSpeed * Time.deltaTime);
        }

        bool grounded = controller.isGrounded;
        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -2f; // keep the controller pressed to the ground

        if (grounded) airJumpUsed = false;
        if (grounded && jumpPressed)
            verticalVelocity = Mathf.Sqrt(jumpHeight * (perks != null ? perks.PerkJumpMultiplier : 1f) * -2f * gravity);
        else if (jumpPressed && !airJumpUsed && perks != null && perks.HasDoubleJump)   // the rare perk: one more jump in the air
        {
            airJumpUsed = true;
            verticalVelocity = Mathf.Sqrt(jumpHeight * perks.PerkJumpMultiplier * -2f * gravity) * 0.9f;
        }

        verticalVelocity += gravity * (verticalVelocity < 0f ? fallGravityMultiplier : 1f) * Time.deltaTime;

        Vector3 horizontal = (transform.right * input.x + transform.forward * input.y) * speed;
        Vector3 velocity = horizontal + Vector3.up * verticalVelocity;
        Vector3 delta = velocity * Time.deltaTime;

        // DAY: the Wolf slides along the edge of the Forest Zone instead of crossing it (no snapping back, so no
        // rubber-banding). If it is already outside (e.g. day just began) it is left alone: the server relocates it.
        if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();
        if (cycle != null && cycle.WolfRestricted && cycle.Zone != null && cycle.Zone.Contains(transform.position, 0.01f, cycle.Zone.WolfInset))
        {
            var clamped = cycle.Zone.Clamp(transform.position + delta, cycle.Zone.WolfInset);
            delta.x = clamped.x - transform.position.x;
            delta.z = clamped.z - transform.position.z;
        }
        controller.Move(delta);
    }

    /// <summary>Server: the Wolf caught a squirrel, so the turbo sprint ends (it would run past the cards and the next squirrel).</summary>
    public void ServerCancelTurbo() { if (IsServer) CancelTurboRpc(); }

    [Rpc(SendTo.Owner)]
    private void CancelTurboRpc()
    {
        if (!superActive) return;
        superActive = false; superRecharging = true; lastShiftTap = -9f;   // the same as stopping it with Shift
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

    // ---- HUD: the super-sprint bar and the speed lines (owner only)
    private void OnGUI()
    {
        if (LobbyHud.Waiting) return;
        if (!IsSpawned || !IsOwner || !enabled || !CanControl) return;
        float scale = UiScale.Value;
        var white = Texture2D.whiteTexture;
        GUI.depth = -10;
        DrawCarry();

        if (superActive)   // streaks along the left and right edges, rushing outwards (the Mirror's Edge feel)
        {
            for (int i = 0; i < 34; i++)
            {
                float seed = i * 0.6180339f;
                float t = Mathf.Repeat(Time.time * (2.6f + 0.9f * Mathf.Repeat(seed * 7f, 1f)) + seed, 1f);
                float y = Mathf.Lerp(0.1f, 0.9f, Mathf.Repeat(seed * 13.7f, 1f)) * Screen.height;
                bool left = (i & 1) == 0;
                float inner = Screen.width * 0.2f, edge = -Screen.width * 0.08f;   // stay near the edges and leave the screen
                float from = Mathf.Lerp(inner, edge, t);   // starts near the middle of each side and flies out to the edge
                float len = Screen.width * (0.06f + 0.12f * t);
                float alpha = Mathf.Sin(t * Mathf.PI) * 0.45f;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                float x = left ? from : Screen.width - from - len;
                GUI.DrawTexture(new Rect(x, y, len, (1.5f + 2.5f * Mathf.Repeat(seed * 3f, 1f)) * scale), white);
            }
            GUI.color = Color.white;
        }

        // the bar is shown by day (so the Wolf knows it can use it) and while it refills
        bool day = cycle != null && cycle.WolfRestricted;
        if (!(day || superRecharging || superActive)) return;
        float w = 260f * scale, h = 12f * scale;
        var rect = new Rect((Screen.width - w) * 0.5f, Screen.height - 110f * scale, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), white);
        bool ready = !superActive && !superRecharging && superBar >= 0.999f;
        GUI.color = superRecharging ? new Color(0.5f, 0.5f, 0.55f) : (superActive ? new Color(1f, 0.75f, 0.2f) : new Color(0.4f, 0.9f, 1f));
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * superBar, rect.height), white);
        GUI.color = Color.white;
        var style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(14f * scale), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        string text = superActive ? "TURBO" : superRecharging ? "RECHARGING" : (day ? "TURBO READY - DOUBLE TAP SHIFT" : "TURBO (DAY, IN THE FOREST)");
        style.normal.textColor = Color.black; style.hover.textColor = style.normal.textColor; GUI.Label(new Rect(rect.center.x - 250f * scale + 1f, rect.y - 22f * scale + 1f, 500f * scale, 20f * scale), text, style);   // wider than the bar: one line
        style.normal.textColor = ready ? new Color(0.7f, 0.95f, 1f) : Color.white; style.hover.textColor = style.normal.textColor; GUI.Label(new Rect(rect.center.x - 250f * scale, rect.y - 22f * scale, 500f * scale, 20f * scale), text, style);
    }

    /// <summary>Applies the crouch pose on top of the Wolf's standing body: collider, eye height and mesh.</summary>
    /// <summary>True if the body would hit something solid (a roof, a beam, a branch-level collider) while standing up: the player must stay crouched.</summary>
    private bool HeadroomBlocked()
    {
        float feet = transform.position.y + controller.center.y - controller.height * 0.5f;
        float radius = controller.radius * 0.95f;
        Vector3 bottom = new Vector3(transform.position.x, feet + controller.radius + 0.05f, transform.position.z);
        Vector3 top = new Vector3(transform.position.x, Mathf.Max(bottom.y, feet + standHeight - controller.radius), transform.position.z);
        foreach (var c in Physics.OverlapCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c.transform.IsChildOf(transform) || c.isTrigger) continue;
            return true;
        }
        return false;
    }

    private void UpdateCrouchVisuals()
    {
        float target = netCrouching.Value || netSuper.Value ? 1f : 0f;   // the super sprint is run on four legs, as low as a crouch
        if (wasSuperNet && !netSuper.Value) riseSlowUntil = Time.time + superEaseTime;   // the super sprint just ended: stand up slowly
        wasSuperNet = netSuper.Value;
        float rate = Time.time < riseSlowUntil ? 1f / Mathf.Max(0.2f, superEaseTime) : crouchTransitionSpeed;
        crouchAmount = Mathf.MoveTowards(crouchAmount, target, rate * Time.deltaTime);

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
