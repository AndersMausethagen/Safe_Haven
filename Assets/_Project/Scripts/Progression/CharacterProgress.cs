using System;
using System.Collections.Generic;

/// <summary>
/// The player's permanent growth: experience in each skill (woodcutting, melee...; levels and bonuses follow from it,
/// see LevelingSettings), the perk chosen at each skill milestone, unspent Insight (experience from quests, raids and
/// discoveries, put into a skill of the player's choice), the ranks spells have been deepened to at the altar (GDD §16.4),
/// the items crafted at least once (for first-craft Insight), the experience stones already touched, the journal's
/// record and the character's Lost (LostOneRoster). Lives in GameSession (it belongs to the game, not to the player object, so it survives every scene change) and
/// is saved by SaveMapper. Plain C#, so the rules are testable; the numbers come from LevelingSettings.
/// </summary>
public sealed class CharacterProgress
{
    private readonly Dictionary<string, int> experience = new Dictionary<string, int>();
    private readonly HashSet<string> perks = new HashSet<string>();
    private readonly Dictionary<string, int> skillRanks = new Dictionary<string, int>();
    private readonly HashSet<string> crafted = new HashSet<string>();
    // Recipes the player has looked at (a station's list, "New" until then: the UX pass of 2026-11-28), and whether the list is kept yet:
    // a save from before it marks what was known then as seen, so only what is learned after is new.
    private readonly HashSet<string> seenRecipes = new HashSet<string>();
    private bool seenRecipesKept;
    private readonly HashSet<string> stones = new HashSet<string>();
    // An ability's altar choices (SkillOption), by "skill id#rank" -> option id; and how often each ability has been cast.
    private readonly Dictionary<string, string> skillChoices = new Dictionary<string, string>();
    private readonly Dictionary<string, int> skillUses = new Dictionary<string, int>();
    // What the player is gathering for (WantedAtHome): "building:<id>:<tier>", at most WantedAtHome.MostTracked, oldest first.
    private readonly List<string> tracked = new List<string>();
    // What the last raid set out with (PackForRaid): item id to how many.
    private readonly Dictionary<string, int> setOut = new Dictionary<string, int>();
    // The kits saved on the planner's "Your kit" page (Loadouts), by place; null where none is saved.
    private readonly SavedLoadout[] loadouts = new SavedLoadout[Loadouts.Count];
    // Creatures met, by id, with how many the player's side has slain: the journal's record.
    private readonly Dictionary<string, int> creatures = new Dictionary<string, int>();

    private readonly Dictionary<string, int> plainRuns = new Dictionary<string, int>();
    private readonly HashSet<string> techniquesSeen = new HashSet<string>();

    /// <summary>Techniques that have come into play at least once (each is announced the first time).</summary>
    public IEnumerable<string> TechniquesSeen => techniquesSeen;

    /// <summary>True the first time a technique comes into play in this game.</summary>
    public bool MarkTechniqueSeen(PerkTechnique technique) => techniquesSeen.Add(technique.ToString());

    public void RestoreTechniquesSeen(IEnumerable<string> seen)
    {
        techniquesSeen.Clear();
        if (seen != null)
        {
            techniquesSeen.UnionWith(seen);
        }
    }

    // Art runes attuned, by the kind of weapon they fit (WeaponSignature name -> rune item id).
    private readonly Dictionary<string, string> attunedRunes = new Dictionary<string, string>();

    /// <summary>Art runes attuned, as "Kind=itemId" (the save's form).</summary>
    public IEnumerable<string> AttunedRunes
    {
        get
        {
            foreach (KeyValuePair<string, string> rune in attunedRunes)
            {
                yield return rune.Key + "=" + rune.Value;
            }
        }
    }

    /// <summary>The rune attuned for this kind of weapon, by item id, or null.</summary>
    public string RuneIdFor(WeaponSignature kind) => attunedRunes.TryGetValue(kind.ToString(), out string id) ? id : null;

    /// <summary>Attunes the kind of weapon to the rune; true when that changed anything.</summary>
    public bool AttuneRune(WeaponSignature kind, string itemId)
    {
        if (kind == WeaponSignature.None || string.IsNullOrEmpty(itemId) || RuneIdFor(kind) == itemId)
        {
            return false;
        }

        attunedRunes[kind.ToString()] = itemId;
        return true;
    }

