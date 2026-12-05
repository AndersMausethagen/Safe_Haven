using UnityEngine;

/// <summary>
/// Plays a monster's animations from what its MonsterAI is doing. It only sets parameters and plays states its Animator Controller
/// has, so a monster with a simpler controller, or none yet, still works.
/// <para>
/// A humanoid body has its own moves, not the player's (Docs/EnemyCombatResearch.md §4.1): a call or a cast channels (the "Call" or
/// "Cast" state, or the attack's own) and lets go in its "&lt;state&gt; Release" state the attack's Strike Lead before the hit; it stands
/// ready and steps sideways while waiting its turn (Ready, MoveX, MoveZ); it stays dazed as long as it staggers (Staggered); it flinches
/// by where a blow came from, only its arms while it recovers from its own blow ("Flinch Arms" layer); a strike broken off shows; and it
/// draws its weapon when it spots someone (Draw).
/// </para>
/// <para>
/// Answering back (phase C): felled, it falls, lies ("Down") and gets up ("Get Up") as its stagger ends, as a boss does when it topples
/// (staying down while a stage's reel lengthens the topple); its weapon guard ("Guarding",
/// the "Guard" state) jolts when a blow is turned aside ("Guard Hit" on the arms layer), as its shield does ("Block Hit"); badly hurt it
/// cries out ("Roar"); an Unyielding elite doesn't flinch.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MonsterAI))]
[OnAFriendsCopy(CopyRule.Same, "plays what the copy does")]
public sealed class MonsterAnimationDriver : MonoBehaviour
{
    [Tooltip("Left empty, the first Animator on this object or its children is used.")]
    [SerializeField] private Animator animator;
    [Tooltip("Float parameter set to the movement speed in meters per second.")]
    [SerializeField] private string speedParameter = "Speed";
    [Tooltip("Trigger parameter fired when an attack starts.")]
    [SerializeField] private string attackParameter = "Attack";
    [Tooltip("Bool parameter set when the monster dies.")]
    [SerializeField] private string deadParameter = "Dead";
    [Tooltip("Trigger parameter fired when the monster staggers (broken poise, a parried attack).")]
    [SerializeField] private string staggerParameter = "Stagger";
    [SerializeField, Min(0f)] private float speedDampTime = 0.1f;
    [Tooltip("A blow worth this share of its health makes a humanoid body flinch, when it isn't busy striking or staggering.")]
    [SerializeField, Range(0f, 1f)] private float flinchShare = 0.04f;
    [Tooltip("For a body with one stride clip: the speed in m/s its feet keep up with at normal playback. Faster or slower plays it faster or slower, so the feet don't slide. Used when the controller has a StrideRate parameter.")]
    [SerializeField, Min(0.1f)] private float strideSpeed = 2f;
    [Tooltip("For a beast whose Locomotion tree walks and gallops (Docs/QualityLevers_2026-11-24.md §3): its walk clip's feet speed in " +
             "m/s, with Stride Speed its fastest clip's. The tree's thresholds are then those clips' feet speeds, so up to Stride Speed the " +
             "blend keeps up at playback 1, and faster plays the fastest clip faster. 0: one stride clip, as before. Set by Safe Haven › " +
             "Tools › Fit Beast Strides (BeastStrides), which measures the clips.")]
    [SerializeField, Min(0f)] private float walkStrideSpeed;
    [Tooltip("The model's scale (its lossy height scale) when the strides were measured. A body made bigger (a pack leader, an elite, a " +
             "look's size) takes longer strides: its speed is divided by how much bigger it is now. Set by Fit Beast Strides.")]
    [SerializeField, Min(0f)] private float strideMeasuredScale;
    [Tooltip("Swings as the player does (the Lost Ones, once settlers): a strike fitted to a player's clip (CombatClipKit.FitAttack) builds up at its " +
             "Animation Speed, strikes at Strike Speed for the Strike Lead before the blow, and plays out at Follow Through Speed. Off: one speed throughout.")]
    [SerializeField] private bool swingsLikeThePlayer;
    [Tooltip("This body's strike clips, measured (Safe Haven › Tools › Fit Monster Strikes): where each strike state's wind-up ends and its " +
             "blow meets, in seconds of the state at speed 1. A strike that has one raises, hangs near the top, strikes and follows " +
             "through so the blow meets as the hit lands (MonsterStrikePhases); one without plays at its attack's Animation Speed.")]
    [SerializeField] private MonsterStrikeClip[] strikeClips = new MonsterStrikeClip[0];
    [Tooltip("Humanoid bodies: how fast the feet of this body's walk and run clips move at normal playback, in metres per second of a " +
             "human-sized body (the body's size is divided out). MonsterHumanoid's own KI walk and run: 1.86 and 4.08. A body whose " +
             "override plays other clips (a zombie's shamble, a treant's stride) says what they cover, so the feet keep up with the ground.")]
    [SerializeField, Min(0.1f)] private float walkClipSpeed = WalkThreshold;
    [SerializeField, Min(0.1f)] private float runClipSpeed = RunThreshold;
    [Tooltip("Beasts whose controller has a Pounce state (Docs/CombatFeelAnalysis_2026-11-26.md §3.5): seconds into its clip where it " +
             "leaves the ground. The crouch before plays over the charge's wind-up. The wolf's Jump_ToIdle: 0.44.")]
    [SerializeField, Min(0f)] private float pounceLaunchAt = 0.44f;
    [Tooltip("Seconds into the Pounce clip where it lands. The leap between plays over the charge's run, the settle after at its own pace. " +
             "The wolf's Jump_ToIdle: 0.89.")]
    [SerializeField, Min(0f)] private float pounceLandAt = 0.89f;

    /// <summary>The bool a controller has when it has a clip for grazing and sleeping.</summary>
    public const string RestingParameter = "Resting";

    private static readonly int RestingHash = Animator.StringToHash(RestingParameter);
    private static readonly int StrideRateHash = Animator.StringToHash("StrideRate");
    // Humanoid locomotion (technical animation audit, 2026-11-20): Speed and MoveX/MoveZ are fed per body size (a Tusse at 0.44 of a man
    // glided 2.5 times over the ground, Brukam at 2.3 trod a treadmill), Locomotion's thresholds are its clips' feet speeds, and
    // LocomotionRate / StrafeRate play the stride faster or slower where the clips alone can't keep up.
    private const float WalkThreshold = 1.86f;
    private const float RunThreshold = 4.08f;
    private const float StrafeRingForward = 4.74f;
    private const float StrafeRingBack = 2.37f;
    private const float SlowestStride = 0.5f;
    private const float FastestStride = 2.2f;
    // A small body may stride faster still (a Tusse at 0.39 of a man, chasing at 4.4 m/s, glided at 2.2: its legs cover 3.5 m/s):
    // the cap grows as the body shrinks, FastestStride / sqrt(size), to MostStride.
    private const float MostStride = 3.5f;
    private float Fastest => bodyScale >= 1f ? FastestStride : Mathf.Min(MostStride, FastestStride / Mathf.Sqrt(Mathf.Max(0.05f, bodyScale)));
    private static readonly int LocomotionRateHash = Animator.StringToHash("LocomotionRate");
    private static readonly int StrafeRateHash = Animator.StringToHash("StrafeRate");
    private bool hasLocomotionRate;
    private bool hasStrafeRate;
    private float bodyScale = 1f;
    // Charges move the body with NavMeshAgent.Move, which the agent's velocity (ai.Speed) doesn't count: a charging boar slid along in
    // its idle. The speed fed is also what the body actually covered (as KnightSteed does).
    private const float MostMeasuredSpeed = 15f;
    private Vector3 speedProbe;
    private bool speedProbed;
    private int strikeStateHash;
    private bool hasResting;
    private bool hasStride;

