using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor tool: makes the edge of the map honest. The Wolf (by day) and everybody (by the invisible wall) are stopped on one line; this pulls the fences, stones
/// and trees of the baked border onto that line, puts the invisible wall there too and fills the holes, so whoever is stopped sees what stops them. It keeps
/// what you arranged by hand (it only moves what stands too far out) and can be run again at any time.
/// </summary>
public static class BorderTool
{
    /// <summary>The visible things begin this far outside the line where a body's middle is stopped (about half a body).</summary>
    private const float Skin = 0.55f;

    [MenuItem("Piggy/Tighten the edge of the map")]
    private static void Menu() => Debug.Log(Run());

    public static string Run()
    {
        var border = Object.FindAnyObjectByType<WorldBorder>(); var zone = Object.FindAnyObjectByType<ForestZone>(); var forest = Object.FindAnyObjectByType<ForestGenerator>();
        var baked = border != null ? border.transform.Find("BakedBorder") : null;
        if (baked == null || zone == null || forest == null) return "no baked border / forest zone / forest in the scene";
        var so = new SerializedObject(border); var centre = new Vector3(forest.CenterXZ.x, 0f, forest.CenterXZ.y);
        float line = forest.HalfExtent - new SerializedObject(zone).FindProperty("edgeMargin").floatValue, face = line + Skin;

        for (int i = baked.childCount - 1; i >= 0; i--) if (baked.GetChild(i).name.EndsWith("_edgefill")) Object.DestroyImmediate(baked.GetChild(i).gameObject);   // only this tool's own pieces

        // 1. pull everything that stands outside the line onto it: its nearest solid part ends up at "face" (plus a little of its old unevenness)
        int moved = 0;
        foreach (Transform t in baked)
        {
            var p = t.position - centre; float d = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z));
            if (t.name == "BorderWalls" || t.name.StartsWith("Hill") || t.name.StartsWith("trail") || d < line - 1f || d > 82f || !Solid(t, out var b)) continue;
            var shift = Vector3.zero;
            for (int axis = 0; axis < 3; axis += 2)
            {
                if (Mathf.Abs(p[axis]) < line - 1f) continue;
                float side = Mathf.Sign(p[axis]), inner = side > 0f ? b.min[axis] - centre[axis] : centre[axis] - b.max[axis];   // how far out its inner face is
                float want = face + Mathf.Repeat(t.GetSiblingIndex() * 0.17f, 0.35f);
                if (Mathf.Abs(inner - want) > 0.02f) shift[axis] = (want - inner) * side;
            }
            if (shift == Vector3.zero) continue;
            Undo.RecordObject(t, "Tighten the edge"); t.position += shift; moved++;
        }

        // 2. the invisible wall on the same line
        float wall = face + 0.1f; var walls = baked.Find("BorderWalls");
        if (walls != null) foreach (Transform w in walls)
        {
            var box = w.GetComponent<BoxCollider>(); if (box == null) continue;
            int axis = box.size.x < box.size.z ? 0 : 2; var q = w.position; q[axis] = centre[axis] + Mathf.Sign(q[axis] - centre[axis]) * (wall + box.size[axis] * 0.5f);
            Undo.RecordObject(w, "Tighten the edge"); w.position = q;
        }
        Physics.SyncTransforms();

        // 3. walk along the four sides and put something wherever one could still look (and try to walk) through
        var stones = Pool(so, "stonePrefabs"); var fences = Pool(so, "fencePrefabs"); var rng = new System.Random(4711); int added = 0;
        for (int pass = 0; pass < 4; pass++) for (int side = 0; side < 4; side++)   // a round stone leaves a slit beside it: look again after filling
        {
            Physics.SyncTransforms(); float from = float.NaN;
            for (float u = -line; u <= line + 0.01f; u += 0.25f)
            {
                bool hole = u < line && !Blocked(At(side, u, line - 0.9f, centre), Out(side), walls);
                if (hole && float.IsNaN(from)) from = u;
                if (hole || float.IsNaN(from)) continue;
                float width = u - from;
                if (width >= 0.7f)
                {
                    int n = Mathf.Max(1, Mathf.RoundToInt(width / 2.5f)); bool fence = width > 5f && rng.NextDouble() < 0.5;
                    if (fence) n = Mathf.Max(1, Mathf.RoundToInt(width / 2.75f));
                    for (int k = 0; k < n; k++)
                    {
                        float at = from + width * (k + 0.5f) / n; var pool = fence ? fences : stones; if (pool.Count == 0) continue;
                        var prefab = pool[rng.Next(pool.Count)]; var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, baked); go.name = prefab.name + "_edgefill";
                        go.transform.localScale = Vector3.one * (fence ? 1.1f : Mathf.Clamp(width / n / 2.2f, 0.75f, 1.9f) * Mathf.Lerp(1f, 1.2f, (float)rng.NextDouble()));
                        go.transform.rotation = Quaternion.Euler(0f, fence ? (side < 2 ? 90f : 0f) : (float)rng.NextDouble() * 360f, 0f);
                        go.transform.position = At(side, at, face, centre); foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c); PropField.AddColliders(go, true);
                        if (Solid(go.transform, out var b)) { var o = Out(side); float inner = Vector3.Dot(o, b.center - centre) - Mathf.Abs(Vector3.Dot(o, b.extents)); go.transform.position += o * (face - inner); }
                        Undo.RegisterCreatedObjectUndo(go, "Tighten the edge"); added++;
                    }
                }
                from = float.NaN;
            }
        }
        // a fresh bake of the border would use the same line
        so.FindProperty("outward").vector2Value = new Vector2(0.2f, 1.2f); so.FindProperty("wallOffset").floatValue = wall - forest.HalfExtent; so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(border.gameObject.scene); Physics.SyncTransforms();
        int holes = 0; for (int side = 0; side < 4; side++) for (float u = -line; u < line; u += 0.25f) if (!Blocked(At(side, u, line - 0.9f, centre), Out(side), walls)) holes++;
        return "stopped at " + line + " m, things start at " + face.ToString("F2") + " m; moved " + moved + ", added " + added + ", open spots left " + holes + " of " + Mathf.RoundToInt(line * 32f) + " (25 cm each)";
    }

    private static Vector3 Out(int side) => side == 0 ? Vector3.right : side == 1 ? Vector3.left : side == 2 ? Vector3.forward : Vector3.back;
    private static Vector3 At(int side, float u, float d, Vector3 centre) => centre + Out(side) * d + (side < 2 ? Vector3.forward : Vector3.right) * u;

    /// <summary>Is there something visible right behind the line here (knee to hip height)?</summary>
    private static bool Blocked(Vector3 from, Vector3 dir, Transform walls)
    {
        foreach (float h in new[] { 0.35f, 0.8f })
            foreach (var hit in Physics.SphereCastAll(from + Vector3.up * h, 0.12f, dir, 2.4f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.name != "Ground" && (walls == null || !hit.collider.transform.IsChildOf(walls))) return true;
        return false;
    }

    private static bool Solid(Transform t, out Bounds b)
    {
        b = default; bool any = false;
        foreach (var c in t.GetComponentsInChildren<Collider>()) { if (c.isTrigger) continue; if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds); }
        return any;
    }

    private static List<GameObject> Pool(SerializedObject so, string name)
    {
        var list = new List<GameObject>(); var a = so.FindProperty(name);
        for (int i = 0; i < a.arraySize; i++) if (a.GetArrayElementAtIndex(i).objectReferenceValue is GameObject g) list.Add(g);
        return list;
    }
}
