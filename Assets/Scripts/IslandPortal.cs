using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The way to the Wolf's island: an overturned cart, barrels and a sign around a swirling disc. It is an ordinary object in the scene ("IslandPortal",
/// arrange it as you like); IslandSystem puts it somewhere else on the edge of the forest every day and hides it at night.
///  - The Wolf walks into the disc and is moved to the island (players move themselves, like at the cave).
///  - Whoever points the crosshair at the sign sees its text rise out of it and grow, like the genie of a lamp; look away and it is sucked back in.
/// </summary>
public class IslandPortal : MonoBehaviour
{
    [Tooltip("Everything that disappears while the portal is closed.")]
    public GameObject content;
    [Tooltip("The middle of the disc; the Wolf goes in here.")]
    public Transform gate;
    public Vector3 gateSize = new Vector3(2.4f, 3.6f, 1f);
    [Tooltip("Where the Wolf comes back out (in front of the disc).")]
    public Transform front;
    [Tooltip("Pointing the crosshair at this box opens the text.")]
    public Collider signZone;
    [Tooltip("The point the text comes out of.")]
    public Transform signTop;
    [Header("What the sign says")]
    [SerializeField] private string signTitle = "THE OLD TREE";
    [SerializeField, TextArea(2, 5)] private string signText = "This portal leads to a floating island. An old tree grows there, and all the wood of this land feels its pain: hurt it, and wooden walls are weaker tonight. It is peaceful until you strike it. Then beware of its roots.";
    [Tooltip("The sign can be read from this far, metres.")]
    [SerializeField] private float readDistance = 11f;
    [SerializeField] private float openSeconds = 0.55f, closeSeconds = 0.35f;

    private IslandSystem system;
    private float open;          // 0 = inside the sign, 1 = full size
    private Camera view;
    private GUIStyle title, body, strong, rule;

    private void Awake() { if (content != null) content.SetActive(false); }   // it stands in the open only while you edit the scene

    public void Bind(IslandSystem owner) { system = owner; }

    // ---- closing: the cart, the barrels and the sign are pulled into the disc, then the disc itself shrinks to a point
    [Header("Closing")]
    [SerializeField] private float pullSeconds = 1.1f;
    [SerializeField] private float shrinkSeconds = 0.9f;
    private float closing = -1f; private Transform[] parts; private Vector3[] restPlace, restScale; private Quaternion[] restTurn; private bool[] isDisc; private Light[] lights; private float[] restRange;

    /// <summary>Everybody, every frame: is this portal open? When it stops being open it closes in front of everybody's eyes.</summary>
    public void Show(bool on)
    {
        if (content == null) return;
        if (on) { if (closing >= 0f) Rest(); if (!content.activeSelf) content.SetActive(true); }
        else if (content.activeSelf && closing < 0f) Remember();
    }

