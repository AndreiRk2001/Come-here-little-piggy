using UnityEngine;

/// <summary>
/// Nobody can stay on top of a tree trunk. A CharacterController does not slide off a steep surface by itself, so when it touches
/// the TOP of a trunk (an upward-facing surface of the forest trunk colliders) this pushes it sideways, away from the trunk, for a
/// moment. Together with the pointed top of the trunk collider this stops players from climbing a stone, stepping on a trunk and ending
/// up in a tree where the Wolf cannot reach them. Added to every player at run time (PlayerCharacter).
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class TrunkSlide : MonoBehaviour
{
    [SerializeField] private float slideSpeed = 4f;
    [SerializeField] private float slideSeconds = 0.45f;
    private CharacterController controller;
    private Vector3 direction;
    private float until;

    private void Awake() { controller = GetComponent<CharacterController>(); }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        var parent = hit.collider.transform.parent;
        if (parent == null || parent.name != "ForestTrunkColliders") return;
        if (hit.normal.y < 0.15f) return;   // the side of the trunk: a wall, not a top
        Vector3 away = transform.position - hit.collider.bounds.center; away.y = 0f;
        if (away.sqrMagnitude < 0.0004f) away = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;   // exactly on the tip: any direction
        direction = away.normalized; until = Time.time + slideSeconds;
    }

    private void LateUpdate()
    {
        if (Time.time < until && controller != null && controller.enabled) controller.Move(direction * slideSpeed * Time.deltaTime);
    }
}
