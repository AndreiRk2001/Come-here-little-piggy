using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Pig skill tree screen: press Y to open it, the mouse is freed, press Y again to close. A click on a slot spends a point (the server decides).
/// Three masteries (Hay, Wood, Stone), each with two columns of four slots joined by lines (a slot below needs the one above), and a "+" on
/// every slot like in World of Warcraft. What the skills do is in PigSkills.cs; slots that do nothing yet say SOON. The names
/// and texts are PROVISIONAL (see TODO.md / GAME_DESIGN.md). It is added in code to a Pig the owner plays (see PlayerCharacter), so no
/// scene or prefab edit is needed. While it is open the Pig stands still (the same freeze as the golden-apple cards).
/// </summary>
public class SkillTreeUI : MonoBehaviour
{
    /// <summary>True while the tree is open on this screen (read by the pause menu and the Pig controller).</summary>
    public static bool IsOpen => Shader.GetGlobalFloat("_SkillTreeOpen") > 0.5f;

    private struct Slot { public string name, text; public Slot(string n, string t) { name = n; text = t; } }

    // [mastery][column][row]. PROVISIONAL: the first slot of each mastery is the gathering speed of that resource (asked by the user), the rest are ideas.
    private readonly string[] MasteryNames = { "Hay Mastery", "Wood Mastery", "Stone Mastery" };
    private readonly Slot[][][] Tree =
    {
        new[] {   // HAY: mobility / stealth
            new[] { new Slot("Hay speed", "Gather hay faster."), new Slot("Move speed", "Walk, sprint and crouch faster."), new Slot("Quiet steps", "Your steps are harder to hear."), new Slot("???", "Not decided.") },
            new[] { new Slot("Hay teleport", ""), new Slot("Decoy pile", "A cheap pile that looks the same but does not teleport."), new Slot("Backpack", "IDEA: carry more resources (a carry limit is not decided)."), new Slot("???", "Not decided.") } },
        new[] {   // WOOD: construction / traps
            new[] { new Slot("Wood speed", "Gather wood faster."), new Slot("Cheaper repair", ""), new Slot("Sturdy wood", "Your wooden pieces have more HP."), new Slot("???", "Not decided.") },
            new[] { new Slot("Traps", ""), new Slot("Slowing trap", "A trap that slows the Wolf."), new Slot("Alarm", "Tells you when the Wolf passes."), new Slot("???", "Not decided.") } },
        new[] {   // STONE: combat / defense
            new[] { new Slot("Stone speed", "Gather stone faster."), new Slot("Stronger throw", "Better stones (size, stun)."), new Slot("Hammer blow", "A melee hit with the hammer, long cooldown."), new Slot("???", "Not decided.") },
            new[] { new Slot("Stone shield", ""), new Slot("More HP", "More health."), new Slot("HP regen", "Slowly heal over time."), new Slot("???", "Not decided.") } },
    };

    private readonly Color[] MasteryColors = { new Color(0.98f, 0.76f, 0.2f), new Color(0.62f, 0.4f, 0.2f), new Color(0.66f, 0.6f, 0.7f) };

    private FirstPersonController pig; private int lastPoints; private int gained; private float toastAt = -99f;
    private PlayerCharacter character;
    private Health health;
    private DayNightCycle cycle;
    private bool open; private float openedAt;

