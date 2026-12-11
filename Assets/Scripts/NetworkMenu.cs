using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Minimal local Host / Join menu with a 4-player cap.
/// In the Editor with Multiplayer Play Mode, the main Editor auto-hosts and the
/// additional Editor instances auto-join, so one press of Play starts all 4 players.
/// </summary>
public class NetworkMenu : MonoBehaviour
{
    [SerializeField] private int maxPlayers = 4;
    [Tooltip("Editor only: main Editor hosts, Multiplayer Play Mode instances join.")]
    [SerializeField] private bool autoStartInEditor = true;
    [SerializeField] private float clientStartDelay = 2f;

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

#if UNITY_EDITOR
        if (autoStartInEditor) StartCoroutine(AutoStart(nm));
#endif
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

    private void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        const float x = 11f, y = 50f, w = 180f, h = 32f;

        if (!nm.IsClient && !nm.IsServer)
        {
            if (GUI.Button(new Rect(x, y, w, h), "Host")) nm.StartHost();
            if (GUI.Button(new Rect(x, y + h + 6f, w, h), "Join (127.0.0.1)")) nm.StartClient();
            return;
        }

        string role = nm.IsHost ? "Host" : "Client";
        string players = nm.IsServer ? "  -  " + nm.ConnectedClientsIds.Count + "/" + maxPlayers + " players" : "";
        GUI.Label(new Rect(x, y, 320f, 24f), role + players);
    }
}
