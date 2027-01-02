using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Generates the forest from the Lowpoly Trees Cartoon prefabs and renders it with GPU instancing instead of one
/// GameObject per tree.
///
/// - The tree models and material come straight from the imported prefabs (their mesh and material are referenced,
///   nothing is recreated). The prefabs' own MeshColliders are NOT used: they cover the whole tree, canopy included.
/// - Variety: several different models, each with its own width/height scale range, plus random stretch, yaw, a slight
///   lean and a subtle colour tint, so no two neighbouring trees look alike.
/// - Deterministic: the same seed gives the same forest on every peer, so nothing is networked and the
///   visuals and collisions match on all four players.
/// - Rendering: every tree is one instance of its prefab's mesh, drawn in a few instanced calls per camera
///   (Game view and Scene view, also outside Play mode).
/// - Collision: only trunk bases collide, as capsules on ONE static object. Canopies never collide, and the trees
///   are tall enough that their foliage starts above the Wolf's head.
/// - Layout: an open arena around the spawn points, a dense wall of trees along the plane edge (the boundary),
///   and between them a forest whose spacing varies with distance and a smooth noise field, so it clumps and
///   opens up naturally while every gap stays wide enough for a player to walk through.
/// </summary>
[ExecuteAlways]
public class ForestGenerator : MonoBehaviour
{
    [System.Serializable]
    public struct TreeVariant
    {
        [Tooltip("Tree prefab from the pack; its mesh and material are rendered.")]
        public GameObject prefab;
        [Tooltip("Relative chance of picking this tree.")]
        public float weight;
        [Tooltip("Width (x and z) scale range. One random roll picks a point in all the ranges, so wide trees are also tall.")]
        public float minWidthScale;
        public float maxWidthScale;
        [Tooltip("Height (y) scale range.")]
        public float minHeightScale;
        public float maxHeightScale;
        [Tooltip("Trunk collider radius at scale 1 (measured from the mesh).")]
        public float trunkRadius;
        [Tooltip("Trunk collider height at scale 1 (the part below the branches).")]
        public float trunkHeight;
    }

    [Header("Trees (from Lowpoly Trees Cartoon)")]
    [SerializeField] private TreeVariant[] variants = new TreeVariant[0];

    [Header("Area (matches the ground plane: 80 x 80)")]
    [SerializeField] private float halfExtent = 40f;
    [Tooltip("How far in from the plane edge trees may stand.")]
    [SerializeField] private float edgeInset = 1.5f;
    [Tooltip("Nothing grows within about this distance of the centre: the open arena.")]
    [SerializeField] private float clearRadius = 14f;
    [Tooltip("The edge of the open arena wobbles by up to this much (smooth noise by direction), so it is not a perfect circle.")]
    [SerializeField] private float clearRadiusJitter = 0f;
    [Tooltip("Distance over which the forest thickens from the arena edge to full density.")]
    [SerializeField] private float fadeWidth = 16f;

    [Header("Plain shape (the open clearing)")]
    [Tooltip("Stretches the clearing into an ellipse: x and z multiply clearRadius (1, 1 = a circle).")]
    [SerializeField] private Vector2 plainStretch = Vector2.one;
    [Tooltip("Bays: the clearing reaches into the forest in this many places, evenly spaced around it.")]
    [SerializeField] private int bayCount = 0;
    [Tooltip("How much further out (metres) the clearing reaches at the middle of a bay.")]
    [SerializeField] private float bayDepth = 0f;
    [Tooltip("Half-width of a bay in degrees.")]
    [SerializeField] private float bayWidthDegrees = 18f;
    [Tooltip("Direction (degrees) of the first bay.")]
    [SerializeField] private float bayAngleOffset = 0f;

    [Header("Paths (lanes without trees that lead out of the forest)")]
    [Tooltip("How many paths start at the edge of the plain and run out to the border of the map.")]
    [SerializeField] private int pathCount = 4;
    [SerializeField] private float pathWidth = 5f;
    [Tooltip("Sideways wandering of a path, metres.")]
    [SerializeField] private float pathMeander = 3.5f;
    [SerializeField] private int pathSeed = 31;

