using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Safe Haven's renown and ranks (HavenRenown): what each part of the settlement is worth and the ranks it climbs
/// through, from a camp in an overgrown clearing to a haven. Each rank reached widens the portal's ward (more room
/// to build, the moss spreading out to the new edge) and is celebrated once. Lives at Resources/HavenSettings;
/// built-in defaults apply when the asset is missing.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Settings/Haven Settings", fileName = "HavenSettings")]
public sealed class HavenSettings : GameSettings<HavenSettings>
{
    [Serializable]
    public sealed class AppraisalLines
    {
        public HavenAspect aspect;
        [TextArea(1, 2)] public string good;
        [TextArea(1, 2)] public string lacking;
    }

    [System.Serializable]
    public sealed class Rank
    {
        public string name = "Camp";
        [Tooltip("Renown needed.")]
        [Min(0)] public int renown;
        [Tooltip("Metres the ward reaches beyond its level's radius once this rank is reached.")]
        [Min(0f)] public float wardBonus;
        [TextArea(1, 3)] public string line;
        [Tooltip("Raised once when Safe Haven reaches this rank, for quests (a Quest Event objective with Count Already Owned) and stories. Optional.")]
        public GameEventDefinition reachedEvent;
        [Tooltip("Someone drawn by the name this rank has made: they come to live here and take up their first job. Optional.")]
        public ResidentDefinition settler;
        [Tooltip("The Haven window's picture of the camp at this rank (LocalSpawn: Tools/LocalSpawn/haven_art.json). Optional.")]
        public Sprite picture;
        [Tooltip("The two oaths this rank offers (HavenOaths): one is sworn for good. Empty: none.")]
        public HavenOathDefinition[] oaths = new HavenOathDefinition[0];
        [Tooltip("The question the rank's oaths answer, on their card (\"What comes home?\").")]
        public string oathQuestion;
    }

    [Tooltip("Each more building of a kind already standing brings this share of its renown: variety is worth more.")]
    [SerializeField, Range(0f, 1f)] private float repeatShare = 0.5f;
    [Tooltip("Renown for clearing all the overgrowth (less for part of it).")]
    [SerializeField, Min(0)] private int clearingRenown = 40;
    [Tooltip("Renown for each resident living in Safe Haven.")]
    [SerializeField, Min(0)] private int residentRenown = 8;
    [Tooltip("Experience for each new rank.")]
    [SerializeField, Min(0)] private int rankExperience = 150;
    [Tooltip("Experience for each quarter of the overgrowth cleared, times the quarters cleared (25, 50, 75, 100).")]
    [SerializeField, Min(0)] private int clearingExperiencePerQuarter = 25;
    [SerializeField] private SoundDefinition rankSound;

