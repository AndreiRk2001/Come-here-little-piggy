using UnityEngine;

/// <summary>
/// Animates the CharacterModel by turning its joints from code (no animation files): a walk / run cycle whose speed and size follow
/// the real speed of the player, a breathing idle, a tail that sways, a jump pose, a crouch that bends the knees (the body is never
/// scaled), the Wolf's top-to-bottom claw slash and a relaxed pose when dead.
///
/// Nothing is sent over the network: every peer works out the same animation from what is already synchronised (the position of
/// the player, its crouch state, its health and the Wolf's attack). The fall on death is done by the Body object itself.
/// </summary>
public class CharacterAnimator : MonoBehaviour
{
    /// <summary>The joints of one model (filled by CharacterModel).</summary>
    public class Rig
    {
        public Transform root, hips, legL, legR, kneeL, kneeR, armL, armR, head, torso;
        public Transform[] tail = new Transform[0];
        public float thighLen, shinLen;   // metres: needed to keep the feet on the ground when the knees bend
    }

    [Header("Walk / run")]
    [Tooltip("Distance covered by one full step cycle (left + right), in metres. Bigger = slower legs for the same speed.")]
    [SerializeField] private float pigStride = 2.4f;
    [SerializeField] private float wolfStride = 4.4f;
    [Tooltip("Leg swing at full walking speed, in degrees.")]
    [SerializeField] private float legSwing = 38f;
    [Tooltip("Arm swing at full walking speed, in degrees.")]
    [SerializeField] private float armSwing = 30f;
    [Tooltip("How much the knee bends while a leg swings forward, in degrees, at full walking speed.")]
    [SerializeField] private float walkKneeBend = 32f;
    [Tooltip("Speed (m/s) at which the swing reaches its full size.")]
    [SerializeField] private float pigFullSpeed = 5f;
    [SerializeField] private float wolfFullSpeed = 5f;
    [Tooltip("How quickly the animation follows speed changes.")]
    [SerializeField] private float blendSpeed = 10f;

    [Header("Crouch (knees bend, the body keeps its size)")]
    [Tooltip("How far the thighs swing forward when fully crouched, in degrees. The shins swing back so the feet stay on the ground.")]
    [SerializeField] private float crouchThighDegrees = 62f;
    [Tooltip("The upper body leans forward this much (degrees) when fully crouched.")]
    [SerializeField] private float crouchLeanDegrees = 14f;

    [Header("Head and body follow the camera")]
    [Tooltip("How far the HEAD may turn away from the body to each side, degrees. The body then turns to catch up, so the neck never twists.")]
    [SerializeField] private float headMaxYaw = 75f;
    [Tooltip("The head looks up and down with the camera, at most this much, degrees.")]
    [SerializeField] private float headMaxPitch = 45f;
    [Tooltip("Body turn speed while standing still (degrees per second); it only starts to turn once the head is this far (idleTurnThreshold) off.")]
    [SerializeField] private float idleTurnSpeed = 160f;
    [SerializeField] private float idleTurnThreshold = 35f;
    [Tooltip("Body turn speed while moving: the body turns to face where the player looks.")]
    [SerializeField] private float movingTurnSpeed = 540f;

    [Header("Idle")]
    [SerializeField] private float breathAmount = 0.02f;
    [SerializeField] private float breathSpeed = 1.8f;

    [Header("Wolf attack: a fast slash from above, down")]
    [Tooltip("Whole swing, seconds (raise, strike, follow-through). The claw picture itself lasts clawRevealSeconds + clawHoldSeconds in WolfAttack.")]
    [SerializeField] private float attackSeconds = 0.36f;
    [Tooltip("Share of the swing spent on the fast downward strike (the arm starts raised: the claw picture appears at the same moment).")]
    [SerializeField, Range(0.2f, 0.8f)] private float strikeShare = 0.45f;
    [Tooltip("Arm angle when raised above the head, and where the strike ends (degrees; 0 = hanging down, -90 = pointing forward, -180 = straight up).")]
    [SerializeField] private float attackRaisedAngle = -165f;
    [SerializeField] private float attackEndAngle = -25f;

    private Rig rig;
    private bool wolf;
    private Health health;
    private WolfAttack wolfAttack;
    private FirstPersonController pigController;
    private WolfController wolfController;
    private Vector3 lastPosition;
    private bool havePosition;
    private float speedForward, speedFlat, verticalSpeed, phase, walkAmount, attackTimer = -1f, clock, attackFromAngle;
    private float bodyYaw, bodyOffset; private bool yawReady;
    private CharacterModel model;
    private BushField bushes;

    public void Bind(Rig newRig, bool isWolf)
    {
        Unbind();
        rig = newRig; wolf = isWolf;
        health = GetComponent<Health>();
        pigController = GetComponent<FirstPersonController>();
        wolfController = GetComponent<WolfController>();
        wolfAttack = GetComponent<WolfAttack>();
        if (wolfAttack != null) wolfAttack.Slashed += OnSlashed;
        model = GetComponent<CharacterModel>();
        yawReady = false; bodyOffset = 0f;
        havePosition = false; attackTimer = -1f;
    }

