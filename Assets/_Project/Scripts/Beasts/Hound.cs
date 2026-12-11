using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// A hound's body at the player's side (Docs/TamingResearch_2026-12-05.md §5.2): the wolf's model and clips with a hound's coat, on the
/// player's side (Combatant: Ally), so creatures hunt it as they hunt companions. It follows, bites what comes at the player, growls
/// toward what hasn't noticed anyone, and on the player's word fetches what lies on a body, picks up a trail, or pins a creature. It is
/// never killed: beaten down it lies hurt (E helps it up) and gets up after a while. A pup only follows. What it is (name, bond, growth)
/// is its HoundRecord; PlayerHound puts it where the player is and gives it its orders. Nothing on it is saved.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent), typeof(Damageable), typeof(Combatant))]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "a hound follows only its own player")]
public sealed class Hound : MonoBehaviour, IInteractionVerb
{
    private const float ThinkEvery = 0.25f;
    private const float WarnEvery = 0.5f;
    private const float TrackEvery = 1f;
    private const float HandOver = 2.6f;
    private const float AtBody = 1.6f;
    /// <summary>Metres from a trail's end at which the player has got there (and a trail that near isn't worth following).</summary>
    public const float TrackArrived = 8f;
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int RestingHash = Animator.StringToHash("Resting");
    private static readonly int StrideHash = Animator.StringToHash("StrideRate");
    private static readonly int ActionSpeedHash = Animator.StringToHash("ActionSpeed");

    public enum Mode { Follow, Fight, Fetch, Track, Down, Waiting }

    private NavMeshAgent agent;
    private Damageable health;
    private Combatant combatant;
    private Interactable interactable;
    private Animator animator;
    private BeastSettings settings;
    private Vector3 bodyScale = Vector3.one;
    private readonly LeaseKey floor = new LeaseKey("a hound's health floor: never killed (Hound)");
    private static readonly LeaseKey PuppetHold = new LeaseKey("a hound drawn for the host's game (Hound.BecomePuppet)");

    private Transform leader;
    private Damageable target;
    private ILootSource fetching;
    private bool carrying;
    private Vector3 trail;
    private string trailName;
    private float nextThink;
    private float nextWarn;
    private float nextTrack;
    private float nextBite;
    private float downUntil;
    private bool holding;
    private Mode resume = Mode.Follow;
    // Co-op: drawn here for the host's game that runs it (CoopHounds); it neither thinks nor is hurt here.
    private bool puppetOnly;
    private Vector3 puppetTo;
    private float puppetYaw;
    private float puppetSpeed;
    private float puppetGrowth = -1f;
    private NavMeshPath path;

    /// <summary>What it is: its name, bond and growth (the Haven's hound, a found one's, a den pup's).</summary>
    public HoundRecord Record { get; private set; }
    public Mode Current { get; private set; } = Mode.Waiting;
    public bool IsDown => Current == Mode.Down;
    public bool IsPup => Record == null || !Record.IsGrown;
    public string Name => Record != null && !string.IsNullOrWhiteSpace(Record.name) ? Record.name : "the pup";
    public Damageable Health => health;
    /// <summary>How fast it moves now (its pose for friends' games).</summary>
    public float MoveSpeed => puppetOnly ? puppetSpeed : agent != null && agent.enabled && agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
    public bool IsPuppet => puppetOnly;

    /// <summary>Co-op: this copy only draws the host's hound (CoopHounds): no thinking, no pats, no hurt.</summary>
    public void BecomePuppet()
    {
        puppetOnly = true;
        Record = new HoundRecord { owned = true };
        // Its feet are held for as long as it is a copy (as a creature's copy's are: MonsterAI.MakeRemote).
        CreatureHold.Hold(this, PuppetHold, CreatureHold.Part.Feet);
        interactable.enabled = false;
        health.AddInvulnerability(this);
        Current = Mode.Follow;
    }

    /// <summary>Co-op: where the host's game has it now.</summary>
    public void Puppet(Vector3 position, float yaw, float speed, bool down, float growth, string named)
    {
        puppetTo = position;
        puppetYaw = yaw;
        puppetSpeed = speed;
        Current = down ? Mode.Down : Mode.Follow;
        if (Record.name != named)
        {
            Record.name = named;
            gameObject.name = named;
        }
        if (!Mathf.Approximately(growth, puppetGrowth) && animator != null)
        {
            puppetGrowth = growth;
            Record.growth = growth;
            animator.transform.localScale = bodyScale * Mathf.Clamp(growth, 0.2f, 1f);
        }
    }

