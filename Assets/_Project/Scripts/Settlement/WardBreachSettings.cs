using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// How ward breaches follow one another (GDD §6.6–6.9): the breaches in order, how many raids lie between them, what a lost
/// breach costs and what repairs take. The last breach in the list comes back, stronger each time, once they run out.
/// </summary>
[CreateAssetMenu(fileName = "WardBreachSettings", menuName = "Safe Haven/Settings/Ward Breaches")]
public sealed class WardBreachSettings : GameSettings<WardBreachSettings>
{
    [Header("Pacing")]
    [Tooltip("The breaches in the order they come. The first is the scripted, forgiving one.")]
    [SerializeField] private List<WardBreachDefinition> breaches = new List<WardBreachDefinition>();
    [Tooltip("Successful raids between one breach being beaten back and the next warning (GDD §6.6: every three to five).")]
    [SerializeField, Min(1)] private int raidsBetween = 3;
    [Tooltip("Successful raids a warned breach can be put off. After that the ward gives way at the next nightfall at home.")]
    [SerializeField, Min(0)] private int raidsPutOff = 2;
    [Tooltip("Seconds between the ward giving way at nightfall and the first attackers arriving.")]
    [SerializeField, Min(0f)] private float nightfallWarning = 20f;
    [Tooltip("How much stronger the last breach is each time it comes back, as a share.")]
    [SerializeField, Min(0f)] private float strongerEachRepeat = 0.2f;

    [Header("The defense")]
    [Tooltip("Where attackers set out from, in metres beyond the edge of the ward.")]
    [SerializeField, Min(1f)] private float laneDistance = 16f;
    [Tooltip("The portal's ward in a fight: what the attackers wear down. It needs a Damageable that isn't destroyed on death.")]
    [SerializeField] private Damageable wardAnchor;
    [Tooltip("Share more health the ward has in a fight for each ward level.")]
    [SerializeField, Min(0f)] private float wardHealthPerLevel = 0.15f;
    [Tooltip("Metres the player can lead attackers before they give up and go back to the clearing.")]
    [SerializeField, Min(1f)] private float chaseLimit = 18f;
    [Tooltip("Attackers at the ward at once. Every other attacker makes for it while fewer are there; the rest take the buildings, and those " +
             "with neither go for whoever hurts them or the player (the user, 2026-11-28: \"not every enemy should focus the portal ... if " +
             "more than 3 attack the portal, the rest should go for the player or the NPCs attacking them\").")]
    [SerializeField, Min(1)] private int mostAtTheWard = 3;
    [Tooltip("Seconds after which any attackers left slink away and the breach counts as held, so none can stay stuck forever.")]
    [SerializeField, Min(30f)] private float longestDefense = 300f;

    [Header("Recovery (GDD §6.9: bounded and repairable)")]
    [Tooltip("What fixing a building from broken costs, as a share of building it. Less damage costs less.")]
    [SerializeField, Range(0f, 1f)] private float repairShare = 0.3f;
    [Tooltip("Successful raids a strained ward takes to recover after a lost breach.")]
    [SerializeField, Min(0)] private int strainRaids = 2;
    [Tooltip("Metres the ward draws in while strained.")]
    [SerializeField, Min(0f)] private float strainRadius = 4f;

    [Header("Hardwood bracing (Docs/WoodEconomy_2026-11-30.md)")]
    [Tooltip("The wooden walls and gates Hardwood braces: bought once at the portal, every piece of them, standing now or built later, " +
             "has Braced Health Share more health. No piece to upgrade one by one.")]
    [SerializeField] private List<BuildingDefinition> bracedWalls = new List<BuildingDefinition>();
    [Tooltip("What bracing the wooden walls costs, once for the whole Haven.")]
    [SerializeField] private List<ItemAmount> bracingCost = new List<ItemAmount>();
    [Tooltip("How much more health a braced piece has (0.5 = +50%), on top of its own upgrades and modules.")]
    [SerializeField, Range(0f, 2f)] private float bracedHealthShare = 0.5f;

    public IReadOnlyList<BuildingDefinition> BracedWalls => bracedWalls;
    public IReadOnlyList<ItemAmount> BracingCost => bracingCost;
    public float BracedHealthShare => bracedHealthShare;

    [Header("Mortared stone (Docs/StoneEconomy_2026-12-02.md)")]
    [Tooltip("The stone walls and gates mortar strengthens: bought once at the portal, as Hardwood bracing is for the wooden ones.")]
    [SerializeField] private List<BuildingDefinition> mortaredWalls = new List<BuildingDefinition>();
    [Tooltip("What mortaring the stone walls costs, once for the whole Haven.")]
    [SerializeField] private List<ItemAmount> mortarCost = new List<ItemAmount>();
    [Tooltip("How much more health a mortared piece has (0.5 = +50%), on top of its own upgrades and modules.")]
    [SerializeField, Range(0f, 2f)] private float mortaredHealthShare = 0.5f;

