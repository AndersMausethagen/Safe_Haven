using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// What the Haven window shows, read fresh from the loaded scene and GameSession.Here: where Safe Haven stands on its
/// climb, what its renown is made of, who of the expedition has come home and what to do next. Plain data, so the window
/// only draws it.
/// </summary>
public sealed class HavenOverview
{
    /// <summary>One thing the player could do next: what, how, the key that starts it (may be empty) and the renown it brings (0: not shown).</summary>
    public readonly struct Step
    {
        public readonly string Title;
        public readonly string Detail;
        public readonly string Key;
        public readonly int Renown;
        /// <summary>What it is about, as a picture (a building's, a person's portrait, a kit icon): the row leads with it. Null: a bullet.</summary>
        public readonly Sprite Picture;

        public Step(string title, string detail, string key, int renown, Sprite picture = null)
        {
            Title = title;
            Detail = detail;
            Key = key;
            Renown = renown;
            Picture = picture;
        }

        private static Sprite Kit(string name) => UIStyle.Current != null ? UIStyle.Current.Icon(name) : null;

        // The pictures the steps lead with (the What next cards: redesign R4, the UI review of 2026-12-07).
        public static Sprite Essence => Kit("Spark");
        public static Sprite Mend => Kit("Hammer");
        public static Sprite Clear => Kit("Axe");
        public static Sprite Defend => Kit("Sword");
        public static Sprite Trade => Kit("Coin");
        public static Sprite Build => Kit("House");
        public static Sprite Portal => UIStyle.Current != null ? UIStyle.Current.Hearthmark : null;
    }

    /// <summary>Someone of the lost expedition: home (with their job, if they have one) or still out there.</summary>
    public readonly struct Person
    {
        public readonly string Name;
        public readonly bool Home;
        public readonly string Job;
        /// <summary>Their portrait (null without one).</summary>
        public readonly Sprite Portrait;

        public Person(string name, bool home, string job, Sprite portrait = null)
        {
            Name = name;
            Home = home;
            Job = job;
            Portrait = portrait;
        }
    }

    private const int MostIdeas = 2;
    private const int MostNewBuildings = 4;

    public int Renown { get; private set; }
    public int Rank { get; private set; }
    /// <summary>How far up the ladder of ranks Safe Haven stands, 0..1.</summary>
    public float Climb { get; private set; }
    public float WardRadius { get; private set; }
    /// <summary>The portal's tier (PortalTiers): the one ladder the Haven's progress is shown on.</summary>
    public int PortalTier { get; private set; }
    public float ClearedShare { get; private set; }
    public int Buildings { get; private set; }
    public List<HavenRenown.Part> Parts { get; } = new List<HavenRenown.Part>();
    public List<Person> Expedition { get; } = new List<Person>();
    public List<Step> Steps { get; } = new List<Step>();

    public int PeopleHome => Expedition.Count(person => person.Home);

    public static HavenOverview Read(GameObject user)
    {
        HavenSettings settings = HavenSettings.Current;
        var overview = new HavenOverview();
        var parts = new List<HavenRenown.Part>();
        overview.Renown = HavenRenown.Compute(parts);
        overview.Rank = Mathf.Max(GameSession.Here.HavenRank, settings.RankFor(overview.Renown));
        overview.Climb = ClimbOf(settings.Ranks, overview.Rank, overview.Renown);
        overview.WardRadius = HomePortal.Current != null ? HomePortal.Current.WardRadius : 0f;
        overview.PortalTier = PortalTiers.Current;
        overview.ClearedShare = Overgrowth.ClearedShare;
        // Kinds standing, as the Buildings tab counts them: every stretch of path and fence counted one each made it 95 to the tab's 14.
        overview.Buildings = BuildingObject.Active.Where(IsStandingBuilding).Select(building => building.Definition).Distinct().Count();
        overview.Parts.AddRange(Grouped(parts));
        overview.ReadExpedition(settings);
        overview.ReadSteps(settings, user);
        return overview;
    }

