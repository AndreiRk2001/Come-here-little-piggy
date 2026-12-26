using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Apple trees. A configurable number of the forest's trees are Apple Trees (chosen with a fixed seed, so every peer
/// picks the same ones). Their apples are small spheres on the branches that slowly grow (about +10%) and change colour
/// green -> yellow/orange -> red. Nothing about the growth is networked: it is computed from the synchronised server
/// clock, so every peer sees the same thing.
///
/// Falling is server-only: every random interval the server lets ONE apple drop, but only while fewer than
/// maxFallenApples are lying on the ground in the whole world, and each fallen apple is removed after its lifetime.
/// A fallen apple is a networked object (FallenApple); its spawn tells every peer to hide that branch apple, and the
/// branch grows a new one after a pause.
/// </summary>
public class AppleTrees : NetworkBehaviour
{
    [Header("Apple trees")]
    [SerializeField] private ForestGenerator forest;
    [Tooltip("How many of the forest's trees are Apple Trees.")]
    [SerializeField] private int appleTreeCount = 57;
    [Tooltip("Each Apple Tree gets a random number of apples between these (inclusive). 57 trees x 1-2 = about 86 apples, 15% more than before (75).")]
    [SerializeField] private int applesPerTreeMin = 1;
    [SerializeField] private int applesPerTreeMax = 2;
    [SerializeField] private int seed = 777;
    [Tooltip("Foliage attachment points baked from the tree models (see AppleAnchorSet). Apples only grow where this says there are leaves.")]
    [SerializeField] private AppleAnchorSet anchors;

    [Header("Growth / colour (UNDEFINED IN THE DESIGN: placeholder times)")]
    [Tooltip("Seconds for an apple to go from small and green to full size and red.")]
    [SerializeField] private float ripenSeconds = 180f;
    [Tooltip("Apples of one tree do not all start together: each starts up to this fraction of ripenSeconds late.")]
    [SerializeField, Range(0f, 1f)] private float startStagger = 0.25f;
    [Tooltip("After an apple falls, its branch stays empty this long, then grows a new green apple.")]
    [SerializeField] private float regrowDelaySeconds = 30f;
    [Tooltip("Size of a branch apple (diameter in metres) before it grows.")]
    [SerializeField] private float appleDiameter = 0.375f;   // was 0.5: exactly 25% smaller

    [Header("Fallen apples (server)")]
    [SerializeField] private GameObject fallenApplePrefab;
    [Tooltip("Random time between two apple drops (seconds): min, max. UNDEFINED IN THE DESIGN: placeholder.")]
    [SerializeField] private Vector2 fallIntervalSeconds = new Vector2(45f, 90f);   // rarer than before (was 20-45)
    [Tooltip("Never more than this many fallen apples on the whole map at once.")]
    [SerializeField] private int maxFallenApples = 5;
    [Tooltip("A fallen apple disappears after this many seconds.")]
    [SerializeField] private float fallenLifetime = 60f;

    // network: when the match's apples started growing (server clock), so late joiners agree
    private readonly NetworkVariable<double> growthStart = new NetworkVariable<double>(0d);

    private class Slot
    {
        public Transform visual;
        public MeshRenderer renderer;
        public Vector3 worldPosition;
        public double epoch;        // visible and growing from this server time on
    }
    private readonly List<Slot> slots = new List<Slot>();
    private Material sharedMaterial;
    private MaterialPropertyBlock block;
    private bool built;
    private float nextVisualUpdate;
    private Transform root;
    private readonly Dictionary<int, double> pendingFalls = new Dictionary<int, double>();

    // server
    private readonly List<FallenApple> fallen = new List<FallenApple>();
    private float nextFallTime;

    public int SlotCount => slots.Count;
    public int FallenCount { get { fallen.RemoveAll(a => a == null || !a.IsSpawned); return fallen.Count; } }
    public int MaxFallen => maxFallenApples;
    public float FallenLifetime => fallenLifetime;

    // ------------------------------------------------------------------ shared look (also used by FallenApple)

    public static Color RipenessColor(float t)
    {
        t = Mathf.Clamp01(t);
        var green = new Color(0.30f, 0.70f, 0.15f);
        var amber = new Color(1.00f, 0.68f, 0.10f);
        var red = new Color(0.82f, 0.08f, 0.08f);
        // smooth blend: green -> yellow/orange over the first half, orange -> red over the second half
        return t < 0.5f ? Color.Lerp(green, amber, Smooth(t / 0.5f)) : Color.Lerp(amber, red, Smooth((t - 0.5f) / 0.5f));
    }

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    /// <summary>1.0 when small, 1.1 when fully grown.</summary>
    public static float GrowthScale(float t) => 1f + 0.10f * Mathf.Clamp01(t);

