using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Techniques: perks at levels 20 and 40 that teach a new way of doing something (PerkTechnique).</summary>
public sealed class TechniqueTests
{
    [Test]
    public void ATechniquePerk_IsTaggedInAWordOfItsOwn_NotTheBarsTechnique()
    {
        // progression-5 (the user's answer 20, 2026-12-10): "Technique" names the skill bar's weapon skills (SkillKind.Technique, the Skill
        // Book's Techniques), so a perk that teaches a new way of doing something is tagged in a word nothing else is called.
        string tag = PerkDefinition.TechniqueTag;
        Assert.IsFalse(string.IsNullOrWhiteSpace(tag));
        int kinds = 0;
        foreach (SkillKind kind in Enum.GetValues(typeof(SkillKind)))
        {
            kinds++;
            StringAssert.DoesNotContain(kind.ToString().ToLowerInvariant(), tag.ToLowerInvariant(), $"the perk tag reads as the bar's {kind}");
        }

        Assert.Greater(kinds, 0);

        // Nor a skill, a perk or a skill for the bar: none is called by the tag's word.
        var names = Named<PerkDefinition>(perk => perk.DisplayName).Concat(Named<ProficiencyDefinition>(skill => skill.DisplayName))
            .Concat(Named<SkillDefinition>(skill => skill.DisplayName)).ToList();
        Assert.Greater(names.Count, 0);
        CollectionAssert.DoesNotContain(names.Select(name => name.ToLowerInvariant()).ToList(), tag.ToLowerInvariant(), "something is already called that");

        // And no window spells the perk's tag "Technique" in its own words.
        int windows = 0;
        var spelled = new System.Collections.Generic.List<string>();
        foreach ((string path, string source) in ConventionTests.RuntimeScripts())
        {
            if (!path.Contains("/UI/"))
            {
                continue;
            }

            windows++;
            if (System.Text.RegularExpressions.Regex.IsMatch(source, @">TECHNIQUE<|""TECHNIQUE""|>Technique</color>|\$""Technique: "))
            {
                spelled.Add(path);
            }
        }

        Assert.Greater(windows, 0);
        CollectionAssert.IsEmpty(spelled, "a perk's tag spelled \"Technique\": use PerkDefinition.TechniqueTag");
    }

    private static System.Collections.Generic.IEnumerable<string> Named<T>(Func<T, string> name) where T : UnityEngine.Object =>
        AssetDatabase.FindAssets("t:" + typeof(T).Name).Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(found => found != null).Select(name);

    [Test]
    public void EverySkill_TeachesATechnique_AtTwentyAndForty()
    {
        LevelingSettings settings = LevelingSettings.Current;
        var taught = settings.Skills.SelectMany(skill => skill.Milestones)
            .SelectMany(milestone => new[] { milestone.first, milestone.second })
            .Where(perk => perk != null && perk.IsTechnique).Select(perk => perk.Technique).ToList();
        foreach (ProficiencyDefinition skill in settings.Skills)
        {
            foreach (int level in new[] { 20, 40 })
            {
                // Two techniques side by side is a real choice too (the user's Sneaking, 2026-12-01: every rank changes how it plays).
                ProficiencyDefinition.Milestone milestone = skill.Milestones.First(m => m.level == level);
                Assert.IsTrue(milestone.first.IsTechnique || (milestone.second != null && milestone.second.IsTechnique), $"{skill.name} {level}");
            }
        }

        // Silent Takedown's perk became Headshot (2026-12-01); its code stays for a perk to teach again.
        var every = Enum.GetValues(typeof(PerkTechnique)).Cast<PerkTechnique>()
            .Where(t => t != PerkTechnique.None && t != PerkTechnique.SilentTakedown).ToList();
        CollectionAssert.AreEquivalent(every, taught, "each technique is taught exactly once");
        Assert.NotNull(TechniqueSettings.Current.Pinning, "Pinning Shot roots");
    }

