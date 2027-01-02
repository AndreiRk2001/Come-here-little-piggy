using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Wolf's second island: a great fire on a heap of logs. The Wolf has to BLOW it out (several full breaths, and progress stays all day). It is peaceful
/// until the first breath; then it throws fireballs at the spot where the Wolf stands, so the Wolf has to break off its breath (move) or take the hit.
/// All or nothing: only if the fire is completely OUT when the night comes, that night is FREEZING: a Pig that is not near a firepit slowly loses health.
/// Everybody is told the moment the fire dies, so the Pigs still have the day to build a firepit (build menu, OTHERS).
///
/// The server decides everything; the clients draw it. Lives on the DayNightCycle scene object like the other scene-wide systems.
/// </summary>
public class GreatFire : NetworkBehaviour
{
    [Header("The fire (all numbers PROVISIONAL)")]
    [Tooltip("How many full breaths put it out.")]
    [SerializeField] private float breathsToPutOut = 4f;
    [Header("Fireballs")]
    [SerializeField] private int fireballDamage = 10;
    [Tooltip("The fireballs never take the Wolf below this many HP (the day cannot kill it).")]
    [SerializeField] private int leaveWolfHp = 1;
    [Tooltip("Seconds between two fireballs (random in this range).")]
    [SerializeField] private Vector2 fireballPause = new Vector2(3f, 5f);
    [Tooltip("The fire flares up this long before the ball leaves; then it flies this long.")]
    [SerializeField] private float flareSeconds = 0.5f, flightSeconds = 1.3f;
    [SerializeField] private float fireballRadius = 1.86f;
    [Header("The freezing night")]
    [Tooltip("A Pig is warm this close to a firepit, metres.")]
    [SerializeField] private float warmDistance = 5f;
    [Tooltip("A warm Pig (temperature 1) in the cold reaches the SNOWFLAKE, where it starts to lose health, after this many seconds.")]
    [SerializeField] private float secondsToHarm = 25f;
    [Tooltip("From the snowflake down to the SKULL (temperature 0).")]
    [SerializeField] private float secondsToFreeze = 60f;
    [Tooltip("Near a fire it warms up from the skull to the top in this many seconds.")]
    [SerializeField] private float secondsToWarm = 12f;
    [Tooltip("Health lost per second at the snowflake and at the skull (in between it grows).")]
    [SerializeField] private Vector2 harmPerSecond = new Vector2(0.25f, 3f);
    [Header("Firepits")]
    [Tooltip("Seconds a new firepit can burn before it needs wood; seconds one load of wood adds; the most it can hold.")]
    [SerializeField] private float pitStartFuel = 60f;
    [SerializeField] private float pitFuelPerLoad = 45f, pitMaxFuel = 135f;
    [SerializeField] private int pitWoodPerLoad = 2;
    [Tooltip("The Wolf's breath puts a firepit out after this long on it (walls stop the breath).")]
    [SerializeField] private float pitBlowOutSeconds = 0.6f;
    [Header("Looks (also used by the built firepits)")]
    [SerializeField] private Mesh flameMesh;
    [SerializeField] private Material flameMaterial, ringMaterial, snowMaterial;

    private readonly NetworkVariable<float> strength = new NetworkVariable<float>(1f);   // 1 = blazing, 0 = out
    private readonly NetworkVariable<bool> angry = new NetworkVariable<bool>(false);

    private DayNightCycle cycle; private WolfIsland island; private bool looked;

    /// <summary>The temperature at which a Pig starts to lose health (the snowflake).</summary>
    public const float HarmBelow = 0.4f;
    public float PitStartFuel => pitStartFuel; public float PitFuelPerLoad => pitFuelPerLoad; public float PitMaxFuel => pitMaxFuel; public int PitWoodPerLoad => pitWoodPerLoad;
    public Mesh FlameMesh => flameMesh;
    public Material FlameMaterial => flameMaterial;
    public float Strength => strength.Value;
    public bool IsOut => IsSpawned && strength.Value <= 0f;
    private bool IsNight => cycle != null && cycle.IsReady && cycle.Phase == CyclePhase.Night;
    /// <summary>True during a freezing night.</summary>
    public bool Freezing => IsOut && IsNight;
    public string SignStatus => IsOut ? "It is out: tonight will be freezing" : "Still burning: " + Mathf.CeilToInt(strength.Value * 100f) + "%   (only a dead fire counts)";

    private void Find()
    {
        if (looked) return;
        looked = true; cycle = GetComponent<DayNightCycle>();
        foreach (var i in FindObjectsByType<WolfIsland>()) if (i.fire != null) island = i;
    }

    public override void OnNetworkSpawn() { Find(); if (GetComponent<ScreenOverlay>() == null) gameObject.AddComponent<ScreenOverlay>(); strength.OnValueChanged += OnStrength; }
    public override void OnNetworkDespawn() { strength.OnValueChanged -= OnStrength; }