    private const float StrikeFade = 0.1f;
    private const float FlinchFade = 0.06f;
    // Through dead blending (from a moving pose) a hand-over can take longer without lagging: a flinch over a swing, a strike from a
    // run (technical animation review 2026-12-03, A6).
    private const float DeadFlinchFade = 0.1f;
    // How much of MonsterPose's procedural lean and lunge a strike played by its own clip keeps (A3).
    private const float ClipStrikePoseStrength = 0.35f;
    private const float MovingStrikeFade = 0.12f;
    // Faster than this the body is moving in its Locomotion: what it lets go of is moving.
    private const float MovingLocomotionSpeed = 1.5f;
    private const float HopFade = 0.05f;
    private const float HopPlayback = 1.5f;
    // A held wind-up all but stops the clip, without it looking frozen.
    private const float HeldPlayback = 0.04f;
    private const float FinishFade = 0.14f;
    private float holdEndsAt = -1f;
    private float holdSlowsAt;
    private static readonly int ActionSpeedHash = Animator.StringToHash("ActionSpeed");
    private static readonly int HitStateHash = Animator.StringToHash("Hit");
    private static readonly int HopStateHash = Animator.StringToHash("Hop");
    private static readonly int HeavyHitStateHash = Animator.StringToHash("Hit Heavy");
    private static readonly int KnockdownStateHash = Animator.StringToHash("Knockdown");
    // Reactions by the blow's weight (No Rest for the Wicked 1.0: "hit reactions depend on how much poise damage an attack deals"): a
    // light flinch, a heavy stagger back for a weighty blow, a knockdown when a charged or crushing blow breaks its poise.
    private const float HeavyHitPoiseShare = 0.3f;
    private const HitTechnique Weighty = HitTechnique.Heavy | HitTechnique.Charged | HitTechnique.Counter | HitTechnique.GuardCounter | HitTechnique.Finisher;
    private float lastBlowAt = -1f;
    private bool lastBlowFells;

    // States and parameters of its own moves (all optional).
    private static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");
    private static readonly int DrawStateHash = Animator.StringToHash("Draw");
    private static readonly int FlinchStateHash = Animator.StringToHash("Flinch");
    private static readonly int StaggeredHash = Animator.StringToHash("Staggered");
    private static readonly int ReadyHash = Animator.StringToHash("Ready");
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int GuardingHash = Animator.StringToHash("Guarding");
    private static readonly int GetUpStateHash = Animator.StringToHash("Get Up");
    private static readonly int GuardHitStateHash = Animator.StringToHash("Guard Hit");
    private static readonly int BlockHitStateHash = Animator.StringToHash("Block Hit");
    private static readonly int RoarStateHash = Animator.StringToHash("Roar");
    // How long "Get Up" takes as played; it starts this long before the felled stagger ends, so it stands as the creature acts again.
    private const float GetUpSeconds = 1.0f;
    private bool hasGuarding;
    private float getUpAt = -1f;
    private int interruptedFrame = -1;
    private const string FlinchLayerName = "Flinch Arms";
    // A call or cast without a Strike Lead of its own lets go this long before the hit.
    private const float DefaultReleaseLead = 0.15f;
    private const float ReleaseFade = 0.08f;
    // A blow from further round than this is from behind: the body tips forward with it (MonsterPose), no flinch back.
    private const float FromBehindDegrees = 110f;
    private const float MoveDampTime = 0.15f;
    private bool hasStaggered;
    private bool hasReady;
    private bool hasMove;
    private bool hasMoveX;
    private bool hasMoveZ;
    private int flinchLayer = -1;
    private int releaseHash;
    private float releaseAt = -1f;
    // A strike in phases, so the blade meets the target as the hit lands: a swing fitted as the player's are (CombatClipKit.FitAttack) on
    // a body that swings like the player (swingsLikeThePlayer) builds up at its Animation Speed, strikes at Strike Speed for the Strike
    // Lead before the blow and plays out at Follow Through Speed; any other strike with a measured clip (strikeClips) raises, hangs near
    // the top, strikes and follows through as MonsterStrikePhases fits it.
    private float hangPhaseAt = -1f, strikePhaseAt = -1f, followPhaseAt = -1f;
    private float hangPhaseSpeed = 1f, strikePhaseSpeed = 1f, followPhaseSpeed = 1f;
    // A humanoid's charge runs between its wind-up and its strike (PlanRunUp): when the legs take over, when the strike takes them
    // back, and where in its clip the strike picks up.
    private float runUpAt = -1f, runUpEndsAt = -1f, runUpClipTime, runUpLead;
    private int runUpStrike;
    // While the legs run: they take the body's speed at once, not damped up from the stand of the wind-up (a run lasts some 0.25 s).
    private bool runningUp;
    private const float ShortestRunUp = 0.2f;
    private const float RunUpFade = 0.15f;
    private Vector3 lastPosition;

    private Damageable health;
    private MonsterAI ai;
    private int speedHash;
    private int attackHash;
    private int deadHash;
    private int staggerHash;
    private bool hasStagger;
    private bool hasSpeed;
    private bool hasAttack;
    private bool hasDead;
    private bool holding;
    // A humanoid's upper body bent away from each blow (null on other bodies).
    private HitJolt jolt;
    // Dead blending for a humanoid's hand-overs out of a moving pose (null on other bodies), and how fast it moved last frame.
    private PoseInertializer inertia;
    private float movedSpeedNow;
    // A humanoid charge that may yet miss: it overbalances (Stagger) as it ends without its blow.
    private bool stumbleArmed;
    // The stumble is playing: the chase after it hands over to the legs, not waiting out the clip's exit while the body moves.
    private bool stumbling;
    private const float StumbleFade = 0.25f;
    private static readonly int StaggerStateHash = Animator.StringToHash("Stagger");

    private void Awake()
    {
        ai = GetComponent<MonsterAI>();
        health = GetComponent<Damageable>();
        animator = animator != null ? animator : GetComponentInChildren<Animator>();
        CacheParameters();
        if (animator != null && animator.isHuman)
        {
            var body = new HitJolt(animator);
            jolt = body.Works ? body : null;
            // The player's measured hand-overs, on every humanoid creature (technical animation review 2026-12-03, A1): its strikes,
            // combos, flinches over a swing and the strike's tail into the legs were plain crossfades, which drag a moving limb from
            // the first frame and freeze the pose when one cuts into another. Added here, not on each prefab: it has no settings
            // a creature needs of its own.
            inertia = animator.GetComponent<PoseInertializer>();
            inertia = inertia != null ? inertia : animator.gameObject.AddComponent<PoseInertializer>();
        }
    }

