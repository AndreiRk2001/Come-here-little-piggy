using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Scenery that makes the level feel lived in: an abandoned camp, a wrecked cart with barrels, old fences with a sign, rock
/// piles, a plank stack, one ruined house at the edge, and patches of flowers. Everything solid has a collider (nobody walks
/// through a cart), so it also blocks building and is avoided by resources, bushes and squirrels.
///
/// The sites are generated from a fixed seed (identical on every peer, nothing is networked). They never stand in the middle
/// of the plain (the spawn area), only from keepOutFraction of the plain's radius outwards, up to a little way into the forest,
/// and never on a tree, on another site or on the props that were placed by hand (manualProps).
/// </summary>
public class PropField : MonoBehaviour
{
    [SerializeField] private ForestGenerator forest;
    [SerializeField] private int seed = 7070;

    [Header("Models: VanillaArt prefabs")]
    [SerializeField] private GameObject[] carts = new GameObject[0];
    [SerializeField] private GameObject[] barrels = new GameObject[0];
    [SerializeField] private GameObject[] stones = new GameObject[0];
    [SerializeField] private GameObject[] fences = new GameObject[0];
    [SerializeField] private GameObject[] plankStacks = new GameObject[0];
    [SerializeField] private GameObject[] flowers = new GameObject[0];
    [SerializeField] private GameObject[] grasses = new GameObject[0];

    [Header("Models: Kenney (tiny models, scaled up; they get the Kenney colour material)")]
    [SerializeField] private Material kenneyMaterial;
    [SerializeField] private GameObject[] tents = new GameObject[0];
    [SerializeField] private GameObject[] campfires = new GameObject[0];
    [SerializeField] private GameObject[] signposts = new GameObject[0];
    [SerializeField] private float kenneyScale = 4f;

    [Header("Placement")]
    [Tooltip("How many sites (camp, cart, fence line, rock pile, planks, house) are placed. The flower patches come on top.")]
    [SerializeField] private int siteCount = 10;
    [SerializeField] private int flowerPatches = 5;
    [Tooltip("No props closer to the centre than this share of the plain's radius (the middle stays empty).")]
    [SerializeField, Range(0.2f, 0.9f)] private float keepOutFraction = 0.55f;
    [Tooltip("Sites may stand this far into the forest, past the edge of the plain, metres.")]
    [SerializeField] private float intoForest = 9f;
    [SerializeField] private float minSpacing = 6f;
    [Tooltip("Props that were placed by hand in the scene: no generated site is put on top of them.")]
    [SerializeField] private Transform[] manualProps = new Transform[0];

    private struct Footprint { public Vector2 centre; public float radius; }
    private readonly List<Footprint> footprints = new List<Footprint>();
    private readonly List<Object> created = new List<Object>();
    private GameObject holder;
    private System.Random rng;

    private bool generated, baking, holderIsBaked;
    private HideFlags Flags => baking ? HideFlags.None : HideFlags.DontSave;
    private readonly List<Transform> flowerObjects = new List<Transform>();

    // Scenery a Pig can take down with the demolition hammer. Every peer builds the same list in the same order, so the number is the id.
    private readonly List<GameObject> demolishables = new List<GameObject>();
    private readonly List<string> demolishNames = new List<string>();
    private readonly Dictionary<Collider, int> propByCollider = new Dictionary<Collider, int>();
    private readonly HashSet<int> demolished = new HashSet<int>();

    private void Register(GameObject root, string displayName)
    {
        if (root == null) return;
        int id = demolishables.Count;
        demolishables.Add(root); demolishNames.Add(displayName);
        foreach (var c in root.GetComponentsInChildren<Collider>()) propByCollider[c] = id;
    }

    private static string Nice(string prefabName)
    {
        string n = prefabName.ToLowerInvariant().Replace("(clone)", "").Trim();
        if (n.Contains("barrel")) return "barrel"; if (n.Contains("cart")) return "cart"; if (n.Contains("stone") || n.StartsWith("rock")) return "rock";
        if (n.Contains("fence")) return "fence"; if (n.Contains("tent")) return "tent"; if (n.Contains("campfire")) return "campfire"; if (n.Contains("sign")) return "signpost";
        return n;
    }

