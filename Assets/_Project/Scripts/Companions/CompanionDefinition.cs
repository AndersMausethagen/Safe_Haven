using System;
using UnityEngine;

/// <summary>An order a companion takes, with what the player says to give it and what the companion answers.</summary>
[Serializable]
public sealed class CompanionOrderOption
{
    public CompanionOrder order;
    public string ask;
    [TextArea(1, 3)] public string reply;

    public CompanionOrderOption(CompanionOrder order, string ask, string reply)
    {
        this.order = order;
        this.ask = ask;
        this.reply = reply;
    }
}

/// <summary>
/// How a kind of companion fights and which orders it takes (GDD §15.5): a melee fighter, an archer and so on, shared by
/// every companion of that kind and never changed while playing. Who the person is (name, lines) stays on their
/// ResidentDefinition; health and armour come from the Combatant's stats. Create > Safe Haven > Companions > Companion.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Companions/Companion", fileName = "Companion")]
public sealed class CompanionDefinition : ScriptableObject
{
    [Header("Attack")]
    [Tooltip("The swing (range, arc, hit delay, damage share). A ranged companion uses it for the arrow's hit instead.")]
    [SerializeField] private AttackDefinition attack;
    [Tooltip("Damage of the weapon behind the attack, as a player's weapon would give it.")]
    [SerializeField, Min(0f)] private float weaponDamage = 8f;
    [Tooltip("Seconds from one attack to the next.")]
    [SerializeField, Min(0.2f)] private float attackInterval = 1.6f;
    [Tooltip("Shoots this arrow instead of swinging (its projectile, damage and drop). Never runs out.")]
    [SerializeField] private ItemDefinition arrow;
    [Tooltip("An archer shoots from up to this far, in metres.")]
    [SerializeField, Min(2f)] private float shootingRange = 14f;
    [Tooltip("Launch speed of its arrows, in metres per second.")]
    [SerializeField, Min(1f)] private float arrowSpeed = 30f;
    [Tooltip("Share of the arrow's damage each shot does, so a companion helps without taking the fight from the player.")]
    [SerializeField, Range(0.1f, 2f)] private float arrowDamageShare = 0.6f;
    [SerializeField] private SoundDefinition attackSound;
    [Tooltip("Seconds from the start of the attack animation to the hit or the arrow leaving. 0 uses the attack's Hit Delay.")]
    [SerializeField, Min(0f)] private float strikeDelay;

    [Header("Looks")]
    [Tooltip("The weapon in their hand (its held model): a bow sits in the left hand, anything else in the right.")]
    [SerializeField] private ItemDefinition weapon;
    [Tooltip("Optional: animations for this kind of companion (an override of their controller whose Attack is a bow draw).")]
    [SerializeField] private RuntimeAnimatorController animations;
    [Tooltip("Where the weapon sits relative to the right hand bone of their (humanoid) rig.")]
    [SerializeField] private Vector3 gripPosition;
    [SerializeField] private Vector3 gripRotation;
    [Tooltip("Where a bow sits relative to the left hand bone.")]
    [SerializeField] private Vector3 offHandGripPosition;
    [SerializeField] private Vector3 offHandGripRotation;

    [Header("Orders")]
    [Tooltip("Following: fights enemies this close to the leader.")]
    [SerializeField, Min(1f)] private float engageRadius = 9f;
    [Tooltip("Defending: also fights enemies this close to the leader, besides those attacking the leader or itself.")]
    [SerializeField, Min(0.5f)] private float defendRadius = 3.5f;
    [Tooltip("Staying: fights enemies this close to its spot.")]
    [SerializeField, Min(1f)] private float holdRadius = 6f;
    [Tooltip("Retreating: keeps at least this far from enemies.")]
    [SerializeField, Min(2f)] private float retreatDistance = 10f;
    [Tooltip("It walks back to its place once this far from it.")]
    [SerializeField, Min(0.3f)] private float slack = 1.5f;
    [Tooltip("Enemies are noticed this far from it or its leader.")]
    [SerializeField, Min(5f)] private float awareness = 20f;
    [Tooltip("The orders the player can give in conversation, and the answers. Remove a line to refuse that order.")]
    [SerializeField] private CompanionOrderOption[] orders =
    {
        new CompanionOrderOption(CompanionOrder.Follow, "Follow me.", "Right behind you."),
        new CompanionOrderOption(CompanionOrder.Stay, "Wait here.", "I'll hold this spot."),
        new CompanionOrderOption(CompanionOrder.Defend, "Stay close and guard me.", "Nothing gets to you without going through me."),
        new CompanionOrderOption(CompanionOrder.Retreat, "Stay out of the fighting.", "I'll keep back."),
        new CompanionOrderOption(CompanionOrder.AttackTarget, "Attack what I attack.", "Point the way."),
    };

