using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Scatters thin grass tufts over the forest floor and renders them with GPU instancing.
///
/// - No GameObjects per tuft and no colliders at all: grass is purely visual and never affects movement.
/// - One tiny procedural mesh (three thin blades, 9 triangles) is reused for every tuft; three slightly different
///   greens (instancing-enabled copies of the project's green material) keep the field from looking uniform.
/// - Natural layout: jittered grid positions, a smooth noise field that makes patches and bare spots, random
///   height / width / rotation / lean per tuft.
/// - Kept clear of: the spawn points, tree trunks (read from ForestGenerator), and the plane edge. The open spawn
///   arena gets a thinner meadow so it still reads as an open play area.
/// - Deterministic (fixed seed), so every peer generates the same field; nothing is networked.
/// </summary>
[ExecuteAlways]
public class GrassField : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Used to keep grass off tree trunks and to know where the open arena is.")]
    [SerializeField] private ForestGenerator forest;
    [Tooltip("Green material to copy (the project's M_Green). The asset itself is not modified.")]
    [SerializeField] private Material sourceMaterial;

    [Header("Area")]
    [SerializeField] private float halfExtent = 40f;
    [SerializeField] private float edgeInset = 0.4f;

    [Header("Distribution")]
    [SerializeField] private int seed = 777;
    [Tooltip("Grid cell size in metres; one tuft per cell at most (smaller = denser).")]
    [SerializeField] private float cellSize = 0.5f;
    [Tooltip("Chance a cell grows a tuft in the thickest patches / in the thinnest bare spots.")]
    [SerializeField] private float maxCoverage = 0.95f;
    [SerializeField] private float minCoverage = 0.12f;
    [SerializeField] private float patchNoiseScale = 0.11f;
    [Tooltip("Coverage multiplier inside the open spawn arena.")]
    [SerializeField] private float arenaCoverage = 0.5f;
    [Tooltip("Bare ground around each spawn point (spawns are on a circle of radius 3).")]
    [SerializeField] private float spawnPadRadius = 1.8f;
    [SerializeField] private float spawnCircleRadius = 3f;
    [Tooltip("Extra gap between a trunk collider and the nearest grass.")]
    [SerializeField] private float trunkClearance = 0.5f;

    [Header("Tuft shape")]
    [SerializeField] private Vector2 heightRange = new Vector2(0.35f, 0.75f);
    [SerializeField] private Vector2 widthRange = new Vector2(0.8f, 1.4f);
    [SerializeField] private float maxLeanDegrees = 12f;

    [Header("Colours (multiplied with the source material's colour)")]
    [SerializeField] private Color[] shades =
    {
        new Color(1.92f, 0.88f, 0.49f),   // light, warm yellow-green (0.55, 0.80, 0.24)
        new Color(1.40f, 0.75f, 0.41f),   // mid (0.40, 0.68, 0.20)
        new Color(0.98f, 0.61f, 0.37f),   // dark (0.28, 0.55, 0.18)
    };

    private const int MaxInstancesPerCall = 1023;

    [Header("Culling")]
    [Tooltip("The field is split into square chunks; only chunks in front of the camera and within range are drawn.")]
    [SerializeField] private float chunkSize = 20f;
    [SerializeField] private float drawDistance = 48f;
    public float DrawDistance { get => drawDistance; set => drawDistance = Mathf.Max(10f, value); }

    private Mesh tuftMesh;
    private Material[] shadeMaterials = new Material[0];
    private Matrix4x4[][][] chunkMatrices = new Matrix4x4[0][][];   // [chunk][shade][instance]
    private Bounds[] chunkBounds = new Bounds[0];
    private readonly Plane[] frustumPlanes = new Plane[6];
    private bool generated;
    private int totalTufts;

    public int TuftCount { get { EnsureGenerated(); return totalTufts; } }

    /// <summary>World positions (x, z) of every tuft; for tests and tools.</summary>
    public IReadOnlyList<Vector2> Positions { get { EnsureGenerated(); return positions; } }
    private readonly List<Vector2> positions = new List<Vector2>();

    private void OnEnable()
    {
        Generate();
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        Release();
        generated = false;
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        // Assets may not be destroyed immediately inside OnValidate, so regenerate right after it.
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
        Release();
        positions.Clear();
        totalTufts = 0;
        if (sourceMaterial == null) { generated = true; return; }

        tuftMesh = BuildTuftMesh();
        int shadeCount = Mathf.Max(1, shades != null ? shades.Length : 0);
        shadeMaterials = new Material[shadeCount];
        for (int i = 0; i < shadeCount; i++)
        {
            var m = new Material(sourceMaterial) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * (shades != null && shades.Length > 0 ? shades[i] : Color.white));
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);          // thin blades must be visible from both sides
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f); // matte, no glossy highlights
            shadeMaterials[i] = m;
        }

        // Trunks to keep clear, in a coarse hash grid so each tuft only checks its neighbours.
        var trunkPos = new List<Vector2>(); var trunkRad = new List<float>();
        float arenaRadius = 0f;
        if (forest != null)
        {
            var tp = forest.TrunkPositions; var tr = forest.TrunkRadii;
            for (int i = 0; i < tp.Count; i++) { trunkPos.Add(tp[i]); trunkRad.Add(tr[i]); }
            arenaRadius = forest.ClearRadius;
        }
        const float hashCell = 4f;
        var hash = new Dictionary<Vector2Int, List<int>>();
        for (int i = 0; i < trunkPos.Count; i++)
        {
            var k = new Vector2Int(Mathf.FloorToInt(trunkPos[i].x / hashCell), Mathf.FloorToInt(trunkPos[i].y / hashCell));
            if (!hash.TryGetValue(k, out var l)) hash[k] = l = new List<int>();
            l.Add(i);
        }

        var spawnPoints = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f * Mathf.Deg2Rad;
            spawnPoints[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * spawnCircleRadius;
        }

        var rng = new System.Random(seed);
        int chunksPerSide = Mathf.Max(1, Mathf.CeilToInt(halfExtent * 2f / chunkSize));
        var lists = new List<Matrix4x4>[chunksPerSide * chunksPerSide][];
        for (int c = 0; c < lists.Length; c++)
        {
            lists[c] = new List<Matrix4x4>[shadeCount];
            for (int i = 0; i < shadeCount; i++) lists[c][i] = new List<Matrix4x4>();
        }

        float lo = -halfExtent + edgeInset, hi = halfExtent - edgeInset;
        var local2World = transform.localToWorldMatrix;

        for (float cx = lo; cx < hi; cx += cellSize)
        {
            for (float cz = lo; cz < hi; cz += cellSize)
            {
                // Always draw the same nine random numbers per cell, so skipping a cell never shifts the others.
                double uSkip = rng.NextDouble(), uX = rng.NextDouble(), uZ = rng.NextDouble();
                double uShape = rng.NextDouble(), uRot = rng.NextDouble();
                double uWidth = rng.NextDouble(), uLean = rng.NextDouble(), uLeanDir = rng.NextDouble(), uShade = rng.NextDouble();

                float x = cx + (float)uX * cellSize, z = cz + (float)uZ * cellSize;
                if (x < lo || x > hi || z < lo || z > hi) continue;

                // Patches and bare spots from a smooth noise field.
                float noise = Mathf.PerlinNoise(x * patchNoiseScale + 11.3f, z * patchNoiseScale + 47.9f);
                float coverage = Mathf.Lerp(minCoverage, maxCoverage, Mathf.SmoothStep(0f, 1f, noise));
                if (forest != null && arenaRadius > 0f && forest.PlainContains(x, z)) coverage *= arenaCoverage;
                if (uSkip > coverage) continue;

                var p = new Vector2(x, z);
                if (NearSpawn(p, spawnPoints) || NearTrunk(p, hash, trunkPos, trunkRad, hashCell)) continue;

                float height = Mathf.Lerp(heightRange.x, heightRange.y, (float)uShape);
                float width = Mathf.Lerp(widthRange.x, widthRange.y, (float)uWidth) * Mathf.Lerp(0.85f, 1.15f, (float)uShape);
                var rot = Quaternion.Euler((float)(uLean * 2.0 - 1.0) * maxLeanDegrees, (float)uRot * 360f, (float)(uLeanDir * 2.0 - 1.0) * maxLeanDegrees);
                int shade = Mathf.Min(shadeCount - 1, (int)(uShade * shadeCount));

                int chunkX = Mathf.Clamp(Mathf.FloorToInt((x + halfExtent) / chunkSize), 0, chunksPerSide - 1);
                int chunkZ = Mathf.Clamp(Mathf.FloorToInt((z + halfExtent) / chunkSize), 0, chunksPerSide - 1);
                lists[chunkZ * chunksPerSide + chunkX][shade].Add(local2World * Matrix4x4.TRS(new Vector3(x, 0f, z), rot, new Vector3(width, height, width)));
                positions.Add(p);
            }
        }

        chunkMatrices = new Matrix4x4[lists.Length][][];
        chunkBounds = new Bounds[lists.Length];
        for (int c = 0; c < lists.Length; c++)
        {
            chunkMatrices[c] = new Matrix4x4[shadeCount][];
            for (int i = 0; i < shadeCount; i++) { chunkMatrices[c][i] = lists[c][i].ToArray(); totalTufts += chunkMatrices[c][i].Length; }

            int cx = c % chunksPerSide, cz = c / chunksPerSide;
            var center = transform.TransformPoint(new Vector3(-halfExtent + (cx + 0.5f) * chunkSize, 0.4f, -halfExtent + (cz + 0.5f) * chunkSize));
            chunkBounds[c] = new Bounds(center, new Vector3(chunkSize, 1.2f, chunkSize));
        }
        generated = true;
    }

    /// <summary>
    /// Removes every grass tuft inside this (rotated) box, e.g. where a Foundation was placed. Every peer calls it with
    /// the same box, so the cleared patch looks the same everywhere. Only tufts whose root lies inside the box are removed.
    /// </summary>
    public int ClearArea(Vector3 center, Vector3 halfExtents, Quaternion rotation)
    {
        if (!generated) return 0;
        var inverse = Quaternion.Inverse(rotation);
        var box = new Bounds(center, Vector3.zero); box.Expand(halfExtents.magnitude * 2f);
        int removed = 0;
        for (int c = 0; c < chunkMatrices.Length; c++)
        {
            if (!chunkBounds[c].Intersects(box)) continue;
            for (int s = 0; s < chunkMatrices[c].Length; s++)
            {
                var data = chunkMatrices[c][s];
                var keep = new List<Matrix4x4>(data.Length);
                foreach (var m in data)
                {
                    var local = inverse * ((Vector3)m.GetColumn(3) - center);
                    bool inside = Mathf.Abs(local.x) <= halfExtents.x && Mathf.Abs(local.z) <= halfExtents.z && Mathf.Abs(local.y) <= halfExtents.y + 1f;
                    if (inside) removed++; else keep.Add(m);
                }
                if (keep.Count != data.Length) { chunkMatrices[c][s] = keep.ToArray(); totalTufts -= data.Length - keep.Count; }
            }
        }
        return removed;
    }

    private bool NearSpawn(Vector2 p, Vector2[] spawns)
    {
        foreach (var s in spawns)
            if ((p - s).sqrMagnitude < spawnPadRadius * spawnPadRadius) return true;
        return false;
    }

    private bool NearTrunk(Vector2 p, Dictionary<Vector2Int, List<int>> hash, List<Vector2> pos, List<float> rad, float hashCell)
    {
        var key = new Vector2Int(Mathf.FloorToInt(p.x / hashCell), Mathf.FloorToInt(p.y / hashCell));
        for (int gx = -1; gx <= 1; gx++)
        {
            for (int gz = -1; gz <= 1; gz++)
            {
                if (!hash.TryGetValue(new Vector2Int(key.x + gx, key.y + gz), out var list)) continue;
                foreach (int i in list)
                {
                    float clear = rad[i] + trunkClearance;
                    if ((p - pos[i]).sqrMagnitude < clear * clear) return true;
                }
            }
        }
        return false;
    }

    /// <summary>Three thin blades (a tapered quad plus a tip triangle each) fanned around the origin: 9 triangles, 15 vertices.</summary>
    private static Mesh BuildTuftMesh()
    {
        var verts = new List<Vector3>(); var tris = new List<int>(); var normals = new List<Vector3>();
        const float baseWidth = 0.09f;
        // yaw, lean, height multiplier, sideways offset
        var blades = new (float yaw, float lean, float h, float off)[]
        {
            (0f, 0.10f, 1.00f, 0.00f),
            (60f, -0.08f, 0.80f, 0.03f),
            (120f, 0.14f, 0.90f, -0.03f),
        };

        foreach (var b in blades)
        {
            var rot = Quaternion.Euler(0f, b.yaw, 0f);
            Vector3 O(float x, float y, float z) => rot * new Vector3(x + b.off, y * b.h, z) ;
            int i0 = verts.Count;
            verts.Add(O(-baseWidth * 0.5f, 0f, 0f));                 // base left
            verts.Add(O(baseWidth * 0.5f, 0f, 0f));                  // base right
            verts.Add(O(-baseWidth * 0.38f, 0.55f, b.lean * 0.4f));  // mid left
            verts.Add(O(baseWidth * 0.38f, 0.55f, b.lean * 0.4f));   // mid right
            verts.Add(O(0f, 1f, b.lean));                            // tip
            for (int k = 0; k < 5; k++) normals.Add(Vector3.up);     // lit like the ground, from either side
            tris.AddRange(new[] { i0, i0 + 2, i0 + 1, i0 + 1, i0 + 2, i0 + 3, i0 + 2, i0 + 4, i0 + 3 });
        }

        var mesh = new Mesh { name = "GrassTuft", hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private void Release()
    {
        foreach (var m in shadeMaterials) DestroyInstance(m);
        shadeMaterials = new Material[0];
        DestroyInstance(tuftMesh); tuftMesh = null;
        chunkMatrices = new Matrix4x4[0][][];
        chunkBounds = new Bounds[0];
    }

    private static void DestroyInstance(Object obj)
    {
        if (obj == null) return;
        if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
    }

    // ------------------------------------------------------------------ rendering

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (!generated || tuftMesh == null) return;
        if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;

        // Short grass casts no shadows, so a chunk that is out of view or too far away needs no drawing at all.
        GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);
        Vector3 camPos = cam.transform.position;
        float maxSqr = drawDistance * drawDistance;

        for (int c = 0; c < chunkMatrices.Length; c++)
        {
            var bounds = chunkBounds[c];
            if (bounds.SqrDistance(camPos) > maxSqr) continue;
            if (!GeometryUtility.TestPlanesAABB(frustumPlanes, bounds)) continue;

            for (int s = 0; s < chunkMatrices[c].Length; s++)
            {
                var data = chunkMatrices[c][s];
                if (data.Length == 0 || shadeMaterials[s] == null) continue;

                var rp = new RenderParams(shadeMaterials[s])
                {
                    camera = cam,
                    layer = gameObject.layer,
                    shadowCastingMode = ShadowCastingMode.Off,   // short grass: no shadows cast, but it receives them
                    receiveShadows = true,
                    worldBounds = bounds
                };
                for (int start = 0; start < data.Length; start += MaxInstancesPerCall)
                    Graphics.RenderMeshInstanced(rp, tuftMesh, 0, data, Mathf.Min(MaxInstancesPerCall, data.Length - start), start);
            }
        }
    }
}