    public bool TryGetProp(Collider collider, out int id) => propByCollider.TryGetValue(collider, out id);
    public bool IsRemoved(int id) => demolished.Contains(id);
    public string NameOf(int id) => id >= 0 && id < demolishNames.Count ? demolishNames[id] : "scenery";

    /// <summary>Hides a piece of scenery (its colliders go with it). Every peer does this when the server announces it.</summary>
    public void SetRemoved(int id)
    {
        EnsureGenerated();
        if (id < 0 || id >= demolishables.Count) return;
        demolished.Add(id);
        if (demolishables[id] != null) demolishables[id].SetActive(false);
    }

    /// <summary>Server: may a player standing here demolish this piece of scenery?</summary>
    public bool ServerCanDemolish(int id, Vector3 from, float range)
    {
        EnsureGenerated();
        if (id < 0 || id >= demolishables.Count || demolished.Contains(id) || demolishables[id] == null) return false;
        float best = float.MaxValue;
        foreach (var c in demolishables[id].GetComponentsInChildren<Collider>()) best = Mathf.Min(best, Vector3.Distance(c is MeshCollider ? c.bounds.ClosestPoint(from) : c.ClosestPoint(from), from));   // a mesh collider has no exact closest point: its box will do
        return best <= range;
    }

    private void Awake() => EnsureGenerated();
    public void EnsureGenerated() { if (generated) return; generated = true; Generate(); }

    private void OnDestroy()
    {
        foreach (var o in created) if (o != null) Destroy(o);
        if (holder != null && !holderIsBaked) Destroy(holder);   // baked props belong to the scene: never destroyed here
    }

    /// <summary>Adds the sites as extra "trunks" (position, radius / 1.6) so resources and bushes keep clear of them.</summary>
    public void AppendFootprints(List<Vector2> positions, List<float> radii)
    {
        EnsureGenerated();
        foreach (var f in footprints) { positions.Add(f.centre); radii.Add(f.radius / 1.6f); }
        foreach (var spot in FindObjectsByType<IslandPortalSpot>())   // the portal may stand here one day, with room to walk in
        {
            var front = spot.transform.position + spot.transform.forward * 3.6f;
            positions.Add(new Vector2(spot.transform.position.x, spot.transform.position.z)); radii.Add(2.3f); positions.Add(new Vector2(front.x, front.z)); radii.Add(1.3f);
        }
    }

    // ------------------------------------------------------------------ generation

