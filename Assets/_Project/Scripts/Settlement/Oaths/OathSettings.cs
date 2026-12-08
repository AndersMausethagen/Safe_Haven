using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The numbers and things the Haven's oaths work with (Docs/HavenOaths_2026-12-08.md): what each sworn oath's building does, in raids
/// and at home. Which oath is sworn and how far its building stands come from the settlement (HavenOaths); this is how strong each is.
/// Lives at Resources/OathSettings.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Settings/Oath Settings", fileName = "OathSettings")]
public sealed class OathSettings : GameSettings<OathSettings>
{
    public const string Dovecote = "dovecote";
    public const string SeekersLodge = "seekers-lodge";
    public const string BriarWard = "briar-ward";
    public const string SparringRing = "sparring-ring";
    public const string NornsWell = "norns-well";
    public const string MeadHall = "mead-hall";
    public const string HearthTree = "hearth-tree";
    public const string Barrow = "barrow";

    [Header("The Dovecote: send a find home from a raid")]
    [Tooltip("Doves a raid, by the Dovecote's tier (I, II, ...): the last number holds for any tier after it.")]
    [SerializeField] private int[] dovesByTier = { 1, 2 };
    [Tooltip("The most a dove carries, in the bag's weight (kg): one stack, or as much of it as this allows.")]
    [SerializeField, Min(0.5f)] private float doveLoad = 20f;
    [SerializeField] private SoundDefinition doveSound;
    [Tooltip("What shows as the dove goes up (feathers).")]
    [SerializeField] private GameObject doveEffect;

    [Header("The Seekers' Lodge: after a fall, searchers bring part of the bag home")]
    [Tooltip("Share of each lost stack the seekers find, by the Lodge's tier: the last number holds after it. The most valuable stack lost stays out there.")]
    [SerializeField] private float[] seekersShareByTier = { 0.35f, 0.5f };

    [Header("The Hearth-Tree: once a raid, a killing blow pulls the player home")]
    [Tooltip("Seconds in the column of light before the pull home (the player can't be hurt meanwhile).")]
    [SerializeField, Min(0f)] private float hearthPullSeconds = 1.6f;
    [SerializeField] private GameObject hearthEffect;
    [SerializeField] private SoundDefinition hearthSound;

    [Header("The Barrow: once a raid, call an ancestor")]
    [Tooltip("The horn that calls the ancestor: the raid's own, put in the bag as it begins.")]
    [SerializeField] private ItemDefinition ancestorHorn;
    [Tooltip("Horns a raid: each calls one ancestor, one at a time.")]
    [SerializeField, Min(1)] private int hornsPerRaid = 2;
    [Tooltip("Who answers before any of the Lost are laid to rest, and whose body every ancestor wears.")]
    [SerializeField] private ResidentDefinition firstKeeper;
    [Tooltip("How the ancestor fights (a companion's kit).")]
    [SerializeField] private CompanionDefinition ancestorFights;
    [Tooltip("Seconds an ancestor stays.")]
    [SerializeField, Min(5f)] private float ancestorSeconds = 45f;
    [Tooltip("How much harder an ancestor hits for each rank of the Lost One whose likeness it wears (0.25: +25% a rank).")]
    [SerializeField, Min(0f)] private float ancestorPerRank = 0.25f;
    [Tooltip("What the ancestor's body is drawn with: a shade, not flesh. Empty: as the First Keeper looks.")]
    [SerializeField] private Material ancestorMaterial;
    [SerializeField] private GameObject ancestorEffect;
    [SerializeField] private SoundDefinition ancestorSound;

    [Header("The Briar Ward: the ward's edge bites, and Briar Seeds")]
    [Tooltip("What an attacker crossing the ward in a breach is caught by (a hold and a bleed).")]
    [SerializeField] private StatusEffectDefinition briarSnare;
    [Tooltip("The seed that bursts into a ring of thorns round the player in a raid.")]
    [SerializeField] private ItemDefinition briarSeed;
    [Tooltip("Metres of the seed's ring.")]
    [SerializeField, Min(1f)] private float seedRadius = 6f;
    [Tooltip("What the seed's thorns catch with (a longer hold).")]
    [SerializeField] private StatusEffectDefinition seedSnare;
    [SerializeField] private GameObject briarEffect;
    [SerializeField] private SoundDefinition briarSound;

    [Header("The Sparring Ring: the people drill, the player tries their kit")]
    [Tooltip("Each dawn, everyone at home who fights practises their fighting skill this share of a raid along's practice, per tier of the Ring.")]
    [SerializeField, Range(0f, 2f)] private float drillShare = 0.3f;
    [Tooltip("Seconds without a blow before the straw warrior's tally starts again.")]
    [SerializeField, Min(1f)] private float tallyRestSeconds = 4f;

    [Header("The Norns' Well: a fate for each raid")]
    [Tooltip("The fates the Well can show; three are drawn for each homecoming.")]
    [SerializeField] private List<RaidModifierDefinition> fates = new List<RaidModifierDefinition>();
    [SerializeField, Min(1)] private int fatesShown = 3;

    [Header("The Mead Hall: deeds become sagas")]
    [SerializeField] private List<SagaDefinition> sagas = new List<SagaDefinition>();

    public int DovesAt(int tier) => tier <= 0 || dovesByTier.Length == 0 ? 0 : dovesByTier[Mathf.Min(tier, dovesByTier.Length) - 1];
    public float DoveLoad => doveLoad;
    public float SeekersShareAt(int tier) => tier <= 0 || seekersShareByTier.Length == 0 ? 0f : seekersShareByTier[Mathf.Min(tier, seekersShareByTier.Length) - 1];
    public SoundDefinition DoveSound => doveSound;
    public GameObject DoveEffect => doveEffect;
    public float HearthPullSeconds => hearthPullSeconds;
    public GameObject HearthEffect => hearthEffect;
    public SoundDefinition HearthSound => hearthSound;
    public ItemDefinition AncestorHorn => ancestorHorn;
    public int HornsPerRaid => hornsPerRaid;
    public ResidentDefinition FirstKeeper => firstKeeper;
    public CompanionDefinition AncestorFights => ancestorFights;
    public float AncestorSeconds => ancestorSeconds;
    public float AncestorPerRank => ancestorPerRank;
    public Material AncestorMaterial => ancestorMaterial;
    public GameObject AncestorEffect => ancestorEffect;
    public SoundDefinition AncestorSound => ancestorSound;
    public StatusEffectDefinition BriarSnare => briarSnare;
    public ItemDefinition BriarSeed => briarSeed;
    public float SeedRadius => seedRadius;
    public StatusEffectDefinition SeedSnare => seedSnare;
    public GameObject BriarEffect => briarEffect;
    public SoundDefinition BriarSound => briarSound;
    public float DrillShare => drillShare;
    public float TallyRestSeconds => tallyRestSeconds;
    public IReadOnlyList<RaidModifierDefinition> Fates => fates;
    public int FatesShown => fatesShown;
    public IReadOnlyList<SagaDefinition> Sagas => sagas;
}
