using UnityEngine;

/// <summary>
/// A floating island the Wolf can visit during the day (built by hand in the scene, object "WolfIsland", far beyond what any camera can see, so it
/// and the plain never see each other). This component only knows the important places; the rules are in IslandSystem. Move, add and delete the
/// decoration as you like: only the references below matter.
/// </summary>
public class WolfIsland : MonoBehaviour
{
    [Tooltip("Where the Wolf appears when it comes through the portal.")]
    public Transform spawn;
    [Tooltip("The middle of the way out (a portal on the island).")]
    public Transform exit;
    [Tooltip("Size of the way out, in the exit's own directions.")]
    public Vector3 exitSize = new Vector3(2.6f, 3.6f, 1f);
    [Tooltip("A box around the whole island, also well below it: whoever is inside counts as 'on the island'.")]
    public BoxCollider bounds;
    public IslandTree tree;
    [Tooltip("The great fire, if this is the fire island.")]
    public IslandFire fire;
    [Tooltip("The entrance in the forest that leads here.")]
    public IslandPortal portal;
    [Tooltip("The roots that defend the tree.")]
    public RootTentacle[] roots = new RootTentacle[0];
    [Tooltip("Somebody who falls this far below the island is put back on it, metres.")]
    public float fallDepth = 9f;

    public bool Contains(Vector3 position) => bounds != null && bounds.bounds.Contains(position);

    /// <summary>Is this point inside a box of this size around "gate" (turned with it)?</summary>
    public static bool InsideGate(Transform gate, Vector3 size, Vector3 point)
    {
        var l = Quaternion.Inverse(gate.rotation) * (point - gate.position);
        return Mathf.Abs(l.x) <= size.x * 0.5f && Mathf.Abs(l.y) <= size.y * 0.5f && Mathf.Abs(l.z) <= size.z * 0.5f;
    }
}