    [Header("Milestones (HavenMilestones: Docs/BaseProgressionReview_2026-12-08.md)")]
    [Tooltip("Played as the portal is raised a tier (or woken): the Haven's greatest moments. Empty: the rank's sound.")]
    [SerializeField] private SoundDefinition portalRaisedSound;
    [Tooltip("Seconds the people at home gather at the portal after a great or major milestone (a portal tier, a rank, a breach won).")]
    [SerializeField, Min(0f)] private float celebrationSeconds = 25f;
    [Tooltip("What they do there once they stand. Empty: the character catalog's Applaud.")]
    [SerializeField] private EmoteDefinition celebrationEmote;
    [Tooltip("What someone says of the latest milestone the first time the player passes them after it: {0} is what happened " +
             "(\"the Smithy raised\", \"Safe Haven a Hamlet\"). One is picked per person, so they don't all say the same.")]
    [SerializeField] private List<string> milestoneRemarks = new List<string>
    {
        "{0}! I keep looking at it. We did that.",
        "Did you see? {0}. Not bad for a camp in the mist.",
        "{0}. My grandmother would never believe it.",
        "{0}. Feels like the forest took a step back today.",
        "{0}! Drinks are on the keeper, I say.",
    };
    [Tooltip("A rank and a portal tier coming in the same homecoming share one ceremony card (the user's answer 6, 2026-12-10; in play " +
             "they came a minute apart): a rank reached while the portal's next tier is within reach waits for the raise and rides on its " +
             "ceremony, and a rank reached while a tier's ceremony is up joins it. Off: each has its own, as before.")]
    [SerializeField] private bool oneCeremonyForRankAndTier = true;
    [Tooltip("Seconds of play a rank waits for the portal to be raised before it has its own ceremony. It stops waiting sooner once the " +
             "tier is no longer within reach (its materials spent, say), or when a new homecoming begins. 0: a rank never waits.")]
    [SerializeField, Min(0f)] private float rankWaitsForTierSeconds = 150f;
    [Tooltip("The banner's line when a rank and a portal tier share one ceremony: {0} is the rank's name, {1} the tier's line.")]
    [SerializeField] private string rankWithTierLine = "Safe Haven is a {0} now. {1}";
    [Tooltip("The people lost with the player. The Haven window shows who is home and who is still out there.")]
    [SerializeField] private List<ResidentDefinition> expedition = new List<ResidentDefinition>();
    [Header("Well Rested")]
    [Tooltip("What a comfortable home gives the player when they set out on a raid.")]
    [SerializeField] private List<StatBonus> restedBonuses = new List<StatBonus>();
    [Tooltip("Well Rested lasts the whole raid (Docs/RaidLoopResearch_2026-11-22.md #8: it ran out mid-raid every time, cutting max " +
             "health near minute 4). Comfort sets its size: all of Rested Bonuses from this much comfort, that share below it.")]
    [SerializeField, Min(1)] private int restedFullComfort = 6;
    [Header("Gathering at home")]
    [Tooltip("Whether gathered nodes (trees, rocks, bushes) grow back in the Haven by themselves. Off (the user, 2026-11-22): the Haven's " +
             "own wood and stone run out, raids are where materials come from, and saplings from the raids are how trees return " +
             "(PlantedTrees). Nothing grows back in a raid either way (Regrowth).")]
    [SerializeField] private bool nodesRegrowAtHome;
    [Tooltip("A rock, ore or other node gathered in the Haven grows back this many in-game days later (the user, 2026-11-27: \"Resource " +
             "nodes should respawn after three days in the haven, or after three raids\"), whichever comes first of this and Regrow After " +
             "Raids. A node's own Regrows At Home After Days (berry bushes) comes first. 0: never by days. Nodes with Respawn Seconds 0 " +
             "(the overgrowth) never come back, nor does one where a building now stands.")]
    [SerializeField, Min(0)] private int regrowAfterDays = 3;
    [Tooltip("The same, counted in raids run since it was gathered. 0: never by raids.")]
    [SerializeField, Min(0)] private int regrowAfterRaids = 3;
    [Header("Oaths")]
    [Tooltip("Who brings each rank's oaths with a word on how the Haven stands (the leader, Sigrid), once home; before, the portal speaks.")]
    [SerializeField] private ResidentDefinition appraiser;
    [Tooltip("What the appraiser says the Haven is good at and lacks, by aspect (HavenAppraisal): the best and the worst are said.")]
    [SerializeField] private List<AppraisalLines> appraisal = new List<AppraisalLines>
    {
        new AppraisalLines { aspect = HavenAspect.Rest, good = "Folk sleep sound here; you set out rested.", lacking = "There's little rest to be had. Beds and warmth would send you out stronger." },
        new AppraisalLines { aspect = HavenAspect.Defence, good = "The ward is well kept; a war band would break its teeth on us.", lacking = "Our ward is thin. Walls, a watch post, traps: something to meet a war band with." },
        new AppraisalLines { aspect = HavenAspect.Craft, good = "Our workshops are ahead of what we are; the gear shows it.", lacking = "The workshops lag. Better stations make better kit for the woods." },
        new AppraisalLines { aspect = HavenAspect.People, good = "There are many hands here now, and they're glad of it.", lacking = "We're few. More of the lost brought home would make light work." },
        new AppraisalLines { aspect = HavenAspect.Portal, good = "The portal burns bright; it opens deeper ways than most could walk.", lacking = "The portal's ward is low. Raising it opens the deeper raids." },
    };

