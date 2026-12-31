using UnityEngine;

/// <summary>
/// The welcome pop-up: a see-through black box (70% opaque) with the goal of each side and the basic controls, and an OK button that
/// closes it. It appears the first time this PC connects, before the character selection, and can be opened again from Options (HOW TO PLAY)
/// (HOW TO PLAY). Added to the NetworkMenu object at run time.
/// </summary>
public class IntroPopup : MonoBehaviour
{
    private const string SeenKey = "Piggy.IntroSeen";
    private bool visible, decided, wasVisible, restoreLock;
    private GameObject shield;
    /// <summary>True while the pop-up is on screen: it blocks every other input and menu.</summary>
    public static bool IsOpen => Shader.GetGlobalFloat("_IntroPopupOpen") > 0.5f;   // a global value instead of a static field (domain reload is off)
    /// <summary>Called by the shield (drawn before everything else): hides the mouse from every other panel while the pop-up is open, so nothing lights up on hover.</summary>
    internal void ShieldPass()
    {
        if (!visible) return;
        // a control that is "hot" (being dragged) stops every other control from lighting up under the mouse: nothing reacts to hover
        if (Event.current.type == EventType.Repaint) GUIUtility.hotControl = 0x7A11;
    }

    private void OnDisable() { Shader.SetGlobalFloat("_IntroPopupOpen", 0f); }
    private GUIStyle title, body, button;

    /// <summary>Opens the pop-up again (Options has a HOW TO PLAY button for it).</summary>
    public void Open() { visible = true; }

    private void LateUpdate()
    {
        if (!visible && GUIUtility.hotControl == 0x7A11) GUIUtility.hotControl = 0;   // never leave the shield's control behind
        Shader.SetGlobalFloat("_IntroPopupOpen", visible ? 1f : 0f);
        if (visible)
        {
            if (!wasVisible) restoreLock = Cursor.lockState == CursorLockMode.Locked;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;   // the game below is paused for the mouse
        }
        else if (wasVisible && restoreLock) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        wasVisible = visible;
    }

    private void Awake()
    {
        var s = gameObject.AddComponent<IntroPopupShield>(); s.popup = this;
    }

    private void Update()
    {
        if (decided) return;
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm == null || !(nm.IsClient || nm.IsServer) || nm.LocalClient == null || nm.LocalClient.PlayerObject == null) return;
        decided = true;   // asked once per run: the first time this PC connects
        if (PlayerPrefs.GetInt(SeenKey, 0) == 0) visible = true;
    }

    private void OnGUI()
    {
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -500;   // in front of everything, also the character selection
        if (visible && Event.current.type == EventType.Repaint) GUIUtility.hotControl = 0;   // the pop-up is the last one drawn: its own OK button may light up
        if (!visible)
        {
            // before the character is chosen there is no Esc menu yet: a HOW TO PLAY button sits at the bottom right
            var nm = Unity.Netcode.NetworkManager.Singleton;
            var po = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            var pc = po != null ? po.GetComponent<PlayerCharacter>() : null;
            if (pc != null && !pc.HasChosen)
            {
                var small = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(18f * scale) };
                float bw0 = 190f * scale, bh0 = 42f * scale, m = 24f * scale;
                if (GUI.Button(new Rect(Screen.width - bw0 - m, Screen.height - bh0 - m, bw0, bh0), "HOW TO PLAY", small)) visible = true;
            }
            return;
        }
        if (title == null)
        {
            title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            body = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true, alignment = TextAnchor.UpperLeft };
            button = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
            title.normal.textColor = body.normal.textColor = Color.white; title.hover.textColor = title.active.textColor = body.hover.textColor = body.active.textColor = Color.white;
            title.hover.textColor = body.hover.textColor = Color.white;   // no change of colour under the mouse
        }
        title.fontSize = Mathf.RoundToInt(30f * scale); body.fontSize = Mathf.RoundToInt(19f * scale); button.fontSize = Mathf.RoundToInt(22f * scale);

        float w = Mathf.Min(Screen.width - 40f, 820f * scale), h = 470f * scale;
        var box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);   // dims everything around the box
        GUI.color = Color.black; GUI.DrawTexture(box, Texture2D.whiteTexture);   // fully opaque: nothing behind it shows
        GUI.color = new Color(1f, 1f, 1f, 0.25f);
        GUI.DrawTexture(new Rect(box.x, box.y, box.width, 2f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(box.x, box.yMax - 2f, box.width, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(box.x, box.y, 2f, box.height), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(box.xMax - 2f, box.y, 2f, box.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float pad = 28f * scale, y = box.y + 18f * scale;
        GUI.Label(new Rect(box.x, y, box.width, 44f * scale), "WELCOME TO COME HERE LITTLE PIGGY", title); y += 62f * scale;
        string text =
            "<b><color=#ffd25a>PIG</color></b>   Gather resources, build and hide. Survive until the Wolf starves, or until it dies.\n\n" +
            "<b><color=#ff6a5a>WOLF</color></b>   Hunt down and kill every Pig before you starve.\n\n" +
            "<b>BASIC CONTROLS</b>\n" +
            "WASD move   -   Shift sprint   -   Space jump   -   Ctrl / C crouch   -   mouse look\n" +
            "1 - 3 (Pig) or 1 - 2 (Wolf) choose your tool   -   left mouse uses it   -   right mouse aims the stones\n" +
            "E uses things: hide in a bush, open a door, take an item\n\n" +
            "<color=#9fd8ff>Press <b>Esc</b> in the game, then <b>Options > Controls</b>, to see ALL the controls.</color>";
        GUI.Label(new Rect(box.x + pad, y, box.width - pad * 2f, h - 150f * scale), text, body);

        float bw = 200f * scale, bh = 46f * scale;
        // the OK button is handled by hand (not GUI.Button), so the hover shield can never get in its way
        var okRect = new Rect(box.x + (box.width - bw) * 0.5f, box.yMax - bh - 20f * scale, bw, bh);
        var cur = Event.current;
        bool over = okRect.Contains(cur.mousePosition);
        if (cur.type == EventType.Repaint)
        {
            GUI.color = over ? new Color(1f, 1f, 1f, 0.38f) : new Color(1f, 1f, 1f, 0.18f); GUI.DrawTexture(okRect, Texture2D.whiteTexture); GUI.color = Color.white;
            button.normal.background = null; button.Draw(okRect, "OK", false, false, false, false);
        }
        if (cur.type == EventType.MouseUp && cur.button == 0 && okRect.Contains(cur.mousePosition)) { visible = false; GUIUtility.hotControl = 0; PlayerPrefs.SetInt(SeenKey, 1); PlayerPrefs.Save(); }
        if (cur.type == EventType.KeyDown && (cur.keyCode == KeyCode.Return || cur.keyCode == KeyCode.KeypadEnter)) { visible = false; GUIUtility.hotControl = 0; PlayerPrefs.SetInt(SeenKey, 1); PlayerPrefs.Save(); }
        // every mouse and key event dies here: nothing behind the pop-up can be pressed, in any layer
        var ev = Event.current;
        if (ev.type != EventType.Repaint && ev.type != EventType.Layout) ev.Use();
    }
}

/// <summary>Drawn before every other panel (highest GUI depth); see <see cref="IntroPopup.ShieldPass"/>.</summary>
public class IntroPopupShield : MonoBehaviour
{
    public IntroPopup popup;
    private void OnGUI() { GUI.depth = 10000; if (popup != null) popup.ShieldPass(); }
}
