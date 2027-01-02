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
public partial class FirstPersonController : NetworkBehaviour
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
    [Tooltip("Speed multiplier while the stamina sprint runs (Shift held, stamina left). The Wolf's sprint is 1.25, so 1.5 lets a Pig pull away for a few seconds. PROVISIONAL.")]
    [SerializeField] private float staminaSprintSpeed = 1.5f;
    [Tooltip("Seconds of sprint a full stamina bar gives.")]
    [SerializeField] private float sprintStaminaSeconds = 5f;
    [Tooltip("Seconds an empty bar takes to fill again (it starts after the delay below).")]
    [SerializeField] private float sprintRegenSeconds = 10f;
    [Tooltip("The bar starts to fill this long after the last sprint.")]
    [SerializeField] private float sprintRegenDelay = 1f;
    [Tooltip("When the bar runs empty the Pig cannot sprint for this long.")]
    [SerializeField] private float sprintEmptyLockSeconds = 2f;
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
    [SerializeField] private float throwCooldown = 3f;
    [Tooltip("Hold the left mouse button to throw farther: the start speed goes from the minimum (a quick click) to the maximum (held for throwChargeSeconds), m/s.")]
    [SerializeField] private float throwSpeedWeakest = 16f;
    [SerializeField] private float throwSpeedMax = 30f;
    [SerializeField] private float throwChargeSeconds = 1f;
    [Tooltip("While aiming (zoom held or the throw charging) the Pig moves at this share of its speed (0.65 = -35%).")]
    [SerializeField, Range(0.2f, 1f)] private float aimSpeedFactor = 0.65f;
    [SerializeField] private float stoneStunSeconds = 0.5f;
    [Tooltip("The stun only comes from a (nearly) full throw: this share of the full charge or more.")]
    [SerializeField, Range(0.5f, 1f)] private float stunMinCharge = 0.9f;
    [SerializeField] private float stoneGravity = 14f;
    [SerializeField] private int stoneDamage = 5;
    [Tooltip("The Wolf is slowed to this share of its speed (0.6 = -40%) for slowSeconds.")]
    [SerializeField] private float stoneSlowFactor = 0.6f;
    [SerializeField] private float stoneSlowSeconds = 1f;
    [Header("Ladder")]
    [SerializeField] private float climbSideSpeed = 1.6f;
    [SerializeField] private float climbSpeed = 3f;
    private bool climbing;
    public bool IsClimbing => climbing;

    [Header("Zoom (hold the right mouse button with the stones)")]
    [SerializeField, Range(0.3f, 1f)] private float zoomFovFactor = 0.6f;
    [SerializeField, Range(0.2f, 1f)] private float zoomLookFactor = 0.6f;
    [Header("Being pushed (the Wolf's blow)")]
    [SerializeField] private float pushDeceleration = 14f;

    /// <summary>Owner: the right mouse button zoom is held (set by the Hotbar).</summary>
    public bool ZoomHeld { get; set; }
    /// <summary>Owner: the throw is being charged (set by the Hotbar).</summary>
    public bool ThrowCharging { get; set; }
    public float ThrowChargeSeconds => throwChargeSeconds;
    public float StoneGravity => stoneGravity;
    [Tooltip("The throw is aimed along the crosshair; the stone is only lifted above it (to make up for gravity) by at most this many degrees. A target that needs more lift is not lobbed: the stone leaves along the crosshair and falls short. A weak throw may lift only a little, a full throw more, so the charge decides how far the stone goes. PROVISIONAL.")]
    [SerializeField, Range(0f, 45f)] private float throwLiftWeakDegrees = 4f;
    [SerializeField, Range(0f, 45f)] private float throwLiftFullDegrees = 30f;
    /// <summary>The largest lift (radians) above the crosshair for a throw with this charge (0..1).</summary>
    public float ThrowMaxLiftRadians(float charge01) => Mathf.Lerp(throwLiftWeakDegrees, throwLiftFullDegrees, Mathf.Clamp01(charge01)) * Mathf.Deg2Rad;
    /// <summary>The start speed of a stone thrown with this charge (0..1): the same numbers the server uses.</summary>
    public float ThrowSpeedFor(float charge01) => Mathf.Lerp(throwSpeedWeakest, throwSpeedMax, Mathf.Clamp01(charge01));
    public int StoneCost => stoneCost;
    public float ThrowCooldown => throwCooldown;   // BIGGER ROCK does not change the cooldown (decided)
    private Vector3 pushVelocity;
    private Vector3 pushTarget; private float pushTargetUntil;
    [Tooltip("How fast the gentle push builds up, m/s per second.")]
    [SerializeField] private float pushRampPerSecond = 1.5f;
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
        if (GetComponent<TrunkSlide>() == null) gameObject.AddComponent<TrunkSlide>();   // nobody stays on top of a tree trunk
        controller = GetComponent<CharacterController>();
        character = GetComponent<PlayerCharacter>();
        health = GetComponent<Health>();

        // the body as the prefab has it (the Wolf works out its own size from this too)
        origHeight = controller.height; origCenterY = controller.center.y; origRadius = controller.radius;
        standHeight = origHeight;
        standCenterY = origCenterY;
        if (cameraRoot != null) standEyeY = cameraRoot.localPosition.y;
        origEyeY = standEyeY;
        if (playerCamera != null) baseFov = playerCamera.fieldOfView;

        ApplyControlState(false);
    }

    // ---- Pig augments (from golden apples): a bit mask written by the server, read by everyone
    public const int PerkBigRock = 0, PerkSmall = 1, PerkGather = 2, PerkSlowHunger = 3, PerkQuickRepair = 4, PerkLightFeet = 5;
    private readonly NetworkVariable<int> pigPerks = new NetworkVariable<int>(0);
    public bool HasPerk(int id) => (pigPerks.Value & (1 << id)) != 0;
    public void ServerAddPerk(int id) { if (IsServer) pigPerks.Value |= 1 << id; }
    /// <summary>The body size now: the base Pig size, 25% smaller with the SMALLER augment.</summary>
    public float CurrentBodyScale => pigBodyScale * (HasPerk(PerkSmall) ? 0.75f : 1f);

    [Header("Size")]
    [Tooltip("The Pig is this fraction of the prefab body (model, collider and eye height). 0.9 = 10% smaller.")]
    [SerializeField] private float pigBodyScale = 0.9f;
    private float origHeight, origCenterY, origRadius, origEyeY, appliedScale = 1f;
    /// <summary>The Pig body size as a fraction of the prefab body.</summary>
    public float PigScale => CurrentBodyScale;
    /// <summary>The fraction that is applied to the collider right now (1 before the Pig body was first applied).</summary>
    public float AppliedScale => appliedScale;

    private void OnEnable() { ApplyPigBody(); }

    /// <summary>Gives the collider, the eye height and the model the Pig size; the feet stay where they are.</summary>
    private void ApplyPigBody()
    {
        if (controller == null) return;
        float feet = origCenterY - origHeight * 0.5f;
        standHeight = origHeight * CurrentBodyScale;
        standCenterY = feet + standHeight * 0.5f;
        standEyeY = feet + (origEyeY - feet) * CurrentBodyScale;
        controller.radius = origRadius * CurrentBodyScale;
        controller.height = standHeight;
        controller.center = new Vector3(controller.center.x, standCenterY, controller.center.z);
        appliedScale = CurrentBodyScale;
    }

    public override void OnNetworkSpawn()
    {
        stamina = 1f; staminaLockUntil = 0f;   // a fresh Pig starts with a full bar
        hiddenBush.OnValueChanged += OnHiddenChanged; hiddenPile.OnValueChanged += OnPileChanged;
        pigPerks.OnValueChanged += (a, b) => ApplyPigBody();   // SMALLER changes the body at once
        if (health != null) health.Changed += OnHurt;   // being hurt breaks a teleport
        if (IsOwner)
            MoveToSpawnPoint();

        ApplyControlState(IsOwner);
    }

    public override void OnNetworkDespawn()
    {
        hiddenBush.OnValueChanged -= OnHiddenChanged; hiddenPile.OnValueChanged -= OnPileChanged; ShowPile(true);
        if (health != null) health.Changed -= OnHurt;
        CloseTeleportView();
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
        if (IsSpawned) UpdateFurVisibility();
        if (IsServer && IsSpawned) { ServerHayTick(); ServerActiveTick(); ServerBucketTick(); ServerDownTick(); }
        if (IsSpawned) UpdateBucketView();

        if (isLocalPlayer && !CanControl) { shieldLocal = false; CloseTeleportView(); }
        if (isLocalPlayer && IsDown && !MatchOver) { HandleCursorToggle(); UpdateDownLook(); return; }
        if (!isLocalPlayer || !CanControl) return;

        // Lock the cursor the first time the player is allowed to move (after picking a character).
        if (lockCursor && !cursorLockedOnce)
        {
            SetCursorLocked(true);
            cursorLockedOnce = true;
        }

        HandleCursorToggle();
        if (Cursor.lockState == CursorLockMode.Locked) HandleLook();
        UpdateActiveSkills();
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

        Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity * GameSettings.MouseSensitivity * (ZoomHeld ? zoomLookFactor : 1f);

        transform.Rotate(Vector3.up, delta.x);

        pitch = Mathf.Clamp(pitch - delta.y, -maxLookAngle, maxLookAngle);
        sbyte quantised = (sbyte)Mathf.RoundToInt(pitch);
        if (IsSpawned && netPitch.Value != quantised) netPitch.Value = quantised;
        if (cameraRoot != null)
            cameraRoot.localRotation = Quaternion.Euler(pitch + HitShakeOffset(), HitShakeOffset(), HitShakeOffset() * 0.5f);
    }

    // a short camera shake when this Pig is hit (owner only, the camera only: it never moves the Pig); set by HitScreenFlash
    private float hitShakeUntil, hitShakeTotal, hitShakeDegrees;
    public void HitShake(float degrees, float seconds) { if (!IsOwner) return; hitShakeDegrees = degrees; hitShakeTotal = Mathf.Max(0.01f, seconds); hitShakeUntil = Time.time + seconds; }
    private float HitShakeOffset() => Time.time < hitShakeUntil ? Random.Range(-1f, 1f) * hitShakeDegrees * ((hitShakeUntil - Time.time) / hitShakeTotal) : 0f;


    // ------------------------------------------------------------------ hiding in a bush (press E at a bush)

    // The bush this Pig hides in (-1 = not hiding). Only the server writes it; every peer reads it (the ears, the veil, the crouch).
    // The slot the Pig has selected (0 build hammer, 1 demolition sledgehammer, 2 stones): the owner writes it, everybody sees the tool in its hands.
    private readonly NetworkVariable<byte> netHeldSlot = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    public int HeldSlot => netHeldSlot.Value;
    public void SetHeldSlot(int slot) { if (IsSpawned && IsOwner && netHeldSlot.Value != (byte)slot) netHeldSlot.Value = (byte)slot; }

    private readonly NetworkVariable<int> hiddenBush = new NetworkVariable<int>(-1);
    private BushField bushes;
    private bool moveReleased; private float leaveSentAt = -10f;

    public bool IsHiding => IsSpawned && (hiddenBush.Value >= 0 || hiddenPile.Value != 0UL);   // in a bush, or in a hay pile (PigHayHide)

    // ---- the wolf fur (cave): worn for a while; the Wolf sees its wearer only from close
    // worn: furWornUntil is the server time when it runs out (0 = not worn); stowed: furLeft is what is left. The time only runs while it is worn.
    // ---- body temperature on a freezing night (GreatFire, server): 1 = warm, 0 = frozen
    private readonly NetworkVariable<float> bodyHeat = new NetworkVariable<float>(1f);
    public float BodyHeat => bodyHeat.Value;
    public void ServerSetBodyHeat(float value) { if (IsServer && !Mathf.Approximately(bodyHeat.Value, value)) bodyHeat.Value = value; }

    private readonly NetworkVariable<double> furWornUntil = new NetworkVariable<double>(0d);
    private readonly NetworkVariable<float> furLeft = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<bool> hasPickaxe = new NetworkVariable<bool>(false);
    [Tooltip("The Wolf can see a Pig that wears the fur only from this close, metres: it is hardly visible at the edge and clearer the closer the Wolf gets.")]
    [SerializeField] private float furRevealDistance = 3f;
    public bool FurActive => IsSpawned && NetworkManager != null && furWornUntil.Value > 0d && NetworkManager.ServerTime.Time < furWornUntil.Value;
    /// <summary>Seconds of fur time left (worn or stowed).</summary>
    public float FurRemaining => !IsSpawned ? 0f : FurActive ? (float)(furWornUntil.Value - NetworkManager.ServerTime.Time) : furLeft.Value;
    /// <summary>The Pig owns the fur (it has time left): the FUR slot is shown.</summary>
    public bool HasFurItem => FurRemaining > 0.05f;
    public bool HasPickaxe => IsSpawned && hasPickaxe.Value;
    public void ServerGiveFur(float seconds) { if (IsServer) { furLeft.Value = seconds; furWornUntil.Value = 0d; } }   // taken: it goes to the 4th slot, NOT worn; the Pig puts it on (slot 4) when it wants, and the time only runs while it is on

    /// <summary>Owner: puts the fur on or takes it off (the 4th slot). The time only runs while it is on.</summary>
    public void RequestToggleFur() { if (IsOwner && IsSpawned) ToggleFurRpc(); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ToggleFurRpc()
    {
        double now = NetworkManager.ServerTime.Time;
        if (FurActive) { furLeft.Value = (float)(furWornUntil.Value - now); furWornUntil.Value = 0d; }
        else if (furLeft.Value > 0.05f) { furWornUntil.Value = now + furLeft.Value; furLeft.Value = 0f; }
    }

    private void ServerFurTick()
    {
        if (furWornUntil.Value > 0d && NetworkManager.ServerTime.Time >= furWornUntil.Value) { furWornUntil.Value = 0d; furLeft.Value = 0f; }   // used up
    }
    public void ServerGivePickaxe() { if (IsServer) hasPickaxe.Value = true; }

    private Renderer[] furRenderers;
    private bool[] furWasEnabled;
    private Material[][] furOriginals; private Material[][] furGhosts; private UnityEngine.Rendering.ShadowCastingMode[] furShadows;
    private bool furFading;

    /// <summary>
    /// On the Wolf's screen a Pig in the fur is see-through: almost invisible at the edge of the reveal distance and clearer the closer the
    /// Wolf is. Every other player sees it normally.
    /// </summary>
    private void UpdateFurVisibility()
    {
        float visibility = 1f; bool fade = false;
        if (FurActive && NetworkManager.LocalClient != null && NetworkManager.LocalClient.PlayerObject != null)
        {
            var local = NetworkManager.LocalClient.PlayerObject;
            if (local != gameObject && local.TryGetComponent(out WolfController wolf) && wolf.IsActiveWolf)
            {
                fade = true;
                visibility = Mathf.Clamp01(1f - Vector3.Distance(local.transform.position, transform.position) / Mathf.Max(0.5f, furRevealDistance));
            }
        }
        if (ServerFurTickDue()) ServerFurTick();
        if (!fade) { if (furFading) EndFurFade(); return; }
        if (!furFading) BeginFurFade();
        for (int i = 0; i < furRenderers.Length; i++)
        {
            var r = furRenderers[i]; if (r == null) continue;
            r.enabled = furWasEnabled[i] && visibility > 0.02f;   // never switch on a part that was off (the old capsule body is hidden on purpose)
            foreach (var m in furGhosts[i]) if (m != null && m.HasProperty("_BaseColor")) { var c = m.GetColor("_BaseColor"); c.a = visibility * visibility; m.SetColor("_BaseColor", c); }   // squared: the far part stays very faint
        }
    }

    private bool ServerFurTickDue() => IsServer && IsSpawned;

    private void BeginFurFade()
    {
        furFading = true;
        furRenderers = GetComponentsInChildren<Renderer>(true);
        furWasEnabled = new bool[furRenderers.Length]; for (int w = 0; w < furRenderers.Length; w++) furWasEnabled[w] = furRenderers[w].enabled;
        furOriginals = new Material[furRenderers.Length][]; furGhosts = new Material[furRenderers.Length][]; furShadows = new UnityEngine.Rendering.ShadowCastingMode[furRenderers.Length];
        for (int i = 0; i < furRenderers.Length; i++)
        {
            var r = furRenderers[i]; furOriginals[i] = r.sharedMaterials; furShadows[i] = r.shadowCastingMode;
            var ghosts = new Material[furOriginals[i].Length];
            for (int k = 0; k < ghosts.Length; k++)
            {
                if (furOriginals[i][k] == null) continue;
                var g = new Material(furOriginals[i][k]);   // a see-through copy
                g.SetFloat("_Surface", 1f); g.SetFloat("_Blend", 0f); g.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); g.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); g.SetFloat("_ZWrite", 0f);
                g.SetOverrideTag("RenderType", "Transparent"); g.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); g.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                ghosts[k] = g;
            }
            furGhosts[i] = ghosts; r.sharedMaterials = ghosts; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    private void EndFurFade()
    {
        furFading = false;
        for (int i = 0; i < furRenderers.Length; i++)
        {
            var r = furRenderers[i]; if (r == null) continue;
            r.sharedMaterials = furOriginals[i]; r.shadowCastingMode = furShadows[i]; r.enabled = furWasEnabled[i];
            foreach (var g in furGhosts[i]) if (g != null) Destroy(g);
        }
    }

    /// <summary>World height of the soles of the feet (the transform is at the middle of the body).</summary>
    private float FeetY => transform.position.y + controller.center.y - controller.height * 0.5f;

    private float ladderLetGoUntil, ladderEdgeHold;
    private LadderZone ignoredLadder;
    /// <summary>While near a ladder this Pig walks through its rails (so it can climb and step off at the top).</summary>
    private void SetIgnoredLadder(LadderZone ladder)
    {
        if (ladder == ignoredLadder) return;
        if (ignoredLadder != null) foreach (var c in ignoredLadder.Rails) if (c != null) Physics.IgnoreCollision(controller, c, false);
        ignoredLadder = ladder;
        if (ladder != null) foreach (var c in ladder.Rails) if (c != null) Physics.IgnoreCollision(controller, c, true);
    }

    private LadderZone FindLadder()
    {
        // the middle of the body must be inside the zone (a short way in front of the ladder); with two ladders one above the other the higher one wins, so the climb goes on
        LadderZone best = null;
        foreach (var c in Physics.OverlapSphere(new Vector3(transform.position.x, FeetY + 0.6f, transform.position.z), 0.1f, ~0, QueryTriggerInteraction.Collide))
            if (c.isTrigger && c.TryGetComponent(out LadderZone zone) && (best == null || zone.TopY > best.TopY)) best = zone;
        return best;
    }

    // ---- throwing stones (slot 3): the owner asks, the server checks the cost, the cooldown and the aim, then every peer shows the same flight
    public void RequestThrow(Vector3 origin, Vector3 direction, float charge01) { if (IsOwner) ThrowRpc(origin, direction, Mathf.Clamp01(charge01)); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ThrowRpc(Vector3 origin, Vector3 direction, float charge01)
    {
        // (the reason a throw is refused is logged, so "it was not thrown" can be explained)
        string why = null;
        if (!enabled || (character != null && !character.HasChosen) || (health != null && !health.IsAlive) || IsHiding || IsStunned || Teleporting || CarriesBucket || shieldUp.Value) why = "not now";
        else if (Time.time - lastThrowServer < ThrowCooldown - 0.25f) why = "cooldown";   // a little tolerance for network jitter
        else if (float.IsNaN(direction.x) || float.IsNaN(origin.x) || direction.sqrMagnitude < 0.25f) why = "bad aim";
        if (why != null) { Debug.LogWarning("Stone throw refused by the server: " + why); ThrowRefusedRpc(why); return; }
        direction.Normalize();
        Vector3 chest = transform.position + Vector3.up * 0.4f;   // the transform is the middle of the body
        if ((origin - chest).magnitude > 3f) origin = chest + direction * 0.6f;   // implausible: start from where the server sees the Pig
        if (!TryGetComponent(out Inventory inventory) || !inventory.ServerTrySpend(0, stoneCost, 0)) { Debug.LogWarning("Stone throw refused by the server: not enough stones"); ThrowRefusedRpc("not enough stones"); return; }   // 3 stones, all gone even if it misses
        lastThrowServer = Time.time;
        StoneThrownRpc(origin, direction * Mathf.Lerp(throwSpeedWeakest, throwSpeedMax, Mathf.Clamp01(charge01)), charge01 >= stunMinCharge);
    }

    /// <summary>The server did not throw: tell the thrower why (on screen and in its console).</summary>
    [Rpc(SendTo.Owner)]
    private void ThrowRefusedRpc(string why)
    {
        Debug.LogWarning("Stone throw refused: " + why);
        if (TryGetComponent(out Hotbar bar)) bar.ThrowRefused(why);
    }

    [Rpc(SendTo.Everyone)]
    private void StoneThrownRpc(Vector3 origin, Vector3 velocity, bool full)
    {
        if (TryGetComponent(out CharacterAnimator thrower)) thrower.PlayBuildSwing();   // placeholder throw animation: the same arm swing as a hammer blow
        StoneProjectile.Launch(origin, velocity, stoneGravity, IsServer, OwnerClientId, stoneDamage, stoneSlowSeconds, stoneSlowFactor, full ? stoneStunSeconds + (HasPerk(PerkBigRock) ? 2f : 0f) + SkillStunBonus : 0f, HasPerk(PerkBigRock) ? 1.7f : 1f);   // BIGGER ROCK: bigger, +2 s of stun
    }

    /// <summary>Server: pushes this Pig sideways/away (a horizontal velocity that fades out). No damage, no ragdoll.</summary>
    public void ServerPush(Vector3 velocity) { if (IsServer) PushRpc(velocity); }

    /// <summary>Server: the breath keeps drifting this Pig towards "velocity" (m/s) for a moment: a gentle, gradual push.</summary>
    private Vector3 knockLeft;
    [SerializeField] private float knockSpeed = 9f;

    /// <summary>Server only: this Pig was hit while it hid in a bush. It is thrown out of the bush, 'metres' beyond its edge, away from the blow.</summary>
    public void ServerKnockOutOfBush(Vector3 awayFromBlow, float metresBeyondBush)
    {
        if (!IsServer || !IsHiding) return;
        if (InPile) { ServerLeavePile(awayFromBlow); return; }
        var field = Bushes; int bush = hiddenBush.Value; hiddenBush.Value = -1;
        awayFromBlow.y = 0f; if (awayFromBlow.sqrMagnitude < 0.01f) awayFromBlow = transform.forward; awayFromBlow.Normalize();
        Vector3 delta = awayFromBlow;
        if (field != null && bush >= 0 && bush < field.BushCount)
        {
            var c = field.Centres[bush];
            Vector3 target = new Vector3(c.x, 0f, c.y) + awayFromBlow * (Mathf.Max(field.RadiusOf(bush), 1.3f) + metresBeyondBush);
            delta = new Vector3(target.x - transform.position.x, 0f, target.z - transform.position.z);
        }
        else delta *= metresBeyondBush;
        KnockRpc(delta);
    }

    [Rpc(SendTo.Owner)]
    private void KnockRpc(Vector3 delta) { delta.y = 0f; knockLeft = delta; }

    public void ServerPushTarget(Vector3 velocity) { if (IsServer) PushTargetRpc(velocity); }

    [Rpc(SendTo.Owner)]
    private void PushTargetRpc(Vector3 velocity) { velocity.y = 0f; pushTarget = velocity; pushTargetUntil = Time.time + 0.35f; }

    [Rpc(SendTo.Owner)]
    private void PushRpc(Vector3 velocity)
    {
        velocity.y = 0f;
        pushVelocity = Vector3.ClampMagnitude(pushVelocity + velocity, 18f);
    }
    public int HiddenBush => hiddenBush.Value;
    public BushField Bushes { get { if (bushes == null) bushes = FindAnyObjectByType<BushField>(); return bushes; } }

    /// <summary>Owner: ask to hide in this bush.</summary>
    public void RequestHide(int bushIndex) { if (IsOwner && IsSpawned && !IsHiding && !CarriesBucket) HideRpc(bushIndex); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void HideRpc(int bushIndex)
    {
        var field = Bushes;
        if (field == null || bushIndex < 0 || bushIndex >= field.BushCount) return;
        if (field.IsRemoved(bushIndex)) return;   // blown away
        if (!enabled || health == null || !health.IsAlive || character == null || !character.HasChosen || IsHiding || CarriesBucket) return;
        var centre = field.Centres[bushIndex];
        if (Vector2.Distance(new Vector2(transform.position.x, transform.position.z), centre) > field.InteractDistance + 5f) return;   // too far (the preview used the camera ray; this is a loose server check)
        foreach (var other in FindObjectsByType<FirstPersonController>())
            if (other != this && other.hiddenBush.Value == bushIndex) return;                                                          // one Pig per bush
        hiddenBush.Value = bushIndex;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void LeaveBushRpc() { if (Teleporting) return; if (InPile) ServerLeavePile(transform.forward); else hiddenBush.Value = -1; }

    /// <summary>Server: the Wolf's breath throws this Pig out of its bush or hay pile.</summary>
    public void ServerForceLeaveBush(Vector3 away) { if (!IsServer) return; if (InPile) ServerLeavePile(away); else hiddenBush.Value = -1; }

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

    private float stamina = 1f, staminaLockUntil, lastSprintTime = -99f;
    /// <summary>0..1: how full the sprint stamina bar is (this Pig, on its own screen).</summary>
    public float Stamina01 => stamina;
    /// <summary>DEV MODE test tool: the Pig runs in a circle by itself, sprinting without getting tired (so the Wolf can be tested on a running target).</summary>
    public bool DevAutoRun { get; set; }

    private DayNightCycle lobbyCycle;
    /// <summary>True while the lobby still waits (the match has not started): nobody walks yet.</summary>
    private bool LobbyFrozen { get { if (lobbyCycle == null) lobbyCycle = FindAnyObjectByType<DayNightCycle>(); return lobbyCycle != null && lobbyCycle.IsSpawned && !lobbyCycle.MatchStarted; } }

    private void HandleMovement()
    {
        var keyboard = IntroPopup.IsOpen || LobbyFrozen || PigPerks.OfferOpen || IsStunned ? null : Keyboard.current;   // nothing moves while the welcome pop-up is open or the lobby is still waiting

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
        if (DevAutoRun && !IntroPopup.IsOpen && !LobbyFrozen && !PigPerks.OfferOpen && !IsHiding && !climbing)
        {
            input = new Vector2(0f, 1f); sprintHeld = true; stamina = 1f;
            transform.Rotate(0f, 50f * Time.deltaTime, 0f);   // a circle of about 8 m radius
        }

        // Hiding: crouched, nothing moves; any movement key (pressed after the earlier ones were released) leaves the bush.
        if (IsHiding)
        {
            if (!netCrouching.Value) netCrouching.Value = true;
            bool anyMove = keyboard != null && (keyboard.wKey.isPressed || keyboard.aKey.isPressed || keyboard.sKey.isPressed || keyboard.dKey.isPressed || keyboard.spaceKey.isPressed || keyboard.leftShiftKey.isPressed);
            if (!anyMove) moveReleased = true;
            else if (moveReleased && !Teleporting && !IsStunned && Time.time - leaveSentAt > 0.4f) { leaveSentAt = Time.time; LeaveBushRpc(); }
            return;
        }

        // LADDER: next to a ladder (inside its zone) W climbs up and S climbs down; at the top W steps onto the roof; Space lets go
        var ladder = Time.time < ladderLetGoUntil ? null : FindLadder();   // right after letting go the ladder is not grabbed again
        SetIgnoredLadder(ladder);
        if (ladder == null) climbing = false;
        else
        {
            bool up = input.y > 0.1f, down = input.y < -0.1f;
            if (!climbing && up && Vector3.Dot(transform.forward, -ladder.Forward) > 0.35f) climbing = true;   // only when it faces the ladder (within about 70 degrees)
            if (climbing && jumpPressed) { climbing = false; verticalVelocity = 3f; }
            else if (climbing)
            {
                Vector3 move = Vector3.up * (up ? climbSpeed : down ? -climbSpeed : 0f);
                if (up && FeetY >= ladder.TopY - 0.12f) move += -ladder.Forward * 2.5f;   // over the top and onto the roof
                // A / D slide left and right along the ladder (the middle of the body stays inside its zone)
                if (Mathf.Abs(input.x) > 0.1f)
                {
                    float across = Vector3.Dot(transform.position - ladder.transform.position, ladder.transform.right);
                    float side = -input.x * climbSideSpeed;   // you face the wall: D is to the right of YOU (the ladder's own right is the other way)
                    bool atEdge = (side > 0f && across >= 0.3f) || (side < 0f && across <= -0.3f);
                    if (!atEdge) { move += ladder.transform.right * side; ladderEdgeHold = 0f; }
                    else if ((ladderEdgeHold += Time.deltaTime) > 0.3f) { climbing = false; ladderLetGoUntil = Time.time + 0.6f; ladderEdgeHold = 0f; verticalVelocity = -1f; return; }   // held against the edge: let go and fall
                }
                else ladderEdgeHold = 0f;
                verticalVelocity = 0f;
                controller.Move(move * Time.deltaTime);
                if (down && controller.isGrounded) climbing = false;
                return;
            }
        }

        if (!crouchHeld && netCrouching.Value && HeadroomBlocked()) crouchHeld = true;   // stay crouched under a roof: standing up would push the body through it
        // Crouch (hold). Sync to other players only when it changes.
        if (netCrouching.Value != crouchHeld)
            netCrouching.Value = crouchHeld;

        bool crouching = crouchHeld;
        bool sprinting = sprintHeld && !crouching && !CarriesBucket && !ShieldUp && !Teleporting && input.sqrMagnitude > 0.01f;
        // STAMINA (owner only, like the rest of the Pig's movement): the sprint drains the bar, the bar refills after a pause, an empty bar locks the sprint for a moment
        if (sprinting && (stamina <= 0f || Time.time < staminaLockUntil)) sprinting = false;
        if (sprinting)
        {
            stamina = Mathf.Max(0f, stamina - Time.deltaTime / Mathf.Max(0.1f, sprintStaminaSeconds)); lastSprintTime = Time.time;
            if (stamina <= 0f) staminaLockUntil = Time.time + sprintEmptyLockSeconds;
        }
        else if (Time.time - lastSprintTime >= sprintRegenDelay && Time.time >= staminaLockUntil) stamina = Mathf.Min(1f, stamina + Time.deltaTime / Mathf.Max(0.1f, sprintRegenSeconds));

        float speed = walkSpeed;
        if (HasPerk(PerkLightFeet)) speed *= 1.06f;
        speed *= SkillMoveFactor;
        if (crouching) speed *= crouchSpeedMultiplier;
        else if (sprinting) speed *= staminaSprintSpeed;
        if (ZoomHeld || ThrowCharging) speed *= aimSpeedFactor;   // aiming slows the Pig down
        if (CarriesBucket) speed *= bucketWalkFactor;
        speed *= ActiveSpeedFactor;   // winding up a teleport, or holding the shield up

        // FOV widens while sprinting.
        if (playerCamera != null)
        {
            float targetFov = (baseFov + (sprinting ? sprintFovBoost : 0f)) * (ZoomHeld ? zoomFovFactor : 1f);
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFov, fovChangeSpeed * Time.deltaTime);
        }

        bool grounded = controller.isGrounded;
        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -2f; // keep the controller pressed to the ground

        if (grounded && jumpPressed && !Teleporting)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        verticalVelocity += gravity * (verticalVelocity < 0f ? fallGravityMultiplier : 1f) * Time.deltaTime;

        Vector3 horizontal = (transform.right * input.x + transform.forward * input.y) * speed;
        horizontal += pushVelocity;   // the Wolf's blow carries a Pig for a moment (no ragdoll, no damage)
        if (knockLeft.sqrMagnitude > 0.0001f)   // thrown out of a bush: a quick slide of a metre or so
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f), step = Mathf.Min(knockLeft.magnitude, knockSpeed * dt);
            Vector3 d = knockLeft.normalized * step; knockLeft -= d; horizontal += d / dt;
        }
        bool pushing = Time.time < pushTargetUntil;
        pushVelocity = Vector3.MoveTowards(pushVelocity, pushing ? pushTarget : Vector3.zero, (pushing ? pushRampPerSecond : pushDeceleration) * Time.deltaTime);
        Vector3 velocity = horizontal + Vector3.up * verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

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

    /// <summary>Smoothly applies the crouch pose to the collider, eye height and body mesh.</summary>
    /// <summary>The sprint stamina bar: a thin bar above the hotbar, only while it is not full (red while the sprint is locked after running empty).</summary>
    private void OnGUI()
    {
        GUI.depth = -20;
        if (!IsSpawned || !IsOwner || !enabled) return;
        DrawDown();
        if (character == null || character.HasChosen) DrawActiveSkills();
        if (stamina >= 0.999f) return;
        if (health != null && !health.IsAlive) return;
        if (character != null && !character.HasChosen) return;
        float scale = UiScale.Value;
        float w = 220f * scale, h = 7f * scale;
        var bar = new Rect((Screen.width - w) * 0.5f, Screen.height - 96f * scale, w, h);
        GUI.depth = -20;
        GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), Texture2D.whiteTexture);
        GUI.color = Time.time < staminaLockUntil ? new Color(0.9f, 0.3f, 0.25f) : new Color(0.45f, 0.85f, 1f);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * stamina, bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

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
            bodyVisual.localScale = modelBuilt ? Vector3.one * CurrentBodyScale : new Vector3(1f, factor, 1f);
            bodyVisual.localPosition = new Vector3(0f, modelBuilt ? standCenterY : standCenterY - drop, 0f);
        }
    }
}
