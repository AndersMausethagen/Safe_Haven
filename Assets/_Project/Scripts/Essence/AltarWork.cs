using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One thing that can be done to a subject at the altar: a level, an enchantment or a rank.</summary>
public sealed class AltarOffer
{
    public string Title = "";
    /// <summary>One line for its row.</summary>
    public string Detail = "";
    /// <summary>What it does, in rich text, for the panel beside the list.</summary>
    public string Effect = "";
    /// <summary>The word on the button.</summary>
    public string Verb = "";
    public RepairCost Cost = new RepairCost();
    /// <summary>Already done to the subject.</summary>
    public bool Done;
    /// <summary>Why it can't be done now, in words for the player, or null when it can.</summary>
    public string Problem;
    /// <summary>Pays and does it.</summary>
    public Action Apply;
    /// <summary>Its own picture (an enchantment's painted icon), or null: the window shows the subject's.</summary>
    public Sprite Picture;
    /// <summary>What it is, for its frame's colour (Docs/AltarUXResearch_2026-11-28.md).</summary>
    public AltarOfferKind Kind;
    /// <summary>How big its moment is when it is done: a step, a working that matters, or a great one.</summary>
    public AltarMoment Moment;
    /// <summary>Its name alone, for the stage's title and the line when it is done ("Sure-Handed"); empty: the window uses Effect.</summary>
    public string Name = "";
    /// <summary>What it does, short, as before → after where it raises something (rich text).</summary>
    public string Summary = "";
    /// <summary>A line of lore and the small print under it (what it fits, who carves it), muted.</summary>
    public string Lore = "";
}

/// <summary>
/// An offer's kind at the altar, read by its frame: a plain one, a great one, a cursed one, a relic's, not yet known, or empowering
/// moved between two pieces (not a step of the piece's own levels).
/// </summary>
public enum AltarOfferKind
{
    Plain = 0,
    Great = 1,
    Cursed = 2,
    Relic = 3,
    Unknown = 4,
    Reforge = 5,
}

/// <summary>How much ceremony a working gets (Diablo IV: a short pulse for a step, the long reveal only for what matters).</summary>
public enum AltarMoment
{
    Small = 0,
    Large = 1,
    Milestone = 2,
}

/// <summary>Something at the altar to work on: a piece of gear or a skill, with what can be done to it.</summary>
public sealed class AltarSubject
{
    public string Title = "";
    public string Detail = "";
    public Sprite Icon;
    /// <summary>What it is, for the hover (HoverTips): the skill, or the piece of gear's item.</summary>
    public UnityEngine.Object Thing;
    public readonly List<AltarOffer> Offers = new List<AltarOffer>();
}

/// <summary>
/// What can be done at the Purification Altar and doing it (GDD §13.5, §16.4): purifying, empowering gear, enchanting it and
/// deepening skills. Everything is deterministic: an offer says what it costs and what it does, and never fails or wastes
/// essence. Costs are paid from the MaterialPool, so at home storage counts. AltarWindow draws what this returns.
/// </summary>
public static class AltarWork
{
    private static readonly string[] Numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" };

    private readonly struct Held
    {
        public readonly ItemContainer Container;
        public readonly int Slot;
        public readonly string Place;

        public Held(ItemContainer container, int slot, string place)
        {
            Container = container;
            Slot = slot;
            Place = place;
        }

        public ItemStack Stack => Container.GetSlot(Slot);
    }

    public static string Roman(int rank) => rank >= 1 && rank <= Numerals.Length ? Numerals[rank - 1] : rank.ToString();

    // ----- Purifying -----

