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
    [Tooltip("Colour of the collapse flash: a soft light grey instead of pure white (gentler on the eyes). The damage hit flash is a similar soft grey now.")]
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
    private readonly NetworkVariable<double> blowTintUntil = new NetworkVariable<double>(0d);   // the Wolf's breath is hitting this piece: a gentle tone change, no white flash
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
        if (catalog.items[item.Value].hasDoor) BuildDoor();
        if (catalog.items[item.Value].kind == BuildCatalog.PieceKind.Ladder) BuildLadderZone();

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
            var bushField = FindAnyObjectByType<BushField>();
            if (bushField != null) { BuildCatalog.LocalBounds(data, out Vector3 blc, out Vector3 bls); bushField.RemoveInBox(transform.position + transform.rotation * blc, new Vector3(bls.x * 0.5f, 2f, bls.z * 0.5f), transform.rotation); }   // no bush grows through a foundation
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
    public int ServerDamage(int amount, bool quiet = false)
    {
        if (!IsServer || !IsSpawned || amount <= 0 || hp.Value <= 0 || Collapsing) return 0;   // a falling piece is already lost
        int before = hp.Value;
        hp.Value = Mathf.Max(0, before - amount);
        if (!quiet) hitSerial.Value++;   // a quiet hit (the Wolf's breath) does not flash the piece, it only tints it for a moment
        else blowTintUntil.Value = NetworkManager.ServerTime.Time + 0.35;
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

            case BuildCatalog.PieceKind.Ladder:
                // a ladder leans on a wall: a wall within reach of its face, standing at the same height
                foreach (var o in all)
                {
                    if (o == this || o.Collapsing || o.Kind != BuildCatalog.PieceKind.Wall) continue;
                    if (pos.y < o.transform.position.y - 0.2f || pos.y > o.transform.position.y + 2.7f) continue;   // the wall must be next to the ladder (its height range)
                    var local = Quaternion.Inverse(Quaternion.Euler(0f, o.transform.eulerAngles.y, 0f)) * (pos - o.transform.position);
                    if (Mathf.Abs(local.x) <= 1.3f && Mathf.Abs(local.z) <= 0.9f) return true;
                }
                foreach (var o in all)   // or the ladder right below it
                {
                    if (o == this || o.Collapsing || o.Kind != BuildCatalog.PieceKind.Ladder) continue;
                    if (Mathf.Abs(o.transform.position.y + LadderZone.Height - pos.y) < 0.2f && new Vector2(o.transform.position.x - pos.x, o.transform.position.z - pos.z).magnitude < 0.3f) return true;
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
            whiteMaterial.SetColor("_BaseColor", new Color(0.6f, 0.6f, 0.63f));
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

    // ------------------------------------------------------------------ the door (a wall with a doorway) and the ladder

    private readonly NetworkVariable<bool> doorOpen = new NetworkVariable<bool>(false);
    private Transform doorPivot;
    private BoxCollider doorCollider;
    private float doorAngle;
    private const float DoorWidth = 1.2f, DoorHeight = 2.1f, DoorThickness = 0.1f, DoorOpenDegrees = 100f;

    public bool HasDoor => ItemData != null && ItemData.hasDoor;
    public bool DoorIsOpen => doorOpen.Value;

    private void BuildDoor()
    {
        // the door leaf hangs on its left edge of the doorway and swings open; made of the same material as the piece
        doorPivot = new GameObject("DoorHinge") { hideFlags = HideFlags.DontSave }.transform;
        doorPivot.SetParent(transform, false);
        doorPivot.localPosition = new Vector3(-DoorWidth * 0.5f, 0f, 0f);
        var leaf = new GameObject("DoorLeaf") { hideFlags = HideFlags.DontSave };
        leaf.transform.SetParent(doorPivot, false);
        leaf.transform.localPosition = new Vector3(DoorWidth * 0.5f, DoorHeight * 0.5f, 0f);
        leaf.transform.localScale = new Vector3(DoorWidth - 0.02f, DoorHeight, DoorThickness);
        leaf.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var mr = leaf.AddComponent<MeshRenderer>();
        mr.sharedMaterial = catalog.MaterialFor(PieceMaterial);
        doorCollider = leaf.AddComponent<BoxCollider>();
    }

    private void BuildLadderZone()
    {
        // a trigger in front of the ladder: a Pig inside it can climb (FirstPersonController)
        var zone = new GameObject("LadderZone") { hideFlags = HideFlags.DontSave };
        zone.transform.SetParent(transform, false);
        zone.AddComponent<LadderZone>();
        var box = zone.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 1.6f, 0.55f); box.size = new Vector3(0.9f, 3.2f, 0.9f);
    }

    /// <summary>Does this ray pass through the doorway of this piece (open or closed)? So the door can be worked by looking at the opening.</summary>
    public bool RayThroughDoorway(Ray ray, float maxDistance)
    {
        if (!HasDoor) return false;
        var plane = new Plane(transform.forward, transform.position);
        if (!plane.Raycast(ray, out float enter) || enter > maxDistance) return false;
        var local = transform.InverseTransformPoint(ray.GetPoint(enter));
        return Mathf.Abs(local.x) <= DoorWidth * 0.5f + 0.1f && local.y >= -0.1f && local.y <= DoorHeight + 0.1f;
    }

    /// <summary>A Pig asks to open or close the door (the server checks it).</summary>
    public void RequestToggleDoor() { if (IsSpawned && HasDoor) ToggleDoorRpc(); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ToggleDoorRpc(RpcParams rpcParams = default)
    {
        if (Collapsing || !HasDoor) return;
        if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
        var player = client.PlayerObject;
        if (player.TryGetComponent(out WolfController wolf) && wolf.IsActiveWolf) return;       // the Wolf cannot work a door: it breaks it
        if (player.TryGetComponent(out Health health) && !health.IsAlive) return;
        if (Vector3.Distance(player.transform.position, transform.position) > 6f) return;        // far too far away
        doorOpen.Value = !doorOpen.Value;
    }

    private bool highlighted;
    /// <summary>Local only: the Pig is looking at this piece, so it is lit up a little.</summary>
    public void SetHighlighted(bool on) { highlighted = on; }

    private MeshRenderer[] tintRenderers; private Color[] tintBase; private bool tintOn; private MaterialPropertyBlock tintBlock;

    /// <summary>While the breath hits the piece it shows the same colour in a slightly darker, pulsing tone (instead of a bright flash).</summary>
    private void UpdateBlowTint()
    {
        bool blown = NetworkManager != null && NetworkManager.ServerTime.Time < blowTintUntil.Value;
        bool want = !Collapsing && !flashing && (blown || highlighted);
        if (!want && !tintOn) return;
        if (tintRenderers == null)
        {
            tintRenderers = GetComponentsInChildren<MeshRenderer>();
            tintBase = new Color[tintRenderers.Length];
            for (int i = 0; i < tintRenderers.Length; i++) tintBase[i] = tintRenderers[i].sharedMaterial != null && tintRenderers[i].sharedMaterial.HasProperty("_BaseColor") ? tintRenderers[i].sharedMaterial.GetColor("_BaseColor") : Color.white;
            tintBlock = new MaterialPropertyBlock();
        }
        float tone = !want ? 1f : blown ? 0.5f + 0.1f * Mathf.Sin(Time.time * 14f) : 1.22f;   // the breath darkens it, looking at it lights it up a little
        for (int i = 0; i < tintRenderers.Length; i++)
        {
            if (tintRenderers[i] == null) continue;
            if (want) { tintRenderers[i].GetPropertyBlock(tintBlock); tintBlock.SetColor("_BaseColor", new Color(tintBase[i].r * tone, tintBase[i].g * tone, tintBase[i].b * tone, tintBase[i].a)); tintRenderers[i].SetPropertyBlock(tintBlock); }
            else tintRenderers[i].SetPropertyBlock(null);
        }
        tintOn = want;
    }

    private void UpdateDoor()
    {
        if (doorPivot == null) return;
        doorAngle = Mathf.MoveTowards(doorAngle, doorOpen.Value ? DoorOpenDegrees : 0f, 280f * Time.deltaTime);
        doorPivot.localRotation = Quaternion.Euler(0f, -doorAngle, 0f);
        if (doorCollider != null) doorCollider.enabled = doorAngle < 12f;   // an open door lets everybody through
    }

    private void Update()
    {
        if (!IsSpawned) return;
        UpdateDoor();
        UpdateBlowTint();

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
