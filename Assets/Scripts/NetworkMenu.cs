using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Minimal local Host / Join menu with a 4-player cap, plus the in-game pause menu (Esc)
/// with Resume and Disconnect.
/// In the Editor with Multiplayer Play Mode, the main Editor auto-hosts and the
/// additional Editor instances auto-join, so one press of Play starts all 4 players.
///
/// Disconnect: a client leaves only itself; the Host closes the session for everyone.
/// NetworkManager.Shutdown() is deferred to the next network update, and there is only one
/// scene, so no scene is loaded: when netcode has fully stopped, the Host/Join menu is simply
/// shown again (the player objects are already despawned, which frees their characters).
/// </summary>
public class NetworkMenu : MonoBehaviour
{
    [SerializeField] private int maxPlayers = 4;
    [Tooltip("Editor only: main Editor hosts, Multiplayer Play Mode instances join.")]
    [SerializeField] private bool autoStartInEditor = true;
    [SerializeField] private float clientStartDelay = 2f;

    private NetworkManager subscribedTo;
    private bool isDisconnecting;     // blocks duplicate Disconnect requests
    private bool requestedDisconnect; // true when the local player pressed Disconnect (vs. the host closing)
    private string statusMessage = "";
    private MainMenu mainMenu;
    private bool autoStarting;   // the editor starts the network by itself: no menu flash
    internal bool IsBusy => busy;
    internal string Status => statusMessage;
    internal void ClearStatus() { statusMessage = ""; }
    internal void StartHostOnline() { var n = NetworkManager.Singleton; if (n != null) HostOnline(n); }
    internal void StartJoinOnline(string code) { var n = NetworkManager.Singleton; if (n == null) return; joinCode = code; JoinOnline(n); }
    internal void StartLocalHost() { var n = NetworkManager.Singleton; if (n == null) return; statusMessage = ""; requestedDisconnect = false; RelayConnector.UseLocal(n); n.StartHost(); }
    internal void StartLocalJoin() { var n = NetworkManager.Singleton; if (n == null) return; statusMessage = ""; requestedDisconnect = false; RelayConnector.UseLocal(n); n.StartClient(); }

    private void Start()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) { Debug.LogError("NetworkMenu: no NetworkManager in the scene."); return; }
        if (GetComponent<GraphicsQuality>() == null) gameObject.AddComponent<GraphicsQuality>();   // the GRAPHICS presets button
        if (GetComponent<IntroPopup>() == null) gameObject.AddComponent<IntroPopup>();   // the welcome pop-up
        if (GetComponent<OptionsMenu>() == null) gameObject.AddComponent<OptionsMenu>();   // the Options panel (pause menu)
        if (GetComponent<MainMenu>() == null) gameObject.AddComponent<MainMenu>();   // the title screen

        // Reject connections beyond maxPlayers (the host counts as one).
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = (request, response) =>
        {
            response.Approved = nm.ConnectedClientsIds.Count < maxPlayers;
            response.CreatePlayerObject = response.Approved;
            if (!response.Approved) response.Reason = "Game is full (" + maxPlayers + " players).";
        };

        // Fired once this side (client and/or server) has completely stopped.
        subscribedTo = nm;
        nm.OnClientStopped += OnNetworkStopped;
        nm.OnServerStopped += OnNetworkStopped;

#if UNITY_EDITOR
        // not when the scene was reloaded for a new match: the session is already running
        // Piggy > "Auto-start network in Editor" can be switched off to test the real menu (host online / join code) with Unity Relay
        bool autoOnce = long.TryParse(UnityEditor.EditorPrefs.GetString("Piggy.AutoStartUntil", "0"), out long untilTicks) && System.DateTime.UtcNow.Ticks < untilTicks;   // set by Tools/dev/start-test.ps1 for a short while
        if (autoStartInEditor && (UnityEditor.EditorPrefs.GetBool("Piggy.AutoStartNetwork", false) || autoOnce) && !nm.IsListening) { autoStarting = true; StartCoroutine(AutoStart(nm)); }
#endif
    }

    private void OnDestroy()
    {
        if (subscribedTo == null) return;
        subscribedTo.OnClientStopped -= OnNetworkStopped;
        subscribedTo.OnServerStopped -= OnNetworkStopped;
        subscribedTo = null;
    }

