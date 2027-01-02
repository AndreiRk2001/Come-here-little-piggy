using UnityEngine;

/// <summary>
/// A ball of fire on its way from the great fire to a spot on the ground, with a ring on that spot that closes as it comes down (step out of it!) and a burst at
/// the end. Display only, on every peer from the same numbers; whether it hits is decided by GreatFire on the server.
/// </summary>
public class Fireball : MonoBehaviour
{
    private Vector3 from, to; private float age, flight, radius; private Transform ball, tail, burst; private LineRenderer outer, inner; private Light glow;

    public static void Launch(Vector3 from, Vector3 to, float late, float flight, float radius, Mesh flameMesh, Material flameMaterial, Material ringMaterial)
    {
        var go = new GameObject("Fireball"); var f = go.AddComponent<Fireball>(); f.from = from; f.to = to; f.age = late; f.flight = flight; f.radius = radius;
        Transform Piece(string name, Vector3 scale, Vector3 euler)
        {
            var p = new GameObject(name).transform; p.SetParent(go.transform, false); p.localScale = scale; p.localRotation = Quaternion.Euler(euler);
            p.gameObject.AddComponent<MeshFilter>().sharedMesh = flameMesh; var r = p.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = flameMaterial; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return p;
        }
        f.ball = Piece("Ball", new Vector3(1.15f, 1.3f, 1.15f), Vector3.zero); f.tail = Piece("Tail", new Vector3(0.8f, 2.6f, 0.8f), Vector3.zero);
        f.burst = Piece("Burst", Vector3.one * 0.01f, Vector3.zero); f.burst.gameObject.SetActive(false); f.burst.SetParent(null); f.burst.position = to;
        f.outer = Ring(go.transform, ringMaterial, 0.16f); f.inner = Ring(go.transform, ringMaterial, 0.09f);
        f.glow = go.AddComponent<Light>(); f.glow.type = LightType.Point; f.glow.color = new Color(1f, 0.5f, 0.15f); f.glow.intensity = 7f; f.glow.range = 9f;
        f.Place();
    }

    private static LineRenderer Ring(Transform parent, Material material, float width)
    {
        var l = new GameObject("Ring").AddComponent<LineRenderer>(); l.transform.SetParent(parent, false); l.useWorldSpace = true; l.loop = true; l.positionCount = 40; l.widthMultiplier = width;
        l.sharedMaterial = material; l.startColor = l.endColor = new Color(1f, 0.35f, 0.05f); l.alignment = LineAlignment.TransformZ; l.transform.rotation = Quaternion.Euler(90f, 0f, 0f); l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return l;
    }

    private static void Draw(LineRenderer l, Vector3 c, float r) { for (int i = 0; i < l.positionCount; i++) { float a = i * Mathf.PI * 2f / l.positionCount; l.SetPosition(i, c + new Vector3(Mathf.Cos(a) * r, 0.07f, Mathf.Sin(a) * r)); } }

    private Vector3 At(float k) => Vector3.Lerp(from, to, k) + Vector3.up * (4f * 5.5f * k * (1f - k));

    private void Place()
    {
        float k = Mathf.Clamp01(age / flight); transform.position = At(k);
        var along = (At(Mathf.Min(1f, k + 0.02f)) - At(Mathf.Max(0f, k - 0.02f))).normalized; if (along == Vector3.zero) along = Vector3.down;
        tail.rotation = Quaternion.FromToRotation(Vector3.up, -along); ball.rotation = tail.rotation; ball.position = transform.position + along * 0.55f;
        Draw(outer, to, radius); Draw(inner, to, Mathf.Lerp(radius, 0.15f, k));
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age < flight) { Place(); return; }
        float k = (age - flight) / 0.45f;
        if (!burst.gameObject.activeSelf) { burst.gameObject.SetActive(true); ball.gameObject.SetActive(false); tail.gameObject.SetActive(false); outer.enabled = inner.enabled = false; transform.position = to + Vector3.up; }
        float size = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI); burst.localScale = new Vector3(radius * 1.9f * size, 3.2f * size, radius * 1.9f * size) + Vector3.one * 0.01f; glow.intensity = 14f * size;
        if (k >= 1f) Destroy(gameObject);
    }

    private void OnDestroy() { if (burst != null) Destroy(burst.gameObject); }
}
