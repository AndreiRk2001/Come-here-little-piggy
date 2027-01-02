using UnityEngine;

/// <summary>
/// The look of the great fire on the Wolf's second island: a blaze over fallen trees, with a face in it, whose flames shrink as the Wolf blows them out (1 = blazing, 0 = out, only
/// smoke is left), lean away from the breath, and flare up before a fireball leaves. Display only, the same on every peer: GreatFire tells it what to show.
/// </summary>
public class IslandFire : MonoBehaviour
{
    [Tooltip("The fireballs start here.")]
    public Transform mouth;
    public Transform[] flames = new Transform[0];
    [Tooltip("The body of the fire (one of the flames): the face lies on it.")]
    public Transform body;
    public FireFace face;
    public Light glow;
    public ParticleSystem sparks, smoke;
    [Tooltip("Radius of the heap, metres: the breath has to reach its edge.")]
    public float radius = 2.8f;

    private Vector3[] rest, place; private float shown = -1f, target = 1f, flareUntil, leanUntil, glowRest; private float swell; private Vector3 lean, leanWant; private MaterialPropertyBlock block;
    private static readonly int Lean = Shader.PropertyToID("_Lean"), Hit = Shader.PropertyToID("_Hit");
    [Header("Hurt by the breath: a slow soft pulse, gentle on the eyes")]
    [Range(0f, 1f)] public float hitStrength = 0.3f;
    public float hitPulseSeconds = 0.7f;
    private float hitSince, hitShown;

    private bool angry; private Vector3? watched;

    /// <summary>How strong the fire is, and where the breath comes from while it is being blown on.</summary>
    public void Show(float strength, Vector3? blownFrom, bool isAngry)
    {
        angry = isAngry; watched = blownFrom;
        if (blownFrom.HasValue && strength < target - 0.0001f) { var d = transform.position - blownFrom.Value; d.y = 0f; leanWant = d.normalized; if (Time.time >= leanUntil) hitSince = Time.time; leanUntil = Time.time + 0.35f; }
        target = strength;
    }

    /// <summary>Where the fireballs come from: the mouth.</summary>
    public Vector3 Spit => face != null ? face.Mouth : mouth != null ? mouth.position : transform.position + Vector3.up * 4f;

    public void Flare(float seconds) { flareUntil = Time.time + seconds; }

    private void Update()
    {
        if (rest == null)
        {
            rest = new Vector3[flames.Length]; place = new Vector3[flames.Length]; for (int i = 0; i < flames.Length; i++) if (flames[i] != null) { rest[i] = flames[i].localScale; place[i] = flames[i].localPosition; }
            glowRest = glow != null ? glow.intensity : 0f; block = new MaterialPropertyBlock();
        }
        shown = shown < 0f ? target : Mathf.MoveTowards(shown, target, Time.deltaTime * 0.5f);
        lean = Vector3.Lerp(lean, Time.time < leanUntil ? leanWant * 2.6f : Vector3.zero, Time.deltaTime * 5f);
        float pulse = Time.time < leanUntil ? 0.5f - 0.5f * Mathf.Cos((Time.time - hitSince) / Mathf.Max(0.3f, hitPulseSeconds) * Mathf.PI * 2f) : 0f;
        hitShown = Mathf.MoveTowards(hitShown, pulse, Time.deltaTime * 5f);
        swell = Mathf.MoveTowards(swell, angry ? 1f : 0f, Time.deltaTime * 1.5f);   // once it was blown on it stands up taller
        bool flare = Time.time < flareUntil; float size = shown <= 0.001f ? 0f : Mathf.Lerp(0.34f, 1f, shown);
        for (int i = 0; i < flames.Length; i++)
        {
            if (flames[i] == null) continue;
            bool burns = size > 0f && (flames[i] == body || i <= shown * flames.Length);   // the small flames go out first, the body with the face last
            if (flames[i].gameObject.activeSelf != burns) flames[i].gameObject.SetActive(burns);
            if (!burns) continue;
            var want = rest[i] * size * (flare ? (flames[i] == body ? 1.12f : 1.35f) : 1f) * (1f + 0.15f * swell); flames[i].localScale = Vector3.Lerp(flames[i].localScale, want, Time.deltaTime * (flare ? 9f : 4f));
            if (place[i].y > 1f) flames[i].localPosition = Vector3.Lerp(flames[i].localPosition, place[i] * size, Time.deltaTime * 4f);   // the tongues on the body sink with it
            if (flames[i].TryGetComponent(out Renderer r)) { block.SetVector(Lean, lean * (0.5f + 0.5f * size)); block.SetFloat(Hit, hitStrength * hitShown); r.SetPropertyBlock(block); }
        }
        if (face != null && body != null) { face.Shake = Time.time < leanUntil ? 1f : flare ? 0.5f : 0f; face.Pose(shown, size * (1f + 0.15f * swell), angry, flare, watched, body.localScale, body.localPosition.y, lean * (0.5f + 0.5f * size)); }
        if (glow != null) glow.intensity = glowRest * size * (0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 6f, 0f)) * (flare ? 1.6f : 1f);
        Emit(sparks, size > 0f); Emit(smoke, size <= 0.35f);
    }

    private static void Emit(ParticleSystem p, bool on)
    {
        if (p == null) return;
        if (on && !p.isEmitting) p.Play(); else if (!on && p.isEmitting) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}
