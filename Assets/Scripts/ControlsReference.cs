using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The single place that says which controls exist, for the help panel. Keys that are configurable on a component
/// (build keys, the destroy key, the Creative key) are READ from that component, so if someone rebinds them in the
/// Inspector the panel follows. Fixed keys live here, next to each other, so they are easy to keep up to date.
/// Only controls that are really implemented are listed. No static state: it is just a function of the player.
/// </summary>
public static class ControlsReference
{
    public struct Entry
    {
        public string keys;
        public string action;
        public Entry(string keys, string action) { this.keys = keys; this.action = action; }
    }

    public struct Section
    {
        public string title;
        public List<Entry> entries;
        public Section(string title) { this.title = title; entries = new List<Entry>(); }
    }

    public static string KeyName(Key key)
    {
        switch (key)
        {
            case Key.LeftShift: return "Shift";
            case Key.LeftCtrl: return "Ctrl";
            case Key.Escape: return "Esc";
            default: return key.ToString();
        }
    }

    /// <summary>The controls this player can use right now (depends on being a Pig or the Wolf).</summary>
    public static List<Section> For(GameObject player)
    {
        bool wolf = player.TryGetComponent(out WolfController wc) && wc.IsActiveWolf;
        var sections = new List<Section>();

        var general = new Section("MOVEMENT");
        general.entries.Add(new Entry("W A S D", "Move"));
        general.entries.Add(new Entry("Mouse", "Look around"));
        general.entries.Add(new Entry("Space", "Jump"));
        general.entries.Add(new Entry("V", "Show / hide the buffs panel (also the BUFFS button)"));
        general.entries.Add(new Entry("Shift", "Sprint (hold)"));
        general.entries.Add(new Entry("Ctrl / C", "Crouch (hold)"));
        general.entries.Add(new Entry("Esc", "Free the mouse / pause menu"));
        sections.Add(general);

        if (wolf)
        {
            var combat = new Section("WOLF");
            combat.entries.Add(new Entry("1 / 2 / mouse wheel", "Choose the slot: 1 = SLASH, 2 = BLOW (not made yet)"));
            combat.entries.Add(new Entry("Left mouse", "Claw attack, where you look (with SLASH selected)"));
            combat.entries.Add(new Entry("F3", "Show / hide the claw hitboxes (testing)"));
            sections.Add(combat);
        }
        else
        {
            var interact = new Section("INTERACT");
            interact.entries.Add(new Entry("E (hold)", "Gather a resource / eat a fallen apple or a healing flower"));
            if (player.TryGetComponent(out PlayerInteractor interactor))
            {
                interact.entries.Add(new Entry("1 / 2 / 3 / mouse wheel", "Choose the slot: 1 = BUILD, 2 = DEMOLISH, 3 = STONES (not made yet)"));
                interact.entries.Add(new Entry("R (hold)", "Repair your damaged piece (half its cost), no tool needed"));
                interact.entries.Add(new Entry("Left mouse (hold, slot 2)", "Demolish your own piece or scenery, no refund"));
            }
            sections.Add(interact);

            if (player.TryGetComponent(out BuildSystem build))
            {
                var b = new Section("BUILDING");
                b.entries.Add(new Entry(KeyName(build.MenuKey), "Open / close the build menu"));
                b.entries.Add(new Entry("Left mouse", "Place the preview (green = allowed, red = not)"));
                b.entries.Add(new Entry(KeyName(build.RotateKey) + " / " + KeyName(build.RotateBackKey), "Rotate the piece"));
                b.entries.Add(new Entry(KeyName(build.SnapToggleKey), "Snapping on / off"));
                b.entries.Add(new Entry("Right mouse / Esc", "Cancel placing (nothing is spent)"));
                sections.Add(b);
            }
        }

        if (player.TryGetComponent(out Inventory inventory))
        {
            var testing = new Section("TESTING");
            testing.entries.Add(new Entry(KeyName(inventory.CreativeKey), "Creative Mode on / off (SKIP DAY / NIGHT)"));
            sections.Add(testing);
        }
        return sections;
    }
}
