using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The main menu, shown while nobody is connected (before a game and after leaving one): a notice board with the title, a WANTED poster of the Wolf, a photo of
/// the Pigs, and notes nailed to it that are the buttons. Each of the first three has one of the three houses on it (straw, wood, stone).
///  Play    -> Host (a Relay session, you get a join code) or Join (type a code).
///  Options -> the same Options panel as in the Esc menu (Graphics, Controls, General).
///  Exit    -> the Pigs wall it up with stones while the mouse is on it; a click breaks the wall, then "Are you sure?" with Yes and No.
/// Drawn by NetworkMenu.OnGUI (IMGUI like the rest of the UI). The connecting itself stays in NetworkMenu. Everything is placed on a 1600 x 900 sheet that is
/// fitted into the window; the pictures are Resources/MenuPlanks, MenuProps (title, poster, photo) and MenuPieces (the notes and the stones).
/// </summary>
public class MainMenu : MonoBehaviour
{
    private enum Page { Main, Play, Options, ConfirmExit }
    private Page page = Page.Main;
    private string code = "";
    private OptionsMenu options;
    private Texture2D planks, props, pieces;

    /// <summary>Back to the first page (after a game, or when the menu appears again).</summary>
    public void ResetToMain() { page = Page.Main; ClearWall(); }

    private readonly MenuSheet sheet = new MenuSheet();

    // where the notes and stones are on the picture MenuPieces (1504 x 1032 units; the cells are wide apart so that no shadow of a neighbour gets into the picture): middle and size
    private static readonly Rect Play = Cell(0, 0), Options = Cell(1, 0), Exit = Cell(2, 0), Host = Cell(0, 1), Join = Cell(1, 1), Back = Cell(2, 1), Yes = Cell(0, 2), No = Cell(1, 2), CodeNote = Cell(2, 2), Sure = new Rect(0f, 664f, 660f, 366f);
    private static Rect Cell(int column, int row) => new Rect(500f * column, 220f * row, 500f, 220f);

    private static readonly Vector2 PiecesSize = new Vector2(1504f, 1032f);
    private void Piece(Rect from, Vector2 middle, float size, float degrees, float alpha) => sheet.Piece(pieces, PiecesSize, from, middle, size, degrees, alpha);
    private bool Note(Rect from, float cx, float cy, float w, float h, float size = 1f, bool lifts = true) => sheet.Note(pieces, PiecesSize, from, cx, cy, w, h, size, lifts);

    private void OnDestroy() => sheet.Release();
    /// <summary>Light letters on the board, with a dark shadow.</summary>
    private void Text(Rect r, string text, float size)
    {
        GUI.Label(new Rect(r.x + 2f * sheet.Scale, r.y + 2f * sheet.Scale, r.width, r.height), text, sheet.Style(size, new Color(0f, 0f, 0f, 0.85f)));
        GUI.Label(r, text, sheet.Style(size, new Color(1f, 0.95f, 0.84f, 1f)));
    }

    // ------------------------------------------------------------------ the wall in front of EXIT

    private const float ExitX = 360f, ExitY = 775f, ExitW = 430f, ExitH = 138f;
    private const int Rows = 3, PerRow = 8;
    private const float LaySeconds = 0.6f, BreakSeconds = 0.8f;
    private float laid;                // 0..1: how much of the wall stands
    private float brokenAt = -1f;      // when it was broken (-1 = it is whole)
    private float brokenLaid;
    private float sureAt;              // when "are you sure" appeared, for its fade in

    private void ClearWall() { laid = 0f; brokenAt = -1f; }
    private static float Rnd(int i, int k) => Mathf.Repeat(Mathf.Sin(i * 12.9898f + k * 78.233f) * 43758.547f, 1f);

