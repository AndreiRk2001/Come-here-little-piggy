using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The server side of the cave: the wolf fur (one per day, for the first Pig that takes it; worn for a minute, the Wolf then only
/// sees its wearer from close) and the pickaxe (one per match; its owner gathers stone faster). Lives on the DayNightCycle scene
/// object (an in-scene NetworkObject), like the other scene-wide NetworkBehaviours.
/// </summary>
public class CaveSystem : NetworkBehaviour
{
    [SerializeField] private float furSeconds = 60f;
    [Tooltip("How close a Pig must be to the fur / the pickaxe to take it, metres.")]
    [SerializeField] private float takeDistance = 2.8f;

    private readonly NetworkVariable<int> furTakenDay = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<bool> pickaxeTaken = new NetworkVariable<bool>(false);
    private CaveRoot cave;
    private DayNightCycle cycle;

    public CaveRoot Cave { get { if (cave == null) cave = FindAnyObjectByType<CaveRoot>(); return cave; } }
    private int DayNumber { get { if (cycle == null) cycle = GetComponent<DayNightCycle>(); return cycle != null && cycle.IsReady ? cycle.PhaseIndex / 2 : 0; } }
    public bool FurAvailable => furTakenDay.Value != DayNumber;
    public bool PickaxeAvailable => !pickaxeTaken.Value;

    private void Update()
    {
        // the things on show: gone when somebody has taken them (the fur comes back with the next day)
        var c = Cave;
        if (c == null || !IsSpawned) return;
        if (c.furItem != null && c.furItem.gameObject.activeSelf != FurAvailable) c.furItem.gameObject.SetActive(FurAvailable);
        if (c.pickaxeItem != null && c.pickaxeItem.gameObject.activeSelf != PickaxeAvailable) c.pickaxeItem.gameObject.SetActive(PickaxeAvailable);
    }

    /// <summary>What a Pig standing here could take: 0 nothing, 1 the fur, 2 the pickaxe (also when it is already gone: it then says so).</summary>
    public int Nearby(Vector3 position)
    {
        var c = Cave;
        if (c == null || !c.Contains(position)) return 0;
        if (c.furItem != null && Flat(c.furItem.position, position) <= takeDistance) return 1;
        if (c.pickaxeItem != null && Flat(c.pickaxeItem.position, position) <= takeDistance) return 2;
        return 0;
    }

    private static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

    public void RequestTake(int what) { if (IsSpawned) TakeRpc(what); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void TakeRpc(int what, RpcParams rpcParams = default)
    {
        if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
        var player = client.PlayerObject;
        if (!player.TryGetComponent(out FirstPersonController pig) || !pig.enabled) return;                 // Pigs only
        if (player.TryGetComponent(out Health health) && !health.IsAlive) return;
        if (Nearby(player.transform.position) != what) return;
        if (what == 1 && FurAvailable) { furTakenDay.Value = DayNumber; pig.ServerGiveFur(furSeconds); }
        else if (what == 2 && PickaxeAvailable) { pickaxeTaken.Value = true; pig.ServerGivePickaxe(); }
    }
}
