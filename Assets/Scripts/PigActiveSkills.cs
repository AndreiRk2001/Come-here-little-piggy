using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The skills a Pig USES (the passive ones are in PigSkills): the hay teleport and the stone shield; the limits of traps and hay piles are here too. The owner
/// asks, the server decides (times, cooldowns, damage that interrupts), everybody sees it. Every number is PROVISIONAL.
/// TELEPORT, only from inside a hay pile (PigHayHide) into another one: F opens the aiming view, look at one of your own free piles in range and press F again; a short wind-up with a sound at the place you LEAVE; any damage
/// in that time breaks it and stuns the Pig (then there is no cooldown). SHIELD: hold the right mouse button with an empty hand: a slash right
/// after raising it is parried (no damage, the Wolf is stunned), later it only takes part of the damage. It does nothing against the breath.
/// </summary>
public partial class FirstPersonController
{
    [Header("Traps and hay piles (PROVISIONAL numbers)")]
    [Tooltip("How many traps of one Pig may stand at a time.")]
    [SerializeField] private int mostTraps = 2;
    [SerializeField] private int mostHayPiles = 4;
    [Header("Hay teleport (PROVISIONAL numbers)")]
    [SerializeField] private float teleportRange = 20f;
    [SerializeField] private float teleportWindup = 0.75f;
    [Tooltip("The server waits this much longer before it moves the Pig, so a hit that the network delayed still breaks the teleport.")]
    [SerializeField] private float teleportGrace = 0.1f;
    [SerializeField] private float teleportCooldown = 22.5f;
    [Tooltip("Share of the normal speed during the wind-up.")]
    [SerializeField, Range(0f, 1f)] private float teleportWalkFactor = 0.1f;
    [Tooltip("The Pig is stunned this long when it is hurt during the wind-up.")]
    [SerializeField] private float teleportBrokenStun = 1f;
    [Header("Stone shield (PROVISIONAL numbers)")]
    [Tooltip("A slash this soon after the shield went up is parried.")]
    [SerializeField] private float shieldParrySeconds = 0.4f;
    [SerializeField] private float shieldParryStun = 1f;
    [Tooltip("Share of a slash that goes through a shield that is simply held up.")]
    [SerializeField, Range(0f, 1f)] private float shieldDamageShare = 0.5f;
    [SerializeField, Range(0f, 1f)] private float shieldWalkFactor = 0.5f;
    [SerializeField] private float shieldCooldown = 5f;
    [Tooltip("A shield that was lowered less than this long ago cannot parry when it goes up again (so clicking quickly does not parry everything).")]
    [SerializeField] private float shieldRest = 1f;

    private readonly NetworkVariable<double> teleportEnds = new NetworkVariable<double>(0d);      // 0 = no wind-up
    private readonly NetworkVariable<double> teleportReadyAt = new NetworkVariable<double>(0d);
    private readonly NetworkVariable<double> pigStunUntil = new NetworkVariable<double>(0d);
    private readonly NetworkVariable<bool> shieldUp = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<double> shieldReadyAt = new NetworkVariable<double>(0d);

    public int MostTraps => mostTraps;
    public int MostHayPiles => mostHayPiles;
    public float TeleportRange => teleportRange;
    private double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : 0d;
    private float Left(double until) => IsSpawned ? Mathf.Max(0f, (float)(until - Now)) : 0f;
    public bool Teleporting => IsSpawned && teleportEnds.Value > 0d;
    public bool IsStunned => Left(pigStunUntil.Value) > 0f;
    public float TeleportCooldownLeft => Left(teleportReadyAt.Value);
    public float ShieldCooldownLeft => Left(shieldReadyAt.Value);
    /// <summary>The shield is up (on the owner's own screen at once, elsewhere when the server says so).</summary>
    public bool ShieldUp => IsSpawned && (IsOwner ? shieldLocal : shieldUp.Value);
    public bool HasShield => SkillLevel(SkillShield) > 0;
    /// <summary>Owner: the aiming view of the teleport is open.</summary>
    public bool TeleportAiming => teleportView != null;

    /// <summary>It sits in a hay pile, and nothing else keeps it from teleporting.</summary>
    private bool ReadyInPile => CanControl && InPile && !IsStunned && !Teleporting;
    private bool Busy => !CanControl || IsHiding || IsStunned || Teleporting || CarriesBucket;
    /// <summary>What the two skills do to the walking speed.</summary>
    private float ActiveSpeedFactor => Teleporting ? teleportWalkFactor : ShieldUp ? shieldWalkFactor : 1f;

    // ------------------------------------------------------------------ owner