    /// <summary>Lays the stones from left to right while the mouse is over EXIT, takes them away when it leaves, and throws the pieces about after a click.</summary>
    private void DrawWall(bool over)
    {
        if (Event.current.type != EventType.Repaint) return;
        bool broken = brokenAt >= 0f; float since = Time.unscaledTime - brokenAt;
        if (!broken) laid = Mathf.MoveTowards(laid, over ? 1f : 0f, Time.unscaledDeltaTime / (over ? LaySeconds : LaySeconds * 0.5f));
        float stands = broken ? brokenLaid : laid; if (stands <= 0f) return;

        float bw = ExitW / (PerRow - 0.5f), bh = ExitH / Rows; int i = 0;
        for (int row = Rows - 1; row >= 0; row--)
            for (int c = 0; c < PerRow; c++, i++)
            {
                float x = -ExitW * 0.5f + (c + ((row & 1) == 0 ? 0.5f : 0f)) * bw, y = (row - (Rows - 1) * 0.5f) * bh + 6f;
                float turn = (c + (Rows - 1 - row) * 0.35f) / (PerRow + 0.35f * Rows);           // when this stone comes: the left ones first, the lower rows a bit ahead
                float t = Mathf.Clamp01((stands * 1.25f - turn) / 0.25f); if (t <= 0f) continue;
                var from = new Rect(667f + 80f * Mathf.FloorToInt(Rnd(i, 1) * 3.99f), 697f, 70f, 56f);
                float size = bw / 64f, tilt = -2f + (Rnd(i, 2) - 0.5f) * 5f;
                if (!broken) { Piece(from, sheet.At(ExitX + x, ExitY + y - (1f - t) * 34f), size * Mathf.Lerp(1.5f, 1f, t), tilt, t); continue; }

                // broken: every stone in two halves that fly off, turn, fall and fade
                float f = since / BreakSeconds; if (f >= 1f) continue;
                for (int half = 0; half < 2; half++)
                {
                    float vx = x * 1.5f + (Rnd(i, 3 + half) - 0.5f) * 420f, vy = -120f - Rnd(i, 5 + half) * 380f;
                    var part = new Rect(from.x + half * 35f, from.y, 35f, 56f);
                    Piece(part, sheet.At(ExitX + x + (half - 0.5f) * 32f * size + vx * since, ExitY + y + vy * since + 1100f * since * since), size, tilt + (Rnd(i, 7 + half) - 0.5f) * 900f * since, 1f - f * f);
                }
            }
    }

    // ------------------------------------------------------------------ the pages

