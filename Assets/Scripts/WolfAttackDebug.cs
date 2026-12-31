using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Temporary developer tool, toggled with F3: draws the Wolf's three claw hitboxes as wireframe boxes in the game
/// itself (not only in the Scene View) plus an information panel.
///
/// - Cyan boxes: where the three boxes are RIGHT NOW (what an attack fired this instant would test). They follow the
///   Wolf and turn with it.
/// - Red boxes: the three boxes of the most recent attack, kept on screen for a moment.
///
/// It only reads WolfAttack: the boxes come from the same functions the real attack uses, so the drawing cannot differ
/// from the hit detection. It never changes anything about combat; with debug off, nothing is created or drawn.
/// </summary>
public class WolfAttackDebug : NetworkBehaviour
{
    [SerializeField] private Key toggleKey = Key.F3;
    [SerializeField] private float lastAttackShownSeconds = 1.5f;
    [SerializeField] private float lineWidth = 0.035f;

    private bool enabledNow;
    private bool wasKey;
    private Material lineMaterial;
    private GameObject root;
    private readonly Dictionary<WolfAttack, LineRenderer[]> lines = new Dictionary<WolfAttack, LineRenderer[]>();
    private readonly Vector3[] centers = new Vector3[3];
    private readonly Quaternion[] rotations = new Quaternion[3];
    private static readonly int[] EdgePath = { 0, 1, 2, 3, 0, 4, 5, 1, 5, 6, 2, 6, 7, 3, 7, 4 }; // one stroke over all 12 edges
    private GUIStyle infoStyle;

    public bool DebugOn => enabledNow;

    private void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        var kb = Keyboard.current;
        bool held = kb != null && kb[toggleKey].isPressed;
        bool pressed = held && !wasKey;
        wasKey = held;
        if (pressed) SetDebug(!enabledNow);

