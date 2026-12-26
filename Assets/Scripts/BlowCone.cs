using UnityEngine;

/// <summary>
/// The Wolf's breath: a see-through cone that opens from its mouth and fades. Visual only (the push and the damage are decided
/// on the server by WolfAttack). While it blows, the cone follows where the Wolf looks and STOPS at whatever it meets: every
/// ray of its rim is cut at the first solid thing, so a wall or a tree is not seen through.
/// </summary>
public class BlowCone : MonoBehaviour
{
    private const int Sides = 28;
    private const float StartDistance = 0.05f;   // a real cone: tiny at the mouth, wide at the far end
    private Material material;
    private Mesh mesh;
    private float age, life, alpha, length, tan;
    private WolfController follow;
    private bool probe;   // the F5 test cone: always full size, never fades, until it is destroyed
    private Color colour;
    private Vector3[] vertices;
    private Vector3[] ringDirections;   // unit directions of the rim rays in the cone's own space (+z = forward)

    public bool Follows(WolfController wolf) => follow == wolf;

    /// <summary>Creates a cone with its tip at <paramref name="origin"/>, opening along <paramref name="direction"/>.</summary>
    public static BlowCone Spawn(Vector3 origin, Vector3 direction, float length, float halfAngleDegrees, float seconds, Color colour, WolfController follow = null)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null || direction.sqrMagnitude < 0.01f) return null;
        var go = new GameObject("WolfBlowCone");
        go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction.normalized));

        var cone = go.AddComponent<BlowCone>();
        cone.life = Mathf.Max(0.1f, seconds); cone.alpha = colour.a; cone.colour = colour; cone.length = length; cone.follow = follow;
        cone.tan = Mathf.Tan(halfAngleDegrees * Mathf.Deg2Rad);

        cone.vertices = new Vector3[Sides * 2];
        cone.ringDirections = new Vector3[Sides];
        var triangles = new int[Sides * 6];
        for (int i = 0; i < Sides; i++)
        {
            float a = i * Mathf.PI * 2f / Sides;
            cone.ringDirections[i] = new Vector3(Mathf.Cos(a) * cone.tan, Mathf.Sin(a) * cone.tan, 1f).normalized;
            int next = (i + 1) % Sides;   // a strip between the inner ring (i) and the outer ring (Sides + i)
            triangles[i * 6] = i; triangles[i * 6 + 1] = Sides + i; triangles[i * 6 + 2] = next;
            triangles[i * 6 + 3] = next; triangles[i * 6 + 4] = Sides + i; triangles[i * 6 + 5] = Sides + next;
        }
        cone.mesh = new Mesh { name = "BlowConeMesh" };
        cone.mesh.MarkDynamic();
        cone.mesh.vertices = cone.vertices; cone.mesh.triangles = triangles;
        cone.mesh.bounds = new Bounds(Vector3.forward * length * 0.5f, Vector3.one * length * 2.4f);
        go.AddComponent<MeshFilter>().sharedMesh = cone.mesh;

        // transparent, double-sided, unlit (the same setup as the claw mark)
        var material = new Material(shader);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_Cull", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.SetColor("_BaseColor", colour);
        cone.material = material;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        cone.Rebuild(0.2f);
        return cone;
    }

    /// <summary>A cone that stays at full size and full colour until it is destroyed: the F5 test cone that shows how big the blow is.</summary>
    public static BlowCone SpawnProbe(Vector3 origin, Vector3 direction, float length, float halfAngleDegrees, Color colour, WolfController follow)
    {
        var cone = Spawn(origin, direction, length, halfAngleDegrees, 100000f, colour, follow);
        if (cone != null) cone.probe = true;
        return cone;
    }

    /// <summary>The rim rays are cut where they hit something solid (the Wolf's own body is ignored: the rays start inside it).</summary>
    private void Rebuild(float reachShare)
    {
        float reach = length * reachShare;
        for (int i = 0; i < Sides; i++)
        {
            float distance = reach;
            Vector3 worldDir = transform.TransformDirection(ringDirections[i]);
            var hits = Physics.RaycastAll(transform.position, worldDir, reach, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            foreach (var h in hits)
            {
                if (follow != null && h.collider.transform.IsChildOf(follow.transform)) continue;   // never the Wolf's own body
                if (h.normal.y > 0.6f) continue;   // the ground (and floors seen from above) never cut the cone: the Wolf's eye is 3 m up, so the lower half would stop 1 m from its mouth
                if (h.distance < nearest) nearest = h.distance;
            }
            if (nearest < reach) distance = Mathf.Max(0.2f, nearest);
            vertices[Sides + i] = ringDirections[i] * distance;
            vertices[i] = ringDirections[i] * Mathf.Min(distance, StartDistance);   // the cone begins a little in front of the mouth
        }
        mesh.vertices = vertices;
    }

    public void StopNow() { age = life; }

    private void Update()
    {
        age += Time.deltaTime;
        if (follow != null)   // the cone keeps pointing where the Wolf looks
        {
            Vector3 d = follow.SyncedLookDirection;
            transform.SetPositionAndRotation(follow.EyePosition + d * 0.3f + Vector3.down * 0.3f, Quaternion.LookRotation(d));
        }
        if (probe) { Rebuild(1f); return; }   // the test cone: full size, full colour, no fade
        float t = age / life;
        if (t >= 1f) { Destroy(gameObject); return; }
        float grow = Mathf.Clamp01(t / 0.3f); grow = 1f - (1f - grow) * (1f - grow);   // opens fast, then settles
        Rebuild(Mathf.Lerp(0.2f, 1f, grow));
        var c = colour; c.a = alpha * (1f - t * t);
        material.SetColor("_BaseColor", c);
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}
