using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Wolf's slash attack. Separate from Health (it only calls Health.TakeDamage on the server) and
/// from WolfController (it only reads whether that controller is the active one).
///
/// Flow: the owning client presses Left Mouse (a fresh press, so holding the button does nothing and a
/// local cooldown applies) and asks the server to attack. The SERVER re-checks that this player is the Wolf
/// and that its own cooldown has passed, then tests a thin box in front of the Wolf with OverlapBox and
/// damages each player it finds exactly once (never the Wolf itself). Finally every peer shows the same box
/// as a brief visual cube. Damage is never decided on a client.
/// </summary>
[RequireComponent(typeof(WolfController))]
public class WolfAttack : NetworkBehaviour
{
    [Header("Damage")]
    [SerializeField] private int hitDamage = 25;   // a Pig (100 HP) dies from 4 hits
    [Tooltip("Seconds between attacks. Enforced on the server as well as on the client.")]
    [SerializeField] private float cooldown = 1f;

    [Header("Slash hitboxes: ONE attack made of three boxes (in front of the Wolf, follows its facing direction)")]
    [Tooltip("Width (x), LENGTH along the claw (y) and depth (z) of EACH of the three claw boxes, before tilting.")]
    [SerializeField] private Vector3 pieceSize = new Vector3(0.4f, 2.3f, 1.4f);
    [Tooltip("Sideways distance between neighbouring claw boxes.")]
    [SerializeField] private float pieceSpacing = 0.9f;
    [Tooltip("Each claw box is lower than its left neighbour by this much, so the three step down diagonally like claw marks.")]
    [SerializeField] private float pieceStaggerY = 0.25f;
    [Tooltip("Tilt of every claw (degrees around the forward axis); negative leans the top to the right, like the reference image.")]
    [SerializeField] private float pieceRollDegrees = -38f;
    [Header("Claw visual (the reference image, drawn where the boxes are)")]
    [SerializeField] private Texture2D clawTexture;
    [Tooltip("Scales the three hit boxes (width, length, spacing) so the area that hits matches the claw picture. 1 = the original size.")]
    [SerializeField] private float hitboxFactor = 0.6f;   // 0.75 x 0.8: the hit area shrank with the picture
    [Tooltip("Size of the claw-mark picture (50% of the old 3.3 x 3.3). The hit boxes follow it through hitboxFactor.")]
    [SerializeField] private Vector2 clawPictureSize = new Vector2(1.32f, 1.32f);   // 20% smaller than 1.65
    [Tooltip("Where the MIDDLE claw mark sits in the picture (0..1 from the bottom-left). The picture is shifted so this point lands exactly on the crosshair.")]
    [SerializeField] private Vector2 clawPivot = new Vector2(0.474f, 0.582f);   // the point of the picture that lands exactly on the crosshair; calibrated from the player's two red-dot screenshots (about 550 px per unit in x and 600 px per unit in y on a 500 px high window)
    [Tooltip("Distance from the Wolf's EYE to the middle of the claws, along the look direction (up, down or ahead). If something solid is closer, the claws land on it.")]
    [SerializeField] private float slashForward = 2f;   // 2 m (two default cubes), a sphere around the eye
    [Tooltip("When the claws land on a surface they stop this far in front of it.")]
    [SerializeField] private float slashSurfaceOffset = 0.08f;
    [Tooltip("Height of the slash's middle above the Wolf's feet.")]
    [SerializeField] private float slashHeightAboveFeet = 1.1f;
    [Tooltip("Time the claw marks take to be drawn from left to right.")]
    [SerializeField] private float clawRevealSeconds = 0.15f;
    [Tooltip("How long the finished claw marks stay before disappearing.")]
    [SerializeField] private float clawHoldSeconds = 0.1f;
    [Tooltip("Playback speed of the slash animation: 1 = original, 1.15 = 15% faster. The animation itself is unchanged.")]
    [SerializeField] private float slashSpeedMultiplier = 1.4375f;   // 1.15 x 1.25: another 25% faster than before

    [Header("Feel (never moves the Wolf)")]
    [Tooltip("A brief widening of the field of view at the start of the swing, in degrees (0 = off). Camera only, no effect on movement.")]
    [SerializeField] private float swingFovKick = 4f;
    [SerializeField] private float swingFovSeconds = 0.12f;
    [Tooltip("CLOSE ZONE: any Pig whose body is within this distance of the Wolf (and roughly in front) is hit, even if the claw boxes just miss it.")]
    [SerializeField] private float proximityRadius = 1.2f;
    [Tooltip("The close zone only counts targets within this angle of where you look (degrees, each side).")]
    [SerializeField] private float proximityHalfAngle = 80f;
    [Tooltip("On a hit the crosshair swells and turns blood red, then settles back over this many seconds.")]
    [SerializeField] private float hitMarkSeconds = 0.2f;
    [Tooltip("On a hit the camera look freezes for this long (a tiny hit-stop). Movement is never affected.")]
    [SerializeField] private float hitStopSeconds = 0.04f;
    [Tooltip("The camera shake when a slash hits (a Pig, a building piece or a squirrel): how far the camera moves (metres) and for how long.")]
    [SerializeField] private float hitShakeMagnitude = 0.1f;
    [SerializeField] private float hitShakeSeconds = 0.2f;

    [Header("Blow (slot 2): hold the left mouse button to fill the breath, release to blow")]
    [Tooltip("Seconds of holding that give the full breath.")]
    [SerializeField] private float blowChargeSeconds = 1.4f;
    [Tooltip("Shorter than this and nothing happens.")]
    [SerializeField] private float blowMinChargeSeconds = 0.35f;
    [SerializeField] private float blowCooldown = 3f;
    [Tooltip("How far a full breath reaches, metres (a short one reaches about half).")]
    [SerializeField] private float blowLengthMetres14 = 11.5f;   // slant length; the far circle stays 10.25 m ahead on the axis
    [Tooltip("Half of the opening angle of the cone: wider = a bigger area is covered (the length stays the same).")]
    [SerializeField] private float blowConeSpread7 = 27f;   // the far circle radius is 15% smaller: 5.2 m (was 6.14 m), tan 27 = 0.51
    [Tooltip("How long one blow lasts, seconds: it keeps pushing and hurting while it blows.")]
    [SerializeField] private float blowSustainSeconds = 3f;
    
    [SerializeField] private float blowPushMetresPerSecond = 0.8f;
    [Tooltip("Damage of a full breath to a Pig that stays in the cone for the whole blow (5 HP over 3 s, about 1.7 HP per second). It is the Wolf's tool against Pigs that throw stones from behind the fog.")]
    [SerializeField] private float blowTotalPigDamage = 5f;
    [Tooltip("Damage of a full breath to a building piece over the whole blow. Hay takes all of it, wood 40%, stone nothing.")]
    [SerializeField] private float blowTotalBuildingDamage = 30f;
    [SerializeField] private float blowWoodShare = 0.4f;
    [SerializeField] private float blowStoneShare = 0f;
    [SerializeField] private Color blowTintSoft = new Color(0.9f, 0.95f, 1f, 0.056f);   // 30% less opaque than before (0.08)

