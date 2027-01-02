using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Options screen, opened from the main menu and from the pause menu (Esc): three posters in the notice-board style, all visible at once.
/// GRAPHICS: the HIGH / MEDIUM / LOW presets (GraphicsQuality) as the stone, wood and straw house; the chosen one has a red ring.
/// GENERAL: master volume and mouse speed (an apple and a pig's head on a rope), resolution, full screen / windowed (saved in GameSettings).
/// CONTROLS: the list of controls for your role (ControlsReference). The poster stays where it is and the list scrolls inside it (mouse wheel, or the apple on the
/// rope at its right), so any number of controls fits; the rope is only there when the list is too long.
/// Pictures: Resources/MenuOptions (the posters, 1600 x 904) and MenuOptionBits (notes, rings, apple, pig, arrow). Added to the NetworkMenu object at run time.
/// </summary>
public class OptionsMenu : MonoBehaviour
{
    private bool visible;
    private Texture2D posters, bits;
    private GraphicsQuality graphics;
    private readonly MenuSheet sheet = new MenuSheet();
    private float controlsScroll, resolutionScroll;   // in sheet units
    private readonly System.Collections.Generic.List<Vector2Int> resolutions = new System.Collections.Generic.List<Vector2Int>();
    private int resIndex; private bool fullscreenChoice = true;
    private bool resOpen;
    private float graphicsRingAt = -9f, windowRingAt = -9f;   // when something was picked: its ring is drawn round it by hand
    private const float RingSeconds = 0.45f;

    /// <summary>The sizes this screen offers (each width x height once, smallest first); the current one is chosen from the saved setting or the current window.</summary>
    private void FillResolutions()
    {
        if (resolutions.Count > 0) return;
        foreach (var res in Screen.resolutions)
        {
            var size = new Vector2Int(res.width, res.height);
            if (size.x >= 640 && !resolutions.Contains(size)) resolutions.Add(size);
        }
        resolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        var wanted = GameSettings.HasSavedResolution ? new Vector2Int(GameSettings.SavedWidth, GameSettings.SavedHeight) : new Vector2Int(Screen.width, Screen.height);
        if (resolutions.Count == 0) resolutions.Add(wanted);
        int best = 0; long bestDistance = long.MaxValue;
        for (int i = 0; i < resolutions.Count; i++) { long d = (long)(resolutions[i].x - wanted.x) * (resolutions[i].x - wanted.x) + (long)(resolutions[i].y - wanted.y) * (resolutions[i].y - wanted.y); if (d < bestDistance) { bestDistance = d; best = i; } }
        resIndex = best; fullscreenChoice = GameSettings.Fullscreen;
    }

    private void ApplyDisplay()
    {
        if (resolutions.Count == 0) return;
        var size = resolutions[Mathf.Clamp(resIndex, 0, resolutions.Count - 1)];
        GameSettings.SetDisplay(size.x, size.y, fullscreenChoice);
    }

    public bool Visible => visible;
    public void Open() { visible = true; resOpen = false; controlsScroll = 0f; }

    private void Start() { GameSettings.ApplySaved(); }
    private void OnDestroy() { sheet.Release(); }

    private void LateUpdate()
    {
        if (visible && Cursor.lockState == CursorLockMode.Locked) visible = false;   // Esc again went back to the game: close the panel too
    }

    // ------------------------------------------------------------------ drawing helpers (everything in units of the 1600 x 900 sheet)

    private static readonly Vector2 PostersSize = new Vector2(1600f, 904f), BitsSize = new Vector2(1000f, 368f);
    private static readonly Rect HowToPlay = new Rect(0f, 0f, 430f, 150f), Reset = new Rect(430f, 0f, 265f, 150f), Back = new Rect(697f, 0f, 303f, 150f),
        BigRing = new Rect(30f, 165f, 440f, 180f), SmallRing = new Rect(514f, 158f, 232f, 74f), Apple = new Rect(788f, 160f, 84f, 82f), Pig = new Rect(900f, 150f, 90f, 105f),
        Arrow = new Rect(510f, 274f, 40f, 34f), Rope = new Rect(601f, 351.5f, 398f, 17f);
    private static readonly Color Paper = new Color(0.97f, 0.92f, 0.79f, 1f);

