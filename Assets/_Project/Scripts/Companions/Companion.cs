using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Someone who goes along with the player and fights at their side (GDD §15.5): the expedition in the prologue now,
/// raid companions later. It carries out its current <see cref="CompanionOrder"/> through
/// <see cref="CompanionTactics"/> (which enemy, where to stand), walks on the NavMesh, and at no health is knocked down
/// for a while instead of dying. Its parts are plain C#: <see cref="CompanionLeader"/> (whom it follows and their
/// target), <see cref="CompanionWeapon"/> (swings and arrows) and <see cref="CompanionBody"/> (animation and the weapon
/// in its hand).
/// <para>
/// Orders come from code (<see cref="Command(CompanionOrder)"/>: a story rally point, a future command wheel) or from the
/// player in conversation, as answers its CompanionDefinition lists. "Attack my target" is whatever the leader (the
/// player) last hit. Enemies see it as Player faction, but they go for the player first while they can reach them
/// (MonsterAI). How it fights is the CompanionDefinition; health and armour are its Combatant's stats.
/// It keeps a place in formation turned with the way the leader goes, leaves enemies another has, steps out of blows it sees
/// coming, keeps low while the player sneaks, catches up if it falls behind, and speaks up in a fight (CompanionBarks).
/// </para>
/// <para>
/// Where it belongs: on a character with a NavMeshAgent, a Combatant of the Player faction, a Damageable that isn't
/// destroyed on death, a solid (non-trigger) collider so enemies can see and hit it, and an Animator with Speed,
/// Attack and Dead parameters (MonsterHumanoid has them).
/// </para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent), typeof(Combatant), typeof(Damageable))]
public sealed class Companion : MonoBehaviour, IConversationTopics, IQuestPerson
{
    private const float ThinkInterval = 0.2f;