    public void Unbind()
    {
        if (wolfAttack != null) wolfAttack.Slashed -= OnSlashed;
        wolfAttack = null; rig = null;
    }

    private void OnDestroy() => Unbind();

    private void OnSlashed()
    {
        if (!wolf) return;
        attackTimer = 0f;
        attackFromAngle = rig != null && rig.armR != null ? Mathf.DeltaAngle(0f, rig.armR.localEulerAngles.x) : 0f;
    }

    private float CrouchAmount()
    {
        if (wolf) return wolfController != null ? wolfController.CrouchAmount : 0f;
        return pigController != null ? pigController.CrouchAmount : 0f;
    }

    private void LateUpdate()
    {
        if (rig == null || rig.torso == null) return;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        clock += dt;

        // movement of the player root (the same on every peer)
        var position = transform.position;
        if (havePosition)
        {
            var delta = position - lastPosition;
            if (delta.magnitude < 3f)   // a teleport (respawn, relocation) is not a run
            {
                var flat = new Vector3(delta.x, 0f, delta.z) / dt;
                float k = 1f - Mathf.Exp(-blendSpeed * dt);
                speedFlat = Mathf.Lerp(speedFlat, Mathf.Min(flat.magnitude, 14f), k);
                speedForward = Mathf.Lerp(speedForward, Mathf.Clamp(Vector3.Dot(flat, transform.forward), -14f, 14f), k);
                verticalSpeed = Mathf.Lerp(verticalSpeed, delta.y / dt, k);
            }
        }
        lastPosition = position; havePosition = true;

        bool alive = health == null || !health.IsSpawned || health.IsAlive;

        // A Pig in a bush is hidden: only its ears stay visible (everybody works this out from the position, nothing is sent).
        if (!wolf && model != null)
        {
            if (bushes == null) bushes = FindAnyObjectByType<BushField>();
            model.SetHidden(alive && bushes != null && bushes.IsInside(transform.position));
        }

        // Body and head: the body follows the camera with a delay, the head shows the rest. All angles are normalised to -180..180,
        // so however many times the player spins, the body takes the short way round and the head never turns more than headMaxYaw.
        float rootYaw = transform.eulerAngles.y;
        if (!yawReady) { bodyYaw = rootYaw; yawReady = true; }
        float remaining = Mathf.DeltaAngle(bodyYaw, rootYaw);
        float turn = speedFlat > 0.4f ? movingTurnSpeed : (Mathf.Abs(remaining) > idleTurnThreshold ? idleTurnSpeed : 0f);
        if (Mathf.Abs(remaining) > headMaxYaw) turn = Mathf.Max(turn, 200f + (Mathf.Abs(remaining) - headMaxYaw) * 10f);   // never let the neck over-twist
        if (!alive) { bodyYaw = rootYaw; turn = 0f; }
        bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, rootYaw, turn * dt);
        bodyOffset = Mathf.DeltaAngle(rootYaw, bodyYaw);
        if (rig.root != null) rig.root.localRotation = Quaternion.Euler(0f, bodyOffset, 0f);
        float headYaw = Mathf.Clamp(-bodyOffset, -headMaxYaw, headMaxYaw);
        float lookPitch = 0f;
        if (alive) lookPitch = Mathf.Clamp(wolf ? (wolfController != null ? wolfController.SyncedPitch : 0f) : (pigController != null ? pigController.SyncedPitch : 0f), -headMaxPitch, headMaxPitch);
        float crouch = alive ? CrouchAmount() : 0f;
        float fullSpeed = wolf ? wolfFullSpeed : pigFullSpeed;
        float targetWalk = alive ? Mathf.Clamp(speedFlat / Mathf.Max(0.1f, fullSpeed), 0f, 1.35f) : 0f;
        walkAmount = Mathf.Lerp(walkAmount, targetWalk, 1f - Mathf.Exp(-blendSpeed * dt));
        float stride = wolf ? wolfStride : pigStride;
        phase += (alive ? speedForward : 0f) / stride * Mathf.PI * 2f * dt;
        bool airborne = alive && Mathf.Abs(verticalSpeed) > 1.5f;

        float step = Mathf.Sin(phase);
        float swingScale = 1f - 0.5f * crouch;                      // shorter steps when crouched
        float legAngle = step * legSwing * walkAmount * swingScale;
        float armAngle = -step * armSwing * walkAmount;

