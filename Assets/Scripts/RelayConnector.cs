using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

/// <summary>
/// Online connection through Unity Relay with a short join code. This is the only place that knows about Relay:
/// it prepares the transport, then NetworkMenu calls StartHost / StartClient as usual. To move to another transport
/// later (e.g. Steam) only this file and the calls to it in NetworkMenu change.
/// No fields on purpose (domain reload is disabled in this project).
/// </summary>
public static class RelayConnector
{
    private static async Task SignIn()
    {
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
            await UnityServices.InitializeAsync(new InitializationOptions().SetEnvironmentName("production"));   // the environment that exists in the Unity Cloud project (the editor's own setting can name one that does not exist)
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    /// <summary>Creates a Relay room for <paramref name="maxPlayers"/> players (the host included) and returns its join code.</summary>
    public static async Task<string> PrepareHost(NetworkManager nm, int maxPlayers)
    {
        await SignIn();
        Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
        string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
        var e = Endpoint(allocation.ServerEndpoints);
        nm.GetComponent<UnityTransport>().SetRelayServerData(e.Host, (ushort)e.Port, allocation.AllocationIdBytes, allocation.Key, allocation.ConnectionData, null, e.Secure);
        return code;
    }

    public static async Task PrepareClient(NetworkManager nm, string joinCode)
    {
        await SignIn();
        JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(joinCode.Trim().ToUpperInvariant());
        var e = Endpoint(allocation.ServerEndpoints);
        nm.GetComponent<UnityTransport>().SetRelayServerData(e.Host, (ushort)e.Port, allocation.AllocationIdBytes, allocation.Key, allocation.ConnectionData, allocation.HostConnectionData, e.Secure);
    }

    // Prefer the encrypted (DTLS) endpoint, fall back to plain UDP.
    private static RelayServerEndpoint Endpoint(System.Collections.Generic.List<RelayServerEndpoint> list)
    {
        foreach (var e in list) if (e.ConnectionType == "dtls") return e;
        return list[0];
    }

    /// <summary>Direct connection (same PC / LAN); also undoes any earlier Relay setup.</summary>
    public static void UseLocal(NetworkManager nm, string address = "127.0.0.1", ushort port = 7777)
    {
        nm.GetComponent<UnityTransport>().SetConnectionData(address, port);
    }
}
