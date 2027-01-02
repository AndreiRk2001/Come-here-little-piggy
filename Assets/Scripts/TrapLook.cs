using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The look of a built trap: sticks lying flat inside a round frame, with a few leaves over them. When the Wolf steps in, the sticks stand up and close into a
/// cage around its legs. The open shape comes from the boxes of the catalog item (so the green ghost has the same one); the long ones are the sticks. What is
/// solid and what the trap does is in BuildingPiece. On the Wolf's screen an open trap is only there from very close.
/// </summary>
public class TrapLook : MonoBehaviour
{
    private const float CageHeight = 1.6f, CageTop = 0.2f;   // where the ends of the sticks meet: this high, this far from the middle
    private struct Stick { public Transform pivot, body; public Quaternion open, shut; public float openLength, shutLength; }

    private BuildingPiece piece; private readonly List<Stick> sticks = new List<Stick>(); private readonly List<MeshRenderer> shown = new List<MeshRenderer>();
    private readonly List<GameObject> leaves = new List<GameObject>(), knot = new List<GameObject>(); private Material leafPaint;
    private WolfController localWolf; private float nextLook, closed; private bool seen = true, snapped;

    public static void Add(BuildingPiece piece, BuildCatalog catalog)
    {
        var t = piece.gameObject.AddComponent<TrapLook>(); t.piece = piece;
        var item = piece.ItemData; var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        foreach (var r in piece.GetComponentsInChildren<MeshRenderer>()) r.enabled = false;   // the solid boxes stay
        var paints = catalog.plankMaterials; var frame = paints.Length > 3 ? paints[0] : catalog.woodMaterial; var wood = paints.Length > 3 ? paints[2] : catalog.woodMaterial;
        t.leafPaint = new Material(frame) { hideFlags = HideFlags.DontSave }; t.leafPaint.color = new Color(0.27f, 0.45f, 0.17f);
        foreach (var p in item.parts)
        {
            if (p.solid) continue;
            var turn = Quaternion.Euler(p.euler);
            if (p.scale.z <= 0.4f) { t.Box(cube, piece.transform, p.position, turn, p.scale, frame); continue; }
            var ahead = turn * Vector3.forward;   // from the frame towards the middle
            var hinge = p.position - ahead * (p.scale.z * 0.5f); var radial = -new Vector3(ahead.x, 0f, ahead.z).normalized;
            var to = radial * CageTop + Vector3.up * CageHeight - hinge;
            var pivot = new GameObject("Stick") { hideFlags = HideFlags.DontSave }.transform; pivot.SetParent(piece.transform, false); pivot.localPosition = hinge;
            var body = t.Box(cube, pivot, new Vector3(0f, 0f, p.scale.z * 0.5f), Quaternion.identity, p.scale, wood);
            t.sticks.Add(new Stick { pivot = pivot, body = body, open = turn, shut = Quaternion.LookRotation(to), openLength = p.scale.z, shutLength = to.magnitude });
        }
        for (int i = 0; i < 7; i++)
        {
            var at = Quaternion.Euler(0f, i * 51f, 0f) * new Vector3(0f, 0.1f + 0.004f * i, i == 0 ? 0f : 0.16f + 0.06f * (i % 3));
            t.leaves.Add(t.Box(cube, piece.transform, at, Quaternion.Euler(0f, i * 77f, 0f), new Vector3(0.12f, 0.012f, 0.27f), t.leafPaint).gameObject);
        }
        for (int i = 0; i < 8; i++)   // the rope that holds the ends together once it has closed
        {
            var around = Quaternion.Euler(0f, i * 45f, 0f);
            var k = t.Box(cube, piece.transform, around * new Vector3(0f, CageHeight - 0.05f, CageTop + 0.04f), around, new Vector3(0.2f, 0.08f, 0.07f), catalog.hayMaterial).gameObject;
            k.SetActive(false); t.knot.Add(k);
        }
        t.snapped = piece.TrapSprung; t.closed = t.snapped ? 1f : 0f; t.Pose(); t.Update();
    }

    private Transform Box(Mesh cube, Transform parent, Vector3 at, Quaternion turn, Vector3 size, Material paint)
    {
        var go = new GameObject("Trap") { hideFlags = HideFlags.DontSave }; var tr = go.transform; tr.SetParent(parent, false);
        tr.localPosition = at; tr.localRotation = turn; tr.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = cube; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = paint; shown.Add(r);
        return tr;
    }

    private void Pose()
    {
        foreach (var s in sticks)
        {
            float length = Mathf.Lerp(s.openLength, s.shutLength, closed);
            s.pivot.localRotation = Quaternion.Slerp(s.open, s.shut, closed);
            var size = s.body.localScale; size.z = length; s.body.localScale = size; s.body.localPosition = new Vector3(0f, 0f, length * 0.5f);
        }
        foreach (var l in leaves) l.SetActive(closed < 0.5f);
        foreach (var k in knot) k.SetActive(closed > 0.95f);
    }

    private void Update()
    {
        if (piece == null || !piece.IsSpawned) return;
        if (piece.TrapSprung && !snapped) { snapped = true; SkillSounds.Snap(transform.position); ParrySparks.Spawn(transform.position + Vector3.up * 0.3f, 8); }
        float now01 = Mathf.MoveTowards(closed, snapped ? 1f : 0f, Time.deltaTime * 7f);
        if (now01 != closed) { closed = now01; Pose(); }

        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 0.5f; var net = piece.NetworkManager; var me = net != null && net.LocalClient != null ? net.LocalClient.PlayerObject : null;
            localWolf = me != null && me.TryGetComponent(out WolfController w) && w.IsActiveWolf ? w : null;
        }
        bool now = localWolf == null || snapped;
        if (!now) { var to = localWolf.transform.position - transform.position; now = new Vector2(to.x, to.z).magnitude <= piece.TrapSeenFrom; }
        if (now == seen) return;
        seen = now; foreach (var r in shown) if (r != null) r.enabled = seen;
    }

    private void OnDestroy() { if (leafPaint != null) Destroy(leafPaint); }
}
