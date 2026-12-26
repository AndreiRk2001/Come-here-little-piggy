using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Apple buff (10% faster wood gathering). There is only ever ONE of it per player: eating an apple while it runs
/// simply sets the end time to "now + duration" again, it never adds time and never stacks.
///
/// The server writes one end time on the network clock; every peer works out the time left from that same clock, so
/// there is no countdown to keep in sync and nothing to clean up when it runs out: once the time has passed, Remaining
/// is 0 and IsActive is false everywhere. The gathering durations themselves are never edited (ResourceField picks the
/// buffed value only while IsActive), so nothing needs restoring.
/// </summary>
public class AppleBuff : NetworkBehaviour
{
    [Tooltip("How long the buff lasts, counted from the last apple eaten.")]
    [SerializeField] private float buffSeconds = 15f;

    // Server writes (0 = no buff), everyone reads. NetworkManager.ServerTime seconds.
    private readonly NetworkVariable<double> endTime = new NetworkVariable<double>(0d);

    public float BuffSeconds => buffSeconds;

    public float Remaining
    {
        get
        {
            if (!IsSpawned || endTime.Value <= 0d || NetworkManager == null) return 0f;
            return Mathf.Clamp((float)(endTime.Value - NetworkManager.ServerTime.Time), 0f, buffSeconds);
        }
    }

    public bool IsActive => Remaining > 0f;
    public float Fraction => buffSeconds > 0f ? Remaining / buffSeconds : 0f;

    /// <summary>Server only. Starts the buff, or refreshes it to the full duration if it is already running.</summary>
    public void ServerApply()
    {
        if (!IsServer || !IsSpawned) return;
        endTime.Value = NetworkManager.ServerTime.Time + buffSeconds;
    }

    public void ServerClear()
    {
        if (IsServer && IsSpawned) endTime.Value = 0d;
    }
}
