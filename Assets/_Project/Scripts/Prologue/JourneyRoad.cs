using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The road a character still owes (Docs/DeepDive2_FirstTwoHours_2026-12-10.md, decision 3: join now, walk the prologue later). A friend
/// invited before they have walked the prologue can make a character on the main menu and join at once, as a visitor
/// (SaveGameService.TryStartJourneyToVisit). Their journey then <see cref="Owed"/> its road:
/// <list type="bullet">
/// <item>Until they set out on it (<see cref="VisitingOnly"/>) their own story waits: no quest of their own begins (QuestLog.TryStart),
/// entering a friend's Haven is not their homecoming (PrologueHomecoming), and a visit's end takes them back to the main menu, saved,
/// rather than straight onto the road (HavenVisit.End, MultiplayerSettings › Visiting Only Ends At). The next invite takes them straight
/// back to their friend from the menu.</item>
/// <item>The first time the journey is played alone the prologue starts as made: what they earned while visiting is set aside for the
/// walk (<see cref="SetAsideFor"/>, PrologueDirector), so its fights stay as made.</item>
/// <item>On arrival at their own Haven it all comes back (<see cref="GiveBackTo"/>, PrologueHomecoming), on top of what the road carries
/// home, and the road is walked.</item>
/// </list>
/// Part of the character (CharacterProgress.Road): it goes into a friend's Haven and home again with them (HavenVisit's character copy),
/// and is saved with them (SaveMapper, ProgressSaveData.road). What they know (recipes, building plans, found resources, skills and
/// the bars) stays with them on the road; the road's end hands the next scene only what was worn (PrologueDirector), so it is taught
/// again on arrival (<see cref="Knowledge"/>), on top of what they know there.
/// </summary>
public sealed class JourneyRoad
{
    // Set aside for the walk: what was worn (by gear slot), what was carried (the bag and the safe pocket), and the essences.
    private readonly List<PlayerSnapshot.SlotRecord> worn = new List<PlayerSnapshot.SlotRecord>();
    private readonly List<ItemStack> carried = new List<ItemStack>();
    private readonly List<ResourceAmount> essences = new List<ResourceAmount>();
    // What they knew as the road began (recipes, building plans, found resources, skills, the bars): null when nothing was set aside.
    private PlayerSnapshot knowledge;

    /// <summary>True while the prologue is still to walk: a journey begun by joining a friend at once.</summary>
    public bool Owed { get; private set; }

    /// <summary>True once the road has been set out on (its kit set aside), until the arrival at their own Haven.</summary>
    public bool Walking { get; private set; }

    /// <summary>True while the journey has only visited friends: the road is owed and not yet begun. Its story waits.</summary>
    public bool VisitingOnly => IsVisitingOnly(Owed, Walking);

    /// <summary>What was worn when the road began, by gear slot, set aside until the arrival.</summary>
    public IReadOnlyList<PlayerSnapshot.SlotRecord> Worn => worn;

    /// <summary>What was carried (bag and safe pocket) when the road began, set aside until the arrival.</summary>
    public IReadOnlyList<ItemStack> Carried => carried;

    /// <summary>The essences carried when the road began, set aside until the arrival.</summary>
    public IReadOnlyList<ResourceAmount> Essences => essences;

    /// <summary>
    /// What they knew as the road began (a snapshot with no belongings: recipes, building plans, found resources, skills, the skill bar,
    /// the quickbar and what is kept), taught again at the arrival. Null when nothing was set aside.
    /// </summary>
    public PlayerSnapshot Knowledge => knowledge;

    /// <summary>
    /// True while the journey being played has only visited so far: no quest of its own begins (QuestLog.TryStart, QuestManager). Its
    /// story starts with the road, as anyone's does.
    /// </summary>
    public static bool HoldsQuests => GameSession.Progress.Road.VisitingOnly;

    /// <summary>The same rule read from a save without loading it (the main menu, a visit's end).</summary>
    public static bool IsVisitingOnly(SaveData journey)
    {
        RoadSaveData road = journey != null && journey.progress != null ? journey.progress.road : null;
        return road != null && IsVisitingOnly(road.owed, road.walking);
    }

    private static bool IsVisitingOnly(bool owed, bool walking) => owed && !walking;

    /// <summary>A new journey that joins a friend before its road: the road is owed and nothing is set aside yet.</summary>
    public void Owe()
    {
        Clear();
        Owed = true;
        Walking = false;
    }

