using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The look of a roof: overlapping rows of tiles (shingles, thatch or slates) on a frame of beams, from both sides up to a low ridge. Nearly flat on purpose: Pigs walk on it (it is also the
/// floor of the next storey) and the solid part is a flat box with its top at 0.2 m, so the tiles stay between about 0.15 and 0.22 m. The holes start in three places and grow.
/// </summary>
public class RoofLook : PieceLook
{
    private const float Half = 1.5f, EdgeTop = 0.175f, RidgeTop = 0.21f;

    protected override void Build()
    {
        for (int s = -1; s <= 1; s += 2) { Beam(new Vector3(0f, 0.05f, (Half - 0.06f) * s), new Vector3(2f * Half, 0.1f, 0.12f)); Fixed(box, new Vector3((Half - 0.06f) * s, 0.05f, 0f), new Vector3(0.12f, 0.1f, 2f * Half - 0.24f), Vector3.zero, 0); Fixed(box, new Vector3(0.5f * s, 0.05f, 0f), new Vector3(0.09f, 0.08f, 2f * Half - 0.24f), Vector3.zero, 0); }
        bool hay = kind == BuildCatalog.PartMaterial.Hay, stone = kind == BuildCatalog.PartMaterial.Stone; int rows = hay ? 3 : 4; float pitch = Half / rows, thick = hay ? 0.07f : 0.045f, sink = hay ? 0.08f : 0.05f;
        var holes = new Vector2[3]; for (int i = 0; i < 3; i++) holes[i] = new Vector2(-0.95f + 0.95f * i + R(-0.2f, 0.2f), (i % 2 == 0 ? 1f : -1f) * R(0.35f, 1.05f)); int first = rng.Next(3);
        for (int side = -1; side <= 1; side += 2)
            for (int r = 0; r < rows; r++)
            {
                float outer = Half - r * pitch, top = Mathf.Lerp(EdgeTop, RidgeTop, r / (rows - 1f)), x = -Half;
                while (x < Half - 0.01f)
                {
                    float w = hay ? R(0.2f, 0.3f) : stone ? R(0.34f, 0.46f) : R(0.26f, 0.4f); if (Half - x - w < 0.15f) w = Half - x;
                    float len = Mathf.Min(pitch * 1.4f, outer), drop = Mathf.Atan2(sink, pitch * 1.4f) * Mathf.Rad2Deg, shorter = r == 0 ? R(0f, 0.02f) : R(-0.02f, hay ? 0.07f : 0.03f), y = top - thick * 0.5f + R(-0.005f, 0.005f);
                    // the tile hangs from its inner end: its width goes along x, its length from the outer end (0) inwards, and the inner end is a little lower, under the next row
                    var b = NewBit(new Vector3(x + w * 0.5f, y, side * (outer - shorter)), Quaternion.LookRotation(Vector3.up, new Vector3(0f, 0f, -side)) * Quaternion.Euler(-drop, 0f, 0f) * Quaternion.Euler(0f, 0f, R(-1f, 1f)), w - 0.01f, 0f);
                    len -= shorter; float fray = hay ? 0.1f : stone ? 0.03f : 0.06f; var crack = Jagged(len * R(0.35f, 0.6f), fray);
                    var outerEnd = hay ? Jagged(0.02f, 0.03f) : Flat(0f); if (r == 0) for (int i = 0; i <= Columns; i++) outerEnd[i] = Mathf.Max(0f, outerEnd[i]);   // never over the edge: the next roof starts there
                    Look(b, 0, thick, (outerEnd, Flat(len))); Look(b, 1, thick, (outerEnd, crack), (Add(crack, 0.02f), Flat(len))); Look(b, 2, thick, (Jagged(len * 0.55f, fray), Flat(len)));
                    var middle = new Vector2(x + w * 0.5f, side * (outer - len * 0.5f)); float reach = 9f; for (int i = 0; i < 3; i++) reach = Mathf.Min(reach, 0.18f + 0.2f * ((i + first) % 3) + Vector2.Distance(middle, holes[i]) * (stone ? 1.1f : 0.75f));
                    b.goneAt = reach < 0.97f && Vector2.Distance(middle, Nearest(holes, middle)) < (stone ? 0.5f : 0.72f) ? reach : 9f; b.holeAt = b.goneAt < 9f ? b.goneAt - 0.07f : stone ? 9f : R(0.55f, 1.5f); b.crackAt = Mathf.Min(b.holeAt - 0.1f, R(0.15f, 1.4f));
                    Falls(b, new Vector3(middle.x, 0.1f, middle.y), Vector3.down, Mathf.Max(0.25f, len), thick); x += w;
                }
            }
        Beam(new Vector3(0f, RidgeTop - 0.02f, 0f), new Vector3(2f * Half, 0.07f, hay ? 0.26f : 0.2f));
    }

    private static Vector2 Nearest(Vector2[] holes, Vector2 at) { var best = holes[0]; foreach (var h in holes) if ((h - at).sqrMagnitude < (best - at).sqrMagnitude) best = h; return best; }
}
