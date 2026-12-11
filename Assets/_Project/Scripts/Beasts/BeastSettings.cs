using UnityEngine;

/// <summary>
/// The player's animals beside the horse (Resources/BeastSettings; Docs/TamingResearch_2026-12-05.md §5): the raven that scouts from above,
/// and the Haven's hound that fetches, tracks, warns and fights at the player's side. Horses keep their own HorseSettings.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Beasts/Beast Settings", fileName = "BeastSettings")]
public sealed class BeastSettings : GameSettings<BeastSettings>
{
    [Header("The raven: courting it")]
    [Tooltip("What draws it and flies for the player: a single bird drawn as the flocks are (RavenFlight).")]
    [SerializeField] private RavenFlight ravenPrefab;
    [Tooltip("Its name once it is the player's.")]
    [SerializeField] private string ravenName = "Huginn";
    [Tooltip("Kills by the player in an outing (a raid, or a day at home) before the one-eyed raven comes down to the last body.")]
    [SerializeField, Min(1)] private int killsBeforeVisit = 2;
    [Tooltip("Shares left for it, each on a different outing, before it stays.")]
    [SerializeField, Min(1)] private int giftsToTame = 3;
    [Tooltip("Seconds it waits at the body for a share before it flies off.")]
    [SerializeField, Min(5f)] private float visitSeconds = 90f;
    [SerializeField, Range(0f, 100f)] private float bondWhenTamed = 10f;

    [Header("The raven: a flight")]
    [Tooltip("Metres from the player it flies to the pointed spot (farther is brought in); straight ahead this far when nothing is pointed at.")]
    [SerializeField, Min(10f)] private float ravenReach = 120f;
    [Tooltip("A spot pointed nearer than this (the cursor reaches only some 30-40 m under the close camera) sends it on along that line to Raven Reach.")]
    [SerializeField, Min(5f)] private float nearPoint = 25f;
    [Tooltip("How far from the player a spot picked on the world map may be.")]
    [SerializeField, Min(10f)] private float mapReach = 250f;
    [SerializeField, Min(1f)] private float flightSpeed = 18f;
    [Tooltip("Seconds it circles there, how wide, and how high over the ground (under the camera, 13 m over the player, so it is seen).")]
    [SerializeField, Min(1f)] private float circleSeconds = 20f;
    [SerializeField, Min(1f)] private float circleRadius = 10f;
    [SerializeField, Min(2f)] private float circleHeight = 8f;
    [Tooltip("Metres round the spot the map is uncovered, the creatures in it shown on the minimap, and for how many seconds.")]
    [SerializeField, Min(5f)] private float revealRadius = 40f;
    [SerializeField, Min(1f)] private float markSeconds = 30f;
    [Tooltip("Seconds after it is back before it can be sent again.")]
    [SerializeField, Min(1f)] private float cooldown = 90f;
    [SerializeField, Min(0f)] private float bondPerFlight = 4f;

    [Header("The raven: what its bond opens")]
    [Tooltip("Keen Eye: caches under its circle glint on the minimap (StageReveal's gold).")]
    [SerializeField, Range(0f, 100f)] private float keenEyeBond = 25f;
    [Tooltip("Watch: while it isn't flying, it calls when a creature comes at the player from behind (Watch Angle off the view), within Watch Reach.")]
    [SerializeField, Range(0f, 100f)] private float watchBond = 50f;
    [SerializeField, Min(5f)] private float watchReach = 25f;
    [SerializeField, Range(60f, 180f)] private float watchAngle = 110f;
    [Tooltip("Dive: sent at a creature within Dive Reach of the player (the pointed spot within Dive Aim of it), it stuns it for Dive Stagger seconds: a backstab's opening. Never an elite.")]
    [SerializeField, Range(0f, 100f)] private float diveBond = 75f;
    [SerializeField, Min(2f)] private float diveReach = 25f;
    [SerializeField, Min(0.5f)] private float diveAim = 3f;
    [SerializeField, Min(0.5f)] private float diveStagger = 2.5f;