    /// <summary>Puts a saved road back (SaveMapper).</summary>
    public void Restore(bool owed, bool walking, IEnumerable<PlayerSnapshot.SlotRecord> wornAside, IEnumerable<ItemStack> carriedAside,
        IEnumerable<ResourceAmount> essencesAside, PlayerSnapshot knownAside = null)
    {
        Clear();
        Owed = owed;
        Walking = walking;
        knowledge = knownAside;
        if (wornAside != null)
        {
            foreach (PlayerSnapshot.SlotRecord record in wornAside)
            {
                if (!record.Stack.IsEmpty)
                {
                    worn.Add(record);
                }
            }
        }

        AddStacks(carriedAside, carried);
        if (essencesAside != null)
        {
            foreach (ResourceAmount amount in essencesAside)
            {
                if (amount.Resource != null && amount.Amount > 0)
                {
                    essences.Add(amount);
                }
            }
        }
    }

    /// <summary>
    /// The road begins (PrologueDirector, before it gives its own starting kit): everything <paramref name="player"/> wears and carries,
    /// and their essences, is set aside until the arrival at their own Haven, so the road plays as made. Knowledge, skills and the
    /// quickbar stay on them, and are kept too (<see cref="Knowledge"/>): the road's end hands on only what was worn. False, and nothing
    /// happens, unless the journey has only visited so far.
    /// </summary>
    public bool SetAsideFor(GameObject player)
    {
        if (!VisitingOnly || player == null)
        {
            return false;
        }

        // Loot on its way and crafts under way settle into the bag first, or they would land in a bag already copied (guard: SharedStateTests).
        PlayerHandover.Settle(player);
        PlayerSnapshot now = PlayerSnapshot.Capture(player);
        Clear();
        worn.AddRange(now.Gear);

        foreach (PlayerSnapshot.SlotRecord record in now.Slots)
        {
            carried.Add(record.Stack);
        }

        foreach (PlayerSnapshot.SlotRecord record in now.Pocket)
        {
            carried.Add(record.Stack);
        }

        foreach (ResourceAmount amount in now.Resources)
        {
            if (amount.Resource != null && amount.Amount > 0)
            {
                essences.Add(amount);
            }
        }

        // The same character with empty hands: the bag, the pocket, the gear and the essences go; what they know stays, and is kept.
        PlayerSnapshot known = now.WithoutBelongings(keepPocket: false);
        known.ApplyTo(player);
        knowledge = known;
        Walking = true;
        return true;
    }

    /// <summary>
    /// The road is walked and <paramref name="player"/> stands in their own Haven (PrologueHomecoming): what was set aside comes back, on
    /// top of what the road carried home. Gear goes back on in its own slot when that is free (the road's own kit stays on); the rest goes
    /// into the bag, then the stash (at home), then at their feet: never lost. What they knew is taught again, quietly, and nothing they
    /// know here is forgotten. The road is then no longer owed. False when none was owed.
    /// </summary>
    public bool GiveBackTo(GameObject player)
    {
        if (!Owed || player == null)
        {
            return false;
        }

        ItemInventory bag = player.GetComponent<ItemInventory>();
        PlayerEquipment equipment = player.GetComponent<PlayerEquipment>();
        int inStash = 0;
        int onGround = 0;
        var notWorn = new List<ItemStack>();
        foreach (PlayerSnapshot.SlotRecord record in worn)
        {
            ItemContainer gear = equipment != null ? equipment.Gear.Slots : null;
            if (gear != null && gear.IsValid(record.Index) && gear.GetSlot(record.Index).IsEmpty && equipment.Gear.Accepts(record.Index, record.Stack.Item)
                && GearSet.CanEquip(record.Stack, out _))
            {
                gear.SetSlot(record.Index, record.Stack);
            }
            else
            {
                notWorn.Add(record.Stack);
            }
        }

        notWorn.AddRange(carried);
        foreach (ItemStack stack in notWorn)
        {
            ItemDelivery.Delivery went = ItemDelivery.Give(bag, stack, ArrivalCause.Moved, toStash: true);
            inStash += went.Stash;
            onGround += went.Ground;
        }

        // Essences come back whole, as a refund does, past the cap if they must.
        ResourceInventory pouch = player.GetComponent<ResourceInventory>();
        foreach (ResourceAmount amount in essences)
        {
            if (pouch != null)
            {
                pouch.Storage.PutBack(amount.Resource, amount.Amount);
            }
        }

        Reteach(player);
        bool hadAny = worn.Count + carried.Count + essences.Count > 0;
        Clear();
        Owed = false;
        Walking = false;
        if (hadAny)
        {
            GameMessages.Post(inStash + onGround == 0 ? "Your own kit is back with you."
                : inStash > 0 ? $"Your own kit is back with you ({inStash} in your stash: your bag was full)."
                : "Your own kit is back with you. Some lies at your feet: your bag was full.", MessageKind.Gain);
        }

        return true;
    }

