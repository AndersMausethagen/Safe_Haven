using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// How a monster carries out a strike once it has chosen to: aimed when it starts (so a target can still dodge), landing
/// through AttackResolver at the attack's Hit Delay, then recovering. The definition's actions (MonsterAttack) add
/// projectile bursts, charges that leave it exposed, howls that rally its side and summons that call in others, each with
/// its own cooldown; a melee action can go on into more blows, or hold its wind-up. Plain C#, owned by a MonsterAI, which decides when to strike and what to do after.
/// </summary>
public sealed class MonsterAttacks
{
    private readonly Transform self;
    private readonly MonsterDefinition definition;
    private readonly Combatant combatant;
    private readonly MonsterMovement movement;
    private readonly LayerMask targetLayers;
    private readonly float[] readyAt;
    private readonly List<GameObject> summoned = new List<GameObject>();
    // Which call made each summoned body: each summon action's limit counts its own (review 2026-12-03: the Heartroot's Marsh Light call
    // shared Call Roots' count, and never came while a root lived).
    private readonly Dictionary<GameObject, GameObject> summonedFrom = new Dictionary<GameObject, GameObject>();

    private float nextAttackTime;
    private float startTime;
    private Vector3 direction;
    private bool hitPending;
    // A strike begun (Begin) and not yet ended, and whether any of its blows has landed yet: a melee blow, the plain attack, a shot, a
    // lob or a charge's contact. What a cut-off strike gives back of its pressure booking (MonsterAI.CancelStrike).
    private bool striking;
    private bool landedAny;
    private MonsterAttack action;
    private int actionIndex = -1;
    private int shotsFired;
    private float chargeTravelled;
    private float chargeLength;
    private float exposedAt = -1f;
    private bool chargeHit;
    private int blowsLeft;
    private float holdFrom;
    private float holdLeft;
    private float hazardTravelled;
    private float trailTravelled;
    private readonly Damageable health;
    // A held wind-up stops here in its fill, before the end, so the blow is plainly still to come.
    public const float HoldAtShare = 0.6f;

    /// <summary>The stage of a boss's fight: what it knows so far.</summary>
    public int Phase { get; set; }

    /// <summary>A boss's rematch (it has fallen in this Haven before): its Rematch Only moves are used too (BossEncounter sets it).</summary>
    public bool Rematch { get; set; }

    public MonsterAttacks(Transform self, MonsterDefinition definition, Combatant combatant, MonsterMovement movement, LayerMask targetLayers)
    {
        this.self = self;
        this.definition = definition;
        this.combatant = combatant;
        this.movement = movement;
        this.targetLayers = targetLayers;
        readyAt = new float[definition.Attacks.Count];
        health = self.GetComponent<Damageable>();
    }

    /// <summary>Whom the current strike is at (set as it begins): a call reaches them, a screech tells the others.</summary>
    public IDamageable Target { get; set; }

    // Its own health as a share, for actions it only uses when hurt (Below Health).
    private float HealthShare => health != null && health.MaxHealth > 0f ? health.CurrentHealth / health.MaxHealth : 1f;

    /// <summary>How its target is moving, flat, for actions that aim ahead of it (Lead Target).</summary>
    public Vector3 TargetVelocity { get; set; }

    /// <summary>It always goes on into its follow-ups and holds the wind-ups it can hold (a Relentless elite).</summary>
    public bool AlwaysPresses { get; set; }

    /// <summary>Multiplies how long it waits between strikes (a frenzied elite). Wind-ups stay as they are, so they can still be read.</summary>
    public float CooldownScale { get; set; } = 1f;

    /// <summary>Tiers above the raid's whose actions and combos it knows (MonsterAI.MoveTierBonus: a Lost One's rank). 0: the raid's.</summary>
    public int TierBonus { get; set; }

    /// <summary>What it knows beyond its kind (MonsterAI.Learned: a Lost One's rank): floors on how often it strings and holds its strikes.</summary>
    public LearnedMoves Learned { get; set; }

    /// <summary>
    /// The chance a close strike goes on into its follow-ups: its own (or what it has learned, the higher) and <paramref name="pressingBonus"/>;
    /// 0 for any other action, one with none, or below its Combo From Tier (a string learned beyond its kind is known at every tier). The
    /// one rule for the roll (<see cref="Begin"/>) and the booking (<see cref="ExpectedFollowUps"/>, bug round 16). Pure, for tests.
    /// </summary>
    public static float ComboChance(MonsterAttack action, int tier, float pressingBonus, LearnedMoves learned)
    {
        if (action == null || action.kind != MonsterAttackKind.Melee || action.followUps == null || action.followUps.Length == 0)
        {
            return 0f;
        }

        if (tier < action.comboFromTier && learned.ComboChance <= 0f)
        {
            return 0f;
        }

        return Mathf.Max(action.comboChance, learned.ComboChance) + pressingBonus;
    }

    /// <summary>The chance a close strike holds its wind-up: the highest of its own, pressing's and what it has learned; 0 for any other
    /// action. Pure, for tests.</summary>
    public static float HoldChance(MonsterAttack action, float pressingHold, LearnedMoves learned) =>
        action == null || action.kind != MonsterAttackKind.Melee ? 0f : Mathf.Max(action.holdChance, Mathf.Max(pressingHold, learned.HoldChance));

    /// <summary>Whether the strike under way may hold its wind-up by its own Hold Chance or what it has learned (whether or not it will),
    /// so its warning never cues the parry before the hold point (AttackTelegraph). Pressing's hold is left out, as it always was, so
    /// every other creature's cue comes when it did.</summary>
    public bool MayHold => action != null && HoldChance(action, 0f, Learned) > 0f;

    /// <summary>
    /// The tier a creature fights at: the raid's (0 out of one) and <paramref name="bonus"/> more, the bonus never taking it past the
    /// highest tier. Pure, for tests.
    /// </summary>
    public static int KnownTier(int raidTier, int bonus) => raidTier + Mathf.Clamp(bonus, 0, Mathf.Max(0, Tiers.Max - raidTier));

