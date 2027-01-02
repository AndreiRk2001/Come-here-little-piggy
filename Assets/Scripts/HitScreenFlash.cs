using UnityEngine;

/// <summary>
/// What the player who was HIT sees and feels on their own screen (the body is invisible to its owner, so the white body flash is no help to them):
/// the edges of the screen flash red and fade out, and the camera shakes for a moment. Local only, nothing is networked: it follows the synced health.
/// A small hit (under minDamage, e.g. one tick of the blow or starving) does nothing, like the white body flash. Added in code to the player the owner plays
/// (see PlayerCharacter), so no scene or prefab edit is needed.
/// </summary>
public class HitScreenFlash : MonoBehaviour
{
    [Tooltip("Hits smaller than this (HP) do not flash: a slow drain would flicker all the time.")]
    [SerializeField] private int minDamage = 5;
    [SerializeField] private float flashSeconds = 0.5f;
    [Tooltip("The full flash is for a hit of about this many HP (the Wolf\x27s slash is 25).")]
    [SerializeField] private float fullDamage = 25f;
    [Tooltip("Camera shake of a full hit: degrees (Pig) or metres (Wolf), and how long.")]
    [SerializeField] private float shakeDegrees = 2.2f, shakeMetres = 0.09f, shakeSeconds = 0.25f;

    private Health health; private PlayerCharacter character;
    private float flashUntil, strength;
    private Texture2D edgeTexture;

    private void Awake() { health = GetComponent<Health>(); character = GetComponent<PlayerCharacter>(); }

    private void OnEnable() { if (health != null) health.Changed += OnHealthChanged; }
    private void OnDisable() { if (health != null) health.Changed -= OnHealthChanged; }
    private void OnDestroy() { if (edgeTexture != null) Destroy(edgeTexture); }

    private void OnHealthChanged(int previous, int now)
    {
        if (character == null || !character.IsOwner || now >= previous || previous - now < minDamage) return;
        strength = Mathf.Clamp(Mathf.Max(strength * Mathf.Clamp01((flashUntil - Time.time) / flashSeconds), (previous - now) / fullDamage), 0.4f, 1f);
        flashUntil = Time.time + flashSeconds;
        if (TryGetComponent(out FirstPersonController pig) && pig.enabled) pig.HitShake(shakeDegrees * strength, shakeSeconds);
        else if (TryGetComponent(out WolfController wolf) && wolf.enabled) wolf.Shake(shakeMetres * strength, shakeSeconds);
    }

    private void OnGUI()
    {
        GUI.depth = 40;   // behind the rest of the HUD (set on every event, or IMGUI ignores it)
        if (Time.time >= flashUntil) return;
        if (edgeTexture == null)
        {
            const int n = 128;
            edgeTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;
                edgeTexture.SetPixel(x, y, new Color(0.85f, 0.04f, 0.04f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, r))));
            }
            edgeTexture.Apply();
        }
        float fade = Mathf.Clamp01((flashUntil - Time.time) / flashSeconds);
        var previousColor = GUI.color; var previousDepth = GUI.depth;
        GUI.depth = 40;   // behind the rest of the HUD
        GUI.color = new Color(1f, 1f, 1f, fade * strength);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), edgeTexture, ScaleMode.StretchToFill, true);
        GUI.color = previousColor; GUI.depth = previousDepth;
    }
}
