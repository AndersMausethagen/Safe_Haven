using System.Collections.Generic;
using System.Text;

/// <summary>What a resident ate this morning. Saved; 0 (Fed) is what an older save reads.</summary>
public enum ResidentMeal
{
    Fed = 0,
    WellFed = 1,
    Hungry = 2,
}

/// <summary>
/// The Haven's people eat (the user, 2026-11-22: "We should have the NPC's require food ... This will make farming useful and have a
/// sink", and then: "NPC's should eat anything that's a basic food source. Like bread, berry, mushroom etc. prefering cooked and prepared
/// meals before raw materials"). Once HomeLifeSettings › Meals From stands (the Kitchen), each dawn every resident eats from the chests
/// until they have had Daily Hunger: cooked and prepared food first (bread, a baked turnip, grilled fish, a stew), the cheapest first,
/// then raw food (berries, mushrooms, turnips). Never a dish above Most Meal Tier (the player's feasts and pies are kept) nor what is
/// listed Uneaten (raw meat and fish wait for the cook). Filled on cooked food alone is well fed (+Well Fed Work), filled with raw food
/// in it fed, not filled hungry (−Hungry Work): shown in their window and on their card in the Keeper's view. Nobody starves or
/// leaves; a hungry Haven only works slower (the positive rule, Docs/EconomyAndPhases_2026-11-22.md §4.3). Before the Kitchen they feed
/// themselves. Bread is ordinary food: the player eats and carries it too. Run by <see cref="HavenDawn"/>.
/// </summary>
public static class ResidentMeals
{
    /// <summary>True once the Haven's people expect their meals from its chests (Meals From is built).</summary>
    public static bool Expected(IHavenView settlement, HomeLifeSettings settings) =>
        settlement != null && settings != null && settings.DailyHunger > 0f
        && (settings.MealsFrom == null || settlement.BuiltTier(settings.MealsFrom) > 0);

    /// <summary>Cooked or prepared food (a dish someone made), as against a raw thing to eat (berries, a turnip).</summary>
    public static bool IsPrepared(ItemDefinition item) => item != null && item.Category == ItemCategory.Consumable;