    public static Material MakeMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(shader) { hideFlags = HideFlags.DontSave };
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.6f);
        return m;
    }

    public static void SetColor(Material m, Color c) { if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); }

    // ------------------------------------------------------------------ lifecycle

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            growthStart.Value = NetworkManager.ServerTime.Time;
            nextFallTime = Time.time + Random.Range(fallIntervalSeconds.x, fallIntervalSeconds.y);
        }
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        BuildTrees();
    }

    public override void OnNetworkDespawn() => Cleanup();

    public override void OnDestroy()
    {
        Cleanup();
        base.OnDestroy();
    }

    private void Cleanup()
    {
        if (root != null) Destroy(root.gameObject);
        root = null;
        if (sharedMaterial != null) { Destroy(sharedMaterial); sharedMaterial = null; }
        slots.Clear();
        built = false;
    }

    private void BuildTrees()
    {
        if (built || forest == null) return;
        int total = forest.TreeCount;
        if (total == 0) return;

        root = new GameObject("AppleTreeApples") { hideFlags = HideFlags.DontSave }.transform;
        sharedMaterial = MakeMaterial();
        block = new MaterialPropertyBlock();
        var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        // Pick the Apple Trees with a fixed seed: every peer gets the same ones.
        var rng = new System.Random(seed);
        var order = new List<int>(total);
        for (int i = 0; i < total; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }

        int chosen = 0;
        foreach (int tree in order)
        {
            if (chosen >= appleTreeCount) break;
            if (!forest.TryGetTreeMatrix(tree, out var matrix, out int variant)) continue;
            if (anchors == null || anchors.Count(variant) < 8) continue;      // only trees that really have foliage to hang apples on
            chosen++;
            var set = anchors.variants[variant];
            float skin = appleDiameter * GrowthScale(1f) * 0.5f * 0.55f;       // an apple sits half out of the leaves, so it can be seen
            int count = rng.Next(Mathf.Max(1, applesPerTreeMin), Mathf.Max(applesPerTreeMin, applesPerTreeMax) + 1);
            for (int a = 0; a < count; a++)
            {
                // a random point on the foliage surface of this tree model, carried to this tree's position, size and lean
                int pick = rng.Next(set.points.Length);
                var normal = matrix.MultiplyVector(set.normals[pick]).normalized;
                var pos = matrix.MultiplyPoint3x4(set.points[pick]) + normal * skin;

                var go = new GameObject("Apple") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(root, false);
                go.transform.position = pos;
                go.AddComponent<MeshFilter>().sharedMesh = sphere;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = sharedMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                slots.Add(new Slot { visual = go.transform, renderer = r, worldPosition = pos, epoch = double.MaxValue });
            }
        }

        // the stagger is deterministic too (same rng sequence on every peer)
        double start = growthStart.Value;
        foreach (var s in slots) s.epoch = start + rng.NextDouble() * startStagger * ripenSeconds;
        foreach (var kv in pendingFalls) ApplyFall(kv.Key, kv.Value);
        pendingFalls.Clear();
        built = true;
    }

    // ------------------------------------------------------------------ every peer: look of the branch apples

    /// <summary>Called by each FallenApple when it appears (on every peer): that branch apple is gone for a while.</summary>
    public void NotifyFell(int slot, double fellAtServerTime)
    {
        if (!built) { pendingFalls[slot] = fellAtServerTime; return; }
        ApplyFall(slot, fellAtServerTime);
    }

    private void ApplyFall(int slot, double fellAt)
    {
        if (slot < 0 || slot >= slots.Count) return;
        slots[slot].epoch = fellAt + regrowDelaySeconds;
    }

    private float Ripeness(Slot s, double now) => Mathf.Clamp01((float)((now - s.epoch) / Mathf.Max(1f, ripenSeconds)));

    /// <summary>Ripeness (0..1) of a branch apple; negative while the branch is empty. For tests and the server's pick.</summary>
    public float SlotRipeness(int i) => i >= 0 && i < slots.Count && NetworkManager != null
        ? (NetworkManager.ServerTime.Time < slots[i].epoch ? -1f : Ripeness(slots[i], NetworkManager.ServerTime.Time)) : -1f;

    public (float scale, Color color, bool visible) SlotLook(int i)
    {
        double now = NetworkManager.ServerTime.Time; var s = slots[i];
        if (now < s.epoch) return (0f, Color.clear, false);
        float t = Ripeness(s, now);
        return (GrowthScale(t) * appleDiameter, RipenessColor(t), true);
    }

    private void UpdateVisuals()
    {
        double now = NetworkManager.ServerTime.Time;
        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            bool visible = now >= s.epoch;
            if (s.renderer.enabled != visible) s.renderer.enabled = visible;
            if (!visible) continue;
            float t = Ripeness(s, now);
            s.visual.localScale = Vector3.one * (appleDiameter * GrowthScale(t));
            s.renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", RipenessColor(t));
            s.renderer.SetPropertyBlock(block);
        }
    }

    // ------------------------------------------------------------------ server: falling

    private void Update()
    {
        if (!IsSpawned) return;
        if (!built) BuildTrees();
        if (built && Time.time >= nextVisualUpdate) { nextVisualUpdate = Time.time + 0.2f; UpdateVisuals(); }

        if (!IsServer || !built || fallenApplePrefab == null) return;
        double now = NetworkManager.ServerTime.Time;

        // each fallen apple disappears after its lifetime
        for (int i = fallen.Count - 1; i >= 0; i--)
        {
            var a = fallen[i];
            if (a == null || !a.IsSpawned) { fallen.RemoveAt(i); continue; }
            if (now - a.FellAt >= fallenLifetime) { fallen.RemoveAt(i); a.NetworkObject.Despawn(true); }
        }

        if (Time.time < nextFallTime) return;
        nextFallTime = Time.time + Random.Range(fallIntervalSeconds.x, fallIntervalSeconds.y);
        ServerDropOne();
    }

    /// <summary>Server only. Drops one apple from a random Apple Tree, unless the world limit is already reached.</summary>
    public bool ServerDropOne()
    {
        if (!IsServer || !built || fallenApplePrefab == null) return false;
        if (FallenCount >= maxFallenApples) return false;   // never more than the limit

        double now = NetworkManager.ServerTime.Time;
        var candidates = new List<int>();
        // only FULLY RED apples may fall
        for (int i = 0; i < slots.Count; i++) if (now >= slots[i].epoch && Ripeness(slots[i], now) >= 1f) candidates.Add(i);
        if (candidates.Count == 0) return false;

        SpawnFallen(candidates[Random.Range(0, candidates.Count)], now);
        return true;
    }

    private void SpawnFallen(int slot, double now)
    {
        var s = slots[slot];
        // it starts where it really hangs and falls with physics (FallenApple); no teleport to the ground
        var instance = Instantiate(fallenApplePrefab, s.worldPosition, Quaternion.identity);
        var apple = instance.GetComponent<FallenApple>();
        apple.ServerInit(slot, Ripeness(s, now));
        instance.GetComponent<NetworkObject>().Spawn();
        fallen.Add(apple);
    }

    /// <summary>Does the aim ray pass close to a hanging apple? (Apples have no colliders, so a thrown stone would aim past them at whatever is behind.)</summary>
    public bool TryAimApple(Ray ray, float maxDistance, out Vector3 point, out float distance)
    {
        point = default; distance = float.MaxValue;
        if (!built || NetworkManager == null) return false;
        double now = NetworkManager.ServerTime.Time;
        for (int i = 0; i < slots.Count; i++)
        {
            if (now < slots[i].epoch) continue;
            Vector3 wp = slots[i].worldPosition;
            float t = Vector3.Dot(wp - ray.origin, ray.direction);
            if (t < 1f || t > maxDistance || t >= distance) continue;
            if (Vector3.Distance(wp, ray.origin + ray.direction * t) > 0.5f) continue;   // close enough to the crosshair
            distance = t; point = wp;
        }
        return distance < float.MaxValue;
    }

    /// <summary>Server only: a stone touches a hanging apple (ripe or not): it falls. Returns true if one fell.</summary>
    public bool ServerKnockDown(Vector3 point, float radius)
    {
        if (!IsServer || !built || fallenApplePrefab == null) return false;
        double now = NetworkManager.ServerTime.Time;
        for (int i = 0; i < slots.Count; i++)
        {
            if (now < slots[i].epoch) continue;   // nothing hangs here now
            if (Vector3.Distance(point, slots[i].worldPosition) > radius + appleDiameter * 0.6f) continue;
            SpawnFallen(i, now);
            return true;
        }
        return false;
    }
}