    public IReadOnlyList<BuildingDefinition> MortaredWalls => mortaredWalls;
    public IReadOnlyList<ItemAmount> MortarCost => mortarCost;
    public float MortaredHealthShare => mortaredHealthShare;

    [Header("Numbers and mood (the user, 2026-11-22: breaches felt underwhelming)")]
    [Tooltip("Each wave fields its roster times this (the roster comes round again to fill it).")]
    [SerializeField, Min(0.5f)] private float enemyCountScale = 1.6f;
    [Tooltip("And this much more for each of the Haven's people who fight (0.12 = +12% each): everyone turns out now (DefenceSettings).")]
    [SerializeField, Min(0f)] private float enemiesPerDefender = 0.12f;
    [Tooltip("The most one wave fields, however it is scaled.")]
    [SerializeField, Min(1)] private int mostPerWave = 24;
    [Tooltip("The look laid over the Haven while a breach is under way (a Volume Profile): darker, colder, the edges closing in.")]
    [SerializeField] private VolumeProfile breachLook;
    [Tooltip("Seconds the look takes to come and go.")]
    [SerializeField, Min(0.1f)] private float lookFadeSeconds = 2.5f;

    [Header("The war band (2026-12-02: one front, one breach point)")]
    [Tooltip("Seconds a wave waits at its gathering place, once all of it is there, before it comes on together.")]
    [SerializeField, Min(0f)] private float gatherSeconds = 6f;
    [Tooltip("Metres from where the way to the portal is shut that a wall piece or gate may be to be the breach point.")]
    [SerializeField, Min(1f)] private float breachPointReach = 9f;
    [Tooltip("A band's shooters (a bog spitter) throw high over the Haven's walls at whoever stands behind them; the shot lands in a ring " +
             "this wide, warned on the ground (2026-12-03: behind the walls was safe from everything).")]
    [SerializeField, Min(0.5f)] private float thrownShotRadius = 1.8f;
    [Tooltip("Metres from a band's shooter that a defender behind the walls draws its shots, rather than the breach point.")]
    [SerializeField, Min(5f)] private float shooterReach = 24f;

    [Header("Between waves (2026-12-03)")]
    [Tooltip("As each wave gathers, repairs are ordered for the hurt wall pieces and gates (paid from the stores as any repair), for the " +
             "player, their hands in the Keeper's view and the guards to mend before it comes on.")]
    [SerializeField] private bool mendWhileGathering = true;
    [Tooltip("Guards without a post of the player's stand just inside the breach point (where the band will break in, worked out while it " +
             "gathers too), not round the portal; while the band gathers the nearest of them mend the ordered wall repairs there.")]
    [SerializeField] private bool guardsToTheBreach = true;
    [Tooltip("Metres from where a guard stands that it walks to mend a wall while the band gathers.")]
    [SerializeField, Min(5f)] private float guardMendReach = 30f;
    [Tooltip("Guards at one wall repair at once.")]
    [SerializeField, Min(1)] private int guardsAtARepair = 2;
    [Tooltip("What a guard mending a wall plays: the builders' hammering (Forging).")]
    [SerializeField] private EmoteDefinition mendGesture;

    [Header("Mended at dawn (the user, 2026-12-10)")]
    [Tooltip("The keeper's rule \"Keep the walls mended\" in a Haven whose keeper hasn't set it: each dawn, repairs are ordered for the hurt " +
             "wall pieces, gates and traps (broken first), paid from the chests as any repair, within the limits below; the builders and free " +
             "hands mend them, while the player is away too. The keeper turns it off or on from any wall, gate or trap's card in the Keeper's " +
             "view (KeeperRules, WallMending).")]
    [SerializeField] private bool mendWallsAtDawn = true;
    [Tooltip("Only pieces below this share of their health are mended at dawn (broken ones always): 0.75 is where the hurt-buildings alert " +
             "calls a building hurt, so a scratch costs nothing and puts up no scaffold. 1: every scratch.")]
    [SerializeField, Range(0f, 1f)] private float mendAtDawnBelow = 0.75f;
    [Tooltip("Most repairs one dawn orders, broken first, then the most hurt (0: no cap). The rest wait for a later dawn or the keeper's order.")]
    [SerializeField, Min(0)] private int mendAtDawnMostRepairs = 6;
    [Tooltip("Most of what the chests hold of any one material one dawn spends on the walls (0.5: never more than half). 1: all of it.")]
    [SerializeField, Range(0f, 1f)] private float mendAtDawnSpendShare = 0.5f;
    [Tooltip("On: what the plans waiting for their materials need is kept for them (BuildPlans pays a plan only once the chests hold its " +
             "whole cost), so the walls never starve a plan.")]
    [SerializeField] private bool mendAtDawnKeepsPlanMaterials = true;

