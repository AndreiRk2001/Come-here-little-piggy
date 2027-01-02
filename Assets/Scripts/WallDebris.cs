using UnityEngine;

/// <summary>A broken bit of a wall (plank, hay, stone): flies off, lies on the ground for a moment and shrinks away. Display only, without a collider, so it is never in anybody's way.</summary>
public class WallDebris : MonoBehaviour
{
    private Vector3 speed, spin; private float ground, lies, gravity; private bool landed; private Mesh mesh; private Quaternion flat;

    public static void Spawn(Mesh mesh, Material material, Vector3 at, Quaternion rotation, Vector3 speed, float gravity, float lieHeight)
    {
        var go = new GameObject("WallDebris"); go.transform.SetPositionAndRotation(at, rotation * Quaternion.Euler(0f, 0f, Random.Range(-25f, 25f)));
        go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
        var d = go.AddComponent<WallDebris>(); d.mesh = mesh; d.speed = speed; d.gravity = gravity; d.spin = new Vector3(Random.Range(-260f, 260f), Random.Range(-120f, 120f), Random.Range(-200f, 200f)); d.lies = Random.Range(2.5f, 4f);
        var land = at + speed * 0.7f; land.y = at.y;   // about where it comes down: the ground or the floor there
        d.ground = Physics.Raycast(land, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y + lieHeight : at.y - 2f;
        d.flat = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (!landed)
        {
            speed += Vector3.down * gravity * dt; if (gravity < 6f) speed = Vector3.Lerp(speed, new Vector3(Mathf.Sin(Time.time * 4f + lies * 9f) * 0.5f, Mathf.Max(speed.y, -1.5f), speed.z), dt * 2.5f);   /* hay floats down */ transform.position += speed * dt; transform.Rotate(spin * dt, Space.World);
            if (transform.position.y > ground) return;
            landed = true; var p = transform.position; p.y = ground; transform.position = p;
        }
        transform.rotation = Quaternion.Slerp(transform.rotation, flat, dt * 14f); lies -= dt;
        if (lies < 0.5f) transform.localScale = Vector3.one * Mathf.Max(0.01f, lies * 2f);
        if (lies <= 0f) Destroy(gameObject);
    }

    private void OnDestroy() { if (mesh != null) Destroy(mesh); }
}
