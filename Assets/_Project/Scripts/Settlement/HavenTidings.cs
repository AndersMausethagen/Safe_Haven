using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tidings: small things that happen at home now and then, from the tales and the Haven's own troubles (Docs/HavenTidings_2026-12-01.md;
/// the user, 2026-12-01: "an event system, based on norwegian fairy tales ... they can pop up as an event kinda like Rimworld ... small
/// negative or positive effects. Taken by night can be one such event"). RimWorld's incidents, kept light: on some days one comes (never
/// two days running), told in a line and put in the keeper's log; a few ask, with two answers, and wait in the Keeper's view; a corruption
/// night that gets through brings Taken by the Night, whose goods lie out on the next raid (a rumour, ReturnTakenOutcome).
/// <para>Where it lives: the logic here is plain (tests), HavenTidingsDirector stands it on the portal. Only in one's own Haven, so in
/// co-op only the keeping game draws them; an answer goes through the haven.tiding decision. What came when is saved with the settlement.</para>
/// </summary>
public static class HavenTidings
{
    /// <summary>A person's spirits feeling for a tiding ("tiding:" + its id), until a day (ResidentRecord.Feel).</summary>
    public const string FeelingPrefix = "tiding:";

    /// <summary>The share of the chests a tiding may carry off at once, whatever its data says.</summary>
    private const float MostShareTaken = 0.5f;

    /// <summary>Hours since the first dawn: <paramref name="day"/> × 24 + <paramref name="hour"/>.</summary>
    public static float HoursSince(int day, float hour) => day * 24f + hour;

    /// <summary>Whether tidings have begun (HavenTidingSettings › Starts After, else the Keeper's view's quest).</summary>
    public static bool Begun(HavenTidingSettings settings)
    {
        QuestDefinition after = settings != null && settings.StartsAfter != null ? settings.StartsAfter : KeeperViewSettings.Current.UnlockedBy;
        return after == null || GameSession.Quests.StatusOf(after) != QuestStatus.NotStarted;
    }

    // ----- The day's draw -----

    /// <summary>
    /// Whether <paramref name="day"/> brings a drawn tiding and at what hour: from the day alone (the same each time it is asked, so a load
    /// changes nothing), never the day after one (Gap Days). <paramref name="night"/>: the hour is a night one.
    /// </summary>
    public static bool DayBrings(int day, int lastDay, HavenTidingSettings settings, out float hour, out bool night)
    {
        hour = 0f;
        night = false;
        if (settings == null || day < 0 || (lastDay >= 0 && day - lastDay <= settings.GapDays))
        {
            return false;
        }

        if (Roll(day, 1) >= settings.DayChance)
        {
            return false;
        }

        night = Roll(day, 2) < 0.3f;
        Vector2 span = night ? settings.NightHours : settings.DayHours;
        hour = Mathf.Lerp(span.x, span.y, Roll(day, 3));
        return true;
    }