    [Header("The raven: how it looks and sounds")]
    [Tooltip("Pictures of the player's animals for the journal and the name window: the raven, a grown hound, a pup.")]
    [SerializeField] private Sprite ravenPicture;
    [SerializeField] private Sprite houndPicture;
    [SerializeField] private Sprite pupPicture;
    [Tooltip("Names the dice offers when the player names their raven.")]
    [SerializeField] private string[] ravenNames = { "Huginn", "Muninn", "Krok", "Hrafn", "Svartr", "Kolfinn", "Nott", "Skuld", "Ravna", "Ask" };
    [SerializeField] private Color ravenColour = new Color(0.07f, 0.07f, 0.09f, 1f);
    [SerializeField, Min(0.1f)] private float ravenSize = 1.1f;
    [SerializeField] private SoundDefinition caw;
    [SerializeField] private SoundDefinition wings;

    [Header("The hound: getting one, growing up")]
    [Tooltip("Its body: the wolf's model and clips with a hound's coat (Hound).")]
    [SerializeField] private Hound houndPrefab;
    [SerializeField] private string houndName = "Geri";
    [Tooltip("Names the dice offers when the player names their hound.")]
    [SerializeField] private string[] houndNames = { "Geri", "Freki", "Garm", "Fenja", "Bjarki", "Ulva", "Skoll", "Hati", "Tyra", "Ylva" };
    [Tooltip("A pup's size when it comes home, and the raids the player comes home from before it is grown (and goes along).")]
    [SerializeField, Range(0.3f, 0.9f)] private float pupSize = 0.55f;
    [SerializeField, Min(1)] private int raidsToGrow = 3;
    [SerializeField, Range(0f, 100f)] private float houndBondWhenFound = 10f;

    [Header("The hound: its body")]
    [SerializeField, Min(10f)] private float houndHealth = 160f;
    [SerializeField, Min(0.5f)] private float houndWalk = 2.2f;
    [SerializeField, Min(1f)] private float houndRun = 7.5f;
    [Tooltip("Metres behind the player it keeps, and how far before it runs to catch up, and before it is brought to them (stuck or far).")]
    [SerializeField, Min(1f)] private float followDistance = 3f;
    [SerializeField, Min(2f)] private float catchUpDistance = 9f;
    [SerializeField, Min(10f)] private float warpDistance = 45f;

    [Header("The hound: in a fight")]
    [Tooltip("It bites what comes at the player (or at it) within Guard Reach of them: this much a bite (times its growth), this often.")]
    [SerializeField, Min(0f)] private float biteDamage = 14f;
    [SerializeField, Min(0.3f)] private float biteEvery = 1.4f;
    [SerializeField, Min(0.5f)] private float biteReach = 1.8f;
    [SerializeField, Min(2f)] private float guardReach = 12f;
    [Tooltip("On a raid it isn't killed: beaten down it lies hurt this long (E helps it up sooner), then gets up with this share of health.")]
    [SerializeField, Min(5f)] private float downedSeconds = 40f;
    [SerializeField, Range(0.05f, 1f)] private float getUpHealth = 0.3f;
    [Tooltip("It growls toward a creature within Warn Reach that hasn't noticed anyone yet, and it shows on the minimap this long.")]
    [SerializeField, Min(5f)] private float warnReach = 25f;
    [SerializeField, Min(1f)] private float warnSeconds = 10f;

    [Header("Warnings: all the player's animals")]
    [Tooltip("One warning per creature (the user's answer 20, 2026-12-10): whichever of the player's animals notices a creature first warns " +
             "of it (the hound's growl, a horse's snort, the raven's \"behind you\"), and the others stay quiet about it. Off: each animal " +
             "warns of it once on its own, so a wolf the hound and the horse both see is told twice.")]
    [SerializeField] private bool oneWarningPerCreature = true;

    [Header("The hound: the raid's end")]
    [Tooltip("On (the user's rule, 2026-12-10): it follows the companion's rule. Up when the raid ends, it finds its way home, however the " +
             "raid ended and wherever it is; a lost hound found again comes home once the player gets out with it following, however far " +
             "behind. Off: the old way, home only when brought out (up and near the player at an extraction). Faithful: always home.")]
    [SerializeField] private bool houndFindsItsWayHome = true;