    /// <summary>Stands each rank an equal step apart, however much renown it takes, and fills the step towards the next.</summary>
    public static float ClimbOf(IReadOnlyList<HavenSettings.Rank> ranks, int rank, int renown)
    {
        if (rank >= ranks.Count - 1)
        {
            return 1f;
        }

        return (rank + Mathf.InverseLerp(ranks[rank].renown, ranks[rank + 1].renown, renown)) / (ranks.Count - 1);
    }

    /// <summary>Largest first, with a kind that stands several times on one line ("Campfire ×3").</summary>
    public static IEnumerable<HavenRenown.Part> Grouped(IEnumerable<HavenRenown.Part> parts) => parts
        .GroupBy(part => part.Label)
        .Select(kind => new HavenRenown.Part(kind.Count() > 1 ? $"{kind.Key} ×{kind.Count()}" : kind.Key, kind.Sum(part => part.Renown)))
        .Where(part => part.Renown > 0)
        .OrderByDescending(part => part.Renown);

    private static bool IsStandingBuilding(BuildingObject building)
    {
        BuildingDefinition definition = building.Definition;
        if (definition == null || definition.Faction != Faction.Player)
        {
            return false;
        }

        return building.IsStanding;
    }

    // Why the haven is being built: who has made it home, and who still needs its light.
    private void ReadExpedition(HavenSettings settings)
    {
        foreach (ResidentDefinition person in settings.Expedition)
        {
            if (person == null)
            {
                continue;
            }

            ResidentRecord record = GameSession.Here.Find(person);
            Expedition.Add(new Person(person.DisplayName, record != null, record != null && record.Job != null ? record.Job.DisplayName : "", person.Portrait));
        }
    }

    // Essence that sits unspent is the one resource here that does nothing for the player.
    private void ReadEssenceStep(GameObject user, string use)
    {
        ResourceDefinition purified = SettlementSettings.Current.PurifiedEssence;
        IReadOnlyList<EssenceSettings.EmpowerLevel> levels = EssenceSettings.Current.EmpowerLevels;
        if (user == null || purified == null || levels.Count == 0 || !BuildingObject.Active.Any(b => b.TryGetComponent(out PurificationAltar _)))
        {
            return;
        }

        int have = MaterialPool.For(user).Have(purified);
        if (have >= levels[0].purified)
        {
            Steps.Add(new Step("Spend your Purified Essence", $"{have} at hand. Empower gear, enchant it or deepen a skill at the altar.", use, 0, purified.Icon != null ? purified.Icon : Step.Essence));
        }
    }

    // Someone home without work while a place of their own trade stands with nobody at it (review 2026-11-28: the altar sat cold, "it
    // needs a resident working as the Alchemist", while Ingrid, the expedition's alchemist, had no job, and nothing said so here).
    private void ReadIdleWorkStep()
    {
        // At most two, so the rest of the list still shows.
        foreach ((ResidentRecord record, JobDefinition job) in IdleAtTheirTrade(GameSession.Here).Take(2))
        {
            Steps.Add(new Step($"Give {record.Resident.DisplayName} work: {job.DisplayName}",
                $"The {job.Workplace.DisplayName} stands idle. Speak to them, or see People.", "", 0, record.Resident.Portrait));
        }
    }

