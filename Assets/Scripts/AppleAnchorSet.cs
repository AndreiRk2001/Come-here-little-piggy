using UnityEngine;

/// <summary>
/// Where apples may hang: points on the FOLIAGE of each tree model, in the model's own space (position + outward
/// surface normal). Baked once in the editor from the tree meshes (green parts only), so nothing needs to read the
/// meshes at run time, and apples never end up on bare branches or inside the trunk.
/// Index = the variant index of the ForestGenerator.
/// </summary>
public class AppleAnchorSet : ScriptableObject
{
    [System.Serializable]
    public class Variant
    {
        public Vector3[] points = new Vector3[0];
        public Vector3[] normals = new Vector3[0];
    }

    public Variant[] variants = new Variant[0];

    public int Count(int variant) => variant >= 0 && variant < variants.Length && variants[variant] != null ? variants[variant].points.Length : 0;
}