    [Header("The hound: what its bond opens")]
    [Tooltip("Fetch (the Hound key): it brings back what lies on a body near where the player points, within Fetch Reach of them.")]
    [SerializeField, Range(0f, 100f)] private float fetchBond = 25f;
    [SerializeField, Min(5f)] private float fetchReach = 35f;
    [SerializeField, Min(1f)] private float fetchAim = 8f;
    [Tooltip("Track (hold the Hound key): it picks up the trail to the nearest place a quest or a rumour asks for and leads the way.")]
    [SerializeField, Range(0f, 100f)] private float trackBond = 50f;
    [SerializeField, Min(3f)] private float trackLead = 10f;
    [Tooltip("Hold (the Hound key on a creature near the player): it pins it for a backstab. Never an elite.")]
    [SerializeField, Range(0f, 100f)] private float holdBond = 75f;
    [SerializeField, Min(2f)] private float holdReach = 12f;
    [SerializeField, Min(0.5f)] private float holdStagger = 2f;
    [SerializeField, Min(1f)] private float holdCooldown = 20f;
    [Tooltip("From this bond it is never lost on a raid: it finds its way home.")]
    [SerializeField, Range(0f, 100f)] private float houndFaithfulBond = 90f;
    [SerializeField, Min(0f)] private float houndBondPerRaid = 6f;
    [SerializeField, Min(0f)] private float houndBondPerFetch = 2f;
    [SerializeField, Min(0f)] private float houndBondPerPat = 3f;
    [Tooltip("The share of its bond a lost hound keeps when found again.")]
    [SerializeField, Range(0f, 1f)] private float foundBond = 0.5f;

    [Header("Experience (Animal Handling, the Horsemanship skill widened)")]
    [SerializeField, Min(0f)] private float experiencePerTamed = 40f;
    [SerializeField, Min(0f)] private float experiencePerFlight = 6f;
    [SerializeField, Min(0f)] private float experiencePerFetch = 4f;
    [SerializeField, Min(0f)] private float experiencePerPat = 2f;

    [Header("Gear for the animals (made at the Hunter's Lodge)")]
    [Tooltip("The Raven-eye Ring: worn on a finger, the raven's circle is Ring Reveal Scale times as wide. Its recipe is learnt once the raven is the player's.")]
    [SerializeField] private ItemDefinition ravenEyeRing;
    [SerializeField] private RecipeDefinition ravenEyeRingRecipe;
    [SerializeField, Range(1f, 3f)] private float ringRevealScale = 1.5f;
    [Tooltip("Worn, the ring also shortens the raven's rest between flights to this share (a ring slot is dear: it must earn it).")]
    [SerializeField, Range(0.2f, 1f)] private float ringCooldownScale = 0.67f;
    [Tooltip("The Hound Harness: buckled on the Haven's grown hound from the bag (once; it keeps it), its health times Harness Health Scale and " +
             "Harness Armour on it (100 armour halves a blow). Its recipe is learnt once the Haven has a hound.")]
    [SerializeField] private ItemDefinition houndHarness;
    [SerializeField] private RecipeDefinition houndHarnessRecipe;
    [SerializeField, Range(1f, 3f)] private float harnessHealthScale = 1.4f;
    [SerializeField, Min(0f)] private float harnessArmour = 40f;

    [Header("Animal lines (AnimalTalk; recorded ahead, so never an animal's name)")]
    [Tooltip("What the Haven says about the player's animals: a resident's in passing while its moment holds, the portal's (no speaker) once.")]
    [SerializeField] private AnimalLine[] lines = System.Array.Empty<AnimalLine>();

    [Header("The hound: sounds")]
    [SerializeField] private SoundDefinition growl;
    [SerializeField] private SoundDefinition bark;

