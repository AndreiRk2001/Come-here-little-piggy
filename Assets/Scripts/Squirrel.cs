using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A squirrel (its look is SquirrelLook) running around the forest. The SERVER moves it (its NetworkTransform shows it to
/// everybody): it wanders between random forest points and runs away from the Wolf when the Wolf comes close. If the Wolf
/// SLASHES it (WolfAttack decides that, on the server), the squirrel is eaten and SquirrelManager gives the Wolf its buff.
/// </summary>
public class Squirrel : NetworkBehaviour
{
    [SerializeField] private float wanderSpeed = 2.5f;
    [Tooltip("Slower than the Wolf's sprint (6.25 m/s) so it can be caught, but not by much.")]
    [SerializeField] private float fleeSpeed = 5.2f;
    [SerializeField] private float fleeRadius = 12f;
    [SerializeField] private float wanderRadius = 14f;

    private void Awake() { if (GetComponent<SquirrelLook>() == null) gameObject.AddComponent<SquirrelLook>(); }

    private bool caught;
    /// <summary>True from the moment a slash hit this squirrel until it is removed (a little later).</summary>
    public bool Caught => caught;

    /// <summary>Server: the squirrel was slashed. It stops, flashes white on every screen, and is removed after "seconds".</summary>
    public void ServerCatch(float seconds)
    {
        if (!IsServer || !IsSpawned || caught) return;
        caught = true;
        FlashRpc(seconds);
        Invoke(nameof(RemoveNow), seconds);
    }

    private void RemoveNow() { if (IsServer && IsSpawned) NetworkObject.Despawn(true); }

    [Rpc(SendTo.Everyone)]
    private void FlashRpc(float seconds) { StartCoroutine(Flash(seconds)); }

    private System.Collections.IEnumerator Flash(float seconds)
    {
        var renderers = GetComponentsInChildren<Renderer>();
        var originals = new Material[renderers.Length][];
        for (int i = 0; i < renderers.Length; i++) originals[i] = renderers[i].sharedMaterials;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        var white = shader != null ? new Material(shader) : null;
        if (white != null) white.SetColor("_BaseColor", new Color(0.6f, 0.6f, 0.63f));
        float t = 0f; bool on = false;
        while (t < seconds)
        {
            bool shouldBeWhite = ((int)(t / 0.06f) % 2) == 0;   // blinks white
            if (shouldBeWhite != on && white != null)
            {
                on = shouldBeWhite;
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) { var arr = renderers[i].sharedMaterials; for (int m = 0; m < arr.Length; m++) arr[m] = on ? white : originals[i][m]; renderers[i].sharedMaterials = arr; }
            }
            t += Time.deltaTime; yield return null;
        }
        for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) renderers[i].sharedMaterials = originals[i];
        if (white != null) Destroy(white);
    }

    private ForestZone zone;
    private Vector3 target;
    private float retargetAt;

    private void Update()
    {
        if (!IsServer || !IsSpawned || caught) return;
        if (zone == null) zone = FindAnyObjectByType<ForestZone>();
        float dt = Time.deltaTime;
        var pos = transform.position;

        // nearest living Wolf
        Vector3 wolfPos = default; float wolfDist = float.MaxValue;
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p == null || !p.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) continue;
            if (p.TryGetComponent(out Health h) && !h.IsAlive) continue;
            var flat = p.transform.position - pos; flat.y = 0f;
            if (flat.magnitude < wolfDist) { wolfDist = flat.magnitude; wolfPos = p.transform.position; }
        }

        Vector3 dir; float speed;
        if (wolfDist < fleeRadius)
        {
            dir = pos - wolfPos; dir.y = 0f; dir.Normalize();
            // dodge sideways a little so it does not run in a perfectly straight line
            dir = Quaternion.Euler(0f, Mathf.Sin(Time.time * 3f + NetworkObjectId) * 35f, 0f) * dir;
            speed = fleeSpeed;
        }
        else
        {
            if (Time.time >= retargetAt || Flat(target - pos).magnitude < 0.7f) PickTarget(pos);
            dir = Flat(target - pos).normalized; speed = wanderSpeed;
        }

        // Only steps to where the Wolf can follow: inside the zone and not into a nook too narrow for it. If the way is blocked, turn aside little by little.
        Vector3 next = pos; bool found = false;
        if (zone != null && !InZone(pos)) { dir = Flat(zone.Clamp(pos * 0.97f, zone.WolfInset + 1.5f) - pos).normalized; next = pos + dir * fleeSpeed * dt; found = true; }   // it got out somehow: straight back in
        bool tight = !Free(pos, WolfWidth);
        for (int i = 0; i < TryAngles.Length && !found; i++)
        {
            var way = Quaternion.Euler(0f, TryAngles[i], 0f) * dir; var step = pos + way * speed * dt;
            if (!InZone(step) || !Free(step, tight ? 0.3f : WolfWidth)) continue;
            next = step; dir = way; found = true;
            if (i > 0) retargetAt = Mathf.Min(retargetAt, Time.time + 0.4f);   // the old target is behind something
        }
        if (!found) { PickTarget(pos); return; }
        if (TryGround(next, out float y)) next.y = y + 0.2f;
        transform.SetPositionAndRotation(next, Quaternion.LookRotation(dir == Vector3.zero ? transform.forward : dir));
    }

    private static readonly float[] TryAngles = { 0f, 40f, -40f, 80f, -80f, 120f, -120f, 180f };
    private const float WolfWidth = 0.55f;   // the Wolf's body is this wide around its middle: the squirrel keeps to gaps the Wolf fits through

    /// <summary>Where a squirrel may be: in the forest, off the fog band and a good step inside the outer edge of the map.</summary>
    private bool InZone(Vector3 p) => zone == null || (zone.Contains(p, 0f, zone.WolfInset + 0.6f) && Mathf.Abs(p.x - zone.Center.x) <= zone.OuterHalfExtent - 1f && Mathf.Abs(p.z - zone.Center.y) <= zone.OuterHalfExtent - 1f);

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    private void PickTarget(Vector3 from)
    {
        retargetAt = Time.time + Random.Range(2f, 5f);
        var candidate = from + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(4f, wanderRadius);
        target = zone != null ? zone.Clamp(candidate, zone.WolfInset + 0.6f) : candidate;   // a squirrel never goes into or through the fog: the Wolf could not follow
    }

    private static bool Free(Vector3 p, float radius)
    {
        foreach (var c in Physics.OverlapSphere(p + Vector3.up * (radius + 0.15f), radius, ~0, QueryTriggerInteraction.Ignore))
            if (c.gameObject.name != "Ground" && c.GetComponentInParent<Squirrel>() == null && c.GetComponentInParent<PlayerCharacter>() == null) return false;
        return true;
    }

    private static bool TryGround(Vector3 p, out float y)
    {
        y = 0f;
        foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 60f, p.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.gameObject.name == "Ground") { y = hit.point.y; return true; }
        return false;
    }
}
