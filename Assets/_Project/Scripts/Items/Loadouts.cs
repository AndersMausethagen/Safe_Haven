using System;
using System.Collections.Generic;

/// <summary>
/// A kit the player saved on the planner's "Your kit" page (Hunt: Showdown's and Darktide's loadout presets): what each gear slot
/// held, by item id, and the skill bar, slot by slot. Kept on CharacterProgress, at most <see cref="Loadouts.Count"/>. It names items
/// and skills, not stacks: wearing it again puts on the best unbroken piece of each kind that can be reached.
/// </summary>
public sealed class SavedLoadout
{
    public const string SkillPrefix = "skill:";
    public const string ItemPrefix = "item:";

    public SavedLoadout(string name)
    {
        Name = string.IsNullOrEmpty(name) ? "Loadout" : name;
    }

    public string Name { get; }

    /// <summary>Gear slot to the item id worn there. Slots not named were empty.</summary>
    public Dictionary<GearSlot, string> Gear { get; } = new Dictionary<GearSlot, string>();

    /// <summary>The skill bar: "skill:id", "item:id" or null, one per SkillLoadout slot.</summary>
    public string[] Bar { get; } = new string[SkillLoadout.SlotCount];
}

/// <summary>
/// The rules of saved loadouts and of the planner's kit check, apart from any window so they can be tested: capturing what is worn
/// and on the bar, wearing a saved kit from the bag and (at home) the stash, and finding what is missing before a raid.
/// </summary>
public static class Loadouts
{
    public const int Count = 3;

    /// <summary>Below this share of its durability a worn piece is called worn out by the kit check.</summary>
    public const float WornOut = 0.2f;

    /// <summary>What is worn and on the bar now, named after the weapon in hand.</summary>
    public static SavedLoadout Capture(GearSet gear, SkillLoadout bar)
    {
        ItemStack weapon = gear != null ? gear.Get(GearSlot.MainHand) : ItemStack.Empty;
        var saved = new SavedLoadout(weapon.IsEmpty ? "Bare hands" : weapon.Item.DisplayName);
        for (int i = 0; gear != null && i < GearSlots.Count; i++)
        {
            ItemStack worn = gear.Slots.GetSlot(i);
            if (!worn.IsEmpty)
            {
                saved.Gear[(GearSlot)i] = worn.Item.Id;
            }
        }

        for (int i = 0; bar != null && i < SkillLoadout.SlotCount; i++)
        {
            SkillDefinition skill = bar.Get(i);
            ItemDefinition item = bar.GetItem(i);
            saved.Bar[i] = skill != null ? SavedLoadout.SkillPrefix + skill.Id : item != null ? SavedLoadout.ItemPrefix + item.Id : null;
        }

        return saved;
    }

    /// <summary>
    /// Puts on the saved kit: each saved gear slot gets the best unbroken piece of its kind from the bag, then the stash's reachable
    /// slots (null away from home), what was worn there going where the piece came from; slots the kit left empty are left as they
    /// are. The bar becomes the saved one, with skills no longer known left empty. Returns the names of what couldn't be found.
    /// </summary>
    public static List<string> Wear(SavedLoadout saved, GearSet gear, ItemContainer bag, ItemContainer stash, SkillLoadout bar,
        IEnumerable<SkillDefinition> known, Func<string, ItemDefinition> findItem)
    {
        var missing = new List<string>();
        if (saved == null)
        {
            return missing;
        }

        if (gear != null)
        {
            // The main hand first: a saved two-hander has to clear the off-hand, and a saved off-hand piece then finds the hand free.
            var order = new List<GearSlot>(saved.Gear.Keys);
            order.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            bool mainMissing = false;
            foreach (GearSlot slot in order)
            {
                string id = saved.Gear[slot];
                ItemStack worn = gear.Get(slot);
                if (!worn.IsEmpty && worn.Item.Id == id)
                {
                    continue;
                }

                // Worn in a slot the kit leaves alone now (a one-hander in the off-hand): put away first, so it is found in the bag.
                for (int other = 0; other < GearSlots.Count; other++)
                {
                    ItemStack there = gear.Slots.GetSlot(other);
                    if (other != (int)slot && !there.IsEmpty && there.Item.Id == id && !saved.Gear.ContainsKey((GearSlot)other))
                    {
                        PutAway(gear, (GearSlot)other, bag, stash);
                    }
                }

                if (!Find(id, slot, bag, stash, out ItemContainer from, out int index))
                {
                    missing.Add(NameOf(id, findItem));
                    mainMissing |= slot == GearSlot.MainHand;
                    continue;
                }

                ItemDefinition item = from.GetSlot(index).Item;
                if (slot == GearSlot.MainHand && item.IsWeapon && item.Weapon.RequiresBothHands && !gear.Get(GearSlot.OffHand).IsEmpty
                    && !PutAway(gear, GearSlot.OffHand, bag, stash))
                {
                    missing.Add(item.DisplayName);
                    continue;
                }

                ItemStack main = gear.Get(GearSlot.MainHand);
                bool twoHanderWorn = !main.IsEmpty && main.Item.IsWeapon && main.Item.Weapon.RequiresBothHands;
                // The kit's own weapon wasn't found: the two-hander stays in hand rather than leave the player with none (review 2026-11-28).
                if (slot == GearSlot.OffHand && twoHanderWorn && (mainMissing || !PutAway(gear, GearSlot.MainHand, bag, stash)))
                {
                    missing.Add(item.DisplayName);
                    continue;
                }

                if (!gear.EquipTo(from, index, slot, out _))
                {
                    missing.Add(item.DisplayName);
                }
            }
        }

        if (bar != null)
        {
            var skills = new SkillDefinition[SkillLoadout.SlotCount];
            var items = new ItemDefinition[SkillLoadout.SlotCount];
            for (int i = 0; i < SkillLoadout.SlotCount; i++)
            {
                string entry = saved.Bar[i];
                if (string.IsNullOrEmpty(entry))
                {
                    continue;
                }

                if (entry.StartsWith(SavedLoadout.SkillPrefix, StringComparison.Ordinal))
                {
                    skills[i] = KnownById(known, entry.Substring(SavedLoadout.SkillPrefix.Length));
                }
                else if (entry.StartsWith(SavedLoadout.ItemPrefix, StringComparison.Ordinal) && findItem != null)
                {
                    items[i] = findItem(entry.Substring(SavedLoadout.ItemPrefix.Length));
                }
            }

            bar.SetAll(skills, items);
        }

        return missing;
    }