    [Test]
    public void ATechnique_IsKnown_WhileItsPerkIsChosen()
    {
        LevelingSettings settings = LevelingSettings.Current;
        ProficiencyDefinition melee = settings.FindSkill("melee");
        ProficiencyDefinition.Milestone milestone = melee.Milestones.First(m => m.level == 20);
        PerkDefinition riposte = milestone.first.IsTechnique ? milestone.first : milestone.second;
        GameSession.StartNewGame();
        try
        {
            Assert.IsFalse(Techniques.Has(PerkTechnique.Riposte));
            GameSession.Progress.AddExperience(melee, settings.TotalExperienceFor(20), settings);
            Assert.IsTrue(GameSession.Progress.Choose(melee, riposte, settings, false));
            Assert.IsTrue(Techniques.Has(PerkTechnique.Riposte));
            GameSession.Progress.ResetPerks();
            Assert.IsFalse(Techniques.Has(PerkTechnique.Riposte), "chosen again, it is forgotten");
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void WeaponArts_GainTheirFlourish_FromMeleeThirty()
    {
        LevelingSettings settings = LevelingSettings.Current;
        ProficiencyDefinition melee = settings.FindSkill("melee");
        GameSession.StartNewGame();
        try
        {
            Assert.IsFalse(Techniques.HasFlourish);
            GameSession.Progress.AddExperience(melee, settings.TotalExperienceFor(TechniqueSettings.Current.FlourishLevel), settings);
            Assert.IsTrue(Techniques.HasFlourish);
            Assert.AreEqual("Flurry", Techniques.FlourishOf(WeaponStance.OneHanded));
            Assert.AreEqual("Sunder", Techniques.FlourishOf(WeaponStance.TwoHanded));
            Assert.AreEqual("Pin", Techniques.FlourishOf(WeaponStance.Polearm));
            Assert.IsNull(Techniques.FlourishOf(WeaponStance.Bow));
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void SteadyRhythm_KeepsTheCombo_ThroughANormalSwing()
    {
        GatheringSession Session() => new GatheringSession(6, 1f, 0.5f, 0.4f, 0.1f, 0f, 3, 0f, new System.Random(1), result => 1f);
        GatheringSession plain = Session();
        plain.Resolve(SwingResult.Critical);
        plain.Resolve(SwingResult.Normal);
        Assert.AreEqual(0, plain.Combo);

        GatheringSession steady = Session();
        steady.KeepsComboOnNormal = true;
        steady.Resolve(SwingResult.Critical);
        steady.Resolve(SwingResult.Normal);
        Assert.AreEqual(1, steady.Combo, "a sound swing keeps the run");
        steady.Resolve(SwingResult.Glancing);
        Assert.AreEqual(0, steady.Combo, "a glancing one still breaks it");
    }

    [Test]
    public void SureHand_MakesTheNextPieceFine_AfterAPlainRun()
    {
        LevelingSettings settings = LevelingSettings.Current;
        ProficiencyDefinition smithing = settings.FindSkill("weaponcrafting");
        ProficiencyDefinition.Milestone milestone = smithing.Milestones.First(m => m.level == 20);
        PerkDefinition sureHand = milestone.first.IsTechnique ? milestone.first : milestone.second;
        var sword = AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(
            AssetDatabase.FindAssets("t:ItemDefinition CopperSword").First()));
        GameSession.StartNewGame();
        try
        {
            GameSession.Progress.AddExperience(smithing, settings.TotalExperienceFor(20), settings);
            GameSession.Progress.Choose(smithing, sureHand, settings, false);
            var maker = new StatSheet();
            int run = TechniqueSettings.Current.SureHandRun;
            for (int i = 0; i < run; i++)
            {
                Assert.AreEqual(ItemQuality.Plain, CraftedWork.Make(sword, maker).Quality, "no quality chance yet");
            }

            Assert.AreEqual(ItemQuality.Fine, CraftedWork.Make(sword, maker).Quality, "the run ends in good work");
            Assert.AreEqual(0, GameSession.Progress.PlainRunOf("weapons"));
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }
}