    [Header("Reach")]
    [Tooltip("Nothing farther than this from the Wolf's chest can be hit by the claws, whatever the boxes touch.")]
    [SerializeField] private float maxAttackRange = 3.2f;
    [Tooltip("The largest look-up / look-down angle the server accepts from a client.")]
    [SerializeField] private float maxPitchDegrees = 85f;
    [Tooltip("The attack is aimed from where the owner's own screen says the eye is (so it matches the cursor even while sprinting). The server accepts that only if it is within this many metres of where the server sees the Wolf; otherwise it uses its own position.")]
    [SerializeField] private float maxOriginError = 3f;
    [Tooltip("Extra reach (metres) the server allows for a Pig or squirrel that the Wolf's own screen says was hit: on the server they are a little ahead of what the Wolf sees (network delay). About a Pig's walking speed times 0.4 s.")]
    [SerializeField] private float lagForgiveness = 2f;

    [Tooltip("A slash may reach the server this much earlier than its cooldown allows (seconds).")]
    [SerializeField] private float attackJitterTolerance = 0.3f;
    [Tooltip("A squirrel that the crosshair points at is caught up to this far from the eye (metres). The eye is almost 3 m up, so this is about 2.5 m along the ground. PROVISIONAL.")]
    [SerializeField] private float squirrelAimReach = 3.8f;
    [Tooltip("How close to the crosshair line the middle of the squirrel has to be (metres).")]
    [SerializeField] private float squirrelAimRadius = 0.4f;

    private WolfController wolf;
    private Health ownHealth;
    private PlayerCharacter character;
    private CharacterController controller;
    private Material slashMaterial;
    private ResourceField resourceField;

    private float nextLocalAttackTime;      // owner-side cooldown
    private float serverNextAttack; // server-side cooldown for this Wolf: when the next slash is due

    private void Awake()
    {
        wolf = GetComponent<WolfController>();
        ownHealth = GetComponent<Health>();
        character = GetComponent<PlayerCharacter>();
        controller = GetComponent<CharacterController>();
    }

    public override void OnDestroy()
    {
        if (slashMaterial != null) Destroy(slashMaterial);
        base.OnDestroy(); // NetworkBehaviour's own cleanup must still run
    }

    private Hotbar hotbar;
    private IslandSystem islands;
    private IslandSystem Islands { get { if (islands == null) islands = FindAnyObjectByType<IslandSystem>(); return islands; } }

    private void Update()
    {
        if (IsServer) ServerBlowTick();
        // Only the owning client of a Wolf that is in play (character chosen, cursor locked / not paused).
        if (!IsSpawned || !IsOwner || !wolf.enabled) return;
        if (character != null && !character.HasChosen) return;
        UpdateBlowProbe(); UpdateRangeRings();   // F5 and F4 test views work whether or not the cursor is locked
        if (DevAutoSlash && !wolf.IsStunned && !wolf.IsCarrying && Time.time >= nextLocalAttackTime) Slash();   // also with the mouse free or the window in the background
        if (Cursor.lockState != CursorLockMode.Locked) return;

        var mouse = Mouse.current;
        if (mouse == null) return;
        if (hotbar == null) hotbar = GetComponent<Hotbar>();
        var offers = FindAnyObjectByType<SquirrelManager>();
        CheckBlowCancel();
        if (offers != null && offers.LocalOfferOpen) { blowCharging = false; return; }   // choosing a perk card
        if (wolf.IsStunned || wolf.IsCarrying) { blowCharging = false; return; }   // stunned: no attack
        if (hotbar != null && hotbar.BlowSelected) { HandleBlowInput(mouse); return; }
        blowCharging = false;
        if (hotbar != null && !hotbar.SlashSelected) return;   // the claws only work with the SLASH slot selected

        // wasPressedThisFrame: holding the button does not repeat the attack.
        if (mouse.leftButton.wasPressedThisFrame && Time.time >= nextLocalAttackTime) Slash();
    }

    /// <summary>DEV MODE test tool: the Wolf slashes by itself, as often as its cooldown allows (where it looks at that moment).</summary>
    public bool DevAutoSlash { get; set; }

    private void Slash()
    {
        nextLocalAttackTime = Time.time + cooldown;
        wolf.PunchFov(swingFovKick, swingFovSeconds);      // a quick camera "kick" into the swing; the Wolf itself is never pushed or slowed

        // The attack is aimed EXACTLY where this screen's cursor is: this player's own eye and look direction at the moment
        // of the click. The server only checks that they are plausible. So moving (even sprinting backwards) changes nothing.
        Vector3 eye = wolf.EyePosition, direction = wolf.LookDirection;
        ComputeSlash(eye, direction, out Vector3 center, out Quaternion rotation, out bool onSurface);
        ShowSlash(center, rotation, onSurface);            // shown at once on this screen; the server only tells the OTHER players
        ClientDetect(eye, center, rotation, out ulong[] claimedPigs, out ulong claimedSquirrel);   // what THIS screen says the claws touch
        if (claimedPigs.Length > 0 || claimedSquirrel != 0 || (Islands != null && Islands.SlashTarget(eye, direction, maxAttackRange) > -2)) { predictedHitAt = Time.time; ShowHitFeedback(); }   // feedback at once, without waiting for the server (the claim is sent below)
        AttackRpc(eye, direction, claimedPigs, claimedSquirrel);
    }

    // ------------------------------------------------------------------ owner: hit feedback

    private float hitMarkUntil;

    /// <summary>0..1: 1 right after a hit, falling to 0. The crosshair uses it to swell and turn blood red.</summary>
    public float HitPulse => Time.time < hitMarkUntil ? Mathf.Clamp01((hitMarkUntil - Time.time) / Mathf.Max(0.01f, hitMarkSeconds)) : 0f;

    /// <summary>1 right after a slash, falling to 0 when the next one is allowed (the crosshair shows it as a thin bar).</summary>
    public float SlashCooldown01 => cooldown > 0.01f ? Mathf.Clamp01((nextLocalAttackTime - Time.time) / cooldown) : 0f;
    private float predictedHitAt = -99f;

    [Rpc(SendTo.Owner)]
    private void HitConfirmRpc(bool slow)
    {
        // the marker, the hit-stop and the shake were already shown the moment of the click if this screen saw the claws touch something (PredictHit): only the slow waits for the server
        if (Time.time - predictedHitAt > 0.8f) ShowHitFeedback();
        if (wolf != null && slow) wolf.SlowDown();   // a landed hit on a Pig slows the Wolf for a moment, so the Pig can run
    }

    /// <summary>The hit marker (the crosshair swells and turns red), a tiny hit-stop and the camera shake, at once.</summary>
    private void ShowHitFeedback()
    {
        hitMarkUntil = Time.time + hitMarkSeconds;
        if (wolf != null) { wolf.FreezeLook(hitStopSeconds); wolf.Shake(hitShakeMagnitude, hitShakeSeconds); }
    }

