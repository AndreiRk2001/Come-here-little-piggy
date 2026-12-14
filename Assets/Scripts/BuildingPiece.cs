using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A placed structure. One generic networked prefab serves every catalog item: the server sets which item it is
/// (and, for walls, which level it stands on) during spawn, and every peer builds the same boxes and colliders
/// from the shared BuildCatalog.
/// </summary>
public class BuildingPiece : NetworkBehaviour
{
    [SerializeField] private BuildCatalog catalog;

    // Server writes (during spawn); everyone reads.
    private readonly NetworkVariable<int> item = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<int> level = new NetworkVariable<int>(0);

    public int ItemIndex => item.Value;

    /// <summary>Wall: 1 = on a foundation, 2 = on a level-1 wall, ... Roof: the level of the walls under it. Foundation: 0.</summary>
    public int Level => level.Value;

    private int pendingItem = -1, pendingLevel;

    /// <summary>Server only, before Spawn(). Remembered here; the network values are written during spawn.</summary>
    public void ServerSetup(int itemIndex, int pieceLevel) { pendingItem = itemIndex; pendingLevel = pieceLevel; }

    public override void OnNetworkSpawn()
    {
        // A NetworkVariable may only be written once the object is spawned, so the server writes them here;
        // they are included in the spawn data every client receives.
        if (IsServer && pendingItem >= 0) { item.Value = pendingItem; level.Value = pendingLevel; }

        if (catalog == null || item.Value < 0 || item.Value >= catalog.items.Length) return;
        catalog.Build(catalog.items[item.Value], transform, true, null);
    }
}
