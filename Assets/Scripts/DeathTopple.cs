using UnityEngine;

/// <summary>
/// When a player dies (the Wolf's claws or hunger) the body falls over like a ragdoll: onto its back or onto one side,
/// picked by the server at the moment of death (Health.FallStyle) so every player sees the same fall. It tips over its
/// feet with gravity-like acceleration, bounces a little when it hits the ground and lies there. On revive it stands again.
///
/// Purely visual and the same maths on every peer. The dead player's collision capsule is switched off, so a lying body
/// does not block others with an invisible standing wall.
/// </summary>
[RequireComponent(typeof(Health))]
[DefaultExecutionOrder(-100)]   // runs before the movement controllers, so a body is solid again before its owner moves it
public class DeathTopple : MonoBehaviour
{
    [Tooltip("Time the body takes to tip over.")]
    [SerializeField] private float fallSeconds = 0.55f;
    [Tooltip("Size of the little rebound when it hits the ground (degrees) and how long it lasts.")]
    [SerializeField] private float bounceDegrees = 9f;
    [SerializeField] private float bounceSeconds = 0.28f;

    private Health health;
    private PlayerCharacter character;
    private CharacterController controller;
    private Transform body;
    private Vector3 baseLocalPosition;
    private Quaternion baseLocalRotation;
    private bool toppled, sawAlive;
    private float toppleStart;

    private void Awake()
    {
        health = GetComponent<Health>();
        character = GetComponent<PlayerCharacter>();
        controller = GetComponent<CharacterController>();
    }

    private Transform FindBody()
    {
        if (TryGetComponent(out WolfController wolf) && wolf.enabled && wolf.BodyVisual != null) return wolf.BodyVisual;
        if (TryGetComponent(out FirstPersonController pig) && pig.BodyVisual != null) return pig.BodyVisual;
        return null;
    }

    private void Update()
    {
        // A player's body is only solid while that player is IN PLAY. One that has not chosen a character yet (waiting on its
        // spawn pad) or that is dead is a ghost: others walk through it and it blocks nothing.
        if (controller == null || character == null || !health.IsSpawned) return;
        bool inPlay = character.HasChosen && health.IsAlive;
        if (controller.enabled != inPlay) controller.enabled = inPlay;
    }

    private void LateUpdate()
    {
        bool dead = health.IsSpawned && character != null && character.HasChosen && !health.IsAlive;

        if (dead && !toppled)
        {
            body = FindBody();
            if (body == null) return;
            toppled = true;
            baseLocalPosition = body.localPosition; baseLocalRotation = body.localRotation;
            // a body that was ALREADY dead the first time we see this player (joined late) is simply lying there
            toppleStart = sawAlive ? Time.time : -999f;
        }
        if (!dead && health.IsSpawned && character != null && character.HasChosen) sawAlive = true;

        if (!dead && toppled)
        {
            toppled = false;
            if (body != null) { body.localPosition = baseLocalPosition; body.localRotation = baseLocalRotation; }
            return;
        }

        if (!toppled || body == null) return;

        float t = Time.time - toppleStart;
        float angle;
        if (t < fallSeconds) { float k = t / fallSeconds; angle = 90f * k * k; }                          // accelerating: gravity
        else if (t < fallSeconds + bounceSeconds) angle = 90f - bounceDegrees * Mathf.Sin(Mathf.PI * (t - fallSeconds) / bounceSeconds);   // rebound
        else angle = 90f;                                                                                  // lying still

        // feet are the pivot; rotate about the horizontal axis of the chosen fall (back / left / right)
        float feetY = controller != null ? controller.center.y - controller.height * 0.5f : -1f;
        Vector3 pivot = new Vector3(0f, feetY, 0f);
        Quaternion fall;
        switch (health.FallStyle)
        {
            case 1: fall = Quaternion.AngleAxis(angle, Vector3.forward); break;    // onto its left side
            case 2: fall = Quaternion.AngleAxis(-angle, Vector3.forward); break;   // onto its right side
            default: fall = Quaternion.AngleAxis(-angle, Vector3.right); break;    // onto its back
        }
        float radius = controller != null ? controller.radius : 0.5f;
        float lift = radius * Mathf.Sin(angle * Mathf.Deg2Rad);                    // a lying capsule rests on its side, not half in the ground
        body.localPosition = pivot + fall * (baseLocalPosition - pivot) + Vector3.up * lift;
        body.localRotation = fall * baseLocalRotation;
    }
}
