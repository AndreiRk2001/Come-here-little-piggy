using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// What a Pig can do to the things it looks at, besides gathering:
///  - see the HEALTH BAR of the building piece under the crosshair (only while looking at it);
///  - hold R on a damaged piece it BUILT to repair it (cost: half the piece's building cost, rounded up);
///  - hold E on a fallen apple to eat it (gives the Apple buff).
///
/// Same pattern as resource gathering: the owner finds the target and shows progress, then asks the server to begin /
/// complete / cancel; the server re-checks everything (who, what, distance, cost, that the target still exists) before
/// anything changes. Hit points, costs, ownership and apples are never decided on a client.
/// </summary>
public class PlayerInteractor : NetworkBehaviour
{
    [Tooltip("A door can be opened or closed from this far away, metres.")]
    [SerializeField] private float doorRange = 3.5f;

    private CaveSystem cave; private int caveNearby;
    private BuildingPiece highlightedPiece;
    private float nextDoorScan;
    private readonly System.Collections.Generic.List<BuildingPiece> doors = new System.Collections.Generic.List<BuildingPiece>();

    private enum Kind : byte { None = 0, Repair = 1, Eat = 2, Destroy = 3, Prop = 4, Flower = 5, Well = 6, Lift = 7 }

    [Header("Look")]
    [Tooltip("A building piece shows its health bar when you look at it from at most this far.")]
    [SerializeField] private float healthBarDistance = 6f;

    [Header("Repair (R) - UNDEFINED IN THE DESIGN: placeholder values")]
    [SerializeField] private float repairRange = 4f;
    [Tooltip("How long R must be held.")]
    [SerializeField] private float repairSeconds = 1.5f;
    [Tooltip("After one repair, the next one can start only after this many seconds (enforced on the server too).")]
    [SerializeField] private float repairCooldownSeconds = 5f;
    private float RepairCooldown => TryGetComponent(out FirstPersonController quickPig) && quickPig.HasPerk(FirstPersonController.PerkQuickRepair) ? 3f : repairCooldownSeconds;   // QUICK REPAIR: 3 s
    private float nextRepairAt, serverNextRepairAt;

    [Header("Eat an apple (E) - UNDEFINED IN THE DESIGN: placeholder values")]
    [SerializeField] private float eatRange = 4f;
    [Tooltip("How long E must be held.")]
    [SerializeField] private float eatSeconds = 1f;

    [Header("Demolish (slot 2, hold the left mouse button): your own pieces and the scenery. No refund, no time limit.")]
    [SerializeField] private Key destroyKey = Key.K;   // not used any more (kept so old data and the controls list still compile)
    [SerializeField] private float destroyRange = 4f;
    [Tooltip("How long the button must be held on one of your pieces. UNDEFINED IN THE DESIGN: placeholder.")]
    [SerializeField] private float destroySeconds = 1f;
    [Tooltip("How long on a piece of scenery (a barrel, a fence ...).")]
    [SerializeField] private float propSeconds = 1.2f;

    [Tooltip("Extra distance the SERVER allows on top of the range (latency).")]
    [SerializeField] private float serverRangeTolerance = 2f;

    private PlayerCharacter character;
    private WolfController wolf;
    private Health health;
    private Inventory inventory;
    private BuildSystem buildSystem;
    private Camera playerCamera;

    // owner state
    private BuildingPiece lookPiece;
    private FallenApple lookApple;
    private float lookDistance;
    private Kind activeKind;
    private ulong activeId;
    private float activeStart;
    private bool needRelease;
    private bool wasR, wasE, wasK;

    // server state (one interaction per player at a time)
    private Kind serverKind;
    private ulong serverId;
    private float serverStart;

    private GUIStyle promptStyle, barStyle;

    public BuildingPiece LookPiece => lookPiece;
    public FallenApple LookApple => lookApple;
    public bool Interacting => activeKind != Kind.None;
    public float RepairSeconds => repairSeconds;
    public float EatSeconds => eatSeconds;
    public float Progress => activeKind == Kind.None ? 0f : Mathf.Clamp01((Time.time - activeStart) / Duration(activeKind));

    private float Duration(Kind k) => k == Kind.Repair ? repairSeconds : k == Kind.Destroy ? destroySeconds : k == Kind.Prop ? propSeconds : k == Kind.Lift ? (Pig() != null ? Pig().LiftSeconds : 5f) : k == Kind.Well ? (Pig() != null ? Pig().BucketFillSeconds : 2f) : eatSeconds;

    public Key DestroyKey => destroyKey;

