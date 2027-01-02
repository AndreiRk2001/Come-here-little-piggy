using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor tool: builds the Wolf's floating island and its portal in the open scene as ordinary objects you can move, change and delete ("WolfIsland",
/// "IslandPortal"). Running it again REPLACES both (it asks first), so after you have arranged them by hand do not run it again. Also adds IslandSystem to the
/// DayNightCycle object. The made shapes are kept in Assets/Meshes/Island.
/// </summary>
public static partial class IslandBuilder
{
    /// <summary>Farther from the plain than any camera sees (1000 m), so neither can be seen from the other.</summary>
    private static readonly Vector3 IslandPlace = new Vector3(-1600f, 120f, 0f);
    private const string MeshFolder = "Assets/Meshes/Island", MatFolder = "Assets/Materials/Island";
    private const string Vanilla = "Assets/Meshes/VanillaArt/Prefabs/", Kenney = "Assets/Meshes/Kenny Assets/Models/FBX format/";

    [MenuItem("Piggy/Build the wolf island in the scene")]
    private static void Menu()
    {
        if ((GameObject.Find("WolfIsland") != null || GameObject.Find("IslandPortal") != null)
            && !EditorUtility.DisplayDialog("Build the wolf island", "The island and the portal already exist. Building them again throws away everything you changed on them by hand.", "Replace them", "Cancel")) return;
        Debug.Log(Build());
    }

    // ------------------------------------------------------------------ small helpers

    private static Material Mat(string name, Color colour, string shader = "Universal Render Pipeline/Lit", bool twoSided = false)
    {
        string path = MatFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", twoSided ? 0f : 2f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Mesh Save(Mesh mesh, string name)
    {
        string path = MeshFolder + "/" + name + ".asset"; mesh.name = name;
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { old.Clear(); EditorUtility.CopySerialized(mesh, old); old.name = name; EditorUtility.SetDirty(old); Object.DestroyImmediate(mesh); return old; }
        AssetDatabase.CreateAsset(mesh, path); return mesh;
    }

    private static GameObject Obj(Transform parent, string name, Vector3 pos, Mesh mesh, params Material[] mats)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        return go;
    }

    private static Transform Point(Transform parent, string name, Vector3 pos, float yaw = 0f)
    {
        var t = new GameObject(name).transform; t.SetParent(parent, false); t.localPosition = pos; t.localRotation = Quaternion.Euler(0f, yaw, 0f); return t;
    }

