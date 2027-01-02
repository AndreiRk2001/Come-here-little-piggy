using UnityEngine;

/// <summary>
/// The one rule for the size of everything drawn on the screen: made for 1920 x 1080, and smaller or bigger together with the window, so the screens look the same
/// at every resolution. In a narrow window the width decides. Every OnGUI multiplies its sizes by Value, or draws between Begin and End in 1080p units.
/// </summary>
public static class UiScale
{
    public static float Value => Mathf.Clamp(Mathf.Min(Screen.height / 1080f, Screen.width / 1600f), 0.45f, 3f);

    /// <summary>From here to End everything is in 1080p units; gives the size of the screen in those units.</summary>
    public static void Begin(out float width, out float height)
    {
        float v = Value; GUI.matrix = Matrix4x4.Scale(new Vector3(v, v, 1f)); width = Screen.width / v; height = Screen.height / v;
    }
    public static void End() => GUI.matrix = Matrix4x4.identity;

    /// <summary>A plain button whose text grows with the screen.</summary>
    public static bool Button(Rect r, string text, float size = 15f) => GUI.Button(r, text, new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(size * Value) });
    public static void Label(Rect r, string text, float size = 14f) => GUI.Label(r, text, new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(size * Value), padding = new RectOffset() });
    public static void Box(Rect r, string title, float size = 15f) => GUI.Box(r, title, new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(size * Value) });
}
