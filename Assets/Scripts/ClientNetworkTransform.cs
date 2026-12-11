using Unity.Netcode.Components;

/// <summary>
/// NetworkTransform where the owning client is authoritative over its own position/rotation.
/// Fine for a local/co-op prototype; switch back to server authority if cheating matters.
/// </summary>
public class ClientNetworkTransform : NetworkTransform
{
    protected override bool OnIsServerAuthoritative() => false;
}
