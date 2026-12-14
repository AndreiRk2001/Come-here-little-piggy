using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum ResourceType { Twig, Pebble, Log, Rock, HayBundle, HayPile }

/// <summary>
/// All gatherable resource objects in the forest, and the server-side rules for collecting them.
///
/// - Placement is deterministic (fixed seed, same code on every peer), so positions are never sent over the network;
///   they avoid spawn points, tree trunks and each other. Each object is one small GameObject with one collider.
/// - The only networked state is a NetworkList of remaining charges (0 = depleted / hidden). The server is the only
///   writer, so every client always shows the same state, and late joiners get the whole list on connect.
/// - Large objects have a shared charge count (not per player). The server processes requests one at a time, so
///   two players can never take the same last charge.
/// - The server decides everything about a collection: who may collect, reward, charge and inventory changes,
///   and respawn timing. Clients never report amounts.
/// </summary>
public class ResourceField : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private ForestGenerator forest;
    [Tooltip("Used for twigs and fallen logs.")]
    [SerializeField] private Material woodMaterial;
    [Tooltip("Used for pebbles and large rocks.")]
    [SerializeField] private Material stoneMaterial;
    [Tooltip("Used for hay bundles and large hay piles.")]
    [SerializeField] private Material hayMaterial;

    [Header("Placement (chosen once by the server when the match starts)")]
    [Tooltip("How many of each type spawn: a random number between min and max (inclusive).")]
    [SerializeField] private Vector2Int twigCount = new Vector2Int(90, 130);
    [SerializeField] private Vector2Int pebbleCount = new Vector2Int(70, 110);
    [SerializeField] private Vector2Int logCount = new Vector2Int(12, 20);
    [SerializeField] private Vector2Int rockCount = new Vector2Int(10, 18);
    [SerializeField] private Vector2Int hayBundleCount = new Vector2Int(20, 40);
    [SerializeField] private Vector2Int hayPileCount = new Vector2Int(8, 14);
    [SerializeField] private float halfExtent = 37f;
    [Tooltip("Spawn points are on a circle of this radius; nothing is placed within spawnClearRadius of them.")]
    [SerializeField] private float spawnCircleRadius = 3f;
    [SerializeField] private float spawnClearRadius = 2.5f;

    [Header("Gathering")]
    [SerializeField] private float interactDistance = 3f;
    [SerializeField] private float smallGatherSeconds = 4f;
    [SerializeField] private float largeGatherSeconds = 8f;
    [Tooltip("Extra distance the SERVER allows on top of interactDistance (network latency, object size).")]
    [SerializeField] private float serverDistanceTolerance = 1.8f;

    [Header("Rewards")]
    [Tooltip("Twig: Wood, inclusive random range.")]
    [SerializeField] private Vector2Int twigWood = new Vector2Int(1, 2);
    [Tooltip("Pebble: Stone, inclusive random range.")]
    [SerializeField] private Vector2Int pebbleStone = new Vector2Int(1, 2);
    [SerializeField] private int logWood = 5;
    [SerializeField] private int rockStone = 5;
    [Tooltip("Hay bundle: Hay, inclusive random range.")]
    [SerializeField] private Vector2Int hayBundleHay = new Vector2Int(1, 2);
    [SerializeField] private int hayPileHay = 5;
    [Tooltip("Shared charges per Fallen Log / Large Rock / Large Hay Pile (shared by ALL players).")]
    [SerializeField] private int largeCharges = 3;

    [Header("Respawn (server controlled)")]
    [SerializeField] private float smallRespawnSeconds = 60f;
    [SerializeField] private float largeRespawnSeconds = 60f;
    [Tooltip("A respawn waits while a player stands this close (plus the object's size).")]
    [SerializeField] private float respawnPlayerClearance = 1.2f;

    private struct Node
    {
        public ResourceType type;
        public Vector3 position;
        public float yaw;
        public float radius;          // footprint used for placement / respawn checks
        public GameObject go;
        public Collider collider;
        public Vector3 baseScale;
        public float baseY;
    }

    private readonly NetworkList<byte> charges = new NetworkList<byte>();
    // The server picks this once when the match starts; every peer derives the same counts and positions from it.
    private readonly NetworkVariable<int> layoutSeed = new NetworkVariable<int>(0);
    private readonly List<Node> nodes = new List<Node>();
    private readonly Dictionary<Collider, int> byCollider = new Dictionary<Collider, int>();
    private float[] respawnAt = new float[0];
    private float respawnTimer;
    private Mesh cylinder, sphere;

    public bool Ready { get; private set; }
    public int NodeCount => nodes.Count;
    public float InteractDistance => interactDistance;
    public ResourceType TypeOf(int id) => nodes[id].type;
    public Vector3 PositionOf(int id) => nodes[id].position;
    public int Charges(int id) => id >= 0 && id < charges.Count ? charges[id] : 0;
    public bool IsLarge(int id) => IsLargeType(nodes[id].type);
    private static bool IsLargeType(ResourceType t) => t == ResourceType.Log || t == ResourceType.Rock || t == ResourceType.HayPile;
    public float GatherSeconds(int id) => IsLarge(id) ? largeGatherSeconds : smallGatherSeconds;

    public bool TryGetNode(Collider collider, out int id) => byCollider.TryGetValue(collider, out id);

    // ------------------------------------------------------------------ spawn / despawn

    public override void OnNetworkSpawn()
    {
        // The server rolls the layout once, at the start of the match; clients read the same value.
        if (IsServer) layoutSeed.Value = Random.Range(1, int.MaxValue);
        Generate(layoutSeed.Value);

        if (IsServer)
        {
            charges.Clear();
            respawnAt = new float[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) charges.Add((byte)MaxCharges(nodes[i].type));
        }
        charges.OnListChanged += OnChargesChanged;
        ApplyAll();
        Ready = true;
    }

    public override void OnNetworkDespawn()
    {
        Ready = false;
        charges.OnListChanged -= OnChargesChanged;
        DestroyNodes();
    }

    private void DestroyNodes()
    {
        foreach (var n in nodes) if (n.go != null) Destroy(n.go);
        nodes.Clear();
        byCollider.Clear();
    }

    private int MaxCharges(ResourceType t) => IsLargeType(t) ? largeCharges : 1;

    // ------------------------------------------------------------------ placement (same on every peer)

    private void Generate(int seed)
    {
        DestroyNodes();
        if (cylinder == null) cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        if (sphere == null) sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        var trunkPos = new List<Vector2>(); var trunkRad = new List<float>();
        if (forest != null)
        {
            var tp = forest.TrunkPositions; var tr = forest.TrunkRadii;
            for (int i = 0; i < tp.Count; i++) { trunkPos.Add(tp[i]); trunkRad.Add(tr[i]); }
        }

        var rng = new System.Random(seed);
        // Large objects first, so they find room; small ones fill in around them.
        Place(ResourceType.Log, RollCount(logCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.Rock, RollCount(rockCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.HayPile, RollCount(hayPileCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.Twig, RollCount(twigCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.Pebble, RollCount(pebbleCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.HayBundle, RollCount(hayBundleCount, rng), rng, trunkPos, trunkRad);
    }

    /// <summary>Random count between the configured min and max (inclusive).</summary>
    private static int RollCount(Vector2Int range, System.Random rng)
    {
        int lo = Mathf.Max(0, Mathf.Min(range.x, range.y)), hi = Mathf.Max(range.x, range.y);
        return lo + rng.Next(hi - lo + 1);
    }

    private static float RadiusOf(ResourceType t)
    {
        switch (t)
        {
            case ResourceType.Log: return 1.6f;
            case ResourceType.Rock: return 1.3f;
            case ResourceType.HayPile: return 1.2f;
            case ResourceType.Twig: return 0.6f;
            case ResourceType.HayBundle: return 0.5f;
            default: return 0.35f;
        }
    }

    private void Place(ResourceType type, int count, System.Random rng, List<Vector2> trunkPos, List<float> trunkRad)
    {
        float radius = RadiusOf(type);
        for (int n = 0; n < count; n++)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * halfExtent;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * halfExtent;
                float yaw = (float)rng.NextDouble() * 360f;
                float variation = 0.85f + (float)rng.NextDouble() * 0.3f;
                var p = new Vector2(x, z);

                if (BlocksPlacement(p, radius, trunkPos, trunkRad)) continue;
                AddNode(type, p, yaw, radius, variation);
                break;
            }
        }
    }

    private bool BlocksPlacement(Vector2 p, float radius, List<Vector2> trunkPos, List<float> trunkRad)
    {
        for (int s = 0; s < 4; s++)
        {
            float a = s * 90f * Mathf.Deg2Rad;
            var spawn = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * spawnCircleRadius;
            if ((p - spawn).sqrMagnitude < (spawnClearRadius + radius) * (spawnClearRadius + radius)) return true;
        }
        for (int i = 0; i < trunkPos.Count; i++)
        {
            float r = trunkRad[i] + radius + 0.4f;
            if ((p - trunkPos[i]).sqrMagnitude < r * r) return true;
        }
        for (int i = 0; i < nodes.Count; i++)
        {
            var q = new Vector2(nodes[i].position.x, nodes[i].position.z);
            float r = nodes[i].radius + radius + 0.25f;
            if ((p - q).sqrMagnitude < r * r) return true;
        }
        return false;
    }

    private void AddNode(ResourceType type, Vector2 p, float yaw, float radius, float v)
    {
        var go = new GameObject("Resource_" + type + "_" + nodes.Count) { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(transform, false);

        Mesh mesh; Material material; Vector3 scale, euler; float y; bool solid;
        switch (type)
        {
            case ResourceType.Twig:   mesh = cylinder; material = woodMaterial;  scale = new Vector3(0.12f, 0.5f, 0.12f) * v; scale.y = 0.5f * v; euler = new Vector3(90f, yaw, 0f); y = 0.07f; solid = false; break;
            case ResourceType.Pebble: mesh = sphere;   material = stoneMaterial; scale = new Vector3(0.45f, 0.28f, 0.38f) * v; euler = new Vector3(0f, yaw, 0f); y = 0.1f; solid = false; break;
            case ResourceType.Log:    mesh = cylinder; material = woodMaterial;  scale = new Vector3(0.8f, 1.5f, 0.8f) * v; euler = new Vector3(90f, yaw, 0f); y = 0.4f * v; solid = true; break;
            case ResourceType.HayBundle: mesh = cylinder; material = hayMaterial; scale = new Vector3(0.7f, 0.45f, 0.7f) * v; euler = new Vector3(90f, yaw, 0f); y = 0.35f * v; solid = false; break;
            case ResourceType.HayPile:   mesh = sphere;   material = hayMaterial; scale = new Vector3(2.0f, 1.4f, 2.0f) * v; euler = new Vector3(0f, yaw, 0f); y = 0.5f * v; solid = true; break;
            default:                  mesh = sphere;   material = stoneMaterial; scale = new Vector3(2.2f, 1.5f, 2.0f) * v; euler = new Vector3(0f, yaw, 0f); y = 0.55f * v; solid = true; break;
        }

        go.transform.localPosition = new Vector3(p.x, y, p.y);
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material;
        mr.shadowCastingMode = (type == ResourceType.Twig || type == ResourceType.Pebble) ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;

        // Small objects: a slightly generous trigger box (easy to aim at, never blocks movement).
        // Large objects: a solid box so players cannot walk through them.
        var box = go.AddComponent<BoxCollider>();
        switch (type)
        {
            case ResourceType.Twig: box.size = new Vector3(3f, 2f, 3f); break;
            case ResourceType.Pebble: box.size = new Vector3(1.4f, 1.6f, 1.4f); break;
            case ResourceType.HayBundle: box.size = new Vector3(1.2f, 1.2f, 1.2f); break;
            case ResourceType.HayPile: box.size = Vector3.one * 0.95f; break;
            case ResourceType.Log: box.size = new Vector3(1.05f, 2f, 1.05f); break;
            default: box.size = Vector3.one * 0.95f; break;
        }
        box.isTrigger = !solid;

        int id = nodes.Count;
        nodes.Add(new Node { type = type, position = go.transform.position, yaw = yaw, radius = radius, go = go, collider = box, baseScale = scale, baseY = y });
        byCollider[box] = id;
    }

    // ------------------------------------------------------------------ visual state (all peers)

    private void OnChargesChanged(NetworkListEvent<byte> e)
    {
        if (e.Type == NetworkListEvent<byte>.EventType.Value) ApplyNode(e.Index);
        else ApplyAll();
    }

    private void ApplyAll() { for (int i = 0; i < nodes.Count; i++) ApplyNode(i); }

    private void ApplyNode(int i)
    {
        if (i < 0 || i >= nodes.Count || nodes[i].go == null) return;
        var n = nodes[i];
        int c = Charges(i);
        n.go.SetActive(c > 0);
        if (c > 0 && IsLarge(i))
        {
            // Visibly shrinks as charges are used up (3 charges: 100%, 87%, 73%).
            float f = 0.6f + 0.4f * c / Mathf.Max(1, largeCharges);
            n.go.transform.localScale = n.baseScale * f;
            var lp = n.go.transform.localPosition; lp.y = n.baseY * f; n.go.transform.localPosition = lp;
        }
    }

    // ------------------------------------------------------------------ server: validation and collection

    /// <summary>Server only: may this player gather this node right now? (Everything except timing.)</summary>
    public bool ServerValidate(ResourceGatherer who, int id, out string reason)
    {
        reason = null;
        if (!IsServer || !Ready) { reason = "not server"; return false; }
        if (who == null || !who.IsSpawned) { reason = "no player"; return false; }
        if (id < 0 || id >= nodes.Count) { reason = "bad id"; return false; }
        if (!who.CanGatherNow) { reason = "player cannot gather (wolf / dead / no character)"; return false; }
        if (charges[id] <= 0) { reason = "depleted"; return false; }

        var eye = who.transform.position + Vector3.up * 1.6f;
        float distance = Vector3.Distance(eye, nodes[id].collider.ClosestPoint(eye));
        if (distance > interactDistance + serverDistanceTolerance) { reason = "out of range"; return false; }
        return true;
    }

    /// <summary>Server only. Consumes one charge and rewards the collecting player (and nobody else).</summary>
    public bool ServerTryCollect(ResourceGatherer who, int id, out string reason)
    {
        if (!ServerValidate(who, id, out reason)) return false;
        if (!who.TryGetComponent(out Inventory inventory)) { reason = "no inventory"; return false; }

        var n = nodes[id];
        int wood = 0, stone = 0, hay = 0;
        switch (n.type)
        {
            case ResourceType.Twig: wood = Random.Range(twigWood.x, twigWood.y + 1); break;
            case ResourceType.Pebble: stone = Random.Range(pebbleStone.x, pebbleStone.y + 1); break;
            case ResourceType.Log: wood = logWood; break;
            case ResourceType.Rock: stone = rockStone; break;
            case ResourceType.HayBundle: hay = Random.Range(hayBundleHay.x, hayBundleHay.y + 1); break;
            default: hay = hayPileHay; break;
        }

        byte left = (byte)(charges[id] - 1);
        charges[id] = left;
        inventory.ServerAdd(wood, stone, hay);
        if (left == 0) respawnAt[id] = Time.time + (IsLarge(id) ? largeRespawnSeconds : smallRespawnSeconds);
        return true;
    }

    private void Update()
    {
        if (!IsServer || !Ready) return;

        respawnTimer += Time.deltaTime;
        if (respawnTimer < 0.5f) return;
        respawnTimer = 0f;

        for (int i = 0; i < nodes.Count; i++)
        {
            if (charges[i] > 0 || Time.time < respawnAt[i]) continue;
            if (PlayerNear(nodes[i])) { respawnAt[i] = Time.time + 2f; continue; } // try again shortly
            charges[i] = (byte)MaxCharges(nodes[i].type);
        }
    }

    private bool PlayerNear(Node n)
    {
        var manager = NetworkManager;
        if (manager == null) return false;
        float limit = n.radius + respawnPlayerClearance;
        foreach (var client in manager.ConnectedClientsList)
        {
            var player = client.PlayerObject;
            if (player == null) continue;
            var d = player.transform.position - n.position; d.y = 0f;
            if (d.sqrMagnitude < limit * limit) return true;
        }
        return false;
    }
}
