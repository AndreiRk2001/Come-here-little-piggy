using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Wolf's slash attack. Separate from Health (it only calls Health.TakeDamage on the server) and
/// from WolfController (it only reads whether that controller is the active one).
///
/// Flow: the owning client presses Left Mouse (a fresh press, so holding the button does nothing and a
/// local cooldown applies) and asks the server to attack. The SERVER re-checks that this player is the Wolf
/// and that its own cooldown has passed, then tests a thin box in front of the Wolf with OverlapBox and
/// damages each player it finds exactly once (never the Wolf itself). Finally every peer shows the same box
/// as a brief visual cube. Damage is never decided on a client.
/// </summary>
[RequireComponent(typeof(WolfController))]
public class WolfAttack : NetworkBehaviour
{
    [Header("Damage")]
    [SerializeField] private int damage = 20;
    [Tooltip("Seconds between attacks. Enforced on the server as well as on the client.")]
    [SerializeField] private float cooldown = 1f;

    [Header("Slash hitboxes: ONE attack made of three boxes (in front of the Wolf, follows its facing direction)")]
    [Tooltip("Width (x), LENGTH along the claw (y) and depth (z) of EACH of the three claw boxes, before tilting.")]
    [SerializeField] private Vector3 pieceSize = new Vector3(0.4f, 2.3f, 1.4f);
    [Tooltip("Sideways distance between neighbouring claw boxes.")]
    [SerializeField] private float pieceSpacing = 0.9f;
    [Tooltip("Each claw box is lower than its left neighbour by this much, so the three step down diagonally like claw marks.")]
    [SerializeField] private float pieceStaggerY = 0.25f;
    [Tooltip("Tilt of every claw (degrees around the forward axis); negative leans the top to the right, like the reference image.")]
    [SerializeField] private float pieceRollDegrees = -38f;
    [Header("Claw visual (the reference image, drawn where the boxes are)")]
    [SerializeField] private Texture2D clawTexture;
    [SerializeField] private Vector2 clawVisualSize = new Vector2(3.3f, 3.3f);
    [Tooltip("Distance from the Wolf's centre line to the middle of the middle box.")]
    [SerializeField] private float slashForward = 1.7f;
    [Tooltip("Height of the slash's middle above the Wolf's feet.")]
    [SerializeField] private float slashHeightAboveFeet = 1.1f;
    [Tooltip("Time the claw marks take to be drawn from left to right.")]
    [SerializeField] private float clawRevealSeconds = 0.15f;
    [Tooltip("How long the finished claw marks stay before disappearing.")]
    [SerializeField] private float clawHoldSeconds = 0.1f;

    private WolfController wolf;
    private Health ownHealth;
    private PlayerCharacter character;
    private CharacterController controller;
    private Material slashMaterial;

    private float nextLocalAttackTime;      // owner-side cooldown
    private float lastServerAttackTime = -999f; // server-side cooldown for this Wolf

    private void Awake()
    {
        wolf = GetComponent<WolfController>();
        ownHealth = GetComponent<Health>();
        character = GetComponent<PlayerCharacter>();
        controller = GetComponent<CharacterController>();
    }

    public override void OnDestroy()
    {
        if (slashMaterial != null) Destroy(slashMaterial);
        base.OnDestroy(); // NetworkBehaviour's own cleanup must still run
    }

    private void Update()
    {
        // Only the owning client of a Wolf that is in play (character chosen, cursor locked / not paused).
        if (!IsSpawned || !IsOwner || !wolf.enabled) return;
        if (character != null && !character.HasChosen) return;
        if (Cursor.lockState != CursorLockMode.Locked) return;

        var mouse = Mouse.current;
        if (mouse == null) return;

        // wasPressedThisFrame: holding the button does not repeat the attack.
        if (mouse.leftButton.wasPressedThisFrame && Time.time >= nextLocalAttackTime)
        {
            nextLocalAttackTime = Time.time + cooldown;
            AttackRpc();
        }
    }

    // ------------------------------------------------------------------ server

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void AttackRpc()
    {
        // Authority: a client can only ask. Anyone who is not the active Wolf, or who is still on cooldown, is ignored.
        if (!wolf.enabled) return;
        if (character != null && !character.HasChosen) return;
        if (Time.time - lastServerAttackTime < cooldown - 0.1f) return; // small tolerance for network jitter
        lastServerAttackTime = Time.time;

        GetSlashBox(out Vector3 center, out Quaternion rotation);

        Physics.SyncTransforms(); // make sure remote players' colliders are where their transforms are

        // All three boxes are tested in this one call, and share ONE "already hit" set: a player touched by
        // two or three of the boxes is still damaged exactly once for this attack.
        var alreadyHit = new HashSet<Health>();
        // Buildings: the three boxes together may damage at most ONE building piece (the closest one they touch).
        BuildingPiece closestPiece = null;
        float closestPieceDistance = float.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            GetPiece(i, center, rotation, out Vector3 piecePos, out Quaternion pieceRot);
            var colliders = Physics.OverlapBox(piecePos, pieceSize * 0.5f, pieceRot, ~0, QueryTriggerInteraction.Ignore);
            foreach (var col in colliders)
            {
                var building = col.GetComponentInParent<BuildingPiece>();
                if (building != null)
                {
                    float distance = Vector3.Distance(col.ClosestPoint(transform.position), transform.position);
                    if (distance < closestPieceDistance) { closestPieceDistance = distance; closestPiece = building; }
                    continue;
                }

                var target = col.GetComponentInParent<Health>();
                if (target == null || target == ownHealth) continue;                 // not a player / the Wolf itself
                if (!alreadyHit.Add(target)) continue;                               // already damaged by this attack
                if (target.TryGetComponent(out PlayerCharacter targetCharacter) && !targetCharacter.HasChosen) continue; // not in the game yet
                bool wasAlive = target.IsAlive;
                target.TakeDamage(damage, DeathCause.Wolf);
                // The Wolf ate a Pig: that (and only that) restores one Hunger segment.
                if (wasAlive && !target.IsAlive && TryGetComponent(out Hunger ownHunger)) ownHunger.ServerFeedWolf();
            }
        }

