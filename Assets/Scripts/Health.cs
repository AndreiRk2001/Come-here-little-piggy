using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>Why a player died. Server-written with the death and replicated, so every peer shows the right message.</summary>
public enum DeathCause : byte { None = 0, Wolf = 1, Hunger = 2, Stones = 3 }

/// <summary>
/// Network-synchronised hit points for a player. The server is the only writer (damage can only be
/// applied on the server); every client reads the replicated value. It knows nothing about attacks or
/// UI: abilities call TakeDamage() on the server, and HealthBarUI just displays Current/Max.
/// It also remembers WHY the player died (DeathCause), so the death screen can say so.
/// </summary>
public class Health : NetworkBehaviour
{
    [SerializeField] private int maxHealth = 100;

    // Server writes, everyone reads. 100 matches the default maxHealth so clients never see 0 before the first sync.
    private readonly NetworkVariable<int> current = new NetworkVariable<int>(100);
    // Written by the server in the same step that brings health to 0 (so it is always in place when death is seen).
    private readonly NetworkVariable<byte> deathCause = new NetworkVariable<byte>((byte)DeathCause.None);

    public int Current => current.Value;
    public int Max => maxHealth;
    public bool IsAlive => current.Value > 0;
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

    /// <summary>Server only. Brings a dead player back with full health. No invulnerability is granted.</summary>
    public void ServerRevive()
    {
        if (!IsServer || !IsSpawned) return;
        deathCause.Value = (byte)DeathCause.None;
        current.Value = maxHealth;
    }

    /// <summary>Server only. Removes hit points (never below 0). Returns the damage actually applied.</summary>
    public int TakeDamage(int amount, DeathCause cause = DeathCause.Wolf)
    {
        if (!IsServer || !IsSpawned || amount <= 0) return 0;

        int before = current.Value;
        int after = Mathf.Max(0, before - amount);
        if (before > 0 && after <= 0) { deathCause.Value = (byte)cause; fallStyle.Value = (byte)UnityEngine.Random.Range(0, 3); }   // set first, so the death is never seen without its cause
        current.Value = after;
        return before - after;
    }

    /// <summary>Server only. Kills a living player outright (starvation).</summary>
    public void ServerKill(DeathCause cause)
    {
        if (!IsServer || !IsSpawned || current.Value <= 0) return;
        deathCause.Value = (byte)cause;
        fallStyle.Value = (byte)UnityEngine.Random.Range(0, 3);
        current.Value = 0;
    }
}
