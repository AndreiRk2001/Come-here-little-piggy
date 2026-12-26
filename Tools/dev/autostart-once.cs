// Lets the next 3 minutes of Play Mode start the network by themselves (the editor hosts, the clones join), without changing the
// "Piggy > Auto-start network in Editor" setting. Used by start-test.ps1; normally Play shows the main menu.
UnityEditor.EditorPrefs.SetString("Piggy.AutoStartUntil", System.DateTime.UtcNow.AddMinutes(3).Ticks.ToString());
return "auto-start allowed for 3 minutes";