    private TeleportView teleportView; private bool shieldLocal, shieldHeldBefore; private string activeHint; private float activeHintUntil;
    /// <summary>Owner: the right mouse button is held with a hand that can hold the shield (set by the Hotbar).</summary>
    public bool ShieldHeld { get; set; }
    private Hotbar hands; private bool EmptyHand { get { if (hands == null) hands = GetComponent<Hotbar>(); return hands == null || hands.Selected < 0; } }

    private void ActiveHint(string text) { activeHint = text; activeHintUntil = Time.time + 1.6f; }

    /// <summary>Owner, every frame.</summary>
    private void UpdateActiveSkills()
    {
        bool locked = Cursor.lockState == CursorLockMode.Locked && !IntroPopup.IsOpen && !LobbyFrozen && !PigPerks.OfferOpen;

        // the shield goes up on a press, never by itself after the cooldown
        bool held = ShieldHeld && locked && HasShield && !Busy && !climbing && !TeleportAiming;
        if (held && !shieldHeldBefore)
        {
            if (ShieldCooldownLeft > 0f) ActiveHint("SHIELD READY IN " + Mathf.CeilToInt(ShieldCooldownLeft) + " s");
            else { shieldLocal = true; SetShieldRpc(true); }
        }
        shieldHeldBefore = held;
        if (shieldLocal && (!held || ShieldCooldownLeft > 0f)) { shieldLocal = false; SetShieldRpc(false); }

        var kb = Keyboard.current; var mouse = Mouse.current;
        bool pressed = locked && kb != null && kb.fKey.wasPressedThisFrame;
        if (TeleportAiming)
        {
            if (!locked || !ReadyInPile || (mouse != null && mouse.rightButton.wasPressedThisFrame)) { CloseTeleportView(); return; }
            if (!pressed) return;
            var pile = teleportView.Aimed;
            CloseTeleportView();   // F on nothing closes the view
            if (pile != null) TeleportRpc(pile.NetworkObjectId);
        }
        else if (pressed && SkillLevel(SkillTeleport) > 0 && (ReadyInPile || !Busy) && !climbing)
        {
            if (!InPile) ActiveHint("GET INTO A HAY PILE FIRST  (E)");
            else if (TeleportCooldownLeft > 0f) ActiveHint("HAY TELEPORT READY IN " + Mathf.CeilToInt(TeleportCooldownLeft) + " s");
            else teleportView = TeleportView.Open(this, playerCamera);
        }
    }

    private void CloseTeleportView() { if (teleportView != null) Destroy(teleportView.gameObject); teleportView = null; }

    // ------------------------------------------------------------------ server: teleport

    private ulong teleportTarget;
    private ResourceField landingResources;

