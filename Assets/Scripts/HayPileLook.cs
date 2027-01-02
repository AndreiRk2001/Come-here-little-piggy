using UnityEngine;

/// <summary>The look of a hay pile a Pig builds to hide in and to teleport: a round stack in three layers of sheaves around a pole, so it is not taken for the hay one gathers. A little bigger than a Pig.</summary>
public class HayPileLook : PieceLook
{
    private const float S = 1.5f;   // the whole stack; the solid box in BuildCatalog must have the same size

    /// <summary>Where an ear of a hidden Pig comes out of the pile (from its foot): on one side, one lower and one higher, the base in the hay and the tip outwards and up.</summary>
    public static void EarSpot(int ear, float side, out Vector3 at, out Quaternion turn)
    {
        var around = Quaternion.Euler(0f, side + (ear == 0 ? -7f : 7f), 0f);
        at = around * (ear == 0 ? new Vector3(0f, 1.0f, 0.81f) : new Vector3(0f, 1.4f, 0.6f));
        var axis = around * new Vector3(0f, 0.56f, 0.83f);   // about 55 degrees from upright
        turn = Quaternion.LookRotation(Vector3.Cross(around * Vector3.right, axis), axis);
    }

    protected override BuildCatalog.PartMaterial[] Sets() => new[] { BuildCatalog.PartMaterial.Hay, BuildCatalog.PartMaterial.Wood };

    protected override void Build()
    {
        void Pole(Vector3 at, Vector3 size, Vector3 euler, int colour) => Fixed(Rod(), at * S, size * S, euler, colour);
        // the heart of the stack: never breaks, so there is no hole to look through
        Pole(new Vector3(0f, 0.36f, 0f), new Vector3(0.84f, 0.72f, 0.84f), Vector3.zero, 2);
        Pole(new Vector3(0f, 0.82f, 0f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(0f, 20f, 0f), 2);
        Pole(new Vector3(0f, 1.15f, 0f), new Vector3(0.2f, 0.4f, 0.2f), Vector3.zero, 2);
        Pole(new Vector3(0f, 0.95f, 0f), new Vector3(0.06f, 1.75f, 0.06f), Vector3.zero, ColoursPerSet);
        Layer(15, 0.6f, 0f, 0.78f, 0.31f, 13f); Layer(12, 0.47f, 0.48f, 0.72f, 0.3f, 24f); Layer(8, 0.29f, 0.92f, 0.56f, 0.28f, 36f);
        for (int i = 0; i < 12; i++) Pole(Quaternion.Euler(0f, 30f * i, 0f) * new Vector3(0f, 0.5f, 0.615f), new Vector3(0.05f, 0.34f, 0.05f), new Vector3(0f, 30f * i, 90f), ColoursPerSet);   // the band that ties it
        for (int i = 0; i < 16; i++) { float a = R(0f, 360f); Fixed(box, Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.012f + 0.001f * i, R(0.62f, 0.9f) * S), new Vector3(0.03f, 0.018f, R(0.18f, 0.32f)), new Vector3(0f, R(0f, 180f), 0f), AnyColour()); }
    }

    private void Layer(int count, float radius, float from, float tall, float width, float lean)
    {
        radius *= S; from *= S; tall *= S; width *= S;
        var order = MixedOrder(count); float shift = R(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            var turn = Quaternion.Euler(0f, shift + 360f / count * i + R(-4f, 4f), 0f); float h = tall * R(0.92f, 1.08f); const float deep = 0.13f * S;
            var b = NewBit(turn * new Vector3(0f, from, radius), turn * Quaternion.Euler(-lean, 0f, R(-4f, 4f)), width, 0.1f + 0.6f * order[i] / (count - 1f)); var crack = Jagged(h * R(0.4f, 0.6f), 0.1f);
            float[] foot = Jagged(0f, 0.07f), head = Jagged(h, 0.15f);
            Look(b, 0, deep, (foot, head)); Look(b, 1, deep, (foot, crack), (Add(crack, 0.03f), head)); Look(b, 2, deep, (foot, Jagged(h * 0.45f, 0.14f))); Look(b, 3, deep, (foot, Jagged(h * 0.2f, 0.08f)));
            Falls(b, turn * new Vector3(0f, from + h * 0.5f, radius), turn * Vector3.forward, 0.34f, 0.06f);
        }
    }
}
