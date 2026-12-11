using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The fight camera (the user, 2026-12-10, Docs/GameplaySystemsAnalysis_2026-12-10.md answer 11, finding combat-2): by default a
/// fight keeps the exploring distance; Pull In, the old closer framing, stays a choice for the A/B. Only the distance follows the
/// choice: the fight's pitch, follow, cursor lean and locked orbit are the Combat profile's either way, and out of a fight nothing changes.
/// </summary>
public sealed class FightCameraTests
{
    private const string AssetPath = "Assets/_Project/Data/Camera/PlayerCameraSettings.asset";

    private PlayerCameraSettings fresh;

    [TearDown]
    public void DestroyFresh()
    {
        if (fresh != null)
        {
            Object.DestroyImmediate(fresh);
            fresh = null;
        }
    }

    // The game's own settings and a new one with the code's defaults: the rule holds for both.
    private IEnumerable<PlayerCameraSettings> AllSettings()
    {
        var asset = AssetDatabase.LoadAssetAtPath<PlayerCameraSettings>(AssetPath);
        Assert.IsNotNull(asset, AssetPath);
        yield return asset;
        fresh = ScriptableObject.CreateInstance<PlayerCameraSettings>();
        fresh.name = "code defaults";
        yield return fresh;
    }

    [Test]
    public void KeepDistance_AFightKeepsTheExploringDistances()
    {
        int checkedCount = 0;
        foreach (PlayerCameraSettings settings in AllSettings())
        {
            PlayerCameraSettings.Profile exploring = settings.GetProfile(GameState.Exploration);
            PlayerCameraSettings.Profile fight = settings.GetProfile(GameState.Combat, true);
            Assert.AreEqual(exploring.minDistance, fight.minDistance, 1e-4f, $"{settings.name}: the nearest a fight's view comes");
            Assert.AreEqual(exploring.maxDistance, fight.maxDistance, 1e-4f, $"{settings.name}: the farthest a fight's view goes");
            checkedCount++;
        }

        Assert.Greater(checkedCount, 0);
    }

    // "Only change the fight pull-in": keeping the distance must not hand the fight the exploring view as a whole.
    [Test]
    public void KeepDistance_ChangesOnlyTheDistance()
    {
        int checkedCount = 0;
        foreach (PlayerCameraSettings settings in AllSettings())
        {
            PlayerCameraSettings.Profile made = settings.GetProfile(GameState.Combat);
            PlayerCameraSettings.Profile kept = settings.GetProfile(GameState.Combat, true);
            AssertSameFraming(made, kept, $"{settings.name}, Keep Distance");
            checkedCount++;
        }

        Assert.Greater(checkedCount, 0);
    }

    // Pull In is the fight camera as it was before 2026-12-10, and it still comes in closer, so the A/B compares two views.
    [Test]
    public void PullIn_IsTheCombatProfileAsMade_AndComesCloser()
    {
        int checkedCount = 0;
        foreach (PlayerCameraSettings settings in AllSettings())
        {
            PlayerCameraSettings.Profile made = settings.GetProfile(GameState.Combat);
            PlayerCameraSettings.Profile pulled = settings.GetProfile(GameState.Combat, false);
            AssertSameFraming(made, pulled, $"{settings.name}, Pull In");
            Assert.AreEqual(made.minDistance, pulled.minDistance, 1e-4f, $"{settings.name}: Pull In's nearest");
            Assert.AreEqual(made.maxDistance, pulled.maxDistance, 1e-4f, $"{settings.name}: Pull In's farthest");

            PlayerCameraSettings.Profile exploring = settings.GetProfile(GameState.Exploration);
            Assert.Less(pulled.minDistance + pulled.maxDistance, exploring.minDistance + exploring.maxDistance,
                $"{settings.name}: Pull In comes closer than exploring, or there is nothing to compare");
            checkedCount++;
        }

        Assert.Greater(checkedCount, 0);
    }

    [Test]
    public void OutOfAFight_TheChoiceChangesNothing()
    {
        int checkedCount = 0;
        foreach (PlayerCameraSettings settings in AllSettings())
        {
            PlayerCameraSettings.Profile made = settings.GetProfile(GameState.Exploration);
            foreach (bool keep in new[] { true, false })
            {
                PlayerCameraSettings.Profile chosen = settings.GetProfile(GameState.Exploration, keep);
                AssertSameFraming(made, chosen, $"{settings.name}, exploring, keep {keep}");
                Assert.AreEqual(made.minDistance, chosen.minDistance, 1e-4f, $"{settings.name}: exploring's nearest, keep {keep}");
                Assert.AreEqual(made.maxDistance, chosen.maxDistance, 1e-4f, $"{settings.name}: exploring's farthest, keep {keep}");
                checkedCount++;
            }
        }

        Assert.Greater(checkedCount, 0);
    }

    // The user's answer is the default; the choice is on the Gameplay tab (drawn and reset with GameplayCamera), and a saved index
    // keeps its meaning.
    [Test]
    public void TheDefaultKeepsTheDistance_AndPullInStaysAChoice()
    {
        GameOption option = GameOptions.FightCamera;
        Assert.AreEqual(GameOptions.FightCameraKeepDistance, Mathf.RoundToInt(option.Default), "Keep Distance by default (the user, 2026-12-10)");
        CollectionAssert.Contains(GameOptions.GameplayCamera, option, "drawn and reset on the Gameplay tab");

        float saved = option.Value;
        try
        {
            option.Value = GameOptions.FightCameraPullIn;
            Assert.AreEqual("Pull In", option.ChoiceName, "the index the old framing is saved under");
            Assert.IsFalse(GameOptions.FightKeepsDistance, "Pull In");

            option.ResetToDefault();
            Assert.AreEqual("Keep Distance", option.ChoiceName);
            Assert.IsTrue(GameOptions.FightKeepsDistance, "the default");
        }
        finally
        {
            option.Value = saved;
        }
    }

    private static void AssertSameFraming(PlayerCameraSettings.Profile expected, PlayerCameraSettings.Profile actual, string what)
    {
        Assert.AreEqual(expected.state, actual.state, $"{what}: state");
        Assert.AreEqual(expected.pitch, actual.pitch, 1e-4f, $"{what}: pitch");
        Assert.AreEqual(expected.fieldOfView, actual.fieldOfView, 1e-4f, $"{what}: field of view");
        Assert.AreEqual(expected.positionDamping, actual.positionDamping, $"{what}: follow damping");
        Assert.AreEqual(expected.cursorLookAhead, actual.cursorLookAhead, 1e-4f, $"{what}: cursor lean");
        Assert.AreEqual(expected.maxLookAhead, actual.maxLookAhead, 1e-4f, $"{what}: furthest lean");
        Assert.AreEqual(expected.allowOrbit, actual.allowOrbit, $"{what}: orbit");
    }
}