        if (closestPiece != null) closestPiece.ServerDamage(damage);   // the same damage as against a Pig

        ShowSlashRpc(center, rotation);
    }

    // ------------------------------------------------------------------ read-only info for the F3 debug view
    // The debug view draws the boxes with the SAME functions the real attack uses (GetSlashBox / GetPiece / pieceSize);
    // nothing here is a copy of the hitbox geometry.

    public int Damage => damage;
    public float Cooldown => cooldown;
    public Vector3 HitboxSize => pieceSize;
    public float PieceSpacing => pieceSpacing;
    public float PieceStagger => pieceStaggerY;
    public float PieceRoll => pieceRollDegrees;
    public float SlashForward => slashForward;
    public float SlashHeight => slashHeightAboveFeet;

    /// <summary>The three boxes as they would be if the Wolf attacked right now.</summary>
    public void GetCurrentBoxes(Vector3[] centers, Quaternion[] rotations)
    {
        GetSlashBox(out Vector3 center, out Quaternion rotation);
        for (int i = 0; i < 3; i++) GetPiece(i, center, rotation, out centers[i], out rotations[i]);
    }

    /// <summary>The three boxes of the most recent attack (exactly what the server tested). LastAttackTime is -1 if none yet.</summary>
    public void GetLastAttackBoxes(Vector3[] centers, Quaternion[] rotations)
    {
        for (int i = 0; i < 3; i++) GetPiece(i, lastAttackCenter, lastAttackRotation, out centers[i], out rotations[i]);
    }

    public float LastAttackTime { get; private set; } = -1f;
    private Vector3 lastAttackCenter;
    private Quaternion lastAttackRotation = Quaternion.identity;

    private void GetSlashBox(out Vector3 center, out Quaternion rotation)
    {
        float feetY = transform.position.y + controller.center.y - controller.height * 0.5f;
        rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f); // yaw only: the slash stays level
        center = transform.position + rotation * Vector3.forward * slashForward;
        center.y = feetY + slashHeightAboveFeet;
    }

    /// <summary>
    /// Piece 0 = left, 1 = middle, 2 = right claw. All three lean the same way (like the three marks in the
    /// reference image) and step down from left to right.
    /// </summary>
    private void GetPiece(int index, Vector3 center, Quaternion rotation, out Vector3 position, out Quaternion pieceRotation)
    {
        float side = index - 1; // -1, 0, +1
        var local = new Vector3(side * pieceSpacing, -side * pieceStaggerY, 0f);
        position = center + rotation * local;
        pieceRotation = rotation * Quaternion.Euler(0f, 0f, pieceRollDegrees);
    }

    // ------------------------------------------------------------------ visual (every peer)

    [Rpc(SendTo.Everyone)]
    private void ShowSlashRpc(Vector3 center, Quaternion rotation)
    {
        // Remember where this attack's boxes were (for the F3 debug view); same values on every peer.
        lastAttackCenter = center; lastAttackRotation = rotation; LastAttackTime = Time.time;

        if (slashMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                // Transparent, double-sided, textured with the claw-mark image (black marks, transparent elsewhere).
                slashMaterial = new Material(shader);
                slashMaterial.SetFloat("_Surface", 1f);
                slashMaterial.SetFloat("_Blend", 0f);
                slashMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                slashMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                slashMaterial.SetFloat("_ZWrite", 0f);
                slashMaterial.SetFloat("_Cull", 0f);
                slashMaterial.SetOverrideTag("RenderType", "Transparent");
                slashMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                slashMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                if (clawTexture != null) slashMaterial.SetTexture("_BaseMap", clawTexture);
                slashMaterial.SetColor("_BaseColor", Color.white);
            }
        }

        // One quad showing the reference image, centred on the slash. It is visual only; the damage comes from
        // the three claw boxes tested on the server.
        var mark = new GameObject("WolfClawMark");
        mark.transform.SetPositionAndRotation(center, rotation);
        mark.transform.localScale = new Vector3(clawVisualSize.x, clawVisualSize.y, 1f);
        mark.AddComponent<MeshFilter>();
        var renderer = mark.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (slashMaterial != null) renderer.sharedMaterial = slashMaterial;
        // Drawn from the Wolf's left to its right, then removed shortly after it is complete.
        mark.AddComponent<ClawMarkReveal>().Begin(clawRevealSeconds, clawHoldSeconds);
    }
}
