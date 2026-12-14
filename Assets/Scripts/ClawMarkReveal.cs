using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Animates the Wolf's claw-mark quad: the image is drawn progressively starting at its TOP-RIGHT corner and sweeping
/// diagonally down to the BOTTOM-LEFT (the direction of the claw marks), and once it is completely drawn it stays for
/// a short hold time and then disappears. Visual only (no collider, no damage).
///
/// The quad is clipped by a diagonal line each frame; the visible part keeps its original UVs, so the marks are
/// "uncovered" rather than stretched.
/// </summary>
public class ClawMarkReveal : MonoBehaviour
{
    private Mesh mesh;
    private float revealSeconds = 0.15f;
    private float holdSeconds = 0.1f;
    private float elapsed;

    private readonly List<Vector2> input = new List<Vector2>(6);
    private readonly List<Vector2> clipped = new List<Vector2>(6);

    /// <summary>Call right after AddComponent.</summary>
    public void Begin(float reveal, float hold)
    {
        revealSeconds = Mathf.Max(0.01f, reveal);
        holdSeconds = Mathf.Max(0f, hold);

        mesh = new Mesh { name = "ClawReveal" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        Apply(0f);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        Apply(Mathf.Clamp01(elapsed / revealSeconds));
        if (elapsed >= revealSeconds + holdSeconds) Destroy(gameObject);   // fully drawn, held, gone
    }

    /// <summary>Shows the part of the image where u + v >= 2 - 2 * progress: it grows from the top-right corner.</summary>
    private void Apply(float progress)
    {
        float edge = 2f - 2f * progress;   // line u + v = edge sweeps from the top-right corner (2) to the bottom-left (0)

        input.Clear();
        input.Add(new Vector2(0f, 0f)); input.Add(new Vector2(1f, 0f)); input.Add(new Vector2(1f, 1f)); input.Add(new Vector2(0f, 1f));

        // Clip the square against the half-plane u + v >= edge (Sutherland-Hodgman, one plane).
        clipped.Clear();
        for (int i = 0; i < input.Count; i++)
        {
            Vector2 a = input[i], b = input[(i + 1) % input.Count];
            float fa = a.x + a.y - edge, fb = b.x + b.y - edge;
            if (fa >= 0f) clipped.Add(a);
            if ((fa >= 0f) != (fb >= 0f))
            {
                float t = fa / (fa - fb);
                clipped.Add(Vector2.Lerp(a, b, t));
            }
        }

        mesh.Clear();
        if (clipped.Count < 3) return;   // nothing visible yet

        var vertices = new Vector3[clipped.Count];
        var uvs = new Vector2[clipped.Count];
        var normals = new Vector3[clipped.Count];
        for (int i = 0; i < clipped.Count; i++)
        {
            vertices[i] = new Vector3(clipped[i].x - 0.5f, clipped[i].y - 0.5f, 0f);   // quad space: -0.5..0.5
            uvs[i] = clipped[i];                                                          // the image stays where it is
            normals[i] = Vector3.back;
        }
        var triangles = new int[(clipped.Count - 2) * 3];
        for (int i = 0; i < clipped.Count - 2; i++) { triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = i + 2; }

        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.normals = normals;
        mesh.triangles = triangles;   // winding does not matter: the material is double sided
        mesh.RecalculateBounds();
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
