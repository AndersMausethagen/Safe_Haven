using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// People worth caring about (Docs/PeopleResearch_2026-11-23.md, built on the user's "implement as recommended"): talents in the player's
/// skills with passions, traits asked for by kind, spirits and inspired days, friends and rivals, the marks raids leave, the kit they
/// fight with, and all of it surviving a save. Tested on the shipped people and settings, with the rules' own numbers read back.
/// </summary>
public sealed class PeopleTests
{
    private static PeopleSettings People => PeopleSettings.Current;
    private static LevelingSettings Leveling => LevelingSettings.Current;

    private static ResidentDefinition Person(string name) => AssetDatabase.FindAssets("t:ResidentDefinition " + name)
        .Select(guid => AssetDatabase.LoadAssetAtPath<ResidentDefinition>(AssetDatabase.GUIDToAssetPath(guid))).First(one => one != null && one.name == name);

    private static ProficiencyDefinition Skill(string name) => AssetDatabase.LoadAssetAtPath<ProficiencyDefinition>($"Assets/_Project/Data/Proficiencies/{name}.asset");

    private static IEnumerable<T> All<T>() where T : UnityEngine.Object => AssetDatabase.FindAssets("t:" + typeof(T).Name)
        .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid))).Where(found => found != null);

    private static MarkDefinition Mark(string id) => People.Marks.First(mark => mark != null && mark.Id == id);

    private static SettlementState Home(params string[] names)
    {
        var home = new SettlementState();
        foreach (string name in names)
        {
            home.AddResident(Person(name));
        }

        return home;
    }

    private static void SetLevel(ResidentRecord record, ProficiencyDefinition skill, int level) =>
        record.Talents.SetExperience(skill.Id, Leveling.TotalExperienceFor(level));

    // ----- Talents and passions -----

    [Test]
    public void WrittenPeople_StartWhereTheirTalentsSay_AndEveryOtherSkillLow()
    {
        int people = 0, checkedSkills = 0;
        foreach (ResidentDefinition who in All<ResidentDefinition>().Where(one => one.Talents.Count > 0))
        {
            people++;
            var record = new ResidentRecord(who);
            ResidentTalents.Seed(record.Talents, who);
            foreach (ProficiencyDefinition skill in Leveling.Skills)
            {
                TalentStart start = who.TalentFor(skill);
                Assert.AreEqual(start.skill != null ? start.level : People.UnlistedLevel, ResidentTalents.LevelOf(record, skill), $"{who.name} {skill.name}");
                Assert.AreEqual(start.skill != null ? start.passion : Passion.None, ResidentTalents.PassionOf(record, skill), $"{who.name} {skill.name}");
                checkedSkills++;
            }

            ProficiencyDefinition job = who.Jobs.Length > 0 ? who.Jobs[0].Skill : null;
            if (job != null)
            {
                Assert.GreaterOrEqual(ResidentTalents.LevelOf(record, job), 15, $"{who.name} came home a professional at {job.name}");
            }
        }

        Assert.GreaterOrEqual(people, 11, "the eleven written people have talents");
        Assert.Greater(checkedSkills, people * 10);
    }

    [Test]
    public void Passion_SpeedsLearning_AndTheDaysPractice_IsCapped()
    {
        ProficiencyDefinition skill = Skill("Fishing");
        var gained = new Dictionary<Passion, float>();
        foreach (Passion passion in new[] { Passion.None, Passion.Keen, Passion.Burning })
        {
            var record = new ResidentRecord(null);
            SetLevel(record, skill, 10);
            record.Talents.SetPassion(skill.Id, passion);
            float before = record.Talents.ExperienceOf(skill.Id);
            ResidentTalents.Practise(record, skill, 5, 20f);
            gained[passion] = record.Talents.ExperienceOf(skill.Id) - before;
        }

        Assert.Greater(gained[Passion.Keen], gained[Passion.None]);
        Assert.Greater(gained[Passion.Burning], gained[Passion.Keen]);
        Assert.AreEqual(People.LearningFor(Passion.Burning) / People.LearningFor(Passion.Keen), gained[Passion.Burning] / gained[Passion.Keen], 0.001f);

        // A day's worth and three times more in one go: only Beyond The Day's share of what is past the cap counts.
        var busy = new ResidentRecord(null);
        SetLevel(busy, skill, 10);
        busy.Talents.SetPassion(skill.Id, Passion.Keen);
        float base3 = People.DailyPractice * 3f * Leveling.PracticeTimeScale / (People.WorkShare * People.LearningFor(Passion.Keen));
        float start = busy.Talents.ExperienceOf(skill.Id);
        ResidentTalents.Practise(busy, skill, 5, base3);
        float expected = People.DailyPractice + People.DailyPractice * 2f * People.BeyondTheDay;
        Assert.AreEqual(expected, busy.Talents.ExperienceOf(skill.Id) - start, 0.5f);
    }

    [Test]
    public void TheJobsSkill_SetsSpeedAndRank_AndAnOldSavesRank_BecomesItsLevel()
    {
        SettlementState home = Home("Bjarne");
        ResidentRecord bjarne = home.Find(Person("Bjarne"));
        home.AssignJob(bjarne.Resident, bjarne.Resident.Jobs[0]);
        ProficiencyDefinition job = ResidentTalents.JobSkill(bjarne);
        Assert.AreEqual(bjarne.Resident.Jobs[0].Skill, job);
        int level = ResidentTalents.LevelOf(bjarne, job);
        Assert.AreEqual(1f + People.SpeedPerLevel * (level - 10), ResidentTalents.StationSpeed(bjarne), 0.0001f);
        Assert.AreEqual(Mathf.Clamp(People.ExtraPerLevel * (level - 10), 0f, People.MostExtra), ResidentTalents.ExtraChance(bjarne), 0.0001f);

        IReadOnlyList<SettlementSettings.WorkerRank> ranks = SettlementSettings.Current.WorkerRanks;
        var old = new ResidentRecord(bjarne.Resident, bjarne.Job);
        ResidentTalents.FromOldRank(old, ranks[ranks.Count - 1].crafts);
        Assert.AreEqual(ranks[ranks.Count - 1].name, ResidentTalents.RankName(old), "an old save's master is a master still");
    }

    [Test]
    public void AWorkersCraft_TrainsTheirJobsSkill()
    {
        int jobs = 0;
        foreach (ResidentDefinition who in All<ResidentDefinition>().Where(one => one.Jobs.Length > 0 && one.Jobs[0].WorkOrders.Count > 0))
        {
            JobDefinition job = who.Jobs[0];
            RecipeDefinition order = job.WorkOrders.Select(o => o.recipe).FirstOrDefault(r => r != null && r.Output != null);
            if (order == null || job.Skill == null)
            {
                continue;
            }

            jobs++;
            SettlementState home = Home(who.name);
            home.AssignJob(who, job);
            ResidentRecord record = home.Find(who);
            float before = record.Talents.ExperienceOf(job.Skill.Id);
            ResidentTalents.PractiseCraft(record, order);
            Assert.Greater(record.Talents.ExperienceOf(job.Skill.Id), before, $"{who.name}'s {order.name} trains {job.Skill.name}");
        }

        Assert.Greater(jobs, 3, "the trades with work orders");
    }

    [Test]
    public void ABondRank_OwesAPassionPick_FromTwoOffers()
    {
        SettlementState home = Home("Tor");
        ResidentRecord tor = home.Find(Person("Tor"));
        Assert.IsFalse(ResidentTalents.Pick(tor, Skill("Melee"), Passion.Keen), "nothing owed yet");
        ResidentTalents.OwePick(tor, "Trusted");
        List<(ProficiencyDefinition skill, Passion to)> offers = ResidentTalents.PickOffers(tor);
        Assert.AreEqual(2, offers.Count);
        Assert.AreNotEqual(offers[0].skill, offers[1].skill);
        Assert.IsTrue(offers.Any(offer => offer.to == Passion.Burning && ResidentTalents.PassionOf(tor, offer.skill) == Passion.Keen), "a Keen grown to Burning");
        Assert.IsTrue(ResidentTalents.Pick(tor, offers[1].skill, offers[1].to));
        Assert.AreEqual(offers[1].to, ResidentTalents.PassionOf(tor, offers[1].skill));
        Assert.AreEqual(0, tor.Talents.PicksOwed);
    }

    // ----- Traits -----

    [Test]
    public void EveryWrittenPerson_HasTwoOrThreeTraits_NoneExcludingAnother()
    {
        int people = 0;
        foreach (ResidentDefinition who in All<ResidentDefinition>().Where(one => one.Talents.Count > 0))
        {
            people++;
            Assert.That(who.Traits.Count, Is.InRange(2, 3), who.name);
            foreach (ResidentTraitDefinition trait in who.Traits)
            {
                Assert.NotNull(trait, who.name);
                Assert.IsFalse(string.IsNullOrWhiteSpace(trait.Description), trait.name + " says what it means on hover");
                Assert.Greater(trait.Effects.Count, 0, trait.name + " changes something");
                foreach (ResidentTraitDefinition other in who.Traits)
                {
                    Assert.IsFalse(trait.Excludes.Contains(other), $"{who.name}: {trait.name} excludes {other.name}");
                }
            }
        }

        Assert.GreaterOrEqual(people, 11);
    }

    [Test]
    public void Traits_AreAskedForByKind_AndBySkill()
    {
        SettlementState home = Home("Liv", "Gunnar", "Tor");
        ResidentRecord liv = home.Find(Person("Liv"));
        Assert.Greater(ResidentTraits.LearningOf(liv, Skill("Runecraft")), ResidentTraits.LearningOf(liv, Skill("Melee")), "Bookish: Runecraft only");
        ResidentRecord gunnar = home.Find(Person("Gunnar"));
        Assert.Greater(ResidentTraits.ForayShare(gunnar, 1), 0f, "a loner alone");
        Assert.Less(ResidentTraits.ForayShare(gunnar, 4), 0f, "a loner in a crowd");
        ResidentRecord tor = home.Find(Person("Tor"));
        Assert.Less(ResidentTraits.Sum(tor, TraitEffectKind.WorkSpeed), 0f, "Patient Hands is slower");
        Assert.AreEqual(ResidentTraits.Sum(tor, TraitEffectKind.WorkSpeed), ResidentTraits.WorkShare(tor, Skill("Woodcutting")), 0.0001f,
            "an effect for any work counts once at work with a skill");
        Assert.Greater(ResidentTraits.Sum(tor, TraitEffectKind.QualityChance), 0f, "and finer");
        Assert.Greater(ResidentRoutine.HoursOf(tor, SettlementSettings.Current.ResidentHours).WorkFrom, -1f);
        Assert.Less(ResidentRoutine.HoursOf(tor, SettlementSettings.Current.ResidentHours).WorkFrom, SettlementSettings.Current.ResidentHours.WorkFrom, "an early riser");
    }

    [Test]
    public void AForayParty_CountsItsLeader_AndFriendsGoingTogether()
    {
        SettlementState home = Home("Sigrid", "Eirik");
        ResidentRecord sigrid = home.Find(Person("Sigrid"));
        ResidentRecord eirik = home.Find(Person("Eirik"));
        ForaySettings settings = ForaySettings.Current;
        Assert.AreEqual(1, PeopleStandings.LevelOf(home, sigrid, eirik), "written friends start Friendly");
        float alone = Forays.PowerOf(sigrid, settings) + Forays.PowerOf(eirik, settings);
        float together = Forays.PowerOf(new[] { sigrid, eirik }, settings, null, home);
        float led = ResidentTraits.Sum(sigrid, TraitEffectKind.LeadsParty);
        Assert.Greater(led, 0f, "Sigrid leads");
        float expected = (Forays.PowerOf(sigrid, settings) * (1f + ResidentTraits.ForayShare(sigrid, 2))
                          + Forays.PowerOf(eirik, settings) * (1f + ResidentTraits.ForayShare(eirik, 2) + led)) * (1f + People.ForayFriends);
        Assert.AreEqual(expected, together, 0.01f);
        Assert.Greater(together, alone);
    }

    // ----- Spirits and inspired days -----

    [Test]
    public void Spirits_RiseAndFall_WithWhatIs()
    {
        SettlementState home = Home("Tor", "Ingrid");
        ResidentRecord tor = home.Find(Person("Tor"));
        Assert.AreEqual(1, PeopleStandings.KindWordsFor(home, tor), "Ingrid is kind to anyone who doesn't stand badly with her");
        Assert.AreEqual(Spirits.Steady, ResidentSpirits.Of(tor, home));
        tor.Inspiration = Inspiration.WorkFever;
        Assert.AreEqual(Spirits.Bright, ResidentSpirits.Of(tor, home), "kind words and an inspired day");
        tor.Inspiration = Inspiration.None;
        tor.Bruised = true;
        tor.Feel(ResidentSpirits.LostFeeling + "someone", home.DaysPassed + 2);
        Assert.AreEqual(Spirits.Low, ResidentSpirits.Of(tor, home), "bruised and missing a friend");
        Assert.IsTrue(ResidentSpirits.ReasonsOf(tor, home).Any(reason => reason.Steps < 0 && reason.Icon == "Skull"));
    }

    [Test]
    public void ABrightDawn_MayInspire_AndADaysInspirationEnds()
    {
        SettlementState home = Home("Tor", "Ingrid", "Yrsa");
        ResidentRecord tor = home.Find(Person("Tor"));
        ResidentRecord yrsa = home.Find(Person("Yrsa"));
        tor.Inspiration = Inspiration.Story;
        tor.InspiredOn = home.DaysPassed;
        List<ResidentRecord> inspired = Inspirations.Dawn(home, () => 0f);
        Assert.AreEqual(Inspiration.None, tor.Inspiration, "a story lasts the day");
        foreach (ResidentRecord record in inspired)
        {
            Assert.AreNotEqual(Inspiration.None, record.Inspiration);
        }

        Assert.IsFalse(inspired.Contains(yrsa) && ResidentSpirits.Of(yrsa, home) != Spirits.Bright, "only the bright");
        Assert.AreEqual(0, Inspirations.Dawn(new SettlementState(), () => 0f).Count);

        // Yrsa burns for Cooking (meals, not gear): her inspirations are never a finer piece of gear.
        for (float pick = 0f; pick < 1f; pick += 0.05f)
        {
            Assert.AreNotEqual(Inspiration.Craft, Inspirations.Choose(yrsa, pick), $"at {pick}");
        }

        SettlementState smithy = Home("Bjarne");
        ResidentRecord bjarne = smithy.Find(Person("Bjarne"));
        Assert.AreNotEqual(Inspiration.Craft, Inspirations.Choose(bjarne, 0f), "no bench of his own yet: no idea for it");
        smithy.AssignJob(bjarne.Resident, bjarne.Resident.Jobs[0]);
        Assert.AreEqual(Inspiration.Craft, Inspirations.Choose(bjarne, 0f), "the smith burns for Weaponcrafting");
    }

    [Test]
    public void AnInspiredSmithsPiece_IsAStepFiner_AndSigned()
    {
        ResidentRecord bjarne = Home("Bjarne").Find(Person("Bjarne"));
        RecipeDefinition recipe = All<RecipeDefinition>().First(r => r.Output != null && r.Output.HasDurability && CraftedWork.Of(r) == CraftedGoods.Weapons);
        Assert.IsNull(ResidentTalents.WorkerPiece(bjarne, recipe, 0.9999f), "a plain piece leaves nothing waiting");
        bjarne.Inspiration = Inspiration.Craft;
        string piece = ResidentTalents.WorkerPiece(bjarne, recipe, 0.9999f);
        Assert.AreEqual((int)ItemQuality.Fine + "|" + bjarne.Resident.DisplayName + "|" + recipe.Output.Id, piece);
        Assert.AreEqual(Inspiration.None, bjarne.Inspiration, "used");

        var queue = new StationQueue("probe", CraftingStationType.Anvil, 1, 1);
        queue.Lifts.Add(piece);
        ItemDefinition other = All<ItemDefinition>().First(item => item.HasDurability && item != recipe.Output);
        Assert.AreEqual(ItemQuality.Plain, ResidentTalents.Lift(queue, new ItemStack(other, 1)).Quality, "another item is left as it is");
        Assert.AreEqual(1, queue.Lifts.Count);
        ItemStack lifted = ResidentTalents.Lift(queue, new ItemStack(recipe.Output, 1));
        Assert.AreEqual(ItemQuality.Fine, lifted.Quality);
        Assert.AreEqual(bjarne.Resident.DisplayName, lifted.Maker);
        Assert.AreEqual(0, queue.Lifts.Count);
    }

    // ----- Friends and rivals -----

    [Test]
    public void FriendsAndFrictions_StartWritten_RivalsArgueEitherWay_AndTheLostAreMissed()
    {
        SettlementState home = Home("Sigrid", "Eirik", "Gunnar");
        ResidentRecord sigrid = home.Find(Person("Sigrid"));
        ResidentRecord gunnar = home.Find(Person("Gunnar"));
        Assert.AreEqual(-1, PeopleStandings.LevelOf(home, sigrid, gunnar), "written friction starts Cool");
        float before = home.Standings.ValueOf(sigrid.Resident.Id, gunnar.Resident.Id);
        Assert.IsTrue(PeopleStandings.Argue(home, sigrid, gunnar, 0f));
        Assert.Greater(home.Standings.ValueOf(sigrid.Resident.Id, gunnar.Resident.Id), before, "cleared the air");
        float cleared = home.Standings.ValueOf(sigrid.Resident.Id, gunnar.Resident.Id);
        Assert.IsFalse(PeopleStandings.Argue(home, sigrid, gunnar, 0.9999f));
        Assert.Less(home.Standings.ValueOf(sigrid.Resident.Id, gunnar.Resident.Id), cleared, "hardened");

        ResidentDefinition eirik = Person("Eirik");
        home.Find(eirik).Talents.SetExperience(Skill("Melee").Id, 12345f);
        home.LoseResident(eirik, "probe");
        Assert.AreEqual(eirik, PeopleStandings.Misses(home, sigrid), "his friend misses him");
        Assert.IsTrue(home.FindAgain(eirik));
        Assert.IsNull(PeopleStandings.Misses(home, sigrid));
        ResidentRecord found = home.Find(eirik);
        Assert.AreEqual(12345f, found.Talents.ExperienceOf(Skill("Melee").Id), 0.01f, "who he is came back with him");
        Assert.IsTrue(found.HasMark(People.ForestMark.Id), "the forest's mark");
        Assert.IsFalse(ResidentMarks.CanHeal(found, People.ForestMark) && found.Forgotten.Count > 0);
    }

    // ----- Marks -----

    [Test]
    public void ARaid_LeavesMarksByWhatHappened_AndFearsTurn()
    {
        ResidentRecord eirik = Home("Eirik").Find(Person("Eirik"));
        var trolls = new Dictionary<string, int> { ["bog_troll"] = 3 };
        List<MarkDefinition> came = ResidentMarks.AfterRaid(eirik, new RaidFacts { Extracted = true, KillsBy = trolls }, () => 0.9999f);
        Assert.IsTrue(came.Any(mark => mark.Id == "troll_wary"), "three trolls along");
        Assert.IsFalse(came.Any(mark => !mark.Good), "a clean raid leaves nothing hard");

        ResidentMarks.AfterRaid(eirik, new RaidFacts { Extracted = true, TimesDowned = 1, DownedBy = new List<string> { "bog_troll" } }, () => 0f);
        Assert.IsTrue(eirik.HasMark("old_wound"), "downed");
        Assert.IsFalse(eirik.HasMark("afraid_of_widows"), "a troll downed him: no fear of spiders");
        eirik.RemoveMark("old_wound");
        ResidentMarks.AfterRaid(eirik, new RaidFacts { Extracted = true, TimesDowned = 1, DownedBy = new List<string> { "black_widow" } }, () => 0f);
        Assert.IsTrue(eirik.HasMark("afraid_of_widows") && eirik.HasMark("old_wound"), "downed by a widow");
        MarkDefinition afraid = Mark("afraid_of_widows");
        ResidentMarks.AfterRaid(eirik, new RaidFacts { Extracted = true, KillsBy = new Dictionary<string, int> { ["black_widow_small"] = afraid.Count } }, () => 0.9999f);
        Assert.IsFalse(eirik.HasMark(afraid.Id));
        Assert.IsTrue(eirik.HasMark(afraid.TurnsInto.Id), "faced down");

        MarkDefinition wound = Mark("old_wound");
        Assert.AreEqual(wound, ResidentMarks.HealedBy(eirik, wound.HealedBy));
        Assert.IsTrue(ResidentMarks.Heal(eirik, wound));
        Assert.IsFalse(eirik.HasMark(wound.Id));

        var crowded = new ResidentRecord(Person("Eirik"));
        foreach (MarkDefinition mark in People.Marks.Where(mark => mark.Good))
        {
            ResidentMarks.Give(crowded, mark);
        }

        Assert.AreEqual(Mathf.Min(People.MostMarks, People.Marks.Count(mark => mark.Good)), ResidentMarks.Of(crowded).Count, "at most Most Marks good");

        // Earned by deeds once: pushed out by others, Troll-wary doesn't come back every raid after.
        var veteran = new ResidentRecord(Person("Eirik"));
        ResidentMarks.AfterRaid(veteran, new RaidFacts { Extracted = true, KillsBy = trolls }, () => 0.9999f);
        Assert.IsTrue(veteran.HasMark("troll_wary"));
        veteran.RemoveMark("troll_wary");
        ResidentMarks.AfterRaid(veteran, new RaidFacts { Extracted = true }, () => 0.9999f);
        Assert.IsFalse(veteran.HasMark("troll_wary"), "once");

        // The forest's mark holds while memories are lost: three more hard marks don't push it out.
        var found = new ResidentRecord(Person("Eirik"));
        found.Forgotten.Add(CompanionMemory.HardFight);
        ResidentMarks.FoundAgain(found);
        foreach (MarkDefinition mark in People.Marks.Where(mark => !mark.Good && mark != People.ForestMark))
        {
            ResidentMarks.Give(found, mark);
        }

        Assert.IsTrue(found.HasMark(People.ForestMark.Id), "held by the forest");
        Assert.LessOrEqual(ResidentMarks.Of(found).Count(mark => !mark.Good), People.MostMarks);
    }

    [Test]
    public void ACompanionsDodge_CanStillGrow_PastTheirKindsOwn()
    {
        int kinds = 0;
        foreach (CompanionDefinition kind in All<CompanionDefinition>())
        {
            kinds++;
            Assert.Greater(People.MostDodge, kind.ReadsAttacks, kind.name + ": a Wary trait or Melee footwork must still count");
        }

        Assert.Greater(kinds, 0);
    }

    // ----- Kit -----

    [Test]
    public void KitWarning_SaysBrokenBeforeWorn_AndNothingForSoundKit()
    {
        SettlementState home = Home("Gunnar");
        ResidentRecord gunnar = home.Find(Person("Gunnar"));
        List<ItemDefinition> items = All<ItemDefinition>().ToList();
        ItemDefinition blade = items.First(item => item.IsWeapon && item.Weapon.Kind == WeaponKind.Melee && item.HasDurability);
        ItemDefinition body = items.First(item => item.IsArmor && item.ArmorSlot == ArmorSlot.Chest && item.HasDurability);
        Assert.IsNull(CompanionKit.Warning(gunnar, out _), "no kit: nothing to say");

        gunnar.KitWeapon = new ItemStack(blade, 1);
        gunnar.KitBody = new ItemStack(body, 1).WithDurability(CompanionKit.WornBelow * 0.5f);
        StringAssert.Contains("nearly worn through", CompanionKit.Warning(gunnar, out bool broken));
        Assert.IsFalse(broken);

        // A worn weapon (checked first) and a broken body piece: the broken one is said, wherever it is.
        gunnar.KitWeapon = new ItemStack(blade, 1).WithDurability(CompanionKit.WornBelow * 0.5f);
        gunnar.KitBody = new ItemStack(body, 1).WithDurability(0f);
        string said = CompanionKit.Warning(gunnar, out broken);
        StringAssert.Contains("broken", said, "broken is said before worn");
        StringAssert.Contains(body.DisplayName, said);
        Assert.IsTrue(broken);

        gunnar.KitWeapon = new ItemStack(blade, 1);
        gunnar.KitBody = new ItemStack(body, 1);
        Assert.IsNull(CompanionKit.Warning(gunnar, out _), "sound kit: nothing to say");
    }

    [Test]
    public void GiveTheBest_TakesTheBestThatSuits_FromBagOrChests_OnlyWhenBetter()
    {
        SettlementState home = Home("Gunnar");
        ResidentRecord gunnar = home.Find(Person("Gunnar"));
        List<ItemDefinition> items = All<ItemDefinition>().ToList();
        List<ItemDefinition> blades = items.Where(item => item.IsWeapon && item.Weapon.Kind == WeaponKind.Melee && item.HasDurability && GearScore.Counts(item))
            .OrderBy(item => GearScore.Of(new ItemStack(item, 1))).ToList();
        ItemDefinition weak = blades.First();
        ItemDefinition strong = blades.Last();
        Assert.Less(GearScore.Of(new ItemStack(weak, 1)), GearScore.Of(new ItemStack(strong, 1)), "two blades of different worth");
        ItemDefinition bow = items.First(item => item.IsWeapon && item.Weapon.Kind == WeaponKind.Bow);
        Assert.Less(CompanionKit.Score(gunnar, new ItemStack(bow, 1), true), 0f, "a bow doesn't suit him");

        var bag = new ItemContainer(6, 1);
        var chests = new ItemContainer(6, 1);
        bag.Add(weak, 1);
        bag.Add(bow, 1);
        chests.Add(strong, 1);
        Assert.AreEqual(1, CompanionKit.GiveBest(gunnar, bag, chests, null), "one hand to fill: the weapon");
        Assert.AreEqual(strong, gunnar.KitWeapon.Item, "the better blade, from the chests");
        Assert.AreEqual(1, bag.Count(weak), "the weaker one stays in the bag");
        Assert.AreEqual(1, bag.Count(bow), "and the bow");

        Assert.AreEqual(0, CompanionKit.GiveBest(gunnar, bag, chests, null), "nothing better: nothing changes");
        Assert.AreEqual(strong, gunnar.KitWeapon.Item);

        // The swap: he carries the weak blade, the strong one waits in the chests; the weak one goes where the strong one came from.
        Assert.IsTrue(CompanionKit.TakeBack(gunnar, true, chests, null, null));
        int weakAt = Enumerable.Range(0, bag.SlotCount).First(i => bag.GetSlot(i).Item == weak);
        Assert.IsTrue(CompanionKit.Give(gunnar, bag, weakAt, chests, null));
        Assert.AreEqual(1, CompanionKit.GiveBest(gunnar, bag, chests, null));
        Assert.AreEqual(strong, gunnar.KitWeapon.Item, "the better one again");
        Assert.AreEqual(1, chests.Count(weak), "the one he had went back to the chests, where the better came from");
        Assert.AreEqual(0, bag.Count(weak));

        // A broken piece is never offered as the best.
        var worn = new ItemContainer(2, 1);
        worn.AddStack(new ItemStack(blades.Last(), 1).WithDurability(0f));
        Assert.Less(CompanionKit.Score(gunnar, worn.GetSlot(0), true), 0f, "broken: not given");
    }

    [Test]
    public void Kit_SuitsHowTheyFight_ScalesTheirBlow_Wears_AndBecomesTheirs()
    {
        SettlementState home = Home("Runa", "Gunnar");
        ResidentRecord runa = home.Find(Person("Runa"));
        ResidentRecord gunnar = home.Find(Person("Gunnar"));
        List<ItemDefinition> items = All<ItemDefinition>().ToList();
        ItemDefinition bow = items.First(item => item.IsWeapon && item.Weapon.Kind == WeaponKind.Bow && item.HasDurability);
        ItemDefinition blade = items.Where(item => item.IsWeapon && item.Weapon.Kind == WeaponKind.Melee && item.HasDurability).OrderByDescending(item => item.Weapon.Damage).First();
        ItemDefinition body = items.First(item => item.IsArmor && item.ArmorSlot == ArmorSlot.Chest && item.HasDurability);
        Assert.IsTrue(CompanionKit.Fits(runa, bow, true));
        Assert.IsFalse(CompanionKit.Fits(runa, blade, true), "an archer takes a bow");
        Assert.IsTrue(CompanionKit.Fits(gunnar, blade, true));
        Assert.IsFalse(CompanionKit.Fits(gunnar, bow, true));
        Assert.IsTrue(CompanionKit.Fits(gunnar, body, false));

        var bag = new ItemContainer(6, 1);
        bag.Add(blade, 1);
        Assert.IsTrue(CompanionKit.Give(gunnar, bag, 0, null, null));
        Assert.AreEqual(blade, gunnar.KitWeapon.Item);
        Assert.IsTrue(bag.GetSlot(0).IsEmpty);
        CompanionDefinition how = gunnar.Resident.RaidCompanion;
        float own = how.Weapon.Weapon.Damage;
        Assert.AreEqual(Mathf.Clamp(blade.Weapon.Damage / own, 0.5f, 3f), CompanionKit.DamageScale(gunnar, how), 0.0001f);

        for (int raid = 0; raid < People.KitNamedAfter; raid++)
        {
            Assert.IsFalse(CompanionKit.IsTheirs(gunnar, true));
            CompanionKit.AfterRaid(gunnar, true);
        }

        Assert.IsTrue(CompanionKit.IsTheirs(gunnar, true));
        StringAssert.StartsWith(gunnar.Resident.DisplayName + "'s", CompanionKit.NameOf(gunnar, true));
        Assert.Less(gunnar.KitWeapon.Durability, 1f, "worn by the raids");
        Assert.IsTrue(CompanionKit.TakeBack(gunnar, true, bag, null, null));
        Assert.IsTrue(gunnar.KitWeapon.IsEmpty);
        Assert.AreEqual(blade, bag.GetSlot(0).Item);
        Assert.IsTrue(CompanionKit.Give(gunnar, bag, 0, null, null), "mended and given back");
        Assert.IsTrue(CompanionKit.IsTheirs(gunnar, true), "taking it back to mend cost nothing of its raids");
    }

    // ----- A save -----

    [Test]
    public void WhoTheyAre_SurvivesASave_AndAnOldSaveKeepsItsRank()
    {
        SettlementState home = Home("Gunnar", "Sigrid");
        ResidentDefinition gunnarDef = Person("Gunnar");
        ResidentRecord gunnar = home.Find(gunnarDef);
        gunnar.Talents.SetExperience(Skill("Archery").Id, 4321f);
        gunnar.Talents.SetPassion(Skill("Mining").Id, Passion.Keen);
        gunnar.Talents.SetPicksOwed(1);
        gunnar.AddMark("old_wound");
        gunnar.AddDeed("kills:bog_troll", 2);
        gunnar.Feel("lost:someone", 7);
        gunnar.Inspiration = Inspiration.GoodFind;
        gunnar.InspiredOn = 3;
        ItemDefinition blade = All<ItemDefinition>().First(item => item.IsWeapon && item.Weapon.Kind == WeaponKind.Melee && item.HasDurability);
        gunnar.KitWeapon = new ItemStack(blade, 1).WithDurability(0.5f);
        gunnar.AddDeed("kit:" + blade.Id, 4);
        PeopleStandings.Change(home, gunnar, home.Find(Person("Sigrid")), 0.7f);
        float standing = home.Standings.ValueOf(gunnarDef.Id, Person("Sigrid").Id);

        var content = AssetDatabase.LoadAssetAtPath<ContentDatabase>("Assets/_Project/Resources/ContentDatabase.asset");
        SaveData data = SaveMapper.ToSaveData(null, null, "SafeHaven", null, DateTime.UtcNow, settlement: home);
        SettlementState read = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), content).Settlement;
        ResidentRecord back = read.Find(gunnarDef);
        Assert.AreEqual(4321f, back.Talents.ExperienceOf(Skill("Archery").Id), 0.01f);
        Assert.AreEqual(Passion.Keen, back.Talents.PassionOf(Skill("Mining").Id));
        Assert.AreEqual(1, back.Talents.PicksOwed);
        Assert.IsTrue(back.HasMark("old_wound"));
        Assert.AreEqual(2, back.DeedOf("kills:bog_troll"));
        Assert.AreEqual(7, back.FeelingUntil("lost:someone"));
        Assert.AreEqual(Inspiration.GoodFind, back.Inspiration);
        Assert.AreEqual(3, back.InspiredOn);
        Assert.AreEqual(blade, back.KitWeapon.Item);
        Assert.AreEqual(0.5f, back.KitWeapon.Durability, 0.001f);
        Assert.AreEqual(4, CompanionKit.RaidsWith(back, true));
        Assert.AreEqual(standing, read.Standings.ValueOf(gunnarDef.Id, Person("Sigrid").Id), 0.0001f);

        // Lost with all of it, and saved while lost: it waits with them.
        home.LoseResident(gunnarDef, "probe");
        data = SaveMapper.ToSaveData(null, null, "SafeHaven", null, DateTime.UtcNow, settlement: home);
        read = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), content).Settlement;
        FallenRecord lost = read.Fallen.First(one => one.Resident == gunnarDef);
        Assert.AreEqual(4321f, lost.Talents.ExperienceOf(Skill("Archery").Id), 0.01f);
        Assert.AreEqual(blade, lost.KitWeapon.Item);
        Assert.Contains("old_wound", lost.Marks);
        Assert.AreEqual(4, lost.Deeds["kit:" + blade.Id], "the kit's raids wait with them");

        // A save from before talents: the old rank, by crafts, becomes the job skill's level.
        var smithy = new SettlementState();
        ResidentDefinition bjarneDef = Person("Bjarne");
        smithy.AddResident(bjarneDef, bjarneDef.Jobs[0]);
        IReadOnlyList<SettlementSettings.WorkerRank> ranks = SettlementSettings.Current.WorkerRanks;
        smithy.Find(bjarneDef).WorkDone = ranks[ranks.Count - 1].crafts;
        data = SaveMapper.ToSaveData(null, null, "SafeHaven", null, DateTime.UtcNow, settlement: smithy);
        data.settlement.residents[0].talents = new TalentSaveData();
        ResidentRecord bjarne = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), content).Settlement.Find(bjarneDef);
        Assert.AreEqual(ranks[ranks.Count - 1].name, ResidentTalents.RankName(bjarne));
    }

    // ----- The second review's fixes -----

    [Test]
    public void SpiritsCountedForWork_MatchTheReasonsShown()
    {
        SettlementState home = Home("Tor", "Ingrid", "Gunnar");
        ResidentRecord tor = home.Find(Person("Tor"));
        ResidentRecord gunnar = home.Find(Person("Gunnar"));
        var states = new List<Action>
        {
            () => { },
            () => tor.Bruised = true,
            () => tor.Inspiration = Inspiration.Story,
            () => tor.Feel(ResidentSpirits.LostFeeling + "someone", home.DaysPassed + 1),
            () => tor.AddMark("old_wound"),
            () => home.AssignJob(tor.Resident, tor.Resident.Jobs[0]),
            () => PeopleGifts.Give(tor, tor.Resident.Loves[0], home.DaysPassed),
            // A custom that moves everyone's spirits (HavenCustoms): the cached steps went without it once.
            () => home.AddCustom(HavenSettings.Current.Customs.First(custom => custom.SpiritSteps != 0).Id),
        };
        int checkedStates = 0;
        foreach (Action change in states)
        {
            change();
            foreach (ResidentRecord record in new[] { tor, gunnar })
            {
                int shown = ResidentSpirits.ReasonsOf(record, home).Sum(reason => reason.Steps);
                Assert.AreEqual(shown, ResidentSpirits.StepsOf(record, home), $"{record.Resident.name}, state {checkedStates}");
            }

            checkedStates++;
        }

        Assert.AreEqual(states.Count, checkedStates);
    }

    [Test]
    public void AFriendWhoCameWhileTheyWereLost_IsAFriendOnceTheyAreFound()
    {
        SettlementState home = Home("Eirik");
        ResidentDefinition eirik = Person("Eirik");
        home.LoseResident(eirik, "probe");
        home.AddResident(Person("Sigrid"));
        Assert.IsTrue(home.FindAgain(eirik));
        Assert.AreEqual(1, PeopleStandings.LevelOf(home, home.Find(eirik), home.Find(Person("Sigrid"))), "written friends, though one was lost");
    }

    [Test]
    public void EarningAFearsOpposite_PutsTheFearAway()
    {
        ResidentRecord eirik = Home("Eirik").Find(Person("Eirik"));
        MarkDefinition afraid = Mark("afraid_of_widows");
        Assert.IsTrue(ResidentMarks.Give(eirik, afraid));
        Assert.IsTrue(ResidentMarks.Give(eirik, afraid.TurnsInto));
        Assert.IsFalse(eirik.HasMark(afraid.Id), "not afraid of what they have learned to fell");
    }

    [Test]
    public void ABondRanksPick_IsPaidOnce_EvenFoundAgain()
    {
        ResidentRecord tor = Home("Tor").Find(Person("Tor"));
        ResidentTalents.OwePick(tor, "Trusted");
        ResidentTalents.OwePick(tor, "Trusted");
        Assert.AreEqual(1, tor.Talents.PicksOwed);
        ResidentTalents.OwePick(tor, "Sworn");
        Assert.AreEqual(2, tor.Talents.PicksOwed);
    }

    // Bug hunt, 2026-11-25: a pick was owed only on crossing into a rank, so a companion loaded at 3 raids from a save before picks
    // was Trusted for good and never owed Trusted's pick; a bond that jumped two ranks owed only the higher one.
    [Test]
    public void EveryBondRankHeld_OwesItsPickOnce_HoweverItWasReached()
    {
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        Assert.Greater(ranks.Count, 1, "the test needs two ranks to jump");
        ResidentRecord tor = Home("Tor").Find(Person("Tor"));
        tor.Bond = ranks.Max(rank => rank.raids); // as an old save loads it: every rank held, none crossed
        Assert.AreEqual(ranks.Count, PeopleBond.OweReachedRanks(tor));
        Assert.AreEqual(ranks.Count, tor.Talents.PicksOwed, "one for each rank held");
        Assert.AreEqual(0, PeopleBond.OweReachedRanks(tor), "loaded again: nothing more");

        ResidentRecord yrsa = Home("Yrsa").Find(Person("Yrsa"));
        Assert.IsTrue(PeopleBond.Grow(yrsa, ranks.Max(rank => rank.raids), "one great deed"));
        Assert.AreEqual(ranks.Count, yrsa.Talents.PicksOwed, "a jump past two ranks owes both");
    }

    // Bond rank lines (Docs/BondRankUpLines_2026-12-10.md): a save from before them holds ranks with no line deed. Those count as said on
    // load, or an old save would suddenly owe lines for ranks held long ago, and say the old rank's line first on reaching the next one
    // (review of 2026-12-10); a waiting Rose In Rank memory becomes the held rank's line; a rank reached since keeps its owed line.
    [Test]
    public void AnOldSavesHeldRanks_OweNoLine_ButARankReachedSince_KeepsItsLineThroughASave()
    {
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        IReadOnlyList<CompanionMemoryLines> general = SettlementSettings.Current.MemoryLines;
        Assert.Greater(ranks.Count, 1, "Trusted and Sworn");
        Assert.IsTrue(People.RankLineEachRank, "the shipped rule: a line for each rank");
        SettlementState home = Home("Tor", "Gunnar", "Bjarne", "Yrsa");
        // As an old save holds them, no line deed: Tor every rank, Gunnar only the first, Bjarne the first with the raid that rose into it
        // not yet talked of.
        home.Find(Person("Tor")).Bond = ranks.Max(rank => rank.raids);
        home.Find(Person("Gunnar")).Bond = ranks[0].raids;
        home.Find(Person("Bjarne")).Bond = ranks[0].raids;
        home.Find(Person("Bjarne")).Memory = CompanionMemory.RoseInRank;
        ResidentRecord yrsa = home.Find(Person("Yrsa"));
        Assert.IsTrue(PeopleBond.Grow(yrsa, ranks[0].raids, "gift"));
        Assert.IsTrue(PeopleBond.OwesRankLine(yrsa, ranks[0]), "reached now: owed");

        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        ResidentRecord tor = back.Find(Person("Tor"));
        int checkedRanks = 0;
        foreach (CompanionBondRank rank in ranks)
        {
            Assert.AreEqual(rank, CompanionBond.RankFor(Mathf.FloorToInt(tor.Bond), new[] { rank }), $"{rank.name} is held");
            Assert.AreEqual(PeopleBond.RankLineSaid, tor.DeedOf(PeopleBond.RankLineDeed(rank)), $"{rank.name}, held before rank lines: counted as said");
            Assert.IsFalse(PeopleBond.OwesRankLine(tor, rank), $"{rank.name}: no line owed");
            checkedRanks++;
        }

        Assert.Greater(checkedRanks, 1);
        Assert.IsNull(PeopleBond.TakeRankLine(tor, general), "nothing to say of ranks held before");

        // Gunnar reaches the next rank: its line only, not the old rank's first.
        ResidentRecord gunnar = back.Find(Person("Gunnar"));
        Assert.AreEqual(PeopleBond.RankLineSaid, gunnar.DeedOf(PeopleBond.RankLineDeed(ranks[0])), "the old rank, counted as said on load");
        Assert.IsTrue(PeopleBond.Grow(gunnar, ranks[1].raids - gunnar.Bond, "wish met"));
        Assert.IsFalse(PeopleBond.OwesRankLine(gunnar, ranks[0]), "the old rank owes nothing on reaching the next");
        string sworn = CompanionBond.RankLineFor(1, gunnar.Resident.Id, gunnar.Resident.MemoryLines, general);
        Assert.IsNotNull(sworn, "the shipped general Rose In Rank line");
        Assert.AreEqual(sworn, PeopleBond.TakeRankLine(gunnar, general));
        Assert.IsNull(PeopleBond.TakeRankLine(gunnar, general), "one line for one rank reached");

        // Bjarne's waiting memory is the held rank's line now, owed and said once.
        ResidentRecord bjarne = back.Find(Person("Bjarne"));
        Assert.AreEqual(CompanionMemory.None, bjarne.Memory, "the memory became the rank's line");
        Assert.IsTrue(PeopleBond.OwesRankLine(bjarne, ranks[0]));
        Assert.AreEqual(CompanionBond.RankLineFor(0, bjarne.Resident.Id, bjarne.Resident.MemoryLines, general), PeopleBond.TakeRankLine(bjarne, general));
        Assert.IsNull(PeopleBond.TakeRankLine(bjarne, general));

        Assert.IsTrue(PeopleBond.OwesRankLine(back.Find(Person("Yrsa")), ranks[0]), "a rank reached since is still owed after a save");
        Assert.IsFalse(PeopleBond.OwesRankLine(back.Find(Person("Yrsa")), ranks[1]), "and only the rank reached");
    }

    // Review of 2026-12-10: someone who reached a rank before rank lines and was then lost, or found again and is climbing back, held no
    // rank on load, so nothing counted its line as said, and they said it again on reaching it (the user's answer 5: once per person).
    // The pick owed at that rank, kept through the forest, says it was reached.
    [Test]
    public void ARankReachedBeforeRankLines_FoundAgainOrStillLost_SaysNoLineThroughASave()
    {
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        Assert.Greater(ranks.Count, 0, "Trusted");
        Assert.IsTrue(People.RankLineEachRank, "the shipped rule: a line for each rank");
        Assert.IsTrue(People.PicksAtBondRanks, "the evidence: a pick owed at each rank reached");
        ResidentDefinition torDef = Person("Tor"), yrsaDef = Person("Yrsa");
        SettlementState home = Home("Tor", "Yrsa");
        // As an old save holds them: each reached the first rank before rank lines (its pick owed, no line deed); Tor was lost and found
        // again, a stranger below it now, and Yrsa is still lost.
        foreach (ResidentDefinition who in new[] { torDef, yrsaDef })
        {
            ResidentRecord record = home.Find(who);
            record.Bond = ranks[0].raids;
            Assert.Greater(PeopleBond.OweReachedRanks(record), 0, $"{who.name}: the pick of the rank reached");
            Assert.AreEqual(0, record.DeedOf(PeopleBond.RankLineDeed(ranks[0])), "no line deed, as before rank lines");
            home.LoseResident(who, "probe");
        }

        Assert.IsTrue(home.FindAgain(torDef));
        Assert.IsNull(PeopleBond.Rank(home.Find(torDef)), "found again: below the rank");

        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        Assert.AreEqual(PeopleBond.RankLineSaid, back.Find(torDef).DeedOf(PeopleBond.RankLineDeed(ranks[0])), "at home: counted as said on load");
        FallenRecord lost = back.Fallen.First(one => one.Resident == yrsaDef);
        Assert.AreEqual(PeopleBond.RankLineSaid, lost.Deeds[PeopleBond.RankLineDeed(ranks[0])], "in the forest: counted as said on load");
        Assert.IsTrue(back.FindAgain(yrsaDef));

        int checkedPeople = 0;
        foreach (ResidentDefinition who in new[] { torDef, yrsaDef })
        {
            ResidentRecord record = back.Find(who);
            Assert.IsTrue(PeopleBond.Grow(record, ranks[0].raids, "back to it"), $"{who.name} climbs back to the rank");
            Assert.IsFalse(PeopleBond.OwesRankLine(record, ranks[0]), $"{who.name}: said before, never again");
            Assert.IsNull(PeopleBond.TakeRankLine(record, SettlementSettings.Current.MemoryLines), who.name);
            checkedPeople++;
        }

        Assert.AreEqual(2, checkedPeople);
    }

    [Test]
    public void AnOldSavesRank_IsNeverSlowerThanItWas()
    {
        IReadOnlyList<SettlementSettings.WorkerRank> ranks = SettlementSettings.Current.WorkerRanks;
        ResidentDefinition who = All<ResidentDefinition>().First(one => one.Jobs.Length > 0 && one.Jobs[0].Skill != null);
        int checkedRanks = 0;
        foreach (SettlementSettings.WorkerRank rank in ranks)
        {
            var old = new ResidentRecord(who, who.Jobs[0]);
            ResidentTalents.FromOldRank(old, rank.crafts);
            Assert.GreaterOrEqual(ResidentTalents.StationSpeed(old), rank.speed - 0.0001f, rank.name);
            Assert.AreEqual(rank.name, ResidentTalents.RankName(old), "and keeps its name");
            checkedRanks++;
        }

        Assert.Greater(checkedRanks, 1);
    }

    // ----- Bond, gifts, news (Docs/PeopleSystemReview_2026-11-23.md) -----

    [Test]
    public void TheBond_GrowsFromMoreThanRaids_AndItsRankOwesAPick()
    {
        SettlementState home = Home("Yrsa");
        ResidentRecord yrsa = home.Find(Person("Yrsa"));
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        Assert.IsNull(PeopleBond.Rank(yrsa), "no bond yet");
        Assert.AreEqual(0, yrsa.RaidsAlong);
        int grown = 0;
        while (PeopleBond.Rank(yrsa) == null && grown < 100)
        {
            PeopleBond.Grow(yrsa, People.BondWish, "probe");
            grown++;
        }

        Assert.AreEqual(ranks[0].name, PeopleBond.Rank(yrsa).name, "a cook who never raided reaches the first rank");
        Assert.AreEqual(Mathf.CeilToInt(ranks[0].raids / People.BondWish - 0.0001f), grown);
        Assert.AreEqual(1, yrsa.Talents.PicksOwed, "and a passion to grow");
        Assert.IsFalse(PeopleBond.Grow(yrsa, 0f, "nothing"));
    }

    [Test]
    public void AGiftTheyLove_LiftsTheirSpirits_OnceADay()
    {
        SettlementState home = Home("Hild");
        ResidentRecord hild = home.Find(Person("Hild"));
        Assert.AreEqual(2, hild.Resident.Loves.Count, "two things they love");
        ItemDefinition other = All<ItemDefinition>().First(item => !hild.Resident.Loves.Contains(item));
        int today = home.DaysPassed;
        Assert.IsFalse(PeopleGifts.Give(hild, other, today), "not something they love");
        int before = ResidentSpirits.StepsOf(hild, home);
        float bond = hild.Bond;
        Assert.IsTrue(PeopleGifts.Give(hild, hild.Resident.Loves[0], today));
        Assert.AreEqual(before + 1, ResidentSpirits.StepsOf(hild, home));
        Assert.AreEqual(bond + People.BondGift, hild.Bond, 0.0001f);
        Assert.IsFalse(PeopleGifts.Give(hild, hild.Resident.Loves[1], today), "one a day");
        Assert.IsTrue(PeopleGifts.Give(hild, hild.Resident.Loves[1], today + 1));
        Assert.IsFalse(PeopleGifts.Glad(hild, today + 1 + People.GiftDays), "it fades");

        int people = 0;
        foreach (ResidentDefinition who in All<ResidentDefinition>().Where(one => one.Talents.Count > 0))
        {
            people++;
            Assert.AreEqual(2, who.Loves.Count(item => item != null), who.name + " loves two things");
        }

        Assert.GreaterOrEqual(people, 11);
    }

    [Test]
    public void AnOldSave_StartsTheBondAtItsRaidsAlong()
    {
        SettlementState home = Home("Eirik");
        ResidentDefinition eirik = Person("Eirik");
        home.Find(eirik).RaidsAlong = 5;
        var content = AssetDatabase.LoadAssetAtPath<ContentDatabase>("Assets/_Project/Resources/ContentDatabase.asset");
        SaveData data = SaveMapper.ToSaveData(null, null, "SafeHaven", null, DateTime.UtcNow, settlement: home);
        data.settlement.residents[0].bond = -1f;
        ResidentRecord read = SaveMapper.FromSaveData(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data)), content).Settlement.Find(eirik);
        Assert.AreEqual(5f, read.Bond, 0.0001f);
    }

    [Test]
    public void NewsAway_WaitsForTheHomecoming_AFewLinesAtMost()
    {
        PeopleNews.ForgetGame();
        try
        {
            for (int i = 0; i < 5; i++)
            {
                PeopleNews.Tell("news " + i);
            }

            // Edit mode is no Haven of one's own: kept for the homecoming.
            List<string> lines = PeopleNews.TakeAway(2);
            Assert.AreEqual(2, lines.Count);
            StringAssert.StartsWith("news 3", lines[0]);
            StringAssert.Contains("3 more", lines[1]);
            Assert.AreEqual(0, PeopleNews.TakeAway(2).Count, "taken once");
        }
        finally
        {
            PeopleNews.ForgetGame();
        }
    }

    // ----- Any job for anyone, the companion's homecoming (Docs/PeopleSystemReview_2026-11-23.md §2.1-2.3) -----

    [Test]
    public void AKnownTrade_IsOpenToAnyone_WhileItHasRoom_AndAnUnknownOneToNobody()
    {
        SettlementState home = Home("Bjarne", "Tor", "Sigrid");
        ResidentDefinition bjarne = Person("Bjarne"), tor = Person("Tor"), sigrid = Person("Sigrid");
        JobDefinition smith = bjarne.Jobs[0], leader = sigrid.Jobs[0];
        Assert.Contains(smith, home.KnownJobs());
        JobDefinition unknown = All<JobDefinition>().First(job => !home.KnownJobs().Contains(job));

        bool learnable = smith.Workplace == null || BuildingGate.MayLearn(smith.Workplace);
        Assert.AreEqual(learnable, home.JobsOpenTo(tor).Contains(smith), "the smith's trade is Bjarne's, known here, with room");
        Assert.IsFalse(home.JobsOpenTo(tor).Contains(unknown), "nobody here has that trade: its rescue still brings it");
        home.AssignJob(bjarne, smith);
        Assert.IsFalse(home.JobsOpenTo(tor).Contains(smith), "one smithy (or none yet): room for one smith");
        Assert.IsTrue(home.JobsOpenTo(bjarne).Contains(smith), "his own trade is always his");

        home.AssignJob(sigrid, leader);
        Assert.IsFalse(home.JobsOpenTo(tor).Contains(leader), "one holder while one of its workplace stands (or none yet)");
        Assert.IsTrue(home.JobsOpenTo(sigrid).Contains(leader), "a job held stays in the holder's own list");
    }

    [Test]
    public void TwoHoldingOneJob_CountItsBonusOnce()
    {
        SettlementState home = Home("Gunnar", "Yrsa");
        JobDefinition fisher = Person("Gunnar").Jobs.First(job => job.name == "Fisher");
        home.AssignJob(Person("Gunnar"), fisher);
        home.AssignJob(Person("Yrsa"), fisher);
        Assert.AreEqual(2, home.Residents.Count(record => record.Job == fisher));
        Assert.AreEqual(1, home.JobBonus(job => job == fisher ? 1 : 0), "counted once");
    }

    [Test]
    public void TheHomecoming_ShowsWhatTheRaidMadeOfThem()
    {
        RaidDefinition raid = All<RaidDefinition>().First();
        var none = new RaidModifierDefinition[0];
        var session = new RaidSession(raid, none, RaidParameters.Calculate(raid, none), null, "SafeHaven");
        session.End(RaidOutcome.Extracted);
        RaidReport report = RaidReport.Create(session, null, null);
        report.Companion = Person("Gunnar");
        report.CompanionSkill = Skill("Melee");
        report.CompanionLevelBefore = 14;
        report.CompanionLevelAfter = 15;
        report.CompanionNewRank = "Trusted";
        report.CompanionMarks.Add(Mark("troll_wary"));
        List<KitCardFace> faces = RaidReportCards.CompanionFaces(report);
        Assert.AreEqual(3, faces.Count, "their skill, the mark, a passion to grow");
        StringAssert.Contains("14 → 15", faces[0].Name);
        report.CompanionLost = true;
        Assert.AreEqual(0, RaidReportCards.CompanionFaces(report).Count, "nothing to show of one the forest has");
    }

    // ----- Habits (Docs/PeopleSystemReview_2026-11-23.md §1.2) -----

    [Test]
    public void AHabit_TakesThemOutOfTheFire_InItsHours()
    {
        ResidentRecord gunnar = Home("Gunnar").Find(Person("Gunnar"));
        Assert.IsTrue(PeopleHabits.Now(gunnar, 12.5f, ResidentActivity.Meal, out TraitHabit meal), "a loner eats apart");
        Assert.AreEqual(HabitPlace.Edge, meal.place);
        Assert.IsTrue(PeopleHabits.Now(gunnar, 20f, ResidentActivity.Fire, out _), "and spends the evening at the edge");
        Assert.IsFalse(PeopleHabits.Now(gunnar, 15f, ResidentActivity.Fire, out _), "outside its hours");
        Assert.IsFalse(PeopleHabits.Now(gunnar, 20f, ResidentActivity.Work, out _), "never instead of work");
        Assert.IsTrue(new TraitHabit(HabitPlace.Lanes, 22f, 2f).At(1f), "a span past midnight");
        Assert.IsFalse(new TraitHabit(HabitPlace.Lanes, 22f, 2f).At(12f));

        int habits = 0;
        foreach (ResidentTraitDefinition trait in All<ResidentTraitDefinition>())
        {
            foreach (TraitHabit habit in trait.Habits)
            {
                habits++;
                Assert.AreNotEqual(habit.from, habit.until, trait.name + ": an hour or more");
            }
        }

        Assert.Greater(habits, 5, "the traits have habits");
    }

    // ----- Step 7 and the review of steps 1-4 -----

    [Test]
    public void AStoryNamingNobody_IsFilledByTheTradesOwn_OrAnyoneWhileTheyAreLost()
    {
        SettlementState home = Home("Bjarne", "Tor");
        ResidentDefinition bjarne = Person("Bjarne"), tor = Person("Tor");
        JobDefinition smith = bjarne.Jobs[0];
        Assert.IsTrue(home.FillsTrade(home.Find(bjarne), smith), "his own trade");
        Assert.IsFalse(home.FillsTrade(home.Find(tor), smith), "Tor holding it while Bjarne lives here doesn't do Bjarne's step");
        home.LoseResident(bjarne, "probe");
        Assert.IsTrue(home.FillsTrade(home.Find(tor), smith), "anyone while its own are lost: nobody locks the game");
    }

    [Test]
    public void TheStationsWorker_IsTheBestWhoHoldsIt_AndALessonsTier_IsTheirOwn()
    {
        SettlementState home = Home("Bjarne", "Tor");
        ResidentDefinition bjarne = Person("Bjarne"), tor = Person("Tor");
        JobDefinition smith = bjarne.Jobs[0];
        home.AssignJob(tor, smith);
        home.AssignJob(bjarne, smith);
        Assert.AreEqual(bjarne, home.WorkerAt(smith.Workplace.Station).Resident, "the better smith works the smithy");
        ResidentRecord torAsSmith = home.Find(tor);
        Assert.AreEqual(LevelingSettings.Current.TierBand(ResidentTalents.LevelOf(torAsSmith, smith.Teaches)), ExperienceTracker.LessonTier(torAsSmith),
            "not his trade: his own level, not the smithy's tier");
    }

    [Test]
    public void RivalsOnAForay_CostWhatFriendsGive_AndAFriendMentors()
    {
        SettlementState home = Home("Sigrid", "Gunnar", "Tor", "Bjarne");
        ResidentRecord sigrid = home.Find(Person("Sigrid")), gunnar = home.Find(Person("Gunnar"));
        Assert.AreEqual(-1, PeopleStandings.LevelOf(home, sigrid, gunnar));
        Assert.AreEqual(-People.ForayRivals, PeopleStandings.ForayBonus(new[] { sigrid, gunnar }, home), 0.0001f);

        ResidentRecord tor = home.Find(Person("Tor")), bjarne = home.Find(Person("Bjarne"));
        ProficiencyDefinition weapons = Skill("Weaponcrafting");
        int level = ResidentTalents.LevelOf(tor, weapons);
        Assert.GreaterOrEqual(ResidentTalents.LevelOf(bjarne, weapons), level + People.MentorGap, "the smith knows far more");
        Assert.AreEqual(1f, ResidentTalents.Mentored(tor, weapons, level, home), 0.0001f, "Friendly isn't enough");
        home.SetStanding(tor.Resident.Id, bjarne.Resident.Id, 2f);
        Assert.AreEqual(1f + People.MentorShare, ResidentTalents.Mentored(tor, weapons, level, home), 0.0001f, "a Friend who knows far more teaches");
        Assert.AreEqual(1f, ResidentTalents.Mentored(bjarne, weapons, ResidentTalents.LevelOf(bjarne, weapons), home), 0.0001f, "not the other way");

        // A mentor teaches at home: away (a raid, a foray) the same practice is unhelped.
        GameSession.StartNewGame();
        try
        {
            SettlementState own = GameSession.Home;
            own.AddResident(Person("Tor"));
            own.AddResident(Person("Bjarne"));
            ResidentRecord learner = own.Find(Person("Tor")), master = own.Find(Person("Bjarne"));
            own.SetStanding(learner.Resident.Id, master.Resident.Id, 2f);
            float before = learner.Talents.ExperienceOf(weapons.Id);
            ResidentTalents.Practise(learner, weapons, 1, 1f, atHome: false);
            float away = learner.Talents.ExperienceOf(weapons.Id) - before;
            before = learner.Talents.ExperienceOf(weapons.Id);
            ResidentTalents.Practise(learner, weapons, 1, 1f);
            float atHome = learner.Talents.ExperienceOf(weapons.Id) - before;
            Assert.Greater(away, 0f);
            Assert.AreEqual(away * (1f + People.MentorShare), atHome, away * 0.02f, "taught at home only");
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void AForayGoneWrong_InTheMarsh_MayLeaveItsMark()
    {
        ResidentRecord asa = Home("Asa").Find(Person("Asa"));
        Assert.AreEqual(0, ResidentMarks.AfterEvent(asa, MarkCause.ForayFailed, "troll-valley-2", () => 0f).Count, "not the marsh");
        List<MarkDefinition> came = ResidentMarks.AfterEvent(asa, MarkCause.ForayFailed, "moss-marsh-3", () => 0f);
        Assert.IsTrue(came.Any(mark => mark.Id == "lost_in_the_mire"));
        Assert.IsTrue(ResidentMarks.AfterEvent(asa, MarkCause.BreachWon, "", () => 0f).Any(mark => mark.Good), "a breach won");
    }

    [Test]
    public void AFavouriteDish_IsEatenFirst_AndLiftsTheirSpirits()
    {
        HomeLifeSettings settings = HomeLifeSettings.Current;
        SettlementState home = Home("Tor");
        ResidentRecord tor = home.Find(Person("Tor"));
        ItemDefinition dish = tor.Resident.FavouriteDish;
        Assert.IsNotNull(dish, "Tor has a favourite dish");
        Assert.IsTrue(ResidentMeals.IsFood(dish, settings), "one the people may eat");
        var bread = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/Food/BarleyBread.asset");
        Assert.AreNotEqual(dish, bread);
        Assert.Less(bread.Value, dish.Value, "the canary: the bread sorts first by the usual rule");

        var chests = new ItemContainer(10, 6);
        chests.Add(bread, 9);
        chests.Add(dish, settings.FavouriteKeeps);
        home.NoteBuilt(settings.MealsFrom, 1);
        ResidentMeals.Eat(home, chests, settings);
        Assert.AreEqual(settings.FavouriteKeeps, chests.Count(dish), "the last of it stays the player's (raid food)");
        Assert.Less(tor.FeelingUntil(ResidentMeals.FavouriteFeeling), home.DaysPassed);

        home.PassDay();
        chests.Add(dish, 2);
        Assert.IsFalse(ResidentSpirits.ReasonsOf(tor, home).Any(reason => reason.Words.Contains("favourite")));
        string said = ResidentMeals.Eat(home, chests, settings);
        Assert.AreEqual(settings.FavouriteKeeps + 1, chests.Count(dish), "their favourite first, one");
        StringAssert.Contains("A favourite for Tor", said, "the breakfast says so");
        Assert.AreEqual(home.DaysPassed, tor.FeelingUntil(ResidentMeals.FavouriteFeeling), "and the day is better for it");
        Assert.IsTrue(ResidentSpirits.ReasonsOf(tor, home).Any(reason => reason.Words.Contains("favourite") && reason.Steps > 0));
        Assert.AreEqual(ResidentSpirits.ReasonsOf(tor, home).Sum(reason => reason.Steps), ResidentSpirits.StepsOf(tor, home), "the steps agree");

        // A treat, not their diet: not again until Favourite Every Days have passed.
        for (int day = 1; day < settings.FavouriteEveryDays; day++)
        {
            home.PassDay();
            ResidentMeals.Eat(home, chests, settings);
            Assert.AreEqual(settings.FavouriteKeeps + 1, chests.Count(dish), $"day {day} after: not yet");
        }

        home.PassDay();
        ResidentMeals.Eat(home, chests, settings);
        Assert.AreEqual(settings.FavouriteKeeps, chests.Count(dish), "and then again");

        // Without it in the chests, nothing is said of it.
        SettlementState other = Home("Tor");
        ResidentRecord plainDay = other.Find(Person("Tor"));
        other.NoteBuilt(settings.MealsFrom, 1);
        var plain = new ItemContainer(10, 6);
        plain.Add(bread, 3);
        ResidentMeals.Eat(other, plain, settings);
        Assert.Less(plainDay.FeelingUntil(ResidentMeals.FavouriteFeeling), other.DaysPassed);
    }

    [Test]
    public void HomeLikings_LiveOnThePerson()
    {
        HomeLifeSettings settings = HomeLifeSettings.Current;
        int count = 0;
        foreach (ResidentDefinition resident in All<ResidentDefinition>().Where(one => one.HomeLiking != null))
        {
            count++;
            Assert.AreSame(resident.HomeLiking, settings.LikingOf(resident), resident.name);
            Assert.AreEqual(resident, resident.HomeLiking.resident, $"{resident.name}'s liking names them");
            Assert.IsTrue(settings.Features.Any(feature => feature.name == resident.HomeLiking.likes), $"{resident.name}: a feature");
            Assert.IsNotNull(resident.FavouriteDish, $"{resident.name} has a favourite dish");
        }

        Assert.GreaterOrEqual(count, 11, "the eleven who have a home liking");
        Assert.AreEqual(count, settings.Likings.Count, "one owner: nothing left in the old list besides");
    }

    [Test]
    public void AnAskFromWhoTheyAre_IsAskedOfWhoeverFits_AndOneAskEach()
    {
        var requests = AssetDatabase.LoadAssetAtPath<HavenRequestSettings>("Assets/_Project/Resources/HavenRequestSettings.asset");
        HavenRequestDefinition salve = requests.Find("old-wound-salve");
        Assert.IsNotNull(salve);
        Assert.IsTrue(salve.HealsMark && salve.IsPersonal);
        SettlementState home = Home("Tor", "Asa");
        Assert.IsFalse(salve.CanAsk(home, "Summer"), "nobody carries the wound");
        ResidentRecord asa = home.Find(Person("Asa"));
        ResidentMarks.Give(asa, salve.WhileMarked);
        Assert.IsTrue(asa.HasMark(salve.WhileMarked.Id));
        Assert.IsTrue(salve.CanAsk(home, "Summer"));
        Assert.AreEqual(asa.Resident, salve.AskerIn(home));
        Assert.AreEqual(asa.Resident.DisplayName, salve.NameIn(home));

        // Posted for Asa, it stays hers: Tor carrying the wound too doesn't take it, and healed, it comes down rather than moving on.
        ResidentRecord tor = home.Find(Person("Tor"));
        ResidentMarks.Give(tor, salve.WhileMarked);
        Assert.AreEqual(tor.Resident, salve.AskerIn(home), "the canary: unposted, the first who fits (Tor came home first)");
        home.AddRequest(salve.Id, asa.Resident.Id);
        Assert.AreEqual(asa.Resident, salve.AskerIn(home), "posted for Asa");
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))),
            Resources.Load<ContentDatabase>(ContentDatabase.ResourceName));
        Assert.AreEqual(asa.Resident, salve.AskerIn(back), "and saved so");
        Assert.IsTrue(ResidentMarks.Heal(asa, salve.WhileMarked));
        Assert.IsNull(salve.AskerIn(home), "healed: nobody asks it, not Tor");
        home.RemoveRequest(salve.Id);
        Assert.IsNull(home.RequestAsker(salve.Id));

        HavenRequestDefinition parchment = requests.Find("bookish-parchment");
        Assert.IsFalse(parchment.CanAsk(Home("Tor"), "Summer"), "nobody Bookish");
        Assert.AreEqual(Person("Liv"), parchment.AskerIn(Home("Tor", "Liv")));

        // Everyone home, a wound on everyone: never two asks for one person, by who would ask them.
        var full = new SettlementState();
        foreach (ResidentDefinition resident in All<ResidentDefinition>())
        {
            if (full.Find(resident) == null)
            {
                full.AddResident(resident);
                ResidentMarks.Give(full.Find(resident), salve.WhileMarked);
            }
        }

        bool personal = false;
        for (int day = 0; day < 30; day++)
        {
            var askers = new HashSet<ResidentDefinition>();
            foreach (HavenRequestDefinition request in HavenRequestSettings.Choose(requests.Requests, null, 3, full, "Summer", day))
            {
                personal |= request.WhileMarked != null || request.WhileTrait != null;
                Assert.IsTrue(!request.IsPersonal || askers.Add(request.AskerIn(full)), $"day {day}: one ask per person");
            }
        }

        Assert.IsTrue(personal, "the canary: asks from who they are were chosen at all");
    }

    [Test]
    public void PeopleObjectives_CountTheirEvents()
    {
        ResidentDefinition tor = Person("Tor"), asa = Person("Asa"), liv = Person("Liv");
        QuestObjective rank = QuestObjective.People(ObjectiveType.ResidentRank, tor, toRank: 2);
        Assert.AreEqual(0, rank.Progress(new GameEvent(GameEventKind.PersonRanked, tor, 1)), "an Apprentice isn't a Journeyman");
        Assert.AreEqual(1, rank.Progress(new GameEvent(GameEventKind.PersonRanked, tor, 2)));
        Assert.AreEqual(0, rank.Progress(new GameEvent(GameEventKind.PersonRanked, asa, 3)), "someone else");

        QuestObjective friends = QuestObjective.People(ObjectiveType.BecomeFriends, tor, asa);
        Assert.AreEqual(1, friends.Progress(new GameEvent(GameEventKind.BecameFriends, asa, 1, detail: tor)), "either way round");
        Assert.AreEqual(0, friends.Progress(new GameEvent(GameEventKind.BecameFriends, asa, 1, detail: liv)));
        QuestObjective aFriend = QuestObjective.People(ObjectiveType.BecomeFriends, tor);
        Assert.AreEqual(1, aFriend.Progress(new GameEvent(GameEventKind.BecameFriends, liv, 1, detail: tor)));
        Assert.AreEqual(0, aFriend.Progress(new GameEvent(GameEventKind.BecameFriends, liv, 1, detail: asa)));

        MarkDefinition wound = Mark("old_wound");
        MarkDefinition other = People.Marks.First(mark => mark != null && !mark.Good && mark != wound);
        QuestObjective heal = QuestObjective.People(ObjectiveType.HealMark, null, healed: wound);
        Assert.AreEqual(1, heal.Progress(new GameEvent(GameEventKind.MarkHealed, wound, 1, detail: asa)));
        Assert.AreEqual(0, heal.Progress(new GameEvent(GameEventKind.MarkHealed, other, 1, detail: asa)));
        QuestObjective kit = QuestObjective.People(ObjectiveType.GiveKit, liv);
        ItemDefinition spear = All<ItemDefinition>().First(item => item.name.Contains("Spear"));
        Assert.AreEqual(1, kit.Progress(new GameEvent(GameEventKind.KitGiven, spear, 1, detail: liv)));
        Assert.AreEqual(0, kit.Progress(new GameEvent(GameEventKind.KitGiven, spear, 1, detail: tor)));

        foreach (QuestObjective objective in new[] { rank, friends, aFriend, heal, kit })
        {
            Assert.IsNull(objective.FindProblem(), objective.Describe());
            Assert.IsFalse(objective.Describe().Contains("(no"), objective.Describe());
            Assert.IsFalse(QuestObjective.CountsInAFriendsHaven(objective.Type), "the people are a Haven's");
        }

        Assert.IsNotNull(QuestObjective.People(ObjectiveType.HealMark, null, healed: People.Marks.First(mark => mark != null && mark.Good)).FindProblem(),
            "a good mark isn't healed");
    }

    [Test]
    public void BecomingFriends_IsRaised_OnlyForThePlayersOwnPeople()
    {
        GameSession.StartNewGame();
        var raised = new List<GameEvent>();
        void Heard(GameEvent gameEvent)
        {
            if (gameEvent.Kind == GameEventKind.BecameFriends)
            {
                raised.Add(gameEvent);
            }
        }

        GameEvents.Raised += Heard;
        try
        {
            SettlementState own = GameSession.Home;
            own.AddResident(Person("Tor"));
            own.AddResident(Person("Asa"));
            ResidentRecord tor = own.Find(Person("Tor")), asa = own.Find(Person("Asa"));
            own.SetStanding(tor.Resident.Id, asa.Resident.Id, 1.45f);
            Assert.AreEqual(1, PeopleStandings.LevelOf(own, tor, asa), "Friendly, not yet Friends");
            PeopleStandings.Change(own, tor, asa, 1f);
            Assert.AreEqual(1, raised.Count, "two of the player's people became Friends");

            SettlementState copy = Home("Tor", "Asa");
            ResidentRecord theirTor = copy.Find(Person("Tor")), theirAsa = copy.Find(Person("Asa"));
            copy.SetStanding(theirTor.Resident.Id, theirAsa.Resident.Id, 1.45f);
            PeopleStandings.Change(copy, theirTor, theirAsa, 1f);
            Assert.AreEqual(2, PeopleStandings.LevelOf(copy, theirTor, theirAsa), "the canary: they did become Friends");
            Assert.AreEqual(1, raised.Count, "a copy that isn't the player's own doesn't count");
        }
        finally
        {
            GameEvents.Raised -= Heard;
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void TheStablehand_TendsWithHorsemanship_AndAsaCanBeOne()
    {
        var job = AssetDatabase.LoadAssetAtPath<JobDefinition>("Assets/_Project/Data/Settlement/Stablehand.asset");
        Assert.IsNotNull(job);
        Assert.Greater(job.TendsHorses, 0f);
        Assert.AreEqual(Skill("Horsemanship"), job.Skill);
        Assert.IsNotNull(job.Workplace, "worked at the Stable");
        ResidentDefinition asa = Person("Asa");
        Assert.IsTrue(asa.Jobs.Contains(job), "Asa's trade");

        SettlementState home = Home("Asa", "Tor");
        ResidentRecord record = home.Find(asa);
        Assert.IsNull(Stablehands.BestOf(home, out float none));
        Assert.AreEqual(0f, none);
        record.Job = job;
        Assert.AreEqual(record, Stablehands.BestOf(home, out float tends));
        Assert.AreEqual(job.TendsHorses * ResidentTalents.StationSpeed(record), tends, 0.0001f, "times her skill's speed");
        SetLevel(record, Skill("Horsemanship"), 40);
        Assert.AreEqual(record, Stablehands.BestOf(home, out float better));
        Assert.Greater(better, tends, "a better hand tends better");
    }
}
