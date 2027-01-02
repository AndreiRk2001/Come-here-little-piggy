using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Wolf's day job: floating islands, each reached through its own portal that stands in another place of the forest every day. This class does the
/// portals of ALL islands and the rules of the first one, the old tree (the fire island is in GreatFire). The more the Wolf hurts the tree that day, the more damage it does to WOODEN pieces the following night. The tree is peaceful until the first blow; then it
/// glares at the Wolf and defends itself with roots that warn, whip and die in one hit. At nightfall the portal closes and the Wolf is put back in the forest; the next day everything starts afresh.
///
/// The server decides everything (portal place, tree, roots, damage); the clients only draw it. Lives on the DayNightCycle scene object (an in-scene
/// NetworkObject) like the other scene-wide systems; the island and the portal are ordinary scene objects (WolfIsland, IslandPortal).
/// </summary>
public class IslandSystem : NetworkBehaviour
{
    /// <summary>One root, as everybody sees it.</summary>
    public struct RootNet : INetworkSerializeByMemcpy, IEquatable<RootNet>
    {
        public byte state; public float x, z, yaw; public double since;
        public bool Equals(RootNet o) => state == o.state && x == o.x && z == o.z && yaw == o.yaw && since == o.since;
    }

    [Header("The tree (all numbers PROVISIONAL)")]
    [Tooltip("Hit points of the tree, every day anew. A slash takes 25, so 1000 = 40 slashes.")]
    [SerializeField] private int treeHp = 1000;
    [Tooltip("Extra damage to wooden pieces the next night if the tree was beaten completely (0.5 = +50%). Half the damage gives half the bonus.")]
    [SerializeField] private float woodBonusAtFull = 0.5f;

    [Header("Islands")]
    [Tooltip("How many of the islands can be reached each day (each through its own portal, in different places).")]
    [SerializeField] private int islandsPerDay = 2;

    [Header("The roots")]
    [SerializeField] private int rootDamage = 10;
    [Tooltip("The roots never take the Wolf below this many HP (the day cannot kill it).")]
    [SerializeField] private int leaveWolfHp = 1;
    [Tooltip("The roots of an ANGRY tree come up while the Wolf is this close to it, metres.")]
    [SerializeField] private float wakeDistance = 9f;
    [Tooltip("How far a whip reaches from the foot of the root, metres, and how wide it is (degrees to each side).")]
    [SerializeField] private float rootReach = 3.9f, rootHalfAngle = 24f;
    [Tooltip("Seconds between two whips of the same root (random in this range).")]
    [SerializeField] private Vector2 rootPauseSeconds = new Vector2(2.5f, 4.5f);
    [Tooltip("At least this long between two whips of ANY roots, seconds.")]
    [SerializeField] private float whipGap = 1.5f;
    [Tooltip("A killed root comes back after this many seconds.")]
    [SerializeField] private float rootRegrowSeconds = 7f;
    [Tooltip("The roots come up in this ring around the tree, metres from its middle.")]
    [SerializeField] private Vector2 rootRing = new Vector2(3.3f, 5.2f);

    private readonly NetworkVariable<int> treeDamage = new NetworkVariable<int>(0);
    private readonly NetworkVariable<bool> treeAngry = new NetworkVariable<bool>(false);   // from the first blow until the Wolf leaves the island (or the day ends)
    private readonly NetworkList<Vector4> portals = new NetworkList<Vector4>();   // one per island: place + yaw; yaw below -900 = closed
    private static readonly Vector4 Closed = new Vector4(0f, 0f, 0f, -1000f);
    private readonly NetworkList<RootNet> roots = new NetworkList<RootNet>();

    private DayNightCycle cycle; private WolfIsland island; private WolfIsland[] islands = new WolfIsland[0]; private bool looked;

