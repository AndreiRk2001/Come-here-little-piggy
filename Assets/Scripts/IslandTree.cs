using UnityEngine;

/// <summary>
/// The look of the old tree: the more it is hurt (0 = healthy, 1 = finished) the thinner its trunk, the smaller and browner its crown and the sadder its
/// face. Display only and the same on every peer: IslandSystem tells it how hurt the tree is.
/// </summary>
public class IslandTree : MonoBehaviour
{
    [Tooltip("What the claws must hit (it keeps its size while the tree gets thinner).")]
    public Collider trunkCollider;
    public Transform trunk;
    public Renderer[] leaves = new Renderer[0];
    [Tooltip("Where each clump of leaves shrinks to (the tips of the boughs). Clumps without a place here wither away completely.")]
    public Vector3[] witherTo = new Vector3[0];
    [Header("Face (children of the trunk)")]
    public Transform eyeL; public Transform eyeR; public Transform browL; public Transform browR; public Transform tearL; public Transform tearR;
    public MeshFilter mouth;
    [Tooltip("Radius of the trunk where the face is: the mouth is bent around it.")]
    public float faceRadius = 1.3f;
    [Header("Hurt")]
    public Color healthyLeaves = new Color(0.16f, 0.55f, 0.2f), dyingLeaves = new Color(0.45f, 0.33f, 0.13f);
    [Tooltip("How thin the trunk gets at the end (share of its width).")]
    [Range(0.4f, 1f)] public float thinnest = 0.68f;

    [Header("Struck: a soft flash, gentle on the eyes")]
    public float flashSeconds = 0.28f;
    [Tooltip("How much of its own colour is replaced by the pale one at the strongest moment (1 = completely).")]
    [Range(0f, 1f)] public float flashStrength = 0.4f;
    public Color flashColor = new Color(0.95f, 0.9f, 0.8f);

    private float flashUntil = -9f; private bool flashing; private Renderer[] bark; private Color[][] barkColors; private Color[] leafColors;