    private void OnStrength(float was, float now) { if (was > 0f && now <= 0f) newsUntil = Time.time + 9f; }

    // ------------------------------------------------------------------ server

    private int seenPhase = -1; private float nextBall, sync;
    private struct Flying { public Vector3 to; public double lands; }
    private readonly List<Flying> flying = new List<Flying>();
    private readonly Dictionary<ulong, float> harm = new Dictionary<ulong, float>();   // health each Pig is about to lose, in parts of one

    /// <summary>Server only: one step of the Wolf's breath (share = its part of a whole full breath).</summary>
    public void ServerBlown(Vector3 mouth, Vector3 direction, float range, float halfAngle, float share)
    {
        if (!IsServer || island == null || IsNight || strength.Value <= 0f || share <= 0f || !island.Contains(mouth)) return;
        Vector3 middle = island.fire.transform.position + Vector3.up * 1.8f, to = middle - mouth; float distance = to.magnitude;
        if (distance - island.fire.radius > range) return;
        float wide = Mathf.Atan2(island.fire.radius * 0.7f, Mathf.Max(0.1f, distance)) * Mathf.Rad2Deg;   // it is a big thing: part of it in the breath is enough
        if (Vector3.Angle(direction, to) > halfAngle + wide * 0.5f) return;
        float left = strength.Value - share / Mathf.Max(0.5f, breathsToPutOut);
        if (!angry.Value) { angry.Value = true; nextBall = Time.time + 1.2f; }
        strength.Value = left < 0.004f ? 0f : left;
    }

    private readonly Dictionary<BuildingPiece, Vector2> blownPits = new Dictionary<BuildingPiece, Vector2>();   // x = seconds of breath on it, y = when last

    /// <summary>Server only: one step (seconds) of the breath against the Pigs' firepits. Anything solid in between protects them.</summary>
    public void ServerBlowPits(Vector3 mouth, Vector3 direction, float range, float halfAngle, float seconds)
    {
        if (!IsServer) return;
        foreach (var pit in FindObjectsByType<Firepit>())
        {
            var piece = pit.Piece; if (piece == null || !piece.FireLit) continue;
            Vector3 to = pit.transform.position + Vector3.up * 0.6f - mouth; float d = to.magnitude;
            if (d > range || Vector3.Angle(direction, to) > halfAngle) continue;
            if (Physics.Raycast(mouth, to / d, out var block, d, ~0, QueryTriggerInteraction.Ignore) && block.collider.GetComponentInParent<BuildingPiece>() != piece && block.collider.GetComponentInParent<PlayerCharacter>() == null) continue;
            blownPits.TryGetValue(piece, out var b); float sum = Time.time - b.y > 0.5f ? seconds : b.x + seconds; blownPits[piece] = new Vector2(sum, Time.time);
            if (sum < pitBlowOutSeconds) continue;
            blownPits.Remove(piece); piece.ServerBlowOutFire();
        }
    }

    private void ServerTick()
    {
        if (cycle == null || !cycle.IsReady) return;
        if (cycle.PhaseIndex != seenPhase)
        {
            seenPhase = cycle.PhaseIndex; flying.Clear(); harm.Clear(); angry.Value = false;
            if (!IsNight) strength.Value = 1f;   // a new day: it burns again
        }
        ServerFireballs();
        ServerCold();
    }

