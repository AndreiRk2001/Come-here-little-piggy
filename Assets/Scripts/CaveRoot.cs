using UnityEngine;

/// <summary>
/// The wolf's cave: a closed room far outside the playable area (built by hand in the scene, see the "Cave" object), reached by
/// walking into the cave mouth in the forest. This component only knows the important places. Nothing here is networked:
/// the teleport is done by the player who walks in (players move themselves); the fur and the pickaxe are handled by CaveSystem.
/// </summary>
public class CaveRoot : MonoBehaviour
{
    [Tooltip("Where a player appears inside the room.")]
    public Transform roomSpawn;
    [Tooltip("Where a player appears outside, in front of the cave mouth.")]
    public Transform outsideSpawn;
    [Tooltip("The wolf fur lying on the bed.")]
    public Transform furItem;
    [Tooltip("The pickaxe on the table.")]
    public Transform pickaxeItem;
    [Tooltip("A box that covers the whole room (everything inside counts as 'in the cave').")]
    public BoxCollider roomBounds;

    public bool Contains(Vector3 position) => roomBounds != null && roomBounds.bounds.Contains(position);

    /// <summary>Moves a player (its own copy: players are owner-authoritative) to a place and direction.</summary>
    public static void Teleport(GameObject player, Vector3 position, float yaw)
    {
        var controller = player.GetComponent<CharacterController>();
        if (controller != null) controller.enabled = false;   // a CharacterController ignores direct position changes while enabled
        player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        if (controller != null) controller.enabled = true;
        if (player.TryGetComponent(out Unity.Netcode.Components.NetworkTransform nt)) nt.Teleport(position, player.transform.rotation, player.transform.localScale);
    }
}
