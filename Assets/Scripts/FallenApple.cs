using Unity.Netcode;
using UnityEngine;

/// <summary>
/// An apple lying on the ground. Spawned, timed out and consumed only by the server (AppleTrees decides when);
/// every client simply sees the networked object. The fall is a short deterministic drop computed from the server
/// time the apple fell at, so no per-frame position syncing is needed.
/// </summary>
public class FallenApple : NetworkBehaviour
{
    [SerializeField] private float radius = 0.17f;
    [SerializeField] private float gravity = 9.81f;

    private readonly NetworkVariable<float> ripeness = new NetworkVariable<float>(1f);
    private readonly NetworkVariable<int> slot = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<float> dropHeight = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<double> fellAt = new NetworkVariable<double>(0d);

    private float pendingRipeness; private int pendingSlot = -1; private float pendingDrop;
    private Transform visual;
    private Material material;
    private bool consumed;   // server only

    public int Slot => slot.Value;
    public double FellAt => fellAt.Value;
    public float FallSeconds => Mathf.Sqrt(2f * Mathf.Max(0f, dropHeight.Value) / gravity);
    public bool Landed => IsSpawned && NetworkManager.ServerTime.Time - fellAt.Value >= FallSeconds;

    /// <summary>Server only, before Spawn().</summary>
    public void ServerInit(int treeSlot, float ripenessAtFall, float height) { pendingSlot = treeSlot; pendingRipeness = ripenessAtFall; pendingDrop = height; }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            slot.Value = pendingSlot; ripeness.Value = pendingRipeness; dropHeight.Value = pendingDrop;
            fellAt.Value = NetworkManager.ServerTime.Time;
        }

        var go = new GameObject("AppleVisual") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        var r = go.AddComponent<MeshRenderer>();
        material = AppleTrees.MakeMaterial();
        AppleTrees.SetColor(material, AppleTrees.RipenessColor(ripeness.Value));
        r.sharedMaterial = material;
        go.transform.localScale = Vector3.one * radius * 2f * AppleTrees.GrowthScale(ripeness.Value);
        visual = go.transform;

        // tell the tree this apple came from that the apple is gone from its branch (every peer, incl. late joiners)
        var trees = FindAnyObjectByType<AppleTrees>();
        if (trees != null) trees.NotifyFell(slot.Value, fellAt.Value);
    }

    public override void OnNetworkDespawn() { if (material != null) Destroy(material); }

    private void Update()
    {
        if (!IsSpawned || visual == null) return;
        double t = NetworkManager.ServerTime.Time - fellAt.Value;
        float fallen = 0.5f * gravity * (float)(t * t);
        visual.localPosition = new Vector3(0f, Mathf.Max(0f, dropHeight.Value - fallen), 0f);
    }

    /// <summary>Server only. True exactly once: the first caller gets the apple, anyone after that gets nothing.</summary>
    public bool ServerTryConsume()
    {
        if (!IsServer || !IsSpawned || consumed || !Landed) return false;
        consumed = true;
        NetworkObject.Despawn(true);
        return true;
    }

    public bool ServerConsumed => consumed;
}
