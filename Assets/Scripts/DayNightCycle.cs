using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public enum CyclePhase : byte { Day = 0, Night = 1 }

/// <summary>The whole cycle in ONE network value, so a phase and its start time always arrive together.</summary>
public struct CycleState : INetworkSerializable, IEquatable<CycleState>
{
    public byte phase;        // CyclePhase
    public int index;         // counts phase changes; lets the server ignore requests made about an older phase
    public double startTime;  // NetworkManager.ServerTime when this phase began
    public float duration;    // seconds this phase lasts

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref phase);
        serializer.SerializeValue(ref index);
        serializer.SerializeValue(ref startTime);
        serializer.SerializeValue(ref duration);
    }

    public bool Equals(CycleState o) => phase == o.phase && index == o.index && startTime == o.startTime && duration == o.duration;
}

/// <summary>
/// Repeating DAY (5 min) / NIGHT (5 min) cycle, owned by the server.
///
/// SYNCHRONISATION: the server writes one CycleState (phase, index, the server time the phase started, its length).
/// Nobody counts a timer: every peer computes  remaining = startTime + duration - NetworkManager.ServerTime.Time,
/// which is NGO's own synchronised clock, so there is nothing to drift. The server ends a phase when that clock
/// passes the end, and starts the next one exactly at the old end (not "now"), so rounding never accumulates.
///
/// While DAY the Wolf is held inside the ForestZone (enforced by the owner's movement and re-checked by the server);
/// while NIGHT it can roam. Creative Mode players get SKIP DAY / SKIP NIGHT buttons; they only send a request, the
/// server checks the sender is in Creative Mode and that the request is about the phase that is still running.
///
/// The same script blends the sun, ambient light and sky between day and night on every peer, from the same state.
/// </summary>
public class DayNightCycle : NetworkBehaviour
{
    [Header("Cycle (seconds)")]
    [SerializeField] private float dayDuration = 300f;
    [SerializeField] private float nightDurationSeconds = 180f;   // 3 minutes (renamed so the old 300 saved in the scene is ignored)

    [Header("Wolf rules")]
    [Tooltip("During DAY the Wolf must stay inside the Forest Zone.")]
    [SerializeField] private bool restrictWolfDuringDay = true;
    [SerializeField] private ForestZone forestZone;
    [Tooltip("How often the server checks where the Wolves are.")]
    [SerializeField] private float wolfCheckInterval = 0.1f;
    [Tooltip("The server only pulls a Wolf back if it is more than this far outside the zone (the owner already stops it at the line).")]
    [SerializeField] private float wolfViolationTolerance = 1.5f;

    [Header("Lighting")]
    [Tooltip("The sun. If empty, the scene's directional light is used.")]
    [SerializeField] private Light sun;
    [Tooltip("Length of the dusk/dawn blend, centred on each phase change.")]
    [SerializeField] private float transitionSeconds = 30f;
    [Tooltip("SUNSET: the light fades and turns warm during this many seconds before the night begins (the heartbeat uses the same last seconds).")]
    [SerializeField] private float sunsetSeconds = 15f;
    [SerializeField] private Color sunsetSunColor = new Color(1f, 0.5f, 0.2f);
    [SerializeField] private Color sunsetSkyTint = new Color(1f, 0.45f, 0.25f);
    [Tooltip("How strongly the warm colours replace the normal ones at the middle of the sunset.")]
    [SerializeField, Range(0f, 1f)] private float sunsetStrength = 0.85f;
    [Tooltip("After a skip the light slides to the new value in about this long (0 = instantly).")]
    [SerializeField] private float lightingCatchUpSeconds = 1.5f;
    [SerializeField] private Color nightSunColor = new Color(0.35f, 0.45f, 0.85f);
    [SerializeField] private float nightSunIntensity = 0.12f;
    [SerializeField] private Vector3 nightSunEuler = new Vector3(35f, 200f, 0f);
    [SerializeField, Range(0f, 1f)] private float nightAmbientIntensity = 0.2f;
    [Header("Night vision by role (each player sees the night its own way)")]
    [Tooltip("The Wolf sees the night this much brighter (1 = as is). Only the night part of the light is changed.")]
    [SerializeField] private float wolfNightBrightness = 1.3f;
    [Tooltip("A Pig sees the night this much darker (1 = as is).")]
    [SerializeField] private float pigNightBrightness = 0.75f;
    [SerializeField] private float nightSkyExposure = 0.12f;
    [SerializeField] private Color nightSkyTint = new Color(0.12f, 0.15f, 0.3f);

