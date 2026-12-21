using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A small, subtle "?" button in the bottom-left corner. Clicking it opens a panel with the controls of the player's
/// role (the text comes from ControlsReference, so it follows the real key settings); a Close button, or clicking "?"
/// again, closes it. IMGUI like the rest of the UI. Only the owner of this player draws it, so it works for everyone.
/// The mouse must be free to click it (press Esc), exactly like the other buttons in the game.
/// </summary>
public class ControlsHelpUI : NetworkBehaviour
{
    [SerializeField] private float buttonSize = 24f;
    [SerializeField] private float margin = 10f;
    [SerializeField, Range(0.2f, 1f)] private float buttonOpacity = 0.55f;

    private PlayerCharacter character;
    private bool open;
    private GUIStyle buttonStyle, titleStyle, headStyle, keyStyle, textStyle;
    private Vector2 scroll;
    [Header("First-minute hint")]
    [Tooltip("After choosing a character, an arrow points at the ? button for this many seconds (or until the controls are opened).")]
    [SerializeField] private float hintSeconds = 30f;
    private float hintStart = -1f;
    private bool hintDone;
    private DayNightCycle cycle;

    public bool IsOpen => open;
    public void SetOpen(bool value) => open = value;

    private void Awake() => character = GetComponent<PlayerCharacter>();

    private void OnGUI()
    {
        if (!IsSpawned || !IsOwner) return;
        if (character != null && !character.HasChosen) return;   // the role is known once a character is chosen

        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -40;
        if (buttonStyle == null)
        {
            buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            headStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            keyStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            textStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
        }

        // the small "?" button
        float s = buttonSize * scale, m = margin * scale;
        var button = new Rect(m, Screen.height - m - s, s, s);
        buttonStyle.fontSize = Mathf.RoundToInt(15f * scale);
        var previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, buttonOpacity);
        if (GUI.Button(button, open ? "x" : "?", buttonStyle)) open = !open;
        GUI.color = previous;

        if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();
        bool started = cycle == null || cycle.MatchStarted;
        if (open) hintDone = true;
        if (!hintDone && started)
        {
            if (hintStart < 0f) hintStart = Time.unscaledTime;
            float age = Time.unscaledTime - hintStart;
            if (age > hintSeconds) hintDone = true;
            else
            {
                float bob = Mathf.Sin(Time.unscaledTime * 6f) * 6f * scale;
                var hs = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(20f * scale), alignment = TextAnchor.MiddleLeft };
                string t = "<--  CONTROLS: press Esc to free the mouse, then click  ?";
                var r = new Rect(button.xMax + 8f * scale + bob, button.y - 4f * scale, 700f * scale, button.height + 8f * scale);
                hs.normal.textColor = Color.black; GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), t, hs);
                hs.normal.textColor = new Color(1f, 0.9f, 0.4f); GUI.Label(r, t, hs);
            }
        }

        if (!open) return;

        var sections = ControlsReference.For(gameObject);
        float w = Mathf.Min(720f * scale, Screen.width - 40f);
        float lineH = 26f * scale, headH = 30f * scale, pad = 14f * scale;
        float contentH = 0f;
        foreach (var sec in sections) contentH += headH + sec.entries.Count * lineH + 8f * scale;
        float h = Mathf.Min(contentH + 90f * scale, Screen.height - 80f * scale);
        var panel = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

        GUI.color = new Color(0f, 0f, 0f, 0.82f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Box(panel, GUIContent.none);

        titleStyle.fontSize = Mathf.RoundToInt(22f * scale);
        bool wolf = TryGetComponent(out WolfController wc) && wc.IsActiveWolf;
        GUI.Label(new Rect(panel.x, panel.y + 6f * scale, w, 34f * scale), "CONTROLS  -  " + (wolf ? "WOLF" : "PIG"), titleStyle);

        headStyle.fontSize = Mathf.RoundToInt(16f * scale); headStyle.normal.textColor = new Color(1f, 0.85f, 0.4f);
        keyStyle.fontSize = Mathf.RoundToInt(15f * scale); keyStyle.normal.textColor = Color.white;
        textStyle.fontSize = Mathf.RoundToInt(15f * scale); textStyle.normal.textColor = new Color(0.9f, 0.9f, 0.9f);

        var view = new Rect(panel.x + pad, panel.y + 46f * scale, w - pad * 2f, h - 96f * scale);
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, view.width - 18f, contentH));
        float y = 0f, keyW = 170f * scale;
        foreach (var sec in sections)
        {
            GUI.Label(new Rect(0f, y, view.width, headH), sec.title, headStyle); y += headH;
            foreach (var e in sec.entries)
            {
                GUI.Label(new Rect(8f * scale, y, keyW, lineH), e.keys, keyStyle);
                GUI.Label(new Rect(keyW + 16f * scale, y, view.width - keyW - 40f * scale, lineH), e.action, textStyle);
                y += lineH;
            }
            y += 8f * scale;
        }
        GUI.EndScrollView();

        if (GUI.Button(new Rect(panel.xMax - 110f * scale - pad, panel.yMax - 40f * scale, 110f * scale, 30f * scale), "CLOSE", buttonStyle)) open = false;
    }
}
