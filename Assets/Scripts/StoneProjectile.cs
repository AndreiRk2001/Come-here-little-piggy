using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A thrown stone: it flies with a start speed and real gravity (so a throw has to be aimed above a far target), and it is
/// removed when it touches something. Every peer shows the same flight (the start point and the start velocity are
/// announced by the server). Only the SERVER's copy decides hits: a stone that touches the Wolf takes 5 hit points and slows it
/// (and stuns it when it was thrown with nearly full power); a stone that touches a hanging apple knocks it down.
/// </summary>
public class StoneProjectile : MonoBehaviour
{
    private Vector3 velocity;
    private float gravity, radius, life;
    private bool isServer;
    private ulong throwerId;
    private int damage;
    private float slowSeconds, slowFactor, stunSeconds, sizeFactor = 1f;
    private Material material;
    private Vector3 start;

    public static void Launch(Vector3 position, Vector3 velocity, float gravity, bool isServer, ulong throwerId, int damage, float slowSeconds, float slowFactor, float stunSeconds, float sizeFactor = 1f)
    {
        // built WITHOUT a collider (a collider destroyed "later" would still push the thrower for a frame): the flight is tested with sphere casts
        var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere); var sphereMesh = temp.GetComponent<MeshFilter>().sharedMesh; DestroyImmediate(temp);
        var go = new GameObject("ThrownStone");
        go.AddComponent<MeshFilter>().sharedMesh = sphereMesh; go.AddComponent<MeshRenderer>();
        go.transform.position = position;
        go.transform.localScale = new Vector3(0.34f, 0.26f, 0.3f) * sizeFactor;   // a bit flat, like a stone
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");   // unlit: easy to see in any light, also at night
        var stone = go.AddComponent<StoneProjectile>();
        if (shader != null)
        {
            stone.material = new Material(shader);
            stone.material.SetColor("_BaseColor", new Color(0.42f, 0.44f, 0.5f));
            renderer.sharedMaterial = stone.material;
        }
        stone.velocity = velocity; stone.gravity = gravity; stone.isServer = isServer; stone.throwerId = throwerId;
        stone.damage = damage; stone.slowSeconds = slowSeconds; stone.slowFactor = slowFactor; stone.stunSeconds = stunSeconds; stone.radius = 0.14f * sizeFactor; stone.sizeFactor = sizeFactor;
        stone.start = position;
#if UNITY_EDITOR
        Debug.Log("[stone] launched on " + (isServer ? "the server" : "a client") + " at " + position.ToString("0.0") + " speed " + velocity.magnitude.ToString("0.0"));
#endif
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        life += dt;
        if (life > 6f) { Destroy(gameObject); return; }
        velocity.y -= gravity * dt;
        Vector3 step = velocity * dt;
        float distance = step.magnitude;
        if (distance > 0.0001f)
        {
            var hits = Physics.SphereCastAll(transform.position, radius, step / distance, distance, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                var owner = hit.collider.GetComponentInParent<NetworkObject>();
                if (owner != null && owner.IsPlayerObject && owner.OwnerClientId == throwerId) continue;   // never the thrower itself
                if (isServer) Strike(hit.collider);
#if UNITY_EDITOR
                Debug.Log("[stone] stopped by " + hit.collider.name + " after " + Vector3.Distance(start, hit.point).ToString("0.0") + " m");
#endif
                Destroy(gameObject);
                return;
            }
        }
        if (isServer && (StrikeNearby(transform.position, transform.position + step) || KnockApple(transform.position + step))) { Destroy(gameObject); return; }
        transform.position += step;
        transform.Rotate(300f * dt, 200f * dt, 0f);
    }

    /// <summary>A hanging apple the stone touches falls down (ripe or not: an unripe one cannot be eaten, it is just lost).</summary>
    private bool KnockApple(Vector3 at)
    {
        var trees = FindAnyObjectByType<AppleTrees>();
        return trees != null && trees.ServerKnockDown(at, 0.4f);
    }

    /// <summary>
    /// The server sees a moving Wolf a little behind where its owner (and the stone's flight) sees it, so the Wolf's body is tested
    /// where it is about to be (its recent velocity times a short delay) and along the whole step of the stone, with some room around.
    /// </summary>
    private bool StrikeNearby(Vector3 from, Vector3 to)
    {
        foreach (var c in Physics.OverlapSphere(to, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            var health = c.GetComponentInParent<Health>();
            if (health == null || !health.IsAlive || !health.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) continue;
            if (!health.TryGetComponent(out CharacterController body)) continue;
            Vector3 centre = wolf.transform.position + body.center + wolf.ServerVelocity * 0.12f;
            float half = Mathf.Max(0f, body.height * 0.5f - body.radius);
            Vector3 a = centre + Vector3.up * half, b = centre - Vector3.up * half;
            for (int i = 0; i <= 4; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / 4f);
                float d = DistanceToSegment(p, a, b);
                if (d <= body.radius + 0.35f * sizeFactor) { Strike(c); return true; }
            }
        }
        return false;
    }

    private static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a; float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector3.Distance(p, a + ab * t);
    }

    private void Strike(Collider collider)
    {
        var health = collider.GetComponentInParent<Health>();
        if (health == null || !health.IsAlive) return;
        if (!health.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) return;   // only the Wolf is hurt by stones
        health.TakeDamage(damage, DeathCause.Stones);
        wolf.ServerSlow(slowSeconds, slowFactor);
        wolf.ServerStun(stunSeconds);
        if (stunSeconds > 0f) wolf.ServerHitHard();   // a hard throw makes it let go of a Pig
        if (wolf.TryGetComponent(out WolfAttack wolfAttack)) wolfAttack.ServerCancelBlow();   // a hit breaks the Wolf's breath (and starts its cooldown)
#if UNITY_EDITOR
        Debug.Log("[stone] HIT the Wolf: " + damage + " damage, stun " + stunSeconds + " s");
#endif
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