    public void RestoreAttunedRunes(IEnumerable<string> saved)
    {
        attunedRunes.Clear();
        if (saved == null)
        {
            return;
        }

        foreach (string entry in saved)
        {
            int at = entry != null ? entry.IndexOf('=') : -1;
            if (at > 0 && at < entry.Length - 1)
            {
                attunedRunes[entry.Substring(0, at)] = entry.Substring(at + 1);
            }
        }
    }

    // Enchantments learned from inscriptions, by id (Docs/EnchantingResearch.md #2). Those Known From Start need no entry.
    private readonly HashSet<string> enchantments = new HashSet<string>();

    /// <summary>Enchantments learned, by id (the save's form). Those known from the start aren't listed.</summary>
    public IEnumerable<string> LearnedEnchantments => enchantments;

    /// <summary>True when this character can carve the enchantment: known from the start, or learned.</summary>
    public bool Knows(EnchantmentDefinition enchantment) =>
        enchantment != null && (enchantment.KnownFromStart || enchantments.Contains(enchantment.Id));

    /// <summary>Learns an enchantment for good; true when it was new.</summary>
    public bool Learn(EnchantmentDefinition enchantment)
    {
        if (enchantment == null || Knows(enchantment) || !enchantments.Add(enchantment.Id))
        {
            return false;
        }

        Changed?.Invoke();
        return true;
    }

    public void RestoreEnchantments(IEnumerable<string> saved)
    {
        enchantments.Clear();
        if (saved != null)
        {
            enchantments.UnionWith(saved);
        }
    }

    private readonly HashSet<string> raidsVisited = new HashSet<string>();

    /// <summary>Raids this character has entered at least once, by raid id (a first visit plays the raid's cinematic).</summary>
    public IEnumerable<string> RaidsVisited => raidsVisited;

    public bool HasVisitedRaid(string raidId) => !string.IsNullOrEmpty(raidId) && raidsVisited.Contains(raidId);

    /// <summary>True the first time this character enters the raid.</summary>
    public bool MarkRaidVisited(string raidId) => !string.IsNullOrEmpty(raidId) && raidsVisited.Add(raidId);

    public void RestoreRaidsVisited(IEnumerable<string> visited)
    {
        raidsVisited.Clear();
        if (visited != null)
        {
            raidsVisited.UnionWith(visited);
        }
    }

    private readonly HashSet<string> encounterGates = new HashSet<string>();
    // Each boss encounter's boss this character has brought down, by raid id: when, and the in-game hours since (EncounterKill).
    private readonly Dictionary<string, EncounterKill> encounterKills = new Dictionary<string, EncounterKill>();

    /// <summary>
    /// The most in-game hours a kill is counted back to (about eleven years of days): every wait is long over by then. Also what a kill
    /// that can't be timed is given (a save's real-time stamp ahead of the clock): it holds nothing shut.
    /// </summary>
    public const float KillLongAgo = 100000f;

    /// <summary>
    /// A boss encounter's boss brought down: when (UTC, the record) and the in-game hours since, counted as the day's own clock counts time
    /// away (DayNightCycle.HoursAwaySince: game time, still while paused, at the day's pace) from Stamp in Run on. A rematch waits on these
    /// hours (the user, 2026-12-10: "24 game hours"), so it is the same wherever the player is: at home, on a raid, in a friend's Haven.
    /// </summary>
    private sealed class EncounterKill
    {
        public DateTime At;
        public float HoursThen;
        public string Run;
        public double Stamp;

        public float HoursSince => Math.Min(KillLongAgo, HoursThen + DayNightCycle.HoursAwaySince(Run, Stamp));

        /// <summary>Counts on from now, in this run of the game, from <paramref name="hoursSince"/>.</summary>
        public void Restart(float hoursSince)
        {
            HoursThen = float.IsNaN(hoursSince) ? KillLongAgo : Math.Max(0f, Math.Min(KillLongAgo, hoursSince));
            Run = DayNightCycle.Run;
            Stamp = DayNightCycle.AwayStamp;
        }
    }

    /// <summary>Boss encounters (by raid id) whose gate this character has reached: later tries start at its rest stone.</summary>
    public IEnumerable<string> EncounterGates => encounterGates;

