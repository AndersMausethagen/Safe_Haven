using UnityEngine;

/// <summary>
/// Keeps a planted foot where it was put down (the user, 2026-11-20: "start with 1,2,3", the second being feet that don't skate). The
/// clips were made with their own root motion; played in place, through a swing, a turn on the spot or a stop, a foot the clip means to
/// stand on still slides over the ground. While the body stands (barely moving, on the ground, not dodging, swimming, riding or seated),
/// each foot that is down and still in the clip (not stepping: Step Speed) is held at the spot and turn it touched down with, the leg
/// bent to reach it (ArmSolver, as the two-handed grip bends the arm); it lets go, over a tenth of a second, as soon as the clip lifts
/// that foot, steps it or slides it away (Release Distance), the body turns too far past it, or the body moves off, and at once when the
/// body leaves its feet. Feet only: the pose above the knees is the clip's. Measured on the live animator (A/B probe, 2026-11-20):
/// a foot that is down skated 54% less over swings, chains, guard exits, turns and stops of three weapons, turns on the spot 85-90%.
/// </summary>
[DisallowMultipleComponent]
// After the animator, the swing's hop and the lantern's hips; before the hands (TwoHandGrip) and anything that reads the feet.
[DefaultExecutionOrder(90)]
public sealed class PlayerFootLock : MonoBehaviour
{
    [Tooltip("A foot counts as down while it is no more than this above the lowest it has been lately (where it stands), in metres.")]
    [SerializeField, Min(0.005f)] private float downHeight = 0.05f;
    [Tooltip("A foot rising faster than this, in metres a second, is being lifted: it lets go.")]
    [SerializeField, Min(0.05f)] private float liftSpeed = 0.35f;
    [Tooltip("A foot the clip moves faster than this over the ground, in metres a second, is stepping (a swing's quick low step): it isn't " +
             "held, so it goes with the clip. Slower is the foot skating where the clip means it to stand.")]
    [SerializeField, Min(0.1f)] private float stepSpeed = 1f;
    [Tooltip("The clip stepping a held foot this far away from where it is held, in metres, is a step: it lets go and goes down again there.")]
    [SerializeField, Min(0.02f)] private float releaseDistance = 0.22f;
    [Tooltip("The body turning a held foot this many degrees past the way it touched down: it lets go.")]
    [SerializeField, Range(5f, 90f)] private float releaseTurn = 40f;
    [Tooltip("The body moving faster than this, in metres a second (walking off, a lunge, a hop), lets both feet go.")]
    [SerializeField, Min(0.05f)] private float standingSpeed = 0.45f;
    [Tooltip("How fast a foot takes hold and lets go, in full weights a second (10: a tenth of a second).")]
    [SerializeField, Min(1f)] private float fadeRate = 10f;
    [Tooltip("The clip sliding a held foot this far along the ground while the body stands (a stop blending into the wide stance), in " +
             "metres: the foot steps there, lifted in an arc, instead of sliding. Below Release Distance.")]
    [SerializeField, Min(0.02f)] private float stopStepDistance = 0.15f;
    // How fast a foot carried by a dodge or a dash lets go, in full weights a second.
    private const float CarriedFadeRate = 30f;
    [Tooltip("How long that step takes, in seconds.")]
    [SerializeField, Min(0.05f)] private float stopStepSeconds = 0.2f;
    [Tooltip("How high the foot lifts at the middle of that step, in metres.")]
    [SerializeField, Min(0f)] private float stopStepHeight = 0.07f;

    private sealed class Leg
    {
        public Transform Upper, Lower, Foot;
        public float UpperLength, LowerLength;
        // The lowest this foot has been lately, over the body's feet: where it stands. Starts at the rest pose's, follows the foot
        // down at once and drifts back up slowly, so a crouched stance, a slope or a rig whose rest pose isn't standing all settle.
        public float Floor;
        public bool Held;
        public float Weight;
        public Vector3 Spot;
        public Quaternion Turn;
        public float HeldYaw;
        public float LastHeight;
        public Vector3 LastAnimated;
        public bool Seen;
        // Let go while still down: not taken hold of again until it lifts or is wholly free, else it was grabbed back at nine tenths of
        // the old spot and dragged behind the clip with the leg at full stretch (review 2026-11-20).
        public bool WaitsToLift;
        // A stop step under way (0 to 1; below 0: none), from where the foot was held.
        public float StepT = -1f;
        public Vector3 StepFrom;
        public Quaternion StepFromTurn;
    }

    // Metres a second a foot's floor drifts back up when the foot stays above it.
    private const float FloorDrift = 0.05f;

