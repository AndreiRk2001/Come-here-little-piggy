using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The look of a squirrel: a simple low-poly model built in code (body, belly, head, ears, paws and a big curled tail), in place of the placeholder cube. Only a look:
/// the cube's collider, the movement and the catching stay as they are. Every screen animates it by itself from how fast the squirrel moves: it hops, the tail follows.
/// Two meshes (body and tail), one material per colour. Added by Squirrel.
/// </summary>
public class SquirrelLook : MonoBehaviour
{
    private static readonly Color[] Colours = { new Color(0.70f, 0.33f, 0.13f), new Color(0.95f, 0.80f, 0.58f), new Color(0.09f, 0.06f, 0.05f), new Color(0.50f, 0.21f, 0.08f) };   // fur, belly, eyes and nose, dark fur
    private const int Fur = 0, Cream = 1, Dark = 2, DarkFur = 3;

    private readonly List<Vector3> points = new List<Vector3>();
    private readonly List<int>[] faces = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
    private readonly List<Object> made = new List<Object>();
    private Material[] materials;
    private Transform model, tail;
    private Vector3 before; private float speed, hop;

    private void Awake()
    {
        var cube = GetComponent<MeshRenderer>(); if (cube == null) return;
        materials = new Material[Colours.Length];
        for (int i = 0; i < materials.Length; i++) { materials[i] = new Material(cube.sharedMaterial); materials[i].SetColor("_BaseColor", Colours[i]); made.Add(materials[i]); }
        cube.enabled = false;

        // the squirrel object is a stretched cube: the model undoes the stretching, so everything below is in metres, with the ground at y = 0
        model = new GameObject("Model").transform; model.SetParent(transform, false);
        var s = transform.localScale; model.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);

        Blob(Fur, new Vector3(0f, 0.17f, -0.04f), new Vector3(0.22f, 0.24f, 0.36f), -18f);           // body, chest up
        Blob(Cream, new Vector3(0f, 0.16f, 0.055f), new Vector3(0.16f, 0.20f, 0.20f), -18f);         // belly
        Blob(Fur, new Vector3(0f, 0.34f, 0.16f), new Vector3(0.20f, 0.19f, 0.22f), 0f);              // head
        Blob(Cream, new Vector3(0f, 0.31f, 0.235f), new Vector3(0.12f, 0.10f, 0.13f), 0f);           // muzzle
        Blob(Dark, new Vector3(0f, 0.335f, 0.30f), new Vector3(0.04f, 0.03f, 0.03f), 0f);            // nose
        foreach (float side in new[] { -1f, 1f })
        {
            Blob(Dark, new Vector3(0.078f * side, 0.37f, 0.215f), new Vector3(0.035f, 0.05f, 0.045f), 0f);      // eye
            Ear(side);
            Blob(Fur, new Vector3(0.10f * side, 0.12f, -0.10f), new Vector3(0.11f, 0.19f, 0.22f), 0f);          // thigh
            Blob(DarkFur, new Vector3(0.10f * side, 0.025f, -0.03f), new Vector3(0.07f, 0.05f, 0.18f), 0f);     // back paw
            Blob(DarkFur, new Vector3(0.065f * side, 0.09f, 0.12f), new Vector3(0.05f, 0.18f, 0.06f), -12f);    // front leg
        }
        Finish("Body", model, Vector3.zero);

