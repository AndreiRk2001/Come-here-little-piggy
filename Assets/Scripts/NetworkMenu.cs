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

        UiScale.Begin(out float sw, out float sh);
        pauseWanted = false;
        DrawSession(nm, x, y, w, h, sw, sh);
        UiScale.End();
        if (pauseWanted) DrawPause(nm);
        else if (TryGetComponent(out OptionsMenu panel) && panel.Visible) pauseDrawnAt = Time.unscaledTime;   // back from Options: the signs are still hanging there
    }

    private SquirrelManager squirrels;
    private bool WolfOfferOpen { get { if (squirrels == null) squirrels = FindAnyObjectByType<SquirrelManager>(); return squirrels != null && squirrels.LocalOfferOpen; } }   // the cards free the mouse too: that is not a pause
    private bool pauseWanted;
    /// <summary>The pause menu (Esc) is on the screen: the DAY / NIGHT announcement waits behind it.</summary>
    public bool PauseOpen => pauseWanted;
    private readonly MenuSheet pauseSheet = new MenuSheet();
    private Texture2D pauseArt;
    private static readonly Vector2 PauseArtSize = new Vector2(1344f, 904f);

    private float pauseOpenedAt, pauseDrawnAt = -9f;
    private const float FallSpeedUp = 5200f, SignGap = 130f, FirstSign = 185f, Folded = 30f;   // in units of the sheet

    /// <summary>The pause menu (Esc): wooden signs on two ropes that drop from above like a rope ladder being let down. The lowest sign leads, each one stops at its
    /// own place with a little jerk, and the whole ladder swings until it hangs still. The signs can be clicked as soon as they have all landed.</summary>
    private void DrawPause(NetworkManager nm)
    {
        if (pauseArt == null) pauseArt = Resources.Load<Texture2D>("MenuPause");
        float now = Time.unscaledTime;
        if (now - pauseDrawnAt > 0.25f) pauseOpenedAt = now;   // it was not on the screen: let the ladder down again
        pauseDrawnAt = now;
        float t = now - pauseOpenedAt;
        pauseSheet.Fit();
        float top = pauseSheet.At(0f, 0f).y / pauseSheet.Scale;   // the empty strip above the sheet when the window is not 16:9: the ropes and the fall start at the top of the WINDOW
        GUI.color = new Color(0f, 0f, 0f, 0.6f * Mathf.Clamp01(t / 0.2f)); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;

        var signs = nm.IsServer ? new[] { PausedSign, ResumeSign, OptionsSign, RestartSign, CloseSign } : new[] { PausedSign, ResumeSign, OptionsSign, DisconnectSign };   // restart: host only
        int last = signs.Length - 1;
        float Height(int i)
        {
            float place = FirstSign + SignGap * i, behind = Folded * (last - i), above = 120f + top;   // folded together above the screen at the start
            float landed = Mathf.Sqrt(2f * (place + above + behind) / FallSpeedUp), since = t - landed;
            return since < 0f ? -above - behind + 0.5f * FallSpeedUp * t * t : place - 16f * Mathf.Exp(-7f * since) * Mathf.Abs(Mathf.Sin(15f * since));
        }
        var saved = GUI.matrix;
        GUIUtility.RotateAroundPivot(2.4f * Mathf.Exp(-2.6f * t) * Mathf.Sin(6.5f * t), pauseSheet.At(800f, -60f - top));
        float end = Height(last);
        const float RopePicture = 900f;   // a whole number of turns of the drawn rope, so that two pieces meet without a seam
        float ropeTop = -40f - top;
        foreach (float x in RopeX) for (float from = ropeTop; from < end; from += RopePicture)
        {
            float length = Mathf.Min(RopePicture, end - from);
            pauseSheet.Piece(pauseArt, PauseArtSize, new Rect(1285f, 0f, 30f, length), pauseSheet.At(x, from + length * 0.5f));
        }
        int clicked = -1; bool ready = t > Mathf.Max(0.65f, Mathf.Sqrt(2f * (FirstSign + SignGap * last + 120f + top) / FallSpeedUp)), wasEnabled = GUI.enabled; GUI.enabled = wasEnabled && ready;
        for (int i = 0; i <= last; i++) if (pauseSheet.Note(pauseArt, PauseArtSize, signs[i], 800f, Height(i), 480f, 112f, 1f, i > 0) && i > 0) clicked = i;
        GUI.enabled = wasEnabled; GUI.matrix = saved;

        if (clicked < 0) return;
        if (signs[clicked] == ResumeSign) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        else if (signs[clicked] == OptionsSign) { if (TryGetComponent(out OptionsMenu options)) options.Open(); }
        else if (signs[clicked] == RestartSign) { var match = FindAnyObjectByType<MatchState>(); if (match != null) match.RequestRestart(); }   // a fresh match for everybody (no reconnecting)
        else Disconnect();
    }

    private static readonly float[] RopeX = { 620f, 980f };
    private static readonly Rect PausedSign = new Rect(0f, 0f, 620f, 180f), ResumeSign = new Rect(620f, 0f, 620f, 180f), OptionsSign = new Rect(0f, 180f, 620f, 180f), RestartSign = new Rect(620f, 180f, 620f, 180f),
        CloseSign = new Rect(0f, 360f, 620f, 180f), DisconnectSign = new Rect(620f, 360f, 620f, 180f);

    /// <summary>The corner text, whether the pause menu is up, and the way out of the character choice, in 1080p units.</summary>
    private void DrawSession(NetworkManager nm, float x, float y, float w, float h, float sw, float sh)
    {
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
        bool paused = chosen && !IntroPopup.IsOpen && Cursor.lockState != CursorLockMode.Locked && !buildMenuOpen && !PigPerks.OfferOpen && !WolfOfferOpen && !dead && !matchOver && !waitingLobby;
        var optionsMenu = GetComponent<OptionsMenu>();
        bool optionsOpen = optionsMenu != null && optionsMenu.Visible;   // the Options panel draws itself instead of the pause box

        if (paused && !optionsOpen)
        {
            pauseWanted = true;   // drawn by DrawPause, which has its own sheet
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
