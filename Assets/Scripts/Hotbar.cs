using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The slot bar at the bottom of the screen (text only for now). Keys 1-4 and the mouse wheel change the selected slot.
/// Only the owner of a player has one; it is added to the player at run time (PlayerCharacter).
///
///  Pig:  1 BUILD (the building hammer: build menu, placing, repair with R), 2 DEMOLISH (the demolition hammer: hold the left
///        mouse button on one of your own pieces or on scenery), 3 STONES (throwing stones at the Wolf: not made yet).
///  Wolf: 1 SLASH (the claw attack only works with this slot selected), 2 BLOW (the huff and puff: the slot is there, the
///        mechanic is not made yet).
/// </summary>
public class Hotbar : MonoBehaviour
{
    private struct Slot { public string label; public bool ready; }

    private readonly Slot[] PigSlots =
    {
        new Slot { label = "BUILD", ready = true },
        new Slot { label = "DEMOLISH", ready = true },
        new Slot { label = "STONES", ready = true },
    };
    private readonly Slot[] WolfSlots =
    {
        new Slot { label = "SLASH", ready = true },
        new Slot { label = "BLOW", ready = true },
    };

    private bool wolf;
    private bool configured;
    private PlayerCharacter character;
    private Health health;
    private MatchState match;
    private GUIStyle numberStyle, labelStyle, noteStyle;
    private BuildSystem build;
    private GameObject viewBuild, viewSledge, viewStone;
    private Mesh viewSphere;
    private Material viewMaterial;
    private Mesh viewCylinder;
    private Camera viewCamera;

    private int selected;
    public int Selected { get => selected; private set { selected = value; if (!wolf && TryGetComponent(out FirstPersonController pig)) pig.SetHeldSlot(value); } }
    /// <summary>Counts the number-key presses (not the mouse wheel) and remembers which slot the last one was for.</summary>
    public int Presses { get; private set; }
    public int LastPressed { get; private set; }
    public bool IsWolf => wolf;
    public bool BuildSelected => !wolf && Selected == 0;
    public bool DemolishSelected => !wolf && Selected == 1;
    public bool SlashSelected => wolf && Selected == 0;
    public bool StonesSelected => !wolf && Selected == 2;
    public bool BlowSelected => wolf && Selected == 1;

    private Slot[] Slots => wolf ? WolfSlots : PigSlots;

    /// <summary>Called when the character is chosen: a Pig gets the Pig slots, the Wolf the Wolf slots, and the first one is selected.</summary>
    public void Configure(bool isWolf)
    {
        if (configured && wolf == isWolf) return;
        configured = true; wolf = isWolf; Selected = 0;
    }

    /// <summary>The Wolf cannot change its tool while it fills its breath or blows.</summary>
    private bool SlotLocked { get { if (!wolf) return false; var wa = GetComponent<WolfAttack>(); return wa != null && (wa.IsChargingBlow || wa.IsBlowing); } }

    public void Select(int index)
    {
        if (SlotLocked) return;
        if (index >= 0 && index < Slots.Length) Selected = index;
    }

    private void Press(int index)
    {
        if (SlotLocked) return;
        if (index >= Slots.Length) return;
        if (!wolf && Selected == index) { Selected = -1; LastPressed = index; Presses++; return; }   // the same key again puts the tool away: nothing in the hand, nothing highlighted
        Selected = index; LastPressed = index; Presses++;
    }