    private void Remember()
    {
        closing = 0f; int n = content.transform.childCount;
        parts = new Transform[n]; restPlace = new Vector3[n]; restScale = new Vector3[n]; restTurn = new Quaternion[n]; isDisc = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var part = parts[i] = content.transform.GetChild(i); restPlace[i] = part.localPosition; restScale[i] = part.localScale; restTurn[i] = part.localRotation;
            isDisc[i] = part.TryGetComponent(out Renderer r) && r.sharedMaterial != null && r.sharedMaterial.shader.name == "Piggy/PortalSwirl";
        }
        lights = content.GetComponentsInChildren<Light>(true); restRange = System.Array.ConvertAll(lights, l => l.range);
    }

    private void Rest()
    {
        for (int i = 0; i < parts.Length; i++) if (parts[i] != null) { parts[i].localPosition = restPlace[i]; parts[i].localScale = restScale[i]; parts[i].localRotation = restTurn[i]; }
        for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lights[i].range = restRange[i];
        closing = -1f;
    }

    private void Close()
    {
        if (closing < 0f) return;
        closing += Time.deltaTime;
        Vector3 middle = gate != null ? restPlace[System.Array.IndexOf(parts, gate) is int g && g >= 0 ? g : 0] : Vector3.up * 1.8f;
        float shrink = Mathf.Clamp01((closing - pullSeconds) / Mathf.Max(0.05f, shrinkSeconds)), disc = (1f - shrink * shrink) * (1f + 0.12f * Mathf.Sin(Mathf.Min(closing, pullSeconds) * 14f) * (shrink > 0f ? 0f : 1f));
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null) continue;
            if (isDisc[i]) { parts[i].localScale = restScale[i] * Mathf.Max(0.001f, disc); continue; }
            float k = Mathf.Clamp01((closing - 0.05f * (i % 6)) / Mathf.Max(0.05f, pullSeconds - 0.3f)); k *= k;   // one after the other, faster and faster
            parts[i].localPosition = middle + Quaternion.Euler(0f, 0f, 200f * k) * (restPlace[i] - middle) * (1f - k); parts[i].localScale = restScale[i] * Mathf.Max(0.001f, 1f - k); parts[i].localRotation = Quaternion.Euler(0f, 0f, 260f * k) * restTurn[i];
        }
        for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lights[i].range = restRange[i] * (1f - shrink);
        if (shrink >= 1f) { content.SetActive(false); Rest(); }
    }

    private void Update()
    {
        Close();
        bool looking = false;
        var nm = NetworkManager.Singleton;
        var player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        if (player != null && content != null && content.activeInHierarchy && closing < 0f && Cursor.lockState == CursorLockMode.Locked && player.TryGetComponent(out PlayerCharacter pc) && pc.HasChosen)
        {
            if (view == null || !view.transform.IsChildOf(player.transform)) view = player.GetComponentInChildren<Camera>(true);
            looking = view != null && signZone != null && signZone.Raycast(new Ray(view.transform.position, view.transform.forward), out _, readDistance);
        }
        open = Mathf.MoveTowards(open, looking ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, looking ? openSeconds : closeSeconds));
    }

    // ------------------------------------------------------------------ the genie

    private static float EaseOutBack(float t) { t -= 1f; return 1f + 2.1f * t * t * t + 1.1f * t * t; }

    private void OnGUI()
    {
        if (open <= 0.001f || view == null || signTop == null || system == null || Event.current.type != EventType.Repaint) return;
        Vector3 sp = view.WorldToScreenPoint(signTop.position);
        if (sp.z <= 0.1f) return;
        float scale = UiScale.Value, e = Mathf.Max(0f, EaseOutBack(open)), moving = 1f - open;
        float w = 560f * scale, h = 262f * scale, tail = 76f * scale;
        // the sign's place on the screen; the finished panel must fit above it and under the day timer, so a sign high on the screen gets its panel lower
        var s = new Vector2(Mathf.Clamp(sp.x, w * 0.5f + 10f, Screen.width - w * 0.5f - 10f), Mathf.Clamp(Screen.height - sp.y, h + tail + 104f * Mathf.Max(1f, scale), Screen.height - 20f));
        GUI.depth = -20;
        var old = GUI.color;

        // the body of smoke: thin at the sign, as wide as the panel at the top, waving while it moves
        const int slices = 64; float full = (h + tail) * e, tailShare = tail / (h + tail);
        for (int i = 0; i < slices; i++)
        {
            float f = (i + 0.5f) / slices;
            float wide = f < tailShare ? Mathf.Lerp(0.012f, 0.16f, Mathf.Pow(f / tailShare, 1.6f)) : Mathf.Lerp(0.16f, 1f, Mathf.SmoothStep(0f, 1f, (f - tailShare) / Mathf.Lerp(0.012f, 0.6f, moving)));
            float width = w * wide * Mathf.Lerp(0.35f, 1f, open) * Mathf.Min(1f, e);
            float sway = Mathf.Sin(f * 7f - Time.time * 9f) * (26f * moving * f + 3f * (1f - Mathf.Clamp01((f - tailShare) * 20f))) * scale;
            float y = s.y - full * (i + 1f) / slices, sh = full / slices + 1f;
            GUI.color = new Color(0.62f, 0.45f, 0.95f, 0.85f); GUI.DrawTexture(new Rect(s.x - width * 0.5f - 2f + sway, y, width + 4f, sh), Texture2D.whiteTexture);
            GUI.color = new Color(0.09f, 0.06f, 0.16f, 0.96f); GUI.DrawTexture(new Rect(s.x - width * 0.5f + sway, y, width, sh), Texture2D.whiteTexture);
        }

        if (title == null)
        {
            title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            body = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, wordWrap = true };
            strong = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            Paint(title, new Color(1f, 0.86f, 0.4f)); Paint(body, new Color(0.93f, 0.91f, 1f)); Paint(strong, new Color(0.6f, 1f, 0.65f));
            rule = new GUIStyle(strong); Paint(rule, new Color(1f, 0.55f, 0.45f));
        }
        title.fontSize = Mathf.RoundToInt(30f * scale); body.fontSize = Mathf.RoundToInt(19f * scale); strong.fontSize = rule.fontSize = Mathf.RoundToInt(19f * scale);

        // the words grow out of the sign together with the smoke
        float a = Mathf.Clamp01((open - 0.3f) / 0.5f);
        if (a > 0f)
        {
            var matrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(Vector2.one * Mathf.Max(0.02f, e), s);
            var p = new Rect(s.x - w * 0.5f, s.y - tail - h, w, h); float m = 22f * scale;
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.Label(new Rect(p.x, p.y + 14f * scale, w, 40f * scale), signTitle, title);
            GUI.Label(new Rect(p.x + m, p.y + 60f * scale, w - 2f * m, 110f * scale), signText, body);
            GUI.Label(new Rect(p.x, p.y + 176f * scale, w, 30f * scale), system.SignStatus(this), strong);
            GUI.Label(new Rect(p.x + m, p.y + 212f * scale, w - 2f * m, 30f * scale), system.SignRule(this), rule);
            GUI.matrix = matrix;
        }
        GUI.color = old;
    }

    private static void Paint(GUIStyle style, Color c) { style.normal.textColor = c; style.hover.textColor = style.active.textColor = style.focused.textColor = c; }
}
