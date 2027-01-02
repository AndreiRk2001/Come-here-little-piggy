using UnityEngine;

/// <summary>
/// One root of the old tree, in the spirit of the tentacles of Don't Starve: the earth shakes, the root shoots out and sways with a curled tip, rears back
/// (the warning) and whips down in front of it; one hit of the claws and it withers back into the ground. Display only: the state comes from IslandSystem
/// (synced), and the body is a tube bent a little differently every frame, the same on every peer.
/// </summary>
public class RootTentacle : MonoBehaviour
{
    public enum State : byte { Hidden = 0, Rumble = 1, Up = 2, WindUp = 3, Strike = 4, Dying = 5, Sinking = 6 }
    public const float RumbleSeconds = 0.9f, WindUpSeconds = 0.6f, StrikeHitSeconds = 0.12f, StrikeSeconds = 0.55f, GoneSeconds = 0.55f, RiseSeconds = 0.35f;

    [Tooltip("The tube is drawn by this filter (its mesh is made while playing).")]
    public MeshFilter body;
    [Tooltip("The little heap of earth at its foot.")]
    public Transform mound;
    [SerializeField] private float length = 3.5f, thickness = 0.36f;

    private const int Rings = 15, Sides = 7;
    private Mesh mesh; private readonly Vector3[] vertices = new Vector3[(Rings + 1) * Sides + 1];
    private float lean, curl;   // degrees: how it stands at its foot, and how much more it bends up to its tip

    private void Awake() { Show(false); }
    private void OnDestroy() { if (mesh != null) Destroy(mesh); }

    private void Show(bool on)
    {
        if (body != null && body.gameObject.activeSelf != on) body.gameObject.SetActive(on);
        if (mound != null && mound.gameObject.activeSelf != on) mound.gameObject.SetActive(on);
    }

    private static float Ease(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }

    public void Pose(State state, float age, Vector3 position, float yaw)
    {
        if (state == State.Hidden || ((state == State.Dying || state == State.Sinking) && age > GoneSeconds)) { Show(false); return; }
        Show(true);
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

        float time = Time.time + position.x * 3.1f;
        float idleLean = Mathf.Sin(time * 1.9f) * 7f, idleCurl = 48f + Mathf.Sin(time * 2.7f) * 16f, out01 = 1f, shiver = 0f;
        switch (state)
        {
            case State.Rumble: out01 = 0f; shiver = 1f; lean = 0f; curl = 20f; break;
            case State.Up:
                out01 = Mathf.Min(1f, Ease(age / RiseSeconds) * 1.08f);
                lean = Mathf.Lerp(lean, idleLean, Time.deltaTime * 8f); curl = Mathf.Lerp(curl, idleCurl, Time.deltaTime * 8f); break;
            case State.WindUp:   // rears back, tip curled behind, trembling: now is the time to step aside
            {
                float k = Ease(age / (WindUpSeconds * 0.75f));
                lean = Mathf.Lerp(idleLean, -34f, k) + Mathf.Sin(time * 60f) * 1.5f * k; curl = Mathf.Lerp(idleCurl, -62f, k); break;
            }
            case State.Strike:
                if (age < StrikeHitSeconds) { float k = age / StrikeHitSeconds; lean = Mathf.Lerp(-34f, 62f, k * k); curl = Mathf.Lerp(-62f, 48f, k); }   // the tip lags behind, like a whip
                else
                {
                    float k = Ease((age - StrikeHitSeconds - 0.14f) / (StrikeSeconds - StrikeHitSeconds - 0.14f));
                    lean = Mathf.Lerp(62f, idleLean, k); curl = Mathf.Lerp(48f, idleCurl, k);
                }
                break;
            case State.Dying: out01 = 1f - Ease((age - 0.1f) / (GoneSeconds - 0.1f)); lean = Mathf.Lerp(lean, 20f, Time.deltaTime * 10f); curl = Mathf.Lerp(curl, 240f, Time.deltaTime * 9f); break;
            case State.Sinking: out01 = 1f - Ease(age / GoneSeconds); break;
        }
        if (mound != null)
        {
            float size = state == State.Rumble ? Ease(age / 0.3f) : state == State.Dying || state == State.Sinking ? 1f - Ease(age / GoneSeconds) : 1f;
            mound.localScale = new Vector3(1.5f, 0.55f + shiver * Mathf.Abs(Mathf.Sin(time * 34f)) * 0.5f, 1.5f) * Mathf.Max(0.001f, size);
            mound.localPosition = new Vector3(Mathf.Sin(time * 51f), 0f, Mathf.Cos(time * 43f)) * (0.07f * shiver);
        }
        if (body != null) { body.gameObject.SetActive(out01 > 0.01f); if (out01 > 0.01f) Bend(out01); }
    }

    private void Bend(float out01)
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "Root", hideFlags = HideFlags.DontSave }; mesh.MarkDynamic(); mesh.vertices = vertices;
            var t = new int[Rings * Sides * 6 + Sides * 3]; int k = 0;
            for (int r = 0; r < Rings; r++) for (int s = 0; s < Sides; s++)
            {
                int a = r * Sides + s, b = r * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
                t[k++] = a; t[k++] = c; t[k++] = b; t[k++] = b; t[k++] = c; t[k++] = d;
            }
            for (int s = 0; s < Sides; s++) { t[k++] = Rings * Sides + s; t[k++] = vertices.Length - 1; t[k++] = Rings * Sides + (s + 1) % Sides; }
            mesh.triangles = t; body.sharedMesh = mesh;
        }
        float step = length / Rings; Vector3 p = Vector3.down * ((1f - out01) * length);
        for (int r = 0; r <= Rings; r++)
        {
            float f = r / (float)Rings, a = (lean + curl * f * f) * Mathf.Deg2Rad;
            Vector3 along = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)), across = new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));
            float radius = thickness * Mathf.Lerp(1f, 0.14f, f) * (1f + 0.16f * Mathf.Sin(f * 21f));   // knotty
            for (int s = 0; s < Sides; s++)
            {
                float w = s * Mathf.PI * 2f / Sides + f * 2.2f;
                vertices[r * Sides + s] = p + (Vector3.right * Mathf.Cos(w) + across * Mathf.Sin(w)) * radius;
            }
            if (r == Rings) vertices[vertices.Length - 1] = p + along * (step * 0.7f); else p += along * step;
        }
        mesh.vertices = vertices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
    }
}
