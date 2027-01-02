using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a Pig sees while it chooses a hay pile to teleport to (only on its own screen): a circle on the ground as far as it can go, everything a little darker
/// and its own piles in range bright. Made when F is pressed, destroyed when the choice is made. The rules are in PigActiveSkills.
/// </summary>
public class TeleportView : MonoBehaviour
{
    private FirstPersonController pig; private Camera eye; private LineRenderer ring; private Transform dim; private float nextLook;
    private readonly List<Material> made = new List<Material>();
    private readonly Dictionary<BuildingPiece, (GameObject copy, List<(Material mat, Color colour)> paints)> bright = new Dictionary<BuildingPiece, (GameObject, List<(Material, Color)>)>();
    private readonly List<BuildingPiece> piles = new List<BuildingPiece>();

    public IReadOnlyList<BuildingPiece> Piles => piles;
    public int Count => piles.Count;
    /// <summary>The pile under (or nearly under) the crosshair, or null.</summary>
    public BuildingPiece Aimed { get; private set; }

    public static TeleportView Open(FirstPersonController pig, Camera eye)
    {
        var view = new GameObject("TeleportView") { hideFlags = HideFlags.DontSave }.AddComponent<TeleportView>();
        view.pig = pig; view.eye = eye; view.Build(); view.Refresh(); return view;
    }

    private Material Paint(Color colour, int queue, Texture texture = null)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.DontSave };
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = queue; m.SetColor("_BaseColor", colour); if (texture != null) m.SetTexture("_BaseMap", texture);
        made.Add(m); return m;
    }

    private void Build()
    {
        var quad = new GameObject("Dim") { hideFlags = HideFlags.DontSave }; dim = quad.transform; dim.SetParent(transform, false);
        quad.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var r = quad.AddComponent<MeshRenderer>(); r.sharedMaterial = Paint(new Color(0.02f, 0.02f, 0.06f, 0.45f), 3600); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var go = new GameObject("Ring") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(transform, false); go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ring = go.AddComponent<LineRenderer>(); ring.alignment = LineAlignment.TransformZ; ring.loop = true; ring.positionCount = 96; ring.widthMultiplier = 0.16f; ring.useWorldSpace = true;
        ring.sharedMaterial = Paint(new Color(1f, 0.82f, 0.3f, 0.85f), 3700); ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void Refresh()
    {
        nextLook = Time.time + 0.2f; piles.Clear();
        foreach (var p in FindObjectsByType<BuildingPiece>())
        {
            if (!pig.CanTeleportTo(p)) continue;
            var to = p.transform.position - pig.transform.position; if (new Vector2(to.x, to.z).magnitude <= pig.TeleportRange) piles.Add(p);
        }
        foreach (var p in piles)
        {
            if (bright.ContainsKey(p)) continue;
            // a copy of the pile drawn after the darkness: the same meshes, a little bigger
            var copy = new GameObject("Bright") { hideFlags = HideFlags.DontSave }; copy.transform.SetParent(transform, false); copy.transform.SetPositionAndRotation(p.transform.position, p.transform.rotation); copy.transform.localScale = Vector3.one * 1.015f;
            var paints = new List<(Material, Color)>();
            foreach (var r in p.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || r.sharedMaterial == null || !r.TryGetComponent(out MeshFilter f)) continue;
                var colour = r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white; colour.a = 1f;
                var mat = Paint(colour, 3700, r.sharedMaterial.HasProperty("_BaseMap") ? r.sharedMaterial.GetTexture("_BaseMap") : null);
                var go = new GameObject("Part") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(copy.transform, false); go.transform.localPosition = p.transform.InverseTransformPoint(r.transform.position); go.transform.localRotation = Quaternion.Inverse(p.transform.rotation) * r.transform.rotation; go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh; var on = go.AddComponent<MeshRenderer>(); on.sharedMaterial = mat; on.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; paints.Add((mat, colour));
            }
            bright[p] = (copy, paints);
        }
        foreach (var b in bright) if (b.Value.copy != null) b.Value.copy.SetActive(b.Key != null && piles.Contains(b.Key));
    }

    private void LateUpdate()
    {
        if (pig == null || eye == null) { Destroy(gameObject); return; }
        if (Time.time >= nextLook) Refresh();
        // the darkness: a sheet right in front of the camera
        float z = eye.nearClipPlane + 0.03f, high = 2f * z * Mathf.Tan(eye.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.2f;
        dim.SetPositionAndRotation(eye.transform.position + eye.transform.forward * z, eye.transform.rotation); dim.localScale = new Vector3(high * eye.aspect, high, 1f);
        float ground = pig.TryGetComponent(out CharacterController body) ? body.bounds.min.y : pig.transform.position.y - 1f;
        if (Physics.Raycast(pig.transform.position, Vector3.down, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.gameObject.name == "Ground") ground = hit.point.y;
        for (int i = 0; i < ring.positionCount; i++) { float a = i * Mathf.PI * 2f / ring.positionCount; ring.SetPosition(i, new Vector3(pig.transform.position.x + Mathf.Cos(a) * pig.TeleportRange, ground + 0.12f, pig.transform.position.z + Mathf.Sin(a) * pig.TeleportRange)); }

        Aimed = null; float best = float.MaxValue;
        foreach (var p in piles)
        {
            if (!pig.IsMyPile(p)) continue;
            var to = p.transform.position + Vector3.up * 1f - eye.transform.position; float angle = Vector3.Angle(eye.transform.forward, to), reach = Mathf.Max(5f, Mathf.Atan2(1.4f, to.magnitude) * Mathf.Rad2Deg);
            if (angle <= reach && angle < best) { best = angle; Aimed = p; }
        }
        foreach (var b in bright) foreach (var (mat, colour) in b.Value.paints) { float k = b.Key == Aimed ? 1.25f + 0.1f * Mathf.Sin(Time.time * 8f) : 0.95f; mat.SetColor("_BaseColor", new Color(colour.r * k, colour.g * k, colour.b * k, 1f)); }
    }

    private void OnDestroy() { foreach (var m in made) if (m != null) Destroy(m); }
}
