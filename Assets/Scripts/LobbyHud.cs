using UnityEngine;

/// <summary>
/// "The match has not started yet": the lobby is still waiting. The game HUD (hotbar, bars, buffs, resources, prompts) is hidden then and
/// only appears when the match starts. DayNightCycle writes the flag; the HUD scripts only read it. It is a shader global instead of a
/// static field because domain reload is off in this project.
/// </summary>
public static class LobbyHud
{
    public static bool Waiting => Shader.GetGlobalFloat("_LobbyWaiting") > 0.5f;
    public static void Set(bool waiting) { Shader.SetGlobalFloat("_LobbyWaiting", waiting ? 1f : 0f); }
}