    private void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        health = GetComponent<Health>();
        pig = GetComponent<FirstPersonController>();
    }

    private void OnDisable() { SetOpen(false, false); }

    private bool CanOpen
    {
        get
        {
            if (character == null || !character.IsOwner || !character.HasChosen) return false;
            if (health != null && !health.IsAlive) return false;
            if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();
            if (cycle == null || !cycle.MatchStarted) return false;
            var match = FindAnyObjectByType<MatchState>();
            if (match != null && match.IsOver) return false;
            return !IntroPopup.IsOpen && !PigPerks.OfferOpen && Cursor.lockState == CursorLockMode.Locked;
        }
    }

    private void SetOpen(bool value, bool relock)
    {
        if (open == value) return;
        open = value; openedAt = Time.time;
        Shader.SetGlobalFloat("_SkillTreeOpen", value ? 1f : 0f);
        if (value) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (relock) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }

    private void Update()
    {
        if (character == null || !character.IsOwner) return;
        if (pig != null && pig.SkillPoints != lastPoints)
        {
            if (pig.SkillPoints > lastPoints) { gained = pig.SkillPoints - lastPoints; toastAt = Time.time; }
            lastPoints = pig.SkillPoints;
        }
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (open)
        {
            // Y closes it; Esc (which locks the mouse again somewhere else) or dying also closes it
            if (keyboard.yKey.wasPressedThisFrame) SetOpen(false, true);
            else if ((Cursor.lockState == CursorLockMode.Locked && Time.time - openedAt > 0.25f) || (health != null && !health.IsAlive) || (cycle != null && !cycle.MatchStarted)) SetOpen(false, false);
            else if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }   // nothing else may take the mouse back while it is open
        }
        else if (keyboard.yKey.wasPressedThisFrame && CanOpen) SetOpen(true, false);
    }

    private GUIStyle titleStyle, nameStyle, textStyle, smallStyle;

    private void OnGUI()
    {
        GUI.depth = -90;
        if (!open) { DrawToast(); return; }
        float scale = UiScale.Value;
        GUI.color = new Color(0f, 0f, 0f, 0.78f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;

        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            nameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, wordWrap = true };
            textStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = true };
            smallStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
        }
        titleStyle.fontSize = Mathf.RoundToInt(28f * scale); nameStyle.fontSize = Mathf.RoundToInt(22f * scale);
        textStyle.fontSize = Mathf.RoundToInt(18f * scale); smallStyle.fontSize = Mathf.RoundToInt(16f * scale);
        foreach (var st in new[] { titleStyle, nameStyle, textStyle, smallStyle }) { st.normal.textColor = Color.white; st.hover.textColor = Color.white; }

        float panelW = Mathf.Min(Screen.width * 0.27f, 520f * scale), panelH = Screen.height * 0.72f, gap = Screen.width * 0.04f;
        float x0 = (Screen.width - (3 * panelW + 2 * gap)) * 0.5f, y0 = Screen.height * 0.19f;
        Vector2 mouse = Event.current.mousePosition;
        string hoverName = null, hoverText = null; Rect hoverRect = default;

        titleStyle.normal.textColor = new Color(1f, 0.85f, 0.3f); titleStyle.hover.textColor = titleStyle.active.textColor = titleStyle.normal.textColor;
        titleStyle.fontSize = Mathf.RoundToInt(26f * scale);
        titleStyle.alignment = TextAnchor.MiddleLeft;
        GUI.Label(new Rect(x0, Screen.height * 0.012f, panelW * 1.6f, 40f * scale), "SKILL TREE", titleStyle);   // left, so the day timer in the middle stays readable
        titleStyle.alignment = TextAnchor.MiddleCenter;
        titleStyle.normal.textColor = Color.white; titleStyle.hover.textColor = titleStyle.active.textColor = titleStyle.normal.textColor;
        smallStyle.normal.textColor = new Color(0.75f, 0.75f, 0.8f); smallStyle.hover.textColor = smallStyle.active.textColor = smallStyle.normal.textColor;
        smallStyle.alignment = TextAnchor.MiddleLeft;
        GUI.Label(new Rect(x0, Screen.height * 0.012f + 36f * scale, panelW * 1.6f, 24f * scale), "Points: " + (pig.SkillsFree ? "∞ (Creative Mode)" : pig.SkillPoints.ToString()) + "  |  click a skill to buy it  |  Y closes", smallStyle);   // left, under the title: the middle (day timer) and the right (resource list) stay free
        smallStyle.alignment = TextAnchor.MiddleCenter;

        for (int m = 0; m < 3; m++)
        {
            var panel = new Rect(x0 + m * (panelW + gap), y0, panelW, panelH);
            GUI.color = new Color(0.1f, 0.1f, 0.13f, 0.96f); GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = MasteryColors[m]; DrawFrame(panel, 2f);
            GUI.color = Color.white;
            // the mastery icon (a simple coloured badge for now) and its name on the top edge
            var badge = new Rect(panel.center.x - 20f * scale, panel.y - 20f * scale, 40f * scale, 40f * scale);
            GUI.color = MasteryColors[m]; GUI.DrawTexture(badge, Texture2D.whiteTexture); GUI.color = Color.white;
            titleStyle.fontSize = Mathf.RoundToInt(22f * scale); titleStyle.normal.textColor = MasteryColors[m]; titleStyle.hover.textColor = titleStyle.active.textColor = titleStyle.normal.textColor;
            GUI.Label(new Rect(panel.x, panel.y + 22f * scale, panel.width, 34f * scale), MasteryNames[m], titleStyle);   // inside the panel, under the badge
            titleStyle.normal.textColor = Color.white; titleStyle.hover.textColor = titleStyle.active.textColor = titleStyle.normal.textColor;

            float size = Mathf.Min(panel.width * 0.26f, panel.height * 0.15f);
            for (int col = 0; col < 2; col++)
            {
                float cx = panel.x + panel.width * (col == 0 ? 0.27f : 0.73f);
                for (int row = 0; row < 4; row++)
                {
                    float cy = panel.y + panel.height * (0.26f + row * 0.215f);
                    var rect = new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size);
                    if (row < 3 && FirstPersonController.SkillNeeds(m * 8 + col * 4 + row + 1) >= 0)   // the line to the slot below (it needs one level of this one)
                    {
                        GUI.color = new Color(0.45f, 0.45f, 0.5f);
                        GUI.DrawTexture(new Rect(cx - 2f, rect.yMax, 4f, panel.height * 0.215f - size), Texture2D.whiteTexture);
                    }
                    int id = m * 8 + col * 4 + row, have = pig.SkillLevel(id); bool works = FirstPersonController.SkillWorks(id), can = pig.CanBuySkill(id);
                    bool over = rect.Contains(mouse);
                    if (over && can && Event.current.type == EventType.MouseDown && Event.current.button == 0) { pig.BuySkill(id); Event.current.Use(); }
                    GUI.color = over ? new Color(0.3f, 0.3f, 0.36f) : new Color(0.17f, 0.17f, 0.21f); GUI.DrawTexture(rect, Texture2D.whiteTexture);
                    GUI.color = over || have > 0 ? MasteryColors[m] : new Color(0.5f, 0.5f, 0.55f); DrawFrame(rect, have > 0 ? 4f : 2f);
                    GUI.color = Color.white;
                    // the "+" at the bottom right (green: can be bought now)
                    var plus = new Rect(rect.xMax - 20f * scale, rect.yMax - 20f * scale, 26f * scale, 26f * scale);
                    GUI.color = can ? new Color(0.16f, 0.5f, 0.2f) : new Color(0.12f, 0.12f, 0.14f); GUI.DrawTexture(plus, Texture2D.whiteTexture);
                    GUI.color = new Color(0.45f, 0.45f, 0.5f); DrawFrame(plus, 1.5f); GUI.color = Color.white;
                    smallStyle.normal.textColor = can ? Color.white : new Color(0.5f, 0.5f, 0.55f); smallStyle.hover.textColor = smallStyle.active.textColor = smallStyle.normal.textColor; smallStyle.fontStyle = FontStyle.Bold;
                    GUI.Label(plus, "+", smallStyle); smallStyle.fontStyle = FontStyle.Normal;
                    var slot = Tree[m][col][row];
                    smallStyle.fontSize = Mathf.RoundToInt(15f * scale); smallStyle.wordWrap = true; smallStyle.normal.textColor = works ? new Color(0.95f, 0.95f, 0.97f) : new Color(0.55f, 0.55f, 0.6f); smallStyle.hover.textColor = smallStyle.active.textColor = smallStyle.normal.textColor;
                    GUI.Label(new Rect(rect.x + 3f, rect.y + 2f, rect.width - 6f, rect.height - 28f * scale), slot.name, smallStyle);
                    GUI.Label(new Rect(rect.x + 3f, rect.yMax - 28f * scale, rect.width - 30f * scale, 20f * scale), works ? have + " / " + FirstPersonController.SkillMaxLevel(id) : "SOON", smallStyle);
                    smallStyle.fontSize = Mathf.RoundToInt(16f * scale); smallStyle.wordWrap = false;
                    if (over) { hoverName = slot.name; hoverText = (works ? pig.SkillText(id) : slot.text + "\n\nComing later.") + (FirstPersonController.SkillNeeds(id) >= 0 ? "\n\nNeeds: 1 point in " + Tree[m][col][row - 1].name + "." : "") + (works ? "\n\nLevel " + have + " of " + FirstPersonController.SkillMaxLevel(id) + (have >= FirstPersonController.SkillMaxLevel(id) ? "." : FirstPersonController.SkillIsActive(id) ? ", costs " + pig.SkillCost(id) + " points." : ", 1 point each.") : ""); hoverRect = rect; }
                }
            }
        }

        if (hoverName != null)
        {
            float tw = 380f * scale; textStyle.fontSize = Mathf.RoundToInt(18f * scale); float th = 60f * scale + textStyle.CalcHeight(new GUIContent(hoverText), tw - 20f);
            var tip = new Rect(Mathf.Min(mouse.x + 18f, Screen.width - tw - 6f), Mathf.Min(mouse.y + 18f, Screen.height - th - 6f), tw, th);
            GUI.color = new Color(0.05f, 0.05f, 0.07f, 0.98f); GUI.DrawTexture(tip, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.85f, 0.3f); DrawFrame(tip, 2f); GUI.color = Color.white;
            nameStyle.normal.textColor = new Color(1f, 0.85f, 0.3f); nameStyle.hover.textColor = nameStyle.active.textColor = nameStyle.normal.textColor;
            GUI.Label(new Rect(tip.x + 10f, tip.y + 8f, tip.width - 20f, 34f * scale), hoverName, nameStyle);
            textStyle.normal.textColor = new Color(0.88f, 0.88f, 0.9f); textStyle.hover.textColor = textStyle.active.textColor = textStyle.normal.textColor;
            GUI.Label(new Rect(tip.x + 10f, tip.y + 44f * scale, tip.width - 20f, tip.height - 50f * scale), hoverText, textStyle);
        }
    }

    /// <summary>"You have points, press Y": shown for a few seconds when points come, then it fades out.</summary>
    private void DrawToast()
    {
        float age = Time.time - toastAt;
        if (age > 7f || !CanOpen || pig == null || pig.SkillPoints <= 0) return;
        float scale = UiScale.Value, alpha = Mathf.Clamp01(age / 0.3f) * Mathf.Clamp01((7f - age) / 1.5f);
        var box = new Rect((Screen.width - 520f * scale) * 0.5f, Screen.height * 0.27f, 520f * scale, 52f * scale);
        GUI.color = new Color(0.05f, 0.05f, 0.07f, 0.8f * alpha); GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.85f, 0.3f, alpha); DrawFrame(box, 2f);
        var style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22f * scale) };
        style.normal.textColor = style.hover.textColor = style.active.textColor = Color.white;
        GUI.Label(box, "+" + gained + (gained == 1 ? " SKILL POINT" : " SKILL POINTS") + ":  PRESS Y", style);
        GUI.color = Color.white;
    }

    private static void DrawFrame(Rect r, float t)
    {
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Texture2D.whiteTexture);
    }
}
