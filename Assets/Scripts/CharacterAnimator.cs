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
        public GameObject toolBuild, toolSledge, toolStone, toolShield;
        public Transform cape;   // the wolf fur, worn on a Pig's back   // the Pig tools (inactive until selected)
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

    [Header("Hiding in a bush")]
    [Tooltip("A hidden Pig also sinks this far (metres) into the bush, so its ears come out of the leaves instead of floating above them.")]
    [SerializeField] private float hiddenSink = 0.5f;
    [Tooltip("How far the ear bases are ABOVE the leaves (negative = below them, so the ears come out of the leaves). The ears are about 0.2 m tall.")]
    [SerializeField] private float earRise = -0.06f;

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
    private float superBlend;
    [Tooltip("Pitch of the right arm while a Pig holds a stone (-90 = straight out in front).")]
    [SerializeField] private float StoneArm = -75f;
    private float gallopPhase;
    [Header("Super sprint gallop (a running dog)")]
    [Tooltip("How far the body leans forward (90 = horizontal).")]
    [SerializeField] private float gallopLean = 78f;
    [SerializeField] private float gallopFrontSwing = 34f;
    [SerializeField] private float gallopHindSwing = 30f;
    [Tooltip("How far the hips go down on four legs, so the front legs reach the ground.")]
    [SerializeField] private float gallopHipDrop = 0.6f;
    [Tooltip("Strides per second at full speed.")]
    [SerializeField] private float galloprate = 2.8f;
    private float buildSwingT = -1f, buildLean;
    [Header("Tools in hand")]
    [Tooltip("The arm pose (pitch, roll) of the two arms while a Pig holds the sledgehammer.")]
    [SerializeField] private float SledgeArmL = -59f, SledgeArmR = -90f, SledgeRollL = 19f, SledgeRollR = -19f;
    [Tooltip("How long the hammering animation lasts when a piece is built.")]
    [SerializeField] private float buildSwingSeconds = 0.55f;
    [Tooltip("Pitch of the right arm while it holds the small hammer (-90 = straight out in front).")]
    [SerializeField] private float BuildArmRest = -62f;
    /// <summary>Called (on every peer) when this Pig has just built something: a quick hammer blow.</summary>
    public void PlayBuildSwing() { buildSwingT = 0f; }
    /// <summary>The head joint (for things that follow the head, like the stun birds).</summary>
    public Transform HeadTransform => rig != null ? rig.head : null;
    private bool hiddenNow; private float sinkAmount; private int hiddenBushIndex = -1; private float sinkDepth;
    private const float PigEarBaseHeight = 1.93f;   // height of the ear bases above the feet when standing (CharacterModel)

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

    private void LateUpdate() { Animate(); PlaceEarsInHay(); }

    private readonly System.Collections.Generic.List<(Transform ear, Vector3 position, Quaternion rotation, Vector3 scale)> movedEars = new System.Collections.Generic.List<(Transform, Vector3, Quaternion, Vector3)>();
    [Tooltip("How much bigger the ears are while they stick out of a hay pile, so they can be noticed.")]
    [SerializeField] private float earHayScale = 1.6f;

    /// <summary>A Pig in a hay pile: the ears do not sit over the pile, they come out of one side of it. They go back on the head when it leaves.</summary>
    private void PlaceEarsInHay()
    {
        bool inHay = hiddenNow && model != null && pigController != null && pigController.HiddenPile != null;
        if (!inHay)
        {
            foreach (var moved in movedEars) if (moved.ear != null) { moved.ear.SetLocalPositionAndRotation(moved.position, moved.rotation); moved.ear.localScale = moved.scale; }
            movedEars.Clear(); return;
        }
        var ears = model.EarTransforms;
        if (movedEars.Count != ears.Count || (ears.Count > 0 && movedEars[0].ear != ears[0])) { movedEars.Clear(); foreach (var e in ears) movedEars.Add((e, e.localPosition, e.localRotation, e.localScale)); }
        var pile = pigController.HiddenPile; float side = pile.NetworkObjectId * 137.5f % 360f;   // the same side on every screen, another one for each pile
        for (int i = 0; i < ears.Count; i++)
        {
            HayPileLook.EarSpot(i, side, out Vector3 at, out Quaternion turn);
            ears[i].SetPositionAndRotation(pile.transform.position + at, turn); ears[i].localScale = movedEars[i].scale * earHayScale;
        }
    }

    private void Animate()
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

        // A Pig hiding in a bush (it pressed E): only its ears stay visible. The state is synchronised by the server.
        if (!wolf && model != null && pigController != null)
        {
            if (bushes == null) bushes = FindAnyObjectByType<BushField>();
            hiddenNow = alive && pigController.IsHiding;
            hiddenBushIndex = pigController.HiddenBush;
            model.SetHidden(hiddenNow);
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

        // the tool in the hands (the slot is synchronised, so everybody sees it): a small hammer in the right hand, or a sledgehammer in both
        int held = !wolf && pigController != null && alive ? pigController.HeldSlot : -1;
        if (rig.toolBuild != null && rig.toolBuild.activeSelf != (held == 0)) rig.toolBuild.SetActive(held == 0);
        if (rig.toolSledge != null && rig.toolSledge.activeSelf != (held == 1)) rig.toolSledge.SetActive(held == 1);
        if (rig.toolStone != null && rig.toolStone.activeSelf != (held == 2 && !pigController.ShieldUp)) rig.toolStone.SetActive(held == 2 && !pigController.ShieldUp);
        if (rig.cape != null)
        {
            bool furOn = !wolf && pigController != null && alive && pigController.FurActive;
            if (rig.cape.gameObject.activeSelf != furOn) rig.cape.gameObject.SetActive(furOn);
            if (furOn) rig.cape.localRotation = Quaternion.Euler(8f + walkAmount * 30f + Mathf.Sin(clock * 9f) * 6f * walkAmount, 0f, Mathf.Sin(clock * 5f) * 3f * walkAmount);   // it streams out behind a running Pig
        }
        float rollL = -armRoll, rollR = armRoll;
        bool shieldOn = !wolf && pigController != null && alive && pigController.ShieldUp; if (rig.toolShield != null && rig.toolShield.activeSelf != shieldOn) rig.toolShield.SetActive(shieldOn);
        if (held != 0 && held != 2) { buildSwingT = -1f; buildLean = 0f; }
        if (held == 1) { armL = SledgeArmL + armL * 0.1f; armR = SledgeArmR + armR * 0.1f; rollL = SledgeRollL; rollR = SledgeRollR; }   // both hands on the handle, across the body
        else if (held == 2)
        {
            // the stone is held out in front, ready to throw; a throw uses the same raise-and-strike swing as the hammer (placeholder)
            float pose = StoneArm;
            if (buildSwingT >= 0f)
            {
                buildSwingT += dt;
                float k = buildSwingT / Mathf.Max(0.1f, buildSwingSeconds);
                if (k >= 1f) buildSwingT = -1f;
                else if (k < 0.42f) pose = Mathf.Lerp(StoneArm, -150f, Mathf.SmoothStep(0f, 1f, k / 0.42f));
                else if (k < 0.6f) pose = Mathf.Lerp(-150f, -40f, (k - 0.42f) / 0.18f);
                else pose = Mathf.Lerp(-40f, StoneArm, Mathf.SmoothStep(0f, 1f, (k - 0.6f) / 0.4f));
                buildLean = k < 0.42f ? 0f : (k < 0.6f ? 10f : Mathf.Lerp(10f, 0f, (k - 0.6f) / 0.4f));
            }
            armR = pose + armR * 0.1f; rollR = 0f;
        }
        else if (held == 0)
        {
            // the small hammer is held out in front of the belly; when something is built it is raised and brought down
            float pose = BuildArmRest;
            if (buildSwingT >= 0f)
            {
                buildSwingT += dt;
                float k = buildSwingT / Mathf.Max(0.1f, buildSwingSeconds);
                if (k >= 1f) buildSwingT = -1f;
                else if (k < 0.42f) pose = Mathf.Lerp(BuildArmRest, -150f, Mathf.SmoothStep(0f, 1f, k / 0.42f));            // raise
                else if (k < 0.6f) pose = Mathf.Lerp(-150f, -40f, (k - 0.42f) / 0.18f);                                    // the blow
                else pose = Mathf.Lerp(-40f, BuildArmRest, Mathf.SmoothStep(0f, 1f, (k - 0.6f) / 0.4f));                  // back
                buildLean = k < 0.42f ? 0f : (k < 0.6f ? 10f : Mathf.Lerp(10f, 0f, (k - 0.6f) / 0.4f));
            }
            armR = pose + armR * 0.1f; rollR = 0f;   // no roll: the hammer stays held out in front, across the body, not against the belly
        }

        if (!wolf && pigController != null && alive && pigController.CarriesBucket) { armL = armR = -58f; rollL = 12f; rollR = -12f; }   // both hands on the bucket
        if (shieldOn) { armR = -82f; rollR = -14f; }   // the shield in front of the body

        // SUPER SPRINT: the Wolf gallops like a dog: body nearly horizontal, all four legs on the ground, the head forward.
        float superTarget = (wolf && alive && wolfController != null && wolfController.IsSuper) ? 1f : 0f;
        superBlend = Mathf.MoveTowards(superBlend, superTarget, (superTarget > superBlend ? 6f : 1.4f) * dt);   // it gets up slowly after the run
        float torsoLean = 0f, headCounter = 0f;
        if (superBlend > 0.001f)
        {
            gallopPhase += dt * Mathf.PI * 2f * Mathf.Lerp(1.2f, galloprate, Mathf.Clamp01(speedFlat / 6f));
            float g = gallopPhase;
            torsoLean = superBlend * (gallopLean + 5f * Mathf.Sin(g * 2f));   // the whole upper body (hips group: arms, head, torso) tips forward, the spine bobs with every stride
            headCounter = -torsoLean + superBlend * 14f;                                              // the head stays up and looks ahead
            // front legs (the arms) reach forward and pull back together, a little apart; hind legs push the same way, half a stride later
            float frontL = Mathf.Sin(g) * gallopFrontSwing, frontR = Mathf.Sin(g + 0.45f) * gallopFrontSwing;
            float hindL = Mathf.Sin(g + 3.0f) * gallopHindSwing, hindR = Mathf.Sin(g + 3.45f) * gallopHindSwing;
            armL = Mathf.Lerp(armL, -gallopLean + frontL, superBlend); armR = Mathf.Lerp(armR, -gallopLean + frontR, superBlend);
            rollL = Mathf.Lerp(rollL, 0f, superBlend); rollR = Mathf.Lerp(rollR, 0f, superBlend);
            legL = Mathf.Lerp(legL, -gallopLean + hindL, superBlend); legR = Mathf.Lerp(legR, -gallopLean + hindR, superBlend);
            kneeL = Mathf.Lerp(kneeL, 20f + Mathf.Max(0f, Mathf.Cos(g + 3.0f)) * 55f, superBlend); kneeR = Mathf.Lerp(kneeR, 20f + Mathf.Max(0f, Mathf.Cos(g + 3.45f)) * 55f, superBlend);
        }
        float legCrouch = crouch * (1f - 0.65f * superBlend);   // on four legs the hips stay higher than in a squat
        // crouch: the thighs swing forward, the shins back, the hips go down; the feet stay where they are
        float thighRad = legCrouch * crouchThighDegrees * Mathf.Deg2Rad, shinRad = 0f, drop = 0f;
        if (rig.thighLen > 0f && rig.shinLen > 0f && crouch > 0.001f)
        {
            shinRad = Mathf.Asin(Mathf.Clamp(rig.thighLen * Mathf.Sin(thighRad) / rig.shinLen, -1f, 1f));
            drop = (rig.thighLen + rig.shinLen) - (rig.thighLen * Mathf.Cos(thighRad) + rig.shinLen * Mathf.Cos(shinRad));
        }
        float thighDeg = -thighRad * Mathf.Rad2Deg, crouchKnee = (thighRad + shinRad) * Mathf.Rad2Deg;
        sinkAmount = Mathf.MoveTowards(sinkAmount, hiddenNow ? 1f : 0f, 4f * dt);
        // the hidden Pig sinks so that the bases of its ears sit just under the top of THIS bush: the ears come out of the leaves
        // The hidden Pig sinks until the bases of BOTH ears are a little under the real leaves at the place where each ear stands.
        // This is measured every frame from the ears themselves, so it holds for every bush size and shape and for whatever the head does.
        if (hiddenNow && model != null && sinkAmount > 0.99f && !pigController.InPile)
        {
            float worst = float.MinValue;
            foreach (var ear in model.EarTransforms)
            {
                worst = Mathf.Max(worst, ear.position.y - (pigController.CoverHeight(ear.position) + earRise));
            }
            if (worst > float.MinValue) sinkDepth = Mathf.Clamp(sinkDepth + worst * 0.5f, 0f, 1.6f);
        }
        else if (!hiddenNow) sinkDepth = hiddenSink;   // the starting guess for the next time
        if (rig.hips != null) rig.hips.localPosition = new Vector3(0f, -drop - sinkDepth * sinkAmount - superBlend * gallopHipDrop, 0f);
        if (rig.hips != null) rig.hips.localRotation = Quaternion.Euler(torsoLean, 0f, 0f);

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
        // super sprint: the Wolf runs on four legs: the body leans far forward and the arms reach to the ground like front legs
        float crouchArm = -crouch * 22f * (1f - superBlend);
        Set(rig.armL, armL + crouchArm + (attackWeight > 0f ? 18f : 0f), 0f, rollL);
        Set(rig.armR, attackWeight > 0f ? attackArm : armR + crouchArm, attackWeight > 0f ? -8f : 0f, rollR);
        if (rig.torso != null)
        {
            rig.torso.localScale = new Vector3(1f, 1f + breath * breathAmount * idleWeight, 1f + breath * breathAmount * 0.5f * idleWeight);
            rig.torso.localRotation = Quaternion.Euler(attackLean + buildLean + crouch * (1f - superBlend) * crouchLeanDegrees + Mathf.Abs(step) * 3f * walkAmount, 0f, step * 3f * walkAmount);
        }
        if (rig.head != null)
            rig.head.localRotation = Quaternion.Euler(headCounter + Mathf.Sin(clock * 0.9f) * 3f * idleWeight - attackLean * 0.5f - crouch * (1f - superBlend) * crouchLeanDegrees * 0.8f + lookPitch, headYaw + Mathf.Sin(clock * 0.6f) * 6f * idleWeight, 0f);

        // tail: a wave along the segments, bigger when running
        for (int i = 0; i < rig.tail.Length; i++)
        {
            if (rig.tail[i] == null) continue;
            // a single stiff piece at 135 degrees to the body, completely static (no wagging, also not while running)
            rig.tail[i].localRotation = Quaternion.Euler(-45f, 0f, 0f);
        }
    }

    private static void Set(Transform t, float pitch, float yaw, float roll)
    {
        if (t != null) t.localRotation = Quaternion.Euler(pitch, yaw, roll);
    }
}
