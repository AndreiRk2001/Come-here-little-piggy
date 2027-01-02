using System.Collections.Generic;
using UnityEngine;

/// <summary>The stone shield of a Pig: a rough triangle of stone, the point down, with a smaller and lighter one on its face. Made in code, about 1 m wide; the face is +z.</summary>
public static class StoneShield
{
    private static readonly Vector2[] Edge =
    {
        new Vector2(-0.5f, 0.38f), new Vector2(-0.43f, 0.46f), new Vector2(-0.2f, 0.5f), new Vector2(0.1f, 0.5f), new Vector2(0.3f, 0.45f), new Vector2(0.48f, 0.46f), new Vector2(0.5f, 0.38f),
        new Vector2(0.38f, 0.08f), new Vector2(0.34f, -0.04f), new Vector2(0.18f, -0.28f), new Vector2(0.06f, -0.5f), new Vector2(0f, -0.66f), new Vector2(-0.07f, -0.46f), new Vector2(-0.2f, -0.18f), new Vector2(-0.33f, 0.08f)
    };
    private static readonly Vector2 Middle = new Vector2(0f, 0.1f);

    /// <summary>Two parts under parent. The meshes are given back: whoever made the shield destroys them.</summary>
    public static Mesh[] Build(Transform parent, Material stone, Material light)
    {
        var meshes = new[] { Slab(1f, -0.05f, 0.03f), Slab(0.66f, 0.02f, 0.065f) };
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject("Stone") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = meshes[i]; go.AddComponent<MeshRenderer>().sharedMaterial = i == 0 ? stone : light;
        }
        return meshes;
    }

    private static Mesh Slab(float size, float back, float front)
    {
        var v = new List<Vector3>(); var t = new List<int>(); int n = Edge.Length; const float Chamfer = 0.93f;
        Vector3 P(int i, float k, float z) { var p = Middle + (Edge[i % n] - Middle) * size * k; return new Vector3(p.x, p.y, z); }
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward) { if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, c) = (c, b); int s = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(s); t.Add(s + 1); t.Add(s + 2); }
        float edge = Mathf.Lerp(back, front, 0.6f); var m = new Vector3(Middle.x, Middle.y, 0f);
        for (int i = 0; i < n; i++)
        {
            var side = P(i, 1f, 0f) + P(i + 1, 1f, 0f) - 2f * m;
            Tri(P(i, Chamfer, front), P(i + 1, Chamfer, front), m + Vector3.forward * front, Vector3.forward); Tri(P(i, 1f, back), P(i + 1, 1f, back), m + Vector3.forward * back, Vector3.back);
            Tri(P(i, 1f, edge), P(i + 1, 1f, edge), P(i + 1, Chamfer, front), side + Vector3.forward * 0.1f); Tri(P(i, 1f, edge), P(i + 1, Chamfer, front), P(i, Chamfer, front), side + Vector3.forward * 0.1f);
            Tri(P(i, 1f, back), P(i + 1, 1f, back), P(i + 1, 1f, edge), side); Tri(P(i, 1f, back), P(i + 1, 1f, edge), P(i, 1f, edge), side);
        }
        var mesh = new Mesh { name = "StoneShield", hideFlags = HideFlags.DontSave }; mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
    }
}