    /// <summary>
    /// What would be a pity to find out in the raid, one short line per kind: no weapon in hand, worn pieces about to break, empty skill
    /// slots that a known skill could fill, consumables on the bar with none carried. <paramref name="carried"/> counts what is carried.
    /// </summary>
    public static List<string> Check(GearSet gear, SkillLoadout bar, IEnumerable<SkillDefinition> known, Func<ItemDefinition, int> carried)
    {
        var problems = new List<string>();
        if (gear != null)
        {
            if (gear.Get(GearSlot.MainHand).IsEmpty)
            {
                problems.Add("no weapon in hand");
            }

            var breaking = new List<string>();
            for (int i = 0; i < GearSlots.Count; i++)
            {
                ItemStack worn = gear.Slots.GetSlot(i);
                if (!worn.IsEmpty && worn.Item.HasDurability && worn.Durability < WornOut)
                {
                    breaking.Add(worn.Item.DisplayName);
                }
            }

            // One line each kind: a list of every piece ran over three lines on the planner (2026-11-28).
            if (breaking.Count > 0)
            {
                problems.Add(breaking.Count == 1 ? $"{breaking[0]} nearly broken" : $"{breaking.Count} pieces nearly broken");
            }
        }

        if (bar == null)
        {
            return problems;
        }

        int empty = 0;
        for (int i = 0; i < SkillLoadout.SkillSlotCount; i++)
        {
            if (bar.IsEmpty(i) && known != null && AnyFits(known, bar, i))
            {
                empty++;
            }
        }

        if (empty > 0)
        {
            problems.Add(empty == 1 ? "an empty skill slot" : $"{empty} empty skill slots");
        }

        var usedUp = new List<string>();
        for (int i = SkillLoadout.SkillSlotCount; i < SkillLoadout.SlotCount; i++)
        {
            ItemDefinition item = bar.GetItem(i);
            if (item != null && carried != null && carried(item) <= 0)
            {
                usedUp.Add(item.DisplayName);
            }
        }

        if (usedUp.Count > 0)
        {
            problems.Add(usedUp.Count == 1 ? $"no {usedUp[0]} left" : $"{usedUp.Count} bar items used up");
        }

        return problems;
    }

    private static bool AnyFits(IEnumerable<SkillDefinition> known, SkillLoadout bar, int index)
    {
        foreach (SkillDefinition skill in known)
        {
            if (skill != null && SkillLoadout.Fits(index, skill) && bar.IndexOf(skill) < 0)
            {
                return true;
            }
        }

        return false;
    }

    private static int Rank(GearSlot slot) => slot == GearSlot.MainHand ? 0 : slot == GearSlot.OffHand ? 1 : 2;

    // The best unbroken piece with this id that fits the slot: the bag before the stash, the higher gear score first.
    private static bool Find(string id, GearSlot slot, ItemContainer bag, ItemContainer stash, out ItemContainer from, out int index)
    {
        from = null;
        index = -1;
        float best = float.MinValue;
        foreach (ItemContainer container in new[] { bag, stash })
        {
            for (int i = 0; container != null && i < container.SlotCount; i++)
            {
                ItemStack stack = container.GetSlot(i);
                if (stack.IsEmpty || stack.IsBroken || stack.Item.Id != id || !container.IsUnlocked(i) || !GearSlots.Accepts(slot, stack.Item))
                {
                    continue;
                }

                // The gear score first, then the piece with more wear left.
                float score = GearScore.Of(stack) + stack.Durability * 0.5f;
                if (score > best)
                {
                    best = score;
                    from = container;
                    index = i;
                }
            }

            if (from != null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes a worn piece off into the bag or, when the bag has no room, a free reachable stash slot.</summary>
    public static bool PutAway(GearSet gear, GearSlot slot, ItemContainer bag, ItemContainer stash)
    {
        if (gear.Unequip(slot, bag, out _))
        {
            return true;
        }

        for (int i = 0; stash != null && i < stash.SlotCount; i++)
        {
            if (stash.IsUnlocked(i) && stash.GetSlot(i).IsEmpty && gear.Slots.MoveTo((int)slot, stash, i))
            {
                return true;
            }
        }

        return false;
    }

    private static SkillDefinition KnownById(IEnumerable<SkillDefinition> known, string id)
    {
        if (known == null)
        {
            return null;
        }

        foreach (SkillDefinition skill in known)
        {
            if (skill != null && skill.Id == id)
            {
                return skill;
            }
        }

        return null;
    }

    private static string NameOf(string id, Func<string, ItemDefinition> findItem)
    {
        ItemDefinition item = findItem != null ? findItem(id) : null;
        return item != null ? item.DisplayName : id;
    }
}
