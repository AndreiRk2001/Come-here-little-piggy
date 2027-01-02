using System.Collections.Generic;
using UnityEngine;

/// <summary>The look of a firepit: a ring of uneven stones around round logs and a little straw. The flames and the glow are in Firepit. The logs never break: the fire needs them.</summary>
public class FirepitLook : PieceLook
{
    protected override BuildCatalog.PartMaterial[] Sets() => new[] { BuildCatalog.PartMaterial.Stone, BuildCatalog.PartMaterial.Wood, BuildCatalog.PartMaterial.Hay };

    protected override void Build()
    {
        const int count = 11; var stones = new List<Bit>();
        for (int i = 0; i < count; i++)
        {
            float a = 360f / count * i, tall = 0.26f * R(0.75f, 1.2f); var turn = Quaternion.Euler(0f, a, 0f); const float deep = 0.25f;
            var b = NewBit(turn * new Vector3(0f, 0f, 0.56f), turn * Quaternion.Euler(R(-8f, 8f), R(-10f, 10f), 0f), 0.34f * R(0.85f, 1.02f), 0f); stones.Add(b);
            float[] foot = Flat(-0.02f), head = Flat(tall); head[0] -= R(0.02f, 0.06f); head[Columns] -= R(0.02f, 0.06f); head[1] -= 0.01f; head[Columns - 1] -= 0.01f; var crack = Jagged(tall * 0.55f, 0.05f);
            Look(b, 0, deep, (foot, head)); Look(b, 1, deep, (foot, crack), (Add(crack, 0.02f), head)); Falls(b, b.at + Vector3.up * tall * 0.5f, turn * Vector3.forward, 0.28f, 0.17f);
        }
        int start = rng.Next(count); for (int i = 0; i < count; i++) { var b = stones[(start + i * 3) % count]; b.crackAt = i < 4 ? 0.1f + 0.18f * i : R(0.2f, 0.9f); b.holeAt = b.goneAt = i < 4 ? b.crackAt + 0.15f : 9f; }   // every third one: two that touch never fall
        for (int i = 0; i < 4; i++) Fixed(Rod(), new Vector3(0f, 0.2f, 0f), new Vector3(0.11f, 0.8f, 0.11f), new Vector3(72f, i * 45f, 0f), i % 2 == 0 ? ColoursPerSet : AnyColour(1));
        for (int i = 0; i < 12; i++) { float a = R(0f, 360f); Fixed(box, Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.015f + 0.002f * i, R(0.05f, 0.34f)), new Vector3(0.03f, 0.02f, 0.24f), new Vector3(0f, R(0f, 180f), 0f), AnyColour(2)); }
    }
}