    private static readonly List<Companion> active = new List<Companion>();

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        active.Clear();
        holdingStory = null;
    }

    [SerializeField] private CompanionDefinition definition;
    [Tooltip("Who they are: the name used when they are knocked down.")]
    [SerializeField, QuestIdentity] private ResidentDefinition resident;
    [SerializeField] private CompanionOrder startingOrder = CompanionOrder.Follow;
    [Tooltip("Their place while following, turned with the way the leader is heading: (2, 0, -3) walks right of and behind them.")]
    [SerializeField] private Vector3 formationOffset;
    [Tooltip("Offer the definition's orders when the player talks to them.")]
    [SerializeField] private bool ordersInConversation = true;

    private readonly List<CompanionThreat> threats = new List<CompanionThreat>();
    private readonly List<MonsterAI> threatMonsters = new List<MonsterAI>();
    private readonly CompanionLeader leader = new CompanionLeader();
    private NavMeshAgent agent;
    private Combatant combatant;
    private Damageable health;
    private WoundTending tending;
    private Interactable interactable;
    private Talkable talkable;
    private CompanionBody body;
    private CompanionWeapon weapon;

    private CompanionIntent intent = CompanionIntent.Idle;
    private MonsterAI engaged;
    private Vector3 holdPoint;
    private float nextThink;
    private float getUpAt = -1f;
    private CompanionRevive revive;
    private float ownSpeed = -1f;
    private float walkingPace;
    private readonly CompanionBarks barks = new CompanionBarks();
    // The way the leader is heading, for its place in the formation. It keeps the last while they stand.
    private Vector3 heading = Vector3.forward;
    private Vector3 leaderWasAt;
    private float hurry = 1f;
    private float stuckSince = -1f;
    // Stepping out of a blow until then, and whose blow it last looked at, so it doesn't keep rolling for the same one.
    private float dodgingUntil = -1f;
    private MonsterAI watching;
    private float watchAgainAt;
    private bool shotBlocked;
    private float archerSide = 1f;
    private float nextArcherSideAt;
    private bool bleedsOut;
    private float bleedOutAt;
    // Their raid calling at work (a raid's companion only): knack, signature, stand (CompanionSignatureCaster).
    private CompanionSignatureCaster calling;
    private const float UnbrokenSeconds = 3f;

    private const float LeaderMovesFaster = 0.8f;
    private const float DodgeSeconds = 0.7f;
    private const float DodgeSpeed = 1.6f;
    private const float ChargeArc = 40f;
    private const float StuckLimit = 5f;
    private const float BehindArc = 110f;
    private const float WarnWithin = 7f;

    /// <summary>Every enabled companion, for systems that give orders or show them.</summary>
    public static IReadOnlyList<Companion> Active => active;

    public CompanionDefinition Definition => definition;

    /// <summary>More chance of reading a blow and stepping aside: who they are (CompanionPeople), kept under PeopleSettings › Most Dodge.</summary>
    public float DodgeBonus { get; set; }

    /// <summary>A share further they notice foes in the dark (Night Eyes: CompanionPeople).</summary>
    public float NightSight { get; set; }

    /// <summary>Their swings and arrows (CompanionPeople sets the kit's damage on it).</summary>
    public CompanionWeapon Weapon => weapon;

    /// <summary>The weapon the player gave them, shown in their hand instead of their kind's (CompanionKit). Set before they arm.</summary>
    public ItemDefinition KitWeapon { get; set; }

    /// <summary>Its body (animations, weapon), for a practice duel that borrows it (CompanionSpar).</summary>
    public CompanionBody Body => body;

    /// <summary>Their raid calling at work (knack, signature, stand), or null: not on a raid, or no calling.</summary>
    public CompanionSignatureCaster Calling => calling;

    /// <summary>Whom they follow (the player), or null.</summary>
    public Player Leader => leader.Player;

    /// <summary>The foes they are watching now (their last think), for their calling.</summary>
    public IReadOnlyList<MonsterAI> Threats => threatMonsters;

    /// <summary>The foe they are fighting now, or null.</summary>
    public MonsterAI Engaged => engaged;

    /// <summary>What their leader last hit, while it is still remembered.</summary>
    public MonsterAI LeaderTarget => leader.Target;

    public Combatant Combatant => combatant;

    /// <summary>Who speaks when they bark.</summary>
    public DialogueSpeaker Speaker => talkable != null ? talkable.Speaker : new DialogueSpeaker(DisplayName, transform);

    /// <summary>Damage their blows, arrows and signatures did this raid (the playtest's companion share).</summary>
    public float DamageDealt { get; private set; }

    /// <summary>Times they went down this raid.</summary>
    public int TimesDowned { get; private set; }

    /// <summary>Chance their blows and arrows lay <see cref="HitStatus"/> (a Hits Lay Status pick).</summary>
    public float HitStatusChance { get; set; }
    public StatusEffectDefinition HitStatus { get; set; }

    /// <summary>Takes up <paramref name="record"/>'s raid calling, if they have one (CompanionPeople.Apply, on a raid).</summary>
    public void TakeUpCalling(ResidentRecord record)
    {
        calling?.Release();
        calling = CompanionCallings.CallingOf(record) != null ? new CompanionSignatureCaster(this, record) : null;
    }

    /// <summary>Lays their calling down (the raid is over, or they are freed rather than along): buffs off, no key, nothing by itself.</summary>
    public void LeaveCalling()
    {
        calling?.Release();
        calling = null;
    }
    public CompanionOrder Order { get; private set; }

    /// <summary>Where Stay holds them.</summary>
    public Vector3 HoldPoint => holdPoint;
    public bool IsDowned => getUpAt >= 0f;

    /// <summary>Down but getting up by themselves (Unbroken, or a fight where nobody bleeds out): not left behind at a raid's end.</summary>
    public bool IsGettingUp => IsDowned && !IsLost && !float.IsPositiveInfinity(getUpAt);
    public string DisplayName => resident != null ? resident.DisplayName : name;
    public ResidentDefinition Resident => resident;

    /// <summary>What this raid has been for them, kept for when they get home.</summary>
    public int TimesHelpedUp { get; private set; }
    public int Kills { get; private set; }

    /// <summary>The creatures that knocked them down, by id (a mark of what downed them: ResidentMarks).</summary>
    public System.Collections.Generic.List<string> DownedBy { get; } = new System.Collections.Generic.List<string>();

    /// <summary>Foes felled, by the creature's id (marks earned by deeds: ResidentMarks).</summary>
    public System.Collections.Generic.Dictionary<string, int> KillsBy { get; } = new System.Collections.Generic.Dictionary<string, int>();

    /// <summary>On a raid: they were down too long and the forest has them (SettlementState.LoseResident).</summary>
    public bool IsLost { get; private set; }

    /// <summary>Seconds left to help them up, while they are down on a raid.</summary>
    public float BleedOutLeft => bleedsOut && IsDowned && !IsLost ? Mathf.Max(0f, bleedOutAt - Time.time) : 0f;

    public float HealthShare => health != null ? health.HealthFraction : 0f;

    /// <summary>
    /// Brings someone along on a raid, as their ResidentDefinition says. The copy wakes outside an inactive holder, so that it wakes
    /// as this person, with their model, not as the prefab. On a raid they don't get up by themselves.
    /// </summary>
    public static Companion SpawnForRaid(Companion prefab, ResidentDefinition who, Vector3 position) =>
        SpawnAs(prefab, who, who.RaidCompanion, position, true, true);

    /// <summary>Brings someone out as a companion who fights as <paramref name="how"/> says. Those who bleed out don't get up by themselves.</summary>
    public static Companion SpawnAs(Companion prefab, ResidentDefinition who, CompanionDefinition how, Vector3 position, bool bleedsOut, bool takesOrders)
    {
        var holder = new GameObject("Companion");
        holder.SetActive(false);
        Companion made = Instantiate(prefab, position, Quaternion.identity, holder.transform);
        made.resident = who;
        made.definition = how;
        made.bleedsOut = bleedsOut;
        made.ordersInConversation = takesOrders;
        made.name = who.DisplayName;
        if (who.Model != null)
        {
            Instantiate(who.Model, made.transform, false);
        }

        made.transform.SetParent(null, true);
        Destroy(holder);
        return made;
    }

    /// <summary>Stands still and stays out of fights while set (a story moment: before the expedition sets out).</summary>
    public bool Paused { get; set; }

    // A story's Hold the Party (HoldPartyNode): every companion stands until it lets go, or its scene is gone.
    private static StoryScript holdingStory;

    /// <summary>True while a story holds the party where it stands.</summary>
    public static bool HeldByStory => holdingStory != null;

    /// <summary>Holds every companion for a story (null lets them go).</summary>
    public static void HoldForStory(StoryScript story) => holdingStory = story;

    /// <summary>Someone lost, standing where a rumour said: they wait, nothing touches them, and there is no talking to them until they are found.</summary>
    public void StandLost()
    {
        Paused = true;
        health.AddInvulnerability(this);
        interactable.enabled = false;
    }

    /// <summary>They follow, as anyone would on a raid: they can fall, and can be helped up.</summary>
    public void FollowWhoFoundThem()
    {
        Paused = false;
        health.RemoveInvulnerability(this);
        interactable.enabled = true;
    }

    /// <summary>They go where they are told but leave enemies to the player (a lesson: nobody kills the practice target).</summary>
    public bool HoldFire { get; set; }

    /// <summary>Creatures they leave be unless it comes at them or their leader (a breach's band while it gathers: guards poking it over the
    /// wall turned it on them before it came on). Null: none.</summary>
    public Predicate<MonsterAI> LeavesBe { get; set; }

    /// <summary>True while the player sneaks and nothing has noticed yet: they keep low with them, start nothing, and don't give them away.</summary>
    public bool IsKeepingLow { get; private set; }

    public Vector3 FormationOffset
    {
        get => formationOffset;
        set => formationOffset = value;
    }

    public event Action<CompanionOrder> OrderChanged;

    /// <summary>Walks at this many metres a second (a party keeping one pace), or their own speed again when 0 or less.</summary>
    public void SetPace(float metresPerSecond)
    {
        walkingPace = Mathf.Max(0f, metresPerSecond);
        ApplySpeed();
    }

    /// <summary>Gives an order; Stay holds where they stand now.</summary>
    public void Command(CompanionOrder order) => Command(order, transform.position);

    /// <summary>Gives an order; <paramref name="spot"/> is where Stay holds.</summary>
    public void Command(CompanionOrder order, Vector3 spot)
    {
        holdPoint = spot;
        nextThink = 0f;
        if (order == Order)
        {
            return;
        }

        Order = order;
        OrderChanged?.Invoke(order);
    }

    private void Awake()
    {
        WalkerFootprints.AddTo(gameObject);
        ColdBreath.AddTo(gameObject);
        agent = GetComponent<NavMeshAgent>();
        ownSpeed = agent.speed;
        combatant = GetComponent<Combatant>();
        health = GetComponent<Damageable>();
        interactable = GetComponent<Interactable>();
        talkable = GetComponent<Talkable>();
        body = new CompanionBody(GetComponentInChildren<Animator>(), definition);
        if (definition == null || definition.Attack == null)
        {
            Debug.LogError("A Companion needs a CompanionDefinition with an Attack.", this);
            enabled = false;
            return;
        }

        if (health.DestroysOnDeath)
        {
            Debug.LogWarning("A companion's Damageable should not be destroyed on death; it is knocked down instead.", this);
        }

        weapon = new CompanionWeapon(transform, combatant, definition, body, IsFoe);
        Order = startingOrder;
        holdPoint = transform.position;
        revive = CompanionRevive.Create(this, definition.ReviveSeconds);
    }

    private void OnEnable()
    {
        active.Add(this);
        health.Died += OnKnockedDown;
        Damageable.AnyDamaged += CountKill;
    }

    private void OnDisable()
    {
        active.Remove(this);
        health.Died -= OnKnockedDown;
        Damageable.AnyDamaged -= CountKill;
        leader.Follow(null);
        body?.SetSheathed(false);
        calling?.Release();
    }

    private void Update()
    {
        leader.Follow(Player.Current);
        body.Arm(definition, KitWeapon);
        calling?.Update();
        bool talking = !IsDowned && ((talkable != null && talkable.IsTalking) || DialogueBox.IsTalkingTo(transform)) &&
            !MonsterAI.AnyHuntingPlayerSide();
        body.SetSheathed(talking);
        if (talking)
        {
            weapon.Cancel();
            Halt();
            body.SetSpeed(0f);
            return;
        }

        if (IsDowned)
        {
            // A cinematic that holds the world holds the player too, who can't reach them meanwhile: the bleeding waits.
            if (InGameCinematic.HoldsTheWorld)
            {
                bleedOutAt += Time.deltaTime;
                getUpAt += Time.deltaTime;
                return;
            }

            if (bleedsOut && Time.time >= bleedOutAt)
            {
                Lose();
            }
            else if (Time.time >= getUpAt)
            {
                GetUp(definition.GetUpHealth);
            }

            return;
        }

        // Getting up: on their feet before they move (CompanionBody.IsRising).
        if (body.IsRising)
        {
            Halt();
            body.SetSpeed(0f);
            return;
        }

        weapon.LandDue();
        // Companions wait out an in-game cinematic where they stand (2026-11-14: they had run off to the stones before the
        // old troll's cinematic was over), then go on with what they were doing.
        if (Paused || InGameCinematic.HoldsTheWorld || HeldByStory || leader.Player == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            Halt();
            body.SetSpeed(0f);
            return;
        }

        if (Time.time >= nextThink)
        {
            nextThink = Time.time + ThinkInterval;
            Think();
        }

        weapon.Fight(engaged, Time.time < dodgingUntil || shotBlocked);
        // Stops to listen while the player talks to them, unless there is fighting to do, and to bandage itself (WoundTending).
        if (tending == null)
        {
            tending = WoundTending.For(gameObject, DisplayName);
        }

        agent.isStopped = (threats.Count == 0 && talkable != null && talkable.IsTalking) || tending.IsBandaging;
        body.SetSpeed(agent.isStopped ? 0f : agent.velocity.magnitude, engaged == null ? walkingPace : 0f);
    }

    // ----- Deciding -----

    private void Think()
    {
        WatchLeader();
        PlayerStealth stealth = leader.Player.Stealth;
        IsKeepingLow = stealth != null && stealth.IsSneaking && !MonsterAI.AnyHuntingPlayerSide();
        GatherThreats();
        if (HoldFire || IsKeepingLow)
        {
            threats.Clear();
            threatMonsters.Clear();
        }

        calling?.Think(threatMonsters);
        Speak();
        if (GetsOutOfTheWay())
        {
            return;
        }

        MonsterAI leaderTarget = leader.Target;
        var situation = new CompanionSituation
        {
            // Support keeps out of the fighting while following, as when told to guard the leader: foes at them, or at itself.
            Order = Order == CompanionOrder.Follow && definition.StaysBack ? CompanionOrder.Defend : Order,
            Self = transform.position,
            Leader = leader.Player.transform.position,
            FollowPoint = CompanionTactics.FormationPoint(leader.Player.transform.position, heading, formationOffset),
            HoldPoint = holdPoint,
            LeaderTarget = leaderTarget != null ? threatMonsters.IndexOf(leaderTarget) : -1,
            Threats = threats,
        };

        intent = CompanionTactics.Decide(situation, definition.Ranges);
        engaged = intent.Action == CompanionAction.Attack ? threatMonsters[intent.Target] : null;
        shotBlocked = false;
        // An archer keeps its eyes on what it shoots while it moves about.
        agent.updateRotation = !(definition.IsRanged && engaged != null);
        KeepUp();
        switch (intent.Action)
        {
            case CompanionAction.Move:
                MoveTo(intent.Point);
                break;
            case CompanionAction.Attack:
                if (definition.IsRanged)
                {
                    Shoot();
                }
                else if (Flanking(out Vector3 flank))
                {
                    MoveTo(flank);
                }
                else if (Flat(engaged.transform.position - transform.position) > weapon.ReachFor(0.5f))
                {
                    MoveTo(engaged.transform.position);
                }
                else
                {
                    Halt();
                }

                break;
            default:
                Halt();
                break;
        }
    }

    // Blade: a foe that is on the leader is struck from its far side; true while they still have to get round it.
    private bool Flanking(out Vector3 point)
    {
        point = default;
        if (!definition.Flanks || engaged == null || !engaged.IsEngaging(leader.Player.Health))
        {
            return false;
        }

        Vector3 away = engaged.transform.position - leader.Player.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
        {
            return false;
        }

        point = engaged.transform.position + away.normalized * weapon.ReachFor(0.5f) * 0.75f;
        return Flat(point - transform.position) > 1.2f;
    }

    private void Shoot()
    {
        shotBlocked = !weapon.HasClearShot(engaged);
        if (Time.time >= nextArcherSideAt)
        {
            nextArcherSideAt = Time.time + 3f;
            archerSide = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        }

        Vector3? step = CompanionTactics.ArcherStep(transform.position, engaged.transform.position, definition.KeepAway, weapon.ReachFor(0.5f), !shotBlocked, archerSide);
        if (step.HasValue)
        {
            MoveTo(step.Value);
        }
        else
        {
            Halt();
        }
    }

    // Which way the leader is going. Standing or turning on the spot, the formation stays as it is: it doesn't spin round them.
    private void WatchLeader()
    {
        Vector3 at = leader.Player.transform.position;
        Vector3 moved = (at - leaderWasAt) / ThinkInterval;
        moved.y = 0f;
        leaderWasAt = at;
        if (moved.magnitude >= LeaderMovesFaster && moved.magnitude < 30f)
        {
            heading = Vector3.Slerp(heading, moved.normalized, 0.5f);
        }
    }

    private void ApplySpeed()
    {
        float speed = walkingPace > 0f ? walkingPace : ownSpeed * (IsKeepingLow ? definition.SneakSpeed : 1f) * hurry;
        agent.speed = Time.time < dodgingUntil ? speed * DodgeSpeed : speed;
    }

    // Falling behind: it hurries, and if that won't do, it comes up from behind the leader by other ways, where nobody sees it arrive. Only when
    // it is meant to be with them, and not on a walk or at a post.
    private void KeepUp()
    {
        hurry = 1f;
        bool following = walkingPace <= 0f && Order != CompanionOrder.Stay && threats.Count == 0;
        if (following)
        {
            float distance = Flat(leader.Player.transform.position - transform.position);
            bool moving = agent.velocity.sqrMagnitude > 0.04f || distance <= definition.Ranges.Slack * 2f;
            stuckSince = moving ? -1f : stuckSince >= 0f ? stuckSince : Time.time;
            CompanionTactics.CatchUp need = CompanionTactics.HowToCatchUp(distance, definition.HurryFrom, definition.WarpFrom,
                stuckSince >= 0f ? Time.time - stuckSince : 0f, StuckLimit);
            if (need == CompanionTactics.CatchUp.Hurrying)
            {
                hurry = definition.HurrySpeed;
            }
            else if (need == CompanionTactics.CatchUp.Warp)
            {
                Vector3 behind = leader.Player.transform.position - heading * (definition.HurryFrom + 4f);
                if (NavMesh.SamplePosition(behind, out NavMeshHit hit, 8f, agent.areaMask))
                {
                    agent.Warp(hit.position);
                    stuckSince = -1f;
                }
            }
        }

        ApplySpeed();
    }

    // A blow is coming that would reach it, and it may see it in time. True while it gets out of the way, which comes before anything else.
    private bool GetsOutOfTheWay()
    {
        if (Time.time < dodgingUntil)
        {
            return true;
        }

        bool wasDodging = dodgingUntil >= 0f;
        dodgingUntil = -1f;
        if (wasDodging)
        {
            ApplySpeed();
        }

        foreach (MonsterAI monster in threatMonsters)
        {
            AttackDefinition attack = monster.CurrentAttack;
            if (attack == null || !monster.IsClosingIn)
            {
                continue;
            }

            MonsterAttack action = monster.ActiveAction;
            bool charge = action != null && action.kind == MonsterAttackKind.Charge;
            float reach = charge ? action.chargeDistance : attack.Range + 0.4f;
            if (!CompanionTactics.InTheWay(transform.position, monster.transform.position, monster.AttackDirection, reach, charge ? ChargeArc : attack.Arc))
            {
                continue;
            }

            if (monster == watching && Time.time < watchAgainAt)
            {
                continue;
            }

            watching = monster;
            watchAgainAt = Time.time + attack.HitDelay + 0.5f;
            if (UnityEngine.Random.value >= Mathf.Min(PeopleSettings.Current.MostDodge, definition.ReadsAttacks + DodgeBonus))
            {
                continue;
            }

            dodgingUntil = Time.time + DodgeSeconds;
            ApplySpeed();
            MoveTo(CompanionTactics.StepOutOfTheWay(transform.position, monster.transform.position, monster.AttackDirection));
            return true;
        }

        return false;
    }

    private void Speak()
    {
        bool hunted = false;
        foreach (CompanionThreat threat in threats)
        {
            hunted |= threat.HuntsLeader || threat.HuntsSelf;
        }

        CompanionBarks.Moment moment = barks.Think(hunted, BlowFromBehindTheLeader(), health.HealthFraction, Time.time);
        if (DialogueBox.Current == null || !CompanionBarks.MaySpeak(moment, Time.time, DialogueBox.IsSpeaking))
        {
            return;
        }

        string[] lines = CompanionBarks.LinesFor(moment, resident != null ? resident.FightLines : null, definition.FightLines);
        if (lines == null || lines.Length == 0)
        {
            return;
        }

        if (DialogueBox.Current.Bark(talkable != null ? talkable.Speaker : new DialogueSpeaker(DisplayName, transform), lines[UnityEngine.Random.Range(0, lines.Length)]))
        {
            CompanionBarks.Spoke(moment, Time.time);
        }
    }

    private bool BlowFromBehindTheLeader()
    {
        Transform player = leader.Player.transform;
        foreach (MonsterAI monster in threatMonsters)
        {
            if (!monster.IsClosingIn || !monster.IsEngaging(leader.Player.Health))
            {
                continue;
            }

            Vector3 to = monster.transform.position - player.position;
            to.y = 0f;
            if (to.sqrMagnitude <= WarnWithin * WarnWithin && Vector3.Angle(player.forward, to) >= BehindArc)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The monsters' senses pass over this one while it keeps low.</summary>
    public static bool IsHidden(Component candidate) => candidate.TryGetComponent(out Companion companion) && companion.IsKeepingLow;

    private int TakenBy(MonsterAI monster)
    {
        int taken = 0;
        foreach (Companion other in active)
        {
            if (other != this && other.engaged == monster)
            {
                taken++;
            }
        }

        return taken;
    }

    // Enemies near it or its leader, and the leader's own target wherever it is.
    private void GatherThreats()
    {
        threats.Clear();
        threatMonsters.Clear();
        IDamageable leaderBody = leader.Player.Health;
        MonsterAI leaderTarget = leader.Target;
        float awareness = definition.Awareness * (NightSettings.IsDark ? 1f + NightSight : 1f);
        Vector3 self = transform.position;
        Vector3 leaderPosition = leader.Player.transform.position;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (!IsFoe(monster))
            {
                continue;
            }

            Vector3 position = monster.transform.position;
            if (monster != leaderTarget && Flat(position - self) > awareness && Flat(position - leaderPosition) > awareness)
            {
                continue;
            }

            if (LeavesBe != null && LeavesBe(monster) && !monster.IsEngaging(health) && !monster.IsEngaging(leaderBody))
            {
                continue;
            }

            threatMonsters.Add(monster);
            threats.Add(new CompanionThreat(position, monster.IsEngaging(leaderBody), monster.IsEngaging(health), TakenBy(monster)));
        }
    }

    private bool IsFoe(MonsterAI monster)
    {
        return monster != null && monster.CurrentState != MonsterAI.State.Dead
            && monster.TryGetComponent(out Combatant other) && combatant.IsHostileTo(other.Faction)
            && monster.TryGetComponent(out Damageable body) && body.IsAlive;
    }

    // ----- Knocked down -----

    private void CountKill(Damageable victim, DamageInfo damage, DamageResult result)
    {
        if (damage.Source == combatant && result.Landed && victim != null && victim.Category == TargetCategory.Creature)
        {
            DamageDealt += result.HealthLost;
            // A Shield's blow calls out what it strikes; a pick's status rides on blows and arrows (not a status's own ticks).
            if (!damage.IsOverTime && !result.Killed && victim.TryGetComponent(out MonsterAI struck))
            {
                // Never a boss or an elite: a shield on every swing held a boss off the player for the whole fight (review 2026-12-04).
                if (definition.DrawsAttention > 0f && (damage.Technique & HitTechnique.Melee) != 0
                    && struck.GetComponent<BossEncounter>() == null && struck.GetComponent<EliteCreature>() == null)
                {
                    struck.Taunt(combatant, definition.DrawsAttention, 6f);
                }

                if (HitStatus != null && HitStatusChance > 0f && UnityEngine.Random.value < HitStatusChance)
                {
                    StatusEffects.Apply(victim, HitStatus, combatant);
                }
            }
        }

        if (result.Killed && damage.Source == combatant)
        {
            Kills++;
            string kind = victim is Component part && part.TryGetComponent(out MonsterAI monster) && monster.Definition != null ? monster.Definition.Id : null;
            if (kind != null)
            {
                KillsBy[kind] = KillsBy.TryGetValue(kind, out int had) ? had + 1 : 1;
            }
        }
    }

    private void OnKnockedDown(Damageable victim, DamageInfo hit)
    {
        string by = hit.Source != null && hit.Source.TryGetComponent(out MonsterAI foe) && foe.Definition != null ? foe.Definition.Id : null;
        if (by != null)
        {
            DownedBy.Add(by);
        }

        TimesDowned++;
        bool unbroken = bleedsOut && calling != null && calling.TakeGetUpOnce();
        getUpAt = unbroken ? Time.time + UnbrokenSeconds : bleedsOut ? float.PositiveInfinity : Time.time + definition.DownedSeconds;
        bleedOutAt = Time.time + definition.BleedOutSeconds;
        weapon.Cancel();
        engaged = null;
        Halt();
        body.SetSpeed(0f);
        body.SetDown(true);

        if (interactable != null)
        {
            interactable.enabled = false;
        }

        revive.SetAvailable(true);
        if (unbroken)
        {
            GameMessages.Post($"{DisplayName} is down, and getting back up!", MessageKind.Warning);
            return;
        }

        GameMessages.Post(bleedsOut ? $"{DisplayName} is down! Hold {{key:Interact}} beside them within {definition.BleedOutSeconds:0} seconds, or they are lost."
            : $"{DisplayName} is down! Hold {{key:Interact}} beside them to help them up.", MessageKind.Warning);
    }

    private void Lose()
    {
        IsLost = true;
        revive.SetAvailable(false);
        GameMessages.Post($"{DisplayName} is gone.", MessageKind.Warning);
        if (resident != null && !string.IsNullOrWhiteSpace(resident.FallenLine))
        {
            GameMessages.Post($"{DisplayName}: \"{resident.FallenLine}\"", MessageKind.Warning);
        }

        if (agent != null)
        {
            agent.enabled = false;
        }

        enabled = false;
    }

    /// <summary>The player helped them up (CompanionRevive): sooner, and with more health than getting up alone.</summary>
    public void Revive()
    {
        if (!IsDowned)
        {
            return;
        }

        GetUp(definition.ReviveHealth);
        TimesHelpedUp++;
        GameMessages.Post($"{DisplayName} is back on their feet.", MessageKind.Gain);
        string[] thanks = resident != null && resident.FightLines.helpedUp.Length > 0 ? resident.FightLines.helpedUp : definition.FightLines?.helpedUp;
        if (thanks != null && thanks.Length > 0 && DialogueBox.Current != null)
        {
            DialogueBox.Current.Bark(talkable != null ? talkable.Speaker : new DialogueSpeaker(DisplayName, transform), thanks[UnityEngine.Random.Range(0, thanks.Length)]);
        }
    }

    private void GetUp(float healthShare)
    {
        getUpAt = -1f;
        health.Revive(healthShare);
        revive.SetAvailable(false);
        body.SetDown(false);

        if (interactable != null)
        {
            interactable.enabled = true;
        }

        nextThink = 0f;
    }

    // ----- Conversation -----

    /// <summary>The definition's orders, as answers in the player's conversation with them.</summary>
    public void AddTopics(MenuPage page, DialogueSpeaker speaker, Action afterAnswer)
    {
        if (!ordersInConversation || !enabled || IsDowned || Paused)
        {
            return;
        }

        foreach (CompanionOrderOption option in definition.Orders)
        {
            if (option == null || string.IsNullOrWhiteSpace(option.ask) || (option.order == Order && option.order != CompanionOrder.Stay))
            {
                continue;
            }

            CompanionOrderOption chosen = option;
            page.Add(new MenuAction(chosen.ask, null, true, () =>
            {
                Command(chosen.order);
                DialogueBox.Current.Say(speaker, chosen.reply);
            }));
        }
    }

    // ----- Moving -----

    private void MoveTo(Vector3 point)
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            return;
        }

        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 4f, agent.areaMask))
        {
            agent.SetDestination(hit.position);
        }
    }

    private void Halt()
    {
        if (agent.isActiveAndEnabled && agent.isOnNavMesh && agent.hasPath)
        {
            agent.ResetPath();
        }
    }

    private static float Flat(Vector3 offset)
    {
        offset.y = 0f;
        return offset.magnitude;
    }
}