    /// <summary>
    /// Few are on the target: this strike presses (combat review 2026-12-03, B3): Pressing Combo Bonus more combo chance, at least
    /// Pressing Hold Chance to hold a close wind-up, and Pressing Cooldown of its cooldown. Set by MonsterAI before each Begin.
    /// </summary>
    public bool Pressing { get; set; }

    private float PressScale => Pressing ? CombatTechniqueSettings.Current.PressingCooldown : 1f;

    /// <summary>The action of the current strike, or null for the definition's plain attack.</summary>
    public MonsterAttack Action => action;

    /// <summary>True while the call being raised is an alarm (Docs/EnemyAIReview_2026-11-19.md §8): only then does it carry Alarm Radius.</summary>
    public bool RaisingAlarm { get; set; }

    /// <summary>Above 0: a straight shot that one of the Haven's walls or gates would stop is thrown high over it instead, landing in a ring
    /// this wide (a breach's thrower: WardBreachDirector). 0: it shoots as it always does.</summary>
    public float OverWallsRadius { get; set; }

    /// <summary>True when it throws over the Haven's walls and one stands between <paramref name="from"/> and <paramref name="to"/>.</summary>
    public bool ThrowsOverWall(Vector3 from, Vector3 to) => OverWallsRadius > 0f && HavenWalls.StandsBetween(from, to);

    /// <summary>Whether an action may be used now by its own rules (its tier, phase, health and cooldown), wherever the foe stands: the
    /// alarm call on spotting, which isn't a blow and so has no reach to keep to.</summary>
    public bool CanUse(int index, bool isLeader)
    {
        if (index < 0 || index >= definition.Attacks.Count || definition.Attacks[index] == null)
        {
            return false;
        }

        MonsterAttack candidate = definition.Attacks[index];
        float inReach = Mathf.Max(candidate.minimumRange, Mathf.Min(candidate.maximumRange, candidate.minimumRange + 0.1f));
        return candidate.IsAvailable(inReach, Time.time, readyAt[index], isLeader, RaidTier, Phase, HealthShare, Rematch);
    }

    /// <summary>The attack of the current strike. Its Hit Delay is the wind-up before the hit.</summary>
    public AttackDefinition Attack => action == null ? definition.Attack : Blow > 0 ? action.followUps[Blow - 1] : action.attack;

    /// <summary>Which blow of a combo it is on: 0 for the first.</summary>
    public int Blow { get; private set; }

    /// <summary>True while it holds its wind-up: the strike's clock has stopped.</summary>
    public bool IsHolding { get; private set; }

    /// <summary>True while it is still coming at its target with a close strike, rather than spending a far one or recovering.</summary>
    public bool IsClosingIn => action == null || action.kind == MonsterAttackKind.Melee ? hitPending || blowsLeft > 0
        : action.kind == MonsterAttackKind.Charge && exposedAt < 0f;

    /// <summary>Where the current strike was aimed when it started; it doesn't follow the target.</summary>
    public Vector3 Direction => direction;

    /// <summary>True after a charge, while it stands open to a counter.</summary>
    public bool IsExposed => exposedAt >= 0f;

    /// <summary>Seconds the charge under way should take to meet a target that stands still, at its Charge Speed (0 for anything
    /// else): what a beast's leap is timed to.</summary>
    public float ChargeSeconds => action != null && action.kind == MonsterAttackKind.Charge && action.chargeSpeed > 0f
        ? chargeMeets / action.chargeSpeed : 0f;
    private float chargeMeets;

    /// <summary>A charge that ran out (or into a wall, or off the ground) without its blow landing: it overbalances while exposed.</summary>
    public bool ChargeMissed => exposedAt >= 0f && action != null && action.kind == MonsterAttackKind.Charge && !chargeHit;

    // The slowest a charge runs at the end of its overrun, as a share of its Charge Speed.
    private const float OverrunSlowest = 0.3f;
    // Slower than this its blow is spent: it stops testing for hits. From full pace down to here takes as long as the whole overrun
    // did at full pace, so the time a dodge has to beat is what it was (review 2026-12-03).
    public const float SpentPace = 0.5f;

    /// <summary>
    /// A charge's pace <paramref name="travelled"/> metres in, as a share of its Charge Speed: full until it meets where a standing
    /// target would be, then slowing over the overrun past it (Range + 0.7 m). A dodged charge ran that at full speed, its body towed
    /// through the strike's follow-through with its feet still (combat animation analysis 2026-12-03).
    /// </summary>
    public static float ChargePace(float travelled, float meets, float length)
    {
        if (travelled <= meets || length <= meets)
        {
            return 1f;
        }

        float through = Mathf.Clamp01((travelled - meets) / (length - meets));
        return Mathf.Lerp(1f, OverrunSlowest, through);
    }

    /// <summary>When its last shot or throw started (Time.time), for the ranged turns at the player.</summary>
    public float RangedStartedAt { get; private set; } = float.NegativeInfinity;

    /// <summary>Actions that hit from afar: a shot or a throw.</summary>
    public static bool IsRanged(MonsterAttackKind kind) => kind == MonsterAttackKind.Projectile || kind == MonsterAttackKind.Lob;

    /// <summary>The highest a lob leaves the hand, in metres above the thrower's feet: over a big troll's head, as every lob always did.</summary>
    public const float LobHandHeight = 2.2f;

    /// <summary>Metres over its own head a body shorter than that lets a lob go.</summary>
    public const float LobOverHead = 0.3f;

    /// <summary>
    /// How high a lob leaves a body <paramref name="bodyHeight"/> metres tall: from its own raised hand, so a small thrower's clod (the Troll
    /// Runt, 1.2 m, a pelter since answer 20 of 2026-12-10) doesn't appear out of the air a metre over it. A troll of 1.9 m or more throws
    /// from <see cref="LobHandHeight"/>, as before.
    /// </summary>
    public static float LobHand(float bodyHeight) => Mathf.Min(LobHandHeight, Mathf.Max(0.5f, bodyHeight) + LobOverHead);

