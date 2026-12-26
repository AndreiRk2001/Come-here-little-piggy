using Unity.Netcode;
using UnityEngine;

/// <summary>
/// An apple that fell from a tree. The SERVER simulates it with a real Rigidbody (so it drops from where it hung, bounces
/// off branches' trunks, buildings and the ground and comes to rest); the NetworkTransform on the prefab sends its position to
/// everybody, whose own copy is kinematic and just follows. Spawning, timing out and consumption are server-only (AppleTrees
/// and PlayerInteractor); "landed" is a server-decided flag that clients read.
/// </summary>
public class FallenApple : NetworkBehaviour
{
    [Tooltip("Visual radius of the apple (25% smaller than before: 0.17 -> 0.1275).")]
    [SerializeField] private float radius = 0.1275f;
    [Header("Server physics")]
    [SerializeField] private float mass = 0.3f;
    [Tooltip("It counts as landed after being nearly still for this long.")]
    [SerializeField] private float settleSeconds = 0.4f;
    [SerializeField] private float settleSpeed = 0.15f;
    [Tooltip("If it rests this far above the ground (caught on something), it gets a small push to roll off.")]
    [SerializeField] private float stuckHeight = 0.6f;
    [SerializeField] private int maxNudges = 6;

    private readonly NetworkVariable<float> ripeness = new NetworkVariable<float>(1f);
    private readonly NetworkVariable<int> slot = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<double> fellAt = new NetworkVariable<double>(0d);
    private readonly NetworkVariable<bool> landed = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<bool> golden = new NetworkVariable<bool>(false);
    private bool pendingGolden;
    public bool Golden => golden.Value;

    private float pendingRipeness; private int pendingSlot = -1;
    private Material material;
    private Rigidbody body;
    private bool consumed;       // server only
    private float stillFor;      // server only
    private int nudges;          // server only

    public int Slot => slot.Value;
    public double FellAt => fellAt.Value;
    public bool Landed => IsSpawned && landed.Value;
    public bool ServerConsumed => consumed;
    /// <summary>Only a fully red apple can be eaten; one that was knocked down too early is just lost.</summary>
    public bool Ripe => ripeness.Value >= 0.999f;
    public float Radius => radius;

    /// <summary>Server only, before Spawn().</summary>
    public void ServerInit(int treeSlot, float ripenessAtFall, bool isGolden = false) { pendingSlot = treeSlot; pendingRipeness = ripenessAtFall; pendingGolden = isGolden; }

    private void Awake() => body = GetComponent<Rigidbody>();

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            slot.Value = pendingSlot; ripeness.Value = pendingRipeness; golden.Value = pendingGolden;
            fellAt.Value = NetworkManager.ServerTime.Time;
        }

        if (body != null)
        {
            body.mass = mass;
            body.isKinematic = !IsServer;            // only the server simulates; everyone else follows the synced position
            body.useGravity = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }
        var sphere = GetComponent<SphereCollider>();
        if (sphere != null) sphere.radius = radius * 1.2f;   // a touch bigger than the visual, so it is easy to aim at

        var go = new GameObject("AppleVisual") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        var r = go.AddComponent<MeshRenderer>();
        material = AppleTrees.MakeMaterial();
        AppleTrees.SetColor(material, AppleTrees.RipenessColor(ripeness.Value));
        if (golden.Value)
        {
            AppleTrees.SetColor(material, AppleTrees.GoldColor);
            if (material.HasProperty("_EmissionColor")) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", new Color(0.8f, 0.55f, 0.05f)); }
            var lg = new GameObject("GlowLight") { hideFlags = HideFlags.DontSave }; lg.transform.SetParent(transform, false);
            var light = lg.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1f, 0.85f, 0.3f); light.range = 3.5f; light.intensity = 0.9f; light.shadows = LightShadows.None;
        }
        r.sharedMaterial = material;
        go.transform.localScale = Vector3.one * radius * 2f * AppleTrees.GrowthScale(ripeness.Value) * (golden.Value ? 1.25f : 1f);

        // tell the tree this apple came from that the apple is gone from its branch (every peer, incl. late joiners)
        var trees = FindAnyObjectByType<AppleTrees>();
        if (trees != null) trees.NotifyFell(slot.Value, fellAt.Value);
    }

    public override void OnNetworkDespawn() { if (material != null) Destroy(material); }

    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned || body == null || body.isKinematic || landed.Value) return;

        if (body.linearVelocity.magnitude < settleSpeed) stillFor += Time.fixedDeltaTime; else stillFor = 0f;
        if (stillFor < settleSeconds) return;

        // nearly still: is it really lying on the ground, or caught on something (a building piece, a trunk)?
        bool onGround = false;
        foreach (var hit in Physics.RaycastAll(transform.position, Vector3.down, stuckHeight + radius, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.gameObject.name == "Ground") { onGround = true; break; }

        if (onGround || nudges >= maxNudges) { landed.Value = true; return; }
        nudges++; stillFor = 0f;
        var push = new Vector3(Random.Range(-1f, 1f), 0.3f, Random.Range(-1f, 1f)).normalized * 1.2f;
        body.AddForce(push, ForceMode.VelocityChange);   // roll off whatever it is stuck on
    }

    /// <summary>Server only. True exactly once: the first caller gets the apple, anyone after that gets nothing.</summary>
    public bool ServerTryConsume()
    {
        if (!IsServer || !IsSpawned || consumed || !landed.Value || !Ripe) return false;
        consumed = true;
        NetworkObject.Despawn(true);
        return true;
    }
}
