using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Graphics presets for weaker PCs (HIGH, MEDIUM, LOW), chosen with the GRAPHICS button (bottom left) or F10 and remembered.
/// A preset changes the render scale, the shadows (distance, cascades, resolution, soft edges) and how far trees and grass are drawn.
/// The project's URP asset is restored when the game ends (in the Editor), so the preset never changes the project settings.
/// </summary>
public class GraphicsQuality : MonoBehaviour
{
    private struct Preset
    {
        public string name; public float renderScale, shadowDistance; public int cascades, shadowRes; public bool softShadows;
        public float treeDraw, treeShadow, grassDraw;
    }

    private readonly Preset[] Presets =
    {
        new Preset { name = "HIGH",   renderScale = 1.00f, shadowDistance = 50f, cascades = 4, shadowRes = 2048, softShadows = true,  treeDraw = 130f, treeShadow = 62f, grassDraw = 48f },
        new Preset { name = "MEDIUM", renderScale = 0.90f, shadowDistance = 35f, cascades = 2, shadowRes = 1024, softShadows = false, treeDraw = 100f, treeShadow = 44f, grassDraw = 36f },
        new Preset { name = "LOW",    renderScale = 0.75f, shadowDistance = 22f, cascades = 1, shadowRes = 1024, softShadows = false, treeDraw = 70f,  treeShadow = 28f, grassDraw = 26f },
    };

    private const string Key = "Piggy.GraphicsPreset";
    private int current;
    private UniversalRenderPipelineAsset asset;
    private bool haveOriginals;
    private float origScale, origShadowDistance; private int origCascades;
    private int origRes;

    private void Start()
    {
        asset = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        current = Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, Presets.Length - 1);
        Apply(current);
    }

    private void Apply(int index)
    {
        current = index;
        PlayerPrefs.SetInt(Key, index);
        var p = Presets[index];
        if (asset != null)
        {
            if (!haveOriginals)
            {
                haveOriginals = true;
                origScale = asset.renderScale; origShadowDistance = asset.shadowDistance; origCascades = asset.shadowCascadeCount;
                origRes = asset.mainLightShadowmapResolution;
            }
            asset.renderScale = p.renderScale; asset.shadowDistance = p.shadowDistance; asset.shadowCascadeCount = p.cascades;
            asset.mainLightShadowmapResolution = p.shadowRes;
        }
        var forest = FindAnyObjectByType<ForestGenerator>();
        if (forest != null) { forest.TreeDrawDistance = p.treeDraw; forest.TreeShadowDistance = p.treeShadow; }
        var grass = FindAnyObjectByType<GrassField>();
        if (grass != null) grass.DrawDistance = p.grassDraw;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame) Apply((current + 1) % Presets.Length);
    }

    private void OnGUI()
    {
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -5;
        var rect = new Rect(52f * scale, Screen.height - 40f * scale, 150f * scale, 26f * scale);
        if (GUI.Button(rect, "GRAPHICS: " + Presets[current].name + "  (F10)")) Apply((current + 1) % Presets.Length);
    }

    private void OnDestroy()
    {
        if (asset == null || !haveOriginals) return;
        asset.renderScale = origScale; asset.shadowDistance = origShadowDistance; asset.shadowCascadeCount = origCascades;
        asset.mainLightShadowmapResolution = origRes;
    }
}