    // A hand-over's blend (as PlayerAnimationController.Blend): out of a moving pose with dead blending ready, the state switches at
    // once and the pose shown coasts on into the new one over the same time; otherwise the crossfade.
    private float Blend(float fade, bool fromMotion)
    {
        if (fromMotion && fade > 0f && inertia != null && inertia.Ready)
        {
            inertia.Begin(fade);
            return 0f;
        }

        return fade;
    }

    // What it lets go of is moving: a hand-over already under way, a one-shot playing (a strike, a flinch), or the legs running.
    private bool PoseMoving() =>
        animator.IsInTransition(0) || animator.GetCurrentAnimatorStateInfo(0).shortNameHash != LocomotionStateHash
        || movedSpeedNow > MovingLocomotionSpeed;

    private float StrikeBlend() => PoseMoving() && inertia != null && inertia.Ready ? Blend(MovingStrikeFade, true) : StrikeFade;

    private float FlinchBlend() => PoseMoving() && inertia != null && inertia.Ready ? Blend(DeadFlinchFade, true) : FlinchFade;

    // A humanoid's clips move a human-sized body: its own size scales what they cover. Read in Start, after every Awake has sized
    // the body (a pack leader is made 1.1 times bigger in MonsterPack.Awake, in no set order with this one).
    private void Start()
    {
        bodyScale = animator != null && animator.isHuman ? Mathf.Max(0.05f, animator.humanScale * animator.transform.lossyScale.y) : 1f;
    }

    private void OnEnable()
    {
        ai.AttackStarted += OnAttackStarted;
        ai.StateChanged += OnStateChanged;
        ai.Staggered += OnStaggered;
        ai.HeldForFinish += OnHeldForFinish;
        ai.Interrupted += OnInterrupted;
        ai.Wavered += OnWavered;
        ai.ShieldBlocked += OnShieldBlocked;
        ai.GuardTurnedAside += OnGuardTurnedAside;
        ai.TurnedHurt += OnTurnedHurt;
        ai.DrawStarted += PlayDraw;
        ai.BodyRocked += OnBodyRocked;
        if (health != null)
        {
            health.Damaged += OnDamaged;
        }

        lastPosition = transform.position;
    }

    private void OnDisable()
    {
        ai.AttackStarted -= OnAttackStarted;
        ai.StateChanged -= OnStateChanged;
        ai.Staggered -= OnStaggered;
        ai.HeldForFinish -= OnHeldForFinish;
        ai.Interrupted -= OnInterrupted;
        ai.Wavered -= OnWavered;
        ai.ShieldBlocked -= OnShieldBlocked;
        ai.GuardTurnedAside -= OnGuardTurnedAside;
        ai.TurnedHurt -= OnTurnedHurt;
        ai.DrawStarted -= PlayDraw;
        ai.BodyRocked -= OnBodyRocked;
        if (health != null)
        {
            health.Damaged -= OnDamaged;
        }

        getUpAt = -1f;
        runUpAt = runUpEndsAt = -1f;
        runningUp = false;
        stumbleArmed = stumbling = false;
        jolt?.Clear();
    }

    private void OnBodyRocked(Vector3 worldDirection, float strength) => jolt?.Hit(worldDirection, strength, Time.time);

    // After the Animator has written the pose, before FootGrounding (50) puts the feet down. A dead body is the ragdoll's.
    private void LateUpdate()
    {
        if (jolt == null || animator == null)
        {
            return;
        }

        if (!animator.isActiveAndEnabled || (health != null && !health.IsAlive))
        {
            jolt.Clear();
            return;
        }

        jolt.Apply(Time.time);
    }

    private void Update()
    {
        // The last frame's jolt off before the Animator and PoseInertializer read the pose.
        jolt?.Unbend();
        // The body went to a corpse (DeathRagdoll.TakeBody) and the corpse is gone before this creature's own delayed destroy.
        if (animator == null)
        {
            enabled = false;
            return;
        }

        // Story movement owns locomotion while the AI is disabled.
        float speed = MovedSpeed();
        movedSpeedNow = speed;
        UpdateStrikeTail(speed);
        UpdateBeastFlinch(speed);
        UpdatePounce();
        UpdateStumble();
        // Walking and galloping beasts step round as they turn on the spot, and a bigger one takes longer strides (review 2026-11-24: a
        // pack leader at 1.2 over-ran the ground by a fifth).
        if (walkStrideSpeed > 0f)
        {
            speed = Mathf.Max(speed, TurnStep());
            if (strideMeasuredScale > 0f)
            {
                speed /= Mathf.Max(0.05f, animator.transform.lossyScale.y / strideMeasuredScale);
            }
        }

        if (ai.enabled && hasSpeed)
        {
            if (runningUp)
            {
                animator.SetFloat(speedHash, speed / bodyScale);
            }
            else
            {
                animator.SetFloat(speedHash, speed / bodyScale, speedDampTime, Time.deltaTime);
            }
        }

        if (hasLocomotionRate && ai.enabled)
        {
            animator.SetFloat(LocomotionRateHash, LocomotionRate(speed / bodyScale));
        }

        if (hasStride && ai.enabled)
        {
            animator.SetFloat(StrideRateHash, StrideRate(speed, strideSpeed, walkStrideSpeed));
        }

        if (hasResting)
        {
            animator.SetBool(RestingHash, ai.IsResting);
        }

        if (holdEndsAt >= 0f)
        {
            bool over = Time.time >= holdEndsAt;
            animator.speed = over || Time.time < holdSlowsAt ? 1f : HeldPlayback;
            holdEndsAt = over ? -1f : holdEndsAt;
        }

        if (animator != null && ai.IsHoldingStrike != holding)
        {
            holding = !holding;
            animator.speed = holding ? HeldPlayback : 1f;
        }

        UpdateOwnMoves();
    }

    // The channel's release on time, the ready stance and its side steps, and the daze held while it staggers.
    private void UpdateOwnMoves()
    {
        if (animator == null || !animator.enabled)
        {
            return;
        }

        UpdateSwingPhases();
        if (releaseAt >= 0f)
        {
            if (ai.IsHoldingStrike)
            {
                releaseAt += Time.deltaTime;
            }
            else if (Time.time >= releaseAt)
            {
                releaseAt = -1f;
                if (ai.CurrentState == MonsterAI.State.Attacking)
                {
                    animator.CrossFadeInFixedTime(releaseHash, Blend(ReleaseFade, PoseMoving()), 0, 0f);
                }
            }
        }

        if (hasStaggered)
        {
            animator.SetBool(StaggeredHash, ai.CurrentState == MonsterAI.State.Staggered);
        }

        if (hasGuarding)
        {
            animator.SetBool(GuardingHash, ai.IsWeaponGuarding);
        }

        if (getUpAt >= 0f && Time.time >= getUpAt)
        {
            // A topple made longer while it lies (a boss's stage reel lands in it): it stays down until near the new end.
            float later = Time.time + ai.StaggerSecondsLeft - GetUpSeconds;
            if (ai.IsToppled && later > Time.time + 0.05f)
            {
                getUpAt = later;
            }
            else
            {
                getUpAt = -1f;
                if (ai.CurrentState == MonsterAI.State.Staggered && animator.isHuman && animator.HasState(0, GetUpStateHash))
                {
                    animator.CrossFadeInFixedTime(GetUpStateHash, 0.2f, 0, 0f);
                }
            }
        }

        if (hasReady)
        {
            // Facing one way and moving another (circling, a caster's relocation) is a strafe, not a forward walk slid sideways.
            animator.SetBool(ReadyHash, ai.IsWaitingTurn || (ai.IsStrafing && ai.CurrentState == MonsterAI.State.Chasing));
        }

        if (hasMove && Time.deltaTime > 0f)
        {
            // From how it actually moved, so a friend's copy (moved by the host's poses) steps the same way.
            Vector3 local = transform.InverseTransformDirection((transform.position - lastPosition) / Time.deltaTime) / bodyScale;
            animator.SetFloat(MoveXHash, local.x, MoveDampTime, Time.deltaTime);
            animator.SetFloat(MoveZHash, local.z, MoveDampTime, Time.deltaTime);
            if (hasStrafeRate)
            {
                animator.SetFloat(StrafeRateHash, StrafeRate(new Vector2(local.x, local.z)));
            }
        }

        lastPosition = transform.position;
    }