    /// <summary>True once the last strike's cooldown is over.</summary>
    public bool IsReady => Time.time >= nextAttackTime;

    /// <summary>A weighted action just used counts this much at the next choice, so the same strike rarely comes twice running.</summary>
    public const float RepeatPenalty = 0.5f;

    /// <summary>A weighted action whose When Foe matches what its target is doing counts this many times over.</summary>
    public const float FoeBonus = 3f;

    // A choice by chance stands this long while the creature turns and closes, so it isn't rolled again every frame and what the foe
    // was doing when it chose (at its flank) still counts when it strikes.
    private const float ChoiceHoldSeconds = 0.6f;
    private int heldChoice = -1;
    private float choiceHeldUntil;
    private int lastActionIndex = -1;

    /// <summary>The action usable at <paramref name="distance"/> now (highest priority, or by chance among weighted ones), or -1.</summary>
    public int ChooseAction(float distance, bool isLeader, FoeDoing foe = FoeDoing.None)
    {
        float now = Time.time;
        IReadOnlyList<MonsterAttack> actions = definition.Attacks;
        if (heldChoice >= 0 && heldChoice < actions.Count && now < choiceHeldUntil && actions[heldChoice] != null
            && actions[heldChoice].IsAvailable(distance, now, readyAt[heldChoice], isLeader, RaidTier, Phase, HealthShare, Rematch)
            && !WeightlessReadyAbove(actions[heldChoice].priority, distance, now, isLeader))
        {
            return heldChoice;
        }

        int chosen = SelectAttack(actions, readyAt, distance, now, isLeader, RaidTier, Phase, HealthShare, lastActionIndex, foe, Random.value, Rematch);
        heldChoice = chosen >= 0 && actions[chosen].weight > 0f ? chosen : -1;
        choiceHeldUntil = now + ChoiceHoldSeconds;
        return chosen;
    }

