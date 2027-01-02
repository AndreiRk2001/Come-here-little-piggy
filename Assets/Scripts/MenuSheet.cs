using System.Collections.Generic;
using UnityEngine;

/// <summary>The notice-board screens (main menu, Options) are laid out on a sheet of 1600 x 900 that is fitted into the middle of the window. This places things on it, draws
/// parts of a picture, and makes the notes that are buttons. Every screen has its own one.</summary>
public class MenuSheet
{
    public const float Width = 1600f, Height = 900f;
    public static readonly Color Ink = new Color(0.23f, 0.11f, 0.06f, 1f), Red = new Color(0.64f, 0.125f, 0.17f, 1f);
    public float Scale { get; private set; } = 1f;
    private Vector2 origin;
    private readonly Dictionary<Rect, float> lifted = new Dictionary<Rect, float>();   // 0..1 per note: how far it is lifted under the mouse

    /// <summary>At the start of every OnGUI.</summary>
    public void Fit(bool atLeft = false)
    {
        Scale = Mathf.Min(Screen.width / Width, Screen.height / Height);
        origin = new Vector2(atLeft ? 0f : (Screen.width - Width * Scale) * 0.5f, (Screen.height - Height * Scale) * 0.5f);
    }
    public Vector2 At(float x, float y) => origin + new Vector2(x, y) * Scale;
    /// <summary>A rectangle around a middle point.</summary>
    public Rect Area(float cx, float cy, float w, float h) { var c = At(cx, cy); return new Rect(c.x - w * Scale * 0.5f, c.y - h * Scale * 0.5f, w * Scale, h * Scale); }

    private Font serif; private GUIStyle text;
    /// <summary>The bold serif letters of the notes, in units of the sheet. One shared style: use it at once.</summary>
    public GUIStyle Style(float size, Color colour, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        if (serif == null) serif = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Times New Roman", "Arial" }, 32);
        if (text == null) text = new GUIStyle { fontStyle = FontStyle.Bold, wordWrap = true };
        text.font = serif; text.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * Scale)); text.alignment = anchor;
        text.normal.textColor = text.hover.textColor = text.active.textColor = colour;   // the same colour under the mouse
        return text;
    }
    /// <summary>Call it from OnDestroy of the screen that owns this sheet.</summary>
    public void Release() { if (serif != null) Object.Destroy(serif); serif = null; }

    /// <summary>A red ring being drawn by hand around a middle point: "done" 0..1 of the way round. The same curve as the finished ring in MenuOptionBits.</summary>
    public void DrawnRing(float cx, float cy, float rx, float ry, float done)
    {
        if (Event.current.type != EventType.Repaint) return;
        var p = new[] { new Vector2(-rx, 4f), new Vector2(-rx - 6f, -ry - 8f), new Vector2(rx + 4f, -ry - 6f), new Vector2(rx, 0f), new Vector2(rx + 4f, ry + 8f), new Vector2(-rx + 4f, ry + 6f), new Vector2(-rx + 4f, -8f) };
        const int Steps = 64; float thick = 7f * Scale; var saved = GUI.matrix; var from = At(cx + p[0].x, cy + p[0].y);
        for (int i = 1; i <= Steps * done; i++)
        {
            float t = i * 2f / Steps; int c = t > 1f ? 3 : 0; if (c == 3) t -= 1f; float u = 1f - t;
            var q = u * u * u * p[c] + 3f * u * u * t * p[c + 1] + 3f * u * t * t * p[c + 2] + t * t * t * p[c + 3];
            var to = At(cx + q.x, cy + q.y); var d = to - from; float length = d.magnitude; var middle = (from + to) * 0.5f;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, middle);
            GUI.DrawTexture(new Rect(middle.x - (length + thick) * 0.5f, middle.y - thick * 0.5f, length + thick, thick), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Red * GUI.color, 0f, thick * 0.5f);
            GUI.matrix = saved; from = to;
        }
    }

    /// <summary>A whole picture that covers the sheet (they are 1600 x 904).</summary>
    public void Layer(Texture2D art) { if (art != null) GUI.DrawTexture(new Rect(origin.x, origin.y, Width * Scale, 904f * Scale), art, ScaleMode.StretchToFill, true); }

    /// <summary>Part of a picture ("from", in units of artSize), around a middle point on the screen.</summary>
    public void Piece(Texture2D art, Vector2 artSize, Rect from, Vector2 middle, float size = 1f, float degrees = 0f, float alpha = 1f)
    {
        if (art == null || Event.current.type != EventType.Repaint) return;
        var saved = GUI.matrix; if (degrees != 0f) GUIUtility.RotateAroundPivot(degrees, middle);
        var old = GUI.color; GUI.color = new Color(old.r, old.g, old.b, old.a * alpha);
        float w = from.width * Scale * size, h = from.height * Scale * size;
        GUI.DrawTextureWithTexCoords(new Rect(middle.x - w * 0.5f, middle.y - h * 0.5f, w, h), art, new Rect(from.x / artSize.x, 1f - from.yMax / artSize.y, from.width / artSize.x, from.height / artSize.y), true);
        GUI.color = old; GUI.matrix = saved;
    }

    /// <summary>A note that is a button: under the mouse it lifts off the board and swings a little. Returns true when it is clicked.</summary>
    public bool Note(Texture2D art, Vector2 artSize, Rect from, float cx, float cy, float w, float h, float size = 1f, bool lifts = true)
    {
        var e = Event.current; bool over = Area(cx, cy, w * size, h * size).Contains(e.mousePosition) && GUI.enabled;
        if (e.type == EventType.Repaint)
        {
            lifted.TryGetValue(from, out float up); up = Mathf.MoveTowards(up, over && lifts ? 1f : 0f, Time.unscaledDeltaTime * 7f); lifted[from] = up;
            Piece(art, artSize, from, At(cx, cy), size * (1f + 0.05f * up), up * Mathf.Sin(Time.unscaledTime * 5f) * 1.6f);
        }
        if (e.type == EventType.MouseUp && e.button == 0 && over) { e.Use(); return true; }
        return false;
    }
}
