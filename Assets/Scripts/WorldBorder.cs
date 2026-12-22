using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The outside of the map, so that running into the edge feels like a natural dead end and not like an invisible wall:
///  - just outside the tree wall, the border alternates in segments: an old fence, a row of extra trees, a row of stones;
///  - the paths (ForestGenerator keeps them free of trees) are paved with trail pieces from the plain out to the border, where
///    each one ends against a fence gate with stones on both sides: a path that "leaves the forest" but cannot be followed;
///  - an invisible wall a little further out catches anything that slips through;
///  - far away, a ring of big hills closes the horizon.
/// Nothing is networked: the layout comes from fixed seeds, identical on every peer.
/// </summary>
public class WorldBorder : MonoBehaviour
{
    [SerializeField] private ForestGenerator forest;
    [SerializeField] private int seed = 9090;

    [Header("Border segments (VanillaArt prefabs and the forest's own trees)")]
    [SerializeField] private GameObject[] treePrefabs = new GameObject[0];
    [SerializeField] private GameObject[] fencePrefabs = new GameObject[0];
    [SerializeField] private GameObject[] stonePrefabs = new GameObject[0];
    [Tooltip("Length of one segment (a fence run, a tree row or a stone row) before the next kind starts, metres: min and max.")]
    [SerializeField] private Vector2 segmentLength = new Vector2(12f, 24f);
    [Tooltip("How far outside the outermost trees the segments stand: min and max, metres.")]
    [SerializeField] private Vector2 outward = new Vector2(1.2f, 3.6f);
    [Tooltip("Share of fence pieces left out, so the fence looks old and broken.")]
    [SerializeField, Range(0f, 0.5f)] private float fenceGaps = 0.12f;

    [Header("Paths")]
    [SerializeField] private GameObject trailStraight;
    [SerializeField] private GameObject trailEnd;
    [Tooltip("Width of the trail pieces relative to the path width of the forest.")]
    [SerializeField, Range(0.5f, 1.2f)] private float trailWidthShare = 0.95f;

    [Header("Invisible wall")]
    [Tooltip("Distance outside the outermost trees where the invisible wall stands (outside all segments).")]
    [SerializeField] private float wallOffset = 4.8f;
    [SerializeField] private float wallHeight = 40f;

    [Header("Hills (the horizon)")]
    [SerializeField] private Mesh[] hillMeshes = new Mesh[0];
    [SerializeField] private Material hillMaterial;
    [SerializeField] private Color hillTint = new Color(0.13f, 0.42f, 0.22f);
    [Tooltip("Scale of one hill tile (the pack tiles are 50 m wide).")]
    [SerializeField] private float hillScale = 2.4f;
    [SerializeField] private float hillHeight = 1.35f;
    [Tooltip("Hill tile centres stand this far outside the edge of the forest.")]
    [SerializeField] private float hillDistance = 78f;

    private readonly List<Object> created = new List<Object>();
    private GameObject holder;
    private System.Random rng;

    private bool baking;
    private HideFlags Flags => baking ? HideFlags.None : HideFlags.DontSave;
    private const string BakedName = "BakedBorder";

    private void Start()
    {
        var baked = transform.Find(BakedName);
        if (baked != null && baked.childCount > 0)   // the border is made of real objects in the scene: use them as they are (only the grass is cleared on the paths)
        {
            if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
            if (forest != null) StartCoroutine(ClearGrassOnPaths());
            return;
        }
        Generate();
    }

