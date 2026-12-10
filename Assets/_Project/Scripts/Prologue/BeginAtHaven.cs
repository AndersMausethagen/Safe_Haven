using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Begin at the Haven" (Docs/DeepDive2_FirstTwoHours_2026-12-10.md, decision 4; the user's answer 6, 2026-12-10): New Game's other
/// start, at home with the arrival the prologue's walk gives. Offered once this computer has walked the road to its end
/// (PrologueRecord), never to a friend joining a game; walking stays the default. The weapon and the motive are asked on picture
/// cards (BeginJourneyScreen), never chosen for the player, and The Catch still plays (MainMenuView).
/// <para>
/// What the walk leaves in a save, traced 2026-12-10, and what this writes in its place:
/// </para>
/// <para>
/// Quests: every chapter quest of the definition Completed, every step full (WriteArrival). None of them has rewards, experience, a
/// completion event or On Completed events, so completing them pays nothing the walk would. The errands (each closed by The Road East)
/// are never begun, so they are closed (QuestLog.IsClosed), as for a walker who took none; one begun on the walk lapses the same way.
/// The journal's page and cinematic waiting on The Last Connection open from its status, as after the walk.
/// </para>
/// <para>
/// Story events: the director's own (Started to Finished, PrologueDefinition.StoryEvents: PrologueHomecoming reads Finished), each
/// chapter quest's Story Event steps, Weapon Chosen and the motive picked (Came For Coin, Kin or Truth: SafeHaven.unity's portal lines
/// read them). Deeds: each chapter quest step's (reaching the rock shelter and the waystones). The talks with the expedition aren't
/// written: nothing at home counts a talk had before (its Talk To steps count from their start).
/// </para>
/// <para>
/// The worn kit (Worn Gear Comes Home): the starting backpack and armour, the weapon taken and the road's kit (the lantern), put on as
/// the walk puts them on, with the weapon's arrows, handed over by the walk's own rule (PlayerSnapshot.WhatWasWorn); then the arrival at
/// the home portal. At home PrologueHomecoming goes on as for a walker: Home Entered, the homecoming line, the first save.
/// </para>
/// <para>
/// Not written, as the player didn't do them in this game: skill practice and the journal's record of it (techniques tried, tutorial
/// pages opened and read: those tutorials come up at home as each is first done), creatures met, the walk's scene-only moments (the
/// cart, the torches, the fire talk, the road's wolves, the lesson: their story events are read nowhere outside the prologue scene)
/// and the errands' rewards, the prologue scene's own saved world (its campfire, its stories' fired triggers) and what was carried
/// (the walk leaves that behind too).
/// </para>
/// </summary>
public static class BeginAtHaven
{
    /// <summary>Kept in the quest log of a game begun at the Haven (saved with its events): the playtest log's BeganAtHaven row reads it.</summary>
    public const string MarkKey = "prologue.began_at_haven";

    /// <summary>What the player picked on the cards: indexes into the definition's weapon choices and motives.</summary>
    public readonly struct Choice
    {
        public readonly int Weapon;
        public readonly int Motive;

        public Choice(int weapon, int motive)
        {
            Weapon = weapon;
            Motive = motive;
        }
    }

    /// <summary>
    /// Offered on New Game: this computer has walked the road (<paramref name="finishedHere"/>), the player isn't on their way into a
    /// friend's game (<paramref name="joiningAFriend"/>: a guest never sees it), and the definition has what it takes.
    /// </summary>
    public static bool IsOffered(PrologueDefinition prologue, bool finishedHere, bool joiningAFriend) =>
        finishedHere && !joiningAFriend && FindProblem(prologue) == null;