    [Header("UI")]
    [Tooltip("Vertical position of the timer, as a fraction of the screen height (0 = top, 0.5 = middle).")]
    [SerializeField, Range(0f, 0.5f)] private float timerScreenY = 0.06f;

    private readonly NetworkVariable<CycleState> state = new NetworkVariable<CycleState>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> started = new NetworkVariable<bool>(false);
    // Server time at which a random player becomes the Wolf (nobody chose it); 0 = no draw pending.
    private readonly NetworkVariable<double> wolfDrawAt = new NetworkVariable<double>(0d);
    [Tooltip("When every player chose a Pig, the message \"someone must be the bad guy\" shows this long before one of them becomes the Wolf.")]
    [SerializeField] private float wolfDrawSeconds = 3f;
    [Header("Lobby")]
    [Tooltip("The match starts by itself when this many players are connected and all have chosen a character. With fewer, a majority must vote to start.")]
    [SerializeField] private int fullLobbyPlayers = 4;

    // lighting memory (day = whatever the scene was authored with)
    private Color dayColor; private float dayIntensity; private Quaternion dayRotation, nightRotation;
    private AmbientMode dayAmbientMode; private float dayAmbientIntensity;
    private Material skyInstance; private Material skyOriginal; private Color daySkyTint; private float daySkyExposure;
    private bool hasSkyTint, hasExposure;
    private float shownDaylight = -1f;
    [Header("Banner")]
    [Tooltip("How long the DAY N / NIGHT N banner stays on screen when a phase begins.")]
    [SerializeField] private float bannerSeconds = 4f;
    private int bannerIndex = -1; private float bannerUntil;
    private bool lightingCaptured;

    private float nextWolfCheck;
    private GUIStyle timerStyle, phaseStyle;

    // ------------------------------------------------------------------ public read API

    public bool IsReady => IsSpawned && started.Value && state.Value.duration > 0f;
    /// <summary>False while the lobby waits: everybody must choose a character (and, with fewer than 4 players, vote to start).</summary>
    public bool MatchStarted => IsSpawned && started.Value;
    public CyclePhase Phase => (CyclePhase)state.Value.phase;
    public int PhaseIndex => state.Value.index;
    public float PhaseDuration => state.Value.duration;
    public float DayDuration => dayDuration;
    public float NightDuration => nightDurationSeconds;
    public ForestZone Zone => forestZone;

    /// <summary>1 = full day light, 0 = full night, as currently shown (other visuals, like the fog, follow it).</summary>
    public float Daylight => shownDaylight < 0f ? 1f : shownDaylight;
    public bool WolfRestricted => restrictWolfDuringDay && IsReady && Phase == CyclePhase.Day;

    /// <summary>Seconds left in the current phase, from the synchronised server clock (never below 0 or above the phase length).</summary>
    public float Remaining => RemainingAt(NetworkManager.ServerTime.Time);

    public float RemainingAt(double serverTime)
    {
        var s = state.Value;
        return Mathf.Clamp((float)(s.startTime + s.duration - serverTime), 0f, s.duration);
    }

