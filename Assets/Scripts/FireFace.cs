using UnityEngine;

/// <summary>
/// The face in the great fire, like one cut into a pumpkin: slanted jagged eyes and a wide grin, dark with a white-hot edge. It lies on the body of the fire and
/// always turns towards the Wolf. Calm it already grins and watches with narrow evil eyes; blown on, it is furious: long fangs, wide mouth, shaking. Afraid only just before it dies. Display only (see IslandFire).
/// </summary>
public class FireFace : MonoBehaviour
{
    [Tooltip("The dark inside and the hot edge.")]
    public MeshFilter hole, edge;
    [Tooltip("Height of the middle of the face above the ground at full fire, metres.")]
    public float height = 3.9f;

    /// <summary>0..1: it trembles with rage while the breath is on it.</summary>
    public float Shake { get; set; }

    private Mesh holeMesh, edgeMesh; private float anger, fear, size = 1f, spit, yaw; private Vector3 bodyScale, lean; private float bodyFoot;
    private const int EyeColumns = 11, MouthColumns = 27, Columns = EyeColumns * 2 + MouthColumns;
    private readonly Vector3[] holeVertices = new Vector3[Columns * 2], edgeVertices = new Vector3[Columns * 2];

    /// <summary>Half the width of the fire's body at a share of its height, for a body 1 wide and 1 high (the builder makes the mesh from the same numbers).</summary>
    public static float BodyHalfWidth(float h)
    {
        h = Mathf.Clamp01(h);
        if (h < 0.07f) return Mathf.Lerp(0.42f, 0.5f, h / 0.07f);
        if (h < 0.35f) return Mathf.Lerp(0.5f, 0.375f, (h - 0.07f) / 0.28f);
        if (h < 0.65f) return Mathf.Lerp(0.375f, 0.2f, (h - 0.35f) / 0.3f);
        return Mathf.Lerp(0.2f, 0f, Mathf.Pow((h - 0.65f) / 0.35f, 0.85f));
    }

