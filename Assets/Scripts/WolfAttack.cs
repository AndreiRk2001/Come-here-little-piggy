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

    [Header("Slash hitbox (in front of the Wolf, follows its facing direction)")]
    [Tooltip("Width (x), height (y) and depth (z) of the slash box.")]
    [SerializeField] private Vector3 slashSize = new Vector3(3f, 1f, 1.4f);
    [Tooltip("Distance from the Wolf's centre line to the middle of the box.")]
    [SerializeField] private float slashForward = 1.7f;
    [Tooltip("Height of the box's middle above the Wolf's feet.")]
    [SerializeField] private float slashHeightAboveFeet = 1f;
    [Tooltip("How long the slash cube stays visible.")]
    [SerializeField] private float slashVisibleSeconds = 0.2f;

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
        var colliders = Physics.OverlapBox(center, slashSize * 0.5f, rotation, ~0, QueryTriggerInteraction.Ignore);

        var alreadyHit = new HashSet<Health>(); // one attack damages each player at most once
        foreach (var col in colliders)
        {
            var target = col.GetComponentInParent<Health>();
            if (target == null || target == ownHealth) continue;                 // not a player / the Wolf itself
            if (!alreadyHit.Add(target)) continue;                               // already damaged by this attack
            if (target.TryGetComponent(out PlayerCharacter targetCharacter) && !targetCharacter.HasChosen) continue; // not in the game yet
            target.TakeDamage(damage);
        }

        ShowSlashRpc(center, rotation);
    }

    private void GetSlashBox(out Vector3 center, out Quaternion rotation)
    {
        float feetY = transform.position.y + controller.center.y - controller.height * 0.5f;
        rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f); // yaw only: the slash stays level
        center = transform.position + rotation * Vector3.forward * slashForward;
        center.y = feetY + slashHeightAboveFeet;
    }

    // ------------------------------------------------------------------ visual (every peer)

    [Rpc(SendTo.Everyone)]
    private void ShowSlashRpc(Vector3 center, Quaternion rotation)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var col = cube.GetComponent<Collider>();
        col.enabled = false;
        Destroy(col); // purely visual: the cube never takes part in physics

        cube.name = "WolfSlash";
        cube.transform.SetPositionAndRotation(center, rotation);
        cube.transform.localScale = slashSize;

        if (slashMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null) slashMaterial = new Material(shader) { color = new Color(1f, 0.95f, 0.55f, 1f) };
        }
        if (slashMaterial != null) cube.GetComponent<Renderer>().sharedMaterial = slashMaterial;

        Destroy(cube, slashVisibleSeconds);
    }
}
