using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tidings (HavenTidings; Docs/HavenTidings_2026-12-01.md; the user, 2026-12-01: tale-born happenings at home "kinda like Rimworld", small
/// effects, Taken by the Night among them): the day's draw is steady and spaced, a tiding comes only when it may, its effects are small and
/// bounded, the night takes only common goods and they come back on a raid, an answer pays its cost, a tiding moves spirits as their card
/// says, the state is saved, and every tiding in the data is whole.
/// </summary>
public sealed class HavenTidingsTests
{
    private static ContentDatabase Content => Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);

    private static ItemDefinition Item(string name) => AssetDatabase.FindAssets(name + " t:ItemDefinition").Select(AssetDatabase.GUIDToAssetPath)
        .Where(path => System.IO.Path.GetFileNameWithoutExtension(path) == name).Select(AssetDatabase.LoadAssetAtPath<ItemDefinition>).First();

    private static HavenTidingDefinition Tiding(string id) => HavenTidingSettings.Current.Find(id);

    private System.Func<string> seasonBefore;

    // Autumn unless a test says otherwise: some tidings keep to their seasons, and an edit-mode test has no year running.
    [SetUp]
    public void SetUp()
    {
        seasonBefore = HavenTidings.SeasonNow;
        HavenTidings.SeasonNow = () => "Autumn";
    }

    [TearDown]
    public void TearDown() => HavenTidings.SeasonNow = seasonBefore;

    private static (SettlementState home, ResidentRecord tor) WithTor()
    {
        var tor = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Tor.asset");
        Assume.That(tor != null);
        var home = new SettlementState();
        home.AddResident(tor);
        return (home, home.Find(tor));
    }

    [Test]
    public void TheDaysDraw_IsSteady_SpacedAndAboutAsOftenAsSet()
    {
        HavenTidingSettings settings = HavenTidingSettings.Current;
        Assert.AreEqual(HavenTidings.DayBrings(40, -1, settings, out float hour, out bool night), HavenTidings.DayBrings(40, -1, settings, out float again, out _),
            "the same day draws the same (a load changes nothing)");
        Assert.AreEqual(hour, again);
        Assert.IsFalse(HavenTidings.DayBrings(41, 41, settings, out _, out _), "never twice a day");
        Assert.IsFalse(HavenTidings.DayBrings(42, 41, settings, out _, out _), "never the day after one (gap days)");

        int days = 0, nights = 0;
        for (int day = 0; day < 2000; day++)
        {
            if (HavenTidings.DayBrings(day, -1, settings, out float at, out bool dark))
            {
                days++;
                nights += dark ? 1 : 0;
                Vector2 span = dark ? settings.NightHours : settings.DayHours;
                Assert.That(at, Is.InRange(span.x, span.y), "at an hour of its span");
            }
        }

        Assert.That(days / 2000f, Is.InRange(settings.DayChance - 0.05f, settings.DayChance + 0.05f), "about as often as set");
        Assert.That(nights, Is.GreaterThan(0).And.LessThan(days), "some at night, most by day");
    }

    [Test]
    public void ATiding_ComesOnlyWhenItMay()
    {
        (SettlementState home, _) = WithTor();
        var stash = new StashStorage();
        HavenTidingDefinition kvern = Tiding("tiding.kvernknurren");
        HavenTidingDefinition hillWedding = Tiding("tiding.hillwedding");
        Assume.That(kvern != null && hillWedding != null);
        for (int i = 0; i < kvern.EarliestDay; i++)
        {
            home.PassDay();
        }

        bool May(HavenTidingDefinition tiding, bool night, HavenTidingTrigger trigger = HavenTidingTrigger.Rolled) =>
            HavenTidings.Possible(tiding, trigger, night, home, stash, _ => true, false);
        Assert.IsFalse(May(kvern, true), "the quern's gnome needs flour in the chests");
        stash.Items.Add(Item("Flour"), 10);
        Assert.IsTrue(May(kvern, true));
        Assert.IsFalse(May(kvern, false), "a night tiding not by day");
        Assert.IsFalse(May(kvern, true, HavenTidingTrigger.NightLetThrough), "a drawn tiding isn't a corruption night's");
        home.NoteTiding(kvern.Id, home.DaysPassed, true);
        Assert.IsFalse(May(kvern, true), "not again within its cooldown");
        for (int i = 0; i < kvern.CooldownDays; i++)
        {
            home.PassDay();
        }

        Assert.IsTrue(May(kvern, true), "again once its cooldown is over");

        HavenTidingDefinition eating = Tiding("tiding.eatingmatch");
        Assume.That(eating != null && eating.Once);
        home.NoteTiding(eating.Id, 0, true);
        for (int i = 0; i < 60; i++)
        {
            home.PassDay();
        }

        Assert.IsFalse(HavenTidings.Possible(eating, HavenTidingTrigger.Rolled, false, home, stash, _ => true, false), "a once-only tiding never comes again");
    }

    [Test]
    public void TheNight_TakesOnlyCommonGoods_BoundedAndKeptForTheRaid()
    {
        (SettlementState home, _) = WithTor();
        var stash = new StashStorage();
        ItemDefinition wood = Item("OakWood");
        ItemDefinition rune = Item("PactRune");
        Assume.That(HavenTidingSettings.Current.NightTakes.Contains(wood) && !HavenTidingSettings.Current.NightTakes.Contains(rune));
        stash.Items.Add(wood, 100);
        stash.Items.Add(rune, 50);
        HavenTidingDefinition taken = Tiding("tiding.takenbynight");
        Assume.That(taken != null);

        string line = HavenTidings.Come(taken, home, stash, 7, 3f, false);
        Assert.IsNotEmpty(line);
        Assert.AreEqual(50, stash.Items.Count(rune), "never a rune: only what Night Takes lists");
        int woodTaken = 100 - stash.Items.Count(wood);
        Assert.That(woodTaken, Is.InRange(1, 20), "a share, at most Most Each");
        Assert.AreEqual(1, home.TakenByNight.Count);
        Assert.AreEqual(woodTaken, home.TakenByNight[0].Amount, "what went is kept for the raid's rumour");
        Assert.AreEqual(-1, home.LastTidingDay, "a corruption night's tiding doesn't use up the day's draw");

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), Content);
        Assert.AreEqual(woodTaken, back.TakenByNight.Single(t => t.Item == wood).Amount, "saved");
        Assert.IsTrue(back.TidingDays.ContainsKey(taken.Id), "and when it came");

        var rumour = AssetDatabase.LoadAssetAtPath<RaidRumourDefinition>("Assets/_Project/Data/Raids/Rumours/TakenByNight.asset");
        Assume.That(rumour != null && rumour.TakenByNight);
        Assert.IsTrue(rumour.Site.Choices[0].outcomes.Any(o => o is ReturnTakenOutcome), "the rumour's site gives it back");
        home.ClearTakenByNight();
        Assert.IsEmpty(home.TakenByNight);
    }

    [Test]
    public void Items_AreGivenAndTaken_NeverPastWhatIsHeld()
    {
        (SettlementState home, _) = WithTor();
        var stash = new StashStorage();
        ItemDefinition charcoal = Item("Charcoal");
        stash.Items.Add(charcoal, 4);
        HavenTidingDefinition frost = Tiding("tiding.frostbreath");
        Assume.That(frost != null && frost.Effects[0].amount < -4);
        HavenTidings.Apply(frost, frost.Effects, home, stash, null, 1);
        Assert.AreEqual(0, stash.Items.Count(charcoal), "all there was, never below none");

        HavenTidingDefinition dawn = Tiding("tiding.dawntroll");
        HavenTidings.Apply(dawn, dawn.Effects, home, stash, null, 1);
        Assert.AreEqual(dawn.Effects[0].amount, stash.Items.Count(dawn.Effects[0].item), "a gift goes in the chests");
    }

    [Test]
    public void AnAnswer_PaysItsCost_DoesItsDeed_AndMovesSpiritsAsTheCardSays()
    {
        (SettlementState home, ResidentRecord tor) = WithTor();
        var stash = new StashStorage();
        HavenTidingDefinition gardvord = Tiding("tiding.gardvord");
        Assume.That(gardvord != null && gardvord.Choices.Count == 2);
        HavenTidings.Come(gardvord, home, stash, 3, 22f, true);
        Assert.AreEqual(gardvord.Id, home.TidingWaiting, "it asks and waits");
        Assert.IsNotNull(HavenTidings.WhyNot(gardvord.Choices[1], stash), "porridge needs flour in the chests");
        Assert.IsNull(HavenTidings.Answer(home, stash, HavenTidingSettings.Current, 1, 3), "and can't be given without it");

        ItemDefinition flour = gardvord.Choices[1].cost[0].Item;
        stash.Items.Add(flour, 10);
        string said = HavenTidings.Answer(home, stash, HavenTidingSettings.Current, 1, 3);
        Assert.IsNotNull(said);
        Assert.AreEqual(10 - gardvord.Choices[1].cost[0].Amount, stash.Items.Count(flour), "its cost paid");
        Assert.IsNull(home.TidingWaiting, "answered");
        Assert.Greater(home.TidingWorkNow, 0f, "the gardvord's help: everyone works faster");

        // The quiet answer lowers everyone's spirits; the reason is on their card and counted the same in the cache.
        home.SetTidingWaiting(gardvord.Id, 0f);
        HavenTidings.Answer(home, stash, HavenTidingSettings.Current, 0, 3);
        List<SpiritReason> reasons = ResidentSpirits.ReasonsOf(tor, home);
        Assert.IsTrue(reasons.Any(r => r.Words == gardvord.DisplayName && r.Steps < 0), "the reason is named");
        Assert.AreEqual(reasons.Sum(r => r.Steps), ResidentSpirits.StepsOf(tor, home), "the reasons and the cache agree");
        for (int i = 0; i < 3; i++)
        {
            home.PassDay();
        }

        Assert.IsFalse(ResidentSpirits.ReasonsOf(tor, home).Any(r => r.Words == gardvord.DisplayName), "gone when its days are over");
    }

    [Test]
    public void ANightTiding_LastsThroughTheNextDay_NotOnlyToDawn()
    {
        // The review of 2026-12-01: the day turns at dawn, so a one-day effect from 23:00 ran out while everyone slept.
        (SettlementState home, ResidentRecord tor) = WithTor();
        HavenTidingDefinition oskoreia = Tiding("tiding.oskoreia");
        HavenTidingDefinition wedding = Tiding("tiding.hillwedding");
        Assume.That(oskoreia != null && wedding != null);
        HavenTidings.Apply(oskoreia, oskoreia.Effects, home, new StashStorage(), null, 1, 23f);
        HavenTidings.Apply(wedding, wedding.Effects, home, new StashStorage(), null, 1, 23f);
        home.PassDay();
        Assert.Less(home.TidingWorkNow, 0f, "the morning after the wild ride, the work is still slow");
        Assert.IsTrue(ResidentSpirits.ReasonsOf(tor, home).Any(r => r.Words == wedding.DisplayName), "and they still smile from the wedding");
        home.PassDay();
        Assert.AreEqual(0f, home.TidingWorkNow, "one day, then over");

        (SettlementState day, _) = WithTor();
        HavenTidings.Apply(oskoreia, oskoreia.Effects, day, new StashStorage(), null, 1, 10f);
        day.PassDay();
        Assert.AreEqual(0f, day.TidingWorkNow, "by day, today only");
    }

    [Test]
    public void SeasonsAndFollowUps_DecideWhatMayCome()
    {
        // The user's picks of 2026-12-01: tidings with a season (the Oskoreia in the dark of the year), and chains.
        (SettlementState home, _) = WithTor();
        var stash = new StashStorage();
        HavenTidingDefinition oskoreia = Tiding("tiding.oskoreia");
        HavenTidingDefinition gardvord = Tiding("tiding.gardvord");
        HavenTidingDefinition helps = Tiding("tiding.gardvordhelps");
        Assume.That(oskoreia != null && oskoreia.Seasons.Contains("Winter") && helps != null && helps.Follows == gardvord && helps.FollowsAnswer == 1);
        for (int i = 0; i < 20; i++)
        {
            home.PassDay();
        }

        System.Func<string> season = HavenTidings.SeasonNow;
        try
        {
            HavenTidings.SeasonNow = () => "Summer";
            Assert.IsFalse(HavenTidings.Possible(oskoreia, HavenTidingTrigger.Rolled, true, home, stash, _ => true, false), "not in summer");
            HavenTidings.SeasonNow = () => "Winter";
            Assert.IsTrue(HavenTidings.Possible(oskoreia, HavenTidingTrigger.Rolled, true, home, stash, _ => true, false), "in winter");
            HavenTidings.SeasonNow = () => null;
            Assert.IsFalse(HavenTidings.Possible(oskoreia, HavenTidingTrigger.Rolled, true, home, stash, _ => true, false), "no season known: not a seasonal one");
        }
        finally
        {
            HavenTidings.SeasonNow = season;
        }

        bool Helps() => HavenTidings.Possible(helps, HavenTidingTrigger.Rolled, false, home, stash, _ => true, true);
        Assert.IsFalse(Helps(), "not before the gardvord came");
        home.NoteTiding(gardvord.Id, home.DaysPassed, true);
        home.NoteTidingAnswer(gardvord.Id, 0);
        for (int i = 0; i < helps.FollowsAfterDays; i++)
        {
            home.PassDay();
        }

        Assert.IsFalse(Helps(), "not when he was shooed off");
        home.NoteTidingAnswer(gardvord.Id, 1);
        Assert.IsTrue(Helps(), "after the porridge, some days on");
    }

    [Test]
    public void ARemedyQuest_KeepsItsTidingAway_OnceDone()
    {
        // The user, 2026-12-01: "some of the haven events could start sidequests as well". The tale's remedy (hot tar for the
        // kvernknurren) is a side quest the tiding starts; done, the tiding comes no more.
        (SettlementState home, _) = WithTor();
        var stash = new StashStorage();
        stash.Items.Add(Item("Flour"), 10);
        HavenTidingDefinition kvern = Tiding("tiding.kvernknurren");
        Assume.That(kvern != null && kvern.StartsQuest != null && kvern.UntilQuest == kvern.StartsQuest);
        for (int i = 0; i < kvern.EarliestDay; i++)
        {
            home.PassDay();
        }

        GameSession.StartNewGame();
        try
        {
            Assert.IsTrue(HavenTidings.Possible(kvern, HavenTidingTrigger.Rolled, true, home, stash, _ => true, false), "before its remedy");
            GameSession.Quests.ForceComplete(kvern.UntilQuest);
            Assert.IsFalse(HavenTidings.Possible(kvern, HavenTidingTrigger.Rolled, true, home, stash, _ => true, false), "never again once done");
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void EveryTidingsQuest_IsASideQuest_ThatSavesCanFind()
    {
        HavenTidingSettings settings = HavenTidingSettings.Current;
        var quests = settings.Tidings.Select(t => t.StartsQuest).Concat(settings.Tidings.SelectMany(t => t.Choices).Select(c => c.startsQuest))
            .Where(q => q != null).Distinct().ToList();
        Assert.GreaterOrEqual(quests.Count, 4, "some tidings start side quests (the user)");
        foreach (QuestDefinition quest in quests)
        {
            Assert.AreEqual(QuestRank.SideQuest, quest.Rank, $"{quest.name} is a side quest");
            Assert.AreEqual(QuestStart.ByQuestGiver, quest.Start, $"{quest.name} is started by its tiding, not by itself");
            Assert.AreSame(quest, Content.FindQuest(quest.Id), $"{quest.name} is in the content database, so a save finds it");
            Assert.IsNotEmpty(quest.Objectives, $"{quest.name} has something to do");
        }
    }

    [Test]
    public void TheirStateIsSaved()
    {
        (SettlementState home, _) = WithTor();
        home.NoteTiding("tiding.mara", 3, true);
        home.SetTidingWaiting("tiding.pedlar", 77.5f);
        home.AddTidingRumours(2);
        home.SetTidingWork(-0.1f, 9);
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), Content);
        Assert.AreEqual(3, back.TidingDays["tiding.mara"]);
        Assert.AreEqual(3, back.LastTidingDay);
        Assert.AreEqual("tiding.pedlar", back.TidingWaiting);
        Assert.AreEqual(77.5f, back.TidingWaitingSince, 1e-3f);
        Assert.AreEqual(2, back.TidingRumours);
        Assert.AreEqual(-0.1f, back.TidingWork, 1e-4f);
        Assert.AreEqual(9, back.TidingWorkUntil);
        home.NoteTidingAnswer("tiding.gardvord", 1);
        home.AddTidingPin("tiding.storm", new Vector3(12.5f, 3f, -40.25f), 4);
        back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), Content);
        Assert.AreEqual(1, back.TidingAnswers["tiding.gardvord"], "the answer given, for its follow-ups");
        Assert.AreEqual(1, back.TidingPins.Count);
        Assert.AreEqual("tiding.storm", back.TidingPins[0].id);
        Assert.AreEqual(-40.25f, back.TidingPins[0].at.z, 1e-3f, "where it happened, for its pin");
        Assert.AreEqual(4, back.TidingPins[0].day);
        Assert.AreEqual(2, back.TakeTidingRumours(), "handed to a raid once");
        Assert.AreEqual(0, back.TakeTidingRumours());

        SettlementState older = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>("{}"), Content);
        Assert.AreEqual(-1, older.LastTidingDay, "a save from before tidings has none");
        Assert.IsNull(older.TidingWaiting);
    }

    [Test]
    public void EveryTiding_InTheData_IsWhole()
    {
        HavenTidingSettings settings = HavenTidingSettings.Current;
        Assert.GreaterOrEqual(settings.Tidings.Count, 20, "a couple of dozen (the user)");
        Assert.AreEqual(settings.Tidings.Count, settings.Tidings.Select(t => t.Id).Distinct().Count(), "ids are unique");
        Assert.IsTrue(settings.Tidings.Any(t => t.Trigger == HavenTidingTrigger.NightLetThrough && t.Effects.Any(e => e.kind == HavenTidingEffectKind.TakenByNight)),
            "a night let through takes goods");
        foreach (HavenTidingDefinition tiding in settings.Tidings)
        {
            Assert.IsNotNull(tiding);
            Assert.IsFalse(string.IsNullOrWhiteSpace(tiding.Told), $"{tiding.name} is told");
            Assert.IsNotNull(UIStyle.Current.Icon(tiding.Icon), $"{tiding.name}'s icon {tiding.Icon} is in the UI style");
            Assert.AreNotEqual(1, tiding.Choices.Count, $"{tiding.name}: an asking tiding has two answers or more");
            bool one = tiding.Effects.Concat(tiding.Choices.SelectMany(c => c.effects)).Any(e => e.kind == HavenTidingEffectKind.OneSpirits);
            bool named = tiding.Told.Contains("{name}") || tiding.Choices.Any(c => (c.result ?? "").Contains("{name}"));
            Assert.IsTrue(!one || named, $"{tiding.name}: the one person it touches is named ({{name}})");
            foreach (HavenTidingEffect effect in tiding.Effects.Concat(tiding.Choices.SelectMany(c => c.effects)))
            {
                Assert.IsFalse(effect.kind == HavenTidingEffectKind.Items && effect.item == null, $"{tiding.name}: an item effect names its item");
                Assert.That(Mathf.Abs(effect.share), Is.LessThanOrEqualTo(0.3f), $"{tiding.name}: small effects (light, the user)");
                Assert.That(Mathf.Abs(effect.amount), Is.LessThanOrEqualTo(20), $"{tiding.name}: small effects (light, the user)");
            }

            foreach (HavenTidingChoice choice in tiding.Choices)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(choice.label), $"{tiding.name}: each answer has its words");
                Assert.IsTrue(choice.cost.All(c => c.Item != null && c.Amount > 0), $"{tiding.name}: costs name their item");
            }

            if (tiding.Choices.Count > 0)
            {
                Assert.IsEmpty(tiding.Choices[0].cost, $"{tiding.name}: the first answer is the quiet one, given by itself, so it costs nothing");
            }

            // Said in passing by anyone, days later: no {name} to fill (the pin keeps no person).
            Assert.IsTrue(tiding.Spoken.All(line => !string.IsNullOrWhiteSpace(line) && !line.Contains("{name}")), $"{tiding.name}: spoken lines name nobody");
            Assert.IsTrue(tiding.Follows == null || (tiding.Follows != tiding && tiding.Once), $"{tiding.name}: a follow-up follows another, once");
            Assert.IsTrue(tiding.Seasons.All(season => new[] { "Summer", "Autumn", "Late Autumn", "Winter", "Spring" }.Contains(season)),
                $"{tiding.name}: its seasons are the year's (Season Cycle)");
        }
    }
}
