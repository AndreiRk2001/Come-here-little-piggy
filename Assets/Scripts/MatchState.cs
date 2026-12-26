using Unity.Netcode;
using UnityEngine;

public enum MatchPhase : byte { Playing = 0, WolfWinning = 1, Over = 2 }
public enum MatchWinner : byte { None = 0, Wolf = 1, Pigs = 2 }

/// <summary>
/// Who has won the match. One server-owned object in the scene; the server is the only writer.
///
///  - PIGS WIN when the Wolf is dead (it starved).
///  - The WOLF WINS when every Pig that chose a character is dead. The win is announced only after a short pause
///    (wolfWinDelaySeconds, 3 s): that is the moment for the Wolf's howl and camera, once those animations exist.
///    The phase WolfWinning is replicated for exactly that, so the clients can start them. If a Pig is brought back to
///    life during the pause (the dev REVIVE button), the win is cancelled.
///
/// A match is only judged when every connected player has chosen a character, there is a Wolf and at least one Pig;
/// otherwise a player still on the selection screen would give a win away. When the match is over every player is
/// frozen (the controllers check IsOver) and sees the result with a DISCONNECT button.
/// </summary>
public class MatchState : NetworkBehaviour
{
    [Tooltip("Seconds between the last Pig dying and the announcement of the Wolf's victory.")]
    [SerializeField] private float wolfWinDelaySeconds = 3f;

    private readonly NetworkVariable<byte> phase = new NetworkVariable<byte>((byte)MatchPhase.Playing);
    private readonly NetworkVariable<byte> winner = new NetworkVariable<byte>((byte)MatchWinner.None);

    private float wolfWinStart;
    private GUIStyle titleStyle, subStyle, buttonStyle;
    private NetworkMenu menu;
    private DayNightCycle cycle;

    public MatchPhase Phase => (MatchPhase)phase.Value;
    public MatchWinner Winner => (MatchWinner)winner.Value;
    public bool IsOver => IsSpawned && phase.Value == (byte)MatchPhase.Over;
    /// <summary>True during the pause before the Wolf's victory is announced (start the howl here).</summary>
    public bool WolfIsWinning => IsSpawned && phase.Value == (byte)MatchPhase.WolfWinning;

    public override void OnNetworkSpawn()
    {
        if (IsServer) { phase.Value = (byte)MatchPhase.Playing; winner.Value = (byte)MatchWinner.None; }
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (IsOver && NetworkManager.LocalClient != null && NetworkManager.LocalClient.PlayerObject != null)
        {
            // everybody is frozen: keep the mouse free for the result screen (nothing else may re-lock it)
            if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }
        if (IsServer) ServerEvaluate();
    }

    private void ServerEvaluate()
    {
        if (cycle == null) cycle = GetComponent<DayNightCycle>();
        if (cycle != null && !cycle.MatchStarted) return;   // nothing can be won before the match has started
        if (phase.Value == (byte)MatchPhase.Over) return;

        int unchosen = 0, wolves = 0, wolvesAlive = 0, pigs = 0, pigsAlive = 0;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var player = client.PlayerObject;
            if (player == null || !player.TryGetComponent(out PlayerCharacter character)) continue;
            if (!character.HasChosen) { unchosen++; continue; }
            bool alive = player.TryGetComponent(out Health health) && health.IsAlive;
            bool isWolf = player.TryGetComponent(out WolfController wolf) && wolf.IsActiveWolf;
            if (isWolf) { wolves++; if (alive) wolvesAlive++; }
            else { pigs++; if (alive) pigsAlive++; }
        }

        if (unchosen > 0 || wolves == 0 || pigs == 0) { CancelWolfWin(); return; }

        if (wolvesAlive == 0) { Finish(MatchWinner.Pigs); return; }