    // ------------------------------------------------------------------ server

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void AttackRpc(Vector3 eye, Vector3 direction, ulong[] claimedPigs, ulong claimedSquirrel)
    {
        // Authority: a client can only ask. Anyone who is not the active Wolf, or who is still on cooldown, is ignored.
        if (!wolf.enabled || wolf.IsCarrying) return;
        if (character != null && !character.HasChosen) return;
        // A slash that the network delays must not make the NEXT one (sent in time) look too early: the times are kept as a schedule, so the average stays one per cooldown.
        if (Time.time < serverNextAttack - attackJitterTolerance) { Debug.Log("Slash refused: cooldown"); return; }
        serverNextAttack = Mathf.Max(serverNextAttack, Time.time) + cooldown;

        // Validate what the owner's screen says: a real direction, a camera-possible pitch, an eye near where the server sees the Wolf.
        Vector3 serverEye = AttackOrigin();
        if (!IsFinite(direction) || direction.sqrMagnitude < 0.25f) direction = transform.forward;
        direction.Normalize();
        float pitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
        if (Mathf.Abs(pitch) > maxPitchDegrees)
        {
            pitch = Mathf.Sign(pitch) * maxPitchDegrees;
            Vector3 flat = new Vector3(direction.x, 0f, direction.z); if (flat.sqrMagnitude < 1e-6f) flat = transform.forward;
            direction = (Quaternion.LookRotation(flat.normalized, Vector3.up) * Quaternion.Euler(-pitch, 0f, 0f)) * Vector3.forward;
        }
        eye = IsFinite(eye) ? serverEye + Vector3.ClampMagnitude(eye - serverEye, maxOriginError) : serverEye;   // too far: as far as allowed, not all the way back

        ComputeSlash(eye, direction, out Vector3 center, out Quaternion rotation, out bool onSurface);
        Vector3 origin = eye;
        Vector3 lookDirection = direction;

        // The building piece that can be hit is the one UNDER THE CURSOR (the first solid thing on the look line), never
        // just any piece the boxes happen to touch: so a roof above the wall you are looking at is not hit by mistake.
        BuildingPiece aimedPiece = null;
        var aimed = FirstSolidCollider(origin, rotation * Vector3.forward, maxAttackRange);
        if (aimed != null) aimedPiece = aimed.GetComponentInParent<BuildingPiece>();

        Physics.SyncTransforms(); // make sure remote players' colliders are where their transforms are

        // All three boxes are tested in this one call, and share ONE "already hit" set: a player touched by
        // two or three of the boxes is still damaged exactly once for this attack.
        var alreadyHit = new HashSet<Health>();
        bool hitSomething = false, hitPlayer = false, parried = false;

        // One place decides whether a player can be hit and applies the damage, so the claw boxes and the close zone share
        // the same rules and the same "already hit" set.
        bool TryDamagePlayer(Health target, Collider col, bool claimed = false)
        {
            if (target == null || target == ownHealth || alreadyHit.Contains(target)) return false;
            if (!target.IsAlive) return false;                                  // a dead Pig is not a target: no damage, no hit marker
            if (target.TryGetComponent(out PlayerCharacter targetCharacter) && !targetCharacter.HasChosen) return false;   // not in the game yet
            if (claimed ? !ClaimPlausible(target.gameObject, origin) : !Reachable(col, origin, target.gameObject)) return false;   // too far, or behind a tree / wall
            alreadyHit.Add(target);
            int slash = PerkedDamage();
            if (target.TryGetComponent(out FirstPersonController guard)) { slash = guard.ServerShieldSlash(slash, wolf, out bool blocked); if (blocked) { parried = true; return false; } }   // the stone shield
            int dealt = target.TakeDamage(slash, DeathCause.Wolf);
            if (dealt > 0 && (target.IsAlive || target.IsDown) && target.TryGetComponent(out FirstPersonController hidingPig) && hidingPig.IsHiding)   // a Pig hit in a bush is thrown out of it, away from the blow
                hidingPig.ServerKnockOutOfBush(target.transform.position - transform.position, 1f);
            if (dealt > 0) hitPlayer = true;
            if (dealt > 0 && target.TryGetComponent(out FirstPersonController carrier)) carrier.ServerSpillBucket();
            // The Wolf ate a Pig: that (and only that) restores one Hunger segment.
            if (dealt > 0 && !target.IsAlive && !target.IsDown && TryGetComponent(out Hunger ownHunger)) ownHunger.ServerFeedWolf();
            return dealt > 0;
        }

        // a Pig inside the hay pile under the cursor is hit instead of the pile
        var inHay = FirstPersonController.PigIn(aimedPiece);
        if (inHay != null && inHay.TryGetComponent(out Health inHayHealth) && TryDamagePlayer(inHayHealth, null, true)) hitSomething = true;

        // Buildings: the three boxes together may damage at most ONE building piece (the closest one they touch).
        BuildingPiece closestPiece = null;
        float closestPieceDistance = float.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            GetPiece(i, center, rotation, out Vector3 piecePos, out Quaternion pieceRot);
            var colliders = Physics.OverlapBox(piecePos, HitboxSize * 0.5f, pieceRot, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in colliders)
            {
                var building = col.GetComponentInParent<BuildingPiece>();
                if (building != null)
                {
                    if (building != aimedPiece) continue;                            // not the piece under the cursor
                    if (!Reachable(col, origin, building.gameObject)) continue;      // too far, or something solid in between
                    float distance = Vector3.Distance(col.ClosestPoint(origin), origin);
                    if (distance < closestPieceDistance) { closestPieceDistance = distance; closestPiece = building; }
                    continue;
                }

                if (TryDamagePlayer(col.GetComponentInParent<Health>(), col)) hitSomething = true;
            }
        }

        // CLOSE ZONE: a Pig right next to the Wolf, in front of it, is hit even if the claw boxes miss it (it is easy to miss
        // something at your feet when the claws are placed along the look line from the eye).
        Vector3 body = transform.position + controller.center + (origin - serverEye);   // the same shift as the eye, so the zone matches what the owner sees
        foreach (var col in Physics.OverlapSphere(body, proximityRadius + controller.radius + 1f, ~0, QueryTriggerInteraction.Ignore))
        {
            var target = col.GetComponentInParent<Health>();
            if (target == null || target == ownHealth) continue;
            Vector3 nearest = col.ClosestPoint(body);
            if (Vector3.Distance(nearest, body) > proximityRadius) continue;
            if (Vector3.Angle(lookDirection, nearest - origin) > proximityHalfAngle) continue;
            if (TryDamagePlayer(target, col)) hitSomething = true;
        }