#if UNITY_EDITOR
    private IEnumerator AutoStart(NetworkManager nm)
    {
        if (Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor)
        {
            nm.StartHost();
        }
        else
        {
            yield return new WaitForSeconds(clientStartDelay); // give the host time to start listening
            nm.StartClient();
        }
    }
#endif

    /// <summary>
    /// Client: leaves only this client. Host: shuts the whole session down.
    /// Safe to call repeatedly; only the first call does anything.
    /// </summary>
    public void Disconnect()
    {
        var nm = NetworkManager.Singleton;
        if (isDisconnecting || nm == null || nm.ShutdownInProgress || !(nm.IsClient || nm.IsServer))
            return;

        isDisconnecting = true;
        requestedDisconnect = true;
        nm.Shutdown(); // deferred: completes on the next network update, then OnNetworkStopped fires
    }

    // ---------------------------------------------------------------- online (Unity Relay)

    private string joinCode = "";
    private string hostCode = "";
    private bool busy;

    private async void HostOnline(NetworkManager nm)
    {
        busy = true; statusMessage = ""; requestedDisconnect = false; hostCode = "";
        try
        {
            hostCode = await RelayConnector.PrepareHost(nm, maxPlayers);
            nm.StartHost();
        }
        catch (System.Exception e)
        {
            hostCode = "";
            statusMessage = "Could not host online: " + e.Message;
            Debug.LogWarning("NetworkMenu: online host failed: " + e);
        }
        busy = false;
    }

    private async void JoinOnline(NetworkManager nm)
    {
        if (string.IsNullOrWhiteSpace(joinCode)) { statusMessage = "Type the join code first."; return; }
        busy = true; statusMessage = ""; requestedDisconnect = false; hostCode = "";
        try
        {
            await RelayConnector.PrepareClient(nm, joinCode);
            nm.StartClient();
        }
        catch (System.Exception e)
        {
            statusMessage = "Could not join: " + e.Message;
            Debug.LogWarning("NetworkMenu: online join failed: " + e);
        }
        busy = false;
    }

    private void OnNetworkStopped(bool wasHost)
    {
        hostCode = "";
        // Back to the Host/Join menu: give the mouse back and reset the disconnect state.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // A host fires both OnClientStopped and OnServerStopped, so this runs twice per shutdown:
        // requestedDisconnect is deliberately NOT reset here (it is cleared when Host/Join is pressed),
        // otherwise the second call would overwrite the message.
        var nm = NetworkManager.Singleton;
        string reason = nm != null ? nm.DisconnectReason : "";
        bool readableReason = !string.IsNullOrEmpty(reason) && !reason.StartsWith("["); // NGO's own "[Disconnect Event]..." text is technical
        statusMessage = requestedDisconnect ? "You left the session."
            : (readableReason ? reason : "The session was closed.");

        isDisconnecting = false;
    }

    private void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        GUI.depth = -10; // draw above the character-selection overlay

        const float x = 11f, w = 180f, h = 32f;
        float y = 50f;
        bool connected = nm.IsClient || nm.IsServer;
        if (connected) autoStarting = false;

        // ---- Main menu (not connected) ----
        if (!connected && !nm.ShutdownInProgress)
        {
            isDisconnecting = false; // safety net: nothing is running any more
            if (autoStarting) return;   // the editor is about to start the session: nothing to show
            if (mainMenu == null) mainMenu = GetComponent<MainMenu>();
            if (mainMenu != null) { mainMenu.Draw(this, nm); return; }
            if (busy)
            {
                GUI.Label(new Rect(x, y, 320f, 24f), "Connecting...");
                return;
            }

            float row = y;
            if (GUI.Button(new Rect(x, row, w, h), "Host online")) HostOnline(nm);
            row += h + 6f;

            GUI.Label(new Rect(x, row, 120f, 24f), "Join code:");
            joinCode = GUI.TextField(new Rect(x + 70f, row, 110f, 24f), joinCode ?? "", 6).ToUpperInvariant();
            row += 28f;
            if (GUI.Button(new Rect(x, row, w, h), "Join online")) JoinOnline(nm);
            row += h + 14f;

            GUI.Label(new Rect(x, row, 320f, 24f), "Same PC / LAN:");
            row += 22f;
            if (GUI.Button(new Rect(x, row, w * 0.5f - 3f, 26f), "Host")) { statusMessage = ""; requestedDisconnect = false; RelayConnector.UseLocal(nm); nm.StartHost(); }
            if (GUI.Button(new Rect(x + w * 0.5f + 3f, row, w * 0.5f - 3f, 26f), "Join 127.0.0.1")) { statusMessage = ""; requestedDisconnect = false; RelayConnector.UseLocal(nm); nm.StartClient(); }
            row += 32f;

            if (!string.IsNullOrEmpty(statusMessage))
                GUI.Label(new Rect(x, row, 420f, 48f), statusMessage);
            return;
        }

        // ---- Shutting down: no buttons, so a second click can't do anything ----
        if (isDisconnecting || nm.ShutdownInProgress)
        {
            GUI.Label(new Rect(x, y, 320f, 24f), "Disconnecting...");
            return;
        }

        // ---- Connected ----
        string role = nm.IsHost ? "Host" : "Client";
        string players = nm.IsServer ? "  -  " + nm.ConnectedClientsIds.Count + "/" + maxPlayers + " players" : "";
        GUI.Label(new Rect(x, y, 320f, 24f), role + players);
        if (nm.IsHost && !string.IsNullOrEmpty(hostCode))
        {
            GUI.Label(new Rect(x, y + 18f, 200f, 24f), "Join code: " + hostCode);
            if (GUI.Button(new Rect(x + 130f, y + 18f, 50f, 20f), "Copy")) GUIUtility.systemCopyBuffer = hostCode;
            y += 22f;
        }

        string leaveLabel = nm.IsHost ? "Close session" : "Disconnect";

        bool chosen = TryGetLocalCharacter(nm, out var local) && local.HasChosen;
        // Esc frees the cursor (pause menu), but not while the build menu is what freed it.
        bool buildMenuOpen = local != null && local.TryGetComponent(out BuildSystem build) && build.MenuOpen;
        // ...and not while the death screen (which has its own Disconnect button) is up.
        bool dead = local != null && local.TryGetComponent(out DeathSystem death) && death.IsDead;
        var matchState = FindAnyObjectByType<MatchState>();
        bool matchOver = matchState != null && matchState.IsOver;     // the result screen has its own button
        var lobby = FindAnyObjectByType<DayNightCycle>();
        bool waitingLobby = lobby != null && lobby.IsSpawned && !lobby.MatchStarted;   // the lobby panel is up, not the pause menu
        bool paused = chosen && !IntroPopup.IsOpen && Cursor.lockState != CursorLockMode.Locked && !buildMenuOpen && !SkillTreeUI.IsOpen && !dead && !matchOver && !waitingLobby;
        var optionsMenu = GetComponent<OptionsMenu>();
        bool optionsOpen = optionsMenu != null && optionsMenu.Visible;   // the Options panel draws itself instead of the pause box

        if (paused && !optionsOpen)
        {
            // Pause menu (Esc)
            float pw = 260f, ph = nm.IsServer ? 280f : 225f;
            var box = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            GUI.Box(box, "Paused");
            if (GUI.Button(new Rect(box.x + 20f, box.y + 40f, pw - 40f, 40f), "Resume"))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (GUI.Button(new Rect(box.x + 20f, box.y + 95f, pw - 40f, 40f), "Options") && optionsMenu != null) optionsMenu.Open();
            float by = box.y + 150f;
            if (nm.IsServer)
            {
                // host only: start a fresh match for everybody (no reconnecting)
                if (GUI.Button(new Rect(box.x + 20f, by, pw - 40f, 40f), "Restart match") && matchState != null)
                    matchState.RequestRestart();
                by += 55f;
            }
            if (GUI.Button(new Rect(box.x + 20f, by, pw - 40f, 40f), leaveLabel))
                Disconnect();
        }
        else if (!chosen)
        {
            // Still on the character-selection screen: let the player back out.
            if (GUI.Button(new Rect(x, y + 28f, w, h), leaveLabel))
                Disconnect();
        }
    }

    private static bool TryGetLocalCharacter(NetworkManager nm, out PlayerCharacter character)
    {
        character = null;
        var playerObject = nm.LocalClient?.PlayerObject;
        return playerObject != null && playerObject.TryGetComponent(out character);
    }
}
