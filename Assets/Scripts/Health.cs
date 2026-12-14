using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Network-synchronised hit points for a player. The server is the only writer (damage can only be
/// applied on the server); every client reads the replicated value. It knows nothing about attacks or
/// UI: abilities call TakeDamage() on the server, and HealthBarUI just displays Current/Max.
/// </summary>
public class Health : NetworkBehaviour
{
    [SerializeField] private int maxHealth = 100;

    // Server writes, everyone reads. 100 matches the default maxHealth so clients never see 0 before the first sync.
    private readonly NetworkVariable<int> current = new NetworkVariable<int>(100);

    public int Current => current.Value;
    public int Max => maxHealth;
    public bool IsAlive => current.Value > 0;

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
        current.Value = maxHealth;
    }

    /// <summary>Server only. Removes hit points (never below 0). Returns the damage actually applied.</summary>
    public int TakeDamage(int amount)
    {
        if (!IsServer || !IsSpawned || amount <= 0) return 0;

        int before = current.Value;
        current.Value = Mathf.Max(0, before - amount);
        return before - current.Value;
    }
}
