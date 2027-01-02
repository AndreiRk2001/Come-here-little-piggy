using UnityEngine;

/// <summary>
/// The HOW TO PLAY pop-up: a poster in the notice-board style (Resources/MenuHowTo, the text is part of the picture) with the goal of each side and the basic controls, and an OK button that
/// closes it. It appears the first time this PC connects, before the character selection, and can be opened again from Options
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
    private readonly MenuSheet sheet = new MenuSheet();
    private Texture2D poster, notes;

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
        float scale = UiScale.Value;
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
        if (poster == null) poster = Resources.Load<Texture2D>("MenuHowTo");
        if (notes == null) notes = Resources.Load<Texture2D>("MenuPause");
        sheet.Fit(); var cur = Event.current;
        GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;   // dims everything around the poster
        sheet.Layer(poster);
        if (sheet.Note(notes, new Vector2(1344f, 904f), new Rect(0f, 540f, 620f, 180f), 1290f, 800f, 230f, 110f)) { visible = false; GUIUtility.hotControl = 0; PlayerPrefs.SetInt(SeenKey, 1); PlayerPrefs.Save(); }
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
