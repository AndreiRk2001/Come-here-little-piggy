using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A Pig inside a hay pile that a Pig built (E at the pile): hidden like in a bush, only its ears stick out. The server decides who is in which pile (one Pig per
/// pile, any living Pig); moving leaves it, next to the pile. A slash throws the Pig out. The hay teleport starts and ends in here (PigActiveSkills).
/// </summary>
public partial class FirstPersonController
{
    private readonly NetworkVariable<ulong> hiddenPile = new NetworkVariable<ulong>(0UL);   // network id of the pile, 0 = in none; only the server writes it
    public bool InPile => IsSpawned && hiddenPile.Value != 0UL;
    /// <summary>The pile this Pig hides in, or null.</summary>
    public BuildingPiece HiddenPile => InPile ? PileOf(hiddenPile.Value) : null;

    private BuildingPiece PileOf(ulong id) =>
        NetworkManager != null && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var found) && found.TryGetComponent(out BuildingPiece pile) && pile.Kind == BuildCatalog.PieceKind.HayPile && !pile.Collapsing ? pile : null;

    /// <summary>The Pig that hides in this pile, or null.</summary>
    public static FirstPersonController PigIn(BuildingPiece pile)
    {
        if (pile == null || pile.Kind != BuildCatalog.PieceKind.HayPile) return null;
        foreach (var pig in FindObjectsByType<FirstPersonController>()) if (pig.InPile && pig.hiddenPile.Value == pile.NetworkObjectId) return pig;
        return null;
    }

    /// <summary>Owner: ask to get into this pile.</summary>
    public void RequestHide(BuildingPiece pile) { if (IsOwner && IsSpawned && !IsHiding && !Busy && pile != null) HidePileRpc(pile.NetworkObjectId); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void HidePileRpc(ulong id)
    {
        var pile = PileOf(id);
        if (pile == null || !enabled || health == null || !health.IsAlive || character == null || !character.HasChosen || Busy) return;
        if (FlatDistance(pile.transform.position, transform.position) > 6f || PigIn(pile) != null) return;   // a loose check; one Pig per pile
        hiddenPile.Value = id;
    }

    private void ServerHayTick()
    {
        if (hiddenPile.Value == 0UL) return;
        if (health == null || !health.IsAlive || character == null || !character.HasChosen || PileOf(hiddenPile.Value) == null) hiddenPile.Value = 0UL;   // dead, or the pile was broken
    }

    /// <summary>Server: out of the pile, next to it on this side.</summary>
    private void ServerLeavePile(Vector3 side)
    {
        var pile = PileOf(hiddenPile.Value); hiddenPile.Value = 0UL;
        if (pile != null) ArriveRpc(LandingSpot(pile, side));
    }

    private BuildingPiece seenThrough;   // owner: this pile is not drawn on its own screen while it sits inside (the shadow stays)
    private void OnPileChanged(ulong previous, ulong current)
    {
        if (!IsOwner) return;
        ShowPile(true);
        var pile = current != 0UL ? PileOf(current) : null; if (pile == null) return;
        seenThrough = pile; ShowPile(false);
        var at = pile.transform.position; at.y += transform.position.y - FeetY;
        CaveRoot.Teleport(gameObject, at, transform.eulerAngles.y);
        verticalVelocity = 0f; knockLeft = Vector3.zero; pushVelocity = Vector3.zero; moveReleased = false;
    }

    private void ShowPile(bool show)
    {
        if (seenThrough != null) foreach (var r in seenThrough.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = show ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        if (show) seenThrough = null;
    }

    /// <summary>Height (world) of the leaves over this point, where the ears of a Pig hidden in a bush come out.</summary>
    public float CoverHeight(Vector3 at)
    {
        if (Bushes == null || hiddenBush.Value < 0) return at.y;
        float surface = Bushes.SurfaceHeight(hiddenBush.Value, at.x, at.z);
        return surface < 0f ? Bushes.TopHeight(hiddenBush.Value) * 0.75f : surface;   // an ear just outside the leaves: use a typical height
    }
}
