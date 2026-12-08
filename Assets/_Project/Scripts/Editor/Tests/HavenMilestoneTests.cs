using NUnit.Framework;
using UnityEngine;

/// <summary>The Haven's milestones (Docs/BaseProgressionReview_2026-12-08.md): the chronicle, what people say, the portal's looks by tier.</summary>
public sealed class HavenMilestoneTests
{
    [Test]
    public void TheChronicle_KeepsItsMilestones_OldestFirst_AndIsSavedWithTheHome()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var home = new SettlementState();
        home.RecordMoment(new HavenMoment { Day = 2, Title = "The Workshop stands", Line = "Tools and stone work.", Picture = "building:Workshop" });
        home.RecordMoment(new HavenMoment { Day = 9, Title = "Stabilized", Line = "The ward holds.", Picture = "portal" });

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);

        Assert.AreEqual(2, back.Chronicle.Count);
        Assert.AreEqual("The Workshop stands", back.Chronicle[0].Title, "oldest first");
        Assert.AreEqual(9, back.Chronicle[1].Day);
        Assert.AreEqual("portal", back.Chronicle[1].Picture);
        Assert.AreEqual("The ward holds.", back.Chronicle[1].Line);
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
    public void ThePortal_GrowsBrighterAndBusier_WithEachTier()
    {
        SettlementSettings settings = SettlementSettings.Current;
        SettlementSettings.PortalLook dormant = settings.PortalLookAt(0);
        Assert.AreEqual(1f, dormant.light, "Below Awakened the portal is as made.");
        for (int tier = 2; tier <= PortalTiers.Most; tier++)
        {
            SettlementSettings.PortalLook was = settings.PortalLookAt(tier - 1), now = settings.PortalLookAt(tier);
            Assert.Greater(now.light, was.light, $"Tier {tier} is brighter than the one before.");
            Assert.GreaterOrEqual(now.reach, was.reach);
            Assert.Greater(now.motes, was.motes, $"Tier {tier} has more motes than the one before.");
        }
    }
}
