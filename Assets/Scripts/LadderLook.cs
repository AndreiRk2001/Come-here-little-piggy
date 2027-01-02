using UnityEngine;

/// <summary>The look of a ladder: two square poles and six wide boards, every joint tied with hay in an X. Half of the boards can break out, one can always still climb it.</summary>
public class LadderLook : PieceLook
{
    private const int Boards = 6; private const float PoleX = 0.36f;
    protected override BuildCatalog.PartMaterial[] Sets() => new[] { BuildCatalog.PartMaterial.Wood, BuildCatalog.PartMaterial.Hay };

    protected override void Build()
    {
        for (int s = -1; s <= 1; s += 2) Beam(new Vector3(PoleX * s, LadderZone.Height * 0.5f, 0f), new Vector3(0.11f, LadderZone.Height, 0.09f));
        var order = MixedOrder(Boards);
        for (int i = 0; i < Boards; i++)
        {
            float y = 0.3f + 2.25f * i / (Boards - 1), at = R(-0.12f, 0.12f); bool breaks = (order[i] & 1) == 0; const float half = 0.5f, thick = 0.05f;
            var b = NewBit(new Vector3(0f, y, 0.07f), Quaternion.Euler(0f, 0f, -90f + R(-2f, 2f)), 0.13f, 0.1f + 0.12f * order[i]); var crack = Jagged(at, 0.06f);
            Look(b, 0, thick, (Flat(-half), Flat(half))); Look(b, 1, thick, (Flat(-half), crack), (Add(crack, 0.02f), Flat(half)));
            Look(b, 2, thick, (Flat(-half), Jagged(at - 0.06f, 0.05f)), (Jagged(at + 0.06f, 0.05f), Flat(half))); Look(b, 3, thick, (Flat(-half), Jagged(-0.24f, 0.05f)), (Jagged(0.24f, 0.05f), Flat(half)));   // the tied ends stay
            if (!breaks) b.holeAt = b.goneAt = 9f;
            Falls(b, new Vector3(at, y, 0.07f), Vector3.forward, 0.5f, thick);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = PoleX * s; var size = new Vector3(0.055f, 0.25f, 0.19f);
                Fixed(box, new Vector3(x, y, 0.045f), size, new Vector3(0f, 0f, 45f + R(-5f, 5f)), AnyColour(1)); Fixed(box, new Vector3(x, y, 0.05f), size, new Vector3(0f, 0f, -45f + R(-5f, 5f)), AnyColour(1)); Fixed(box, new Vector3(x, y, 0.15f), new Vector3(0.07f, 0.07f, 0.03f), new Vector3(0f, 0f, 20f), AnyColour(1));
            }
        }
    }
}
