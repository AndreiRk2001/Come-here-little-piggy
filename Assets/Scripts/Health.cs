using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Why a player died. Server-written with the death and replicated, so every peer shows the right message.</summary>
public enum DeathCause : byte { None = 0, Wolf = 1, Hunger = 2, Stones = 3, Cold = 4, Trap = 5, Scald = 6, Bled = 7 }

/// <summary>
/// Network-synchronised hit points for a player. The server is the only writer (damage can only be
/// applied on the server); every client reads the replicated value. It knows nothing about attacks or
/// UI: abilities call TakeDamage() on the server, and HealthBarUI just displays Current/Max.
/// It also remembers WHY the player died (DeathCause), so the death screen can say so.
/// </summary>
public class Health : NetworkBehaviour
{
    [SerializeField] private int maxHealth = 100;
    [Tooltip("The Wolf has this many hit points instead (150 since the Pigs can throw boiling water). PROVISIONAL.")]
    [SerializeField] private int wolfMaxHealth = 150;

    // Server writes, everyone reads. 100 matches the default maxHealth so clients never see 0 before the first sync.
    private readonly NetworkVariable<int> current = new NetworkVariable<int>(100);
    // Written by the server in the same step that brings health to 0 (so it is always in place when death is seen).
    private readonly NetworkVariable<byte> deathCause = new NetworkVariable<byte>((byte)DeathCause.None);

    public int Current => current.Value;
    private readonly NetworkVariable<int> extraMax = new NetworkVariable<int>(0);   // the MORE HP skill
    public int Max => maxHealth + extraMax.Value;
    /// <summary>Server only. Raises the maximum and gives the same amount of health at once.</summary>
    public void ServerRaiseMax(int amount) { if (!IsServer || !IsSpawned || amount <= 0) return; extraMax.Value += amount; ServerHeal(amount); }
    /// <summary>Server only, when a character is chosen: the Wolf has more health than a Pig.</summary>
    public void ServerSetRole(bool wolf) { if (!IsServer || !IsSpawned) return; extraMax.Value = wolf ? Mathf.Max(0, wolfMaxHealth - maxHealth) : 0; current.Value = Max; }
    private readonly NetworkVariable<bool> down = new NetworkVariable<bool>(false);
    /// <summary>A Pig at 0 HP that the Wolf knocked down: it lies there, but it is not dead (PigDown).</summary>
    public bool IsDown => current.Value <= 0 && down.Value;
    public bool IsAlive => current.Value > 0;
    /// <summary>Server only: a Pig that was down is on its feet again.</summary>
    public void ServerRise(int hp) { if (!IsServer || !IsSpawned || !IsDown) return; down.Value = false; deathCause.Value = (byte)DeathCause.None; current.Value = Mathf.Clamp(hp, 1, Max); }
    /// <summary>Server only: a Pig that was down is really dead now.</summary>
    public void ServerDieDown(DeathCause cause) { if (!IsServer || !IsSpawned || !IsDown) return; deathCause.Value = (byte)cause; down.Value = false; }
    private bool FallsDown(DeathCause cause) => cause == DeathCause.Wolf && TryGetComponent(out FirstPersonController pig) && pig.enabled;
    public DeathCause Cause => (DeathCause)deathCause.Value;

    // How the body falls over (0 = on its back, 1 = onto its left side, 2 = onto its right side). Chosen by the server at the
    // moment of death and replicated, so every player sees the body fall the same way.
    private readonly NetworkVariable<byte> fallStyle = new NetworkVariable<byte>(0);
    public int FallStyle => fallStyle.Value;

    /// <summary>Raised on every copy when the value changes: (previous, current).</summary>
    public event Action<int, int> Changed;

    public override void OnNetworkSpawn()
    {
        current.OnValueChanged += OnCurrentChanged;

        // Every player starts at full health.
        if (IsServer)
            current.Value = maxHealth;
    }

    public override void OnNetworkDespawn()
    {
        current.OnValueChanged -= OnCurrentChanged;
    }

    private void OnCurrentChanged(int previous, int now) => Changed?.Invoke(previous, now);

    // ---- healing (server): instant, or spread over time (a healing flower: 10 HP at 1 HP per second)
    private readonly NetworkVariable<int> healLeft = new NetworkVariable<int>(0);
    private float healCarry, healPerSecond = 1f;
    /// <summary>Hit points that are still to be healed over time (shown in the buffs panel).</summary>
    public int HealLeft => healLeft.Value;

    /// <summary>Server only. Heals at once (never above the maximum). Returns what was really healed.</summary>
    public int ServerHeal(int amount)
    {
        if (!IsServer || !IsSpawned || amount <= 0 || current.Value <= 0) return 0;
        int before = current.Value; current.Value = Mathf.Min(Max, before + amount); return current.Value - before;
    }

    /// <summary>Server only. Adds "total" hit points to heal, "perSecond" of them every second.</summary>
    public void ServerHealOverTime(int total, float perSecond)
    {
        if (!IsServer || !IsSpawned || total <= 0 || current.Value <= 0) return;
        healLeft.Value += total; healPerSecond = Mathf.Max(0.1f, perSecond);
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned || healLeft.Value <= 0) return;
        if (current.Value <= 0) { healLeft.Value = 0; return; }
        if (current.Value >= Max) return;   // already full: the rest waits
        healCarry += healPerSecond * Time.deltaTime;
        int whole = Mathf.Min(Mathf.FloorToInt(healCarry), healLeft.Value);
        if (whole <= 0) return;
        healCarry -= whole; healLeft.Value -= whole;
        current.Value = Mathf.Min(Max, current.Value + whole);
    }

    /// <summary>Server only. Brings a dead player back with full health. No invulnerability is granted.</summary>
    public void ServerRevive()
    {
        if (!IsServer || !IsSpawned) return;
        deathCause.Value = (byte)DeathCause.None;
        current.Value = Max;
        healLeft.Value = 0; healCarry = 0f;
    }

    /// <summary>Server only. Removes hit points (never below 0). Returns the damage actually applied.</summary>
    public int TakeDamage(int amount, DeathCause cause = DeathCause.Wolf)
    {
        if (!IsServer || !IsSpawned || amount <= 0) return 0;

        int before = current.Value;
        int after = Mathf.Max(0, before - amount);
        if (before > 0 && after <= 0) { down.Value = FallsDown(cause); deathCause.Value = (byte)cause; fallStyle.Value = (byte)UnityEngine.Random.Range(0, 3); }   // set first, so the death is never seen without its cause
        current.Value = after;
        return before - after;
    }

    /// <summary>Server only. Kills a living player outright (starvation).</summary>
    public void ServerKill(DeathCause cause)
    {
        if (!IsServer || !IsSpawned || current.Value <= 0) return;
        down.Value = false; deathCause.Value = (byte)cause;
        fallStyle.Value = (byte)UnityEngine.Random.Range(0, 3);
        current.Value = 0;
    }
}