    /// <summary>
    /// What a friend who joins before walking their road visits in: <paramref name="kit"/> (the road's own kit carried home,
    /// PrologueDefinition.KitCarriedHome) worn where it can be, the rest in the bag. Nothing else: no essences, and the knowledge the
    /// player starts with stays (an empty list of recipes teaches nothing and takes nothing away).
    /// </summary>
    public static PlayerSnapshot WornKit(IEnumerable<ItemDefinition> kit)
    {
        var gear = new ItemContainer(GearSlots.Count, 1);
        var pack = new List<ItemDefinition>();
        if (kit != null)
        {
            foreach (ItemDefinition item in kit)
            {
                if (item == null)
                {
                    continue;
                }

                if (item.IsEquippable && GearSlots.TryFindSlot(item, gear, out GearSlot slot) && gear.GetSlot((int)slot).IsEmpty)
                {
                    gear.SetSlot((int)slot, new ItemStack(item, 1));
                }
                else
                {
                    pack.Add(item);
                }
            }
        }

        var bag = new ItemContainer(Mathf.Max(1, pack.Count), 1);
        for (int i = 0; i < pack.Count; i++)
        {
            bag.SetSlot(i, new ItemStack(pack[i], 1));
        }

        return PlayerSnapshot.Capture(bag, null, null, null, null, null, gear);
    }

    private void Clear()
    {
        worn.Clear();
        carried.Clear();
        essences.Clear();
        knowledge = null;
    }

    // What they knew as the road began, on top of what the player here knows (the Haven's player starts with its own: PlayerSnapshot
    // .WhatWasWorn hands on only gear): recipes, plans, found resources and skills are added, never taken away; the bars are theirs again.
    private void Reteach(GameObject player)
    {
        if (knowledge == null)
        {
            return;
        }

        if (player.TryGetComponent(out PlayerCrafting crafting))
        {
            crafting.Unlock(knowledge.KnownRecipes, announce: false);
            crafting.UnlockBuildings(knowledge.KnownBuildings, announce: false);
        }

        if (player.TryGetComponent(out ResourceInventory pouch))
        {
            foreach (ResourceDefinition resource in knowledge.Discovered)
            {
                pouch.Storage.MarkDiscovered(resource);
            }
        }

        if (player.TryGetComponent(out PlayerSkills skills))
        {
            ReteachSkills(skills);
        }

        if (player.TryGetComponent(out ItemInventory items))
        {
            if (knowledge.QuickBar != null)
            {
                items.Quick.Restore(Both(knowledge.QuickBar, items.Quick.Items));
            }

            if (knowledge.KeptItems != null)
            {
                items.Kept.Restore(Both(knowledge.KeptItems, items.Kept.Items));
            }
        }
    }

    // The skill book holds both; the bar is theirs as it was, and a slot theirs left empty keeps what stands in it here (a technique the
    // weapon in hand just taught).
    private void ReteachSkills(PlayerSkills skills)
    {
        if (knowledge.SkillBar == null)
        {
            foreach (SkillDefinition skill in knowledge.KnownSkills)
            {
                skills.Learn(skill, announce: false);
            }

            return;
        }

        var known = new List<SkillDefinition>(skills.KnownSkills);
        foreach (SkillDefinition skill in knowledge.KnownSkills)
        {
            if (skill != null && !known.Contains(skill))
            {
                known.Add(skill);
            }
        }

        var bar = new SkillDefinition[SkillLoadout.SlotCount];
        var onBar = new ItemDefinition[SkillLoadout.SlotCount];
        for (int i = 0; i < bar.Length; i++)
        {
            bar[i] = i < knowledge.SkillBar.Count ? knowledge.SkillBar[i] : null;
            onBar[i] = knowledge.SkillBarItems != null && i < knowledge.SkillBarItems.Count ? knowledge.SkillBarItems[i] : null;
        }

        for (int i = 0; i < bar.Length; i++)
        {
            if (bar[i] != null || onBar[i] != null)
            {
                continue;
            }

            SkillDefinition here = skills.Loadout.Get(i);
            ItemDefinition hereItem = skills.Loadout.GetItem(i);
            if (here != null && System.Array.IndexOf(bar, here) < 0)
            {
                bar[i] = here;
            }
            else if (hereItem != null && System.Array.IndexOf(onBar, hereItem) < 0)
            {
                onBar[i] = hereItem;
            }
        }

        skills.Restore(known, bar, onBar);
    }

    // Theirs first, in their order, then what is here and not among them.
    private static List<ItemDefinition> Both(IEnumerable<ItemDefinition> theirs, IEnumerable<ItemDefinition> here)
    {
        var both = new List<ItemDefinition>();
        foreach (IEnumerable<ItemDefinition> list in new[] { theirs, here })
        {
            foreach (ItemDefinition item in list)
            {
                if (item != null && !both.Contains(item))
                {
                    both.Add(item);
                }
            }
        }

        return both;
    }

    private static void AddStacks(IEnumerable<ItemStack> stacks, List<ItemStack> into)
    {
        if (stacks == null)
        {
            return;
        }

        foreach (ItemStack stack in stacks)
        {
            if (!stack.IsEmpty)
            {
                into.Add(stack);
            }
        }
    }
}