    /// <summary>
    /// Residents without a job while a standing workplace of their own trade has nobody at it, each with that job: what the Haven window's
    /// steps and the Haven badge on the HUD (HavenHud) both point at.
    /// </summary>
    public static List<(ResidentRecord record, JobDefinition job)> IdleAtTheirTrade(IHavenView here)
    {
        var idle = new List<(ResidentRecord, JobDefinition)>();
        if (here == null)
        {
            return idle;
        }

        // A free place counted once: two idle smiths and one cold forge are one to see to (review 2026-11-28).
        var counted = new HashSet<JobDefinition>();
        foreach (ResidentRecord record in here.Residents)
        {
            if (record.Resident == null || record.Job != null)
            {
                continue;
            }

            foreach (JobDefinition job in here.JobsOpenTo(record.Resident))
            {
                bool theirs = record.Resident.Jobs != null && System.Array.IndexOf(record.Resident.Jobs, job) >= 0;
                // Standing as BuildingObject says it (no plan, scaffold or ruin: tenth round, a laid-out Smithy read as "standing idle").
                bool free = job != null && job.Workplace != null && BuildingObject.CountStanding(job.Workplace) > 0 && !counted.Contains(job)
                    && !here.Residents.Any(other => other.Job == job);
                if (theirs && free)
                {
                    counted.Add(job);
                    idle.Add((record, job));
                    break;
                }
            }
        }

        return idle;
    }

    /// <summary>
    /// What next's step for the oath waiting (HavenOaths.Waiting; null when none waits), sworn at the portal. While a rank's ceremony waits
    /// for the portal's raise (<paramref name="rankWaiting"/>: HavenMilestones.RankWaiting; the user's answer 6) it says after the raise
    /// and comes after the raise's step, as the portal's own row does (HomePortalMenu.OathRow). Plain, for tests.
    /// </summary>
    public static Step? OathStep(IHavenView here, HavenSettings settings, string use, bool rankWaiting)
    {
        int rank = HavenOaths.Waiting(here, settings);
        if (rank < 0)
        {
            return null;
        }

        HavenSettings.Rank swearing = settings.Ranks[rank];
        string pair = $"{swearing.oaths[0].DisplayName} or {swearing.oaths[1].DisplayName}";
        return new Step($"Swear the {swearing.name}'s oath", rankWaiting ? $"{pair}, after the portal's raise." : $"{pair}, at the portal.",
            use, 0, UIStyle.Current != null ? UIStyle.Current.Icon("Flag") : null);
    }

    private void ReadSteps(HavenSettings settings, GameObject user)
    {
        string use = GameInput.KeyLabel(GameInput.Interact);
        string build = GameInput.KeyLabel(GameInput.Build);
        WardBreachDirector breach = WardBreachDirector.Current;
        if (breach != null && breach.IsPending)
        {
            Steps.Add(new Step(breach.Definition.DisplayName, $"{breach.Hint}. Prepare, then begin the defense at the portal.", use, 0, Step.Defend));
        }

        int hurt = BuildingRepairs.Damaged().Count;
        if (hurt > 0)
        {
            Steps.Add(new Step("Mend the clearing", $"{hurt} building{(hurt == 1 ? " is" : "s are")} damaged. Pay for repairs at the portal.", use, 0, Step.Mend));
        }

        // A rank's oath waiting (HavenOaths), sworn at the portal; after the raise while a rank's ceremony waits for it (OathStep).
        bool rankWaiting = HavenMilestones.RankWaiting;
        Step? oath = HavenVisit.IsVisiting ? null : OathStep(GameSession.Here, settings, use, rankWaiting);
        if (oath.HasValue && !rankWaiting)
        {
            Steps.Add(oath.Value);
        }

        ReadIdleWorkStep();
        // A trader at the post now is a thing to do before the next raid; who is on the road is said last.
        ReadTradeStep(use, hereNow: true);

        // The portal's next tier: its materials, or what it still waits for (decision 8.4).
        SettlementSettings.WardLevel nextTier = PortalTiers.Next(GameSession.Here);
        if (nextTier != null)
        {
            string needs = PortalTiers.Missing(nextTier, GameSession.Here);
            Steps.Add(new Step($"Raise the portal to {PortalTiers.Title(PortalTiers.Current + 1)}",
                needs.Length > 0 ? needs : $"{PortalTiers.CostText(nextTier)}, at the portal.", use, 0, Step.Portal));
        }

        if (oath.HasValue && rankWaiting)
        {
            Steps.Add(oath.Value);
        }

        int left = Overgrowth.All.Count(piece => !piece.IsCleared);
        if (left > 0)
        {
            int worth = settings.ClearingRenown - Mathf.RoundToInt(Overgrowth.ClearedShare * settings.ClearingRenown);
            Steps.Add(new Step("Clear the overgrowth", $"{left} left. Big stumps and boulders need better tools.", "", worth, Step.Clear));
        }

        ReadEssenceStep(user, use);
        int ideas = 0;
        var upgrades = new HashSet<BuildingDefinition>();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (ideas >= MostIdeas || !building.TryGetComponent(out Construction construction))
            {
                continue;
            }

            if (construction.IsBuilding && !construction.Paid)
            {
                construction.Cost(out IReadOnlyList<ResourceAmount> _, out IReadOnlyList<ItemAmount> items);
                Steps.Add(new Step(construction.IsPlan ? $"Build the planned {building.Definition.DisplayName}" : $"Repair the ruined {building.Definition.DisplayName}",
                    construction.IsPlan ? $"{AmountText.Describe(items)}: in the chests and the builders start, or hold {use} at it with them."
                        : $"{AmountText.Describe(items)}. Hold {use} at it.", use, building.Definition.Renown, building.Definition.Icon));
                ideas++;
            }
            else if (construction.IsBuilding)
            {
                Steps.Add(new Step($"Finish the {building.Definition.DisplayName}", $"Hold {use} at its scaffold.", use, 0, building.Definition.Icon));
                ideas++;
            }
            else if (construction.CanUpgrade && upgrades.Add(building.Definition))
            {
                BuildingLevel next = building.Definition.UpgradeTo(construction.Level + 1);
                Steps.Add(new Step($"Upgrade the {construction.Title}", next.CostText, build, Mathf.RoundToInt(next.renown), building.Definition.Icon));
                ideas++;
            }
        }

