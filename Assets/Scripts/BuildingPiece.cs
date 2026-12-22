using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A placed structure. One generic networked prefab serves every catalog item: the server sets which item it is
/// (and, for walls, which level it stands on, and who built it) during spawn, and every peer builds the same boxes
/// and colliders from the shared BuildCatalog.
///
/// Each piece has its OWN hit points (server-written, replicated), its builder's client id (the only player allowed to
/// repair it or take it down), a flash counter (every damage bumps it and every peer turns the piece white for a moment),
/// the server time it was placed at (the 10 s "undo" window) and a collapse state.
///
/// COLLAPSE: when a piece loses the support it needs (a Wall without the Foundation/Wall below, a Roof without a Wall
/// under it, a Foundation without ground) the SERVER marks it as collapsing exactly once, gives it a Rigidbody so it really
/// falls (its position is synced to everybody by the NetworkTransform on the prefab), and removes it after
/// collapseSeconds. Every peer flashes it between its own colours and white while it falls. A collapsing piece no longer
/// supports anything, so pieces resting on it fall too, one after the other. Only the server changes any of this.
/// </summary>
public class BuildingPiece : NetworkBehaviour
{
    [SerializeField] private BuildCatalog catalog;
    [Tooltip("How long a damaged piece stays white.")]
    [SerializeField] private float flashSeconds = 0.1f;

    [Header("Undo window")]
    [Tooltip("After placing a piece, its builder can take it down (hold K) for exactly this many seconds.")]
    [SerializeField] private float destroyWindowSeconds = 10f;

    [Header("Collapse")]
    [Tooltip("How long an unsupported piece flashes (white / its own colours) AFTER it has landed on the ground, before it disappears.")]
    [SerializeField] private float collapseSeconds = 0.5f;
    [Tooltip("If a falling piece has not come to rest after this long (caught on something), it starts flashing anyway.")]
    [SerializeField] private float maxFallSeconds = 4f;
    [Tooltip("The piece alternates original colours / white at this interval while it falls.")]
    [SerializeField] private float collapseFlashInterval = 0.25f;
    [Tooltip("Colour of the collapse flash: a soft light grey instead of pure white (gentler on the eyes). The damage hit flash stays pure white.")]
    [SerializeField] private Color collapseFlashColor = new Color(0.62f, 0.62f, 0.62f);
    [SerializeField] private float supportTolerance = 0.2f;
    [SerializeField] private float supportHeightTolerance = 0.3f;

    // Server writes (during spawn); everyone reads.
    private readonly NetworkVariable<int> item = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<int> level = new NetworkVariable<int>(0);
    private readonly NetworkVariable<byte> material = new NetworkVariable<byte>((byte)BuildCatalog.PartMaterial.Wood);
    private readonly NetworkVariable<int> hp = new NetworkVariable<int>(0);
    private readonly NetworkVariable<ulong> builder = new NetworkVariable<ulong>(ulong.MaxValue);
    private readonly NetworkVariable<int> hitSerial = new NetworkVariable<int>(0);
    private readonly NetworkVariable<double> placedAt = new NetworkVariable<double>(0d);
    private readonly NetworkVariable<double> collapseStart = new NetworkVariable<double>(0d);   // 0 = standing
    private readonly NetworkVariable<double> landedAt = new NetworkVariable<double>(0d);        // 0 = still falling

    public int ItemIndex => item.Value;

    /// <summary>Wall: 1 = on a foundation, 2 = on a level-1 wall, ... Roof: the level of the walls under it. Foundation: 0.</summary>
    public int Level => level.Value;
    public int Hp => hp.Value;
    public BuildCatalog.PartMaterial PieceMaterial => (BuildCatalog.PartMaterial)material.Value;
    public int MaxHp => ItemData != null ? ItemData.HealthFor(PieceMaterial) : 1;
    public bool IsDamaged => hp.Value < MaxHp;
    /// <summary>Client id of the Pig who built this piece (ulong.MaxValue if unknown).</summary>
    public ulong BuilderClientId => builder.Value;
    public BuildCatalog.Item ItemData => catalog != null && item.Value >= 0 && item.Value < catalog.items.Length ? catalog.items[item.Value] : null;
    public BuildCatalog.PieceKind Kind => ItemData != null ? ItemData.kind : BuildCatalog.PieceKind.Other;
    public bool IsFlashing => flashing;
    public bool Collapsing => collapseStart.Value > 0d;
    public float DestroyWindow => destroyWindowSeconds;