    private void Generate()
    {
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        if (forest == null) return;
        footprints.Clear();
        var bakedChild = transform.Find(BakedName);
        if (!baking && bakedChild != null && bakedChild.childCount > 0) { LoadBaked(bakedChild); return; }   // the props are real objects in the scene: use them as they are
        holder = new GameObject(baking ? BakedName : "PropVisuals") { hideFlags = Flags };
        holder.transform.SetParent(transform, false);
        rng = new System.Random(seed);

        // the hand-made props count as one occupied area
        if (manualProps != null && manualProps.Length > 0)
        {
            Bounds all = default; bool any = false;
            foreach (var t in manualProps)
            {
                if (t == null) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!any) { all = r.bounds; any = true; } else all.Encapsulate(r.bounds); }
            }
            if (any) footprints.Add(new Footprint { centre = new Vector2(all.center.x, all.center.z), radius = Mathf.Max(all.extents.x, all.extents.z) + 2f });
            foreach (var t in manualProps) if (t != null) Register(t.gameObject, Nice(t.name));   // your hand-made zone can be demolished too
        }

        // site kinds with weights (there is no house: the players build their own)
        var kinds = new List<int>();
        for (int i = 0; i < siteCount; i++)
        {
            double roll = rng.NextDouble();
            kinds.Add(roll < 0.28 ? 0 : roll < 0.5 ? 1 : roll < 0.7 ? 2 : roll < 0.88 ? 3 : 4);   // 0 cart, 1 camp, 2 fence line, 3 rock pile, 4 planks
        }

        foreach (int kind in kinds) PlaceSite(kind);
        for (int i = 0; i < flowerPatches; i++) PlaceFlowers();
        if (Application.isPlaying) StartCoroutine(ClearGrassUnderSites());
    }

    private const string BakedName = "BakedProps";

    /// <summary>Play mode with baked props: rebuilds the lists (footprints, demolishable pieces, flowers) from the objects that stand in the scene, in their order.</summary>
    private void LoadBaked(Transform bakedRoot)
    {
        holder = bakedRoot.gameObject; holderIsBaked = true;
        if (manualProps != null && manualProps.Length > 0)
        {
            Bounds all = default; bool any = false;
            foreach (var t in manualProps)
            {
                if (t == null) continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!any) { all = r.bounds; any = true; } else all.Encapsulate(r.bounds); }
            }
            if (any) footprints.Add(new Footprint { centre = new Vector2(all.center.x, all.center.z), radius = Mathf.Max(all.extents.x, all.extents.z) + 2f });
            foreach (var t in manualProps) if (t != null) Register(t.gameObject, Nice(t.name));
        }
        foreach (Transform site in bakedRoot)
        {
            if (site.name.StartsWith("Flowers")) { foreach (Transform f in site) flowerObjects.Add(f); continue; }
            if (!site.name.StartsWith("Site")) continue;
            int kind = 0; int.TryParse(site.name.Substring(4), out kind);
            footprints.Add(new Footprint { centre = new Vector2(site.position.x, site.position.z), radius = FootprintRadius(kind) });
            foreach (Transform piece in site)
                if (piece.GetComponentInChildren<Collider>() != null) Register(piece.gameObject, Nice(piece.name));
        }
        StartCoroutine(ClearGrassUnderSites());
    }

    /// <summary>Edit mode: generates the props once and keeps them in the scene as ordinary objects, so they can be moved, rotated, deleted or duplicated by hand.</summary>
    [ContextMenu("Bake props into the scene (editable)")]
    public void Bake()
    {
#if UNITY_EDITOR
        if (Application.isPlaying) { Debug.LogWarning("Bake the props in edit mode."); return; }
        ClearBaked();
        baking = true; generated = true; footprints.Clear(); flowerObjects.Clear(); demolishables.Clear(); demolishNames.Clear(); propByCollider.Clear();
        try { Generate(); } finally { baking = false; }
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    [ContextMenu("Remove baked props (they are generated again at play)")]
    public void ClearBaked()
    {
#if UNITY_EDITOR
        var old = transform.Find(BakedName);
        if (old != null) DestroyImmediate(old.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    private float FootprintRadius(int kind) => kind == 1 ? 5.5f : kind == 2 ? 6f : kind == 0 ? 4.5f : kind == 3 ? 4f : 3.5f;

    private void PlaceSite(int kind)
    {
        float radius = FootprintRadius(kind);
        for (int attempt = 0; attempt < 120; attempt++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float edge = forest.PlainRadiusInDirection(angle);
            // the house stands at the edge of the plain; the others anywhere outside the empty middle
            float lo = edge * keepOutFraction;
            float hi = edge + intoForest;
            float distance = Mathf.Lerp(lo, hi, (float)rng.NextDouble());
            var c = forest.CenterXZ + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            if (!IsFree(c, radius)) continue;
            footprints.Add(new Footprint { centre = c, radius = radius });
            float yaw = (float)rng.NextDouble() * 360f;
            Build(kind, new Vector3(c.x, 0f, c.y), yaw);
            return;
        }
    }

    private bool IsFree(Vector2 c, float radius)
    {
        foreach (var f in footprints) { float r = f.radius + radius + minSpacing; if ((f.centre - c).sqrMagnitude < r * r) return false; }
        var trunks = forest.TrunkPositions; var radii = forest.TrunkRadii;
        for (int i = 0; i < trunks.Count; i++) { float r = radii[i] * 1.6f + radius + 0.5f; if ((trunks[i] - c).sqrMagnitude < r * r) return false; }
        if (forest.InCorridor(c.x, c.y, radius + 0.5f)) return false;   // never on a path
        float world = forest.HalfExtent - 3f;
        return Mathf.Abs(c.x - forest.CenterXZ.x) + radius < world && Mathf.Abs(c.y - forest.CenterXZ.y) + radius < world;
    }

    private void Build(int kind, Vector3 at, float yaw)
    {
        var site = new GameObject("Site" + kind) { hideFlags = Flags };
        site.transform.SetParent(holder.transform, false);
        site.transform.position = at; site.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        switch (kind)
        {
            case 0:   // wrecked cart with barrels and a couple of stones
                Put(site, Pick(carts), new Vector3(0f, 0f, 0f), 0f, 1f, true);
                for (int i = 0, n = 2 + rng.Next(2); i < n; i++) Put(site, Pick(barrels), new Vector3(1.6f + (float)rng.NextDouble() * 1.2f, 0f, -1.2f + i * 1.0f), (float)rng.NextDouble() * 360f, 1f, true);
                for (int i = 0, n = 1 + rng.Next(2); i < n; i++) Put(site, Pick(stones), new Vector3(-2.6f - i * 1.4f, 0f, 0.6f + i * 1.8f), (float)rng.NextDouble() * 360f, 1f + (float)rng.NextDouble() * 0.6f, true);
                break;
            case 1:   // camp: a tent, a fire, two barrels and a plank stack, with stones as seats
                PutKenney(site, Pick(tents), new Vector3(-2.2f, 0f, 1.2f), 25f, 0.9f);
                PutKenney(site, Pick(campfires), new Vector3(0.6f, 0f, -0.6f), 0f, 0.75f);
                for (int i = 0; i < 2; i++) Put(site, Pick(barrels), new Vector3(1.9f + i * 0.9f, 0f, 1.7f), (float)rng.NextDouble() * 360f, 1f, true);
                Put(site, Pick(plankStacks), new Vector3(0.2f, 0f, 3.2f), 20f, 0.8f, true);
                for (int i = 0; i < 2; i++) Put(site, Pick(stones), new Vector3(2.6f * (i == 0 ? -1f : 1f), 0f, -2.2f - i * 0.4f), (float)rng.NextDouble() * 360f, 0.45f, true);
                break;
            case 2:   // an old fence line with a sign at the end
            {
                int pieces = 3 + rng.Next(3);
                for (int i = 0; i < pieces; i++) if (rng.NextDouble() > 0.12) Put(site, Pick(fences), new Vector3((i - (pieces - 1) * 0.5f) * 2.7f, 0f, 0f), 0f, 1f, true);
                PutKenney(site, Pick(signposts), new Vector3(((pieces - 1) * 0.5f + 1.4f) * 1f, 0f, 0.2f), -20f, 0.8f);
                break;
            }
            case 3:   // rock pile
                for (int i = 0, n = 3 + rng.Next(3); i < n; i++)
                    Put(site, Pick(stones), new Vector3((float)(rng.NextDouble() * 2 - 1) * 2.2f, 0f, (float)(rng.NextDouble() * 2 - 1) * 2.2f), (float)rng.NextDouble() * 360f, 0.9f + (float)rng.NextDouble() * 1.4f, true);
                break;
            case 4:   // planks and barrels
                Put(site, Pick(plankStacks), new Vector3(0f, 0f, 0f), (float)rng.NextDouble() * 360f, 1f, true);
                for (int i = 0; i < 2; i++) Put(site, Pick(barrels), new Vector3(-1.8f + i * 0.9f, 0f, 1.9f), (float)rng.NextDouble() * 360f, 1f, true);
                break;
        }
    }

    private void PlaceFlowers()
    {
        if (flowers.Length == 0 && grasses.Length == 0) return;
        for (int attempt = 0; attempt < 60; attempt++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float edge = forest.PlainRadiusInDirection(angle);
            float distance = Mathf.Lerp(edge * 0.4f, edge + 3f, (float)rng.NextDouble());
            var c = forest.CenterXZ + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            if (!IsFree(c, 2.5f)) continue;
            var patch = new GameObject("Flowers") { hideFlags = Flags };
            patch.transform.SetParent(holder.transform, false);
            patch.transform.position = new Vector3(c.x, 0f, c.y);
            int n = 6 + rng.Next(5);
            for (int i = 0; i < n; i++)
            {
                var pool = (rng.NextDouble() < 0.7 && flowers.Length > 0) || grasses.Length == 0 ? flowers : grasses;
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)rng.NextDouble()) * 2.4f;
                var flower = Put(patch, Pick(pool), new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), (float)rng.NextDouble() * 360f, 2.2f + (float)rng.NextDouble() * 1.6f, false);
                if (flower != null) flowerObjects.Add(flower.transform);
            }
            return;   // patches are not footprints: resources may stand in them
        }
    }

    // ------------------------------------------------------------------ helpers

    private GameObject Pick(GameObject[] list) => list != null && list.Length > 0 ? list[rng.Next(list.Length)] : null;

    private GameObject Put(GameObject parent, GameObject prefab, Vector3 localPosition, float yaw, float scale, bool solid)
    {
        if (prefab == null) return null;
        GameObject go = null;
#if UNITY_EDITOR
        if (baking) go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent.transform);
