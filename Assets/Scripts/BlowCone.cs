using UnityEngine;

/// <summary>
/// The Wolf's breath: a see-through cone that opens from its mouth and fades. Visual only (the push and the damage are decided
/// on the server by WolfAttack); every peer builds the same cone when the server announces a blow.
/// </summary>
public class BlowCone : MonoBehaviour
{
    private Material material;
    private Mesh mesh;
    private float age, life, alpha, length;
    private Color colour;

    /// <summary>Creates a cone with its tip at <paramref name="origin"/>, opening along <paramref name="direction"/>.</summary>
    public static void Spawn(Vector3 origin, Vector3 direction, float length, float halfAngleDegrees, float seconds, Color colour)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null || direction.sqrMagnitude < 0.01f) return;
        var go = new GameObject("WolfBlowCone");
        go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction.normalized));

        var cone = go.AddComponent<BlowCone>();
        cone.life = Mathf.Max(0.1f, seconds); cone.alpha = colour.a; cone.colour = colour; cone.length = length;

        // a unit cone along +z: the tip at the origin, a ring of 28 points at z = 1
        const int sides = 28;
        float radius = Mathf.Tan(halfAngleDegrees * Mathf.Deg2Rad);
        var vertices = new Vector3[sides + 1];
        var triangles = new int[sides * 3];
        vertices[0] = Vector3.zero;
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            vertices[i + 1] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 1f);
            triangles[i * 3] = 0; triangles[i * 3 + 1] = 1 + i; triangles[i * 3 + 2] = 1 + (i + 1) % sides;
        }
        cone.mesh = new Mesh { name = "BlowConeMesh", vertices = vertices, triangles = triangles };
        cone.mesh.RecalculateNormals();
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
        go.transform.localScale = new Vector3(1f, 1f, 0.2f * length);
    }

    private void Update()
    {
        age += Time.deltaTime;
        float t = age / life;
        if (t >= 1f) { Destroy(gameObject); return; }
        float grow = Mathf.Clamp01(t / 0.3f); grow = 1f - (1f - grow) * (1f - grow);   // opens fast, then settles
        transform.localScale = new Vector3(1f, 1f, Mathf.Lerp(0.2f, 1f, grow) * length);
        var c = colour; c.a = alpha * (1f - t * t);
        material.SetColor("_BaseColor", c);
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}
