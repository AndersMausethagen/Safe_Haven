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

        // Each way its own ceremony falls due: the wait over, a new homecoming, the tier gone out of reach.
        int due = 0;
        foreach ((float now, int homecoming, bool inReach) in new[] { (160f, 3, true), (20f, 4, true), (20f, 3, false) })
        {
            Assert.IsTrue(hold.TryHold(Hamlet(), true, 150f, true));
            Assert.IsNotNull(hold.Due(now, 150f, homecoming, inReach), $"due at {now} s, homecoming {homecoming}, tier in reach {inReach}");
            Assert.IsFalse(hold.Holding, "shown once");
            due++;
        }

        Assert.AreEqual(3, due);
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