    private void ServerFireballs()
    {
        if (island == null || IsNight) return;
        NetworkObject wolf = null;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p != null && p.TryGetComponent(out WolfController w) && w.IsActiveWolf && p.TryGetComponent(out Health h) && h.IsAlive && island.Contains(p.transform.position)) wolf = p;
        }
        if (wolf == null) { if (angry.Value) angry.Value = false; flying.Clear(); return; }   // it left: the fire calms down
        double now = NetworkManager.ServerTime.Time;
        if (angry.Value && strength.Value > 0f && Time.time >= nextBall)
        {
            nextBall = Time.time + Random.Range(fireballPause.x, fireballPause.y);
            var to = wolf.transform.position; to.y = island.fire.transform.position.y;
            FireballRpc(to, now + flareSeconds); flying.Add(new Flying { to = to, lands = now + flareSeconds + flightSeconds });
        }
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            if (now < flying[i].lands) continue;
            var d = wolf.transform.position - flying[i].to; float up = d.y; d.y = 0f; flying.RemoveAt(i);
            if (d.magnitude > fireballRadius + 0.3f || up > 3.2f || !wolf.TryGetComponent(out Health health)) continue;
            int bite = Mathf.Min(fireballDamage, health.Current - leaveWolfHp);
            if (bite > 0) health.TakeDamage(bite, DeathCause.None);
        }
    }

    /// <summary>Is this place warm tonight (near a burning firepit)?</summary>
    public bool IsWarm(Vector3 position)
    {
        foreach (var pit in FindObjectsByType<Firepit>()) if (pit.Burns && Vector3.Distance(pit.transform.position, position) <= warmDistance) return true;
        return false;
    }

    private float nextCold;

    private void ServerCold()
    {
        if (Time.time < nextCold) return;
        const float step = 0.5f; nextCold = Time.time + step;
        var match = GetComponent<MatchState>(); bool over = match != null && match.IsOver;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p == null || !p.TryGetComponent(out PlayerCharacter pc) || !pc.HasChosen || !p.TryGetComponent(out FirstPersonController pig) || !pig.enabled || !p.TryGetComponent(out Health h) || !h.IsAlive) continue;
            bool inCold = Freezing && !over && !IsWarm(p.transform.position); float t = pig.BodyHeat;
            t = inCold ? t - step * (t > HarmBelow ? (1f - HarmBelow) / secondsToHarm : HarmBelow / secondsToFreeze) : t + step / secondsToWarm;
            pig.ServerSetBodyHeat(Mathf.Clamp01(t));
            if (!inCold || t >= HarmBelow) continue;   // near a fire nothing hurts, even while still thawing
            harm.TryGetValue(client.ClientId, out float sum); sum += step * Mathf.Lerp(harmPerSecond.y, harmPerSecond.x, Mathf.Clamp01(t / HarmBelow));
            int whole = Mathf.FloorToInt(sum); if (whole > 0) { h.TakeDamage(whole, DeathCause.Cold); sum -= whole; }
            harm[client.ClientId] = sum;
        }
    }

    // ------------------------------------------------------------------ everybody

    [Rpc(SendTo.Everyone)]
    private void FireballRpc(Vector3 to, double leaves)
    {
        if (island == null || island.fire == null) return;
        island.fire.Flare(flareSeconds + 0.1f); pending.Add((to, leaves));
    }

    private readonly List<(Vector3 to, double leaves)> pending = new List<(Vector3, double)>();

    private void Update()
    {
        Find();
        if (!IsSpawned) return;
        if (IsServer) ServerTick();
        double now = NetworkManager.ServerTime.Time;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            if (now < pending[i].leaves) continue;
            if (island != null && island.fire != null && island.fire.isActiveAndEnabled) Fireball.Launch(island.fire.Spit, pending[i].to, Mathf.Clamp((float)(now - pending[i].leaves), 0f, flightSeconds * 0.8f), flightSeconds, fireballRadius, flameMesh, flameMaterial, ringMaterial);
            pending.RemoveAt(i);
        }
        if (island != null && island.fire != null) island.fire.Show(strength.Value, WolfOnIsland(), angry.Value);
        LocalCold();
    }

    private WolfController seen; private float nextLook;
    private Vector3? WolfOnIsland()
    {
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 0.5f; seen = null;
            foreach (var w in FindObjectsByType<WolfController>()) if (w.IsActiveWolf && island.Contains(w.transform.position)) seen = w;
        }
        return seen != null ? seen.transform.position : (Vector3?)null;
    }

    // ------------------------------------------------------------------ this screen: frost, snow and the news

    private float newsUntil, chill, nextWarmCheck; private bool warm = true; private ParticleSystem snow; private Texture2D frost; private GUIStyle title, text;

    private static NetworkObject Local => NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null ? NetworkManager.Singleton.LocalClient.PlayerObject : null;
    private static bool LocalIsWolf(NetworkObject me) => me.TryGetComponent(out WolfController w) && w.IsActiveWolf;

    private void LocalCold()
    {
        var me = Local; bool pig = me != null && me.TryGetComponent(out PlayerCharacter pc) && pc.HasChosen && !LocalIsWolf(me) && me.TryGetComponent(out Health h) && h.IsAlive;
        if (Time.time >= nextWarmCheck) { nextWarmCheck = Time.time + 0.25f; warm = !Freezing || !pig || IsWarm(me.transform.position); }
        float heat = pig && me.TryGetComponent(out FirstPersonController body) ? body.BodyHeat : 1f;
        chill = Mathf.MoveTowards(chill, Mathf.InverseLerp(0.8f, 0.08f, heat), Time.deltaTime * 0.5f);   // the frost on the screen follows the thermometer
        if (Freezing && me != null && snow == null && snowMaterial != null) snow = MakeSnow();
        if (snow != null)
        {
            if (Freezing && !snow.isEmitting) snow.Play(); else if (!Freezing && snow.isEmitting) snow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            var cam = Camera.main != null && Camera.main.isActiveAndEnabled ? Camera.main.transform : me != null ? me.transform : null; if (me != null) cam = me.transform;
            if (cam != null) snow.transform.position = cam.position + Vector3.up * 9f;
        }
    }

    private ParticleSystem MakeSnow()
    {
        var go = new GameObject("Snow") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(transform, false); go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); var p = go.AddComponent<ParticleSystem>(); p.Stop();
        var m = p.main; m.startLifetime = 7f; m.startSpeed = 1.9f; m.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f); m.maxParticles = 900; m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = false;
        var e = p.emission; e.rateOverTime = 120f; var s = p.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(34f, 34f, 1f);
        var n = p.noise; n.enabled = true; n.strength = 0.5f; n.frequency = 0.25f; var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = snowMaterial; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return p;
    }

    public override void OnDestroy() { if (frost != null) Destroy(frost); base.OnDestroy(); }

    private static void Paint(GUIStyle s, Color c) { s.normal.textColor = c; s.hover.textColor = s.active.textColor = s.focused.textColor = c; }

    /// <summary>Frost creeps in from the edges of a freezing Pig's screen (called by ScreenOverlay, behind the HUD).</summary>
    public void DrawFrost()
    {
        if (!IsSpawned || chill <= 0.01f) return;
    {
        if (frost == null)
        {
            const int n = 160; frost = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f, edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)), crystals = Mathf.PerlinNoise(x * 0.11f, y * 0.11f) * 0.22f + Mathf.PerlinNoise(x * 0.33f + 7f, y * 0.33f) * 0.12f;
                frost.SetPixel(x, y, new Color(0.78f, 0.9f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 1.16f, edge + crystals))));
            }
            frost.Apply();
        }
        var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, chill * 0.7f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), frost, ScaleMode.StretchToFill, true); GUI.color = old;
    }
    }

    private void OnGUI()
    {
        GUI.depth = -25;
        if (!IsSpawned || Event.current.type != EventType.Repaint) return;
        var me = Local; if (me == null || !me.TryGetComponent(out PlayerCharacter pc) || !pc.HasChosen) return;
        bool wolf = LocalIsWolf(me); float s = UiScale.Value; var old = GUI.color;
        if (title == null) { title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false }; text = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false }; }
        title.fontSize = Mathf.RoundToInt(28f * s); text.fontSize = Mathf.RoundToInt(17f * s);

        float underClock = Screen.height * 0.07f + 64f * s;   // the clock hangs at a share of the height (DayNightCycle)
        if (!wolf && !warm && Freezing && chill > 0.25f && Time.time >= newsUntil)
        {
            Paint(title, new Color(0.75f, 0.92f, 1f)); Paint(text, Color.white);
            GUI.Label(new Rect(0f, underClock, Screen.width, 34f * s), "FREEZING", title);
            GUI.Label(new Rect(0f, underClock + 34f * s, Screen.width, 24f * s), "Get close to a lit firepit (build menu, OTHERS)", text);
        }
        if (Time.time < newsUntil)
        {
            float a = Mathf.Clamp01(newsUntil - Time.time); var box = new Rect(Screen.width * 0.5f - 300f * s, underClock, 600f * s, 78f * s);
            GUI.color = new Color(0.03f, 0.06f, 0.12f, 0.85f * a); GUI.DrawTexture(box, Texture2D.whiteTexture); GUI.color = new Color(1f, 1f, 1f, a);
            Paint(title, new Color(0.7f, 0.9f, 1f)); Paint(text, Color.white);
            GUI.Label(new Rect(box.x, box.y + 6f * s, box.width, 36f * s), "THE GREAT FIRE IS OUT", title);
            GUI.Label(new Rect(box.x, box.y + 44f * s, box.width, 26f * s), wolf ? "Tonight will be freezing for the Pigs." : "Tonight will be freezing. Build a FIREPIT (OTHERS) and stay near it.", text);
        }
        if (wolf && island != null && !IsNight && island.Contains(me.transform.position))
        {
            float w = 260f * s, h = 13f * s; var bar = new Rect(Screen.width - w - 20f * s, 44f * s, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bar.x - 3f, bar.y - 3f, w + 6f, h + 6f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.5f, 0.12f); GUI.DrawTexture(new Rect(bar.x, bar.y, w * strength.Value, h), Texture2D.whiteTexture); GUI.color = Color.white; Paint(text, Color.white); text.fontSize = Mathf.RoundToInt(15f * s);
            GUI.Label(new Rect(bar.x - 20f * s, bar.y - 27f * s, w + 40f * s, 24f * s), "THE GREAT FIRE", text);
            GUI.Label(new Rect(bar.x - 20f * s, bar.y + h + 4f * s, w + 40f * s, 24f * s), IsOut ? "Out: tonight will be freezing" : "Blow it out completely", text);
        }
        GUI.color = old;
    }
}