    /// <summary>True when the Haven's people would eat <paramref name="item"/>: it feeds, it is basic (no higher than Most Meal Tier),
    /// and it isn't one left for the cook (Uneaten).</summary>
    public static bool IsFood(ItemDefinition item, HomeLifeSettings settings)
    {
        if (item == null || item.HungerRestore <= 0f || item.Tier > settings.MostMealTier
            || (item.Category != ItemCategory.Consumable && item.Category != ItemCategory.Material))
        {
            return false;
        }

        foreach (ItemDefinition kept in settings.Uneaten)
        {
            if (kept == item)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The foods in <paramref name="chests"/> in the order they are eaten: prepared before raw, then the cheapest, then the most filling.
    /// </summary>
    public static List<ItemDefinition> FoodsIn(ItemContainer chests, HomeLifeSettings settings)
    {
        var foods = new List<ItemDefinition>();
        for (int i = 0; i < chests.SlotCount; i++)
        {
            ItemStack stack = chests.GetSlot(i);
            if (!stack.IsEmpty && !foods.Contains(stack.Item) && IsFood(stack.Item, settings))
            {
                foods.Add(stack.Item);
            }
        }

        foods.Sort((a, b) =>
        {
            int prepared = IsPrepared(b).CompareTo(IsPrepared(a));
            if (prepared != 0)
            {
                return prepared;
            }

            int value = a.Value.CompareTo(b.Value);
            return value != 0 ? value : b.HungerRestore.CompareTo(a.HungerRestore);
        });
        return foods;
    }

    /// <summary>
    /// Breakfast at dawn: each resident eats from <paramref name="chests"/> and is marked well fed, fed or hungry. Returns the line told
    /// (what was eaten, who went short), or null when meals aren't expected yet or there is nobody.
    /// </summary>
    public static string Eat(SettlementState settlement, ItemContainer chests, HomeLifeSettings settings) => Eat(settlement, chests, settings, null);

    /// <summary>
    /// The same, leaving out those <paramref name="fetchOwn"/> says fetch their own (at home, a resident whose body is here walks to a
    /// chest for it after waking: <see cref="EatOne"/>, the user, 2026-11-30: "no items should teleport").
    /// </summary>
    public static string Eat(SettlementState settlement, ItemContainer chests, HomeLifeSettings settings, System.Func<ResidentRecord, bool> fetchOwn)
    {
        if (!Expected(settlement, settings) || chests == null || settlement.Residents.Count == 0)
        {
            return null;
        }

        var eaten = new Dictionary<ItemDefinition, int>();
        var order = new List<ItemDefinition>();
        var hungry = new List<string>();
        var treated = new List<string>();
        int wellFed = 0;
        foreach (ResidentRecord record in settlement.Residents)
        {
            // Away on a foray, they eat what they took for the road; their meal stands as it was.
            if (record == null || record.Resident == null || record.IsAway || (fetchOwn != null && fetchOwn(record)))
            {
                continue;
            }

            List<ItemAmount> ate = EatOne(settlement, record, chests, settings, out bool treat);
            foreach (ItemAmount one in ate)
            {
                if (!eaten.ContainsKey(one.Item))
                {
                    order.Add(one.Item);
                }

                eaten.TryGetValue(one.Item, out int n);
                eaten[one.Item] = n + one.Amount;
            }

            if (treat)
            {
                treated.Add(record.Resident.DisplayName);
            }

            if (record.Meal == ResidentMeal.Hungry)
            {
                hungry.Add(record.Resident.DisplayName);
            }

            wellFed += record.Meal == ResidentMeal.WellFed ? 1 : 0;
        }

        if (order.Count == 0 && hungry.Count == 0 && treated.Count == 0)
        {
            return null;
        }

        return Words(order, eaten, wellFed, treated, hungry, settings);
    }

    /// <summary>Whether <paramref name="record"/> has yet to have today's breakfast (meals expected, at home, not eaten since dawn).</summary>
    public static bool BreakfastDue(IHavenView settlement, ResidentRecord record, HomeLifeSettings settings) =>
        record != null && !record.IsAway && Expected(settlement, settings) && record.DeedOf(BreakfastDeed) - 1 < settlement.DaysPassed;

    /// <summary>
    /// One resident's breakfast from <paramref name="chests"/>: their favourite when it is due, then food until Daily Hunger, cooked first;
    /// marked well fed, fed or hungry, and today's breakfast noted as had. Returns what they ate, in order.
    /// </summary>
    public static List<ItemAmount> EatOne(SettlementState settlement, ResidentRecord record, ItemContainer chests, HomeLifeSettings settings, out bool treated)
    {
        treated = false;
        var ate = new List<ItemAmount>();
        if (record == null || record.Resident == null || chests == null)
        {
            return ate;
        }

        record.ForgetDeed(BreakfastDeed);
        record.AddDeed(BreakfastDeed, settlement.DaysPassed + 1);
        List<ItemDefinition> foods = FoodsIn(chests, settings);
        float daily = DailyHunger(settlement, settings);
        var eaten = new Dictionary<ItemDefinition, int>();
        var order = new List<ItemDefinition>();
        float had = 0f;
        bool raw = false;
        // Their favourite dish first, when the chests hold it and it is food they may eat (Docs/PeopleSystemReview_2026-11-23.md §2.6).
        // A treat: once in Favourite Every Days, and never the last Favourite Keeps of it, which stay the player's.
        ItemDefinition favourite = record.Resident.FavouriteDish;
        int lastHad = record.DeedOf(FavouriteDeed) - 1;
        bool due = lastHad < 0 || settlement.DaysPassed - lastHad >= settings.FavouriteEveryDays;
        if (favourite != null && due && foods.Contains(favourite) && chests.Count(favourite) > settings.FavouriteKeeps && chests.Remove(favourite, 1) > 0)
        {
            record.ForgetDeed(FavouriteDeed);
            record.AddDeed(FavouriteDeed, settlement.DaysPassed + 1);
            treated = true;
            had += favourite.HungerRestore;
            raw |= !IsPrepared(favourite);
            order.Add(favourite);
            eaten[favourite] = 1;
            record.Feel(FavouriteFeeling, settlement.DaysPassed);
        }

        while (had < daily)
        {
            ItemDefinition food = TakeFirst(chests, foods);
            if (food == null)
            {
                break;
            }

            had += food.HungerRestore;
            raw |= !IsPrepared(food);
            if (!eaten.ContainsKey(food))
            {
                order.Add(food);
            }

            eaten.TryGetValue(food, out int n);
            eaten[food] = n + 1;
        }

        record.Meal = had < daily ? ResidentMeal.Hungry : raw ? ResidentMeal.Fed : ResidentMeal.WellFed;
        foreach (ItemDefinition food in order)
        {
            PlaytestLogger.Note(PlaytestLog.Eaten, food.Id, eaten[food], record.Meal == ResidentMeal.Hungry ? "hungry 1" : "hungry 0");
            StoreFlows.Used(food, eaten[food]);
            ate.Add(new ItemAmount(food, eaten[food]));
        }

        return ate;
    }

    // The morning's line: what was eaten, who was well fed, treated or hungry.
    private static string Words(List<ItemDefinition> order, Dictionary<ItemDefinition, int> eaten, int wellFed, List<string> treated,
        List<string> hungry, HomeLifeSettings settings)
    {
        var said = new StringBuilder();
        if (order.Count > 0)
        {
            var parts = new List<string>();
            foreach (ItemDefinition food in order)
            {
                parts.Add($"{eaten[food]} {food.DisplayName}");
            }

            said.Append("Breakfast: ").Append(string.Join(", ", parts)).Append(" eaten");
            said.Append(wellFed > 0 ? $"; {wellFed} well fed on cooked food (+{settings.WellFedWork * 100f:0}% work)." : ".");
        }

        if (treated.Count > 0)
        {
            said.Append(said.Length > 0 ? " " : "").Append($"A favourite for {Join(treated)}.");
        }

        if (hungry.Count > 0)
        {
            said.Append(said.Length > 0 ? " " : "").Append($"Not enough to eat for {Join(hungry)}: hungry today ({-settings.HungryWork * 100f:0}% work). ")
                .Append("Cooked food goes furthest: bread is baked from flour at the Kitchen.");
        }

        return said.ToString();
    }

    /// <summary>What each of the Haven's people eats at breakfast: Daily Hunger, moved by its customs (Feast Nights more, Lean Larders
    /// less: HavenCustoms.HungerShare), never below a tenth of it.</summary>
    public static float DailyHunger(IHavenView here, HomeLifeSettings settings) =>
        settings.DailyHunger * UnityEngine.Mathf.Max(0.1f, 1f + HavenCustoms.HungerShare(here));

    /// <summary>The feeling their favourite dish at breakfast leaves, for the day (ResidentSpirits).</summary>
    public const string FavouriteFeeling = "dish";

    // The day they last had their favourite, plus one (a deed, saved): favourites are a treat every few days.
    private const string FavouriteDeed = "favourite-day";

    // The day they last had breakfast, plus one (a deed, saved): at home each fetches their own (ResidentLife), so a save mid-morning
    // neither skips it nor gives it twice.
    private const string BreakfastDeed = "breakfast-day";

    /// <summary>How much faster (or slower) this resident works for what they ate this morning; 0 before meals are expected.</summary>
    public static float WorkBonus(ResidentRecord record) => WorkBonus(record, GameSession.Here);

    /// <summary>The same, in <paramref name="here"/> (tests).</summary>
    public static float WorkBonus(ResidentRecord record, IHavenView here)
    {
        HomeLifeSettings settings = HomeLifeSettings.Current;
        if (record == null || !Expected(here, settings))
        {
            return 0f;
        }

        return record.Meal == ResidentMeal.WellFed ? settings.WellFedWork * (1f + FedWell(here, settings)) : record.Meal == ResidentMeal.Hungry ? -settings.HungryWork : 0f;
    }

    /// <summary>What a cook who feeds people well adds to everyone's Well Fed (a Proud Cook at the Kitchen: ResidentTraits, FeedsWell), as a
    /// share. Asked every frame by station speeds: indexed, no garbage.</summary>
    public static float FedWell(IHavenView here, HomeLifeSettings settings)
    {
        if (here == null || settings.MealsFrom == null)
        {
            return 0f;
        }

        float more = 0f;
        IReadOnlyList<ResidentRecord> people = here.Residents;
        ResidentDefinition along = ResidentsOut.Along;
        for (int i = 0; i < people.Count; i++)
        {
            // A cook at work now (ResidentsOut.AtWork): away alone was asked here, so a paused cook still fed everyone well.
            ResidentRecord cook = people[i];
            if (cook.Job != null && cook.Job.Workplace == settings.MealsFrom && ResidentsOut.AtWork(here, cook, along))
            {
                more += ResidentTraits.Sum(cook, TraitEffectKind.FeedsWell);
            }
        }

        return UnityEngine.Mathf.Max(0f, more);
    }

    /// <summary>Their meal in words, for their window and their card: empty before meals are expected.</summary>
    public static string Describe(ResidentRecord record)
    {
        HomeLifeSettings settings = HomeLifeSettings.Current;
        if (record == null || !Expected(GameSession.Here, settings))
        {
            return "";
        }

        return record.Meal == ResidentMeal.WellFed ? $"Well fed: cooked food this morning (+{settings.WellFedWork * 100f:0}% work)."
            : record.Meal == ResidentMeal.Hungry ? $"Hungry: not enough in the chests to eat this morning ({-settings.HungryWork * 100f:0}% work)."
            : "Fed. Cooked food alone (bread, a stew, grilled fish) would make them well fed.";
    }

    /// <summary>The hunger the basic food in <paramref name="chests"/> would still the Haven's people with, all told.</summary>
    public static float HungerIn(ItemContainer chests, HomeLifeSettings settings)
    {
        float hunger = 0f;
        foreach (ItemDefinition food in FoodsIn(chests, settings))
        {
            hunger += food.HungerRestore * chests.Count(food);
        }

        return hunger;
    }

    /// <summary>Takes <paramref name="hunger"/>'s worth of food from <paramref name="chests"/> in the order they eat it (cooked first):
    /// food for the road (Forays). Returns the hunger taken.</summary>
    public static float TakeFood(ItemContainer chests, float hunger, HomeLifeSettings settings)
    {
        List<ItemDefinition> foods = FoodsIn(chests, settings);
        float taken = 0f;
        while (taken < hunger)
        {
            ItemDefinition food = TakeFirst(chests, foods);
            if (food == null)
            {
                break;
            }

            taken += food.HungerRestore;
        }

        return taken;
    }

    private static ItemDefinition TakeFirst(ItemContainer chests, List<ItemDefinition> foods)
    {
        while (foods.Count > 0)
        {
            ItemDefinition food = foods[0];
            if (chests.Count(food) > 0 && chests.Remove(food, 1) > 0)
            {
                return food;
            }

            foods.RemoveAt(0);
        }

        return null;
    }

    private static string Join(List<string> names) =>
        names.Count <= 1 ? string.Join("", names) : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];
}

/// <summary>A dawn in one's own Haven, at home or passed while away: the day counts, the people eat (ResidentMeals), the lands turn.</summary>
public static class HavenDawn
{
    /// <summary>The hour of day a dawn passes (Seasons at home, DayNightCycle while away): the day count turns then.</summary>
    public const float Hour = 6f;

