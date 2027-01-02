using UnityEngine;

/// <summary>
/// Draws the full-screen effects (a Pig's dark night edges, the frost of a freezing night) BEHIND the HUD. They need a component of their own: IMGUI sorts whole
/// components by GUI.depth, and it must be set on every event, so an effect drawn from a script that also draws text would cover the health bar.
/// </summary>
public class ScreenOverlay : MonoBehaviour
{
    private DayNightCycle cycle; private GreatFire fire;
    private void Awake() { cycle = GetComponent<DayNightCycle>(); fire = GetComponent<GreatFire>(); }
    private void OnGUI()
    {
        GUI.depth = 60;
        if (Event.current.type != EventType.Repaint) return;
        if (cycle != null) cycle.DrawPigNightVignette();
        if (fire != null) fire.DrawFrost();
    }
}
