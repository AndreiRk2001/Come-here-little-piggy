using System;
using UnityEngine;

/// <summary>
/// The list of things players can build: costs, placeholder geometry and placement rules. A ScriptableObject so
/// costs and shapes can be changed in the Inspector without touching code. Shapes are made of simple boxes.
/// </summary>
[CreateAssetMenu(menuName = "Come Here Little Piggy/Build Catalog", fileName = "BuildCatalog")]
public class BuildCatalog : ScriptableObject
{
    public enum PartMaterial { Wood, Stone, Hay }

    /// <summary>What a piece is, for the placement rules. Other = no rules defined (not placeable).</summary>
    public enum PieceKind { Foundation, Wall, Roof, Other, Ladder, Firepit, Trap, HayPile, Cauldron }

    [Serializable]
    public struct Part
    {
        public Vector3 position;
        public Vector3 euler;
        public Vector3 scale;
        public PartMaterial material;
        [Tooltip("Solid parts block movement. Untick for purely visual parts.")]
        public bool solid;
    }

    /// <summary>Cost (of the one material the piece is made of) and hit points for one material.</summary>
    [Serializable]
    public struct MatStat
    {
        public int cost;
        public int health;
    }

    [Serializable]
    public class Item
    {
        public string displayName = "Item";
        [Tooltip("Which structural rules apply to this piece.")]
        public PieceKind kind = PieceKind.Other;
        [Tooltip("Shown in the build menu and placeable. Untick to keep the data but remove it from the game (complete structures are off).")]
        public bool buildable = true;
        [Tooltip("The piece has a real door that opens and closes with E (the wall with a doorway).")]
        public bool hasDoor;
        [Tooltip("Can only be built in wood (it only shows on the WOOD tab).")]
        public bool woodOnly;
        [Tooltip("Shown on the OTHERS tab instead of the material tabs. It costs the wood, stone and hay below together, and every part keeps its own material.")]
        public bool others;
        [Header("Cost (taken from the builder's own inventory)")]
        public int wood;
        public int stone;
        public int hay;
        [Header("Durability")]
        [Tooltip("UNDEFINED IN THE DESIGN: hit points of one placed piece of this item (the value in the asset is a placeholder).")]
        public int maxHealth = 100;
        [Header("Placement")]
        [Tooltip("Unused by the structural rules (a piece's height now comes from what supports it). Kept for old data.")]
        public float heightOffset;
        [Tooltip("Unused: which pieces may overlap is decided by the piece kind. Kept for old data.")]
        public bool allowOnOtherPieces;
        [Header("Per material (Hay / Wood / Stone): cost is paid in that same material. All zero = use the old values above.")]
        public MatStat hayStat;
        public MatStat woodStat;
        public MatStat stoneStat;
        public Part[] parts = new Part[0];

        public bool HasMaterialStats => hayStat.cost > 0 || woodStat.cost > 0 || stoneStat.cost > 0;
        /// <summary>Can it be made of this material? Things of several resources always; the rest only where a cost is filled in (the ladder and the trap: wood, the hay pile: hay).</summary>
        public bool MadeOf(PartMaterial m) => others || !HasMaterialStats || Stat(m).cost > 0;
        public MatStat Stat(PartMaterial m) => m == PartMaterial.Stone ? stoneStat : m == PartMaterial.Hay ? hayStat : woodStat;
        public int HealthFor(PartMaterial m) => HasMaterialStats ? Mathf.Max(1, Stat(m).health) : Mathf.Max(1, maxHealth);
        public void CostFor(PartMaterial m, out int woodCost, out int stoneCost, out int hayCost)
        {
            if (!HasMaterialStats) { woodCost = wood; stoneCost = stone; hayCost = hay; return; }
            int c = Stat(m).cost;
            woodCost = m == PartMaterial.Wood ? c : 0; stoneCost = m == PartMaterial.Stone ? c : 0; hayCost = m == PartMaterial.Hay ? c : 0;
        }
    }

    public Item[] items = new Item[0];
    public Material woodMaterial;
    public Material stoneMaterial;
    public Material hayMaterial;
    [Header("Walls made of bits (WallLook): first the frame, then the colours of the bits. Empty = the old plain box.")]
    public Material[] plankMaterials = new Material[0];
    public Material[] hayWallMaterials = new Material[0];
    public Material[] stoneWallMaterials = new Material[0];
    public Material[] WallMaterials(PartMaterial m) => m == PartMaterial.Stone ? stoneWallMaterials : m == PartMaterial.Hay ? hayWallMaterials : plankMaterials;

    public Material MaterialFor(PartMaterial m) => m == PartMaterial.Stone ? stoneMaterial : m == PartMaterial.Hay ? hayMaterial : woodMaterial;

    /// <summary>Axis-aligned bounds of all parts in the item's own space (before yaw and height offset).</summary>
    public static void LocalBounds(Item item, out Vector3 center, out Vector3 size)
    {
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        foreach (var p in item.parts)
        {
            var rot = Quaternion.Euler(p.euler);
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                var v = p.position + rot * Vector3.Scale(c, p.scale);
                min = Vector3.Min(min, v); max = Vector3.Max(max, v);
            }
        }
        if (item.parts.Length == 0) { center = Vector3.zero; size = Vector3.one; return; }
        center = (min + max) * 0.5f;
        size = max - min;
    }

    public string CostText(Item item, PartMaterial m)
    {
        item.CostFor(m, out int w, out int st, out int h);
        string s = "";
        if (w > 0) s += "Wood " + w + "  ";
        if (st > 0) s += "Stone " + st + "  ";
        if (h > 0) s += "Hay " + h + "  ";
        return s.Trim();
    }

    /// <summary>Creates the item's boxes under parent. overrideMaterial is used for ghost previews.</summary>
    public void Build(Item item, Transform parent, bool colliders, Material overrideMaterial, PartMaterial? forced = null)
    {
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        for (int i = 0; i < item.parts.Length; i++)
        {
            var part = item.parts[i];
            var go = new GameObject("Part" + i) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = part.position;
            go.transform.localRotation = Quaternion.Euler(part.euler);
            go.transform.localScale = part.scale;
            go.AddComponent<MeshFilter>().sharedMesh = cube;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = overrideMaterial != null ? overrideMaterial : MaterialFor(item.others ? part.material : forced ?? part.material);
            if (overrideMaterial != null) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (colliders && part.solid) go.AddComponent<BoxCollider>();
        }
    }
}