    public void Draw(NetworkMenu net, NetworkManager nm)
    {
        if (planks == null) planks = Resources.Load<Texture2D>("MenuPlanks");
        if (props == null) props = Resources.Load<Texture2D>("MenuProps");
        if (pieces == null) pieces = Resources.Load<Texture2D>("MenuPieces");
        if (options == null) options = GetComponent<OptionsMenu>();
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        sheet.Fit();

        GUI.color = Color.white;
        if (planks != null) GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), planks, ScaleMode.ScaleAndCrop, false);
        if (page == Page.Options) { if (options == null || !options.Visible) page = Page.Main; return; }   // the Options panel has the board to itself; BACK in it returns here
        sheet.Layer(props);

        if (page == Page.Play) { DrawPlay(net); return; }

        // ---- the first page; it stays behind "are you sure"
        bool asking = page == Page.ConfirmExit, busy = asking || brokenAt >= 0f;
        GUI.enabled = !busy;
        if (Note(Play, 370f, 455f, 430f, 138f)) { page = Page.Play; code = ""; }
        if (Note(Options, 405f, 615f, 430f, 138f)) { page = Page.Options; if (options != null) options.Open(); }
        if (Note(Exit, ExitX, ExitY, ExitW, ExitH, 1f, false)) { brokenAt = Time.unscaledTime; brokenLaid = laid; }
        GUI.enabled = true;
        DrawWall(!busy && sheet.Area(ExitX, ExitY, ExitW, ExitH).Contains(Event.current.mousePosition));
        if (!asking && brokenAt >= 0f && Time.unscaledTime - brokenAt >= BreakSeconds && Event.current.type == EventType.Repaint) { page = Page.ConfirmExit; sureAt = Time.unscaledTime; ClearWall(); }
        if (asking) DrawSure();
    }

    private void DrawSure()
    {
        float t = Mathf.Clamp01((Time.unscaledTime - sureAt) / 0.25f);
        GUI.color = new Color(0f, 0f, 0f, 0.55f * t); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, t);
        Piece(Sure, sheet.At(800f, 450f), 1.15f, 0f, 1f);
        bool yes = Note(Yes, 800f, 555f, 220f, 110f, 0.85f), no = Note(No, 1000f, 555f, 220f, 110f, 0.85f);
        GUI.color = Color.white;
        if (no) page = Page.Main;
        if (!yes) return;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void DrawPlay(NetworkMenu net)
    {
        if (net.IsBusy) { Text(sheet.Area(390f, 560f, 620f, 80f), "Connecting...", 44f); return; }
        if (Note(Host, 370f, 390f, 430f, 138f, 0.88f)) net.StartHostOnline();
        Text(sheet.Area(370f, 474f, 440f, 34f), "or join with a code", 24f);
        DrawCode(370f, 542f);
        if (Note(Join, 370f, 668f, 430f, 126f, 0.88f)) net.StartJoinOnline(code);
        if (Note(Back, 370f, 814f, 430f, 138f, 0.88f)) { page = Page.Main; net.ClearStatus(); }
        if (!string.IsNullOrEmpty(net.Status)) Text(sheet.Area(775f, 815f, 340f, 84f), net.Status, 20f);
#if UNITY_EDITOR
        float s = 30f * sheet.Scale; var at = sheet.At(620f, 866f);
        if (UiScale.Button(new Rect(at.x, at.y, 150f * sheet.Scale, s), "Host (local)")) net.StartLocalHost();   // same PC / LAN, editor only
        if (UiScale.Button(new Rect(at.x + 160f * sheet.Scale, at.y, 150f * sheet.Scale, s), "Join 127.0.0.1")) net.StartLocalJoin();
#endif
    }

    /// <summary>The slip for the join code: six places, one for each letter. An invisible text field does the typing (and Ctrl+V); the letters are drawn on their places.</summary>
    private void DrawCode(float cx, float cy)
    {
        Piece(CodeNote, sheet.At(cx, cy), 1f, 0f, 1f);
        var settings = GUI.skin.settings; var caret = settings.cursorColor; var selection = settings.selectionColor;
        settings.cursorColor = settings.selectionColor = Color.clear;
        var field = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(36f * sheet.Scale), clipping = TextClipping.Clip };
        field.normal.textColor = field.hover.textColor = field.focused.textColor = field.active.textColor = Color.clear;
        GUI.SetNextControlName("JoinCode");
        code = GUI.TextField(sheet.Area(cx, cy, 340f, 84f), code ?? "", 6, field).ToUpperInvariant();
        settings.cursorColor = caret; settings.selectionColor = selection;

        bool typing = GUI.GetNameOfFocusedControl() == "JoinCode";
        if (code.Length == 0 && !typing) { GUI.Label(sheet.Area(cx, cy - 8f, 300f, 60f), "CODE", sheet.Style(34f, new Color(0.23f, 0.11f, 0.06f, 0.4f))); return; }
        for (int i = 0; i < code.Length; i++) GUI.Label(sheet.Area(cx - 130f + 52f * i, cy - 6f, 60f, 60f), code.Substring(i, 1), sheet.Style(42f, MenuSheet.Ink));
        if (typing && code.Length < 6 && Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f) GUI.DrawTexture(sheet.Area(cx - 130f + 52f * code.Length, cy - 6f, 4f, 40f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, MenuSheet.Ink, 0f, 0f);
    }
}
