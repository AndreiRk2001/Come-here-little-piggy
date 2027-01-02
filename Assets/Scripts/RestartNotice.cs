using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Two messages about a restart, both local (nothing is networked). It lives on the NetworkManager object, which survives the scene reload that a restart does
/// (everything else in the scene is destroyed and rebuilt); MatchState adds it in code.
///  1. WHILE the new match loads (from the moment the server starts the scene load until this player's new body exists): a dark screen "THE HOST IS RESTARTING THE MATCH".
///     Before, a client just stared at a frozen or black screen for about ten seconds without knowing why.
///  2. Once back on the character selection: "A NEW MATCH IS STARTING" for a few seconds (only if a match was running for this player).
/// </summary>
public class RestartNotice : MonoBehaviour
{
    [SerializeField] private float showSeconds = 9f;
    [Tooltip("The loading screen gives up after this long (a safety net, it should never be needed).")]
    [SerializeField] private float loadingGiveUpSeconds = 40f;

    private bool hadMatch; private float shownUntil;
    private bool sawPlayer; private ulong lastPlayerId; private bool loading; private float loadingSince;
    private bool subscribed;
    private GUIStyle titleStyle, subStyle;

    private void OnEnable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded; }
    private void OnDisable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded; }
    private void OnDestroy() { Unsubscribe(); }

    /// <summary>The scene brings its own NetworkManager every time it loads and that copy is never removed: without this one more stays alive after every restart.</summary>
    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        foreach (var other in FindObjectsByType<NetworkManager>())
            if (other != NetworkManager.Singleton && !other.IsListening && other.gameObject != gameObject) Destroy(other.gameObject);
    }

    private void Subscribe(NetworkManager nm)
    {
        if (subscribed || nm.SceneManager == null) return;
        nm.SceneManager.OnSceneEvent += OnSceneEvent; subscribed = true;
    }

    private void Unsubscribe()
    {
        var nm = NetworkManager.Singleton;
        if (subscribed && nm != null && nm.SceneManager != null) nm.SceneManager.OnSceneEvent -= OnSceneEvent;
        subscribed = false;
    }

    private void OnSceneEvent(SceneEvent sceneEvent)
    {
        // a scene is being loaded for somebody who already had a body (so this is not the first join): the match is being restarted
        if (sceneEvent.SceneEventType == SceneEventType.Load && sawPlayer) { loading = true; loadingSince = Time.time; }
    }

    private void Update()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || nm.LocalClient == null) { hadMatch = false; sawPlayer = false; loading = false; if (subscribed) subscribed = false; return; }
        Subscribe(nm);
        var player = nm.LocalClient.PlayerObject;
        if (player != null)
        {
            if (sawPlayer && player.NetworkObjectId != lastPlayerId) loading = false;   // the new body is here: the loading screen is over
            sawPlayer = true; lastPlayerId = player.NetworkObjectId;
        }
        if (loading && Time.time - loadingSince > loadingGiveUpSeconds) loading = false;

        var cycle = Object.FindAnyObjectByType<DayNightCycle>();
        if (player == null || cycle == null || !cycle.IsSpawned || !player.TryGetComponent(out PlayerCharacter character)) return;
        if (character.HasChosen && cycle.MatchStarted) hadMatch = true;                                   // a match is running for this player
        else if (hadMatch && !character.HasChosen && !cycle.MatchStarted) { hadMatch = false; shownUntil = Time.time + showSeconds; }   // and now: the selection screen again
    }

    private void OnGUI()
    {
        float scale = UiScale.Value;
        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            subStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
        }
        titleStyle.fontSize = Mathf.RoundToInt(34f * scale); subStyle.fontSize = Mathf.RoundToInt(20f * scale);
        titleStyle.normal.textColor = new Color(1f, 0.85f, 0.3f); titleStyle.hover.textColor = titleStyle.active.textColor = titleStyle.normal.textColor;
        subStyle.normal.textColor = Color.white; subStyle.hover.textColor = subStyle.active.textColor = subStyle.normal.textColor;
        GUI.depth = -400;   // above everything
        var previous = GUI.color;

        if (loading)
        {
            GUI.color = new Color(0.02f, 0.02f, 0.03f, 0.94f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string dots = new string('.', 1 + (int)(Time.unscaledTime * 2f) % 3);
            GUI.Label(new Rect(0f, Screen.height * 0.38f, Screen.width, 50f * scale), "THE HOST IS RESTARTING THE MATCH", titleStyle);
            GUI.Label(new Rect(0f, Screen.height * 0.38f + 54f * scale, Screen.width, 32f * scale), "Loading the new match, please wait" + dots, subStyle);
            GUI.color = previous;
            return;
        }

        if (Time.time >= shownUntil) { GUI.color = previous; return; }
        var nm = NetworkManager.Singleton;
        var local = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        if (local != null && local.TryGetComponent(out PlayerCharacter chosen) && chosen.HasChosen) { shownUntil = 0f; GUI.color = previous; return; }   // already chose: no need any more
        float a = Mathf.Clamp01((shownUntil - Time.time) / 1f);   // fades during the last second
        var box = new Rect(Screen.width * 0.5f - 380f * scale, Screen.height * 0.03f, 760f * scale, 112f * scale);
        GUI.color = new Color(0f, 0f, 0f, 0.8f * a); GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, a);
        GUI.Label(new Rect(box.x, box.y + 8f * scale, box.width, 44f * scale), "A NEW MATCH IS STARTING", titleStyle);
        GUI.Label(new Rect(box.x, box.y + 54f * scale, box.width, 26f * scale), "Choose your character again.", subStyle);
        GUI.Label(new Rect(box.x, box.y + 78f * scale, box.width, 26f * scale), "The match starts when everyone has chosen.", subStyle);
        GUI.color = previous;
    }
}
