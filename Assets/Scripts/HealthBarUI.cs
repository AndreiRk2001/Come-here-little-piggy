using UnityEngine;

/// <summary>
/// Draws the local player's health bar in the bottom-right corner (IMGUI, like the rest of the project's UI).
/// Only the owner of this player draws it, so each client sees their own bar and no one else's.
/// Display only: it reads Health and never changes it.
/// </summary>
[RequireComponent(typeof(Health))]
public class HealthBarUI : MonoBehaviour
{
    [SerializeField] private float barWidth = 280f;
    [SerializeField] private float barHeight = 28f;
    [SerializeField] private float margin = 24f;

    // Bright red for the HP you have; darker red at ~60% opacity for the HP you lost.
    private static readonly Color CurrentColor = new Color(1f, 0.1f, 0.1f, 1f);
    private static readonly Color LostColor = new Color(0.45f, 0f, 0f, 0.6f);

    private Health health;
    private PlayerCharacter character;
    private GUIStyle labelStyle;

    private void Awake()
    {
        health = GetComponent<Health>();
        character = GetComponent<PlayerCharacter>();
    }

    private void OnGUI()
    {
        if (health == null || !health.IsSpawned || !health.IsOwner) return;
        if (character != null && !character.HasChosen) return; // hidden on the character-selection screen

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 2f);
        float w = barWidth * scale, h = barHeight * scale, m = margin * scale;
        var bar = new Rect(Screen.width - w - m, Screen.height - h - m, w, h);

        float fraction = health.Max > 0 ? Mathf.Clamp01(health.Current / (float)health.Max) : 0f;

        // Lost HP: the whole bar in dark, translucent red...
        GUI.color = LostColor;
        GUI.DrawTexture(bar, Texture2D.whiteTexture);

        // ...with the current HP drawn over it from the left in bright red.
        GUI.color = CurrentColor;
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * fraction, bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        if (labelStyle == null)
            labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        labelStyle.fontSize = Mathf.RoundToInt(16f * scale);
        labelStyle.normal.textColor = Color.white;
        GUI.Label(bar, health.Current + " / " + health.Max, labelStyle);
    }
}