    /// <summary>Only a living Pig that has chosen its character can do any of this.</summary>
    private FirstPersonController pigController;
    private BushField bushField;
    private Hotbar hotbar;
    private PropField propField;
    private int lookProp = -1; private Well lookWell; private FirstPersonController lookDown; private FirstPersonController[] otherPigs = new FirstPersonController[0]; private float nextPigScan; private const float liftRange = 2.8f;
    private bool BuildSelected { get { if (hotbar == null) hotbar = GetComponent<Hotbar>(); return hotbar == null || hotbar.BuildSelected; } }
    private bool DemolishSelected { get { if (hotbar == null) hotbar = GetComponent<Hotbar>(); return hotbar != null && hotbar.DemolishSelected; } }
    private int lookBush = -1; private bool lookBushOccupied;
    private int lookFlower = -1; private float lookFlowerDistance; private HealingFlowers flowerField;
    private FirstPersonController Pig() { if (pigController == null) pigController = GetComponent<FirstPersonController>(); return pigController; }
    private bool Hiding { get { if (pigController == null) pigController = GetComponent<FirstPersonController>(); return pigController != null && pigController.IsHiding; } }
    private bool CanAct => character != null && character.HasChosen && (wolf == null || !wolf.enabled) && (health == null || health.IsAlive) && !Hiding;   // a hiding Pig does nothing else

    /// <summary>Anyone who has chosen a character and is alive (Pig or Wolf) can look at a building and see its health.</summary>
    private bool CanSee => character != null && character.HasChosen && (health == null || health.IsAlive);