    /// <summary>"MM:SS" counting down; the first moment of a phase reads exactly its full length (05:00).</summary>
    public static string Format(float seconds)
    {
        int s = Mathf.Max(0, Mathf.CeilToInt(seconds - 0.0001f));
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    // ------------------------------------------------------------------ lifecycle

    private void Awake()
    {
        if (forestZone == null) forestZone = FindAnyObjectByType<ForestZone>();
        CaptureLighting();
    }

    public override void OnNetworkSpawn()
    {
        if (forestZone == null) forestZone = FindAnyObjectByType<ForestZone>();
        if (IsServer) started.Value = false;   // the first DAY (05:00) begins when the lobby is complete (see ServerCheckLobby)
        shownDaylight = -1f;
    }

    public override void OnNetworkDespawn() => RestoreLighting();

    public override void OnDestroy()
    {
        RestoreLighting();
        if (skyInstance != null) Destroy(skyInstance);
        base.OnDestroy();
    }

    // ------------------------------------------------------------------ server: the cycle

    private float DurationOf(CyclePhase p) => Mathf.Max(1f, p == CyclePhase.Day ? dayDuration : nightDurationSeconds);

    private void StartPhase(CyclePhase phase, double startTime, int index)
    {
        state.Value = new CycleState { phase = (byte)phase, index = index, startTime = startTime, duration = DurationOf(phase) };
        if (phase == CyclePhase.Day) ServerRelocateWolvesIfOutside(0f);   // night just ended: bring any Wolf back into the forest

        // Hunger: a new night resets "has the Wolf eaten tonight"; the end of a night charges a hungry Wolf one segment.
        if (index > 0 || phase == CyclePhase.Night)
        {
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null || !player.TryGetComponent(out Hunger hunger)) continue;
                if (phase == CyclePhase.Night) hunger.ServerNightStarted(); else hunger.ServerNightEnded();
            }
        }
    }

    private void Update()
    {
        if (IsSpawned) UpdateLighting();
        LobbyHud.Set(IsSpawned && !started.Value);   // the HUD stays hidden until the match starts
        if (IsSpawned) UpdateLobbyCursor();
        if (!IsServer || !IsSpawned) return;
        if (!started.Value) { ServerCheckLobby(); return; }

        double now = NetworkManager.ServerTime.Time;
        var s = state.Value;
        int guard = 0;
        while (now >= s.startTime + s.duration && guard++ < 4)
        {
            // natural end: the next phase starts exactly where this one ended, so the schedule never drifts
            double nextStart = s.startTime + s.duration;
            var next = s.phase == (byte)CyclePhase.Day ? CyclePhase.Night : CyclePhase.Day;
            if (now - nextStart > DurationOf(next)) nextStart = now;   // e.g. the editor was paused: do not replay missed phases
            StartPhase(next, nextStart, s.index + 1);
            s = state.Value;
        }

        if (WolfRestricted && Time.time >= nextWolfCheck)
        {
            nextWolfCheck = Time.time + wolfCheckInterval;
            ServerRelocateWolvesIfOutside(wolfViolationTolerance);
        }
    }

    // ------------------------------------------------------------------ server: lobby

    /// <summary>Starts the match once every connected player has chosen a character and either the lobby is full or a majority voted to start.</summary>
    private void ServerCheckLobby()
    {
        int n = 0, chosen = 0, votes = 0, wolves = 0;
        var pigs = new System.Collections.Generic.List<PlayerCharacter>();
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            n++;
            var p = client.PlayerObject;
            if (p != null && p.TryGetComponent(out PlayerCharacter pc) && pc.HasChosen) { chosen++; if (pc.VotedStart) votes++; if (pc.ChoseWolf) wolves++; else pigs.Add(pc); }
        }
        if (n == 0 || chosen < n) { if (wolfDrawAt.Value != 0d) wolfDrawAt.Value = 0d; return; }

        // Somebody must be the Wolf: if every player chose a Pig, one of them is drawn at random (a lone player is left alone, for testing).
        if (n >= 2 && wolves == 0)
        {
            double now = NetworkManager.ServerTime.Time;
            if (wolfDrawAt.Value == 0d) wolfDrawAt.Value = now + wolfDrawSeconds;
            else if (now >= wolfDrawAt.Value) { pigs[UnityEngine.Random.Range(0, pigs.Count)].ServerMakeWolf(); wolfDrawAt.Value = 0d; }
            return;
        }
        if (wolfDrawAt.Value != 0d) wolfDrawAt.Value = 0d;
        if (n >= fullLobbyPlayers || votes * 2 > n)
        {
            started.Value = true;
            StartPhase(CyclePhase.Day, NetworkManager.ServerTime.Time, 0);   // every match starts in DAY, 05:00
        }
    }

    // ------------------------------------------------------------------ server: skip requests (Creative Mode only)

    /// <summary>Called by the buttons (any peer). Only sends a request; it changes nothing locally.</summary>
    public void RequestSkip(bool skipDay)
    {
        if (!IsReady) return;
        SkipRpc(skipDay, state.Value.index);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SkipRpc(bool skipDay, int expectedIndex, RpcParams rpcParams = default)
        => ServerHandleSkip(rpcParams.Receive.SenderClientId, skipDay, expectedIndex);

    /// <summary>Creative Mode testing tool: jumps the running DAY to its last 30 seconds (dusk and the heartbeat start).</summary>
    public void RequestLastSeconds()
    {
        if (!IsReady) return;
        LastSecondsRpc(state.Value.index);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void LastSecondsRpc(int expectedIndex, RpcParams rpcParams = default)
    {
        if (!IsServer || !IsReady || !SenderIsCreative(rpcParams.Receive.SenderClientId)) return;
        var s = state.Value;
        if (s.index != expectedIndex || s.phase != (byte)CyclePhase.Day) return;
        const float last = 20f;
        if (s.startTime + s.duration - NetworkManager.ServerTime.Time <= last) return;   // already there
        s.startTime = NetworkManager.ServerTime.Time - (s.duration - last);
        state.Value = s;
    }

    /// <summary>Creative Mode testing tools: 0 = show the Wolf the perk cards (as if it caught a squirrel), 1 = Wolf loses 50 HP, 2 = stun the Wolf 1 s.</summary>
    public void RequestDevAction(int what) { if (IsSpawned) DevActionRpc(what); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void DevActionRpc(int what, RpcParams rpcParams = default)
    {
        if (!IsServer || !SenderIsCreative(rpcParams.Receive.SenderClientId)) return;
        if (what == 0) { var squirrels = GetComponent<SquirrelManager>(); if (squirrels != null) squirrels.ServerEaten(null); return; }
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p == null || !p.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) continue;
            if (what == 1 && p.TryGetComponent(out Health h)) h.TakeDamage(50, DeathCause.Stones);
            if (what == 2) wolf.ServerStun(1f);
        }
    }

    /// <summary>Server only. Returns true if the phase was changed.</summary>
    public bool ServerHandleSkip(ulong senderClientId, bool skipDay, int expectedIndex)
    {
        if (!IsServer || !IsReady) return false;
        if (!SenderIsCreative(senderClientId)) return false;     // not allowed
        var s = state.Value;
        if (s.index != expectedIndex) return false;               // a skip already happened (two requests arrived together)
        if (skipDay && s.phase != (byte)CyclePhase.Day) return false;      // SKIP DAY only ends a DAY
        if (!skipDay && s.phase != (byte)CyclePhase.Night) return false;   // SKIP NIGHT only ends a NIGHT
        var next = skipDay ? CyclePhase.Night : CyclePhase.Day;
        StartPhase(next, NetworkManager.ServerTime.Time, s.index + 1);      // the new phase begins with its full length
        return true;
    }

    private bool SenderIsCreative(ulong clientId)
    {
        if (NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client)) return false;
        var player = client.PlayerObject;
        return player != null && player.TryGetComponent(out Inventory inventory) && inventory.Creative;
    }

    // ------------------------------------------------------------------ server: the Wolf and the Forest Zone

    private void ServerRelocateWolvesIfOutside(float tolerance)
    {
        if (!IsServer || forestZone == null || !restrictWolfDuringDay) return;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var player = client.PlayerObject;
            if (player == null || !player.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) continue;
            if (forestZone.Contains(player.transform.position, tolerance, forestZone.WolfInset)) continue;   // already where it belongs: never moved
            var caveRoot = FindAnyObjectByType<CaveRoot>();
            if (caveRoot != null && caveRoot.Contains(player.transform.position)) continue;   // in the cave (a room outside the forest): left alone
            if (TryFindSafeSpot(player.transform.position, player.gameObject, out var spot)) wolf.ServerTeleport(spot);
        }
    }

    /// <summary>The nearest point of the Forest Zone that is clear of trees, resources, buildings and other players.</summary>
    public bool TryFindSafeSpot(Vector3 from, GameObject self, out Vector3 result)
    {
        var baseSpot = forestZone.Clamp(from, forestZone.WolfInset);
        for (int ring = 0; ring < 12; ring++)
        {
            int count = ring == 0 ? 1 : 12;
            for (int k = 0; k < count; k++)
            {
                float angle = k * Mathf.PI * 2f / count;
                var candidate = forestZone.Clamp(baseSpot + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (ring * 1.5f), forestZone.WolfInset);
                if (!TryGroundY(candidate.x, candidate.z, out float y)) continue;
                candidate.y = y + 0.05f;
                if (SpotIsFree(candidate, self)) { result = candidate; return true; }
            }
        }
        result = baseSpot; return false;
    }

    private static bool TryGroundY(float x, float z, out float y)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(x, 60f, z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.gameObject.name == "Ground") { y = hit.point.y; return true; }
        y = 0f; return false;
    }

    private static bool SpotIsFree(Vector3 feet, GameObject self)
    {
        // a capsule about the Wolf's size, lifted a little so the ground itself is not counted
        foreach (var col in Physics.OverlapCapsule(feet + Vector3.up * 0.9f, feet + Vector3.up * 2.8f, 0.8f, ~0, QueryTriggerInteraction.Collide))
        {
            if (col.gameObject.name == "Ground") continue;
            if (col.transform.root == self.transform.root) continue;
            return false;   // a trunk, a resource, a building piece or another player
        }
        return true;
    }

    // ------------------------------------------------------------------ lighting (every peer, from the synchronised state)

    private void CaptureLighting()
    {
        if (lightingCaptured) return;
        if (sun == null) sun = RenderSettings.sun;
        if (sun == null) foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null)
        {
            dayColor = sun.color; dayIntensity = sun.intensity; dayRotation = sun.transform.rotation;
            nightRotation = Quaternion.Euler(nightSunEuler);
        }
        dayAmbientMode = RenderSettings.ambientMode; dayAmbientIntensity = RenderSettings.ambientIntensity;
        skyOriginal = RenderSettings.skybox;
        if (skyOriginal != null)
        {
            hasSkyTint = skyOriginal.HasProperty("_SkyTint"); hasExposure = skyOriginal.HasProperty("_Exposure");
            if (hasSkyTint) daySkyTint = skyOriginal.GetColor("_SkyTint");
            if (hasExposure) daySkyExposure = skyOriginal.GetFloat("_Exposure");
        }
        lightingCaptured = true;
    }

    private void RestoreLighting()
    {
        if (!lightingCaptured) return;
        if (sun != null) { sun.color = dayColor; sun.intensity = dayIntensity; sun.transform.rotation = dayRotation; }
        RenderSettings.ambientIntensity = dayAmbientIntensity;
        if (skyOriginal != null) RenderSettings.skybox = skyOriginal;
    }

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    /// <summary>1 = full day, 0 = full night. The blend is centred on each phase change and lasts transitionSeconds.</summary>
    /// <summary>Like Daylight but without the evening fade: 1 for the whole day after the dawn. The fog follows this and vanishes on its own schedule.</summary>
    public float DaylightIgnoringSunset
    {
        get
        {
            if (!IsReady) return 1f;
            var s = state.Value;
            float elapsed = Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - s.startTime));
            float t = Mathf.Max(0.01f, transitionSeconds), half = t * 0.5f;
            if (s.phase == (byte)CyclePhase.Day) return Smooth((elapsed + half) / t);
            return Smooth((half - Mathf.Max(0f, s.duration - elapsed)) / t);
        }
    }

    /// <summary>0..1, peaks in the middle of the sunset (the last sunsetSeconds of the day), 0 otherwise.</summary>
    private float SunsetAmount()
    {
        var s = state.Value;
        if (s.phase != (byte)CyclePhase.Day) return 0f;
        float elapsed = Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - s.startTime));
        float x = 1f - Mathf.Clamp01(Mathf.Max(0f, s.duration - elapsed) / Mathf.Max(0.01f, sunsetSeconds));
        return x <= 0f ? 0f : Mathf.Sin(x * Mathf.PI);
    }

    private float TargetDaylight()
    {
        var s = state.Value;
        double now = NetworkManager.ServerTime.Time;
        float elapsed = Mathf.Max(0f, (float)(now - s.startTime));
        float remaining = Mathf.Max(0f, s.duration - elapsed);
        float t = Mathf.Max(0.01f, transitionSeconds), half = t * 0.5f;
        // DUSK: the light fades during the LAST duskSeconds of the day and is fully dark exactly when the night begins.
        // DAWN: the blend is still centred on the start of the day (half before, half after).
        if (s.phase == (byte)CyclePhase.Day)
            return Mathf.Min(Smooth((elapsed + half) / t), Smooth(remaining / Mathf.Max(0.01f, sunsetSeconds)));
        return Smooth((half - remaining) / t);
    }

    private void UpdateLighting()
    {
        if (!lightingCaptured) CaptureLighting();
        if (!IsReady) return;

        float target = TargetDaylight();
        if (shownDaylight < 0f || lightingCatchUpSeconds <= 0f) shownDaylight = target;
        else shownDaylight = Mathf.MoveTowards(shownDaylight, target, Time.deltaTime / lightingCatchUpSeconds);
        float d = shownDaylight;
        Shader.SetGlobalFloat("_CollectSparkleDay", d);   // the collectable stars fade with the light (see CollectSparkle.shader)
        float sunset = SunsetAmount();
        float roleNight = 1f;   // the night is brighter for the Wolf and darker for the Pigs (this screen only)
        { var lp = NetworkManager != null && NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
          if (lp != null && lp.TryGetComponent(out PlayerCharacter lpc) && lpc.HasChosen) roleNight = Mathf.Lerp(1f, lp.TryGetComponent(out WolfController lw) && lw.IsActiveWolf ? wolfNightBrightness : pigNightBrightness, 1f - d); }

        if (sun != null)
        {
            sun.color = Color.Lerp(Color.Lerp(nightSunColor, dayColor, d), sunsetSunColor, sunset * sunsetStrength);
            sun.intensity = Mathf.Lerp(nightSunIntensity, dayIntensity, d) * roleNight;
            sun.transform.rotation = Quaternion.Slerp(nightRotation, dayRotation, d);
        }
        RenderSettings.ambientIntensity = Mathf.Lerp(nightAmbientIntensity, dayAmbientIntensity, d) * roleNight;

        if (skyOriginal != null && (hasSkyTint || hasExposure))
        {
            if (skyInstance == null) { skyInstance = new Material(skyOriginal) { hideFlags = HideFlags.DontSave }; RenderSettings.skybox = skyInstance; }
            if (hasExposure) skyInstance.SetFloat("_Exposure", Mathf.Lerp(nightSkyExposure, daySkyExposure, d));
            if (hasSkyTint) skyInstance.SetColor("_SkyTint", Color.Lerp(Color.Lerp(nightSkyTint, daySkyTint, d), sunsetSkyTint, sunset * sunsetStrength));
        }
    }

    // ------------------------------------------------------------------ UI

    private bool wasStarted;

    /// <summary>While the lobby waits the mouse stays free (nobody can play yet); when the match starts it is locked again.</summary>
    private void UpdateLobbyCursor()
    {
        bool nowStarted = started.Value;
        var local = NetworkManager != null && NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
        bool chosen = local != null && local.TryGetComponent(out PlayerCharacter pc) && pc.HasChosen;
        // In the lobby the mouse is free for everybody, also for a player still on the selection screen (after a restart nothing else frees it).
        if (!nowStarted && local != null) { if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } }
        else if (nowStarted && !wasStarted && chosen) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        wasStarted = nowStarted;
    }

    private void DrawLobby()
    {
        if (!IsSpawned || started.Value || NetworkManager == null || NetworkManager.LocalClient == null) return;
        var local = NetworkManager.LocalClient.PlayerObject;
        if (local == null || !local.TryGetComponent(out PlayerCharacter me) || !me.HasChosen) return;   // still on the selection screen
        int n = 0, chosen = 0, votes = 0;
        foreach (var pc in FindObjectsByType<PlayerCharacter>()) { n++; if (pc.HasChosen) { chosen++; if (pc.VotedStart) votes++; } }
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -30;
        float w = 460f * scale, h = (n < fullLobbyPlayers ? 150f : 90f) * scale;
        var box = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.12f, w, h);
        GUI.Box(box, "WAITING FOR PLAYERS");
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(18f * scale) };
        GUI.Label(new Rect(box.x, box.y + 30f * scale, w, 28f * scale), "Characters chosen: " + chosen + " / " + n, style);
        if (chosen < n) { GUI.Label(new Rect(box.x, box.y + 58f * scale, w, 28f * scale), "The match starts when everyone has chosen.", style); return; }
        if (wolfDrawAt.Value > 0d)
        {
            style.fontStyle = FontStyle.Bold; style.normal.textColor = new Color(1f, 0.5f, 0.45f); style.hover.textColor = style.active.textColor = style.normal.textColor;
            GUI.Label(new Rect(box.x, box.y + 58f * scale, w, 28f * scale), "Nobody chose the Wolf: someone must be the bad guy...", style);
            return;
        }
        if (n >= fullLobbyPlayers) { GUI.Label(new Rect(box.x, box.y + 58f * scale, w, 28f * scale), "Starting...", style); return; }
        GUI.Label(new Rect(box.x, box.y + 58f * scale, w, 28f * scale), "Votes to start with " + n + " players: " + votes + " / " + n + "  (majority starts)", style);
        if (GUI.Button(new Rect(box.x + 40f * scale, box.y + 92f * scale, w - 80f * scale, 40f * scale), me.VotedStart ? "CANCEL VOTE" : "VOTE: START WITH " + n + " PLAYERS"))
            me.SetStartVote(!me.VotedStart);
    }

    private void OnGUI()
    {
        DrawLobby();
        if (!IsReady) return;
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -30;

        bool day = Phase == CyclePhase.Day;
        if (timerStyle == null)
        {
            timerStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            phaseStyle = new GUIStyle(timerStyle);
        }
        // 25% smaller than before (44 -> 33 and 22 -> 16.5), and a little higher on the screen
        const float hudScale = 0.75f;
        timerStyle.fontSize = Mathf.RoundToInt(44f * hudScale * scale);
        phaseStyle.fontSize = Mathf.RoundToInt(22f * hudScale * scale);

        float y = Screen.height * timerScreenY;
        DrawOutlined(new Rect(0f, y, Screen.width, 28f * hudScale * scale), day ? "DAY" : "NIGHT", phaseStyle, day ? new Color(1f, 0.9f, 0.4f) : new Color(0.6f, 0.7f, 1f));
        DrawOutlined(new Rect(0f, y + 26f * hudScale * scale, Screen.width, 54f * hudScale * scale), Format(Remaining), timerStyle, Color.white);

        // Start-of-phase banner: "DAY 3" / "NIGHT 3" with a one-line reminder, fading out.
        if (PhaseIndex != bannerIndex) { bannerIndex = PhaseIndex; bannerUntil = Time.unscaledTime + bannerSeconds; }
        float left = bannerUntil - Time.unscaledTime;
        if (left > 0f)
        {
            float a = Mathf.Clamp01(left / 1f);   // fades during the last second
            var big = new GUIStyle(timerStyle) { fontSize = Mathf.RoundToInt(64f * scale) };
            var small = new GUIStyle(phaseStyle) { fontSize = Mathf.RoundToInt(24f * scale) };
            int number = PhaseIndex / 2 + 1;
            string head = day ? "DAY " + number : "NIGHT " + number;
            string sub = day ? "Gather, build and eat. Be inside before the night." : "The Wolf hunts. Survive until the morning.";
            var tint = day ? new Color(1f, 0.9f, 0.4f, a) : new Color(0.6f, 0.7f, 1f, a);
            DrawOutlined(new Rect(0f, Screen.height * 0.18f, Screen.width, 80f * scale), head, big, tint);
            DrawOutlined(new Rect(0f, Screen.height * 0.18f + 78f * scale, Screen.width, 36f * scale), sub, small, new Color(1f, 1f, 1f, a));
        }

        // Creative Mode testing tools, top-left under the FPS / players text
        var local = NetworkManager != null && NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
        if (Event.current.type == EventType.Layout && Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame) cheatPanelShown = !cheatPanelShown;
        bool buildingNow = local != null && local.TryGetComponent(out BuildSystem buildSys) && (buildSys.MenuOpen || buildSys.SelectedItem >= 0);   // the panel never covers what you are building
        if (local != null && local.TryGetComponent(out Inventory inv) && inv.Creative && cheatPanelShown && !buildingNow)
        {
            float w = 150f * scale, h = 34f * scale, x = 12f * scale, top = 78f * scale;
            if (GUI.Button(new Rect(x, top, w, h), "SKIP DAY")) RequestSkip(true);
            if (GUI.Button(new Rect(x, top + h + 6f * scale, w, h), "SKIP NIGHT")) RequestSkip(false);
            if (day && GUI.Button(new Rect(x, top + 2f * (h + 6f * scale), w, h), "LAST 20 s")) RequestLastSeconds();
            float y3 = top + 3f * (h + 6f * scale);
            if (GUI.Button(new Rect(x, y3, w, h), "PERK CARDS")) RequestDevAction(0);
            if (GUI.Button(new Rect(x, y3 + h + 6f * scale, w, h), "WOLF -50 HP")) RequestDevAction(1);
            if (GUI.Button(new Rect(x, y3 + 2f * (h + 6f * scale), w, h), "STUN WOLF 1 s")) RequestDevAction(2);
        }
    }

    private bool cheatPanelShown = true;   // F2 shows or hides the Creative Mode test buttons

    private static void DrawOutlined(Rect rect, string text, GUIStyle style, Color color)
    {
        style.hover.textColor = color; style.active.textColor = color; style.focused.textColor = color;   // no white "hover" colour when the mouse is over the strip
        style.normal.textColor = new Color(0f, 0f, 0f, color.a); style.hover.textColor = style.active.textColor = style.normal.textColor;
        style.hover.textColor = style.normal.textColor;   // the outline stays black under the mouse too
        foreach (var o in new[] { new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f), new Vector2(1.5f, -1.5f), new Vector2(-1.5f, -1.5f) })
            GUI.Label(new Rect(rect.x + o.x, rect.y + o.y, rect.width, rect.height), text, style);
        style.normal.textColor = color; style.hover.textColor = color;
        GUI.Label(rect, text, style);
    }
}