    /// <summary>A number in [0, 1) from the day and a salt (splitmix64, as the Haven's happenings draw theirs).</summary>
    public static float Roll(int day, ulong salt)
    {
        ulong z = unchecked((ulong)(uint)day * 0x9E3779B97F4A7C15UL + salt * 0xD1B54A32D192ED03UL + 0x5851F42D4C957F2DUL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        z ^= z >> 31;
        return (z % 1000000UL) / 1000000f;
    }

    /// <summary>
    /// Whether <paramref name="tiding"/> may come now: its trigger, hours, earliest day, cooldown (once: never again), what it needs
    /// standing, held or growing.
    /// </summary>
    public static bool Possible(HavenTidingDefinition tiding, HavenTidingTrigger trigger, bool night, SettlementState home, StashStorage stash,
        Func<BuildingDefinition, bool> stands, bool cropsGrowing)
    {
        if (tiding == null || home == null || tiding.Trigger != trigger || tiding.Weight <= 0f)
        {
            return false;
        }

        if (trigger == HavenTidingTrigger.Rolled && ((tiding.Hours == HavenTidingHours.Day && night) || (tiding.Hours == HavenTidingHours.Night && !night)))
        {
            return false;
        }

        int today = home.DaysPassed;
        if (today < tiding.EarliestDay)
        {
            return false;
        }

        // One question waits at a time: a tiding that asks doesn't come over one still waiting for its answer (a night's tiding came
        // without this check, and would have left the first unanswered and its follow-ups never coming: review 2026-12-01).
        if (tiding.Asks && !string.IsNullOrEmpty(home.TidingWaiting))
        {
            return false;
        }

        if (home.TidingDays.TryGetValue(tiding.Id, out int last) && (tiding.Once || today - last < tiding.CooldownDays))
        {
            return false;
        }

        if (tiding.NeedsBuilding != null && (stands == null || !stands(tiding.NeedsBuilding)))
        {
            return false;
        }

        if (tiding.NeedsItem != null && (stash == null || stash.Items.Count(tiding.NeedsItem) <= 0))
        {
            return false;
        }

        if (tiding.NeedsCrops && !cropsGrowing)
        {
            return false;
        }

        if (tiding.NeedsPeople > 0 && AtHome(home).Count < tiding.NeedsPeople)
        {
            return false;
        }

        if (tiding.AfterQuest != null && GameSession.Quests.StatusOf(tiding.AfterQuest) == QuestStatus.NotStarted)
        {
            return false;
        }

        // Its season (the Oskoreia rides in the dark of the year): out of it, or with no seasons to tell, it doesn't come.
        if (tiding.Seasons.Count > 0 && !InSeason(tiding.Seasons, SeasonNow()))
        {
            return false;
        }

        // A follow-up: only after the tiding it follows came (and was answered so), some days on.
        if (tiding.Follows != null)
        {
            if (!home.TidingDays.TryGetValue(tiding.Follows.Id, out int came) || today - came < tiding.FollowsAfterDays)
            {
                return false;
            }

            if (tiding.FollowsAnswer.HasValue && (!home.TidingAnswers.TryGetValue(tiding.Follows.Id, out int answered) || answered != tiding.FollowsAnswer.Value))
            {
                return false;
            }
        }

        // Its remedy done (the side quest it started, as the tales tell): it comes no more.
        if (tiding.UntilQuest != null && GameSession.Quests.StatusOf(tiding.UntilQuest) == QuestStatus.Completed)
        {
            return false;
        }

        // Taken by the night needs something in the chests to take.
        foreach (HavenTidingEffect effect in tiding.Effects)
        {
            if (effect != null && effect.kind == HavenTidingEffectKind.TakenByNight && (stash == null || Goods(stash, 1).Count == 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The season at home now (SeasonCycle's name), or null where none runs (tests, a scene without seasons). Tests set it.</summary>
    public static System.Func<string> SeasonNow = () => Seasons.Active != null && Seasons.Active.Current != null ? Seasons.Active.Current.name : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        SeasonNow = () => Seasons.Active != null && Seasons.Active.Current != null ? Seasons.Active.Current.name : null;
        Said.Clear();
        lastHarmedAt = null;
        LastPlace = null;
    }

    private static bool InSeason(IReadOnlyList<string> seasons, string now)
    {
        if (string.IsNullOrEmpty(now))
        {
            return false;
        }

        for (int i = 0; i < seasons.Count; i++)
        {
            if (string.Equals(seasons[i], now, System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One of <paramref name="possible"/>, by weight, from <paramref name="roll"/> in [0, 1); null for none.</summary>
    public static HavenTidingDefinition Pick(IReadOnlyList<HavenTidingDefinition> possible, float roll)
    {
        float total = 0f;
        foreach (HavenTidingDefinition tiding in possible)
        {
            total += tiding != null ? tiding.Weight : 0f;
        }

        if (total <= 0f)
        {
            return null;
        }

        float at = Mathf.Clamp01(roll) * total;
        foreach (HavenTidingDefinition tiding in possible)
        {
            if (tiding == null || tiding.Weight <= 0f)
            {
                continue;
            }

            at -= tiding.Weight;
            if (at < 0f)
            {
                return tiding;
            }
        }

        return possible[possible.Count - 1];
    }

    /// <summary>The people at home now (not away on a foray or a raid).</summary>
    public static List<ResidentRecord> AtHome(SettlementState home)
    {
        var people = new List<ResidentRecord>();
        foreach (ResidentRecord record in home.Residents)
        {
            if (record != null && record.Resident != null && !record.IsAway)
            {
                people.Add(record);
            }
        }

        return people;
    }

    // ----- What it does -----

    /// <summary>
    /// Does <paramref name="effects"/> to the Haven: what is given and taken, spirits, work, blight, a building's knock, rumours, fields.
    /// <paramref name="who"/> is the one person a One Spirits effect touches (null: none). Returns what came of it in a few words ("Flour −6,
    /// Charcoal −4"), empty for nothing to say.
    /// </summary>
    public static string Apply(HavenTidingDefinition tiding, IReadOnlyList<HavenTidingEffect> effects, SettlementState home, StashStorage stash,
        ResidentRecord who, int seed, float dayHour = 12f) => Apply(tiding, effects, home, stash, who, seed, -1, dayHour);

    /// <summary>The hour of the Haven's day (HavenTidingsDirector.DayHour) from which a tiding's days count from tomorrow: one that comes in
    /// the night ("in the morning the horses stood shaking") lasts through the next day, not only until dawn (the review of 2026-12-01).</summary>
    public const float NightFrom = 20f;

    /// <summary>The first day a tiding's days count from, for one coming at <paramref name="dayHour"/> on <paramref name="today"/>.</summary>
    public static int FirstDay(int today, float dayHour) => dayHour >= NightFrom ? today + 1 : today;

    // choice: the answer whose effects these are (-1: the tiding's own), so a spirits feeling says which (FeelingOf).
    private static string Apply(HavenTidingDefinition tiding, IReadOnlyList<HavenTidingEffect> effects, SettlementState home, StashStorage stash,
        ResidentRecord who, int seed, int choice, float dayHour)
    {
        var said = new List<string>();
        if (tiding == null || effects == null || home == null)
        {
            return "";
        }

        int today = FirstDay(home.DaysPassed, dayHour);
        string feeling = FeelingOf(tiding, choice);
        int setDown = 0;
        foreach (HavenTidingEffect effect in effects)
        {
            if (effect == null)
            {
                continue;
            }

            switch (effect.kind)
            {
                case HavenTidingEffectKind.Items when effect.item != null && stash != null && effect.amount != 0:
                    // Given: all of it comes, what the full chests can't take set down at the portal and said once below (people-v1:
                    // it was dropped unsaid).
                    if (effect.amount > 0)
                    {
                        setDown += ItemDelivery.ToStores(effect.item, effect.amount, stash.Items, home);
                    }

                    int moved = effect.amount > 0 ? effect.amount : -stash.Items.Remove(effect.item, Mathf.Min(-effect.amount, stash.Items.Count(effect.item)));
                    if (moved != 0)
                    {
                        said.Add($"{effect.item.DisplayName} {(moved > 0 ? "+" : "−")}{Mathf.Abs(moved)}");
                    }

                    break;
                case HavenTidingEffectKind.TakenByNight when stash != null:
                    foreach (ItemAmount took in TakeByNight(stash, Mathf.Max(1, effect.amount), effect.share, effect.mostEach, seed))
                    {
                        home.AddTakenByNight(took.Item, took.Amount);
                        said.Add($"{took.Item.DisplayName} −{took.Amount}");
                    }

                    break;
                case HavenTidingEffectKind.Spirits when effect.steps != 0:
                    foreach (ResidentRecord record in AtHome(home))
                    {
                        record.Feel(feeling, today + effect.days - 1);
                    }

                    break;
                case HavenTidingEffectKind.OneSpirits when effect.steps != 0 && who != null:
                    who.Feel(feeling, today + effect.days - 1);
                    break;
                case HavenTidingEffectKind.WorkSpeed when effect.share != 0f:
                    home.SetTidingWork(Mathf.Clamp(effect.share, -0.3f, 0.3f), today + effect.days - 1);
                    break;
                case HavenTidingEffectKind.Blight when effect.share != 0f:
                    home.ChangeBlight(Mathf.Clamp(effect.share, -0.2f, 0.2f));
                    break;
                case HavenTidingEffectKind.HarmBuilding when effect.share > 0f:
                    string harmed = Harm(effect.share, seed);
                    if (harmed != null)
                    {
                        said.Add($"the {harmed} knocked about");
                    }

                    break;
                case HavenTidingEffectKind.Rumour when effect.amount > 0:
                    home.AddTidingRumours(effect.amount);
                    said.Add(effect.amount == 1 ? "a rumour for the next raid" : $"{effect.amount} rumours for the next raid");
                    break;
                case HavenTidingEffectKind.WaterFields:
                case HavenTidingEffectKind.DryFields:
                    int fields = 0;
                    foreach (StationQueue queue in home.Workshops.Queues)
                    {
                        if (Fields.Grows(queue) && !queue.IsIdle)
                        {
                            if (effect.kind == HavenTidingEffectKind.WaterFields)
                            {
                                Fields.Fill(queue, FarmSettings.Current);
                            }
                            else
                            {
                                queue.Water = 0f;
                            }

                            fields++;
                        }
                    }

                    if (fields > 0)
                    {
                        said.Add(effect.kind == HavenTidingEffectKind.WaterFields ? "the fields watered" : "the fields dry");
                    }

                    break;
            }
        }

        if (setDown > 0)
        {
            said.Add(ItemDelivery.SetDownWords(setDown));
        }

        return string.Join(", ", said);
    }

    /// <summary>
    /// What the night carries off: the <paramref name="kinds"/> goods the chests hold most of (materials and food, never gear), a
    /// <paramref name="share"/> of each (at least one, at most <paramref name="mostEach"/> and never past half). Taken from the chests.
    /// </summary>
    public static List<ItemAmount> TakeByNight(StashStorage stash, int kinds, float share, int mostEach, int seed)
    {
        var took = new List<ItemAmount>();
        List<(ItemDefinition item, int count)> goods = Goods(stash, kinds + 3);
        // Which of the most-held go: the seed's pick among the first few, so it isn't always the same pile.
        int start = goods.Count > 0 ? (int)(Roll(seed, 7) * Mathf.Min(goods.Count, 3)) : 0;
        for (int i = 0; i < goods.Count && took.Count < kinds; i++)
        {
            (ItemDefinition item, int count) = goods[(start + i) % goods.Count];
            int amount = Mathf.Clamp(Mathf.CeilToInt(count * Mathf.Clamp(share, 0.05f, MostShareTaken)), 1, Mathf.Min(Mathf.Max(1, mostEach), count));
            int removed = stash.Items.Remove(item, amount);
            if (removed > 0)
            {
                took.Add(new ItemAmount(item, removed));
            }
        }

        return took;
    }

    // The goods in the chests the night may take (HavenTidingSettings › Night Takes: wood, stone, food and the like; never gear, runes or
    // anything rare), most held first.
    private static List<(ItemDefinition item, int count)> Goods(StashStorage stash, int most)
    {
        var counts = new Dictionary<ItemDefinition, int>();
        ItemContainer items = stash.Items;
        IReadOnlyList<ItemDefinition> takes = HavenTidingSettings.Current.NightTakes;
        for (int i = 0; i < items.SlotCount; i++)
        {
            ItemStack stack = items.GetSlot(i);
            if (!stack.IsEmpty && Contains(takes, stack.Item))
            {
                counts.TryGetValue(stack.Item, out int count);
                counts[stack.Item] = count + stack.Count;
            }
        }

        var goods = new List<(ItemDefinition item, int count)>();
        foreach (KeyValuePair<ItemDefinition, int> pair in counts)
        {
            goods.Add((pair.Key, pair.Value));
        }

        goods.Sort((a, b) => b.count != a.count ? b.count.CompareTo(a.count) : string.CompareOrdinal(a.item.Id, b.item.Id));
        if (goods.Count > most)
        {
            goods.RemoveRange(most, goods.Count - most);
        }

        return goods;
    }

    private static bool Contains(IReadOnlyList<ItemDefinition> items, ItemDefinition item)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] == item)
            {
                return true;
            }
        }

        return false;
    }

    // A building standing knocked about (never the portal, a scaffold, a plan or something already hurt): its name, or null.
    private static string Harm(float share, int seed)
    {
        var standing = new List<Construction>();
        foreach (Construction construction in Object.FindObjectsByType<Construction>())
        {
            if (construction != null && construction.IsStanding && !construction.IsBuilding && !construction.IsPlan && !construction.IsRepairing
                && construction.TryGetComponent(out Damageable health) && health.IsAlive && health.HealthFraction >= 0.999f
                && !construction.TryGetComponent(out HomePortal _) && construction.TryGetComponent(out BuildingObject building) && building.Definition != null
                // Under a roof (a branch across it, the old storm): a workplace or a home, never a trap, a wall or a fence.
                && (construction.TryGetComponent(out CraftingStation _) || HavenHomes.LivingIn(building).Count > 0))
            {
                standing.Add(construction);
            }
        }

        // In a steady order (the same building for the same seed after a load), whatever order the scene hands them in.
        standing.Sort((a, b) => string.CompareOrdinal(a.GetComponent<BuildingObject>().Id, b.GetComponent<BuildingObject>().Id));
        if (standing.Count == 0)
        {
            return null;
        }

        Construction hit = standing[(int)(Roll(seed, 11) * standing.Count) % standing.Count];
        lastHarmedAt = hit.transform.position;
        Damageable life = hit.GetComponent<Damageable>();
        life.SetHealthFraction(Mathf.Max(0.34f, life.HealthFraction - Mathf.Clamp01(share)));
        return hit.GetComponent<BuildingObject>().Definition.DisplayName;
    }

    // ----- Read by the systems a tiding moves -----

    /// <summary>The feeling a tiding's spirits effect leaves: "tiding:id" for its own, "tiding:id#n" for its answer n.</summary>
    public static string FeelingOf(HavenTidingDefinition tiding, int choice) => tiding.FeelingKey(choice);

    /// <summary>The tidings moving <paramref name="record"/>'s spirits today, as reasons (its name, its icon, its step).</summary>
    public static IEnumerable<SpiritReason> Reasons(ResidentRecord record, int today)
    {
        IReadOnlyList<HavenTidingDefinition> all = HavenTidingSettings.Current.Tidings;
        for (int i = 0; i < all.Count; i++)
        {
            HavenTidingDefinition tiding = all[i];
            for (int choice = -1; tiding != null && choice < tiding.Choices.Count; choice++)
            {
                int steps = record.FeelingUntil(FeelingOf(tiding, choice)) >= today ? tiding.SpiritStepsOf(choice) : 0;
                if (steps != 0)
                {
                    yield return new SpiritReason(tiding.DisplayName, tiding.Icon, steps);
                }
            }
        }
    }

    /// <summary>The sum of <see cref="Reasons"/>' steps (spirits are counted every couple of seconds).</summary>
    public static int Steps(ResidentRecord record, int today)
    {
        IReadOnlyList<HavenTidingDefinition> all = HavenTidingSettings.Current.Tidings;
        int steps = 0;
        for (int i = 0; i < all.Count; i++)
        {
            HavenTidingDefinition tiding = all[i];
            for (int choice = -1; tiding != null && choice < tiding.Choices.Count; choice++)
            {
                steps += record.FeelingUntil(FeelingOf(tiding, choice)) >= today ? tiding.SpiritStepsOf(choice) : 0;
            }
        }

        return steps;
    }

    // ----- Answering one that asks -----

    /// <summary>Why <paramref name="choice"/> of the waiting tiding can't be chosen now (the chests short of its cost), or null.</summary>
    public static string WhyNot(HavenTidingChoice choice, StashStorage stash)
    {
        if (choice == null)
        {
            return "No such answer.";
        }

        foreach (ItemAmount cost in choice.cost)
        {
            if (cost.Item != null && (stash == null || stash.Items.Count(cost.Item) < cost.Amount))
            {
                return $"The chests hold too little {cost.Item.DisplayName} ({cost.Amount} needed).";
            }
        }

        return null;
    }

    /// <summary>The waiting tiding answered with <paramref name="index"/>: its cost paid, its effects done, the waiting cleared. Returns what is
    /// said, or null when it can't be.</summary>
    public static string Answer(SettlementState home, StashStorage stash, HavenTidingSettings settings, int index, int seed, float dayHour = 12f)
    {
        HavenTidingDefinition tiding = settings != null ? settings.Find(home.TidingWaiting) : null;
        if (tiding == null || index < 0 || index >= tiding.Choices.Count)
        {
            return null;
        }

        HavenTidingChoice choice = tiding.Choices[index];
        if (WhyNot(choice, stash) != null)
        {
            return null;
        }

        foreach (ItemAmount cost in choice.cost)
        {
            if (cost.Item != null)
            {
                stash.Items.Remove(cost.Item, cost.Amount);
            }
        }

        ResidentRecord who = OneOf(home, seed);
        home.NoteTidingAnswer(tiding.Id, index);
        string came = Join(Apply(tiding, choice.effects, home, stash, who, seed, index, dayHour), StartQuest(choice.startsQuest));
        home.SetTidingWaiting(null, 0f);
        string result = Words(string.IsNullOrWhiteSpace(choice.result) ? choice.label : choice.result, who);
        return string.IsNullOrEmpty(came) ? result : $"{result} ({came})";
    }

    /// <summary>The one person a tiding touches: one at home, from the seed.</summary>
    public static ResidentRecord OneOf(SettlementState home, int seed)
    {
        List<ResidentRecord> people = AtHome(home);
        return people.Count == 0 ? null : people[(int)(Roll(seed, 5) * people.Count) % people.Count];
    }

    /// <summary>The words with {name} said as <paramref name="who"/>'s name ("someone" for none).</summary>
    public static string Words(string words, ResidentRecord who) =>
        (words ?? "").Replace("{name}", who != null && who.Resident != null ? who.Resident.DisplayName : "Someone");

    /// <summary>
    /// A tiding comes: its effects done (one that asks waits instead, its answers on a card), noted for its cooldown, told and logged.
    /// Returns the told line (for tests), or null when it didn't come.
    /// </summary>
    public static string Come(HavenTidingDefinition tiding, SettlementState home, StashStorage stash, int seed, float hourNow, bool drawn)
    {
        if (tiding == null || home == null)
        {
            return null;
        }

        ResidentRecord who = OneOf(home, seed);
        home.NoteTiding(tiding.Id, home.DaysPassed, drawn);
        string told = Words(tiding.Told, who);
        lastHarmedAt = null;
        string came = Join(Apply(tiding, tiding.Effects, home, stash, who, seed, -1, hourNow), StartQuest(tiding.StartsQuest));
        // Its pin on the map, where it happened (none without a scene: tests).
        Vector3? at = PlaceOf(tiding, who, seed);
        if (at.HasValue)
        {
            home.AddTidingPin(tiding.Id, at.Value, home.DaysPassed);
        }

        LastPlace = at;
        if (tiding.Asks)
        {
            home.SetTidingWaiting(tiding.Id, HoursSince(home.DaysPassed, hourNow));
        }

        string line = string.IsNullOrEmpty(came) ? told : $"{told} ({came})";
        return line;
    }

    /// <summary>
    /// Starts <paramref name="quest"/> (a tiding's side quest) when it can start now: "a side quest: name", or empty (none, already under
    /// way or done, no quest manager in tests). The quest log's own start line and tracker show it from there.
    /// </summary>
    public static string StartQuest(QuestDefinition quest)
    {
        if (quest == null || QuestManager.Current == null || GameSession.Quests.StatusOf(quest) != QuestStatus.NotStarted)
        {
            return "";
        }

        // The tiding is the quest's own way in, as a rescue is a resident's first quest's: its prerequisites aside (The Troll's Big
        // Brother wanted The Keeper's Eye done, tidings begin as it starts, and the choice that promised it started nothing, 2026-12-01).
        return GameSession.Quests.TryStart(quest, prerequisitesAside: true) ? $"a side quest: {quest.DisplayName}" : "";
    }

    private static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b ?? "" : string.IsNullOrEmpty(b) ? a : $"{a}, {b}";

    // ----- Where it happened, and what the people say of it -----

    private static Vector3? lastHarmedAt;

    /// <summary>Where the last tiding to come happened (its log line flies there), or null.</summary>
    public static Vector3? LastPlace { get; private set; }

    /// <summary>Where <paramref name="tiding"/> happened in the scene (HavenTidingPlace), or null with no Haven in the scene.</summary>
    public static Vector3? PlaceOf(HavenTidingDefinition tiding, ResidentRecord who, int seed)
    {
        HomePortal portal = HomePortal.Current;
        if (portal == null || tiding == null)
        {
            return null;
        }

        Vector3 home = portal.transform.position;
        switch (tiding.Place)
        {
            case HavenTidingPlace.NeedsBuilding when tiding.NeedsBuilding != null:
                BuildingObject building = BuildingObject.Nearest(tiding.NeedsBuilding, home);
                return building != null ? building.transform.position : home;
            case HavenTidingPlace.HarmedBuilding:
                return lastHarmedAt ?? home;
            case HavenTidingPlace.Fields:
                foreach (CraftingStation station in CraftingStation.Active)
                {
                    if (station != null && station.Type == CraftingStationType.Farm)
                    {
                        return station.transform.position;
                    }
                }

                return home;
            case HavenTidingPlace.Person:
                ResidentLife life = who != null ? ResidentLife.Of(who.Resident) : null;
                return life != null ? life.transform.position : home;
            case HavenTidingPlace.Edge:
                float bearing = Roll(seed, 13) * 360f;
                return KeeperView.Ground(home + Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * 90f);
            default:
                return home;
        }
    }

    // Who has said their word about which tiding (once each, the game through).
    private static readonly HashSet<string> Said = new HashSet<string>();

    /// <summary>Forgets who has spoken of which tiding (a new game, a load: GameSession.Reset).</summary>
    public static void ForgetGame() => Said.Clear();

    /// <summary>
    /// What <paramref name="who"/> says in passing about a tiding of the last couple of days (its Spoken lines: the fiddle last night, the
    /// troll at the bridge), once each; null when there is nothing to say or they have said it.
    /// </summary>
    public static string SpokenBy(ResidentDefinition who)
    {
        SettlementState home = GameSession.Home;
        if (who == null || home == null || HavenVisit.IsVisiting)
        {
            return null;
        }

        IReadOnlyList<(string id, Vector3 at, int day)> pins = home.TidingPins;
        for (int i = pins.Count - 1; i >= 0; i--)
        {
            if (home.DaysPassed - pins[i].day > 2)
            {
                break;
            }

            HavenTidingDefinition tiding = HavenTidingSettings.Current.Find(pins[i].id);
            string key = who.Id + "|" + pins[i].id + "|" + pins[i].day;
            if (tiding == null || tiding.Spoken.Count == 0 || Said.Contains(key))
            {
                continue;
            }

            Said.Add(key);
            return tiding.Spoken[CompanionBond.StableIndex(who.Id + tiding.Id, tiding.Spoken.Count)];
        }

        return null;
    }

    // ----- The decision (co-op: made where the Haven is kept) -----

    /// <summary>The waiting tiding answered: "tiding id|answer index".</summary>
    [HavenDecision("haven.tiding")]
    private static HavenDecisions.Outcome Decide(string args)
    {
        // A tiding is the keeper's own: it pays from their chests and may start their story. A friend's request (a stale card, a
        // forwarded answer) is refused, whatever the screens show (review 2026-12-01).
        if (HavenDecisions.AskedBy.HasValue)
        {
            return HavenDecisions.Outcome.Refused("That is for the keeper of this Haven to answer.");
        }

        string[] parts = (args ?? "").Split('|');
        SettlementState home = GameSession.Home;
        if (parts.Length != 2 || home.TidingWaiting != parts[0] || !int.TryParse(parts[1], out int index))
        {
            return HavenDecisions.Outcome.Refused("That has passed.");
        }

        HavenTidingSettings settings = HavenTidingSettings.Current;
        HavenTidingDefinition tiding = settings.Find(parts[0]);
        HavenTidingChoice choice = tiding != null && index >= 0 && index < tiding.Choices.Count ? tiding.Choices[index] : null;
        string why = WhyNot(choice, GameSession.Stash);
        if (why != null)
        {
            return HavenDecisions.Outcome.Refused(why);
        }

        string said = Answer(home, GameSession.Stash, settings, index, home.DaysPassed * 31 + index, HavenTidingsDirector.DayHour(AtmosphereConditions.Hour));
        if (said == null)
        {
            return HavenDecisions.Outcome.Refused("That has passed.");
        }

        HavenLog.Note($"{tiding.DisplayName}: {said}", tiding.Icon, ownHaven: true);
        return HavenDecisions.Outcome.Made(said);
    }
}
