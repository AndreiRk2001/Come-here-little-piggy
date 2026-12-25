using UnityEngine;

/// <summary>
/// A walk-through zone of the cave: the cave mouth (takes you into the room) or the exit (takes you back outside). Only the local
/// player's own copy is moved. A short pause stops it from sending you back and forth.
/// </summary>
public class CaveTrigger : MonoBehaviour
{
    public enum Kind { Entrance, Exit }
    public Kind kind;
    public CaveRoot cave;
    public BoxCollider zone;
    private float nextAllowed;

    private void Update()
    {
        if (cave == null || zone == null || Time.time < nextAllowed) return;
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null) return;
        var player = nm.LocalClient.PlayerObject;
        if (!player.TryGetComponent(out PlayerCharacter pc) || !pc.HasChosen) return;
        if (player.TryGetComponent(out Health health) && !health.IsAlive) return;
        if (!zone.bounds.Contains(player.transform.position)) return;
        var target = kind == Kind.Entrance ? cave.roomSpawn : cave.outsideSpawn;
        if (target == null) return;
        nextAllowed = Time.time + 1.5f;
        CaveRoot.Teleport(player.gameObject, target.position, target.eulerAngles.y);
    }
}