    private void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        health = GetComponent<Health>();
    }

    private bool Active => configured && character != null && character.HasChosen && (health == null || health.IsAlive) && !MatchOver;
    private bool MatchOver { get { if (match == null) match = FindAnyObjectByType<MatchState>(); return match != null && match.IsOver; } }

    private void Update()
    {
        if (!Active) return;
        if (!wolf) Shader.SetGlobalFloat("_CollectSparkleHide", 0f);   // a Pig sees the stars on what it can collect
        UpdateViewmodel();
        // the build menu is a pop-up with the mouse free: the number keys still work there (1 closes it, another slot puts it away)
        if (build == null) build = GetComponent<BuildSystem>();
        bool menuOpen = build != null && build.MenuOpen;
        if (Cursor.lockState != CursorLockMode.Locked && !menuOpen) return;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.digit1Key.wasPressedThisFrame) Press(0);
            if (kb.digit2Key.wasPressedThisFrame) Press(1);
            if (kb.digit3Key.wasPressedThisFrame) Press(2);
            if (kb.digit4Key.wasPressedThisFrame)
            {
                var furPig = !wolf ? GetComponent<FirstPersonController>() : null;
                if (furPig != null && furPig.HasFurItem) furPig.RequestToggleFur();   // slot 4: put the wolf fur on or take it off
                else Press(3);
            }
        }
        HandleStones(menuOpen);
        if (menuOpen) return;
        var mouse = Mouse.current;
        if (mouse != null)
        {
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.1f && !SlotLocked)
            {
                int n = Slots.Length;
                Selected = ((Selected + (wheel < 0f ? 1 : -1)) % n + n) % n;   // wheel down = next, wheel up = previous, around the ends
            }
        }
    }

    private float nextThrowAt;
    private bool throwCharging;
    private string hintText; private float hintUntil;
    /// <summary>The server refused the throw: say why, and let the Pig try again at once (unless it was only the cooldown).</summary>
    public void ThrowRefused(string why) { Hint("NOT THROWN: " + why.ToUpper()); if (why != "cooldown") nextThrowAt = 0f; }

    private void Hint(string text) { hintText = text; hintUntil = Time.time + 1.2f; }
    private float throwChargeTime;
    private FirstPersonController pigController;
    private Inventory inventory;

    /// <summary>Slot 3 (pig): left click throws a stone, holding the right button zooms in a little to aim.</summary>
    private void HandleStones(bool menuOpen)
    {
        if (wolf) return;
        if (pigController == null) pigController = GetComponent<FirstPersonController>();
        if (pigController == null) return;
        bool locked = Cursor.lockState == CursorLockMode.Locked && !menuOpen;
        var mouse = Mouse.current;
        pigController.ZoomHeld = StonesSelected && locked && mouse != null && mouse.rightButton.isPressed;
        if (!StonesSelected || !locked || mouse == null || pigController.IsHiding) { throwCharging = false; pigController.ThrowCharging = false; HideThrowPreview(); return; }
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>(true);
        if (viewCamera == null || inventory == null) return;
        // hold the left button to charge (a farther throw), release to throw; the throw costs 3 stones and starts the cooldown
        if (!throwCharging)
        {
            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (Time.time < nextThrowAt) Hint("STONE READY IN " + (nextThrowAt - Time.time).ToString("0.0") + " s");
                else if (!inventory.CanAfford(0, pigController.StoneCost, 0)) Hint("NEED " + pigController.StoneCost + " STONES");
                else { throwCharging = true; throwChargeTime = 0f; }
            }
        }
        else
        {
            throwChargeTime = Mathf.Min(pigController.ThrowChargeSeconds, throwChargeTime + Time.deltaTime);
            if (mouse.leftButton.isPressed)
            {
                // the path this throw will fly, redrawn every frame as the charge (the speed) grows
                var pt = viewCamera.transform;
                float previewSpeed = pigController.ThrowSpeedFor(throwChargeTime / Mathf.Max(0.05f, pigController.ThrowChargeSeconds));
                Vector3 previewOrigin = pt.position + pt.forward * 0.6f - pt.up * 0.12f;
                ShowThrowPreview(previewOrigin, AimDirection(previewOrigin, pt, previewSpeed, pigController.StoneGravity) * previewSpeed, pigController.StoneGravity);
            }
            if (!mouse.leftButton.isPressed)
            {
                HideThrowPreview();
                throwCharging = false;
                nextThrowAt = Time.time + pigController.ThrowCooldown;
                var t = viewCamera.transform;
                float charge = throwChargeTime / Mathf.Max(0.05f, pigController.ThrowChargeSeconds);
                Vector3 origin = t.position + t.forward * 0.6f - t.up * 0.12f;
                pigController.RequestThrow(origin, AimDirection(origin, t, pigController.ThrowSpeedFor(charge), pigController.StoneGravity), charge);
            }
        }
        pigController.ThrowCharging = throwCharging;
    }

    /// <summary>
    /// The direction that makes the stone land where the crosshair points: the point under the crosshair (or a far point if there is
    /// nothing) is the target, and the launch angle is solved for the speed of this throw (the low arc). A target too far for the speed
    /// is thrown straight along the crosshair and falls short.
    /// </summary>
    private Vector3 AimDirection(Vector3 origin, Transform cam, float speed, float gravity)
    {
        bool wall = SolidRay(cam.position, cam.forward, 60f, out var hit);
        Vector3 target = wall ? hit.point : default;
        var trees = FindAnyObjectByType<AppleTrees>();   // an apple under the crosshair is the target (it has no collider: the ray would pass through it)
        if (trees != null && trees.TryAimApple(new Ray(cam.position, cam.forward), wall ? hit.distance : 60f, out Vector3 applePoint, out float _)) { target = applePoint; wall = true; }
        if (!wall) return cam.forward;   // nothing there (the sky): throw straight along the crosshair
        Vector3 d = target - origin; var flat = new Vector3(d.x, 0f, d.z); float dx = flat.magnitude, dy = d.y;
        if (dx < 1.5f || Vector3.Dot(d, cam.forward) < 0.3f) return cam.forward;   // the target is (almost) at your feet or behind the start of the throw: just throw ahead
        float v2 = speed * speed, disc = v2 * v2 - gravity * (gravity * dx * dx + 2f * dy * v2);
        if (disc < 0f) return cam.forward;   // too far for this throw: it falls short, along the crosshair (never lobbed up)
        float angle = Mathf.Atan((v2 - Mathf.Sqrt(disc)) / (gravity * dx));
        angle = Mathf.Clamp(angle, -0.6f, 0.95f);   // never steeper than about 55 degrees up
        return ((flat / dx) * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)).normalized;
    }

    private ResourceField aimResources;

    /// <summary>
    /// The nearest solid thing along a line for the throw's aim. This Pig's own body and small pickups (twigs, pebbles, small hay) never count:
    /// before, a pebble or the Pig's own parts under the crosshair became the "target", so the same crosshair gave different throws.
    /// </summary>
    private bool SolidRay(Vector3 from, Vector3 direction, float distance, out RaycastHit best)
    {
        best = default; bool found = false; float bestDistance = float.MaxValue;
        if (aimResources == null) aimResources = FindAnyObjectByType<ResourceField>();
        foreach (var h in Physics.RaycastAll(from, direction, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            var c = h.collider;
            if (c.transform.IsChildOf(transform)) continue;
            if (aimResources != null && aimResources.IsSmallPickup(c)) continue;
            if (h.distance < bestDistance) { bestDistance = h.distance; best = h; found = true; }
        }
        return found;
    }

    // ---- the throw preview: while the stone is charged, the path it WILL fly (dots) and where it lands (a ball) are drawn, with the same
    // aim and the same speed the throw will use, so what you see is what you get.
    private LineRenderer throwLine; private Transform throwMark; private Material throwMaterial;
    private readonly Vector3[] throwPoints = new Vector3[101];

    private void ShowThrowPreview(Vector3 origin, Vector3 velocity, float gravity)
    {
        if (throwMaterial == null) { var shader = Shader.Find("Universal Render Pipeline/Unlit"); if (shader == null) return; throwMaterial = new Material(shader) { color = new Color(1f, 0.85f, 0.3f, 1f) }; }
        if (throwLine == null)
        {
            var go = new GameObject("ThrowPreviewLine");
            throwLine = go.AddComponent<LineRenderer>();
            throwLine.useWorldSpace = true; throwLine.widthMultiplier = 0.06f; throwLine.sharedMaterial = throwMaterial;
            throwLine.startColor = throwLine.endColor = new Color(1f, 0.85f, 0.3f, 1f);
            throwLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; throwLine.receiveShadows = false;
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ball.GetComponent<Collider>());
            ball.name = "ThrowPreviewLanding"; ball.transform.localScale = Vector3.one * 0.4f;
            ball.GetComponent<Renderer>().sharedMaterial = throwMaterial;
            ball.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            throwMark = ball.transform;
        }
        const float dt = 0.04f;
        Vector3 p = origin, v = velocity; int n = 0; throwPoints[n++] = p;
        bool landed = false;
        while (n < throwPoints.Length && !landed)
        {
            v.y -= gravity * dt; Vector3 next = p + v * dt;   // the same order as StoneProjectile (speed first, then the step)
            Vector3 step = next - p; float len = step.magnitude;
            if (len > 0.0001f && SolidRay(p, step / len, len, out var hit)) { next = hit.point; landed = true; }
            throwPoints[n++] = next; p = next;
        }
        throwLine.positionCount = n; throwLine.SetPositions(throwPoints);
        throwLine.enabled = true;
        throwMark.gameObject.SetActive(landed); if (landed) throwMark.position = p;
    }

    private void HideThrowPreview()
    {
        if (throwLine != null) throwLine.enabled = false;
        if (throwMark != null) throwMark.gameObject.SetActive(false);
    }

    /// <summary>The little note under a slot: cooldown, cost, or what is missing.</summary>
    private string SlotNote(int index)
    {
        if (!wolf && index == 2 && pigController != null)
        {
            if (Time.time < nextThrowAt) return (nextThrowAt - Time.time).ToString("0.0") + " s";
            return inventory != null && inventory.CanAfford(0, pigController.StoneCost, 0) ? "-" + pigController.StoneCost + " stones per throw" : "need " + pigController.StoneCost + " stones";
        }
        if (wolf && index == 1)
        {
            var attack = GetComponent<WolfAttack>();
            if (attack != null && attack.BlowCooldownLeft > 0.05f) return attack.BlowCooldownLeft.ToString("0.0") + " s";
            return "hold left mouse";
        }
        return null;
    }

    // ---------------------------------------------------------------- the tool in your own view (the body is invisible to its owner)

    // ---- the Wolf's paw in its own view (a slash sweeps it across the screen, so you see how far and where the claws go)
    private GameObject viewPaw; private float pawT = -1f; private WolfAttack pawSource; private Material pawFur, pawClaw;
    private const float PawSeconds = 0.26f;

    private void OnPawSlash() { pawT = 0f; }

    private void UpdatePaw()
    {
        if (pawSource == null) { pawSource = GetComponent<WolfAttack>(); if (pawSource != null) pawSource.Slashed += OnPawSlash; }
        bool idle = SlashSelected;   // with the claws selected the paw rests at the bottom right
        if (!idle && pawT < 0f) { if (viewPaw != null && viewPaw.activeSelf) viewPaw.SetActive(false); return; }
        if (viewPaw == null) CreatePaw();
        viewPaw.SetActive(true);
        Vector3 rest = new Vector3(0.52f, -0.62f + Mathf.Sin(Time.time * 1.6f) * 0.008f, 0.95f); float restTilt = 12f;
        if (pawT < 0f) { viewPaw.transform.localPosition = rest; viewPaw.transform.localRotation = Quaternion.Euler(0f, 0f, restTilt); return; }
        pawT += Time.deltaTime;
        float k = pawT / PawSeconds;
        if (k >= 1.4f) { pawT = -1f; return; }
        Vector3 pos; float tilt;
        if (k < 1f)   // the claw swipe: from the bottom right, in an arc, across the view to the left
        {
            float e = k * k * (3f - 2f * k);
            pos = new Vector3(Mathf.Lerp(rest.x, -0.62f, e), Mathf.Lerp(rest.y, -0.28f, e) + Mathf.Sin(e * Mathf.PI) * 0.3f, rest.z);
            tilt = Mathf.Lerp(restTilt, 80f, e);
        }
        else   // back to rest
        {
            float e = Mathf.SmoothStep(0f, 1f, (k - 1f) / 0.4f);
            pos = Vector3.Lerp(new Vector3(-0.62f, -0.28f, rest.z), rest, e); tilt = Mathf.Lerp(80f, restTilt, e);
        }
        viewPaw.transform.localPosition = pos; viewPaw.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
    }

    private void CreatePaw()
    {
        var temp = GameObject.CreatePrimitive(PrimitiveType.Cylinder); var cylinder = temp.GetComponent<MeshFilter>().sharedMesh; Destroy(temp);
        var model = GetComponent<CharacterModel>();
        pawFur = model != null ? model.MakeToolMaterial(new Color(0.9f, 0.9f, 0.92f)) : null; pawClaw = model != null ? model.MakeToolMaterial(new Color(0.06f, 0.06f, 0.08f)) : null;
        viewPaw = new GameObject("ViewPaw") { hideFlags = HideFlags.DontSave };
        viewPaw.transform.SetParent(viewCamera.transform, false);
        void Piece(Vector3 pos, Vector3 scale, Vector3 euler, Material material)
        {
            var go = new GameObject("Part") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(viewPaw.transform, false); go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler);
            go.AddComponent<MeshFilter>().sharedMesh = cylinder;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = material; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }
        // the arm comes up from the bottom of the screen, the paw is on top with three claws pointing up
        Piece(new Vector3(0f, -0.4f, 0f), new Vector3(0.2f, 0.36f, 0.2f), Vector3.zero, pawFur);              // the arm
        Piece(new Vector3(0f, 0.0f, 0f), new Vector3(0.27f, 0.08f, 0.22f), Vector3.zero, pawFur);             // the paw
        for (int i = -1; i <= 1; i++) Piece(new Vector3(i * 0.085f, 0.18f, 0f), new Vector3(0.032f, 0.12f, 0.032f), new Vector3(0f, 0f, -i * 9f), pawClaw);   // three claws
        viewPaw.SetActive(false);
    }

    private void UpdateViewmodel()
    {
        if (LobbyHud.Waiting)   // nothing in the hands (and no paw) while the lobby waits
        {
            if (viewBuild != null) viewBuild.SetActive(false); if (viewSledge != null) viewSledge.SetActive(false); if (viewStone != null) viewStone.SetActive(false); if (viewPaw != null) viewPaw.SetActive(false);
            return;
        }
        bool pig = !wolf;
        if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>(true);
        if (wolf && viewCamera != null) UpdatePaw();   // the Wolf's own view: a paw that sweeps across the screen when it slashes
        if (!pig || viewCamera == null) { if (viewBuild != null) viewBuild.SetActive(false); if (viewSledge != null) viewSledge.SetActive(false); if (viewStone != null) viewStone.SetActive(false); return; }
        if (viewBuild == null) CreateViewmodels();
        if (viewBuild == null) return;
        viewBuild.SetActive(Selected == 0);
        viewSledge.SetActive(Selected == 1);
        if (viewStone != null) viewStone.SetActive(Selected == 2 && (throwCharging || Time.time >= nextThrowAt));   // gone from the hand while the next stone is being picked up
        if (swingT >= 0f && viewBuild != null)
        {
            swingT += Time.deltaTime;
            float k = swingT / 0.45f;
            float down = k < 0.4f ? Mathf.Lerp(0f, -35f, k / 0.4f) : (k < 0.6f ? Mathf.Lerp(-35f, 55f, (k - 0.4f) / 0.2f) : Mathf.Lerp(55f, 0f, (k - 0.6f) / 0.4f));   // up, the blow, back
            if (k >= 1f) { swingT = -1f; down = 0f; }
            viewBuild.transform.localRotation = Quaternion.Euler(BuildViewRotation.eulerAngles.x + down, BuildViewRotation.eulerAngles.y, BuildViewRotation.eulerAngles.z);
        }
    }

    private static readonly Quaternion BuildViewRotation = Quaternion.Euler(12f, -8f, 12f);

    private void CreateViewmodels()
    {
        var model = GetComponent<CharacterModel>();
        if (model == null) return;
        viewMaterial = model.MakeToolMaterial(new Color(0.82f, 0.54f, 0.34f));
        if (viewMaterial == null) return;
        var temp = GameObject.CreatePrimitive(PrimitiveType.Cylinder); viewCylinder = temp.GetComponent<MeshFilter>().sharedMesh; Destroy(temp);
        viewBuild = MakeTool("ViewBuildHammer", 0.62f, 0.04f, 0.13f, 0.06f, new Vector3(0.5f, -0.78f, 0.8f), BuildViewRotation, darkWood: true);   // the same look as the one the others see: tan handle, light head
        viewSledge = MakeTool("ViewSledgehammer", 0.8f, 0.05f, 0.34f, 0.22f, new Vector3(0.82f, -0.88f, 0.95f), BuildViewRotation, darkWood: false);     // orange handle and a grey head, at the right edge
        // a stone in the right hand, low in the view (slot 3)
        var tmpSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere); viewSphere = tmpSphere.GetComponent<MeshFilter>().sharedMesh; Destroy(tmpSphere);
        viewStone = new GameObject("ViewStone") { hideFlags = HideFlags.DontSave };
        viewStone.transform.SetParent(viewCamera.transform, false);
        viewStone.transform.localPosition = new Vector3(0.32f, -0.3f, 0.62f); viewStone.transform.localScale = new Vector3(0.2f, 0.15f, 0.19f);
        viewStone.AddComponent<MeshFilter>().sharedMesh = viewSphere;
        var stoneRenderer = viewStone.AddComponent<MeshRenderer>(); stoneRenderer.sharedMaterial = darkMaterial(new Color(0.5f, 0.52f, 0.58f), ref capMat2);
        stoneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; stoneRenderer.receiveShadows = false;
        viewStone.SetActive(false);
    }

    /// <summary>A handle (a thin cylinder) with a head (a thicker, shorter cylinder across its top), parented to the camera.</summary>
    private GameObject MakeTool(string name, float handleLength, float handleWidth, float headLength, float headWidth, Vector3 localPosition, Quaternion localRotation, bool darkWood)
    {
        var root = new GameObject(name) { hideFlags = HideFlags.DontSave };
        root.transform.SetParent(viewCamera.transform, false);
        root.transform.localPosition = localPosition; root.transform.localRotation = localRotation;
        var handle = Part(root.transform, new Vector3(0f, handleLength * 0.5f, 0f), new Vector3(handleWidth, handleLength * 0.5f, handleWidth), Quaternion.identity);
        var head = Part(root.transform, new Vector3(0f, handleLength + headWidth * 0.2f, 0f), darkWood ? new Vector3(0.13f, 0.055f, 0.13f) : new Vector3(headWidth, headLength * 0.5f, headWidth), Quaternion.Euler(90f, 0f, 0f));   // the build hammer's head points along the view, so only its end is seen (as on the Pig in the world)
        head.GetComponent<MeshRenderer>().sharedMaterial = darkWood ? darkMaterial(new Color(0.86f, 0.85f, 0.82f), ref dark) : darkMaterial(new Color(0.86f, 0.85f, 0.82f), ref steel);
        if (!darkWood)   // the sledgehammer: a dark end cap on the outer end of the big light head
        {
            foreach (float side in new[] { -1f, 1f })   // a cap on both ends; the head points along the view like the build hammer's, so you see one of them
            {
                var cap = Part(root.transform, new Vector3(0f, handleLength + headWidth * 0.2f, side * headLength * 0.5f), new Vector3(headWidth * 1.04f, headLength * 0.05f, headWidth * 1.04f), Quaternion.Euler(90f, 0f, 0f));
                cap.GetComponent<MeshRenderer>().sharedMaterial = darkMaterial(new Color(0.3f, 0.32f, 0.38f), ref capMat);
            }
        }
        root.SetActive(false);
        return root;
    }

    private Material dark, steel, capMat, capMat2;
    private Material darkMaterial(Color colour, ref Material cache)
    {
        if (cache == null) { var model = GetComponent<CharacterModel>(); cache = model != null ? model.MakeToolMaterial(colour) : viewMaterial; }
        return cache;
    }

    private float swingT = -1f;
    /// <summary>A quick hammer blow of the tool in your own view (when you have just built something).</summary>
    public void PlayBuildSwing() { swingT = 0f; }

    private GameObject Part(Transform parent, Vector3 position, Vector3 scale, Quaternion rotation)
    {
        var go = new GameObject("Part") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position; go.transform.localScale = scale; go.transform.localRotation = rotation;
        go.AddComponent<MeshFilter>().sharedMesh = viewCylinder;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = viewMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        return go;
    }

    private void OnDestroy()
    {
        if (throwLine != null) Destroy(throwLine.gameObject);
        if (throwMark != null) Destroy(throwMark.gameObject);
        if (throwMaterial != null) Destroy(throwMaterial);
        if (viewBuild != null) Destroy(viewBuild);
        if (viewSledge != null) Destroy(viewSledge);
        if (viewStone != null) Destroy(viewStone);
        if (capMat2 != null) Destroy(capMat2);
        if (viewPaw != null) Destroy(viewPaw);
        if (pawFur != null) Destroy(pawFur);
        if (pawClaw != null) Destroy(pawClaw);
        if (pawSource != null) pawSource.Slashed -= OnPawSlash;
        if (viewMaterial != null) Destroy(viewMaterial);
        if (dark != null) Destroy(dark);
        if (steel != null) Destroy(steel);
        if (capMat != null) Destroy(capMat);
    }

    private void OnGUI()
    {
        if (LobbyHud.Waiting) return;
        if (!Active) return;
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -35;
        if (numberStyle == null)
        {
            numberStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            labelStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            noteStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerCenter };
        }
        var slots = Slots;
        float w = 150f * scale, h = 52f * scale, gap = 8f * scale;
        var furOwner = !wolf ? GetComponent<FirstPersonController>() : null;
        bool showFur = furOwner != null && furOwner.HasFurItem;
        int shown = slots.Length + (showFur ? 1 : 0);
        float total = shown * w + (shown - 1) * gap;
        float x0 = (Screen.width - total) * 0.5f, y = Screen.height - h - 14f * scale;
        numberStyle.fontSize = Mathf.RoundToInt(15f * scale); labelStyle.fontSize = Mathf.RoundToInt(19f * scale); noteStyle.fontSize = Mathf.RoundToInt(11f * scale);
        var prev = GUI.color;
        for (int i = 0; i < slots.Length; i++)
        {
            var r = new Rect(x0 + i * (w + gap), y, w, h);
            bool selected = i == Selected;
            GUI.color = selected ? new Color(1f, 0.85f, 0.25f, 0.95f) : new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = selected ? new Color(0.12f, 0.1f, 0.02f, 0.9f) : new Color(0.1f, 0.1f, 0.1f, 0.85f);
            GUI.DrawTexture(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            numberStyle.normal.textColor = selected ? new Color(1f, 0.9f, 0.4f) : new Color(0.75f, 0.75f, 0.75f); numberStyle.hover.textColor = numberStyle.normal.textColor;
            GUI.Label(new Rect(r.x + 8f * scale, r.y + 4f * scale, 30f * scale, 22f * scale), (i + 1).ToString(), numberStyle);
            labelStyle.normal.textColor = !slots[i].ready ? new Color(0.55f, 0.55f, 0.55f) : selected ? Color.white : new Color(0.85f, 0.85f, 0.85f); labelStyle.hover.textColor = labelStyle.normal.textColor;
            GUI.Label(new Rect(r.x, r.y + 4f * scale, r.width, r.height - 12f * scale), slots[i].label, labelStyle);
            if (!slots[i].ready)
            {
                noteStyle.normal.textColor = new Color(0.65f, 0.65f, 0.65f); noteStyle.hover.textColor = noteStyle.normal.textColor;
                GUI.Label(new Rect(r.x, r.y, r.width, r.height - 3f * scale), "not ready yet", noteStyle);
            }
            else
            {
                string note = SlotNote(i);
                if (!string.IsNullOrEmpty(note)) { noteStyle.normal.textColor = new Color(0.7f, 0.78f, 0.85f); noteStyle.hover.textColor = noteStyle.normal.textColor; GUI.Label(new Rect(r.x, r.y, r.width, r.height - 3f * scale), note, noteStyle); }
            }
        }
        if (!string.IsNullOrEmpty(hintText) && Time.time < hintUntil)   // why nothing was thrown
        {
            noteStyle.fontSize = Mathf.RoundToInt(18f * scale); noteStyle.alignment = TextAnchor.MiddleCenter;
            noteStyle.normal.textColor = new Color(1f, 0.8f, 0.5f); noteStyle.hover.textColor = noteStyle.normal.textColor;
            GUI.Label(new Rect(0f, Screen.height * 0.5f + 40f * scale, Screen.width, 30f * scale), hintText, noteStyle);
            noteStyle.alignment = TextAnchor.LowerCenter;
        }
        if (showFur)   // the 4th slot: the wolf fur (not a tool: it is put on and taken off)
        {
            var fr = new Rect(x0 + slots.Length * (w + gap), y, w, h);
            bool worn = furOwner.FurActive;
            GUI.color = worn ? new Color(0.65f, 0.8f, 1f, 0.95f) : new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(fr, Texture2D.whiteTexture);
            GUI.color = worn ? new Color(0.05f, 0.1f, 0.15f, 0.9f) : new Color(0.1f, 0.1f, 0.1f, 0.85f); GUI.DrawTexture(new Rect(fr.x + 2f, fr.y + 2f, fr.width - 4f, fr.height - 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            numberStyle.normal.textColor = worn ? new Color(0.7f, 0.85f, 1f) : new Color(0.75f, 0.75f, 0.75f); numberStyle.hover.textColor = numberStyle.normal.textColor;
            GUI.Label(new Rect(fr.x + 8f * scale, fr.y + 4f * scale, 30f * scale, 22f * scale), "4", numberStyle);
            labelStyle.normal.textColor = worn ? Color.white : new Color(0.85f, 0.85f, 0.85f); labelStyle.hover.textColor = labelStyle.normal.textColor;
            GUI.Label(new Rect(fr.x, fr.y + 4f * scale, fr.width, fr.height - 12f * scale), "FUR", labelStyle);
            noteStyle.normal.textColor = new Color(0.7f, 0.78f, 0.85f); noteStyle.hover.textColor = noteStyle.normal.textColor;
            GUI.Label(new Rect(fr.x, fr.y, fr.width, fr.height - 3f * scale), (worn ? "worn  " : "stowed  ") + Mathf.CeilToInt(furOwner.FurRemaining) + " s", noteStyle);
        }
        if (!wolf && pigController != null && pigController.HasPickaxe)   // what the cave gave this Pig
        {
            noteStyle.fontSize = Mathf.RoundToInt(16f * scale); noteStyle.alignment = TextAnchor.MiddleLeft; noteStyle.normal.textColor = new Color(0.85f, 0.9f, 1f); noteStyle.hover.textColor = noteStyle.normal.textColor;
            string text = pigController.HasPickaxe ? "PICKAXE" : "";
            GUI.Label(new Rect(14f * scale, Screen.height - 120f * scale, 500f * scale, 26f * scale), text, noteStyle);
            noteStyle.alignment = TextAnchor.LowerCenter;
        }
        if (throwCharging && pigController != null)   // the throw POWER bar (under the crosshair): the longer you hold, the farther it flies; letting go at any moment throws
        {
            float bw = 220f * scale, bh = 12f * scale;
            var bar = new Rect((Screen.width - bw) * 0.5f, Screen.height * 0.5f + 70f * scale, bw, bh);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.85f, 0.3f); GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(throwChargeTime / Mathf.Max(0.05f, pigController.ThrowChargeSeconds)), bar.height), Texture2D.whiteTexture);
        }
        GUI.color = prev;
    }
}
