using UnityEngine;

/// <summary>Placeholder sounds of the Pig's skills, made in code (no files): a rustle of hay, the clang of a shield, the snap of a trap. Heard from where they happen.</summary>
public static class SkillSounds
{
    private const int Rate = 22050;

    private static void Play(Vector3 at, float[] samples, float volume, float range)
    {
        var clip = AudioClip.Create("SkillSound", samples.Length, 1, Rate, false); clip.SetData(samples, 0);
        var go = new GameObject("SkillSound") { hideFlags = HideFlags.DontSave }; go.transform.position = at;
        var s = go.AddComponent<AudioSource>(); s.clip = clip; s.volume = volume; s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 2f; s.maxDistance = range; s.dopplerLevel = 0f; s.Play();
        float life = samples.Length / (float)Rate + 0.2f; Object.Destroy(go, life); Object.Destroy(clip, life);
    }

    public static void Rustle(Vector3 at, float seconds)
    {
        var a = new float[Mathf.CeilToInt(seconds * Rate)]; float low = 0f, before = 0f;
        for (int i = 0; i < a.Length; i++)
        {
            float t = i / (float)a.Length, noise = Random.Range(-1f, 1f); low += (noise - low) * Mathf.Lerp(0.12f, 0.55f, t); float hiss = low - before * 0.5f; before = low;
            a[i] = hiss * (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * seconds * 34f))) * Mathf.SmoothStep(0f, 1f, t * 4f) * Mathf.Lerp(0.5f, 1f, t) * Mathf.Clamp01((1f - t) * 12f);
        }
        Play(at, a, 0.585f, 35f);
    }

    public static void Clang(Vector3 at, bool parry)
    {
        var a = new float[Mathf.CeilToInt((parry ? 0.7f : 0.25f) * Rate)]; float[] tones = parry ? new[] { 1240f, 1873f, 2610f, 3390f } : new[] { 210f, 340f, 515f, 890f };
        for (int i = 0; i < a.Length; i++)
        {
            float t = i / (float)Rate, sum = Random.Range(-1f, 1f) * Mathf.Exp(-t * 90f);
            for (int k = 0; k < tones.Length; k++) sum += Mathf.Sin(t * tones[k] * Mathf.PI * 2f) * Mathf.Exp(-t * (parry ? 7f : 26f) * (1f + k * 0.5f)) * 0.3f;
            a[i] = Mathf.Clamp(sum * 0.7f, -1f, 1f);
        }
        Play(at, a, parry ? 0.9f : 0.7f, 40f);
    }

    public static void Snap(Vector3 at)
    {
        var a = new float[Mathf.CeilToInt(0.3f * Rate)];
        for (int i = 0; i < a.Length; i++) { float t = i / (float)Rate; a[i] = Mathf.Clamp(Random.Range(-1f, 1f) * (Mathf.Exp(-t * 70f) + 0.5f * Mathf.Exp(-Mathf.Abs(t - 0.07f) * 120f)) + Mathf.Sin(t * 165f * Mathf.PI * 2f) * Mathf.Exp(-t * 22f) * 0.6f, -1f, 1f); }
        Play(at, a, 1f, 45f);
    }
}

/// <summary>Straws of hay that whirl around a Pig while it winds up a teleport.</summary>
public class TeleportSwirl : MonoBehaviour
{
    private FirstPersonController pig; private float age, life; private Material hay; private readonly Transform[] straws = new Transform[22];

    public static void Spawn(FirstPersonController pig, float seconds)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return;
        var s = new GameObject("TeleportSwirl") { hideFlags = HideFlags.DontSave }.AddComponent<TeleportSwirl>(); s.pig = pig; s.life = seconds; s.hay = new Material(shader); s.hay.SetColor("_BaseColor", new Color(0.93f, 0.76f, 0.3f));
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        for (int i = 0; i < s.straws.Length; i++)
        {
            var go = new GameObject("Straw") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(s.transform, false); go.transform.localScale = new Vector3(0.035f, 0.035f, 0.34f); s.straws[i] = go.transform;
            go.AddComponent<MeshFilter>().sharedMesh = cube; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = s.hay; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        s.Update();
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (pig == null || age > life + 0.1f || (age > 0.3f && !pig.Teleporting)) { Destroy(gameObject); return; }
        transform.position = pig.transform.position; float k = Mathf.Clamp01(age / life);
        for (int i = 0; i < straws.Length; i++)
        {
            float u = i / (float)straws.Length, a = u * 7f * Mathf.PI * 2f + age * Mathf.Lerp(4f, 16f, k), high = Mathf.Repeat(u * 3.7f + age * Mathf.Lerp(0.5f, 1.8f, k), 1f), wide = Mathf.Lerp(1.05f, 0.7f, k);
            straws[i].localPosition = new Vector3(Mathf.Cos(a) * wide, high * 2f - 1f, Mathf.Sin(a) * wide); straws[i].localRotation = Quaternion.Euler(20f * Mathf.Sin(i), -a * Mathf.Rad2Deg, 0f);
        }
    }

    private void OnDestroy() { if (hay != null) Destroy(hay); }
}

/// <summary>Sparks that fly off a shield that was hit.</summary>
public class ParrySparks : MonoBehaviour
{
    private Transform[] bits; private Vector3[] speed; private float age; private Material paint;

    public static void Spawn(Vector3 at, int count)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return;
        var s = new GameObject("ParrySparks") { hideFlags = HideFlags.DontSave }.AddComponent<ParrySparks>(); s.transform.position = at; s.paint = new Material(shader); s.paint.SetColor("_BaseColor", new Color(1f, 0.92f, 0.55f)); s.bits = new Transform[count]; s.speed = new Vector3[count];
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        for (int i = 0; i < count; i++)
        {
            s.speed[i] = Random.onUnitSphere * Random.Range(2.5f, 6f); var go = new GameObject("Spark") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(s.transform, false); s.bits[i] = go.transform;
            go.transform.rotation = Quaternion.LookRotation(s.speed[i]); go.AddComponent<MeshFilter>().sharedMesh = cube; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = s.paint; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        s.Update();
    }

    private void Update()
    {
        age += Time.deltaTime; if (age > 0.35f) { Destroy(gameObject); return; }
        float k = 1f - age / 0.35f;
        for (int i = 0; i < bits.Length; i++) { speed[i] += Vector3.down * 9f * Time.deltaTime; bits[i].position += speed[i] * Time.deltaTime; bits[i].localScale = new Vector3(0.03f, 0.03f, 0.16f) * k; }
    }

    private void OnDestroy() { if (paint != null) Destroy(paint); }
}
