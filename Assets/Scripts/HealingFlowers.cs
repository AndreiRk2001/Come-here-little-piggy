using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Rare healing flowers. At most maxFlowers stand on the map at a time, at random places on the plain and in the forest (never in the
/// cave). They first appear in the last minute of day 1; after that a new one may grow at any time while there are fewer than the
/// maximum. A Pig eats one with E (hold, like an apple): it heals healPerFlower hit points, one per second (not at once).
/// The server keeps the list (a NetworkList of ids and places); every peer shows a flower model at each place. The flowers are
/// plain objects, not NetworkObjects, so nothing new has to be spawned in the scene. Lives on the DayNightCycle scene object.
/// </summary>
public class HealingFlowers : NetworkBehaviour
{
    [SerializeField] private GameObject flowerPrefab;
    [Tooltip("The flower model is shown this many times bigger than its prefab (it is a small plant, the flower must be easy to see).")]
    [SerializeField] private float flowerScale = 1.5f;
    [SerializeField] private int maxFlowers = 3;
    [Tooltip("Hit points a flower gives back, over time.")]
    [SerializeField] private int healPerFlower = 10;
    [Tooltip("How many of them per second.")]
    [SerializeField] private float healPerSecond = 1f;

    [Header("When they grow")]
    [Tooltip("Day 1: the first flower appears when this many seconds of the day are left.")]
    [SerializeField] private float firstFlowerBeforeDayEnd = 60f;
    [Tooltip("Day 1: seconds between the first three.")]
    [SerializeField] private float firstSpacingSeconds = 20f;
    [Tooltip("After day 1: a new flower grows after a random time in this range (seconds), while there are fewer than the maximum.")]
    [SerializeField] private Vector2 regrowSeconds = new Vector2(25f, 50f);
    [Tooltip("Share of the flowers that grow on the open plain; the rest grow in the forest.")]
    [SerializeField, Range(0f, 1f)] private float plainShare = 0.65f;

    private struct FlowerData : INetworkSerializable, IEquatable<FlowerData>
    {
        public int id; public Vector3 position;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter { serializer.SerializeValue(ref id); serializer.SerializeValue(ref position); }
        public bool Equals(FlowerData other) => id == other.id && position == other.position;
    }

    private readonly NetworkList<FlowerData> flowers = new NetworkList<FlowerData>();
    private readonly Dictionary<int, GameObject> shown = new Dictionary<int, GameObject>();
    private DayNightCycle cycle;
    private ForestZone zone;
    private float nextSpawnAt;
    private int lastPhaseIndex = -1, nextId = 1;

    public int Count => flowers.Count;
    public int HealPerFlower => healPerFlower;
    public float HealPerSecond => healPerSecond;

    public override void OnNetworkSpawn()
    {
        flowers.OnListChanged += OnListChanged;
        RefreshAll();
    }

    public override void OnNetworkDespawn()
    {
        flowers.OnListChanged -= OnListChanged;
        foreach (var kv in shown) if (kv.Value != null) Destroy(kv.Value);
        shown.Clear();
        if (outlineInstance != null) { Destroy(outlineInstance); outlineInstance = null; }
        foreach (var bm in brightened) if (bm != null) Destroy(bm); brightened.Clear();
        if (orbMaterial != null) { Destroy(orbMaterial); orbMaterial = null; }
        orbs.Clear(); orbLights.Clear(); orbBaseY.Clear(); orbUnit.Clear();
    }

    private void OnListChanged(NetworkListEvent<FlowerData> e) => RefreshAll();

    private void RefreshAll()
    {
        var wanted = new HashSet<int>();
        foreach (var f in flowers)
        {
            wanted.Add(f.id);
            if (shown.ContainsKey(f.id) || flowerPrefab == null) continue;
            var go = Instantiate(flowerPrefab, f.position, Quaternion.Euler(0f, (f.id * 97) % 360, 0f));
            go.name = "HealingFlower"; go.transform.localScale = flowerPrefab.transform.localScale * flowerScale;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);   // nothing to bump into: it is only looked at
            Brighten(go); AddGlow(go); AddOrb(go);
            shown[f.id] = go;
        }
        var gone = new List<int>();
        foreach (var kv in shown) if (!wanted.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (int id in gone) { if (shown[id] != null) Destroy(shown[id]); shown.Remove(id); }
    }

    // The flower model itself is a little brighter (warm tint plus a faint glow), and a small flickering ball of light, about 0.2 m across,
    // floats just above it with a short-range light: the outline, the orb and the light together make it findable without being obvious.
    private readonly List<Material> brightened = new List<Material>();
    private Material orbMaterial;
    private readonly List<Transform> orbs = new List<Transform>();
    private readonly List<Light> orbLights = new List<Light>();
    private readonly List<float> orbBaseY = new List<float>(), orbUnit = new List<float>();   // rest height and "1 metre" in the flower's own units

    private void Brighten(GameObject flower)
    {
        foreach (var r in flower.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = r.materials;   // our own copies: the prefab's materials are never touched
            foreach (var m in mats)
            {
                if (m == null) continue; brightened.Add(m);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * 1.45f);
                if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.38f, 0.32f, 0.08f)); }
            }
        }
    }

    private void AddOrb(GameObject flower)
    {
        if (orbMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return;
            orbMaterial = new Material(shader) { name = "FlowerOrb", hideFlags = HideFlags.DontSave }; orbMaterial.SetColor("_BaseColor", new Color(1f, 0.93f, 0.5f, 1f));
        }
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(orb.GetComponent<Collider>()); orb.name = "Orb";   // CreatePrimitive spheres are 1 m across
        orb.transform.SetParent(flower.transform, false);
        float k = 1f / Mathf.Max(0.01f, flower.transform.lossyScale.y);
        orb.transform.localPosition = new Vector3(0f, 0.75f * k, 0f); orbBaseY.Add(0.75f * k); orbUnit.Add(k); orb.transform.localScale = Vector3.one * 0.2f * k;   // 0.2 m in the world
        var mr = orb.GetComponent<MeshRenderer>(); mr.sharedMaterial = orbMaterial; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        var lg = new GameObject("OrbLight"); lg.transform.SetParent(orb.transform, false);
        var light = lg.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1f, 0.9f, 0.45f); light.range = 1.8f; light.intensity = 0.5f; light.shadows = LightShadows.None;
        orbs.Add(orb.transform); orbLights.Add(light);
    }

    private void FlickerOrbs()
    {
        for (int i = orbs.Count - 1; i >= 0; i--)
        {
            if (orbs[i] == null || orbLights[i] == null) { orbs.RemoveAt(i); orbLights.RemoveAt(i); orbBaseY.RemoveAt(i); orbUnit.RemoveAt(i); continue; }
            float n = Mathf.PerlinNoise(Time.time * 3.2f, i * 7.3f);   // 0..1, smooth: a gentle flicker, not a strobe
            orbLights[i].intensity = 0.32f + 0.4f * n;
            // a slow, subtle hover: it sinks a little and rises again (about 7 cm each way, one cycle every 3.5 s)
            orbs[i].localPosition = new Vector3(0f, orbBaseY[i] + Mathf.Sin(Time.time * 1.8f + i * 1.7f) * 0.07f * orbUnit[i], 0f);
        }
    }

    // A thin yellow outline around the flower's shape, so it can be found but not from far away: the mesh drawn again a little bigger,
    // behind the real one (see the FlowerOutline shader), pulsing very slightly. No halo, no light.
    [SerializeField, Tooltip("A material with the Piggy/FlowerOutline shader.")] private Material outlineMaterial;
    private Material outlineInstance;
    private readonly List<Material> outlines = new List<Material>();

    private void AddGlow(GameObject flower)
    {
        if (outlineMaterial == null) return;
        if (outlineInstance == null) outlineInstance = new Material(outlineMaterial) { hideFlags = HideFlags.DontSave };
        foreach (var mf in flower.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null || mf.name == "Outline") continue;
            var g = new GameObject("Outline"); g.transform.SetParent(mf.transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = g.AddComponent<MeshRenderer>(); var mats = new Material[mf.sharedMesh.subMeshCount]; for (int i = 0; i < mats.Length; i++) mats[i] = outlineInstance; r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var block = new MaterialPropertyBlock(); block.SetVector("_Center", mf.sharedMesh.bounds.center); r.SetPropertyBlock(block);   // grows around the middle of THIS mesh
        }
    }

    private void LateUpdate()
    {
        FlickerOrbs();
        if (outlineInstance == null) return;
        float k = 0.93f + 0.07f * Mathf.Sin(Time.time * 2.5f);   // a slow, very small pulse, always bright
        outlineInstance.SetColor("_Color", new Color(1f * k, 0.93f * k, 0.3f * k, 1f));
        outlineInstance.SetFloat("_Grow", 0.1f);   // a slightly thicker rim than before (was 0.06): easier to see
    }

    // ------------------------------------------------------------------ looking at a flower (every peer)

    /// <summary>The flower the ray points at (within "radius" of the ray and "maxDistance" away), if any.</summary>
    public bool TryLook(Ray ray, float maxDistance, out int id, out float distance)
    {
        id = -1; distance = 0f; float best = float.MaxValue;
        foreach (var f in flowers)
        {
            Vector3 to = f.position + Vector3.up * 0.4f - ray.origin; float along = Vector3.Dot(to, ray.direction);
            if (along < 0.2f || along > maxDistance) continue;
            float off = (to - ray.direction * along).magnitude;
            if (off > 0.7f || off >= best) continue;
            best = off; id = f.id; distance = along;
        }
        return id >= 0;
    }

    /// <summary>Server: is there still a flower with this id, and how far is it from this point?</summary>
    public bool ServerFind(int id, out Vector3 position)
    {
        foreach (var f in flowers) if (f.id == id) { position = f.position; return true; }
        position = Vector3.zero; return false;
    }

    /// <summary>Server only: the Pig eats the flower; the flower is gone and the Pig heals over time.</summary>
    public bool ServerEat(int id, Health eater)
    {
        if (!IsServer || eater == null) return false;
        for (int i = 0; i < flowers.Count; i++)
        {
            if (flowers[i].id != id) continue;
            flowers.RemoveAt(i);
            eater.ServerHealOverTime(healPerFlower, healPerSecond);
            nextSpawnAt = Mathf.Max(nextSpawnAt, Time.time + regrowSeconds.x);
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ growing (server)

    private void Update()
    {
        if (!IsServer || !IsSpawned) return;
        if (cycle == null) cycle = GetComponent<DayNightCycle>();
        if (cycle == null || !cycle.IsReady) return;
        int index = cycle.PhaseIndex;
        if (index < lastPhaseIndex) { flowers.Clear(); nextSpawnAt = 0f; }   // a new match started
        lastPhaseIndex = index;
        if (flowers.Count >= maxFlowers || Time.time < nextSpawnAt) return;

        if (index == 0)   // day 1: only in its last minute, one every firstSpacingSeconds
        {
            if (cycle.Phase != CyclePhase.Day || cycle.Remaining > firstFlowerBeforeDayEnd) return;
            if (TrySpawn()) nextSpawnAt = Time.time + firstSpacingSeconds;
        }
        else if (TrySpawn()) nextSpawnAt = Time.time + UnityEngine.Random.Range(regrowSeconds.x, regrowSeconds.y);
    }

    private bool TrySpawn()
    {
        var forest = FindAnyObjectByType<ForestGenerator>(); var cave = FindAnyObjectByType<CaveRoot>();
        float half = (forest != null ? forest.HalfExtent : 60f) - 3f;
        if (zone == null) zone = FindAnyObjectByType<ForestZone>();
        bool onPlain = UnityEngine.Random.value < plainShare;   // drawn once for each flower, then a place is looked for there
        for (int tries = 0; tries < 120; tries++)
        {
            var p = new Vector3(UnityEngine.Random.Range(-half, half), 0f, UnityEngine.Random.Range(-half, half));
            if (zone != null && (new Vector2(p.x - zone.Center.x, p.z - zone.Center.y).magnitude < zone.PlainRadiusAt(p)) != onPlain) continue;
            bool ground = false;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 60f, p.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.gameObject.name == "Ground") { p.y = hit.point.y; ground = true; break; }
            if (!ground) continue;
            if (cave != null && (cave.Contains(p + Vector3.up * 1f) || cave.Contains(p))) continue;                 // never in the cave
            bool blocked = false;
            foreach (var c in Physics.OverlapSphere(p + Vector3.up * 0.6f, 0.8f, ~0, QueryTriggerInteraction.Ignore))
                if (c.gameObject.name != "Ground") { blocked = true; break; }                                          // not inside a tree, rock or building
            if (blocked) continue;
            foreach (var f in flowers) if ((f.position - p).sqrMagnitude < 36f) { blocked = true; break; }            // not next to another flower
            if (blocked) continue;
            flowers.Add(new FlowerData { id = nextId++, position = p });
            return true;
        }
        return false;
    }
}
