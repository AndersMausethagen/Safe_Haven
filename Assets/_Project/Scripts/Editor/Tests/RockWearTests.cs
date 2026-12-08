using NUnit.Framework;

/// <summary>Rocks lose pieces as they are worked (ResourceNodeFeedback.LooseFor) and a gather broken off goes on from there
/// (GatheringSession.ResumeFrom; Docs/SystemsFunReview_2026-12-08.md, "Next job").</summary>
public sealed class RockWearTests
{
    [Test]
    public void AnyBlowThatBites_LoosensAPiece_AndNeverMoreThanHalfBeforeTheLast()
    {
        Assert.AreEqual(0, ResourceNodeFeedback.LooseFor(0f, 6), "Untouched: whole.");
        Assert.AreEqual(1, ResourceNodeFeedback.LooseFor(0.1f, 6), "A glancing start still shows.");
        Assert.AreEqual(2, ResourceNodeFeedback.LooseFor(0.5f, 6), "Half the work on an ore: two of its six pieces.");
        Assert.AreEqual(3, ResourceNodeFeedback.LooseFor(1f, 6), "At most half come off; the last blow bursts the rest.");
        Assert.AreEqual(0, ResourceNodeFeedback.LooseFor(1f, 1), "A rock of one piece stays whole until it bursts.");
        Assert.LessOrEqual(ResourceNodeFeedback.LooseFor(0.4f, 10), ResourceNodeFeedback.LooseFor(0.6f, 10), "More work, never fewer pieces off.");
    }

    [Test]
    public void AGatherBrokenOff_GoesOnFromWhereItWasLeft_ButTheLastSwingIsStillThePlayers()
    {
        var session = new GatheringSession(2, 1f, 0.5f, 0.4f, 0.1f, 0f, 0, 0f, new System.Random(1));
        session.ResumeFrom(1f);
        Assert.AreEqual(1f, session.Progress, 0.001f);
        Assert.IsFalse(session.IsComplete);

        session.ResumeFrom(5f);
        Assert.IsFalse(session.IsComplete, "Resuming never finishes it: the last blow is struck, not remembered.");
    }
}
