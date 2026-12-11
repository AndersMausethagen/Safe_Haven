using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// One warning per creature (the user's answer 20, 2026-12-10; Docs/GameplaySystemsAnalysis_2026-12-10.md companions-6): the hound, a
/// horse and the raven each warned of the same wolf from their own list, so one wolf brought two lines and two sounds. Now whoever
/// notices it first warns (MinimapSightings.FirstToWarn), and Beast Settings › One Warning Per Creature keeps the old way reachable.
/// </summary>
public sealed class BeastWarningTests
{
    private const float Never = float.PositiveInfinity;
    // An animal's warning of a creature in the message feed: its eye, as a warning.
    private static readonly Regex AWarning = new Regex(@"BeastSay\.Post\(""Eye"",[^;]*MessageKind\.Warning\)");

    [Test]
    public void WhoeverNoticesACreatureFirst_WarnsOfIt_AndNoOtherAnimalAgain()
    {
        var wolfBody = new GameObject("A wolf");
        var bearBody = new GameObject("A bear");
        object hound = new object(), horse = new object(), raven = new object();
        try
        {
            MonsterAI wolf = wolfBody.AddComponent<MonsterAI>();
            MonsterAI bear = bearBody.AddComponent<MonsterAI>();
            MinimapSightings.ForgetWarnings();

            Assert.IsTrue(MinimapSightings.FirstToWarn(hound, wolf, Never, 10f, true), "the first to notice it warns");
            Assert.IsFalse(MinimapSightings.FirstToWarn(horse, wolf, Never, 11f, true), "the horse doesn't warn of the hound's wolf again");
            Assert.IsFalse(MinimapSightings.FirstToWarn(hound, wolf, Never, 900f, true), "nor the hound itself, however long after");
            Assert.IsTrue(MinimapSightings.FirstToWarn(horse, bear, Never, 12f, true), "another creature is the horse's to warn of");

            // The raven's "behind you" may come again a minute after the last warning of it, whoever gave that.
            Assert.IsFalse(MinimapSightings.FirstToWarn(raven, wolf, 60f, 69f, true), "within a minute of the hound's growl: quiet");
            Assert.IsTrue(MinimapSightings.FirstToWarn(raven, wolf, 60f, 71f, true), "a minute on, it calls");
            Assert.IsFalse(MinimapSightings.FirstToWarn(raven, wolf, 60f, 100f, true), "and then waits its minute again");

            Assert.IsFalse(MinimapSightings.FirstToWarn(raven, null, 60f, 200f, true), "nothing to warn of");
        }
        finally
        {
            MinimapSightings.ForgetWarnings();
            Object.DestroyImmediate(wolfBody);
            Object.DestroyImmediate(bearBody);
        }
    }

    [Test]
    public void WithWarningsNotShared_EachAnimalWarnsOnce_OnItsOwn()
    {
        var wolfBody = new GameObject("A wolf");
        object hound = new object(), horse = new object();
        try
        {
            MonsterAI wolf = wolfBody.AddComponent<MonsterAI>();
            MinimapSightings.ForgetWarnings();

            Assert.IsTrue(MinimapSightings.FirstToWarn(hound, wolf, Never, 10f, false));
            Assert.IsTrue(MinimapSightings.FirstToWarn(horse, wolf, Never, 11f, false), "the old way: each animal its own warning");
            Assert.IsFalse(MinimapSightings.FirstToWarn(hound, wolf, Never, 12f, false), "but each once");
            Assert.IsFalse(MinimapSightings.FirstToWarn(horse, wolf, Never, 13f, false));
        }
        finally
        {
            MinimapSightings.ForgetWarnings();
            Object.DestroyImmediate(wolfBody);
        }
    }

    [Test]
    public void TheSharedWay_IsTheDefault()
    {
        var fresh = ScriptableObject.CreateInstance<BeastSettings>();
        try
        {
            // The code's default only: the game's own Beast Settings asset is the designer's switch back to the old way.
            Assert.IsTrue(fresh.OneWarningPerCreature, "one warning per creature unless a designer turns it off");
        }
        finally
        {
            Object.DestroyImmediate(fresh);
        }
    }

    [Test]
    public void EveryAnimalThatWarnsOfCreatures_AsksWhetherItIsFirst()
    {
        int warners = 0;
        var offenders = new List<string>();
        foreach ((string path, string source) in ConventionTests.RuntimeScripts())
        {
            if (!AWarning.IsMatch(source))
            {
                continue;
            }

            warners++;
            if (!source.Contains("MinimapSightings.FirstToWarn("))
            {
                offenders.Add(path);
            }
        }

        Assert.Greater(warners, 2, "the hound, the horse and the raven warn");
        CollectionAssert.IsEmpty(offenders, "an animal warning of a creature asks MinimapSightings.FirstToWarn first, so a wolf is told once " +
            "whoever notices it (or it keeps its own list again, and one wolf brings two lines)");
    }
}
