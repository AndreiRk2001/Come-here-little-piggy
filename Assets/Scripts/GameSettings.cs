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
    // ---- the window: resolution and full screen / windowed (chosen in Options > General, saved on this PC)
    private const string ResWKey = "Piggy.ResW", ResHKey = "Piggy.ResH", FullKey = "Piggy.Fullscreen";
    public static bool Fullscreen => PlayerPrefs.GetInt(FullKey, 1) == 1;
    public static bool HasSavedResolution => PlayerPrefs.HasKey(ResWKey) && PlayerPrefs.HasKey(ResHKey);
    public static int SavedWidth => PlayerPrefs.GetInt(ResWKey, Screen.width);
    public static int SavedHeight => PlayerPrefs.GetInt(ResHKey, Screen.height);

    /// <summary>Saves and applies a window size. In the Editor only the saving happens (the Game view is not a real window).</summary>
    public static void SetDisplay(int width, int height, bool fullscreen)
    {
        PlayerPrefs.SetInt(ResWKey, width); PlayerPrefs.SetInt(ResHKey, height); PlayerPrefs.SetInt(FullKey, fullscreen ? 1 : 0); PlayerPrefs.Save();
        if (!Application.isEditor) Screen.SetResolution(width, height, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }

    /// <summary>Applies the saved volume and window (call once when the game starts).</summary>
    public static void ApplySaved()
    {
        AudioListener.volume = MasterVolume;
        if (HasSavedResolution && !Application.isEditor) Screen.SetResolution(SavedWidth, SavedHeight, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }
}