    /// <summary>Each boss encounter (by raid id) whose boss this character has brought down: when (UTC) and the in-game hours since.</summary>
    public IEnumerable<(string raid, DateTime at, float hoursSince)> EncounterKills
    {
        get
        {
            foreach (KeyValuePair<string, EncounterKill> kill in encounterKills)
            {
                yield return (kill.Key, kill.Value.At, kill.Value.HoursSince);
            }
        }
    }

    public bool HasReachedGate(string raidId) => !string.IsNullOrEmpty(raidId) && encounterGates.Contains(raidId);

    /// <summary>True the first time this character reaches the encounter's gate.</summary>
    public bool MarkGateReached(string raidId) => !string.IsNullOrEmpty(raidId) && encounterGates.Add(raidId);

    /// <summary>When (UTC) this character last brought down the encounter's boss, or null: the record. Rematches wait on
    /// <see cref="HoursSinceKill"/>.</summary>
    public DateTime? LastKill(string raidId) =>
        !string.IsNullOrEmpty(raidId) && encounterKills.TryGetValue(raidId, out EncounterKill kill) ? kill.At : (DateTime?)null;

    /// <summary>In-game hours since this character last brought down the encounter's boss (a rematch waits on them), or null before any.</summary>
    public float? HoursSinceKill(string raidId) =>
        !string.IsNullOrEmpty(raidId) && encounterKills.TryGetValue(raidId, out EncounterKill kill) ? kill.HoursSince : (float?)null;

    /// <summary>How many different bosses this character has beaten (their encounters won).</summary>
    public int BossesBeaten => encounterKills.Count;

    /// <summary>The encounter's boss is down, at <paramref name="utc"/>: its in-game hours begin at 0 now.</summary>
    public void RecordKill(string raidId, DateTime utc)
    {
        if (!string.IsNullOrEmpty(raidId))
        {
            var kill = new EncounterKill { At = utc };
            kill.Restart(0f);
            encounterKills[raidId] = kill;
        }
    }

    public void RestoreEncounters(IEnumerable<string> gates, IEnumerable<(string raid, DateTime at, float hoursSince)> kills)
    {
        encounterGates.Clear();
        encounterKills.Clear();
        if (gates != null)
        {
            encounterGates.UnionWith(gates);
        }

        if (kills != null)
        {
            foreach ((string raid, DateTime at, float hoursSince) in kills)
            {
                if (!string.IsNullOrEmpty(raid))
                {
                    var kill = new EncounterKill { At = at };
                    kill.Restart(hoursSince);
                    encounterKills[raid] = kill;
                }
            }
        }
    }

    /// <summary>
    /// Counts each kill's in-game hours on from now in this run, keeping those so far: on loading a game, whose world is new (so is
    /// DayNightCycle.Run), or they would never count on and a rematch would wait for ever (GameSession.LoadGame, as the fall's grace).
    /// </summary>
    public void RestartKillClocks()
    {
        foreach (EncounterKill kill in encounterKills.Values)
        {
            kill.Restart(kill.HoursSince);
        }
    }

    /// <summary>Counts up whenever the choice of perks changes, so what they teach is worked out again (Techniques).</summary>
    [field: NotSaved("a change counter for windows that redraw on it")]
    public int PerkVersion { get; private set; }

    /// <summary>Plain pieces made in a row, by kind ("weapons", "armour"), for Sure Hand.</summary>
    public IReadOnlyDictionary<string, int> PlainRuns => plainRuns;

    public int PlainRunOf(string kind) => plainRuns.TryGetValue(kind, out int run) ? run : 0;

    /// <summary>Notes a piece made: a plain one lengthens the run, a better one ends it.</summary>
    public void NoteMade(string kind, bool plain) => plainRuns[kind] = plain ? PlainRunOf(kind) + 1 : 0;

    public void RestorePlainRuns(IEnumerable<KeyValuePair<string, int>> saved) => Fill(plainRuns, saved);

    /// <summary>Experience not yet put into a skill.</summary>
    public int Insight { get; private set; }

    /// <summary>Raised after anything changes: experience, a level, a perk, Insight.</summary>
    public event Action Changed;

    /// <summary>Raised with the skill and its new level each time one is reached.</summary>
    public event Action<ProficiencyDefinition, int> LeveledUp;

    /// <summary>Total experience by skill id.</summary>
    public IReadOnlyDictionary<string, int> Experience => experience;
    public IEnumerable<string> Perks => perks;
    public int PerkCount => perks.Count;