        PlayerCrafting crafting = user != null ? user.GetComponent<PlayerCrafting>() : null;
        if (crafting != null)
        {
            var standing = new HashSet<BuildingDefinition>(BuildingObject.Active.Select(building => building.Definition));
            string[] missing = crafting.Buildings.Where(b => b != null && b.ShowInBuildMenu && crafting.IsKnown(b) && BuildingUnlocks.IsOpen(b) && !standing.Contains(b) && b.Renown > 0)
                .OrderByDescending(b => b.Renown).Take(MostNewBuildings).Select(b => $"{b.DisplayName} +{b.Renown}").ToArray();
            if (missing.Length > 0)
            {
                Steps.Add(new Step("Build something new", string.Join(", ", missing), build, 0, Step.Build));
            }
        }

        ReadTradeStep(use, hereNow: false);
    }

    // Who is at the trading post now, else who may come after the next raid (Caravans.Forecast): a raid planned around a trader's visit,
    // the fence's round or the smith's first call.
    private void ReadTradeStep(string use, bool hereNow)
    {
        TradeSettings settings = TradeSettings.Current;
        if (settings == null || !Place.AtHome || HavenVisit.IsVisiting)
        {
            return;
        }

        TradeState trade = GameSession.Home.Trade;
        List<TraderDefinition> here = Caravans.HereNow(trade, GameSession.Here, settings);
        if (here.Count > 0 || hereNow)
        {
            if (here.Count > 0 && hereNow)
            {
                Steps.Add(new Step($"Trade with {string.Join(" and ", here.Select(trader => trader.DisplayName))}",
                    "At the trading post until your next raid.", use, 0, Step.Trade));
            }

            return;
        }

        var coming = new List<string>();
        foreach (TraderDefinition trader in settings.Traders)
        {
            string when = Caravans.Forecast(trader, trade, GameSession.Here, settings, TradingPost.AnyStands);
            if (when != null && coming.Count < 3)
            {
                coming.Add($"{trader.DisplayName} {when}");
            }
        }

        if (coming.Count > 0)
        {
            Steps.Add(new Step("Traders on the road", string.Join(" · ", coming), "", 0, Step.Trade));
        }
    }
}
