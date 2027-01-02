using System.Collections.Generic;
using UnityEngine;

/// <summary>The look of a foundation or floor, 3 x 3 m and 0.2 m thick like its box: planks on logs, tied bales of hay, or stone slabs. Through a hole one sees the ground.</summary>
public class FloorLook : PieceLook
{
    private const float Half = 1.5f, Top = 0.2f;
    /// <summary>A bit that lies down: its width goes along z, its length along x, its thickness up.</summary>
    private static readonly Quaternion Lying = Quaternion.LookRotation(Vector3.up, Vector3.right);

    protected override void Build() { if (kind == BuildCatalog.PartMaterial.Stone) Slabs(); else if (kind == BuildCatalog.PartMaterial.Hay) Bales(); else Planks(); }

    private void Planks()
    {
        for (int i = -1; i <= 1; i++) Fixed(Rod(), new Vector3(1.3f * i, 0.055f, 0f), new Vector3(0.17f, 2f * Half, 0.17f), new Vector3(90f, 0f, 0f), 0);
        const int count = 10; var order = MixedOrder(count); var ends = new float[count + 1]; for (int i = 0; i <= count; i++) ends[i] = -Half + 2f * Half * i / count + (i == 0 || i == count ? 0f : R(-0.04f, 0.04f));
        for (int i = 0; i < count; i++)
        {
            float w = ends[i + 1] - ends[i], z = (ends[i] + ends[i + 1]) * 0.5f, left = -Half + R(0f, 0.04f), right = Half - R(0f, 0.04f), at = R(-0.7f, 0.7f), h = R(0.16f, 0.3f); const float thick = 0.08f;
            var b = NewBit(new Vector3(0f, Top - thick * 0.5f + R(-0.004f, 0.004f), z), Lying * Quaternion.Euler(0f, 0f, R(-0.3f, 0.3f)), w - 0.018f, 0.1f + 0.6f * order[i] / (count - 1f)); var crack = Jagged(at, 0.09f);
            Look(b, 0, thick, (Flat(left), Flat(right))); Look(b, 1, thick, (Flat(left), crack), (Add(crack, 0.025f), Flat(right)));
            Look(b, 2, thick, (Flat(left), Jagged(at - h, 0.13f)), (Jagged(at + h, 0.13f), Flat(right))); Look(b, 3, thick, (Flat(left), Jagged(R(-1.05f, -0.8f), 0.12f)), (Jagged(R(0.8f, 1.05f), 0.12f), Flat(right)));
            for (int n = -1; n <= 1; n += 2) Fixed(box, new Vector3(1.3f * n, Top + 0.003f, z), new Vector3(0.04f, 0.01f, 0.04f), Vector3.zero, 0);   // nails, in the ends that never break
            Falls(b, new Vector3(at, Top, z), Vector3.up, 0.9f, 0.07f);
        }
    }

    private void Bales()
    {
        var all = new List<(Bit, Vector2, Vector2, bool)>();
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 4; j++)
            {
                float x = -1f + i, z = -1.125f + 0.75f * j, turn = R(-1.2f, 1.2f), at = R(-0.12f, 0.12f); const float len = 0.485f, thick = 0.19f; var lying = Quaternion.Euler(0f, turn, 0f) * Lying;
                var b = NewBit(new Vector3(x, thick * 0.5f + 0.005f, z), lying, 0.72f, 0f); var crack = Jagged(at, 0.1f);
                Look(b, 0, thick, (Flat(-len), Flat(len))); Look(b, 1, thick, (Flat(-len), crack), (Add(crack, 0.03f), Flat(len)));
                Look(b, 2, thick, (Flat(-len), Jagged(at - 0.14f, 0.12f)), (Jagged(at + 0.14f, 0.12f), Flat(len))); Look(b, 3, thick, (Flat(-len), Jagged(-0.38f, 0.08f)));
                for (int s = -1; s <= 1; s += 2) Fixed(box, b.at + lying * new Vector3(0f, 0.25f * s, 0f), new Vector3(0.05f, 0.2f, 0.735f), new Vector3(0f, turn, 0f), 0, b);
                for (int s = 0; s < 6; s++) Fixed(box, new Vector3(x + R(-0.36f, 0.36f), Top + 0.002f, z + R(-0.26f, 0.26f)), new Vector3(0.025f, 0.015f, R(0.16f, 0.26f)), new Vector3(0f, R(0f, 180f), 0f), AnyColour(), b);   // loose straws
                Falls(b, new Vector3(x, Top, z), Vector3.up, 0.34f, 0.05f); all.Add((b, new Vector2(x, z), new Vector2(1f, 0.75f), true));
            }
        // most bales only tear open, a few go: there is always something to stand on
        int count = all.Count; var order = MixedOrder(count); for (int i = 0; i < count; i++) { var b = all[i].Item1; b.crackAt = 0.08f + 0.6f * order[i] / (count - 1f); b.holeAt = b.crackAt + 0.2f; b.goneAt = order[i] < 4 ? b.crackAt + 0.45f : 9f; }
    }

    private void Slabs()
    {
        var all = new List<(Bit, Vector2, Vector2, bool)>(); float z = -Half;
        foreach (float deep in new[] { 0.62f, 0.86f, 0.66f, 0.86f })
        {
            float x = -Half;
            while (x < Half - 0.01f)
            {
                float w = R(0.5f, 1.05f); if (Half - x - w < 0.35f) w = Half - x; if (w > 1.3f) w *= 0.5f; float half = w * 0.5f - 0.022f; const float thick = 0.17f;
                var b = NewBit(new Vector3(x + w * 0.5f, Top - thick * 0.5f + R(-0.004f, 0.006f), z + deep * 0.5f), Lying * Quaternion.Euler(0f, 0f, R(-0.8f, 0.8f)), deep - 0.045f, 0f);
                float[] foot = Flat(-half), head = Flat(half); float a = R(0.01f, 0.05f), c = R(0.01f, 0.05f); foot[0] += a; head[0] -= c; foot[Columns] += c; head[Columns] -= a; var crack = Jagged(R(-0.2f, 0.2f) * w, 0.07f);
                Look(b, 0, thick, (foot, head)); Look(b, 1, thick, (foot, crack), (Add(crack, 0.022f), head));
                Fixed(box, new Vector3(x + w * 0.5f, 0.08f, z + deep * 0.5f), new Vector3(w, 0.16f, deep), Vector3.zero, 0, b);
                Falls(b, new Vector3(x + w * 0.5f, Top, z + deep * 0.5f), Vector3.up, 0.28f, 0.15f); all.Add((b, new Vector2(x + w * 0.5f, z + deep * 0.5f), new Vector2(w, deep), true)); x += w;
            }
            z += deep;
        }
        FewFall(all, 4);
    }
}
