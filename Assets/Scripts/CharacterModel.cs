using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the visible body of a player from simple shapes: a chubby two-legged Pig (pink, snout, pointed ears, black hooves)
/// or the tall, lean Wolf (white fur, red nose, blue torn shirt, grey trousers, tail). It replaces the old capsule.
///
/// The parts are created in code under the player's "Body" object (so crouching, the fall on death and the hit flash keep
/// working exactly as before) and are placed relative to the middle of the body collider: the feet are at -standHeight/2.
/// Pig: 2 m tall; Wolf: 3.4 m tall (the Wolf model is built at its real size, so the controllers do not stretch it).
/// The joints are plain pivots; CharacterAnimator turns them. The player's own camera never sees its own body: for the
/// owner every part only casts a shadow.
/// </summary>
[DisallowMultipleComponent]
public class CharacterModel : MonoBehaviour
{
    [Header("Colours")]
    [SerializeField] private Color pigSkin = new Color(1f, 0.66f, 0.76f);
    [SerializeField] private Color pigSnout = new Color(0.96f, 0.5f, 0.63f);
    [SerializeField] private Color wolfFur = new Color(0.92f, 0.92f, 0.95f);
    [SerializeField] private Color wolfShirt = new Color(0.22f, 0.3f, 0.78f);
    [SerializeField] private Color wolfTrousers = new Color(0.45f, 0.46f, 0.5f);
    [SerializeField] private Color wolfTail = new Color(0.55f, 0.56f, 0.6f);

    private Transform root;
    private readonly List<Object> created = new List<Object>();
    private Mesh sphere, capsule, cylinder, cube, prism;
    private readonly List<Renderer> allRenderers = new List<Renderer>();
    private readonly List<Renderer> earRenderers = new List<Renderer>();
    private bool hidden;

    /// <summary>True while a model is built and the capsule must not be drawn / stretched.</summary>
    public bool Active => root != null;
    public bool IsWolfModel { get; private set; }

    /// <summary>Builds (or rebuilds) the model for the chosen character, or removes it when nothing is chosen.</summary>
    public void Show(Transform body, bool chosen, bool wolf, Material baseMaterial, Color accent, bool hideFromOwner)
    {
        Clear();
        if (!chosen || body == null || baseMaterial == null) return;

        sphere = Primitive(PrimitiveType.Sphere); capsule = Primitive(PrimitiveType.Capsule); cylinder = Primitive(PrimitiveType.Cylinder); cube = Primitive(PrimitiveType.Cube);   // the standard sizes: sphere 1 m, capsule 2 m x 1 m, cylinder 2 m x 1 m
        prism = MakePrism(); created.Add(prism);

        root = new GameObject(wolf ? "WolfModel" : "PigModel") { hideFlags = HideFlags.DontSave }.transform;
        root.SetParent(body, false);
        IsWolfModel = wolf;

        allRenderers.Clear(); earRenderers.Clear(); hidden = false;
        var anim = new CharacterAnimator.Rig();
        anim.root = root;
        if (wolf) BuildWolf(baseMaterial, anim); else BuildPig(baseMaterial, accent, anim);

        foreach (var r in root.GetComponentsInChildren<Renderer>()) { allRenderers.Add(r); if (r.name == "EarL" || r.name == "EarR") earRenderers.Add(r); }
        if (hideFromOwner)
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;

        var animator = GetComponent<CharacterAnimator>();
        if (animator == null) animator = gameObject.AddComponent<CharacterAnimator>();
        animator.Bind(anim, wolf);
    }

    /// <summary>A Pig hiding in a bush: the whole body disappears except the two ears, which stick out of the leaves.</summary>
    public void SetHidden(bool value)
    {
        if (hidden == value) return;
        hidden = value;
        foreach (var r in allRenderers) if (r != null) r.enabled = !value || earRenderers.Contains(r);
    }

    private void Clear()
    {
        if (root != null) Kill(root.gameObject);
        root = null;
        foreach (var o in created) Kill(o);
        created.Clear();
        var animator = GetComponent<CharacterAnimator>();
        if (animator != null) animator.Unbind();
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
        foreach (var o in created) if (o != null) Destroy(o);
    }