    [Header("Distribution")]
    [SerializeField] private int seed = 20260;
    [Tooltip("Centre-to-centre spacing in the densest forest.")]
    [SerializeField] private float denseSpacing = 2.4f;
    [Tooltip("Centre-to-centre spacing where the forest is thinnest (near the arena / in noise clearings).")]
    [SerializeField] private float sparseSpacing = 5.5f;
    [Tooltip("Width of the boundary wall of trees along the plane edge.")]
    [SerializeField] private float wallWidth = 3.5f;
    [Tooltip("Spacing inside the boundary wall (tighter, so it works as a wall).")]
    [SerializeField] private float wallSpacing = 2f;
    [SerializeField] private float noiseScale = 0.07f;
    [SerializeField] private int maxTrees = 900;
    [SerializeField] private int maxAttempts = 120000;

    [Header("Variation")]
    [Tooltip("Random extra stretch of width and height (0.12 = +/- 12%), on top of the scale ranges.")]
    [SerializeField] private float stretchVariation = 0.12f;
    [Tooltip("Largest random lean away from vertical, in degrees.")]
    [SerializeField] private float maxLeanDegrees = 3f;
    [Tooltip("Colour multipliers; each tree gets one at random (subtle shade differences).")]
    [SerializeField] private Color[] tints = { Color.white, new Color(0.86f, 0.92f, 0.86f), new Color(1f, 1f, 0.88f) };

    [Header("Collision")]
    [SerializeField] private bool trunkColliders = true;

    private const int MaxInstancesPerCall = 1023;

    private readonly List<Vector2> positions = new List<Vector2>();   // trunk centres (x, z)
    private readonly List<float> radii = new List<float>();           // trunk collider radii

    // One batch of instances per (tree variant, tint).
    private class Batch
    {
        public Mesh mesh;
        public Material[] materials;          // per submesh (instancing-enabled, tinted copies)
        public Matrix4x4[] matrices = new Matrix4x4[0];
    }
    private Batch[] batches = new Batch[0];
    private readonly List<Material> createdMaterials = new List<Material>();

    private GameObject colliderHolder;
    private bool generated;

    /// <summary>Trunk centres on the ground plane (x, z). Used by the grass to stay away from tree bases.</summary>
    public IReadOnlyList<Vector2> TrunkPositions { get { EnsureGenerated(); return positions; } }
    public IReadOnlyList<float> TrunkRadii { get { EnsureGenerated(); return radii; } }
    public float HalfExtent => halfExtent;
    public int PathCount => pathCount;
    public float PathWidth => pathWidth;

    private List<Vector2>[] pathPoints;

    /// <summary>The points of path i (world x, z), from the edge of the plain to a little beyond the trees. The same on every peer.</summary>
    public IReadOnlyList<Vector2> PathPolyline(int i) { EnsurePaths(); return pathPoints[i]; }

    private void EnsurePaths()
    {
        if (pathPoints != null && pathPoints.Length == pathCount) return;
        pathPoints = new List<Vector2>[Mathf.Max(0, pathCount)];
        var prng = new System.Random(pathSeed);
        float baseAngle = (float)prng.NextDouble() * Mathf.PI * 2f;
        var c = CenterXZ;
        for (int i = 0; i < pathPoints.Length; i++)
        {
            float a = baseAngle + (i + ((float)prng.NextDouble() - 0.5f) * 0.4f) * Mathf.PI * 2f / pathCount;
            float phase = (float)prng.NextDouble() * 6.28f;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var perp = new Vector2(-dir.y, dir.x);
            float r0 = PlainRadiusInDirection(a) - 1f, r1 = (halfExtent + 6f) * (Mathf.Abs(dir.x) > Mathf.Abs(dir.y) ? 1f / Mathf.Abs(dir.x) : 1f / Mathf.Abs(dir.y));   // out to the square border
            var list = new List<Vector2>();
            for (float r = r0; r <= r1; r += 2.5f)
                list.Add(c + dir * r + perp * (Mathf.Sin(r * 0.07f + phase) * pathMeander * Mathf.SmoothStep(0f, 1f, (r - r0) / 10f)));
            pathPoints[i] = list;
        }
    }

