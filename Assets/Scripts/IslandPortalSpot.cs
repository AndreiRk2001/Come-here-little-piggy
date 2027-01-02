using UnityEngine;

/// <summary>
/// One of the places where the portal to the Wolf's island may stand (scene object "PortalSpots": move, turn, add or delete them as you like). Every day the
/// game picks one at random. The blue arrow is the front of the portal: where the Wolf walks in and comes out. It must be in the forest; resources and
/// bushes keep away from it by themselves. Shown in the Scene view only.
/// </summary>
public class IslandPortalSpot : MonoBehaviour
{
    private void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one); Gizmos.color = new Color(0.5f, 0.75f, 1f);
        Gizmos.DrawWireCube(new Vector3(0f, 2f, 0f), new Vector3(7f, 4f, 2f));
        Gizmos.DrawLine(new Vector3(0f, 0.3f, 0f), new Vector3(0f, 0.3f, 4.5f)); Gizmos.DrawLine(new Vector3(0f, 0.3f, 4.5f), new Vector3(0.7f, 0.3f, 3.6f)); Gizmos.DrawLine(new Vector3(0f, 0.3f, 4.5f), new Vector3(-0.7f, 0.3f, 3.6f));
    }
}
