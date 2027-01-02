using UnityEngine;

/// <summary>Water thrown out of a bucket: a handful of drops that fly and fall, with puffs of steam when it was boiling. Only a picture; the server decides who is hit.</summary>
public class WaterSplash : MonoBehaviour
{
    private const float Life = 0.8f;
    private Transform[] drops; private Vector3[] speed; private float[] size; private int steamFrom; private float age; private Material water, steam;

    public static void Spawn(Vector3 from, Vector3 direction, bool hot)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return;
        var s = new GameObject("WaterSplash").AddComponent<WaterSplash>(); s.transform.position = from;
        s.water = new Material(shader); s.water.SetColor("_BaseColor", hot ? new Color(0.78f, 0.9f, 0.95f) : new Color(0.35f, 0.62f, 0.85f));
        s.steam = new Material(shader); s.steam.SetColor("_BaseColor", new Color(0.95f, 0.96f, 0.97f));
        int wet = 26, puffs = hot ? 12 : 0; s.steamFrom = wet;
        s.drops = new Transform[wet + puffs]; s.speed = new Vector3[wet + puffs]; s.size = new float[wet + puffs];
        var look = Quaternion.LookRotation(direction);
        for (int i = 0; i < s.drops.Length; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); DestroyImmediate(go.GetComponent<Collider>()); go.transform.SetParent(s.transform, false);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = i < wet ? s.water : s.steam; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.speed[i] = look * Quaternion.Euler(Random.Range(-16f, 10f), Random.Range(-24f, 24f), 0f) * Vector3.forward * Random.Range(4f, 8.5f);
            s.size[i] = i < wet ? Random.Range(0.07f, 0.2f) : Random.Range(0.12f, 0.3f); s.drops[i] = go.transform; go.transform.localScale = Vector3.one * s.size[i];
        }
    }

    private void Update()
    {
        age += Time.deltaTime; if (age >= Life) { Destroy(gameObject); return; }
        for (int i = 0; i < drops.Length; i++)
        {
            bool puff = i >= steamFrom; speed[i] += (puff ? Vector3.up * 2f - speed[i] * 2f : Vector3.down * 11f) * Time.deltaTime;
            drops[i].position += speed[i] * Time.deltaTime; drops[i].localScale = Vector3.one * (size[i] * Mathf.Clamp01((Life - age) * 3f));
        }
    }

    private void OnDestroy() { if (water != null) Destroy(water); if (steam != null) Destroy(steam); }
}