    /// <summary>Perks the player chose: every one held but a given rank's (Sneaking 10's Mistborn), which is no choice.</summary>
    public int ChosenPerkCount(LevelingSettings settings)
    {
        int count = 0;
        foreach (string id in perks)
        {
            ProficiencyDefinition skill = null;
            PerkDefinition perk = settings != null ? settings.FindPerk(id, out skill) : null;
            // A perk the game no longer has (an old save's Soft Hands, gone with the 2026-12-01 redesign) is nothing to reset.
            if (settings != null && perk == null)
            {
                continue;
            }

            if (perk == null || skill == null || !skill.TryFindMilestone(perk, out ProficiencyDefinition.Milestone milestone) || !IsGiven(milestone))
            {
                count++;
            }
        }

        return count;
    }
    public IReadOnlyDictionary<string, int> SkillRanks => skillRanks;
    public IEnumerable<string> CraftedItems => crafted;
    public IEnumerable<string> UsedStones => stones;

    public int ExperienceOf(ProficiencyDefinition skill) => skill != null && experience.TryGetValue(skill.Id, out int total) ? total : 0;

    public int LevelOf(ProficiencyDefinition skill, LevelingSettings settings) => settings.LevelFor(ExperienceOf(skill));

    public bool IsMaxLevel(ProficiencyDefinition skill, LevelingSettings settings) => LevelOf(skill, settings) >= settings.MaxLevel;

    /// <summary>Every skill's level added up: one number for how far the player has come.</summary>
    public int TotalLevel(LevelingSettings settings)
    {
        int total = 0;
        foreach (ProficiencyDefinition skill in settings.Skills)
        {
            if (skill != null)
            {
                total += LevelOf(skill, settings);
            }
        }

        return total;
    }

    /// <summary>Experience towards the skill's next level, and how much that level takes (0 at the top).</summary>
    public int TowardsNext(ProficiencyDefinition skill, LevelingSettings settings, out int needed)
    {
        int level = LevelOf(skill, settings);
        if (level >= settings.MaxLevel)
        {
            needed = 0;
            return 0;
        }

        needed = settings.ExperienceToNext(level);
        return ExperienceOf(skill) - settings.TotalExperienceFor(level);
    }

    /// <summary>Adds experience to a skill, never past its last level. Returns the levels gained.</summary>
    public int AddExperience(ProficiencyDefinition skill, int amount, LevelingSettings settings)
    {
        if (skill == null || amount <= 0)
        {
            return 0;
        }

        int before = LevelOf(skill, settings);
        int cap = settings.TotalExperienceFor(settings.MaxLevel);
        int total = Math.Min(cap, ExperienceOf(skill) + amount);
        if (total == ExperienceOf(skill))
        {
            return 0;
        }

        experience[skill.Id] = total;
        int after = settings.LevelFor(total);
        // A rank that is everyone's (one perk, no choice: Sneaking 10's Mistborn) is held the moment it is reached.
        if (after > before && GrantGiven(skill, settings))
        {
            PerkVersion++;
        }

        for (int level = before + 1; level <= after; level++)
        {
            LeveledUp?.Invoke(skill, level);
        }

        Changed?.Invoke();
        return after - before;
    }