    private bool UsablePile(ulong id, float tolerance, out BuildingPiece pile)
    {
        pile = null;
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var found) || !found.TryGetComponent(out pile)) return false;
        return CanTeleportTo(pile) && FlatDistance(pile.transform.position, transform.position) <= teleportRange + tolerance;
    }
    public bool IsMyPile(BuildingPiece piece) => piece != null && piece.IsSpawned && piece.Kind == BuildCatalog.PieceKind.HayPile && !piece.Collapsing && piece.BuilderClientId == OwnerClientId;
    /// <summary>One of its own piles, not the one it sits in, and nobody is inside.</summary>
    public bool CanTeleportTo(BuildingPiece piece) => IsMyPile(piece) && piece.NetworkObjectId != hiddenPile.Value && PigIn(piece) == null;
    private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void TeleportRpc(ulong pileId)
    {
        if (!enabled || character == null || !character.HasChosen || !ReadyInPile || SkillLevel(SkillTeleport) <= 0 || TeleportCooldownLeft > 0.1f || !UsablePile(pileId, 1.5f, out _)) return;
        teleportTarget = pileId; shieldUp.Value = false;
        teleportEnds.Value = Now + teleportWindup;
        TeleportStartRpc();
    }

    private void ServerActiveTick()
    {
        if (shieldUp.Value && (!enabled || Busy || !HasShield)) LowerShield();
        if (teleportEnds.Value <= 0d) return;
        if (!enabled || !CanControl) { teleportEnds.Value = 0d; return; }   // died, or the match is over
        if (!InPile) { teleportEnds.Value = 0d; TeleportLostRpc(); return; }   // its own pile was broken in the meantime
        if (Now < teleportEnds.Value + teleportGrace) return;
        teleportEnds.Value = 0d;
        if (!UsablePile(teleportTarget, 4f, out var pile)) { TeleportLostRpc(); return; }   // the pile was broken or taken in the meantime: no cooldown
        teleportReadyAt.Value = Now + teleportCooldown;
        hiddenPile.Value = pile.NetworkObjectId;   // it comes out inside the other pile, still hidden
    }

    private void OnHurt(int previous, int now)
    {
        if (!IsServer || now >= previous || teleportEnds.Value <= 0d) return;
        teleportEnds.Value = 0d;   // broken: no cooldown, but the Pig stands stunned
        if (now > 0) { pigStunUntil.Value = Now + teleportBrokenStun; PigStunnedRpc(teleportBrokenStun); }
    }

    /// <summary>A free place next to the pile, on this side if possible; on top of the pile if there is none.</summary>
    private Vector3 LandingSpot(BuildingPiece pile, Vector3 toMe)
    {
        Physics.SyncTransforms();
        var at = pile.transform.position; float up = transform.position.y - FeetY, radius = controller.radius;
        float first = toMe.x * toMe.x + toMe.z * toMe.z > 0.01f ? Mathf.Atan2(toMe.x, toMe.z) * Mathf.Rad2Deg : 0f;
        for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < 12; i++)
            {
                float turn = (i + 1) / 2 * 30f * (i % 2 == 0 ? 1f : -1f);
                var feet = at + Quaternion.Euler(0f, first + turn, 0f) * Vector3.forward * (1.8f + 0.5f * ring);
                if (Free(feet + Vector3.up * (radius + 0.08f), feet + Vector3.up * (standHeight - radius), radius)) return feet + Vector3.up * (up + 0.05f);
            }
        return at + Vector3.up * (1.9f + up);
    }

    private bool Free(Vector3 low, Vector3 high, float radius)
    {
        if (landingResources == null) landingResources = FindAnyObjectByType<ResourceField>();
        foreach (var c in Physics.OverlapCapsule(low, high, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c.gameObject.name == "Ground" || c.transform.IsChildOf(transform) || (landingResources != null && landingResources.IsSmallPickup(c))) continue;
            return false;
        }
        return true;
    }

    [Rpc(SendTo.Everyone)]
    private void TeleportStartRpc()
    {
        TeleportSwirl.Spawn(this, teleportWindup + teleportGrace);
        SkillSounds.Rustle(transform.position, teleportWindup + teleportGrace);   // only here: nobody hears where the Pig comes out
    }
    [Rpc(SendTo.Owner)] private void TeleportLostRpc() { ActiveHint("THE HAY PILE IS GONE OR TAKEN"); }
    [Rpc(SendTo.Owner)]
    private void ArriveRpc(Vector3 position)
    {
        CaveRoot.Teleport(gameObject, position, transform.eulerAngles.y);
        verticalVelocity = 0f; knockLeft = Vector3.zero; pushVelocity = Vector3.zero;
    }
    [Rpc(SendTo.Everyone)]
    private void PigStunnedRpc(float seconds)
    {
        if (TryGetComponent(out CharacterAnimator anim)) StunBirds.Spawn(anim.HeadTransform, seconds);
        if (IsOwner) ActiveHint("TELEPORT BROKEN");
    }

    // ------------------------------------------------------------------ server: shield

    private float shieldRaisedAt = -99f, shieldLoweredAt = -99f; private bool shieldCanParry;
    private void LowerShield() { shieldUp.Value = false; shieldLoweredAt = Time.time; }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SetShieldRpc(bool up)
    {
        if (!up) { if (shieldUp.Value) LowerShield(); return; }
        if (!enabled || character == null || !character.HasChosen || Busy || !HasShield || shieldUp.Value || ShieldCooldownLeft > 0.1f) return;
        shieldCanParry = Time.time - shieldLoweredAt >= shieldRest; shieldRaisedAt = Time.time; shieldUp.Value = true;
    }

    /// <summary>Server: a slash of the Wolf reaches this Pig. Returns what is left of the damage; a parry leaves nothing and stuns the Wolf.</summary>
    public int ServerShieldSlash(int damage, WolfController wolf, out bool parried)
    {
        parried = false;
        if (!IsServer || !shieldUp.Value) return damage;
        parried = shieldCanParry && Time.time - shieldRaisedAt <= shieldParrySeconds;
        ShieldHitRpc(parried);
        if (!parried) return Mathf.CeilToInt(damage * shieldDamageShare);
        LowerShield(); shieldReadyAt.Value = Now + shieldCooldown;
        if (wolf != null) wolf.ServerStun(shieldParryStun);
        return 0;
    }

    [Rpc(SendTo.Everyone)]
    private void ShieldHitRpc(bool parry)
    {
        var at = transform.position + transform.forward * 0.6f + Vector3.up * 0.3f;
        SkillSounds.Clang(at, parry); ParrySparks.Spawn(at, parry ? 18 : 6);
        if (IsOwner) { HitShake(parry ? 1.2f : 2.5f, 0.15f); if (parry) ActiveHint("PARRY!"); }
    }

    // ------------------------------------------------------------------ owner: HUD

    private GUIStyle activeStyle;
    private void DrawActiveSkills()
    {
        if (!CanControl || LobbyHud.Waiting || Event.current.type != EventType.Repaint) return;
        float scale = UiScale.Value; if (activeStyle == null) activeStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        void Write(Rect r, string text, float size, Color c) { activeStyle.fontSize = Mathf.RoundToInt(size * scale); activeStyle.normal.textColor = activeStyle.hover.textColor = activeStyle.active.textColor = c; GUI.Label(r, text, activeStyle); }
        void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

        float w = 150f * scale, h = 52f * scale, y = Screen.height - h - 14f * scale;
        int badges = (SkillLevel(SkillTeleport) > 0 ? 1 : 0) + (HasShield ? 1 : 0);
        float x = Screen.width * 0.5f - 326f * scale - badges * (w + 8f * scale);   // left of the slots (there can be four): the health bar and the buffs are on the right
        void Badge(string key, string name, float cooldown, float whole, bool on)
        {
            var r = new Rect(x, y, w, h); x += w + 8f * scale;
            Fill(r, on ? new Color(1f, 0.85f, 0.25f, 0.95f) : new Color(0f, 0f, 0f, 0.55f)); Fill(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), new Color(0.1f, 0.1f, 0.1f, 0.85f));
            if (cooldown > 0f) Fill(new Rect(r.x + 2f, r.y + 2f, (r.width - 4f) * cooldown / Mathf.Max(0.1f, whole), r.height - 4f), new Color(0.35f, 0.35f, 0.4f, 0.6f));
            Write(new Rect(r.x, r.y + 3f * scale, r.width, 26f * scale), name, 17f, cooldown > 0f ? new Color(0.6f, 0.6f, 0.62f) : Color.white);
            Write(new Rect(r.x, r.y + 28f * scale, r.width, 20f * scale), cooldown > 0f ? Mathf.CeilToInt(cooldown) + " s" : key, 13f, new Color(0.7f, 0.78f, 0.85f));
        }
        if (SkillLevel(SkillTeleport) > 0) Badge(InPile ? "press F" : "in a hay pile", "TELEPORT", TeleportCooldownLeft, teleportCooldown, Teleporting || TeleportAiming);
        if (HasShield) Badge(EmptyHand ? "hold right mouse" : "needs an empty hand", "SHIELD", ShieldCooldownLeft, shieldCooldown, ShieldUp);

        var middle = new Rect(0f, Screen.height * 0.5f + 64f * scale, Screen.width, 32f * scale);
        if (Teleporting)
        {
            float bw = 220f * scale, bh = 12f * scale; var bar = new Rect((Screen.width - bw) * 0.5f, Screen.height * 0.5f + 44f * scale, bw, bh);
            Fill(new Rect(bar.x - 2f, bar.y - 2f, bw + 4f, bh + 4f), new Color(0f, 0f, 0f, 0.6f)); Fill(new Rect(bar.x, bar.y, bw * (1f - Mathf.Clamp01(Left(teleportEnds.Value) / teleportWindup)), bh), new Color(1f, 0.82f, 0.3f));
        }
        else if (Time.time < activeHintUntil) Write(new Rect(0f, Screen.height * 0.5f - 106f * scale, Screen.width, 32f * scale), activeHint, 22f, new Color(1f, 0.85f, 0.4f));
        else if (TeleportAiming) Write(middle, teleportView.Aimed != null ? "[F] Teleport to this hay pile" : teleportView.Count > 0 ? "Look at one of your other hay piles" : "None of your other hay piles is within " + Mathf.RoundToInt(teleportRange) + " m", 20f, Color.white);
        if (TeleportAiming)
        {
            Write(new Rect(0f, middle.yMax, Screen.width, 26f * scale), "[F / Right mouse] Cancel", 15f, new Color(0.8f, 0.8f, 0.82f));
            foreach (var pile in teleportView.Piles)   // the key over every pile that can be used
            {
                if (pile == null) continue;
                var p = playerCamera.WorldToScreenPoint(pile.transform.position + Vector3.up * 3f); if (p.z <= 0f) continue;
                float size = (pile == teleportView.Aimed ? 46f : 34f) * scale; var r = new Rect(p.x - size * 0.5f, Screen.height - p.y - size * 0.5f, size, size);
                Fill(new Rect(r.x - 2f, r.y - 2f, size + 4f, size + 4f), pile == teleportView.Aimed ? new Color(1f, 0.82f, 0.3f) : new Color(0.75f, 0.7f, 0.5f)); Fill(r, new Color(0.1f, 0.08f, 0.05f)); Write(r, "F", pile == teleportView.Aimed ? 28f : 20f, Color.white);
            }
        }
    }
}
