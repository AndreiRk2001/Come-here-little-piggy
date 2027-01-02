using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The buffs panel above the hunger bar: a small "BUFFS ^" button, and under it (open by default, the player may close it) the list of
/// what is active on this player and where it comes from. Temporary buffs show a bar that runs down; permanent ones have no bar and say
/// what they do. A Pig sees the apple, the wolf fur, the pickaxe and a healing flower; the Wolf sees what its squirrels gave it.
/// Display only. No static state: the open/closed choice is kept in PlayerPrefs.
/// </summary>
public static class BuffsPanel
{
    private const string OpenKey = "Piggy.BuffsOpen";
    private struct Row { public string title, text, time; public float fraction; public Color colour; }   // fraction < 0: permanent (no bar)

    /// <summary>Room kept for the open list, in 1080p units (4 buffs; more only while more are shown): the thermometer stands above it and does not move when the list opens.</summary>
    public static float RoomAbove => Mathf.Max(4, lastRows) * 52f + 18f;
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] private static int lastRows;
    public static bool IsOpen => PlayerPrefs.GetInt(OpenKey, 1) == 1;
    public static void Toggle() { PlayerPrefs.SetInt(OpenKey, IsOpen ? 0 : 1); }

    private static string Percent(float v) => "+" + Mathf.RoundToInt(v * 100f) + "%";

    /// <summary>The great fire is out: a freezing night is coming or already here.</summary>
    private static void AddCold(List<Row> rows, Color colour, bool wolf)
    {
        var fire = Object.FindAnyObjectByType<GreatFire>(); if (fire == null || !fire.IsOut) return;
        rows.Add(new Row { title = "FREEZING NIGHT", text = wolf ? "The Pigs freeze away from a firepit" : "Stay near a lit firepit or lose health", fraction = -1f, colour = colour });
    }

    private static float PickaxeBonus() { var field = Object.FindAnyObjectByType<ResourceField>(); return field != null ? field.PickaxeStoneSpeed - 1f : 0f; }

    /// <summary>The old tree on the Wolf's island was hurt: both sides see what it means for wooden pieces (the Pigs only once the night has begun).</summary>
    private static void AddWood(List<Row> rows, Color colour, bool wolf)
    {
        var islands = Object.FindAnyObjectByType<IslandSystem>();
        if (islands == null || islands.WoodBonus < 0.005f || (!wolf && islands.WoodDamageMultiplier <= 1f)) return;
        rows.Add(new Row { title = "SUFFERING TREE", text = wolf ? Percent(islands.WoodBonus) + " damage to wood tonight" : "Wood takes " + Percent(islands.WoodBonus) + " damage tonight", fraction = -1f, colour = colour });
    }

    /// <summary>Draws the button with its right edge at "right" and its bottom at "bottom", and the list above it.</summary>
    public static void Draw(GameObject player, float right, float bottom, float scale)
    {
        var rows = new List<Row>();
        bool wolf = player.TryGetComponent(out WolfController wc) && wc.IsActiveWolf;
        var yellow = new Color(1f, 0.85f, 0.3f); var blue = new Color(0.55f, 0.8f, 1f); var green = new Color(0.5f, 0.9f, 0.5f);
        if (!wolf)
        {
            if (player.TryGetComponent(out AppleBuff apple) && apple.IsActive)
                rows.Add(new Row { title = "APPLE", text = "10% faster wood gathering", fraction = apple.Fraction, time = Mathf.CeilToInt(apple.Remaining) + " s", colour = blue });
            if (player.TryGetComponent(out FirstPersonController pig))
            {
                if (pig.FurActive) rows.Add(new Row { title = "WOLF FUR", text = "Hides you from the Wolf", fraction = Mathf.Clamp01(pig.FurRemaining / 60f), time = Mathf.CeilToInt(pig.FurRemaining) + " s", colour = yellow });
                { var pn = PigPerks.Names; var pt = PigPerks.Texts; for (int pi = 0; pi < pn.Length; pi++) if (pig.HasPerk(pi)) rows.Add(new Row { title = pn[pi], text = pt[pi], fraction = -1f, colour = new Color(1f, 0.88f, 0.3f) }); }   // golden apple augments
                if (pig.HasPickaxe) rows.Add(new Row { title = "PICKAXE", text = "Stone gathers " + Percent(PickaxeBonus()).TrimStart('+') + " faster (permanent)", fraction = -1f, colour = green });
            }
            AddCold(rows, new Color(0.6f, 0.85f, 1f), false);
            AddWood(rows, new Color(1f, 0.5f, 0.45f), false);
            if (player.TryGetComponent(out Health health) && health.HealLeft > 0)
                rows.Add(new Row { title = "HEALING FLOWER", text = "Heals 1 HP per second", fraction = Mathf.Clamp01(health.HealLeft / 10f), time = health.HealLeft + " HP left", colour = new Color(1f, 0.5f, 0.6f) });
        }
        else
        {
            var sm = Object.FindAnyObjectByType<SquirrelManager>();
            if (sm != null)
            {
                if (sm.Stacks > 0) rows.Add(new Row { title = "SQUIRREL STACKS", text = Percent(sm.BuildingDamageMultiplier - 1f) + " damage to buildings until the night ends", fraction = -1f, colour = yellow });
                if (sm.PermDamage > 0f) rows.Add(new Row { title = "SHARP CLAWS", text = Percent(sm.PermDamage) + " damage (permanent)", fraction = -1f, colour = green });
                if (sm.PermSpeed > 0f) rows.Add(new Row { title = "SWIFT PAWS", text = Percent(sm.PermSpeed) + " speed (permanent)", fraction = -1f, colour = green });
                if (sm.PermJump > 0f) rows.Add(new Row { title = "SPRING LEGS", text = Percent(sm.PermJump) + " jump (permanent)", fraction = -1f, colour = green });
                if (sm.HasDoubleJump) rows.Add(new Row { title = "DOUBLE JUMP", text = "A second jump in the air (rare, permanent)", fraction = -1f, colour = new Color(1f, 0.88f, 0.3f) });
                if (sm.NightDamage > 0f) rows.Add(new Row { title = "NIGHT FURY", text = Percent(sm.NightDamage) + " damage tonight", fraction = -1f, colour = yellow });
                if (sm.NightSprint > 0f) rows.Add(new Row { title = "HUNTER'S DASH", text = Percent(sm.NightSprint) + " sprint speed tonight", fraction = -1f, colour = yellow });
                if (sm.NightJump > 0f) rows.Add(new Row { title = "ROOF LEAPER", text = Percent(sm.NightJump) + " jump tonight", fraction = -1f, colour = yellow });
                AddCold(rows, new Color(0.6f, 0.85f, 1f), true);
                AddWood(rows, yellow, true);
                rows.Add(new Row { title = "SQUIRRELS", text = "Perk cards chosen today: " + sm.PerksChosenToday + " / " + sm.PerkOffersPerDay + "   (+" + sm.HealPerSquirrel + " HP each)", fraction = -1f, colour = new Color(0.8f, 0.8f, 0.85f) });
            }
        }

        var bold = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        var plain = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, wordWrap = false };
        var right_ = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight };
        bold.fontSize = Mathf.RoundToInt(17f * scale); plain.fontSize = Mathf.RoundToInt(15f * scale); right_.fontSize = Mathf.RoundToInt(15f * scale);
        foreach (var st in new[] { bold, plain, right_ }) { st.hover.textColor = st.normal.textColor; }   // text never lights up under the mouse

        float bw = 150f * scale, bh = 30f * scale;
        var button = new Rect(right - bw, bottom - bh, bw, bh);
        bool open = IsOpen;
        GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(button, Texture2D.whiteTexture); GUI.color = Color.white;
        bold.alignment = TextAnchor.MiddleCenter; bold.normal.textColor = Color.white; bold.hover.textColor = Color.white;
        GUI.Label(button, "BUFFS " + (open ? "v" : "^"), bold); bold.alignment = TextAnchor.MiddleLeft;
        var e = Event.current;
        if (e.type == EventType.MouseUp && e.button == 0 && button.Contains(e.mousePosition)) { Toggle(); e.Use(); }
        if (!open) return;

        lastRows = rows.Count;
        float panelW = 400f * scale, rowH = 52f * scale, pad = 10f * scale;
        float panelH = Mathf.Max(1, rows.Count) * rowH + pad;
        var panel = new Rect(right - panelW, button.y - 4f * scale - panelH, panelW, panelH);
        GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(panel, Texture2D.whiteTexture); GUI.color = Color.white;
        if (rows.Count == 0) { plain.normal.textColor = new Color(0.8f, 0.8f, 0.85f); plain.hover.textColor = plain.active.textColor = plain.normal.textColor; GUI.Label(new Rect(panel.x + pad, panel.y, panelW - pad * 2f, rowH), "No active buffs", plain); return; }
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i]; float y = panel.y + i * rowH + pad * 0.5f;
            bold.normal.textColor = r.colour; bold.hover.textColor = bold.active.textColor = bold.normal.textColor; GUI.Label(new Rect(panel.x + pad, y, panelW * 0.62f, 22f * scale), r.title, bold);
            if (r.time != null) { right_.normal.textColor = Color.white; right_.hover.textColor = right_.active.textColor = right_.normal.textColor; GUI.Label(new Rect(panel.xMax - pad - panelW * 0.35f, y, panelW * 0.35f, 22f * scale), r.time, right_); }
            plain.normal.textColor = new Color(0.9f, 0.9f, 0.92f); plain.hover.textColor = plain.active.textColor = plain.normal.textColor; GUI.Label(new Rect(panel.x + pad, y + 21f * scale, panelW - pad * 2f, 20f * scale), r.text, plain);
            if (r.fraction >= 0f)   // a temporary buff: a bar that runs down
            {
                var back = new Rect(panel.x + pad, y + 43f * scale, panelW - pad * 2f, 4f * scale);
                GUI.color = new Color(1f, 1f, 1f, 0.15f); GUI.DrawTexture(back, Texture2D.whiteTexture);
                GUI.color = r.colour; GUI.DrawTexture(new Rect(back.x, back.y, back.width * r.fraction, back.height), Texture2D.whiteTexture); GUI.color = Color.white;
            }
        }
    }
}
