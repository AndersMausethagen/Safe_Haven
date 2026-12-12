using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Where the current ward breach stands (GDD §6.6). Values are saved as numbers: add new ones at the end.</summary>
public enum BreachStatus
{
    /// <summary>The ward holds; nothing threatens the clearing yet.</summary>
    Dormant = 0,
    /// <summary>The ward is weakening: the player has been warned and can start the defense at the portal.</summary>
    Pending = 1,
    /// <summary>The last breach was beaten back.</summary>
    Won = 2,
}

/// <summary>Someone who lives in Safe Haven and the job they hold (null while unassigned).</summary>
public sealed class ResidentRecord
{
    public ResidentRecord(ResidentDefinition resident, JobDefinition job = null)
    {
        Resident = resident;
        this.job = job;
        talents = new TalentSheet(change => SettlementState.RecordChanging(this, change));
    }

    // Their talents in every skill and their passions (ResidentTalents; Docs/PeopleResearch_2026-11-23.md §3.1).
    private readonly TalentSheet talents;

    /// <summary>Their level in each of the player's skills and what they love (ResidentTalents).</summary>
    public TalentSheet Talents => talents;

    // What the setters below keep. Each change goes through Change, which cries out (as SettlementState's changers do) when the record
    // is one of a guest's copy of the host's settlement (co-op): a guest used up the host's residents' raid memories and wrote the host's
    // carver's work there, silently, undone at the host's next word (Docs/BugPatterns.md, second round).
    private JobDefinition job;
    private bool workPaused;
    private int raidsAlong;
    private int killsAlong;
    private int timesHelpedUp;
    private CompanionMemory memory;
    private bool isStranger;
    private CompanionMemory comingBack;
    private bool allCameBack;
    private int workDone;
    private bool taughtSinceRaid;
    private string home = "";
    private string homeChosen = "";
    private string workplace = "";
    private string workplaceChosen = "";
    private string workQueue = "";
    private float haulDone;
    private ItemDefinition workGear;
    private bool wishMet;
    private ResidentMeal meal;