    private float MovedSpeed()
    {
        Vector3 here = transform.position;
        float measured = 0f;
        if (speedProbed && Time.deltaTime > 0f)
        {
            Vector3 step = here - speedProbe;
            step.y = 0f;
            measured = Mathf.Min(MostMeasuredSpeed, step.magnitude / Time.deltaTime);
        }

        speedProbe = here;
        speedProbed = true;
        return Mathf.Max(ai.Speed, measured);
    }

    /// <summary>The stride's playback rate for a beast moving at <paramref name="speed"/>. One clip (no walk speed): as fast as it keeps up
    /// with the ground, 0.5-2.5. Walk and gallop fitted to their feet (BeastStrides): 1 while the blend keeps up by itself, faster past the
    /// fastest clip, to <see cref="FastestBeastStride"/> (a fox's gallop covers 2.2 m/s and it chases at 6.2).</summary>
    public static float StrideRate(float speed, float strideSpeed, float walkStrideSpeed)
    {
        if (speed <= 0.2f)
        {
            return 1f;
        }

        if (walkStrideSpeed <= 0f)
        {
            return Mathf.Clamp(speed / strideSpeed, 0.5f, 2.5f);
        }

        return Mathf.Clamp(speed / Mathf.Max(0.1f, strideSpeed), 1f, FastestBeastStride);
    }

    public const float FastestBeastStride = 3f;

    // A beast turning on the spot has no turn clips: its legs step as they would walking at the speed the turn swings its shoulders and
    // haunches (this far from its middle), up to its walk (Docs/QualityLevers_2026-11-24.md §3: it spun on planted feet).
    private const float TurnStepRadius = 0.5f;
    private float lastYaw;
    private bool yawProbed;

    /// <summary>The walking speed whose stride matches turning at <paramref name="degreesPerSecond"/>, at most the walk's.</summary>
    public static float TurnStepSpeed(float degreesPerSecond, float walkStrideSpeed) =>
        Mathf.Min(walkStrideSpeed, Mathf.Abs(degreesPerSecond) * Mathf.Deg2Rad * TurnStepRadius);

    private float TurnStep()
    {
        float yaw = transform.eulerAngles.y;
        float turning = yawProbed && Time.deltaTime > 0f ? Mathf.DeltaAngle(lastYaw, yaw) / Time.deltaTime : 0f;
        lastYaw = yaw;
        yawProbed = true;
        return TurnStepSpeed(turning, walkStrideSpeed);
    }

    // Locomotion blends idle, walk (at WalkThreshold) and run (at RunThreshold): the feet cover what the blended clips do, scaled by
    // this rate, so it is the speed over what they cover. Below the walk, idle and walk share the stride, so the walk clip's own speed
    // against its threshold is the rate; past the run, the run is played faster.
    private float LocomotionRate(float speed)
    {
        if (speed <= WalkThreshold)
        {
            // From the idle (rate 1: its breathing at its own pace) to the walk's own rate at the walk threshold.
            return Mathf.Clamp(Mathf.Lerp(1f, WalkThreshold / walkClipSpeed, speed / WalkThreshold), SlowestStride, Fastest);
        }

        float feet = speed < RunThreshold
            ? Mathf.Lerp(walkClipSpeed, runClipSpeed, (speed - WalkThreshold) / (RunThreshold - WalkThreshold))
            : runClipSpeed;
        return Mathf.Clamp(speed / feet, SlowestStride, Fastest);
    }

    // The Ready tree's rings: walk strafes (about 0.8 m/s, 1.333 s cycles) and run strafes (4.74 forward and to the sides, 2.37 back,
    // 0.667 s cycles). Between them the blend's stride and cycle are both weighted, so its feet cover stride / cycle, less than the
    // straight line between the rings' speeds (a Draug circling at 1.85 covered 1.4): the rate makes up the difference.
    private const float StrafeWalkRing = 0.8f;
    private const float StrafeWalkCycle = 1.333f;
    private const float StrafeRunCycle = 0.667f;

    private float StrafeRate(Vector2 local)
    {
        float speed = local.magnitude;
        if (speed <= StrafeWalkRing)
        {
            return 1f;
        }

        float run = Mathf.Lerp(StrafeRingForward, StrafeRingBack, Mathf.Clamp01(-local.y / speed));
        float w = Mathf.Clamp01((speed - StrafeWalkRing) / Mathf.Max(0.1f, run - StrafeWalkRing));
        float stride = Mathf.Lerp(StrafeWalkRing * StrafeWalkCycle, run * StrafeRunCycle, w);
        float cycle = Mathf.Lerp(StrafeWalkCycle, StrafeRunCycle, w);
        return Mathf.Clamp(speed / (stride / cycle), SlowestStride, Fastest);
    }