    [Header("Fighting well")]
    [Tooltip("Chance it sees a blow coming at it and steps out of the way. 0: it stands and takes them all. Below 1, so the player stays the better fighter.")]
    [SerializeField, Range(0f, 1f)] private float readsAttacks = 0.6f;
    [Tooltip("An archer backs off from an enemy closer than this, in metres.")]
    [SerializeField, Min(0f)] private float keepAway = 5f;
    [Tooltip("What this kind says in a fight, for anyone whose ResidentDefinition has no line for it.")]
    [SerializeField] private FightLines fightLines = new FightLines();

    [Header("Style (Docs/RaidCompanionsResearch_2026-12-04.md §3.1)")]
    [Tooltip("Shield: seconds a foe it strikes turns on it, whoever that foe was after (MonsterAI.Taunt). 0: it draws no one.")]
    [SerializeField, Min(0f)] private float drawsAttention;
    [Tooltip("Blade: it goes round a foe that is on the leader and strikes it from the far side.")]
    [SerializeField] private bool flanks;
    [Tooltip("Support: following, it keeps out of fights except foes at the leader or at itself (as Defend), working through its signature.")]
    [SerializeField] private bool staysBack;
    [Tooltip("A share more (or less) health than its body's stats give: a shield-bearer is tougher than a herbalist.")]
    [SerializeField, Range(-0.5f, 1f)] private float healthShare;

    [Header("Keeping up")]
    [Tooltip("It hurries once this far from the leader, in metres.")]
    [SerializeField, Min(2f)] private float hurryFrom = 14f;
    [Tooltip("Its speed while hurrying, as a multiple of its own.")]
    [SerializeField, Range(1f, 3f)] private float hurrySpeed = 1.5f;
    [Tooltip("It comes up from behind by other ways once this far from the leader, in metres, or when stuck: nobody gets lost.")]
    [SerializeField, Min(5f)] private float warpFrom = 45f;
    [Tooltip("Share of its speed while the player sneaks.")]
    [SerializeField, Range(0.1f, 1f)] private float sneakSpeed = 0.55f;

    [Header("Downed")]
    [Tooltip("Knocked down at no health, it gets up by itself after this many seconds.")]
    [SerializeField, Min(1f)] private float downedSeconds = 12f;
    [Tooltip("Share of its health it gets up with by itself.")]
    [SerializeField, Range(0.05f, 1f)] private float getUpHealth = 0.4f;
    [Tooltip("Seconds the player holds E beside it to help it up sooner.")]
    [SerializeField, Min(0.2f)] private float reviveSeconds = 3f;
    [Tooltip("Share of its health it gets up with when the player helps it up.")]
    [SerializeField, Range(0.05f, 1f)] private float reviveHealth = 0.6f;
    [Tooltip("On a raid they don't get up by themselves: seconds the player has to help them up before the forest has them (GDD §8.4).")]
    [SerializeField, Min(5f)] private float bleedOutSeconds = 45f;

    public AttackDefinition Attack => attack;
    public float WeaponDamage => weaponDamage;
    public float AttackInterval => attackInterval;
    public ItemDefinition Arrow => arrow != null && arrow.IsArrow ? arrow : null;
    public bool IsRanged => Arrow != null;
    public float ShootingRange => shootingRange;
    public float ArrowSpeed => arrowSpeed;
    public float ArrowDamageShare => arrowDamageShare;
    public SoundDefinition AttackSound => attackSound;
    public float StrikeDelay => strikeDelay > 0f ? strikeDelay : attack != null ? attack.HitDelay : 0.4f;
    public ItemDefinition Weapon => weapon;
    public RuntimeAnimatorController Animations => animations;
    public float BleedOutSeconds => bleedOutSeconds;
    public Pose GripPose => new Pose(gripPosition, Quaternion.Euler(gripRotation));
    public Pose OffHandGripPose => new Pose(offHandGripPosition, Quaternion.Euler(offHandGripRotation));
    public float Awareness => awareness;
    public float ReadsAttacks => readsAttacks;
    public float KeepAway => keepAway;
    public FightLines FightLines => fightLines;
    public float DrawsAttention => drawsAttention;
    public bool Flanks => flanks;
    public bool StaysBack => staysBack;
    public float HealthShare => healthShare;
    public float HurryFrom => hurryFrom;
    public float HurrySpeed => hurrySpeed;
    public float WarpFrom => warpFrom;
    public float SneakSpeed => sneakSpeed;
    public CompanionOrderOption[] Orders => orders;
    public float DownedSeconds => downedSeconds;
    public float GetUpHealth => getUpHealth;
    public float ReviveSeconds => reviveSeconds;
    public float ReviveHealth => reviveHealth;

    public CompanionRanges Ranges => new CompanionRanges(engageRadius, defendRadius, holdRadius, retreatDistance, slack);

    /// <summary>How close it must be to hit: the swing's reach, or the shooting range.</summary>
    public float ReachFor(float targetRadius) =>
        IsRanged ? shootingRange : (attack != null ? attack.Range : 1.8f) * 0.85f + targetRadius;

    public bool Takes(CompanionOrder order)
    {
        foreach (CompanionOrderOption option in orders)
        {
            if (option != null && option.order == order) return true;
        }

        return false;
    }
}