    /// <summary>The standard Unity primitive mesh (the FBX versions of the built-in shapes are twice as large).</summary>
    private static Mesh Primitive(PrimitiveType type)
    {
        var temp = GameObject.CreatePrimitive(type);
        var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
        Kill(temp);
        return mesh;
    }

    private static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    // ------------------------------------------------------------------ helpers

    private Material Tint(Material source, Color color)
    {
        var m = new Material(source) { hideFlags = HideFlags.DontSave };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
        created.Add(m);
        return m;
    }

    private Transform Pivot(Transform parent, string name, Vector3 position)
    {
        var t = new GameObject(name) { hideFlags = HideFlags.DontSave }.transform;
        t.SetParent(parent, false); t.localPosition = position;
        return t;
    }

    private Transform Part(Transform parent, string name, Mesh mesh, Material material, Vector3 position, Vector3 scale, Vector3 euler = default)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go.transform;
    }

    /// <summary>A flat-shaded three-sided pyramid (pointed ear): base on y = 0 (a triangle in x/z), tip at y = 1.</summary>
    private static Mesh MakePrism()
    {
        var a = new Vector3(-0.5f, 0f, -0.3f); var b = new Vector3(0.5f, 0f, -0.3f); var c = new Vector3(0f, 0f, 0.4f); var tip = new Vector3(0f, 1f, 0f);
        var verts = new List<Vector3> { a, b, tip, b, c, tip, c, a, tip, a, c, b };
        var tris = new List<int>(); for (int i = 0; i < verts.Count; i++) tris.Add(i);
        var mesh = new Mesh { name = "Ear", hideFlags = HideFlags.DontSave };
        mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        return mesh;
    }

    // ------------------------------------------------------------------ the Pig (2 m tall, feet at y = -1)

    private void BuildPig(Material baseMaterial, Color accent, CharacterAnimator.Rig rig)
    {
        var hips = Pivot(root, "Hips", Vector3.zero); rig.hips = hips;   // everything above the feet hangs from here: crouching lowers it and bends the knees
        var skin = Tint(baseMaterial, pigSkin); var snoutMat = Tint(baseMaterial, pigSnout);
        var black = Tint(baseMaterial, new Color(0.06f, 0.06f, 0.07f)); var accentMat = Tint(baseMaterial, accent);

        // legs (hip pivots) with black hooves
        rig.legL = Pivot(hips, "LegL", new Vector3(-0.22f, -0.22f, 0f)); rig.legR = Pivot(hips, "LegR", new Vector3(0.22f, -0.22f, 0f));
        rig.thighLen = 0.38f; rig.shinLen = 0.40f;
        foreach (var leg in new[] { rig.legL, rig.legR })
        {
            Part(leg, "Thigh", capsule, skin, new Vector3(0f, -0.19f, 0f), new Vector3(0.32f, 0.21f, 0.32f));
            var knee = Pivot(leg, "Knee", new Vector3(0f, -0.38f, 0f));
            if (leg == rig.legL) rig.kneeL = knee; else rig.kneeR = knee;
            Part(knee, "Shin", capsule, skin, new Vector3(0f, -0.18f, 0f), new Vector3(0.28f, 0.2f, 0.28f));
            Part(knee, "Hoof", cube, black, new Vector3(0f, -0.35f, 0.05f), new Vector3(0.28f, 0.1f, 0.36f));
        }

        // torso (round belly), tail
        rig.torso = Pivot(hips, "Torso", new Vector3(0f, 0.12f, 0f));
        Part(rig.torso, "Belly", sphere, skin, Vector3.zero, new Vector3(0.95f, 1.05f, 0.85f));
        Part(rig.torso, "Navel", sphere, black, new Vector3(0f, -0.05f, 0.42f), Vector3.one * 0.05f);
        Part(rig.torso, "Scarf", cylinder, accentMat, new Vector3(0f, 0.46f, 0f), new Vector3(0.52f, 0.035f, 0.46f));   // the colour of this pig's character
        Part(hips, "Tail", sphere, skin, new Vector3(0f, -0.08f, -0.44f), Vector3.one * 0.11f);

        // arms (shoulder pivots) with black hands
        rig.armL = Pivot(hips, "ArmL", new Vector3(-0.5f, 0.45f, 0f)); rig.armR = Pivot(hips, "ArmR", new Vector3(0.5f, 0.45f, 0f));
        foreach (var arm in new[] { rig.armL, rig.armR })
        {
            Part(arm, "Arm", capsule, skin, new Vector3(0f, -0.28f, 0f), new Vector3(0.2f, 0.3f, 0.2f));
            Part(arm, "Hand", sphere, black, new Vector3(0f, -0.62f, 0f), Vector3.one * 0.22f);
        }

        // head: round, flat snout with two nostrils, small eyes, pointed ears
        rig.head = Pivot(hips, "Head", new Vector3(0f, 0.6f, 0.02f));
        Part(rig.head, "Skull", sphere, skin, new Vector3(0f, 0.13f, 0f), new Vector3(0.56f, 0.5f, 0.52f));
        Part(rig.head, "Snout", cylinder, snoutMat, new Vector3(0f, 0.09f, 0.27f), new Vector3(0.22f, 0.07f, 0.2f), new Vector3(90f, 0f, 0f));
        Part(rig.head, "NostrilL", sphere, black, new Vector3(-0.05f, 0.09f, 0.345f), Vector3.one * 0.04f);
        Part(rig.head, "NostrilR", sphere, black, new Vector3(0.05f, 0.09f, 0.345f), Vector3.one * 0.04f);
        Part(rig.head, "EyeL", cube, black, new Vector3(-0.13f, 0.2f, 0.23f), Vector3.one * 0.07f);
        Part(rig.head, "EyeR", cube, black, new Vector3(0.13f, 0.2f, 0.23f), Vector3.one * 0.07f);
        Part(rig.head, "EarL", prism, skin, new Vector3(-0.17f, 0.33f, 0f), new Vector3(0.17f, 0.22f, 0.12f), new Vector3(0f, 0f, 18f));
        Part(rig.head, "EarR", prism, skin, new Vector3(0.17f, 0.33f, 0f), new Vector3(0.17f, 0.22f, 0.12f), new Vector3(0f, 0f, -18f));
    }

    // ------------------------------------------------------------------ the Wolf (3.4 m tall, feet at y = -1.7)

    private void BuildWolf(Material baseMaterial, CharacterAnimator.Rig rig)
    {
        var hips = Pivot(root, "Hips", Vector3.zero); rig.hips = hips;
        var fur = Tint(baseMaterial, wolfFur); var shirt = Tint(baseMaterial, wolfShirt); var trousers = Tint(baseMaterial, wolfTrousers);
        var tailMat = Tint(baseMaterial, wolfTail); var black = Tint(baseMaterial, new Color(0.05f, 0.05f, 0.06f));
        var red = Tint(baseMaterial, new Color(0.85f, 0.1f, 0.1f)); var claw = Tint(baseMaterial, new Color(0.25f, 0.25f, 0.28f));

        // legs: fur below, grey trousers on the thigh, big feet with claws
        rig.legL = Pivot(hips, "LegL", new Vector3(-0.22f, -0.35f, 0f)); rig.legR = Pivot(hips, "LegR", new Vector3(0.22f, -0.35f, 0f));
        rig.thighLen = 0.66f; rig.shinLen = 0.69f;
        foreach (var leg in new[] { rig.legL, rig.legR })
        {
            Part(leg, "Thigh", capsule, fur, new Vector3(0f, -0.33f, 0f), new Vector3(0.26f, 0.36f, 0.26f));
            Part(leg, "Trousers", capsule, trousers, new Vector3(0f, -0.3f, 0f), new Vector3(0.33f, 0.34f, 0.33f));
            var knee = Pivot(leg, "Knee", new Vector3(0f, -0.66f, 0f));
            if (leg == rig.legL) rig.kneeL = knee; else rig.kneeR = knee;
            Part(knee, "Shin", capsule, fur, new Vector3(0f, -0.32f, 0f), new Vector3(0.24f, 0.36f, 0.24f));
            Part(knee, "Foot", cube, fur, new Vector3(0f, -0.64f, 0.12f), new Vector3(0.26f, 0.1f, 0.44f));
            for (int i = -1; i <= 1; i++) Part(knee, "Toe", cube, claw, new Vector3(i * 0.08f, -0.64f, 0.38f), new Vector3(0.04f, 0.04f, 0.14f));
        }

        // pelvis / torso with the torn blue shirt
        rig.torso = Pivot(hips, "Torso", new Vector3(0f, 0.4f, 0f));
        Part(rig.torso, "Pelvis", sphere, trousers, new Vector3(0f, -0.62f, 0f), new Vector3(0.66f, 0.42f, 0.46f));
        Part(rig.torso, "Chest", sphere, fur, new Vector3(0f, 0.05f, 0f), new Vector3(0.7f, 1.1f, 0.5f));
        Part(rig.torso, "Shirt", sphere, shirt, new Vector3(0f, 0.18f, 0f), new Vector3(0.75f, 0.66f, 0.55f));
        Part(rig.torso, "ShirtTear", cube, fur, new Vector3(0.12f, -0.1f, 0.26f), new Vector3(0.18f, 0.12f, 0.06f), new Vector3(0f, 0f, 20f));

        // tail: three segments in a chain
        var t1 = Pivot(hips, "Tail1", new Vector3(0f, -0.2f, -0.28f));
        Part(t1, "Seg", capsule, tailMat, new Vector3(0f, 0f, -0.25f), new Vector3(0.17f, 0.25f, 0.17f), new Vector3(90f, 0f, 0f));
        var t2 = Pivot(t1, "Tail2", new Vector3(0f, 0f, -0.5f));
        Part(t2, "Seg", capsule, tailMat, new Vector3(0f, 0f, -0.22f), new Vector3(0.15f, 0.22f, 0.15f), new Vector3(90f, 0f, 0f));
        var t3 = Pivot(t2, "Tail3", new Vector3(0f, 0f, -0.44f));
        Part(t3, "Seg", capsule, tailMat, new Vector3(0f, 0f, -0.2f), new Vector3(0.13f, 0.2f, 0.13f), new Vector3(90f, 0f, 0f));
        rig.tail = new[] { t1, t2, t3 };

        // arms: long, with short sleeves and clawed hands
        rig.armL = Pivot(hips, "ArmL", new Vector3(-0.47f, 0.82f, 0f)); rig.armR = Pivot(hips, "ArmR", new Vector3(0.47f, 0.82f, 0f));
        foreach (var arm in new[] { rig.armL, rig.armR })
        {
            Part(arm, "Arm", capsule, fur, new Vector3(0f, -0.55f, 0f), new Vector3(0.19f, 0.6f, 0.19f));
            Part(arm, "Sleeve", capsule, shirt, new Vector3(0f, -0.14f, 0f), new Vector3(0.25f, 0.17f, 0.25f));
            Part(arm, "Hand", sphere, fur, new Vector3(0f, -1.16f, 0f), Vector3.one * 0.2f);
            for (int i = -1; i <= 1; i++) Part(arm, "Claw", cube, claw, new Vector3(i * 0.06f, -1.3f, 0.02f), new Vector3(0.035f, 0.16f, 0.035f));
        }

        // head: long snout, red nose, ears, small eyes
        rig.head = Pivot(hips, "Head", new Vector3(0f, 1.08f, 0.04f));
        Part(rig.head, "Skull", sphere, fur, new Vector3(0f, 0.17f, 0f), new Vector3(0.42f, 0.4f, 0.42f));
        Part(rig.head, "Snout", cylinder, fur, new Vector3(0f, 0.12f, 0.4f), new Vector3(0.2f, 0.26f, 0.16f), new Vector3(90f, 0f, 0f));
        Part(rig.head, "Nose", sphere, red, new Vector3(0f, 0.15f, 0.67f), Vector3.one * 0.09f);
        Part(rig.head, "EyeL", cube, black, new Vector3(-0.13f, 0.27f, 0.2f), new Vector3(0.06f, 0.05f, 0.05f));
        Part(rig.head, "EyeR", cube, black, new Vector3(0.13f, 0.27f, 0.2f), new Vector3(0.06f, 0.05f, 0.05f));
        Part(rig.head, "EarL", prism, fur, new Vector3(-0.14f, 0.34f, -0.03f), new Vector3(0.15f, 0.28f, 0.1f), new Vector3(0f, 0f, 14f));
        Part(rig.head, "EarR", prism, fur, new Vector3(0.14f, 0.34f, -0.03f), new Vector3(0.15f, 0.28f, 0.1f), new Vector3(0f, 0f, -14f));
    }
}
