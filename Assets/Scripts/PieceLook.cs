using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The look of a placed piece made of many bits (planks, hay, stones). As the piece loses health the bits crack, then get holes, then fall, and a repair puts them back.
/// Display only: the colliders stay the plain boxes of the catalog (nothing goes through a hole, one can only SEE through it). Every peer works it out from the same
/// health and the same place, so everybody sees the same holes. The shapes are in WallLook, DoorWallLook, FloorLook, RoofLook, LadderLook and FirepitLook.
/// Without a piece (the ghost while placing) it only shows the undamaged shape.
/// </summary>
public abstract class PieceLook : MonoBehaviour
{
    protected class Bit
    {
        public Vector3 at; public Quaternion turn; public int colour, group, look; public float width, crackAt, holeAt, goneAt, grow = 1f, growDelay;
        public readonly (float[] low, float[] high)[][] slabs = new (float[], float[])[4][]; public readonly float[] depth = new float[4]; public readonly Mesh[] meshes = new Mesh[4];
        public Vector3 from, away; public float length, thick; public BuildCatalog.PartMaterial made;   // what falls off: from where, which way, how big
    }

    /// <summary>One thing that is drawn: a bit, or a fixed part (beam, rope, mortar). A fixed part with an owner goes when that bit gets a hole.</summary>
    private struct Drawn { public Bit bit, owner; public Mesh mesh; public Matrix4x4 place; public int colour, group; }

    protected const int ColoursPerSet = 4;   // a set of materials: the frame, then three colours of bits
    protected BuildCatalog.PartMaterial kind; protected System.Random rng; protected Mesh box;
    protected readonly List<Bit> bits = new List<Bit>();
    private readonly List<Drawn> drawn = new List<Drawn>(); private readonly List<Mesh> made = new List<Mesh>(); private readonly List<Transform> roots = new List<Transform>(); private readonly Dictionary<int, Mesh> joined = new Dictionary<int, Mesh>();
    private readonly List<(MeshRenderer on, int colour)> shown = new List<(MeshRenderer, int)>(); private Material[] paint; private BuildingPiece piece; private int lastHp; private Mesh rodMesh;

