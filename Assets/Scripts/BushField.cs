using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bushes where Pigs can hide. Each bush is two green blobs (placeholder shapes). A Pig whose centre is inside a bush is hidden:
/// it is forced to crouch (it cannot stand up in a bush), and everybody sees only its two ears sticking out of the leaves
/// (CharacterAnimator hides the rest of the body). The hidden Pig itself sees the world through a green veil.
///
/// Nothing is networked: the bushes come from a fixed seed (the same on every peer) and "is this Pig inside a bush" is worked out
/// on every peer from the Pig's synchronised position. Bushes have no colliders: everybody can walk through them, the Wolf too.
/// </summary>
public class BushField : MonoBehaviour
{
    [SerializeField] private ForestGenerator forest;
    [Tooltip("Any URP material; a tinted copy with the leaf colour is used (its texture is removed).")]
    [SerializeField] private Material baseMaterial;
    [SerializeField] private Color leafColour = new Color(0.16f, 0.62f, 0.25f);

    [Header("Placement (fixed seed: identical on every peer)")]
    [SerializeField] private int seed = 4242;
    [SerializeField] private int count = 16;
    [Tooltip("Bushes stay at least this far from the centre of the plain (the spawn pads).")]
    [SerializeField] private float minDistanceFromCentre = 9f;
    [Tooltip("How far into the forest, past the edge of the plain, bushes may stand.")]
    [SerializeField] private float intoForest = 6f;
    [SerializeField] private float minSpacing = 7f;

    [Header("Hiding")]
    [Tooltip("A Pig is hidden when its centre is this close to the middle of a bush.")]
    [SerializeField] private float hideRadius = 1.3f;
    [Tooltip("How much of the screen the green veil covers for the hidden Pig (0 = none). 0.4 = it still sees 60% of the world.")]
    [SerializeField, Range(0f, 0.9f)] private float veilOpacity = 0.4f;

    private readonly List<Vector2> centres = new List<Vector2>();
    private readonly List<Object> created = new List<Object>();
    private GameObject holder;
    private Texture2D white;

    public int BushCount => centres.Count;
    public IReadOnlyList<Vector2> Centres => centres;

    private void Start() => Generate();

    private void OnDestroy()
    {
        foreach (var o in created) if (o != null) Destroy(o);
        if (holder != null) Destroy(holder);
        if (white != null) Destroy(white);
    }

    private void Generate()
    {
        centres.Clear();
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        if (forest == null || baseMaterial == null) return;

        var trunks = forest.TrunkPositions; var radii = forest.TrunkRadii;
        var rng = new System.Random(seed);
        var centre = forest.CenterXZ;
        for (int attempt = 0; attempt < 4000 && centres.Count < count; attempt++)
        {
            float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
            float edge = forest.PlainRadiusInDirection(angle);
            float radius = Mathf.Lerp(minDistanceFromCentre, edge + intoForest, (float)rng.NextDouble());
            var p = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

            bool ok = true;
            foreach (var other in centres) if ((other - p).sqrMagnitude < minSpacing * minSpacing) { ok = false; break; }
            for (int i = 0; ok && i < trunks.Count; i++)
            {
                float r = radii[i] * 1.6f + hideRadius + 0.6f;
                if ((trunks[i] - p).sqrMagnitude < r * r) ok = false;
            }
            if (ok) centres.Add(p);
        }

        holder = new GameObject("BushVisuals") { hideFlags = HideFlags.DontSave };
        holder.transform.SetParent(transform, false);
        var sphere = Primitive(PrimitiveType.Sphere);
        var leaves = new Material(baseMaterial) { hideFlags = HideFlags.DontSave };
        if (leaves.HasProperty("_BaseMap")) leaves.SetTexture("_BaseMap", null);
        if (leaves.HasProperty("_BaseColor")) leaves.SetColor("_BaseColor", leafColour);
        if (leaves.HasProperty("_Smoothness")) leaves.SetFloat("_Smoothness", 0f);
        created.Add(leaves);

        var visualRng = new System.Random(seed + 1);
        foreach (var c in centres)
        {
            float size = 0.9f + (float)visualRng.NextDouble() * 0.3f;
            var bush = new GameObject("Bush").transform;
            bush.SetParent(holder.transform, false);
            bush.position = new Vector3(c.x, 0f, c.y);
            bush.rotation = Quaternion.Euler(0f, (float)visualRng.NextDouble() * 360f, 0f);
            Blob(bush, sphere, leaves, new Vector3(0f, 0.4f * size, 0f), new Vector3(3.0f, 1.25f, 2.7f) * size);        // the wide body
            Blob(bush, sphere, leaves, new Vector3(0.15f * size, 0.75f * size, 0.1f * size), new Vector3(1.7f, 0.85f, 1.5f) * size);   // the bump on top
        }
    }

    private static void Blob(Transform parent, Mesh mesh, Material material, Vector3 position, Vector3 scale)
    {
        var go = new GameObject("Blob") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position; go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    private static Mesh Primitive(PrimitiveType type)
    {
        var temp = GameObject.CreatePrimitive(type);
        var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
        if (Application.isPlaying) Destroy(temp); else DestroyImmediate(temp);
        return mesh;
    }

    /// <summary>True if this world position is inside a bush (only the ground position matters).</summary>
    public bool IsInside(Vector3 position)
    {
        float r2 = hideRadius * hideRadius;
        for (int i = 0; i < centres.Count; i++)
        {
            float dx = centres[i].x - position.x, dz = centres[i].y - position.z;
            if (dx * dx + dz * dz <= r2) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the hidden Pig's own view

    private void OnGUI()
    {
        if (veilOpacity <= 0f || Unity.Netcode.NetworkManager.Singleton == null) return;
        var local = Unity.Netcode.NetworkManager.Singleton.LocalClient?.PlayerObject;
        if (local == null || !local.TryGetComponent(out PlayerCharacter character) || !character.HasChosen) return;
        if (local.TryGetComponent(out WolfController wolf) && wolf.enabled) return;
        if (local.TryGetComponent(out Health health) && !health.IsAlive) return;
        if (!IsInside(local.transform.position)) return;

        if (white == null) { white = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave }; white.SetPixel(0, 0, Color.white); white.Apply(); }
        GUI.depth = 50;
        var previous = GUI.color;
        GUI.color = new Color(0.1f, 0.4f, 0.12f, veilOpacity);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), white);
        GUI.color = previous;
    }
}
