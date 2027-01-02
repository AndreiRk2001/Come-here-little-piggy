using UnityEngine;

/// <summary>
/// The story book of "choose your character" before it is open: it lies closed in the middle of the screen (THE THREE LITTLE PIGS, choose your character) until the player
/// clicks on it; then the cover turns round the spine and the book settles open, exactly where the choice is made. Drawn from code by the time that has passed (no video,
/// no Animator); a click while it turns skips to the open book.
/// </summary>
public class BookOpening
{
    // in units of the book picture (MenuChoose, 1600 x 904): the spine, and one half of the open book
    private const float Spine = 800f, Half = 694f, Top = 116f, Tall = 708f, Middle = Top + Tall * 0.5f, TitleStrip = 110f;
    private float openedAt = -1f, hover; private int lastFrame = -10;   // openedAt: -1 = still closed

    /// <summary>Draws the book while it opens. True once it is open: then the caller draws the choice.</summary>
    public bool Draw(MenuSheet sheet, Texture2D art, Rect pig, float turn, bool held)
    {
        // closed again each time the screen comes back (a new lobby)
        if (Time.frameCount - lastFrame > 5) { openedAt = -1f; hover = 0f; }
        lastFrame = Time.frameCount;
        var e = Event.current;
        if (openedAt >= 0f && Time.unscaledTime - openedAt >= turn) return true;
        bool over = openedAt < 0f && !held && sheet.Area(Spine, Middle, Half, Tall).Contains(e.mousePosition);
        if (!held && e.type == EventType.MouseUp && e.button == 0 && (over || openedAt >= 0f))
        {
            e.Use(); openedAt = openedAt < 0f ? Time.unscaledTime : Time.unscaledTime - turn; return false;   // on the closed book: open it; while it turns: open at once
        }
        if (e.type != EventType.Repaint || art == null) return false;

        hover = Mathf.MoveTowards(hover, over ? 1f : 0f, Time.unscaledDeltaTime * 7f);
        float k = openedAt < 0f ? 0f : Mathf.Clamp01((Time.unscaledTime - openedAt) / Mathf.Max(0.05f, turn)); k = k * k * (3f - 2f * k);   // it starts and lands softly
        float angle = k * Mathf.PI, swing = Mathf.Cos(angle), lift = 1f + 0.05f * Mathf.Sin(angle);
        float grow = openedAt < 0f ? 1f + 0.04f * hover : Mathf.Lerp(1.04f, 1f, k);   // the closed book rises a little under the mouse
        float spine = Mathf.Lerp(Spine - Half * 0.5f, Spine, k);   // closed in the middle of the screen, open with the spine in the middle
        var pivot = sheet.At(spine, Middle);

        var before = GUI.matrix; GUIUtility.ScaleAroundPivot(Vector2.one * grow, sheet.At(Spine, Middle));
        Box(sheet, spine + Half * 0.5f + 10f, Middle + 14f, Half, Tall, new Color(0f, 0f, 0f, 0.35f), 22f);   // its shadow
        Part(sheet, art, new Rect(800f, TitleStrip, 800f, 904f - TitleStrip), spine, 1f);                      // the right half lies still under the cover
        if (swing > 0.01f)
        {
            var saved = GUI.matrix; GUIUtility.ScaleAroundPivot(new Vector2(swing, lift), pivot);
            Cover(sheet, art, pig, spine);
            Box(sheet, spine + Half * 0.5f, Middle, Half, Tall, new Color(0f, 0f, 0f, 0.4f * (1f - swing)), 22f);   // darker as it turns away
            GUI.matrix = saved;
        }
        else if (swing < -0.01f)
        {
            var saved = GUI.matrix; GUIUtility.ScaleAroundPivot(new Vector2(-swing, lift), pivot);
            Part(sheet, art, new Rect(0f, TitleStrip, 800f, 904f - TitleStrip), spine, -1f);
            Box(sheet, spine - Half * 0.5f, Middle, Half, Tall, new Color(0f, 0f, 0f, 0.4f * (1f + swing)), 22f);
            GUI.matrix = saved;
        }
        GUI.matrix = before;
        return false;
    }

    /// <summary>A half of the book picture, to the right (side 1) or the left (side -1) of the spine.</summary>
    private static void Part(MenuSheet sheet, Texture2D art, Rect from, float spine, float side)
    {
        var at = sheet.At(side > 0f ? spine : spine - from.width, from.y);
        GUI.DrawTextureWithTexCoords(new Rect(at.x, at.y, from.width * sheet.Scale, from.height * sheet.Scale), art, new Rect(from.x / 1600f, 1f - from.yMax / 904f, from.width / 1600f, from.height / 904f), true);
    }

    private static void Box(MenuSheet sheet, float cx, float cy, float w, float h, Color colour, float round, float border = 0f)
    {
        GUI.DrawTexture(sheet.Area(cx, cy, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, colour, border * sheet.Scale, round * sheet.Scale);
    }

    private static void Cover(MenuSheet sheet, Texture2D art, Rect pig, float spine)
    {
        float x = spine + Half * 0.5f;
        var gold = new Color(0.93f, 0.74f, 0.36f);
        Box(sheet, x, Middle, Half, Tall, new Color(0.16f, 0.06f, 0.05f), 22f);
        Box(sheet, x, Middle, Half - 16f, Tall - 16f, new Color(0.42f, 0.17f, 0.11f), 16f);
        Box(sheet, spine + 30f, Middle, 40f, Tall - 16f, new Color(0.31f, 0.12f, 0.08f), 8f);   // the back of the book
        Box(sheet, x + 14f, Middle, Half - 96f, Tall - 68f, gold, 14f, 5f);
        GUI.Label(sheet.Area(x + 14f, 225f, 600f, 70f), "THE THREE LITTLE", sheet.Style(52f, gold));
        GUI.Label(sheet.Area(x + 14f, 312f, 600f, 130f), "PIGS", sheet.Style(118f, new Color(0.98f, 0.66f, 0.74f)));
        for (int i = -1; i <= 1; i++)
        {
            var middle = new Vector2(x + 14f + i * 172f, 528f);
            Box(sheet, middle.x, middle.y, pig.width * 0.8f + 12f, pig.height * 0.8f + 12f, gold, 6f);
            sheet.Piece(art, new Vector2(1600f, 904f), pig, sheet.At(middle.x, middle.y), 0.8f);
        }
        GUI.Label(sheet.Area(x + 14f, 703f, 600f, 50f), "click to", sheet.Style(34f, gold));
        GUI.Label(sheet.Area(x + 14f, 748f, 600f, 60f), "choose your character", sheet.Style(38f, gold));
    }
}
