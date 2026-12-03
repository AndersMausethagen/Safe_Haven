using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// The player's two leg sets under a swing put their feet down together (LegPhases; technical animation review 2026-12-03, A5), and the
/// combat review's boss attention turns only to a clear top hitter (BossAttention, B9).
/// </summary>
public sealed class LegPhaseTests
{
    [Test]
    public void TheSwingLegs_StepWithTheStrafes()
    {
        List<LegPhases.Pair> pairs = LegPhases.MeasureAll();
        Assert.Greater(pairs.Count, 10, "the stances' walks and runs were found in both trees");
        var problems = new List<string>();
        foreach (LegPhases.Pair pair in pairs)
        {
            if (pair.Apart(pair.SwingOffset) > 0.08f)
            {
                problems.Add($"{pair.Tree} {pair.Position}: strafe contact {pair.Strafe:0.00}, swing {pair.Swing:0.00} + offset {pair.SwingOffset:0.00}");
            }
        }

        Assert.IsEmpty(problems, "run Safe Haven › Tools › Fit Leg Phases\n" + string.Join("\n", problems));
    }

    [Test]
    public void ABoss_TurnsToWhoeverHurtItMostLately_ByAClearMargin()
    {
        var attention = new BossAttention();
        var host = new object();
        var friend = new object();
        attention.Note(host, 0f, 100f);
        attention.Note(friend, 1f, 110f);
        Assert.IsNull(attention.Choose(host, 2f, 10f), "a little more is no reason to turn");
        attention.Note(friend, 3f, 60f);
        Assert.AreSame(friend, attention.Choose(host, 4f, 10f), "the friend hurt it most");
        Assert.IsNull(attention.Choose(friend, 4f, 10f), "it faces them already");
        Assert.IsNull(attention.Choose(host, 30f, 10f), "old blows are forgotten");
    }
}
