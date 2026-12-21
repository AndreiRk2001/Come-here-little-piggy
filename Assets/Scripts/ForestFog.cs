using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A band of real-feeling fog along the edge of the Forest Zone (the circle where the open arena ends and the forest
/// begins), a couple of metres thick. It is not a sheet and not a stack of sheets: the mesh is only the skin of the band,
/// and the shader (Piggy/ForestFogVolume) works out, for every pixel, how much fog the line of sight passes through and
/// makes it as opaque as that much fog would be (alpha = 1 - exp(-density x length)). So the middle of the band is solid,
/// the edges fade softly, looking along the band is thicker than looking across it, and walking into it feels like fog.
/// A slow, soft noise varies the thickness a little. It thins out towards the top and disappears completely at night.
///
/// Visual only: no colliders and no post-processing, so it never touches movement or the Forest Zone rules, and every
/// peer builds it locally.
/// </summary>
public class ForestFog : MonoBehaviour
{
    [Header("Where")]
    [Tooltip("The fog follows this zone's inner edge (the arena / forest border). Found automatically if empty.")]
    [SerializeField] private ForestZone zone;
    [Tooltip("Added to the zone's inner radius, to move the band in (-) or out (+).")]
    [SerializeField] private float radiusOffset = 0f;
    [Tooltip("The shader that draws the band. Found by name if empty.")]
    [SerializeField] private Shader fogShader;

    [Header("Shape")]
    [Tooltip("Width of the band in metres, centred on the border. The walls of the band are soft, so it LOOKS about 2/3 of this (3 = about two default cubes of visible fog).")]
    [SerializeField] private float thickness = 3f;
    [Tooltip("How soft the band's walls are: 0.05 = hard, 1 = the whole width fades (no visible edge).")]
    [SerializeField, Range(0.05f, 1f)] private float softEdge = 0.6f;
    [Tooltip("Height of the fog in metres.")]
    [SerializeField] private float height = 9f;
    [Tooltip("The fog is at full density up to this fraction of its height, then thins out to nothing at the top.")]
    [SerializeField, Range(0f, 1f)] private float solidFraction = 0.5f;

    [Header("Look")]
    [Tooltip("How thick the fog is per metre travelled through it (at the middle of the band). Higher = denser.")]
    [SerializeField, Range(0.1f, 4f)] private float density = 0.7f;
    [Tooltip("Overall opacity multiplier in daylight (1 = as dense as the density says).")]
    [SerializeField, Range(0.05f, 1f)] private float opacity = 1f;
    [SerializeField] private Color dayColor = new Color(0.82f, 0.87f, 0.92f);
    [Tooltip("How much the thickness varies with soft wisps (0 = perfectly even).")]
    [SerializeField, Range(0f, 1f)] private float wispiness = 0.5f;
    [SerializeField] private float wispScale = 0.07f;
    [SerializeField] private float driftSpeed = 0.015f;
    [Tooltip("The fog fades out as the light drops: fully visible above 'visibleAbove', gone below 'goneBelow'.")]
    [SerializeField, Range(0f, 1f)] private float visibleAbove = 0.75f;
    [SerializeField, Range(0f, 1f)] private float goneBelow = 0.4125f;
    [Tooltip("The fog stays until the last seconds of the day, then fades out over this long and is gone when the night begins.")]
    [SerializeField] private float fadeOutSeconds = 5f;
    [SerializeField] private int seed = 4242;

    private Material material;
    private GameObject band;
    private MeshRenderer meshRenderer;
    private Texture2D noise;
    private DayNightCycle cycle;

    public int LayerCount => band != null ? 1 : 0;
    public float InnerRadius => zone != null ? zone.InnerRadius + radiusOffset : 0f;
    public float Thickness => thickness;
    public float CurrentAlpha { get; private set; }

    private void OnEnable() => Build();
    private void OnDisable() => Cleanup();

    private void Build()
    {
        Cleanup();
        if (zone == null) zone = FindAnyObjectByType<ForestZone>();
        if (zone == null) return;
        if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();

        var shader = fogShader != null ? fogShader : Shader.Find("Piggy/ForestFogVolume");
        if (shader == null) { Debug.LogWarning("ForestFog: shader Piggy/ForestFogVolume not found."); return; }

        float middle = Mathf.Max(2f, zone.InnerRadius + radiusOffset);
        float inner = Mathf.Max(0.5f, middle - thickness * 0.5f), outer = middle + thickness * 0.5f;

        noise = MakeNoiseTexture();
        band = new GameObject("ForestFogBand") { hideFlags = HideFlags.DontSave };
        band.transform.SetParent(transform, false);
        band.AddComponent<MeshFilter>().sharedMesh = MakeScreenQuad();     // no fog geometry: one quad that covers the screen
        meshRenderer = band.AddComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        material = new Material(shader) { hideFlags = HideFlags.DontSave };
        material.SetTexture("_NoiseTex", noise);
        material.SetFloat("_Density", density);
        material.SetFloat("_Edge", softEdge);
        material.SetFloat("_NoiseAmount", wispiness);
        material.SetFloat("_NoiseScale", wispScale);
        material.SetFloat("_NoiseSpeed", driftSpeed);
        material.SetVector("_Center", new Vector4(zone.Center.x, zone.Center.y, 0f, 0f));
        material.SetVector("_Radii", new Vector4(inner, outer, height, height * solidFraction));
        meshRenderer.sharedMaterial = material;
        Apply(1f);
    }

    private void Cleanup()
    {
        if (band != null) { var mf = band.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh); Destroy(band); }
        if (material != null) Destroy(material);
        if (noise != null) Destroy(noise);
        band = null; material = null; noise = null; meshRenderer = null;
    }

    private void Update()
    {
        if (material == null) return;
        Apply(cycle != null ? cycle.DaylightIgnoringSunset : 1f);
    }

    /// <summary>Colour and visibility from the light: dense by day, gone at night.</summary>
    private void Apply(float daylight)
    {
        float t = Mathf.Clamp01((daylight - goneBelow) / Mathf.Max(0.01f, visibleAbove - goneBelow));
        float eve = 1f;
        if (cycle != null && cycle.IsReady && cycle.Phase == CyclePhase.Day) { float x = Mathf.Clamp01(cycle.Remaining / Mathf.Max(0.01f, fadeOutSeconds)); eve = x * x * (3f - 2f * x); }
        CurrentAlpha = opacity * (t * t * (3f - 2f * t)) * eve;
        material.SetColor("_FogColor", dayColor);
        material.SetFloat("_Opacity", CurrentAlpha);
        bool visible = CurrentAlpha > 0.004f;
        if (meshRenderer.enabled != visible) meshRenderer.enabled = visible;   // nothing is drawn at night
    }

    /// <summary>A quad that covers the whole screen (the shader places it in clip space). Huge bounds so it is never culled.</summary>
    private Mesh MakeScreenQuad()
    {
        var mesh = new Mesh { name = "ForestFogScreenQuad", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(1f, 1f, 0f) });
        mesh.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
        return mesh;
    }

    /// <summary>A small soft noise that tiles in both directions (two scales, edges cross-faded).</summary>
    private Texture2D MakeNoiseTexture()
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        var rng = new System.Random(seed); float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
        float P(float x, float y) => Mathf.PerlinNoise(ox + x, oy + y);
        float Tile(float u, float v, float scale)
        {
            float n00 = P(u * scale, v * scale), n10 = P((u - 1f) * scale, v * scale), n01 = P(u * scale, (v - 1f) * scale), n11 = P((u - 1f) * scale, (v - 1f) * scale);
            return Mathf.Lerp(Mathf.Lerp(n00, n10, u), Mathf.Lerp(n01, n11, u), v);
        }
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float u = x / (float)n, v = y / (float)n;
            float value = Mathf.Clamp01(Tile(u, v, 3f) * 0.65f + Tile(u, v, 8f) * 0.35f);
            byte b = (byte)Mathf.RoundToInt(value * 255f);
            px[y * n + x] = new Color32(b, b, b, 255);
        }
        tex.SetPixels32(px); tex.Apply(false, true);
        return tex;
    }
}
