using UnityEngine;

/// <summary>
/// The look of a built firepit: flames as high as there is wood left, a glow, and only dark logs when it is out. Whether it burns is decided by the placed piece
/// (BuildingPiece: wood, E, the Wolf's breath); GreatFire asks it for warmth on a freezing night. Added in code to the placed piece.
/// </summary>
public class Firepit : MonoBehaviour
{
    private Light glow; private BuildingPiece piece; private readonly Transform[] flames = new Transform[3]; private readonly Vector3[] full = { new Vector3(0.55f, 1.15f, 0.55f), new Vector3(0.35f, 0.7f, 0.35f), new Vector3(0.35f, 0.7f, 0.35f) };
    public BuildingPiece Piece => piece;
    public bool Burns => piece != null && piece.FireLit;

    public static void Add(BuildingPiece piece)
    {
        var fire = FindAnyObjectByType<GreatFire>(); var f = piece.gameObject.AddComponent<Firepit>(); f.piece = piece;
        if (fire == null) return;
        for (int i = 0; i < 3; i++)
        {
            var go = new GameObject("Flame") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(piece.transform, false); f.flames[i] = go.transform;
            go.transform.localPosition = i == 0 ? new Vector3(0f, 0.16f, 0f) : new Vector3(i == 1 ? 0.2f : -0.17f, 0.14f, i == 1 ? 0.1f : -0.13f); go.transform.localScale = Vector3.one * 0.01f;
            go.AddComponent<MeshFilter>().sharedMesh = fire.FlameMesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = fire.FlameMaterial; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var l = new GameObject("Glow") { hideFlags = HideFlags.DontSave }; l.transform.SetParent(piece.transform, false); l.transform.localPosition = new Vector3(0f, piece.IsCauldron ? 0.42f : 1f, 0f);   // under the pot of a cauldron
        f.glow = l.AddComponent<Light>(); f.glow.type = LightType.Point; f.glow.color = new Color(1f, 0.58f, 0.24f); f.glow.range = 9f; f.glow.intensity = 0f; f.glow.shadows = LightShadows.Soft; f.glow.shadowNearPlane = 0.2f;   // walls stop the light: a fire inside a house must not show through them
    }

    private void Update()
    {
        float size = Burns ? Mathf.Lerp(0.45f, 1f, piece.FireFuel / 60f) : 0f;   // the last minute it gets smaller and smaller
        for (int i = 0; i < 3; i++)
        {
            if (flames[i] == null) continue;
            flames[i].localScale = Vector3.Lerp(flames[i].localScale, full[i] * size * (piece.IsCauldron ? 0.6f : 1f), Time.deltaTime * (size > 0f ? 4f : 10f)); bool on = size > 0f || flames[i].localScale.y > 0.03f;
            if (flames[i].gameObject.activeSelf != on) flames[i].gameObject.SetActive(on);
        }
        if (glow != null) glow.intensity = Mathf.Lerp(glow.intensity, FarShare() * size * (2f + 0.8f * Mathf.PerlinNoise(Time.time * 5f, transform.position.x)), Time.deltaTime * 8f);
    }

    private float walled, nextWallLook; private UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset pipeline;

    /// <summary>
    /// Shadows are only drawn up to the shadow distance of the graphics preset; farther away the light would pass through walls again. So seen from there
    /// the light is taken down by the share of the surroundings that is walled (an open fire on the plain keeps all of it).
    /// </summary>
    private float FarShare()
    {
        if (Time.time >= nextWallLook)
        {
            nextWallLook = Time.time + 1f; int hits = 0;
            for (int i = 0; i < 8; i++)
                if (Physics.Raycast(transform.position + Vector3.up, Quaternion.Euler(0f, i * 45f + 10f, 0f) * Vector3.forward, out var hit, glow.range, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<BuildingPiece>() != null) hits++;
            walled = hits / 8f;
            pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        }
        var nm = Unity.Netcode.NetworkManager.Singleton; var me = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        if (me == null || pipeline == null || walled <= 0f) return 1f;
        float far = Mathf.InverseLerp(pipeline.shadowDistance * 0.65f, pipeline.shadowDistance * 0.85f, Vector3.Distance(me.transform.position, transform.position));
        return 1f - far * walled;
    }

    /// <summary>Does this look go through the fire? (Its flames have no collider, and the stones are low.)</summary>
    public bool Looked(Ray ray, float reach, out float distance)
    {
        bool pot = piece != null && piece.IsCauldron; var middle = transform.position + Vector3.up * (pot ? 0.75f : 0.45f); distance = Vector3.Dot(middle - ray.origin, ray.direction);
        return distance > 0f && distance <= reach && Vector3.Distance(ray.GetPoint(distance), middle) < (pot ? 0.75f : 0.62f);
    }
}