        if (enabledNow) Draw();
    }

    public void SetDebug(bool on)
    {
        enabledNow = on;
        if (!on) Clear();
    }

    public override void OnNetworkDespawn() => Clear();

    public override void OnDestroy()
    {
        Clear();
        if (lineMaterial != null) Destroy(lineMaterial);
        base.OnDestroy(); // NetworkBehaviour's own cleanup must still run
    }

    private void Clear()
    {
        if (root != null) Destroy(root);
        root = null;
        lines.Clear();
    }

    private void Draw()
    {
        var wolves = FindObjectsByType<WolfAttack>();
        var alive = new HashSet<WolfAttack>();
        foreach (var wa in wolves)
        {
            if (!wa.IsSpawned || !wa.TryGetComponent(out WolfController wc) || !wc.enabled) continue;  // only active Wolves
            alive.Add(wa);
            if (!lines.TryGetValue(wa, out var set)) lines[wa] = set = CreateLines();

            wa.GetCurrentBoxes(centers, rotations);
            for (int i = 0; i < 3; i++) SetBox(set[i], centers[i], rotations[i], wa.HitboxSize, true, new Color(0.1f, 1f, 1f));

            bool showLast = wa.LastAttackTime >= 0f && Time.time - wa.LastAttackTime < lastAttackShownSeconds;
            if (showLast) wa.GetLastAttackBoxes(centers, rotations);
            for (int i = 0; i < 3; i++) SetBox(set[3 + i], centers[i], rotations[i], wa.HitboxSize, showLast, new Color(1f, 0.15f, 0.1f));
        }

        // forget Wolves that are gone / no longer Wolves
        var gone = new List<WolfAttack>();
        foreach (var kv in lines) if (kv.Key == null || !alive.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (var g in gone) { foreach (var lr in lines[g]) if (lr != null) Destroy(lr.gameObject); lines.Remove(g); }
    }

    private LineRenderer[] CreateLines()
    {
        if (root == null) root = new GameObject("WolfAttackDebugLines") { hideFlags = HideFlags.DontSave };
        if (lineMaterial == null)
        {
            // Always drawn on top of the scene, so the boxes stay visible behind trees and grass.
            var shader = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Universal Render Pipeline/Unlit");
            lineMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            if (lineMaterial.HasProperty("_ZTest")) lineMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            if (lineMaterial.HasProperty("_ZWrite")) lineMaterial.SetInt("_ZWrite", 0);
            if (lineMaterial.HasProperty("_Cull")) lineMaterial.SetInt("_Cull", 0);
            lineMaterial.renderQueue = 4000;
        }
        var set = new LineRenderer[6];
        for (int i = 0; i < 6; i++)
        {
            var go = new GameObject("box" + i) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = EdgePath.Length;
            lr.widthMultiplier = lineWidth;
            lr.sharedMaterial = lineMaterial;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCapVertices = 2;
            set[i] = lr;
        }
        return set;
    }

    private static void SetBox(LineRenderer lr, Vector3 center, Quaternion rotation, Vector3 size, bool visible, Color color)
    {
        lr.enabled = visible;
        if (!visible) return;
        lr.startColor = lr.endColor = color;
        var h = size * 0.5f;
        var corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            corners[i] = center + rotation * c;
        }
        // reorder into the standard cube numbering used by EdgePath: bottom ring 0-1-2-3, top ring 4-5-6-7
        var ring = new[] { corners[0], corners[1], corners[3], corners[2], corners[4], corners[5], corners[7], corners[6] };
        for (int i = 0; i < EdgePath.Length; i++) lr.SetPosition(i, ring[EdgePath[i]]);
    }

    // ------------------------------------------------------------------ information panel

    private void OnGUI()
    {
        if (!IsSpawned || !IsOwner || !enabledNow) return;

        WolfAttack mine = null;
        foreach (var wa in FindObjectsByType<WolfAttack>()) if (wa.IsOwner) mine = wa;
        WolfAttack any = mine;
        if (any == null) foreach (var wa in FindObjectsByType<WolfAttack>()) if (wa.TryGetComponent(out WolfController wc) && wc.enabled) any = wa;

        string text = "WOLF ATTACK DEBUG   (F3 to hide)\n";
        if (any == null) text += "No Wolf in play.";
        else
        {
            any.GetCurrentBoxes(centers, rotations);
            // reach measured in the Wolf's own frame, from the real box corners
            var inv = Quaternion.Inverse(Quaternion.Euler(0f, any.transform.eulerAngles.y, 0f));
            float minX = 99, maxX = -99, minY = 99, maxY = -99, minZ = 99, maxZ = -99;
            var feet = any.transform.position; var cc = any.GetComponent<CharacterController>(); float feetY = feet.y + cc.center.y - cc.height * 0.5f;
            var s = any.HitboxSize * 0.5f;
            for (int b = 0; b < 3; b++)
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? -s.x : s.x, (i & 2) == 0 ? -s.y : s.y, (i & 4) == 0 ? -s.z : s.z);
                    var local = inv * (centers[b] + rotations[b] * c - any.transform.position);
                    minX = Mathf.Min(minX, local.x); maxX = Mathf.Max(maxX, local.x);
                    minZ = Mathf.Min(minZ, local.z); maxZ = Mathf.Max(maxZ, local.z);
                    float yAbove = centers[b].y + (rotations[b] * c).y - feetY; minY = Mathf.Min(minY, yAbove); maxY = Mathf.Max(maxY, yAbove);
                }
            var sz = any.HitboxSize;
            text += "3 claw hitboxes = ONE attack (each target hit once)\n";
            text += "Each box (W x L x D):  " + sz.x.ToString("0.00") + " x " + sz.y.ToString("0.00") + " x " + sz.z.ToString("0.00") + " m\n";
            text += "Spacing " + any.PieceSpacing.ToString("0.00") + "  stagger " + any.PieceStagger.ToString("0.00") + "  tilt " + any.PieceRoll.ToString("0") + " deg\n";
            var eye = any.TryGetComponent(out WolfController eyeOwner) ? eyeOwner.EyePosition : any.transform.position;
            text += "Claw centre: " + Vector3.Distance(eye, centers[1]).ToString("0.00") + " m from the eye (max " + any.SlashForward.ToString("0.00") + "; less = it landed on something)\n";
            text += "Close zone: any Pig within " + any.ProximityRadius.ToString("0.0") + " m of the body, in front, is hit\n";
            text += "Reach from the Wolf's centre:  " + minZ.ToString("0.00") + " to " + maxZ.ToString("0.00") + " m forward\n";
            text += "Width: " + minX.ToString("0.00") + " to +" + maxX.ToString("0.00") + " m   Height: " + minY.ToString("0.00") + " to " + maxY.ToString("0.00") + " m above feet\n";
            text += "Damage " + any.Damage + "   Cooldown " + any.Cooldown.ToString("0.0") + " s\n";
            text += "Cyan = boxes now, Red = last attack" + (any.LastAttackTime >= 0f ? " (" + (Time.time - any.LastAttackTime).ToString("0.0") + " s ago)" : " (none yet)");
        }

        if (infoStyle == null) infoStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, richText = false };
        infoStyle.fontSize = Mathf.RoundToInt(15f * Mathf.Clamp(Screen.height / 1080f, 1f, 2f));
        var r = new Rect(14f, 100f, 640f, 260f);
        infoStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f); infoStyle.hover.textColor = infoStyle.active.textColor = infoStyle.normal.textColor;
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, infoStyle);
        infoStyle.normal.textColor = new Color(0.6f, 1f, 1f); infoStyle.hover.textColor = infoStyle.active.textColor = infoStyle.normal.textColor;
        GUI.Label(r, text, infoStyle);
    }
}
