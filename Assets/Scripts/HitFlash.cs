using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Turns a Pig completely white for a moment whenever it loses health, whatever the damage source.
///
/// Why this is multiplayer-correct without any extra messages: health is a server-written NetworkVariable, so the
/// server changing it (only when damage is really applied) is replicated to every client, and each copy of the
/// player (own screen and everyone else's) sees the same decrease and runs the same flash. Missed attacks and
/// rejected damage never change health, so they never flash.
///
/// How it avoids conflicts: there is no coroutine. A single "flash until" time is pushed forward by every hit and
/// one Update() restores the materials once that time has passed, so overlapping hits cannot leave the Pig white or
/// restore it early. The original materials are only swapped out (never edited) and are put back afterwards.
/// </summary>
[RequireComponent(typeof(Health))]
public class HitFlash : NetworkBehaviour
{
    [Tooltip("How long the Pig stays white after the LAST hit.")]
    [SerializeField] private float flashSeconds = 0.2f;

    private Health health;
    private WolfController wolf;
    private Material whiteMaterial;

    private Renderer[] flashed = new Renderer[0];
    private Material[][] originals = new Material[0][];
    private float flashUntil;
    private bool flashing;

    public bool IsFlashing => flashing;

    private void Awake()
    {
        health = GetComponent<Health>();
        wolf = GetComponent<WolfController>();
    }

    public override void OnNetworkSpawn() => health.Changed += OnHealthChanged;

    public override void OnNetworkDespawn()
    {
        health.Changed -= OnHealthChanged;
        Restore();
    }

    public override void OnDestroy()
    {
        Restore();
        if (whiteMaterial != null) Destroy(whiteMaterial);
        base.OnDestroy(); // NetworkBehaviour's own cleanup must still run
    }

    private void OnHealthChanged(int previous, int now)
    {
        if (now >= previous) return;                       // only real damage: not the starting value, not healing
        if (previous - now < 5) return;                    // a slow drain (starving) does not flash white all the time
        if (wolf != null && wolf.enabled) return;          // Pigs only
        Flash();
    }

    private void Flash()
    {
        if (!flashing) BeginFlash();
        flashUntil = Time.time + flashSeconds;             // a new hit restarts the timer; it never shortens it
    }

    private void BeginFlash()
    {
        if (whiteMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            whiteMaterial = new Material(shader) { name = "HitFlashWhite", hideFlags = HideFlags.DontSave };
            whiteMaterial.SetColor("_BaseColor", new Color(0.6f, 0.6f, 0.63f));
        }

        // Every visible renderer of this player (the body; the first-person camera has none).
        var all = GetComponentsInChildren<Renderer>(false);
        var list = new System.Collections.Generic.List<Renderer>();
        foreach (var r in all) if (r.enabled && r.gameObject.activeInHierarchy && r.sharedMaterials.Length > 0) list.Add(r);

        flashed = list.ToArray();
        originals = new Material[flashed.Length][];
        for (int i = 0; i < flashed.Length; i++)
        {
            originals[i] = flashed[i].sharedMaterials;       // remember the real materials
            var white = new Material[originals[i].Length];
            for (int m = 0; m < white.Length; m++) white[m] = whiteMaterial;
            flashed[i].sharedMaterials = white;              // swap, never edit the originals
        }
        flashing = true;
    }

    private void Update()
    {
        if (flashing && Time.time >= flashUntil) Restore();
    }

    private void Restore()
    {
        if (!flashing) return;
        for (int i = 0; i < flashed.Length; i++)
        {
            if (flashed[i] == null) continue;
            // If something else changed the materials meanwhile (e.g. the character was re-skinned), keep its choice.
            var current = flashed[i].sharedMaterials;
            bool stillWhite = current.Length > 0 && current[0] == whiteMaterial;
            if (stillWhite) flashed[i].sharedMaterials = originals[i];
        }
        flashed = new Renderer[0];
        originals = new Material[0][];
        flashing = false;
    }
}
