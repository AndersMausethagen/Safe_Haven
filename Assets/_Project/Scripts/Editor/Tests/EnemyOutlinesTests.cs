using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Options › Gameplay › Enemy Outlines (Docs/GameplaySystemsAnalysis_2026-12-10.md combat-3, the user's answer 10): which creatures
/// EnemyVisibility outlines through trees, rocks and mist. All is the game as it was and the default; Near stops at a closer distance;
/// Hunting only shows just the red ones. The ranges are PerceptionSettings', the choice the player's.
/// </summary>
public sealed class EnemyOutlinesTests
{
    private const float Range = 35f;
    private const float Near = 18f;

    // Metres across the whole span, on both sides of both edges.
    private static readonly float[] Distances = { 0f, 1f, 10f, 17.9f, 18f, 18.1f, 25f, 34.9f, 35f, 35.1f, 60f };
    private static readonly bool[] HuntingOrNot = { false, true };

    [Test]
    public void All_OutlinesEveryCreatureWithinRange_HuntingOrNot()
    {
        int checkedCount = 0;
        foreach (float metres in Distances)
        {
            foreach (bool hunting in HuntingOrNot)
            {
                bool shown = EnemyVisibility.IsOutlined(GameOptions.EnemyOutlinesAll, metres * metres, hunting, Range, Near);
                Assert.AreEqual(metres <= Range, shown, $"All, {metres} m, hunting {hunting}");
                checkedCount++;
            }
        }

        Assert.Greater(checkedCount, 0);
    }

    [Test]
    public void Near_OutlinesOnlyCreaturesWithinTheNearRange_EvenHuntingOnes()
    {
        int checkedCount = 0;
        int hiddenThatAllShows = 0;
        foreach (float metres in Distances)
        {
            foreach (bool hunting in HuntingOrNot)
            {
                bool shown = EnemyVisibility.IsOutlined(GameOptions.EnemyOutlinesNear, metres * metres, hunting, Range, Near);
                Assert.AreEqual(metres <= Near, shown, $"Near, {metres} m, hunting {hunting}");
                if (!shown && EnemyVisibility.IsOutlined(GameOptions.EnemyOutlinesAll, metres * metres, hunting, Range, Near))
                {
                    hiddenThatAllShows++;
                }

                checkedCount++;
            }
        }

        Assert.Greater(checkedCount, 0);
        Assert.Greater(hiddenThatAllShows, 0, "Near must hide some creatures All outlines, or it changes nothing");
    }

    [Test]
    public void HuntingOnly_NeverOutlinesAnUnawareCreature_AndOutlinesHuntingOnesToTheFullRange()
    {
        int checkedCount = 0;
        foreach (float metres in Distances)
        {
            Assert.IsFalse(EnemyVisibility.IsOutlined(GameOptions.EnemyOutlinesHunting, metres * metres, false, Range, Near),
                $"Hunting only, an unaware creature at {metres} m");
            Assert.AreEqual(metres <= Range, EnemyVisibility.IsOutlined(GameOptions.EnemyOutlinesHunting, metres * metres, true, Range, Near),
                $"Hunting only, a hunting creature at {metres} m");
            checkedCount += 2;
        }

        Assert.Greater(checkedCount, 0);
    }

    [Test]
    public void NoChoiceOutlinesPastTheFullRange_EvenWithANearRangeBeyondIt()
    {
        const float farNear = Range * 2f;
        const float past = Range + 5f;
        int checkedCount = 0;
        for (int choice = 0; choice < GameOptions.EnemyOutlines.Choices.Length; choice++)
        {
            foreach (bool hunting in HuntingOrNot)
            {
                Assert.IsFalse(EnemyVisibility.IsOutlined(choice, past * past, hunting, Range, farNear),
                    $"{GameOptions.EnemyOutlines.Choices[choice]}, {past} m, hunting {hunting}");
                checkedCount++;
            }
        }

        Assert.Greater(checkedCount, 0);
    }

    // Copies are made on entering the full range, whatever the choice, so under Near or Hunting only they exist before the first
    // arrow strikes; made once the choice first outlined a creature (mid-fight), they took in the arrows stuck in it.
    [Test]
    public void CopiesAreMadeOnEnteringTheFullRange_BeforeAnyChoiceOutlinesTheCreature()
    {
        int checkedCount = 0;
        int madeBeforeOutlined = 0;
        foreach (float metres in Distances)
        {
            bool made = EnemyVisibility.MakesCopies(metres * metres, Range);
            Assert.AreEqual(metres <= Range, made, $"copies at {metres} m");
            for (int choice = 0; choice < GameOptions.EnemyOutlines.Choices.Length; choice++)
            {
                foreach (bool hunting in HuntingOrNot)
                {
                    bool outlined = EnemyVisibility.IsOutlined(choice, metres * metres, hunting, Range, Near);
                    Assert.IsFalse(outlined && !made, $"{GameOptions.EnemyOutlines.Choices[choice]}, {metres} m, hunting {hunting}: outlined without copies");
                    if (made && !outlined)
                    {
                        madeBeforeOutlined++;
                    }

                    checkedCount++;
                }
            }
        }

        Assert.Greater(checkedCount, 0);
        Assert.Greater(madeBeforeOutlined, 0, "Near and Hunting only must find copies ready for creatures they don't outline yet");
    }

    // A stuck arrow goes back to the shared pool with whatever was made under it: an outline copy of it would fly with the next shot,
    // drawn through everything. The creature's own meshes are copied, its arrows (shown or hidden parts) never.
    [Test]
    public void ACreaturesCopies_LeaveOutTheArrowsStuckInIt()
    {
        var creature = new GameObject("Creature");
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.transform.SetParent(creature.transform, false);
        var arrow = new GameObject("Stuck Arrow");
        arrow.AddComponent<ArrowProjectile>();
        arrow.transform.SetParent(body.transform, false); // as ArrowProjectile parents itself to the body part it struck
        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.transform.SetParent(arrow.transform, false);
        GameObject glint = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        glint.transform.SetParent(arrow.transform, false);
        glint.SetActive(false); // the flight-only part, hidden once stuck
        var outline = new Material(Shader.Find("Safe Haven/Interaction Outline"));
        var mask = new Material(Shader.Find("Safe Haven/Interaction Outline Mask"));
        List<OutlineCopies.Entry> unfiltered = null, entries = null;
        try
        {
            // Without the filter the arrow is copied, the hidden part too: the case is real.
            unfiltered = OutlineCopies.Create(creature.transform, outline, mask, "Outline", "Mask");
            int arrowParts = unfiltered.Count(entry => entry.Source.transform.IsChildOf(arrow.transform));
            Assert.AreEqual(2, arrowParts, "the stuck arrow's shaft and hidden glint are under the creature");
            OutlineCopies.Destroy(unfiltered);

            entries = EnemyVisibility.MakeCopies(creature.transform, outline, mask);
            int checkedCount = 0;
            foreach (OutlineCopies.Entry entry in entries)
            {
                Assert.IsFalse(entry.Source.transform.IsChildOf(arrow.transform), entry.Source.name + ": part of the stuck arrow");
                checkedCount++;
            }

            Assert.Greater(checkedCount, 0);
            Assert.IsTrue(entries.Any(entry => entry.Source == body.GetComponent<Renderer>()), "the creature's own body is copied");
            int copiesOnArrow = arrow.GetComponentsInChildren<Renderer>(true).Count(OutlineCopies.IsCopy);
            Assert.AreEqual(0, copiesOnArrow, "copies left under the arrow go back to the pool with it");
        }
        finally
        {
            if (unfiltered != null)
            {
                OutlineCopies.Destroy(unfiltered);
            }

            if (entries != null)
            {
                OutlineCopies.Destroy(entries);
            }

            Object.DestroyImmediate(creature);
            Object.DestroyImmediate(outline);
            Object.DestroyImmediate(mask);
        }
    }

    // The user's answer: the option, All by default, so nothing changes until they pick another after a sneaking session.
    [Test]
    public void TheDefaultIsAll_AndEachChoiceSitsAtItsIndex()
    {
        GameOption option = GameOptions.EnemyOutlines;
        Assert.AreEqual(GameOptions.EnemyOutlinesAll, Mathf.RoundToInt(option.Default));
        CollectionAssert.Contains(GameOptions.Gameplay, option, "drawn on the Options' Gameplay page");
        Assert.AreEqual(3, option.Choices.Length);
        StringAssert.StartsWith("All", option.Choices[GameOptions.EnemyOutlinesAll]);
        StringAssert.StartsWith("Near", option.Choices[GameOptions.EnemyOutlinesNear]);
        StringAssert.StartsWith("Hunting", option.Choices[GameOptions.EnemyOutlinesHunting]);
    }

    // The Near choice says its metres in the Options; the metres themselves are PerceptionSettings' Outline Near Range.
    [Test]
    public void TheNearChoiceNamesTheDistanceTheSettingsUse()
    {
        PerceptionSettings shipped = Resources.Load<PerceptionSettings>(PerceptionSettings.ResourceName);
        Assert.IsNotNull(shipped, "Resources/PerceptionSettings");
        Match metres = Regex.Match(GameOptions.EnemyOutlines.Choices[GameOptions.EnemyOutlinesNear], @"(\d+(?:\.\d+)?)\s*m\b");
        Assert.IsTrue(metres.Success, "the Near choice names its distance in metres");
        float named = float.Parse(metres.Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.AreEqual(shipped.OutlineNearRange, named, 0.01f, "PerceptionSettings › Outline Near Range against the choice's name");
        Assert.Less(shipped.OutlineNearRange, shipped.OutlineRange, "Near must reach less far than All");
        Assert.Greater(shipped.OutlineNearRange, 0f);
    }

    // The choice applies at once: EnemyVisibility asks IsOutlinedNow for each creature every frame, and it follows the option the
    // moment it changes. A preview stands in for the saved change, so the player's own PlayerPrefs are never written.
    [Test]
    public void AChangedChoiceAppliesAtOnce()
    {
        GameOption option = GameOptions.EnemyOutlines;
        PerceptionSettings settings = PerceptionSettings.Current;
        float between = (settings.OutlineNearRange + settings.OutlineRange) * 0.5f;
        float squared = between * between;
        int checkedCount = 0;
        try
        {
            option.Preview(GameOptions.EnemyOutlinesAll);
            Assert.IsTrue(EnemyVisibility.IsOutlinedNow(squared, false), "All: an unaware creature between Near and the full range");
            option.Preview(GameOptions.EnemyOutlinesNear);
            Assert.IsFalse(EnemyVisibility.IsOutlinedNow(squared, true), "Near: a hunting creature past the near range");
            option.Preview(GameOptions.EnemyOutlinesHunting);
            Assert.IsFalse(EnemyVisibility.IsOutlinedNow(squared, false), "Hunting only: an unaware creature");
            Assert.IsTrue(EnemyVisibility.IsOutlinedNow(squared, true), "Hunting only: a hunting creature");
            option.Preview(GameOptions.EnemyOutlinesAll);
            Assert.IsTrue(EnemyVisibility.IsOutlinedNow(squared, false), "back to All");
            checkedCount += 5;
        }
        finally
        {
            option.EndPreview();
        }

        Assert.Greater(checkedCount, 0);
    }
}