        float legL = legAngle, legR = -legAngle, armL = armAngle, armR = -armAngle;
        float kneeL = walkKneeBend * walkAmount * Mathf.Max(0f, Mathf.Cos(phase)) * swingScale;
        float kneeR = walkKneeBend * walkAmount * Mathf.Max(0f, -Mathf.Cos(phase)) * swingScale;
        float armRoll = 0f;
        if (airborne) { legL = -22f; legR = 14f; kneeL = 35f; kneeR = 10f; armL = -20f; armR = -20f; armRoll = 22f; }   // a simple jump pose
        if (!alive) { legL = legR = armL = armR = kneeL = kneeR = 0f; }

        // crouch: the thighs swing forward, the shins back, the hips go down; the feet stay where they are
        float thighRad = crouch * crouchThighDegrees * Mathf.Deg2Rad, shinRad = 0f, drop = 0f;
        if (rig.thighLen > 0f && rig.shinLen > 0f && crouch > 0.001f)
        {
            shinRad = Mathf.Asin(Mathf.Clamp(rig.thighLen * Mathf.Sin(thighRad) / rig.shinLen, -1f, 1f));
            drop = (rig.thighLen + rig.shinLen) - (rig.thighLen * Mathf.Cos(thighRad) + rig.shinLen * Mathf.Cos(shinRad));
        }
        float thighDeg = -thighRad * Mathf.Rad2Deg, crouchKnee = (thighRad + shinRad) * Mathf.Rad2Deg;
        if (rig.hips != null) rig.hips.localPosition = new Vector3(0f, -drop, 0f);

        // idle: slow breathing and a small head movement
        float breath = Mathf.Sin(clock * breathSpeed);
        float idleWeight = alive ? 1f - Mathf.Clamp01(walkAmount) : 0f;

        // the Wolf's slash: the arm starts raised (the claw picture appears at once) and cuts down fast, then settles
        float attackArm = 0f, attackLean = 0f; float attackWeight = 0f;
        if (attackTimer >= 0f)
        {
            attackTimer += dt;
            float total = Mathf.Max(0.1f, attackSeconds);
            float k = attackTimer / total;
            if (k >= 1f) attackTimer = -1f;
            else
            {
                float strike = Mathf.Clamp01(strikeShare);
                float pose;
                if (k < strike) { float e = k / strike; e = 1f - (1f - e) * (1f - e) * (1f - e); pose = Mathf.Lerp(attackRaisedAngle, attackEndAngle, e); }     // fast, ending slowly
                else { float e = (k - strike) / (1f - strike); pose = Mathf.Lerp(attackEndAngle, 0f, e * e); }                                              // recover
                float blendIn = Mathf.SmoothStep(0f, 1f, attackTimer / 0.05f);                                                                           // no snap at the very first frame
                attackArm = Mathf.Lerp(attackFromAngle, pose, blendIn);
                attackLean = (k < strike ? Mathf.Sin(k / strike * Mathf.PI * 0.5f) : Mathf.Cos((k - strike) / (1f - strike) * Mathf.PI * 0.5f)) * 16f;
                attackWeight = 1f;
            }
        }

        Set(rig.legL, legL + thighDeg, 0f, 0f); Set(rig.legR, legR + thighDeg, 0f, 0f);
        Set(rig.kneeL, kneeL + crouchKnee, 0f, 0f); Set(rig.kneeR, kneeR + crouchKnee, 0f, 0f);
        float crouchArm = -crouch * 22f;
        Set(rig.armL, armL + crouchArm + (attackWeight > 0f ? 18f : 0f), 0f, -armRoll);
        Set(rig.armR, attackWeight > 0f ? attackArm : armR + crouchArm, attackWeight > 0f ? -8f : 0f, armRoll);
        if (rig.torso != null)
        {
            rig.torso.localScale = new Vector3(1f, 1f + breath * breathAmount * idleWeight, 1f + breath * breathAmount * 0.5f * idleWeight);
            rig.torso.localRotation = Quaternion.Euler(attackLean + crouch * crouchLeanDegrees + Mathf.Abs(step) * 3f * walkAmount, 0f, step * 3f * walkAmount);
        }
        if (rig.head != null)
            rig.head.localRotation = Quaternion.Euler(Mathf.Sin(clock * 0.9f) * 3f * idleWeight - attackLean * 0.5f - crouch * crouchLeanDegrees * 0.8f + lookPitch, headYaw + Mathf.Sin(clock * 0.6f) * 6f * idleWeight, 0f);

        // tail: a wave along the segments, bigger when running
        for (int i = 0; i < rig.tail.Length; i++)
        {
            if (rig.tail[i] == null) continue;
            float wave = Mathf.Sin(clock * (2.2f + walkAmount * 2f) - i * 0.9f);
            rig.tail[i].localRotation = Quaternion.Euler(Mathf.Sin(clock * 1.1f - i) * 6f + (airborne ? -12f : 0f) + crouch * 10f, wave * (14f + 14f * walkAmount), 0f);
        }
    }

    private static void Set(Transform t, float pitch, float yaw, float roll)
    {
        if (t != null) t.localRotation = Quaternion.Euler(pitch, yaw, roll);
    }
}