    public string Verb => IsDown ? $"Help {Name} up" : Current == Mode.Waiting ? $"Call {Name}" : MayHarness(Player.Current) ? $"Put the harness on {Name}" : $"Pat {Name}";

    // The Hound Harness, in the player's bag, for a grown hound of the Haven's that has none yet.
    private bool MayHarness(Player player)
    {
        ItemDefinition harness = settings != null ? settings.HoundHarness : null;
        // Only the Haven's own hound: a found one's record is a copy until it is brought home (the harness would be lost with it).
        return harness != null && Record != null && Record == GameSession.Here.Hound && Record.IsGrown && !Record.harnessed && !puppetOnly
            && player != null && player.Bag != null
            && player.Bag.Container.Count(harness) > 0;
    }

    // Its health and armour: grown or not, and the harness if it wears one.
    private void SetStats(float growth)
    {
        combatant.Stats.SetBase(StatType.MaxHealth, HoundRules.MaxHealth(Record, growth, settings));
        combatant.Stats.SetBase(StatType.Armor, HoundRules.Armour(Record, settings));
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<Damageable>();
        combatant = GetComponent<Combatant>();
        interactable = GetComponent<Interactable>();
        animator = GetComponentInChildren<Animator>();
        settings = BeastSettings.Current;
        if (animator != null)
        {
            bodyScale = animator.transform.localScale;
        }

        interactable.Configure(InteractionAnimation.GatherLow, 0f, 2.5f, false, InteractionKind.Use);
        // The wolf's health bar came with the body: the player's side's colour, not a foe's.
        foreach (WorldHealthBar bar in GetComponentsInChildren<WorldHealthBar>(true))
        {
            foreach (Image fill in bar.GetComponentsInChildren<Image>(true))
            {
                if (fill.name == "Fill")
                {
                    fill.color = UIStyle.Current.Good;
                }
            }
        }
    }

    private void OnEnable()
    {
        health.Damaged += OnDamaged;
        interactable.Completed.AddListener(OnUsed);
    }

    private void OnDisable()
    {
        health.Damaged -= OnDamaged;
        interactable.Completed.RemoveListener(OnUsed);
    }

    /// <summary>Gives it what it is and whom it follows (null: it waits where it stands until called).</summary>
    public void Become(HoundRecord record, Transform follows)
    {
        Record = record;
        combatant.SetFaction(Faction.Ally);
        float growth = Mathf.Clamp(record != null ? record.growth : settings.PupSize, 0.2f, 1f);
        if (animator != null)
        {
            animator.transform.localScale = bodyScale * growth;
        }

        SetStats(growth);
        health.SetHealthFraction(1f);
        // Never killed: beaten down, it lies hurt and gets up (GoDown).
        health.HoldFloor(floor, 1f);
        leader = follows;
        Current = follows != null ? Mode.Follow : Mode.Waiting;
    }

    /// <summary>It follows <paramref name="player"/> from now on (a den pup taken, a lost hound called).</summary>
    public void Follow(Transform player)
    {
        leader = player;
        if (Current != Mode.Down)
        {
            Current = Mode.Follow;
        }
    }

    /// <summary>Fetch: it runs to <paramref name="source"/> and brings back what lies there. False when it can't now.</summary>
    public bool Fetch(ILootSource source)
    {
        if (source == null || IsDown || IsPup || leader == null)
        {
            return false;
        }

        fetching = source;
        carrying = false;
        resume = Mode.Follow;
        Current = Mode.Fetch;
        Bark();
        return true;
    }

    /// <summary>Track: it leads the way toward <paramref name="to"/> (<paramref name="what"/> for the words).</summary>
    public bool Track(Vector3 to, string what)
    {
        if (IsDown || IsPup || leader == null)
        {
            return false;
        }

        trail = to;
        trailName = what;
        nextTrack = 0f;
        resume = Mode.Follow;
        Current = Mode.Track;
        return true;
    }

    /// <summary>Hold: it goes for <paramref name="creature"/> and pins it as it gets there: a backstab's opening.</summary>
    public bool Hold(MonsterAI creature)
    {
        if (creature == null || IsDown || IsPup)
        {
            return false;
        }

        target = creature.GetComponent<Damageable>();
        holding = target != null;
        resume = Mode.Follow;
        Current = holding ? Mode.Fight : Current;
        return holding;
    }

    /// <summary>True while it is near enough the player to leave a raid with them (an extraction's reach).</summary>
    public bool IsNear(Vector3 player, float reach) => (transform.position - player).sqrMagnitude <= reach * reach;