    private void Change<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string change = null)
    {
        SettlementState.RecordChanging(this, change);
        field = value;
    }

    public ResidentDefinition Resident { get; }
    public JobDefinition Job { get => job; set => Change(ref job, value); }
    /// <summary>The player asked them to stop working through their job's orders.</summary>
    /// <summary>Not at work: the player paused them, or they are away on a foray (IsAway). Everything that sets someone to work asks this,
    /// so being away needs no check of its own anywhere (stations, building, rings, parties, outposts).</summary>
    public bool WorkPaused { get => workPaused || IsAway; set => Change(ref workPaused, value); }
    /// <summary>Only the player's pause (the window's toggle, the save): not being away.</summary>
    public bool PausedByPlayer => workPaused;
    /// <summary>Away from the Haven on a foray (Forays): not in it, at no work, never along on a raid. Kept by SettlementState.SetForay,
    /// not saved on its own (the foray is).</summary>
    [field: NotSaved("marked again from the saved foray as it loads (SettlementState.SetForay)")]
    public bool IsAway { get; internal set; }
    private bool bruised;
    /// <summary>Came home from a foray gone wrong: slower at work until the next dawn (HavenDawn). Saved.</summary>
    public bool Bruised { get => bruised; set => Change(ref bruised, value); }
    /// <summary>Raids they have gone on with the player and come back from.</summary>
    public int RaidsAlong { get => raidsAlong; set => Change(ref raidsAlong, value); }
    public int KillsAlong { get => killsAlong; set => Change(ref killsAlong, value); }
    public int TimesHelpedUp { get => timesHelpedUp; set => Change(ref timesHelpedUp, value); }
    /// <summary>What they will bring up next time they are spoken to.</summary>
    public CompanionMemory Memory { get => memory; set => Change(ref memory, value); }
    /// <summary>What has happened with the player, as far as they know.</summary>
    public List<CompanionMemory> Remembers { get; } = new List<CompanionMemory>();
    /// <summary>What the forest took from them and raids together haven't yet brought back, next to return first.</summary>
    public List<CompanionMemory> Forgotten { get; } = new List<CompanionMemory>();
    /// <summary>Found again and not yet spoken to: they don't know the player.</summary>
    public bool IsStranger { get => isStranger; set => Change(ref isStranger, value); }
    /// <summary>A memory that has just come back, to say when next spoken to.</summary>
    public CompanionMemory ComingBack { get => comingBack; set => Change(ref comingBack, value); }
    /// <summary>That was the last of them.</summary>
    public bool AllCameBack { get => allCameBack; set => Change(ref allCameBack, value); }
    /// <summary>Crafts made at their workplace on their own: their rank in the job grows with it (SettlementSettings › Worker Ranks).</summary>
    public int WorkDone { get => workDone; set => Change(ref workDone, value); }
    /// <summary>They have given the player a lesson since the last raid survived (one each in between).</summary>
    public bool TaughtSinceRaid { get => taughtSinceRaid; set => Change(ref taughtSinceRaid, value); }
    /// <summary>The house they sleep in, by its building's save id; empty for the home spots by the portal. Worked out at
    /// home by HavenHomes (the player's choice first, else the nearest free bed to their work).</summary>
    public string Home { get => home; set => Change(ref home, value); }
    /// <summary>The house the player chose for them in their window, or empty to let them choose.</summary>
    public string HomeChosen { get => homeChosen; set => Change(ref homeChosen, value); }
    /// <summary>The building of their job's kind they work at (nearest their home), by its save id; empty before it is known.</summary>
    public string Workplace { get => workplace; set => Change(ref workplace, value); }
    /// <summary>The workplace the keeper gave them (the Keeper's view's Assign or Swap), by its building's save id: HavenHomes keeps them
    /// there before sharing the rest out by distance. Empty to work at the nearest free one; cleared when their job changes.</summary>
    public string WorkplaceChosen { get => workplaceChosen; set => Change(ref workplaceChosen, value); }
    /// <summary>That building's station queue (StationQueue.StationId), so their work goes on there during raids.</summary>
    public string WorkQueue { get => workQueue; set => Change(ref workQueue, value); }
    /// <summary>Weight carried for their work, all told: their Strength (WorkerSettings), with the raids they went along on.</summary>
    public float HaulDone { get => haulDone; set => Change(ref haulDone, value); }
    /// <summary>The worker gear the player gave them (ItemDefinition › Worker Gear), or null.</summary>
    public ItemDefinition WorkGear { get => workGear; set => Change(ref workGear, value); }
    /// <summary>Their home has had what they wish for (HomeWishes): thanked for, and gifted, once.</summary>
    public bool WishMet { get => wishMet; set => Change(ref wishMet, value); }
    /// <summary>What they ate this morning (ResidentMeals): fed, well fed or hungry, for their work speed that day.</summary>
    public ResidentMeal Meal { get => meal; set => Change(ref meal, value); }

    private readonly List<string> orders = new List<string>();

    /// <summary>The Keeper's orders they have yet to see to, the one under way first (ResidentLife: "take|kind|x|y|z" for a tree or rock,
    /// "build|building id" for a scaffold). Kept by ResidentLife as orders are given and done, so a save keeps them.</summary>
    public IReadOnlyList<string> Orders => orders;

    public void SetOrders(IEnumerable<string> given)
    {
        var list = new List<string>(given ?? System.Array.Empty<string>());
        bool same = list.Count == orders.Count;
        for (int i = 0; same && i < list.Count; i++)
        {
            same = list[i] == orders[i];
        }

        if (same)
        {
            return;
        }

        SettlementState.RecordChanging(this, "Orders");
        orders.Clear();
        orders.AddRange(list);
    }

    // ----- Who they are beyond their work (Docs/PeopleResearch_2026-11-23.md §3.4-3.6) -----

    private readonly List<string> marks = new List<string>();
    private readonly Dictionary<string, int> deeds = new Dictionary<string, int>();
    private readonly Dictionary<string, int> feelings = new Dictionary<string, int>();
    private Inspiration inspiration;
    private int inspiredOn = -1;
    private ItemStack kitWeapon;
    private ItemStack kitBody;
    private float bond;

    /// <summary>Their bond with the player (PeopleBond): raids along and more. The bond ranks read it.</summary>
    public float Bond { get => bond; set => Change(ref bond, UnityEngine.Mathf.Max(0f, value)); }

    /// <summary>The marks raids have left on them, by id, oldest first (ResidentMarks; PeopleSettings › Marks).</summary>
    public IReadOnlyList<string> Marks => marks;

    public bool HasMark(string id) => id != null && marks.Contains(id);

    public void AddMark(string id)
    {
        if (!string.IsNullOrEmpty(id) && !marks.Contains(id))
        {
            SettlementState.RecordChanging(this, "Marks");
            marks.Add(id);
        }
    }

    public bool RemoveMark(string id)
    {
        SettlementState.RecordChanging(this, "Marks");
        return marks.Remove(id);
    }

    /// <summary>Deeds counted toward marks ("kills:troll" along, "since:&lt;mark&gt;:troll" since a mark came).</summary>
    public IReadOnlyDictionary<string, int> Deeds => deeds;

    public int DeedOf(string key) => key != null && deeds.TryGetValue(key, out int had) ? had : 0;

    public void AddDeed(string key, int amount)
    {
        if (string.IsNullOrEmpty(key) || amount == 0)
        {
            return;
        }

        SettlementState.RecordChanging(this, "Deeds");
        deeds[key] = DeedOf(key) + amount;
    }

    public void ForgetDeed(string key)
    {
        SettlementState.RecordChanging(this, "Deeds");
        deeds.Remove(key);
    }

    /// <summary>What they feel for a while, by id ("lost:tor", "inspired"), and the last Haven day each lasts (ResidentSpirits).</summary>
    public IReadOnlyDictionary<string, int> Feelings => feelings;

    public int FeelingUntil(string id) => id != null && feelings.TryGetValue(id, out int day) ? day : -1;

    public void Feel(string id, int untilDay)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        SettlementState.RecordChanging(this, "Feelings");
        feelings[id] = untilDay;
    }

    public void ForgetFeeling(string id)
    {
        SettlementState.RecordChanging(this, "Feelings");
        feelings.Remove(id);
    }

    /// <summary>True while they miss someone the forest took (a "lost:" feeling lasting to <paramref name="today"/>). No garbage.</summary>
    public bool MissesSomeone(int today)
    {
        foreach (KeyValuePair<string, int> feeling in feelings)
        {
            if (feeling.Value >= today && feeling.Key.StartsWith("lost:", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Forgets every feeling that ended before <paramref name="day"/>.</summary>
    public void ForgetFeelingsBefore(int day)
    {
        List<string> ended = null;
        foreach (KeyValuePair<string, int> pair in feelings)
        {
            if (pair.Value < day)
            {
                (ended ??= new List<string>()).Add(pair.Key);
            }
        }

        if (ended != null)
        {
            SettlementState.RecordChanging(this, "Feelings");
            foreach (string id in ended)
            {
                feelings.Remove(id);
            }
        }
    }

    /// <summary>The inspired day they are having, or None (Inspirations).</summary>
    public Inspiration Inspiration { get => inspiration; set => Change(ref inspiration, value); }
    /// <summary>The Haven day it came (-1: none yet).</summary>
    public int InspiredOn { get => inspiredOn; set => Change(ref inspiredOn, value); }

    /// <summary>The weapon the player gave them to fight with beside them (CompanionKit), or empty.</summary>
    public ItemStack KitWeapon { get => kitWeapon; set => Change(ref kitWeapon, value); }
    /// <summary>The body piece the player gave them, or empty.</summary>
    public ItemStack KitBody { get => kitBody; set => Change(ref kitBody, value); }
}

/// <summary>Someone who went along on a raid and didn't come home. The forest has them: they can be found again, and won't know the player.</summary>
public sealed class FallenRecord
{
    public FallenRecord(ResidentDefinition resident, string where, int atExtraction, int raidsAlong = 0, IEnumerable<CompanionMemory> forgotten = null,
        string home = null, TalentSheet talents = null)
    {
        Talents.CopyFrom(talents);
        Resident = resident;
        Where = where;
        AtExtraction = atExtraction;
        RaidsAlong = raidsAlong;
        Home = home ?? "";
        if (forgotten != null)
        {
            Forgotten.AddRange(forgotten);
        }
    }

    /// <summary>What they will have to get back.</summary>
    public List<CompanionMemory> Forgotten { get; } = new List<CompanionMemory>();

    /// <summary>Who they are, kept while the forest has them: their talents come home with them (only the player is forgotten).</summary>
    public TalentSheet Talents { get; } = new TalentSheet();
    /// <summary>The kit they carried, waiting in their empty house (CompanionKit), the marks the raids had left on them, and their deeds
    /// (kills toward marks, raids with each piece of kit, scenes had).</summary>
    public ItemStack KitWeapon { get; set; }
    public ItemStack KitBody { get; set; }
    public List<string> Marks { get; set; } = new List<string>();
    public Dictionary<string, int> Deeds { get; set; } = new Dictionary<string, int>();

    public ResidentDefinition Resident { get; }
    public string Where { get; }
    /// <summary>How many raids had come home when it happened, so talk of it fades with time.</summary>
    public int AtExtraction { get; }
    /// <summary>Raids they had come back from with the player.</summary>
    public int RaidsAlong { get; }
    /// <summary>The house they lived in (its building id; empty for none): it keeps their bed and stands dark until they are found
    /// (EmptyHouses), and is theirs again when they come home.</summary>
    public string Home { get; }
}

/// <summary>
/// The state of Safe Haven as a place, beyond what lies in its scene: whether the portal is repaired, how strong the
/// Portal's ward is, how many raids the player has come home from, the first ward breach, who lives there with which
/// job, and the Purification Altar's queue. Plain data owned by GameSession (wiped by New Game, replaced by Load) and
/// written to saves by SaveMapper.
/// <para>
/// Systems change it through the methods here so Changed is raised; UI and scene objects (the portal, the portal,
/// residents) listen to Changed to update themselves.
/// </para>
/// </summary>
public sealed class SettlementState : IHavenView
{
    [NotSaved("what stands at home, noted again from the buildings on every load there (NoteBuildings, NoteBuilt)"), SeenHere]
    private readonly Dictionary<BuildingDefinition, int> builtTiers = new Dictionary<BuildingDefinition, int>();
    [NotSaved("seen: counted again from the buildings on every load at home (NoteBuildings)"), SeenHere]
    private readonly Dictionary<BuildingDefinition, int> builtCounts = new Dictionary<BuildingDefinition, int>();
    [NotSaved("the modules counting at home, noted again from the buildings on every load there (NoteBuildings)"), SeenHere]
    private readonly List<BuildingModuleDefinition> notedModules = new List<BuildingModuleDefinition>();
    private readonly List<ResidentRecord> residents = new List<ResidentRecord>();
    private readonly List<FallenRecord> fallen = new List<FallenRecord>();
    private readonly List<LostBeast> lostBeasts = new List<LostBeast>();
    private HoundRecord hound = new HoundRecord();
    private readonly HashSet<string> defeatedBosses = new HashSet<string>();
    // Modules taken off a building, kept to fit again (BuildingModules: "a removed module goes back as a spare"), one id per spare.
    private readonly List<string> spareModules = new List<string>();
    private readonly List<JobDefinition> vacantJobs = new List<JobDefinition>();
    private readonly Dictionary<string, int> tradeBought = new Dictionary<string, int>();
    private float purifiedRemainder;

    /// <summary>The part of a Purified the yield bonus has made but not yet given; it comes with a later batch (saved).</summary>
    public float PurifiedRemainder => purifiedRemainder;

    public void RestorePurifiedRemainder(float remainder) => purifiedRemainder = Math.Max(0f, Math.Min(0.9999f, remainder));

    public bool PortalRepaired { get; private set; }
    public int WardLevel { get; private set; }

    /// <summary>The highest Haven rank reached (HavenSettings): it never drops, so the ward it grew stays grown.</summary>
    public int HavenRank { get; private set; }
    public int SuccessfulExtractions { get; private set; }

    /// <summary>Days that have passed at home: the seasons (Seasons) follow them. Counted when the night turns to day.</summary>
    public int DaysPassed { get; private set; }

    /// <summary>A day has passed (dawn has come round). The blight eases a little each day.</summary>
    public void PassDay()
    {
        Borrowed();
        DaysPassed++;
        Blight = Math.Max(0f, Blight - BlightEasedPerDay);
    }

    public void RestoreDays(int days) => DaysPassed = Math.Max(0, days);

    /// <summary>The most days of history kept.</summary>
    public const int HistoryDays = 14;

    private readonly List<HavenDay> history = new List<HavenDay>();

    /// <summary>How the Haven stood at each of the last dawns, oldest first (HavenHistory records them; UI gap F4, the UI review of
    /// 2026-12-07: Frostpunk and Manor Lords show trends, here only today's numbers were known).</summary>
    public IReadOnlyList<HavenDay> History => history;

    public void RecordDay(HavenDay day)
    {
        history.RemoveAll(other => other.Day == day.Day);
        history.Add(day);
        while (history.Count > HistoryDays)
        {
            history.RemoveAt(0);
        }
    }

    /// <summary>The most milestones the chronicle keeps, the oldest going first: each first is kept once (a kind raised, a tier reached,
    /// a rank, a portal tier: HavenMilestones), about 300 in a whole game.</summary>
    public const int ChronicleMost = 500;

    private readonly List<HavenMoment> chronicle = new List<HavenMoment>();

    /// <summary>The Haven's milestones, oldest first (HavenMilestones writes them; Docs/BaseProgressionReview_2026-12-08.md R4).</summary>
    public IReadOnlyList<HavenMoment> Chronicle => chronicle;

    /// <summary>True when a milestone with this key was recorded (HavenMoment.Key).</summary>
    public bool HasMoment(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        foreach (HavenMoment moment in chronicle)
        {
            if (moment.Key == key)
            {
                return true;
            }
        }

        return false;
    }

    public void RecordMoment(HavenMoment moment)
    {
        chronicle.Add(moment);
        while (chronicle.Count > ChronicleMost)
        {
            chronicle.RemoveAt(0);
        }
    }

    public void RestoreChronicle(IEnumerable<HavenMoment> saved)
    {
        chronicle.Clear();
        foreach (HavenMoment moment in saved ?? new HavenMoment[0])
        {
            RecordMoment(moment);
        }
    }

    private readonly List<HavenLog.Entry> homeLog = new List<HavenLog.Entry>();

    /// <summary>The home log (HavenLog), newest first: what happened at home lately, saved with the Haven (the user's answer 20,
    /// 2026-12-10). Written through HavenLog, read by the keeper's log, the Chronicle's Lately shelf and the journal's At home.</summary>
    public IReadOnlyList<HavenLog.Entry> HomeLog => homeLog;

    /// <summary>A line at the top of the log, the oldest dropped past <paramref name="most"/> (HavenLog.Add).</summary>
    public void NoteInLog(HavenLog.Entry entry, int most)
    {
        Borrowed();
        homeLog.Insert(0, entry);
        while (homeLog.Count > Math.Max(1, most))
        {
            homeLog.RemoveAt(homeLog.Count - 1);
        }
    }

    /// <summary>The log as saved, newest first (SaveMapper).</summary>
    public void RestoreHomeLog(IEnumerable<HavenLog.Entry> saved)
    {
        homeLog.Clear();
        if (saved != null)
        {
            homeLog.AddRange(saved);
        }
    }

    public void RestoreHistory(IEnumerable<HavenDay> saved)
    {
        history.Clear();
        foreach (HavenDay day in saved ?? new HavenDay[0])
        {
            RecordDay(day);
        }
    }

    /// <summary>How far the blight has crept into the woods round home, 0 to 1: corrupted nights whose creatures got away
    /// spread it; beating them back and the days passing ease it. Hollowed animals grow common as it spreads.</summary>
    public float Blight { get; private set; }

    public const float BlightEasedPerDay = 0.02f;

    /// <summary>The Haven's hold on the regions round it (Territory): which are claimed, how firmly, and the forest's push.</summary>
    public TerritoryState Territory { get; private set; } = new TerritoryState();

    /// <summary>What the traders at the Trading Post remember of the Haven (TradeState): standing, visits, packs, asks.</summary>
    public TradeState Trade { get; private set; } = new TradeState();

    /// <summary>Spreads (positive) or eases (negative) the blight.</summary>
    public void ChangeBlight(float by)
    {
        Borrowed();
        Blight = Math.Min(1f, Math.Max(0f, Blight + by));
    }

    public void RestoreBlight(float blight) => Blight = Math.Min(1f, Math.Max(0f, blight));

    private readonly List<string> requests = new List<string>();

    /// <summary>What the Haven is asking to be brought home (HavenRequestDefinition ids), oldest first.</summary>
    public IReadOnlyList<string> Requests => requests;

    public void AddRequest(string id, string askerId = null)
    {
        Borrowed();
        if (!string.IsNullOrEmpty(id) && !requests.Contains(id))
        {
            requests.Add(id);
        }

        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(askerId))
        {
            requestAskers[id] = askerId;
        }
    }

    public bool RemoveRequest(string id)
    {
        requestAskers.Remove(id ?? "");
        return requests.Remove(id);
    }

    // Who was asked to ask each standing request from who they are (HavenRequestDefinition › Who they are): request id → resident id.
    private readonly Dictionary<string, string> requestAskers = new Dictionary<string, string>();

    /// <summary>The resident id a standing ask was posted for, or null (a written asker, or the Haven's own).</summary>
    public string RequestAsker(string id) => id != null && requestAskers.TryGetValue(id, out string who) ? who : null;

    /// <summary>"request id|resident id" pairs, for the save.</summary>
    public List<string> RequestAskerPairs()
    {
        var pairs = new List<string>();
        foreach (KeyValuePair<string, string> pair in requestAskers)
        {
            pairs.Add(pair.Key + "|" + pair.Value);
        }

        pairs.Sort(string.CompareOrdinal);
        return pairs;
    }

    public void RestoreRequestAskers(IEnumerable<string> pairs)
    {
        requestAskers.Clear();
        foreach (string pair in pairs ?? Array.Empty<string>())
        {
            int bar = pair != null ? pair.IndexOf('|') : -1;
            if (bar > 0 && bar < pair.Length - 1 && requests.Contains(pair.Substring(0, bar)))
            {
                requestAskers[pair.Substring(0, bar)] = pair.Substring(bar + 1);
            }
        }
    }

    /// <summary>Asks answered, all told.</summary>
    public int RequestsAnswered { get; private set; }

    /// <summary>Renown the Haven keeps for crafting orders filled (HavenRequestDefinition › Renown).</summary>
    public int OrderRenown { get; private set; }

    public void RecordRequestAnswered(int renown = 0)
    {
        Borrowed();
        RequestsAnswered++;
        OrderRenown += Math.Max(0, renown);
    }

    /// <summary>The homecoming (SuccessfulExtractions) the Haven's asks were last posted at, -1 for none yet: new asks come once a
    /// homecoming, not with every load of the Haven (it was the board's own, so a save and load posted again).</summary>
    public int RequestsAskedAt { get; private set; } = -1;

    public void NoteRequestsAsked(int homecoming)
    {
        Borrowed();
        RequestsAskedAt = homecoming;
    }

    public void RestoreRequests(IEnumerable<string> asked, int answered, int orderRenown = 0, int askedAt = -1)
    {
        OrderRenown = Math.Max(0, orderRenown);
        RequestsAskedAt = askedAt;
        requests.Clear();
        requestAskers.Clear();
        if (asked != null)
        {
            foreach (string id in asked)
            {
                AddRequest(id);
            }
        }

        RequestsAnswered = Math.Max(0, answered);
    }

    private readonly HashSet<string> spiritGifts = new HashSet<string>();

    /// <summary>What the spirits have given that lasts (SpiritBonds): "nokk", the Nøkk's air.</summary>
    public IReadOnlyCollection<string> SpiritGifts => spiritGifts;

    public bool HasSpiritGift(string id) => spiritGifts.Contains(id);

    public void GiveSpiritGift(string id)
    {
        Borrowed();
        if (!string.IsNullOrEmpty(id))
        {
            spiritGifts.Add(id);
        }
    }

    /// <summary>Times the Huldra has been let be since she last left a gift (or was chased).</summary>
    public int HuldraRespect { get; private set; }

    /// <summary>The day before which she won't show herself, having been chased.</summary>
    public int HuldraAwayUntil { get; private set; }

    public void SetHuldra(int respect, int awayUntil)
    {
        Borrowed();
        HuldraRespect = Math.Max(0, respect);
        HuldraAwayUntil = Math.Max(0, awayUntil);
    }

    /// <summary>The Haven day the forest's favour was last given at an offering stone, -1 for never: once a Haven day, across every stone
    /// (OfferingStone; the user's answer 25). Kept in the player's own Haven, as the Huldra's memory is, so in co-op each has their own;
    /// the day is that of the Haven they stood in (a friend's, on a visit).</summary>
    public int OfferingDay { get; private set; } = -1;

    public void NoteOffering(int day)
    {
        Borrowed();
        OfferingDay = Math.Max(-1, day);
    }

    /// <summary>True when the forest had its offering on Haven day <paramref name="day"/> already.</summary>
    public bool HasOfferedOn(int day) => OfferingDay >= 0 && OfferingDay == day;

    public void RestoreOffering(int day) => OfferingDay = Math.Max(-1, day);

    public void RestoreSpirits(IEnumerable<string> gifts, int huldraRespect, int huldraAwayUntil)
    {
        spiritGifts.Clear();
        if (gifts != null)
        {
            foreach (string gift in gifts)
            {
                GiveSpiritGift(gift);
            }
        }

        SetHuldra(huldraRespect, huldraAwayUntil);
    }
    public BreachStatus Breach { get; private set; }

    /// <summary>How many ward breaches have been beaten back: which one comes next, and how hard.</summary>
    public int BreachesWon { get; private set; }

    /// <summary>Successful extractions at which the next breach comes due, after the first.</summary>
    public int NextBreachAt { get; private set; }

    /// <summary>Successful extractions when the waiting breach was announced, as it can only be put off so long.</summary>
    public int BreachPendingSince { get; private set; }

    /// <summary>Successful raids until a ward strained by a lost breach has recovered; 0 when it is whole.</summary>
    public int WardStrain { get; private set; }

    /// <summary>Share taken off the next breach by what was done to its source in a raid. 0 when nothing was.</summary>
    public float BreachWeakening { get; private set; }

    /// <summary>True when a breach is waiting, or the next successful raid will bring one on: the first one too (the user,
    /// 2026-11-16), at the extraction its definition comes after, as WardBreachDirector.Announce reckons it.</summary>
    public bool BreachIsNear => Breach == BreachStatus.Pending || SuccessfulExtractions + 1 >= NextBreachDueAt;

    /// <summary>The successful raid count the next breach comes at: the first breach's own (Available After Extractions), then
    /// NextBreachAt. One rule for the rumour and the announcement.</summary>
    public int NextBreachDueAt
    {
        get
        {
            if (BreachesWon > 0)
            {
                return NextBreachAt;
            }

            WardBreachDefinition first = WardBreachSettings.Current != null ? WardBreachSettings.Current.For(0) : null;
            return first != null ? first.AvailableAfterExtractions : int.MaxValue;
        }
    }

    public IReadOnlyList<ResidentRecord> Residents => residents;

    /// <summary>Beds standing at home, as last seen there. Nobody needs one; whoever has one works faster and adds comfort.</summary>
    [field: NotSaved("what this game sees standing, counted from the houses at home"), SeenHere]
    public int Beds { get; private set; }

    /// <summary>How many residents have a bed.</summary>
    public int Housed
    {
        get
        {
            if (!HomesKnown)
            {
                return Math.Min(Beds, residents.Count);
            }

            int housed = 0;
            foreach (ResidentRecord record in residents)
            {
                housed += string.IsNullOrEmpty(record.Home) ? 0 : 1;
            }

            return housed;
        }
    }

    /// <summary>True once homes have been shared out at home (HavenHomes): a bed is then a house someone lives in.</summary>
    public bool HomesKnown
    {
        get
        {
            foreach (ResidentRecord record in residents)
            {
                if (!string.IsNullOrEmpty(record.Home))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Settles where someone lives and works (HavenHomes, at home, in the game that keeps the Haven). Quiet: those who care
    /// listen to HavenHomes.Changed. False when nothing changed.
    /// </summary>
    public bool SetHome(ResidentRecord record, string home, string workplace, string workQueue)
    {
        home ??= "";
        workplace ??= "";
        workQueue ??= "";
        if (record == null || (record.Home == home && record.Workplace == workplace && record.WorkQueue == workQueue))
        {
            return false;
        }

        Borrowed();
        record.Home = home;
        record.Workplace = workplace;
        record.WorkQueue = workQueue;
        return true;
    }

    /// <summary>The keeper gave someone a workplace (empty: the nearest free one). Raises Changed so their work is worked out again.</summary>
    public void ChooseWorkplace(ResidentRecord record, string building)
    {
        building ??= "";
        if (record == null || record.WorkplaceChosen == building)
        {
            return;
        }

        Borrowed();
        record.WorkplaceChosen = building;
        Changed?.Invoke();
    }

    /// <summary>The player chose a house for someone (empty: let them choose). Raises Changed so their home is worked out again.</summary>
    public void ChooseHome(ResidentRecord record, string house)
    {
        house ??= "";
        if (record == null || record.HomeChosen == house)
        {
            return;
        }

        Borrowed();
        record.HomeChosen = house;
        Changed?.Invoke();
    }

    private readonly Dictionary<string, List<string>> houseComforts = new Dictionary<string, List<string>>();

    /// <summary>What has been put in each house (HomeLifeSettings › Comforts), by the house's save id.</summary>
    public IReadOnlyDictionary<string, List<string>> HouseComforts => houseComforts;

    /// <summary>The comforts in one house; empty when none.</summary>
    public IReadOnlyList<string> ComfortsIn(string house) =>
        house != null && houseComforts.TryGetValue(house, out List<string> found) ? (IReadOnlyList<string>)found : Array.Empty<string>();

    public bool HasComfort(string house, string comfort) =>
        house != null && houseComforts.TryGetValue(house, out List<string> found) && found.Contains(comfort);

    /// <summary>Puts a comfort in a house (HomeLife's decision). False when it is there already.</summary>
    public bool AddComfort(string house, string comfort)
    {
        if (string.IsNullOrEmpty(house) || string.IsNullOrEmpty(comfort) || HasComfort(house, comfort))
        {
            return false;
        }

        Borrowed();
        RestoreComfort(house, comfort);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Puts a saved comfort back. Used by SaveMapper only.</summary>
    public void RestoreComfort(string house, string comfort)
    {
        if (!houseComforts.TryGetValue(house, out List<string> list))
        {
            houseComforts[house] = list = new List<string>();
        }

        if (!list.Contains(comfort))
        {
            list.Add(comfort);
        }
    }

    /// <summary>Builder-seconds saved up while the player is away on raids: each second times the builders at home then
    /// (HomeLifeSettings › Builders; not one along on the raid, nor one paused). Spent on the scaffolds standing at home when
    /// the player comes back (ResidentBuilders).</summary>
    public float BuilderSeconds { get; private set; }

    public void AddBuilderSeconds(float seconds)
    {
        if (seconds > 0f)
        {
            Borrowed();
            BuilderSeconds += seconds;
        }
    }

    /// <summary>Takes what was saved up, leaving none.</summary>
    public float TakeBuilderSeconds()
    {
        float seconds = BuilderSeconds;
        BuilderSeconds = 0f;
        return seconds;
    }

    /// <summary>Puts saved builder time back. Used by SaveMapper only.</summary>
    public void RestoreBuilderSeconds(float seconds) => BuilderSeconds = Math.Max(0f, seconds);

    /// <summary>The worn footpaths round home, packed (Footpaths): only how they look, kept with the game.</summary>
    public string Footpaths { get; set; } = "";

    /// <summary>Whether this resident has a bed: a house they live in, or before homes are known, a bed shared out in order of arrival.</summary>
    public bool HasBed(ResidentRecord record)
    {
        if (record != null && !string.IsNullOrEmpty(record.Home))
        {
            return true;
        }

        int index = residents.IndexOf(record);
        return !HomesKnown && index >= 0 && index < Beds;
    }

    /// <summary>How far the portal has been improved (SettlementSettings.PortalLevels).</summary>
    public int PortalLevel { get; private set; }

    /// <summary>
    /// What every kind of building's reached upgrades add up to, and the modules counting on every building, as last seen at home, where
    /// raids can't look.
    /// </summary>
    public int UpgradeBonus(Func<BuildingBonus, int> bonus)
    {
        int total = 0;
        foreach (KeyValuePair<BuildingDefinition, int> built in builtTiers)
        {
            for (int level = 2; level <= built.Value; level++)
            {
                BuildingLevel upgrade = built.Key.UpgradeTo(level);
                total += upgrade != null ? bonus(upgrade) : 0;
            }
        }

        foreach (BuildingModuleDefinition module in notedModules)
        {
            total += bonus(module.Bonus);
        }

        return total;
    }

    /// <summary>The Smithy's tier as last seen at home: 0 before there is one. What raids and workers go by, where no building is loaded.</summary>
    public int SmithyTier => BuiltTier(CraftingStationType.Anvil);

    /// <summary>What workers have made since the player last heard about it.</summary>
    [field: NotSaved("only the next message about it; what was made is already in the stash")]
    public Dictionary<IStackDefinition, int> MadeByWorkers { get; } = new Dictionary<IStackDefinition, int>();

    /// <summary>The best tier standing of a kind of building, as last seen at home.</summary>
    public int BuiltTier(BuildingDefinition building) => building != null && builtTiers.TryGetValue(building, out int tier) ? tier : 0;

    /// <summary>How many of <paramref name="building"/> stand at home (as last seen there).</summary>
    public int BuiltCount(BuildingDefinition building) => building != null && builtCounts.TryGetValue(building, out int count) ? count : 0;

    public int BuiltTier(CraftingStationType station)
    {
        int best = 0;
        foreach (KeyValuePair<BuildingDefinition, int> built in builtTiers)
        {
            if (built.Key.Station == station)
            {
                best = UnityEngine.Mathf.Max(best, built.Value);
            }
        }

        return best;
    }

    /// <summary>Scaffolds (paid for) stood at home when it was last seen: builders have work waiting there.</summary>
    [field: NotSaved("what this game sees standing, from the scaffolds at home"), SeenHere]
    public bool ScaffoldsWaiting { get; private set; }

    /// <summary>The hammering those scaffolds still needed when home was last seen (Construction work; 0: not known).</summary>
    [field: NotSaved("what this game sees standing, from the scaffolds at home"), SeenHere]
    public float ScaffoldWorkLeft { get; private set; }

    /// <summary>
    /// Away: the scaffolds still want their builders, as long as the builder-seconds put in since (ResidentBuilders.WorkAway) don't
    /// already cover the work they needed. At home a builder goes back to their bench once the scaffold stands; away, with no end to
    /// the waiting, a scaffold of a few seconds kept the Carpenter from their bench for the whole raid (review, 2026-11-25). Once home's
    /// dawn has come round while the player is away, the walls it mends want them too (WallMending.WorkWaitingAway: the keeper's rule,
    /// ordered as home comes back and given this time first after the scaffolds it was saved for).
    /// </summary>
    public bool ScaffoldsWantHands => HandsWanted(WallMending.WorkWaitingAway(this));

    /// <summary>
    /// ScaffoldsWantHands with <paramref name="dawnWork"/> of the dawn's wall mending waiting besides the scaffolds (for the tests): while
    /// the builder-seconds put in don't cover both. Scaffolds whose work isn't known want hands as before.
    /// </summary>
    public bool HandsWanted(float dawnWork)
    {
        if (ScaffoldsWaiting && ScaffoldWorkLeft <= 0f)
        {
            return true;
        }

        float work = (ScaffoldsWaiting ? ScaffoldWorkLeft : 0f) + Math.Max(0f, dawnWork);
        return work > 0f && BuilderSeconds * HomeLifeSettings.Current.BuilderWorkPerSecond < work;
    }

    private readonly List<RingOrder> rings = new List<RingOrder>();

    /// <summary>Rings drawn in the Keeper's view for the woodcutters to clear (RingWork), oldest first.</summary>
    public IReadOnlyList<RingOrder> Rings => rings;

    public void AddRing(RingOrder ring)
    {
        Borrowed();
        if (ring != null)
        {
            rings.Add(ring);
            Changed?.Invoke();
        }
    }

    public void RemoveRing(RingOrder ring)
    {
        Borrowed();
        if (rings.Remove(ring))
        {
            Changed?.Invoke();
        }
    }

    private readonly List<string> customs = new List<string>();

    /// <summary>The customs the Haven has settled (HavenCustomDefinition ids), in the order chosen.</summary>
    public IReadOnlyList<string> Customs => customs;

    private readonly List<string> oaths = new List<string>();

    /// <summary>The oaths the Haven has sworn (HavenOathDefinition ids), in the order sworn.</summary>
    public IReadOnlyList<string> Oaths => oaths;

    /// <summary>Swears an oath (HavenOaths.Swear checks it may be).</summary>
    public void AddOath(string id)
    {
        Borrowed();
        if (!string.IsNullOrEmpty(id) && !oaths.Contains(id))
        {
            oaths.Add(id);
            Changed?.Invoke();
        }
    }

    /// <summary>Settles a custom (HavenCustoms.Settle checks it may be).</summary>
    public void AddCustom(string id)
    {
        Borrowed();
        if (!string.IsNullOrEmpty(id) && !customs.Contains(id))
        {
            customs.Add(id);
            Changed?.Invoke();
        }
    }

    // ----- Tidings (HavenTidings): what came when, one waiting for its answer, what the night took, what they leave behind -----

    private readonly Dictionary<string, int> tidingDays = new Dictionary<string, int>();
    private readonly List<ItemAmount> takenByNight = new List<ItemAmount>();

    /// <summary>The day each tiding last came (by id): its cooldown, and whether a once-only one has been.</summary>
    public IReadOnlyDictionary<string, int> TidingDays => tidingDays;

    /// <summary>The tiding that asks and waits for the keeper's answer (an id), or null.</summary>
    public string TidingWaiting { get; private set; }

    /// <summary>When the waiting tiding came, in hours since the first dawn (days × 24 + the hour).</summary>
    public float TidingWaitingSince { get; private set; }

    /// <summary>The day the last drawn tiding came (-1: none yet).</summary>
    public int LastTidingDay { get; private set; } = -1;

    /// <summary>Rumours a tiding added to the next raid's briefing, still to be told.</summary>
    public int TidingRumours { get; private set; }

    /// <summary>Everyone's work speed a tiding moves (a share), and the last day it lasts.</summary>
    public float TidingWork { get; private set; }

    public int TidingWorkUntil { get; private set; } = -1;

    /// <summary>The tiding's work share in force today, or 0.</summary>
    public float TidingWorkNow => TidingWorkUntil >= DaysPassed ? TidingWork : 0f;

    /// <summary>Goods the night carried off (Taken by the Night), out there for the next raid's rumour to find.</summary>
    public IReadOnlyList<ItemAmount> TakenByNight => takenByNight;

    /// <summary>A tiding came today (<paramref name="drawn"/>: by the day's draw, not a corruption night's).</summary>
    public void NoteTiding(string id, int day, bool drawn)
    {
        Borrowed();
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        tidingDays[id] = day;
        if (drawn)
        {
            LastTidingDay = Math.Max(LastTidingDay, day);
        }

        Changed?.Invoke();
    }

    /// <summary>A tiding asks and waits (null: nothing waits).</summary>
    public void SetTidingWaiting(string id, float since)
    {
        Borrowed();
        TidingWaiting = string.IsNullOrEmpty(id) ? null : id;
        TidingWaitingSince = since;
        Changed?.Invoke();
    }

    public void AddTidingRumours(int count)
    {
        Borrowed();
        TidingRumours = Math.Max(0, TidingRumours + count);
        Changed?.Invoke();
    }

    /// <summary>The rumours a tiding added, handed to a raid setting out (and so told once).</summary>
    public int TakeTidingRumours()
    {
        int count = TidingRumours;
        if (count > 0)
        {
            Borrowed();
            TidingRumours = 0;
            Changed?.Invoke();
        }

        return count;
    }

    public void SetTidingWork(float share, int untilDay)
    {
        Borrowed();
        TidingWork = share;
        TidingWorkUntil = untilDay;
        Changed?.Invoke();
    }

    /// <summary>Goods carried off by the night, added to what is out there already.</summary>
    public void AddTakenByNight(ItemDefinition item, int amount)
    {
        Borrowed();
        if (item == null || amount <= 0)
        {
            return;
        }

        for (int i = 0; i < takenByNight.Count; i++)
        {
            if (takenByNight[i].Item == item)
            {
                takenByNight[i] = new ItemAmount(item, takenByNight[i].Amount + amount);
                Changed?.Invoke();
                return;
            }
        }

        takenByNight.Add(new ItemAmount(item, amount));
        Changed?.Invoke();
    }

    /// <summary>What the night took, found again (or given up for good): gone from the list.</summary>
    public void ClearTakenByNight()
    {
        if (takenByNight.Count > 0)
        {
            Borrowed();
            takenByNight.Clear();
            Changed?.Invoke();
        }
    }

    private readonly Dictionary<string, int> tidingAnswers = new Dictionary<string, int>();
    private readonly List<(string id, UnityEngine.Vector3 at, int day)> tidingPins = new List<(string, UnityEngine.Vector3, int)>();

    /// <summary>The answer last given to each tiding that asks (by id): its follow-ups read it.</summary>
    public IReadOnlyDictionary<string, int> TidingAnswers => tidingAnswers;

    /// <summary>Where tidings happened of late (the map's pins), the newest last; a dozen at most.</summary>
    public IReadOnlyList<(string id, UnityEngine.Vector3 at, int day)> TidingPins => tidingPins;

    public const int MostTidingPins = 12;

    public void NoteTidingAnswer(string id, int answer)
    {
        Borrowed();
        if (!string.IsNullOrEmpty(id))
        {
            tidingAnswers[id] = answer;
            Changed?.Invoke();
        }
    }

    public void AddTidingPin(string id, UnityEngine.Vector3 at, int day)
    {
        Borrowed();
        tidingPins.Add((id, at, day));
        if (tidingPins.Count > MostTidingPins)
        {
            tidingPins.RemoveAt(0);
        }

        Changed?.Invoke();
    }

    /// <summary>The answers and pins from a save.</summary>
    public void RestoreTidingMarks(IEnumerable<KeyValuePair<string, int>> answers, IEnumerable<(string id, UnityEngine.Vector3 at, int day)> pins)
    {
        tidingAnswers.Clear();
        foreach (KeyValuePair<string, int> pair in answers ?? Array.Empty<KeyValuePair<string, int>>())
        {
            tidingAnswers[pair.Key] = pair.Value;
        }

        tidingPins.Clear();
        foreach ((string id, UnityEngine.Vector3 at, int day) pin in pins ?? Array.Empty<(string, UnityEngine.Vector3, int)>())
        {
            if (tidingPins.Count < MostTidingPins)
            {
                tidingPins.Add(pin);
            }
        }
    }

    /// <summary>The tidings' state from a save.</summary>
    public void RestoreTidings(IEnumerable<KeyValuePair<string, int>> days, string waiting, float waitingSince, int lastDay, int rumours, float work,
        int workUntil, IEnumerable<ItemAmount> taken)
    {
        tidingDays.Clear();
        foreach (KeyValuePair<string, int> pair in days ?? Array.Empty<KeyValuePair<string, int>>())
        {
            if (!string.IsNullOrEmpty(pair.Key))
            {
                tidingDays[pair.Key] = pair.Value;
            }
        }

        TidingWaiting = string.IsNullOrEmpty(waiting) ? null : waiting;
        TidingWaitingSince = waitingSince;
        LastTidingDay = lastDay;
        TidingRumours = Math.Max(0, rumours);
        TidingWork = work;
        TidingWorkUntil = workUntil;
        takenByNight.Clear();
        foreach (ItemAmount amount in taken ?? Array.Empty<ItemAmount>())
        {
            if (amount.Item != null && amount.Amount > 0)
            {
                takenByNight.Add(amount);
            }
        }
    }

    private readonly Dictionary<string, WorkPriority> scaffoldPriorities = new Dictionary<string, WorkPriority>();

    /// <summary>The keeper's priorities for scaffolds, by building save id (WorkRules); Normal ones aren't kept.</summary>
    public IReadOnlyDictionary<string, WorkPriority> ScaffoldPriorities => scaffoldPriorities;

    /// <summary>The keeper's priority for the scaffold with save id <paramref name="building"/>: Normal unless set.</summary>
    public WorkPriority ScaffoldPriority(string building) =>
        building != null && scaffoldPriorities.TryGetValue(building, out WorkPriority priority) ? priority : WorkPriority.Normal;

    public void SetScaffoldPriority(string building, WorkPriority priority)
    {
        Borrowed();
        if (string.IsNullOrEmpty(building))
        {
            return;
        }

        if (priority == WorkPriority.Normal)
        {
            scaffoldPriorities.Remove(building);
        }
        else
        {
            scaffoldPriorities[building] = priority;
        }

        Changed?.Invoke();
    }

    private readonly Dictionary<string, bool> ruleChoices = new Dictionary<string, bool>();

    /// <summary>The keeper's standing rules set on or off (KeeperRules), by rule id; a rule not here stands at its data's default.</summary>
    public IReadOnlyDictionary<string, bool> RuleChoices => ruleChoices;

    /// <summary>Sets the keeper's standing rule <paramref name="rule"/> on or off for the whole Haven (KeeperRules: the "keeper.rule" decision).</summary>
    public void SetRuleChoice(string rule, bool on)
    {
        Borrowed();
        if (string.IsNullOrEmpty(rule))
        {
            return;
        }

        ruleChoices[rule] = on;
        Changed?.Invoke();
    }

    /// <summary>The wishes met before wishes were thanked for are marked, quietly, once (HomeWishes): an older save's content people
    /// don't all thank at once.</summary>
    public bool WishesSeeded { get; private set; }

    public void SeedWishes()
    {
        Borrowed();
        if (!WishesSeeded)
        {
            WishesSeeded = true;
            Changed?.Invoke();
        }
    }

    private readonly List<Vector3> posts = new List<Vector3>();

    /// <summary>Guard posts set in the Keeper's view (GuardPosts), in the order guards take them.</summary>
    public IReadOnlyList<Vector3> Posts => posts;

    public void AddPost(Vector3 at)
    {
        Borrowed();
        posts.Add(at);
        Changed?.Invoke();
    }

    /// <summary>Takes the post at <paramref name="index"/> away (the Keeper's view's Remove, Clear Area); the guards after it move up one.</summary>
    public void RemovePost(int index)
    {
        if (index < 0 || index >= posts.Count)
        {
            return;
        }

        Borrowed();
        posts.RemoveAt(index);
        Changed?.Invoke();
    }

    public void ClearPosts()
    {
        Borrowed();
        if (posts.Count > 0)
        {
            posts.Clear();
            Changed?.Invoke();
        }
    }

    private readonly List<ItemAmount> atThePortal = new List<ItemAmount>();

    /// <summary>What the Haven's own people brought home that the full chests couldn't take while the player was away (a raid's end, a dawn
    /// on a raid, a foray home meanwhile): set down at the portal on coming home (ItemDelivery.SetDownWaiting). Saved.</summary>
    public IReadOnlyList<ItemAmount> AtThePortal => atThePortal;

    public void HoldAtThePortal(ItemDefinition item, int amount)
    {
        if (item == null || amount <= 0)
        {
            return;
        }

        Borrowed();
        int at = atThePortal.FindIndex(held => held.Item == item);
        if (at >= 0)
        {
            atThePortal[at] = new ItemAmount(item, atThePortal[at].Amount + amount);
        }
        else
        {
            atThePortal.Add(new ItemAmount(item, amount));
        }
    }

    /// <summary>Takes what waits at the portal, to be set down.</summary>
    public List<ItemAmount> TakeAtThePortal()
    {
        Borrowed();
        var taken = new List<ItemAmount>(atThePortal);
        atThePortal.Clear();
        return taken;
    }

    private readonly List<ItemStack> piecesAtThePortal = new List<ItemStack>();

    /// <summary>
    /// Whole pieces waiting for the portal as they are (ItemDelivery.ToStores with a stack: the seekers' finds), each with its wear,
    /// inscription, empowering, quality, maker and size. <see cref="AtThePortal"/> keeps only an item and a count, which made a worn,
    /// inscribed Masterwork sword come back new and plain (review of people-v1, 2026-12-10). The player's own goods coming back, so
    /// set down as no new find (ItemDelivery.SetDownWaiting). Saved, in the stash's slot form.
    /// </summary>
    public IReadOnlyList<ItemStack> PiecesAtThePortal => piecesAtThePortal;

    public void HoldPieceAtThePortal(ItemStack piece)
    {
        if (piece.IsEmpty)
        {
            return;
        }

        Borrowed();
        piecesAtThePortal.Add(piece);
    }

    /// <summary>Takes the whole pieces that wait at the portal, to be set down.</summary>
    public List<ItemStack> TakePiecesAtThePortal()
    {
        Borrowed();
        var taken = new List<ItemStack>(piecesAtThePortal);
        piecesAtThePortal.Clear();
        return taken;
    }

    /// <summary>Pieces set down at the portal, or waiting for it, that no line has told of: the rings' logs and stone worked while the
    /// player was away (RingWork.WorkAway). Told once, in one line, as they are set down (ItemDelivery.SetDownWaiting).</summary>
    [field: NotSaved("only the next line about it; the goods themselves wait in AtThePortal, saved (nothing is saved on a raid)")]
    public int UnsaidAtThePortal { get; private set; }

    public void NoteUnsaidAtThePortal(int pieces)
    {
        if (pieces <= 0)
        {
            return;
        }

        Borrowed();
        UnsaidAtThePortal += pieces;
    }

    /// <summary>Takes the count of pieces not yet told of, to tell it.</summary>
    public int TakeUnsaidAtThePortal()
    {
        Borrowed();
        int unsaid = UnsaidAtThePortal;
        UnsaidAtThePortal = 0;
        return unsaid;
    }

    private readonly List<PlantingOrders.Order> plantings = new List<PlantingOrders.Order>();

    /// <summary>Saplings the Keeper asked to have planted and not yet planted (PlantingOrders, saved; who has taken one is not).</summary>
    public IReadOnlyList<PlantingOrders.Order> Plantings => plantings;

    public void AddPlanting(PlantingOrders.Order planting)
    {
        Borrowed();
        plantings.Add(planting);
        Changed?.Invoke();
    }

    /// <summary>Takes away the spots <paramref name="which"/> picks. Returns how many.</summary>
    public int RemovePlantings(Predicate<PlantingOrders.Order> which)
    {
        Borrowed();
        int removed = plantings.RemoveAll(which);
        if (removed > 0)
        {
            Changed?.Invoke();
        }

        return removed;
    }

    private readonly Dictionary<LandPartyKind, string> parties = new Dictionary<LandPartyKind, string>();

    /// <summary>The held land each kind of party goes out to on a raid (LandParties), at most one land a kind.</summary>
    public IReadOnlyDictionary<LandPartyKind, string> Parties => parties;

    /// <summary>The land a party of <paramref name="kind"/> goes out to, or null.</summary>
    public string PartyOn(LandPartyKind kind) => parties.TryGetValue(kind, out string region) ? region : null;

    /// <summary>Sends a party of <paramref name="kind"/> to <paramref name="region"/> on raids from now (null or empty: calls it home).</summary>
    public void SetParty(LandPartyKind kind, string region)
    {
        Borrowed();
        string before = PartyOn(kind);
        if (string.IsNullOrEmpty(region))
        {
            parties.Remove(kind);
        }
        else
        {
            parties[kind] = region;
        }

        if (before != PartyOn(kind))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>The foray under way (Forays), or null: one at a time.</summary>
    public ForayRecord Foray { get; private set; }

    /// <summary>Sends a foray out (or ends it with null): those on it are away (ResidentRecord.IsAway) until it is over.</summary>
    public void SetForay(ForayRecord foray)
    {
        Borrowed();
        Foray = foray;
        foreach (ResidentRecord record in residents)
        {
            record.IsAway = foray != null && record.Resident != null && foray.Members.Contains(record.Resident.Id);
        }

        Changed?.Invoke();
    }

    private readonly Dictionary<string, string> outposts = new Dictionary<string, string>();

    /// <summary>The outposts at the Secure lands (Outposts): each land and its keeper's resident id.</summary>
    public IReadOnlyDictionary<string, string> Outposts => outposts;

    public string OutpostKeeper(string region) => region != null && outposts.TryGetValue(region, out string keeper) ? keeper : null;

    /// <summary>Raises (or hands over) the outpost on <paramref name="region"/>, kept by <paramref name="keeperId"/>; null or empty gives it up.</summary>
    public void SetOutpost(string region, string keeperId)
    {
        if (string.IsNullOrEmpty(region))
        {
            return;
        }

        Borrowed();
        string before = OutpostKeeper(region);
        if (string.IsNullOrEmpty(keeperId))
        {
            outposts.Remove(region);
        }
        else
        {
            outposts[region] = keeperId;
        }

        if (before != OutpostKeeper(region))
        {
            Changed?.Invoke();
        }
    }

    /// <summary>True once every land has been Secure at once (Territory): a safe pocket slot more, kept.</summary>
    public bool RingHeld { get; private set; }

    public void HoldRing()
    {
        if (!RingHeld)
        {
            Borrowed();
            RingHeld = true;
            Changed?.Invoke();
        }
    }

    public void RestoreRing(bool held) => RingHeld = held;

    /// <summary>True once the Haven's wooden walls are braced with Hardwood (WallBracing): every piece of them, now and later, has more
    /// health. Bought once, kept.</summary>
    public bool WallsBraced { get; private set; }

    public void BraceWalls()
    {
        if (!WallsBraced)
        {
            Borrowed();
            WallsBraced = true;
            Changed?.Invoke();
        }
    }

    public void RestoreWallsBraced(bool braced) => WallsBraced = braced;

    /// <summary>True once the Haven's stone walls are mortared with Granite (WallBracing): every piece of them, now and later, has more
    /// health. Bought once, kept.</summary>
    public bool WallsMortared { get; private set; }

    public void MortarWalls()
    {
        if (!WallsMortared)
        {
            Borrowed();
            WallsMortared = true;
            Changed?.Invoke();
        }
    }

    public void RestoreWallsMortared(bool mortared) => WallsMortared = mortared;

    [NotSaved("the plans standing at home, noted again by BuildPlans every few seconds there")]
    private readonly List<BuildingDefinition> plans = new List<BuildingDefinition>();

    /// <summary>Plans laid out at home and not yet paid for (BuildPlans), so a raid can mark what they want (WantedAtHome).</summary>
    public IReadOnlyList<BuildingDefinition> Plans => plans;

    [NotSaved("what is paid for and going up at home, noted again by BuildPlans every few seconds there")]
    private readonly List<string> underWay = new List<string>();

    /// <summary>The levels paid for and not yet finished at home (WantedAtHome.BuildingKey), one for each building: nothing more is
    /// wanted for them.</summary>
    public IReadOnlyList<string> UnderWay => underWay;

    /// <summary>Notes the plans standing at home and the levels <paramref name="paid"/> for there (BuildPlans); not saved, as loading lands
    /// at home where they are noted again.</summary>
    public void NotePlans(IEnumerable<BuildingDefinition> standing, IEnumerable<string> paid = null)
    {
        plans.Clear();
        if (standing != null)
        {
            plans.AddRange(standing);
        }

        underWay.Clear();
        if (paid != null)
        {
            underWay.AddRange(paid);
        }
    }

    /// <summary>Notes whether paid-for scaffolds stand at home (HavenProgress, with NoteBuildings).</summary>
    public void NoteScaffolds(bool waiting, float workLeft = 0f)
    {
        ScaffoldsWaiting = waiting;
        ScaffoldWorkLeft = waiting ? Math.Max(0f, workLeft) : 0f;
    }

    /// <summary>Remembers what stands at home, since a raid can't look. Read again by HavenProgress; not saved, as loading a game lands at home.</summary>
    public void NoteBuildings(IEnumerable<BuildingObject> standing)
    {
        // Seen, not decided: in a friend's Haven (co-op) the copy notes the friend's buildings too, kept through the host's word
        // (TakeOn leaves what is seen alone).
        builtTiers.Clear();
        builtCounts.Clear();
        notedModules.Clear();
        // The modules of the best building of each kind (its highest tier, then the most fitted), as the tiers count the best one only.
        var best = new Dictionary<BuildingDefinition, Construction>();
        int beds = 0;
        foreach (BuildingObject building in standing)
        {
            if (building.Definition == null)
            {
                continue;
            }

            bool upgrades = building.TryGetComponent(out Construction construction);
            NoteBuilt(building.Definition, upgrades ? construction.Level : 1);
            builtCounts[building.Definition] = BuiltCount(building.Definition) + 1;
            beds += building.Definition.Beds + (upgrades ? Mathf.RoundToInt(construction.Sum(level => level.beds)) : 0);
            if (upgrades && construction.Fitted.Count > 0 && (!best.TryGetValue(building.Definition, out Construction other)
                || construction.Level > other.Level || (construction.Level == other.Level && construction.Fitted.Count > other.Fitted.Count)))
            {
                best[building.Definition] = construction;
            }
        }

        Beds = beds;
        foreach (Construction kind in best.Values)
        {
            kind.AddCounting(notedModules);
        }
    }

    public void NoteBuilt(BuildingDefinition building, int tier)
    {
        builtTiers[building] = UnityEngine.Mathf.Max(BuiltTier(building), tier);
    }

    public void NoteMadeByWorker(IStackDefinition made, int amount)
    {
        Borrowed();
        MadeByWorkers.TryGetValue(made, out int known);
        MadeByWorkers[made] = known + amount;
    }
    /// <summary>Purification batches waiting, including the one in progress.</summary>
    public int PurificationQueued { get; private set; }
    /// <summary>Seconds spent on the batch in progress.</summary>
    public float PurificationProgress { get; private set; }
    /// <summary>Every crafting station's queue and output slot.</summary>
    public WorkshopState Workshops { get; } = new WorkshopState();

    /// <summary>Share faster the altar works for its upgrades. Set by the altar; kept here as batches finish during raids.</summary>
    public float PurificationBonus { get; private set; }

    /// <summary>Share more Purified Essence from each batch for the altar's upgrades. Set by the altar, like the speed.</summary>
    public float PurificationYield { get; private set; }

    /// <summary>Raised after anything here changes (but not on every purification tick).</summary>
    public event Action Changed;

    /// <summary>
    /// Becomes a copy of <paramref name="other"/> (a friend's settlement in co-op, freshly read and not used elsewhere),
    /// keeping this object, so everything listening to <see cref="Changed"/> stays subscribed; then raises it. Every field
    /// is copied by reflection so new ones are never missed; <paramref name="other"/> must not be used afterwards.
    /// </summary>
    // ---- Co-op: a guest's settlement is borrowed

    private static readonly HashSet<string> told = new HashSet<string>();

    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ForgetTold() => told.Clear();

    /// <summary>
    /// True while this is the copy of the host's settlement a guest plays in (co-op): it is taken on every couple of seconds
    /// (<see cref="TakeOn"/>), so a change made to it is undone at the host's next word.
    /// </summary>
    public bool IsBorrowed => HavenVisit.IsVisiting && ReferenceEquals(this, GameSession.Here);

    // Called by every change: says loudly, once a change, when it is made to a borrowed copy, so a new leak shows the first
    // time co-op is played (five were found by reading the code, 2026-11-11). Send it home (HavenVisit.ChangeHome), to the
    // host (HavenHelp, Territory.ForHost) or refuse it (HavenVisit.LeftToHost): ARCHITECTURE.md › Beyond quests.
    private void Borrowed([System.Runtime.CompilerServices.CallerMemberName] string change = null)
    {
        if (IsBorrowed && told.Add(change))
        {
            UnityEngine.Debug.LogError($"Co-op: {change} changed the copy of the host's settlement in a guest's game, and the host's next word undoes it. " +
                "Send it to the guest's own Haven (HavenVisit.ChangeHome), to the host (HavenHelp, Territory.ForHost), or refuse it (HavenVisit.LeftToHost).\n" + Environment.StackTrace);
        }
    }

    /// <summary>A resident's record changes (ResidentRecord): says so as <see cref="Borrowed"/> does when the record is one of a guest's
    /// copy of the host's settlement. A record read from a save, or from the host's word before it is taken on, is no one's yet.</summary>
    internal static void RecordChanging(ResidentRecord record, string change)
    {
        if (!HavenVisit.IsVisiting)
        {
            return;
        }

        SettlementState here = GameSession.HereItself;
        if (here.IsBorrowed && here.residents.Contains(record) && told.Add("ResidentRecord." + change))
        {
            UnityEngine.Debug.LogError($"Co-op: a resident's {change} changed on the copy of the host's settlement in a guest's game, and the host's next word undoes it. " +
                "Change the guest's own (GameSession.Home), send it to the host (HavenHelp), or skip it in a friend's Haven (HavenVisit.InHostsHaven).\n" + Environment.StackTrace);
        }
    }

    public void TakeOn(SettlementState other)
    {
        if (other == null || other == this)
        {
            return;
        }

        foreach (System.Reflection.FieldInfo field in typeof(SettlementState).GetFields(
                     System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
        {
            // What this game sees standing ([SeenHere]) is its own, not the host's word: taken on, a guest's copy had no building tiers,
            // beds, scaffolds or fitted modules for the whole visit (meal slots, mentors, raid caches and rumours all read 0).
            if (field.Name != nameof(Changed) && !field.IsDefined(typeof(SeenHereAttribute), false))
            {
                field.SetValue(this, field.GetValue(other));
            }
        }

        Changed?.Invoke();
    }

    public void RepairPortal()
    {
        Borrowed();
        if (!PortalRepaired)
        {
            PortalRepaired = true;
            Changed?.Invoke();
        }
    }

    public void RaiseWardLevel()
    {
        Borrowed();
        WardLevel++;
        Changed?.Invoke();
    }

    public void ImprovePortal()
    {
        Borrowed();
        PortalLevel++;
        Changed?.Invoke();
    }

    /// <summary>Puts back how far the portal was improved. Used by SaveMapper only.</summary>
    public void RestorePortal(int level) => PortalLevel = Math.Max(0, level);

    /// <summary>
    /// Home from a raid: the one place that says what every return does and what only an extraction does (review 2026-11-16: it
    /// was spread over listeners, and a lost raid opened the held quests while the lessons stayed shut). Every return opens a
    /// share of the held quests (a player who keeps dying isn't starved of what the Haven has for them); an extraction also counts
    /// for the breaches, eases the ward's strain, restocks the trade and opens the lessons again (RecordExtraction). The territory
    /// turns at every raid's end on its own (Territory).
    /// </summary>
    public void CameHome(RaidOutcome outcome)
    {
        OpenHeldQuestShare();
        if (outcome == RaidOutcome.Extracted)
        {
            RecordExtraction();
        }
    }

    public void RecordExtraction()
    {
        Borrowed();
        SuccessfulExtractions++;
        WardStrain = Math.Max(0, WardStrain - 1);
        tradeBought.Clear();
        // The traders forget a share of what they were sold: a flooded price comes back (Docs/TradeResearch_2026-11-28.md).
        Trade.AfterRaid(TradeSettings.Current.ForgetPerRaid);
        foreach (ResidentRecord record in residents)
        {
            record.TaughtSinceRaid = false;
        }

        Changed?.Invoke();
    }

    public void SetBreach(BreachStatus status)
    {
        Borrowed();
        if (Breach != status)
        {
            Breach = status;
            Changed?.Invoke();
        }
    }

    /// <summary>The next breach is announced: it waits for the player, and is put off from now.</summary>
    public void WarnOfBreach()
    {
        Borrowed();
        Breach = BreachStatus.Pending;
        BreachPendingSince = SuccessfulExtractions;
        Changed?.Invoke();
    }

    /// <summary>A breach was beaten back: the next comes after this many more successful raids.</summary>
    public void WinBreach(int raidsUntilNext)
    {
        Borrowed();
        Breach = BreachStatus.Won;
        BreachesWon++;
        BreachWeakening = 0f;
        NextBreachAt = SuccessfulExtractions + raidsUntilNext;
        Changed?.Invoke();
    }

    /// <summary>Something was done in a raid to the source of the next breach. Blows add up, to at most <paramref name="most"/>.</summary>
    public void WeakenBreach(float share, float most)
    {
        Borrowed();
        BreachWeakening = Math.Min(most, BreachWeakening + Math.Max(0f, share));
        Changed?.Invoke();
    }

    /// <summary>What a lost breach's band carried off (Plunder), walking the next raid with its leader until it is laid low; null when none.</summary>
    public PlunderRecord Plunder { get; private set; }

    /// <summary>Sets (or, with null, clears) what the band carries.</summary>
    public void SetPlunder(PlunderRecord plunder)
    {
        Borrowed();
        Plunder = plunder != null && plunder.Items.Count > 0 ? plunder : null;
        Changed?.Invoke();
    }

    /// <summary>The ward fell: it stays strained for a while, and the same breach waits to be tried again.</summary>
    public void LoseBreach(int strainRaids)
    {
        Borrowed();
        WardStrain = Math.Max(WardStrain, strainRaids);
        BreachPendingSince = SuccessfulExtractions;
        Changed?.Invoke();
    }

    /// <summary>The resident whose job works at this kind of station, if one does (the first; one station: WorkerAt(id, kind)).</summary>
    public ResidentRecord WorkerAt(CraftingStationType station) => WorkerAt(null, station);

    /// <summary>
    /// Who works at the station <paramref name="stationId"/>: a resident whose job's workplace is of its kind and whose own station it
    /// is (HavenHomes: the one nearest their home), or of its kind before that is known. Null id: anyone of its kind. The one rule for
    /// a station's worker, its speed and its worker's learning: three, they disagreed (two fishers at two docks, and only the first
    /// ever learned; a second Smithy with nobody ran at the first smith's speed). Nobody away on a foray works one (another of the
    /// trade takes it meanwhile): their station ran at their speed while they were gone (the review of 2026-11-22).
    /// </summary>
    public ResidentRecord WorkerAt(string stationId, CraftingStationType station)
    {
        if (station == CraftingStationType.None)
        {
            return null;
        }

        // The best of them at the trade when two hold it at one station (any trade is open now: PeopleSystemReview §2.1).
        ResidentRecord best = null;
        int bestLevel = -1;
        foreach (ResidentRecord record in residents)
        {
            if (!record.IsAway && record.Job != null && record.Job.Workplace != null && record.Job.Workplace.Station == station
                && (stationId == null || string.IsNullOrEmpty(record.WorkQueue) || record.WorkQueue == stationId))
            {
                int level = ResidentTalents.JobLevel(record);
                if (level > bestLevel)
                {
                    best = record;
                    bestLevel = level;
                }
            }
        }

        return best;
    }

    /// <summary>How much faster a station works for the rank of the resident who works there (1 with nobody).</summary>
    public float WorkerSpeed(CraftingStationType station) => WorkerSpeed(null, station);

    /// <summary>The same, for the station <paramref name="stationId"/> and its own worker.</summary>
    public float WorkerSpeed(string stationId, CraftingStationType station)
    {
        ResidentRecord worker = WorkerAt(stationId, station);
        return worker != null ? ResidentTalents.StationSpeed(worker) : 1f;
    }

    public ResidentRecord Find(ResidentDefinition resident)
    {
        // Indexed: asked every frame (station speeds, a scene's cheer), where a lambda allocated each time.
        if (resident == null)
        {
            return null;
        }

        for (int i = 0; i < residents.Count; i++)
        {
            if (residents[i].Resident == resident)
            {
                return residents[i];
            }
        }

        return null;
    }

    /// <summary>True for anyone who lives here, or did and was lost: neither is sought as a new face (the lost have a way back: FindAgain).</summary>
    public bool HasResident(ResidentDefinition resident) => Find(resident) != null || IsFallen(resident);

    /// <summary>Ids of the modules in the Haven's store (one per spare).</summary>
    public IReadOnlyList<string> SpareModules => spareModules;

    /// <summary>How many spares of this module are in store.</summary>
    public int SpareCount(string moduleId) => string.IsNullOrEmpty(moduleId) ? 0 : spareModules.FindAll(id => id == moduleId).Count;

    /// <summary>Puts a module taken off a building into the store.</summary>
    public void AddSpareModule(string moduleId)
    {
        Borrowed();
        if (!string.IsNullOrEmpty(moduleId))
        {
            spareModules.Add(moduleId);
            Changed?.Invoke();
        }
    }

    /// <summary>Takes a spare out of the store to fit it. False when there is none.</summary>
    public bool TakeSpareModule(string moduleId)
    {
        Borrowed();
        if (!spareModules.Remove(moduleId))
        {
            return false;
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>Ids of the bosses beaten. Kept whatever became of the raid it happened in.</summary>
    public IReadOnlyCollection<string> DefeatedBosses => defeatedBosses;

    public bool IsBossDefeated(string id) => id != null && defeatedBosses.Contains(id);

    /// <summary>A boss has fallen. False when it had already been beaten before, so what it gives is given once.</summary>
    public bool MarkBossDefeated(string id)
    {
        Borrowed();
        if (string.IsNullOrEmpty(id) || !defeatedBosses.Add(id))
        {
            return false;
        }

        LastBossBeaten = id;
        LastBossBeatenAt = SuccessfulExtractions;
        Changed?.Invoke();
        return true;
    }

    /// <summary>The boss beaten most recently and how many raids had come home by then, so talk of it fades.</summary>
    public string LastBossBeaten { get; private set; }
    public int LastBossBeatenAt { get; private set; }

    public void RestoreLastBoss(string id, int atExtraction)
    {
        LastBossBeaten = id;
        LastBossBeatenAt = atExtraction;
    }

    /// <summary>Which return home this is (each raid's end, whatever its outcome) and how many held quests have begun since
    /// (QuestManager). Saved, so loading a game doesn't open a fresh share at the same homecoming.</summary>
    public int HeldQuestsHomecoming { get; private set; }
    public int HeldQuestsStarted { get; private set; }

    /// <summary>A raid has ended, extracted or not: the next homecoming's share of held quests opens.</summary>
    public void OpenHeldQuestShare()
    {
        HeldQuestsHomecoming++;
        HeldQuestsStarted = 0;
    }

    public void NoteHeldQuestStarted() => HeldQuestsStarted++;

    public void RestoreHeldQuests(int homecoming, int started)
    {
        HeldQuestsHomecoming = homecoming;
        HeldQuestsStarted = Mathf.Max(0, started);
    }

    /// <summary>Those who went along on a raid and haven't come home.</summary>
    public IReadOnlyList<FallenRecord> Fallen => fallen;

    /// <summary>How residents stand with each other, pair by pair (PeopleStandings). Saved.</summary>
    public StandingsState Standings { get; } = new StandingsState();

    public float StandingOf(string a, string b) => Standings.ValueOf(a, b);

    /// <summary>Sets how two residents stand (PeopleStandings), guarded as every change of the Haven is (co-op: never the host's copy).</summary>
    public void SetStanding(string a, string b, float value)
    {
        Borrowed();
        Standings.Set(a, b, value);
    }

    /// <summary>Who a raid's rumour can lead to next: the one lost longest ago who can walk a raid at all. Null with nobody to find.</summary>
    public FallenRecord LostToFind => fallen.Find(record => record.Resident != null && record.Resident.RaidCompanion != null);

    public bool IsFallen(ResidentDefinition resident) => resident != null && fallen.Exists(record => record.Resident == resident);

    /// <summary>The player's animals lost on raids, and those on their way home (LostBeast). Saved.</summary>
    public IReadOnlyList<LostBeast> LostBeasts => lostBeasts;

    /// <summary>The animal of this kind lost longest ago, not already on its way home; null with none.</summary>
    public LostBeast LostBeastOf(BeastKind kind)
    {
        LostBeast longest = null;
        foreach (LostBeast beast in lostBeasts)
        {
            if (beast.kind == kind && !beast.comingHome && (longest == null || beast.lostAt < longest.lostAt))
            {
                longest = beast;
            }
        }

        return longest;
    }

    /// <summary>An animal of the player's is lost on a raid (or, coming home, finds its own way).</summary>
    public void AddLostBeast(LostBeast beast)
    {
        Borrowed();
        if (beast != null && !lostBeasts.Contains(beast))
        {
            lostBeasts.Add(beast);
        }
    }

    /// <summary>A lost animal is home again (FoundBeasts.ArriveHome).</summary>
    public void RemoveLostBeast(LostBeast beast)
    {
        Borrowed();
        lostBeasts.Remove(beast);
    }

    /// <summary>The Haven's hound (owned false: none, or lost on a raid: then it is on the ledger). Saved.</summary>
    public HoundRecord Hound => hound;

    /// <summary>True while the Haven has a hound, at home or lost out there: no den is sought for another.</summary>
    public bool HasHound => hound.owned || lostBeasts.Exists(beast => beast.kind == BeastKind.Hound);

    /// <summary>The Haven's hound is this (a pup brought home, one found again), or none (null: lost).</summary>
    public void SetHound(HoundRecord record)
    {
        Borrowed();
        hound = record != null ? record.Copy() : new HoundRecord();
    }

    /// <summary>The hound as a save had it (an older save: none).</summary>
    public void RestoreHound(HoundRecord saved) => hound = saved != null ? saved.Copy() : new HoundRecord();

    /// <summary>The lost animals as a save had them.</summary>
    public void RestoreLostBeasts(IEnumerable<LostBeast> saved)
    {
        lostBeasts.Clear();
        foreach (LostBeast beast in saved)
        {
            if (beast != null && !string.IsNullOrEmpty(beast.prefabId))
            {
                lostBeasts.Add(beast.Copy());
            }
        }
    }

    /// <summary>
    /// Jobs left by those who were lost. Anyone can take one (GDD §7: a casualty mustn't block crafting for good), so no job a
    /// resident could hold is ever out of reach because the only one who could hold it is gone.
    /// </summary>
    public IReadOnlyList<JobDefinition> VacantJobs => vacantJobs;

    /// <summary>
    /// The jobs someone could take: their own, and any left vacant. Not one whose workplace a quest not yet begun introduces
    /// (BuildingGate): Yrsa was offered the Fisher's work long before Gunnar's line taught the Dock she would work at (the review
    /// of 2026-11-21). A job already held stays held.
    /// </summary>
    public List<JobDefinition> JobsOpenTo(ResidentDefinition resident)
    {
        var jobs = new List<JobDefinition>();
        if (resident != null)
        {
            foreach (JobDefinition job in resident.Jobs)
            {
                if (job != null && !jobs.Contains(job) && WorkplaceMayBeLearned(job, resident))
                {
                    jobs.Add(job);
                }
            }
        }

        foreach (JobDefinition job in vacantJobs)
        {
            if (job != null && !jobs.Contains(job) && WorkplaceMayBeLearned(job, resident))
            {
                jobs.Add(job);
            }
        }

        // Any trade known in the Haven (Docs/PeopleSystemReview_2026-11-23.md §2.1, the user's go-ahead): someone whose written trade it
        // is has come home (or is lost), so its rescue is still what brings it; open to anyone while it has room (OpenTo).
        foreach (JobDefinition job in KnownJobs())
        {
            if (!jobs.Contains(job) && WorkplaceMayBeLearned(job, resident) && (HasRoom(job, resident) || (resident != null && Find(resident)?.Job == job)))
            {
                jobs.Add(job);
            }
        }

        return jobs;
    }

    /// <summary>
    /// True when <paramref name="record"/> holding <paramref name="job"/> fills it for a story that names nobody: it is their own trade, or
    /// nobody living here has it as theirs (its own are lost: GDD §15.3, no single person locks the game). Opened trades (§2.1) let anyone
    /// hold any job, and "give Bjarne the Smith's work" mustn't be done by Tor holding it.
    /// </summary>
    public bool FillsTrade(ResidentRecord record, JobDefinition job)
    {
        if (record?.Resident == null || job == null)
        {
            return false;
        }

        if (Array.IndexOf(record.Resident.Jobs, job) >= 0)
        {
            return true;
        }

        foreach (ResidentRecord other in residents)
        {
            if (other.Resident != null && Array.IndexOf(other.Resident.Jobs, job) >= 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The trades known in the Haven: every written job of someone who lives here or is lost.</summary>
    public List<JobDefinition> KnownJobs()
    {
        var known = new List<JobDefinition>();
        void Add(ResidentDefinition who)
        {
            if (who == null)
            {
                return;
            }

            foreach (JobDefinition job in who.Jobs)
            {
                if (job != null && !known.Contains(job))
                {
                    known.Add(job);
                }
            }
        }

        foreach (ResidentRecord record in residents)
        {
            Add(record.Resident);
        }

        foreach (FallenRecord lost in fallen)
        {
            Add(lost.Resident);
        }

        return known;
    }

    /// <summary>
    /// True when <paramref name="job"/> has room for <paramref name="resident"/> (not their written trade): as many as there are of its
    /// workplace standing (one before any stands), one for a job without a workplace (the Tracker: its bonus counts once).
    /// </summary>
    public bool HasRoom(JobDefinition job, ResidentDefinition resident)
    {
        int holders = 0;
        foreach (ResidentRecord record in residents)
        {
            if (record.Job == job && record.Resident != resident)
            {
                holders++;
            }
        }

        int room = job.Workplace != null ? Math.Max(1, BuiltCount(job.Workplace)) : 1;
        return holders < room;
    }

    private bool WorkplaceMayBeLearned(JobDefinition job, ResidentDefinition resident) =>
        job.Workplace == null || BuildingGate.MayLearn(job.Workplace) || (resident != null && Find(resident)?.Job == job);

    /// <summary>They came home from a raid with the player: the bond grows, and it leaves them something to say. True when they rose in rank.</summary>
    public bool RecordRaidAlong(ResidentDefinition resident, IReadOnlyList<CompanionBondRank> ranks, bool extracted, int bossesBeaten, int timesHelpedUp, float secondsLeft, int kills, int memoryReturnsEvery = 0)
    {
        Borrowed();
        ResidentRecord record = Find(resident);
        if (record == null)
        {
            return false;
        }

        record.RaidsAlong++;
        record.KillsAlong += kills;
        record.TimesHelpedUp += timesHelpedUp;
        // A raid along is the bond's biggest step (PeopleBond: lessons, asks, gifts and more grow it too); its rank owes a passion pick.
        bool rose = PeopleBond.Grow(record, PeopleSettings.Current.BondRaid, "raid along");
        CompanionMemory biggest = CompanionBond.Remember(extracted, bossesBeaten, timesHelpedUp, rose, secondsLeft, kills);
        // A rank reached owes its own line, said first at the next talk (PeopleBond.TakeRankLine), so the raid keeps the next thing worth
        // saying for the talk after it. With Rank Line Each Rank off, the rank is the raid's memory, as before.
        record.Memory = rose && PeopleSettings.Current.RankLineEachRank
            ? CompanionBond.Remember(extracted, bossesBeaten, timesHelpedUp, false, secondsLeft, kills)
            : biggest;
        Keep(record, biggest);
        // One at a time, and not over one they haven't had the chance to say.
        if (record.ComingBack == CompanionMemory.None && CompanionBond.MemoryComesBack(record.RaidsAlong, memoryReturnsEvery, record.Forgotten.Count))
        {
            record.ComingBack = record.Forgotten[0];
            record.Forgotten.RemoveAt(0);
            record.AllCameBack = record.Forgotten.Count == 0;
            Keep(record, record.ComingBack);
        }

        return rose;
    }

    private static void Keep(ResidentRecord record, CompanionMemory memory)
    {
        if (memory != CompanionMemory.None && !record.Remembers.Contains(memory))
        {
            record.Remembers.Add(memory);
        }
    }

    /// <summary>Someone went along on a raid and the forest has them. They can be found again, on a later raid, with all of it gone.</summary>
    public void LoseResident(ResidentDefinition resident, string where)
    {
        Borrowed();
        ResidentRecord record = Find(resident);
        if (record == null)
        {
            return;
        }

        residents.Remove(record);
        fallen.Add(new FallenRecord(resident, where, SuccessfulExtractions, record.RaidsAlong, CompanionBond.WhatIsForgotten(record.Remembers, record.Forgotten),
            record.Home, record.Talents) { KitWeapon = record.KitWeapon, KitBody = record.KitBody, Marks = new List<string>(record.Marks), Deeds = new Dictionary<string, int>(record.Deeds) });
        if (record.Job != null && !vacantJobs.Contains(record.Job) && !IsHeld(record.Job))
        {
            vacantJobs.Add(record.Job);
        }

        // Their friends miss them (PeopleStandings).
        PeopleStandings.Lost(this, resident);
        Changed?.Invoke();
    }

    /// <summary>
    /// Someone lost has been brought out of a raid. They live here again as a stranger: no bond, no job, none of what they knew, which raids
    /// together bring back. False unless they were lost.
    /// </summary>
    public bool FindAgain(ResidentDefinition resident)
    {
        Borrowed();
        FallenRecord lost = fallen.Find(record => record.Resident == resident);
        if (resident == null || lost == null)
        {
            return false;
        }

        fallen.Remove(lost);
        var found = new ResidentRecord(resident) { IsStranger = true };
        found.Forgotten.AddRange(lost.Forgotten);
        // Who they are came back with them; only the player is forgotten.
        found.Talents.CopyFrom(lost.Talents);
        ResidentTalents.Seed(found.Talents, resident);
        // Their house waited for them (HavenHomes kept their bed): it is theirs again; so did the kit they carried, and the marks the
        // raids had left; the forest leaves its own (ResidentMarks).
        found.Home = lost.Home;
        found.KitWeapon = lost.KitWeapon;
        found.KitBody = lost.KitBody;
        foreach (string mark in lost.Marks)
        {
            found.AddMark(mark);
        }

        foreach (KeyValuePair<string, int> deed in lost.Deeds)
        {
            // Being Oathbound was told for the rank they had; found again they climb back to it, and are told again when they reach it.
            if (deed.Key != CompanionCallings.ToldDeed)
            {
                found.AddDeed(deed.Key, deed.Value);
            }
        }

        residents.Add(found);
        ResidentMarks.FoundAgain(found);
        PeopleStandings.Found(this, resident);
        // A written friend or friction who came home while they were lost: set now (pairs already standing are kept).
        PeopleStandings.Welcome(this, found);
        // Their friends' bond with the player who brought them home.
        PeopleBond.FriendBroughtHome(this, resident);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Puts someone lost back on the list when loading a save.</summary>
    public FallenRecord RestoreFallen(ResidentDefinition resident, string where, int atExtraction, int raidsAlong = 0, IEnumerable<CompanionMemory> forgotten = null,
        string home = null, TalentSheet talents = null)
    {
        if (resident == null || IsFallen(resident))
        {
            return null;
        }

        var lost = new FallenRecord(resident, where, atExtraction, raidsAlong, forgotten, home, talents);
        ResidentTalents.Seed(lost.Talents, resident);
        fallen.Add(lost);
        return lost;
    }

    public void RestoreVacantJob(JobDefinition job)
    {
        if (job != null && !vacantJobs.Contains(job))
        {
            vacantJobs.Add(job);
        }
    }

    /// <summary>The loss still spoken of, for a resident to mention, or null when it has been long enough.</summary>
    public FallenRecord RecentLoss(int raidsItLasts)
    {
        if (fallen.Count == 0)
        {
            return null;
        }

        FallenRecord last = fallen[fallen.Count - 1];
        return SuccessfulExtractions - last.AtExtraction <= raidsItLasts ? last : null;
    }

    private bool IsHeld(JobDefinition job) => residents.Exists(record => record.Job == job);

    /// <summary>Moves someone into Safe Haven. Returns false when they already live here.</summary>
    public bool AddResident(ResidentDefinition resident, JobDefinition job = null)
    {
        Borrowed();
        if (resident == null || HasResident(resident))
        {
            return false;
        }

        var record = new ResidentRecord(resident, job);
        ResidentTalents.Seed(record.Talents, resident);
        residents.Add(record);
        // Their written friend and friction, once both live here (PeopleStandings).
        PeopleStandings.Welcome(this, record);
        Changed?.Invoke();
        return true;
    }

    public void AssignJob(ResidentDefinition resident, JobDefinition job)
    {
        Borrowed();
        ResidentRecord record = Find(resident);
        if (record != null && record.Job != job)
        {
            JobDefinition before = record.Job;
            record.Job = job;
            // A workplace chosen was for the job they had.
            record.WorkplaceChosen = "";
            vacantJobs.Remove(job);
            // A vacant job they took and now leave goes back to waiting for someone: a lost person's trade that nobody living here has as theirs
            // (any known trade is open to anyone now, so a job not in their list needn't have been vacant).
            if (before != null && System.Array.IndexOf(resident.Jobs, before) < 0 && !IsHeld(before) && !vacantJobs.Contains(before)
                && fallen.Exists(lost => lost.Resident != null && System.Array.IndexOf(lost.Resident.Jobs, before) >= 0)
                && !residents.Exists(other => other.Resident != null && System.Array.IndexOf(other.Resident.Jobs, before) >= 0))
            {
                vacantJobs.Add(before);
            }

            Changed?.Invoke();
        }
    }

    /// <summary>What everyone's jobs add up to for one bonus (JobDefinition): the Tracker's rumours, say.</summary>
    public int JobBonus(Func<JobDefinition, int> bonus)
    {
        // Each job once, however many hold it (two smiths at two smithies don't halve repairs twice).
        int total = 0;
        for (int i = 0; i < residents.Count; i++)
        {
            JobDefinition job = residents[i].Job;
            total += job != null && FirstHolder(i, job) ? bonus(job) : 0;
        }

        return total;
    }

    private bool FirstHolder(int index, JobDefinition job)
    {
        for (int i = 0; i < index; i++)
        {
            if (residents[i].Job == job)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What everyone's jobs add up to for one bonus, as a share or an amount.</summary>
    public float JobBonus(Func<JobDefinition, float> bonus)
    {
        // Each job once, however many hold it.
        float total = 0f;
        for (int i = 0; i < residents.Count; i++)
        {
            JobDefinition job = residents[i].Job;
            total += job != null && FirstHolder(i, job) ? bonus(job) : 0f;
        }

        return total;
    }

    /// <summary>True when some resident holds the job and is at work now (ResidentsOut.AtWork: not paused, away, out or along).</summary>
    public bool HasWorker(JobDefinition job)
    {
        if (job == null)
        {
            return false;
        }

        ResidentDefinition along = ResidentsOut.Along;
        return residents.Exists(record => record.Job == job && ResidentsOut.AtWork(this, record, along));
    }

    /// <summary>Adds batches to the purification queue. Returns how many were added.</summary>
    public int QueuePurification(int batches, int maxQueued)
    {
        int added = Math.Max(0, Math.Min(batches, maxQueued - PurificationQueued));
        if (added > 0)
        {
            PurificationQueued += added;
            Changed?.Invoke();
        }

        return added;
    }

    public void SetPurificationBonus(float bonus)
    {
        Borrowed();
        PurificationBonus = Math.Max(0f, bonus);
    }

    public void SetPurificationYield(float share)
    {
        Borrowed();
        PurificationYield = Math.Max(0f, share);
    }

    /// <summary>What a number of finished batches come to with the altar's yield. A fraction waits for the next batch.</summary>
    public int PurifiedFrom(int made)
    {
        float exact = made * (1f + PurificationYield) + purifiedRemainder;
        int whole = Mathf.FloorToInt(exact);
        purifiedRemainder = exact - whole;
        return whole;
    }

    // ----- The Trading Post: what the caravan has left. It comes round again after each raid survived. -----

    public int BoughtSinceLastRaid(string offer) => tradeBought.TryGetValue(offer, out int bought) ? bought : 0;

    public void NoteBought(string offer)
    {
        Borrowed();
        tradeBought[offer] = BoughtSinceLastRaid(offer) + 1;
        Changed?.Invoke();
    }

    public IEnumerable<KeyValuePair<string, int>> TradeBought => tradeBought;

    /// <summary>Puts back what was bought. Used by SaveMapper only.</summary>
    public void RestoreBought(string offer, int count) => tradeBought[offer] = count;

    /// <summary>Advances the batch in progress. Returns how many batches finished.</summary>
    public int TickPurification(float seconds, float secondsPerBatch)
    {
        if (PurificationQueued <= 0 || seconds <= 0f || secondsPerBatch <= 0f)
        {
            return 0;
        }

        PurificationProgress += seconds;
        int finished = 0;
        while (PurificationQueued > 0 && PurificationProgress >= secondsPerBatch)
        {
            PurificationProgress -= secondsPerBatch;
            PurificationQueued--;
            finished++;
        }

        if (PurificationQueued == 0)
        {
            PurificationProgress = 0f;
        }

        if (finished > 0)
        {
            Changed?.Invoke();
        }

        return finished;
    }

    /// <summary>Records a Haven rank reached; lower ranks than the best so far are ignored.</summary>
    public bool ReachHavenRank(int rank)
    {
        Borrowed();
        if (rank <= HavenRank)
        {
            return false;
        }

        HavenRank = rank;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Puts back saved breach history. Used by SaveMapper only. A save from before there were several knows only of the first.</summary>
    public void RestoreBreaches(int won, int nextAt, int pendingSince, int strain, float weakening = 0f)
    {
        BreachWeakening = Math.Max(0f, weakening);
        BreachesWon = Math.Max(won, Breach == BreachStatus.Won ? 1 : 0);
        NextBreachAt = Math.Max(0, nextAt);
        BreachPendingSince = Math.Max(0, pendingSince);
        WardStrain = Math.Max(0, strain);
    }

    /// <summary>Puts back saved state. Used by SaveMapper only.</summary>
    public void Restore(bool portalRepaired, int wardLevel, int extractions, BreachStatus breach, int queued, float progress, float bonus = 0f)
    {
        PurificationBonus = Math.Max(0f, bonus);
        PortalRepaired = portalRepaired;
        WardLevel = Math.Max(0, wardLevel);
        SuccessfulExtractions = Math.Max(0, extractions);
        Breach = breach;
        PurificationQueued = Math.Max(0, queued);
        PurificationProgress = Math.Max(0f, progress);
    }
}