    private void Bit(Rect from, float x, float y, float size = 1f, float degrees = 0f) => sheet.Piece(bits, BitsSize, from, sheet.At(x, y), size, degrees);
    private Rect Box(float x, float y, float w, float h) { var p = sheet.At(x, y); return new Rect(p.x, p.y, w * sheet.Scale, h * sheet.Scale); }
    private static void Fill(Rect r, Color c, float radius = 0f) => GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c * GUI.color, 0f, radius);

    /// <summary>The red ring around what is chosen; right after a click it is drawn from its start to its end.</summary>
    private void Ring(Rect ring, float x, float y, float rx, float ry, float pickedAt)
    {
        float t = (Time.unscaledTime - pickedAt) / RingSeconds;
        if (t >= 1f) Bit(ring, x, y); else sheet.DrawnRing(x, y, rx, ry, 1f - (1f - t) * (1f - t));   // fast at first, slower at the end
    }

    /// <summary>A click inside the rectangle (used up, so nothing else gets it).</summary>
    private static bool Clicked(Rect r)
    {
        var e = Event.current;
        if (!GUI.enabled || e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition)) return false;
        e.Use(); return true;
    }

    /// <summary>Dragging along a line (the rope of a slider or of a scroll bar): value 0..1. "line" is where the middle of the knob can go.</summary>
    private static float Drag(Rect line, float grab, float value, bool vertical)
    {
        int id = GUIUtility.GetControlID(FocusType.Passive); var e = Event.current;
        var reach = new Rect(line.x - grab, line.y - grab, line.width + grab * 2f, line.height + grab * 2f);
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown: if (!GUI.enabled || e.button != 0 || !reach.Contains(e.mousePosition)) return value; GUIUtility.hotControl = id; break;
            case EventType.MouseDrag: if (GUIUtility.hotControl != id) return value; break;
            case EventType.MouseUp: if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); } return value;
            default: return value;
        }
        e.Use();
        return Mathf.Clamp01(vertical ? (e.mousePosition.y - line.y) / line.height : (e.mousePosition.x - line.x) / line.width);
    }

    /// <summary>The scrolling of a list: the mouse wheel over it, and an apple on a rope at its right. Returns false (and no rope) when everything fits.</summary>
    private bool Scroll(Rect view, float contentHeight, ref float offset)
    {
        float most = contentHeight - view.height;
        if (most <= 0.5f) { offset = 0f; return false; }
        var e = Event.current;
        if (GUI.enabled && e.type == EventType.ScrollWheel && Box(view.x, view.y, view.width, view.height).Contains(e.mousePosition)) { offset += e.delta.y * 16f; e.Use(); }
        float x = view.xMax - 12f, top = view.y + 20f, length = view.height - 40f;
        offset = Mathf.Clamp(Drag(Box(x, top, 0f, length), 20f * sheet.Scale, Mathf.Clamp01(offset / most), true) * most, 0f, most);
        sheet.Piece(posters, PostersSize, Rope, sheet.At(x, view.y + view.height * 0.5f), view.height / Rope.width, 90f);
        Bit(Apple, x, top + offset / most * length, 0.5f);
        return true;
    }

    // ------------------------------------------------------------------ the screen

    private void OnGUI()
    {
        GUI.depth = -300;
        if (!visible) return;
        if (posters == null) posters = Resources.Load<Texture2D>("MenuOptions");
        if (bits == null) bits = Resources.Load<Texture2D>("MenuOptionBits");
        sheet.Fit();
        var nm = NetworkManager.Singleton;
        if (nm != null && (nm.IsClient || nm.IsServer)) Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.7f));   // in a match: the posters hang over the darkened game; in the main menu the board is already there
        sheet.Layer(posters);

        GUI.enabled = !resOpen;   // while the list of resolutions is open nothing else reacts
        DrawGraphics();
        DrawControls(nm);
        if (sheet.Note(bits, BitsSize, HowToPlay, 470f, 828f, 380f, 100f)) { var intro = FindAnyObjectByType<IntroPopup>(); if (intro != null) intro.Open(); }
        if (sheet.Note(bits, BitsSize, Reset, 800f, 828f, 230f, 100f)) { GameSettings.SetMasterVolume(1f); GameSettings.SetMouseSensitivity(1f); }
        if (sheet.Note(bits, BitsSize, Back, 1120f, 828f, 270f, 100f)) visible = false;
        DrawGeneral();
        GUI.enabled = true;
        if (resOpen) DrawResolutionList();
    }

    private void DrawGraphics()
    {
        if (graphics == null) graphics = GetComponent<GraphicsQuality>();
        if (graphics == null) return;
        for (int i = 0; i < graphics.PresetCount; i++)
        {
            int row = graphics.PresetName(i) == "LOW" ? 0 : graphics.PresetName(i) == "MEDIUM" ? 1 : 2;   // where that house is on the poster
            float y = 340f + 170f * row;
            if (i == graphics.Current) Ring(BigRing, 285f, y + 13f, 208f, 80f, graphicsRingAt);
            if (Clicked(sheet.Area(285f, y, 420f, 160f))) { graphics.SetPreset(i); graphicsRingAt = Time.unscaledTime; }
        }
    }

    private void DrawControls(NetworkManager nm)
    {
        var player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        var sections = ControlsReference.For(player != null ? player.gameObject : gameObject);   // in the main menu there is no player yet: the general list
        var view = new Rect(1108f, 262f, 418f, 478f);
        const float KeyW = 132f, ActionX = 146f, ActionW = 232f, TitleH = 40f, KeySize = 19f, ActionSize = 21f, Gap = 12f;
        float s = sheet.Scale;
        float RowHeight(ControlsReference.Entry entry)
        {
            float key = sheet.Style(KeySize, MenuSheet.Ink, TextAnchor.MiddleCenter).CalcHeight(new GUIContent(entry.keys), (KeyW - 12f) * s) / s + 10f;
            float action = sheet.Style(ActionSize, MenuSheet.Ink, TextAnchor.MiddleLeft).CalcHeight(new GUIContent(entry.action), ActionW * s) / s;
            return Mathf.Max(34f, key, action);
        }
        float total = 0f;
        foreach (var section in sections) { total += TitleH + 8f; foreach (var entry in section.entries) total += RowHeight(entry) + Gap; }
        Scroll(view, total, ref controlsScroll);

        GUI.BeginGroup(Box(view.x, view.y, view.width - 28f, view.height));
        float y = -controlsScroll;
        foreach (var section in sections)
        {
            GUI.Label(new Rect(0f, y * s, 380f * s, TitleH * s), section.title, sheet.Style(25f, MenuSheet.Red, TextAnchor.MiddleLeft)); y += TitleH;
            foreach (var entry in section.entries)
            {
                float h = RowHeight(entry);
                if (y + h > 0f && y < view.height)
                {
                    var cap = new Rect(0f, y * s, KeyW * s, h * s);   // a key: a light cap on a dark edge
                    Fill(new Rect(cap.x, cap.y, cap.width, cap.height + 4f * s), MenuSheet.Ink, 7f * s);
                    Fill(new Rect(cap.x + 3f * s, cap.y + 2f * s, cap.width - 6f * s, cap.height - 4f * s), Paper, 5f * s);
                    GUI.Label(new Rect(6f * s, cap.y, cap.width - 12f * s, cap.height), entry.keys, sheet.Style(KeySize, MenuSheet.Ink, TextAnchor.MiddleCenter));
                    GUI.Label(new Rect(ActionX * s, cap.y, ActionW * s, cap.height), entry.action, sheet.Style(ActionSize, MenuSheet.Ink, TextAnchor.MiddleLeft));
                }
                y += h + Gap;
            }
            y += 8f;
        }
        GUI.EndGroup();
    }

    private static readonly Rect ResolutionBox = new Rect(600f, 573f, 400f, 52f);

    private void DrawGeneral()
    {
        float volume = GameSettings.MasterVolume, newVolume = Slider(360f, volume, Apple, 0.85f);
        if (!Mathf.Approximately(newVolume, volume)) GameSettings.SetMasterVolume(newVolume);
        GUI.Label(Box(900f, 284f, 100f, 40f), Mathf.RoundToInt(newVolume * 100f) + "%", sheet.Style(28f, MenuSheet.Ink, TextAnchor.MiddleRight));

        float speed = GameSettings.MouseSensitivity, at = Mathf.InverseLerp(GameSettings.MouseMin, GameSettings.MouseMax, speed), newAt = Slider(479f, at, Pig, 0.72f);
        if (!Mathf.Approximately(newAt, at)) { speed = Mathf.Lerp(GameSettings.MouseMin, GameSettings.MouseMax, newAt); GameSettings.SetMouseSensitivity(speed); }
        GUI.Label(Box(900f, 402f, 100f, 40f), Mathf.RoundToInt(speed * 100f) + "%", sheet.Style(28f, MenuSheet.Ink, TextAnchor.MiddleRight));

        // the resolution (the list opens under the box; the window changes ONLY when you pick one) and full screen / windowed
        FillResolutions();
        var current = resolutions[Mathf.Clamp(resIndex, 0, resolutions.Count - 1)]; var box = ResolutionBox;
        GUI.Label(Box(box.x, box.y, box.width - 40f, box.height), current.x + " x " + current.y, sheet.Style(28f, MenuSheet.Ink, TextAnchor.MiddleCenter));
        Bit(Arrow, 972f, 599f, 1f, resOpen ? 180f : 0f);
        if (Clicked(Box(box.x, box.y, box.width, box.height))) { resOpen = true; resolutionScroll = Mathf.Max(0f, (resolutions.Count - 1 - resIndex - 2) * ItemH); }

        Ring(SmallRing, fullscreenChoice ? 695f : 912f, 684f, 104f, 26f, windowRingAt);
        if (Clicked(sheet.Area(695f, 684f, 205f, 54f))) { fullscreenChoice = true; ApplyDisplay(); windowRingAt = Time.unscaledTime; }
        if (Clicked(sheet.Area(912f, 684f, 205f, 54f))) { fullscreenChoice = false; ApplyDisplay(); windowRingAt = Time.unscaledTime; }
        if (Application.isEditor) GUI.Label(Box(600f, 718f, 400f, 30f), "(Editor: only saved, the built game changes)", sheet.Style(15f, MenuSheet.Ink, TextAnchor.MiddleCenter));
    }

    /// <summary>A knob on a rope of the GENERAL poster.</summary>
    private float Slider(float y, float value, Rect knob, float size)
    {
        value = Drag(Box(622f, y, 356f, 0f), 26f * sheet.Scale, value, false);
        Bit(knob, 622f + 356f * value, y - 3f, size);
        return value;
    }

    private const float ItemH = 44f;

    private void DrawResolutionList()
    {
        int shown = Mathf.Min(resolutions.Count, 5);
        var view = new Rect(ResolutionBox.x, ResolutionBox.yMax + 2f, ResolutionBox.width, shown * ItemH);
        var area = Box(view.x, view.y, view.width, view.height); float edge = 4f * sheet.Scale;
        Fill(new Rect(area.x, area.y, area.width, area.height + edge), MenuSheet.Ink);
        Fill(new Rect(area.x + edge, area.y, area.width - edge * 2f, area.height), Paper);
        bool scrolls = Scroll(view, resolutions.Count * ItemH, ref resolutionScroll);
        var e = Event.current; bool inside = area.Contains(e.mousePosition);

        var list = Box(view.x + 4f, view.y, view.width - (scrolls ? 36f : 8f), view.height);
        GUI.BeginGroup(list);
        for (int n = 0; n < resolutions.Count; n++)
        {
            int i = resolutions.Count - 1 - n;   // the biggest first
            var item = new Rect(0f, (n * ItemH - resolutionScroll) * sheet.Scale, list.width, ItemH * sheet.Scale);
            if (item.yMax <= 0f || item.y >= list.height) continue;
            if (inside && item.Contains(e.mousePosition)) Fill(item, new Color(0.23f, 0.11f, 0.06f, 0.14f));
            GUI.Label(item, resolutions[i].x + " x " + resolutions[i].y, sheet.Style(26f, i == resIndex ? MenuSheet.Red : MenuSheet.Ink, TextAnchor.MiddleCenter));
            if (inside && Clicked(item)) { resIndex = i; ApplyDisplay(); resOpen = false; }
        }
        GUI.EndGroup();
        if (e.type == EventType.MouseDown && !inside) { resOpen = false; e.Use(); }   // a click anywhere else closes the list
    }
}
