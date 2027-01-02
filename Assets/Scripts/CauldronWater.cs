using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The cauldron: a firepit (same wood, E to light, the Wolf's breath puts it out, warm on a freezing night) with a pot on it. Pigs pour in buckets of water; once it is full it
/// boils while the fire burns (a dead fire only stops it, nothing is lost). Boiling water can be taken out only over a burning fire, one bucket, and that empties the pot.
/// </summary>
public partial class BuildingPiece
{
    [Header("Cauldron (all numbers PROVISIONAL)")]
    [SerializeField] private int cauldronBuckets = 2;
    [SerializeField] private float cauldronBoilSeconds = 45f;

    private readonly NetworkVariable<byte> potWater = new NetworkVariable<byte>(0);      // buckets of water in the pot
    private readonly NetworkVariable<float> potHeat = new NetworkVariable<float>(0f);    // 0 = cold, 1 = boiling
    private float heat, nextHeatSync;   // server

    public bool IsCauldron => Kind == BuildCatalog.PieceKind.Cauldron;
    public int PotWater => potWater.Value;
    public int PotBuckets => cauldronBuckets;
    public float PotHeat => potHeat.Value;
    public bool PotFull => potWater.Value >= cauldronBuckets;
    public bool PotReady => IsCauldron && PotFull && potHeat.Value >= 1f && FireLit;

    /// <summary>What E does with the pot for this Pig: 1 = pour the water in, 2 = take a bucket of boiling water, 0 = nothing (E tends the fire).</summary>
    public int PotAction(FirstPersonController pig) => !IsCauldron || pig == null || Collapsing ? 0 : pig.Bucket == FirstPersonController.BucketKind.Water && !PotFull ? 1 : !pig.CarriesBucket && PotReady ? 2 : 0;

    public void RequestPot() { if (IsSpawned && IsCauldron) PotRpc(); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PotRpc(RpcParams rpcParams = default)
    {
        if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
        var player = client.PlayerObject;
        if (!player.TryGetComponent(out FirstPersonController pig) || !pig.enabled || !player.TryGetComponent(out Health health) || !health.IsAlive) return;   // the Wolf has no enabled Pig controller
        if (Vector3.Distance(player.transform.position, transform.position) > 6f) return;
        int action = PotAction(pig);
        if (action == 1) { pig.ServerEmptyBucket(); potWater.Value++; }
        else if (action == 2 && pig.ServerGiveBucket(FirstPersonController.BucketKind.Boiling)) { potWater.Value = 0; heat = 0f; potHeat.Value = 0f; }
    }

    private void ServerPotTick()
    {
        if (!PotFull || !FireLit || potHeat.Value >= 1f) return;
        heat = Mathf.Min(1f, heat + Time.deltaTime / Mathf.Max(0.1f, cauldronBoilSeconds));
        if (heat >= 1f || Time.time >= nextHeatSync) { nextHeatSync = Time.time + 0.5f; potHeat.Value = heat; }
    }

    /// <summary>The line about the water for a Pig that looks at the cauldron.</summary>
    public string PotText(FirstPersonController pig)
    {
        int action = PotAction(pig);
        if (action == 1) return "PRESS E TO POUR THE WATER IN  (" + PotWater + " / " + PotBuckets + ")";
        if (action == 2) return "PRESS E TO TAKE THE BOILING WATER";
        if (!PotFull) return "NEEDS WATER  " + PotWater + " / " + PotBuckets + "  (bring a bucket from a well)";
        if (potHeat.Value >= 1f) return FireLit ? "THE WATER IS BOILING" : "THE WATER IS READY, BUT THE FIRE IS OUT";
        return (FireLit ? "BOILING  " : "THE FIRE IS OUT  ") + Mathf.FloorToInt(potHeat.Value * 100f) + "%";
    }
}
