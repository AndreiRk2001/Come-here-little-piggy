using UnityEngine;

/// <summary>
/// The Forest Zone: the part of the map where the Wolf must stay during the day.
///
/// The playable ground is 100 x 100 m, but the FOREST is only the ring of trees around the open arena where the
/// players spawn: ForestGenerator keeps a circular clearing (clearRadius, about 28 m) free of trees and fills the
/// rest, out to its half extent, with them. So the zone is that ring: farther than innerRadius from the centre and
/// inside a square of outerHalfExtent. By default both numbers are read from the ForestGenerator so the zone always
/// matches the trees; untick "Use Forest Generator" to type your own. The shape is drawn as gizmos in the Scene view.
///
/// This class only answers geometry questions; DayNightCycle decides WHEN the zone applies.
/// </summary>
public class ForestZone : MonoBehaviour
{
    [Header("Source")]
    [Tooltip("Read the outer edge and the clearing radius from the ForestGenerator, so the zone matches the real trees.")]
    [SerializeField] private bool useForestGenerator = true;
    [SerializeField] private ForestGenerator forest;
    [Tooltip("How far inside the forest's outer edge the Wolf must stay (it cannot stand in the tree wall at the edge).")]
    [SerializeField] private float edgeMargin = 1f;

    [Header("Manual shape (used when 'Use Forest Generator' is off)")]
    [SerializeField] private Vector2 center = Vector2.zero;
    [Tooltip("Half the side length of the square outer boundary.")]
    [SerializeField] private float outerHalfExtent = 49f;
    [Tooltip("Radius of the open arena in the middle that is NOT forest.")]
    [SerializeField] private float innerRadius = 28f;

    private void Awake() => Resolve();

    private void Resolve()
    {
        if (!useForestGenerator) return;
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        if (forest == null) return;
        outerHalfExtent = forest.HalfExtent - edgeMargin;
        innerRadius = forest.ClearRadius;
        center = new Vector2(forest.transform.position.x, forest.transform.position.z);
    }

    public float OuterHalfExtent => outerHalfExtent;
    public float InnerRadius => useForestGenerator && forest != null ? forest.MeanPlainRadius : innerRadius;
    /// <summary>Radius of the open plain in the direction of this world point (the plain is not always a circle).</summary>
    public float PlainRadiusAt(Vector3 point)
    {
        if (useForestGenerator && forest != null) return forest.PlainRadiusToward(point.x, point.z);
        return innerRadius;
    }
    public Vector2 Center => center;

    [Tooltip("During the day the Wolf is kept this many metres inside the forest side of the border, so its eyes stay behind the whole band of fog and it cannot look out across the plain (the band is centred on the border).")]
    [SerializeField] private float wolfInset = 2.4f;
    public float WolfInset => wolfInset;

    /// <summary>True if the point (ground plane only) is inside the zone, allowing "tolerance" metres of slack.</summary>
    public bool Contains(Vector3 point, float tolerance = 0f, float inset = 0f)
    {
        float dx = point.x - center.x, dz = point.z - center.y;
        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) > outerHalfExtent + tolerance) return false;
        return Mathf.Sqrt(dx * dx + dz * dz) >= PlainRadiusAt(point) + inset - tolerance;
    }

    /// <summary>The closest point of the zone to this point (height is kept).</summary>
    public Vector3 Clamp(Vector3 point, float inset = 0f)
    {
        float dx = Mathf.Clamp(point.x - center.x, -outerHalfExtent, outerHalfExtent);
        float dz = Mathf.Clamp(point.z - center.y, -outerHalfExtent, outerHalfExtent);
        float r = Mathf.Sqrt(dx * dx + dz * dz);
        float inner = PlainRadiusAt(new Vector3(center.x + dx, 0f, center.y + dz)) + inset;
        if (r < inner)
        {
            if (r < 1e-4f) { dx = 1f; dz = 0f; r = 1f; }
            float k = inner / r;
            dx *= k; dz *= k;
        }
        return new Vector3(center.x + dx, point.y, center.y + dz);
    }

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) Resolve();
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.9f);
        var c = new Vector3(center.x, 0.2f, center.y);
        Gizmos.DrawWireCube(c, new Vector3(outerHalfExtent * 2f, 0.1f, outerHalfExtent * 2f));
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.9f);
        const int steps = 64;
        Vector3 prev = c + new Vector3(innerRadius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            var p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * innerRadius;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
