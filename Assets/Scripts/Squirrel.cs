using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A squirrel (a placeholder cube) running around the forest. The SERVER moves it (its NetworkTransform shows it to
/// everybody): it wanders between random forest points and runs away from the Wolf when the Wolf comes close. If the Wolf
/// reaches it, the squirrel is eaten and SquirrelManager gives the Wolf its buff.
/// </summary>
public class Squirrel : NetworkBehaviour
{
    [SerializeField] private float wanderSpeed = 2.5f;
    [Tooltip("Slower than the Wolf's sprint (6.25 m/s) so it can be caught, but not by much.")]
    [SerializeField] private float fleeSpeed = 5.2f;
    [SerializeField] private float fleeRadius = 12f;
    [Tooltip("The Wolf eats the squirrel when it gets this close.")]
    [SerializeField] private float catchRadius = 1.4f;
    [SerializeField] private float wanderRadius = 14f;

    private ForestZone zone;
    private Vector3 target;
    private float retargetAt;

    private void Update()
    {
        if (!IsServer || !IsSpawned) return;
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

        if (wolfDist <= catchRadius)
        {
            var manager = FindAnyObjectByType<SquirrelManager>();
            if (manager != null) manager.ServerEaten(this);
            else NetworkObject.Despawn(true);
            return;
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

        var next = pos + dir * speed * dt;
        if (!Free(next) || (zone != null && !zone.Contains(next, 0f)))
        {
            PickTarget(pos);
            // try the two sideways directions when fleeing into a tree
            var side = Quaternion.Euler(0f, 90f, 0f) * dir;
            next = pos + side * speed * dt;
            if (!Free(next) || (zone != null && !zone.Contains(next, 0f))) next = pos - side * speed * dt;
            if (!Free(next)) return;
        }
        if (TryGround(next, out float y)) next.y = y + 0.2f;
        transform.SetPositionAndRotation(next, Quaternion.LookRotation(dir == Vector3.zero ? transform.forward : dir));
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    private void PickTarget(Vector3 from)
    {
        retargetAt = Time.time + Random.Range(2f, 5f);
        var candidate = from + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(4f, wanderRadius);
        target = zone != null ? zone.Clamp(candidate) : candidate;
    }

    private static bool Free(Vector3 p)
    {
        foreach (var c in Physics.OverlapSphere(p + Vector3.up * 0.45f, 0.3f, ~0, QueryTriggerInteraction.Ignore))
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
