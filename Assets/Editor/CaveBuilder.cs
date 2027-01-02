using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor tool: builds the wolf's cave in the open scene as ordinary objects you can move and change: the cave mouth in the forest
/// (on the first trail) and the closed room far outside the playable area. Run it once (Piggy > Build the cave in the scene);
/// running it again replaces the object "Cave". Also adds CaveSystem to the DayNightCycle object.
/// </summary>
public static class CaveBuilder
{
    private static Material Mat(string name, Color colour, bool unlit = false)
    {
        string path = "Assets/Materials/Cave/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", colour);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static GameObject Box(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, bool collider = true, Vector3? euler = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name; go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    private static Light PointLight(Transform parent, string name, Vector3 pos, Color colour, float intensity, float range)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
        var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = colour; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        return l;
    }

    /// <summary>The stones of the cave mouth: a closed tunnel (two sides, a roof and a dark back wall) 3 m wide and 4.1 m high, so that the Wolf walks in standing, with rocks around it.
    /// The rocks have the collider of their own shape: a SphereCollider on a flattened ball is as big as its longest side and hung invisibly into the way.</summary>
    private static void MouthRocks(Transform mouth, Material rock, Material dark)
    {
        foreach (var n in new[] { "PillarL", "PillarR", "Lintel", "SideL", "SideR", "Roof", "RockHeapL", "RockHeapR", "RockTop", "BackWall" }) { var old = mouth.Find(n); if (old != null) Object.DestroyImmediate(old.gameObject); }
        const float Open = 4.1f, Under = 0.3f;   // the height of the way in; how deep the walls stand in the ground
        foreach (int s in new[] { -1, 1 })
        {
            string side = s < 0 ? "L" : "R";
            Box(mouth, "Pillar" + side, PrimitiveType.Cube, new Vector3(2.3f * s, (Open + 0.1f - Under) * 0.5f, 0f), new Vector3(1.6f, Open + 0.1f + Under, 1.8f), rock);
            Box(mouth, "Side" + side, PrimitiveType.Cube, new Vector3(2.1f * s, (Open + 0.1f - Under) * 0.5f, 2.2f), new Vector3(1.1f, Open + 0.1f + Under, 3f), rock);
        }
        Box(mouth, "Lintel", PrimitiveType.Cube, new Vector3(0f, Open + 0.6f, 0f), new Vector3(6.6f, 1.2f, 2.2f), rock);
        Box(mouth, "Roof", PrimitiveType.Cube, new Vector3(0f, Open + 0.4f, 2.3f), new Vector3(5.3f, 0.8f, 2.8f), rock);
        Box(mouth, "BackWall", PrimitiveType.Cube, new Vector3(0f, (Open + 0.1f - Under) * 0.5f, 3.4f), new Vector3(4.6f, Open + 0.1f + Under, 0.4f), dark);
        foreach (var (name, pos, size) in new[] { ("RockHeapL", new Vector3(-3.6f, 1.2f, 1.5f), new Vector3(3.2f, 2.6f, 3.4f)), ("RockHeapR", new Vector3(3.6f, 1.1f, 1.8f), new Vector3(3f, 2.4f, 3.2f)), ("RockTop", new Vector3(0f, 5.8f, 1.8f), new Vector3(5.5f, 2.4f, 4f)) })
        {
            var go = Box(mouth, name, PrimitiveType.Sphere, pos, size, rock, false);
            var shape = go.AddComponent<MeshCollider>(); shape.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; shape.convex = true;
        }
    }

    /// <summary>Renews only the stones of the cave mouth, where it stands; the room and everything else is not touched.</summary>
    [MenuItem("Piggy/Rebuild only the cave mouth")]
    public static string RebuildMouth()
    {
        var cave = GameObject.Find("Cave"); var mouth = cave != null ? cave.transform.Find("CaveMouth") : null;
        if (mouth == null) return "no CaveMouth in the scene";
        MouthRocks(mouth, Mat("M_CaveRock", new Color(0.24f, 0.22f, 0.22f)), Mat("M_CaveDark", new Color(0.01f, 0.01f, 0.01f), true));
        EditorSceneManager.MarkSceneDirty(mouth.gameObject.scene);
        return "cave mouth rebuilt";
    }