    /// <summary>Seconds left in the builder's undo window (0 when it is over). Same clock on every peer.</summary>
    public float DestroyWindowRemaining => IsSpawned && NetworkManager != null
        ? Mathf.Max(0f, destroyWindowSeconds - (float)(NetworkManager.ServerTime.Time - placedAt.Value)) : 0f;
    public bool DestroyWindowOpen => !Collapsing;   // there is no time limit any more: the demolition hammer works whenever you like

    private int pendingItem = -1, pendingLevel;
    private BuildCatalog.PartMaterial pendingMaterial = BuildCatalog.PartMaterial.Wood;
    private ulong pendingBuilder = ulong.MaxValue;

    private Material whiteMaterial, dimMaterial;
    private Renderer[] flashed = new Renderer[0];
    private Material[][] originals = new Material[0][];
    private float flashUntil;
    private bool flashing;
    private bool collapseBodyAdded;

    /// <summary>Server only, before Spawn(). Remembered here; the network values are written during spawn.</summary>
    public void ServerSetup(int itemIndex, int pieceLevel, ulong builderClientId, BuildCatalog.PartMaterial partMaterial)
    {
        pendingItem = itemIndex; pendingLevel = pieceLevel; pendingBuilder = builderClientId; pendingMaterial = partMaterial;
    }

    public override void OnNetworkSpawn()
    {
        // A NetworkVariable may only be written once the object is spawned, so the server writes them here;
        // they are included in the spawn data every client receives.
        if (IsServer && pendingItem >= 0)
        {
            item.Value = pendingItem; level.Value = pendingLevel; builder.Value = pendingBuilder;
            material.Value = (byte)pendingMaterial;
            hp.Value = catalog.items[pendingItem].HealthFor(pendingMaterial);
            placedAt.Value = NetworkManager.ServerTime.Time;
        }

        hitSerial.OnValueChanged += OnHit;
        collapseStart.OnValueChanged += OnCollapseChanged;

        // the builder swings its hammer (everybody sees it, the builder also in its own view); a piece that was already there when we joined does not
        if (builder.Value != ulong.MaxValue && NetworkManager != null && NetworkManager.ServerTime.Time - placedAt.Value < 2.0)
            foreach (var pc in FindObjectsByType<PlayerCharacter>())
            {
                if (pc.OwnerClientId != builder.Value) continue;
                if (pc.TryGetComponent(out CharacterAnimator swing)) swing.PlayBuildSwing();
                if (pc.TryGetComponent(out Hotbar bar)) bar.PlayBuildSwing();
                break;
            }

        if (catalog == null || item.Value < 0 || item.Value >= catalog.items.Length) return;
        catalog.Build(catalog.items[item.Value], transform, true, null, PieceMaterial);

        // A Foundation flattens the grass under it. Every peer does this itself when the piece appears (also for a
        // player who joins later), with the same box, so the cleared patch is identical everywhere.
        var data = catalog.items[item.Value];
        if (data.kind == BuildCatalog.PieceKind.Foundation)
        {
            var grass = FindAnyObjectByType<GrassField>();
            if (grass != null)
            {
                BuildCatalog.LocalBounds(data, out Vector3 lc, out Vector3 ls);
                grass.ClearArea(transform.position + transform.rotation * lc, new Vector3(ls.x * 0.5f, ls.y * 0.5f + 0.5f, ls.z * 0.5f), transform.rotation);
            }
            var props = FindAnyObjectByType<PropField>();
            if (props != null) { BuildCatalog.LocalBounds(data, out Vector3 flc, out Vector3 fls); props.ClearFlowers(transform.position + transform.rotation * flc, new Vector3(fls.x * 0.5f, fls.y * 0.5f + 0.5f, fls.z * 0.5f), transform.rotation); }
        }
    }

    public override void OnNetworkDespawn()
    {
        hitSerial.OnValueChanged -= OnHit;
        collapseStart.OnValueChanged -= OnCollapseChanged;
        Restore();
    }

    public override void OnDestroy()
    {
        Restore();
        if (whiteMaterial != null) Destroy(whiteMaterial);
        if (dimMaterial != null) Destroy(dimMaterial);
        base.OnDestroy();
    }

