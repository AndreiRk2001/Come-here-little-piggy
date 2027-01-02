using UnityEngine;

/// <summary>
/// The Pig's body temperature on a freezing night: a small upright thermometer at the bottom right, above the place of the buffs list (it does not move when the list opens). The snowflake marks where the cold
/// starts to hurt, the skull where the Pig is frozen. Shown only while it matters (a freezing night, or still thawing). Added in code to the Pig you play.
/// </summary>
public class Thermometer : MonoBehaviour
{
    private static readonly string[] Flake = { ".....#.....", "..#..#..#..", "...#.#.#...", ".#..###..#.", "..#..#..#..", "###########", "..#..#..#..", ".#..###..#.", "...#.#.#...", "..#..#..#..", ".....#....." };
    private static readonly string[] Skull = { "..#######..", ".#########.", "###########", "##...#...##", "##...#...##", "#####.#####", ".####.####.", "..#######..", "..#.#.#.#..", "..#.#.#.#..", "..........." };
    private FirstPersonController pig; private Health health; private GreatFire fire; private Texture2D flake, skull, disc; private float shown = 1f, visible;

    private void Awake() { pig = GetComponent<FirstPersonController>(); health = GetComponent<Health>(); }
    private void OnDestroy() { if (flake != null) Destroy(flake); if (skull != null) Destroy(skull); if (disc != null) Destroy(disc); }

    private void Update()
    {
        if (fire == null) fire = FindAnyObjectByType<GreatFire>();
        bool want = pig != null && pig.IsSpawned && pig.IsOwner && pig.enabled && (health == null || health.IsAlive) && ((fire != null && fire.Freezing) || pig.BodyHeat < 0.99f);
        visible = Mathf.MoveTowards(visible, want ? 1f : 0f, Time.deltaTime * 2.5f);
        if (pig != null && pig.IsSpawned) shown = Mathf.Lerp(shown, pig.BodyHeat, Time.deltaTime * 4f);
    }

    private static Texture2D Picture(string[] rows)
    {
        int n = rows.Length; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) t.SetPixel(x, n - 1 - y, rows[y][x] == '#' ? Color.white : new Color(1f, 1f, 1f, 0f));
        t.Apply(); return t;
    }

    private static Texture2D Disc()
    {
        const int n = 48; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(n * 0.5f - new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude)));
        t.Apply(); return t;
    }

    private void Box(Rect r, Color c, float a) { c.a *= a; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); }
    private void Round(Rect r, Color c, float a) { c.a *= a; GUI.color = c; GUI.DrawTexture(r, disc); }

    private void OnGUI()
    {
        GUI.depth = -15;
        if (visible <= 0.01f || LobbyHud.Waiting || Event.current.type != EventType.Repaint) return;
        if (flake == null) { flake = Picture(Flake); skull = Picture(Skull); disc = Disc(); }
        float s = UiScale.Value, a = visible; var old = GUI.color;
        float h = 170f * s, w = 11f * s, bulb = 25f * s, x = Screen.width - 24f * s - bulb * 0.5f, bottom = Screen.height - (138f + BuffsPanel.RoomAbove) * s - bulb * 0.5f, top = bottom - h;
        float hurt = GreatFire.HarmBelow; bool harmed = shown < hurt; Color line = harmed ? Color.Lerp(new Color(0.55f, 0.85f, 1f), new Color(0.85f, 0.95f, 1f), Mathf.PingPong(Time.time * 3f, 1f)) : Color.Lerp(new Color(1f, 0.75f, 0.25f), new Color(0.95f, 0.3f, 0.15f), (shown - hurt) / (1f - hurt));
        float Y(float heat) => Mathf.Lerp(bottom - bulb * 0.45f, top + 4f * s, heat);   // 0 = just above the bulb
        // glass
        var dark = new Color(0.04f, 0.05f, 0.08f, 0.82f); var rim = new Color(0.9f, 0.95f, 1f, 0.9f); float b = 2.2f * s;
        Round(new Rect(x - w * 0.5f - b, top - w * 0.5f - b, w + 2f * b, w + 2f * b), rim, a); Box(new Rect(x - w * 0.5f - b, top, w + 2f * b, h), rim, a); Round(new Rect(x - bulb * 0.5f - b, bottom - bulb * 0.5f - b, bulb + 2f * b, bulb + 2f * b), rim, a);
        Round(new Rect(x - w * 0.5f, top - w * 0.5f, w, w), dark, 1f * a); Box(new Rect(x - w * 0.5f, top, w, h), dark, a);
        // the part where it hurts, and the column
        Box(new Rect(x - w * 0.5f, Y(hurt), w, Y(0f) - Y(hurt)), new Color(0.25f, 0.5f, 0.85f, 0.45f), a);
        Box(new Rect(x - w * 0.28f, Y(shown), w * 0.56f, bottom - Y(shown)), line, a); Round(new Rect(x - bulb * 0.5f, bottom - bulb * 0.5f, bulb, bulb), dark, a); Round(new Rect(x - bulb * 0.38f, bottom - bulb * 0.38f, bulb * 0.76f, bulb * 0.76f), line, a);
        // the marks: a snowflake where the cold starts to hurt, a skull where the Pig is frozen
        float icon = Mathf.Max(13f, 22f * s), left = x - w * 0.5f - b - icon - 5f * s;
        void Mark(Texture2D picture, float heat, Color c) { Box(new Rect(x - w * 0.5f - b - 4f * s, Y(heat) - 1f * s, w * 0.5f + 4f * s, 2f * s), c, a); GUI.color = new Color(0f, 0f, 0f, 0.7f * a); GUI.DrawTexture(new Rect(left + 1.5f * s, Y(heat) - icon * 0.5f + 1.5f * s, icon, icon), picture); c.a = a; GUI.color = c; GUI.DrawTexture(new Rect(left, Y(heat) - icon * 0.5f, icon, icon), picture); }
        Mark(flake, hurt, new Color(0.7f, 0.92f, 1f)); Mark(skull, 0f, harmed ? Color.Lerp(Color.white, new Color(1f, 0.4f, 0.4f), Mathf.InverseLerp(hurt, 0f, shown)) : Color.white);
        GUI.color = old;
    }
}
