using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The second island: the great fire, its own entrance in the forest and the firepit in the build catalog. Like the first one it is made of ordinary scene
/// objects ("WolfIslandFire", "IslandPortalFire"); running it again REPLACES these two (it asks first) and never touches the island of the tree.
/// </summary>
public static partial class IslandBuilder
{
    [MenuItem("Piggy/Build the fire island in the scene")]
    private static void MenuFire()
    {
        if (GameObject.Find("WolfIslandFire") != null && !EditorUtility.DisplayDialog("Build the fire island", "The fire island already exists. Building it again throws away everything you changed on it and on its entrance by hand.", "Replace it", "Cancel")) return;
        Debug.Log(BuildFire());
    }

    /// <summary>A drop: foot at y = 0, belly, tip at y = 1 (smooth, for the flame shader).</summary>
    private static Mesh Drop()
    {
        const int rings = 14, cols = 16; var v = new List<Vector3>(); var t = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float h = r / (float)rings, w = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(h, 0.55f)), 0.85f) * 0.5f; if (r == 0) w = 0.16f; if (r == rings) w = 0.001f;
            for (int c = 0; c < cols; c++) { float a = 2f * Mathf.PI * c / cols; v.Add(new Vector3(Mathf.Cos(a) * w, h, Mathf.Sin(a) * w)); }
        }
        for (int r = 0; r < rings; r++) for (int c = 0; c < cols; c++) { int a = r * cols + c, b = r * cols + (c + 1) % cols; t.AddRange(new[] { a, a + cols, b, b, a + cols, b + cols }); }
        var m = new Mesh(); m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.bounds = new Bounds(Vector3.up * 0.5f, new Vector3(3f, 2f, 3f)); return m;   // roomy: the shader moves it
    }

    private static ParticleSystem Particles(Transform parent, string name, Vector3 pos, Material mat, Mesh mesh, float rate, float life, float speed, Vector2 size, Color colour, float width, float gravity)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); var p = go.AddComponent<ParticleSystem>();
        var m = p.main; m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life); m.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed); m.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y); m.startColor = colour; m.gravityModifier = gravity; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 300;
        m.startRotation3D = true; m.startRotationX = m.startRotationY = m.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        var e = p.emission; e.rateOverTime = rate; var s = p.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 12f; s.radius = width; var n = p.noise; n.enabled = true; n.strength = 0.8f; n.frequency = 0.4f;
        var z = p.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, name == "Smoke" ? AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1f) : AnimationCurve.Linear(0f, 1f, 1f, 0f));
        var r = go.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = mesh; r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return p;
    }

    /// <summary>The body of the fire: wide at the foot, pointed at the top (FireFace knows the same outline).</summary>
    private static Mesh BodyMesh()
    {
        const int rings = 22, cols = 24; var v = new List<Vector3>(); var t = new List<int>();
        for (int r = 0; r <= rings; r++) { float h = r / (float)rings, w = Mathf.Max(0.001f, FireFace.BodyHalfWidth(h)); for (int c = 0; c < cols; c++) { float a = 2f * Mathf.PI * c / cols; v.Add(new Vector3(Mathf.Cos(a) * w, h, Mathf.Sin(a) * w)); } }
        for (int r = 0; r < rings; r++) for (int c = 0; c < cols; c++) { int a = r * cols + c, b = r * cols + (c + 1) % cols; t.AddRange(new[] { a, a + cols, b, b, a + cols, b + cols }); }
        var m = new Mesh(); m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.bounds = new Bounds(Vector3.up * 0.5f, new Vector3(2f, 1.6f, 2f)); return m;
    }

    [MenuItem("Piggy/Rebuild only the fire on the fire island")]
    private static void MenuHeart() => Debug.Log(RebuildFireHeart());

    /// <summary>Replaces only the fire itself (object "GreatFire" on the fire island); everything else on the island stays as it is.</summary>
    public static string RebuildFireHeart()
    {
        var go = GameObject.Find("WolfIslandFire"); if (go == null) return "no fire island"; var island = go.GetComponent<WolfIsland>(); var old = go.transform.Find("GreatFire"); Vector3? place = old != null ? old.localPosition : (Vector3?)null; if (old != null) Object.DestroyImmediate(old.gameObject);
        island.fire = BuildFireHeart(go.transform); if (place.HasValue) island.fire.transform.localPosition = place.Value; EditorUtility.SetDirty(island); EditorSceneManager.MarkSceneDirty(go.scene); AssetDatabase.SaveAssets(); return "fire rebuilt, renderers " + island.fire.GetComponentsInChildren<Renderer>(true).Length;
    }

    /// <summary>Makes the floor of the fire island wider (not higher); everything on it keeps its own size and moves outwards with the floor.</summary>
    public static string WidenFireIsland(float by)
    {
        var go = GameObject.Find("WolfIslandFire"); if (go == null) return "no fire island";
        foreach (Transform c in go.transform)
        {
            if (c.name == "Clouds") continue;
            if (c.name == "IslandGround" || c.name == "HangingRocks" || c.name == "Bounds") c.localScale = Vector3.Scale(c.localScale, new Vector3(by, 1f, by));
            else if (c.name == "BurntThings") foreach (Transform t in c) t.localPosition = Vector3.Scale(t.localPosition, new Vector3(by, 1f, by));
            else c.localPosition = Vector3.Scale(c.localPosition, new Vector3(by, 1f, by));
        }
        EditorSceneManager.MarkSceneDirty(go.scene); return "floor wider by " + by;
    }

    private static IslandFire BuildFireHeart(Transform top)
    {
        var blobs = new Mesh[4]; for (int i = 0; i < 4; i++) blobs[i] = AssetDatabase.LoadAssetAtPath<Mesh>(MeshFolder + "/Blob" + i + ".asset");
        var drop = Save(Drop(), "FlameDrop"); var bodyMesh = Save(BodyMesh(), "FireBody"); var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx"); var rng = new System.Random(911); float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        var log = Mat("M_FireLog", new Color(0.36f, 0.22f, 0.13f)); var burnt = Mat("M_FireBurnt", new Color(0.09f, 0.075f, 0.07f)); var ember = Mat("M_FireEmber", new Color(1f, 0.42f, 0.08f), "Universal Render Pipeline/Unlit", true); var smoke = Mat("M_FireSmoke", new Color(0.3f, 0.3f, 0.32f));
        var flame = Mat("M_Flame", Color.white, "Piggy/Flame"); var bodyMat = Mat("M_FlameBody", Color.white, "Piggy/Flame"); bodyMat.SetFloat("_Wobble", 0.05f); bodyMat.SetFloat("_Tear", 0.42f); bodyMat.SetFloat("_Speed", 1.7f); bodyMat.SetColor("_Core", new Color(1f, 0.66f, 0.16f)); bodyMat.SetColor("_Mid", new Color(1f, 0.4f, 0.06f));
        var holeMat = Mat("M_FireFaceHole", new Color(0.13f, 0.015f, 0.01f), "Universal Render Pipeline/Unlit", true); var edgeMat = Mat("M_FireFaceEdge", new Color(1f, 0.93f, 0.5f), "Universal Render Pipeline/Unlit", true);
        var root = Point(top, "GreatFire", new Vector3(0f, 0f, 4f)); var fire = root.gameObject.AddComponent<IslandFire>(); fire.radius = 5f;
        Prim(root, "Scorched", PrimitiveType.Cylinder, new Vector3(0f, 0.012f, 0f), new Vector3(12.5f, 0.02f, 12.5f), burnt); Prim(root, "Embers", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(7.4f, 0.03f, 7.4f), ember);

        // ---- fallen trees: whole dead trees lying across each other, roots outwards, their crowns in the fire
        var fallen = Point(root, "FallenTrees", Vector3.zero); string[] names = { "Trunk_free_02_Prefab", "Trunk_free_03_Prefab", "Trunk_free_01_Prefab" };
        float[] angles = { 12f, 78f, 128f, 196f, 251f, 318f }; float[] size = { 1f, 1.25f, 1.45f, 1.05f, 1.3f, 1.2f };
        for (int i = 0; i < angles.Length; i++)
        {
            string path = null; foreach (var g in AssetDatabase.FindAssets(names[i % 3] + " t:Prefab")) path = AssetDatabase.GUIDToAssetPath(g); if (path == null) continue;
            var holder = Point(fallen, "FallenTree", Quaternion.Euler(0f, angles[i], 0f) * new Vector3(R(-0.8f, 0.8f), 0.45f, 5.4f), angles[i] + 180f + R(-16f, 16f)); holder.localScale = new Vector3(1f, 0.5f, 1f);   // crushed flat: no branch in front of the face
            var tree = Piece(holder, path, Vector3.zero, new Vector3(84f, 0f, 0f), size[i], false); if (tree == null) continue; tree.transform.localRotation = Quaternion.Euler(84f, 0f, 0f) * Quaternion.Euler(0f, R(0f, 360f), 0f);
            foreach (var r in tree.GetComponentsInChildren<Renderer>()) { var ms = r.sharedMaterials; for (int k = 0; k < ms.Length; k++) ms[k] = i % 3 == 1 ? burnt : log; r.sharedMaterials = ms; }
            var c = new GameObject("TrunkCollider"); c.transform.SetParent(holder, false); c.transform.localPosition = new Vector3(0f, 0.1f, 1.9f); c.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); var cc = c.AddComponent<CapsuleCollider>(); cc.radius = 0.5f; cc.height = 5f;
        }
        for (int i = 0; i < 7; i++) { float a = i * 51f + 30f; var h = Point(fallen, "Log", Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.32f, R(2.6f, 3.9f)), a + R(40f, 130f)); Prim(h, "Trunk", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.5f, R(1.3f, 2f), 0.5f), i % 2 == 0 ? burnt : log, new Vector3(88f, 0f, 0f)); }
        var block = new GameObject("FireCollider"); block.transform.SetParent(root, false); block.transform.localPosition = new Vector3(0f, 2f, 0f); var cap = block.AddComponent<CapsuleCollider>(); cap.radius = 3.3f; cap.height = 11f;

        // ---- the flames: one wide body that carries the face, tongues beside and behind it, small ones between the trunks
        var flames = new List<Transform>();
        Transform Flame(string name, Vector3 p, Vector3 sc, Mesh mesh, Material mat) { var f = Obj(root, name, p, mesh, mat); f.transform.localScale = sc; f.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; flames.Add(f.transform); return f.transform; }
        fire.body = Flame("FireBody", new Vector3(0f, 0.15f, 0f), new Vector3(8f, 9.2f, 8f), bodyMesh, bodyMat);
        for (int i = 0; i < 6; i++) { float a = (i * 60f + 20f) * Mathf.Deg2Rad; Flame("Tongue", new Vector3(Mathf.Cos(a) * 1.5f, 2.6f, Mathf.Sin(a) * 1.5f), new Vector3(1.9f, R(3.6f, 5.2f), 1.9f), drop, flame); }
        for (int i = 0; i < 12; i++) { float a = (i * 30f + 8f) * Mathf.Deg2Rad; Flame("Flame", new Vector3(Mathf.Cos(a) * 3.75f, 0.1f, Mathf.Sin(a) * 3.75f), new Vector3(1.05f, R(1.1f, 1.7f), 1.05f), drop, flame); }
        fire.flames = flames.ToArray(); fire.mouth = Point(root, "FireballsStartHere", new Vector3(0f, 3f, 0f));
        var face = Point(root, "Face", Vector3.zero).gameObject.AddComponent<FireFace>(); face.edge = Obj(face.transform, "HotEdge", Vector3.zero, null, edgeMat).GetComponent<MeshFilter>(); face.hole = Obj(face.transform, "Hole", Vector3.zero, null, holeMat).GetComponent<MeshFilter>(); fire.face = face;
        foreach (var mr in face.GetComponentsInChildren<MeshRenderer>()) { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; }
        fire.sparks = Particles(root, "Sparks", new Vector3(0f, 3f, 0f), ember, cube, 30f, 3.4f, 5f, new Vector2(0.05f, 0.15f), Color.white, 2.2f, -0.05f); fire.smoke = Particles(root, "Smoke", new Vector3(0f, 0.8f, 0f), smoke, blobs[0], 6f, 5f, 2f, new Vector2(0.5f, 1.2f), Color.white, 2f, -0.02f); var sm = fire.smoke.main; sm.playOnAwake = false;
        var light = new GameObject("FireLight").AddComponent<Light>(); light.transform.SetParent(root, false); light.transform.localPosition = new Vector3(0f, 7f, 0f); light.type = LightType.Point; light.color = new Color(1f, 0.52f, 0.18f); light.intensity = 70f; light.range = 28f; light.shadows = LightShadows.None; fire.glow = light;
        root.localScale = Vector3.one * 1.4f;   // the whole blaze, trees included
        return fire;
    }

    public static string BuildFire()
    {
        var cycle = Object.FindAnyObjectByType<DayNightCycle>(); var treeIsland = GameObject.Find("WolfIsland"); var treePortal = GameObject.Find("IslandPortal");
        if (cycle == null || treeIsland == null || treePortal == null) return "build the wolf island first";
        foreach (var n in new[] { "WolfIslandFire", "IslandPortalFire" }) { var old = GameObject.Find(n); if (old != null) Object.DestroyImmediate(old); }
        var blobs = new Mesh[4]; for (int i = 0; i < 4; i++) blobs[i] = AssetDatabase.LoadAssetAtPath<Mesh>(MeshFolder + "/Blob" + i + ".asset");
        var groundMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshFolder + "/IslandGround.asset"); var drop = Save(Drop(), "FlameDrop"); var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var ash = Mat("M_FireGround", new Color(0.25f, 0.2f, 0.18f)); var crust = Mat("M_FireCrust", new Color(0.16f, 0.12f, 0.11f)); var rock = Mat("M_FireRock", new Color(0.27f, 0.22f, 0.22f)); var log = Mat("M_FireLog", new Color(0.36f, 0.22f, 0.13f)); var burnt = Mat("M_FireBurnt", new Color(0.09f, 0.075f, 0.07f));
        var flame = Mat("M_Flame", Color.white, "Piggy/Flame"); var ember = Mat("M_FireEmber", new Color(1f, 0.42f, 0.08f), "Universal Render Pipeline/Unlit", true); var smoke = Mat("M_FireSmoke", new Color(0.3f, 0.3f, 0.32f)); var snow = Mat("M_Snow", new Color(0.95f, 0.98f, 1f), "Universal Render Pipeline/Unlit", true); var cloud = Mat("M_FireCloud", new Color(0.62f, 0.5f, 0.5f));
        var swirl = Mat("M_PortalSwirlFire", Color.white, "Piggy/PortalSwirl"); swirl.SetColor("_ColorA", new Color(0.35f, 0.03f, 0.02f)); swirl.SetColor("_ColorB", new Color(1f, 0.72f, 0.2f));
        var rng = new System.Random(4242); float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        // ================================================================ the island (the same rock as the first one, burnt)
        var go0 = new GameObject("WolfIslandFire"); go0.transform.position = new Vector3(1600f, 120f, 0f); var island = go0.AddComponent<WolfIsland>(); var top = go0.transform;
        Obj(top, "IslandGround", Vector3.zero, groundMesh, ash, crust, rock).AddComponent<MeshCollider>();
        var hanging = Point(top, "HangingRocks", Vector3.zero);
        for (int i = 0; i < 13; i++)
        {
            float a = i * 2f * Mathf.PI / 13f + R(-0.15f, 0.15f); var r = Obj(hanging, "Rock", new Vector3(Mathf.Cos(a) * HalfX * 0.88f, R(-5f, -3.9f), Mathf.Sin(a) * HalfZ * 0.9f), blobs[i % 4], rock);
            r.transform.localScale = new Vector3(R(1.8f, 2.8f), R(2.2f, 4.2f), R(1.8f, 2.8f)); r.transform.localRotation = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f));
        }

        // ---- the fire with the face, over fallen trees, in the middle
        var fire = BuildFireHeart(top);

        // ---- burnt trees, stones and embers
        var deco = Point(top, "BurntThings", Vector3.zero); string[] trunks = { "Trunk_free_01_Prefab", "Trunk_free_02_Prefab", "Trunk_free_03_Prefab" }; var spots = new[] { new Vector3(-10.5f, 0f, 5.5f), new Vector3(10.8f, 0f, 5.2f), new Vector3(-11.5f, 0f, -2.5f), new Vector3(11.8f, 0f, -2.8f), new Vector3(3.5f, 0f, 10.2f), new Vector3(-4.5f, 0f, 10f) };
        for (int i = 0; i < spots.Length; i++)
        {
            string path = null; foreach (var g in AssetDatabase.FindAssets(trunks[i % 3] + " t:Prefab")) path = AssetDatabase.GUIDToAssetPath(g);
            var tr = path != null ? Piece(deco, path, spots[i], new Vector3(0f, R(0f, 360f), 0f), R(0.55f, 0.8f), false) : null; if (tr == null) continue;
            foreach (var r in tr.GetComponentsInChildren<Renderer>()) { var ms = r.sharedMaterials; for (int k = 0; k < ms.Length; k++) ms[k] = burnt; r.sharedMaterials = ms; } var c = tr.AddComponent<CapsuleCollider>(); c.radius = 0.55f; c.height = 5f; c.center = new Vector3(0f, 2.5f, 0f);
        }
        for (int i = 0; i < 9; i++) { float a = i * 0.72f + 0.35f; var p = new Vector3(Mathf.Cos(a) * HalfX * 0.8f, 0.3f, Mathf.Sin(a) * HalfZ * 0.8f); if (new Vector2(p.x + 1f, p.z + 10f).magnitude < 4f) continue; var b = Obj(deco, "Boulder", p, blobs[(i + 1) % 4], rock); b.transform.localScale = new Vector3(R(0.7f, 1.5f), R(0.6f, 1.3f), R(0.7f, 1.4f)); b.transform.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f); var mc = b.AddComponent<MeshCollider>(); mc.convex = true; }
        for (int i = 0; i < 26; i++) { float a = R(0f, 6.28f), k = Mathf.Sqrt(R(0.2f, 0.85f)); var g = Obj(deco, "Ember", new Vector3(Mathf.Cos(a) * HalfX * k, 0.03f, Mathf.Sin(a) * HalfZ * k), blobs[i % 4], i % 3 == 0 ? ember : burnt); g.transform.localScale = new Vector3(R(0.1f, 0.28f), 0.07f, R(0.1f, 0.28f)); }
        var clouds = Point(top, "Clouds", Vector3.zero); var haze = Prim(clouds, "CloudSea", PrimitiveType.Cylinder, new Vector3(0f, -42f, 0f), new Vector3(1900f, 0.5f, 1900f), cloud); haze.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int i = 0; i < 26; i++) { float a = i * 2.4f, d = R(18f, 130f); var puff = Point(clouds, "Cloud", new Vector3(Mathf.Cos(a) * d, R(-36f, -19f), Mathf.Sin(a) * d), R(0f, 360f)); float big = R(0.8f, 1.7f); for (int k = 0; k < 4; k++) { var ball = Prim(puff, "Puff", PrimitiveType.Sphere, new Vector3((k - 1.5f) * 6.5f, R(-0.5f, 1.2f), R(-2.5f, 2.5f)) * big, new Vector3(R(10f, 14f), k == 1 || k == 2 ? R(6f, 8f) : R(3.5f, 5f), R(8f, 11f)) * big, cloud); ball.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; } }

        // ---- arriving, going back
        island.spawn = Point(top, "ArriveHere", new Vector3(-1f, 1.15f, -7.6f), 6f); var back = Point(top, "WayBack", new Vector3(-1f, 0f, -11f));
        for (int i = 0; i < 9; i++) { float a = Mathf.PI * i / 8f; var s = Obj(back, "ArchStone", new Vector3(Mathf.Cos(a) * 1.95f, i == 0 || i == 8 ? 0.5f : 1.9f + Mathf.Sin(a) * 2f, 0f), blobs[i % 4], rock); s.transform.localScale = new Vector3(0.62f, i == 0 || i == 8 ? 1.1f : 0.6f, 0.62f); s.transform.localRotation = Quaternion.Euler(0f, i * 50f, 0f); }
        Swirl(back, new Vector3(0f, 2f, 0f), new Vector3(3.5f, 3.9f, 1f), swirl); island.exit = Point(back, "ExitMiddle", new Vector3(0f, 1.8f, 0f)); island.fire = fire;
        var box = new GameObject("Bounds"); box.transform.SetParent(top, false); box.transform.localPosition = new Vector3(0f, -5f, 0f); box.layer = LayerMask.NameToLayer("Ignore Raycast"); var bounds = box.AddComponent<BoxCollider>(); bounds.isTrigger = true; bounds.size = new Vector3(90f, 90f, 90f); island.bounds = bounds;

        // ================================================================ its entrance: a copy of the first one as it stands now, with fire colours and its own sign
        var spotList = Object.FindObjectsByType<IslandPortalSpot>(); var pg = Object.Instantiate(treePortal); pg.name = "IslandPortalFire"; var portal = pg.GetComponent<IslandPortal>();
        if (spotList.Length > 1) foreach (var sp in spotList) if ((sp.transform.position - treePortal.transform.position).magnitude > 5f) { pg.transform.SetPositionAndRotation(sp.transform.position, sp.transform.rotation); break; }
        foreach (var r in pg.GetComponentsInChildren<Renderer>(true)) if (r.name == "Swirl") r.sharedMaterial = swirl; foreach (var l in pg.GetComponentsInChildren<Light>(true)) l.color = new Color(1f, 0.55f, 0.2f);
        var so = new SerializedObject(portal); so.FindProperty("signTitle").stringValue = "THE GREAT FIRE";
        so.FindProperty("signText").stringValue = "This portal leads to a burning island. Its great fire keeps the nights of this land warm: blow it out completely and the Pigs will freeze tonight. It is calm until you blow. Then move when fire falls from the sky."; so.ApplyModifiedPropertiesWithoutUndo();
        island.portal = portal; treeIsland.GetComponent<WolfIsland>().portal = treePortal.GetComponent<IslandPortal>(); EditorUtility.SetDirty(treeIsland.GetComponent<WolfIsland>());

        // ================================================================ the rules and the firepit
        var gf = cycle.GetComponent<GreatFire>(); if (gf == null) gf = cycle.gameObject.AddComponent<GreatFire>();
        var gs = new SerializedObject(gf); gs.FindProperty("flameMesh").objectReferenceValue = drop; gs.FindProperty("flameMaterial").objectReferenceValue = flame; gs.FindProperty("ringMaterial").objectReferenceValue = ember; gs.FindProperty("snowMaterial").objectReferenceValue = snow; gs.ApplyModifiedPropertiesWithoutUndo();
        WidenFireIsland(1.1f);
        string pit = AddFirepit(); EditorSceneManager.MarkSceneDirty(cycle.gameObject.scene); AssetDatabase.SaveAssets();
        return "fire island at " + go0.transform.position + ", renderers " + go0.GetComponentsInChildren<Renderer>(true).Length + ", entrance at " + pg.transform.position + ", " + pit;
    }

    private static string AddFirepit()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/Prefabs/BuildCatalog.asset"); if (catalog == null) return "no catalog";
        foreach (var i in catalog.items) if (i.kind == BuildCatalog.PieceKind.Firepit) return "firepit already in the catalog";
        var parts = new List<BuildCatalog.Part>();
        for (int i = 0; i < 9; i++) { float a = i * 40f; parts.Add(new BuildCatalog.Part { position = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.13f, 0.56f), euler = new Vector3(0f, a + (i % 2) * 8f, 0f), scale = new Vector3(0.34f, 0.26f, 0.24f), material = BuildCatalog.PartMaterial.Stone, solid = true }); }
        for (int i = 0; i < 4; i++) parts.Add(new BuildCatalog.Part { position = Quaternion.Euler(0f, i * 90f + 20f, 0f) * new Vector3(0f, 0.27f, 0.14f), euler = new Vector3(-48f, i * 90f + 20f, 0f), scale = new Vector3(0.12f, 0.12f, 0.62f), material = BuildCatalog.PartMaterial.Wood });
        parts.Add(new BuildCatalog.Part { position = new Vector3(0f, 0.05f, 0f), scale = new Vector3(0.7f, 0.08f, 0.7f), material = BuildCatalog.PartMaterial.Hay });
        var items = new List<BuildCatalog.Item>(catalog.items) { new BuildCatalog.Item { displayName = "Firepit", kind = BuildCatalog.PieceKind.Firepit, buildable = true, others = true, wood = 6, stone = 6, hay = 6, maxHealth = 80, parts = parts.ToArray() } };   // at the end: placed pieces know their item by its number
        catalog.items = items.ToArray(); EditorUtility.SetDirty(catalog); return "firepit added to the catalog";
    }
}