    private void Flash()
    {
        float k = Mathf.Clamp01((flashUntil - Time.time) / Mathf.Max(0.01f, flashSeconds)); if (k <= 0f && !flashing) return;
        if (bark == null)   // everything that is wood: not the leaves, the eyes or the tears
        {
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in trunk != null ? trunk.GetComponentsInChildren<Renderer>(true) : new Renderer[0])
                if (System.Array.IndexOf(leaves, r) < 0 && !Under(r, eyeL) && !Under(r, eyeR) && !Under(r, tearL) && !Under(r, tearR) && (mouth == null || r.transform != mouth.transform)) list.Add(r);
            bark = list.ToArray(); barkColors = new Color[bark.Length][];
            for (int i = 0; i < bark.Length; i++) barkColors[i] = System.Array.ConvertAll(bark[i].sharedMaterials, m => m != null && m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white);
        }
        if (block == null) block = new MaterialPropertyBlock();
        flashing = k > 0f; float mix = flashStrength * k * k;
        for (int i = 0; i < bark.Length; i++)
            for (int m = 0; m < barkColors[i].Length && bark[i] != null; m++)
            {
                if (!flashing) { bark[i].SetPropertyBlock(null, m); continue; }
                block.Clear(); block.SetColor(BaseColor, Color.Lerp(barkColors[i][m], flashColor, mix)); bark[i].SetPropertyBlock(block, m);
            }
        if (leafColors != null)
            for (int i = 0; i < leaves.Length; i++)
                if (leaves[i] != null) { leaves[i].GetPropertyBlock(block); block.SetColor(BaseColor, Color.Lerp(leafColors[i], flashColor, mix)); leaves[i].SetPropertyBlock(block); }
    }

    private static bool Under(Renderer r, Transform parent) => parent != null && r.transform.IsChildOf(parent);

    private float shown = -1f, target, shakeUntil;
    private Vector3[] leafScale, leafPos; private Vector3 eyeScale; private Mesh mouthMesh; private MaterialPropertyBlock block;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public void SetHurt(float hurt)
    {
        hurt = Mathf.Clamp01(hurt);
        if (hurt > target + 0.0001f) { shakeUntil = Mathf.Max(shakeUntil, Time.time + 0.35f); if (shown >= 0f) flashUntil = Time.time + flashSeconds; }   // just hit: it shudders and turns paler for a moment
        target = hurt;
    }

    // ---- its mood: the eyes follow whoever is on the island; once struck it glares (the more it is hurt, the more the anger gives way to misery)
    private bool angry; private float anger, flareUntil; private Vector3? watched; private Transform[] iris, pupil; private Vector3[] irisRest, pupilRest; private Vector2[] gaze = new Vector2[2];
    [Header("Mood")]
    public Color calmEyes = new Color(1f, 0.83f, 0.36f), angryEyes = new Color(1f, 0.16f, 0.05f);

    public void SetMood(bool isAngry, Vector3? lookAt)
    {
        if (isAngry && !angry) { flareUntil = Time.time + 1.1f; shakeUntil = Time.time + 1f; }   // the moment it has had enough: it shudders from root to crown
        angry = isAngry; watched = lookAt;
    }

    private void Eyes()
    {
        if (iris == null)
        {
            iris = new Transform[2]; pupil = new Transform[2]; irisRest = new Vector3[2]; pupilRest = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                var eye = i == 0 ? eyeL : eyeR; if (eye == null) continue;
                iris[i] = eye.Find("Iris"); pupil[i] = eye.Find("Pupil"); if (iris[i] != null) irisRest[i] = iris[i].localPosition; if (pupil[i] != null) pupilRest[i] = pupil[i].localPosition;
            }
        }
        for (int i = 0; i < 2; i++)
        {
            var eye = i == 0 ? eyeL : eyeR; if (eye == null || iris[i] == null || pupil[i] == null) continue;
            Vector2 want = Vector2.zero;
            if (watched.HasValue)
            {
                var d = Quaternion.Inverse(eye.rotation) * (watched.Value - eye.position).normalized;   // towards the Wolf, seen from this eye (+z = straight out of the trunk)
                var side = new Vector2(d.x, d.y); if (d.z < 0f) side = side.normalized;                  // behind the tree: as far to that side as the eye goes
                want = new Vector2(Mathf.Clamp(side.x * 0.24f, -0.17f, 0.17f), Mathf.Clamp(side.y * 0.16f, -0.05f, 0.05f));
            }
            else want = new Vector2(Mathf.Sin(Time.time * 0.4f) * 0.08f, 0f);   // alone: it looks around, dreaming
            gaze[i] = Vector2.Lerp(gaze[i], want, Time.deltaTime * (angry ? 12f : 5f));
            float sink = 0.11f * (1f - Mathf.Sqrt(Mathf.Max(0.1f, 1f - gaze[i].x * gaze[i].x / 0.096f - gaze[i].y * gaze[i].y / 0.0225f)));   // the eyeball is round
            iris[i].localPosition = irisRest[i] + new Vector3(gaze[i].x, gaze[i].y, -sink); pupil[i].localPosition = pupilRest[i] + new Vector3(gaze[i].x, gaze[i].y, -sink);
            if (iris[i].TryGetComponent(out Renderer r)) { if (block == null) block = new MaterialPropertyBlock(); r.GetPropertyBlock(block); block.SetColor(BaseColor, Color.Lerp(calmEyes, angryEyes, anger)); r.SetPropertyBlock(block); }
        }
    }

    private void OnEnable() { shown = -1f; }
    private void OnDestroy() { if (mouthMesh != null) Destroy(mouthMesh); }

    private void Update()
    {
        float next = shown < 0f ? target : Mathf.MoveTowards(shown, target, Time.deltaTime * 0.6f);
        float rage = angry ? Mathf.Max(Time.time < flareUntil ? 1f : 0f, 1f - Mathf.InverseLerp(0.45f, 0.9f, next)) : 0f;
        float nextAnger = Mathf.MoveTowards(anger, rage, Time.deltaTime * 4f);
        if (!Mathf.Approximately(next, shown) || !Mathf.Approximately(nextAnger, anger)) { shown = next; anger = nextAnger; Pose(shown); }
        Flash();
        Eyes();
        if (trunk == null) return;
        float shake = Mathf.Clamp01((shakeUntil - Time.time) / 0.35f);
        float sag = shown * 5f;   // a beaten tree hangs a little to one side
        trunk.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 47f) * 1.6f * shake, 0f, sag + Mathf.Sin(Time.time * 39f) * 1.6f * shake + Mathf.Sin(Time.time * 0.7f) * 0.5f);
        Tear(tearL, 0f); Tear(tearR, 0.5f);
    }

    private void Pose(float hurt)
    {
        if (leafScale == null || leafScale.Length != leaves.Length)
        {
            leafScale = new Vector3[leaves.Length]; leafPos = new Vector3[leaves.Length];
            for (int i = 0; i < leaves.Length; i++) if (leaves[i] != null) { leafScale[i] = leaves[i].transform.localScale; leafPos[i] = leaves[i].transform.localPosition; }
            eyeScale = eyeL != null ? eyeL.localScale : Vector3.one;
        }
        if (block == null) block = new MaterialPropertyBlock();
        if (trunk != null) { float thin = Mathf.Lerp(1f, thinnest, hurt); trunk.localScale = new Vector3(thin, Mathf.Lerp(1f, 0.95f, hurt), thin); }
        for (int i = 0; i < leaves.Length; i++)
        {
            if (leaves[i] == null) continue;
            // the outer blobs wither first, the last ones only shrink
            float mine = Mathf.Clamp01((hurt - 0.5f * i / Mathf.Max(1, leaves.Length - 1)) / 0.5f);
            leaves[i].transform.localScale = leafScale[i] * Mathf.Lerp(1f, i < witherTo.Length ? 0.33f : 0.01f, mine);
            leaves[i].transform.localPosition = Vector3.Lerp(leafPos[i], i < witherTo.Length ? witherTo[i] : new Vector3(0f, 8f, 0f), mine);
            leaves[i].GetPropertyBlock(block);
            if (leafColors == null || leafColors.Length != leaves.Length) leafColors = new Color[leaves.Length];
            leafColors[i] = Color.Lerp(healthyLeaves, dyingLeaves, Mathf.Clamp01(hurt * 0.8f + mine * 0.4f)) * (0.9f + 0.05f * (i % 4)); block.SetColor(BaseColor, leafColors[i]);
            leaves[i].SetPropertyBlock(block);
        }
        // eyes: calm half-closed slits; then one opens wide with worry and the other is squeezed shut
        if (eyeL != null) eyeL.localScale = new Vector3(eyeScale.x, eyeScale.y * Mathf.Lerp(Mathf.Lerp(1f, 0.3f, hurt), 1.25f, anger), eyeScale.z);
        if (eyeR != null) eyeR.localScale = new Vector3(eyeScale.x * Mathf.Lerp(1f, 1.1f, hurt), eyeScale.y * Mathf.Lerp(Mathf.Lerp(1f, 2.1f, hurt), 1.25f, anger), eyeScale.z);
        if (browL != null) browL.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(Mathf.Lerp(-4f, 24f, hurt), -27f, anger)); if (browL != null) browL.localPosition = new Vector3(browL.localPosition.x, Mathf.Lerp(0.3f, 0.19f, anger), browL.localPosition.z);
        if (browR != null) browR.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(Mathf.Lerp(4f, -24f, hurt), 27f, anger)); if (browR != null) browR.localPosition = new Vector3(browR.localPosition.x, Mathf.Lerp(0.3f, 0.19f, anger), browR.localPosition.z);
        BuildMouth(hurt);
    }

    private void Tear(Transform tear, float offset)
    {
        if (tear == null) return;
        bool crying = shown > 0.45f;
        if (tear.gameObject.activeSelf != crying) tear.gameObject.SetActive(crying);
        if (!crying) return;
        float k = Mathf.Repeat(Time.time * 0.45f + offset, 1f);
        var p = tear.localPosition; p.y = -0.15f - 1.5f * k * k; tear.localPosition = p;
        tear.localScale = new Vector3(0.13f, 0.19f, 0.07f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * 1.1f + 0.05f));
    }

    /// <summary>A jagged dark strip around the trunk: a slight smile when healthy, a wide open frown when beaten.</summary>
    private void BuildMouth(float hurt)
    {
        if (mouth == null) return;
        if (mouthMesh == null) { mouthMesh = new Mesh { name = "Mouth", hideFlags = HideFlags.DontSave }; mouthMesh.MarkDynamic(); mouth.sharedMesh = mouthMesh; }
        FillMouth(mouthMesh, Mathf.Max(hurt, anger * 0.75f), faceRadius);   // anger: teeth bared
    }

    public static void FillMouth(Mesh mesh, float hurt, float faceRadius)
    {
        const int n = 15; const float half = 0.75f;
        var v = new Vector3[n * 2]; var t = new int[(n - 1) * 6];
        for (int i = 0; i < n; i++)
        {
            float u = i / (n - 1f) * 2f - 1f, x = u * half;
            float curve = Mathf.Lerp(0.16f, -0.42f, hurt) * (u * u - 0.4f);              // + = corners up, - = corners down
            float open = Mathf.Lerp(0.05f, 0.17f, hurt) * (1f - 0.65f * u * u);
            float jag = (i % 2 == 0 ? 1f : -1f) * Mathf.Lerp(0.012f, 0.05f, hurt);
            float z = Mathf.Sqrt(Mathf.Max(0.01f, faceRadius * faceRadius - x * x)) + 0.17f;
            v[i * 2] = new Vector3(x, curve + open + jag, z); v[i * 2 + 1] = new Vector3(x, curve - open + jag, z);
        }
        for (int i = 0, k = 0; i < n - 1; i++)
        {
            int a = i * 2; t[k++] = a; t[k++] = a + 1; t[k++] = a + 2; t[k++] = a + 2; t[k++] = a + 1; t[k++] = a + 3;
        }
        mesh.Clear(); mesh.vertices = v; mesh.triangles = t; mesh.RecalculateNormals(); mesh.RecalculateBounds();
    }
}