    /// <summary>
    /// How many batches can be queued at the altar now: as many as there is room for and Cursed Essence to pay for, and none while nobody
    /// holds the Alchemist's job. One who holds it but is away or resting can be queued for: the altar waits for them (the purifying asks
    /// HasWorker, at work now), and <paramref name="why"/> says so. The window's buttons and Purify both ask this: the window kept its own
    /// sum, without the guard against a batch of nothing (review 2026-11-27).
    /// </summary>
    public static int Queueable(GameObject user, out string why)
    {
        SettlementSettings settings = SettlementSettings.Current;
        string job = settings.PurifierJob != null ? settings.PurifierJob.DisplayName : "someone";
        ResidentRecord holder = null;
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record != null && settings.PurifierJob != null && record.Job == settings.PurifierJob)
            {
                holder = record;
                break;
            }
        }

        if (holder == null)
        {
            why = $"The altar is cold. It needs a resident working as the {job}.";
            return 0;
        }

        why = GameSession.Here.HasWorker(settings.PurifierJob) ? null
            : $"{(holder.Resident != null ? holder.Resident.DisplayName : "The " + job)} is away or resting: the altar waits for them.";
        int room = settings.MaxQueuedBatches - GameSession.Here.PurificationQueued;
        // As many as there is room for AND essence to pay for: "Purify all" asked for the whole queue's room and, with less Cursed
        // than that, paid for nothing and did nothing (the user's playtest, 2026-11-21).
        int affordable = settings.CursedPerBatch > 0 ? MaterialPool.For(user).Have(settings.CursedEssence) / settings.CursedPerBatch : 0;
        return Mathf.Max(0, Mathf.Min(room, affordable));
    }

    /// <summary>Queues batches at the altar, paying their Cursed Essence now. Returns false when it can't.</summary>
    public static bool Purify(GameObject user, int batches)
    {
        SettlementSettings settings = SettlementSettings.Current;
        batches = Mathf.Min(batches, Queueable(user, out _));
        int cost = batches * settings.CursedPerBatch;
        var price = new[] { new ResourceAmount(settings.CursedEssence, cost) };
        if (batches <= 0 || !MaterialPool.For(user).TrySpend(price))
        {
            return false;
        }

        // A visitor's essence goes on their friend's altar (HavenDecisions).
        return HavenDecisions.Do("altar.purify", batches.ToString(System.Globalization.CultureInfo.InvariantCulture), price);
    }

    [HavenDecision("altar.purify")]
    private static HavenDecisions.Outcome QueueAtAltar(string count)
    {
        SettlementSettings settings = SettlementSettings.Current;
        int room = settings.MaxQueuedBatches - GameSession.Here.PurificationQueued;
        if (!int.TryParse(count, out int batches) || batches <= 0 || batches > room)
        {
            return HavenDecisions.Outcome.Refused("The altar has no room for that much now: your essence is back in your bag.");
        }

        // Made only in the game that keeps the Haven (HavenDecisions.Do), where one's own is the one here.
        GameSession.Home.QueuePurification(batches, settings.MaxQueuedBatches);
        return HavenDecisions.Outcome.Made($"The altar takes {batches * settings.CursedPerBatch} {settings.CursedEssence.DisplayName}.");
    }

    // ----- Empowering -----

    /// <summary>
    /// The gear in reach that can be empowered, with a level offered for each step, then the empowering it can take from a lower-tier
    /// piece of its kind in reach or give to a higher-tier one (MoveOffer).
    /// </summary>
    public static List<AltarSubject> Empowering(GameObject user)
    {
        var subjects = new List<AltarSubject>();
        EssenceSettings settings = EssenceSettings.Current;
        ResourceDefinition purified = SettlementSettings.Current.PurifiedEssence;
        var crafting = user != null ? user.GetComponent<PlayerCrafting>() : null;
        List<Held> gear = Gear(user);
        foreach (Held held in gear)
        {
            ItemStack stack = held.Stack;
            if (!GearPower.CanEmpower(stack.Item))
            {
                continue;
            }

            AltarSubject subject = Subject(held);
            RecipeDefinition recipe = crafting != null ? Repairs.RecipeFor(stack.Item, crafting.Recipes) : null;
            for (int i = 1; i <= settings.EmpowerLevels.Count; i++)
            {
                int level = i;
                List<StatBonus> bonuses = GearPower.EmpowerBonuses(stack.Item, level, settings);
                var offer = new AltarOffer
                {
                    Title = $"+{level}",
                    Detail = ItemTooltipView.DescribeBonuses(bonuses),
                    Effect = $"<b>{stack.Item.DisplayName} +{level}</b>{Lines(bonuses)}",
                    Verb = $"Empower to +{level}",
                    Cost = GearPower.EmpowerCost(stack.Item, level, recipe, purified, settings),
                    Done = level <= stack.Empower,
                    // The first level is a step; the higher ones matter more, the last is a milestone.
                    Moment = level >= settings.EmpowerLevels.Count ? AltarMoment.Milestone : level > 1 ? AltarMoment.Large : AltarMoment.Small,
                    Name = $"{stack.Item.DisplayName} +{level}",
                    // Before → after (Monster Hunter, Elden Ring): what the piece has now, then this level (review: the level below
                    // the one picked read as "now" when the piece hadn't reached it).
                    Summary = stack.Empower > 0 && stack.Empower < level
                        ? $"<color=#{Hex(UIStyle.Current.Muted)}>{ItemTooltipView.DescribeBonuses(GearPower.EmpowerBonuses(stack.Item, stack.Empower, settings))}</color>  →  <color=#{Hex(UIStyle.Current.Good)}>{ItemTooltipView.DescribeBonuses(bonuses)}</color>"
                        : level <= stack.Empower ? $"<color=#{Hex(UIStyle.Current.Good)}>{ItemTooltipView.DescribeBonuses(bonuses)}</color>"
                        : $"<color=#{Hex(UIStyle.Current.Muted)}>nothing</color>  →  <color=#{Hex(UIStyle.Current.Good)}>{ItemTooltipView.DescribeBonuses(bonuses)}</color>",
                    // Said where the essence is put in, so a piece about to be outgrown is still worth it (items-3: players stopped
                    // investing until the last tier). Two short lines at most: the lore's box is small.
                    Lore = "The essence is worked into what it was made from. Later, its levels can move to better gear.",
                };
                offer.Problem = offer.Done ? "It already holds this." : level > stack.Empower + 1 ? $"Reach +{stack.Empower + 1} first." : Missing(user, offer.Cost);
                ItemDefinition priced = stack.Item;
                offer.Apply = () => Empower(user, held, priced, level, offer.Cost);
                subject.Offers.Add(offer);
            }

            // After its own levels, so the pips and the first open step stay the levels'.
            foreach (Held other in gear)
            {
                if (GearPower.CanReforge(other.Stack, stack))
                {
                    subject.Offers.Add(MoveOffer(user, other, held, crafting, purified, settings, true));
                }
                else if (GearPower.CanReforge(stack, other.Stack))
                {
                    subject.Offers.Add(MoveOffer(user, held, other, crafting, purified, settings, false));
                }
            }

            subjects.Add(subject);
        }

        return subjects;
    }

    // ----- Moving empowering (Docs/GameplaySystemsAnalysis_2026-12-10.md items-3, the user's answer 16) -----

    /// <summary>
    /// Moving <paramref name="from"/>'s empowering onto <paramref name="to"/>, a higher-tier piece of its kind, offered on either piece
    /// (<paramref name="onTarget"/>: on the one that takes it). The new piece reaches the old one's level for the reforge share of what
    /// those levels cost on it; the old piece goes back to +0. Each keeps its own enchantment: moving one would bypass the once rule and
    /// the carving's knowledge and skill, and the decision moved only the levels.
    /// </summary>
    private static AltarOffer MoveOffer(GameObject user, Held from, Held to, PlayerCrafting crafting, ResourceDefinition purified,
        EssenceSettings settings, bool onTarget)
    {
        ItemStack source = from.Stack;
        ItemStack target = to.Stack;
        int level = source.Empower;
        // Each piece by its own name and where it is, not its item's (review): two copies of one item can differ in quality, enchantment
        // and place, and levels moved onto the wrong one can't move sideways back (CanReforge only goes up a tier). Without the +N, which
        // the row's title and the stage's before → after already say, so the place still fits on the row.
        string sourceName = source.WithEmpower(0).DisplayName, targetName = target.WithEmpower(0).DisplayName;
        RecipeDefinition recipe = crafting != null ? Repairs.RecipeFor(target.Item, crafting.Recipes) : null;
        List<StatBonus> bonuses = GearPower.EmpowerBonuses(target.Item, level, settings);
        string good = Hex(UIStyle.Current.Good), muted = Hex(UIStyle.Current.Muted);
        string now = target.Empower > 0 ? ItemTooltipView.DescribeBonuses(GearPower.EmpowerBonuses(target.Item, target.Empower, settings)) : "nothing";
        string terms = $"{Mathf.RoundToInt(settings.ReforgeShare * 100f)}% of what new levels cost. " +
                       $"{(onTarget ? "The old piece" : "This piece")} goes back to +0. Enchantments stay where they are.";
        // The other piece: the stage's title names the one that takes the levels, so its line under it says where that one is, or (on the
        // new piece's own page) which piece gives them.
        string other = onTarget ? $"From {sourceName} · {from.Place}" : to.Place;
        var offer = new AltarOffer
        {
            Title = onTarget ? $"Take +{level}" : $"Move +{level}",
            Detail = onTarget ? $"From {sourceName} · {from.Place}" : $"To {targetName} · {to.Place}",
            Effect = $"<b>{targetName} +{level}</b>{Lines(bonuses)}\n\n<alpha=#AA>{terms}",
            Verb = onTarget ? $"Take +{level}" : $"Move +{level}",
            Cost = GearPower.ReforgeCost(target.Item, target.Empower, level, recipe, purified, settings),
            // The piece the levels go to: on the old piece's page, its row and the stage show where they go.
            Picture = onTarget ? null : target.Item.Icon,
            Kind = AltarOfferKind.Reforge,
            Moment = level >= settings.EmpowerLevels.Count ? AltarMoment.Milestone : AltarMoment.Large,
            Name = $"{targetName} +{level}",
            Summary = $"<color=#{muted}>{other}</color>\n<color=#{muted}>{now}</color>  →  <color=#{good}>{ItemTooltipView.DescribeBonuses(bonuses)}</color>",
            Lore = $"<size=85%>{terms}</size>",
        };
        offer.Problem = Missing(user, offer.Cost);
        offer.Apply = () => Move(user, from, source, to, target, offer.Cost, $"+{level} moved from {sourceName} to {targetName}.");
        return offer;
    }

    // Both pieces as priced and named (ItemStack.SameKind: item, level, quality, maker, enchantment): the window reads the slots again
    // only twice a second, and a piece swapped in meanwhile must not take or give levels at another piece's price (as Empower), nor
    // another copy of the item take the levels its row didn't name.
    private static void Move(GameObject user, Held from, ItemStack pricedSource, Held to, ItemStack pricedTarget, RepairCost cost, string said)
    {
        ItemStack source = from.Stack;
        ItemStack target = to.Stack;
        if (source.IsEmpty || target.IsEmpty || !source.SameKind(pricedSource) || !target.SameKind(pricedTarget)
            || !GearPower.CanReforge(source, target) || !MaterialPool.For(user).TrySpend(cost.Resources, cost.Items))
        {
            return;
        }

        int level = source.Empower;
        ItemDefinition fromItem = source.Item, toItem = target.Item;
        to.Container.SetSlot(to.Slot, target.WithEmpower(level));
        from.Container.SetSlot(from.Slot, source.WithEmpower(0));
        // One working at the altar: Runecraft's practice once, at the new piece's tier.
        Inscriptions.Practise(toItem.Tier, EssenceSettings.Current.EmpowerWork);
        // The new piece is empowered to the level (an "empower an iron piece" step counts it); the row beside it says it was moved.
        GameEvents.Raise(new GameEvent(GameEventKind.Empowered, toItem, level, user));
        PlaytestLogger.Note(PlaytestLog.Reforged, toItem.name, level, fromItem.name);
        Finished(user, said);
    }

    // The piece priced is the one worked: the window reads the slot again only twice a second, and a piece swapped into it meanwhile
    // was empowered at the old piece's price, or had its carving replaced unseen.
    private static void Empower(GameObject user, Held held, ItemDefinition priced, int level, RepairCost cost)
    {
        ItemStack stack = held.Stack;
        if (stack.IsEmpty || stack.Item != priced || stack.Empower != level - 1 || !MaterialPool.For(user).TrySpend(cost.Resources, cost.Items))
        {
            return;
        }

        held.Container.SetSlot(held.Slot, stack.WithEmpower(level));
        // Work at the altar is Runecraft's practice (Docs/EnchantingResearch.md #4).
        Inscriptions.Practise(stack.Item.Tier, EssenceSettings.Current.EmpowerWork);
        GameEvents.Raise(new GameEvent(GameEventKind.Empowered, stack.Item, level, user));
        Finished(user, $"{stack.Item.DisplayName} is empowered to +{level}.");
    }

    // ----- Enchanting -----

    /// <summary>
    /// The gear in reach that takes an enchantment, with every enchantment that fits it: the known ones to carve, then the unknown
    /// ones greyed with where their inscriptions are found, so each is a goal (Docs/EnchantingResearch.md #8).
    /// </summary>
    public static List<AltarSubject> Enchanting(GameObject user)
    {
        var subjects = new List<AltarSubject>();
        var fitting = new List<EnchantmentDefinition>();
        foreach (Held held in Gear(user))
        {
            ItemStack stack = held.Stack;
            // A relic's power can't be undone here: losing it to a misclick would be the worst loss in the game.
            if (stack.Enchantment != null && stack.Enchantment.IsRelic)
            {
                continue;
            }

            AltarSubject subject = Subject(held);
            fitting.Clear();
            foreach (EnchantmentDefinition enchantment in EssenceSettings.Current.Enchantments)
            {
                if (enchantment != null && enchantment.Fits(stack.Item))
                {
                    fitting.Add(enchantment);
                }
            }

            // Known first, by tier; then the unknown, by tier, so the next goals sit at the top of what is left.
            fitting.Sort((a, b) =>
            {
                int known = GameSession.Progress.Knows(b).CompareTo(GameSession.Progress.Knows(a));
                return known != 0 ? known : a.Tier != b.Tier ? a.Tier.CompareTo(b.Tier) : string.CompareOrdinal(a.DisplayName, b.DisplayName);
            });
            foreach (EnchantmentDefinition enchantment in fitting)
            {
                subject.Offers.Add(EnchantOffer(user, held, stack, enchantment));
            }

            if (subject.Offers.Count > 0)
            {
                subjects.Add(subject);
            }
        }

        return subjects;
    }

    // Where an enchantment's inscription comes from, in a word, for its row.
    private static string SourceWord(EnchantmentSource source) => source switch
    {
        EnchantmentSource.CarvedStone => "a carved stone",
        EnchantmentSource.Elite => "an elite",
        EnchantmentSource.Boss => "a great foe",
        EnchantmentSource.Found => "caches and strange places",
        _ => "known from the start",
    };

    private static AltarOffer EnchantOffer(GameObject user, Held held, ItemStack stack, EnchantmentDefinition enchantment)
    {
        UIStyle style = UIStyle.Current;
        bool cursed = enchantment.School == EssenceSchool.Cursed;
        bool known = GameSession.Progress.Knows(enchantment);
        string tags = (enchantment.IsGreat ? $"  <size=75%><color=#{Hex(style.Accent)}>Great</color></size>" : "")
                      + (cursed ? $"  <size=75%><color=#{Hex(style.Danger)}>Cursed</color></size>" : "");
        string effects = Effects(enchantment);
        string what = enchantment.Bonuses.Count > 0 ? ItemTooltipView.DescribeBonuses(enchantment.Bonuses) : "";
        string once = OnceNote(user, held, enchantment);
        bool canCarve = Inscriptions.CanCarve(enchantment, out bool byCarver, out string skillProblem);
        ResidentRecord carver = byCarver ? Inscriptions.Carver() : null;
        var offer = new AltarOffer
        {
            Title = known ? enchantment.DisplayName + tags : $"<alpha=#88>{enchantment.DisplayName}{tags}",
            // An unknown one's row names its source in a word (the whole hint is on the stage): the long hint was cut mid-word.
            Detail = known ? (what.Length > 0 ? what : StripTags(effects)) : $"Not known · {SourceWord(enchantment.Source)}, tier {Roman(enchantment.Tier)}",
            Name = enchantment.DisplayName,
            Summary = (what.Length > 0 ? $"<color=#{Hex(style.Good)}>{what}</color>" : "") + (effects.Length > 0 ? (what.Length > 0 ? "\n" : "") + effects : ""),
            Lore = (string.IsNullOrWhiteSpace(enchantment.Description) ? "" : $"<i>\"{enchantment.Description.Trim()}\"</i>\n") +
                   $"<size=85%>Fits {enchantment.DescribeTargets()}." + (enchantment.RequiredRunecraft > 0 ? $" Needs Runecraft {enchantment.RequiredRunecraft}." : "") +
                   (known ? "" : $" {enchantment.SourceHint}.") + (carver != null ? $" {carver.Resident.DisplayName} carves it for you." : "") +
                   (once.Length > 0 ? " " + StripTags(once) : "") + (cursed ? " Raw Cursed Essence: stronger, and it takes its price." : "") + "</size>",
            Effect = $"<b>{enchantment.DisplayName}</b>{Lines(enchantment.Bonuses)}{(effects.Length > 0 ? "\n" + effects : "")}\n\n{enchantment.Description}" +
                     $"\n\n<alpha=#AA>Fits {enchantment.DescribeTargets()}." +
                     (enchantment.RequiredRunecraft > 0 ? $" Needs Runecraft {enchantment.RequiredRunecraft}." : "") +
                     (known ? "" : $"\nNot known yet. {enchantment.SourceHint}: its inscription teaches it, read at home.") +
                     (carver != null ? $"\n{carver.Resident.DisplayName} carves this one for you." : "") +
                     (once.Length > 0 ? "\n" + once : "") +
                     (cursed ? "\nRaw Cursed Essence: stronger, and it always takes its price." : ""),
            Verb = stack.Enchantment != null ? $"Replace {stack.Enchantment.DisplayName}" : "Enchant",
            Done = stack.Enchantment == enchantment,
            Picture = enchantment.Icon,
            Kind = !known ? AltarOfferKind.Unknown : enchantment.IsRelic ? AltarOfferKind.Relic : cursed ? AltarOfferKind.Cursed
                : enchantment.IsGreat ? AltarOfferKind.Great : AltarOfferKind.Plain,
            // An enchantment always matters; a great or cursed one is a milestone.
            Moment = enchantment.IsGreat || cursed ? AltarMoment.Milestone : AltarMoment.Large,
        };
        offer.Cost.Resources.AddRange(enchantment.Cost);
        offer.Problem = offer.Done ? "It already carries this."
            : !known ? $"Not known yet. {enchantment.SourceHint}."
            : !canCarve ? skillProblem
            : Missing(user, offer.Cost);
        ItemDefinition pricedPiece = stack.Item;
        EnchantmentDefinition carries = stack.Enchantment;
        offer.Apply = () => Enchant(user, held, pricedPiece, carries, enchantment, offer.Cost);
        return offer;
    }

    // A great enchantment's effects, one line each.
    private static string Effects(EnchantmentDefinition enchantment)
    {
        var lines = new System.Text.StringBuilder();
        foreach (RelicEffect effect in enchantment.Effects)
        {
            if (effect != null)
            {
                lines.Append(lines.Length > 0 ? "\n" : "").Append($"<color=#{Hex(UIStyle.Current.Accent)}>{effect.Describe()}</color>");
            }
        }

        return lines.ToString();
    }

    private static string StripTags(string text) => System.Text.RegularExpressions.Regex.Replace(text, "<.*?>", "");

    // "Counts once": another worn piece already gives it, so this would add nothing while both are worn.
    private static string OnceNote(GameObject user, Held held, EnchantmentDefinition enchantment)
    {
        PlayerEquipment equipment = user != null ? user.GetComponent<PlayerEquipment>() : null;
        if (equipment == null)
        {
            return "";
        }

        int except = held.Container == equipment.Gear.Slots ? held.Slot : -1;
        ItemStack carrier = GearPower.CarrierOf(equipment.Gear.Slots, enchantment, except);
        return carrier.IsEmpty ? "" : $"Counts once: your {carrier.DisplayName} already gives it.";
    }

    private static void Enchant(GameObject user, Held held, ItemDefinition priced, EnchantmentDefinition carried, EnchantmentDefinition enchantment, RepairCost cost)
    {
        ItemStack stack = held.Stack;
        if (stack.IsEmpty || stack.Item != priced || stack.Enchantment != carried || !enchantment.Fits(stack.Item) || !GameSession.Progress.Knows(enchantment)
            || !Inscriptions.CanCarve(enchantment, out bool byCarver, out _) || !MaterialPool.For(user).TrySpend(cost.Resources, cost.Items))
        {
            return;
        }

        held.Container.SetSlot(held.Slot, stack.WithEnchantment(enchantment));
        // Carving is Runecraft's practice, and the carver at home learns from every piece worked while she is there. Only a
        // piece carved for the first time teaches: carving one cheap piece over and over with two enchantments in turn was a
        // way to farm both (review 2026-11-16).
        ResidentRecord carver = Inscriptions.Carver();
        if (stack.Enchantment == null)
        {
            Inscriptions.Practise(stack.Item.Tier, EssenceSettings.Current.EnchantWork);
            if (carver != null)
            {
                carver.WorkDone += EssenceSettings.Current.WorkPerEnchanting;
                ResidentTalents.PractiseWork(carver, EssenceSettings.Current.WorkPerEnchanting, stack.Item.Tier);
            }
        }

        GameEvents.Raise(new GameEvent(GameEventKind.Enchanted, enchantment, 1, user, detail: stack.Item));
        Finished(user, byCarver && carver != null
            ? $"{carver.Resident.DisplayName} carves {enchantment.DisplayName} into your {stack.Item.DisplayName}."
            : $"{stack.Item.DisplayName} now carries {enchantment.DisplayName}.");
    }

    // ----- Deepening skills -----

    /// <summary>The skills the player knows, with a rank offered for each step.</summary>
    public static List<AltarSubject> Deepening(GameObject user)
    {
        var subjects = new List<AltarSubject>();
        var skills = user != null ? user.GetComponent<PlayerSkills>() : null;
        if (skills == null)
        {
            return subjects;
        }

        EssenceSettings settings = EssenceSettings.Current;
        ResourceDefinition purified = SettlementSettings.Current.PurifiedEssence;
        foreach (SkillDefinition skill in skills.KnownSkills)
        {
            // The weapon-art entries are the weapon's arts: nothing of theirs deepens (their cost and cooldown are the art's).
            if (skill.WeaponArt != WeaponArtSlot.None)
            {
                continue;
            }

            int rank = GameSession.Progress.RankOf(skill);
            var subject = new AltarSubject { Title = skill.DisplayName, Detail = rank > 0 ? $"Rank {Roman(rank)}" : "Not deepened", Icon = skill.Icon, Thing = skill };
            for (int i = 1; i <= settings.SkillRanks.Count; i++)
            {
                int target = i;
                EssenceSettings.SkillRank step = settings.SkillRanks[i - 1];
                string gives = $"+{step.power * 100f:0}% power, {step.cooldownCut * 100f:0}% less cooldown";
                // Its own numbers, from the rank before this one to this one, each with an arrow.
                string numbers = string.Join("\n", RankNumbers(skill, target - 1, target));
                var offer = new AltarOffer
                {
                    Title = $"Rank {Roman(target)}",
                    Detail = gives,
                    Effect = $"<b>{skill.DisplayName}, rank {Roman(target)}</b>\n<color=#{Hex(UIStyle.Current.Good)}>{gives}</color>\n\n{numbers}",
                    Verb = $"Deepen to rank {Roman(target)}",
                    Done = target <= rank,
                    Picture = skill.Icon,
                    Moment = target >= settings.SkillRanks.Count ? AltarMoment.Milestone : AltarMoment.Large,
                    Name = $"{skill.DisplayName}, rank {Roman(target)}",
                    Summary = numbers,
                    Lore = "<size=85%>Power counts for its damage, healing and buffs.</size>",
                };
                // Always essence: the practised discount (free once cast often enough) was removed (the user, 2026-12-02).
                offer.Cost.Resources.Add(new ResourceAmount(purified, step.purified));

                offer.Problem = offer.Done ? "It already holds this." : target > rank + 1 ? $"Reach rank {Roman(rank + 1)} first." : Missing(user, offer.Cost);
                offer.Apply = () => Deepen(user, skill, target, offer.Cost);
                subject.Offers.Add(offer);
            }

            AddChoices(user, skill, rank, subject);
            subjects.Add(subject);
        }

        return subjects;
    }

    /// <summary>
    /// The skill's own numbers now and at rank <paramref name="to"/>, a line each with an arrow to what it becomes (the user, 2026-12-02:
    /// "the upgraded rank should display the numbers the skill has, with a arrow pointing towards what exactly that number becomes"):
    /// damage (with the weapon in hand and the player's spell damage), healing, each buff and the cooldown. <paramref name="from"/> is the
    /// rank it holds now. Its choices count at both ends.
    /// </summary>
    public static List<string> RankNumbers(SkillDefinition skill, int from, int to)
    {
        var lines = new List<string>();
        if (skill == null)
        {
            return lines;
        }

        EssenceSettings settings = EssenceSettings.Current;
        float powerFrom = 1f + settings.PowerAt(from), powerTo = 1f + settings.PowerAt(to);
        SkillChoices.Totals choices = SkillChoices.For(skill);
        string good = UIStyle.Current != null ? UIStyle.Current.GoodHex : "#8c8";
        string Arrow(string name, string now, string then) => $"{name}  {now}  →  <color={good}>{then}</color>";

        AttackDefinition attack = skill.Attack;
        if (attack != null && (attack.BaseDamage > 0f || attack.WeaponDamageRatio > 0f))
        {
            WeaponDefinition weapon = Player.Current != null && Player.Current.TryGetComponent(out PlayerCombat combat) ? combat.Weapon : null;
            float spell = skill.IsPhysical || Player.Current == null || !Player.Current.TryGetComponent(out Combatant self) ? 1f
                : Mathf.Max(0f, 1f + self.Stats.Get(StatType.SpellDamage));
            float hit = (attack.BaseDamage + attack.WeaponDamageRatio * (weapon != null ? weapon.Damage : 0f)) * choices.Damage * skill.WeaponScale(weapon) * spell;
            lines.Add(Arrow("Damage", $"{hit * powerFrom:0}", $"{hit * powerTo:0}"));
        }

        if (skill.Heal > 0f)
        {
            lines.Add(Arrow("Healing", $"{skill.Heal * powerFrom:0}", $"{skill.Heal * powerTo:0}"));
        }

        foreach (SkillStatBuff buff in skill.Buffs)
        {
            if (buff.value > 0f)
            {
                bool fraction = buff.op == StatModifierOp.Percent || StatNames.IsFraction(buff.stat);
                string Value(float power) => fraction ? $"+{Mathf.RoundToInt(buff.value * power * choices.Buff * 100f)}%" : $"+{buff.value * power * choices.Buff:0.#}";
                lines.Add(Arrow(StatNames.Of(buff.stat), Value(powerFrom), Value(powerTo)));
            }
        }

        float cooldown = skill.Cooldown * choices.Cooldown;
        lines.Add(Arrow("Cooldown", $"{cooldown * (1f - settings.CooldownCutAt(from)):0.#} s", $"{cooldown * (1f - settings.CooldownCutAt(to)):0.#} s"));
        return lines;
    }

    // The ability's choices, one per rank (Docs/SkillsImprovementResearch_2026-11-24.md 3): free to take or change once it holds that rank.
    private static void AddChoices(GameObject user, SkillDefinition skill, int rank, AltarSubject subject)
    {
        foreach (SkillOption option in skill.Options)
        {
            if (option == null || string.IsNullOrEmpty(option.id))
            {
                continue;
            }

            SkillOption chosen = option;
            string current = GameSession.Progress.ChoiceOf(skill, option.rank);
            bool taken = current == option.id;
            SkillOption replaced = null;
            foreach (SkillOption other in skill.Options)
            {
                if (!taken && other != null && other.rank == option.rank && other.id == current)
                {
                    replaced = other;
                }
            }

            // The row is one line (its words were cut mid-word): the choice's name and where it stands; its words are on the right
            // when it is picked.
            var offer = new AltarOffer
            {
                Title = $"Choice {Roman(option.rank)}: {option.displayName}",
                Detail = taken ? "Your choice" : replaced != null ? $"Instead of {replaced.displayName}" : $"Opens at rank {Roman(option.rank)}",
                Effect = $"<b>{skill.DisplayName}: {option.displayName}</b>\n{option.description}\n\n<color=#{Hex(UIStyle.Current.Muted)}>One choice at rank " +
                         $"{Roman(option.rank)}; free to change here.</color>",
                Verb = taken ? "Chosen" : replaced != null ? "Change to this" : "Choose",
                Done = taken,
                Picture = skill.Icon,
                Kind = AltarOfferKind.Great,
                Moment = AltarMoment.Large,
                Name = option.displayName,
                Summary = option.description,
                Lore = $"<size=85%>{skill.DisplayName}: one choice at rank {Roman(option.rank)}; free to change here.</size>",
            };
            if (replaced != null)
            {
                offer.Effect += $"\n<color=#{Hex(UIStyle.Current.Muted)}>It replaces {replaced.displayName}.</color>";
                offer.Lore += $"\n<size=85%>It replaces {replaced.displayName}.</size>";
            }
            offer.Problem = taken ? "Already chosen." : rank < option.rank ? $"Deepen to rank {Roman(option.rank)} first." : null;
            offer.Apply = () =>
            {
                GameSession.Progress.Choose(skill, chosen.rank, chosen.id);
                Finished(user, $"{skill.DisplayName}: {chosen.displayName}.");
            };
            subject.Offers.Add(offer);
        }
    }

    private static void Deepen(GameObject user, SkillDefinition skill, int rank, RepairCost cost)
    {
        if (GameSession.Progress.RankOf(skill) != rank - 1 || !MaterialPool.For(user).TrySpend(cost.Resources, cost.Items))
        {
            return;
        }

        GameSession.Progress.DeepenSkill(skill);
        Finished(user, $"{skill.DisplayName} deepens to rank {Roman(rank)}.");
    }

    // ----- Shared -----

    // What the player wears first: it is what they will want to work on.
    private static List<Held> Gear(GameObject user)
    {
        PlayerEquipment equipment = user != null ? user.GetComponent<PlayerEquipment>() : null;
        ItemInventory inventory = user != null ? user.GetComponent<ItemInventory>() : null;
        var held = new List<Held>();
        if (equipment != null)
        {
            Collect(equipment.Gear.Slots, "Worn", held);
        }

        if (inventory != null)
        {
            Collect(inventory.Container, "In the bag", held);
            Collect(inventory.SafePocket, "In the pocket", held);
        }

        return held;
    }

    private static void Collect(ItemContainer container, string place, List<Held> into)
    {
        if (container == null)
        {
            return;
        }

        for (int i = 0; i < container.SlotCount; i++)
        {
            ItemStack stack = container.GetSlot(i);
            if (!stack.IsEmpty && stack.Item.HasDurability)
            {
                into.Add(new Held(container, i, place));
            }
        }
    }

    private static AltarSubject Subject(Held held)
    {
        ItemStack stack = held.Stack;
        // What has been done to it, before where it is (review: every row said "Worn"): "+1 · Ashwarded · Worn".
        string done = (stack.Empower > 0 ? $"+{stack.Empower}" : "") + (stack.Enchantment != null ? (stack.Empower > 0 ? " · " : "") + stack.Enchantment.DisplayName : "");
        return new AltarSubject { Title = stack.DisplayName, Detail = done.Length > 0 ? $"{done} · {held.Place}" : held.Place, Icon = stack.Item.Icon, Thing = stack.Item };
    }

    private static string Missing(GameObject user, RepairCost cost)
    {
        return MaterialPool.For(user).CanAfford(cost.Resources, cost.Items, out string missing) ? null : missing;
    }

    // Each on its line; what is lost in the enchantment's bargain reads as a warning, and says so in the number too.
    private static string Lines(IReadOnlyList<StatBonus> bonuses)
    {
        UIStyle style = UIStyle.Current;
        var lines = new System.Text.StringBuilder();
        foreach (StatBonus bonus in bonuses)
        {
            lines.Append($"\n<color=#{Hex(StatNames.IsPenalty(bonus.stat, bonus.value) ? style.Danger : style.Good)}>{bonus.Describe()}</color>");
        }

        return lines.ToString();
    }

    private static string Hex(Color colour) => ColorUtility.ToHtmlStringRGB(colour);

    private static void Finished(GameObject user, string message)
    {
        GameMessages.Post(message, MessageKind.Gain);
        AudioManager.Play(HavenSettings.Current.RankSound, user != null ? user.transform.position : Vector3.zero);
    }
}