        // the tail, around its root: up behind the back, curling away at the top
        Blob(Fur, new Vector3(0f, 0.08f, -0.05f), new Vector3(0.12f, 0.24f, 0.14f), -30f);
        Blob(Fur, new Vector3(0f, 0.25f, -0.10f), new Vector3(0.19f, 0.30f, 0.20f), -6f);
        Blob(Fur, new Vector3(0f, 0.41f, -0.13f), new Vector3(0.18f, 0.22f, 0.21f), -35f);
        Blob(Cream, new Vector3(0f, 0.44f, -0.22f), new Vector3(0.12f, 0.13f, 0.14f), -50f);
        tail = Finish("Tail", model, new Vector3(0f, 0.10f, -0.19f));
        before = transform.position; hop = Random.value * 6f;
        Pose();
    }

    private void OnDestroy() { foreach (var o in made) if (o != null) Destroy(o); }

    private void LateUpdate()
    {
        if (model == null || Time.deltaTime <= 0f) return;
        var step = transform.position - before; step.y = 0f; before = transform.position;
        speed = Mathf.Lerp(speed, Mathf.Min(step.magnitude / Time.deltaTime, 8f), 1f - Mathf.Exp(-10f * Time.deltaTime));
        hop += Time.deltaTime * (speed < 0.2f ? 2f : 7f + speed * 1.6f);
        Pose();
    }

    private void Pose()
    {
        float run = Mathf.Clamp01(speed / 2f), wave = Mathf.Sin(hop);
        model.localPosition = new Vector3(0f, (-0.2f + Mathf.Abs(wave) * 0.11f * run) / transform.localScale.y, 0f);   // the squirrel stands 0.2 m above the ground (see Squirrel)
        model.localRotation = Quaternion.Euler(-Mathf.Cos(hop) * Mathf.Sign(wave) * 12f * run, 0f, 0f);
        tail.localRotation = Quaternion.Euler(-10f * run + wave * Mathf.Lerp(4f, 12f, run), 0f, Mathf.Sin(hop * 0.5f) * 5f);
    }

    // ------------------------------------------------------------------ the shapes (flat faces, like the rest of the game)

    private void Triangle(int colour, Vector3 a, Vector3 b, Vector3 c) { for (int i = 0; i < 3; i++) faces[colour].Add(points.Count + i); points.Add(a); points.Add(b); points.Add(c); }

    /// <summary>A rough ball, "size" across, tilted around the x axis.</summary>
    private void Blob(int colour, Vector3 middle, Vector3 size, float tilt)
    {
        const int Around = 8, Up = 5; var turn = Quaternion.Euler(tilt, 0f, 0f);
        Vector3 At(int ring, int i)
        {
            float v = Mathf.PI * ring / Up, h = 2f * Mathf.PI * i / Around;
            return middle + turn * Vector3.Scale(new Vector3(Mathf.Sin(v) * Mathf.Cos(h), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(h)), size * 0.5f);
        }
        for (int r = 0; r < Up; r++) for (int i = 0; i < Around; i++)
        {
            Vector3 a = At(r, i), b = At(r, i + 1), c = At(r + 1, i), d = At(r + 1, i + 1);
            if (r > 0) Triangle(colour, a, b, c);
            if (r < Up - 1) Triangle(colour, b, d, c);
        }
    }

    /// <summary>A pointed ear: a small pyramid.</summary>
    private void Ear(float side)
    {
        var tip = new Vector3(0.085f * side, 0.52f, 0.11f); float x = 0.062f * side;
        Vector3 a = new Vector3(x - 0.035f, 0.40f, 0.18f), b = new Vector3(x + 0.035f, 0.40f, 0.18f), c = new Vector3(x + 0.035f, 0.40f, 0.11f), d = new Vector3(x - 0.035f, 0.40f, 0.11f);
        Triangle(DarkFur, a, tip, b); Triangle(DarkFur, b, tip, c); Triangle(DarkFur, c, tip, d); Triangle(DarkFur, d, tip, a);
    }

    private Transform Finish(string name, Transform parent, Vector3 at)
    {
        var mesh = new Mesh { name = "Squirrel " + name }; mesh.SetVertices(points);
        var used = new List<Material>(); int part = 0;
        for (int i = 0; i < faces.Length; i++) if (faces[i].Count > 0) used.Add(materials[i]);
        mesh.subMeshCount = used.Count;
        for (int i = 0; i < faces.Length; i++) if (faces[i].Count > 0) { mesh.SetTriangles(faces[i], part++); faces[i].Clear(); }
        mesh.RecalculateNormals(); mesh.RecalculateBounds(); points.Clear(); made.Add(mesh);
        var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = at; go.layer = gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = used.ToArray();
        return go.transform;
    }
}