    private static GameObject Prim(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3? euler = null, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(type); go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat; if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    /// <summary>A piece from the asset packs. Never static: the portal moves every day, and a static object cannot move in the built game.</summary>
    private static GameObject Piece(Transform parent, string path, Vector3 pos, Vector3 euler, float scale, bool collider = true, Material mat = null)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogWarning("IslandBuilder: missing " + path); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(euler); go.transform.localScale = Vector3.one * scale;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        if (mat != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
        if (collider) PropField.AddColliders(go, false);
        return go;
    }

    // ------------------------------------------------------------------ shapes (low poly: every face has its own corners, so the light is flat)

    private class Shape
    {
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<List<int>> subs = new List<List<int>>();
        public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
        {
            while (subs.Count <= sub) subs.Add(new List<int>());
            if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-10f) return;
            subs[sub].Add(v.Count); subs[sub].Add(v.Count + 1); subs[sub].Add(v.Count + 2); v.Add(a); v.Add(b); v.Add(c);
        }
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(sub, a, b, c); Tri(sub, a, c, d); }
        public Mesh Make()
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }
    }

    /// <summary>Rings of points joined into a skin; ring i belongs to submesh sub(i) (rings go from top to bottom, clockwise seen from above).</summary>
    private static void Skin(Shape s, List<Vector3[]> rings, System.Func<int, int> sub)
    {
        for (int r = 0; r + 1 < rings.Count; r++)
        {
            var a = rings[r]; var b = rings[r + 1]; int n = a.Length;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; s.Quad(sub(r), a[i], b[i], b[j], a[j]); }
        }
    }

    private static float Noise(float x, float y) => Mathf.PerlinNoise(x + 100f, y + 100f) * 2f - 1f;

    private static Mesh Blob(int seed, float rough)
    {
        var s = new Shape(); var rings = new List<Vector3[]>(); const int rows = 7, cols = 10;
        for (int r = 0; r <= rows; r++)
        {
            float lat = Mathf.PI * r / rows; var ring = new Vector3[cols];
            for (int c = 0; c < cols; c++)
            {
                float lon = -2f * Mathf.PI * (c + (r % 2) * 0.5f) / cols; var d = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon));
                ring[c] = d * (1f + rough * Noise(d.x * 2.3f + seed * 7.1f + d.z, d.y * 2.3f + d.z * 1.7f + seed * 3.3f));
            }
            rings.Add(ring);
        }
        Skin(s, rings, _ => 0); return s.Make();
    }

    private static Vector3[] RingAt(Vector3 centre, Vector3 up, float radius, int n, float twist = 0f)
    {
        var q = Quaternion.FromToRotation(Vector3.up, up); var ring = new Vector3[n];
        for (int i = 0; i < n; i++) { float a = -2f * Mathf.PI * i / n + twist; ring[i] = centre + q * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius; }
        return ring;
    }

    /// <summary>A bent tube through these points (the first is the upper end).</summary>
    private static void Tube(Shape s, int sub, Vector3[] path, float r0, float r1, int sides)
    {
        var rings = new List<Vector3[]>();
        for (int i = 0; i < path.Length; i++)
        {
            var dir = (path[Mathf.Max(0, i - 1)] - path[Mathf.Min(path.Length - 1, i + 1)]).normalized;
            rings.Add(RingAt(path[i], dir, Mathf.Lerp(r0, r1, i / (path.Length - 1f)), sides));
        }
        Skin(s, rings, _ => sub);
    }

    private const float HalfX = 16f, HalfZ = 13f;
    private static float Edge(float a) => 1f + 0.07f * Noise(Mathf.Cos(a) * 1.7f, Mathf.Sin(a) * 1.7f) + 0.035f * Noise(Mathf.Cos(a) * 5f, Mathf.Sin(a) * 5f + 9f);

    private static Mesh Ground()
    {
        const int n = 44; var s = new Shape(); var rings = new List<Vector3[]>();
        // share of the full size, depth, roughness of each ring from the middle of the lawn over the rim down to the tip of the rock
        float[] size = { 0f, 0.5f, 0.97f, 1f, 0.99f, 0.9f, 0.72f, 0.48f, 0.24f, 0f }, depth = { 0f, 0f, 0f, -0.25f, -1.1f, -2.6f, -5f, -8f, -11f, -12.6f }, rough = { 0f, 0f, 0f, 0f, 0.02f, 0.12f, 0.2f, 0.25f, 0.3f, 0f };
        for (int r = 0; r < size.Length; r++)
        {
            var ring = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = -2f * Mathf.PI * i / n, k = size[r] * Edge(a) * (1f + rough[r] * Noise(i * 0.53f + r * 3.1f, r * 2.2f));
                ring[i] = new Vector3(Mathf.Cos(a) * HalfX * k, depth[r] * (1f + rough[r] * Noise(i * 0.71f, r * 5.3f + 20f)), Mathf.Sin(a) * HalfZ * k);
            }
            rings.Add(ring);
        }
        Skin(s, rings, r => r < 3 ? 0 : r < 4 ? 1 : 2);
        return s.Make();
    }

    private static float TrunkRadius(float h) =>
        h < 1.8f ? Mathf.Lerp(2.35f, 1.5f, Mathf.Pow(h / 1.8f, 0.6f)) : h < 4f ? Mathf.Lerp(1.5f, 1.28f, (h - 1.8f) / 2.2f) : Mathf.Lerp(1.28f, 1.42f, (h - 4f) / 3f);

    private static Mesh Trunk()
    {
        var s = new Shape(); var rings = new List<Vector3[]>(); const int n = 16;
        float[] hs = { 7.4f, 7f, 6f, 5f, 4f, 3f, 2f, 1.2f, 0.6f, 0.15f, -0.4f };
        rings.Add(RingAt(new Vector3(0f, 7.5f, 0f), Vector3.up, 0.01f, n));
        foreach (float h in hs)
        {
            var ring = new Vector3[n]; float flare = Mathf.Clamp01(1f - h / 1.8f);
            for (int i = 0; i < n; i++)
            {
                float a = -2f * Mathf.PI * i / n, r = TrunkRadius(Mathf.Max(0f, h)) * (1f + 0.26f * flare * Mathf.Cos(a * 5f + 0.6f) + 0.035f * Noise(i * 1.3f, h * 1.9f));
                ring[i] = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
            }
            rings.Add(ring);
        }
        Skin(s, rings, _ => 0);
        // the boughs that carry the crown
        for (int i = 0; i < 5; i++)
        {
            float a = i * 72f * Mathf.Deg2Rad + 0.4f; var o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Tube(s, 0, new[] { o * 3.9f + Vector3.up * (10f + i % 2), o * 2.6f + Vector3.up * 8.9f, o * 1.3f + Vector3.up * 7.6f, o * 0.5f + Vector3.up * 6.4f }, 0.22f, 0.75f, 7);
        }
        return s.Make();
    }

    // ------------------------------------------------------------------ build

    public static string Build()
    {
        var cycle = Object.FindAnyObjectByType<DayNightCycle>();
        if (cycle == null) return "no DayNightCycle in the scene";
        System.IO.Directory.CreateDirectory(MeshFolder); System.IO.Directory.CreateDirectory(MatFolder); AssetDatabase.Refresh();
        foreach (var n in new[] { "WolfIsland", "IslandPortal" }) { var old = GameObject.Find(n); if (old != null) Object.DestroyImmediate(old); }

        var grass = Mat("M_IslandGrass", new Color(0.27f, 0.5f, 0.17f)); var dirt = Mat("M_IslandDirt", new Color(0.36f, 0.24f, 0.14f)); var rock = Mat("M_IslandRock", new Color(0.42f, 0.42f, 0.46f));
        var bark = Mat("M_IslandBark", new Color(0.45f, 0.29f, 0.18f)); var root = Mat("M_IslandRoot", new Color(0.34f, 0.2f, 0.17f), twoSided: true); var leaf = Mat("M_IslandLeaves", new Color(0.16f, 0.55f, 0.2f));
        var dark = Mat("M_IslandFaceDark", new Color(0.06f, 0.035f, 0.03f), "Universal Render Pipeline/Unlit", true); var eye = Mat("M_IslandEye", new Color(1f, 0.83f, 0.36f), "Universal Render Pipeline/Unlit");
        var water = Mat("M_IslandWater", new Color(0.2f, 0.62f, 0.92f), "Universal Render Pipeline/Unlit", true); var foam = Mat("M_IslandFoam", new Color(0.78f, 0.93f, 1f), "Universal Render Pipeline/Unlit");
        var cloud = Mat("M_IslandCloud", new Color(0.93f, 0.95f, 1f)); var swirl = Mat("M_PortalSwirl", Color.white, "Piggy/PortalSwirl");
        var kenney = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_KenneyColormap.mat");
        var blobs = new Mesh[4]; for (int i = 0; i < blobs.Length; i++) blobs[i] = Save(Blob(i + 1, 0.22f), "Blob" + i);

        var rng = new System.Random(20270101); float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        // ================================================================ the island
        var islandGo = new GameObject("WolfIsland"); islandGo.transform.position = IslandPlace; var island = islandGo.AddComponent<WolfIsland>(); var top = islandGo.transform;
        var ground = Obj(top, "IslandGround", Vector3.zero, Save(Ground(), "IslandGround"), grass, dirt, rock); ground.AddComponent<MeshCollider>();

        // boulders hanging at the rim
        var hanging = Point(top, "HangingRocks", Vector3.zero);
        for (int i = 0; i < 13; i++)
        {
            float a = i * 2f * Mathf.PI / 13f + R(-0.15f, 0.15f);
            var go = Obj(hanging, "Rock", new Vector3(Mathf.Cos(a) * HalfX * 0.88f, R(-5f, -3.9f), Mathf.Sin(a) * HalfZ * 0.9f), blobs[i % 4], rock);
            go.transform.localScale = new Vector3(R(1.8f, 2.8f), R(2.2f, 4.2f), R(1.8f, 2.8f)); go.transform.localRotation = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f));
        }

        // ---- the tree
        var treePos = new Vector3(4.5f, 0f, 3.5f); var spawnPos = new Vector3(-1f, 1.15f, -7f);
        var treeRoot = Point(top, "OldTree", treePos, Mathf.Atan2(spawnPos.x - treePos.x, spawnPos.z - treePos.z) * Mathf.Rad2Deg);   // its face looks at whoever arrives
        var tree = treeRoot.gameObject.AddComponent<IslandTree>(); tree.faceRadius = 1.3f;
        var hit = new GameObject("TrunkCollider"); hit.transform.SetParent(treeRoot, false); hit.transform.localPosition = new Vector3(0f, 4f, 0f);
        var capsule = hit.AddComponent<CapsuleCollider>(); capsule.radius = 1.45f; capsule.height = 9f; tree.trunkCollider = capsule;
        var trunk = Obj(treeRoot, "Trunk", Vector3.zero, Save(Trunk(), "OldTreeTrunk"), bark); tree.trunk = trunk.transform;
        // five clumps on the tips of the boughs (they stay as tufts to the end), three on top that wither away
        var tips = new Vector3[5]; for (int i = 0; i < 5; i++) { float a = i * 72f * Mathf.Deg2Rad + 0.4f; tips[i] = new Vector3(Mathf.Cos(a) * 3.9f, 10f + i % 2, Mathf.Sin(a) * 3.9f); }
        var crown = new[] { tips[0], tips[1], tips[2], tips[3], tips[4], new Vector3(0.9f, 11.4f, 0.8f), new Vector3(-1.2f, 11.6f, -0.9f), new Vector3(0f, 12.7f, 0f) }; tree.witherTo = tips;
        for (int i = 0; i < 5; i++) crown[i] += new Vector3(tips[i].x * 0.04f, -0.4f, tips[i].z * 0.04f);
        var size = new[] { 2.7f, 2.6f, 2.7f, 2.5f, 2.6f, 2.8f, 2.8f, 2.8f }; var leaves = new List<Renderer>();
        for (int i = 0; i < crown.Length; i++)
        {
            var go = Obj(trunk.transform, "Leaves" + i, crown[i], blobs[i % 4], leaf); go.transform.localScale = new Vector3(size[i] * 1.15f, size[i] * 0.85f, size[i] * 1.1f); go.transform.localRotation = Quaternion.Euler(0f, i * 47f, 0f);
            leaves.Add(go.GetComponent<Renderer>());
        }
        tree.leaves = leaves.ToArray();
        var face = Point(trunk.transform, "Face", new Vector3(0f, 3.75f, 0f));
        Transform Eye(string name, float x)
        {
            float z = Mathf.Sqrt(1.3f * 1.3f - x * x); var holder = Point(face, name, new Vector3(x, 0.55f, z), Mathf.Asin(x / 1.3f) * Mathf.Rad2Deg);
            var open = new GameObject("Open").transform; open.SetParent(holder, false);
            Prim(open, "Socket", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.62f, 0.3f, 0.22f), dark); Prim(open, "Iris", PrimitiveType.Sphere, new Vector3(0f, 0f, 0.06f), new Vector3(0.24f, 0.2f, 0.16f), eye); Prim(open, "Pupil", PrimitiveType.Sphere, new Vector3(0f, 0f, 0.115f), new Vector3(0.1f, 0.13f, 0.09f), dark);
            return holder;
        }
        var left = Eye("EyeL", -0.52f); var right = Eye("EyeR", 0.52f); tree.eyeL = left.Find("Open"); tree.eyeR = right.Find("Open");
        Transform Brow(Transform holder, float side) { var t = Point(holder, "Brow", new Vector3(0f, 0.3f, 0.06f)); Prim(t, "Ridge", PrimitiveType.Cube, Vector3.zero, new Vector3(0.78f, 0.17f, 0.24f), bark, new Vector3(0f, 0f, 3f * side)); return t; }
        tree.browL = Brow(left, 1f); tree.browR = Brow(right, -1f);
        Transform Tear(Transform holder) { var t = Prim(holder, "Tear", PrimitiveType.Sphere, new Vector3(0f, -0.2f, 0.1f), new Vector3(0.13f, 0.19f, 0.07f), water).transform; t.gameObject.SetActive(false); return t; }
        tree.tearL = Tear(left); tree.tearR = Tear(right);
        var mouthMesh = new Mesh(); IslandTree.FillMouth(mouthMesh, 0f, 1.3f);
        tree.mouth = Obj(face, "Mouth", new Vector3(0f, -0.55f, 0f), Save(mouthMesh, "OldTreeMouth"), dark).GetComponent<MeshFilter>();
        // its roots come out under the island
        var under = new Shape();
        for (int i = 0; i < 7; i++)
        {
            float x = treePos.x + R(-4f, 5f), z = treePos.z + R(-3.5f, 3f), y = -5.5f; var path = new Vector3[7];
            for (int k = 0; k < path.Length; k++) path[k] = new Vector3(x + Noise(i * 5f, k * 0.8f) * 0.35f * k, y - k * R(0.9f, 1.5f), z + Noise(k * 0.8f, i * 7f) * 0.35f * k);
            Tube(under, 0, path, R(0.35f, 0.55f), 0.06f, 6);
        }
        Obj(top, "HangingRoots", Vector3.zero, Save(under.Make(), "HangingRoots"), root);

        // ---- rocks, waterfall and pond (decoration)
        var falls = Point(top, "RocksAndPond", new Vector3(-8.4f, 0f, 4.6f));
        void Boulder(Vector3 p, Vector3 sc, float yaw, int b) { var go = Obj(falls, "Boulder", p, blobs[b], rock); go.transform.localScale = sc; go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); var mc = go.AddComponent<MeshCollider>(); mc.convex = true; }
        Boulder(new Vector3(-0.6f, 1.5f, 1.6f), new Vector3(3f, 2.6f, 2.2f), 20f, 0); Boulder(new Vector3(0f, 4f, 2f), new Vector3(2f, 1.9f, 1.7f), 80f, 1); Boulder(new Vector3(2.6f, 0.9f, 1f), new Vector3(1.9f, 1.6f, 1.6f), 130f, 2); Boulder(new Vector3(-3.1f, 0.7f, 0.2f), new Vector3(1.5f, 1.3f, 1.5f), 200f, 3);
        var stream = new Shape(); var line = new[] { new Vector3(0.5f, 4.6f, 0.45f), new Vector3(0.4f, 3.4f, 0.05f), new Vector3(0.7f, 2.3f, -0.75f), new Vector3(0.6f, 1.2f, -1.0f), new Vector3(0.7f, 0.05f, -1.35f) }; var wide = new[] { 0.35f, 0.4f, 0.5f, 0.6f, 0.75f };
        for (int i = 0; i + 1 < line.Length; i++) stream.Quad(0, line[i] + Vector3.left * wide[i], line[i] + Vector3.right * wide[i], line[i + 1] + Vector3.right * wide[i + 1], line[i + 1] + Vector3.left * wide[i + 1]);
        Obj(falls, "Waterfall", Vector3.zero, Save(stream.Make(), "Waterfall"), water);
        Prim(falls, "PondRim", PrimitiveType.Cylinder, new Vector3(0.7f, 0.01f, -2.9f), new Vector3(5.8f, 0.02f, 4.2f), dirt); Prim(falls, "Pond", PrimitiveType.Cylinder, new Vector3(0.7f, 0.03f, -2.9f), new Vector3(5.3f, 0.02f, 3.7f), water);
        for (int i = 0; i < 5; i++) Prim(falls, "Foam", PrimitiveType.Sphere, new Vector3(0.1f + i * 0.3f, 0.07f, -1.5f - (i % 2) * 0.2f), new Vector3(0.42f, 0.16f, 0.36f), foam);

        // ---- green things
        var plants = Point(top, "Plants", Vector3.zero);
        for (int i = 0; i < 60; i++)
        {
            float a = R(0f, Mathf.PI * 2f), k = Mathf.Sqrt(R(0.02f, 0.84f)); var p = new Vector3(Mathf.Cos(a) * HalfX * k, 0f, Mathf.Sin(a) * HalfZ * k);
            if ((p - treePos).magnitude < 2.9f || (p - new Vector3(-7.7f, 0f, 3f)).magnitude < 4.4f || new Vector2(p.x + 1f, p.z + 9.4f).magnitude < 2.4f) continue;
            string plant = i % 6 == 0 ? "flower_02" : i % 6 == 3 ? "flower_03" : i % 2 == 0 ? "grass_01" : "grass_02";
            Piece(plants, Vanilla + "Plants/" + plant + ".prefab", p, new Vector3(0f, R(0f, 360f), 0f), R(1.8f, 3f), false);
        }

        // ---- clouds around and below
        var clouds = Point(top, "Clouds", Vector3.zero);
        var haze = Prim(clouds, "CloudSea", PrimitiveType.Cylinder, new Vector3(0f, -42f, 0f), new Vector3(1900f, 0.5f, 1900f), cloud); haze.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // hides the empty brown below the horizon
        for (int i = 0; i < 30; i++)
        {
            float a = i * 2.4f, d = R(18f, 130f); var puff = Point(clouds, "Cloud", new Vector3(Mathf.Cos(a) * d, R(-36f, -19f), Mathf.Sin(a) * d), R(0f, 360f)); float big = R(0.8f, 1.7f);
            for (int k = 0; k < 4; k++)
            {
                var ball = Prim(puff, "Puff", PrimitiveType.Sphere, new Vector3((k - 1.5f) * 6.5f + R(-1f, 1f), R(-0.5f, 1.2f), R(-2.5f, 2.5f)) * big, new Vector3(R(10f, 14f), k == 1 || k == 2 ? R(6f, 8f) : R(3.5f, 5f), R(8f, 11f)) * big, cloud);
                ball.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; ball.GetComponent<MeshRenderer>().receiveShadows = false;
            }
        }

        // ---- places, the way back, the defending roots
        island.spawn = Point(top, "ArriveHere", spawnPos, Mathf.Atan2(treePos.x - spawnPos.x, treePos.z - spawnPos.z) * Mathf.Rad2Deg);
        var back = Point(top, "WayBack", new Vector3(-1f, 0f, -10.6f));
        for (int i = 0; i < 9; i++)   // an arch of stones
        {
            float a = Mathf.PI * i / 8f; var go = Obj(back, "ArchStone", new Vector3(Mathf.Cos(a) * 1.95f, i == 0 || i == 8 ? 0.5f : 1.9f + Mathf.Sin(a) * 2f, 0f), blobs[i % 4], rock);
            go.transform.localScale = new Vector3(0.62f, i == 0 || i == 8 ? 1.1f : 0.6f, 0.62f); go.transform.localRotation = Quaternion.Euler(0f, i * 50f, 0f);
        }
        Swirl(back, new Vector3(0f, 2f, 0f), new Vector3(3.5f, 3.9f, 1f), swirl); Glow(back, new Vector3(0f, 2f, 1.2f));
        island.exit = Point(back, "ExitMiddle", new Vector3(0f, 1.8f, 0f));
        var box = new GameObject("Bounds"); box.transform.SetParent(top, false); box.transform.localPosition = new Vector3(0f, -5f, 0f);
        var bounds = box.AddComponent<BoxCollider>(); bounds.isTrigger = true; bounds.size = new Vector3(90f, 90f, 90f); island.bounds = bounds; island.tree = tree;
        box.layer = LayerMask.NameToLayer("Ignore Raycast");
        var rootList = new List<RootTentacle>(); var guards = Point(top, "DefendingRoots", Vector3.zero);
        for (int i = 0; i < 3; i++)
        {
            var holder = Point(guards, "Root" + i, treePos); var rt = holder.gameObject.AddComponent<RootTentacle>();
            rt.body = Obj(holder, "Body", Vector3.zero, null, root).GetComponent<MeshFilter>(); rt.mound = Obj(holder, "Mound", Vector3.zero, blobs[i], dirt).transform; rt.mound.localScale = new Vector3(1.5f, 0.55f, 1.5f) * 0.5f; rootList.Add(rt);
        }
        island.roots = rootList.ToArray();

        // ================================================================ the portal: cart, barrels, sign
        var portalGo = new GameObject("IslandPortal"); var portal = portalGo.AddComponent<IslandPortal>(); portalGo.transform.position = new Vector3(0f, 0f, 22f);   // in the open, so it is easy to arrange; IslandSystem moves it every day
        var content = Point(portalGo.transform, "Content", Vector3.zero); portal.content = content.gameObject;
        // +z is the front: where the Wolf walks in and comes out, and where the sign stands
        Piece(content, Vanilla + "Props/cart_01.prefab", new Vector3(-2.75f, 1.05f, 0.1f), new Vector3(0f, 8f, 98f), 1.25f);                    // the cart, thrown on its side
        string barrel = Vanilla + "Props/barrel_01.prefab";
        Piece(content, barrel, new Vector3(2.1f, 0f, 0.1f), new Vector3(0f, 20f, 0f), 1.3f); Piece(content, barrel, new Vector3(3.15f, 0f, -0.1f), new Vector3(0f, 95f, 0f), 1.3f); Piece(content, barrel, new Vector3(2.65f, 1.19f, 0f), new Vector3(0f, 200f, 0f), 1.3f);
        Piece(content, barrel, new Vector3(2.35f, 2.38f, 0.05f), new Vector3(0f, 310f, 0f), 1.15f); Piece(content, barrel, new Vector3(3.3f, 0.5f, 1.3f), new Vector3(90f, 35f, 0f), 1.3f);   // the last one has rolled off
        Piece(content, Vanilla + "Props/3planks_01.prefab", new Vector3(1.9f, 0.03f, 2.2f), new Vector3(0f, 40f, 0f), 1.2f);
        Swirl(content, new Vector3(0f, 1.95f, 0f), new Vector3(3.5f, 3.8f, 1f), swirl); Glow(content, new Vector3(0f, 2f, 1.4f));
        portal.gate = Point(content, "GateMiddle", new Vector3(0f, 1.8f, 0f)); portal.front = Point(content, "ComeOutHere", new Vector3(0f, 1.15f, 3.6f));
        var sign = Piece(content, Kenney + "signpost-single.fbx", new Vector3(-2.3f, 0f, 2.7f), new Vector3(0f, 18f, 0f), 5.4f, true, kenney); if (sign != null) sign.name = "Sign";
        var b = new Bounds(new Vector3(-2.3f, 1.2f, 2.7f) + portalGo.transform.position, Vector3.one); if (sign != null) { b = new Bounds(); bool first = true; foreach (var r in sign.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); } }
        var look = new GameObject("SignLookZone"); look.transform.SetParent(content, false); look.transform.position = b.center; look.layer = LayerMask.NameToLayer("Ignore Raycast");
        var lookBox = look.AddComponent<BoxCollider>(); lookBox.isTrigger = true; lookBox.size = b.size + new Vector3(0.5f, 0.3f, 0.5f); portal.signZone = lookBox;
        portal.signTop = Point(content, "TextComesOutHere", portalGo.transform.InverseTransformPoint(new Vector3(b.center.x, b.max.y - b.size.y * 0.2f, b.center.z)));

        if (cycle.GetComponent<IslandSystem>() == null) cycle.gameObject.AddComponent<IslandSystem>();
        BuildSpots(); var parked = Object.FindAnyObjectByType<IslandPortalSpot>(); if (parked != null) portalGo.transform.SetPositionAndRotation(parked.transform.position, parked.transform.rotation);
        EditorSceneManager.MarkSceneDirty(cycle.gameObject.scene); AssetDatabase.SaveAssets();
        return "island at " + IslandPlace + ", sign " + b.size.ToString("F1") + ", renderers " + islandGo.GetComponentsInChildren<Renderer>(true).Length;
    }

    /// <summary>Four places for the portal, one on each side of the map: in the forest near its outer edge, where there is the most room between the trees. Only if there are none yet.</summary>
    public static string BuildSpots()
    {
        if (GameObject.Find("PortalSpots") != null) return "PortalSpots already exist";
        var forest = Object.FindAnyObjectByType<ForestGenerator>(); var zone = Object.FindAnyObjectByType<ForestZone>(); if (forest == null || zone == null) return "no forest";
        var root = new GameObject("PortalSpots").transform; var trunks = forest.TrunkPositions; var radii = forest.TrunkRadii; string names = "ENWS", report = "";
        var rng = new System.Random(88);
        for (int side = 0; side < 4; side++)
        {
            var o = side == 0 ? Vector3.right : side == 1 ? Vector3.forward : side == 2 ? Vector3.left : Vector3.back; var along = Vector3.Cross(Vector3.up, o); float best = -1f; Vector3 place = default;
            for (int k = 0; k < 4000; k++)
            {
                var at = o * (forest.HalfExtent - Mathf.Lerp(5f, 13f, (float)rng.NextDouble())) + along * Mathf.Lerp(-45f, 45f, (float)rng.NextDouble()); var front = at - o * 3.6f;
                if (!zone.Contains(front, 0f, zone.WolfInset + 3f) || forest.InCorridor(at.x, at.z, 3f)) continue;
                float room = 9f;
                for (int i = 0; i < trunks.Count; i++) room = Mathf.Min(room, Vector2.Distance(trunks[i], new Vector2(at.x, at.z)) - radii[i], Vector2.Distance(trunks[i], new Vector2(front.x, front.z)) - radii[i] + 1.3f);
                if (room <= best) continue;
                bool taken = false; foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 1.5f, at + Vector3.up * 3f, 3.2f)) if (c.name != "Ground" && c.name != "Trunk") taken = true;
                if (!taken) { best = room; place = at; }
            }
            var spot = Point(root, "PortalSpot_" + names[side], place, Mathf.Atan2(-o.x, -o.z) * Mathf.Rad2Deg); spot.gameObject.AddComponent<IslandPortalSpot>(); report += spot.name + " " + place.ToString("F0") + " room " + best.ToString("F1") + " m; ";
        }
        var portal = Object.FindAnyObjectByType<IslandPortal>(); if (portal != null) portal.transform.SetPositionAndRotation(root.GetChild(0).position, root.GetChild(0).rotation);   // parked on the first one while you edit
        EditorSceneManager.MarkSceneDirty(root.gameObject.scene); return report;
    }

    private static void Swirl(Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = Prim(parent, "Swirl", PrimitiveType.Quad, pos, scale, mat); go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static void Glow(Transform parent, Vector3 pos)
    {
        var l = new GameObject("Glow").AddComponent<Light>(); l.transform.SetParent(parent, false); l.transform.localPosition = pos;
        l.type = LightType.Point; l.color = new Color(0.55f, 0.6f, 1f); l.intensity = 9f; l.range = 9f; l.shadows = LightShadows.None;
    }
}