    /// <summary>True if (x, z) is on a path or within margin metres of its edge.</summary>
    public bool InCorridor(float x, float z, float margin)
    {
        EnsurePaths();
        float reach = pathWidth * 0.5f + margin, reach2 = reach * reach;
        var p = new Vector2(x, z);
        foreach (var list in pathPoints)
            for (int k = 0; k + 1 < list.Count; k++)
            {
                var a = list[k]; var ab = list[k + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
                if ((a + ab * t - p).sqrMagnitude < reach2) return true;
            }
        return false;
    }

    /// <summary>Adds points along the paths as extra obstacles (position, radius / 1.6) for resources, bushes and props.</summary>
    public void AppendPathFootprints(List<Vector2> positions, List<float> radii)
    {
        EnsurePaths();
        foreach (var list in pathPoints) for (int k = 0; k < list.Count; k++) { positions.Add(list[k]); radii.Add((pathWidth * 0.5f + 0.8f) / 1.6f); }
    }
    public float ClearRadius => clearRadius;
    /// <summary>Average radius of the clearing (the fog ring and the squirrels use it as a rough size).</summary>
    public float MeanPlainRadius => clearRadius * Mathf.Sqrt(Mathf.Max(0.1f, plainStretch.x * plainStretch.y)) + bayDepth * 0.25f;
    public Vector2 CenterXZ => new Vector2(transform.position.x, transform.position.z);

    /// <summary>Radius of the clearing in the given direction (radians, from the centre): ellipse + smooth wobble + bays.</summary>
    public float PlainRadiusInDirection(float angle)
    {
        float a = clearRadius * Mathf.Max(0.1f, plainStretch.x), b = clearRadius * Mathf.Max(0.1f, plainStretch.y);
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
        float r = a * b / Mathf.Sqrt(b * b * c * c + a * a * s * s);
        if (clearRadiusJitter > 0f)
        {
            float n = Mathf.PerlinNoise(c * 1.6f + 23.4f, s * 1.6f + 51.7f);   // continuous around the circle
            r += (n - 0.5f) * 2f * clearRadiusJitter;
        }
        if (bayCount > 0 && bayDepth > 0f)
        {
            float width = Mathf.Max(1f, bayWidthDegrees);
            for (int i = 0; i < bayCount; i++)
            {
                float centre = bayAngleOffset + i * 360f / bayCount;
                float d = Mathf.DeltaAngle(angle * Mathf.Rad2Deg, centre) / width;
                r += bayDepth * Mathf.Exp(-d * d);
            }
        }
        return r;
    }

    /// <summary>Radius of the clearing in the direction of a world point (relative to the centre).</summary>
    public float PlainRadiusToward(float worldX, float worldZ)
    {
        var c = CenterXZ;
        return PlainRadiusInDirection(Mathf.Atan2(worldZ - c.y, worldX - c.x));
    }

    public bool PlainContains(float worldX, float worldZ)
    {
        var c = CenterXZ;
        float dx = worldX - c.x, dz = worldZ - c.y;
        return Mathf.Sqrt(dx * dx + dz * dz) < PlainRadiusInDirection(Mathf.Atan2(dz, dx));
    }

    private List<Vector3> treeScales = new List<Vector3>();
    private List<int> treeVariantOf = new List<int>();
    private List<Quaternion> treeRotations = new List<Quaternion>();

    public int TreeCount { get { EnsureGenerated(); return positions.Count; } }

    /// <summary>The model-to-world matrix of tree i (exactly how it is drawn) and which tree model it uses.</summary>
    public bool TryGetTreeMatrix(int i, out Matrix4x4 matrix, out int variant)
    {
        matrix = Matrix4x4.identity; variant = -1;
        EnsureGenerated();
        if (i < 0 || i >= positions.Count || i >= treeScales.Count || i >= treeRotations.Count) return false;
        matrix = transform.localToWorldMatrix * Matrix4x4.TRS(new Vector3(positions[i].x, 0f, positions[i].y), treeRotations[i], treeScales[i]);
        variant = treeVariantOf[i];
        return true;
    }

    /// <summary>World-space box of tree i (centre and size): the tree prefab's mesh bounds scaled by this tree's scale.</summary>
    public bool TryGetTreeBounds(int i, out Vector3 center, out Vector3 size)
    {
        center = size = Vector3.zero;
        EnsureGenerated();
        if (i < 0 || i >= positions.Count || i >= treeScales.Count) return false;
        var prefab = variants[treeVariantOf[i]].prefab;
        var filter = prefab != null ? prefab.GetComponent<MeshFilter>() : null;
        if (filter == null || filter.sharedMesh == null) return false;
        var b = filter.sharedMesh.bounds; var s = treeScales[i];
        center = transform.TransformPoint(new Vector3(positions[i].x + b.center.x * s.x, b.center.y * s.y, positions[i].y + b.center.z * s.z));
        size = new Vector3(b.size.x * s.x, b.size.y * s.y, b.size.z * s.z);
        return true;
    }

    private void OnEnable()
    {
        Generate();
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        ReleaseRuntimeObjects();
        generated = false;
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        // Re-generate when a value changes in the Inspector. Assets may not be destroyed immediately inside
        // OnValidate, so this runs right after it.
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && isActiveAndEnabled && generated) Generate();
        };
#endif
    }

    public void EnsureGenerated()
    {
        if (!generated) Generate();
    }

    // ------------------------------------------------------------------ generation

    private void Generate()
    {
        ReleaseRuntimeObjects();
        positions.Clear();
        radii.Clear();

        if (variants == null || variants.Length == 0) { generated = true; return; }
        int tintCount = Mathf.Max(1, tints != null ? tints.Length : 0);
        PrepareBatches(tintCount);

        float totalWeight = 0f;
        foreach (var v in variants) totalWeight += Mathf.Max(0f, v.weight);
        if (totalWeight <= 0f) { generated = true; return; }

        var rng = new System.Random(seed);
        var spacings = new List<float>();
        var variantOf = new List<int>();
        var tintOf = new List<int>();
        var scales = new List<Vector3>();
        var rotations = new List<Quaternion>();

        float cell = Mathf.Max(sparseSpacing, wallSpacing); // grid cell >= any spacing, so ±1 cell covers all neighbours
        var grid = new Dictionary<Vector2Int, List<int>>();
        float lo = -halfExtent + edgeInset, hi = halfExtent - edgeInset;

        for (int attempt = 0; attempt < maxAttempts && positions.Count < maxTrees; attempt++)
        {
            float x = Mathf.Lerp(lo, hi, (float)rng.NextDouble());
            float z = Mathf.Lerp(lo, hi, (float)rng.NextDouble());

            float r = Mathf.Sqrt(x * x + z * z);
            if (r < ClearRadiusAt(x, z)) continue; // keep the open arena clear
            if (pathCount > 0 && InCorridor(x, z, 1.2f)) continue;   // the paths stay free of trees

            float spacing = SpacingAt(x, z, r);

            // Reject if too close to an existing tree (blue-noise style: random but evenly spread).
            var key = new Vector2Int(Mathf.FloorToInt(x / cell), Mathf.FloorToInt(z / cell));
            bool tooClose = false;
            for (int gx = -1; gx <= 1 && !tooClose; gx++)
            {
                for (int gz = -1; gz <= 1 && !tooClose; gz++)
                {
                    if (!grid.TryGetValue(new Vector2Int(key.x + gx, key.y + gz), out var list)) continue;
                    foreach (int i in list)
                    {
                        float required = 0.5f * (spacing + spacings[i]);
                        float dx = positions[i].x - x, dz = positions[i].y - z;
                        if (dx * dx + dz * dz < required * required) { tooClose = true; break; }
                    }
                }
            }
            if (tooClose) continue;

            int index = positions.Count;
            positions.Add(new Vector2(x, z));
            spacings.Add(spacing);

            int variant = PickVariant(rng.NextDouble() * totalWeight);
            var tv = variants[variant];

            float t = (float)rng.NextDouble();                                   // one roll: wide trees are tall trees
            float widthStretch = 1f + ((float)rng.NextDouble() * 2f - 1f) * stretchVariation;
            float heightStretch = 1f + ((float)rng.NextDouble() * 2f - 1f) * stretchVariation;
            float width = Mathf.Lerp(tv.minWidthScale, tv.maxWidthScale, t) * widthStretch;
            float height = Mathf.Lerp(tv.minHeightScale, tv.maxHeightScale, t) * heightStretch;
            float yaw = (float)rng.NextDouble() * 360f;
            float leanX = ((float)rng.NextDouble() * 2f - 1f) * maxLeanDegrees;
            float leanZ = ((float)rng.NextDouble() * 2f - 1f) * maxLeanDegrees;
            int tint = Mathf.Min(tintCount - 1, (int)(rng.NextDouble() * tintCount));

            variantOf.Add(variant);
            tintOf.Add(tint);
            scales.Add(new Vector3(width, height, width));
            rotations.Add(Quaternion.Euler(leanX, yaw, leanZ));
            radii.Add(tv.trunkRadius * width);

            if (!grid.TryGetValue(key, out var bucket)) grid[key] = bucket = new List<int>();
            bucket.Add(index);
        }

        BuildMatrices(variantOf, tintOf, scales, rotations, tintCount);
        treeScales = scales; treeVariantOf = variantOf; treeRotations = rotations;   // kept so other systems (apple trees) can size things to each tree
        if (Application.isPlaying && trunkColliders) CreateColliders(variantOf, scales);
        generated = true;
    }

    private int PickVariant(double roll)
    {
        for (int i = 0; i < variants.Length; i++)
        {
            roll -= Mathf.Max(0f, variants[i].weight);
            if (roll < 0.0) return i;
        }
        return variants.Length - 1;
    }

    /// <summary>Radius of the open arena in the direction of (x, z): clearRadius, wobbled by smooth noise.</summary>
    private float ClearRadiusAt(float x, float z) => PlainRadiusInDirection(Mathf.Atan2(z, x));

    /// <summary>Wanted centre-to-centre spacing at a point: tight in the boundary wall, otherwise varies with distance and noise.</summary>
    private float SpacingAt(float x, float z, float r)
    {
        float edgeDistance = halfExtent - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
        if (edgeDistance < wallWidth) return wallSpacing;

        float ramp = Mathf.SmoothStep(0f, 1f, (r - ClearRadiusAt(x, z)) / Mathf.Max(0.01f, fadeWidth)); // 0 at the arena, 1 further out
        float noise = Mathf.PerlinNoise(x * noiseScale + 37.1f, z * noiseScale + 91.7f);          // clumps and clearings
        float density = Mathf.Clamp01(ramp * Mathf.Lerp(0.45f, 1.15f, noise));
        return Mathf.Lerp(sparseSpacing, denseSpacing, density);
    }

    /// <summary>For each variant and tint: the prefab's mesh plus instancing-enabled, tinted copies of its material.</summary>
    private void PrepareBatches(int tintCount)
    {
        batches = new Batch[variants.Length * tintCount];

        for (int v = 0; v < variants.Length; v++)
        {
            var prefab = variants[v].prefab;
            if (prefab == null) continue;

            var filter = prefab.GetComponent<MeshFilter>();
            var renderer = prefab.GetComponent<MeshRenderer>();
            if (filter == null || renderer == null || filter.sharedMesh == null) continue;

            var shared = renderer.sharedMaterials;
            for (int t = 0; t < tintCount; t++)
            {
                var batch = new Batch { mesh = filter.sharedMesh, materials = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)] };
                for (int s = 0; s < batch.materials.Length; s++)
                    batch.materials[s] = CreateTintedCopy(shared.Length > 0 ? shared[Mathf.Min(s, shared.Length - 1)] : null, tints != null && tints.Length > 0 ? tints[t] : Color.white);
                batches[v * tintCount + t] = batch;
            }
        }
    }

    [Header("Sick forest (the old tree is hurt)")]
    [Tooltip("The colour of every tree is multiplied by this when the forest is completely sick.")]
    [SerializeField] private Color sickTint = new Color(0.78f, 0.4f, 0.32f);
    [Tooltip("Seconds from healthy to completely sick.")]
    [SerializeField] private float sickenSeconds = 6f;
    private readonly List<Color> healthyColors = new List<Color>(); private float sickness;

    /// <summary>0 = healthy, 1 = dark and rotten. The colour follows slowly. Display only.</summary>
    public void SetSickness(float amount)
    {
        amount = Mathf.Clamp01(amount);
        if (Mathf.Approximately(sickness, amount)) return;
        sickness = Mathf.MoveTowards(sickness, amount, Time.deltaTime / Mathf.Max(0.1f, sickenSeconds));
        for (int i = 0; i < createdMaterials.Count && i < healthyColors.Count; i++)
            if (createdMaterials[i] != null && createdMaterials[i].HasProperty("_BaseColor")) createdMaterials[i].SetColor("_BaseColor", healthyColors[i] * Color.Lerp(Color.white, sickTint, sickness));
    }

    private Material CreateTintedCopy(Material source, Color tint)
    {
        if (source == null) return null;

        // The pack's own material is never modified; every draw uses a hidden copy.
        var copy = new Material(source) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
        if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", copy.GetColor("_BaseColor") * tint);
        // matte: at night the trees must not shine like metal under the moon light
        if (copy.HasProperty("_Metallic")) copy.SetFloat("_Metallic", 0f);
        if (copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", 0f);
        if (copy.HasProperty("_SpecularHighlights")) copy.SetFloat("_SpecularHighlights", 0f);
        if (copy.HasProperty("_EnvironmentReflections")) copy.SetFloat("_EnvironmentReflections", 0f);
        copy.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); copy.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        createdMaterials.Add(copy); healthyColors.Add(copy.HasProperty("_BaseColor") ? copy.GetColor("_BaseColor") : Color.white);
        return copy;
    }

    private void BuildMatrices(List<int> variantOf, List<int> tintOf, List<Vector3> scales, List<Quaternion> rotations, int tintCount)
    {
        var lists = new List<Matrix4x4>[batches.Length];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<Matrix4x4>();

        var local2World = transform.localToWorldMatrix;
        for (int i = 0; i < positions.Count; i++)
        {
            var p = positions[i];
            lists[variantOf[i] * tintCount + tintOf[i]].Add(local2World * Matrix4x4.TRS(new Vector3(p.x, 0f, p.y), rotations[i], scales[i]));
        }

        for (int i = 0; i < batches.Length; i++)
            if (batches[i] != null) batches[i].matrices = lists[i].ToArray();
    }

    private void CreateColliders(List<int> variantOf, List<Vector3> scales)
    {
        colliderHolder = new GameObject("ForestTrunkColliders") { hideFlags = HideFlags.DontSave };
        colliderHolder.transform.SetParent(transform, false); // one static object carries every trunk collider
        colliderHolder.isStatic = true;

        // The trunk is a column that ends in a steep cone (not a rounded top): nobody can stand on top of a trunk, so nobody can
        // climb a stone, step on a trunk and end up in a tree where the Wolf cannot reach. Trees that look alike share one mesh.
        var shared = new Dictionary<long, Mesh>();
        for (int i = 0; i < positions.Count; i++)
        {
            var tv = variants[variantOf[i]];
            float radius = radii[i];
            float height = Mathf.Max(tv.trunkHeight * scales[i].y, radius * 2f);
            long key = (long)Mathf.RoundToInt(radius * 10f) * 1000L + Mathf.RoundToInt(height * 10f);
            if (!shared.TryGetValue(key, out Mesh mesh)) { mesh = BuildTrunkMesh(Mathf.RoundToInt(radius * 10f) / 10f, Mathf.RoundToInt(height * 10f) / 10f); shared[key] = mesh; trunkMeshes.Add(mesh); }

            var go = new GameObject("Trunk");
            go.transform.SetParent(colliderHolder.transform, false);
            go.transform.localPosition = new Vector3(positions[i].x, 0f, positions[i].y);
            go.isStatic = true;
            var mc = go.AddComponent<MeshCollider>();
            mc.convex = true; mc.sharedMesh = mesh;
        }
    }

    private readonly List<Mesh> trunkMeshes = new List<Mesh>();

    /// <summary>A column of the given radius and height with a steep cone on top (65 degrees, steeper than what a character can stand on).</summary>
    private static Mesh BuildTrunkMesh(float radius, float height)
    {
        const int sides = 12;
        float coneHeight = radius * 2.2f;
        var vertices = new Vector3[sides * 2 + 1];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides; float x = Mathf.Cos(a) * radius, z = Mathf.Sin(a) * radius;
            vertices[i] = new Vector3(x, 0f, z); vertices[sides + i] = new Vector3(x, height, z);
        }
        vertices[sides * 2] = new Vector3(0f, height + coneHeight, 0f);
        var tris = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            int n = (i + 1) % sides;
            tris.Add(i); tris.Add(sides + i); tris.Add(n);                    // the wall
            tris.Add(n); tris.Add(sides + i); tris.Add(sides + n);
            tris.Add(sides + i); tris.Add(sides * 2); tris.Add(sides + n);   // the cone
            tris.Add(i); tris.Add(n); tris.Add(0);                           // the bottom (a fan; the collider is convex anyway)
        }
        var mesh = new Mesh { name = "TrunkColliderMesh" };
        mesh.vertices = vertices; mesh.triangles = tris.ToArray();
        return mesh;
    }

    private void ReleaseRuntimeObjects()
    {
        foreach (var m in createdMaterials) DestroyInstance(m);
        createdMaterials.Clear(); healthyColors.Clear(); sickness = 0f;
        batches = new Batch[0];
        if (colliderHolder != null) { DestroyInstance(colliderHolder); colliderHolder = null; }
        foreach (var tm in trunkMeshes) DestroyInstance(tm);
        trunkMeshes.Clear();
    }

    private static void DestroyInstance(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
    }

    // ------------------------------------------------------------------ rendering

    [Header("Performance")]
    [Tooltip("Trees farther than this from the camera are not drawn (metres). Lower = faster on weak PCs.")]
    [SerializeField] private float treeDrawDistance = 130f;
    [Tooltip("Trees outside the view but this close still cast their shadow into it (metres). Match the shadow distance.")]
    [SerializeField] private float treeShadowDistance = 62f;
    [Tooltip("Trees are about this big (a sphere around the trunk, metres): used to decide whether one is in view.")]
    [SerializeField] private float treeCullRadius = 8f;
    [Tooltip("From this distance a simpler tree is drawn (about half the triangles), metres.")]
    [SerializeField] private float lodMiddleDistance = 30f;
    [Tooltip("From this distance the simplest tree is drawn (about a quarter of the triangles), metres.")]
    [SerializeField] private float lodFarDistance = 60f;
    public float TreeDrawDistance { get => treeDrawDistance; set => treeDrawDistance = Mathf.Max(20f, value); }
    public float TreeShadowDistance { get => treeShadowDistance; set => treeShadowDistance = Mathf.Max(0f, value); }

    private readonly Plane[] frustum = new Plane[6];

    // How a tree is drawn: near (full, with shadow), middle (simpler, with shadow), far with a shadow, far without, and only the shadow (out of view).
    // The simpler shapes are the mesh LODs Unity makes on import ("Generate Mesh LODs" on the tree models); a mesh without them is drawn in full.
    private static readonly (int lod, ShadowCastingMode shadow)[] Looks = { (0, ShadowCastingMode.On), (1, ShadowCastingMode.On), (2, ShadowCastingMode.On), (0, ShadowCastingMode.Off), (1, ShadowCastingMode.Off), (2, ShadowCastingMode.Off), (1, ShadowCastingMode.ShadowsOnly) };
    private readonly Matrix4x4[][] scratch = new Matrix4x4[7][];
    private readonly int[] counts = new int[7];

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (!generated) return;
        if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;

        // Per-instance culling: only the trees in view (and within the draw distance) are drawn normally; trees out of view but near
        // enough to throw a shadow into the view are drawn for their shadow only; everything else is skipped. (Instanced calls are
        // not culled by Unity, so this has to be done here.)
        GeometryUtility.CalculateFrustumPlanes(cam, frustum);
        Vector3 eye = cam.transform.position;
        float drawSqr = treeDrawDistance * treeDrawDistance, shadowSqr = treeShadowDistance * treeShadowDistance, middleSqr = lodMiddleDistance * lodMiddleDistance, farSqr = lodFarDistance * lodFarDistance;
        var bounds = new Bounds(eye, new Vector3(treeDrawDistance * 2f, 60f, treeDrawDistance * 2f));
        foreach (var batch in batches)
        {
            if (batch == null || batch.mesh == null || batch.matrices.Length == 0) continue;
            int total = batch.matrices.Length;
            for (int k = 0; k < Looks.Length; k++) { counts[k] = 0; if (scratch[k] == null || scratch[k].Length < total) scratch[k] = new Matrix4x4[total]; }
            for (int i = 0; i < total; i++)
            {
                var m = batch.matrices[i];
                var p = new Vector3(m.m03, m.m13 + 5f, m.m23);
                float dx = p.x - eye.x, dz = p.z - eye.z, d2 = dx * dx + dz * dz;
                if (d2 > drawSqr) continue;
                bool inView = true;
                for (int k = 0; k < 6; k++) { var pl = frustum[k]; if (pl.normal.x * p.x + pl.normal.y * p.y + pl.normal.z * p.z + pl.distance < -treeCullRadius) { inView = false; break; } }
                bool shadow = d2 <= shadowSqr;   // farther than that no shadow is drawn anyway
                int look;
                if (inView) look = (d2 < middleSqr ? 0 : d2 < farSqr ? 1 : 2) + (shadow ? 0 : 3); else if (shadow) look = 6; else continue;
                scratch[look][counts[look]++] = m;
            }
            int lods = batch.mesh.GetIndexCount(0) < 3900 ? 1 : batch.mesh.lodCount;   // the bare trees are light and would lose their thin twigs
            for (int s = 0; s < batch.materials.Length; s++)
                for (int k = 0; k < Looks.Length; k++)
                    Draw(batch.mesh, s, batch.materials[s], scratch[k], counts[k], cam, bounds, Looks[k].shadow, Mathf.Min(Looks[k].lod, lods - 1));
        }
    }

    private void Draw(Mesh mesh, int submesh, Material material, Matrix4x4[] instanceData, int count, Camera cam, Bounds bounds, ShadowCastingMode mode, int lod)
    {
        if (material == null || count <= 0) return;

        var rp = new RenderParams(material)
        {
            camera = cam,                       // only this camera, otherwise every camera would draw it again
            layer = gameObject.layer,
            shadowCastingMode = mode,
            receiveShadows = true,
            worldBounds = bounds,
            forceMeshLod = lod
        };

        for (int start = 0; start < count; start += MaxInstancesPerCall)
            Graphics.RenderMeshInstanced(rp, mesh, submesh, instanceData, Mathf.Min(MaxInstancesPerCall, count - start), start);
    }
}
