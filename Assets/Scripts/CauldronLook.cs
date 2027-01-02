using UnityEngine;

/// <summary>The look of a cauldron: the firepit with a dark pot on three legs over it (simple shapes for now). The water and the steam are in CauldronSteam.</summary>
public class CauldronLook : FirepitLook
{
    protected override void Build()
    {
        base.Build();
        Fixed(Rod(), new Vector3(0f, 0.85f, 0f), new Vector3(0.8f, 0.5f, 0.8f), Vector3.zero, 0);
        Fixed(Rod(), new Vector3(0f, 0.6f, 0f), new Vector3(0.6f, 0.1f, 0.6f), Vector3.zero, 0);
        Fixed(Rod(), new Vector3(0f, 1.09f, 0f), new Vector3(0.9f, 0.07f, 0.9f), Vector3.zero, 0);
        for (int i = 0; i < 3; i++) { var turn = Quaternion.Euler(0f, 30f + i * 120f, 0f); Fixed(Rod(), turn * new Vector3(0f, 0.35f, 0.4f), new Vector3(0.09f, 0.75f, 0.09f), new Vector3(-12f, 30f + i * 120f, 0f), 0); }
    }
}

/// <summary>The water in the pot (wider the more there is) and the steam when it is ready: also the Wolf can see that from far away.</summary>
public class CauldronSteam : MonoBehaviour
{
    private BuildingPiece piece; private Transform water; private readonly Transform[] puffs = new Transform[6]; private Material waterPaint, steamPaint;

    public static void Add(BuildingPiece piece)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return;
        var s = piece.gameObject.AddComponent<CauldronSteam>(); s.piece = piece; s.waterPaint = new Material(shader); s.steamPaint = new Material(shader); s.steamPaint.SetColor("_BaseColor", new Color(0.85f, 0.87f, 0.9f));
        s.water = s.Make(PrimitiveType.Cylinder, s.waterPaint); for (int i = 0; i < s.puffs.Length; i++) s.puffs[i] = s.Make(PrimitiveType.Sphere, s.steamPaint);
    }

    private Transform Make(PrimitiveType type, Material paint)
    {
        var go = GameObject.CreatePrimitive(type); DestroyImmediate(go.GetComponent<Collider>()); go.hideFlags = HideFlags.DontSave; go.transform.SetParent(transform, false);
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = paint; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; go.SetActive(false); return go.transform;
    }

    private void Update()
    {
        if (piece == null || !piece.IsSpawned) return;
        int have = piece.PotWater; bool ready = piece.PotReady;
        if (water.gameObject.activeSelf != have > 0) water.gameObject.SetActive(have > 0);
        if (have > 0)
        {
            float full = Mathf.Clamp01(have / (float)Mathf.Max(1, piece.PotBuckets)); water.localPosition = new Vector3(0f, 1.125f, 0f); water.localScale = new Vector3(0.78f * full, 0.01f, 0.78f * full);
            waterPaint.SetColor("_BaseColor", Color.Lerp(new Color(0.16f, 0.36f, 0.55f), new Color(0.72f, 0.85f, 0.9f), piece.PotHeat));
        }
        for (int i = 0; i < puffs.Length; i++)
        {
            if (puffs[i].gameObject.activeSelf != ready) puffs[i].gameObject.SetActive(ready); if (!ready) continue;
            float k = Mathf.Repeat(Time.time * 0.45f + i / (float)puffs.Length, 1f); puffs[i].localPosition = new Vector3(Mathf.Sin(i * 2.4f + k * 2f) * 0.22f, 1.15f + k * 1.5f, Mathf.Cos(i * 1.9f + k * 2f) * 0.22f);
            puffs[i].localScale = Vector3.one * (0.26f * Mathf.Sin(k * Mathf.PI));
        }
    }

    private void OnDestroy() { if (waterPaint != null) Destroy(waterPaint); if (steamPaint != null) Destroy(steamPaint); }
}
