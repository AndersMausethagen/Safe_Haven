using UnityEngine;

/// <summary>
/// The numbers of the techniques perks teach (PerkTechnique): how much each changes. Lives at Resources/TechniqueSettings;
/// built-in defaults apply when it is missing. Which perk teaches which is on the perks.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Settings/Technique Settings", fileName = "TechniqueSettings")]
public sealed class TechniqueSettings : GameSettings<TechniqueSettings>
{
    [Header("Gathering")]
    [Tooltip("Heartwood Strike and Shatter: how many swings a critical one counts as.")]
    [SerializeField, Min(1f)] private float criticalCountsAs = 2f;
    [Tooltip("Rich Seam: extra ore for each critical swing, on top of the usual bonus.")]
    [SerializeField, Min(0)] private int richSeamOre = 1;
    [Tooltip("Sweep: metres around a plant picked by hand in which the same plants are picked too.")]
    [SerializeField, Min(0.5f)] private float sweepRadius = 3f;
    [Tooltip("Sweep: most extra plants picked at once.")]
    [SerializeField, Min(0)] private int sweepMost = 3;
    [Tooltip("Forager's Haste: share faster for a while after picking or cutting a plant.")]
    [SerializeField, Range(0f, 1f)] private float hasteSpeed = 0.15f;
    [SerializeField, Min(1f)] private float hasteSeconds = 10f;
    [Tooltip("Quick Bite: how many times sooner fish bite.")]
    [SerializeField, Min(1f)] private float quickBite = 2f;
    [Tooltip("Double Catch: chance of a second fish.")]
    [SerializeField, Range(0f, 1f)] private float doubleCatchChance = 0.25f;

    [Header("Crafting")]
    [Tooltip("Sure Hand: plain pieces in a row after which the next is at least Fine.")]
    [SerializeField, Min(1)] private int sureHandRun = 4;
    [Tooltip("Hearty Meals: share of the player's health a meal heals.")]
    [SerializeField, Range(0f, 1f)] private float heartyHeal = 0.25f;
    [Tooltip("Potent Remedies: share more a healing draught heals.")]
    [SerializeField, Range(0f, 2f)] private float potentHeal = 0.3f;
    [Tooltip("Spare Dose: chance a draught or tonic isn't used up.")]
    [SerializeField, Range(0f, 1f)] private float spareDoseChance = 0.25f;
    [Tooltip("Patch Up: share of the usual repair cost.")]
    [SerializeField, Range(0f, 1f)] private float patchUpCost = 0.5f;
    [Tooltip("Raise in a Day: how many times faster the hammer works.")]
    [SerializeField, Min(1f)] private float raiseSpeed = 2f;

    [Header("Combat")]
    [Tooltip("Riposte: a parry's counter stays ready this many times longer, and steps in as far as the weapon's rush, so the parried " +
             "enemy, knocked back, is still reached. (Before 2026-11-15 the perk only gave the counter every parry already gives.)")]
    [SerializeField, Min(1f)] private float riposteWindow = 1.6f;
    [Tooltip("Second Wind: stamina back for a kill with a weapon swing.")]
    [SerializeField, Min(0f)] private float secondWindStamina = 20f;
    [Tooltip("Deadly Draw: how much harder a perfect shot hits.")]
    [SerializeField, Min(1f)] private float deadlyDraw = 1.5f;
    [Tooltip("Pinning Shot: the status a critical arrow puts on what it hits (Roots).")]
    [SerializeField] private StatusEffectDefinition pinning;
    [Tooltip("Spell Echo: chance a spell leaves no cooldown.")]
    [SerializeField, Range(0f, 1f)] private float spellEchoChance = 0.15f;
    [Tooltip("Soul Siphon: share of the player's health a spell kill heals.")]
    [SerializeField, Range(0f, 1f)] private float soulSiphon = 0.1f;
    [Tooltip("Silent Takedown (no perk teaches it since 2026-12-01): a blow from the shadows finishes a creature whose health is at most this many times the blow.")]
    [SerializeField, Min(1f)] private float takedownReach = 4f;

