using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Hunger for every player, one component with two faces:
///  - WOLF: exactly 3 separate segments. At the end of each night the Wolf loses 1 segment unless it ate a Pig
///    during that night; eating (killing) a Pig gives back exactly 1 (never above 3). At 0 it starves.
///  - PIG: one continuous bar (0 .. pigMaxHunger). It only goes down at pigDepletionPerSecond, which is NOT defined
///    by the design yet, so it defaults to 0 (hunger never falls). At 0 the Pig starves.
/// Squirrels / animals do not exist here: nothing but eating a Pig restores the Wolf's hunger.
///
/// The server is the only writer. Both values are replicated; the bars are drawn by HealthBarUI.
/// </summary>
public class Hunger : NetworkBehaviour
{
    public const int WolfSegments = 3;

    [Header("Pig (continuous)")]
    [SerializeField] private float pigMaxHunger = 100f;
    [Tooltip("Hunger lost per second by a Pig. 100 / 750 s: a full bar is empty halfway through the second day (300 s day + 300 s night + 150 s). 0 = Pigs never get hungry.")]
    [SerializeField] private float pigDepletionPerSecond = 100f / 750f;
    [Tooltip("How much of the bar one apple fills (percent of the maximum).")]
    [SerializeField, Range(0f, 100f)] private float appleFillPercent = 25f;
    [Tooltip("With the bar empty a Pig loses this much health per second (100 HP in 30 s by default).")]
    [SerializeField] private float starvationDamagePerSecond = 100f / 30f;

    private readonly NetworkVariable<int> wolfSegments = new NetworkVariable<int>(WolfSegments);
    private readonly NetworkVariable<float> pigHunger = new NetworkVariable<float>(100f);

    private Health health;
    private WolfController wolf;
    private PlayerCharacter character;
    private bool ateThisNight;

    public int Segments => wolfSegments.Value;
    public float PigValue => pigHunger.Value;
    public float PigMax => pigMaxHunger;
    public float PigFraction => pigMaxHunger > 0f ? Mathf.Clamp01(pigHunger.Value / pigMaxHunger) : 0f;
    public bool AteThisNight => ateThisNight;

    /// <summary>True while this player is the Wolf. Same answer on every peer.</summary>
    public bool IsWolf => wolf != null && wolf.IsActiveWolf;
    private DayNightCycle cycle;
    private bool Started { get { if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>(); return cycle == null || cycle.MatchStarted; } }
    private bool InPlay => character != null && character.HasChosen && health != null && health.IsAlive && Started;   // the stomach starts to empty with the match

    private void Awake()
    {
        health = GetComponent<Health>();
        wolf = GetComponent<WolfController>();
        character = GetComponent<PlayerCharacter>();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer) { wolfSegments.Value = WolfSegments; pigHunger.Value = pigMaxHunger; }
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned) return;
        if (IsWolf || !InPlay) return;

        if (pigHunger.Value > 0f && pigDepletionPerSecond > 0f)
            pigHunger.Value = Mathf.Max(0f, pigHunger.Value - pigDepletionPerSecond * (TryGetComponent(out FirstPersonController slowPig) && slowPig.HasPerk(FirstPersonController.PerkSlowHunger) ? 0.85f : 1f) * Time.deltaTime);

        // An empty stomach is not instant death: health drains steadily until the Pig eats (or dies of hunger).
        if (pigHunger.Value <= 0f && starvationDamagePerSecond > 0f)
        {
            starveCarry += starvationDamagePerSecond * Time.deltaTime;
            int whole = Mathf.FloorToInt(starveCarry);
            if (whole > 0) { starveCarry -= whole; health.TakeDamage(whole, DeathCause.Hunger); }
        }
        else starveCarry = 0f;
    }

    private float starveCarry;

    /// <summary>A Pig ate an apple: the bar fills by appleFillPercent (never above the maximum). Health stops draining at once.</summary>
    public void ServerFeedPig()
    {
        if (!IsServer || IsWolf) return;
        pigHunger.Value = Mathf.Min(pigMaxHunger, pigHunger.Value + pigMaxHunger * appleFillPercent * 0.01f);
    }

    // ------------------------------------------------------------------ server API

    /// <summary>The Wolf ate a Pig: exactly one segment back (up to 3).</summary>
    public void ServerFeedWolf()
    {
        if (!IsServer || !IsWolf) return;
        ateThisNight = true;
        wolfSegments.Value = Mathf.Min(WolfSegments, wolfSegments.Value + 1);
    }

    public void ServerNightStarted() { if (IsServer) ateThisNight = false; }

    /// <summary>The night is over: a Wolf that has not eaten a Pig since it began loses a segment.</summary>
    public void ServerNightEnded()
    {
        if (!IsServer || !IsWolf || !InPlay) return;
        if (!ateThisNight)
        {
            wolfSegments.Value = Mathf.Max(0, wolfSegments.Value - 1);
            if (wolfSegments.Value <= 0) health.ServerKill(DeathCause.Hunger);
        }
        ateThisNight = false;
    }

    /// <summary>Back to a full stomach (part of the revive's fresh start).</summary>
    public void ServerResetFull()
    {
        if (!IsServer) return;
        wolfSegments.Value = WolfSegments;
        pigHunger.Value = pigMaxHunger;
        ateThisNight = false;
    }
}
