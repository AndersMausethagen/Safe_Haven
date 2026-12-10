using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>The Haven's milestones (Docs/BaseProgressionReview_2026-12-08.md): the chronicle, what people say, the portal's looks by tier, and
/// one ceremony for a rank and a portal tier in the same homecoming (the user's answer 6, 2026-12-10).</summary>
public sealed class HavenMilestoneTests
{
    [Test]
    public void TheChronicle_KeepsItsMilestones_OldestFirst_AndIsSavedWithTheHome()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var home = new SettlementState();
        home.RecordMoment(new HavenMoment { Day = 2, Title = "The Workshop stands", Line = "Tools and stone work.", Picture = "building:Workshop" });
        home.RecordMoment(new HavenMoment { Day = 9, Title = "Stabilized", Line = "The ward holds.", Picture = "portal", Key = "portal:2" });

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);

        Assert.AreEqual(2, back.Chronicle.Count);
        Assert.AreEqual("The Workshop stands", back.Chronicle[0].Title, "oldest first");
        Assert.AreEqual(9, back.Chronicle[1].Day);
        Assert.AreEqual("portal", back.Chronicle[1].Picture);
        Assert.AreEqual("The ward holds.", back.Chronicle[1].Line);
        Assert.IsTrue(back.HasMoment("portal:2"), "What it was the first of comes back, so it isn't marked again after a load.");
        Assert.IsFalse(back.HasMoment("portal:3"));
        Assert.IsFalse(back.HasMoment(null), "A milestone with no key is never 'already marked'.");
    }

    [Test]
    public void TheChronicle_KeepsAtMostItsLimit_TheOldestGoingFirst()
    {
        var home = new SettlementState();
        for (int i = 0; i < SettlementState.ChronicleMost + 3; i++)
        {
            home.RecordMoment(new HavenMoment { Day = i, Title = "Moment " + i });
        }

        Assert.AreEqual(SettlementState.ChronicleMost, home.Chronicle.Count);
        Assert.AreEqual(3, home.Chronicle[0].Day);
    }

    [Test]
    public void EachPerson_SpeaksOfTheLatestMilestoneOnce_AndOfTheNextAgain()
    {
        var ingrid = ScriptableObject.CreateInstance<ResidentDefinition>();
        var bjarne = ScriptableObject.CreateInstance<ResidentDefinition>();
        ingrid.name = "Ingrid";
        bjarne.name = "Bjarne";
        try
        {
            HavenMilestones.NoteSaid("A Smithy of our own");
            string said = HavenMilestones.RemarkFor(ingrid);
            StringAssert.Contains("A Smithy of our own", said);
            Assert.IsNull(HavenMilestones.RemarkFor(ingrid), "Said once.");
            Assert.IsNotNull(HavenMilestones.RemarkFor(bjarne), "Each says it.");

            HavenMilestones.NoteSaid("Safe Haven is a Hamlet now");
            StringAssert.Contains("Hamlet", HavenMilestones.RemarkFor(ingrid), "A new milestone, a new word.");
        }
        finally
        {
            Object.DestroyImmediate(ingrid);
            Object.DestroyImmediate(bjarne);
        }
    }

    [Test]
    public void ARank_WaitsForThePortalsRaise_OnlyWhileTheTierIsWithinReach_AndNotPastItsWait()
    {
        // One ceremony for a rank and a portal tier in the same homecoming (the user's answer 6, 2026-12-10).
        var hold = new HavenMilestones.RankHold();
        HavenMilestones.RankHold.Entry Hamlet() => new HavenMilestones.RankHold.Entry("Hamlet", "Smoke.", "Safe Haven is a Hamlet now", null, 3, 10f);

        Assert.IsFalse(hold.TryHold(Hamlet(), true, 150f, false), "the tier out of reach: the rank has its own ceremony at once");
        Assert.IsFalse(hold.TryHold(Hamlet(), false, 150f, true), "switched off: each its own, as before");
        Assert.IsFalse(hold.TryHold(Hamlet(), true, 0f, true), "no wait set: a rank never waits");
        Assert.IsFalse(hold.Holding);

        Assert.IsTrue(hold.TryHold(Hamlet(), true, 150f, true));
        Assert.IsFalse(hold.TryHold(Hamlet(), true, 150f, true), "one rank waits at a time");
        Assert.IsNull(hold.Due(100f, 150f, 3, true), "within its wait, in the same homecoming, the tier still in reach: it waits on");
        Assert.AreEqual("Hamlet", hold.Take().Name, "the raise takes it, to share its ceremony");
        Assert.IsFalse(hold.Holding);
        Assert.IsNull(hold.Take(), "taken once");

        // Each way its own ceremony falls due: the wait over, a new homecoming, the tier gone out of reach. Only one from an earlier
        // homecoming is stale (the player went out while it waited): its card shows, quietly, not its banner a raid late.
        int due = 0;
        foreach ((float now, int homecoming, bool inReach) in new[] { (160f, 3, true), (20f, 4, true), (20f, 3, false) })
        {
            Assert.IsTrue(hold.TryHold(Hamlet(), true, 150f, true));
            HavenMilestones.RankHold.Entry shown = hold.Due(now, 150f, homecoming, inReach);
            Assert.IsNotNull(shown, $"due at {now} s, homecoming {homecoming}, tier in reach {inReach}");
            Assert.AreEqual(homecoming != 3, HavenMilestones.RankHold.Stale(shown, homecoming), $"stale only in a later homecoming ({homecoming})");
            Assert.IsFalse(hold.Holding, "shown once");
            due++;
        }

        Assert.AreEqual(3, due);
        Assert.IsFalse(HavenMilestones.RankHold.Stale(null, 4), "no rank, nothing stale");
        Assert.IsTrue(hold.TryHold(Hamlet(), true, 150f, true));
        hold.Forget();
        Assert.IsFalse(hold.Holding, "another game begins: dropped");
    }

    [Test]
    public void ARankAndATierSharingOneCeremony_SayBoth_ForEveryRankAndTier()
    {
        HavenSettings haven = HavenSettings.Current;
        int pairs = 0;
        for (int rank = 1; rank < haven.Ranks.Count; rank++)
        {
            for (int tier = 1; tier <= PortalTiers.Most; tier++)
            {
                string tierLine = PortalTiers.Line(tier);
                string shared = HavenMilestones.RankWithTier(haven.RankWithTierLine, haven.Ranks[rank].name, tierLine);
                StringAssert.Contains(haven.Ranks[rank].name, shared, "the shared banner names the rank");
                StringAssert.Contains(tierLine, shared, "and keeps the tier's own line");
                pairs++;
            }
        }

        Assert.Greater(pairs, 0, "ranks and tiers were checked");
        Assert.AreEqual("The ward holds.", HavenMilestones.RankWithTier("", "Hamlet", "The ward holds."), "no format set: the tier's line alone");
    }

    [Test]
    public void ARankWaiting_KeepsTheCardItOpenedWhenReached_AndTheSharedCardHasOneWardReach_TheNewest()
    {
        var smithy = new HavenUnlocks.Opened("Smithy", null, 0);
        var hamletReach = new HavenUnlocks.Opened("Ward 40 m", null, -1);
        var tierReach = new HavenUnlocks.Opened("Ward 55 m", null, -1);
        var tierLevel = new HavenUnlocks.Opened("Forest II", null, 2);

        // What the rank opened is counted when it is reached: a milestone marked while it waits can't take it (the review of answer 6).
        var opened = new List<HavenUnlocks.Opened> { hamletReach, smithy };
        var rank = new HavenMilestones.RankHold.Entry("Hamlet", "Smoke.", "Safe Haven is a Hamlet now", opened, 3, 10f);
        opened.Clear();
        Assert.AreEqual(2, rank.Things.Count, "the waiting rank keeps its own card");

        // The raise after the rank (MarkTier): the rank's pictures first, the raise's ward reach (wider) in place of the rank's.
        List<HavenUnlocks.Opened> raisedAfter = HavenMilestones.SharedCard(rank.Things, new[] { tierReach, tierLevel }, tierCountedLast: true);
        CollectionAssert.AreEqual(new[] { "Smithy", "Ward 55 m", "Forest II" }, raisedAfter.ConvertAll(thing => thing.Name));

        // The rank while the raise's banner is up (HavenHud.JoinTier): the rank's pictures first, its own ward reach in place of the tier's.
        List<HavenUnlocks.Opened> joined = HavenMilestones.SharedCard(rank.Things, new[] { tierReach, tierLevel }, tierCountedLast: false);
        CollectionAssert.AreEqual(new[] { "Ward 40 m", "Smithy", "Forest II" }, joined.ConvertAll(thing => thing.Name));

        // The portal woken has no ward reach of its own: the rank's stays.
        List<HavenUnlocks.Opened> woken = HavenMilestones.SharedCard(rank.Things, new HavenUnlocks.Opened[0], tierCountedLast: true);
        CollectionAssert.AreEqual(new[] { "Ward 40 m", "Smithy" }, woken.ConvertAll(thing => thing.Name));
        int cards = 0;
        foreach (List<HavenUnlocks.Opened> card in new[] { raisedAfter, joined, woken })
        {
            Assert.AreEqual(1, card.FindAll(thing => thing.Rank < 0).Count, "one ward reach on a shared card");
            cards++;
        }

        Assert.AreEqual(3, cards);
    }

    [Test]
    public void WhileARankWaitsForTheRaise_ThePortalAndWhatNext_HoldItsOathBack()
    {
        // Sworn while the rank waits, the oath's banner would come between the rank's and the raise's: three ceremonies (answer 6 review).
        HavenSettings settings = HavenSettings.Current;
        var home = new SettlementState();
        home.ReachHavenRank(2);
        int waiting = HavenOaths.Waiting(home, settings);
        Assert.GreaterOrEqual(waiting, 0, "a Hamlet has an oath waiting");
        HavenOathDefinition[] pair = settings.Ranks[waiting].oaths;
        int checkedOffers = 0;
        foreach (bool rankWaiting in new[] { false, true })
        {
            MenuAction row = HomePortalMenu.OathRow(home, settings, rankWaiting);
            HavenOverview.Step? step = HavenOverview.OathStep(home, settings, "E", rankWaiting);
            Assert.IsNotNull(row, "the oath still shows at the portal");
            Assert.IsTrue(step.HasValue, "and in What next");
            Assert.AreEqual(!rankWaiting, row.Enabled, rankWaiting ? "not offered while the rank waits" : "offered once nothing waits");
            Assert.AreEqual(!rankWaiting, row.Chosen != null, "a held row opens nothing");
            StringAssert.Contains(pair[0].DisplayName, row.Detail);
            StringAssert.Contains(pair[1].DisplayName, step.Value.Detail);
            Assert.AreEqual(rankWaiting, row.Detail.Contains("raise"), "held: the row says it comes after the portal's raise");
            Assert.AreEqual(rankWaiting, step.Value.Detail.Contains("raise"), "and so does What next's step");
            checkedOffers++;
        }

        Assert.AreEqual(2, checkedOffers);
        for (int rank = 0; rank <= home.HavenRank; rank++)
        {
            if (settings.Ranks[rank].oaths != null && settings.Ranks[rank].oaths.Length > 0 && settings.Ranks[rank].oaths[0] != null)
            {
                home.AddOath(settings.Ranks[rank].oaths[0].Id);
            }
        }

        Assert.AreEqual(-1, HavenOaths.Waiting(home, settings));
        Assert.IsNull(HomePortalMenu.OathRow(home, settings, true), "no oath waiting: no row");
        Assert.IsFalse(HavenOverview.OathStep(home, settings, "E", false).HasValue, "and no step");
    }

    [Test]
    public void ThePortal_GrowsBrighterAndBusier_WithEachTier()
    {
        SettlementSettings settings = SettlementSettings.Current;
        for (int tier = 1; tier <= PortalTiers.Most; tier++)
        {
            SettlementSettings.PortalLook was = settings.PortalLookAt(tier - 1), now = settings.PortalLookAt(tier);
            Assert.Greater(now.light, was.light, $"Tier {tier} is brighter than the one before.");
            Assert.GreaterOrEqual(now.reach, was.reach);
            Assert.Greater(now.motes, was.motes, $"Tier {tier} has more motes than the one before.");
        }
    }
}