    /// <summary>The island of the old tree.</summary>
    public WolfIsland Island { get { Find(); return island; } }
    public bool OnAnyIsland(Vector3 position) => IslandAt(position) != null;
    public WolfIsland IslandAt(Vector3 position) { Find(); foreach (var i in islands) if (i.Contains(position)) return i; return null; }
    /// <summary>Is the portal of this island open right now?</summary>
    public bool IsOpen(WolfIsland which) { int i = System.Array.IndexOf(islands, which); return i >= 0 && i < portals.Count && portals[i].w > -900f; }
    /// <summary>0..1: how badly the tree was hurt this day (kept through the night that follows).</summary>
    public float TreeHurt => treeHp > 0 ? Mathf.Clamp01(treeDamage.Value / (float)treeHp) : 0f;
    private bool IsNight => cycle != null && cycle.IsReady && cycle.Phase == CyclePhase.Night;
    private bool IsDay => cycle != null && cycle.IsReady && cycle.Phase == CyclePhase.Day;
    /// <summary>The bonus the tree's pain is worth (0.25 = +25%), whether it counts right now or only from nightfall.</summary>
    public float WoodBonus => TreeHurt * woodBonusAtFull;
    /// <summary>Multiplier on the Wolf's damage to wooden pieces right now (only the night counts).</summary>
    public float WoodDamageMultiplier => IsSpawned && IsNight ? 1f + WoodBonus : 1f;
    public string SignStatus(IslandPortal portal) => island != null && portal == island.portal ? "Now: +" + Mathf.RoundToInt(WoodBonus * 100f) + "%   At most: +" + Mathf.RoundToInt(woodBonusAtFull * 100f) + "% damage to wood tonight"
        : TryGetComponent(out GreatFire fire) ? fire.SignStatus : "";

    /// <summary>The last line of the sign: only one portal a day.</summary>
    public string SignRule(IslandPortal portal)
    {
        int open = 0; for (int i = 0; i < portals.Count; i++) if (portals[i].w > -900f) open++;
        return open > 1 ? "ONE PER DAY: enter, and the other portal closes." : "ONE PER DAY. Open until nightfall.";
    }

    /// <summary>Server only: the Wolf went through one portal, so the others close for today.</summary>
    private void ServerCloseOthers(WolfIsland chosen)
    {
        for (int i = 0; i < portals.Count; i++) if (islands[i] != chosen && portals[i].w > -900f) portals[i] = Closed;
    }

    private ForestGenerator forest;
    [Tooltip("How sick the whole forest looks when the old tree is completely beaten (0 = not at all). The first blow already shows a little.")]
    [Range(0f, 1f)] [SerializeField] private float forestSickness = 1f;

    private void Find()
    {
        if (looked) return;
        looked = true; cycle = GetComponent<DayNightCycle>();
        islands = FindObjectsByType<WolfIsland>(); System.Array.Sort(islands, (a, b) => string.CompareOrdinal(a.name, b.name));   // the same order on every peer
        foreach (var i in islands) { if (i.tree != null) island = i; if (i.portal != null) i.portal.Bind(this); }
    }

    public override void OnNetworkSpawn()
    {
        Find();
        if (!IsServer) return;
        portals.Clear(); foreach (var _ in islands) portals.Add(Closed);
        roots.Clear(); int n = island != null ? island.roots.Length : 0;
        for (int i = 0; i < n; i++) roots.Add(default);
        brains = new Brain[n];
    }

    private void Update()
    {
        Find();
        if (!IsSpawned) return;
        if (IsServer) ServerTick();
        ShowPortals(); ShowIsland(); LocalWolf();
    }

    // ------------------------------------------------------------------ everybody: the picture

