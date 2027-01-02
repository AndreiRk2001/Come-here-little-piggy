using UnityEngine;

/// <summary>Small on-screen FPS / frame-time readout (top-left). Works in the Editor and in builds.</summary>
public class FpsCounter : MonoBehaviour
{
    [SerializeField] private float refreshInterval = 0.5f;
    [SerializeField] private int fontSize = 18;

    private float accumulatedTime;
    private int frames;
    private float fps;
    private float frameMs;
    private GUIStyle style;

    private void Update()
    {
        accumulatedTime += Time.unscaledDeltaTime;
        frames++;

        if (accumulatedTime >= refreshInterval)
        {
            fps = frames / accumulatedTime;
            frameMs = 1000f * accumulatedTime / frames;
            accumulatedTime = 0f;
            frames = 0;
        }
    }

    private void OnGUI()
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, fontStyle = FontStyle.Bold };
        }

        UiScale.Begin(out _, out _);
        string text = $"{fps:0} FPS  ({frameMs:0.0} ms)";
        var rect = new Rect(11f, 11f, 300f, 30f);

        style.normal.textColor = Color.black; style.hover.textColor = style.normal.textColor;   // drop shadow for readability
        GUI.Label(rect, text, style);
        style.normal.textColor = fps >= 55f ? Color.green : (fps >= 30f ? Color.yellow : Color.red); style.hover.textColor = style.normal.textColor;
        rect.x -= 1f; rect.y -= 1f;
        GUI.Label(rect, text, style);
        UiScale.End();
    }
}
