using UnityEngine;

/// <summary>
/// Draws the local player's status bars in the bottom-right corner (IMGUI, like the rest of the project's UI),
/// stacked from the bottom: Health (red), Hunger above it, and for a Pig the Apple buff above the Hunger bar.
///  - Wolf hunger: 3 separate orange segments.
///  - Pig hunger: one continuous bar (golden green, clearly not the red of Health).
///  - Apple buff: a thin horizontal bar that empties from the left towards the right.
/// Only the owner of this player draws them, so each client sees their own bars and no one else's.
/// Display only: it reads Health / Hunger / AppleBuff and never changes them.
/// </summary>
[RequireComponent(typeof(Health))]
public class HealthBarUI : MonoBehaviour
{
    [SerializeField] private float barWidth = 280f;
    [SerializeField] private float barHeight = 28f;
    [SerializeField] private float margin = 24f;
    [SerializeField] private float hungerHeight = 22f;
    [SerializeField] private float buffHeight = 12f;
    [SerializeField] private float barGap = 6f;

    // Bright red for the HP you have; darker red at ~60% opacity for the HP you lost.
    private static readonly Color CurrentColor = new Color(1f, 0.1f, 0.1f, 1f);
    private static readonly Color LostColor = new Color(0.45f, 0f, 0f, 0.6f);
    private static readonly Color WolfHungerColor = new Color(1f, 0.55f, 0.05f, 1f);
    private static readonly Color WolfHungerEmpty = new Color(0.35f, 0.17f, 0f, 0.6f);
    private static readonly Color PigHungerColor = new Color(0.78f, 0.86f, 0.2f, 1f);
    private static readonly Color PigHungerEmpty = new Color(0.25f, 0.28f, 0.05f, 0.6f);
    private static readonly Color BuffColor = new Color(0.55f, 0.8f, 1f, 1f);
    private static readonly Color BuffEmpty = new Color(0.1f, 0.2f, 0.3f, 0.6f);

    private Health health;
    private PlayerCharacter character;
    private Hunger hunger;
    private AppleBuff buff;
    private GUIStyle labelStyle;

    private void Awake()
    {
        health = GetComponent<Health>();
        character = GetComponent<PlayerCharacter>();
        hunger = GetComponent<Hunger>();
        buff = GetComponent<AppleBuff>();
    }

    private void OnGUI()
    {
        if (health == null || !health.IsSpawned || !health.IsOwner) return;
        if (character != null && !character.HasChosen) return; // hidden on the character-selection screen

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 2f);
        float w = barWidth * scale, h = barHeight * scale, m = margin * scale, gap = barGap * scale;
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

        float top = bar.y;

        // ---- Hunger, directly above Health
        if (hunger != null && hunger.IsSpawned)
        {
            var hungerBar = new Rect(bar.x, top - gap - hungerHeight * scale, w, hungerHeight * scale);
            top = hungerBar.y;
            if (hunger.IsWolf) DrawSegments(hungerBar, hunger.Segments, Hunger.WolfSegments, scale);
            else DrawContinuous(hungerBar, hunger.PigFraction);
        }

        // ---- Apple buff, directly above Hunger (Pigs only; only while it is running)
        if (buff != null && buff.IsSpawned && buff.IsActive && (hunger == null || !hunger.IsWolf))
        {
            var buffBar = new Rect(bar.x, top - gap - buffHeight * scale, w, buffHeight * scale);
            GUI.color = BuffEmpty;
            GUI.DrawTexture(buffBar, Texture2D.whiteTexture);
            // It empties from the left towards the right: what is left stays at the right-hand end.
            float f = buff.Fraction;
            GUI.color = BuffColor;
            GUI.DrawTexture(new Rect(buffBar.xMax - buffBar.width * f, buffBar.y, buffBar.width * f, buffBar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }

    private static void DrawContinuous(Rect bar, float fraction)
    {
        GUI.color = PigHungerEmpty;
        GUI.DrawTexture(bar, Texture2D.whiteTexture);
        GUI.color = PigHungerColor;
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(fraction), bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private static void DrawSegments(Rect bar, int filled, int count, float scale)
    {
        float gap = 6f * scale;
        float segW = (bar.width - gap * (count - 1)) / count;
        for (int i = 0; i < count; i++)
        {
            var r = new Rect(bar.x + i * (segW + gap), bar.y, segW, bar.height);
            GUI.color = i < filled ? WolfHungerColor : WolfHungerEmpty;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
    }
}
