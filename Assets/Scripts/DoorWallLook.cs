using System.Collections.Generic;
using UnityEngine;

/// <summary>The look of a wall with a door: two narrow panels and a lintel like the plain wall, and a door of planks on the turning hinge (a stone house has a wooden door).</summary>
public class DoorWallLook : WallLook
{
    public const float Opening = 1.2f; private const float Side = 0.9f, SideMiddle = 1.05f, DoorTop = 2.1f; private const int Leaf = 1;   // Leaf: the group that hangs on the hinge

    private bool Stone => kind == BuildCatalog.PartMaterial.Stone; private bool Hay => kind == BuildCatalog.PartMaterial.Hay;
    protected override BuildCatalog.PartMaterial[] Sets() => Stone ? new[] { kind, BuildCatalog.PartMaterial.Wood } : new[] { kind };

    protected override void Build()
    {
        float post = Stone ? 0.14f : Hay ? 0.08f : 0.1f, lintel = Height - DoorTop; var all = new List<(Bit, Vector2, Vector2, bool)>();
        for (int s = -1; s <= 1; s += 2)
        {
            float x = SideMiddle * s; Frame(x, 0f, Side, Height, post, Hay ? 0.12f : 0.2f, Hay ? 0.1f : Stone ? 0.2f : 0.17f);
            if (Stone) Blocks(all, x, post, Side - 2f * post, (Height - 2f * post) / 6f, 6, false);
            else if (Hay) { Ropes(x, Side - 2f * post); HayBundles(x, Side, post, 4); }
            else { Rails(x, Side - 2f * post); Planks(x, Side, post, 3); }
        }
        float beam = 0.08f; for (int i = 0; i < 2; i++) Beam(new Vector3(0f, DoorTop + (i == 0 ? beam * 0.5f : lintel - beam * 0.5f), 0f), new Vector3(Opening, beam, Hay ? 0.1f : 0.17f));
        if (Stone) { Blocks(all, 0f, DoorTop + beam, Opening, lintel - 2f * beam, 1, true); FewFall(all, 5); } else LintelBits(DoorTop + beam * 0.5f, Height - beam * 0.5f);
        DoorLeaf(Stone ? 1 : 0);
    }

    private void LintelBits(float low, float high)
    {
        int count = Hay ? 7 : 4; var order = MixedOrder(count); float step = Opening / count, depth = Hay ? 0.12f : 0.07f, middle = (low + high) * 0.5f, fray = 0.05f;
        for (int i = 0; i < count; i++)
        {
            var b = NewBit(new Vector3((i - (count - 1) * 0.5f) * step, 0f, ((i & 1) == 0 ? 1f : -1f) * (Hay ? 0.018f : 0.01f)), Quaternion.identity, step + 0.015f, 0.12f + 0.6f * order[i] / (count - 1f)); var crack = Jagged(middle, fray);
            Look(b, 0, depth, (Flat(low), Flat(high))); Look(b, 1, depth, (Flat(low), crack), (Add(crack, 0.02f), Flat(high))); Look(b, 2, depth, (Jagged(middle + 0.02f, fray), Flat(high))); Look(b, 3, depth, (Jagged(high - 0.06f, 0.02f), Flat(high)));
            Falls(b, new Vector3(b.at.x, middle, 0f), Vector3.zero, 0.3f, Hay ? 0.05f : 0.07f);
        }
    }

    private void DoorLeaf(int set)
    {
        const int count = 5; const float width = 1.16f, middle = Opening * 0.5f, lowBand = 0.4f, highBand = 1.65f; int frame = set * ColoursPerSet; var order = MixedOrder(count); float step = width / count;
        for (int i = 0; i < count; i++)
        {
            float top = 2.06f - Mathf.Abs(i - 2) * 0.05f, at = R(0.95f, 1.15f), h = R(0.14f, 0.24f); var crack = Jagged(at, 0.1f);   // the top is a little round
            var b = NewBit(new Vector3(middle + (i - (count - 1) * 0.5f) * step, 0f, 0f), Quaternion.identity, step - 0.012f, 0.1f + 0.5f * order[i] / (count - 1f), set, Leaf);
            Look(b, 0, 0.07f, (Flat(0.02f), Flat(top))); Look(b, 1, 0.07f, (Flat(0.02f), crack), (Add(crack, 0.025f), Flat(top)));
            Look(b, 2, 0.07f, (Flat(0.02f), Jagged(at - h, 0.12f)), (Jagged(at + h, 0.12f), Flat(top))); Look(b, 3, 0.07f, (Jagged(0.2f, 0.08f), Jagged(R(0.55f, 0.65f), 0.1f)), (Jagged(1.5f, 0.1f), Flat(top)));   // what the two bands hold stays
            Falls(b, new Vector3(b.at.x, at, 0f), Vector3.zero, 1f, 0.06f);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Beam(new Vector3(middle, lowBand, side * 0.05f), new Vector3(1.1f, 0.13f, 0.04f), 0f, frame, Leaf); Beam(new Vector3(middle, highBand, side * 0.05f), new Vector3(1.1f, 0.13f, 0.04f), 0f, frame, Leaf);
            Beam(new Vector3(middle, (lowBand + highBand) * 0.5f, side * 0.049f), new Vector3(1.46f, 0.12f, 0.035f), 50f, frame, Leaf);
        }
        Beam(new Vector3(middle + 0.45f, 1.0f, 0f), new Vector3(0.07f, 0.07f, 0.24f), 0f, frame, Leaf);   // the handle, on both sides
    }
}
