using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public enum PlaceResult { Ok, NoSupport, TooHigh, Obstructed, InvalidGround, NotBuildable, OutsidePlain, NeedsSkill, TooMany, OnlyOne }

/// <summary>
/// Modular building for Pig players: a build menu (B), a green/red ghost preview, rotation, optional snapping, and
/// server-validated placement paid from the builder's own inventory. The Wolf cannot build.
///
/// TWO SEPARATE SYSTEMS:
///  - Snapping (client convenience): moves the ghost onto grid / connection points. It only chooses WHERE to ask.
///  - Structural validation (Evaluate): decides whether a piece may stand there. It never looks at snapping, and the
///    server runs it again on every request, so switching snapping off can never allow a floating or unsupported piece.
///    The piece's height always comes from what supports it (ground, foundation top, wall top), never from the player.
///
/// Rules: Foundation on flat valid ground. Wall on top of a Foundation (level 1), a Wall or a Roof used as a floor (next level),
/// up to maxWallLevels. Roof on top of Walls, or next to a Roof that rests on a Wall. Nothing may overlap trees, rocks, resources, players or other structures.
/// </summary>
public partial class BuildSystem : NetworkBehaviour
{
    [Header("Content")]
    [SerializeField] private BuildCatalog catalog;
    [Tooltip("Generic networked prefab (NetworkObject + BuildingPiece). Must be in the network prefab list.")]
    [SerializeField] private GameObject buildingPrefab;

    [Header("Input (configurable)")]
    [SerializeField] private Key menuKey = Key.B;
    [SerializeField] private Key rotateKey = Key.R;
    [SerializeField] private Key rotateBackKey = Key.T;
    [SerializeField] private Key snapToggleKey = Key.G;
    [Tooltip("Build menu: switch the material tab (Hay, Wood, Stone). Also works while placing a piece.")]
    [SerializeField] private Key tabLeftKey = Key.LeftArrow;
    [SerializeField] private Key tabRightKey = Key.RightArrow;
    [Tooltip("Rotation step with snapping OFF.")]
    [SerializeField] private float rotateStep = 15f;

    [Tooltip("How far a ladder stands from the middle plane of the wall it leans on, metres.")]
    [SerializeField] private float ladderWallOffset = 0.17f;

    [Header("Snapping")]
    [SerializeField] private bool snappingOnByDefault = true;
    [Tooltip("Foundation grid size (a foundation is 3 x 3).")]
    [SerializeField] private float gridSize = 3f;
    [Tooltip("How close (metres) a connection point must be to the aim point for the ghost to snap to it.")]
    [SerializeField] private float snapDistance = 3.5f;
    [Tooltip("Rotation step with snapping ON.")]
    [SerializeField] private float snappedRotateStep = 90f;

    [Header("Structure rules")]
    [Tooltip("Walls may be stacked this many levels high (level 1 stands on a Foundation).")]
    [SerializeField] private int maxWallLevels = 3;
    [Tooltip("How far (metres) the base of a wall may sit outside the edge of what supports it.")]
    [SerializeField] private float supportTolerance = 0.2f;
    [Tooltip("Ground under a foundation may differ by at most this much between its centre and corners.")]
    [SerializeField] private float groundFlatnessTolerance = 0.15f;
    [Tooltip("A new Roof is refused if another Roof's centre is closer than this (same place). Roofs on neighbouring cells are 3 m apart.")]
    [SerializeField] private float roofSamePlaceDistance = 2f;

    [Tooltip("Snapping of walls and roofs: how much one metre of height counts against one metre sideways (higher = the storey you look at matters more).")]
    [SerializeField] private float storeyWeight = 0.4f;

    [Header("Placement")]
    [Tooltip("How far in front of the player a structure can be placed.")]
    [SerializeField] private float maxPlaceDistance = 7f;
    [Tooltip("Extra distance the SERVER tolerates (latency).")]
    [SerializeField] private float serverDistanceTolerance = 3f;
    [Tooltip("Structures must stay inside +/- this distance from the centre (the ground is 100 x 100).")]
    [SerializeField] private float halfExtent = 48f;
    [Tooltip("Building is only allowed on the open plain inside the ring of trees (ForestZone clearing radius), minus this margin.")]
    [SerializeField] private float plainMargin = 0.5f;
    [SerializeField] private float placeCooldown = 0.4f;

    private PlayerCharacter character;
    private WolfController wolf;
    private Health health;
    private Inventory inventory;
    private Hotbar hotbar;
    private int seenHotbarPresses;
    private Camera playerCamera;
    private ResourceField resourceField;

    // owner state
    private bool menuOpen;
    private int selected = -1;
    private float ghostYaw;
    private bool snapping;
    private GameObject ghost;
    private Material ghostGreen, ghostRed, ghostDepth; private Material[] greenTones, redTones;   // the ghost has the shape of the finished piece: one tone per colour
    private PieceLook ghostLook; private BuildCatalog.PartMaterial ghostMadeOf; private bool ghostPaintedValid;
    private bool ghostValid;
    private string ghostReason = "";
    private Vector3 ghostPosition;
    private float ghostAppliedYaw;
    private PlaceResult ghostResult;
    private string message = "";
    private float messageUntil;
    private bool wasMenuKey, wasRotate, wasRotateBack, wasSnap, wasLmb, wasRmb;
    private bool wasTabLeft, wasTabRight;
    private static readonly BuildCatalog.PartMaterial[] tabOrder = { BuildCatalog.PartMaterial.Hay, BuildCatalog.PartMaterial.Wood, BuildCatalog.PartMaterial.Stone, BuildCatalog.PartMaterial.Wood };
    private int tab = 1;   // 0 hay, 1 wood, 2 stone, 3 others (things that are not made of one chosen material; they count as wood)
    private const int OthersTab = 3;
    private ForestZone forestZone;
    public BuildCatalog.PartMaterial SelectedMaterial => tabOrder[tab];

    // server state
    private float lastPlaceTime = -999f;

    public Key MenuKey => menuKey;
    public Key RotateKey => rotateKey;
    public Key RotateBackKey => rotateBackKey;
    public Key SnapToggleKey => snapToggleKey;
    public bool MenuOpen => menuOpen;
    public int SelectedItem => selected;
    public bool GhostValid => ghostValid;
    public string GhostReason => ghostReason;
    public GameObject Ghost => ghost;
    public bool Snapping => snapping;
    public int MaxWallLevels => maxWallLevels;
    public Vector3 GhostPosition => ghostPosition;
    public float GhostYaw => ghostAppliedYaw;
    public PlaceResult GhostResult => ghostResult;

