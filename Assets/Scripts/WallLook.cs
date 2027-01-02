using System.Collections.Generic;
using UnityEngine;

/// <summary>The look of a plain wall: a frame with wooden planks, bundles of hay tied with rope, or stone blocks. The parts are also used by the wall with a door.</summary>
public class WallLook : PieceLook
{
    protected const float Width = 3f, Height = 2.5f;

    protected override void Build()
    {
        if (kind == BuildCatalog.PartMaterial.Stone)
        {
            const float post = 0.24f; const int rows = 6; Frame(0f, 0f, Width, Height, post, 0.2f, 0.2f);
            var all = new List<(Bit, Vector2, Vector2, bool)>(); Blocks(all, 0f, post, Width - 2f * post, (Height - 2f * post) / rows, rows, false); FewFall(all, 6);
        }
        else if (kind == BuildCatalog.PartMaterial.Hay) { Frame(0f, 0f, Width, Height, 0.1f, 0.12f, 0.1f); Ropes(0f, Width - 0.2f); HayBundles(0f, Width, 0.1f, 14); }
        else { Frame(0f, 0f, Width, Height, 0.16f, 0.2f, 0.17f); Rails(0f, Width - 0.32f); Planks(0f, Width, 0.16f, 9); }
    }

    protected void Frame(float x, float low, float width, float height, float post, float depth, float beamDepth)
    {
        Beam(new Vector3(x - width * 0.5f + post * 0.5f, low + height * 0.5f, 0f), new Vector3(post, height, depth)); Beam(new Vector3(x + width * 0.5f - post * 0.5f, low + height * 0.5f, 0f), new Vector3(post, height, depth));
        Beam(new Vector3(x, low + post * 0.5f, 0f), new Vector3(width - 2f * post, post, beamDepth)); Beam(new Vector3(x, low + height - post * 0.5f, 0f), new Vector3(width - 2f * post, post, beamDepth));
    }

    protected void Rails(float x, float width)
    {
        Beam(new Vector3(x, R(0.62f, 0.78f), 0.065f), new Vector3(width, 0.13f, 0.06f), R(-1.2f, 1.2f)); Beam(new Vector3(x, R(1.75f, 1.9f), -0.065f), new Vector3(width, 0.13f, 0.06f), R(-1.2f, 1.2f));
    }

    protected void Ropes(float x, float width) { for (int i = 0; i < 3; i++) for (int side = -1; side <= 1; side += 2) Beam(new Vector3(x, 0.45f + 0.8f * i + R(-0.06f, 0.06f), side * 0.09f), new Vector3(width, 0.05f, 0.035f), R(-1.5f, 1.5f)); }

    protected void Planks(float x, float width, float post, int count) => Upright(x, width, count, post, 0.07f, 0.011f, 0.024f, 0.25f, 0.13f, new Vector2(0.28f, 0.42f));
    protected void HayBundles(float x, float width, float post, int count) => Upright(x, width, count, post, 0.13f, 0.02f, 0.05f, 0.6f, 0.26f, new Vector2(0.2f, 0.34f));

    /// <summary>Upright bits side by side: planks, or bundles of hay (long frayed ends).</summary>
    private void Upright(float x, float width, int count, float post, float depth, float zigzag, float overlap, float tilt, float fray, Vector2 hole)
    {
        var order = MixedOrder(count); float step = (width - 2f * post) / count;   // they break in a mixed order
        for (int i = 0; i < count; i++)
        {
            float middle = R(1.15f, 1.55f), h = R(hole.x, hole.y), foot = 0.05f, head = Height - 0.05f;
            var b = NewBit(new Vector3(x + (i - (count - 1) * 0.5f) * step, 0f, (i & 1) == 0 ? zigzag : -zigzag), Quaternion.Euler(0f, 0f, R(-tilt, tilt)), step + overlap, 0.08f + 0.6f * order[i] / (count - 1f));
            var crack = Jagged(middle, fray * 0.7f);
            Look(b, 0, depth, (Flat(foot), Flat(head)));
            Look(b, 1, depth, (Flat(foot), crack), (Add(crack, R(0.015f, 0.03f)), Flat(head)));
            Look(b, 2, depth, (Flat(foot), Jagged(middle - h, fray)), (Jagged(middle + h, fray), Flat(head)));
            Look(b, 3, depth, (Flat(foot), Jagged(R(0.3f, 0.6f), fray)), (Jagged(R(2.05f, 2.25f), Mathf.Min(0.16f, fray)), Flat(head)));
            Falls(b, new Vector3(b.at.x, middle, 0f), Vector3.zero, 1f, kind == BuildCatalog.PartMaterial.Hay ? 0.05f : 0.07f);
        }
    }

    /// <summary>Rows of stone blocks in mortar, every second row shifted, the blocks of different length.</summary>
    protected void Blocks(List<(Bit, Vector2, Vector2, bool)> all, float centre, float low, float inner, float rowH, int rows, bool lowestMayFall)
    {
        for (int r = 0; r < rows; r++)
        {
            var cuts = new List<float> { 0f }; float x = (r & 1) == 0 ? R(0.5f, 0.62f) : R(0.24f, 0.34f); while (x < inner - 0.22f) { cuts.Add(x); x += R(0.44f, 0.66f); } cuts.Add(inner);
            for (int c = 0; c + 1 < cuts.Count; c++)
            {
                float w = cuts[c + 1] - cuts[c], mid = centre + (cuts[c] + cuts[c + 1]) * 0.5f - inner * 0.5f, y = low + r * rowH;
                var b = NewBit(new Vector3(mid, y, 0f), Quaternion.identity, w - 0.03f, 0f); float depth = R(0.17f, 0.2f), a = 0.015f, z = rowH - 0.015f, chipA = R(0.01f, 0.05f), chipB = R(0.01f, 0.05f);
                float[] foot = Flat(a), head = Flat(z); foot[0] += chipB; head[0] -= chipA; foot[Columns] += chipA; head[Columns] -= chipB;   // worn corners
                var crack = Jagged(rowH * R(0.4f, 0.6f), 0.05f);
                Look(b, 0, depth, (foot, head)); Look(b, 1, depth, (foot, crack), (Add(crack, 0.022f), head));
                Fixed(box, new Vector3(mid, y + rowH * 0.5f, 0f), new Vector3(w, rowH, 0.12f), Vector3.zero, 0, b);   // the mortar behind it goes with the block
                Falls(b, new Vector3(mid, y + rowH * 0.5f, 0f), Vector3.zero, 0.28f, 0.17f);
                all.Add((b, new Vector2(mid, y), new Vector2(w, rowH), (r > 0 || lowestMayFall) && w > 0.3f));
            }
        }
    }
}
