using UnityEditor;

/// <summary>Editor menu: switch the automatic start of the network session (main Editor hosts, Play Mode clones join) on or off.
/// Off = the real menu is shown, so "Host online" / "Join online" (Unity Relay) can be tested, also between Editor instances.</summary>
public static class PiggyTools
{
    private const string Key = "Piggy.AutoStartNetwork";
    private const string MenuPath = "Piggy/Auto-start network in Editor";

    [MenuItem(MenuPath)]
    private static void Toggle() => EditorPrefs.SetBool(Key, !EditorPrefs.GetBool(Key, true));

    [MenuItem(MenuPath, true)]
    private static bool ToggleValidate() { Menu.SetChecked(MenuPath, EditorPrefs.GetBool(Key, true)); return true; }
}
