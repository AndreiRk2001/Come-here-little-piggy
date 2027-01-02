using System.Collections.Generic;
using UnityEngine;

/// <summary>The build menu (B) in the style of the main menu: four wooden signs on two ropes (the materials) and a sheet of paper with the pieces of the chosen one.</summary>
public partial class BuildSystem
{
    private readonly MenuSheet menuSheet = new MenuSheet();
    private Texture2D menuArt;
    private static readonly Vector2 MenuArtSize = new Vector2(1600f, 904f);
    private static readonly string[] SheetTitles = { "HAY", "WOOD", "STONE", "OTHER" };
    private static readonly Color Brown = new Color(0.42f, 0.23f, 0.13f);
    private const float PaperX = 545f, PaperY = 430f, FirstRow = 190f, RowGap = 98f;

    private void DrawBuildMenu()
    {
        if (menuArt == null) menuArt = Resources.Load<Texture2D>("MenuBuild");
        menuSheet.Fit(true);   // at the left edge: clear of the day timer
        foreach (float x in new[] { 70f, 230f }) for (float y = -20f; y < 560f; y += 280f) menuSheet.Piece(menuArt, MenuArtSize, new Rect(0f, 620f, 30f, 280f), menuSheet.At(x, y + 140f));
        for (int t = 0; t < 4; t++)
            if (menuSheet.Note(menuArt, MenuArtSize, new Rect(t == tab ? 300f : 0f, t * 150f, 300f, 150f), 150f, 120f + 142f * t, 256f, 124f, 1f, t != tab)) tab = t;

        menuSheet.Piece(menuArt, MenuArtSize, new Rect(600f, 0f, 530f, 830f), menuSheet.At(PaperX + 5f, PaperY + 5f));
        GUI.Label(menuSheet.Area(PaperX, 88f, 440f, 70f), SheetTitles[tab], menuSheet.Style(54f, MenuSheet.Red));
        GUI.Label(menuSheet.Area(PaperX, 136f, 440f, 30f), tab == OthersTab ? "made of several resources   -   B closes" : "LEFT / RIGHT: material   -   B closes", menuSheet.Style(19f, Brown));

        var listed = new List<int>();
        for (int i = 0; i < catalog.items.Length; i++) if (catalog.items[i].buildable && catalog.items[i].others == (tab == OthersTab) && catalog.items[i].MadeOf(SelectedMaterial)) listed.Add(i);   // the ladder and the trap show on the WOOD tab only, the hay pile on HAY
        int clicked = -1;
        for (int r = 0; r < listed.Count; r++)
        {
            var item = catalog.items[listed[r]];
            item.CostFor(SelectedMaterial, out int wood, out int stone, out int hay);
            bool knows = HasSkillFor(item.kind), ok = knows && inventory != null && inventory.CanAfford(wood, stone, hay);
            float y = FirstRow + RowGap * r; var row = menuSheet.Area(PaperX, y + 4f, 460f, 92f);
            var e = Event.current; bool over = row.Contains(e.mousePosition);
            var old = GUI.color; if (!knows) GUI.color = new Color(old.r, old.g, old.b, 0.55f);
            menuSheet.Piece(menuArt, MenuArtSize, IconOf(item), menuSheet.At(PaperX - 175f, y + 4f), 0.68f);
            GUI.Label(menuSheet.Area(PaperX + 65f, y - 12f, 370f, 40f), item.displayName, menuSheet.Style(30f, MenuSheet.Ink, TextAnchor.MiddleLeft));
            float x = PaperX - 120f;
            var costs = new[] { wood, stone, hay };
            for (int c = 0; c < 3; c++)
            {
                if (costs[c] <= 0) continue;
                menuSheet.Piece(menuArt, MenuArtSize, new Rect(1135f + 70f * c, 780f, 65f, 50f), menuSheet.At(x + 20f, y + 27f), 0.72f);
                GUI.Label(menuSheet.Area(x + 70f, y + 27f, 60f, 34f), costs[c].ToString(), menuSheet.Style(25f, MenuSheet.Ink, TextAnchor.MiddleLeft));
                x += 78f;
            }
            string note = !knows ? "needs a skill (Y)" : ok ? item.HealthFor(SelectedMaterial) + " HP" : "not enough";
            GUI.Label(menuSheet.Area(Mathf.Max(x, PaperX - 20f) + 110f, y + 27f, 210f, 34f), note, menuSheet.Style(22f, ok ? Brown : MenuSheet.Red, TextAnchor.MiddleLeft));
            GUI.color = old;
            if (over && ok) menuSheet.DrawnRing(PaperX, y + 4f, 228f, 45f, 1f);
            if (ok && e.type == EventType.MouseUp && e.button == 0 && over) { e.Use(); clicked = listed[r]; }
        }

        if (inventory != null)
        {
            var have = new[] { inventory.Wood, inventory.Stone, inventory.Hay };
            for (int c = 0; c < 3; c++)
            {
                float x = PaperX - 160f + 128f * c;
                menuSheet.Piece(menuArt, MenuArtSize, new Rect(1135f + 70f * c, 780f, 65f, 50f), menuSheet.At(x, 760f));
                GUI.Label(menuSheet.Area(x + 80f, 760f, 90f, 40f), inventory.Creative ? "∞" : have[c].ToString(), menuSheet.Style(30f, MenuSheet.Ink, TextAnchor.MiddleLeft));
            }
        }
        GUI.Label(menuSheet.Area(PaperX, 800f, 440f, 30f), "SNAPPING: " + (snapping ? "ON" : "OFF") + "   (" + snapToggleKey + " to toggle)", menuSheet.Style(19f, Brown));

        if (clicked >= 0) SelectItem(clicked);
    }

    /// <summary>Where the picture of a piece is in MenuBuild.</summary>
    private Rect IconOf(BuildCatalog.Item item)
    {
        int column = SelectedMaterial == BuildCatalog.PartMaterial.Hay ? 0 : SelectedMaterial == BuildCatalog.PartMaterial.Wood ? 1 : 2;
        Rect Cell(float x, float y) => new Rect(x - 70f, y - 65f, 140f, 130f);
        switch (item.kind)
        {
            case BuildCatalog.PieceKind.Ladder: return Cell(1200f, 585f);
            case BuildCatalog.PieceKind.Trap: return Cell(1340f, 585f);
            case BuildCatalog.PieceKind.HayPile: return Cell(1480f, 585f);
            case BuildCatalog.PieceKind.Cauldron:   // no picture of its own yet
            case BuildCatalog.PieceKind.Firepit: return Cell(1200f, 715f);
        }
        int row = item.kind == BuildCatalog.PieceKind.Foundation ? 0 : item.kind == BuildCatalog.PieceKind.Roof ? 3 : item.hasDoor ? 2 : 1;
        return Cell(1200f + 140f * column, 65f + 130f * row);
    }
}