    public RavenFlight RavenPrefab => ravenPrefab;
    public string RavenName => string.IsNullOrWhiteSpace(ravenName) ? "the raven" : ravenName;
    public int KillsBeforeVisit => killsBeforeVisit;
    public int GiftsToTame => giftsToTame;
    public float VisitSeconds => visitSeconds;
    public float BondWhenTamed => bondWhenTamed;
    public float RavenReach => ravenReach;
    public float NearPoint => nearPoint;
    public float MapReach => mapReach;
    public float FlightSpeed => flightSpeed;
    public float CircleSeconds => circleSeconds;
    public float CircleRadius => circleRadius;
    public float CircleHeight => circleHeight;
    public float RevealRadius => revealRadius;
    public float MarkSeconds => markSeconds;
    public float Cooldown => cooldown;
    public float BondPerFlight => bondPerFlight;
    public float KeenEyeBond => keenEyeBond;
    public float WatchBond => watchBond;
    public float WatchReach => watchReach;
    public float WatchAngle => watchAngle;
    public float DiveBond => diveBond;
    public float DiveReach => diveReach;
    public float DiveAim => diveAim;
    public float DiveStagger => diveStagger;
    public Sprite RavenPicture => ravenPicture;
    public Sprite HoundPicture => houndPicture;
    public Sprite PupPicture => pupPicture;
    public string[] RavenNames => ravenNames;
    public string[] HoundNames => houndNames;
    public Color RavenColour => ravenColour;
    public float RavenSize => ravenSize;
    public SoundDefinition Caw => caw;
    public SoundDefinition Wings => wings;

    public Hound HoundPrefab => houndPrefab;
    public string HoundName => string.IsNullOrWhiteSpace(houndName) ? "the hound" : houndName;
    public float PupSize => pupSize;
    public int RaidsToGrow => raidsToGrow;
    public float HoundBondWhenFound => houndBondWhenFound;
    public float HoundHealth => houndHealth;
    public ItemDefinition RavenEyeRing => ravenEyeRing;
    public RecipeDefinition RavenEyeRingRecipe => ravenEyeRingRecipe;
    public float RingRevealScale => ringRevealScale;
    public float RingCooldownScale => ringCooldownScale;
    public ItemDefinition HoundHarness => houndHarness;
    public RecipeDefinition HoundHarnessRecipe => houndHarnessRecipe;
    public float HarnessHealthScale => harnessHealthScale;
    public float HarnessArmour => harnessArmour;
    public System.Collections.Generic.IReadOnlyList<AnimalLine> Lines => lines;
    public float HoundWalk => houndWalk;
    public float HoundRun => houndRun;
    public float FollowDistance => followDistance;
    public float CatchUpDistance => catchUpDistance;
    public float WarpDistance => warpDistance;
    public float BiteDamage => biteDamage;
    public float BiteEvery => biteEvery;
    public float BiteReach => biteReach;
    public float GuardReach => guardReach;
    public float DownedSeconds => downedSeconds;
    public float GetUpHealth => getUpHealth;
    public float WarnReach => warnReach;
    public float WarnSeconds => warnSeconds;
    public bool OneWarningPerCreature => oneWarningPerCreature;
    public float FetchBond => fetchBond;
    public float FetchReach => fetchReach;
    public float FetchAim => fetchAim;
    public float TrackBond => trackBond;
    public float TrackLead => trackLead;
    public float HoldBond => holdBond;
    public float HoldReach => holdReach;
    public float HoldStagger => holdStagger;
    public float HoldCooldown => holdCooldown;
    public float HoundFaithfulBond => houndFaithfulBond;
    /// <summary>The hound follows the companion's rule at the raid's end (HoundRules.ComesHome, FoundComesHome); off, the old rule.</summary>
    public bool HoundFindsItsWayHome => houndFindsItsWayHome;
    public float HoundBondPerRaid => houndBondPerRaid;
    public float HoundBondPerFetch => houndBondPerFetch;
    public float HoundBondPerPat => houndBondPerPat;
    public float FoundBond => foundBond;
    public float ExperiencePerTamed => experiencePerTamed;
    public float ExperiencePerFlight => experiencePerFlight;
    public float ExperiencePerFetch => experiencePerFetch;
    public float ExperiencePerPat => experiencePerPat;
    public SoundDefinition Growl => growl;
    public SoundDefinition Bark => bark;
}
