using UnityEngine;

/// <summary>
/// The dizzy birds and stars that circle above a stunned Wolf's head (visual only; the stun itself is decided by the server
/// and applied by WolfController). Built from simple shapes, parented to the head so they follow it, removed when the stun ends.
/// </summary>
public class StunBirds : MonoBehaviour
{
    private Transform birdRing, starRing;
    private float age, life;
    private Material yellow, orange, white;

    public static void Spawn(Transform head, float seconds)
    {
        if (head == null) return;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        var root = new GameObject("StunBirds");
        root.transform.SetParent(head, false);
        root.transform.localPosition = new Vector3(0f, 0.62f, 0f);
        var birds = root.AddComponent<StunBirds>();
        birds.life = Mathf.Max(0.2f, seconds) + 0.15f;
        Material Make(Color c) { var m = new Material(shader); m.SetColor("_BaseColor", c); return m; }
        birds.yellow = Make(new Color(1f, 0.85f, 0.2f)); birds.orange = Make(new Color(1f, 0.5f, 0.1f)); birds.white = Make(new Color(1f, 1f, 1f));

        birds.birdRing = new GameObject("Birds").transform; birds.birdRing.SetParent(root.transform, false);
        birds.starRing = new GameObject("Stars").transform; birds.starRing.SetParent(root.transform, false);

        for (int i = 0; i < 3; i++)
        {
            var bird = new GameObject("Bird").transform; bird.SetParent(birds.birdRing, false);
            float a = i * Mathf.PI * 2f / 3f;
            bird.localPosition = new Vector3(Mathf.Cos(a), 0.05f * i, Mathf.Sin(a)) * 0.85f;
            bird.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 90f, 0f);   // faces along the circle
            Part(bird, PrimitiveType.Sphere, birds.yellow, Vector3.zero, new Vector3(0.26f, 0.2f, 0.32f));             // body
            Part(bird, PrimitiveType.Sphere, birds.yellow, new Vector3(0f, 0.1f, 0.16f), new Vector3(0.17f, 0.17f, 0.17f));   // head
            Part(bird, PrimitiveType.Sphere, birds.orange, new Vector3(0f, 0.09f, 0.28f), new Vector3(0.06f, 0.05f, 0.1f));    // beak
            Part(bird, PrimitiveType.Sphere, birds.yellow, new Vector3(0.17f, 0.03f, -0.02f), new Vector3(0.18f, 0.03f, 0.2f)); // wings
            Part(bird, PrimitiveType.Sphere, birds.yellow, new Vector3(-0.17f, 0.03f, -0.02f), new Vector3(0.18f, 0.03f, 0.2f));
            Part(bird, PrimitiveType.Sphere, birds.orange, new Vector3(0f, 0.02f, -0.2f), new Vector3(0.07f, 0.03f, 0.14f));   // tail
        }
        for (int i = 0; i < 4; i++)   // stars: small white diamonds
        {
            var star = new GameObject("Star").transform; star.SetParent(birds.starRing, false);
            float a = i * Mathf.PI * 2f / 4f + 0.4f;
            star.localPosition = new Vector3(Mathf.Cos(a), 0.12f * (i % 2 == 0 ? 1 : -1), Mathf.Sin(a)) * 0.62f;
            Part(star, PrimitiveType.Cube, birds.white, Vector3.zero, new Vector3(0.12f, 0.12f, 0.03f));
            star.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Part(star, PrimitiveType.Cube, birds.white, Vector3.zero, new Vector3(0.05f, 0.2f, 0.03f));
        }
    }

    private static void Part(Transform parent, PrimitiveType type, Material material, Vector3 position, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position; go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= life) { Destroy(gameObject); return; }
        birdRing.localRotation = Quaternion.Euler(0f, age * 230f, 0f);
        starRing.localRotation = Quaternion.Euler(0f, -age * 300f, 0f);
        float bob = Mathf.Sin(age * 9f) * 0.04f;
        birdRing.localPosition = new Vector3(0f, bob, 0f);
        starRing.localPosition = new Vector3(0f, -bob, 0f);
        float fade = age > life - 0.15f ? 1f - (age - (life - 0.15f)) / 0.15f : 1f;   // shrink away at the end
        transform.localScale = Vector3.one * Mathf.Max(0.01f, fade);
    }

    private void OnDestroy()
    {
        if (yellow != null) Destroy(yellow);
        if (orange != null) Destroy(orange);
        if (white != null) Destroy(white);
    }
}