    [Header("The portal fights back")]
    [Tooltip("Seconds between the portal's ward bolts at the nearest attacker in reach while a breach is under way (0: none).")]
    [SerializeField, Min(0f)] private float wardBoltSeconds = 5f;
    [Tooltip("Holy damage of a ward bolt at ward level 0.")]
    [SerializeField, Min(0f)] private float wardBoltDamage = 22f;
    [Tooltip("More damage for each level of the ward (0.25 = +25% a level).")]
    [SerializeField, Min(0f)] private float wardBoltPerLevel = 0.25f;
    [Tooltip("How far from the portal a ward bolt reaches, in metres.")]
    [SerializeField, Min(5f)] private float wardBoltRange = 45f;

    public VolumeProfile BreachLook => breachLook;
    public float LookFadeSeconds => lookFadeSeconds;
    public float GatherSeconds => gatherSeconds;
    public float BreachPointReach => breachPointReach;
    public float ThrownShotRadius => thrownShotRadius;
    public float ShooterReach => shooterReach;
    public bool MendWhileGathering => mendWhileGathering;
    public bool GuardsToTheBreach => guardsToTheBreach;
    public float GuardMendReach => guardMendReach;
    public int GuardsAtARepair => guardsAtARepair;
    public EmoteDefinition MendGesture => mendGesture;
    /// <summary>Whether the walls are mended at dawn where the keeper hasn't said (KeeperRules.IsOn reads it; ask that, not this).</summary>
    public bool MendWallsAtDawn => mendWallsAtDawn;
    /// <summary>The health share below which a piece is mended at dawn (broken ones always).</summary>
    public float MendAtDawnBelow => mendAtDawnBelow;
    /// <summary>Most repairs one dawn orders (0: no cap).</summary>
    public int MendAtDawnMostRepairs => mendAtDawnMostRepairs;
    /// <summary>Most of the chests' stock of any one material one dawn spends.</summary>
    public float MendAtDawnSpendShare => mendAtDawnSpendShare;
    /// <summary>Whether what waiting plans need is kept from the dawn's mending.</summary>
    public bool MendAtDawnKeepsPlanMaterials => mendAtDawnKeepsPlanMaterials;
    public float WardBoltSeconds => wardBoltSeconds;
    public float WardBoltRange => wardBoltRange;

    /// <summary>A ward bolt's damage with the ward at <paramref name="wardLevel"/>.</summary>
    public float WardBoltDamage(int wardLevel) => wardBoltDamage * (1f + wardBoltPerLevel * Mathf.Max(0, wardLevel));

    /// <summary>How many of a wave's <paramref name="roster"/> come with <paramref name="defenders"/> of the Haven's people fighting, and the
    /// breach's source weakened by <paramref name="weakening"/> (0-1). At least one, at most Most Per Wave.</summary>
    public int Fielded(int roster, int defenders, float weakening) =>
        roster <= 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(roster * (enemyCountScale + enemiesPerDefender * Mathf.Max(0, defenders)) * (1f - Mathf.Clamp01(weakening))), 1, mostPerWave);

    /// <summary>What a wave fields past its roster: those that come in numbers (two or more of a kind), so a wave's one troll stays one.
    /// The whole roster when none do.</summary>
    public static List<GameObject> RankAndFile(List<GameObject> roster)
    {
        var fillers = roster.FindAll(prefab => roster.FindAll(other => other == prefab).Count > 1);
        return fillers.Count > 0 ? fillers : roster;
    }

    public IReadOnlyList<WardBreachDefinition> Breaches => breaches;
    public int RaidsBetween => raidsBetween;
    public int RaidsPutOff => raidsPutOff;
    public float NightfallWarning => nightfallWarning;
    public float LaneDistance => laneDistance;
    public Damageable WardAnchor => wardAnchor;
    public float WardHealthPerLevel => wardHealthPerLevel;
    public float ChaseLimit => chaseLimit;
    public int MostAtTheWard => mostAtTheWard;
    public float LongestDefense => longestDefense;
    public float RepairShare => repairShare;
    public int StrainRaids => strainRaids;
    public float StrainRadius => strainRadius;

    /// <summary>The breach after this many have been beaten back; null when none are set up.</summary>
    public WardBreachDefinition For(int won) =>
        breaches.Count == 0 ? null : breaches[Mathf.Clamp(won, 0, breaches.Count - 1)];

    /// <summary>How much stronger the breach after this many wins is: 1 until the list runs out.</summary>
    public float Strength(int won) => 1f + Mathf.Max(0, won - (breaches.Count - 1)) * strongerEachRepeat;
}