    /// <summary>Why Begin at the Haven can't be offered with this definition, in words for the designer, or null when it can.</summary>
    public static string FindProblem(PrologueDefinition prologue)
    {
        if (prologue == null)
        {
            return "No prologue.";
        }

        string walk = prologue.FindProblem();
        if (walk != null)
        {
            return walk;
        }

        if (string.IsNullOrWhiteSpace(prologue.HomeScene))
        {
            return "The prologue has no home scene.";
        }

        if (prologue.WeaponChoices.Count == 0 || prologue.WeaponChosenEvent == null)
        {
            return "Begin at the Haven needs the weapons Sigrid offers and the Weapon Chosen event.";
        }

        foreach (PrologueWeaponChoice choice in prologue.WeaponChoices)
        {
            if (choice == null || choice.Weapon == null || !choice.Weapon.IsWeapon)
            {
                return "Each weapon choice starts with its weapon.";
            }

            foreach (ItemAmount item in choice.Items)
            {
                if (item.Item == null || item.Amount <= 0)
                {
                    return $"The {choice.Weapon.DisplayName} choice has an empty item.";
                }
            }
        }

        foreach (ItemAmount item in prologue.RoadKit)
        {
            if (item.Item == null || item.Amount <= 0)
            {
                return "The road's kit has an empty item.";
            }
        }

        if (prologue.Motives.Count == 0)
        {
            return "Begin at the Haven needs the answers to Sigrid's question.";
        }

        foreach (PrologueMotive motive in prologue.Motives)
        {
            if (motive == null || motive.Raises == null || string.IsNullOrWhiteSpace(motive.Label))
            {
                return "Each motive needs its event and a name.";
            }
        }

        return null;
    }

    /// <summary>True when the choice names a weapon and a motive the definition has.</summary>
    public static bool IsValid(PrologueDefinition prologue, Choice choice) =>
        prologue != null && choice.Weapon >= 0 && choice.Weapon < prologue.WeaponChoices.Count &&
        choice.Motive >= 0 && choice.Motive < prologue.Motives.Count;

    /// <summary>
    /// Starts the new game's arrival: the quest log as the walk leaves it, the worn kit handed to the home scene's player and the home
    /// portal to arrive at. Called as the new game begins (SaveGameService.TryStartNewGame's prepare), after GameSession.StartNewGame.
    /// </summary>
    public static void Arrive(PrologueDefinition prologue, Choice choice)
    {
        WriteArrival(prologue, GameSession.Quests, choice);
        // As PrologueDirector.EndSequence hands over the walker.
        if (prologue.WornGearComesHome)
        {
            GameSession.CarryPlayerState(WornKit(prologue, choice.Weapon));
        }

        GameSession.SetArrivalPoint(PlayerArrivalPoint.HomePortal);
    }

    /// <summary>Writes into <paramref name="log"/> what the walk leaves there (see the class summary). Raises nothing: no scene listens yet.</summary>
    public static void WriteArrival(PrologueDefinition prologue, QuestLog log, Choice choice)
    {
        if (!IsValid(prologue, choice) || log == null)
        {
            Debug.LogError("Begin at the Haven was given a choice its prologue doesn't have.");
            return;
        }

        foreach (PrologueChapter chapter in prologue.Chapters)
        {
            QuestDefinition quest = chapter != null ? chapter.Quest : null;
            // A quest that runs through several chapters is written once.
            if (quest == null || log.StatusOf(quest) == QuestStatus.Completed)
            {
                continue;
            }

            var full = new int[quest.Objectives.Count];
            for (int i = 0; i < full.Length; i++)
            {
                QuestObjective step = quest.Objectives[i];
                full[i] = step.Amount;
                if (step.Type == ObjectiveType.QuestEvent)
                {
                    Remember(log, step.QuestEvent);
                }

                if (step.DeedKey != null)
                {
                    log.RestoreHappened(step.DeedKey);
                }
            }

            log.Restore(quest, QuestStatus.Completed, full);
        }

        foreach (GameEventDefinition story in prologue.StoryEvents)
        {
            Remember(log, story);
        }

        Remember(log, prologue.WeaponChosenEvent);
        Remember(log, prologue.Motives[choice.Motive].Raises);
        log.RestoreHappened(MarkKey);
    }

    private static void Remember(QuestLog log, GameEventDefinition happened)
    {
        if (happened != null)
        {
            log.RestoreHappened(happened.Id);
        }
    }