    public Vector3 Mouth => transform.TransformPoint(Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, (height - 1.3f) * size, BodyHalfWidth(0.3f) * bodyScale.x + 0.5f));

    public void Pose(float strength, float fireSize, bool angry, bool spitting, Vector3? lookAt, Vector3 currentBodyScale, float foot, Vector3 bodyLean)
    {
        bool on = fireSize > 0.05f; if (hole.gameObject.activeSelf != on) { hole.gameObject.SetActive(on); edge.gameObject.SetActive(on); }
        if (!on) return;
        size = fireSize; bodyScale = currentBodyScale; bodyFoot = foot; lean = bodyLean; float dt = Time.deltaTime;
        anger = Mathf.MoveTowards(anger, angry ? 1f : 0f, dt * 2.5f); fear = Mathf.MoveTowards(fear, angry ? 1f - Mathf.InverseLerp(0.05f, 0.2f, strength) : 0f, dt * 1.5f); spit = Mathf.MoveTowards(spit, spitting ? 1f : 0f, dt * 6f);
        if (lookAt.HasValue) { var d = lookAt.Value - transform.position; yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, dt * (angry ? 5f : 1.6f)); }
        Build();
    }

    private static float Jag(int i, float t) => ((i & 1) == 0 ? 1f : -1f) * (0.75f + 0.25f * Mathf.Sin(t * 9f + i * 2.3f));

    private void Build()
    {
        float t = Time.time; int column = 0;
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < EyeColumns; i++)
            {
                float u = i / (EyeColumns - 1f), x = side * Mathf.Lerp(1.85f, 0.28f, u);   // from the outer corner to the inner one
                float belly = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Lerp(0.1f, 0.94f, u)), 0.7f);
                float calm = Mathf.Lerp(1.05f, 0.25f, u), wicked = Mathf.Lerp(1.7f, 0.1f, u), scared = Mathf.Lerp(0.35f, 1.0f, u);
                float middle = Mathf.Lerp(Mathf.Lerp(calm, wicked, anger), scared, fear), half = belly * Mathf.Lerp(Mathf.Lerp(0.2f, 0.5f, anger), 0.5f, fear);
                float jag = Jag(i, t) * Mathf.Lerp(0.05f, 0.11f, anger) * belly;
                Column(column++, x, middle + half + jag, middle - half + jag * 0.35f, i == 0 ? side : i == EyeColumns - 1 ? -side : 0);
            }
        for (int i = 0; i < MouthColumns; i++)
        {
            float u = i / (MouthColumns - 1f) * 2f - 1f, uu = u * u, wide = Mathf.Lerp(Mathf.Lerp(1.9f, 2.45f, anger), 1.25f, fear);
            float teeth = Jag(i, t) * (1f - uu * 0.6f);
            float calmTop = -1.1f + 0.75f * uu + teeth * 0.15f, calmLow = -1.5f + 1.1f * Mathf.Pow(Mathf.Abs(u), 2.2f) + teeth * 0.13f;
            float wickedTop = -0.85f + 0.95f * uu + teeth * 0.36f, wickedLow = -2.35f - 0.3f * spit + (2.35f + 0.3f * spit) * Mathf.Pow(Mathf.Abs(u), 2.4f) + teeth * 0.24f;
            float fearTop = -1.15f - 0.25f * uu + teeth * 0.1f, fearLow = -1.85f + 0.4f * uu + teeth * 0.1f;
            float top = Mathf.Lerp(Mathf.Lerp(calmTop, wickedTop, anger), fearTop, fear), low = Mathf.Min(top - 0.03f, Mathf.Lerp(Mathf.Lerp(calmLow, wickedLow, anger), fearLow, fear));
            Column(column++, u * wide, top, low, i == 0 ? -1 : i == MouthColumns - 1 ? 1 : 0);
        }
        Apply(ref holeMesh, hole, holeVertices); Apply(ref edgeMesh, edge, edgeVertices);
    }

    private void Column(int c, float x, float top, float low, int end)
    {
        const float rim = 0.13f; float outX = x + end * rim;
        holeVertices[c * 2] = OnFire(x, top, 0.4f); holeVertices[c * 2 + 1] = OnFire(x, low, 0.4f);
        edgeVertices[c * 2] = OnFire(outX, top + (end == 0 ? rim : rim * 0.4f), 0.33f); edgeVertices[c * 2 + 1] = OnFire(outX, low - (end == 0 ? rim : rim * 0.4f), 0.33f);
    }

    /// <summary>A point of the flat drawing wrapped around the burning body, a little in front of it.</summary>
    private Vector3 OnFire(float x, float y, float gap)
    {
        x += Mathf.Sin(Time.time * 47f) * 0.07f * Shake; y += Mathf.Sin(Time.time * 39f) * 0.06f * Shake; float worldY = (height + y) * size, h = Mathf.Clamp01((worldY - bodyFoot) / Mathf.Max(0.1f, bodyScale.y)), r = BodyHalfWidth(h) * bodyScale.x + gap, a = x * size / Mathf.Max(0.4f, r) + yaw * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * r, worldY, Mathf.Cos(a) * r) + lean * (h * h);
    }

    private static void Apply(ref Mesh mesh, MeshFilter filter, Vector3[] v)
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "FireFace", hideFlags = HideFlags.DontSave }; mesh.MarkDynamic(); mesh.vertices = v; var t = new System.Collections.Generic.List<int>();
            void Strip(int from, int count) { for (int i = from; i < from + count - 1; i++) { int a = i * 2; t.Add(a); t.Add(a + 1); t.Add(a + 2); t.Add(a + 2); t.Add(a + 1); t.Add(a + 3); } }
            Strip(0, EyeColumns); Strip(EyeColumns, EyeColumns); Strip(EyeColumns * 2, MouthColumns); mesh.SetTriangles(t, 0); filter.sharedMesh = mesh;
        }
        mesh.vertices = v; mesh.RecalculateBounds();
    }

    private void OnDestroy() { if (holeMesh != null) Destroy(holeMesh); if (edgeMesh != null) Destroy(edgeMesh); }
}