    private PlayerMovement movement;
    private PlayerDodge dodge;
    private PlayerSwimming swimming;
    private PlayerRiding riding;
    private Damageable health;
    private Leg left, right;
    private Vector3 lastPosition;
    private float lastYaw;
    // This frame's move of the body (from where, turned how much), to carry feet that are letting go along with it.
    private Vector3 carryFrom;
    private Quaternion carryTurn = Quaternion.identity;
    private float bodySpeed;
    private bool started;

    /// <summary>How much each foot is held now (0 free, 1 held), for tests and probes.</summary>
    public float LeftWeight => left != null ? left.Weight : 0f;
    public float RightWeight => right != null ? right.Weight : 0f;

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        dodge = GetComponent<PlayerDodge>();
        swimming = GetComponent<PlayerSwimming>();
        riding = GetComponent<PlayerRiding>();
        health = GetComponent<Damageable>();
        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
        {
            enabled = false;
            return;
        }

        left = LegOf(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
        right = LegOf(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        if (left == null || right == null)
        {
            enabled = false;
        }
    }

    // The bones still stand in the rest pose (nothing has animated them yet): each foot's height over the body's feet as it stands.
    private Leg LegOf(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot)
    {
        var leg = new Leg { Upper = animator.GetBoneTransform(upper), Lower = animator.GetBoneTransform(lower), Foot = animator.GetBoneTransform(foot) };
        if (leg.Upper == null || leg.Lower == null || leg.Foot == null)
        {
            return null;
        }

        leg.UpperLength = Vector3.Distance(leg.Upper.position, leg.Lower.position);
        leg.LowerLength = Vector3.Distance(leg.Lower.position, leg.Foot.position);
        leg.Floor = leg.Foot.position.y - transform.position.y;
        return leg;
    }

    private void OnDisable()
    {
        started = false;
        if (left != null)
        {
            left.Held = right.Held = left.Seen = right.Seen = left.WaitsToLift = right.WaitsToLift = false;
            left.Weight = right.Weight = 0f;
            left.StepT = right.StepT = -1f;
        }
    }

    // On the ground and on its own feet: off them (a fall, a seat, a saddle, the water, death) the feet go at once.
    private bool Footed =>
        (movement == null || (movement.IsGrounded && !movement.IsSeated && !movement.IsFloating))
        && (swimming == null || !swimming.IsSwimming) && (riding == null || !riding.IsRiding) && (health == null || health.IsAlive);

    // A dodge or dash: the feet go too, but over the fade, carried along with the body as they were, so they ease into the roll.
    // Let go in one frame, they jumped to the clip's feet 18-46 m/s when the dodge broke off a swing (analysis 2026-12-03, B2).
    private bool Rushing => (dodge != null && dodge.IsDodging) || (movement != null && movement.IsDashing);

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            return;
        }