    private void CacheParameters()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return;
        }

        speedHash = Animator.StringToHash(speedParameter);
        attackHash = Animator.StringToHash(attackParameter);
        deadHash = Animator.StringToHash(deadParameter);
        staggerHash = Animator.StringToHash(staggerParameter);

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            hasSpeed |= parameter.nameHash == speedHash && parameter.type == AnimatorControllerParameterType.Float;
            hasAttack |= parameter.nameHash == attackHash && parameter.type == AnimatorControllerParameterType.Trigger;
            hasDead |= parameter.nameHash == deadHash && parameter.type == AnimatorControllerParameterType.Bool;
            hasStagger |= parameter.nameHash == staggerHash && parameter.type == AnimatorControllerParameterType.Trigger;
            hasResting |= parameter.nameHash == RestingHash && parameter.type == AnimatorControllerParameterType.Bool;
            hasStride |= parameter.nameHash == StrideRateHash && parameter.type == AnimatorControllerParameterType.Float;
            hasStaggered |= parameter.nameHash == StaggeredHash && parameter.type == AnimatorControllerParameterType.Bool;
            hasReady |= parameter.nameHash == ReadyHash && parameter.type == AnimatorControllerParameterType.Bool;
            hasMoveX |= parameter.nameHash == MoveXHash && parameter.type == AnimatorControllerParameterType.Float;
            hasMoveZ |= parameter.nameHash == MoveZHash && parameter.type == AnimatorControllerParameterType.Float;
            hasGuarding |= parameter.nameHash == GuardingHash && parameter.type == AnimatorControllerParameterType.Bool;
        }

        hasMove = hasMoveX && hasMoveZ;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            hasLocomotionRate |= parameter.nameHash == LocomotionRateHash && parameter.type == AnimatorControllerParameterType.Float;
            hasStrafeRate |= parameter.nameHash == StrafeRateHash && parameter.type == AnimatorControllerParameterType.Float;
        }
        flinchLayer = animator.GetLayerIndex(FlinchLayerName);
    }

    // A strike with a state of its own plays it, fitted so the blow lands at its Hit Delay (the attack's Animation Speed); one without
    // plays the body's own move for its kind (a call, a cast, a throw) when it has one, else the controller's one Attack state. A state
    // with a "<state> Release" channels until the attack's Strike Lead before the hit, then lets go.
    private void OnAttackStarted()
    {
        // A strike begun with no frame out of Attacking (a friend's copy a beat behind its host) mustn't inherit a pounce's phase.
        pouncePhase = PouncePhase.None;
        beastFlinchHash = 0;
        releaseAt = -1f;
        hangPhaseAt = strikePhaseAt = followPhaseAt = -1f;
        runUpAt = runUpEndsAt = -1f;
        runningUp = false;
        stumbleArmed = stumbling = false;
        AttackDefinition attack = ai.CurrentAttack;
        if (animator != null && animator.isHuman && attack != null)
        {
            bool own = !string.IsNullOrEmpty(attack.AnimationState);
            string name = own ? attack.AnimationState : KindState(ai.ActiveAction);
            int state = name != null ? Animator.StringToHash(name) : 0;
            if (name != null && animator.HasState(0, state))
            {
                animator.SetFloat(ActionSpeedHash, own ? attack.AnimationSpeed : 1f);
                animator.CrossFadeInFixedTime(state, StrikeBlend(), 0, 0f);
                strikeStateHash = state;
                ai.StrikeShownByClip(ClipStrikePoseStrength);
                int release = Animator.StringToHash(name + " Release");
                if (animator.HasState(0, release))
                {
                    releaseHash = release;
                    float lead = attack.StrikeLead > 0f ? attack.StrikeLead : DefaultReleaseLead;
                    releaseAt = Time.time + Mathf.Max(0f, attack.HitDelay - lead);
                }
                else if (swingsLikeThePlayer && own && attack.StrikeLead > 0f && attack.StrikeSpeed > 0f)
                {
                    strikePhaseSpeed = attack.StrikeSpeed;
                    followPhaseSpeed = attack.FollowThroughSpeed > 0f ? attack.FollowThroughSpeed : 1f;
                    strikePhaseAt = Time.time + Mathf.Max(0f, attack.HitDelay - attack.StrikeLead);
                    followPhaseAt = Time.time + attack.HitDelay;
                }
                else if (own && TryStrikeClip(name, out MonsterStrikeClip clip))
                {
                    MonsterStrikePhases phases = MonsterStrikePhases.Fit(clip, attack.HitDelay, attack.RecoveryTime);
                    animator.SetFloat(ActionSpeedHash, phases.RaiseSpeed);
                    hangPhaseSpeed = phases.HangSpeed;
                    hangPhaseAt = phases.HangAt < phases.StrikeAt ? Time.time + phases.HangAt : -1f;
                    strikePhaseSpeed = phases.Strike;
                    strikePhaseAt = Time.time + phases.StrikeAt;
                    followPhaseSpeed = phases.Follow;
                    followPhaseAt = Time.time + attack.HitDelay;
                }

                if (own && ai.ActiveAction != null && ai.ActiveAction.kind == MonsterAttackKind.Charge)
                {
                    PlanRunUp(attack, name, state);
                    // The host's creature only: a friend's copy hits nothing it can feel (another player's body there has no
                    // health), so its charges would all read as misses (review 2026-12-03).
                    stumbleArmed = !ai.IsRemote && animator.HasState(0, StaggerStateHash);
                }

                return;
            }
        }

        // A howl or a summon with no call to play stands and calls (the bite at the air read wrong, audit 2026-11-20).
        MonsterAttack calling = ai.ActiveAction;
        if (calling != null && (calling.kind == MonsterAttackKind.Howl || calling.kind == MonsterAttackKind.Summon)
            && (attack == null || string.IsNullOrEmpty(attack.AnimationState)))
        {
            return;
        }

        // A beast's charge with a Pounce of its own: the crouch over the wind-up, then UpdatePounce times the leap and the landing.
        if (animator != null && !animator.isHuman && calling != null && calling.kind == MonsterAttackKind.Charge
            && animator.HasState(0, PounceStateHash))
        {
            float windup = attack != null ? Mathf.Max(0.05f, attack.HitDelay) : 0.4f;
            animator.SetFloat(ActionSpeedHash, pounceLaunchAt / windup);
            animator.CrossFadeInFixedTime(PounceStateHash, PounceFade, 0, 0f);
            strikeStateHash = PounceStateHash;
            pouncePhase = PouncePhase.Crouch;
            return;
        }

        if (hasAttack)
        {
            animator.SetFloat(ActionSpeedHash, 1f);
            animator.SetTrigger(attackHash);
            strikeStateHash = AttackStateHash;
        }
    }

    private static readonly int AttackStateHash = Animator.StringToHash("Attack");

    // ---- Beasts (Docs/CombatFeelAnalysis_2026-11-26.md §3.5: the wolf, fought most, had one clip for the bite and the pounce and no
    // flinch). A Pounce state is one jump: crouch, leap, settle. A blow on one standing turns its head away from the side struck.
    private static readonly int PounceStateHash = Animator.StringToHash("Pounce");
    private static readonly int HitLeftStateHash = Animator.StringToHash("Hit Left");
    private static readonly int HitRightStateHash = Animator.StringToHash("Hit Right");
    private const float PounceFade = 0.08f;
    // A leap cut short falls the rest of the way in this long.
    private const float PounceLandCatchUp = 0.1f;
    // The shortest leap it is timed to: a charge cut short at once still shows a hop, not a blink.
    private const float ShortestLeap = 0.15f;
    // Faster than this a beast is running, and a standing flinch would glide: the recoil (MonsterPose) shows the blow alone.
    private const float BeastFlinchMostSpeed = 1f;

    private enum PouncePhase { None, Crouch, Leap, Land }
    private PouncePhase pouncePhase;

    private void UpdatePounce()
    {
        if (pouncePhase == PouncePhase.None || animator == null || !animator.enabled)
        {
            return;
        }

        if (ai.CurrentState != MonsterAI.State.Attacking)
        {
            // Done, broken off or staggered: the strike tail (HandStrikeTailToLegs) or the stagger takes it from here.
            pouncePhase = PouncePhase.None;
            animator.SetFloat(ActionSpeedHash, 1f);
            return;
        }

        if (pouncePhase == PouncePhase.Crouch && !ai.IsWindingUp)
        {
            pouncePhase = PouncePhase.Leap;
            animator.SetFloat(ActionSpeedHash, (pounceLandAt - pounceLaunchAt) / Mathf.Max(ShortestLeap, ai.ChargeSeconds));
        }

        if (pouncePhase == PouncePhase.Leap && ai.IsExposed)
        {
            pouncePhase = PouncePhase.Land;
        }

        // Landed sooner than the leap was timed for (it struck, or met a wall): the rest of the fall goes by quickly instead of in a jump
        // (a cut to the landing dropped the body a metre in a frame, probe 2026-11-26); then the settle at its own pace.
        if (pouncePhase == PouncePhase.Land)
        {
            float left = TryPounceClipTime(out float clipTime) ? pounceLandAt - clipTime : 0f;
            animator.SetFloat(ActionSpeedHash, left > 0f ? Mathf.Max(1f, left / PounceLandCatchUp) : 1f);
        }
    }

    // Seconds into the Pounce clip itself. AnimatorStateInfo.length already counts the speed multiplier, so it is undone here.
    private bool TryPounceClipTime(out float seconds)
    {
        AnimatorStateInfo now = animator.GetCurrentAnimatorStateInfo(0);
        float clipLength = now.length * Mathf.Abs(now.speed * now.speedMultiplier);
        seconds = now.normalizedTime * clipLength;
        return now.shortNameHash == PounceStateHash && clipLength > 0f;
    }

    // A beast with Hit Left / Hit Right states, standing (or spent after its strike), flinches from a blow that tells: the clip whose
    // head swings away from the side struck (Idle_HitReact_Left swings it left, so it answers a blow from the right).
    private bool TryBeastFlinch(DamageInfo damage, DamageResult result, bool weighty)
    {
        if (animator == null || animator.isHuman || !animator.enabled || result.Damage <= 0f || result.Killed || result.Blocked
            || damage.IsOverTime || !(result.Damage >= health.MaxHealth * flinchShare || weighty))
        {
            return false;
        }

        MonsterAI.State state = ai.CurrentState;
        bool open = state == MonsterAI.State.Chasing || state == MonsterAI.State.Idle || state == MonsterAI.State.Investigating
            || (state == MonsterAI.State.Attacking && ai.TryGetOpening(out _, out _));
        if (!open || MovedSpeed() > BeastFlinchMostSpeed)
        {
            return false;
        }

        Vector3 cameFrom = -damage.Direction;
        cameFrom.y = 0f;
        int flinch = Vector3.Dot(transform.right, cameFrom) > 0f ? HitLeftStateHash : HitRightStateHash;
        if (!animator.HasState(0, flinch))
        {
            return false;
        }

        animator.SetFloat(ActionSpeedHash, 1f);
        animator.CrossFadeInFixedTime(flinch, FlinchBlend(), 0, 0f);
        // Its own hand-over to the legs, on moving only: the strike tail's also ends for a creature waiting its turn, which a standing
        // wolf nearly always is (review 2026-11-26: the flinch showed for a quarter second).
        beastFlinchHash = flinch;
        return true;
    }

    private int beastFlinchHash;

    private void UpdateBeastFlinch(float speed)
    {
        if (beastFlinchHash == 0 || animator == null || !animator.enabled)
        {
            return;
        }

        AnimatorStateInfo now = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        if (now.shortNameHash != beastFlinchHash)
        {
            beastFlinchHash = 0;
            return;
        }

        if (speed > TailMovingSpeed)
        {
            beastFlinchHash = 0;
            animator.CrossFadeInFixedTime(LocomotionStateHash, Blend(StrikeTailFade, true), 0, 0f);
        }
    }

    // A humanoid's charge (a Draug's or a Shieldbearer's Strike Lunge, the Lost's rush) moves the body for Charge Seconds after its Hit
    // Delay, at some 8 m/s. Its strike clip played its blow at the Hit Delay and then skated the whole run with its feet still (combat
    // animation analysis 2026-12-03, B6). So: the wind-up rises to the top of the backswing by the Hit Delay, the legs run (Locomotion,
    // fed the speed the body covers) while it covers the ground, and the strike plays from the top so its blow meets as the run does.
    // A run too short for the legs to show leaves the strike as it was.
    private void PlanRunUp(AttackDefinition attack, string state, int stateHash)
    {
        runUpAt = runUpEndsAt = -1f;
        runningUp = false;
        float run = ai.ChargeSeconds;
        if (run <= 0f || !animator.HasState(0, LocomotionStateHash))
        {
            return;
        }

        float top, strike, lead, follow;
        if (swingsLikeThePlayer && attack.StrikeLead > 0f && attack.StrikeSpeed > 0f)
        {
            lead = attack.StrikeLead;
            strike = attack.StrikeSpeed;
            top = attack.AnimationSpeed * Mathf.Max(0f, attack.HitDelay - lead);
            follow = attack.FollowThroughSpeed > 0f ? attack.FollowThroughSpeed : 1f;
        }
        else if (TryStrikeClip(state, out MonsterStrikeClip clip) && clip.contact > clip.windupEnd)
        {
            top = clip.windupEnd;
            strike = MonsterStrikePhases.StrikeSpeed;
            lead = (clip.contact - clip.windupEnd) / strike;
            follow = MonsterStrikePhases.Fit(clip, attack.HitDelay, attack.RecoveryTime).Follow;
        }
        else
        {
            return;
        }

        float meets = attack.HitDelay + run;
        float strikes = meets - lead;
        if (strikes - attack.HitDelay < ShortestRunUp)
        {
            return;
        }

        animator.SetFloat(ActionSpeedHash, Mathf.Clamp(top / Mathf.Max(0.05f, attack.HitDelay), 0.05f, MonsterStrikePhases.FastestRaise));
        hangPhaseAt = -1f;
        strikePhaseSpeed = strike;
        strikePhaseAt = Time.time + strikes;
        followPhaseSpeed = follow;
        followPhaseAt = Time.time + meets;
        runUpAt = Time.time + attack.HitDelay;
        runUpEndsAt = Time.time + strikes;
        runUpClipTime = top;
        runUpLead = lead;
        runUpStrike = stateHash;
    }

    private void UpdateRunUp()
    {
        // The charge ended before a full run would have met (it hit someone who stepped in, was blocked, or lost the ground): the
        // strike comes now, not with the legs still running or the body standing in Locomotion (review 2026-12-03).
        if (runUpEndsAt >= 0f && ai.IsExposed)
        {
            runUpAt = -1f;
            runUpEndsAt = Time.time;
            strikePhaseAt = Time.time;
            followPhaseAt = Time.time + runUpLead;
        }

        if (runUpAt >= 0f && Time.time >= runUpAt)
        {
            runUpAt = -1f;
            runningUp = true;
            animator.CrossFadeInFixedTime(LocomotionStateHash, Blend(RunUpFade, true), 0, 0f);
        }

        if (runUpEndsAt >= 0f && Time.time >= runUpEndsAt)
        {
            runUpEndsAt = -1f;
            runningUp = false;
            // The state's offset runs at its speed (ActionSpeed, the strike's from this frame): clip seconds over that speed.
            animator.SetFloat(ActionSpeedHash, strikePhaseSpeed);
            animator.CrossFadeInFixedTime(runUpStrike, Blend(RunUpFade, true), 0, runUpClipTime / Mathf.Max(0.01f, strikePhaseSpeed));
        }
    }

    // A strike left before its blow (cut off, broken, called away) doesn't keep the raise's or the hang's slow pace for the rest of
    // its clip (review 2026-11-20: a hang plays at 0.05-0.2): it plays out at its follow-through's.
    private void LeaveStrikePhases()
    {
        if ((hangPhaseAt >= 0f || strikePhaseAt >= 0f) && animator != null && animator.enabled)
        {
            animator.SetFloat(ActionSpeedHash, followPhaseSpeed);
        }

        hangPhaseAt = strikePhaseAt = followPhaseAt = -1f;
        runUpAt = runUpEndsAt = -1f;
        runningUp = false;
        stumbleArmed = false;
    }

    // A humanoid's charge that ran out without its blow landing (dodged, or into a wall) overbalances for part of the time it stands
    // exposed: it reads as a miss and pays the dodge (combat animation analysis 2026-12-03). After its strike has played its blow.
    private void UpdateStumble()
    {
        if (!stumbleArmed || runUpEndsAt >= 0f || followPhaseAt >= 0f || !ai.ChargeMissed)
        {
            return;
        }

        stumbleArmed = false;
        stumbling = true;
        animator.SetFloat(ActionSpeedHash, 1f);
        animator.CrossFadeInFixedTime(StaggerStateHash, Blend(StumbleFade, true), 0, 0f);
    }

    private bool TryStrikeClip(string state, out MonsterStrikeClip clip)
    {
        for (int i = 0; i < strikeClips.Length; i++)
        {
            if (strikeClips[i].state == state)
            {
                clip = strikeClips[i];
                return true;
            }
        }

        clip = default;
        return false;
    }

    /// <summary>The measured strike clips (MonsterStrikeFit reads and writes them in the editor; tests check they are current).</summary>
    public System.Collections.Generic.IReadOnlyList<MonsterStrikeClip> StrikeClips => strikeClips;

    // The strike's quicker part, then its follow-through, on time; a held wind-up (holdChance) pushes both back as it pushes the hit.
    private void UpdateSwingPhases()
    {
        if (hangPhaseAt < 0f && strikePhaseAt < 0f && followPhaseAt < 0f)
        {
            return;
        }

        UpdateRunUp();

        if (ai.IsHoldingStrike)
        {
            hangPhaseAt = hangPhaseAt >= 0f ? hangPhaseAt + Time.deltaTime : hangPhaseAt;
            strikePhaseAt = strikePhaseAt >= 0f ? strikePhaseAt + Time.deltaTime : strikePhaseAt;
            followPhaseAt = followPhaseAt >= 0f ? followPhaseAt + Time.deltaTime : followPhaseAt;
            return;
        }

        if (hangPhaseAt >= 0f && Time.time >= hangPhaseAt)
        {
            hangPhaseAt = -1f;
            animator.SetFloat(ActionSpeedHash, hangPhaseSpeed);
        }

        if (strikePhaseAt >= 0f && Time.time >= strikePhaseAt)
        {
            strikePhaseAt = -1f;
            animator.SetFloat(ActionSpeedHash, strikePhaseSpeed);
        }

        if (followPhaseAt >= 0f && Time.time >= followPhaseAt)
        {
            followPhaseAt = -1f;
            animator.SetFloat(ActionSpeedHash, followPhaseSpeed);
        }
    }

    // The body's own move for an action that names none: a howl or a summon calls, a shot casts, a lob is thrown.
    private static string KindState(MonsterAttack action)
    {
        if (action == null)
        {
            return null;
        }

        switch (action.kind)
        {
            case MonsterAttackKind.Howl:
            case MonsterAttackKind.Summon:
                return "Call";
            case MonsterAttackKind.Projectile:
                return "Cast";
            case MonsterAttackKind.Lob:
                return "Throw";
            default:
                return null;
        }
    }

    // A blow or a parry broke its strike off before it landed: it reels out of the swing, so the interrupt is seen.
    private void OnInterrupted()
    {
        releaseAt = -1f;
        LeaveStrikePhases();
        interruptedFrame = Time.frameCount;
        if (animator == null || !animator.isHuman || !animator.enabled)
        {
            return;
        }

        int state = animator.HasState(0, HeavyHitStateHash) ? HeavyHitStateHash : HitStateHash;
        if (animator.HasState(0, state))
        {
            animator.CrossFadeInFixedTime(state, FlinchBlend(), 0, 0f);
        }
    }

    // Shaken by a brutal kill nearby: its arms flinch while its legs carry on.
    private void OnWavered() => FlinchArms();

    private bool FlinchArms() => PlayOnArms(FlinchStateHash);

    // Its raised shield took a blow, or its weapon guard turned one aside: the arm jolts.
    private void OnShieldBlocked() => PlayOnArms(BlockHitStateHash);

    private void OnGuardTurnedAside() => PlayOnArms(GuardHitStateHash);

    // Spotted someone while unaware: it readies its weapon while MonsterAI holds it still.
    private void PlayDraw()
    {
        if (animator != null && animator.isHuman && animator.enabled && animator.HasState(0, DrawStateHash))
        {
            animator.CrossFadeInFixedTime(DrawStateHash, Blend(StrikeFade, PoseMoving()), 0, 0f);
        }
    }

    // Badly hurt, it cries out (a roar, a call), unless busy striking or reeling.
    private void OnTurnedHurt()
    {
        if (animator != null && animator.isHuman && animator.enabled && animator.HasState(0, RoarStateHash)
            && ai.CurrentState != MonsterAI.State.Attacking && ai.CurrentState != MonsterAI.State.Staggered)
        {
            animator.SetFloat(ActionSpeedHash, 1.4f);
            animator.CrossFadeInFixedTime(RoarStateHash, Blend(StrikeFade, PoseMoving()), 0, 0f);
        }
    }

    private bool PlayOnArms(int state)
    {
        if (animator == null || !animator.isHuman || !animator.enabled || flinchLayer < 0 || !animator.HasState(flinchLayer, state))
        {
            return false;
        }

        animator.CrossFadeInFixedTime(state, FlinchFade, flinchLayer, 0f);
        return true;
    }

    private void OnDamaged(DamageInfo damage, DamageResult result)
    {
        float maxPoise = ai.Poise != null ? ai.Poise.Max : 30f;
        bool weighty = (damage.Technique & Weighty) != 0 || damage.Poise >= maxPoise * HeavyHitPoiseShare;
        lastBlowAt = Time.time;
        lastBlowFells = (damage.Technique & HitTechnique.Charged) != 0 || damage.Poise >= maxPoise * 0.75f;
        // A blow that staggered it already (the AI heard it first): a felling blow knocks it down. Never a great beast, boss or elite,
        // which only stagger (MonsterAI.TakeBlowOnPoise) unless they topple, and a topple is already down (OnStaggered: IsFelled).
        if (ai.CurrentState == MonsterAI.State.Staggered && lastBlowFells && !result.Killed && !ai.IsHeavyweight)
        {
            KnockDown(ai.StaggerSecondsLeft);
            return;
        }

        // An Unyielding elite doesn't flinch; a raised weapon guard shows its own jolt; a strike just broken off shows its reel.
        if (ai.IsUnyielding || ai.IsWeaponGuarding || interruptedFrame == Time.frameCount)
        {
            return;
        }

        if (TryBeastFlinch(damage, result, weighty))
        {
            return;
        }

        bool felt = animator != null && animator.isHuman && animator.enabled && result.Damage > 0f && !result.Killed && !result.Blocked
            && !damage.IsOverTime && (result.Damage >= health.MaxHealth * flinchShare || weighty);
        if (!felt || ai.CurrentState == MonsterAI.State.Staggered)
        {
            return;
        }

        // Struck while it recovers from its own blow: only its arms flinch, a punish seen that changes nothing.
        if (ai.CurrentState == MonsterAI.State.Attacking)
        {
            if (ai.TryGetOpening(out _, out _))
            {
                FlinchArms();
            }

            return;
        }

        // From behind, the blow tips it forward (MonsterPose); a flinch back from the front would read wrong.
        Vector3 cameFrom = -damage.Direction;
        cameFrom.y = 0f;
        if (cameFrom.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, cameFrom) > FromBehindDegrees)
        {
            return;
        }

        int state = weighty && animator.HasState(0, HeavyHitStateHash) ? HeavyHitStateHash : HitStateHash;
        if (animator.HasState(0, state))
        {
            animator.CrossFadeInFixedTime(state, FlinchBlend(), 0, 0f);
        }
    }

    // Down: it falls, lies while it staggers (the controller's "Down") and gets up a moment before the stagger ends.
    private void KnockDown(float seconds)
    {
        if (animator != null && animator.isHuman && animator.enabled && animator.HasState(0, KnockdownStateHash))
        {
            animator.CrossFadeInFixedTime(KnockdownStateHash, FlinchBlend(), 0, 0f);
            lastBlowFells = false;
            getUpAt = animator.HasState(0, GetUpStateHash) ? Time.time + Mathf.Max(0.5f, seconds - GetUpSeconds) : -1f;
        }
    }

    // Up off the ground and at the start of its hit, barely moving, so the blade finds a body standing where it should; then it plays out.
    private void OnHeldForFinish(float bladeIn)
    {
        if (animator != null && animator.isHuman && animator.HasState(0, HitStateHash))
        {
            animator.CrossFadeInFixedTime(HitStateHash, Blend(FinishFade, PoseMoving()), 0, 0f);
            animator.speed = 1f;
            holdSlowsAt = Time.time + FinishFade;
            holdEndsAt = Time.time + bladeIn;
        }
    }

    private void OnStaggered(float seconds)
    {
        // Felled (MonsterAI.IsFelled: caught reeling by a weighty blow, or a charged or crushing one broke it): down, not just reeling.
        // A great beast, boss or elite goes down only when the AI says so: a boss's topple (Monster Definition › Topple Seconds), never a
        // plain stagger after a weighty blow, which would lie it down for a stagger's length.
        if (ai.IsFelled || (!ai.IsHeavyweight && lastBlowFells && Time.time - lastBlowAt < 0.05f))
        {
            KnockDown(seconds);
            return;
        }

        if (hasStagger)
        {
            if (hasAttack) animator.ResetTrigger(attackHash);
            animator.SetTrigger(staggerHash);
        }
    }

    // The AI is free again before many strike clips end (Lost Rush: free at 1.3 s, clip to 5 s; stomps 2.4 s against 3.2 s), and a body
    // moving off while the clip plays out glides in its strike pose: the legs take over as it recovers. A stagger, a hop or death
    // play their own.
    private const float StrikeTailFade = 0.25f;

    private void HandStrikeTailToLegs(bool body, MonsterAI.State current)
    {
        int strike = strikeStateHash;
        strikeStateHash = 0;
        if (!body || strike == 0 || current == MonsterAI.State.Staggered || current == MonsterAI.State.Dead
            || current == MonsterAI.State.Hopping || current == MonsterAI.State.Attacking || !animator.HasState(0, LocomotionStateHash))
        {
            return;
        }

        // Standing, the follow-through plays out (a slam lands its weight); the legs take over once it moves (UpdateStrikeTail).
        tailStrikeHash = strike;
    }

    private int tailStrikeHash;
    private const float TailMovingSpeed = 0.3f;

    private void UpdateStrikeTail(float speed)
    {
        if (tailStrikeHash == 0 || animator == null || !animator.enabled)
        {
            return;
        }

        AnimatorStateInfo now = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        bool inTail = now.shortNameHash == tailStrikeHash || (releaseHash != 0 && now.shortNameHash == releaseHash);
        if (!inTail || ai.CurrentState == MonsterAI.State.Attacking)
        {
            tailStrikeHash = 0;
            return;
        }

        if (speed > TailMovingSpeed || ai.IsWaitingTurn || ai.IsStrafing)
        {
            tailStrikeHash = 0;
            animator.CrossFadeInFixedTime(LocomotionStateHash, Blend(StrikeTailFade, true), 0, 0f);
        }
    }

    private void OnStateChanged(MonsterAI.State previous, MonsterAI.State current)
    {
        if (current == MonsterAI.State.Dead && hasDead)
        {
            animator.SetBool(deadHash, true);
        }

        bool body = animator != null && animator.isHuman && animator.enabled;
        if (previous == MonsterAI.State.Attacking)
        {
            LeaveStrikePhases();
            HandStrikeTailToLegs(animator != null && animator.enabled, current);
            if (stumbling && body && current == MonsterAI.State.Chasing
                && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == StaggerStateHash && animator.HasState(0, LocomotionStateHash))
            {
                animator.CrossFadeInFixedTime(LocomotionStateHash, Blend(StumbleFade, true), 0, 0f);
            }

            stumbling = false;
        }

        // A channel broken off before it let go (a rout, a recoil) mustn't loop on.
        if (previous == MonsterAI.State.Attacking && releaseAt >= 0f)
        {
            releaseAt = -1f;
            if (body && current == MonsterAI.State.Chasing && animator.HasState(0, LocomotionStateHash))
            {
                animator.CrossFadeInFixedTime(LocomotionStateHash, Blend(StrikeFade, true), 0, 0f);
            }
        }

        // A friend's copy draws when the host's creature goes from idle to the chase (the host's own draw comes from MonsterAI.DrawStarted;
        // a search for a lost target, through Investigating, isn't a first sighting).
        if (ai.IsRemote && current == MonsterAI.State.Chasing && previous == MonsterAI.State.Idle
            && ai.Definition != null && ai.Definition.SpottedPause > 0f)
        {
            PlayDraw();
        }

        if (current == MonsterAI.State.Hopping && animator != null && animator.isHuman && animator.HasState(0, HopStateHash))
        {
            animator.SetFloat(ActionSpeedHash, HopPlayback);
            animator.CrossFadeInFixedTime(HopStateHash, HopFade, 0, 0f);
        }
    }
}