    [Header("Sneaking (the user's redesign, 2026-12-01)")]
    [Tooltip("Mistborn: the mist about the player that lets it be cast: a fog bank's or the ground mist's density (extinction per metre) at least this.")]
    [SerializeField, Min(0f)] private float mistbornMist = 0.04f;
    [Tooltip("Mistborn: from how dark it may be cast anywhere (0 day, 1 night).")]
    [SerializeField, Range(0f, 1f)] private float mistbornNight = 0.5f;
    [Tooltip("Backstabber: how much harder any blow to a creature's back hits, on top of a backstab.")]
    [SerializeField, Min(1f)] private float backstabber = 1.2f;
    [Tooltip("Headshot: how much harder a ranged blow at a foe that isn't fighting you hits (unaware, or searching with its ? up).")]
    [SerializeField, Min(1f)] private float headshot = 1.5f;
    [Tooltip("Thrill of the Kill: share more stamina regeneration after an ambush, and for how long (each ambush starts it again).")]
    [SerializeField, Min(0f)] private float thrillRegen = 0.4f;
    [SerializeField, Min(0f)] private float thrillSeconds = 10f;
    [Tooltip("Blood Crazed: share of the player's health healed after an ambush, over how long (each ambush starts it again).")]
    [SerializeField, Range(0f, 1f)] private float bloodCrazedHeal = 0.15f;
    [SerializeField, Min(0.1f)] private float bloodCrazedSeconds = 10f;
    [Tooltip("Shadowrun: how far a dodge while sneaking slips ahead, and the wait before it can again (a plain dodge meanwhile).")]
    [SerializeField, Min(1f)] private float shadowrunDistance = 10f;
    [SerializeField, Min(0f)] private float shadowrunCooldown = 8f;
    [Tooltip("Shadowrun: the shortest slip worth taking when walls or edges cut the way short; shorter than this, a plain dodge.")]
    [SerializeField, Min(1f)] private float shadowrunShortest = 4f;
    [Tooltip("Vanish: seconds a perfect dodge wraps the player in mist, and the wait before it can again.")]
    [SerializeField, Min(0f)] private float vanishSeconds = 3f;
    [SerializeField, Min(0f)] private float vanishCooldown = 30f;
    [Tooltip("Mistborn and Vanish: seconds after which elites and bosses see through the mist.")]
    [SerializeField, Min(0f)] private float keenEyesAfter = 2f;
    [Tooltip("Chain Ambush: how far an ambush kill carries on to the next unaware foe.")]
    [SerializeField, Min(1f)] private float chainReach = 8f;
    [Tooltip("Ghost of the Woods: the status laid on creatures about when a fight starts from hiding (Ghost-Struck), and how far. Bosses shrug it off.")]
    [SerializeField] private StatusEffectDefinition ghostStatus;
    [SerializeField, Min(1f)] private float ghostRadius = 10f;
    [Tooltip("Mistborn and Vanish: the mist about the player while it lasts (MistShroud): a small Mist Volume, thickened and thinned by its " +
             "Density Scale, and any particles in it, stopped and left to thin as it lifts.")]
    [SerializeField] private GameObject mistAura;
    [Tooltip("Mistborn, Vanish, Shadowrun, Chain Ambush: a burst of mist where it wraps or breaks, and at both ends of a slip.")]
    [SerializeField] private GameObject mistBurst;

    [Header("Weapon flourishes (Melee)")]
    [Tooltip("The Melee level from which every Weapon Art gains the flourish of its weapon's kind.")]
    [SerializeField, Range(1, 50)] private int flourishLevel = 30;
    [Tooltip("One-handed (Flurry): how much harder the art hits.")]
    [SerializeField, Min(1f)] private float flurryDamage = 1.3f;
    [Tooltip("One-handed (Flurry): share of the art's Focus a kill with it gives back.")]
    [SerializeField, Range(0f, 1f)] private float flurryRefund = 0.5f;
    [Tooltip("Two-handed (Sunder): how many times the art wears down poise.")]
    [SerializeField, Min(1f)] private float sunderPoise = 2.5f;

    public float CriticalCountsAs => criticalCountsAs;
    public int RichSeamOre => richSeamOre;
    public float SweepRadius => sweepRadius;
    public int SweepMost => sweepMost;
    public float HasteSpeed => hasteSpeed;
    public float HasteSeconds => hasteSeconds;
    public float QuickBite => quickBite;
    public float DoubleCatchChance => doubleCatchChance;
    public int SureHandRun => sureHandRun;
    public float HeartyHeal => heartyHeal;
    public float PotentHeal => potentHeal;
    public float SpareDoseChance => spareDoseChance;
    public float PatchUpCost => patchUpCost;
    public float RaiseSpeed => raiseSpeed;
    public float SecondWindStamina => secondWindStamina;
    public float RiposteWindow => riposteWindow;
    public float DeadlyDraw => deadlyDraw;
    public StatusEffectDefinition Pinning => pinning;
    public float SpellEchoChance => spellEchoChance;
    public float SoulSiphon => soulSiphon;
    public float TakedownReach => takedownReach;
    public float MistbornMist => mistbornMist;
    public float MistbornNight => mistbornNight;
    public float Backstabber => backstabber;
    public float Headshot => headshot;
    public float ThrillRegen => thrillRegen;
    public float ThrillSeconds => thrillSeconds;
    public float BloodCrazedHeal => bloodCrazedHeal;
    public float BloodCrazedSeconds => bloodCrazedSeconds;
    public float ShadowrunDistance => shadowrunDistance;
    public float ShadowrunCooldown => shadowrunCooldown;
    public float ShadowrunShortest => shadowrunShortest;
    public float VanishSeconds => vanishSeconds;
    public float VanishCooldown => vanishCooldown;
    public float KeenEyesAfter => keenEyesAfter;
    public float ChainReach => chainReach;
    public StatusEffectDefinition GhostStatus => ghostStatus;
    public float GhostRadius => ghostRadius;
    public GameObject MistAura => mistAura;
    public GameObject MistBurst => mistBurst;
    public int FlourishLevel => flourishLevel;
    public float FlurryDamage => flurryDamage;
    public float FlurryRefund => flurryRefund;
    public float SunderPoise => sunderPoise;
}