    /// <summary>Gives the piece (or the ghost: piece = null) its look. Does nothing if the catalog has no materials for it. doorHinge: the turning part of a wall with a door.</summary>
    public static PieceLook Add(GameObject target, BuildCatalog catalog, BuildCatalog.Item item, BuildCatalog.PartMaterial material, BuildingPiece piece, Transform doorHinge)
    {
        if (catalog.plankMaterials.Length < ColoursPerSet || catalog.hayWallMaterials.Length < ColoursPerSet || catalog.stoneWallMaterials.Length < ColoursPerSet) return null;
        System.Type type = item.kind switch
        {
            BuildCatalog.PieceKind.Wall => item.hasDoor ? typeof(DoorWallLook) : typeof(WallLook), BuildCatalog.PieceKind.Foundation => typeof(FloorLook), BuildCatalog.PieceKind.Roof => typeof(RoofLook),
            BuildCatalog.PieceKind.Ladder => typeof(LadderLook), BuildCatalog.PieceKind.Firepit => typeof(FirepitLook), BuildCatalog.PieceKind.Cauldron => typeof(CauldronLook), BuildCatalog.PieceKind.HayPile => typeof(HayPileLook), _ => null
        };
        if (type == null) return null;
        foreach (var r in target.GetComponentsInChildren<MeshRenderer>()) r.enabled = false;   // the plain boxes stay as the solid part
        if (item.hasDoor && doorHinge == null) { doorHinge = new GameObject("Hinge") { hideFlags = HideFlags.DontSave }.transform; doorHinge.SetParent(target.transform, false); doorHinge.localPosition = new Vector3(-DoorWallLook.Opening * 0.5f, 0f, 0f); }   // the ghost: a closed door
        var look = (PieceLook)target.AddComponent(type); look.piece = piece; look.kind = material; look.roots.Add(target.transform); if (doorHinge != null) look.roots.Add(doorHinge);
        var sets = new List<Material>(); foreach (var m in look.Sets()) { var set = catalog.WallMaterials(m); for (int i = 0; i < ColoursPerSet; i++) sets.Add(set[i]); } look.paint = sets.ToArray();
        var p = target.transform.position; look.rng = new System.Random(Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.y * 10f) * 19349663 ^ Mathf.RoundToInt(p.z * 10f) * 83492791);
        look.box = look.Shape(1f, 1f, (Flat(-0.5f), Flat(0.5f)));
        look.Build();
        if (piece != null) { look.lastHp = piece.Hp; foreach (var b in look.bits) b.look = LookAt(b, look.Damage); }   // as it is now, without anything falling (a player who joins later)
        look.Join(); return look;
    }

    protected abstract void Build();
    /// <summary>The materials it is painted with; colour 0-3 is the first set, 4-7 the second...</summary>
    protected virtual BuildCatalog.PartMaterial[] Sets() => new[] { kind };

    // Everything is drawn as one mesh per colour: a piece of 60 bits costs as much as 4 objects. Put together again only when something changes.
    private void Join()
    {
        for (int g = 0; g < roots.Count; g++)
            for (int c = 0; c < paint.Length; c++)
            {
                var list = new List<CombineInstance>(); bool used = false;
                foreach (var d in drawn)
                {
                    if (d.colour != c || d.group != g) continue;
                    used = true; if (d.owner != null && d.owner.look >= 2) continue;
                    var mesh = d.bit != null ? MeshOf(d.bit) : d.mesh; if (mesh == null) continue;
                    list.Add(new CombineInstance { mesh = mesh, transform = d.bit != null ? Matrix4x4.TRS(d.bit.at, d.bit.turn, new Vector3(1f, Grown(d.bit), 1f)) : d.place });
                }
                if (!used) continue;
                int key = g * 100 + c;
                if (!joined.TryGetValue(key, out var whole))
                {
                    whole = new Mesh { name = "PieceLook", hideFlags = HideFlags.DontSave }; made.Add(whole); joined[key] = whole;
                    var go = new GameObject("Look" + c) { hideFlags = HideFlags.DontSave }; go.transform.SetParent(roots[g], false); go.AddComponent<MeshFilter>().sharedMesh = whole; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = paint[c]; shown.Add((r, c));
                }
                whole.Clear(); if (list.Count > 0) whole.CombineMeshes(list.ToArray(), true, true);
            }
    }

    /// <summary>For the ghost: every part in one of these tones (frame first). "before" is drawn first and only fills the depth, so the parts behind do not shine through.</summary>
    public void PaintGhost(Material before, Material[] tones) { foreach (var (on, colour) in shown) { on.sharedMaterials = new[] { before, tones[colour % ColoursPerSet] }; on.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; } }

    private static float Grown(Bit b) => b.grow >= 1f ? 1f : b.growDelay > 0f ? 0.01f : Mathf.Max(0.01f, Mathf.Sin(b.grow * Mathf.PI * 0.5f));
    private Mesh MeshOf(Bit b) { if (b.meshes[b.look] == null && b.slabs[b.look] != null) b.meshes[b.look] = Shape(b.width, b.depth[b.look], b.slabs[b.look]); return b.meshes[b.look]; }   // made when it is first seen: most bits never break

    // ------------------------------------------------------------------ building blocks for the shapes

    protected float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
    protected int AnyColour(int set = 0) => set * ColoursPerSet + 1 + rng.Next(ColoursPerSet - 1);

    protected void Fixed(Mesh mesh, Vector3 at, Vector3 size, Vector3 euler, int colour, Bit owner = null, int group = 0) => drawn.Add(new Drawn { mesh = mesh, place = Matrix4x4.TRS(at, Quaternion.Euler(euler), size), colour = colour, owner = owner, group = group });
    protected void Beam(Vector3 at, Vector3 size, float tilt = 0f, int colour = 0, int group = 0) => Fixed(box, at, size, new Vector3(0f, 0f, tilt), colour, null, group);

    protected Bit NewBit(Vector3 at, Quaternion turn, float width, float crackAt, int set = 0, int group = 0)
    {
        var b = new Bit { at = at, turn = turn, width = width, crackAt = crackAt, holeAt = crackAt + 0.2f, goneAt = crackAt + 0.4f, colour = AnyColour(set), group = group, made = Sets()[set] };
        bits.Add(b); drawn.Add(new Drawn { bit = b, colour = b.colour, group = group }); return b;
    }

    protected static void Look(Bit b, int look, float depth, params (float[] low, float[] high)[] slabs) { b.slabs[look] = slabs; b.depth[look] = depth; }
    /// <summary>What comes off this bit: starts at this place (in the piece, or in the door leaf), flies that way, this long and this thick.</summary>
    protected static void Falls(Bit b, Vector3 from, Vector3 away, float length, float thick) { b.from = from; b.away = away; b.length = length; b.thick = thick; }

    protected int[] MixedOrder(int count) { var order = new int[count]; for (int i = 0; i < count; i++) order[i] = i; for (int i = count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); } return order; }

    /// <summary>For stones: the piece keeps standing, so only a few whole ones fall out, never two that touch; of the others about half crack.</summary>
    protected void FewFall(List<(Bit bit, Vector2 at, Vector2 size, bool may)> all, int holes)
    {
        for (int i = all.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (all[i], all[j]) = (all[j], all[i]); }
        var open = new List<(Vector2 at, Vector2 size)>();
        foreach (var a in all)
        {
            bool free = open.Count < holes && a.may; foreach (var h in open) if (Mathf.Abs(h.at.y - a.at.y) < (h.size.y + a.size.y) * 0.5f + 0.05f && Mathf.Abs(h.at.x - a.at.x) < (h.size.x + a.size.x) * 0.5f + 0.05f) free = false;
            a.bit.holeAt = a.bit.goneAt = free ? 0.25f + 0.55f * open.Count / Mathf.Max(1f, holes - 1f) : 9f; a.bit.crackAt = free ? a.bit.goneAt - 0.15f : rng.Next(2) == 0 ? R(0.15f, 0.9f) : 9f;
            if (free) open.Add((a.at, a.size));
        }
    }

    // ------------------------------------------------------------------ damage and repair

    private float Damage => 1f - Mathf.Clamp01(piece.Hp / (float)Mathf.Max(1, piece.MaxHp));
    private static int LookAt(Bit b, float damage) => damage >= b.goneAt ? 3 : damage >= b.holeAt ? 2 : damage >= b.crackAt ? 1 : 0;

    private void Update()
    {
        if (piece == null || !piece.IsSpawned) return;
        bool changed = false;
        if (piece.Hp != lastHp && piece.Hp > 0)
        {
            lastHp = piece.Hp; int healed = 0; room = -1;
            foreach (var b in bits)
            {
                int now = LookAt(b, Damage); if (now == b.look) continue;
                if (now > b.look && now >= 2) Drop(b, now == 2 ? 0.6f : 1f);
                if (now < b.look) { b.grow = 0f; b.growDelay = 0.4f * healed++ / bits.Count; }
                b.look = now; changed = true;
            }
        }
        foreach (var b in bits)   // a repaired bit grows back, one after the other
        {
            if (b.grow >= 1f) continue;
            changed = true;
            if (b.growDelay > 0f) b.growDelay -= Time.deltaTime; else b.grow = Mathf.Min(1f, b.grow + Time.deltaTime * 5f);
        }
        if (changed) Join();
    }

    /// <summary>The piece was broken down: what is left of it flies apart.</summary>
    public void Burst() { room = -1; foreach (var b in bits) if (b.look < 3) { Drop(b, b.look == 2 ? 0.45f : 1f); if (b.look < 2 && b.made == BuildCatalog.PartMaterial.Wood && b.length >= 1f) Drop(b, 0.8f); } }

    private const int MostDebris = 100; private int room = -1;   // in the whole scene: many pieces broken at once must not make the game stutter

    private void Drop(Bit b, float size)
    {
        if (room < 0) room = Mathf.Max(0, MostDebris - FindObjectsByType<WallDebris>().Length);   // counted once per blow, and only if something falls
        bool hay = b.made == BuildCatalog.PartMaterial.Hay, stone = b.made == BuildCatalog.PartMaterial.Stone; float side = Random.value < 0.5f ? -1f : 1f; var root = roots[b.group]; if (root == null) return;
        for (int n = hay ? 2 : 1; n > 0; n--)   // hay comes off in small tufts
        {
            if (room <= 0) return;
            room--;
            float half = (stone ? 0.28f : hay ? 0.34f : b.length) * size * 0.5f, width = stone ? Mathf.Min(0.36f, b.width * 0.55f) : hay ? Mathf.Min(0.16f, b.width * 0.5f) : b.width * 0.9f, rough = stone ? 0.03f : hay ? 0.16f : Mathf.Min(0.1f, b.length * 0.2f);
            var mesh = new Mesh(); Fill(mesh, width, b.thick, new[] { (Jagged(-half, rough), Jagged(half, rough)) });
            bool upright = b.away == Vector3.zero;   // a wall: the bit comes off on either side, anywhere around its middle
            var at = root.TransformPoint(upright ? new Vector3(b.from.x, b.from.y + (stone ? 0f : Random.Range(-0.2f, 0.4f)), b.from.z + 0.15f * side) : b.from + b.away * 0.1f);
            var push = (upright ? root.forward * side : root.TransformDirection(b.away)) * Random.Range(0.6f, 1.8f) + root.right * Random.Range(-0.6f, 0.6f) + (upright ? Vector3.up * Random.Range(0.3f, 1.6f) : root.forward * Random.Range(-0.6f, 0.6f));
            WallDebris.Spawn(mesh, paint[b.colour], at, root.rotation * (upright ? Quaternion.identity : b.turn), stone ? push * 0.6f : push, hay ? 3f : stone ? 20f : 14f, stone ? 0.085f : 0.04f);
        }
    }

    // ------------------------------------------------------------------ shapes: a bit is a few columns, each with its own lower and upper end

    protected const int Columns = 6;
    protected static float[] Flat(float y) { var a = new float[Columns + 1]; for (int i = 0; i <= Columns; i++) a[i] = y; return a; }
    protected static float[] Add(float[] a, float by) { var b = new float[a.Length]; for (int i = 0; i < a.Length; i++) b[i] = a[i] + by; return b; }
    protected float[] Jagged(float y, float by) { var a = new float[Columns + 1]; float slope = R(-0.5f, 0.5f) * by; for (int i = 0; i <= Columns; i++) a[i] = y + slope * (i / (float)Columns - 0.5f) * 2f + ((i & 1) == 0 ? -1f : 1f) * R(by * 0.25f, by); return a; }

    private Mesh Shape(float width, float depth, params (float[] low, float[] high)[] slabs) { var m = new Mesh { name = "PieceBit", hideFlags = HideFlags.DontSave }; made.Add(m); Fill(m, width, depth, slabs); return m; }

    /// <summary>A round pole: 1 m thick and 1 m long (along y), eight flat sides.</summary>
    protected Mesh Rod()
    {
        if (rodMesh != null) return rodMesh;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); Vector3 P(int i, float y) { float a = i * Mathf.PI / 4f; return new Vector3(Mathf.Sin(a) * 0.5f, y, Mathf.Cos(a) * 0.5f); }
        for (int i = 0; i < 8; i++)
        {
            int s = v.Count; v.AddRange(new[] { P(i, -0.5f), P(i + 1, -0.5f), P(i + 1, 0.5f), P(i, 0.5f) }); t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            s = v.Count; v.AddRange(new[] { P(i, 0.5f), P(i + 1, 0.5f), new Vector3(0f, 0.5f, 0f), P(i + 1, -0.5f), P(i, -0.5f), new Vector3(0f, -0.5f, 0f) }); t.AddRange(new[] { s, s + 1, s + 2, s + 3, s + 4, s + 5 });
        }
        foreach (var q in v) uv.Add(new Vector2(q.x + q.z, q.y));
        rodMesh = new Mesh { name = "PieceRod", hideFlags = HideFlags.DontSave }; made.Add(rodMesh); rodMesh.SetVertices(v); rodMesh.SetUVs(0, uv); rodMesh.SetTriangles(t, 0); rodMesh.RecalculateNormals(); rodMesh.RecalculateBounds(); return rodMesh;
    }

    private static void Fill(Mesh mesh, float width, float depth, (float[] low, float[] high)[] slabs)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); float z = depth * 0.5f;
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, d) = (d, b);
            int s = v.Count; foreach (var q in new[] { a, b, c, d }) { v.Add(q); uv.Add(new Vector2((q.x + q.z) * 0.7f, q.y * 0.4f)); } t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
        }
        foreach (var (low, high) in slabs)
        {
            float X(int i) => (i / (float)Columns - 0.5f) * width;
            bool straight = true; for (int i = 1; i <= Columns; i++) if (low[i] != low[0] || high[i] != high[0]) straight = false;
            int wide = straight ? Columns : 1;   // straight ends need no columns
            for (int i = 0; i < Columns; i += wide)
            {
                Vector3 P(int c, float y, float pz) => new Vector3(X(c), y, pz);
                Quad(P(i, low[i], z), P(i + wide, low[i + wide], z), P(i + wide, high[i + wide], z), P(i, high[i], z), Vector3.forward); Quad(P(i, low[i], -z), P(i + wide, low[i + wide], -z), P(i + wide, high[i + wide], -z), P(i, high[i], -z), Vector3.back);
                Quad(P(i, high[i], z), P(i + wide, high[i + wide], z), P(i + wide, high[i + wide], -z), P(i, high[i], -z), Vector3.up); Quad(P(i, low[i], z), P(i + wide, low[i + wide], z), P(i + wide, low[i + wide], -z), P(i, low[i], -z), Vector3.down);
            }
            float l = X(0), r = X(Columns); int e = Columns;
            Quad(new Vector3(l, low[0], z), new Vector3(l, high[0], z), new Vector3(l, high[0], -z), new Vector3(l, low[0], -z), Vector3.left); Quad(new Vector3(r, low[e], z), new Vector3(r, high[e], z), new Vector3(r, high[e], -z), new Vector3(r, low[e], -z), Vector3.right);
        }
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
    }

    private void OnDestroy() { foreach (var m in made) if (m != null) Destroy(m); }
}