        // WHAT THE WOLF'S SCREEN SAW: a Pig that runs is shown to the Wolf a little in the past (network delay + smoothing), so by the time
        // the attack reaches the server the Pig has moved on and the claws "miss" something the player clearly hit. The owner's screen
        // therefore says which Pigs it touched, and the server accepts that when it is plausible (alive, in the game, close enough
        // to the Wolf, allowing for lagForgiveness). The server's own test above still counts too. A claim does not check for walls.
        if (claimedPigs != null && NetworkManager != null)
            for (int i = 0; i < Mathf.Min(claimedPigs.Length, 3); i++)
                if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(claimedPigs[i], out var claimedObject)
                    && claimedObject.TryGetComponent(out Health claimedHealth) && TryDamagePlayer(claimedHealth, null, true)) hitSomething = true;

        // SQUIRRELS: caught only by a slash (never just by walking into them): any squirrel inside one of the three claw boxes
        var squirrelManager = FindAnyObjectByType<SquirrelManager>();
        if (squirrelManager != null)
        {
            Squirrel nearestSquirrel = null; float nearestSquirrelDistance = float.MaxValue;   // one slash catches only the squirrel nearest to where it lands
            foreach (var squirrel in FindObjectsByType<Squirrel>())
            {
                if (squirrel == null || !squirrel.IsSpawned || squirrel.Caught) continue;
                Vector3 sp = squirrel.transform.position + Vector3.up * 0.2f;
                if (Vector3.Distance(sp, origin) > maxAttackRange) continue;
                for (int i = 0; i < 3; i++)
                {
                    GetPiece(i, center, rotation, out Vector3 pp, out Quaternion pr);
                    Vector3 local = Quaternion.Inverse(pr) * (sp - pp); Vector3 half = HitboxSize * 0.5f + Vector3.one * 0.25f;
                    if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z)
                    {
                        float dist = Vector3.Distance(sp, center);
                        if (dist < nearestSquirrelDistance) { nearestSquirrelDistance = dist; nearestSquirrel = squirrel; }
                        break;
                    }
                }
            }
            if (nearestSquirrel == null && claimedSquirrel != 0 && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(claimedSquirrel, out var claimedSquirrelObject)
                && claimedSquirrelObject.TryGetComponent(out Squirrel claimedSq) && claimedSq.IsSpawned && !claimedSq.Caught
                && Vector3.Distance(claimedSq.transform.position + Vector3.up * 0.2f, origin) <= maxAttackRange + lagForgiveness)
                nearestSquirrel = claimedSq;   // the Wolf's screen says this squirrel was in the claws
            if (nearestSquirrel != null) { squirrelManager.ServerEaten(nearestSquirrel); wolf.ServerCancelTurbo(); hitSomething = true; }   // a squirrel is a hit too: the hit marker and the shake   // a squirrel caught in the turbo sprint stops it
        }

        if (Islands != null && Islands.ServerSlash(origin, lookDirection, maxAttackRange, PerkedDamage())) hitSomething = true;   // the old tree and its roots (the Wolf's island)

        if (!hitPlayer && !parried) { var trap = TrapAhead(origin, lookDirection); if (trap != null) { closestPiece = null; trap.ServerRemove(); hitSomething = true; } }   // a trap lies too low for the claws: looking at it is enough
        if (closestPiece != null && !hitPlayer && !parried)   // one thing per hit: if a Pig was hit, the wall is not
        {
            var squirrels = FindAnyObjectByType<SquirrelManager>();   // the squirrel buff adds damage against buildings only
            int pieceDamage = squirrels != null ? Mathf.RoundToInt(PerkedDamage() * squirrels.BuildingDamageMultiplier) : PerkedDamage();
            if (Islands != null && closestPiece.PieceMaterial == BuildCatalog.PartMaterial.Wood) pieceDamage = Mathf.RoundToInt(pieceDamage * Islands.WoodDamageMultiplier);   // the old tree was hurt today
            if (closestPiece.ServerDamage(pieceDamage) > 0) hitSomething = true;
        }   // the same damage as against a Pig

        ShowSlashRpc(center, rotation, onSurface);   // every player EXCEPT the owner (who already saw it instantly)
        if (hitSomething) HitConfirmRpc(hitPlayer);         // only the Wolf's owner sees the hit feedback
    }

    /// <summary>The trap on the ground where the Wolf looks, within the reach of a slash (or null).</summary>
    private BuildingPiece TrapAhead(Vector3 eye, Vector3 look)
    {
        BuildingPiece best = null; float bestAngle = 22f;
        foreach (var p in FindObjectsByType<BuildingPiece>())
        {
            if (!p.IsSpawned || p.Kind != BuildCatalog.PieceKind.Trap || p.TrapSprung) continue;
            var to = p.transform.position - eye; if (new Vector2(to.x, to.z).magnitude > maxAttackRange) continue;
            float angle = Vector3.Angle(look, to); if (angle < bestAngle) { bestAngle = angle; best = p; }
        }
        return best;
    }

    /// <summary>Server: is a Pig that the Wolf's screen says was hit close enough? Its body (at the server's position) must be within the normal reach plus lagForgiveness.</summary>
    private bool ClaimPlausible(GameObject target, Vector3 origin)
    {
        var col = target.GetComponentInChildren<Collider>();
        Vector3 point = col != null ? col.ClosestPoint(origin) : target.transform.position;
        return Vector3.Distance(point, origin) <= maxAttackRange + lagForgiveness;
    }

    /// <summary>
    /// Owner: which Pigs and which squirrel do the claws touch on THIS screen (what the player sees)? Same boxes, close zone and
    /// line-of-sight rules as the server's own test, but nothing is damaged here: the result is only sent as a claim.
    /// </summary>
    private void ClientDetect(Vector3 origin, Vector3 center, Quaternion rotation, out ulong[] pigIds, out ulong squirrelId)
    {
        var pigs = new List<ulong>(3);
        squirrelId = 0;
        Physics.SyncTransforms();
        void Consider(Health target, Collider col)
        {
            if (target == null || target == ownHealth || !target.IsAlive || !target.IsSpawned || pigs.Contains(target.NetworkObjectId)) return;
            if (target.TryGetComponent(out PlayerCharacter pc) && !pc.HasChosen) return;
            if (!Reachable(col, origin, target.gameObject)) return;
            pigs.Add(target.NetworkObjectId);
        }
        for (int i = 0; i < 3; i++)
        {
            GetPiece(i, center, rotation, out Vector3 piecePos, out Quaternion pieceRot);
            foreach (var col in Physics.OverlapBox(piecePos, HitboxSize * 0.5f, pieceRot, ~0, QueryTriggerInteraction.Ignore))
                if (col.GetComponentInParent<BuildingPiece>() == null) Consider(col.GetComponentInParent<Health>(), col);
        }
        Vector3 body = transform.position + controller.center;
        foreach (var col in Physics.OverlapSphere(body, proximityRadius + controller.radius + 1f, ~0, QueryTriggerInteraction.Ignore))
        {
            var target = col.GetComponentInParent<Health>();
            if (target == null || target == ownHealth) continue;
            Vector3 nearest = col.ClosestPoint(body);
            if (Vector3.Distance(nearest, body) > proximityRadius) continue;
            if (Vector3.Angle(rotation * Vector3.forward, nearest - origin) > proximityHalfAngle) continue;
            Consider(target, col);
        }
        // What the crosshair is ON counts too, even if only a part of the Pig shows behind a beam or a trunk
        Vector3 look = rotation * Vector3.forward;
        var pointed = FirstSolidCollider(origin, look, maxAttackRange);
        if (pointed != null)
        {
            var inHay = FirstPersonController.PigIn(pointed.GetComponentInParent<BuildingPiece>()); var target = inHay != null ? inHay.GetComponent<Health>() : pointed.GetComponentInParent<Health>();
            if (target != null && target != ownHealth && target.IsAlive && target.IsSpawned && !pigs.Contains(target.NetworkObjectId)
                && (!target.TryGetComponent(out PlayerCharacter pc) || pc.HasChosen)) pigs.Add(target.NetworkObjectId);
        }
        float bestDistance = float.MaxValue;
        foreach (var squirrel in FindObjectsByType<Squirrel>())
        {
            if (squirrel == null || !squirrel.IsSpawned || squirrel.Caught) continue;
            Vector3 sp = squirrel.transform.position + Vector3.up * 0.2f;
            if (Vector3.Distance(sp, origin) > maxAttackRange) continue;
            for (int i = 0; i < 3; i++)
            {
                GetPiece(i, center, rotation, out Vector3 pp, out Quaternion pr);
                Vector3 local = Quaternion.Inverse(pr) * (sp - pp); Vector3 half = HitboxSize * 0.5f + Vector3.one * 0.25f;
                if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z)
                {
                    float dist = Vector3.Distance(sp, center);
                    if (dist < bestDistance) { bestDistance = dist; squirrelId = squirrel.NetworkObjectId; }
                    break;
                }
            }
        }
        if (squirrelId == 0)   // none in the claws: the one under the crosshair, if nothing solid is in front of it
        {
            float clear = squirrelAimReach; if (FirstSolidAlong(origin, look, squirrelAimReach, out float solid)) clear = solid + squirrelAimRadius;
            float nearest = float.MaxValue;
            foreach (var squirrel in FindObjectsByType<Squirrel>())
            {
                if (squirrel == null || !squirrel.IsSpawned || squirrel.Caught) continue;
                Vector3 to = squirrel.transform.position + Vector3.up * 0.3f - origin; float along = Vector3.Dot(to, look);
                if (along <= 0f || along > clear || along >= nearest || (to - look * along).magnitude > squirrelAimRadius) continue;
                nearest = along; squirrelId = squirrel.NetworkObjectId;
            }
        }
        pigIds = pigs.ToArray();
    }

    private static bool IsFinite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

    // ------------------------------------------------------------------ read-only info for the F3 debug view
    // The debug view draws the boxes with the SAME functions the real attack uses (GetSlashBox / GetPiece / pieceSize);
    // nothing here is a copy of the hitbox geometry.

    public int Damage => hitDamage;

    // ------------------------------------------------------------------ F4: spheres around the Wolf that show the slash range (testing)
    private LineRenderer[] rangeRings;   // 2 spheres x 3 rings
    private Material rangeMaterial;
    private const int RingPoints = 64;

    /// <summary>Radius of the slash sphere: the claws are placed slashForward from the eye, so everything the three boxes can touch is within this distance of the eye.</summary>
    public float SlashSphereRadius()
    {
        Vector3 eye = AttackOrigin(); Vector3 direction = transform.forward; Quaternion rotation = Quaternion.LookRotation(direction, Vector3.up);
        Vector3 center = eye + direction * slashForward; float reach = slashForward; Vector3 half = HitboxSize * 0.5f;
        for (int i = 0; i < 3; i++)
        {
            GetPiece(i, center, rotation, out Vector3 pos, out Quaternion rot);
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = pos + rot * new Vector3((c & 1) == 0 ? -half.x : half.x, (c & 2) == 0 ? -half.y : half.y, (c & 4) == 0 ? -half.z : half.z);
                reach = Mathf.Max(reach, Vector3.Distance(corner, eye));
            }
        }
        return reach;
    }

    private void UpdateRangeRings()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.f4Key.wasPressedThisFrame)
        {
            if (rangeRings != null) { foreach (var r in rangeRings) if (r != null) Destroy(r.gameObject); rangeRings = null; }
            else
            {
                if (rangeMaterial == null) { var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader != null) rangeMaterial = new Material(shader); }
                rangeRings = new LineRenderer[6];
                Color[] colours = { new Color(1f, 0.25f, 0.2f, 1f), new Color(1f, 0.9f, 0.2f, 1f) };   // red: the claws; yellow: the close zone
                for (int k = 0; k < 6; k++)
                {
                    var go = new GameObject(k < 3 ? "SlashRangeSphere" : "SlashCloseSphere");
                    var lr = go.AddComponent<LineRenderer>();
                    lr.loop = true; lr.positionCount = RingPoints; lr.widthMultiplier = 0.05f; lr.useWorldSpace = true;
                    lr.sharedMaterial = rangeMaterial; lr.startColor = lr.endColor = colours[k / 3];
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                    rangeRings[k] = lr;
                }
            }
        }
        if (rangeRings == null) return;
        // red sphere: around the eye (the claws swing from there); yellow sphere: the close zone around the body
        Vector3[] centres = { AttackOrigin(), transform.position };
        float[] radii = { SlashSphereRadius(), proximityRadius };
        for (int k = 0; k < 6; k++)
        {
            int sphere = k / 3, axis = k % 3;   // axis 0: flat ring, 1 and 2: the two upright rings
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints, c = Mathf.Cos(a) * radii[sphere], s = Mathf.Sin(a) * radii[sphere];
                Vector3 offset = axis == 0 ? new Vector3(c, 0f, s) : axis == 1 ? new Vector3(c, s, 0f) : new Vector3(0f, s, c);
                if (rangeRings[k] != null) rangeRings[k].SetPosition(i, centres[sphere] + offset);
            }
        }
    }

    // ------------------------------------------------------------------ F5: a test cone that shows the size of the blow (testing)
    private BlowCone probeCone;
    /// <summary>True while the F5 test cone is shown.</summary>
    public bool BlowProbeOn => probeCone != null;
    private void UpdateBlowProbe()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.f5Key.wasPressedThisFrame)
        {
            if (probeCone != null) { Destroy(probeCone.gameObject); probeCone = null; }
            else probeCone = BlowCone.SpawnProbe(wolf.EyePosition, wolf.LookDirection, blowLengthMetres14, blowConeSpread7, new Color(1f, 0.85f, 0.2f, 0.28f), wolf);
        }
    }

    // ------------------------------------------------------------------ the blow (slot 2)

    private bool blowCharging;
    /// <summary>True while the Wolf is filling the breath bar (it then walks at a tenth of its speed).</summary>
    public bool IsChargingBlow => blowCharging;
    private float blowActiveUntilOwner;
    /// <summary>True while the breath is blowing (the Wolf stands still then).</summary>
    public bool IsBlowing => Time.time < blowActiveUntilOwner;
    private float blowChargeTime, nextLocalBlow, lastServerBlow = -99f;
    /// <summary>Seconds until the next blow can be made (owner).</summary>
    public float BlowCooldownLeft => Mathf.Max(0f, nextLocalBlow - Time.time);

    private float blowStartedOwner;

    /// <summary>Owner: a NEW press of a movement key (or jump) while blowing stops the breath, so the Wolf can get out of the way. A key still held from the charge does not count.</summary>
    private void CheckBlowCancel()
    {
        var kb = Keyboard.current;
        if (kb == null || !IsBlowing || Time.time - blowStartedOwner < 0.15f) return;
        if (!(kb.wKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) return;
        StopBlowing();
    }

    /// <summary>Owner: ends the running breath now; the normal cooldown starts from here.</summary>
    public void StopBlowing()
    {
        if (!IsOwner || !IsBlowing) return;
        blowActiveUntilOwner = 0f; nextLocalBlow = Time.time + blowCooldown;
        foreach (var cone in FindObjectsByType<BlowCone>()) if (cone.Follows(wolf)) cone.StopNow();   // at once on this screen
        StopBlowRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void StopBlowRpc() { if (Time.time < blowEnd) ServerCancelBlow(); }

    private void HandleBlowInput(Mouse mouse)
    {
        if (Time.time < nextLocalBlow || wolf.IsStunned || wolf.IsSuper) { blowCharging = false; return; }   // not while stunned or in the super sprint
        if (!blowCharging)
        {
            if (mouse.leftButton.wasPressedThisFrame) { blowCharging = true; blowChargeTime = 0f; }
            return;
        }
        // hold to fill the bar; it stays full until YOU let go (nothing is released by itself)
        blowChargeTime = Mathf.Min(blowChargeSeconds, blowChargeTime + Time.deltaTime);
        if (mouse.leftButton.isPressed) return;
        blowCharging = false;
        if (blowChargeTime < blowChargeSeconds - 0.01f) return;   // only a FULL cast blows: letting go early blows nothing
        nextLocalBlow = Time.time + blowSustainSeconds + blowCooldown;
        blowActiveUntilOwner = Time.time + blowSustainSeconds;
        blowStartedOwner = Time.time;
        BlowRpc(wolf.EyePosition, wolf.LookDirection, Mathf.Clamp01(blowChargeTime / blowChargeSeconds));
    }

    // the blow lasts blowSustainSeconds: the server applies it in small steps while it blows
    private float blowEnd, blowNextTick, blowLengthMetresNow, blowChargeNow;
    private Vector3 blowMouth, blowDirection;
    private readonly Dictionary<BuildingPiece, float> blowCarry = new Dictionary<BuildingPiece, float>();
    private readonly Dictionary<Health, float> blowPigCarry = new Dictionary<Health, float>();
    private float blowPrevTick;

    /// <summary>Server: a stone hit the Wolf while it was filling or blowing its breath: the breath stops and the cooldown starts.</summary>
    public void ServerCancelBlow()
    {
        if (!IsServer) return;
        if (Time.time < blowEnd) { blowEnd = 0f; blowCarry.Clear(); blowPigCarry.Clear(); lastServerBlow = Time.time; }
        CancelBlowRpc();
    }

    [Rpc(SendTo.Everyone)]
    private void CancelBlowRpc()
    {
        foreach (var cone in FindObjectsByType<BlowCone>()) if (cone.Follows(wolf)) cone.StopNow();
        if (IsOwner && (blowCharging || IsBlowing)) { blowCharging = false; blowActiveUntilOwner = 0f; nextLocalBlow = Time.time + blowCooldown; }
    }

    private void ServerBlowTick()
    {
        if (Time.time >= blowEnd + 0.15f) { if (blowCarry.Count > 0) blowCarry.Clear(); blowPigCarry.Clear(); return; }   // one last step after the end closes the final interval
        if (Time.time < blowNextTick) return;
        float step = 0.1f; blowNextTick = Time.time + step;
        float charge = blowChargeNow, range = blowLengthMetresNow;
        // the breath follows where the Wolf looks (its synchronised yaw and pitch), for the whole blow
        Vector3 direction = wolf.SyncedLookDirection; Vector3 mouth = MouthFrom(wolf.EyePosition, direction);
        // the damage follows the REAL time of the blow (never more than blowSustainSeconds), so a full blow always gives the full total
        float tickFrom = Mathf.Min(blowPrevTick, blowEnd), tickTo = Mathf.Min(Time.time, blowEnd);
        float dt = Mathf.Max(0f, tickTo - tickFrom); blowPrevTick = Time.time;
        float share01 = dt / Mathf.Max(0.1f, blowSustainSeconds);
        Physics.SyncTransforms();

        var bushesForBlow = FindAnyObjectByType<BushField>();
        // PIGS in the cone (and not behind something solid): pushed away, nothing else (no damage, no ragdoll)
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p == null || p == NetworkObject || !p.TryGetComponent(out FirstPersonController pig) || !pig.enabled) continue;
            if (p.TryGetComponent(out Health h) && !h.IsAlive) continue;
            if (p.TryGetComponent(out PlayerCharacter pc) && !pc.HasChosen) continue;
            Vector3 chest = p.transform.position + Vector3.up * 0.2f;   // the transform is the middle of the body (about 1.1 m above the feet)
            if (pig.IsHiding && bushesForBlow != null && pig.HiddenBush >= 0 && pig.HiddenBush < bushesForBlow.BushCount) { var bc = bushesForBlow.Centres[pig.HiddenBush]; chest = new Vector3(bc.x, p.transform.position.y, bc.y); }   // a hidden Pig counts where its bush is
            Vector3 to = chest - mouth; float distance = to.magnitude;
            if (distance > range || distance < 0.05f || Vector3.Angle(direction, to) > blowConeSpread7) continue;
            if (Physics.Raycast(mouth, to / distance, out RaycastHit block, distance, ~0, QueryTriggerInteraction.Ignore) && block.collider.GetComponentInParent<FirstPersonController>() != pig && (!pig.InPile || block.collider.GetComponentInParent<BuildingPiece>() != pig.HiddenPile)) continue;
            Vector3 away = new Vector3(to.x, 0f, to.z); if (away.sqrMagnitude < 0.01f) away = new Vector3(direction.x, 0f, direction.z);
            if (pig.IsHiding)   // a Pig in a bush is thrown out and the bush is blown away
            {
                int bush = pig.HiddenBush;
                pig.ServerForceLeaveBush(away);
                var blown = FindAnyObjectByType<DemolishedProps>();
                if (blown != null && bush >= 0) blown.ServerRemoveBush(bush);
            }
            float strength = Mathf.Lerp(0.5f, 1f, charge) * Mathf.Lerp(1f, 0.55f, distance / range);
            pig.ServerPushTarget(away.normalized * blowPushMetresPerSecond * strength);   // a gentle, gradual drift away from the Wolf
            if (p.TryGetComponent(out Health pigHealth))   // and it hurts a little: the total over the whole blow, in small parts (a stone thrower behind the fog has no safe place)
            {
                blowPigCarry.TryGetValue(pigHealth, out float pigCarry);
                pigCarry += blowTotalPigDamage * Mathf.Lerp(0.5f, 1f, charge) * share01;
                int pigWhole = Mathf.FloorToInt(pigCarry + 0.001f);
                if (pigWhole > 0)
                {
                    pigCarry -= pigWhole;
                    int dealtByBreath = pigHealth.TakeDamage(pigWhole, DeathCause.Wolf);
                    if (dealtByBreath > 0 && !pigHealth.IsAlive && !pigHealth.IsDown && TryGetComponent(out Hunger wolfHunger)) wolfHunger.ServerFeedWolf();   // a Pig that dies of the breath feeds the Wolf too
                }
                blowPigCarry[pigHealth] = pigCarry;
            }
        }

        // BUSHES: every empty bush inside the cone (and not behind something solid) is blown away too, so it cannot hide a Pig any more.
        // A bush with a Pig in it was already handled above (the Pig is thrown out and the bush goes with it).
        if (bushesForBlow != null)
        {
            var blownProps = FindAnyObjectByType<DemolishedProps>();
            for (int b = 0; b < bushesForBlow.BushCount && blownProps != null; b++)
            {
                if (bushesForBlow.IsRemoved(b)) continue;
                Vector2 bc2 = bushesForBlow.Centres[b];
                if (Mathf.Abs(bc2.x - mouth.x) > range || Mathf.Abs(bc2.y - mouth.z) > range) continue;   // cheap test first
                Vector3 target = new Vector3(bc2.x, 0.6f, bc2.y); Vector3 toBush = target - mouth; float dBush = toBush.magnitude;
                if (dBush > range || dBush < 0.05f || Vector3.Angle(direction, toBush) > blowConeSpread7) continue;
                if (Physics.Raycast(mouth, toBush / dBush, out RaycastHit blockBush, Mathf.Max(0f, dBush - 0.4f), ~0, QueryTriggerInteraction.Ignore) && !blockBush.collider.transform.IsChildOf(transform)) continue;
                if (bushesForBlow.IsOccupied(b)) continue;   // last, because it is the slow test (a Pig inside was handled above)
                blownProps.ServerRemoveBush(b);
            }
        }

        var greatFire = FindAnyObjectByType<GreatFire>();   // the fire on the Wolf's second island
        if (greatFire != null) greatFire.ServerBlowPits(mouth, direction, range, blowConeSpread7, dt);
        if (greatFire != null) greatFire.ServerBlown(mouth, direction, range, blowConeSpread7, share01 * Mathf.Lerp(0.5f, 1f, charge));

        // BUILDINGS: a grid of rays through the cone; the first piece each ray meets takes its share of the damage in this step
        var hit = new HashSet<BuildingPiece>();
        var basis = Quaternion.LookRotation(direction);
        for (int yi = -2; yi <= 2; yi++)
            for (int pi = -2; pi <= 2; pi++)
            {
                Vector3 ray = basis * Quaternion.Euler(pi * blowConeSpread7 * 0.45f, yi * blowConeSpread7 * 0.45f, 0f) * Vector3.forward;
                if (!Physics.Raycast(mouth, ray, out RaycastHit h2, range, ~0, QueryTriggerInteraction.Ignore)) continue;
                var piece = h2.collider.GetComponentInParent<BuildingPiece>();
                if (piece != null) hit.Add(piece);
            }
        foreach (var low in FindObjectsByType<BuildingPiece>())   // traps and hay piles are small and low: the rays pass over them
        {
            if (!low.IsSpawned || low.Collapsing || hit.Contains(low) || (low.Kind != BuildCatalog.PieceKind.Trap && low.Kind != BuildCatalog.PieceKind.HayPile)) continue;
            var to = low.transform.position + Vector3.up * (low.Kind == BuildCatalog.PieceKind.Trap ? 0.15f : 0.7f) - mouth; float far = to.magnitude;
            if (far > range || far < 0.05f || Vector3.Angle(direction, to) > blowConeSpread7) continue;
            if (Physics.Raycast(mouth, to / far, out RaycastHit inWay, Mathf.Max(0f, far - 0.3f), ~0, QueryTriggerInteraction.Ignore) && inWay.collider.GetComponentInParent<BuildingPiece>() != low && !inWay.collider.transform.IsChildOf(transform)) continue;
            hit.Add(low);
        }
        foreach (var piece in hit)
        {
            float share = piece.PieceMaterial == BuildCatalog.PartMaterial.Hay ? 1f : piece.PieceMaterial == BuildCatalog.PartMaterial.Wood ? blowWoodShare : blowStoneShare;
            if (Islands != null && piece.PieceMaterial == BuildCatalog.PartMaterial.Wood) share *= Islands.WoodDamageMultiplier;
            blowCarry.TryGetValue(piece, out float carry);
            carry += blowTotalBuildingDamage * Mathf.Lerp(0.5f, 1f, charge) * share * share01;   // the total over the whole blow, in small parts
            int whole = Mathf.FloorToInt(carry);
            if (whole > 0) { piece.ServerDamage(whole, true); carry -= whole; }   // quiet: no white flash on every step of the breath
            blowCarry[piece] = carry;
        }
    }

    private Vector3 MouthFrom(Vector3 eye, Vector3 direction) => eye + direction * 0.3f + Vector3.down * 0.3f;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void BlowRpc(Vector3 eye, Vector3 direction, float charge)
    {
        if (!wolf.enabled || wolf.IsCarrying || (character != null && !character.HasChosen)) return;
        if (Time.time - lastServerBlow < blowCooldown - 0.3f) return;
        if (!IsFinite(direction) || !IsFinite(eye) || direction.sqrMagnitude < 0.25f) return;
        lastServerBlow = Time.time;
        direction.Normalize(); charge = Mathf.Clamp01(charge);
        if ((eye - AttackOrigin()).magnitude > maxOriginError) eye = AttackOrigin();
        blowMouth = MouthFrom(eye, direction); blowDirection = direction; blowChargeNow = charge;
        blowLengthMetresNow = Mathf.Lerp(blowLengthMetres14 * 0.5f, blowLengthMetres14, charge);
        blowEnd = Time.time + blowSustainSeconds; blowNextTick = Time.time; blowPrevTick = Time.time; blowCarry.Clear(); blowPigCarry.Clear();
        ShowBlowRpc(blowMouth, direction, blowLengthMetresNow);
    }

    [Rpc(SendTo.Everyone)]
    private void ShowBlowRpc(Vector3 mouth, Vector3 direction, float range)
    {
        BlowCone.Spawn(mouth, direction, range, blowConeSpread7, blowSustainSeconds + 0.3f, blowTintSoft, wolf);   // the cone turns with the Wolf
    }

    private GUIStyle blowHint;

    private void OnGUI()
    {
        if (LobbyHud.Waiting) return;
        if (!IsSpawned || !IsOwner || (!blowCharging && !IsBlowing)) return;
        float scale = UiScale.Value;
        if (!blowCharging)   // blowing: say how to get out of it
        {
            if (blowHint == null) { blowHint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold }; blowHint.normal.textColor = new Color(0.8f, 0.93f, 1f); blowHint.hover.textColor = blowHint.active.textColor = blowHint.normal.textColor; }
            blowHint.fontSize = Mathf.RoundToInt(16f * scale);
            GUI.Label(new Rect(0f, Screen.height - 158f * scale, Screen.width, 26f * scale), "MOVE TO STOP BLOWING", blowHint);
            return;
        }
        GUI.depth = -12;
        float w = 260f * scale, h = 12f * scale;
        var rect = new Rect((Screen.width - w) * 0.5f, Screen.height - 150f * scale, w, h);
        float fill = Mathf.Clamp01(blowChargeTime / blowChargeSeconds);
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), Texture2D.whiteTexture);
        GUI.color = blowChargeTime < blowMinChargeSeconds ? new Color(0.6f, 0.6f, 0.65f) : new Color(0.75f, 0.9f, 1f);
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * fill, rect.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    /// <summary>The hit damage with the Wolf's picked perks applied (server).</summary>
    private int PerkedDamage()
    {
        var squirrels = FindAnyObjectByType<SquirrelManager>();
        return Mathf.RoundToInt(hitDamage * (squirrels != null ? squirrels.PerkDamageMultiplier : 1f));
    }
    public float Cooldown => cooldown;
    // The three boxes are scaled (width, length and the spacing between them) by hitboxFactor so the area that hits matches
    // the claw picture; the depth towards the target is not scaled.
    public Vector3 HitboxSize => new Vector3(pieceSize.x * hitboxFactor, pieceSize.y * hitboxFactor, pieceSize.z);
    public float PieceSpacing => pieceSpacing * hitboxFactor;
    public float PieceStagger => pieceStaggerY * hitboxFactor;
    public float PieceRoll => pieceRollDegrees;
    public float SlashForward => slashForward;
    public float SlashHeight => slashHeightAboveFeet;

    public float MaxAttackRange => maxAttackRange;
    public float ProximityRadius => proximityRadius;

    /// <summary>The three boxes as they would be if the Wolf attacked right now (the owner's own look pitch; others: level).</summary>
    public void GetCurrentBoxes(Vector3[] centers, Quaternion[] rotations)
    {
        Vector3 eye = AttackOrigin();
        Vector3 direction = IsOwner && wolf != null ? wolf.LookDirection : transform.forward;
        ComputeSlash(eye, direction, out Vector3 center, out Quaternion rotation, out _);
        for (int i = 0; i < 3; i++) GetPiece(i, center, rotation, out centers[i], out rotations[i]);
    }

    /// <summary>The three boxes of the most recent attack (exactly what the server tested). LastAttackTime is -1 if none yet.</summary>
    public void GetLastAttackBoxes(Vector3[] centers, Quaternion[] rotations)
    {
        for (int i = 0; i < 3; i++) GetPiece(i, lastAttackCenter, lastAttackRotation, out centers[i], out rotations[i]);
    }

    public float LastAttackTime { get; private set; } = -1f;
    private Vector3 lastAttackCenter;
    private Quaternion lastAttackRotation = Quaternion.identity;

    /// <summary>The point the claws swing from: the Wolf's eye, so the slash appears where the player is looking.</summary>
    private Vector3 AttackOrigin() => wolf != null ? wolf.EyePosition : transform.position + Vector3.up * slashHeightAboveFeet;

    /// <summary>
    /// The slash: a sphere of radius slashForward around the Wolf's eye. The claws are placed at that distance along the look
    /// direction, so they are the same distance away looking up, down or ahead. If something solid (a tree, a building piece,
    /// the ground, a Pig) is closer along that line, the claws land ON it instead of in the air in front of it.
    /// </summary>
    private void ComputeSlash(Vector3 origin, Vector3 direction, out Vector3 center, out Quaternion rotation, out bool onSurface)
    {
        rotation = Quaternion.LookRotation(direction, Vector3.up);
        float distance = slashForward;
        onSurface = FirstSolidAlong(origin, direction, slashForward, out float hitDistance);
        if (onSurface) distance = Mathf.Max(0.05f, hitDistance - slashSurfaceOffset);   // stop just before the surface, so the mark does not flicker inside it
        center = origin + direction * distance;
    }

    /// <summary>The nearest solid thing along a line (the Wolf itself and small pickups never count).</summary>
    private bool FirstSolidAlong(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
    {
        var collider = FirstSolidCollider(origin, direction, maxDistance, out distance);
        return collider != null;
    }

    private Collider FirstSolidCollider(Vector3 origin, Vector3 direction, float maxDistance) => FirstSolidCollider(origin, direction, maxDistance, out _);

    private Collider FirstSolidCollider(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
    {
        distance = float.MaxValue; Collider nearest = null;
        if (resourceField == null) resourceField = FindAnyObjectByType<ResourceField>();
        foreach (var hit in Physics.RaycastAll(origin, direction, maxDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            var c = hit.collider;
            if (c.transform.IsChildOf(transform)) continue;
            if (resourceField != null && resourceField.IsSmallPickup(c)) continue;
            if (hit.distance < distance) { distance = hit.distance; nearest = c; }
        }
        return nearest;
    }

    /// <summary>
    /// Is this collider a valid hit? It must be within maxAttackRange of the Wolf, and no other solid thing (tree, another
    /// piece, a wall) may lie on the straight line from the Wolf to it. Ground and small pickups never block.
    /// </summary>
    private bool Reachable(Collider target, Vector3 origin, GameObject targetRoot)
    {
        Vector3 point = target.ClosestPoint(origin);
        Vector3 to = point - origin;
        float distance = to.magnitude;
        if (distance > maxAttackRange) return false;
        if (distance < 0.05f) return true;

        if (resourceField == null) resourceField = FindAnyObjectByType<ResourceField>();
        foreach (var hit in Physics.RaycastAll(origin, to / distance, distance + 0.02f, ~0, QueryTriggerInteraction.Ignore))
        {
            var c = hit.collider;
            if (c == target || c.transform.IsChildOf(targetRoot.transform) || c.transform.IsChildOf(transform)) continue;   // the target itself / the Wolf
            if (c.gameObject.name == "Ground") continue;
            if (resourceField != null && resourceField.IsSmallPickup(c)) continue;
            return false;   // something solid is in the way
        }
        return true;
    }

    /// <summary>
    /// Piece 0 = left, 1 = middle, 2 = right claw. All three lean the same way (like the three marks in the
    /// reference image) and step down from left to right.
    /// </summary>
    private void GetPiece(int index, Vector3 center, Quaternion rotation, out Vector3 position, out Quaternion pieceRotation)
    {
        float side = index - 1; // -1, 0, +1
        var local = new Vector3(side * PieceSpacing, -side * PieceStagger, 0f);
        position = center + rotation * local;
        pieceRotation = rotation * Quaternion.Euler(0f, 0f, pieceRollDegrees);
    }

    // ------------------------------------------------------------------ visual (every peer)

    [Rpc(SendTo.NotOwner)]
    private void ShowSlashRpc(Vector3 center, Quaternion rotation, bool onSurface) => ShowSlash(center, rotation, onSurface);

    /// <summary>Raised on every peer when this Wolf swings its claws (used to play the body animation).</summary>
    public event System.Action Slashed;

    private void ShowSlash(Vector3 center, Quaternion rotation, bool onSurface)
    {
        Slashed?.Invoke();
        // Remember where this attack's boxes were (for the F3 debug view); same values on every peer.
        lastAttackCenter = center; lastAttackRotation = rotation; LastAttackTime = Time.time;

        if (slashMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                // Transparent, double-sided, textured with the claw-mark image (black marks, transparent elsewhere).
                slashMaterial = new Material(shader);
                slashMaterial.SetFloat("_Surface", 1f);
                slashMaterial.SetFloat("_Blend", 0f);
                slashMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                slashMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                slashMaterial.SetFloat("_ZWrite", 0f);
                slashMaterial.SetFloat("_Cull", 0f);
                slashMaterial.SetOverrideTag("RenderType", "Transparent");
                slashMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                slashMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                if (clawTexture != null) slashMaterial.SetTexture("_BaseMap", clawTexture);
                slashMaterial.SetColor("_BaseColor", Color.white);
            }
        }

        // One quad showing the reference image, centred on the slash. It is visual only; the damage comes from
        // the three claw boxes tested on the server.
        var mark = new GameObject("WolfClawMark");
        // shifted so the middle claw mark (not the picture's corner-to-corner centre) is exactly on the aimed point
        Vector3 pivotShift = rotation * new Vector3(-(clawPivot.x - 0.5f) * clawPictureSize.x, -(clawPivot.y - 0.5f) * clawPictureSize.y, 0f);
        mark.transform.SetPositionAndRotation(center + pivotShift, rotation);
        mark.transform.localScale = new Vector3(clawPictureSize.x, clawPictureSize.y, 1f);
        mark.AddComponent<MeshFilter>();
        var renderer = mark.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (slashMaterial != null) renderer.sharedMaterial = slashMaterial;
        // Drawn from the Wolf's left to its right, then removed shortly after it is complete.
        // slashSpeedMultiplier 1.15 = the same animation, 15% faster (both its drawing time and its hold time shrink by that factor)
        float speed = Mathf.Max(0.1f, slashSpeedMultiplier);
        mark.AddComponent<ClawMarkReveal>().Begin(clawRevealSeconds / speed, clawHoldSeconds / speed);
        // In the air the picture travels WITH the Wolf (so walking forward or back does not leave it behind or double the
        // range); when the claws landed on something it stays on that surface.
        if (!onSurface) mark.transform.SetParent(transform, true);
    }
}