    /// <summary>Only Pigs build: not the Wolf, not a dead player, not someone still choosing a character.</summary>
    public bool CanBuild =>
        character != null && character.HasChosen && (wolf == null || !wolf.enabled) && (health == null || health.IsAlive) && !(TryGetComponent(out FirstPersonController pig) && (pig.IsHiding || pig.CarriesBucket));

    private void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        wolf = GetComponent<WolfController>();
        health = GetComponent<Health>();
        inventory = GetComponent<Inventory>();
        snapping = snappingOnByDefault;
    }

    public override void OnNetworkSpawn() => playerCamera = GetComponentInChildren<Camera>(true);

    public override void OnNetworkDespawn()
    {
        DestroyGhost();
        menuOpen = false;
        selected = -1;
    }

    public override void OnDestroy()
    {
        if (ghostGreen != null) Destroy(ghostGreen);
        if (ghostRed != null) Destroy(ghostRed);
        if (ghostDepth != null) Destroy(ghostDepth);
        if (greenTones != null) foreach (var m in greenTones) if (m != null) Destroy(m);
        if (redTones != null) foreach (var m in redTones) if (m != null) Destroy(m);
        menuSheet.Release();
        base.OnDestroy(); // NetworkBehaviour's own cleanup must still run
    }

    // ------------------------------------------------------------------ owner: input, menu, ghost

    private void Update()
    {
        if (!IsSpawned || !IsOwner || catalog == null) return;

        if (!CanBuild) { CloseAll(false); return; }

        // Building needs the building hammer in the hand (slot 1). B brings it out; any other slot puts the build modes away.
        if (hotbar == null) hotbar = GetComponent<Hotbar>();
        if (hotbar != null)
        {
            var kbNow = Keyboard.current;
            bool bDown = kbNow != null && kbNow[menuKey].isPressed;
            if (bDown && !wasMenuKey && !hotbar.BuildSelected) hotbar.Select(0);
            if (!hotbar.BuildSelected)
            {
                if (menuOpen || selected >= 0) CloseAll(true);
                wasMenuKey = bDown;
                return;
            }
            // Pressing 1 pops the build menu up (a test): with the cursor free you pick the material and the piece with the mouse; pressing 1 again closes it
            if (hotbar.Presses != seenHotbarPresses)
            {
                seenHotbarPresses = hotbar.Presses;
                if (hotbar.LastPressed == 0) { if (menuOpen) SetMenu(false); else { if (selected >= 0) CancelPlacement(); SetMenu(true); } }
            }
        }

        var kb = Keyboard.current; var mouse = Mouse.current;
        bool menuKeyHeld = kb != null && kb[menuKey].isPressed;
        bool rotateHeld = kb != null && kb[rotateKey].isPressed;
        bool rotateBackHeld = kb != null && kb[rotateBackKey].isPressed;
        bool snapHeld = kb != null && kb[snapToggleKey].isPressed;
        bool lmb = mouse != null && mouse.leftButton.isPressed;
        bool rmb = mouse != null && mouse.rightButton.isPressed;
        bool menuPressed = menuKeyHeld && !wasMenuKey, rotatePressed = rotateHeld && !wasRotate, rotateBackPressed = rotateBackHeld && !wasRotateBack;
        bool snapPressed = snapHeld && !wasSnap, lmbPressed = lmb && !wasLmb, rmbPressed = rmb && !wasRmb;
        wasMenuKey = menuKeyHeld; wasRotate = rotateHeld; wasRotateBack = rotateBackHeld; wasSnap = snapHeld; wasLmb = lmb; wasRmb = rmb;

        bool tabLeftHeld = kb != null && kb[tabLeftKey].isPressed, tabRightHeld = kb != null && kb[tabRightKey].isPressed;
        bool tabLeftPressed = tabLeftHeld && !wasTabLeft, tabRightPressed = tabRightHeld && !wasTabRight;
        wasTabLeft = tabLeftHeld; wasTabRight = tabRightHeld;
        if ((menuOpen || selected >= 0) && (tabLeftPressed || tabRightPressed))
            
        {
            if (selected >= 0) { if (tab != OthersTab) tab = (tab + (tabRightPressed ? 1 : 2)) % 3; }   // placing: only the material of the same piece changes
            else tab = (tab + (tabRightPressed ? 1 : 3)) % 4;
        }

        if (snapPressed) { snapping = !snapping; Say("SNAPPING: " + (snapping ? "ON" : "OFF")); }

        if (menuPressed)
        {
            if (selected >= 0) CancelPlacement();       // B while placing = cancel
            else SetMenu(!menuOpen);
        }

        // Esc (handled by the movement controller) hands the mouse back / re-locks it: leave build modes then.
        if (menuOpen && Cursor.lockState == CursorLockMode.Locked) menuOpen = false;
        if (selected >= 0 && Cursor.lockState != CursorLockMode.Locked) CancelPlacement();

        if (selected < 0) return;

        float step = snapping ? snappedRotateStep : rotateStep;
        if (rotatePressed) ghostYaw = Mathf.Repeat(ghostYaw + step, 360f);
        if (rotateBackPressed) ghostYaw = Mathf.Repeat(ghostYaw - step, 360f);
        if (rmbPressed) { CancelPlacement(); return; }

        UpdateGhost();

        if (lmbPressed)
        {
            if (!ghostValid) { Say(string.IsNullOrEmpty(ghostReason) ? "OBSTRUCTED" : ghostReason); return; }
            PlaceRpc(selected, (byte)SelectedMaterial, ghostPosition, ghostAppliedYaw);
        }
    }

    private void SetMenu(bool open)
    {
        menuOpen = open;
        Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = open;
    }

    private void CloseAll(bool relock)
    {
        if (selected >= 0) CancelPlacement();
        if (menuOpen) { menuOpen = false; if (relock) SetMenu(false); }
    }

    public void SelectItem(int index)
    {
        if (catalog == null || index < 0 || index >= catalog.items.Length || !catalog.items[index].buildable) return;
        selected = index;
        ghostYaw = 0f;
        menuOpen = false;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        DestroyGhost();
        CreateGhost(index);
    }

    public void CancelPlacement()
    {
        selected = -1;
        DestroyGhost();   // nothing was spent: payment only ever happens on the server after a successful placement
    }

    private void CreateGhost(int index)
    {
        if (ghostGreen == null) ghostGreen = MakeGhostMaterial(new Color(0.2f, 1f, 0.3f, 0.45f));
        if (ghostRed == null) ghostRed = MakeGhostMaterial(new Color(1f, 0.2f, 0.2f, 0.45f));
        ghost = new GameObject("BuildGhost") { hideFlags = HideFlags.DontSave };
        catalog.Build(catalog.items[index], ghost.transform, false, ghostGreen);
        if (greenTones == null)
        {
            ghostDepth = MakeGhostMaterial(Color.clear); ghostDepth.SetFloat("_ZWrite", 1f);   // invisible, drawn before the tones
            greenTones = Tones(new Color(0.2f, 1f, 0.3f, 0.5f)); redTones = Tones(new Color(1f, 0.2f, 0.2f, 0.5f));
        }
        ghostMadeOf = SelectedMaterial; ghostLook = PieceLook.Add(ghost, catalog, catalog.items[index], SelectedMaterial, null, null); ghostPaintedValid = true;
        if (ghostLook != null) ghostLook.PaintGhost(ghostDepth, greenTones);
    }

    private void DestroyGhost()
    {
        if (ghost != null) Destroy(ghost);
        ghost = null;
    }

    private static Material[] Tones(Color color)
    {
        var tones = new Material[4]; float[] light = { 0.45f, 0.75f, 0.9f, 1f };
        for (int i = 0; i < 4; i++) { tones[i] = MakeGhostMaterial(new Color(color.r * light[i], color.g * light[i], color.b * light[i], color.a)); tones[i].renderQueue++; }
        return tones;
    }

    private static Material MakeGhostMaterial(Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(shader) { hideFlags = HideFlags.DontSave };
        m.SetFloat("_Surface", 1f);   // transparent
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetColor("_BaseColor", color);
        return m;
    }

    private void UpdateGhost()
    {
        if (ghost == null || playerCamera == null) return;
        if (ghostMadeOf != SelectedMaterial) { Destroy(ghost); CreateGhost(selected); }   // another material: another shape

        var ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 aim = Physics.Raycast(ray, out var hit, maxPlaceDistance, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point : ray.GetPoint(maxPlaceDistance);

        // Keep the preview within reach of the player, measured on the ground plane.
        var flat = aim - transform.position; flat.y = 0f;
        if (flat.magnitude > maxPlaceDistance) aim = transform.position + flat.normalized * maxPlaceDistance;

        // 1) snapping (only chooses where to ask) ...
        Vector3 target = aim; float yaw = ghostYaw;
        if (snapping) SnapTarget(catalog.items[selected].kind, aim, ref target, ref yaw);

        // 2) ... structural validation (decides whether it is allowed): the same function the server runs.
        ghostResult = Evaluate(selected, target, yaw, out ghostPosition, out _);
        ghostAppliedYaw = yaw;

        var item = catalog.items[selected];
        item.CostFor(SelectedMaterial, out int cw, out int cs, out int ch);
        bool affordable = inventory == null || inventory.CanAfford(cw, cs, ch);
        ghostValid = ghostResult == PlaceResult.Ok && affordable;
        ghostReason = ghostResult != PlaceResult.Ok ? ReasonText(ghostResult) : (!affordable ? "NOT ENOUGH RESOURCES" : "");
        if (!item.MadeOf(SelectedMaterial)) { ghostValid = false; ghostReason = item.MadeOf(BuildCatalog.PartMaterial.Hay) ? "HAY ONLY" : "WOOD ONLY"; }

        ghost.transform.SetPositionAndRotation(ghostPosition, Quaternion.Euler(0f, yaw, 0f));
        if (ghostLook != null) { if (ghostPaintedValid != ghostValid) { ghostPaintedValid = ghostValid; ghostLook.PaintGhost(ghostDepth, ghostValid ? greenTones : redTones); } return; }
        var mat = ghostValid ? ghostGreen : ghostRed;
        foreach (var r in ghost.GetComponentsInChildren<MeshRenderer>()) if (r.sharedMaterial != mat) r.sharedMaterial = mat;
    }

    public static string ReasonText(PlaceResult r)
    {
        switch (r)
        {
            case PlaceResult.NoSupport: return "NO SUPPORT";
            case PlaceResult.TooHigh: return "TOO HIGH";
            case PlaceResult.Obstructed: return "OBSTRUCTED";
            case PlaceResult.InvalidGround: return "INVALID GROUND";
            case PlaceResult.NotBuildable: return "NOT AVAILABLE";
            case PlaceResult.OutsidePlain: return "BUILD ONLY ON THE PLAIN";
            case PlaceResult.NeedsSkill: return "NEEDS A SKILL (Y)";
            case PlaceResult.TooMany: return "TOO MANY: TAKE ONE DOWN FIRST";
            case PlaceResult.OnlyOne: return "ONLY ONE CAULDRON FOR ALL THE PIGS";
            default: return "";
        }
    }

    private void Say(string text) { message = text; messageUntil = Time.time + 2.5f; }

    // ------------------------------------------------------------------ snapping (client convenience only)

    private float YawOf(BuildingPiece p) => p.transform.eulerAngles.y;

    private void SnapTarget(BuildCatalog.PieceKind kind, Vector3 aim, ref Vector3 target, ref float yaw)
    {
        var pieces = FindObjectsByType<BuildingPiece>();
        float best = snapDistance; bool found = false; Vector3 bestPos = aim; float bestYaw = yaw;

        // the level you aim at wins (0 for a foundation: everything is on the ground)
        float verticalWeight = kind == BuildCatalog.PieceKind.Ladder ? 0.35f : kind == BuildCatalog.PieceKind.Wall || kind == BuildCatalog.PieceKind.Roof ? storeyWeight : 0f;
        // a roof goes on your side of the wall you look at, not on the far side
        var from = aim;
        if (kind == BuildCatalog.PieceKind.Roof) { var back = transform.position - aim; back.y = 0f; from += Vector3.ClampMagnitude(back, 1f); }
        void Consider(Vector3 candidate, float candidateYaw)
        {
            if (kind == BuildCatalog.PieceKind.Roof && RoofStandsAt(pieces, candidate)) return;   // that place already has its roof: offer the next free one
            float gap = kind == BuildCatalog.PieceKind.Wall ? StoreyGap(candidate.y, aim.y) : Mathf.Abs(candidate.y - aim.y);
            float d = new Vector2(candidate.x - from.x, candidate.z - from.z).magnitude + gap * verticalWeight;
            if (d < best) { best = d; bestPos = candidate; bestYaw = candidateYaw; found = true; }
        }

        foreach (var p in pieces)
        {
            if (p.ItemIndex < 0 || p.ItemIndex >= catalog.items.Length) continue;
            var pk = catalog.items[p.ItemIndex].kind;
            var rot = Quaternion.Euler(0f, YawOf(p), 0f);
            var pos = p.transform.position;

            if (kind == BuildCatalog.PieceKind.Foundation && pk == BuildCatalog.PieceKind.Foundation)
            {
                // the four neighbouring grid cells of an existing foundation
                Consider(pos + rot * new Vector3(gridSize, 0f, 0f), YawOf(p));
                Consider(pos + rot * new Vector3(-gridSize, 0f, 0f), YawOf(p));
                Consider(pos + rot * new Vector3(0f, 0f, gridSize), YawOf(p));
                Consider(pos + rot * new Vector3(0f, 0f, -gridSize), YawOf(p));
            }
            else if (kind == BuildCatalog.PieceKind.Wall)
            {
                if (pk == BuildCatalog.PieceKind.Foundation || pk == BuildCatalog.PieceKind.Roof)
                {
                    float h = gridSize * 0.5f;   // the four edges of a foundation, or of the floor of an upper storey
                    Consider(pos + rot * new Vector3(h, 0f, 0f), YawOf(p) + 90f);
                    Consider(pos + rot * new Vector3(-h, 0f, 0f), YawOf(p) + 90f);
                    Consider(pos + rot * new Vector3(0f, 0f, h), YawOf(p));
                    Consider(pos + rot * new Vector3(0f, 0f, -h), YawOf(p));
                }
                else if (pk == BuildCatalog.PieceKind.Wall)
                {
                    Consider(pos, YawOf(p));   // directly on top of that wall (the next level)
                }
            }
            else if (kind == BuildCatalog.PieceKind.Ladder && pk == BuildCatalog.PieceKind.Ladder)
            {
                Consider(pos + Vector3.up * LadderZone.Height, YawOf(p));   // the next ladder goes right on top of this one
            }
            else if (kind == BuildCatalog.PieceKind.Ladder && pk == BuildCatalog.PieceKind.Wall)
            {
                // against either face of a wall, wherever along it you aim
                float lx = Mathf.Clamp((Quaternion.Inverse(rot) * (aim - pos)).x, -1.1f, 1.1f);
                Consider(pos + rot * new Vector3(lx, 0f, ladderWallOffset), YawOf(p));
                Consider(pos + rot * new Vector3(lx, 0f, -ladderWallOffset), YawOf(p) + 180f);
            }
            else if (kind == BuildCatalog.PieceKind.Roof && pk == BuildCatalog.PieceKind.Roof)
            {
                // the next roof of a roof field: one grid cell to the side, so roofs tile into a complete square
                Consider(pos + rot * new Vector3(gridSize, 0f, 0f), YawOf(p));
                Consider(pos + rot * new Vector3(-gridSize, 0f, 0f), YawOf(p));
                Consider(pos + rot * new Vector3(0f, 0f, gridSize), YawOf(p));
                Consider(pos + rot * new Vector3(0f, 0f, -gridSize), YawOf(p));
            }
            else if (kind == BuildCatalog.PieceKind.Roof && pk == BuildCatalog.PieceKind.Wall)
            {
                // the roof's centre sits one half-cell to either side of a wall, so that wall is on its edge
                float h = gridSize * 0.5f;
                Info(p.ItemIndex, out _, out float wallTopOffset);
                Consider(pos + Vector3.up * wallTopOffset + rot * new Vector3(0f, 0f, h), YawOf(p));   // at the height of THAT wall's top
                Consider(pos + Vector3.up * wallTopOffset + rot * new Vector3(0f, 0f, -h), YawOf(p));
            }
        }

        if (found) { target = bestPos; yaw = Mathf.Repeat(bestYaw, 360f); return; }

        if (kind == BuildCatalog.PieceKind.Foundation)
        {
            // no neighbour: the world grid, in whole snapped rotations
            target = new Vector3(Mathf.Round(aim.x / gridSize) * gridSize, aim.y, Mathf.Round(aim.z / gridSize) * gridSize);
            yaw = Mathf.Repeat(Mathf.Round(yaw / snappedRotateStep) * snappedRotateStep, 360f);
        }
        // walls and roofs with nothing to connect to stay where the player aims: they will correctly read NO SUPPORT
    }

    // ------------------------------------------------------------------ structural validation (shared by preview and server)

    /// <summary>How far a height is from the storey whose walls start at this base (0 = inside that storey).</summary>
    private static float StoreyGap(float baseY, float y) => y < baseY ? baseY - y : Mathf.Max(0f, y - (baseY + 2.5f));

    /// <summary>Is there already a roof at this height, practically in this place? (Roofs on neighbouring cells are 3 m apart.)</summary>
    private bool RoofStandsAt(BuildingPiece[] pieces, Vector3 spot)
    {
        foreach (var p in pieces)
        {
            if (KindOf(p) != BuildCatalog.PieceKind.Roof) continue;
            var d = p.transform.position - spot;
            if (Mathf.Abs(d.y) < 0.15f && new Vector2(d.x, d.z).magnitude < roofSamePlaceDistance) return true;
        }
        return false;
    }

    private static bool InsideFootprint(Vector3 point, Vector3 center, float yaw, Vector2 half, float tolerance)
    {
        var local = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * (point - center);
        return Mathf.Abs(local.x) <= half.x + tolerance && Mathf.Abs(local.z) <= half.y + tolerance;
    }

    private void Info(int itemIndex, out Vector2 halfFootprint, out float height)
    {
        BuildCatalog.LocalBounds(catalog.items[itemIndex], out _, out Vector3 size);
        halfFootprint = new Vector2(size.x * 0.5f, size.z * 0.5f);
        height = size.y;
    }

    private BuildCatalog.PieceKind KindOf(BuildingPiece p) =>
        p.ItemIndex >= 0 && p.ItemIndex < catalog.items.Length ? catalog.items[p.ItemIndex].kind : BuildCatalog.PieceKind.Other;

    private FirstPersonController skilledPig;
    private FirstPersonController SkilledPig { get { if (skilledPig == null) skilledPig = GetComponent<FirstPersonController>(); return skilledPig; } }
    /// <summary>The skill a piece needs before it can be built (-1 = none).</summary>
    public static int SkillFor(BuildCatalog.PieceKind kind) => kind == BuildCatalog.PieceKind.Trap ? FirstPersonController.SkillTrap : kind == BuildCatalog.PieceKind.HayPile ? FirstPersonController.SkillTeleport : -1;
    private bool HasSkillFor(BuildCatalog.PieceKind kind) => SkillFor(kind) < 0 || (SkilledPig != null && SkilledPig.SkillLevel(SkillFor(kind)) > 0);
    private int LimitFor(BuildCatalog.PieceKind kind) => SkilledPig == null ? 0 : kind == BuildCatalog.PieceKind.Trap ? SkilledPig.MostTraps : kind == BuildCatalog.PieceKind.HayPile ? SkilledPig.MostHayPiles : 0;

    /// <summary>
    /// Can this item stand at (x, z) with this yaw? Works out the correct height from the support (ground, foundation
    /// top, wall top) and the wall level. Does not know about snapping. Used for the preview and, again, by the server.
    /// </summary>
    public PlaceResult Evaluate(int index, Vector3 desired, float yaw, out Vector3 position, out int level)
    {
        position = desired; level = 0;
        if (catalog == null || index < 0 || index >= catalog.items.Length) return PlaceResult.NotBuildable;
        var item = catalog.items[index];
        if (!item.buildable || item.kind == BuildCatalog.PieceKind.Other) return PlaceResult.NotBuildable;

        if (!HasSkillFor(item.kind)) return PlaceResult.NeedsSkill;

        BuildCatalog.LocalBounds(item, out Vector3 localCenter, out Vector3 localSize);
        var rotation = Quaternion.Euler(0f, yaw, 0f);
        float reach = 0.5f * Mathf.Sqrt(localSize.x * localSize.x + localSize.z * localSize.z);
        if (Mathf.Abs(desired.x) + reach > halfExtent || Mathf.Abs(desired.z) + reach > halfExtent) { return PlaceResult.InvalidGround; }
        if (forestZone == null) forestZone = FindAnyObjectByType<ForestZone>();
        if (forestZone != null)
        {
            var c = forestZone.Center;
            if (new Vector2(desired.x - c.x, desired.z - c.y).magnitude + reach > forestZone.PlainRadiusAt(desired) - plainMargin) return PlaceResult.OutsidePlain;
        }

        var pieces = FindObjectsByType<BuildingPiece>();
        var half2 = new Vector2(localSize.x * 0.5f, localSize.z * 0.5f);

        if (item.kind == BuildCatalog.PieceKind.Cauldron) foreach (var p in pieces) if (p.IsSpawned && !p.Collapsing && p.IsCauldron) return PlaceResult.OnlyOne;   // one for the whole team
        int most = LimitFor(item.kind);   // traps and hay piles: only so many of your own at a time
        if (most > 0)
        {
            int mine = 0; foreach (var p in pieces) if (p.IsSpawned && !p.Collapsing && p.BuilderClientId == OwnerClientId && KindOf(p) == item.kind) mine++;
            if (mine >= most) return PlaceResult.TooMany;
        }

        switch (item.kind)
        {
            case BuildCatalog.PieceKind.Foundation:
            {
                // flat, valid terrain: ground under the centre and all four corners, at (nearly) the same height
                float gMin = float.MaxValue, gMax = float.MinValue, centreY = 0f;
                for (int i = 0; i < 5; i++)
                {
                    var offset = i == 0 ? Vector3.zero : rotation * new Vector3((i & 1) == 0 ? -half2.x : half2.x, 0f, (i & 2) == 0 ? -half2.y : half2.y);
                    if (!TryGroundY(desired.x + offset.x, desired.z + offset.z, out float gy)) return PlaceResult.InvalidGround;
                    if (i == 0) centreY = gy;
                    gMin = Mathf.Min(gMin, gy); gMax = Mathf.Max(gMax, gy);
                }
                if (gMax - gMin > groundFlatnessTolerance) return PlaceResult.InvalidGround;
                position = new Vector3(desired.x, centreY, desired.z);
                level = 0;
                break;
            }

            case BuildCatalog.PieceKind.Wall:
            {
                // supports: a Foundation (this wall becomes level 1), a Wall (one level above it) or a Roof, the floor of an upper storey
                var supports = new List<(float top, int lvl)>();
                foreach (var p in pieces)
                {
                    var pk = KindOf(p);
                    if (p.Collapsing || (pk != BuildCatalog.PieceKind.Foundation && pk != BuildCatalog.PieceKind.Wall && pk != BuildCatalog.PieceKind.Roof)) continue;
                    Info(p.ItemIndex, out Vector2 pHalf, out float pHeight);
                    if (!InsideFootprint(desired, p.transform.position, YawOf(p), pHalf, supportTolerance)) continue;
                    if (pk == BuildCatalog.PieceKind.Roof) pHeight = 0f;   // sunk into the slab, like the walls around it: every wall of a storey has its top at the same height
                    supports.Add((p.transform.position.y + pHeight, pk == BuildCatalog.PieceKind.Foundation ? 1 : p.Level + 1));
                }
                if (supports.Count == 0) return PlaceResult.NoSupport;
                supports.Sort((a, b) => a.top.CompareTo(b.top));

                // the storey you aim at ...
                float aimedTop = supports[0].top, aimedGap = float.MaxValue;
                foreach (var s in supports)
                {
                    float gap = StoreyGap(s.top, desired.y) + Mathf.Abs(s.top - desired.y) * 0.01f;   // on the line between two storeys: the one whose floor is nearer
                    if (gap < aimedGap) { aimedGap = gap; aimedTop = s.top; }
                }
                // ... and there the lowest free spot from that storey up (a wall that already stands there gets this one on top), else the nearest one below
                bool chosen = false; float chosenTop = 0f; int chosenLevel = 0;
                foreach (var s in supports)
                {
                    bool above = s.top >= aimedTop - 0.01f;
                    if (chosen && above && chosenTop >= aimedTop - 0.01f) break;
                    if (IsDuplicateWall(new Vector3(desired.x, s.top, desired.z), yaw, pieces)) continue;
                    chosen = true; chosenTop = s.top; chosenLevel = s.lvl;
                }
                if (!chosen) return PlaceResult.Obstructed;
                if (chosenLevel > maxWallLevels) return PlaceResult.TooHigh;
                position = new Vector3(desired.x, chosenTop, desired.z);
                level = chosenLevel;
                break;
            }

            case BuildCatalog.PieceKind.Firepit:
            case BuildCatalog.PieceKind.Cauldron:
            {
                // stands on the ground, on a foundation or on the floor of an upper storey: whichever is nearest to the height you aim at
                if (!TryGroundY(desired.x, desired.z, out float best)) return PlaceResult.InvalidGround;
                foreach (var p in pieces)
                {
                    var pk = KindOf(p); if (p.Collapsing || (pk != BuildCatalog.PieceKind.Foundation && pk != BuildCatalog.PieceKind.Roof)) continue;
                    Info(p.ItemIndex, out Vector2 pHalf, out float pHeight);
                    if (!InsideFootprint(desired, p.transform.position, YawOf(p), pHalf, 0f)) continue;
                    float top = p.transform.position.y + pHeight;
                    if (pk == BuildCatalog.PieceKind.Foundation ? top > best && desired.y < top + 2f || Mathf.Abs(top - desired.y) < Mathf.Abs(best - desired.y) : Mathf.Abs(top - desired.y) < Mathf.Abs(best - desired.y)) best = top;
                }
                position = new Vector3(desired.x, best, desired.z);
                break;
            }

            case BuildCatalog.PieceKind.Trap:
            case BuildCatalog.PieceKind.HayPile:
            {
                // only on the bare ground: never on a foundation, so never inside a house
                if (!TryGroundY(desired.x, desired.z, out float groundY)) return PlaceResult.InvalidGround;
                position = new Vector3(desired.x, groundY, desired.z);
                break;
            }

            case BuildCatalog.PieceKind.Ladder:
            {
                // leans on the face of a wall, the climbing side facing away from the wall
                BuildingPiece bestWall = null; float bestScore = float.MaxValue; Vector3 bestPos = desired; int bestLevel = 0;
                // A) on top of a ladder that already stands there: the bottom of the new one meets the top of the old one (one long ladder)
                foreach (var p in pieces)
                {
                    if (KindOf(p) != BuildCatalog.PieceKind.Ladder || p.Collapsing) continue;
                    var flatGap = new Vector2(desired.x - p.transform.position.x, desired.z - p.transform.position.z).magnitude;
                    if (flatGap > 0.8f || Mathf.Abs(Mathf.DeltaAngle(yaw, YawOf(p))) > 25f) continue;
                    float topBase = p.transform.position.y + LadderZone.Height;
                    if (IsLadderAt(pieces, p.transform.position.x, p.transform.position.z, topBase)) continue;   // already extended
                    if (desired.y < topBase - 0.8f) continue;   // aiming lower than the top of that ladder: a ladder of its own, not an extension
                    float score = Mathf.Abs(topBase - desired.y) * 10f + flatGap * 0.5f;
                    if (score < bestScore) { bestScore = score; bestWall = p; bestLevel = p.Level; bestPos = new Vector3(p.transform.position.x, topBase, p.transform.position.z); }
                }
                // B) leaning on the face of a wall
                foreach (var p in pieces)
                {
                    if (KindOf(p) != BuildCatalog.PieceKind.Wall) continue;
                    var wallRot = Quaternion.Euler(0f, YawOf(p), 0f);
                    var local = Quaternion.Inverse(wallRot) * (desired - p.transform.position);
                    if (Mathf.Abs(local.x) > 1.2f || Mathf.Abs(local.z) < 0.02f || Mathf.Abs(local.z) > 0.9f) continue;
                    float side = local.z >= 0f ? 1f : -1f;
                    if (Mathf.Abs(Mathf.DeltaAngle(yaw, YawOf(p) + (side > 0f ? 0f : 180f))) > 25f) continue;   // turn it to face away from the wall (R)
                    float score = Mathf.Abs(p.transform.position.y - desired.y) * 10f + Mathf.Abs(local.z);   // the wall at the height you aim at, then the nearest face
                    if (score < bestScore) { bestScore = score; bestWall = p; bestLevel = p.Level; bestPos = p.transform.position + wallRot * new Vector3(Mathf.Clamp(local.x, -1.1f, 1.1f), 0f, side * ladderWallOffset); }
                }
                if (bestWall == null) return PlaceResult.NoSupport;
                // right at the top of a ladder that stands in this column: join it (the bottom meets the top), never overlap it
                foreach (var p in pieces)
                {
                    if (KindOf(p) != BuildCatalog.PieceKind.Ladder || p.Collapsing) continue;
                    if (new Vector2(bestPos.x - p.transform.position.x, bestPos.z - p.transform.position.z).magnitude > 0.4f) continue;
                    float topBase2 = p.transform.position.y + LadderZone.Height;
                    if (bestPos.y > p.transform.position.y + 0.2f && bestPos.y < topBase2 + 0.6f && !IsLadderAt(pieces, p.transform.position.x, p.transform.position.z, topBase2)) bestPos.y = topBase2;
                }
                // a ladder that no wall stands next to may be at most the second of a stack (a free-standing climb is limited)
                if (!WallBesideLadder(pieces, bestPos) && LadderStackBelow(pieces, bestPos) >= 2) return PlaceResult.TooHigh;
                position = bestPos; level = bestLevel;
                break;
            }

            case BuildCatalog.PieceKind.Roof:
            {
                // supported by walls whose top lies under the roof, or by a roof right next to it that rests on a wall itself (so the middle
                // of a 3 x 3 house can be covered, but never further than one cell from a wall). With several storeys the roof goes on the free
                // level nearest to the height you aim at.
                float topY = 0f; int topLevel = 0; bool any = false, free = false; float bestGap = float.MaxValue;
                void Offer(float top, int lvl)
                {
                    any = true;
                    float gap = Mathf.Abs(top - desired.y);
                    if (gap >= bestGap || RoofStandsAt(pieces, new Vector3(desired.x, top, desired.z))) return;   // no second roof in the same place
                    free = true; bestGap = gap; topY = top; topLevel = lvl;
                }
                foreach (var p in pieces)
                {
                    if (p.Collapsing) continue;
                    var pk = KindOf(p);
                    if (pk == BuildCatalog.PieceKind.Wall)
                    {
                        Info(p.ItemIndex, out _, out float pHeight);
                        if (InsideFootprint(p.transform.position, desired, yaw, half2, supportTolerance)) Offer(p.transform.position.y + pHeight, p.Level);
                    }
                    else if (pk == BuildCatalog.PieceKind.Roof && BuildingPiece.RoofsTouch(desired, p.transform.position) && p.RestsOnWall(pieces)) Offer(p.transform.position.y, p.Level);
                }
                if (!any) return PlaceResult.NoSupport;
                if (!free) return PlaceResult.Obstructed;
                if (topLevel > maxWallLevels) return PlaceResult.TooHigh;
                position = new Vector3(desired.x, topY, desired.z);
                level = topLevel;
                break;
            }
        }

        // Nothing solid may be in the way. Which structure pieces may touch depends on the kind: a wall may overlap
        // the foundation or walls it stands on / meets, a roof may overlap walls; a foundation overlaps nothing.
        var center = position + rotation * localCenter;
        var half = Vector3.Max(localSize * 0.5f - Vector3.one * 0.02f, Vector3.one * 0.01f);
        if (resourceField == null) resourceField = FindAnyObjectByType<ResourceField>();
        foreach (var col in Physics.OverlapBox(center, half, rotation, ~0, QueryTriggerInteraction.Collide))
        {
            if (col.gameObject.name == "Ground") continue;                         // the terrain itself
            if (resourceField != null && resourceField.IsSmallPickup(col)) continue;   // twigs, pebbles, small hay never block building (a Foundation clears them)
            if (IsInactivePlayer(col)) continue;                                       // a player who has not chosen a character yet (waiting on a spawn point) blocks nothing
            var piece = col.GetComponentInParent<BuildingPiece>();
            if (piece != null)
            {
                var pk = KindOf(piece);
                if (item.kind == BuildCatalog.PieceKind.Wall && (pk == BuildCatalog.PieceKind.Foundation || pk == BuildCatalog.PieceKind.Wall)) continue;
                if (item.kind == BuildCatalog.PieceKind.Roof && (pk == BuildCatalog.PieceKind.Wall || pk == BuildCatalog.PieceKind.Foundation)) continue;
                if (item.kind == BuildCatalog.PieceKind.Roof && pk == BuildCatalog.PieceKind.Roof) continue;   // neighbouring roofs share an edge; the "same place" rule above stops real duplicates
                if (item.kind == BuildCatalog.PieceKind.Wall && pk == BuildCatalog.PieceKind.Roof) continue;   // a wall of the next storey stands on a floor (roof) that is already there
                if ((item.kind == BuildCatalog.PieceKind.Firepit || item.kind == BuildCatalog.PieceKind.Cauldron) && (pk == BuildCatalog.PieceKind.Foundation || pk == BuildCatalog.PieceKind.Roof)) continue;   // it stands on it
                if (item.kind == BuildCatalog.PieceKind.Ladder && (pk == BuildCatalog.PieceKind.Wall || pk == BuildCatalog.PieceKind.Foundation || pk == BuildCatalog.PieceKind.Roof)) continue;   // it leans on them (a ladder on top of a ladder only touches it)
            }
            return PlaceResult.Obstructed;                                         // tree, rock, log, resource, player, other structure
        }

        // A low slab can slip under a player's rounded capsule, so players get their own full-height check.
        float lowest = center.y - localSize.y * 0.5f - 0.2f, highest = center.y + localSize.y * 0.5f + 0.2f;
        var tallCenter = new Vector3(center.x, position.y + 2.25f, center.z);
        foreach (var col in Physics.OverlapBox(tallCenter, new Vector3(half.x, 2.25f, half.z), rotation, ~0, QueryTriggerInteraction.Ignore))
        {
            if (col is CharacterController && !IsInactivePlayer(col) && col.bounds.max.y >= lowest && col.bounds.min.y <= highest) return PlaceResult.Obstructed;
        }
        return PlaceResult.Ok;
    }

    /// <summary>True for a player's body that is not in play yet: nobody is "spawned" there, so it must not block building.</summary>
    private static bool IsInactivePlayer(Collider col)
    {
        var player = col.GetComponentInParent<PlayerCharacter>();
        return player != null && !player.HasChosen;
    }

    /// <summary>Is there a wall next to a ladder standing at this spot (so it leans on something)?</summary>
    private bool WallBesideLadder(BuildingPiece[] pieces, Vector3 spot)
    {
        foreach (var p in pieces)
        {
            if (KindOf(p) != BuildCatalog.PieceKind.Wall || p.Collapsing) continue;
            if (spot.y < p.transform.position.y - 0.2f || spot.y > p.transform.position.y + 2.7f) continue;
            var local = Quaternion.Inverse(Quaternion.Euler(0f, YawOf(p), 0f)) * (spot - p.transform.position);
            if (Mathf.Abs(local.x) <= 1.3f && Mathf.Abs(local.z) <= 0.9f) return true;
        }
        return false;
    }

    /// <summary>How many ladders are stacked directly under this spot (each one's top meets the next one's bottom).</summary>
    private static int LadderStackBelow(BuildingPiece[] pieces, Vector3 spot)
    {
        int count = 0; float y = spot.y;
        for (int guard = 0; guard < 8; guard++)
        {
            BuildingPiece below = null;
            foreach (var p in pieces)
                if (!p.Collapsing && p.ItemData != null && p.Kind == BuildCatalog.PieceKind.Ladder && Mathf.Abs(p.transform.position.x - spot.x) < 0.3f && Mathf.Abs(p.transform.position.z - spot.z) < 0.3f && Mathf.Abs(p.transform.position.y + LadderZone.Height - y) < 0.25f) { below = p; break; }
            if (below == null) break;
            count++; y = below.transform.position.y;
        }
        return count;
    }

    private static bool IsLadderAt(BuildingPiece[] pieces, float x, float z, float baseY)
    {
        foreach (var p in pieces)
            if (!p.Collapsing && p.ItemData != null && p.Kind == BuildCatalog.PieceKind.Ladder && Mathf.Abs(p.transform.position.x - x) < 0.3f && Mathf.Abs(p.transform.position.z - z) < 0.3f && Mathf.Abs(p.transform.position.y - baseY) < 0.2f) return true;
        return false;
    }

    /// <summary>True if a wall already stands at this height, in this place, running the same way.</summary>
    private bool IsDuplicateWall(Vector3 basePosition, float yaw, BuildingPiece[] pieces)
    {
        foreach (var p in pieces)
        {
            if (KindOf(p) != BuildCatalog.PieceKind.Wall) continue;
            var d = p.transform.position - basePosition;
            if (Mathf.Abs(d.y) > 0.3f || new Vector2(d.x, d.z).magnitude > 1.0f) continue;
            float diff = Mathf.Abs(Mathf.DeltaAngle(YawOf(p), yaw)) % 180f; if (diff > 90f) diff = 180f - diff;
            if (diff < 12f) return true;
        }
        return false;
    }

    private static bool TryGroundY(float x, float z, out float y)
    {
        y = 0f;
        foreach (var hit in Physics.RaycastAll(new Vector3(x, 60f, z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.gameObject.name != "Ground") continue;
            y = hit.point.y;
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ server

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void PlaceRpc(int index, byte materialIndex, Vector3 desired, float yaw)
    {
        if (materialIndex > 2) return;
        var mat = (BuildCatalog.PartMaterial)materialIndex;
        if (!CanBuild) { PlaceResultRpc(3); return; }
        if (catalog == null || buildingPrefab == null || index < 0 || index >= catalog.items.Length) return;
        if (float.IsNaN(yaw) || float.IsInfinity(yaw) || float.IsNaN(desired.x) || float.IsNaN(desired.z)) return;
        if (Time.time - lastPlaceTime < placeCooldown) return;     // ignore spammed duplicates
        lastPlaceTime = Time.time;

        var flat = desired - transform.position; flat.y = 0f;
        if (flat.magnitude > maxPlaceDistance + serverDistanceTolerance) { PlaceResultRpc(4); return; }

        var item = catalog.items[index];
        if (!item.buildable) { PlaceResultRpc(8); return; }
        if (!item.MadeOf(mat)) { PlaceResultRpc(8); return; }
        item.CostFor(mat, out int costWood, out int costStone, out int costHay);
        if (inventory == null || !inventory.CanAfford(costWood, costStone, costHay)) { PlaceResultRpc(1); return; }

        Physics.SyncTransforms();   // make sure every collider (players, earlier structures) is where it really is
        yaw = Mathf.Repeat(yaw, 360f);

        // The server decides everything from x, z and yaw alone: support, height, level and overlaps. The client's
        // own idea of the height (or of snapping) is never used.
        var result = Evaluate(index, desired, yaw, out Vector3 position, out int level);
        if (result != PlaceResult.Ok)
        {
            PlaceResultRpc(result == PlaceResult.NoSupport ? 5 : result == PlaceResult.TooHigh ? 6 : result == PlaceResult.InvalidGround ? 7 : result == PlaceResult.NotBuildable ? 8 : result == PlaceResult.OutsidePlain ? 9 : result == PlaceResult.NeedsSkill ? 10 : result == PlaceResult.TooMany ? 11 : result == PlaceResult.OnlyOne ? 12 : 2);
            return;
        }

        // Pay first (atomically), then spawn; if spawning fails the payment is returned.
        if (!inventory.ServerTrySpend(costWood, costStone, costHay)) { PlaceResultRpc(1); return; }
        try
        {
            var instance = Instantiate(buildingPrefab, position, Quaternion.Euler(0f, yaw, 0f));
            instance.GetComponent<BuildingPiece>().ServerSetup(index, level, OwnerClientId, mat, mat == BuildCatalog.PartMaterial.Wood && TryGetComponent(out FirstPersonController skilled) ? skilled.SkillWoodHpPercent : 0);   // the builder owns the piece (only they can repair it)
            instance.GetComponent<NetworkObject>().Spawn(true);

            // A Foundation clears the small pickups under it (the grass is cleared by the piece itself on every peer).
            if (item.kind == BuildCatalog.PieceKind.Foundation)
            {
                BuildCatalog.LocalBounds(item, out Vector3 lc, out Vector3 ls);
                var rot = Quaternion.Euler(0f, yaw, 0f);
                if (resourceField == null) resourceField = FindAnyObjectByType<ResourceField>();
                if (resourceField != null) resourceField.ServerClearSmallInArea(position + rot * lc, new Vector3(ls.x * 0.5f, ls.y * 0.5f + 0.3f, ls.z * 0.5f), rot);
            }
        }
        catch (System.Exception e)
        {
            inventory.ServerRefund(costWood, costStone, costHay);
            Debug.LogError("BuildSystem: spawning failed, cost refunded: " + e.Message);
            PlaceResultRpc(2);
            return;
        }
        PlaceResultRpc(0);
    }

    [Rpc(SendTo.Owner)]
    private void PlaceResultRpc(int code)
    {
        switch (code)
        {
            case 0: Say("Built!"); break;
            case 1: Say("NOT ENOUGH RESOURCES"); break;
            case 2: Say("OBSTRUCTED"); break;
            case 3: Say("Only Pigs can build"); break;
            case 4: Say("Too far away"); break;
            case 5: Say("NO SUPPORT"); break;
            case 6: Say("TOO HIGH"); break;
            case 7: Say("INVALID GROUND"); break;
            case 9: Say("BUILD ONLY ON THE PLAIN"); break;
            case 10: Say(ReasonText(PlaceResult.NeedsSkill)); break;
            case 11: Say(ReasonText(PlaceResult.TooMany)); break;
            case 12: Say(ReasonText(PlaceResult.OnlyOne)); break;
            default: Say("NOT AVAILABLE"); break;
        }
    }

    // ------------------------------------------------------------------ UI

    private void OnGUI()
    {
        GUI.depth = -20;
        if (LobbyHud.Waiting) return;
        if (!IsSpawned || !IsOwner || catalog == null || !CanBuild) return;

        float scale = UiScale.Value;

        if (menuOpen) DrawBuildMenu();

        if (selected >= 0)
        {
            var item = catalog.items[selected];
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(18f * scale) };
            style.normal.textColor = Color.white; style.hover.textColor = style.normal.textColor;
            string line1 = item.displayName + (item.others ? "" : " (" + SelectedMaterial.ToString().ToUpper() + ")") + "   |   Cost: " + catalog.CostText(item, SelectedMaterial) + "   |   SNAPPING: " + (snapping ? "ON" : "OFF") + " [" + snapToggleKey + "]";
            GUI.Label(new Rect(0, Screen.height - 198f * scale, Screen.width, 28f * scale), line1, style);
            string line2 = "[LMB] Place    [Left/Right] Material    [" + rotateKey + "/" + rotateBackKey + "] Rotate    [RMB / " + menuKey + " / Esc] Cancel";
            GUI.Label(new Rect(0, Screen.height - 172f * scale, Screen.width, 28f * scale), line2, style);
            if (!string.IsNullOrEmpty(ghostReason))
            {
                style.fontSize = Mathf.RoundToInt(24f * scale);
                style.normal.textColor = new Color(1f, 0.4f, 0.4f); style.hover.textColor = style.normal.textColor;
                GUI.Label(new Rect(0, Screen.height - 142f * scale, Screen.width, 32f * scale), ghostReason, style);
            }
        }

        if (Time.time < messageUntil)
        {
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(22f * scale) };
            style.normal.textColor = Color.yellow; style.hover.textColor = style.normal.textColor;
            GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 34f * scale), message, style);
        }
    }
}
