using UnityEngine;

/// <summary>
/// Marks the trigger box in front of a ladder (BuildingPiece adds it). A Pig inside it can climb: W up, S down
/// (see FirstPersonController). Forward points away from the wall the ladder leans on.
/// </summary>
public class LadderZone : MonoBehaviour
{
    public const float Height = 2.75f;
    /// <summary>Away from the wall (the side you climb from).</summary>
    public Vector3 Forward => transform.forward;
    public float BaseY => transform.position.y;
    public float TopY => transform.position.y + Height;

    private Collider[] rails;
    /// <summary>The solid parts of the ladder piece (rails): the climbing Pig ignores them so it can reach the top and step over.</summary>
    public Collider[] Rails
    {
        get
        {
            if (rails == null)
            {
                var list = new System.Collections.Generic.List<Collider>();
                var piece = GetComponentInParent<BuildingPiece>();
                if (piece != null) foreach (var c in piece.GetComponentsInChildren<Collider>()) if (!c.isTrigger) list.Add(c);
                rails = list.ToArray();
            }
            return rails;
        }
    }
}