        if (pigsAlive == 0)
        {
            if (phase.Value != (byte)MatchPhase.WolfWinning) { phase.Value = (byte)MatchPhase.WolfWinning; wolfWinStart = Time.time; }
            else if (Time.time - wolfWinStart >= wolfWinDelaySeconds) Finish(MatchWinner.Wolf);
            return;
        }
        CancelWolfWin();   // a Pig is alive again (revive): no win
    }

    private void CancelWolfWin()
    {
        if (phase.Value == (byte)MatchPhase.WolfWinning) phase.Value = (byte)MatchPhase.Playing;
    }

    private void Finish(MatchWinner who)
    {
        winner.Value = (byte)who;
        phase.Value = (byte)MatchPhase.Over;
    }

    // ------------------------------------------------------------------ restart (host only)

    private bool restarting;

    /// <summary>
    /// Host only: starts a fresh match for everybody without anyone reconnecting. The server reloads the scene
    /// (netcode removes every dynamic object: buildings, apples, ...; in-scene objects spawn again with their starting state and
    /// the resource layout gets a new seed), then every player object is replaced by a new one, so characters, health,
    /// hunger and inventory all start over and everyone sees the character-selection screen again.
    /// </summary>
    public void RequestRestart()
    {
        if (!IsServer || restarting) return;
        restarting = true;

        var nm = NetworkManager;
        void OnLoaded(string sceneName, UnityEngine.SceneManagement.LoadSceneMode mode, System.Collections.Generic.List<ulong> completed, System.Collections.Generic.List<ulong> timedOut)
        {
            nm.SceneManager.OnLoadEventCompleted -= OnLoaded;
            var prefab = nm.NetworkConfig.PlayerPrefab;
            foreach (var client in new System.Collections.Generic.List<Unity.Netcode.NetworkClient>(nm.ConnectedClientsList))
            {
                if (client.PlayerObject != null) client.PlayerObject.Despawn(true);
                var instance = Instantiate(prefab);
                instance.GetComponent<NetworkObject>().SpawnAsPlayerObject(client.ClientId, true);
            }
        }
        nm.SceneManager.OnLoadEventCompleted += OnLoaded;
        var status = nm.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, UnityEngine.SceneManagement.LoadSceneMode.Single);
        if (status != SceneEventProgressStatus.Started)
        {
            nm.SceneManager.OnLoadEventCompleted -= OnLoaded;
            restarting = false;
            Debug.LogWarning("MatchState: restart could not start (" + status + ").");
        }
    }

    // ------------------------------------------------------------------ result screen

    private void OnGUI()
    {
        if (!IsOver) return;
        GUI.depth = -200;
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        bool wolfWon = Winner == MatchWinner.Wolf;

        var prev = GUI.color;
        GUI.color = wolfWon ? new Color(0.2f, 0f, 0f, 0.8f) : new Color(0.05f, 0.18f, 0.05f, 0.8f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prev;

        if (titleStyle == null) titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        if (subStyle == null) subStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
        titleStyle.fontSize = Mathf.RoundToInt(72f * scale);
        subStyle.fontSize = Mathf.RoundToInt(26f * scale);

        string title = wolfWon ? "THE WOLF WINS" : "THE PIGS WIN";
        string sub = wolfWon ? "Every pig was eaten." : "The wolf starved.";
        var rect = new Rect(0, Screen.height * 0.24f, Screen.width, 110f * scale);
        titleStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f); titleStyle.hover.textColor = titleStyle.normal.textColor;
        GUI.Label(new Rect(rect.x + 4f, rect.y + 4f, rect.width, rect.height), title, titleStyle);
        titleStyle.normal.textColor = wolfWon ? new Color(1f, 0.3f, 0.25f) : new Color(1f, 0.75f, 0.8f); titleStyle.hover.textColor = titleStyle.normal.textColor;
        GUI.Label(rect, title, titleStyle);
        subStyle.normal.textColor = Color.white; subStyle.hover.textColor = subStyle.normal.textColor;
        GUI.Label(new Rect(0, rect.yMax, Screen.width, 50f * scale), sub, subStyle);

        if (buttonStyle == null) buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        buttonStyle.fontSize = Mathf.RoundToInt(24f * scale);
        float w = 300f * scale, h = 64f * scale;
        float y = Screen.height * 0.55f;
        if (NetworkManager.IsServer)
        {
            if (GUI.Button(new Rect((Screen.width - w) * 0.5f, y, w, h), restarting ? "STARTING..." : "PLAY AGAIN", buttonStyle) && !restarting)
                RequestRestart();
            y += h + 14f * scale;
        }
        else
        {
            subStyle.normal.textColor = new Color(1f, 1f, 1f, 0.8f); subStyle.hover.textColor = subStyle.normal.textColor;
            GUI.Label(new Rect(0, y, Screen.width, 40f * scale), "Waiting for the host to start a new match...", subStyle);
            y += 60f * scale;
        }
        if (GUI.Button(new Rect((Screen.width - w) * 0.5f, y, w, h), NetworkManager.IsHost ? "CLOSE SESSION" : "DISCONNECT", buttonStyle))
        {
            if (menu == null) menu = FindAnyObjectByType<NetworkMenu>();
            if (menu != null) menu.Disconnect();
        }
    }
}