#endif
        if (go == null) go = Instantiate(prefab, parent.transform);
        go.hideFlags = Flags;
        go.transform.localPosition = localPosition; go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); go.transform.localScale = Vector3.one * scale;
        if (solid) { AddColliders(go, true); Register(go, Nice(prefab.name)); }
        return go;
    }

    private void PutKenney(GameObject parent, GameObject model, Vector3 localPosition, float yaw, float scaleFactor)
    {
        var go = Put(parent, model, localPosition, yaw, kenneyScale * scaleFactor, false);
        if (go == null) return;
        if (kenneyMaterial != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = kenneyMaterial;
        AddColliders(go, false);
        Register(go, Nice(model.name));
    }

    /// <summary>Removes the flowers under a new foundation (every peer does the same, like the grass).</summary>
    public void ClearFlowers(Vector3 centre, Vector3 halfExtents, Quaternion rotation)
    {
        var inverse = Quaternion.Inverse(rotation);
        foreach (var f in flowerObjects)
        {
            if (f == null || !f.gameObject.activeSelf) continue;
            var local = inverse * (f.position - centre);
            if (Mathf.Abs(local.x) <= halfExtents.x + 0.3f && Mathf.Abs(local.z) <= halfExtents.z + 0.3f) f.gameObject.SetActive(false);
        }
    }

    /// <summary>One collider per mesh part: the real shape of the mesh (so a rock can be climbed where it looks climbable) or, for the Kenney models, a box.</summary>, taken from the mesh's own bounds (follows the scale and rotation of the part).</summary>
    public static void AddColliders(GameObject go, bool exactMesh)
    {
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
            if (exactMesh && mf.sharedMesh.isReadable) { mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh; continue; }
            var b = mf.sharedMesh.bounds;
            var box = mf.gameObject.AddComponent<BoxCollider>();
            box.center = b.center; box.size = Vector3.Max(b.size, Vector3.one * 0.05f);
        }
    }

    /// <summary>The grass is flattened under every site, like under a foundation.</summary>
    private System.Collections.IEnumerator ClearGrassUnderSites()
    {
        yield return null; yield return null;
        var grass = FindAnyObjectByType<GrassField>();
        if (grass == null) yield break;
        foreach (var f in footprints)
            grass.ClearArea(new Vector3(f.centre.x, 0.5f, f.centre.y), new Vector3(f.radius * 0.8f, 1.5f, f.radius * 0.8f), Quaternion.identity);
    }
}