    private void Update()
    {
        if (puppetOnly)
        {
            transform.position = Vector3.Lerp(transform.position, puppetTo, 1f - Mathf.Exp(-12f * Time.deltaTime));
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, puppetYaw, 0f), 1f - Mathf.Exp(-12f * Time.deltaTime));
            Animate();
            return;
        }

        // The Down timer runs wherever it lies, on the NavMesh or not.
        if (Current == Mode.Down && Time.time >= downUntil)
        {
            GetUp(settings.GetUpHealth);
        }

        if (agent == null || !agent.isOnNavMesh)
        {
            Animate();
            return;
        }

        switch (Current)
        {
            case Mode.Down:
                break;
            case Mode.Waiting:
                agent.isStopped = true;
                break;
            default:
                if (Time.time >= nextThink)
                {
                    nextThink = Time.time + ThinkEvery;
                    Think();
                }

                break;
        }

        if (Time.time >= nextWarn && !IsPup && Current != Mode.Down)
        {
            nextWarn = Time.time + WarnEvery;
            Warn();
        }

        Animate();
    }

    private void Think()
    {
        if (leader == null)
        {
            Current = Mode.Waiting;
            return;
        }

        // What comes at the player comes first, whatever it was doing (a pup keeps behind them); a fetch or a trail is taken up again after.
        if (!IsPup && Current != Mode.Fight)
        {
            Damageable threat = Threat();
            if (threat != null)
            {
                resume = Current == Mode.Fetch || Current == Mode.Track ? Current : Mode.Follow;
                target = threat;
                Current = Mode.Fight;
            }
        }

        switch (Current)
        {
            case Mode.Fight:
                Fight();
                break;
            case Mode.Fetch:
                FetchStep();
                break;
            case Mode.Track:
                TrackStep();
                break;
            default:
                FollowStep();
                break;
        }
    }

    private void FollowStep()
    {
        Vector3 player = leader.position;
        float distance = Vector3.Distance(transform.position, player);
        if (distance > settings.WarpDistance && NavMesh.SamplePosition(player - leader.forward * settings.FollowDistance, out NavMeshHit near, 4f, agent.areaMask))
        {
            agent.Warp(near.position);
            return;
        }

        bool sneaking = leader.TryGetComponent(out PlayerNoise noise) && noise.IsSneaking;
        Vector3 spot = player - leader.forward * settings.FollowDistance + leader.right * 1.2f;
        agent.speed = distance > settings.CatchUpDistance ? RunSpeed() : sneaking ? settings.HoundWalk * 0.8f : Mathf.Lerp(settings.HoundWalk, RunSpeed(), Mathf.InverseLerp(settings.FollowDistance, settings.CatchUpDistance, distance));
        if (distance <= settings.FollowDistance + 0.5f)
        {
            agent.isStopped = true;
            return;
        }

        GoTo(spot);
    }

    // Its run, or a galloping horse's pace when the player rides (it keeps up instead of falling behind and being brought along).
    private float RunSpeed()
    {
        if (leader != null && leader.TryGetComponent(out PlayerRiding riding) && riding.IsRiding && riding.Riding != null)
        {
            return Mathf.Max(settings.HoundRun, riding.Riding.Stats.gallopSpeed * riding.Riding.SpeedScale + 0.5f);
        }

        return settings.HoundRun;
    }

    private void Fight()
    {
        float hold = BreachFight() ? settings.GuardReach * 3f : settings.GuardReach * 1.5f;
        if (target == null || !target.IsAlive || target.IsBroken || (leader.position - target.transform.position).sqrMagnitude > hold * hold)
        {
            target = null;
            holding = false;
            Current = resume;
            resume = Mode.Follow;
            return;
        }

        Vector3 offset = target.transform.position - transform.position;
        offset.y = 0f;
        agent.speed = settings.HoundRun;
        if (offset.magnitude > settings.BiteReach + agent.radius)
        {
            GoTo(target.transform.position);
            return;
        }

        agent.isStopped = true;
        if (offset.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(offset), 540f * ThinkEvery);
        }

        if (Time.time < nextBite)
        {
            return;
        }

        nextBite = Time.time + settings.BiteEvery;
        if (animator != null)
        {
            animator.SetTrigger(AttackHash);
        }

        if (holding && target.TryGetComponent(out MonsterAI pinned))
        {
            holding = false;
            pinned.Stagger(settings.HoldStagger);
            PlaytestLogger.Note(PlaytestLog.HoundOrder, "hold", 1, Record != null ? $"{Record.bond:0}" : "");
            BeastSay.Post("Sword", $"{Name} pins it: strike from behind!", MessageKind.Gain);
        }

        var bite = new DamageInfo(combatant, null, settings.BiteDamage * Mathf.Clamp01(Record != null ? Record.growth : 1f), DamageType.Physical, false,
            target.transform.position + Vector3.up * 0.8f, offset.normalized, 8f, HitTechnique.None);
        target.ApplyDamage(bite);
    }

    // Something hunting the player or this hound, near the player: the nearest such creature. At home in a breach, any attacker near the
    // hound too: it defends the Haven (Docs/TamingResearch_2026-12-05.md §5.2).
    private Damageable Threat()
    {
        Damageable best = null;
        float bestDistance = float.MaxValue;
        WardBreachDirector breach = WardBreachDirector.Current;
        if (breach != null && breach.IsActive && Place.InOwnHaven)
        {
            float reach = settings.GuardReach * 2f;
            foreach (Damageable attacker in breach.Attackers)
            {
                float distance = attacker != null && attacker.IsAlive ? (attacker.transform.position - transform.position).sqrMagnitude : float.MaxValue;
                if (distance <= reach * reach && distance < bestDistance)
                {
                    bestDistance = distance;
                    best = attacker;
                }
            }

            if (best != null)
            {
                return best;
            }
        }

        Damageable playerBody = leader.GetComponent<Damageable>();
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || creature.CurrentState == MonsterAI.State.Dead || !creature.TryGetComponent(out Combatant side) || side.Faction != Faction.Enemy)
            {
                continue;
            }

            bool atUs = (playerBody != null && ReferenceEquals(creature.Target, playerBody)) || ReferenceEquals(creature.Target, health);
            float fromPlayer = (creature.transform.position - leader.position).sqrMagnitude;
            if (!atUs || fromPlayer > settings.GuardReach * settings.GuardReach)
            {
                continue;
            }

            float distance = (creature.transform.position - transform.position).sqrMagnitude;
            if (distance < bestDistance && creature.TryGetComponent(out Damageable body))
            {
                bestDistance = distance;
                best = body;
            }
        }

        return best;
    }

    // A breach at home: it may fight farther from the player, as the Haven's guards do.
    private static bool BreachFight() => WardBreachDirector.Current != null && WardBreachDirector.Current.IsActive && Place.InOwnHaven;

    private void FetchStep()
    {
        agent.speed = settings.HoundRun;
        if (!carrying)
        {
            if (fetching == null || fetching.IsGone)
            {
                BeastSay.Post("Bags", $"{Name}: it was gone.");
                fetching = null;
                Current = Mode.Follow;
                return;
            }

            if ((fetching.Position - transform.position).sqrMagnitude <= AtBody * AtBody)
            {
                carrying = true;
            }
            else
            {
                GoTo(fetching.Position);
            }

            return;
        }

        if ((leader.position - transform.position).sqrMagnitude > HandOver * HandOver)
        {
            GoTo(leader.position);
            return;
        }

        // At the player's feet: what it carried is theirs (taken as the player would take it, so what a body grants on opening is theirs).
        if (fetching == null || fetching.IsGone)
        {
            BeastSay.Post("Bags", $"{Name}: it was gone.");
        }
        else
        {
            int stacks = fetching.Items.CountItems() + fetching.Resources.Count;
            fetching.TakeAll(leader.gameObject, true);
            PlaytestLogger.Note(PlaytestLog.HoundOrder, "fetch", stacks, Record != null ? $"{Record.bond:0}" : "");
            BeastSay.Post("Bags", $"{Name} brings you its find.", MessageKind.Gain);
            if (Record != null)
            {
                HoundRules.Befriend(Record, settings.HoundBondPerFetch);
            }

            PlayerHorsemanship.PractiseWith(settings.ExperiencePerFetch);
        }

        fetching = null;
        carrying = false;
        Current = Mode.Follow;
    }

    private void TrackStep()
    {
        if ((leader.position - trail).sqrMagnitude <= TrackArrived * TrackArrived)
        {
            BeastSay.Post("Path", $"{Name}: here.");
            Current = Mode.Follow;
            return;
        }

        if (Time.time < nextTrack)
        {
            return;
        }

        nextTrack = Time.time + TrackEvery;
        agent.speed = settings.HoundRun * 0.7f;
        // A step along the way from the player toward the trail's end: it keeps Track Lead ahead of them, and waits there.
        if (path == null)
        {
            path = new NavMeshPath();
        }

        if (NavMesh.CalculatePath(leader.position, trail, agent.areaMask, path) && path.corners.Length > 1)
        {
            GoTo(AlongPath(path.corners, settings.TrackLead));
        }
        else
        {
            GoTo(leader.position + (trail - leader.position).normalized * settings.TrackLead);
        }
    }

    /// <summary>The point <paramref name="ahead"/> metres along a path's corners (its end when shorter).</summary>
    public static Vector3 AlongPath(Vector3[] corners, float ahead)
    {
        for (int i = 1; i < corners.Length; i++)
        {
            float leg = Vector3.Distance(corners[i - 1], corners[i]);
            if (leg >= ahead)
            {
                return Vector3.Lerp(corners[i - 1], corners[i], ahead / Mathf.Max(0.001f, leg));
            }

            ahead -= leg;
        }

        return corners[corners.Length - 1];
    }

    // A growl toward each creature near that hasn't noticed anyone yet, once (HorseSentinel's rule), unless another of the player's
    // animals warned of it first (MinimapSightings.FirstToWarn: one warning per creature).
    private void Warn()
    {
        float reach = settings.WarnReach * settings.WarnReach;
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || !HorseSentinel.Unnoticing(creature.CurrentState)
                || (creature.transform.position - transform.position).sqrMagnitude > reach
                || !creature.TryGetComponent(out Combatant side) || side.Faction != Faction.Enemy
                || !MinimapSightings.FirstToWarn(this, creature))
            {
                continue;
            }

            MinimapSightings.Show(creature, settings.WarnSeconds);
            if (settings.Growl != null)
            {
                AudioManager.Play(settings.Growl, transform.position);
            }

            BeastSay.Post("Eye", $"{Name} growls: {RumourWay.CompassPoint(creature.transform.position - transform.position)}.", MessageKind.Warning);
            return;
        }
    }

    private void OnDamaged(DamageInfo damage, DamageResult result)
    {
        if (Current != Mode.Down && health.IsBroken)
        {
            GoDown();
        }
    }

    private void GoDown()
    {
        Current = Mode.Down;
        resume = Mode.Follow;
        downUntil = Time.time + settings.DownedSeconds;
        target = null;
        fetching = null;
        holding = false;
        if (agent.isOnNavMesh)
        {
            agent.isStopped = true;
        }

        BeastSay.Post("Cross", $"{Name} is down: go to it.", MessageKind.Warning);
        PlaytestLogger.Note(PlaytestLog.HoundDown, Name, RaidDirector.Current != null ? Mathf.RoundToInt(RaidDirector.Current.Session.Elapsed) : 0);
    }

    private void GetUp(float share)
    {
        health.SetHealthFraction(Mathf.Max(health.HealthFraction, share));
        Current = leader != null ? Mode.Follow : Mode.Waiting;
        BeastSay.Post("Heart", $"{Name} is up.");
    }

    private void OnUsed()
    {
        GameObject user = interactable.Interactor;
        if (user == null || !Player.IsPlayer(user))
        {
            return;
        }

        if (IsDown)
        {
            GetUp(Mathf.Max(settings.GetUpHealth, 0.5f));
            return;
        }

        if (Current == Mode.Waiting)
        {
            Follow(user.transform);
            BeastSay.Post("Lead", $"{Name} comes to you.", MessageKind.Gain);
            return;
        }

        var player = user.GetComponent<Player>();
        if (MayHarness(player) && player.Bag.Container.Remove(settings.HoundHarness, 1) > 0)
        {
            Record.harnessed = true;
            float share = health.HealthFraction;
            SetStats(Record.growth);
            health.SetHealthFraction(share);
            Bark();
            BeastSay.Post("Bond", $"You buckle the harness on {Name}: tougher in a fight.", MessageKind.Gain);
            return;
        }

        Bark();
        bool fonder = Record != null && HoundRules.Pat(Record, PlantedTrees.Today, settings);
        if (fonder)
        {
            PlayerHorsemanship.PractiseWith(settings.ExperiencePerPat);
        }

        BeastSay.Post("Heart", fonder ? $"{Name}'s tail thumps." : $"{Name} leans into your hand.");
    }

    private void GoTo(Vector3 point)
    {
        agent.isStopped = false;
        agent.SetDestination(point);
    }

    private void Bark()
    {
        if (settings.Bark != null)
        {
            AudioManager.Play(settings.Bark, transform.position);
        }
    }

    private void Animate()
    {
        if (animator == null)
        {
            return;
        }

        float speed = MoveSpeed;
        animator.SetFloat(SpeedHash, speed, 0.1f, Time.deltaTime);
        animator.SetFloat(StrideHash, 1f);
        animator.SetFloat(ActionSpeedHash, 1f);
        animator.SetBool(RestingHash, Current == Mode.Down || (Current == Mode.Waiting && speed < 0.1f));
    }
}
