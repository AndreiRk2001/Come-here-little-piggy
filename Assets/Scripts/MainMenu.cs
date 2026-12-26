using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The main menu, shown while nobody is connected (before a game and after leaving one): the title and three big buttons.
///  Play    -> a second panel: Host (a Relay session, you get a join code) or Join (type a code).
///  Options -> the same Options panel as in the Esc menu (Graphics, Controls, General).
///  Exit    -> "Are you sure?" with Yes and No.
/// Drawn by NetworkMenu.OnGUI (IMGUI like the rest of the UI). The connecting itself stays in NetworkMenu.
/// </summary>
public class MainMenu : MonoBehaviour
{
    private enum Page { Main, Play, Options, ConfirmExit }
    private Page page = Page.Main;
    private string code = "";
    private GUIStyle title, label, button, small;
    private OptionsMenu options;

    private static readonly Color Paper = new Color(0.97f, 0.97f, 0.95f, 1f);
    private static readonly Color Ink = new Color(0.05f, 0.05f, 0.05f, 1f);

    /// <summary>Back to the first page (after a game, or when the menu appears again).</summary>
    public void ResetToMain() { page = Page.Main; }

    private void WhiteLabel(Rect r, string text, GUIStyle style)
    {
        var old = style.normal.textColor;
        style.normal.textColor = style.hover.textColor = style.active.textColor = new Color(0f, 0f, 0f, 0.85f); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);   // the hover colour is the same: nothing changes under the mouse
        style.normal.textColor = style.hover.textColor = style.active.textColor = Color.white; GUI.Label(r, text, style);
        style.normal.textColor = style.hover.textColor = style.active.textColor = old;
    }

    private bool Btn(Rect r, string text, float scale)
    {
        var e = Event.current; bool over = r.Contains(e.mousePosition);
        if (e.type == EventType.Repaint)
        {
            float b = 5f * scale;
            GUI.color = Ink; GUI.DrawTexture(r, Texture2D.whiteTexture);                                    // the thick black frame
            GUI.color = over ? new Color(0.86f, 0.86f, 0.84f) : Color.white; GUI.DrawTexture(new Rect(r.x + b, r.y + b, r.width - 2f * b, r.height - 2f * b), Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(r, text, button);
        }
        if (e.type == EventType.MouseUp && e.button == 0 && over) { e.Use(); return true; }
        return false;
    }

    // ---------------------------------------------------------------- the title: chunky letters, white with a thick red outline

    private static readonly Color Red = new Color(0.86f, 0.1f, 0.12f, 1f);
    private static readonly Color Pink = new Color(1f, 0.68f, 0.78f, 1f);
    private static readonly Color DeepPink = new Color(0.85f, 0.38f, 0.5f, 1f);
    private Font titleFont;
    private GUIStyle titleStyle;
    private Texture2D disc;
    private Texture2D background;
    private Texture2D pigA, pigB;   // two pig portraits (cut-outs) in the corners

    private void EnsureTitleAssets()
    {
        if (titleFont == null) titleFont = Font.CreateDynamicFontFromOSFont(new[] { "Comic Sans MS", "Segoe Print", "Arial Rounded MT Bold", "Arial" }, 64);
        if (titleStyle == null) titleStyle = new GUIStyle(GUI.skin.label) { font = titleFont, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, wordWrap = false, clipping = TextClipping.Overflow };
        if (disc == null)
        {
            disc = new Texture2D(64, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31f;
                disc.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 18f)));   // a round disc with a crisp, slightly soft edge
            }
            disc.Apply();
        }
        if (background == null) background = Resources.Load<Texture2D>("MenuBackground");
        if (pigA == null) pigA = Resources.Load<Texture2D>("MenuPigA");
        if (pigB == null) pigB = Resources.Load<Texture2D>("MenuPigB");
    }

    private void OnDestroy() { if (disc != null) Destroy(disc); }

    /// <summary>A filled ellipse, centred at c, with radii rx and ry, turned by "degrees", with a red outline of "outline" pixels.</summary>
    private void Blob(Vector2 c, float rx, float ry, float degrees, Color fill, float outline, float grow = 0f)
    {
        rx += grow; ry += grow;   // "grow" makes the whole shape bigger (used for the outline-only pass of the ears)
        var saved = GUI.matrix; GUIUtility.RotateAroundPivot(degrees, c);
        if (outline > 0f) { GUI.color = Red; GUI.DrawTexture(new Rect(c.x - rx - outline, c.y - ry - outline, 2f * (rx + outline), 2f * (ry + outline)), disc); }
        GUI.color = fill; GUI.DrawTexture(new Rect(c.x - rx, c.y - ry, 2f * rx, 2f * ry), disc);
        GUI.color = Color.white; GUI.matrix = saved;
    }

    private void OutlinedText(Rect r, string text, float thickness)
    {
        titleStyle.normal.textColor = Red; titleStyle.hover.textColor = Red;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f;
            GUI.Label(new Rect(r.x + Mathf.Cos(a) * thickness, r.y + Mathf.Sin(a) * thickness, r.width, r.height), text, titleStyle);
        }
        titleStyle.normal.textColor = Color.white; titleStyle.hover.textColor = Color.white;
        GUI.Label(r, text, titleStyle);
    }

    /// <summary>Left edge and width of the letter at "index" of the text drawn in rect r.</summary>
    private Vector2 LetterSpan(Rect r, string text, int index)
    {
        var content = new GUIContent(text);
        float x0 = titleStyle.GetCursorPixelPosition(r, content, index).x, x1 = titleStyle.GetCursorPixelPosition(r, content, index + 1).x;
        return new Vector2(x0, Mathf.Max(8f, x1 - x0));
    }

    private void OutlineOnly(Rect r, string text, float thickness)
    {
        titleStyle.normal.textColor = Red; titleStyle.hover.textColor = Red;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f;
            GUI.Label(new Rect(r.x + Mathf.Cos(a) * thickness, r.y + Mathf.Sin(a) * thickness, r.width, r.height), text, titleStyle);
        }
        titleStyle.normal.textColor = Color.white; titleStyle.hover.textColor = Color.white;
    }

    private void FillOnly(Rect r, string text) { titleStyle.normal.textColor = Color.white; titleStyle.hover.textColor = Color.white; GUI.Label(r, text, titleStyle); }

    private static readonly Color Wolf = new Color(0.34f, 0.34f, 0.37f);

    private void DrawTitle(float cx, float top, float scale)
    {
        EnsureTitleAssets();
        int size = Mathf.RoundToInt(112f * scale); titleStyle.fontSize = size;
        float o = Mathf.Max(4f, 6.5f * scale);   // outline thickness (chunky, like the reference)
        string l1 = "Come here", l2 = "little piggy";
        float lh = size * 1.18f;
        float w1 = titleStyle.CalcSize(new GUIContent(l1)).x, w2 = titleStyle.CalcSize(new GUIContent(l2)).x;
        // the whole title is centred; the first line sits a little to the left, the second a little to the right
        var r1 = new Rect(cx - w1 * 0.5f - 80f * scale, top, w1 + 40f * scale, lh);
        var r2 = new Rect(cx - w2 * 0.5f + 90f * scale, top + lh * 1.05f, w2 + 40f * scale, lh);
        float cap = size * 0.78f;                                          // roughly the height of a capital letter
        float base1 = r1.y + size * 1.02f, base2 = r2.y + size * 1.02f;    // baselines

        // ---- the first line: letters, then the small extras (they are separate: a snout in an e, a curly tail by the C)
        OutlinedText(r1, l1, o);
        var c = LetterSpan(r1, l1, 0);
        Curl(new Vector2(c.x + c.y * 0.12f, base1 + cap * 0.1f), -1f, cap, o);   // at the lower LEFT of the C, hanging outside it
        for (int idx = 6; idx <= 8; idx += 2)   // each e of "here": a little pig snout in the space inside the e
        {
            var e = LetterSpan(r1, l1, idx); var ec = new Vector2(e.x + e.y * 0.5f, base1 - cap * 0.3f);
            Blob(ec, cap * 0.15f, cap * 0.11f, 0f, Pink, o * 0.3f);
            Blob(ec + new Vector2(-cap * 0.045f, 0f), cap * 0.026f, cap * 0.04f, 0f, DeepPink, 0f);
            Blob(ec + new Vector2(cap * 0.045f, 0f), cap * 0.026f, cap * 0.04f, 0f, DeepPink, 0f);
        }

        // ---- the second line. The ears of the l and the tail of the y are PART of their letters: one red outline round letter plus
        // extra, so every outline is drawn first and every fill after it (the fill of the extra covers the outline where it joins the letter).
        var l = LetterSpan(r2, l2, 0);
        var y = LetterSpan(r2, l2, 11);
        Vector2[] ears = { new Vector2(l.x + l.y * 0.30f, base2 - cap * 1.0f), new Vector2(l.x + l.y * 0.70f, base2 - cap * 1.0f) };   // sitting right on top of the l
        float[] earTilt = { -14f, 14f };
        Vector2 t0 = new Vector2(y.x + y.y * 0.45f, base2 + cap * 0.30f), t1 = new Vector2(y.x + y.y * 0.55f, base2 + cap * 1.55f), t2 = new Vector2(y.x - cap * 0.6f, base2 + cap * 1.7f), t3 = new Vector2(y.x - cap * 1.5f, base2 + cap * 1.3f);   // starts inside the end of the y's stem

        OutlineOnly(r2, l2, o);
        for (int k = 0; k < 2; k++) Blob(ears[k], cap * 0.1f, cap * 0.2f, earTilt[k], Red, 0f, o * 0.8f);
        for (int i = 0; i <= 40; i++) { var pt = TailPoint(i / 40f, t0, t1, t2, t3); float rr = TailRadius(i / 40f, cap); Blob(pt, rr + o * 0.6f, rr + o * 0.6f, 0f, Red, 0f); }

        FillOnly(r2, l2);
        titleStyle.normal.textColor = Wolf; titleStyle.hover.textColor = Wolf;
        GUI.Label(new Rect(y.x, r2.y, y.y + 60f * scale, r2.height), "y", titleStyle);   // the same y again, in grey, on top of the white one
        titleStyle.normal.textColor = Color.white; titleStyle.hover.textColor = Color.white;
        for (int i = 0; i <= 40; i++) { float t = i / 40f; Blob(TailPoint(t, t0, t1, t2, t3), TailRadius(t, cap), TailRadius(t, cap), 0f, t > 0.88f ? Color.white : Wolf, 0f); }   // the tail, grey, with a white tip
        for (int k = 0; k < 2; k++)
        {
            Blob(ears[k], cap * 0.1f, cap * 0.2f, earTilt[k], Pink, 0f);
            Blob(ears[k] + new Vector2(0f, -cap * 0.02f), cap * 0.045f, cap * 0.12f, earTilt[k], DeepPink, 0f);
        }
    }

    private static Vector2 TailPoint(float t, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3) { float u = 1f - t; return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3; }
    private static float TailRadius(float t, float cap) => cap * (0.09f + 0.045f * Mathf.Sin(t * Mathf.PI));   // thick, a little fatter in the middle

    /// <summary>A curly pig tail: a spiral of pink dots with a red outline, growing from "start" towards "dir" (+1 right, -1 left).</summary>
    private void Curl(Vector2 start, float dir, float cap, float o)
    {
        // a spring: thin line, turns well apart from each other (the coils do not touch)
        const int dots = 70;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < dots; i++)
            {
                float t = i / (dots - 1f), ang = t * Mathf.PI * 4.2f, rad = cap * (0.03f + 0.2f * t);
                var p = start + new Vector2(dir * (cap * 0.12f * t + Mathf.Sin(ang) * rad), -Mathf.Cos(ang) * rad * 0.9f - cap * 0.1f * t);
                float rr = cap * 0.028f;
                if (pass == 0) Blob(p, rr + o * 0.4f, rr + o * 0.4f, 0f, Red, 0f); else Blob(p, rr, rr, 0f, Pink, 0f);
            }
    }

    /// <summary>Called from NetworkMenu.OnGUI when nobody is connected.</summary>
    public void Draw(NetworkMenu net, NetworkManager nm)
    {
        if (options == null) options = GetComponent<OptionsMenu>();
        float scale = Mathf.Clamp(Screen.height / 900f, 0.8f, 2f);
        if (title == null)
        {
            title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft };
            label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            button = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            foreach (var st in new[] { title, label, button, small }) { st.normal.textColor = Ink; st.hover.textColor = Ink; st.active.textColor = Ink; }
        }
        title.fontSize = Mathf.RoundToInt(70f * scale); label.fontSize = Mathf.RoundToInt(26f * scale); button.fontSize = Mathf.RoundToInt(32f * scale); small.fontSize = Mathf.RoundToInt(20f * scale);

        EnsureTitleAssets();
        GUI.color = Paper; GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
        if (background != null) GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), background, ScaleMode.ScaleAndCrop);   // a screenshot from the game
        GUI.color = new Color(0f, 0f, 0f, 0.12f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
        if (page != Page.Options)   // the two pigs: one in the top right corner, one in the bottom left corner
        {
            float sa = Screen.height * 0.42f, sb = Screen.height * 0.40f;
            if (pigA != null) GUI.DrawTexture(new Rect(Screen.width - sa, 0f, sa, sa), pigA, ScaleMode.ScaleToFit, true);
            if (pigB != null) GUI.DrawTexture(new Rect(0f, Screen.height - sb, sb, sb), pigB, ScaleMode.ScaleToFit, true);
        }

        float cx = Screen.width * 0.5f, bw = 340f * scale, bh = 70f * scale, gap = 20f * scale;
        if (page != Page.Options) DrawTitle(cx, Screen.height * 0.03f, scale);   // the Options panel has the screen to itself
        float y = Screen.height * 0.51f;

        switch (page)
        {
            case Page.Main:
                if (Btn(new Rect(cx - bw * 0.5f, y, bw, bh), "Play", scale)) { page = Page.Play; code = ""; }
                if (Btn(new Rect(cx - bw * 0.5f, y + bh + gap, bw, bh), "Options", scale)) { page = Page.Options; if (options != null) options.Open(); }
                if (Btn(new Rect(cx - bw * 0.5f, y + 2f * (bh + gap), bw, bh), "Exit", scale)) page = Page.ConfirmExit;
                break;

            case Page.Play:
                if (net.IsBusy) { WhiteLabel(new Rect(cx - 300f * scale, y, 600f * scale, bh), "Connecting...", label); break; }
                if (Btn(new Rect(cx - bw * 0.5f, y, bw, bh), "Host", scale)) net.StartHostOnline();
                WhiteLabel(new Rect(cx - bw * 0.5f, y + bh + gap * 0.6f, bw, 36f * scale), "or join with a code", label);
                float fy = y + bh + gap * 0.6f + 42f * scale;
                var codeRect = new Rect(cx - bw * 0.5f, fy, bw * 0.5f - 6f * scale, bh * 0.8f);
                GUI.color = Ink; GUI.DrawTexture(codeRect, Texture2D.whiteTexture); GUI.color = Color.white; GUI.DrawTexture(new Rect(codeRect.x + 5f * scale, codeRect.y + 5f * scale, codeRect.width - 10f * scale, codeRect.height - 10f * scale), Texture2D.whiteTexture);
                var field = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(30f * scale), fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };   // no skin: no dark background of its own
                field.normal.textColor = field.hover.textColor = field.focused.textColor = field.active.textColor = Ink;
                var cursorBefore = GUI.skin.settings.cursorColor; GUI.skin.settings.cursorColor = Ink;   // the caret is black on the white box
                code = GUI.TextField(codeRect, code ?? "", 6, field).ToUpperInvariant();
                GUI.skin.settings.cursorColor = cursorBefore;
                if (Btn(new Rect(cx + 6f * scale, fy, bw * 0.5f - 6f * scale, bh * 0.8f), "Join", scale)) net.StartJoinOnline(code);
                float by = fy + bh * 0.8f + gap;
#if UNITY_EDITOR
                WhiteLabel(new Rect(cx - bw * 0.5f, by, bw, 26f * scale), "Same PC / LAN (editor only):", small); by += 28f * scale;
                if (GUI.Button(new Rect(cx - bw * 0.5f, by, bw * 0.5f - 4f, 30f * scale), "Host (local)")) net.StartLocalHost();
                if (GUI.Button(new Rect(cx + 4f, by, bw * 0.5f - 4f, 30f * scale), "Join 127.0.0.1")) net.StartLocalJoin();
                by += 38f * scale;
#endif
                if (!string.IsNullOrEmpty(net.Status)) { WhiteLabel(new Rect(cx - 320f * scale, by, 640f * scale, 60f * scale), net.Status, small); by += 64f * scale; }
                if (Btn(new Rect(cx - bw * 0.5f, by, bw, bh * 0.8f), "Back", scale)) { page = Page.Main; net.ClearStatus(); }
                break;

            case Page.Options:
                if (options == null || !options.Visible) page = Page.Main;   // BACK in the panel returns here
                break;

            case Page.ConfirmExit:
            {
                GUI.color = new Color(0f, 0f, 0f, 0.35f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
                var box = new Rect(cx - 280f * scale, Screen.height * 0.36f, 560f * scale, 260f * scale);
                GUI.color = Ink; GUI.DrawTexture(box, Texture2D.whiteTexture); GUI.color = Color.white;
                GUI.DrawTexture(new Rect(box.x + 5f * scale, box.y + 5f * scale, box.width - 10f * scale, box.height - 10f * scale), Texture2D.whiteTexture);
                GUI.Label(new Rect(box.x, box.y + 30f * scale, box.width, 70f * scale), "Are you sure?", label);
                if (Btn(new Rect(box.x + 50f * scale, box.y + 130f * scale, 200f * scale, 70f * scale), "Yes", scale))
                {
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                }
                if (Btn(new Rect(box.xMax - 250f * scale, box.y + 130f * scale, 200f * scale, 70f * scale), "No", scale)) page = Page.Main;
                break;
            }
        }
    }
}