    public void AddInsight(int amount)
    {
        if (amount > 0)
        {
            Insight += amount;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Puts up to <paramref name="amount"/> Insight into a skill, never past its last level: in full below
    /// LevelingSettings › Insight Full Below, at a share from there on (InsightRate), level by level. Returns the Insight
    /// that went in.
    /// </summary>
    public int SpendInsight(ProficiencyDefinition skill, int amount, LevelingSettings settings)
    {
        if (skill == null)
        {
            return 0;
        }

        int spent = 0;
        while (spent < amount && Insight > 0 && !IsMaxLevel(skill, settings))
        {
            int level = LevelOf(skill, settings);
            float rate = settings.InsightRate(level);
            int room = settings.TotalExperienceFor(level + 1) - ExperienceOf(skill);
            int affordable = (int)Math.Floor(Math.Min(amount - spent, Insight) * rate + 0.0001);
            int experience = Math.Min(room, affordable);
            if (experience <= 0)
            {
                break;
            }

            int cost = Math.Min(Insight, (int)Math.Ceiling(experience / rate - 0.0001));
            Insight -= cost;
            spent += cost;
            AddExperience(skill, experience, settings);
        }

        return spent;
    }

    public bool HasPerk(PerkDefinition perk) => perk != null && perks.Contains(perk.Id);

    /// <summary>The perk chosen at a milestone, or null while it waits for a choice.</summary>
    public PerkDefinition ChosenAt(ProficiencyDefinition.Milestone milestone) =>
        HasPerk(milestone.first) ? milestone.first : HasPerk(milestone.second) ? milestone.second : null;

    /// <summary>Milestones reached whose perk hasn't been chosen yet, across every skill.</summary>
    public int PendingChoices(LevelingSettings settings)
    {
        int pending = 0;
        foreach (ProficiencyDefinition skill in settings.Skills)
        {
            if (skill == null)
            {
                continue;
            }

            int level = LevelOf(skill, settings);
            foreach (ProficiencyDefinition.Milestone milestone in skill.Milestones)
            {
                if (milestone.level <= level && !IsGiven(milestone) && ChosenAt(milestone) == null)
                {
                    pending++;
                }
            }
        }

        return pending;
    }

    /// <summary>
    /// Whether this perk can be taken now; reason says why not. A milestone's first choice can be made anywhere;
    /// changing it for the other needs <paramref name="atHome"/> (the same quiet place as a full reset).
    /// </summary>
    public bool CanChoose(ProficiencyDefinition skill, PerkDefinition perk, LevelingSettings settings, bool atHome, out string reason)
    {
        reason = null;
        if (skill == null || perk == null || !skill.TryFindMilestone(perk, out ProficiencyDefinition.Milestone milestone))
        {
            reason = "No such perk.";
        }
        else if (HasPerk(perk))
        {
            reason = "Already chosen.";
        }
        else if (LevelOf(skill, settings) < milestone.level)
        {
            reason = $"Needs {skill.DisplayName} {milestone.level}.";
        }
        else if (ChosenAt(milestone) != null && !atHome)
        {
            reason = "A choice can only be changed at home, beside the portal.";
        }

        return reason == null;
    }

    /// <summary>Takes the perk (giving up the milestone's other one). False when CanChoose says no.</summary>
    public bool Choose(ProficiencyDefinition skill, PerkDefinition perk, LevelingSettings settings, bool atHome)
    {
        if (!CanChoose(skill, perk, settings, atHome, out _))
        {
            return false;
        }

        skill.TryFindMilestone(perk, out ProficiencyDefinition.Milestone milestone);
        PerkDefinition other = milestone.Other(perk);
        if (other != null)
        {
            perks.Remove(other.Id);
        }

        perks.Add(perk.Id);
        PerkVersion++;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Gives back every perk choice (chosen again for free at home).</summary>
    public void ResetPerks() => ResetPerks(LevelingSettings.Current);

    /// <summary>As <see cref="ResetPerks()"/>, with the skills of <paramref name="settings"/>.</summary>
    public void ResetPerks(LevelingSettings settings)
    {
        if (perks.Count == 0)
        {
            return;
        }

        perks.Clear();
        // A rank that is everyone's isn't a choice to give back.
        GrantGiven(settings);
        PerkVersion++;
        Changed?.Invoke();
    }

    /// <summary>
    /// A milestone with one perk and no second is everyone's at that level, not a choice (the user, 2026-12-01: every skill gives a
    /// real skill at rank 10, Sneaking's Mistborn first): held as soon as it is reached, again after a reset or a load.
    /// </summary>
    public static bool IsGiven(ProficiencyDefinition.Milestone milestone) => milestone.first != null && milestone.second == null;

    /// <summary>Holds every given perk of every skill whose milestone is reached (after a load). True when one was added.</summary>
    public bool GrantGiven(LevelingSettings settings)
    {
        bool added = false;
        if (settings == null)
        {
            return false;
        }

        foreach (ProficiencyDefinition skill in settings.Skills)
        {
            added |= GrantGiven(skill, settings);
        }

        return added;
    }

    private bool GrantGiven(ProficiencyDefinition skill, LevelingSettings settings)
    {
        if (skill == null || settings == null)
        {
            return false;
        }

        bool added = false;
        int level = LevelOf(skill, settings);
        foreach (ProficiencyDefinition.Milestone milestone in skill.Milestones)
        {
            if (IsGiven(milestone) && milestone.level <= level)
            {
                added |= perks.Add(milestone.first.Id);
            }
        }

        return added;
    }

    /// <summary>How far a skill has been deepened at the altar. 0 is the skill as it was learned.</summary>
    public int RankOf(SkillDefinition skill) => skill != null && skillRanks.TryGetValue(skill.Id, out int rank) ? rank : 0;

    /// <summary>Deepens a skill one rank. What it costs and how far it goes are the altar's business (AltarWork).</summary>
    /// <summary>The option chosen for <paramref name="skill"/> at <paramref name="rank"/>, or null.</summary>
    public string ChoiceOf(SkillDefinition skill, int rank) =>
        skill != null && skillChoices.TryGetValue(skill.Id + "#" + rank, out string id) ? id : null;

    /// <summary>Chooses (or changes) the option at a rank; free, at the altar.</summary>
    public void Choose(SkillDefinition skill, int rank, string optionId)
    {
        if (skill == null || string.IsNullOrEmpty(optionId))
        {
            return;
        }

        skillChoices[skill.Id + "#" + rank] = optionId;
        choiceVersion++;
        Changed?.Invoke();
    }

    /// <summary>The options at work on <paramref name="skill"/>: chosen, at ranks it has been deepened to. Allocates: not for a frame loop.</summary>
    public List<SkillOption> ChosenOptions(SkillDefinition skill)
    {
        var chosen = new List<SkillOption>();
        if (skill == null)
        {
            return chosen;
        }

        int rank = RankOf(skill);
        foreach (SkillOption option in skill.Options)
        {
            if (option != null && option.rank <= rank && ChoiceOf(skill, option.rank) == option.id)
            {
                chosen.Add(option);
            }
        }

        return chosen;
    }

    /// <summary>How often the ability has been cast (mastery: Docs/SkillsImprovementResearch_2026-11-24.md 12).</summary>
    public int UsesOf(SkillDefinition skill) => skill != null && skillUses.TryGetValue(skill.Id, out int uses) ? uses : 0;

    public void CountUse(SkillDefinition skill)
    {
        if (skill != null)
        {
            skillUses[skill.Id] = UsesOf(skill) + 1;
        }
    }

    public IReadOnlyDictionary<string, string> SkillChoices => skillChoices;

    /// <summary>Raised by every change of an ability's choices or rank: what SkillChoices keeps is made again.</summary>
    public int ChoiceVersion => choiceVersion;

    [NotSaved("a counter for what SkillChoices keeps in memory; it starts again with each game")]
    private int choiceVersion;
    public IReadOnlyDictionary<string, int> SkillUses => skillUses;

    /// <summary>Puts back saved choices and uses (loading).</summary>
    public void RestoreSkillChoices(IEnumerable<KeyValuePair<string, string>> choices, IEnumerable<KeyValuePair<string, int>> uses)
    {
        choiceVersion++;
        skillChoices.Clear();
        skillUses.Clear();
        if (choices != null)
        {
            foreach (KeyValuePair<string, string> choice in choices)
            {
                skillChoices[choice.Key] = choice.Value;
            }
        }

        if (uses != null)
        {
            foreach (KeyValuePair<string, int> use in uses)
            {
                skillUses[use.Key] = use.Value;
            }
        }
    }

    public void DeepenSkill(SkillDefinition skill)
    {
        if (skill != null)
        {
            skillRanks[skill.Id] = RankOf(skill) + 1;
            choiceVersion++;
            Changed?.Invoke();
        }
    }

    /// <summary>The rest of what the journal keeps.</summary>
    public JournalRecord Journal { get; } = new JournalRecord();

    /// <summary>This character's Lost: the mist-taken settlers who hunt the Keeper, walking or laid to rest (LostOneRules).</summary>
    public LostOneRoster LostOnes { get; } = new LostOneRoster();

    /// <summary>This character's own animals beside the horse: the raven (Docs/TamingResearch_2026-12-05.md). Saved.</summary>
    public BeastRoster Beasts { get; } = new BeastRoster();

    /// <summary>The portal's raid lines this character has heard, and on which raid: a heard line rests for the next raids
    /// (Docs/PortalRaidLines_2026-12-10.md). Saved.</summary>
    public PortalLinesHeard PortalHeard { get; } = new PortalLinesHeard();

    /// <summary>The prologue's road, when this character joined a friend before walking it (JourneyRoad): owed, and their kit set
    /// aside while they walk it. Saved.</summary>
    public JourneyRoad Road { get; } = new JourneyRoad();

    public IReadOnlyDictionary<string, int> Creatures => creatures;

    public bool HasMet(string creatureId) => creatureId != null && creatures.ContainsKey(creatureId);

    public int TimesSlain(string creatureId) => creatureId != null && creatures.TryGetValue(creatureId, out int slain) ? slain : 0;

    public void NoteMet(string creatureId)
    {
        if (!string.IsNullOrEmpty(creatureId) && !creatures.ContainsKey(creatureId))
        {
            creatures[creatureId] = 0;
        }
    }

    public void NoteSlain(string creatureId)
    {
        if (!string.IsNullOrEmpty(creatureId))
        {
            creatures[creatureId] = TimesSlain(creatureId) + 1;
        }
    }

    /// <summary>The record as a save holds it. Kept apart from Restore, as older saves have none.</summary>
    public void RestoreCreatures(IEnumerable<KeyValuePair<string, int>> saved)
    {
        creatures.Clear();
        foreach (KeyValuePair<string, int> creature in saved)
        {
            creatures[creature.Key] = creature.Value;
        }
    }

    /// <summary>True the first time an item is crafted (for first-craft experience).</summary>
    public bool MarkCrafted(string itemId) => !string.IsNullOrEmpty(itemId) && crafted.Add(itemId);

    /// <summary>True the first time an experience stone is touched: each gives its experience once per game, even in
    /// raids, whose scenes start fresh every time.</summary>
    public bool MarkStoneUsed(string stoneId) => !string.IsNullOrEmpty(stoneId) && stones.Add(stoneId);

    public bool HasUsedStone(string stoneId) => stones.Contains(stoneId);

    /// <summary>A mark taken back: what it stood for did not happen after all (a launch that failed).</summary>
    public void UnmarkStone(string stoneId) => stones.Remove(stoneId);

    /// <summary>The targets tracked (WantedAtHome keys), oldest first.</summary>
    public IReadOnlyList<string> Tracked => tracked;

    public bool IsTracked(string key) => key != null && tracked.Contains(key);

    /// <summary>Stops tracking a target (built, so done). True when it was tracked.</summary>
    public bool RemoveTracked(string key) => key != null && tracked.Remove(key);

    /// <summary>Tracks a target, or stops tracking it; tracking more than <paramref name="most"/> lets the oldest go. True when tracked now.</summary>
    public bool ToggleTracked(string key, int most)
    {
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        if (tracked.Remove(key))
        {
            return false;
        }

        tracked.Add(key);
        while (tracked.Count > Math.Max(1, most))
        {
            tracked.RemoveAt(0);
        }

        return true;
    }

    /// <summary>Raids the player has fallen in (Damage Taken › Grows With Falls).</summary>
    public int Falls { get; private set; }

    public void NoteFall() => Falls++;

    public void RestoreFalls(int falls) => Falls = Math.Max(0, falls);

    /// <summary>The death rules this character plays by (DeathSettings): chosen at a new game, changeable in the options.</summary>
    public DeathRules DeathRules { get; set; } = DeathSettings.ChosenForNewGame ?? DeathSettings.Current.NewGameRules;

    // The grace after a fall (DeathRuleSet › Grace Seconds): its length and when it began, on the clock that also runs through raids.
    private float graceSeconds;
    [NotSaved("the clock the grace runs on in this run: saved as the seconds left (FallGraceLeft), and begun again on loading")]
    private string graceRun = "";
    [NotSaved("as graceRun")]
    private double graceStamp;

    /// <summary>Seconds left in which another fall costs no lessons.</summary>
    public float FallGraceLeft => Math.Max(0f, graceSeconds - DayNightCycle.SecondsAwaySince(graceRun, graceStamp));

    /// <summary>Starts (or, from a save, carries on) the grace after a fall.</summary>
    public void StartFallGrace(float seconds)
    {
        graceSeconds = Math.Max(0f, seconds);
        graceRun = DayNightCycle.Run;
        graceStamp = DayNightCycle.AwayStamp;
    }

    /// <summary>
    /// Takes up to <paramref name="amount"/> experience from a skill, never below the start of its level: a level, and its perks,
    /// are never lost (the death rules' fading lessons). Returns what was taken.
    /// </summary>
    public int LoseExperience(ProficiencyDefinition skill, int amount, LevelingSettings settings)
    {
        if (skill == null || amount <= 0)
        {
            return 0;
        }

        int total = ExperienceOf(skill);
        int floor = settings.TotalExperienceFor(settings.LevelFor(total));
        int lost = Math.Min(amount, Math.Max(0, total - floor));
        if (lost <= 0)
        {
            return 0;
        }

        experience[skill.Id] = total - lost;
        Changed?.Invoke();
        return lost;
    }

    /// <summary>What the last raid set out with (PackForRaid), item id to how many.</summary>
    public IReadOnlyDictionary<string, int> SetOut => setOut;

    public void SetOutKit(IEnumerable<KeyValuePair<string, int>> kit)
    {
        setOut.Clear();
        if (kit == null)
        {
            return;
        }

        foreach (KeyValuePair<string, int> entry in kit)
        {
            if (!string.IsNullOrEmpty(entry.Key) && entry.Value > 0)
            {
                setOut[entry.Key] = entry.Value;
            }
        }
    }

    /// <summary>Recipes looked at in a station's list.</summary>
    public IEnumerable<string> SeenRecipes => seenRecipes;

    /// <summary>False until the seen list is first kept (a new game, or a save from before it).</summary>
    public bool SeenRecipesKept => seenRecipesKept;

    /// <summary>True when <paramref name="id"/> was learned and not yet looked at: its row says "New".</summary>
    public bool IsNewRecipe(string id) => seenRecipesKept && !string.IsNullOrEmpty(id) && !seenRecipes.Contains(id);

    public void SeeRecipe(string id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            seenRecipes.Add(id);
        }
    }

    /// <summary>The first time the list is kept: everything known now counts as seen, so a save from before it isn't all "New".</summary>
    public void StartKeepingSeenRecipes(IEnumerable<string> knownNow)
    {
        if (seenRecipesKept)
        {
            return;
        }

        seenRecipesKept = true;
        foreach (string id in knownNow)
        {
            SeeRecipe(id);
        }
    }

    public void RestoreSeenRecipes(IEnumerable<string> saved, bool kept)
    {
        seenRecipes.Clear();
        foreach (string id in saved ?? new string[0])
        {
            SeeRecipe(id);
        }

        seenRecipesKept = kept;
    }

    /// <summary>The kit saved in this place (0 to Loadouts.Count - 1), or null.</summary>
    public SavedLoadout GetLoadout(int index) => index >= 0 && index < loadouts.Length ? loadouts[index] : null;

    /// <summary>Saves a kit in this place, replacing what was there; null empties it.</summary>
    public void SetLoadout(int index, SavedLoadout loadout)
    {
        if (index >= 0 && index < loadouts.Length)
        {
            loadouts[index] = loadout;
        }
    }

    public void RestoreTracked(IEnumerable<string> saved)
    {
        tracked.Clear();
        if (saved != null)
        {
            tracked.AddRange(saved);
        }
    }

    /// <summary>Puts back saved progress (loading).</summary>
    public void Restore(IEnumerable<KeyValuePair<string, int>> savedExperience, IEnumerable<string> savedPerks, int savedInsight,
        IEnumerable<string> craftedItems, IEnumerable<string> usedStones = null, IEnumerable<KeyValuePair<string, int>> savedSkillRanks = null)
    {
        Fill(experience, savedExperience);
        Fill(skillRanks, savedSkillRanks);
        choiceVersion++;
        Insight = Math.Max(0, savedInsight);
        PerkVersion++;
        perks.Clear();
        if (savedPerks != null)
        {
            perks.UnionWith(savedPerks);
        }

        crafted.Clear();
        if (craftedItems != null)
        {
            crafted.UnionWith(craftedItems);
        }

        stones.Clear();
        if (usedStones != null)
        {
            stones.UnionWith(usedStones);
        }

        // A save from before a rank was given (or from before it existed) holds it now.
        GrantGiven(LevelingSettings.Current);
        Changed?.Invoke();
    }

    private static void Fill(Dictionary<string, int> into, IEnumerable<KeyValuePair<string, int>> saved)
    {
        into.Clear();
        if (saved == null)
        {
            return;
        }

        foreach (KeyValuePair<string, int> entry in saved)
        {
            if (!string.IsNullOrEmpty(entry.Key) && entry.Value > 0)
            {
                into[entry.Key] = entry.Value;
            }
        }
    }
}