        Vector3 moved = transform.position - lastPosition;
        moved.y = 0f;
        carryFrom = started ? lastPosition : transform.position;
        lastPosition = transform.position;
        float yaw = transform.eulerAngles.y;
        carryTurn = Quaternion.Euler(0f, started ? Mathf.DeltaAngle(lastYaw, yaw) : 0f, 0f);
        lastYaw = yaw;
        // Smoothed over a few frames: one long frame mustn't let go of both feet.
        bodySpeed = started ? Mathf.Lerp(bodySpeed, moved.magnitude / dt, 1f - Mathf.Exp(-20f * dt)) : 0f;
        started = true;
        bool footed = Footed;
        bool rushing = footed && Rushing;
        bool standing = footed && !rushing && bodySpeed < standingSpeed;
        Hold(left, standing, !footed, rushing, right.StepT >= 0f, dt);
        Hold(right, standing, !footed, rushing, left.StepT >= 0f, dt);
    }

    // carried: the feet let go over the fade and ride along with the body meanwhile (a dodge). otherStepping: the other foot is taking
    // a stop step (one foot at a time).
    private void Hold(Leg leg, bool standing, bool letGoAtOnce, bool carried, bool otherStepping, float dt)
    {
        Vector3 animated = leg.Foot.position;
        Quaternion animatedTurn = leg.Foot.rotation;
        float height = animated.y - transform.position.y;
        float rising = (height - leg.LastHeight) / dt;
        leg.LastHeight = height;
        Vector3 travel = animated - leg.LastAnimated;
        travel.y = 0f;
        bool stepping = leg.Seen && travel.magnitude / dt > stepSpeed;
        leg.LastAnimated = animated;
        leg.Seen = true;
        leg.Floor = Mathf.Min(leg.Floor + FloorDrift * dt, height);
        bool down = height <= leg.Floor + downHeight && rising < liftSpeed;
        float yaw = transform.eulerAngles.y;

        if (leg.Held)
        {
            Vector3 away = animated - leg.Spot;
            away.y = 0f;
            float turned = Mathf.Abs(Mathf.DeltaAngle(yaw, leg.HeldYaw));
            bool stays = standing && down && !stepping && turned <= releaseTurn;
            // The stance coming in under a body that has stopped slides the foot over the ground (20-30 cm at every stop, combat
            // animation analysis 2026-12-03, B5): it steps there instead, lifted, and stands again.
            if (stays && leg.StepT < 0f && !otherStepping && leg.Weight >= 0.99f && away.magnitude > stopStepDistance)
            {
                leg.StepT = 0f;
                leg.StepFrom = leg.Spot;
                leg.StepFromTurn = leg.Turn;
            }

            if (stays && leg.StepT >= 0f)
            {
                leg.StepT = Mathf.Min(1f, leg.StepT + dt / stopStepSeconds);
                float eased = Mathf.SmoothStep(0f, 1f, leg.StepT);
                leg.Spot = Vector3.Lerp(leg.StepFrom, animated, eased) + transform.up * (stopStepHeight * Mathf.Sin(leg.StepT * Mathf.PI));
                leg.Turn = Quaternion.Slerp(leg.StepFromTurn, animatedTurn, eased);
                if (leg.StepT >= 1f)
                {
                    leg.Spot = animated;
                    leg.Turn = animatedTurn;
                    leg.HeldYaw = yaw;
                    leg.StepT = -1f;
                }
            }
            else if (!stays || away.magnitude > releaseDistance)
            {
                // A step cut short lets go from the ground under it, not from its lift (review 2026-12-03).
                if (leg.StepT >= 0f)
                {
                    leg.Spot -= transform.up * (stopStepHeight * Mathf.Sin(leg.StepT * Mathf.PI));
                }

                leg.StepT = -1f;
                leg.Held = false;
                leg.WaitsToLift = down;
                // Far off (a body moved a long way at once): reaching back for the old spot would stretch the leg after it.
                if (away.magnitude > releaseDistance * 3f)
                {
                    leg.Weight = 0f;
                }
            }
        }
        else if (standing && down && !stepping && !leg.WaitsToLift)
        {
            // Touched down: held where it shows now, mid-fade included, so taking hold again never jumps.
            leg.Spot = Vector3.Lerp(animated, leg.Spot, leg.Weight);
            leg.Turn = Quaternion.Slerp(animatedTurn, leg.Turn, leg.Weight);
            leg.HeldYaw = yaw;
            leg.Held = true;
        }

        if (letGoAtOnce)
        {
            leg.Held = false;
            leg.Weight = 0f;
            leg.StepT = -1f;
        }
        else if (carried)
        {
            leg.Held = false;
            leg.StepT = -1f;
            leg.WaitsToLift = false;
            // Where it was held, kept where it was on the body: moved and turned with it this frame.
            leg.Spot = transform.position + carryTurn * (leg.Spot - carryFrom);
            leg.Turn = carryTurn * leg.Turn;
        }

        // A dodge lets go within a few frames: over the usual tenth of a second the roll's legs came in late, and the roll read as
        // slowed (the user, 2026-12-03: "the roll itself feels slowed down").
        leg.Weight = Mathf.MoveTowards(leg.Weight, leg.Held ? 1f : 0f, (carried ? CarriedFadeRate : fadeRate) * dt);
        if (leg.WaitsToLift && (!down || leg.Weight <= 0f))
        {
            leg.WaitsToLift = false;
        }

        if (leg.Weight <= 0f)
        {
            return;
        }

        Vector3 target = Vector3.Lerp(animated, leg.Spot, leg.Weight);
        Quaternion footTurn = Quaternion.Slerp(animatedTurn, leg.Turn, leg.Weight);
        // The knee bends the way it does, and forward when the clip has the leg dead straight (no bend to follow).
        Vector3 bend = leg.Lower.position + transform.forward * 0.02f;
        Vector3 knee = ArmSolver.Solve(leg.Upper.position, bend, target, leg.UpperLength, leg.LowerLength, out Vector3 ankle);
        leg.Upper.rotation = Quaternion.FromToRotation(leg.Lower.position - leg.Upper.position, knee - leg.Upper.position) * leg.Upper.rotation;
        leg.Lower.rotation = Quaternion.FromToRotation(leg.Foot.position - leg.Lower.position, ankle - leg.Lower.position) * leg.Lower.rotation;
        leg.Foot.rotation = footTurn;
    }
}