    /// <summary>Edit mode: generates the border once (invisible walls, fences, trees, stones, trails, gates, hills) and keeps it in the scene as ordinary objects you can move, rotate, delete or duplicate.</summary>
    [ContextMenu("Bake the border into the scene (editable)")]
    public void Bake()
    {
#if UNITY_EDITOR
        if (Application.isPlaying) { Debug.LogWarning("Bake the border in edit mode."); return; }
        ClearBaked();
        baking = true;
        try { Generate(); } finally { baking = false; }
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    [ContextMenu("Remove the baked border (it is generated again at play)")]
    public void ClearBaked()
    {
#if UNITY_EDITOR
        var old = transform.Find(BakedName);
        if (old != null) DestroyImmediate(old.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    private void OnDestroy()
    {
        foreach (var o in created) if (o != null) Destroy(o);
        if (holder != null) Destroy(holder);
    }

    private void Generate()
    {
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        if (forest == null) return;
        float h = forest.HalfExtent;
        var centre = forest.CenterXZ;
        holder = new GameObject(baking ? BakedName : "WorldBorderVisuals") { hideFlags = Flags };
        holder.transform.SetParent(transform, false);
        rng = new System.Random(seed);

        BuildWalls(h, centre);
        BuildSegments(h, centre);
        BuildPaths(h, centre);
        BuildHills(h, centre);
        if (Application.isPlaying) StartCoroutine(ClearGrassOnPaths());
    }

    // ------------------------------------------------------------------ invisible wall

    private void BuildWalls(float h, Vector2 centre)
    {
        var walls = new GameObject("BorderWalls") { hideFlags = Flags };
        walls.transform.SetParent(holder.transform, false);
        float wl = h + wallOffset, thick = 3f;
        AddWall(walls.transform, new Vector3(centre.x + wl + thick * 0.5f, wallHeight * 0.5f, centre.y), new Vector3(thick, wallHeight, 2f * (wl + thick)));
        AddWall(walls.transform, new Vector3(centre.x - wl - thick * 0.5f, wallHeight * 0.5f, centre.y), new Vector3(thick, wallHeight, 2f * (wl + thick)));
        AddWall(walls.transform, new Vector3(centre.x, wallHeight * 0.5f, centre.y + wl + thick * 0.5f), new Vector3(2f * (wl + thick), wallHeight, thick));
        AddWall(walls.transform, new Vector3(centre.x, wallHeight * 0.5f, centre.y - wl - thick * 0.5f), new Vector3(2f * (wl + thick), wallHeight, thick));
    }

    private void AddWall(Transform parent, Vector3 position, Vector3 size)
    {
        var go = new GameObject("Wall") { hideFlags = Flags };
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.AddComponent<BoxCollider>().size = size;
    }

    // ------------------------------------------------------------------ alternating segments along the four sides

    private void BuildSegments(float h, Vector2 centre)
    {
        int lastKind = -1;
        for (int side = 0; side < 4; side++)
        {
            float t = -h - 4f;
            while (t < h + 4f)
            {
                int kind; do { kind = rng.Next(3); } while (kind == lastKind);   // 0 fence, 1 trees, 2 stones: never the same twice in a row
                lastKind = kind;
                float length = Mathf.Lerp(segmentLength.x, segmentLength.y, (float)rng.NextDouble());
                float step = kind == 0 ? 2.8f : kind == 1 ? 3.1f : 4.2f;
                for (float u = t; u < Mathf.Min(t + length, h + 4f); u += step)
                {
                    float push = Mathf.Lerp(outward.x, outward.y, (float)rng.NextDouble());
                    Vector3 p; float alongYaw;
                    switch (side)
                    {
                        case 0: p = new Vector3(h + push, 0f, u); alongYaw = 0f; break;        // east side runs along z
                        case 1: p = new Vector3(-h - push, 0f, u); alongYaw = 0f; break;
                        case 2: p = new Vector3(u, 0f, h + push); alongYaw = 90f; break;       // north side runs along x
                        default: p = new Vector3(u, 0f, -h - push); alongYaw = 90f; break;
                    }
                    var world = new Vector3(centre.x + p.x, 0f, centre.y + p.z);
                    if (forest.InCorridor(world.x, world.z, 4.5f)) continue;   // keep the path ends free: they get their own gate
                    if (kind == 0)
                    {
                        if (rng.NextDouble() < fenceGaps) continue;
                        var fence = Spawn(fencePrefabs, world, alongYaw + 90f + ((float)rng.NextDouble() - 0.5f) * 14f, 1.05f, true);
                    }
                    else if (kind == 1)
                    {
                        float s = Mathf.Lerp(1.0f, 1.55f, (float)rng.NextDouble());
                        var tree = Spawn(treePrefabs, world + new Vector3(((float)rng.NextDouble() - 0.5f) * 1.2f, 0f, ((float)rng.NextDouble() - 0.5f) * 1.2f), (float)rng.NextDouble() * 360f, s, false);
                        if (tree != null) { var cap = tree.AddComponent<CapsuleCollider>(); cap.radius = 0.55f * s; cap.height = 4f * s; cap.center = new Vector3(0f, 2f * s, 0f); }
                    }
                    else
                    {
                        Spawn(stonePrefabs, world, (float)rng.NextDouble() * 360f, Mathf.Lerp(1.3f, 2.4f, (float)rng.NextDouble()), true);
                    }
                }
                t += length;
            }
        }
    }

    /// <summary>A copy of the prefab under the holder (a proper prefab instance when baking in the editor).</summary>
    private GameObject Inst(GameObject prefab)
    {
#if UNITY_EDITOR
        if (baking) return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, holder.transform);
#endif
        return Instantiate(prefab, holder.transform);
    }

    private GameObject Spawn(GameObject[] pool, Vector3 position, float yaw, float scale, bool exactCollider)
    {
        if (pool == null || pool.Length == 0) return null;
        var go = Inst(pool[rng.Next(pool.Length)]);
        go.hideFlags = Flags;
        go.transform.position = position; go.transform.rotation = Quaternion.Euler(0f, yaw, 0f); go.transform.localScale = Vector3.one * scale;
        if (exactCollider) PropField.AddColliders(go, true);
        return go;
    }

    // ------------------------------------------------------------------ paths that end in a gate

    private void BuildPaths(float h, Vector2 centre)
    {
        if (trailStraight == null) return;
        float width = forest.PathWidth * trailWidthShare;
        float scale = width / 2.7f;                 // the straight trail piece is 2.7 m wide, 3.9 m long
        float tile = 3.9f * scale * 0.92f;
        for (int i = 0; i < forest.PathCount; i++)
        {
            var line = forest.PathPolyline(i);
            if (line.Count < 2) continue;
            float total = 0f; for (int k = 0; k + 1 < line.Count; k++) total += Vector2.Distance(line[k], line[k + 1]);
            Vector2 lastDir = (line[line.Count - 1] - line[line.Count - 2]).normalized;
            int tiles = Mathf.Max(1, Mathf.FloorToInt(total / tile));
            for (int n = 0; n <= tiles; n++)
            {
                SamplePath(line, Mathf.Min(n * tile, total - 0.01f), out Vector2 p, out Vector2 dir);
                if (Mathf.Abs(p.x - centre.x) > h + 3f || Mathf.Abs(p.y - centre.y) > h + 3f) continue;
                PlaceTrail(n == tiles && trailEnd != null ? trailEnd : trailStraight, p, dir, scale);
            }
            // the gate at the end of the path: a closed fence across it, a stone on each side
            var end = line[line.Count - 1] - lastDir * 1.5f; var perp = new Vector2(-lastDir.y, lastDir.x);
            float gateYaw = Mathf.Atan2(perp.x, perp.y) * Mathf.Rad2Deg;
            for (int s = -2; s <= 2; s++)
            {
                var q = end + perp * (s * 2.7f);
                Spawn(fencePrefabs, new Vector3(q.x, 0f, q.y), gateYaw + 90f, 1.05f, true);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                var q = end + perp * (side * 8.5f) + lastDir * 1.2f;
                Spawn(stonePrefabs, new Vector3(q.x, 0f, q.y), (float)rng.NextDouble() * 360f, 2.4f, true);
            }
        }
    }

    /// <summary>The point at arc length s along the polyline and the direction there.</summary>
    private static void SamplePath(IReadOnlyList<Vector2> line, float s, out Vector2 point, out Vector2 dir)
    {
        point = line[0]; dir = (line[1] - line[0]).normalized;
        for (int k = 0; k + 1 < line.Count; k++)
        {
            float seg = Vector2.Distance(line[k], line[k + 1]);
            dir = (line[k + 1] - line[k]) / Mathf.Max(0.001f, seg);
            if (s <= seg) { point = line[k] + dir * s; return; }
            s -= seg; point = line[k + 1];
        }
    }

    private void PlaceTrail(GameObject prefab, Vector2 position, Vector2 dir, float scale)
    {
        var go = Inst(prefab);
        go.hideFlags = Flags;
        go.transform.position = new Vector3(position.x, -0.1f, position.y);                       // its top ends up just above the grass (the piece is 0.7 m thick, scaled to 30%)
        go.transform.rotation = Quaternion.LookRotation(new Vector3(-dir.x, 0f, -dir.y), Vector3.up);   // the piece runs along its -z axis
        go.transform.localScale = new Vector3(scale, scale * 0.3f, scale);
        foreach (var c in go.GetComponentsInChildren<Collider>()) { if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); }                        // walkable: no collision on the trail
    }

    private System.Collections.IEnumerator ClearGrassOnPaths()
    {
        yield return null; yield return null;
        var grass = FindAnyObjectByType<GrassField>();
        if (grass == null) yield break;
        for (int i = 0; i < forest.PathCount; i++)
            foreach (var p in forest.PathPolyline(i))
                grass.ClearArea(new Vector3(p.x, 0.5f, p.y), new Vector3(forest.PathWidth * 0.6f, 1.5f, forest.PathWidth * 0.6f), Quaternion.identity);
    }

    // ------------------------------------------------------------------ hills

    private void BuildHills(float h, Vector2 centre)
    {
        if (hillMeshes.Length == 0 || hillMaterial == null) return;
        var hills = new Material(hillMaterial) { hideFlags = Flags };
        if (hills.HasProperty("_BaseColor")) hills.SetColor("_BaseColor", hillTint);
        if (hills.HasProperty("_BaseMap")) hills.SetTexture("_BaseMap", null);
        if (hills.HasProperty("_Smoothness")) hills.SetFloat("_Smoothness", 0f);
#if UNITY_EDITOR
        if (baking)   // a material the scene can keep: saved as an asset
        {
            const string path = "Assets/Materials/M_BorderHills.mat";
            UnityEditor.AssetDatabase.DeleteAsset(path);
            UnityEditor.AssetDatabase.CreateAsset(hills, path);
        }
        else
#endif
        created.Add(hills);
        float tileSize = 50f * hillScale;
        float ringHalf = h + hillDistance;
        int n = Mathf.CeilToInt(2f * ringHalf / (tileSize * 0.9f)) + 1;
        for (int side = 0; side < 4; side++)
            for (int i = 0; i < n; i++)
            {
                float t = -ringHalf + (2f * ringHalf) * i / (n - 1);
                Vector3 p = side == 0 ? new Vector3(ringHalf, 0f, t) : side == 1 ? new Vector3(-ringHalf, 0f, t) : side == 2 ? new Vector3(t, 0f, ringHalf) : new Vector3(t, 0f, -ringHalf);
                var go = new GameObject("Hill") { hideFlags = Flags };
                go.transform.SetParent(holder.transform, false);
                go.transform.position = new Vector3(centre.x + p.x, -0.3f, centre.y + p.z);
                go.transform.rotation = Quaternion.Euler(0f, 90f * rng.Next(4), 0f);
                go.transform.localScale = new Vector3(hillScale, hillScale * hillHeight, hillScale);
                go.AddComponent<MeshFilter>().sharedMesh = hillMeshes[rng.Next(hillMeshes.Length)];
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = hills; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
    }
}