    // A weightless action above this priority came ready (a call): it still goes first, whatever was chosen by chance.
    private bool WeightlessReadyAbove(int priority, float distance, float now, bool isLeader)
    {
        IReadOnlyList<MonsterAttack> actions = definition.Attacks;
        for (int i = 0; i < actions.Count; i++)
        {
            MonsterAttack candidate = actions[i];
            if (candidate != null && candidate.weight <= 0f && candidate.priority > priority
                && candidate.IsAvailable(distance, now, readyAt[i], isLeader, RaidTier, Phase, HealthShare, Rematch))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The strike that reaches <paramref name="distance"/>, spent or not, or -1: what it wheels round into when it answers a
    /// backstab. The blow it was knocked out of has just gone on cooldown, and that mustn't leave it with nothing to answer with.</summary>
    public int ChooseAnswer(float distance) => SelectAnswer(definition.Attacks, distance, Phase, RaidTier, Rematch);

    /// <summary>
    /// <see cref="ChooseAnswer"/>, pure for tests: the highest-priority strike of this stage that reaches, ready or not. Never an opener: a
    /// stage's set piece comes once, and its high priority would otherwise make it the answer to every backstab after it.
    /// </summary>
    public static int SelectAnswer(IReadOnlyList<MonsterAttack> actions, float distance, int phase, int tier, bool rematch = false)
    {
        int chosen = -1;
        for (int i = 0; i < actions.Count; i++)
        {
            MonsterAttack candidate = actions[i];
            if (candidate != null && candidate.Strikes && !candidate.opener && candidate.InPhase(phase) && candidate.KnownAt(tier) && candidate.InFight(rematch)
                && distance >= candidate.minimumRange && distance <= candidate.maximumRange
                && (chosen < 0 || candidate.priority > actions[chosen].priority))
            {
                chosen = i;
            }
        }

        return chosen;
    }

    // Read each time, as a creature can outlive a raid's start but never changes raids; a Lost One's rank adds to it (TierBonus).
    private int RaidTier => KnownTier(GameSession.ActiveRaid != null ? GameSession.ActiveRaid.Tier : 0, TierBonus);

    /// <summary>
    /// The action to use, or -1. The highest-priority ready one, as always, unless it has a Weight: then every ready action with a weight
    /// whose priority isn't below a ready weightless one is a candidate, picked by <paramref name="roll"/> (0-1) in proportion to its
    /// weight (<see cref="ChoiceWeight"/>: the one used last counts half, one matching what the foe does counts more). Pure, for tests.
    /// </summary>
    public static int SelectAttack(IReadOnlyList<MonsterAttack> attacks, float[] cooldowns, float distance, float now, bool isLeader, int tier = 0, int phase = 0, float health = 1f,
        int last = -1, FoeDoing foe = FoeDoing.None, float roll = 0f, bool rematch = false)
    {
        int chosen = -1;
        int weightlessTop = int.MinValue;
        for (int i = 0; i < attacks.Count; i++)
        {
            MonsterAttack candidate = attacks[i];
            if (candidate == null || !candidate.IsAvailable(distance, now, cooldowns[i], isLeader, tier, phase, health, rematch))
            {
                continue;
            }

            if (chosen < 0 || candidate.priority > attacks[chosen].priority)
            {
                chosen = i;
            }

            if (candidate.weight <= 0f)
            {
                weightlessTop = Mathf.Max(weightlessTop, candidate.priority);
            }
        }

        if (chosen < 0 || attacks[chosen].weight <= 0f)
        {
            return chosen;
        }

        float total = 0f;
        for (int i = 0; i < attacks.Count; i++)
        {
            total += BandWeight(attacks, cooldowns, i, distance, now, isLeader, tier, phase, health, weightlessTop, last, foe, rematch);
        }

        float pick = Mathf.Clamp01(roll) * total;
        int fallback = chosen;
        for (int i = 0; i < attacks.Count; i++)
        {
            float weight = BandWeight(attacks, cooldowns, i, distance, now, isLeader, tier, phase, health, weightlessTop, last, foe, rematch);
            if (weight <= 0f)
            {
                continue;
            }

            fallback = i;
            pick -= weight;
            if (pick < 0f)
            {
                return i;
            }
        }

        // A roll of exactly 1 lands past the last; it is the last candidate's.
        return fallback;
    }

    /// <summary>How much a weighted action counts in a choice: half if it was the last used, Foe Bonus times if it answers what the foe does.</summary>
    public static float ChoiceWeight(MonsterAttack action, bool usedLast, FoeDoing foe)
    {
        if (action == null || action.weight <= 0f)
        {
            return 0f;
        }

        return action.weight * (usedLast ? RepeatPenalty : 1f) * ((action.whenFoe & foe) != 0 ? FoeBonus : 1f);
    }

    private static float BandWeight(IReadOnlyList<MonsterAttack> attacks, float[] cooldowns, int i, float distance, float now, bool isLeader, int tier, int phase,
        float health, int weightlessTop, int last, FoeDoing foe, bool rematch)
    {
        MonsterAttack candidate = attacks[i];
        if (candidate == null || candidate.weight <= 0f || candidate.priority < weightlessTop
            || !candidate.IsAvailable(distance, now, cooldowns[i], isLeader, tier, phase, health, rematch))
        {
            return 0f;
        }

        return ChoiceWeight(candidate, i == last, foe);
    }

    /// <summary>True when one of its actions that strikes (not a howl) reaches <paramref name="distance"/>, so it can hold its ground.</summary>
    public bool AnyStrikeReaches(float distance, bool isLeader)
    {
        return HoldsGround(definition.Attacks, readyAt, distance, Time.time, RaidTier, Phase, HealthShare, isLeader, Rematch);
    }

    /// <summary>
    /// Whether a creature stops here rather than closing in: a strike is ready to use from here, or it is already within reach of its
    /// everyday strike, so it doesn't crowd its target between bites. What it can't use yet is no reason to wait: a wolf whose pounce is spent
    /// runs in to bite, and a Guardian whose wide slam is spent walks up to use its own. A creature whose only strike is on a long
    /// cooldown, such as a Mistwing's dive, has nothing to walk up with, so it keeps its distance until that is ready.
    /// </summary>
    public static bool HoldsGround(IReadOnlyList<MonsterAttack> attacks, float[] cooldowns, float distance, float now, int tier, int phase = 0,
        float health = 1f, bool isLeader = true, bool rematch = false)
    {
        float everyday = 0f;
        bool any = false, charges = false;
        for (int i = 0; i < attacks.Count; i++)
        {
            MonsterAttack candidate = attacks[i];
            // What it can't use at all yet, or any more (as IsAvailable: its phase, its tier, Below Health, the pack leader's own), is no
            // reason to stand.
            if (candidate == null || !candidate.Strikes || !candidate.InPhase(phase) || !candidate.KnownAt(tier) || !candidate.WhenHurt(health)
                || !candidate.InFight(rematch)
                || (candidate.packLeaderOnly && !isLeader))
            {
                continue;
            }

            bool inRange = distance >= candidate.minimumRange && distance <= candidate.maximumRange;
            if (inRange && now >= cooldowns[i])
            {
                return true;
            }

            // A stage's opener is a set piece, not the strike it walks up with.
            if (candidate.opener)
            {
                continue;
            }

            if (candidate.kind == MonsterAttackKind.Charge)
            {
                charges |= inRange;
            }
            else if (!any || candidate.maximumRange < everyday)
            {
                any = true;
                everyday = candidate.maximumRange;
            }
        }

        return any ? distance <= everyday : charges;
    }

    /// <summary>How high a leaping charge has the body right now, in metres: it rises and falls over the length of the charge.</summary>
    public float LeapHeight
    {
        get
        {
            if (action == null || action.kind != MonsterAttackKind.Charge || action.leapHeight <= 0f || exposedAt >= 0f || chargeLength <= 0f)
            {
                return 0f;
            }

            float through = Mathf.Clamp01(chargeTravelled / chargeLength);
            return action.leapHeight * 4f * through * (1f - through);
        }
    }

    /// <summary>Starts a strike toward <paramref name="toTarget"/>: action <paramref name="index"/>, or -1 for the plain
    /// attack.</summary>
    public void Begin(int index, Vector3 toTarget)
    {
        // Only the call raised on spotting is an alarm; MonsterAI sets RaisingAlarm just before it, and anything else clears it.
        if (index < 0 || definition.Attacks[index] == null || !definition.Attacks[index].onSpotted)
        {
            RaisingAlarm = false;
        }
        actionIndex = index;
        action = index >= 0 ? definition.Attacks[index] : null;
        heldChoice = -1;
        if (index >= 0)
        {
            lastActionIndex = index;
        }

        if (action != null && action.kind == MonsterAttackKind.Charge && action.leadTarget > 0f)
        {
            toTarget += TargetVelocity * (toTarget.magnitude / Mathf.Max(action.chargeSpeed, 0.1f) * action.leadTarget);
        }

        direction = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : self.forward;
        startTime = Time.time;
        if (action != null && IsRanged(action.kind))
        {
            RangedStartedAt = Time.time;
        }

        hitPending = true;
        striking = true;
        landedAny = false;
        shotsFired = 0;
        chargeTravelled = 0f;
        hazardTravelled = 0f;
        trailTravelled = 0f;
        chargeLength = action != null ? Mathf.Min(action.chargeDistance, toTarget.magnitude + 0.7f) : 0f;
        // Where it should meet a target that stands: its blow reaches from Range short of it (a leap timed to the whole run landed
        // after the bite, probe 2026-11-26).
        // The action's own attack, not Attack: Blow isn't reset yet, and a leftover follow-up index would read past a new action's
        // follow-ups (review 2026-11-26: a friend's copy can start a strike while still in a combo's blow).
        AttackDefinition chargedWith = action != null ? action.attack : null;
        chargeMeets = Mathf.Clamp(toTarget.magnitude - (chargedWith != null ? chargedWith.Range : 0f), 0f, chargeLength);
        exposedAt = -1f;
        chargeHit = false;
        Blow = 0;
        bool melee = action != null && action.kind == MonsterAttackKind.Melee;
        CombatTechniqueSettings pressRules = Pressing ? CombatTechniqueSettings.Current : null;
        float comboChance = ComboChance(action, RaidTier, pressRules != null ? pressRules.PressingComboBonus : 0f, Learned);
        float holdChance = HoldChance(action, pressRules != null ? pressRules.PressingHoldChance : 0f, Learned);
        blowsLeft = melee && action.followUps != null && (AlwaysPresses || (comboChance > 0f && Random.value < comboChance)) ? action.followUps.Length : 0;
        holdLeft = melee && holdChance > 0f && (AlwaysPresses || Random.value < holdChance) ? action.holdSeconds : 0f;
        holdFrom = action != null && action.attack != null ? action.attack.HitDelay * HoldAtShare : 0f;
        PlannedFollowUps = blowsLeft;
        PlannedHold = holdLeft;
    }

    /// <summary>The follow-up blows this strike was begun with (its combo roll), before any is struck.</summary>
    public int PlannedFollowUps { get; private set; }

    /// <summary>How long this strike was begun to hold its wind-up (its hold roll), 0 for none.</summary>
    public float PlannedHold { get; private set; }

    /// <summary>Co-op, a friend's copy: the strike just begun goes as the host's creature rolled it (its follow-ups and its hold), not as
    /// this game's own rolls would have it.</summary>
    public void PlayAsPlanned(int followUps, float hold)
    {
        bool melee = action != null && action.kind == MonsterAttackKind.Melee;
        blowsLeft = melee && action.followUps != null ? Mathf.Clamp(followUps, 0, action.followUps.Length) : 0;
        holdLeft = melee ? Mathf.Max(0f, hold) : 0f;
        PlannedFollowUps = blowsLeft;
        PlannedHold = holdLeft;
    }

    /// <summary>Carries the strike on. False once it is over, so the owner goes back to the chase.</summary>
    /// <param name="aimPoint">Where projectiles fly (the target), or null to shoot along the strike's direction.</param>
    public bool Update(Vector3? aimPoint)
    {
        AttackDefinition attack = Attack;
        if (attack == null)
        {
            return false;
        }

        // Set here and not worked out from the clock, which this moves back: whoever else reads it this frame must see the same answer.
        IsHolding = holdLeft > 0f && Time.time - startTime >= holdFrom;
        if (IsHolding)
        {
            holdLeft -= Time.deltaTime;
            startTime += Time.deltaTime;
            Aim(aimPoint);
        }

        movement.TurnTowards(direction);
        float elapsed = Time.time - startTime;
        if (action != null)
        {
            return UpdateAction(attack, elapsed, aimPoint);
        }

        if (hitPending && elapsed >= attack.HitDelay)
        {
            hitPending = false;
            landedAny = true;
            AttackResolver.Execute(combatant, attack, definition.AttackDamage, self.position, direction, targetLayers);
            Shake(attack, definition.AttackDamage);
        }

        if (elapsed >= attack.RecoveryTime)
        {
            nextAttackTime = Time.time + definition.AttackCooldown * CooldownScale * PressScale;
            return false;
        }

        return true;
    }

    /// <summary>Breaks off the strike (a stagger): nothing lands, and the action's cooldown still applies.</summary>
    public void Cancel()
    {
        if (action != null && actionIndex >= 0)
        {
            readyAt[actionIndex] = action.ReadyAfter(Time.time, CooldownScale * PressScale);
        }

        action = null;
        actionIndex = -1;
        hitPending = false;
        striking = false;
        exposedAt = -1f;
        EndBlows();
    }

    private void EndBlows()
    {
        Blow = 0;
        blowsLeft = 0;
        holdLeft = 0f;
        IsHolding = false;
    }

    private void Aim(Vector3? aimPoint)
    {
        if (aimPoint.HasValue)
        {
            Vector3 toAim = aimPoint.Value - self.position;
            toAim.y = 0f;
            direction = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : direction;
        }
    }

    /// <summary>Ends an interruptible action hit during its wind-up. With <paramref name="breakThrough"/> (a heavy blow, Combat
    /// Technique Settings › Break Through) the action needn't be Interruptible. True when that happened.</summary>
    public bool TryInterrupt(float healthLost, bool breakThrough = false)
    {
        if (action == null || (!action.interruptible && !breakThrough) || healthLost <= 0f || !IsWindingUp)
        {
            return false;
        }

        Finish();
        return true;
    }

    /// <summary>
    /// How many follow-ups <paramref name="action"/> may be expected to bring, by the same rule <see cref="Begin"/> rolls them by (melee
    /// only, from its Combo From Tier, its combo chance or what it has learned, and pressing's bonus: <see cref="ComboChance"/>): what a
    /// strike costs of the pressure budget before it starts. The two disagreed (bug round 16: a tier I crowd was booked for follow-ups it
    /// can't throw, and struck half as often as tuned).
    /// </summary>
    public float ExpectedFollowUps(MonsterAttack action)
    {
        if (action == null || action.kind != MonsterAttackKind.Melee || action.followUps == null || action.followUps.Length == 0)
        {
            return 0f;
        }

        if (AlwaysPresses)
        {
            return action.followUps.Length;
        }

        float chance = ComboChance(action, RaidTier, Pressing ? CombatTechniqueSettings.Current.PressingComboBonus : 0f, Learned);
        return action.followUps.Length * Mathf.Min(1f, chance);
    }

    /// <summary>The strike under way still has its first blow to land (a stagger now cuts it off before any harm).</summary>
    public bool BlowStillToLand => striking && !landedAny;

    /// <summary>True while the action in progress hasn't landed its blow yet.</summary>
    public bool IsWindingUp => action != null && hitPending && Time.time - startTime < Attack.HitDelay;

    /// <summary>No new strike for <paramref name="seconds"/> (catching its breath after a stagger).</summary>
    public void Delay(float seconds)
    {
        nextAttackTime = Time.time + seconds;
    }

    /// <summary>No new strike for at least <paramref name="seconds"/>: a wait already longer stands.</summary>
    public void DelayAtLeast(float seconds)
    {
        nextAttackTime = Mathf.Max(nextAttackTime, Time.time + seconds);
    }

    /// <summary>
    /// True once the strike has spent itself and nothing more follows (the blow landed with no follow-up to come, a charge ended exposed,
    /// the last shot is away): the opening before it can act again. <paramref name="left"/> and <paramref name="length"/> are its seconds.
    /// </summary>
    public bool TryGetOpening(out float left, out float length)
    {
        left = length = 0f;
        AttackDefinition attack = Attack;
        if (attack == null)
        {
            return false;
        }

        float elapsed = Time.time - startTime;
        float spent = attack.HitDelay, end = attack.RecoveryTime;
        if (action != null)
        {
            switch (action.kind)
            {
                case MonsterAttackKind.Charge:
                    if (exposedAt < 0f)
                    {
                        return false;
                    }

                    left = action.exposedSeconds - (Time.time - exposedAt);
                    length = action.exposedSeconds;
                    return left > 0f && length > 0f;
                case MonsterAttackKind.Projectile:
                case MonsterAttackKind.Lob:
                    if (shotsFired < action.burstCount)
                    {
                        return false;
                    }

                    spent = attack.HitDelay + (action.burstCount - 1) * action.burstInterval;
                    end = Mathf.Max(attack.RecoveryTime, spent + (action.kind == MonsterAttackKind.Lob ? 0.3f : 0.5f));
                    break;
                default:
                    if (hitPending || blowsLeft > 0)
                    {
                        return false;
                    }

                    break;
            }
        }
        else if (hitPending)
        {
            return false;
        }

        left = end - elapsed;
        length = end - spent;
        return left > 0f && length > 0f;
    }

    /// <summary>
    /// It was called up itself: its own calls are never used, so a call can't call up callers (the user, 2026-11-29: the Small Moss Troll calls
    /// its own kind, and each one called called two more, without end, in both co-op games).
    /// </summary>
    /// <summary>When action <paramref name="index"/> may be used again (Time.time; infinity: never, a call of one called up).</summary>
    public float ReadyAt(int index) => index >= 0 && index < readyAt.Length ? readyAt[index] : float.PositiveInfinity;

    public void ForbidSummons()
    {
        IReadOnlyList<MonsterAttack> actions = definition.Attacks;
        for (int i = 0; i < actions.Count && i < readyAt.Length; i++)
        {
            if (actions[i] != null && actions[i].kind == MonsterAttackKind.Summon)
            {
                readyAt[i] = float.PositiveInfinity;
            }
        }
    }

    /// <summary>What it called up runs from the fight for <paramref name="seconds"/> (their summoner fell).</summary>
    public void RoutSummoned(float seconds)
    {
        foreach (GameObject root in summoned)
        {
            if (root == null)
            {
                continue;
            }

            foreach (MonsterAI ai in root.GetComponentsInChildren<MonsterAI>())
            {
                ai.Rout(seconds);
            }
        }
    }

    private bool UpdateAction(AttackDefinition attack, float elapsed, Vector3? aimPoint)
    {
        if (elapsed < attack.HitDelay)
        {
            return true;
        }

        switch (action.kind)
        {
            case MonsterAttackKind.Projectile:
                if (shotsFired < action.burstCount && elapsed >= attack.HitDelay + shotsFired * action.burstInterval)
                {
                    FireProjectile(aimPoint);
                    shotsFired++;
                }
                if (shotsFired >= action.burstCount
                    && elapsed >= Mathf.Max(attack.RecoveryTime, attack.HitDelay + (action.burstCount - 1) * action.burstInterval + 0.5f))
                {
                    return Finish();
                }
                return true;
            case MonsterAttackKind.Lob:
                if (shotsFired < action.burstCount && elapsed >= attack.HitDelay + shotsFired * action.burstInterval)
                {
                    ThrowLob(aimPoint);
                    shotsFired++;
                }
                if (shotsFired >= action.burstCount
                    && elapsed >= Mathf.Max(attack.RecoveryTime, attack.HitDelay + (action.burstCount - 1) * action.burstInterval + 0.3f))
                {
                    return Finish();
                }
                return true;
            case MonsterAttackKind.Charge:
                return UpdateCharge(attack);
            case MonsterAttackKind.Howl:
                if (hitPending)
                {
                    hitPending = false;
                    Howl();
                }
                return elapsed < attack.RecoveryTime || Finish();
            case MonsterAttackKind.Summon:
                if (hitPending)
                {
                    hitPending = false;
                    Summon();
                }
                return elapsed < attack.RecoveryTime || Finish();
            default:
                if (hitPending)
                {
                    hitPending = false;
                    landedAny = true;
                    float damage = action.damage;
                    AttackResolver.Execute(combatant, attack, damage, self.position, direction, targetLayers);
                    // What the blow met can break the strike off as it lands (a parry staggers it: Cancel), and then there
                    // is no action left to go on with (a NullReferenceException in the user's 2026-11-15 playtest).
                    if (action == null)
                    {
                        return false;
                    }

                    Shake(attack, damage);
                }

                if (blowsLeft > 0 && elapsed >= attack.HitDelay + action.comboGap)
                {
                    blowsLeft--;
                    Blow++;
                    Aim(aimPoint);
                    startTime = Time.time;
                    hitPending = true;
                    return true;
                }

                return elapsed < attack.RecoveryTime || Finish();
        }
    }

    private bool UpdateCharge(AttackDefinition attack)
    {
        if (exposedAt >= 0f)
        {
            return Time.time - exposedAt < action.exposedSeconds || Finish();
        }

        if (!movement.EnsureOnNavMesh())
        {
            exposedAt = Time.time;
            return true;
        }

        // A leap keeps its pace: its arc is laid over the whole run (LeapHeight), and slowed it would hang in the air.
        float pace = action.leapHeight > 0f ? 1f : ChargePace(chargeTravelled, chargeMeets, chargeLength);
        float step = Mathf.Min(action.chargeSpeed * pace * Time.deltaTime, chargeLength - chargeTravelled);
        bool blocked = movement.Rush(direction, step);
        chargeTravelled += step;
        hazardTravelled += step;
        trailTravelled += step;
        GroundImpactDefinition plough = attack.GroundImpact;
        if (plough != null && plough.Mark == GroundMarkShape.Furrow && trailTravelled >= plough.FurrowLength)
        {
            trailTravelled = 0f;
            GroundImpacts.Strike(attack, combatant, self.position, direction, true);
        }
        if (action.hazardPrefab != null && action.hazardEvery > 0f && hazardTravelled >= action.hazardEvery)
        {
            hazardTravelled = 0f;
            GroundHazard.Spawn(action.hazardPrefab, self.position, combatant);
        }
        if (!chargeHit && pace >= SpentPace)
        {
            landedAny = true;
            chargeHit = AttackResolver.Execute(combatant, attack, action.damage, self.position, direction, targetLayers) > 0;
            // A charge met by a parry or a shield is broken off as it lands (Cancel): nothing is left to finish.
            if (action == null)
            {
                return false;
            }
        }

        if (blocked || chargeTravelled >= chargeLength || chargeHit)
        {
            exposedAt = Time.time;
            movement.Stop();
            GroundImpacts.Strike(attack, combatant, self.position + direction * 0.8f, direction, false, action.damage);
            if (action.hazardPrefab != null && action.hazardEvery <= 0f)
            {
                GroundHazard.Spawn(action.hazardPrefab, self.position, combatant);
            }
        }

        return true;
    }

    // A call: its side nearby (or only itself) hits harder, mends, hurries or hardens for a while; the others of its side
    // learn where its foe is; its foe, near and in sight, is laid under a spell and drawn in.
    private void Howl()
    {
        bool rallies = action.damageBonus > 0f || action.healShare > 0f || action.speedBonus > 0f || action.hasteBonus > 0f || action.toughness > 0f;
        if (rallies)
        {
            foreach (MonsterAI other in MonsterAI.Active)
            {
                if (other.CurrentState == MonsterAI.State.Dead || !other.TryGetComponent(out Combatant side) || side.Faction != combatant.Faction
                    || (action.selfOnly ? other.transform != self : Vector3.Distance(self.position, other.transform.position) > action.buffRadius))
                {
                    continue;
                }

                MonsterHowlBuff.For(other.gameObject, action).Refresh(action);
            }
        }

        Component foe = Target as Component;
        // A raised alarm carries further than the call's rally (§8).
        bool alarm = action.onSpotted && RaisingAlarm;
        RaisingAlarm = false;
        float alertReach = alarm ? Mathf.Max(action.buffRadius, action.alarmRadius) : action.buffRadius;
        if (action.alertsOthers && foe != null)
        {
            if (alarm)
            {
                PlaytestLogger.Note(PlaytestLog.EnemyAI, "Alarm", 0, self.name);
            }

            foreach (MonsterAI other in MonsterAI.Active)
            {
                if (other.transform != self && other.CurrentState != MonsterAI.State.Dead && other.TryGetComponent(out Combatant side)
                    && side.Faction == combatant.Faction && Vector3.Distance(self.position, other.transform.position) <= alertReach
                    && !(other.Target is Component busy && busy != null))
                {
                    other.EngageIfSeen(Target);
                }
            }
        }

        if ((action.foeStatus != null || Mathf.Abs(action.foePull) > 0.01f) && foe != null && Target.IsAlive
            && Vector3.Distance(self.position, foe.transform.position) <= action.buffRadius && InSight(foe.transform))
        {
            if (action.foeStatus != null && foe is Damageable body)
            {
                StatusEffects.Apply(body, action.foeStatus, combatant);
            }

            ForcedMove.Drag(foe.transform, self.position, action.foePull, Mathf.Min(1.5f, action.buffSeconds));
        }

        if (!string.IsNullOrWhiteSpace(action.announce))
        {
            GameMessages.Post($"{definition.DisplayName} {action.announce}", MessageKind.Warning);
        }
        else if (action.damageBonus > 0f)
        {
            GameMessages.Post($"{definition.DisplayName} howls! Nearby monsters gain +{action.damageBonus:P0} damage.", MessageKind.Warning);
        }
    }

    // Nothing solid between its eyes and the foe's chest.
    private bool InSight(Transform foe)
    {
        Vector3 eye = self.position + Vector3.up * 1.5f;
        Vector3 chest = foe.position + Vector3.up * 1.2f;
        return !Physics.Linecast(eye, chest, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)
            || hit.transform.IsChildOf(foe) || hit.transform.IsChildOf(self);
    }

    // The blow strikes the ground where it lands (its Ground Impact): a stomp at its feet, a sweep ahead of it.
    private void Shake(AttackDefinition attack, float damage)
    {
        if (attack.GroundImpact == null)
        {
            return;
        }

        Vector3 at = attack.Arc >= 300f ? self.position : self.position + direction * Mathf.Min(attack.Range * 0.6f, 3f);
        GroundImpacts.Strike(attack, combatant, at, direction, false, damage);
    }

    // One lob of a burst: where the foe stands (ahead of them by Lead Target), the later ones scattered about them.
    private void ThrowLob(Vector3? aimPoint)
    {
        landedAny = true;
        Vector3 point = aimPoint ?? self.position + direction * Mathf.Min(action.maximumRange, 8f);
        point += TargetVelocity * (action.lobSeconds * action.leadTarget);
        if (shotsFired > 0 && action.lobScatter > 0f)
        {
            Vector2 scatter = Random.insideUnitCircle * action.lobScatter;
            point += new Vector3(scatter.x, 0f, scatter.y);
        }

        float hand = combatant != null ? LobHand(GroundImpacts.BodyHeight(combatant)) : LobHandHeight;
        LobStrike.Throw(combatant, action, self.position + Vector3.up * hand + self.forward * 0.6f, point, targetLayers);
    }

    /// <summary>A call brought these summons up (bound ones are tied to the summoner: BoundSummons).</summary>
    public event System.Action<MonsterAttack, List<GameObject>> Summoned;

    // Others of its kind rise around it and go for the player. A raid gives them its own strength.
    private void Summon()
    {
        // Co-op, in a friend's game: the host's creature calls its kin in the host's game, and they come here as every creature
        // does. Made here they were removed at once (this game makes none), and readying them threw.
        if (CreatureSource.Remote != null)
        {
            return;
        }

        if (action.summonPrefab == null)
        {
            Debug.LogError($"{definition.DisplayName}: summon action has no prefab.", self);
            return;
        }

        summoned.RemoveAll(IsGone);
        if (summonedFrom.Count > summoned.Count)
        {
            var gone = new List<GameObject>();
            foreach (GameObject body in summonedFrom.Keys)
            {
                if (!summoned.Contains(body))
                {
                    gone.Add(body);
                }
            }

            gone.ForEach(body => summonedFrom.Remove(body));
        }

        int ofThisCall = 0;
        foreach (GameObject body in summoned)
        {
            if (summonedFrom.TryGetValue(body, out GameObject from) && from == action.summonPrefab)
            {
                ofThisCall++;
            }
        }

        int called = 0;
        var thisCall = new List<GameObject>(action.summonCount);
        Player player = Player.Current;
        for (int i = 0; i < action.summonCount && ofThisCall + called < action.summonLimit; i++)
        {
            Vector2 offset = Random.insideUnitCircle.normalized * action.summonRadius;
            if (!NavMesh.SamplePosition(self.position + new Vector3(offset.x, 0f, offset.y), out NavMeshHit hit, action.summonRadius, DeepWater.MaskFor(NavMesh.AllAreas, false)))
            {
                continue;
            }

            GameObject root = Object.Instantiate(action.summonPrefab, hit.position, self.rotation, self.parent);
            foreach (MonsterAI kin in root.GetComponentsInChildren<MonsterAI>())
            {
                kin.MarkSummoned();
            }

            summoned.Add(root);
            summonedFrom[root] = action.summonPrefab;
            thisCall.Add(root);
            called++;
            if (RaidDirector.Current != null)
            {
                RaidDirector.Current.Creatures.Prepare(root, true, false);
            }
            else if (player != null)
            {
                foreach (MonsterAI ai in root.GetComponentsInChildren<MonsterAI>())
                {
                    ai.EngageIfSeen(player.Health);
                }
            }
        }

        if (called > 0)
        {
            Summoned?.Invoke(action, thisCall);
            GameMessages.Post(string.IsNullOrWhiteSpace(action.announce) ? $"{definition.DisplayName} calls up its kin!" : $"{definition.DisplayName} {action.announce}", MessageKind.Warning);
        }
    }

    private static bool IsGone(GameObject root)
    {
        if (root == null)
        {
            return true;
        }

        foreach (MonsterAI ai in root.GetComponentsInChildren<MonsterAI>())
        {
            if (ai.CurrentState != MonsterAI.State.Dead)
            {
                return false;
            }
        }

        return true;
    }

    private void FireProjectile(Vector3? aimPoint)
    {
        landedAny = true;
        if (action.projectilePrefab == null)
        {
            Debug.LogError($"{definition.DisplayName}: projectile action has no projectile prefab.", self);
            return;
        }

        Vector3 origin = self.position + Vector3.up;
        // A wall in the way of a breach's thrower: thrown high over it, to come down where the foe stands.
        if (aimPoint.HasValue && ThrowsOverWall(origin, aimPoint.Value + Vector3.up))
        {
            Vector3 landing = aimPoint.Value + TargetVelocity * (action.lobSeconds * action.leadTarget);
            LobStrike.Throw(combatant, action, self.position + Vector3.up * 2f + self.forward * 0.5f, landing, targetLayers, OverWallsRadius);
            return;
        }

        Vector3 aim = aimPoint.HasValue ? aimPoint.Value + Vector3.up - origin : direction;
        if (aimPoint.HasValue && action.leadTarget > 0f)
        {
            aim += TargetVelocity * (aim.magnitude / Mathf.Max(action.projectileSpeed, 0.1f) * action.leadTarget);
        }

        GameObject projectile = PrefabPool.Spawn(action.projectilePrefab, origin + aim.normalized * 0.7f, Quaternion.LookRotation(aim));
        MonsterProjectile flight = projectile.GetComponent<MonsterProjectile>();
        if (flight == null)
        {
            Debug.LogError($"{projectile.name} has no MonsterProjectile component.", projectile);
            PrefabPool.Release(projectile);
            return;
        }

        flight.Initialize(combatant, action, aim);
    }

    // The action is over: its cooldown starts and the next strike may follow shortly. Always false (the strike ended).
    private bool Finish()
    {
        readyAt[actionIndex] = action.ReadyAfter(Time.time, CooldownScale * PressScale);
        nextAttackTime = Time.time + 0.15f;
        action = null;
        actionIndex = -1;
        striking = false;
        exposedAt = -1f;
        EndBlows();
        return false;
    }
}
