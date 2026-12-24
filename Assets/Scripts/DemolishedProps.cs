using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Which pieces of scenery (PropField) have been taken down with the demolition hammer. The server adds the number of a piece to a
/// network list; every peer (also one that joins later) hides the pieces in the list. Lives on the DayNightCycle scene object.
/// </summary>
public class DemolishedProps : NetworkBehaviour
{
    private readonly NetworkList<int> removed = new NetworkList<int>();
    private readonly NetworkList<int> removedBushes = new NetworkList<int>();   // bushes the Wolf has blown away

    public override void OnNetworkSpawn()
    {
        removed.OnListChanged += OnChanged;
        removedBushes.OnListChanged += OnBushesChanged;
        ApplyAll();
    }

    public override void OnNetworkDespawn() { removed.OnListChanged -= OnChanged; removedBushes.OnListChanged -= OnBushesChanged; }

    private void OnBushesChanged(NetworkListEvent<int> e) => ApplyBushes();

    private void ApplyBushes()
    {
        var bushes = FindAnyObjectByType<BushField>();
        if (bushes == null) return;
        bushes.EnsureGenerated();
        foreach (int id in removedBushes) bushes.SetRemoved(id);
    }

    /// <summary>Server only: a bush has been blown away.</summary>
    public void ServerRemoveBush(int index)
    {
        if (!IsServer || !IsSpawned) return;
        foreach (int other in removedBushes) if (other == index) return;
        removedBushes.Add(index);
    }

    private void OnChanged(NetworkListEvent<int> e)
    {
        var props = FindAnyObjectByType<PropField>();
        if (props == null) return;
        if (e.Type == NetworkListEvent<int>.EventType.Add) props.SetRemoved(e.Value); else ApplyAll();
    }

    private void ApplyAll()
    {
        ApplyBushes();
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