    private void ShowPortals()
    {
        for (int i = 0; i < islands.Length; i++)
        {
            var portal = islands[i].portal; if (portal == null || portal.content == null) continue;
            bool open = IsOpen(islands[i]);
            if (open)
            {
                var p = portals[i]; var at = new Vector3(p.x, p.y, p.z);
                if (portal.transform.position != at) portal.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, p.w, 0f));
            }
            portal.Show(open);
        }
    }

    private void ShowIsland()
    {
        if (island == null) return;
        if (forest == null) forest = FindAnyObjectByType<ForestGenerator>();
        if (forest != null) forest.SetSickness(forestSickness * Mathf.Pow(TreeHurt, 0.6f));   // the trees everybody sees suffer with the old one: the Pigs are warned by day
        if (island.tree != null) { island.tree.SetHurt(TreeHurt); island.tree.SetMood(treeAngry.Value && TreeHurt < 1f, WolfEyes()); }
        double now = NetworkManager.ServerTime.Time; float y = island.tree != null ? island.tree.transform.position.y : island.transform.position.y;
        for (int i = 0; i < island.roots.Length; i++)
        {
            var r = i < roots.Count ? roots[i] : default;
            if (island.roots[i] != null) island.roots[i].Pose((RootTentacle.State)r.state, Mathf.Max(0f, (float)(now - r.since)), new Vector3(r.x, y, r.z), r.yaw);
        }
    }

    private WolfController seenWolf; private float nextWolfLook;

    /// <summary>The eyes of the Wolf that is on the island (on every peer), for the tree to follow; nothing if nobody is there.</summary>
    private Vector3? WolfEyes()
    {
        if (Time.time >= nextWolfLook)
        {
            nextWolfLook = Time.time + 0.5f; seenWolf = null;
            foreach (var w in FindObjectsByType<WolfController>()) if (w.IsActiveWolf && w.TryGetComponent(out Health h) && h.IsAlive && island.Contains(w.transform.position)) seenWolf = w;
        }
        return seenWolf != null ? seenWolf.EyePosition : (Vector3?)null;
    }

    // ------------------------------------------------------------------ the Wolf's own screen: through the portal and back

    private float nextGate;

    private static bool TryLocalWolf(out NetworkObject player)
    {
        var nm = NetworkManager.Singleton; player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        return player != null && player.TryGetComponent(out WolfController wolf) && wolf.IsActiveWolf && (!player.TryGetComponent(out Health h) || h.IsAlive);
    }

    private void LocalWolf()
    {
        if (Time.time < nextGate || !TryLocalWolf(out var player)) return;
        Vector3 at = player.transform.position; Transform to = null;
        foreach (var i in islands)
        {
            if (i.spawn == null) continue; bool open = i.portal != null && IsOpen(i);
            if (i.Contains(at))
            {
                if (at.y < i.transform.position.y - i.fallDepth) to = i.spawn;   // fell off the edge
                else if (open && i.exit != null && WolfIsland.InsideGate(i.exit, i.exitSize, at)) to = i.portal.front;
            }
            else if (open && i.portal.gate != null && WolfIsland.InsideGate(i.portal.gate, i.portal.gateSize, at)) to = i.spawn;
        }
        if (to == null) return;
        nextGate = Time.time + 1.5f;
        CaveRoot.Teleport(player.gameObject, to.position, to.eulerAngles.y);
    }

    // ------------------------------------------------------------------ the claws

    /// <summary>What a slash from this eye along this direction meets on the island: a root (0, 1, ...), the tree (-1) or nothing (-2). Same answer on every peer.</summary>
    public int SlashTarget(Vector3 eye, Vector3 direction, float reach)
    {
        if (!IsSpawned || island == null || !IsDay || !island.Contains(eye)) return -2;
        int best = -2; float bestDistance = float.MaxValue; double now = NetworkManager.ServerTime.Time;
        float ground = island.tree != null ? island.tree.transform.position.y : island.transform.position.y;
        for (int i = 0; i < roots.Count; i++)
        {
            var r = roots[i]; var s = (RootTentacle.State)r.state;
            if (s != RootTentacle.State.Up && s != RootTentacle.State.WindUp && s != RootTentacle.State.Strike) continue;
            if (s == RootTentacle.State.Up && now - r.since < 0.1) continue;
            var foot = new Vector3(r.x, ground, r.z);
            if (SegmentDistance(eye, eye + direction * reach, foot + Vector3.up * 0.3f, foot + Vector3.up * 2.9f) > 0.9f) continue;   // generous: a thin thing that moves
            float d = new Vector2(eye.x - r.x, eye.z - r.z).sqrMagnitude;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        if (best >= 0) return best;
        return island.tree != null && island.tree.trunkCollider != null && TreeHurt < 1f && island.tree.trunkCollider.Raycast(new Ray(eye, direction), out _, reach + 0.3f) ? -1 : -2;
    }

    /// <summary>Server only: the Wolf slashed. Returns true if it hit a root or the tree.</summary>
    public bool ServerSlash(Vector3 eye, Vector3 direction, float reach, int damage)
    {
        if (!IsServer) return false;
        int what = SlashTarget(eye, direction, reach);
        if (what == -1) { treeDamage.Value = Mathf.Min(treeHp, treeDamage.Value + damage); treeAngry.Value = true; return true; }
        if (what < 0) return false;
        Set(what, RootTentacle.State.Dying); brains[what].readyAt = Time.time + rootRegrowSeconds;
        return true;
    }

    private static float SegmentDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        float best = float.MaxValue;   // a few samples along the look line are plenty for something this thick
        for (int i = 0; i <= 12; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / 12f), cd = d - c;
            best = Mathf.Min(best, Vector3.Distance(p, c + cd * Mathf.Clamp01(Vector3.Dot(p - c, cd) / cd.sqrMagnitude)));
        }
        return best;
    }

    // ------------------------------------------------------------------ server

    private struct Brain { public float readyAt, nextWhip; public bool struck; }
    private Brain[] brains = new Brain[0];
    private int seenPhase = -1; private float nextEvict, nextAnyWhip;

    private void ServerTick()
    {
        if (cycle == null || !cycle.IsReady) return;
        if (cycle.PhaseIndex != seenPhase)
        {
            seenPhase = cycle.PhaseIndex;
            treeAngry.Value = false;
            if (IsDay) { treeDamage.Value = 0; ServerPlacePortals(); }   // a new day: the tree has healed, the portals are somewhere else
            else for (int i = 0; i < portals.Count; i++) portals[i] = Closed;
            for (int i = 0; i < roots.Count; i++) { Set(i, RootTentacle.State.Hidden); brains[i] = default; }
        }
        WolfController wolf = null; Health health = null; WolfIsland where = null;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p != null && p.TryGetComponent(out WolfController w) && w.IsActiveWolf && p.TryGetComponent(out Health h) && h.IsAlive && (where = IslandAt(p.transform.position)) != null) { wolf = w; health = h; break; }
        }
        if (IsDay && where != null) ServerCloseOthers(where);
        if (IsNight)
        {
            if (wolf != null && Time.time >= nextEvict)   // the night begins: back to the forest, in front of where the portal was
            {
                nextEvict = Time.time + 1f;
                int k = System.Array.IndexOf(islands, where); var from = k >= 0 && k < lastPlaces.Length ? lastPlaces[k] : Vector3.zero;
                if (cycle.TryFindSafeSpot(from, wolf.gameObject, out var spot)) wolf.ServerTeleport(spot + Vector3.up);
            }
            return;
        }
        if (island == null) return;
        if (where != island) { wolf = null; health = null; }   // the Wolf is on another island: nothing to do for the tree
        if (wolf == null && treeAngry.Value) treeAngry.Value = false;   // it left (or died): the tree calms down
        ServerRoots(wolf, health);
    }

    private void Set(int i, RootTentacle.State state, float? yaw = null, Vector3? place = null)
    {
        var r = roots[i]; r.state = (byte)state; r.since = NetworkManager.ServerTime.Time;
        if (yaw.HasValue) r.yaw = yaw.Value; if (place.HasValue) { r.x = place.Value.x; r.z = place.Value.z; }
        roots[i] = r;
    }

    private void ServerRoots(WolfController wolf, Health health)
    {
        if (island.tree == null) return;
        Vector3 tree = island.tree.transform.position, prey = wolf != null ? wolf.transform.position : Vector3.zero;
        bool near = wolf != null && treeAngry.Value && TreeHurt < 1f && Flat(prey - tree).magnitude <= wakeDistance;
        double now = NetworkManager.ServerTime.Time; bool somebodyWhips = false;
        for (int i = 0; i < roots.Count; i++) somebodyWhips |= roots[i].state == (byte)RootTentacle.State.WindUp;
        for (int i = 0; i < roots.Count; i++)
        {
            var r = roots[i]; float age = (float)(now - r.since); Vector3 to = Flat(prey - new Vector3(r.x, 0f, r.z));
            switch ((RootTentacle.State)r.state)
            {
                case RootTentacle.State.Hidden:
                    if (!near) { brains[i].readyAt = Mathf.Max(brains[i].readyAt, Time.time + 1f + i * 0.9f); break; }   // one after the other, not all at once
                    if (Time.time >= brains[i].readyAt && TryRootSpot(tree, prey, i, out var spot)) Set(i, RootTentacle.State.Rumble, Yaw(Flat(prey - spot)), spot);
                    break;
                case RootTentacle.State.Rumble:
                    if (age < RootTentacle.RumbleSeconds) break;
                    Set(i, RootTentacle.State.Up); brains[i].nextWhip = Time.time + UnityEngine.Random.Range(0.6f, 1.2f);
                    break;
                case RootTentacle.State.Up:
                    if (wolf == null || !treeAngry.Value || TreeHurt >= 1f) { Sink(i, 0.5f); break; }   // only when the fight is over; otherwise it stays out until the claws kill it
                    if (!somebodyWhips && Time.time >= nextAnyWhip && to.magnitude <= rootReach && Time.time >= brains[i].nextWhip) { nextAnyWhip = Time.time + whipGap; Set(i, RootTentacle.State.WindUp, Yaw(to)); brains[i].struck = false; somebodyWhips = true; }
                    break;
                case RootTentacle.State.WindUp:   // the direction is fixed from here on: whoever steps aside is missed
                    if (age >= RootTentacle.WindUpSeconds) Set(i, RootTentacle.State.Strike);
                    break;
                case RootTentacle.State.Strike:
                    if (!brains[i].struck && age >= RootTentacle.StrikeHitSeconds)
                    {
                        brains[i].struck = true;
                        bool hit = wolf != null && to.magnitude <= rootReach && Mathf.Abs(Mathf.DeltaAngle(Yaw(to), r.yaw)) <= rootHalfAngle;
                        int bite = health != null ? Mathf.Min(rootDamage, health.Current - leaveWolfHp) : 0;
                        if (hit && bite > 0) health.TakeDamage(bite, DeathCause.None);
                    }
                    if (age >= RootTentacle.StrikeSeconds) { Set(i, RootTentacle.State.Up); brains[i].nextWhip = Time.time + UnityEngine.Random.Range(rootPauseSeconds.x, rootPauseSeconds.y); }
                    break;
                default:
                    if (age >= RootTentacle.GoneSeconds) Set(i, RootTentacle.State.Hidden);
                    break;
            }
        }
    }

    private void Sink(int i, float back) { Set(i, RootTentacle.State.Sinking); brains[i].readyAt = Time.time + RootTentacle.GoneSeconds + back; }
    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

    /// <summary>A place in the ring around the tree, on the Wolf's side but not under its feet, and not on top of another root.</summary>
    private bool TryRootSpot(Vector3 tree, Vector3 prey, int self, out Vector3 spot)
    {
        float toward = Yaw(Flat(prey - tree));
        for (int k = 0; k < 24; k++)
        {
            float a = (toward + UnityEngine.Random.Range(22f, 80f) * (UnityEngine.Random.value < 0.5f ? -1f : 1f)) * Mathf.Deg2Rad, d = UnityEngine.Random.Range(rootRing.x, rootRing.y);
            spot = tree + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * d;
            float away = Flat(prey - spot).magnitude;
            if (away < 1.9f || away > rootReach) continue;
            bool clash = false;
            for (int j = 0; j < roots.Count; j++) if (j != self && roots[j].state != 0 && new Vector2(roots[j].x - spot.x, roots[j].z - spot.z).magnitude < 1.8f) clash = true;
            if (!clash) return true;
        }
        spot = default; return false;
    }

    private Vector3[] lastPlaces = new Vector3[0];

    /// <summary>Today's places: every open island gets another one of the IslandPortalSpots in the scene at random (only those in the forest count), not right next to a player if there is a choice.</summary>
    private void ServerPlacePortals()
    {
        if (cycle.Zone == null) return;
        lastPlaces = new Vector3[islands.Length];
        var free = new System.Collections.Generic.List<Transform>(); var near = new System.Collections.Generic.List<Transform>();
        foreach (var spot in FindObjectsByType<IslandPortalSpot>())
        {
            var at = spot.transform.position;
            if (!cycle.Zone.Contains(at, 0f, cycle.Zone.WolfInset)) { Debug.LogWarning("IslandSystem: the portal spot \"" + spot.name + "\" is not in the forest, it is never used"); continue; }
            bool close = false;
            foreach (var client in NetworkManager.ConnectedClientsList) if (client.PlayerObject != null && Flat(client.PlayerObject.transform.position - at).magnitude < 7f) close = true;
            (close ? near : free).Add(spot.transform);
        }
        var order = new System.Collections.Generic.List<int>(); for (int i = 0; i < islands.Length; i++) order.Insert(UnityEngine.Random.Range(0, order.Count + 1), i);   // which islands, if not all of them
        for (int n = 0; n < order.Count; n++)
        {
            int i = order[n]; var choice = free.Count > 0 ? free : near;
            if (n >= islandsPerDay || islands[i].portal == null || choice.Count == 0)
            {
                if (n < islandsPerDay && choice.Count == 0) Debug.LogWarning("IslandSystem: not enough portal spots in the forest for " + islands[i].name);
                portals[i] = Closed; continue;
            }
            var chosen = choice[UnityEngine.Random.Range(0, choice.Count)]; choice.Remove(chosen); var p = chosen.position;
            lastPlaces[i] = p; portals[i] = new Vector4(p.x, GroundAt(p, out float y) ? y : p.y, p.z, Mathf.Repeat(chosen.eulerAngles.y, 360f));
        }
    }

    private static bool GroundAt(Vector3 at, out float y)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(at.x, 60f, at.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.gameObject.name == "Ground") { y = hit.point.y; return true; }
        y = 0f; return false;
    }

    /// <summary>Server only, DEV MODE: puts the Wolf in front of today's portal to the tree (false) or the fire (true).</summary>
    public void ServerDevToPortal(WolfController wolf, bool toFire)
    {
        if (!IsServer) return;
        foreach (var i in islands) if ((i.fire != null) == toFire && IsOpen(i) && i.portal.front != null) wolf.ServerTeleport(i.portal.front.position);
    }

    // ------------------------------------------------------------------ the Wolf's HUD on the island

    private GUIStyle label;

    private void OnGUI()
    {
        if (!IsSpawned || island == null || !IsDay || Event.current.type != EventType.Repaint || !TryLocalWolf(out var player) || !island.Contains(player.transform.position)) return;
        float s = UiScale.Value, w = 260f * s, h = 13f * s;
        if (label == null) { label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false }; var c = Color.white; label.normal.textColor = c; label.hover.textColor = label.active.textColor = c; }
        label.fontSize = Mathf.RoundToInt(15f * s);
        var bar = new Rect(Screen.width - w - 20f * s, 44f * s, w, h);   // top right: in the middle it would cover the tree's eyes
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bar.x - 3f, bar.y - 3f, w + 6f, h + 6f), Texture2D.whiteTexture);
        GUI.color = new Color(0.45f, 0.75f, 0.3f); GUI.DrawTexture(new Rect(bar.x, bar.y, w * (1f - TreeHurt), h), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(bar.x - 20f * s, bar.y - 27f * s, w + 40f * s, 26f * s), "THE OLD TREE", label);
        GUI.Label(new Rect(bar.x - 20f * s, bar.y + h + 4f * s, w + 40f * s, 26f * s), TreeHurt >= 1f ? "Beaten: +" + Mathf.RoundToInt(WoodBonus * 100f) + "% damage to wood tonight" : "+" + Mathf.RoundToInt(WoodBonus * 100f) + "% damage to wood tonight", label);
        GUI.color = old;
    }
}
