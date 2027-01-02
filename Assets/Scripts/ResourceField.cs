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

    [System.Serializable]
    private struct Visual
    {
        [Tooltip("Models to use (one is picked per object, the same on every peer). Empty = the built-in placeholder shapes.")]
        public Mesh[] meshes;
        public Material material;
        [Tooltip("Uniform scale applied to the model (the models are about 1 m).")]
        public float scale;
    }

    [Header("Models (optional: leave empty for the old placeholder shapes)")]
    [SerializeField] private Visual twigVisual;
    [SerializeField] private Visual pebbleVisual;
    [SerializeField] private Visual logVisual;
    [SerializeField] private Visual rockVisual;
    [SerializeField] private Visual hayBundleVisual;
    [SerializeField] private Visual hayPileVisual;

    private Visual VisualOf(ResourceType t)
    {
        switch (t)
        {
            case ResourceType.Twig: return twigVisual;
            case ResourceType.Pebble: return pebbleVisual;
            case ResourceType.Log: return logVisual;
            case ResourceType.Rock: return rockVisual;
            case ResourceType.HayBundle: return hayBundleVisual;
            default: return hayPileVisual;
        }
    }

    [Header("Placement (chosen once by the server when the match starts)")]
    [Tooltip("How many of each type spawn: a random number between min and max (inclusive).")]
    [SerializeField] private Vector2Int twigCount = new Vector2Int(162, 234);
    [SerializeField] private Vector2Int pebbleCount = new Vector2Int(126, 198);
    [SerializeField] private Vector2Int logCount = new Vector2Int(14, 24);
    [SerializeField] private Vector2Int rockCount = new Vector2Int(12, 22);
    [SerializeField] private Vector2Int hayBundleCount = new Vector2Int(36, 72);
    [SerializeField] private Vector2Int hayPileCount = new Vector2Int(10, 17);
    [SerializeField] private float halfExtent = 37f;
    [Tooltip("Spawn points are on a circle of this radius; nothing is placed within spawnClearRadius of them.")]
    [SerializeField] private float spawnCircleRadius = 3f;
    [SerializeField] private float spawnClearRadius = 2.5f;

    [Header("Sparkle on collectables (so they stand out from decoration of the same shape)")]
    [Tooltip("The twinkling star material (CollectSparkle shader). Empty = no sparkles.")]
    [SerializeField] private Material sparkleMaterial;
    [SerializeField] private bool sparklePebbles = true;
    [SerializeField] private bool sparkleRocks = true;
    [SerializeField] private bool sparkleLogs = true;
    [SerializeField] private bool sparkleHayPiles = true;
    [Tooltip("The small things too: twigs and small hay bundles (smaller stars).")]
    [SerializeField] private bool sparkleTwigs = true;
    [SerializeField] private bool sparkleHayBundles = true;
    [Tooltip("Size of the star on a twig and on a small hay bundle, metres.")]
    [SerializeField] private Vector2 sparkleSmall = new Vector2(0.5f, 0.56f);
    [Tooltip("Size of the star in metres: pebble, rock, log, hay pile.")]
    [SerializeField] private Vector4 sparkleSizes = new Vector4(0.28f, 0.7f, 0.5f, 0.7f);
    private Mesh quadMesh;

    [Header("Pickaxe (from the cave)")]
    [Tooltip("Gathering SPEED multiplier of a Pig with the cave pickaxe, for stone (1.2 = +20% speed). The time is divided by it. All gathering bonuses work the same way and multiply each other.")]
    [SerializeField, Range(1f, 3f)] private float pickaxeStoneSpeed = 1.2f;
    [Header("How much of each resource lies in the forest (the rest is on the plain)")]
    [SerializeField, Range(0f, 1f)] private float hayInForest = 0.15f;
    [SerializeField, Range(0f, 1f)] private float woodInForest = 0.55f;
    [SerializeField, Range(0f, 1f)] private float stoneInForest = 0.75f;
    [Tooltip("The band, in metres from the edge of the plain: negative = inside the plain, positive = into the forest.")]
    [SerializeField] private Vector2 forestBand = new Vector2(-2f, 18f);

    [Header("Gathering")]
    [SerializeField] private float interactDistance = 3f;
    [SerializeField] private float smallGatherSeconds = 0.5f;
    [SerializeField] private float largeGatherSeconds = 3.5f;
    [Tooltip("Gather time multipliers by material (wood is the base values above). Hay is quickest, stone slowest: 1 : 1.5 : 2.5 of the hay time.")]
    [SerializeField] private float hayTimeFactor = 0.6f;
    [SerializeField] private float stoneTimeFactor = 1.5f;
    [Header("Apple buff (wood gathering)")]
    [Tooltip("Gathering SPEED multiplier of the Apple buff, for Twigs and Logs (1.10 = +10% speed). The time is divided by it.")]
    [SerializeField, Range(1f, 3f)] private float appleWoodSpeed = 1.10f;
    [Tooltip("Gathering SPEED multiplier of the FASTER GATHERING augment, for everything (1.10 = +10% speed).")]
    [SerializeField, Range(1f, 3f)] private float augmentGatherSpeed = 1.10f;
    [Tooltip("Extra distance the SERVER allows on top of interactDistance (network latency, object size).")]
    [SerializeField] private float serverDistanceTolerance = 1.8f;

    [Header("Rewards")]
    [Tooltip("Twig: Wood, inclusive random range.")]
    [SerializeField] private Vector2Int twigWood = new Vector2Int(1, 2);
    [Tooltip("Pebble: Stone, inclusive random range.")]
    [SerializeField] private Vector2Int pebbleStone = new Vector2Int(1, 2);
    [Tooltip("Large rewards: inclusive random range PER gather (each node has several charges).")]
    [SerializeField] private Vector2Int logWood = new Vector2Int(5, 10);
    [SerializeField] private Vector2Int rockStone = new Vector2Int(5, 10);
    [Tooltip("Hay bundle: Hay, inclusive random range.")]
    [SerializeField] private Vector2Int hayBundleHay = new Vector2Int(1, 2);
    [SerializeField] private Vector2Int hayPileHay = new Vector2Int(5, 10);
    [Tooltip("Shared charges per Fallen Log / Large Rock / Large Hay Pile (shared by ALL players).")]
    [SerializeField] private int largeCharges = 3;

    [Header("Large resources: respawn in place after depletion (server controlled)")]
    [SerializeField] private float largeRespawnSeconds = 60f;
    [Tooltip("A respawn waits while a player stands this close (plus the object's size), or a building is in the way.")]
    [SerializeField] private float respawnPlayerClearance = 1.2f;

    [Header("Small resources: replenishment at new random positions (server controlled)")]
    [Tooltip("Every this many seconds the server counts the small resources and refills any type that is below its maximum.")]
    [SerializeField] private float replenishIntervalSeconds = 60f;
    [Tooltip("Maximum number of each small type that can exist at once. 0 = the number placed at the start of the match.")]
    [SerializeField] private int twigMax = 0;
    [SerializeField] private int pebbleMax = 0;
    [SerializeField] private int hayBundleMax = 0;
    [Tooltip("Placement picks the most isolated of this many valid random spots, which spreads resources evenly instead of clumping.")]
    [SerializeField] private int evenSpreadSamples = 8;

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
    // Where each slot currently is. Filled by the server at the start of the match; changes when the server moves a
    // depleted small resource to a new random spot during replenishment. Replicated to everyone.
    private readonly NetworkList<Vector3> slotPositions = new NetworkList<Vector3>();
    // The server picks this once when the match starts; every peer derives the same counts and positions from it.
    private readonly NetworkVariable<int> layoutSeed = new NetworkVariable<int>(0);
    private readonly List<Node> nodes = new List<Node>();
    private readonly Dictionary<Collider, int> byCollider = new Dictionary<Collider, int>();
    private readonly List<Vector2> trunkPositions = new List<Vector2>();
    private readonly List<float> trunkRadii = new List<float>();
    private readonly int[] initialCount = new int[6];
    private float[] respawnAt = new float[0];
    private float respawnTimer, replenishTimer;
    private Mesh cylinder, sphere;

    /// <summary>How many slots of this type exist, and how many are currently in the world (server or client).</summary>
    public int SlotCount(ResourceType t) { int c = 0; for (int i = 0; i < nodes.Count; i++) if (nodes[i].type == t) c++; return c; }
    public int ActiveCount(ResourceType t) { int c = 0; for (int i = 0; i < nodes.Count; i++) if (nodes[i].type == t && Charges(i) > 0) c++; return c; }
    public int MaxCount(ResourceType t) => t == ResourceType.Twig ? (twigMax > 0 ? twigMax : initialCount[(int)t])
        : t == ResourceType.Pebble ? (pebbleMax > 0 ? pebbleMax : initialCount[(int)t])
        : (hayBundleMax > 0 ? hayBundleMax : initialCount[(int)t]);

    public bool Ready { get; private set; }
    public int NodeCount => nodes.Count;
    public float InteractDistance => interactDistance;
    public float PickaxeStoneSpeed => pickaxeStoneSpeed;
    public ResourceType TypeOf(int id) => nodes[id].type;
    public Vector3 PositionOf(int id) => nodes[id].position;
    public int Charges(int id) => id >= 0 && id < charges.Count ? charges[id] : 0;
    public bool IsLarge(int id) => IsLargeType(nodes[id].type);
    private static bool IsLargeType(ResourceType t) => t == ResourceType.Log || t == ResourceType.Rock || t == ResourceType.HayPile;
    /// <summary>The BASE duration (never changed by buffs).</summary>
    public float GatherSeconds(int id) => (IsLarge(id) ? largeGatherSeconds : smallGatherSeconds) * TimeFactor(nodes[id].type);
    private float TimeFactor(ResourceType t) => (t == ResourceType.HayBundle || t == ResourceType.HayPile) ? hayTimeFactor : (t == ResourceType.Pebble || t == ResourceType.Rock) ? stoneTimeFactor : 1f;

    /// <summary>
    /// The duration for one player: the base value, except while that player has the Apple buff. Then wood (Twigs and Logs) takes
    /// appleWoodSpeed (as a speed multiplier). Nothing else changes and no base value
    /// is ever overwritten, so when the buff ends the original durations apply again by themselves.
    /// </summary>
    public float GatherSecondsFor(int id, ResourceGatherer who)
    {
        float speed = 1f;   // every gathering bonus is a speed multiplier; they multiply each other (PROVISIONAL) and the time is the base time divided by the total
        var type = nodes[id].type; bool stone = type == ResourceType.Pebble || type == ResourceType.Rock;
        if (who != null && who.TryGetComponent(out FirstPersonController pig))
        {
            if (stone && pig.HasPickaxe) speed *= pickaxeStoneSpeed;
            if (pig.HasPerk(FirstPersonController.PerkGather)) speed *= augmentGatherSpeed;
            speed *= pig.SkillGatherFactor(stone ? FirstPersonController.SkillStone : type == ResourceType.Twig || type == ResourceType.Log ? FirstPersonController.SkillWood : FirstPersonController.SkillHay);
        }
        if (who != null && who.TryGetComponent(out AppleBuff buff) && buff.IsActive && (type == ResourceType.Twig || type == ResourceType.Log)) speed *= appleWoodSpeed;
        return GatherSeconds(id) / speed;
    }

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
            slotPositions.Clear();
            respawnAt = new float[nodes.Count];
            replenishTimer = 0f;
            for (int i = 0; i < nodes.Count; i++) { charges.Add((byte)MaxCharges(nodes[i].type)); slotPositions.Add(nodes[i].position); }
        }
        charges.OnListChanged += OnChargesChanged;
        slotPositions.OnListChanged += OnPositionsChanged;
        ApplyAll();
        Ready = true;
    }

    public override void OnNetworkDespawn()
    {
        Ready = false;
        charges.OnListChanged -= OnChargesChanged;
        slotPositions.OnListChanged -= OnPositionsChanged;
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

        trunkPositions.Clear(); trunkRadii.Clear();
        if (forest != null)
        {
            var tp = forest.TrunkPositions; var tr = forest.TrunkRadii;
            for (int i = 0; i < tp.Count; i++) { trunkPositions.Add(tp[i]); trunkRadii.Add(tr[i]); }
        }
        var props = FindAnyObjectByType<PropField>();
        if (forest != null) forest.AppendPathFootprints(trunkPositions, trunkRadii);   // the paths stay clear of collectables
        if (props != null) props.AppendFootprints(trunkPositions, trunkRadii);   // decoration sites are obstacles too
        var bushField = FindAnyObjectByType<BushField>();
        if (bushField != null) bushField.AppendFootprints(trunkPositions, trunkRadii);   // nothing collectable under a bush (it could not be reached)
        var trunkPos = trunkPositions; var trunkRad = trunkRadii;

        var rng = new System.Random(seed);
        // Large objects first, so they find room; small ones fill in around them.
        Place(ResourceType.Log, RollCount(logCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.Rock, RollCount(rockCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.HayPile, RollCount(hayPileCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.Twig, RollCount(twigCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.Pebble, RollCount(pebbleCount, rng), rng, trunkPos, trunkRad);
        Place(ResourceType.HayBundle, RollCount(hayBundleCount, rng), rng, trunkPos, trunkRad);

        System.Array.Clear(initialCount, 0, initialCount.Length);
        foreach (var n in nodes) initialCount[(int)n.type]++;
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
        int samples = Mathf.Max(1, evenSpreadSamples);
        for (int n = 0; n < count; n++)
        {
            bool edgeBound = rng.NextDouble() < ForestShare(type);   // this one goes into the forest, near its edge
            // "Best candidate" placement: gather a few valid random spots and keep the one furthest from everything
            // already placed. Pure random placement clumps; this fills the gaps and spreads resources evenly, while
            // staying random. Every peer makes exactly the same random draws, so all peers get the same layout.
            bool found = false; Vector2 best = Vector2.zero; float bestScore = -1f, bestYaw = 0f, bestVar = 1f;
            int valid = 0;
            for (int attempt = 0; attempt < 300 && valid < samples; attempt++)
            {
                float x = (float)(rng.NextDouble() * 2.0 - 1.0) * halfExtent;
                float z = (float)(rng.NextDouble() * 2.0 - 1.0) * halfExtent;
                float yaw = (float)rng.NextDouble() * 360f;
                float variation = 0.85f + (float)rng.NextDouble() * 0.3f;
                var p = new Vector2(x, z);

                if (edgeBound && !InStoneBand(p)) continue;
                if (BlocksPlacement(p, radius, trunkPos, trunkRad, -1)) continue;
                valid++;
                float score = ClearanceFromNodes(p, -1);
                if (score > bestScore) { bestScore = score; best = p; bestYaw = yaw; bestVar = variation; found = true; }
            }
            if (found) AddNode(type, best, bestYaw, radius, bestVar);
        }
    }

    /// <summary>Distance from p to the nearest existing node (bigger = more isolated). ignoreSlot is skipped.</summary>
    private float ClearanceFromNodes(Vector2 p, int ignoreSlot)
    {
        float best = 1e9f;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (i == ignoreSlot) continue;
            if (ignoreSlot >= 0 && Charges(i) <= 0 && !IsLarge(i)) continue;   // an empty small slot is not in the world right now
            var q = new Vector2(nodes[i].position.x, nodes[i].position.z);
            best = Mathf.Min(best, Vector2.Distance(p, q) - nodes[i].radius);
        }
        return best;
    }

    /// <summary>True if a resource of this radius cannot stand at p. ignoreSlot (>= 0) is the slot being moved.</summary>
    private bool BlocksPlacement(Vector2 p, float radius, List<Vector2> trunkPos, List<float> trunkRad, int ignoreSlot)
    {
        for (int s = 0; s < 4; s++)
        {
            float a = s * 90f * Mathf.Deg2Rad;
            var spawn = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * spawnCircleRadius;
            if ((p - spawn).sqrMagnitude < (spawnClearRadius + radius) * (spawnClearRadius + radius)) return true;
        }
        for (int i = 0; i < trunkPos.Count; i++)
        {
            // the visible trunk (with its flared base) is wider than its collider: keep resources well clear, large ones further
            float r = trunkRad[i] * 1.6f + radius + (radius > 1f ? 0.9f : 0.5f);
            if ((p - trunkPos[i]).sqrMagnitude < r * r) return true;
        }
        for (int i = 0; i < nodes.Count; i++)
        {
            if (i == ignoreSlot) continue;
            // While moving a small resource (ignoreSlot >= 0) only objects that are in the world right now count.
            if (ignoreSlot >= 0 && Charges(i) <= 0 && !IsLargeType(nodes[i].type)) continue;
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

        // A real model replaces the placeholder shape: it stands on the ground (its lowest point at y = 0) and turns around the vertical axis only.
        var visual = VisualOf(type);
        bool model = visual.meshes != null && visual.meshes.Length > 0 && visual.meshes[nodes.Count % visual.meshes.Length] != null;
        if (model)
        {
            mesh = visual.meshes[nodes.Count % visual.meshes.Length];
            if (visual.material != null) material = visual.material;
            float s = Mathf.Max(0.01f, visual.scale) * v;
            scale = Vector3.one * s; euler = new Vector3(0f, yaw, 0f);
            y = -mesh.bounds.min.y * s;
        }

        go.transform.localPosition = new Vector3(p.x, y, p.y);
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material;
        // Cheap, visually identical savings: resource objects are plain lit boxes, they need no probe sampling or motion vectors.
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        mr.shadowCastingMode = (type == ResourceType.Twig || type == ResourceType.Pebble) ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;

        // Small objects: a slightly generous trigger box (easy to aim at, never blocks movement).
        // Large objects: a solid box so players cannot walk through them.
        var box = go.AddComponent<BoxCollider>();
        if (model)
        {
            var b = mesh.bounds;
            box.center = b.center;
            box.size = solid ? b.size * 0.95f : Vector3.Max(b.size * 1.3f, Vector3.one * (0.9f / scale.x));   // small things get a generous trigger
        }
        else switch (type)
        {
            case ResourceType.Twig: box.size = new Vector3(3f, 2f, 3f); break;
            case ResourceType.Pebble: box.size = new Vector3(1.4f, 1.6f, 1.4f); break;
            case ResourceType.HayBundle: box.size = new Vector3(1.2f, 1.2f, 1.2f); break;
            case ResourceType.HayPile: box.size = Vector3.one * 0.95f; break;
            case ResourceType.Log: box.size = new Vector3(1.05f, 2f, 1.05f); break;
            default: box.size = Vector3.one * 0.95f; break;
        }
        box.isTrigger = !solid;

        // a small twinkling star above the things that can be collected
        if (sparkleMaterial != null && SparkleSize(type, out float sparkleSize))
        {
            if (quadMesh == null) { var q = GameObject.CreatePrimitive(PrimitiveType.Quad); quadMesh = q.GetComponent<MeshFilter>().sharedMesh; Destroy(q); }
            var star = new GameObject("Sparkle") { hideFlags = HideFlags.DontSave };
            star.transform.SetParent(go.transform, false);
            float parentScale = Mathf.Max(0.0001f, scale.x);
            star.transform.localPosition = model ? new Vector3(mesh.bounds.center.x, mesh.bounds.max.y + (type == ResourceType.Twig || type == ResourceType.HayBundle ? 0.95f : 0.18f) / parentScale, mesh.bounds.center.z) : new Vector3(0f, 0.8f, 0f);   // small things get their star higher, above the grass
            star.transform.localScale = Vector3.one * (sparkleSize / parentScale);
            star.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var sr = star.AddComponent<MeshRenderer>(); sr.sharedMaterial = sparkleMaterial;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; sr.receiveShadows = false;
            sr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; sr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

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

    private void OnPositionsChanged(NetworkListEvent<Vector3> e)
    {
        if (e.Type == NetworkListEvent<Vector3>.EventType.Value) ApplyPosition(e.Index);
        else for (int i = 0; i < nodes.Count; i++) ApplyPosition(i);
    }

    /// <summary>Moves a slot's object to the position the server says it has (only differs after a replenishment).</summary>
    private void ApplyPosition(int i)
    {
        if (i < 0 || i >= nodes.Count || i >= slotPositions.Count || nodes[i].go == null) return;
        var target = slotPositions[i];
        var n = nodes[i];
        if ((new Vector2(n.position.x, n.position.z) - new Vector2(target.x, target.z)).sqrMagnitude < 0.0001f) return;
        var lp = n.go.transform.localPosition; lp.x = target.x; lp.z = target.z; n.go.transform.localPosition = lp;
        n.position = new Vector3(target.x, n.position.y, target.z);
        nodes[i] = n;
    }

    private void ApplyAll() { for (int i = 0; i < nodes.Count; i++) ApplyNode(i); }

    private void ApplyNode(int i)
    {
        if (i < 0 || i >= nodes.Count || nodes[i].go == null) return;
        ApplyPosition(i);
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

    /// <summary>True if this collider belongs to a SMALL gatherable (Twig, Pebble, Small Hay): those never block building.</summary>
    public bool IsSmallPickup(Collider collider) => byCollider.TryGetValue(collider, out int id) && !IsLarge(id);

    /// <summary>
    /// Server only. Removes (empties) the small pickups whose colliders overlap this box, e.g. under a new Foundation.
    /// Large resources are never touched. The slot is replenished elsewhere by the normal 60 s top-up.
    /// Returns how many were removed.
    /// </summary>
    public int ServerClearSmallInArea(Vector3 center, Vector3 halfExtents, Quaternion rotation)
    {
        if (!IsServer || !IsSpawned) return 0;
        int removed = 0;
        foreach (var col in Physics.OverlapBox(center, halfExtents, rotation, ~0, QueryTriggerInteraction.Collide))
        {
            if (!byCollider.TryGetValue(col, out int id) || IsLarge(id) || Charges(id) <= 0) continue;
            charges[id] = 0;
            removed++;
        }
        return removed;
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
            case ResourceType.Log: wood = Random.Range(logWood.x, logWood.y + 1); break;
            case ResourceType.Rock: stone = Random.Range(rockStone.x, rockStone.y + 1); break;
            case ResourceType.HayBundle: hay = Random.Range(hayBundleHay.x, hayBundleHay.y + 1); break;
            default: hay = Random.Range(hayPileHay.x, hayPileHay.y + 1); break;
        }

        byte left = (byte)(charges[id] - 1);
        charges[id] = left;
        inventory.ServerAdd(wood, stone, hay);
        // Large resources come back in place after a delay. Small ones do not: they are replenished (see below).
        if (left == 0 && IsLarge(id)) respawnAt[id] = Time.time + largeRespawnSeconds;
        return true;
    }

    private void Update()
    {
        if (!IsServer || !Ready) return;

        replenishTimer += Time.deltaTime;
        if (replenishTimer >= replenishIntervalSeconds) { replenishTimer = 0f; ServerReplenishSmall(); }

        respawnTimer += Time.deltaTime;
        if (respawnTimer < 0.5f) return;
        respawnTimer = 0f;

        for (int i = 0; i < nodes.Count; i++)
        {
            if (!IsLarge(i)) continue;                                              // small ones are handled by replenishment
            if (charges[i] > 0 || Time.time < respawnAt[i]) continue;
            if (PlayerNear(nodes[i]) || BuildingNear(nodes[i].position, nodes[i].radius)) { respawnAt[i] = Time.time + 2f; continue; } // try again shortly
            charges[i] = (byte)MaxCharges(nodes[i].type);
        }
    }

    /// <summary>
    /// Server only. Counts the small resources that exist; for each type below its maximum, puts depleted slots back
    /// into the world at NEW random valid positions until the maximum is reached. Nothing spawns when the maximum
    /// is already reached, so the number of small resources can never grow beyond it.
    /// </summary>
    public int ServerReplenishSmall()
    {
        if (!IsServer || !Ready) return 0;
        int spawned = 0;
        foreach (var type in new[] { ResourceType.Twig, ResourceType.Pebble, ResourceType.HayBundle })
        {
            int need = MaxCount(type) - ActiveCount(type);
            for (int i = 0; i < nodes.Count && need > 0; i++)
            {
                if (nodes[i].type != type || charges[i] > 0) continue;               // only empty slots of this type
                if (!TryFindSpot(i, out Vector3 spot)) continue;                      // no valid spot found: try again next time
                slotPositions[i] = spot;                                              // move first, then show
                charges[i] = (byte)MaxCharges(type);
                need--; spawned++;
            }
        }
        return spawned;
    }

    /// <summary>A random valid position for this small slot: not in trees, spawn pads, resources, players or buildings.</summary>
    private bool TryFindSpot(int slot, out Vector3 spot)
    {
        spot = Vector3.zero;
        bool edgeBound = Random.value < ForestShare(nodes[slot].type);
        float radius = nodes[slot].radius;
        int samples = Mathf.Max(1, evenSpreadSamples);
        bool found = false; float bestScore = -1f; Vector2 best = Vector2.zero; int valid = 0;
        for (int attempt = 0; attempt < 400 && valid < samples; attempt++)
        {
            var p = new Vector2(Random.Range(-halfExtent, halfExtent), Random.Range(-halfExtent, halfExtent));
            if (edgeBound && !InStoneBand(p)) continue;
            if (!HasGround(p)) continue;
            if (BlocksPlacement(p, radius, trunkPositions, trunkRadii, slot)) continue;
            if (PlayerNearPoint(p, radius) || BuildingNear(new Vector3(p.x, 0f, p.y), radius)) continue;
            valid++;
            float score = ClearanceFromNodes(p, slot);       // prefer the most isolated spot: keeps the spread even
            if (score > bestScore) { bestScore = score; best = p; found = true; }
        }
        if (found) spot = new Vector3(best.x, nodes[slot].position.y, best.y);
        return found;
    }

    private bool SparkleSize(ResourceType type, out float size)
    {
        size = 0f;
        switch (type)
        {
            case ResourceType.Pebble: size = sparkleSizes.x; return sparklePebbles;
            case ResourceType.Rock: size = sparkleSizes.y; return sparkleRocks;
            case ResourceType.Log: size = sparkleSizes.z; return sparkleLogs;
            case ResourceType.HayPile: size = sparkleSizes.w; return sparkleHayPiles;
            case ResourceType.Twig: size = sparkleSmall.x; return sparkleTwigs;
            case ResourceType.HayBundle: size = sparkleSmall.y; return sparkleHayBundles;
            default: return false;
        }
    }

    /// <summary>The share of this resource type that is placed in the forest: hay 15%, wood 55%, stone 75% (so the plain holds 85% / 45% / 25%).</summary>
    private float ForestShare(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.HayBundle: case ResourceType.HayPile: return hayInForest;
            case ResourceType.Twig: case ResourceType.Log: return woodInForest;
            default: return stoneInForest;
        }
    }

    /// <summary>True if p lies in the stone band just beyond the edge of the plain.</summary>
    private bool InStoneBand(Vector2 p)
    {
        if (forest == null) return true;
        var c = forest.CenterXZ;
        float outwards = Vector2.Distance(p, c) - forest.PlainRadiusToward(p.x, p.y);
        return outwards >= forestBand.x && outwards <= forestBand.y;
    }

    /// <summary>Safety: a new position must have the ground under it (nothing may appear in empty space).</summary>
    private static bool HasGround(Vector2 p)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 60f, p.y), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.gameObject.name == "Ground") return true;
        return false;
    }

    private bool PlayerNearPoint(Vector2 p, float radius)
    {
        var manager = NetworkManager;
        if (manager == null) return false;
        float limit = radius + respawnPlayerClearance;
        foreach (var client in manager.ConnectedClientsList)
        {
            var player = client.PlayerObject;
            if (player == null) continue;
            var d = new Vector2(player.transform.position.x, player.transform.position.z) - p;
            if (d.sqrMagnitude < limit * limit) return true;
        }
        return false;
    }

    /// <summary>True if a player-built structure overlaps the spot (a resource must never appear inside a building).</summary>
    private static bool BuildingNear(Vector3 position, float radius)
    {
        foreach (var col in Physics.OverlapSphere(new Vector3(position.x, 0.5f, position.z), radius + 0.3f, ~0, QueryTriggerInteraction.Ignore))
            if (col.GetComponentInParent<BuildingPiece>() != null) return true;
        return false;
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
