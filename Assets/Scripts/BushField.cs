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
    [SerializeField] private Color leafColour = new Color(0.24f, 0.60f, 0.18f);

    [Header("Placement (fixed seed: identical on every peer)")]
    [SerializeField] private int seed = 4242;
    [SerializeField] private int count = 16;
    [Tooltip("Bushes stay at least this far from the centre of the plain (the spawn pads).")]
    [SerializeField] private float minDistanceFromCentre = 9f;
    [Tooltip("How far into the forest, past the edge of the plain, bushes may stand.")]
    [SerializeField] private float intoForest = 6f;
    [SerializeField] private float minSpacing = 7f;

    [Header("Hiding")]
    [Tooltip("A Pig can start hiding when it looks at a bush from at most this far (metres): about one build cube.")]
    [SerializeField] private float interactDistance = 3.5f;
    [Tooltip("The bush counts as the thing under the crosshair within this radius around its middle.")]
    [SerializeField] private float lookRadius = 1.5f;
    [Tooltip("A Pig is hidden when its centre is this close to the middle of a bush.")]
    [SerializeField] private float hideRadius = 1.3f;
    [Tooltip("How much of the screen the green veil covers for the hidden Pig (0 = none). 0.4 = it still sees 60% of the world.")]
    [SerializeField, Range(0f, 0.9f)] private float veilOpacity = 0.4f;

    private readonly List<Vector2> centres = new List<Vector2>();
    private readonly List<float> sizes = new List<float>();
    private readonly List<float> yaws = new List<float>();
    private readonly List<Object> created = new List<Object>();
    private readonly List<Transform> bushRoots = new List<Transform>();
    private readonly HashSet<int> removedBushes = new HashSet<int>();

    /// <summary>The Wolf blew this bush away: it disappears for everybody and nobody can hide in it any more.</summary>
    public void SetRemoved(int index)
    {
        if (index < 0 || index >= bushRoots.Count) return;
        removedBushes.Add(index);
        if (bushRoots[index] != null) bushRoots[index].gameObject.SetActive(false);
    }
    public bool IsRemoved(int index) => removedBushes.Contains(index);

    /// <summary>Removes the bushes whose middle lies in this box (plus about a bush radius): a foundation has been built there. Every peer does the same.</summary>
    public void RemoveInBox(Vector3 centre, Vector3 halfExtents, Quaternion rotation)
    {
        EnsureGenerated();
        var inverse = Quaternion.Inverse(rotation);
        for (int i = 0; i < centres.Count; i++)
        {
            if (removedBushes.Contains(i)) continue;
            var local = inverse * (new Vector3(centres[i].x, centre.y, centres[i].y) - centre);
            float reach = 1.4f * (i < sizes.Count ? sizes[i] : 1f);
            if (Mathf.Abs(local.x) <= halfExtents.x + reach && Mathf.Abs(local.z) <= halfExtents.z + reach) SetRemoved(i);
        }
    }
    private GameObject holder;
    private Texture2D white;

    public float InteractDistance => interactDistance;
    /// <summary>Height of the top of bush i (where the ears of a hiding Pig come out).</summary>
    /// <summary>About how far the leaves reach from the middle of the bush (metres).</summary>
    public float RadiusOf(int i) => (1.9f * (i >= 0 && i < sizes.Count ? sizes[i] : 1f) + 0.3f) / 1.6f;
    public float TopHeight(int i) => 1.175f * (i >= 0 && i < sizes.Count ? sizes[i] : 1f);

    /// <summary>Does this ray hit a bush within maxDistance? (Bushes have no colliders, so this is how they are looked at.)</summary>
    public bool TryLook(Ray ray, float maxDistance, out int index, out float distance)
    {
        index = -1; distance = float.MaxValue;
        for (int i = 0; i < centres.Count; i++)
        {
            if (removedBushes.Contains(i)) continue;
            var centre = new Vector3(centres[i].x, 0.55f, centres[i].y);
            var toCentre = centre - ray.origin;
            float along = Vector3.Dot(toCentre, ray.direction);
            if (along < 0f) continue;
            float miss2 = toCentre.sqrMagnitude - along * along;
            float r2 = lookRadius * lookRadius;
            if (miss2 > r2) continue;
            float hit = along - Mathf.Sqrt(r2 - miss2);   // where the ray enters the bush
            if (hit < 0f) hit = 0f;
            if (hit <= maxDistance && hit < distance) { distance = hit; index = i; }
        }
        return index >= 0;
    }

    /// <summary>Height of the leaves of bush i above the ground point (x, z): the higher of its two blobs, or -1 when the point is outside the bush.</summary>
    public float SurfaceHeight(int i, float x, float z)
    {
        if (i < 0 || i >= centres.Count) return -1f;
        float s = sizes[i];
        var local = Quaternion.Inverse(Quaternion.Euler(0f, yaws[i], 0f)) * new Vector3(x - centres[i].x, 0f, z - centres[i].y);
        float best = -1f;
        // the two blobs as built in Generate (centre, half sizes)
        void AddBlob(Vector3 c, Vector3 half)
        {
            float dx = (local.x - c.x) / half.x, dz = (local.z - c.z) / half.z, q = dx * dx + dz * dz;
            if (q < 1f) best = Mathf.Max(best, c.y + half.y * Mathf.Sqrt(1f - q));
        }
        AddBlob(new Vector3(0f, 0.4f * s, 0f), new Vector3(1.5f, 0.625f, 1.35f) * s);
        AddBlob(new Vector3(0.15f * s, 0.75f * s, 0.1f * s), new Vector3(0.85f, 0.425f, 0.75f) * s);
        return best;
    }

    /// <summary>True if some Pig is hiding in this bush.</summary>
    public bool IsOccupied(int index)
    {
        foreach (var pig in FindObjectsByType<FirstPersonController>()) if (pig.HiddenBush == index) return true;
        return false;
    }

    public int BushCount => centres.Count;
    public IReadOnlyList<Vector2> Centres => centres;

    private bool generated;
    private void Awake() => EnsureGenerated();
    public void EnsureGenerated() { if (generated) return; generated = true; Generate(); }

    /// <summary>Adds the bushes as extra obstacles (position, radius / 1.6) so collectables are never placed under or inside a bush.</summary>
    public void AppendFootprints(List<Vector2> positions, List<float> radii)
    {
        EnsureGenerated();
        for (int i = 0; i < centres.Count; i++) { positions.Add(centres[i]); radii.Add((1.9f * (i < sizes.Count ? sizes[i] : 1f) + 0.3f) / 1.6f); }
    }

    private void OnDestroy()
    {
        foreach (var o in created) if (o != null) Destroy(o);
        if (holder != null) Destroy(holder);
        if (white != null) Destroy(white);
    }

    private void Generate()
    {
        centres.Clear(); sizes.Clear(); yaws.Clear();
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        if (forest == null || baseMaterial == null) return;

        var trunks = new List<Vector2>(forest.TrunkPositions); var radii = new List<float>(forest.TrunkRadii);
        forest.AppendPathFootprints(trunks, radii);
        var props = FindAnyObjectByType<PropField>();
        if (props != null) props.AppendFootprints(trunks, radii);   // no bush on top of a camp or a cart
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
            sizes.Add(size);
            var bush = new GameObject("Bush").transform;
            bush.SetParent(holder.transform, false);
            bushRoots.Add(bush);
            bush.position = new Vector3(c.x, 0f, c.y);
            float yaw = (float)visualRng.NextDouble() * 360f;
            yaws.Add(yaw);
            bush.rotation = Quaternion.Euler(0f, yaw, 0f);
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
        if (!local.TryGetComponent(out FirstPersonController pig) || !pig.enabled || !pig.IsHiding) return;
        if (local.TryGetComponent(out Health health) && !health.IsAlive) return;

        if (white == null) { white = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave }; white.SetPixel(0, 0, Color.white); white.Apply(); }
        GUI.depth = 50;
        var previous = GUI.color;
        GUI.color = pig.InPile ? new Color(0.42f, 0.3f, 0.06f, pig.TeleportAiming ? 0f : veilOpacity) : new Color(0.1f, 0.4f, 0.12f, veilOpacity);   // straw or leaves; no veil while it chooses where to teleport
        string leave = pig.InPile ? "HIDDEN  -  MOVE TO LEAVE THE HAY" : "HIDDEN  -  MOVE TO LEAVE THE BUSH";
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), white);
        GUI.color = previous;

        var hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(20f * UiScale.Value) };
        var rect = new Rect(0f, Screen.height * 0.8f, Screen.width, 36f * UiScale.Value);
        hint.normal.textColor = Color.black; hint.hover.textColor = hint.active.textColor = hint.normal.textColor; GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), leave, hint);
        hint.normal.textColor = new Color(0.8f, 1f, 0.8f); hint.hover.textColor = hint.active.textColor = hint.normal.textColor; GUI.Label(rect, leave, hint);
    }
}