    public static void Pass()
    {
        SettlementState home = GameSession.Home;
        home.PassDay();
        // A foray's bruises heal overnight (Forays).
        foreach (ResidentRecord record in home.Residents)
        {
            record.Bruised = false;
        }

        // At home, whoever is here fetches their own from a chest after waking (ResidentLife: the user, 2026-11-30, "no items should
        // teleport"); the rest (away, a dawn passed on a raid) eat now.
        bool atHome = Place.AtHome && !HavenVisit.IsVisiting;
        string breakfast = ResidentMeals.Eat(home, GameSession.Stash != null ? GameSession.Stash.Items : null, HomeLifeSettings.Current,
            record => atHome && ResidentLife.Of(record.Resident) != null);
        if (!string.IsNullOrEmpty(breakfast))
        {
            GameMessages.Post(breakfast, breakfast.Contains("Not enough to eat") ? MessageKind.Warning : MessageKind.Info);
        }

        global::Territory.Turn(true);
        // The people's own day: feelings, friendships, inspired mornings (PeopleDay).
        PeopleDay.Dawn(home);
        // The keeper's rule: hurt walls, gates and traps ordered mended from the chests, once home has settled (WallMending).
        WallMending.Dawn();

        // The keeper's log (HavenLog): who went hungry, who woke inspired.
        var hungry = new List<string>();
        foreach (ResidentRecord record in home.Residents)
        {
            if (record?.Resident == null || record.IsAway)
            {
                continue;
            }

            if (record.Meal == ResidentMeal.Hungry && ResidentMeals.Expected(home, HomeLifeSettings.Current))
            {
                hungry.Add(record.Resident.DisplayName);
            }

            if (record.Inspiration != Inspiration.None && record.InspiredOn == home.DaysPassed)
            {
                HavenLog.Note($"{record.Resident.DisplayName} woke inspired: {Inspirations.NameOf(record.Inspiration).ToLowerInvariant()}.", "Spark", ownHaven: true);
            }
        }

        if (hungry.Count > 0)
        {
            HavenLog.Note($"Not enough to eat at breakfast for {KeeperReadouts.Names(hungry)}.", "Pot", ownHaven: true);
        }

        // How the Haven stands this morning, after breakfast: its history (HavenHistory, the overview's trends).
        HavenHistory.Record(home);
    }
}