    // ------------------------------------------------------------------ server: damage, repair, removal

    /// <summary>Server only. Removes hit points and makes every peer flash the piece. At 0 HP the piece is destroyed.</summary>
    public int ServerDamage(int amount)
    {
        if (!IsServer || !IsSpawned || amount <= 0 || hp.Value <= 0 || Collapsing) return 0;   // a falling piece is already lost
        int before = hp.Value;
        hp.Value = Mathf.Max(0, before - amount);
        hitSerial.Value++;
        if (hp.Value <= 0) ServerRemove();
        return before - hp.Value;
    }

    /// <summary>Server only. Back to full hit points. Returns false if it was already at full (nothing to repair).</summary>
    public bool ServerRepairToFull()
    {
        if (!IsServer || !IsSpawned || Collapsing || hp.Value >= MaxHp || hp.Value <= 0) return false;
        hp.Value = MaxHp;
        return true;
    }

    /// <summary>Server only. Takes the piece away (destroyed by damage or by its builder) and lets what rested on it fall.</summary>
    public void ServerRemove()
    {
        if (!IsServer || !IsSpawned) return;
        NetworkObject.Despawn(true);
        ServerRecheckSupport();
    }

    // ------------------------------------------------------------------ server: structural support

    private static List<BuildingPiece> StandingPieces()
    {
        var list = new List<BuildingPiece>();   // no static state: the project keeps domain reload off
        foreach (var p in FindObjectsByType<BuildingPiece>())
            if (p.IsSpawned && p.ItemData != null) list.Add(p);
        return list;
    }