    [Header("Customs")]
    [Tooltip("The customs the Haven can settle (HavenCustoms; Docs/KeepersViewResearch_2026-11-30.md Step 7), each a trade. Offered in turn.")]
    [SerializeField] private List<HavenCustomDefinition> customs = new List<HavenCustomDefinition>();
    [Tooltip("Whether reaching a rank from Customs From Rank owes a new custom, offered in the Keeper's view. Off (the user's answer 6, " +
             "2026-12-10): the rank's oath is its one pick, and no new custom is offered; customs a Haven has already settled keep working " +
             "as before. On: one owed at each rank, as built on 2026-11-30.")]
    [SerializeField] private bool offerCustomsAtRankUp;
    [Tooltip("The first rank (0 is the camp) at which a custom is settled; one more at each rank after it.")]
    [SerializeField, Min(1)] private int customsFromRank = 2;
    [Tooltip("How many customs are offered to choose between at a time.")]
    [SerializeField, Min(1)] private int customsOffered = 3;
    [SerializeField] private List<Rank> ranks = new List<Rank>
    {
        new Rank { name = "Overgrown Camp", renown = 0, line = "A fire and a tree, and the forest pressing in." },
        new Rank { name = "Homestead", renown = 25, wardBonus = 3f, line = "Someone lives here now. The ward reaches further." },
        new Rank { name = "Hamlet", renown = 60, wardBonus = 6f, line = "Smoke from more than one chimney." },
        new Rank { name = "Village", renown = 110, wardBonus = 10f, line = "Travellers speak of a light in the old wood." },
        new Rank { name = "Haven", renown = 180, wardBonus = 15f, line = "A true haven. The forest itself seems to breathe easier." },
    };

    public float RepeatShare => repeatShare;
    public int ClearingRenown => clearingRenown;
    public int ResidentRenown => residentRenown;
    public int RankExperience => rankExperience;
    public int ClearingExperiencePerQuarter => clearingExperiencePerQuarter;
    public SoundDefinition RankSound => rankSound;
    public SoundDefinition PortalRaisedSound => portalRaisedSound != null ? portalRaisedSound : rankSound;
    public float CelebrationSeconds => celebrationSeconds;
    public bool OneCeremonyForRankAndTier => oneCeremonyForRankAndTier;
    public float RankWaitsForTierSeconds => rankWaitsForTierSeconds;
    public string RankWithTierLine => rankWithTierLine;
    public EmoteDefinition CelebrationEmote => celebrationEmote;
    public IReadOnlyList<string> MilestoneRemarks => milestoneRemarks;
    public IReadOnlyList<Rank> Ranks => ranks;
    public ResidentDefinition Appraiser => appraiser;
    public IReadOnlyList<AppraisalLines> Appraisal => appraisal;
    public IReadOnlyList<HavenCustomDefinition> Customs => customs;
    public bool OfferCustomsAtRankUp => offerCustomsAtRankUp;
    public int CustomsFromRank => customsFromRank;
    public int CustomsOffered => customsOffered;
    public IReadOnlyList<ResidentDefinition> Expedition => expedition;
    public IReadOnlyList<StatBonus> RestedBonuses => restedBonuses;
    public int RestedFullComfort => restedFullComfort;
    public bool NodesRegrowAtHome => nodesRegrowAtHome;
    public int RegrowAfterDays => regrowAfterDays;
    public int RegrowAfterRaids => regrowAfterRaids;

    /// <summary>The highest rank this much renown reaches (0 is the first).</summary>
    public int RankFor(int renown)
    {
        int rank = 0;
        for (int i = 0; i < ranks.Count; i++)
        {
            if (renown >= ranks[i].renown)
            {
                rank = i;
            }
        }

        return rank;
    }

    public float WardBonusAt(int rank) => ranks.Count == 0 ? 0f : ranks[Mathf.Clamp(rank, 0, ranks.Count - 1)].wardBonus;
}
