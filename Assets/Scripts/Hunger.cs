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
    [Tooltip("UNDEFINED IN THE DESIGN. Hunger lost per second by a Pig. 0 = Pigs never get hungry. Set this once the rate is decided.")]
    [SerializeField] private float pigDepletionPerSecond = 0f;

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
    private bool InPlay => character != null && character.HasChosen && health != null && health.IsAlive;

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
        if (IsWolf || !InPlay || pigDepletionPerSecond <= 0f) return;

        float next = Mathf.Max(0f, pigHunger.Value - pigDepletionPerSecond * Time.deltaTime);
        pigHunger.Value = next;
        if (next <= 0f) health.ServerKill(DeathCause.Hunger);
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
