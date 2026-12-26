using UnityEngine;

/// <summary>Player preferences saved on this PC (Options menu): master volume and mouse sensitivity. No static state: it only reads and writes PlayerPrefs.</summary>
public static class GameSettings
{
    private const string MouseKey = "Piggy.MouseSensitivity", VolumeKey = "Piggy.MasterVolume";
    public const float MouseMin = 0.2f, MouseMax = 3f;

    /// <summary>Multiplier on the look speed of both the Pig and the Wolf (1 = the original feel).</summary>
    public static float MouseSensitivity => Mathf.Clamp(PlayerPrefs.GetFloat(MouseKey, 1f), MouseMin, MouseMax);
    public static void SetMouseSensitivity(float value) { PlayerPrefs.SetFloat(MouseKey, Mathf.Clamp(value, MouseMin, MouseMax)); }

    public static float MasterVolume => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
    public static void SetMasterVolume(float value) { value = Mathf.Clamp01(value); PlayerPrefs.SetFloat(VolumeKey, value); AudioListener.volume = value; }
    /// <summary>Applies the saved volume (call once when the game starts).</summary>
    public static void ApplySaved() { AudioListener.volume = MasterVolume; }
}
