using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Options panel, opened from the pause menu (Esc): three tabs.
/// GRAPHICS: the same HIGH / MEDIUM / LOW presets (GraphicsQuality).
/// CONTROLS: the list of controls for your role (ControlsReference).
/// GENERAL: master volume and mouse sensitivity (saved in GameSettings).
/// Added to the NetworkMenu object at run time.
/// </summary>
public class OptionsMenu : MonoBehaviour
{
    private bool visible;
    private int tab;
    private Vector2 scroll;
    private GUIStyle title, label, button, tabOn, tabOff, small;
    private GraphicsQuality graphics;

    public bool Visible => visible;
    public void Open() { visible = true; tab = 0; }

    private void Start() { GameSettings.ApplySaved(); }

    private void LateUpdate()
    {
        if (visible && Cursor.lockState == CursorLockMode.Locked) visible = false;   // Esc again went back to the game: close the panel too
    }

    private void OnGUI()
    {
        if (!visible) return;
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -300;
        if (title == null)
        {
            title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft };
            small = new GUIStyle(GUI.skin.label) { wordWrap = true };
            button = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
            tabOn = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold }; tabOn.normal = tabOn.active = tabOn.hover = GUI.skin.button.onNormal;
            tabOff = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        }
        int fs = Mathf.RoundToInt(18f * scale);
        title.fontSize = Mathf.RoundToInt(28f * scale); label.fontSize = fs; small.fontSize = fs; button.fontSize = fs; tabOn.fontSize = fs; tabOff.fontSize = fs;

        float w = Mathf.Min(Screen.width - 40f, 760f * scale), h = Mathf.Min(Screen.height - 60f, 560f * scale);
        var panel = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.92f); GUI.DrawTexture(panel, Texture2D.whiteTexture); GUI.color = Color.white;
        GUI.Box(panel, GUIContent.none);
        GUI.Label(new Rect(panel.x, panel.y + 10f * scale, w, 40f * scale), "OPTIONS", title);

        float pad = 24f * scale, tabY = panel.y + 60f * scale, tabH = 38f * scale, tabW = (w - pad * 2f - 20f * scale) / 3f;
        string[] names = { "GRAPHICS", "CONTROLS", "GENERAL" };
        for (int i = 0; i < 3; i++)
            if (GUI.Button(new Rect(panel.x + pad + i * (tabW + 10f * scale), tabY, tabW, tabH), names[i], i == tab ? tabOn : tabOff)) { tab = i; scroll = Vector2.zero; }

        var content = new Rect(panel.x + pad, tabY + tabH + 16f * scale, w - pad * 2f, h - (tabH + 60f * scale) - 70f * scale - 10f * scale);
        if (tab == 0) DrawGraphics(content, scale);
        else if (tab == 1) DrawControls(content, scale);
        else DrawGeneral(content, scale);

        if (GUI.Button(new Rect(panel.x + pad, panel.yMax - 54f * scale, 200f * scale, 40f * scale), "HOW TO PLAY", button)) { var intro = FindAnyObjectByType<IntroPopup>(); if (intro != null) intro.Open(); }
        if (GUI.Button(new Rect(panel.x + (w - 200f * scale) * 0.5f, panel.yMax - 54f * scale, 200f * scale, 40f * scale), "BACK", button)) visible = false;
    }

    private void DrawGraphics(Rect r, float scale)
    {
        if (graphics == null) graphics = GetComponent<GraphicsQuality>();
        GUI.Label(new Rect(r.x, r.y, r.width, 28f * scale), "Graphics quality:", label);
        if (graphics == null) { GUI.Label(new Rect(r.x, r.y + 40f * scale, r.width, 30f * scale), "Not available.", label); return; }
        float bw = (r.width - 20f * scale) / graphics.PresetCount;
        for (int i = 0; i < graphics.PresetCount; i++)
        {
            var rect = new Rect(r.x + i * (bw + 10f * scale), r.y + 44f * scale, bw, 48f * scale);
            if (GUI.Button(rect, graphics.PresetName(i), i == graphics.Current ? tabOn : tabOff)) graphics.SetPreset(i);
        }
        GUI.Label(new Rect(r.x, r.y + 110f * scale, r.width, 80f * scale), "HIGH: best looking. MEDIUM and LOW lower the resolution, the shadows and how far trees and grass are drawn, for weaker PCs.", small);
    }

    private void DrawControls(Rect r, float scale)
    {
        var nm = NetworkManager.Singleton; var po = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        var sections = ControlsReference.For(po != null ? po.gameObject : gameObject);   // in the main menu there is no player yet: the general list
        float lineH = 26f * scale, headH = 30f * scale, keyW = 190f * scale, contentH = 0f;
        foreach (var sec in sections) contentH += headH + sec.entries.Count * lineH + 8f * scale;
        scroll = GUI.BeginScrollView(r, scroll, new Rect(0f, 0f, r.width - 18f, contentH));
        float y = 0f;
        foreach (var sec in sections)
        {
            label.normal.textColor = new Color(1f, 0.85f, 0.4f); label.hover.textColor = label.active.textColor = label.normal.textColor; GUI.Label(new Rect(0f, y, r.width, headH), sec.title, label); y += headH;
            label.normal.textColor = Color.white; label.hover.textColor = label.active.textColor = label.normal.textColor;
            foreach (var e in sec.entries)
            {
                GUI.Label(new Rect(8f * scale, y, keyW, lineH), e.keys, label);
                GUI.Label(new Rect(keyW + 16f * scale, y, r.width - keyW - 40f * scale, lineH), e.action, label);
                y += lineH;
            }
            y += 8f * scale;
        }
        GUI.EndScrollView();
    }

    private void DrawGeneral(Rect r, float scale)
    {
        float y = r.y, rowH = 36f * scale, labelW = 220f * scale, valueW = 80f * scale;
        float volume = GameSettings.MasterVolume;
        GUI.Label(new Rect(r.x, y, labelW, rowH), "Master audio", label);
        float newVolume = GUI.HorizontalSlider(new Rect(r.x + labelW, y + 10f * scale, r.width - labelW - valueW - 10f * scale, 20f * scale), volume, 0f, 1f);
        GUI.Label(new Rect(r.xMax - valueW, y, valueW, rowH), Mathf.RoundToInt(newVolume * 100f) + "%", label);
        if (!Mathf.Approximately(newVolume, volume)) GameSettings.SetMasterVolume(newVolume);

        y += rowH + 18f * scale;
        float sens = GameSettings.MouseSensitivity;
        GUI.Label(new Rect(r.x, y, labelW, rowH), "Mouse sensitivity", label);
        float newSens = GUI.HorizontalSlider(new Rect(r.x + labelW, y + 10f * scale, r.width - labelW - valueW - 10f * scale, 20f * scale), sens, GameSettings.MouseMin, GameSettings.MouseMax);
        GUI.Label(new Rect(r.xMax - valueW, y, valueW, rowH), Mathf.RoundToInt(newSens * 100f) + "%", label);
        if (!Mathf.Approximately(newSens, sens)) GameSettings.SetMouseSensitivity(newSens);

        y += rowH + 18f * scale;
        if (GUI.Button(new Rect(r.x, y, 220f * scale, 38f * scale), "RESET", button)) { GameSettings.SetMasterVolume(1f); GameSettings.SetMouseSensitivity(1f); }
    }
}
