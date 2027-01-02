using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Local, non-spatial background sound (every player hears their own copy; nothing is networked), driven by the
/// DayNightCycle that sits on the same object:
///  - the forest ambience plays during the day and fades away with the dusk (it follows the cycle's Daylight);
///  - the HEARTBEAT starts in the last heartbeatLastSeconds (30) of the day, gets louder as the night gets closer, and
///    fades out when the night begins. It is the warning "hide or get inside". The Wolf does not hear it (it is a warning
///    for the Pigs), and nobody hears it while dead or after the match is over.
/// </summary>
[RequireComponent(typeof(DayNightCycle))]
public class AmbientAudio : MonoBehaviour
{
    [Header("Forest ambience (day)")]
    [SerializeField] private AudioClip dayAmbience;
    [SerializeField, Range(0f, 1f)] private float ambienceVolume = 0.5f;

    [Header("Wolf scream (the night begins)")]
    [Tooltip("Played once, for everybody, at the moment the night begins (loaded from Resources/Audio/WolfScream).")]
    [SerializeField, Range(0f, 1f)] private float screamVolume = 1f;
    private AudioSource screamSource; private AudioClip scream; private int lastScreamIndex = -1;

    [Header("Heartbeat (end of the day)")]
    [SerializeField] private AudioClip heartbeat;
    [Tooltip("The heartbeat starts this many seconds before the day ends.")]
    [SerializeField] private float heartbeatLastSeconds = 15f;
    [SerializeField, Range(0f, 1f)] private float heartbeatStartVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] private float heartbeatEndVolume = 1f;
    [Tooltip("While the heartbeat plays, the forest ambience is this much quieter (0.25 = 25% lower).")]
    [SerializeField, Range(0f, 1f)] private float ambienceDuck = 0.25f;
    [Tooltip("How fast the volumes follow their targets (per second).")]
    [SerializeField] private float fadePerSecond = 1f;

    private DayNightCycle cycle;
    private AudioSource ambienceSource, heartbeatSource;
    private float ambienceLevel, heartbeatLevel;

    private void Awake()
    {
        cycle = GetComponent<DayNightCycle>();
        ambienceSource = MakeSource(dayAmbience);
        heartbeatSource = MakeSource(heartbeat);
        scream = Resources.Load<AudioClip>("Audio/WolfScream");
        screamSource = gameObject.AddComponent<AudioSource>(); screamSource.clip = scream; screamSource.loop = false; screamSource.playOnAwake = false; screamSource.spatialBlend = 0f; screamSource.volume = screamVolume;
    }

    private AudioSource MakeSource(AudioClip clip)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f;
        return s;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool ready = cycle != null && cycle.IsReady;
        // the Wolf scream: once, as the night begins (not for somebody who joins in the middle of a night)
        if (ready && scream != null && cycle.Phase == CyclePhase.Night && cycle.PhaseIndex != lastScreamIndex)
        {
            lastScreamIndex = cycle.PhaseIndex;
            if (cycle.PhaseDuration - cycle.Remaining < 3f) screamSource.PlayOneShot(scream, screamVolume);
        }

        // heartbeat: only in the last seconds of a day, only for someone it warns
        float heartbeatTarget = 0f;
        if (ready && heartbeat != null && cycle.Phase == CyclePhase.Day && ShouldWarnLocalPlayer())
        {
            float left = cycle.Remaining;
            if (left <= heartbeatLastSeconds) heartbeatTarget = Mathf.Lerp(heartbeatEndVolume, heartbeatStartVolume, Mathf.Clamp01(left / heartbeatLastSeconds));
        }
        heartbeatLevel = Mathf.MoveTowards(heartbeatLevel, heartbeatTarget, fadePerSecond * dt);
        Apply(heartbeatSource, heartbeatLevel);

        // ambience: the louder the daylight, the louder the forest; it sinks by ambienceDuck while the heartbeat is audible
        float duck = 1f - ambienceDuck * Mathf.Clamp01(heartbeatLevel / Mathf.Max(0.0001f, heartbeatStartVolume));
        float ambienceTarget = ready && dayAmbience != null ? ambienceVolume * Mathf.Clamp01(cycle.Daylight) * duck : 0f;
        ambienceLevel = Mathf.MoveTowards(ambienceLevel, ambienceTarget, fadePerSecond * dt);
        Apply(ambienceSource, ambienceLevel);
    }

    private static void Apply(AudioSource source, float level)
    {
        if (source == null || source.clip == null) return;
        source.volume = level;
        if (level > 0.001f && !source.isPlaying) source.Play();
        else if (level <= 0.001f && source.isPlaying) source.Pause();
    }

    /// <summary>The warning is for Pigs that are alive and playing; not for the Wolf, the dead, or after the end.</summary>
    private static bool ShouldWarnLocalPlayer()
    {
        var nm = NetworkManager.Singleton;
        var player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        if (player == null || !player.TryGetComponent(out PlayerCharacter character) || !character.HasChosen) return false;
        if (player.TryGetComponent(out WolfController wolf) && wolf.IsActiveWolf) return false;
        if (player.TryGetComponent(out Health health) && !health.IsAlive) return false;
        var match = Object.FindAnyObjectByType<MatchState>();
        return match == null || !match.IsOver;
    }
}