    /// <summary>
    /// Server only. Looks at every standing piece and makes the ones that no longer have what they need collapse. A piece
    /// that starts collapsing stops supporting others, so this repeats until nothing changes (a chain of falls).
    /// </summary>
    public static void ServerRecheckSupport()
    {
        bool changed = true; int guard = 0;
        while (changed && guard++ < 16)
        {
            changed = false;
            var all = StandingPieces();
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p.Collapsing) continue;                      // never triggered twice
                if (!p.HasSupport(all)) { p.ServerStartCollapse(); changed = true; }
            }
        }
    }

    private static bool InsideFootprint(Vector3 point, Vector3 center, float yaw, Vector2 half, float tolerance)
    {
        var local = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * (point - center);
        return Mathf.Abs(local.x) <= half.x + tolerance && Mathf.Abs(local.z) <= half.y + tolerance;
    }

    private void Footprint(out Vector2 half, out float height)
    {
        BuildCatalog.LocalBounds(ItemData, out _, out Vector3 size);
        half = new Vector2(size.x * 0.5f, size.z * 0.5f);
        height = size.y;
    }

    /// <summary>The same rules the Build System uses to allow a placement, applied to a piece that already stands.</summary>
    private bool HasSupport(List<BuildingPiece> all)
    {
        var pos = transform.position; float yaw = transform.eulerAngles.y;
        switch (Kind)
        {
            case BuildCatalog.PieceKind.Foundation:
                // a Foundation stands on the ground
                foreach (var hit in Physics.RaycastAll(new Vector3(pos.x, pos.y + 1f, pos.z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider.gameObject.name == "Ground") return true;
                return false;

            case BuildCatalog.PieceKind.Wall:
                // a Wall stands on a Foundation (level 1) or on another Wall (the next level)
                foreach (var o in all)
                {
                    if (o == this || o.Collapsing) continue;
                    if (o.Kind != BuildCatalog.PieceKind.Foundation && o.Kind != BuildCatalog.PieceKind.Wall) continue;
                    o.Footprint(out Vector2 half, out float height);
                    if (Mathf.Abs(o.transform.position.y + height - pos.y) > supportHeightTolerance) continue;
                    if (InsideFootprint(pos, o.transform.position, o.transform.eulerAngles.y, half, supportTolerance)) return true;
                }
                return false;

            case BuildCatalog.PieceKind.Roof:
            {
                // a Roof rests on at least one Wall whose top is under it
                Footprint(out Vector2 roofHalf, out _);
                foreach (var o in all)
                {
                    if (o == this || o.Collapsing || o.Kind != BuildCatalog.PieceKind.Wall) continue;
                    o.Footprint(out _, out float height);
                    if (Mathf.Abs(o.transform.position.y + height - pos.y) > supportHeightTolerance) continue;
                    if (InsideFootprint(o.transform.position, pos, yaw, roofHalf, supportTolerance)) return true;
                }
                return false;
            }
        }
        return true;
    }

    /// <summary>Server only. Starts the fall (once): a real Rigidbody on the server, flashing on every peer, removal at the end.</summary>
    private void ServerStartCollapse()
    {
        if (!IsServer || !IsSpawned || Collapsing) return;
        collapseStart.Value = NetworkManager.ServerTime.Time;     // replicated: every peer starts flashing
        AddFallingBody();
    }

    private void AddFallingBody()
    {
        if (collapseBodyAdded || !IsServer) return;
        collapseBodyAdded = true;
        var body = gameObject.AddComponent<Rigidbody>();           // the colliders of the parts make it a compound body
        body.mass = 20f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.AddForce(new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * 20f, ForceMode.Impulse);   // a nudge, so it tips and falls instead of sitting
    }

    private void OnCollapseChanged(double previous, double now)
    {
        if (now > 0d && previous <= 0d) { /* flashing is driven from Update, from the shared server time */ }
    }

    // ------------------------------------------------------------------ flash (every peer)

    private void OnHit(int previous, int now)
    {
        if (now == previous || Collapsing) return;
        if (!flashing) BeginFlash();
        flashUntil = Time.time + flashSeconds;   // a new hit restarts the timer, never shortens it
    }

    private void BeginFlash(bool dim = false)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        if (whiteMaterial == null)
        {
            whiteMaterial = new Material(shader) { name = "BuildingFlashWhite", hideFlags = HideFlags.DontSave };
            whiteMaterial.SetColor("_BaseColor", Color.white);
        }
        if (dimMaterial == null)
        {
            dimMaterial = new Material(shader) { name = "BuildingFlashDim", hideFlags = HideFlags.DontSave };
            dimMaterial.SetColor("_BaseColor", collapseFlashColor);
        }
        var flashMaterial = dim ? dimMaterial : whiteMaterial;

        var list = new List<Renderer>();
        foreach (var r in GetComponentsInChildren<Renderer>(false)) if (r.enabled && r.sharedMaterials.Length > 0) list.Add(r);
        flashed = list.ToArray();
        originals = new Material[flashed.Length][];
        for (int i = 0; i < flashed.Length; i++)
        {
            originals[i] = flashed[i].sharedMaterials;
            var white = new Material[originals[i].Length];
            for (int m = 0; m < white.Length; m++) white[m] = flashMaterial;
            flashed[i].sharedMaterials = white;
        }
        flashing = true;
    }

    private void Update()
    {
        if (!IsSpawned) return;

        if (Collapsing)
        {
            double now = NetworkManager.ServerTime.Time;

            // The server decides when the piece has landed (it simulates the fall): it must nearly stand still on something.
            if (IsServer && landedAt.Value <= 0d)
            {
                double falling = now - collapseStart.Value;
                var body = GetComponent<Rigidbody>();
                bool still = body == null || (body.linearVelocity.sqrMagnitude < 0.04f && body.angularVelocity.sqrMagnitude < 0.2f);
                if ((falling > 0.3 && still) || falling > maxFallSeconds) landedAt.Value = now;
            }

            if (landedAt.Value <= 0d)
            {
                if (flashing) Restore();     // still in the air: no flashing yet
                return;
            }

            // on the ground: alternate original colours / white from the shared clock, so every peer flashes in step
            double onGround = now - landedAt.Value;
            bool white = ((int)(onGround / collapseFlashInterval) & 1) == 0;
            if (white && !flashing) BeginFlash(true);
            else if (!white && flashing) Restore();

            if (IsServer && onGround >= collapseSeconds) { NetworkObject.Despawn(true); ServerRecheckSupport(); }
            return;
        }

        if (flashing && Time.time >= flashUntil) Restore();
    }

    private void Restore()
    {
        if (!flashing) return;
        for (int i = 0; i < flashed.Length; i++)
            if (flashed[i] != null) flashed[i].sharedMaterials = originals[i];
        flashed = new Renderer[0];
        originals = new Material[0][];
        flashing = false;
    }
}
