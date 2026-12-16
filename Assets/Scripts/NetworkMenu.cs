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

    private void Start()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) { Debug.LogError("NetworkMenu: no NetworkManager in the scene."); return; }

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
        if (autoStartInEditor) StartCoroutine(AutoStart(nm));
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

    private void OnNetworkStopped(bool wasHost)
    {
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

        const float x = 11f, y = 50f, w = 180f, h = 32f;
        bool connected = nm.IsClient || nm.IsServer;

        // ---- Main menu (not connected) ----
        if (!connected && !nm.ShutdownInProgress)
        {
            isDisconnecting = false; // safety net: nothing is running any more
            if (GUI.Button(new Rect(x, y, w, h), "Host")) { statusMessage = ""; requestedDisconnect = false; nm.StartHost(); }
            if (GUI.Button(new Rect(x, y + h + 6f, w, h), "Join (127.0.0.1)")) { statusMessage = ""; requestedDisconnect = false; nm.StartClient(); }
            if (!string.IsNullOrEmpty(statusMessage))
                GUI.Label(new Rect(x, y + 2f * (h + 6f), 320f, 24f), statusMessage);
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

        string leaveLabel = nm.IsHost ? "Close session" : "Disconnect";

        bool chosen = TryGetLocalCharacter(nm, out var local) && local.HasChosen;
        // Esc frees the cursor (pause menu), but not while the build menu is what freed it.
        bool buildMenuOpen = local != null && local.TryGetComponent(out BuildSystem build) && build.MenuOpen;
        // ...and not while the death screen (which has its own Disconnect button) is up.
        bool dead = local != null && local.TryGetComponent(out DeathSystem death) && death.IsDead;
        var matchState = FindAnyObjectByType<MatchState>();
        bool matchOver = matchState != null && matchState.IsOver;     // the result screen has its own button
        bool paused = chosen && Cursor.lockState != CursorLockMode.Locked && !buildMenuOpen && !dead && !matchOver;

        if (paused)
        {
            // Pause menu (Esc)
            const float pw = 260f, ph = 170f;
            var box = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            GUI.Box(box, "Paused");
            if (GUI.Button(new Rect(box.x + 20f, box.y + 40f, pw - 40f, 40f), "Resume"))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (GUI.Button(new Rect(box.x + 20f, box.y + 95f, pw - 40f, 40f), leaveLabel))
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