    private void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        wolf = GetComponent<WolfController>();
        health = GetComponent<Health>();
        inventory = GetComponent<Inventory>();
        buildSystem = GetComponent<BuildSystem>();
    }

    public override void OnNetworkSpawn()
    {
        playerCamera = GetComponentInChildren<Camera>(true);
        if (health != null) health.Changed += OnHealthChanged;
    }

    public override void OnNetworkDespawn()
    {
        if (health != null) health.Changed -= OnHealthChanged;
        serverKind = Kind.None; activeKind = Kind.None;
    }

    private void OnHealthChanged(int previous, int now)
    {
        if (now >= previous) return;   // only damage interrupts
        serverKind = Kind.None;
        if (IsOwner) { activeKind = Kind.None; needRelease = true; }
    }

    // ------------------------------------------------------------------ cost

    /// <summary>Half of a cost, rounded UP (4 -> 2, 6 -> 3, 5 -> 3, 1 -> 1, 0 -> 0).</summary>
    public static int HalfRoundedUp(int cost) => cost <= 0 ? 0 : (cost + 1) / 2;

    public void RepairCost(BuildingPiece piece, out int wood, out int stone, out int hay)
    {
        piece.ItemData.CostFor(piece.PieceMaterial, out int w0, out int s0, out int h0);
        float share = TryGetComponent(out FirstPersonController pig) ? pig.SkillRepairShare : 0.5f;   // half, less with the CHEAPER REPAIR skill
        int Part(int cost) => cost <= 0 ? 0 : Mathf.Max(1, Mathf.CeilToInt(cost * share - 0.001f));
        wood = Part(w0); stone = Part(s0); hay = Part(h0);
    }

    // ------------------------------------------------------------------ owner

    private bool PlacingOrMenu => buildSystem != null && (buildSystem.SelectedItem >= 0 || buildSystem.MenuOpen);

    private void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        // Only a Pig sees a piece's health bar and can repair, take down or eat: the Wolf gets no building information.
        bool canLook = CanAct && Cursor.lockState == CursorLockMode.Locked && !PlacingOrMenu;
        bool canAct = canLook;
        lookPiece = null; lookFlower = -1; lookApple = null; lookDistance = 0f; lookBush = -1; lookBushOccupied = false; lookProp = -1; lookWell = null; lookDown = null;
        if (canLook && playerCamera != null)
        {
            var ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float max = Mathf.Max(healthBarDistance, repairRange, eatRange);
            // the nearest thing under the crosshair decides: a tree or a wall in front of something hides it
            bool physicsHit = Physics.Raycast(ray, out var hit, max, ~0, QueryTriggerInteraction.Ignore);
            // A bush has no collider: it counts when it is nearer than whatever the ray hit (so a resource behind it is not offered).
            if (bushField == null) bushField = FindAnyObjectByType<BushField>();
            if (bushField != null && bushField.TryLook(ray, bushField.InteractDistance, out int bushIndex, out float bushDistance) && (!physicsHit || bushDistance < hit.distance))
            {
                lookBush = bushIndex; lookDistance = bushDistance; lookBushOccupied = bushField.IsOccupied(bushIndex);
                physicsHit = false;
            }
            if (physicsHit)
            {
                lookPiece = hit.collider.GetComponentInParent<BuildingPiece>();
                lookApple = lookPiece == null ? hit.collider.GetComponentInParent<FallenApple>() : null;
                lookWell = hit.collider.GetComponentInParent<Well>();
                lookDistance = hit.distance;
                if (lookPiece != null && lookPiece.ItemData == null) lookPiece = null;
                if (lookApple != null && !lookApple.Landed) lookApple = null;
                if (lookApple != null && !lookApple.Ripe) lookApple = null;   // an unripe apple that was knocked down cannot be eaten: no prompt
                if (lookPiece == null && lookApple == null && DemolishSelected)
                {
                    if (propField == null) propField = FindAnyObjectByType<PropField>();
                    if (propField != null && propField.TryGetProp(hit.collider, out int foundProp) && !propField.IsRemoved(foundProp)) lookProp = foundProp;   // scenery under the crosshair
                }
            }
        }

        // a friend on the ground, close and more or less in front (a lying body has no collider)
        if (canLook)
        {
            if (Time.time >= nextPigScan) { nextPigScan = Time.time + 0.4f; otherPigs = FindObjectsByType<FirstPersonController>(); }
            float nearest = liftRange;
            foreach (var p in otherPigs)
            {
                if (p == null || p.gameObject == gameObject || !p.IsDown || p.IsCarried) continue;
                var to = p.transform.position - transform.position; if (Mathf.Abs(to.y) > 2f) continue; to.y = 0f;
                if (to.magnitude < nearest && (to.magnitude < 1f || Vector3.Angle(transform.forward, to) < 60f)) { nearest = to.magnitude; lookDown = p; }
            }
        }

        // a healing flower under the crosshair (nothing nearer in the way)
        if (canLook && playerCamera != null)
        {
            if (flowerField == null) flowerField = FindAnyObjectByType<HealingFlowers>();
            var fRay = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (flowerField != null && flowerField.TryLook(fRay, eatRange, out int fid, out float fdist))
            {
                bool blocked = Physics.Raycast(fRay, out var fh, Mathf.Max(0f, fdist - 0.5f), ~0, QueryTriggerInteraction.Ignore) && fh.collider.gameObject.name != "Ground";
                if (!blocked) { lookFlower = fid; lookFlowerDistance = fdist; }
            }
        }

        // a doorway counts as "the door" even when the door is open (nothing there to hit) or you look at the empty middle of it
        if (canLook && playerCamera != null && (lookPiece == null || !lookPiece.HasDoor))
        {
            if (Time.time >= nextDoorScan) { nextDoorScan = Time.time + 0.5f; doors.Clear(); foreach (var bp in FindObjectsByType<BuildingPiece>()) if (bp.IsSpawned && bp.HasDoor) doors.Add(bp); }
            var doorRay = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            foreach (var door in doors)
            {
                if (door == null || !door.IsSpawned || !door.RayThroughDoorway(doorRay, doorRange)) continue;
                float d = Vector3.Distance(doorRay.origin, door.transform.position);
                if (lookPiece != null && lookDistance < d - 0.6f) continue;   // something nearer is in the way
                lookPiece = door; lookDistance = d; break;
            }
        }

        // a firepit counts when you look at its flames or its stones
        if (canLook && playerCamera != null && (lookPiece == null || !lookPiece.HasDoor))
        {
            if (Time.time >= nextPitScan) { nextPitScan = Time.time + 0.5f; pits.Clear(); pits.AddRange(FindObjectsByType<Firepit>()); }
            var pitRay = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            foreach (var pit in pits)
            {
                if (pit == null || pit.Piece == null || !pit.Piece.IsSpawned || !pit.Looked(pitRay, pitRange, out float d) || (lookPiece != null && lookPiece != pit.Piece && lookDistance < d - 0.7f)) continue;
                if (Physics.Raycast(pitRay, out var inWay, Mathf.Max(0f, d - 0.7f), ~0, QueryTriggerInteraction.Ignore) && inWay.collider.GetComponentInParent<BuildingPiece>() != pit.Piece) continue;
                lookPiece = pit.Piece; lookDistance = d; lookApple = null; break;
            }
        }

        if (cave == null) cave = FindAnyObjectByType<CaveSystem>();
        caveNearby = canLook && cave != null ? cave.Nearby(transform.position) : 0;

        // the piece you look at is lit up a little (local only)
        var wanted = lookPiece != null && lookDistance <= healthBarDistance && lookPiece.ItemData != null ? lookPiece : null;
        if (wanted != highlightedPiece)
        {
            if (highlightedPiece != null) highlightedPiece.SetHighlighted(false);
            highlightedPiece = wanted;
            if (highlightedPiece != null) highlightedPiece.SetHighlighted(true);
        }

        var kb = Keyboard.current;
        bool rHeld = kb != null && kb.rKey.isPressed, eHeld = kb != null && kb.eKey.isPressed;
        var mouseNow = Mouse.current;
        bool kHeld = DemolishSelected && mouseNow != null && mouseNow.leftButton.isPressed;   // the demolition hammer: hold the left mouse button
        bool rPressed = rHeld && !wasR, ePressed = eHeld && !wasE, kPressed = kHeld && !wasK;   // own edge detection, like gathering
        wasR = rHeld; wasE = eHeld; wasK = kHeld;
        if (!rHeld && !eHeld && !kHeld) needRelease = false;

        // what could be started right now (each has its own key)
        bool buildHammer = BuildSelected, demolishHammer = DemolishSelected;
        ulong repairId = CanRepairTarget(lookPiece) ? lookPiece.NetworkObjectId : 0UL;
        ulong destroyId = demolishHammer && CanDestroyTarget(lookPiece) ? lookPiece.NetworkObjectId : 0UL;
        ulong eatId = lookApple != null && lookDistance <= eatRange ? lookApple.NetworkObjectId : 0UL;
        bool canRepair = CanRepairTarget(lookPiece), canDestroy = demolishHammer && CanDestroyTarget(lookPiece), canEat = lookApple != null && lookDistance <= eatRange;
        bool canProp = demolishHammer && lookProp >= 0 && lookDistance <= destroyRange;
        bool canFlower = lookFlower >= 0 && lookFlowerDistance <= eatRange;
        bool canLift = lookDown != null && Pig() != null && !Pig().CarriesBucket;
        bool canWell = lookWell != null && lookDistance <= eatRange && Pig() != null && !Pig().CarriesBucket;
        ulong flowerId = canFlower ? (ulong)lookFlower : 0UL;
        ulong propId = canProp ? (ulong)lookProp : 0UL;

        if (activeKind != Kind.None)
        {
            bool held = activeKind == Kind.Repair ? rHeld : (activeKind == Kind.Destroy || activeKind == Kind.Prop) ? kHeld : eHeld;
            bool stillThere = activeKind == Kind.Repair ? canRepair && repairId == activeId
                            : activeKind == Kind.Destroy ? canDestroy && destroyId == activeId
                            : activeKind == Kind.Prop ? canProp && propId == activeId
                            : activeKind == Kind.Flower ? canFlower && flowerId == activeId
                            : activeKind == Kind.Lift ? canLift && lookDown.NetworkObjectId == activeId
                            : activeKind == Kind.Well ? canWell && (ulong)lookWell.Number == activeId
                            : canEat && eatId == activeId;
            // cancel: released the key, looked away / at something else, moved out of range, target gone, died...
            if (!canAct || !held || !stillThere)
            {
                CancelRpc(); activeKind = Kind.None; needRelease = held; return;
            }
            if (Progress >= 1f)
            {
                var k = activeKind; var id = activeId;
                if (k == Kind.Repair) nextRepairAt = Time.time + RepairCooldown;   // the next repair has to wait
                activeKind = Kind.None; needRelease = true;      // one per press: release and hold again for the next
                CompleteRpc((byte)k, id);
            }
            return;
        }

        if (canRepair && rPressed && !needRelease && Time.time >= nextRepairAt && Affordable(lookPiece)) Begin(Kind.Repair, repairId);
        else if (canDestroy && kPressed && !needRelease) Begin(Kind.Destroy, destroyId);
        else if (canProp && kPressed && !needRelease) Begin(Kind.Prop, propId);
        else if (canLift && ePressed && !needRelease) Begin(Kind.Lift, lookDown.NetworkObjectId);   // hold E: lift a friend
        else if (cave != null && caveNearby != 0 && ePressed && !needRelease) { needRelease = true; cave.RequestTake(caveNearby); }   // E next to the fur or the pickaxe in the cave
        else if (lookPiece != null && lookPiece.HasDoor && lookDistance <= doorRange && ePressed && !needRelease) { needRelease = true; lookPiece.RequestToggleDoor(); }   // E at a door: open or close it
        else if (canWell && ePressed && !needRelease) Begin(Kind.Well, (ulong)lookWell.Number);   // hold E at a well: a bucket of water
        else if (LookingAtPit && lookPiece.PotAction(Pig()) != 0 && ePressed && !needRelease) { needRelease = true; lookPiece.RequestPot(); }   // E at the cauldron: water in, or boiling water out
        else if (LookingAtPit && ePressed && !needRelease) { needRelease = true; lookPiece.RequestTendFire(); }   // E at a firepit: light it or add wood
        else if (LookingAtPile && ePressed && !needRelease) { needRelease = true; if (Pig() != null && FirstPersonController.PigIn(lookPiece) == null) Pig().RequestHide(lookPiece); }   // E at a hay pile: get in
        else if (lookBush >= 0 && !lookBushOccupied && ePressed && !needRelease) { needRelease = true; if (Pig() != null) Pig().RequestHide(lookBush); }   // E at a bush: hide
        else if (canFlower && ePressed && !needRelease) Begin(Kind.Flower, flowerId);
        else if (canEat && ePressed && !needRelease) Begin(Kind.Eat, eatId);
    }

    private readonly System.Collections.Generic.List<Firepit> pits = new System.Collections.Generic.List<Firepit>(); private float nextPitScan; private const float pitRange = 4.2f;
    private Inventory pitInventory; private Inventory inventoryForPit { get { if (pitInventory == null) pitInventory = GetComponent<Inventory>(); return pitInventory; } }
    private bool LookingAtPile => lookPiece != null && lookPiece.Kind == BuildCatalog.PieceKind.HayPile && !lookPiece.Collapsing && lookDistance <= 3.5f;
    private bool LookingAtPit => lookPiece != null && lookPiece.IsFirepit && lookDistance <= pitRange;

    /// <summary>One of my own pieces, close enough (no time limit: the demolition hammer works on it whenever you like).</summary>
    private bool CanDestroyTarget(BuildingPiece piece) =>
        piece != null && piece.BuilderClientId == OwnerClientId && !piece.Collapsing && lookDistance <= destroyRange;

    private bool CanRepairTarget(BuildingPiece piece) =>
        piece != null && piece.IsDamaged && piece.BuilderClientId == OwnerClientId && lookDistance <= repairRange;

    private bool Affordable(BuildingPiece piece)
    {
        if (inventory == null || piece.ItemData == null) return false;
        RepairCost(piece, out int w, out int s, out int h);
        return inventory.CanAfford(w, s, h);
    }

    private void Begin(Kind kind, ulong id)
    {
        activeKind = kind; activeId = id; activeStart = Time.time;
        BeginRpc((byte)kind, id);
    }

    // ------------------------------------------------------------------ server

    private bool ServerFindTarget(ulong id, out NetworkObject obj) =>
        NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out obj) && obj != null && obj.IsSpawned;

    private float DistanceTo(NetworkObject obj)
    {
        var eye = transform.position + Vector3.up * 1.5f;
        float best = float.MaxValue;
        foreach (var c in obj.GetComponentsInChildren<Collider>()) best = Mathf.Min(best, Vector3.Distance(c.ClosestPoint(eye), eye));
        return best;
    }

    private bool ServerValidate(Kind kind, ulong id)
    {
        if (kind == Kind.Prop)   // scenery has no network object: it is identified by its number in PropField
        {
            var props = FindAnyObjectByType<PropField>();
            return CanAct && props != null && props.ServerCanDemolish((int)id, transform.position + Vector3.up * 1.5f, destroyRange + serverRangeTolerance);
        }
        if (kind == Kind.Flower)   // a flower is not a network object: it is identified by its number in HealingFlowers
        {
            var ff = FindAnyObjectByType<HealingFlowers>();
            if (!CanAct || ff == null || !ff.ServerFind((int)id, out Vector3 fpos)) return false;
            return Vector3.Distance(transform.position + Vector3.up * 0.8f, fpos) <= eatRange + serverRangeTolerance + 1f;
        }
        if (kind == Kind.Well)   // a well is an ordinary scene object with a number
        {
            var well = CanAct ? Well.Find((int)id) : null;
            return well != null && Pig() != null && !Pig().CarriesBucket && Vector3.Distance(transform.position, well.transform.position + Vector3.up * 0.8f) <= eatRange + serverRangeTolerance + 1f;
        }
        if (!CanAct || !ServerFindTarget(id, out var obj)) return false;
        if (kind == Kind.Lift) return obj.TryGetComponent(out FirstPersonController friend) && friend.gameObject != gameObject && friend.IsDown && !friend.IsCarried && !Pig().CarriesBucket && Vector3.Distance(friend.transform.position, transform.position) <= liftRange + serverRangeTolerance;
        if (kind == Kind.Repair)
        {
            if (!obj.TryGetComponent(out BuildingPiece piece)) return false;
            if (piece.ItemData == null || !piece.IsDamaged || piece.Hp <= 0) return false;
            if (piece.BuilderClientId != OwnerClientId) return false;                // only the builder may repair
            if (DistanceTo(obj) > repairRange + serverRangeTolerance) return false;
            return true;
        }
        if (kind == Kind.Destroy)
        {
            if (!obj.TryGetComponent(out BuildingPiece piece)) return false;
            if (piece.BuilderClientId != OwnerClientId) return false;                 // only the builder, never another player's piece
            if (piece.Collapsing) return false;                                         // it is already falling
            if (DistanceTo(obj) > destroyRange + serverRangeTolerance) return false;
            return true;
        }
        if (kind == Kind.Eat)
        {
            if (!obj.TryGetComponent(out FallenApple apple)) return false;
            if (apple.ServerConsumed || !apple.Landed) return false;
            if (DistanceTo(obj) > eatRange + serverRangeTolerance) return false;
            return true;
        }
        return false;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void BeginRpc(byte kind, ulong id)
    {
        if (ServerValidate((Kind)kind, id)) { serverKind = (Kind)kind; serverId = id; serverStart = Time.time; if (serverKind == Kind.Lift && ServerFindTarget(id, out var lifted)) lifted.GetComponent<FirstPersonController>().ServerHoldStill(Duration(Kind.Lift) + 0.6f); }
        else serverKind = Kind.None;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void CancelRpc() => serverKind = Kind.None;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void CompleteRpc(byte kind, ulong id)
    {
        var k = (Kind)kind;
        if (serverKind != k || serverId != id) return;      // never began, or was cancelled (e.g. by damage)
        serverKind = Kind.None;
        // the client says it held the key long enough; the server checks (a little slack for latency / frame timing)
        if (Time.time - serverStart < Duration(k) * 0.85f) return;
        if (!ServerValidate(k, id)) return;                  // everything is re-checked at the moment it happens
        if (k == Kind.Prop) { var removed = FindAnyObjectByType<DemolishedProps>(); if (removed != null) removed.ServerRemove((int)id); return; }
        if (k == Kind.Repair && Time.time < serverNextRepairAt - 0.3f) return;   // the cooldown is checked here too (a small tolerance for the network)
        if (k == Kind.Flower) { var ff = FindAnyObjectByType<HealingFlowers>(); if (ff != null && TryGetComponent(out Health eaterHealth)) ff.ServerEat((int)id, eaterHealth); return; }
        if (k == Kind.Well) { Pig().ServerGiveBucket(FirstPersonController.BucketKind.Water); return; }
        ServerFindTarget(id, out var obj);
        if (k == Kind.Lift) { obj.GetComponent<FirstPersonController>().ServerStandUp(); return; }
        if (k == Kind.Repair) { if (ServerRepair(obj.GetComponent<BuildingPiece>())) serverNextRepairAt = Time.time + RepairCooldown; }
        else if (k == Kind.Destroy) obj.GetComponent<BuildingPiece>().ServerRemove();   // no refund, then whatever rested on it falls
        else ServerEat(obj.GetComponent<FallenApple>());
    }

    /// <summary>Server only. Heals to full and charges half the build cost; nothing is charged if the repair does not happen.</summary>
    public bool ServerRepair(BuildingPiece piece)
    {
        if (inventory == null || piece == null || piece.ItemData == null) return false;
        RepairCost(piece, out int w, out int s, out int h);
        if (!inventory.CanAfford(w, s, h)) return false;       // check first ...
        if (!piece.ServerRepairToFull()) return false;          // ... repair (false if already full: a second request charges nothing) ...
        inventory.ServerTrySpend(w, s, h);                      // ... and only then pay, in the same server step
        return true;
    }

    public bool ServerEat(FallenApple apple)
    {
        bool golden = apple != null && apple.Golden;
        if (apple == null || !apple.ServerTryConsume()) return false;   // only one player can ever get a given apple
        if (golden) { var perks = FindAnyObjectByType<PigPerks>(); if (perks != null) perks.ServerOffer(OwnerClientId); return true; }   // a golden apple gives augment cards, not hunger or the wood buff
        if (TryGetComponent(out AppleBuff buff)) buff.ServerApply();
        if (TryGetComponent(out Hunger hunger)) hunger.ServerFeedPig();   // an apple also fills 25% of the hunger bar
        return true;
    }

    // ------------------------------------------------------------------ UI

    private void OnGUI()
    {
        if (LobbyHud.Waiting) return;
        if (!IsSpawned || !IsOwner || !CanSee || Cursor.lockState != CursorLockMode.Locked || PlacingOrMenu) return;
        float scale = UiScale.Value;
        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;

        if (activeKind != Kind.None) DrawRing(cx, cy, Progress);

        // health bar of the piece under the crosshair (only while looking at it)
        if (lookPiece != null && lookDistance <= healthBarDistance && lookPiece.ItemData != null) { DrawCornerMarks(lookPiece, scale); DrawPieceBar(lookPiece, scale); }

        string prompt = null; Color color = Color.white;
        if (!CanAct) { /* the Wolf only sees the bar: no repair / eat prompts */ }
        else if (lookPiece != null && lookPiece.IsDamaged && lookPiece.BuilderClientId == OwnerClientId && lookDistance <= repairRange)
        {
            RepairCost(lookPiece, out int w, out int s, out int h);
            string cost = (w > 0 ? "Wood " + w + "  " : "") + (s > 0 ? "Stone " + s + "  " : "") + (h > 0 ? "Hay " + h : "");
            bool ok = Affordable(lookPiece);
            if (Time.time < nextRepairAt) { prompt = "REPAIR READY IN " + Mathf.CeilToInt(nextRepairAt - Time.time) + " s"; color = new Color(1f, 0.85f, 0.4f); }
            else prompt = ok ? "HOLD R TO REPAIR  (" + cost.Trim() + ")" : "NOT ENOUGH RESOURCES TO REPAIR  (" + cost.Trim() + ")";
            if (!ok) color = new Color(1f, 0.45f, 0.45f);
        }
        else if (DemolishSelected && lookProp >= 0 && lookDistance <= destroyRange) prompt = "HOLD LEFT MOUSE TO DEMOLISH  (" + (propField != null ? propField.NameOf(lookProp) : "scenery") + ")";
        else if (lookDown != null) { bool full = Pig() != null && Pig().CarriesBucket; prompt = full ? "YOUR HANDS ARE FULL" : "HOLD E TO LIFT YOUR FRIEND"; if (full) color = new Color(1f, 0.85f, 0.4f); }
        else if (lookWell != null && lookDistance <= eatRange) { bool full = Pig() != null && Pig().CarriesBucket; prompt = full ? "YOU ALREADY CARRY A BUCKET" : "HOLD E TO FILL A BUCKET"; if (full) color = new Color(1f, 0.85f, 0.4f); }
        else if (caveNearby == 1) prompt = cave.FurAvailable ? "PRESS E TO TAKE THE WOLF FUR  (then press 4 to wear it: hides you from the Wolf for a minute)" : "THE FUR WAS TAKEN TODAY";
        else if (caveNearby == 2) prompt = cave.PickaxeAvailable ? "PRESS E TO TAKE THE PICKAXE  (stone gathers faster)" : "THE PICKAXE IS GONE";
        else if (lookPiece != null && lookPiece.HasDoor && lookDistance <= doorRange) prompt = lookPiece.DoorIsOpen ? "PRESS E TO CLOSE THE DOOR" : "PRESS E TO OPEN THE DOOR";
        else if (lookFlower >= 0 && lookFlowerDistance <= eatRange) prompt = "HOLD E TO EAT THE FLOWER  (heals " + (flowerField != null ? flowerField.HealPerFlower : 10) + " HP, " + (flowerField != null ? flowerField.HealPerSecond : 1f).ToString("0.#") + " per second)";
        else if (lookBush >= 0) { prompt = lookBushOccupied ? "BUSH OCCUPIED" : "PRESS E TO HIDE"; if (lookBushOccupied) color = new Color(1f, 0.45f, 0.45f); }
        else if (lookApple != null && lookDistance <= eatRange) prompt = (lookApple.Golden ? "HOLD E TO EAT THE GOLDEN APPLE  (an augment for the rest of the game)" : "HOLD E TO EAT");
        if (CanAct && LookingAtPile)
        {
            bool taken = FirstPersonController.PigIn(lookPiece) != null; if (taken && prompt == null) color = new Color(1f, 0.45f, 0.45f);
            prompt = (taken ? "HAY PILE OCCUPIED" : "PRESS E TO HIDE") + (prompt == null ? "" : "\n" + prompt);
        }
        if (CanAct && LookingAtPit)
        {
            int what = lookPiece.FireAction, left = Mathf.CeilToInt(lookPiece.FireFuel); bool wood = inventoryForPit != null && inventoryForPit.CanAfford(lookPiece.FireWood, 0, 0);
            string state = lookPiece.FireLit ? "burns for " + left + " s" : left > 0 ? "out, wood for " + left + " s" : "out, no wood";
            string pit = what == 0 ? "PRESS E TO LIGHT THE FIRE  (" + state + ")" : what == 2 ? "THE FIRE HAS ENOUGH WOOD  (" + state + ")" : wood ? "PRESS E TO ADD WOOD " + lookPiece.FireWood + "  (" + state + ")" : "NOT ENOUGH WOOD FOR THE FIRE  (" + state + ")";
            if (what == 1 && !wood) color = new Color(1f, 0.45f, 0.45f);
            if (lookPiece.IsCauldron) { pit = lookPiece.PotAction(Pig()) != 0 ? lookPiece.PotText(Pig()) : lookPiece.PotText(Pig()) + "\n" + pit; if (lookPiece.PotAction(Pig()) != 0) color = Color.white; }
            prompt = prompt == null ? pit : pit + "\n" + prompt;
        }
        if (CanAct && DemolishSelected && CanDestroyTarget(lookPiece))
        {
            // the undo prompt goes below the repair prompt when both apply
            string destroyPrompt = "HOLD LEFT MOUSE TO DEMOLISH";
            prompt = prompt == null ? destroyPrompt : prompt + "\n" + destroyPrompt;
        }

        if (prompt != null)
        {
            if (promptStyle == null) promptStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };
            promptStyle.fontSize = Mathf.RoundToInt(20f * scale);
            float promptOffset = lookPiece != null && lookDistance <= healthBarDistance && lookPiece.ItemData != null ? 98f : 34f;   // below the health bar when there is one
            var r = new Rect(cx - 450f * scale, cy + promptOffset * scale, 900f * scale, 90f * scale);
            promptStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f); promptStyle.hover.textColor = promptStyle.normal.textColor;
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), prompt, promptStyle);
            promptStyle.normal.textColor = color; promptStyle.hover.textColor = promptStyle.normal.textColor;
            GUI.Label(r, prompt, promptStyle);
        }
    }

    /// <summary>
    /// Corner marks at the real corners of the piece under the crosshair (the large face turned towards you): each corner gets two short
    /// strokes that follow the edges of that face, so they sit exactly on the object, whatever its angle.
    /// </summary>
    private void DrawCornerMarks(BuildingPiece piece, float scale)
    {
        if (playerCamera == null || piece.ItemData == null) return;
        BuildCatalog.LocalBounds(piece.ItemData, out Vector3 centre, out Vector3 size);
        // the thin direction of the piece (a wall is thin in z, a floor in y, a ladder in z) decides which two faces are the big ones
        int thin = size.x <= size.y && size.x <= size.z ? 0 : (size.y <= size.z ? 1 : 2);
        int a = (thin + 1) % 3, b = (thin + 2) % 3;
        Vector3 half = size * 0.5f;
        Vector3 Axis(int i, float s) { var v = Vector3.zero; v[i] = s; return v; }
        Vector3 faceUp = centre + Axis(thin, half[thin]), faceDown = centre - Axis(thin, half[thin]);
        Vector3 camLocal = piece.transform.InverseTransformPoint(playerCamera.transform.position);
        Vector3 face = Vector3.Distance(camLocal, faceUp) < Vector3.Distance(camLocal, faceDown) ? faceUp : faceDown;   // the face towards the camera
        var screen = new Vector2[4]; int n = 0;
        for (int sa = -1; sa <= 1; sa += 2)
            for (int sb = -1; sb <= 1; sb += 2)
            {
                var sp = playerCamera.WorldToScreenPoint(piece.transform.TransformPoint(face + Axis(a, sa * half[a]) + Axis(b, sb * half[b])));
                if (sp.z <= 0.05f) return;   // a corner behind the camera: the marks would be wrong
                screen[n++] = new Vector2(sp.x, Screen.height - sp.y);
            }
        // corners in order: (-a,-b) (-a,+b) (+a,-b) (+a,+b); each corner points to its two neighbours along the edges
        int[][] neighbours = { new[] { 1, 2 }, new[] { 0, 3 }, new[] { 0, 3 }, new[] { 1, 2 } };
        float stroke = 20f * scale, thick = 3f * scale;
        for (int i = 0; i < 4; i++)
            foreach (int j in neighbours[i])
            {
                Vector2 from = screen[i], to = screen[j]; float length = Vector2.Distance(from, to);
                if (length < 8f) continue;
                Vector2 end = from + (to - from) / length * Mathf.Min(stroke, length * 0.4f);
                DrawStroke(from, end, thick + 2f, new Color(0f, 0f, 0f, 0.7f));
                DrawStroke(from, end, thick, new Color(0.96f, 0.95f, 0.88f, 0.95f));
            }
        GUI.color = Color.white;
    }

    private static void DrawStroke(Vector2 from, Vector2 to, float thickness, Color colour)
    {
        var delta = to - from; float length = delta.magnitude; if (length < 0.5f) return;
        var matrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, from);
        GUI.color = colour;
        GUI.DrawTexture(new Rect(from.x, from.y - thickness * 0.5f, length, thickness), Texture2D.whiteTexture);
        GUI.matrix = matrix;
    }

    private void DrawPieceBar(BuildingPiece piece, float scale)
    {
        // just above the crosshair, so it is always where the player is looking (never hidden behind other UI)
        float w = 190f * scale, h = 18f * scale;
        var bar = new Rect(Screen.width * 0.5f - w * 0.5f, Screen.height * 0.5f + 70f * scale, w, h);   // under the crosshair

        float f = Mathf.Clamp01(piece.Hp / (float)piece.MaxHp);
        GUI.color = new Color(0f, 0f, 0f, 0.65f); GUI.DrawTexture(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.35f, 0.05f, 0.05f, 1f); GUI.DrawTexture(bar, Texture2D.whiteTexture);
        GUI.color = Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(0.35f, 0.85f, 0.25f), f);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * f, bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
        if (barStyle == null) barStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        barStyle.fontSize = Mathf.RoundToInt(12f * scale);
        barStyle.normal.textColor = Color.white; barStyle.hover.textColor = barStyle.normal.textColor;
        GUI.Label(bar, piece.Hp + " / " + piece.MaxHp, barStyle);   // no name: the corner marks show what you are looking at
    }

    private static void DrawRing(float cx, float cy, float progress)
    {
        const int segments = 96;
        float scale = UiScale.Value;
        float radius = 24f * scale, len = 7f * scale, thick = 3f * scale;
        int filled = Mathf.RoundToInt(segments * progress);
        var matrix = GUI.matrix;
        for (int i = 0; i < segments; i++)
        {
            GUI.matrix = matrix;
            GUIUtility.RotateAroundPivot(i * 360f / segments, new Vector2(cx, cy));
            GUI.color = i < filled ? Color.white : new Color(1f, 1f, 1f, 0.28f);
            GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - radius - len * 0.5f, thick, len), Texture2D.whiteTexture);
        }
        GUI.matrix = matrix;
        GUI.color = Color.white;
    }
}
