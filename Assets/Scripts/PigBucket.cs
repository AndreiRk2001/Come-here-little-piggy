using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The bucket a Pig carries: water from a well (Well) for the cauldron (BuildingPiece, CauldronWater), or boiling water out of it to throw on the Wolf.
/// It takes both hands (no tools, no gathering, no shield, no hiding) and slows the Pig down, no sprint. A slash of the Wolf spills it. The server owns what is in it.
/// </summary>
public partial class FirstPersonController
{
    public enum BucketKind : byte { None = 0, Water = 1, Boiling = 2 }

    [Header("Bucket and boiling water (all numbers PROVISIONAL)")]
    [Tooltip("Walking speed with a bucket, as a share of the normal one (and no sprint).")]
    [SerializeField] private float bucketWalkFactor = 0.75f;
    [Tooltip("How long E is held at a well.")]
    [SerializeField] private float bucketFillSeconds = 5f;
    [Tooltip("The boiling water reaches this far, metres, and this wide to each side of the crosshair, degrees.")]
    [SerializeField] private float scaldRange = 4f, scaldHalfAngle = 25f;
    [SerializeField] private int scaldDamage = 50;
    [SerializeField] private float scaldStunSeconds = 1f;

    private readonly NetworkVariable<byte> bucket = new NetworkVariable<byte>(0);
    public BucketKind Bucket => IsSpawned ? (BucketKind)bucket.Value : BucketKind.None;
    public bool CarriesBucket => Bucket != BucketKind.None;
    public float BucketFillSeconds => bucketFillSeconds;
    public float ScaldRange => scaldRange;

    private bool BucketAllowed => enabled && health != null && health.IsAlive && character != null && character.HasChosen;

    /// <summary>Server only. False if the Pig cannot take it now.</summary>
    public bool ServerGiveBucket(BucketKind kind)
    {
        if (!IsServer || kind == BucketKind.None || CarriesBucket || !BucketAllowed || Busy || ShieldUp) return false;
        bucket.Value = (byte)kind; return true;
    }

    /// <summary>Server only: the water went into the cauldron.</summary>
    public void ServerEmptyBucket() { if (IsServer) bucket.Value = 0; }

    /// <summary>Server only: a slash hit the Pig, the water is lost.</summary>
    public void ServerSpillBucket()
    {
        if (!IsServer || !CarriesBucket) return;
        bool hot = Bucket == BucketKind.Boiling; bucket.Value = 0; SplashRpc(transform.position + Vector3.up * 0.2f, Vector3.down + transform.forward * 0.5f, hot);
    }

    private void ServerBucketTick() { if (bucket.Value != 0 && !BucketAllowed) bucket.Value = 0; }

    /// <summary>Owner: throw out what is in the bucket, along the crosshair.</summary>
    public void RequestPour(Vector3 direction) { if (IsOwner && CarriesBucket && !IsStunned) PourRpc(direction); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void PourRpc(Vector3 direction)
    {
        if (!CarriesBucket || !BucketAllowed || IsStunned || float.IsNaN(direction.x) || float.IsNaN(direction.y) || float.IsNaN(direction.z) || direction.sqrMagnitude < 0.25f) return;
        direction.Normalize(); bool hot = Bucket == BucketKind.Boiling; bucket.Value = 0;
        Vector3 eye = transform.position + Vector3.up * 0.6f;   // the transform is the middle of the body
        SplashRpc(eye + direction * 0.4f, direction, hot);
        if (hot) ServerScald(eye, direction);
    }

    private void ServerScald(Vector3 eye, Vector3 direction)
    {
        Physics.SyncTransforms();
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p == null || !p.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf || !p.TryGetComponent(out Health life) || !life.IsAlive || !p.TryGetComponent(out CharacterController body)) continue;
            // the server sees a running Wolf a little behind: its body is looked for where it is about to be, like for a stone
            Vector3 centre = p.transform.position + body.center + wolf.ServerVelocity * 0.12f; float half = Mathf.Max(0f, body.height * 0.5f - body.radius); bool hit = false;
            for (int i = 0; i <= 4 && !hit; i++)
            {
                Vector3 to = centre + Vector3.up * Mathf.Lerp(-half, half, i / 4f) - eye; float d = to.magnitude;
                if (d - body.radius > scaldRange) continue;
                float wide = Mathf.Atan2(body.radius, Mathf.Max(0.1f, d)) * Mathf.Rad2Deg;   // the width of the body counts
                hit = (d < body.radius + 0.5f || Vector3.Angle(direction, to) <= scaldHalfAngle + wide) && !WaterBlocked(eye, to);
            }
            if (!hit) continue;
            life.TakeDamage(scaldDamage, DeathCause.Scald); wolf.ServerStun(scaldStunSeconds); wolf.ServerHitHard();
            if (p.TryGetComponent(out WolfAttack attack)) attack.ServerCancelBlow();
        }
    }

    /// <summary>Anything solid that is not a player stops the water.</summary>
    private static bool WaterBlocked(Vector3 from, Vector3 to)
    {
        foreach (var h in Physics.RaycastAll(from, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.GetComponentInParent<PlayerCharacter>() == null) return true;
        return false;
    }

    [Rpc(SendTo.Everyone)]
    private void SplashRpc(Vector3 from, Vector3 direction, bool hot) => WaterSplash.Spawn(from, direction, hot);

    // ------------------------------------------------------------------ the bucket you see: in front of the body, or in the owner's own view

    private GameObject bucketView; private BucketKind bucketShown; private Material bucketWood, bucketWater;

    private void UpdateBucketView()
    {
        var now = Bucket; if (bucketView != null && now == bucketShown) return;
        if (now == BucketKind.None) { if (bucketView != null) bucketView.SetActive(false); bucketShown = now; return; }
        if (bucketView == null)
        {
            if (!TryGetComponent(out CharacterModel model)) return;
            bucketWood = model.MakeToolMaterial(new Color(0.46f, 0.3f, 0.17f)); bucketWater = model.MakeToolMaterial(Color.white); if (bucketWood == null || bucketWater == null) return;
            bool mine = IsOwner && playerCamera != null;
            bucketView = new GameObject("Bucket") { hideFlags = HideFlags.DontSave }; bucketView.transform.SetParent(mine ? playerCamera.transform : transform, false);
            bucketView.transform.localPosition = mine ? new Vector3(0.05f, -0.43f, 0.85f) : new Vector3(0f, 0.02f, 0.62f); bucketView.transform.localRotation = mine ? Quaternion.Euler(-14f, 0f, 0f) : Quaternion.identity;
            void Disc(Material m, float y, float wide, float tall)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); DestroyImmediate(go.GetComponent<Collider>()); go.transform.SetParent(bucketView.transform, false);
                go.transform.localPosition = new Vector3(0f, y, 0f); go.transform.localScale = new Vector3(wide, tall * 0.5f, wide); var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; if (mine) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Disc(bucketWood, 0f, 0.42f, 0.34f); Disc(bucketWood, 0.15f, 0.46f, 0.05f); Disc(bucketWater, 0.17f, 0.37f, 0.03f);
        }
        bucketWater.SetColor("_BaseColor", now == BucketKind.Boiling ? new Color(0.92f, 0.96f, 1f) : new Color(0.25f, 0.55f, 0.85f));
        bucketView.SetActive(true); bucketShown = now;
    }

    public override void OnDestroy() { if (bucketView != null) Destroy(bucketView); if (bucketWood != null) Destroy(bucketWood); if (bucketWater != null) Destroy(bucketWater); base.OnDestroy(); }
}