    [MenuItem("Piggy/Build the cave in the scene")]
    public static string Build()
    {
        var forest = Object.FindAnyObjectByType<ForestGenerator>();
        if (forest == null) return "no ForestGenerator in the scene";
        var old = GameObject.Find("Cave"); if (old != null) Object.DestroyImmediate(old);

        var rock = Mat("M_CaveRock", new Color(0.24f, 0.22f, 0.22f));
        var floor = Mat("M_CaveFloor", new Color(0.16f, 0.14f, 0.12f));
        var bone = Mat("M_CaveBone", new Color(0.86f, 0.83f, 0.72f));
        var fur = Mat("M_CaveFur", new Color(0.62f, 0.63f, 0.68f));
        var wood = Mat("M_CaveWood", new Color(0.33f, 0.2f, 0.1f));
        var dark = Mat("M_CaveDark", new Color(0.01f, 0.01f, 0.01f), true);
        var glow = Mat("M_CaveDoorGlow", new Color(0.55f, 0.8f, 0.55f), true);
        var chain = Mat("M_CaveChain", new Color(0.12f, 0.12f, 0.14f));
        var cloth = Mat("M_CaveCloth", new Color(0.35f, 0.08f, 0.08f));

        var root = new GameObject("Cave");
        var cave = root.AddComponent<CaveRoot>();

        // ---------------------------------------------------------------- the cave mouth, on the first trail (in the forest)
        var line = forest.PathPolyline(0);
        float total = 0f; for (int k = 0; k + 1 < line.Count; k++) total += Vector2.Distance(line[k], line[k + 1]);
        float want = total * 0.62f, run = 0f; Vector2 point = line[0], dir = (line[1] - line[0]).normalized;
        for (int k = 0; k + 1 < line.Count; k++)
        {
            float seg = Vector2.Distance(line[k], line[k + 1]); dir = (line[k + 1] - line[k]) / Mathf.Max(0.001f, seg);
            if (run + seg >= want) { point = line[k] + dir * (want - run); break; }
            run += seg; point = line[k + 1];
        }
        float groundY = 0f;
        foreach (var hit in Physics.RaycastAll(new Vector3(point.x, 60f, point.y), Vector3.down, 120f)) if (hit.collider.gameObject.name == "Ground") groundY = hit.point.y;
        var mouth = new GameObject("CaveMouth").transform; mouth.SetParent(root.transform, false);
        mouth.position = new Vector3(point.x, groundY, point.y);
        mouth.rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));   // local +z = away from the plain, along the trail
        MouthRocks(mouth, rock, dark);
        var enter = new GameObject("EntranceZone"); enter.transform.SetParent(mouth, false); enter.transform.localPosition = new Vector3(0f, 1.5f, 2.1f);
        var enterBox = enter.AddComponent<BoxCollider>(); enterBox.isTrigger = true; enterBox.size = new Vector3(3.4f, 3f, 1.4f);
        var enterTrigger = enter.AddComponent<CaveTrigger>(); enterTrigger.kind = CaveTrigger.Kind.Entrance; enterTrigger.cave = cave; enterTrigger.zone = enterBox;
        var outside = new GameObject("OutsideSpawn").transform; outside.SetParent(mouth, false);
        outside.localPosition = new Vector3(0f, 1.1f, -3.2f); outside.localRotation = Quaternion.Euler(0f, 180f, 0f);   // in front of the mouth, facing the plain
        cave.outsideSpawn = outside;

        // ---------------------------------------------------------------- the room, far outside the playable area
        var room = new GameObject("CaveRoom").transform; room.SetParent(root.transform, false); room.position = new Vector3(0f, 0f, 470f);
        const float W = 9f, H = 7f;
        Box(room, "Floor", PrimitiveType.Cube, new Vector3(0f, -0.25f, 0f), new Vector3(W * 2 + 1.2f, 0.5f, W * 2 + 1.2f), floor);
        Box(room, "Ceiling", PrimitiveType.Cube, new Vector3(0f, H + 0.25f, 0f), new Vector3(W * 2 + 1.2f, 0.5f, W * 2 + 1.2f), rock);
        Box(room, "WallN", PrimitiveType.Cube, new Vector3(0f, H * 0.5f, W + 0.3f), new Vector3(W * 2 + 1.2f, H, 0.6f), rock);
        Box(room, "WallS", PrimitiveType.Cube, new Vector3(0f, H * 0.5f, -W - 0.3f), new Vector3(W * 2 + 1.2f, H, 0.6f), rock);
        Box(room, "WallE", PrimitiveType.Cube, new Vector3(W + 0.3f, H * 0.5f, 0f), new Vector3(0.6f, H, W * 2 + 1.2f), rock);
        Box(room, "WallW", PrimitiveType.Cube, new Vector3(-W - 0.3f, H * 0.5f, 0f), new Vector3(0.6f, H, W * 2 + 1.2f), rock);
        var bounds = new GameObject("RoomBounds"); bounds.transform.SetParent(room, false); bounds.transform.localPosition = new Vector3(0f, H * 0.5f, 0f);
        var boundsBox = bounds.AddComponent<BoxCollider>(); boundsBox.isTrigger = true; boundsBox.size = new Vector3(W * 2 + 2f, H + 2f, W * 2 + 2f);
        cave.roomBounds = boundsBox;
        var spawn = new GameObject("RoomSpawn").transform; spawn.SetParent(room, false); spawn.localPosition = new Vector3(0f, 1.1f, 5.4f); spawn.localRotation = Quaternion.Euler(0f, 180f, 0f);
        cave.roomSpawn = spawn;

        // the way out: a glowing doorway in the north wall
        Box(room, "ExitGlow", PrimitiveType.Cube, new Vector3(0f, 1.7f, W - 0.05f), new Vector3(3f, 3.4f, 0.1f), glow, false);
        Box(room, "ExitPostL", PrimitiveType.Cube, new Vector3(-1.8f, 1.9f, W - 0.3f), new Vector3(0.6f, 3.8f, 0.7f), wood);
        Box(room, "ExitPostR", PrimitiveType.Cube, new Vector3(1.8f, 1.9f, W - 0.3f), new Vector3(0.6f, 3.8f, 0.7f), wood);
        Box(room, "ExitBeam", PrimitiveType.Cube, new Vector3(0f, 3.9f, W - 0.3f), new Vector3(4.2f, 0.6f, 0.7f), wood);
        var exit = new GameObject("ExitZone"); exit.transform.SetParent(room, false); exit.transform.localPosition = new Vector3(0f, 1.5f, W - 1.0f);
        var exitBox = exit.AddComponent<BoxCollider>(); exitBox.isTrigger = true; exitBox.size = new Vector3(3f, 3f, 1.2f);
        var exitTrigger = exit.AddComponent<CaveTrigger>(); exitTrigger.kind = CaveTrigger.Kind.Exit; exitTrigger.cave = cave; exitTrigger.zone = exitBox;

        // the bed with the wolf fur
        Box(room, "BedFrame", PrimitiveType.Cube, new Vector3(-6f, 0.35f, -5f), new Vector3(2.4f, 0.7f, 3.6f), wood);
        Box(room, "BedMattress", PrimitiveType.Cube, new Vector3(-6f, 0.8f, -5f), new Vector3(2.2f, 0.25f, 3.4f), cloth);
        var furGo = Box(room, "WolfFur", PrimitiveType.Sphere, new Vector3(-6f, 1.05f, -5.3f), new Vector3(1.8f, 0.35f, 2.4f), fur, false);
        cave.furItem = furGo.transform;
        PointLight(room, "BedLight", new Vector3(-6f, 3f, -5f), new Color(1f, 0.55f, 0.3f), 8f, 12f);

        // the table with the adventurer's pickaxe
        Box(room, "Table", PrimitiveType.Cube, new Vector3(6f, 0.5f, -5.5f), new Vector3(3f, 1f, 1.6f), wood);
        var pickPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Meshes/Kenny Assets/Models/FBX format/tool-pickaxe.fbx");
        var pickaxeRoot = new GameObject("Pickaxe").transform; pickaxeRoot.SetParent(room, false); pickaxeRoot.localPosition = new Vector3(6f, 1.1f, -5.5f);
        pickaxeRoot.localRotation = Quaternion.Euler(0f, 35f, 90f); pickaxeRoot.localScale = Vector3.one * 3f;
        if (pickPrefab != null)
        {
            var pick = (GameObject)PrefabUtility.InstantiatePrefab(pickPrefab, pickaxeRoot);
            pick.transform.localPosition = Vector3.zero; pick.transform.localRotation = Quaternion.identity; pick.transform.localScale = Vector3.one;
            var kenney = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/M_KenneyColormap.mat");
            if (kenney != null) foreach (var r in pick.GetComponentsInChildren<Renderer>()) r.sharedMaterial = kenney;
        }
        else Box(pickaxeRoot, "PickaxePlaceholder", PrimitiveType.Cube, Vector3.zero, new Vector3(0.1f, 1f, 0.1f), wood, false);
        cave.pickaxeItem = pickaxeRoot;
        PointLight(room, "TableLight", new Vector3(6f, 3f, -5.5f), new Color(1f, 0.6f, 0.3f), 8f, 12f);

        // hiding places: big rocks along the walls
        Box(room, "HideRock1", PrimitiveType.Sphere, new Vector3(6.5f, 1.2f, 3.5f), new Vector3(3.2f, 2.6f, 3f), rock);
        Box(room, "HideRock2", PrimitiveType.Sphere, new Vector3(-6.8f, 1.3f, 4f), new Vector3(3f, 2.8f, 3.4f), rock);
        Box(room, "HideRock3", PrimitiveType.Sphere, new Vector3(0.5f, 1.0f, -7f), new Vector3(3.6f, 2.2f, 2.4f), rock);
        Box(room, "HideRock4", PrimitiveType.Sphere, new Vector3(7.2f, 1.1f, -1f), new Vector3(2.4f, 2.4f, 3f), rock);

        // the creepy dressing: skeletons, skulls, chains, a torture table
        for (int i = 0; i < 9; i++)
        {
            float a = i * 2.4f; var p = new Vector3(Mathf.Cos(a) * 3.2f - 1f, 0.12f, Mathf.Sin(a) * 3.2f - 1f);
            Box(room, "Bone" + i, PrimitiveType.Capsule, p, new Vector3(0.12f, 0.45f, 0.12f), bone, false, new Vector3(90f, i * 40f, 0f));
        }
        for (int i = 0; i < 3; i++)
        {
            var skull = Box(room, "Skull" + i, PrimitiveType.Sphere, new Vector3(-2.5f + i * 2.4f, 0.28f, -2.5f + i), new Vector3(0.5f, 0.55f, 0.5f), bone, false);
            Box(skull.transform, "EyeL", PrimitiveType.Sphere, new Vector3(-0.22f, 0.1f, 0.4f), new Vector3(0.25f, 0.25f, 0.2f), dark, false);
            Box(skull.transform, "EyeR", PrimitiveType.Sphere, new Vector3(0.22f, 0.1f, 0.4f), new Vector3(0.25f, 0.25f, 0.2f), dark, false);
        }
        Box(room, "TortureTable", PrimitiveType.Cube, new Vector3(-0.5f, 0.55f, 1f), new Vector3(1.6f, 0.2f, 3.2f), wood);
        Box(room, "TableLegA", PrimitiveType.Cube, new Vector3(-1.1f, 0.25f, -0.4f), new Vector3(0.2f, 0.5f, 0.2f), wood);
        Box(room, "TableLegB", PrimitiveType.Cube, new Vector3(0.1f, 0.25f, 2.4f), new Vector3(0.2f, 0.5f, 0.2f), wood);
        for (int i = 0; i < 6; i++) Box(room, "Chain" + i, PrimitiveType.Cylinder, new Vector3(-7f + i * 2.6f, H - 1.4f, -8.4f + (i % 2) * 16.6f), new Vector3(0.08f, 1.4f, 0.08f), chain, false);
        PointLight(room, "CentreLight", new Vector3(0f, 5f, 0f), new Color(1f, 0.7f, 0.45f), 7f, 22f);
        PointLight(room, "DoorLight", new Vector3(0f, 3.5f, W - 2f), new Color(0.6f, 1f, 0.6f), 4f, 10f);

        // the server side: CaveSystem on the DayNightCycle scene object
        var cycle = Object.FindAnyObjectByType<DayNightCycle>();
        if (cycle != null && cycle.GetComponent<CaveSystem>() == null) cycle.gameObject.AddComponent<CaveSystem>();

        EditorUtility.SetDirty(cave);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(root.scene);
        return "cave built: mouth at " + mouth.position.ToString("0.0") + ", room at " + room.position.ToString("0") + ", CaveSystem on the DayNightCycle object: " + (cycle != null && cycle.GetComponent<CaveSystem>() != null);
    }
}
