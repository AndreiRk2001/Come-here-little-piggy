using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Which pieces of scenery (PropField) have been taken down with the demolition hammer. The server adds the number of a piece to a
/// network list; every peer (also one that joins later) hides the pieces in the list. Lives on the DayNightCycle scene object.
/// </summary>
public class DemolishedProps : NetworkBehaviour
{
    private readonly NetworkList<int> removed = new NetworkList<int>();

    public override void OnNetworkSpawn()
    {
        removed.OnListChanged += OnChanged;
        ApplyAll();
    }

    public override void OnNetworkDespawn() => removed.OnListChanged -= OnChanged;

    private void OnChanged(NetworkListEvent<int> e)
    {
        var props = FindAnyObjectByType<PropField>();
        if (props == null) return;
        if (e.Type == NetworkListEvent<int>.EventType.Add) props.SetRemoved(e.Value); else ApplyAll();
    }

    private void ApplyAll()
    {
        var props = FindAnyObjectByType<PropField>();
        if (props == null) return;
        props.EnsureGenerated();
        foreach (int id in removed) props.SetRemoved(id);
    }

    /// <summary>Server only.</summary>
    public void ServerRemove(int id)
    {
        if (!IsServer || !IsSpawned) return;
        foreach (int other in removed) if (other == id) return;
        removed.Add(id);
    }
}