    /// <summary>
    /// What the walker wears at the stones, taking weapon choice <paramref name="weapon"/>, handed home by the walk's own rule
    /// (WhatWasWorn: the gear and the arrows). The kit is given as the walk gives it: the starting kit put on into empty slots
    /// (PrologueDirector.Begin, ItemInventory.Give), then the weapon taken and the road's kit, each put on at once (Give Items with Equip).
    /// </summary>
    public static PlayerSnapshot WornKit(PrologueDefinition prologue, int weapon)
    {
        var starting = new List<ItemAmount>();
        foreach (ItemDefinition item in new[] { prologue.StartingBackpack, prologue.StartingWeapon, prologue.StartingTorch })
        {
            if (item != null)
            {
                starting.Add(new ItemAmount(item, 1));
            }
        }

        foreach (ItemDefinition armor in prologue.StartingArmor)
        {
            if (armor != null)
            {
                starting.Add(new ItemAmount(armor, 1));
            }
        }

        IReadOnlyList<ItemAmount> taken = weapon >= 0 && weapon < prologue.WeaponChoices.Count
            ? prologue.WeaponChoices[weapon].Items : (IReadOnlyList<ItemAmount>)new ItemAmount[0];

        // This bag is only a table to lay the kit out on: room for every piece and every arrow in a slot of its own.
        int room = 8;
        foreach (IReadOnlyList<ItemAmount> given in new[] { starting, taken, prologue.RoadKit })
        {
            foreach (ItemAmount amount in given)
            {
                room += 1 + Mathf.Max(0, amount.Amount);
            }
        }

        var bag = new ItemContainer(room, 1);
        var gear = new GearSet();
        Hand(bag, gear, starting, putOn: false);
        Hand(bag, gear, taken, putOn: true);
        Hand(bag, gear, prologue.RoadKit, putOn: true);
        return PlayerSnapshot.WornFrom(gear.Slots, bag);
    }

    // As ItemInventory.Give: what arrives goes into the bag and gear goes on into an empty slot; with putOn, as the Give Items node's
    // Equip, each piece is then put on at once in place of what was there.
    private static void Hand(ItemContainer bag, GearSet gear, IReadOnlyList<ItemAmount> items, bool putOn)
    {
        foreach (ItemAmount amount in items)
        {
            if (amount.Item != null && amount.Amount > 0 && bag.Add(amount.Item, amount.Amount) > 0 && amount.Item.IsEquippable)
            {
                gear.AutoEquipFrom(bag, amount.Item);
            }
        }

        if (!putOn)
        {
            return;
        }

        foreach (ItemAmount amount in items)
        {
            if (amount.Item != null && amount.Item.IsEquippable)
            {
                PutOn(gear, bag, amount.Item);
            }
        }
    }

    // As PlayerEquipment.EquipFromBag: a two-handed weapon puts the off hand's torch away first; what was in the slot goes back to the bag.
    private static void PutOn(GearSet gear, ItemContainer bag, ItemDefinition item)
    {
        int index = -1;
        for (int i = 0; i < bag.SlotCount && index < 0; i++)
        {
            ItemStack stack = bag.GetSlot(i);
            if (!stack.IsEmpty && stack.Item == item)
            {
                index = i;
            }
        }

        if (index < 0)
        {
            return;
        }

        if (item.IsWeapon && item.Weapon.RequiresBothHands && !gear.Get(GearSlot.OffHand).IsEmpty && !gear.Unequip(GearSlot.OffHand, bag, out _))
        {
            return;
        }

        gear.Equip(bag, index, out _);
    }

    /// <summary>True for a game begun at the Haven rather than by the walk.</summary>
    public static bool BeganHere(QuestLog log) => log != null && log.HasDone(MarkKey);

    /// <summary>The motive this game's log holds (walked or picked on the card), or null.</summary>
    public static PrologueMotive MotiveOf(PrologueDefinition prologue, QuestLog log)
    {
        if (prologue == null || log == null)
        {
            return null;
        }

        foreach (PrologueMotive motive in prologue.Motives)
        {
            if (motive != null && log.HasHappened(motive.Raises))
            {
                return motive;
            }
        }

        return null;
    }
}
