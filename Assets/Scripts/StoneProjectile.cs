using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A thrown stone: it flies with a start speed and real gravity (so a throw has to be aimed above a far target), and it is
/// removed when it touches something. Every peer shows the same flight (the start point and the start velocity are
/// announced by the server). Only the SERVER's copy decides hits: a stone that touches the Wolf takes 5 hit points and slows it.
/// </summary>
public class StoneProjectile : MonoBehaviour
{
    private Vector3 velocity;
    private float gravity, radius, life;
    private bool isServer;
    private ulong throwerId;
    private int damage;
    private float slowSeconds, slowFactor;
    private Material material;

    public static void Launch(Vector3 position, Vector3 velocity, float gravity, bool isServer, ulong throwerId, int damage, float slowSeconds, float slowFactor)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(go.GetComponent<Collider>());   // the flight is tested with sphere casts, not with a collider
        go.name = "ThrownStone";
        go.transform.position = position;
        go.transform.localScale = new Vector3(0.26f, 0.2f, 0.24f);   // a bit flat, like a stone
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var stone = go.AddComponent<StoneProjectile>();
        if (shader != null)
        {
            stone.material = new Material(shader);
            stone.material.SetColor("_BaseColor", new Color(0.5f, 0.52f, 0.58f));
            stone.material.SetFloat("_Smoothness", 0.1f);
            renderer.sharedMaterial = stone.material;
        }
        stone.velocity = velocity; stone.gravity = gravity; stone.isServer = isServer; stone.throwerId = throwerId;
        stone.damage = damage; stone.slowSeconds = slowSeconds; stone.slowFactor = slowFactor; stone.radius = 0.14f;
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
                Destroy(gameObject);
                return;
            }
        }
        transform.position += step;
        transform.Rotate(300f * dt, 200f * dt, 0f);
    }

    private void Strike(Collider collider)
    {
        var health = collider.GetComponentInParent<Health>();
        if (health == null || !health.IsAlive) return;
        if (!health.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) return;   // only the Wolf is hurt by stones
        health.TakeDamage(damage, DeathCause.Stones);
        wolf.ServerSlow(slowSeconds, slowFactor);
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
