using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Sneaking as the user redesigned it (2026-12-01): Mistborn at 10 for everyone, a skill for the bar that wraps the player in mist; then
/// Backstabber or Headshot, Thrill of the Kill or Blood Crazed, Shadowrun or Vanish, Chain Ambush or Ghost of the Woods.
/// </summary>
public sealed class SneakingTests
{
    private GameObject body;

    [TearDown]
    public void TearDown()
    {
        if (body != null)
        {
            Object.DestroyImmediate(body);
        }
    }

    [Test]
    public void SneakingTen_IsMistborn_ForEveryone_AndTeachesTheSkill()
    {
        LevelingSettings settings = LevelingSettings.Current;
        ProficiencyDefinition sneaking = settings.FindSkill("sneaking");
        ProficiencyDefinition.Milestone ten = sneaking.Milestones.First(m => m.level == 10);
        Assert.IsTrue(CharacterProgress.IsGiven(ten), "no choice at 10: Mistborn is everyone's");
        SkillDefinition mistborn = ten.first.GrantsSkill;
        Assert.NotNull(mistborn, "the rank teaches a skill for the bar");
        Assert.AreEqual(6f, mistborn.CloakSeconds, 0.01f, "six seconds unseen");
        Assert.IsTrue(mistborn.NeedsMistOrNight, "only in mist or at night");
        Assert.AreEqual(60f, mistborn.Cooldown, 0.01f);
        Assert.AreEqual(0, mistborn.FocusCircles, "a technique: no Focus");
        Assert.IsTrue(mistborn.Buffs.Any(b => b.stat == StatType.MoveSpeed && Mathf.Approximately(b.value, 0.2f)), "a fifth faster");

        PerkTechnique[][] ranks =
        {
            new[] { PerkTechnique.Backstabber, PerkTechnique.Headshot },
            new[] { PerkTechnique.ThrillOfTheKill, PerkTechnique.BloodCrazed },
            new[] { PerkTechnique.Shadowrun, PerkTechnique.Vanish },
            new[] { PerkTechnique.ChainAmbush, PerkTechnique.GhostOfTheWoods },
        };
        for (int i = 0; i < ranks.Length; i++)
        {
            ProficiencyDefinition.Milestone milestone = sneaking.Milestones[i + 1];
            CollectionAssert.AreEqual(ranks[i], new[] { milestone.first.Technique, milestone.second.Technique }, $"Sneaking {milestone.level}");
        }

        Assert.NotNull(TechniqueSettings.Current.GhostStatus, "Ghost of the Woods shakes them");
        Assert.Less(TechniqueSettings.Current.GhostStatus.DamageDealt, 1f, "a shaken creature deals less");
    }

    [Test]
    public void ReachingSneakingTen_HoldsMistborn_WithNothingToChoose()
    {
        LevelingSettings settings = LevelingSettings.Current;
        ProficiencyDefinition sneaking = settings.FindSkill("sneaking");
        GameSession.StartNewGame();
        try
        {
            CharacterProgress progress = GameSession.Progress;
            progress.AddExperience(sneaking, settings.TotalExperienceFor(10), settings);
            PerkDefinition mistborn = sneaking.Milestones[0].first;
            Assert.IsTrue(progress.HasPerk(mistborn));
            Assert.AreEqual(0, progress.PendingChoices(settings), "nothing waits at a given rank");
            progress.ResetPerks();
            Assert.IsTrue(progress.HasPerk(mistborn), "a reset gives back choices only");
        }
        finally
        {
            GameSession.StartNewGame();
        }
    }

    [Test]
    public void TheMist_HidesThePlayer_UntilKeenEyesSeeThrough_AndTheBlowThatBreaksItIsStillStruckFromIt()
    {
        body = new GameObject("Sneaker");
        PlayerStealth stealth = body.AddComponent<PlayerStealth>();
        int changes = 0;
        stealth.CloakChanged += on => changes += on ? 1 : 10;

        Assert.IsFalse(stealth.HidesFrom(false));
        stealth.Cloak(6f, 2f);
        Assert.IsTrue(stealth.IsCloaked);
        Assert.AreEqual(0f, stealth.Visibility, "seen as nothing at all");
        Assert.IsTrue(stealth.HidesFrom(false));
        Assert.IsTrue(stealth.HidesFrom(true), "an elite's eye takes a moment");
        Assert.AreEqual(1, changes);

        stealth.EndCloak();
        Assert.IsFalse(stealth.IsCloaked);
        Assert.IsTrue(stealth.HidesFrom(false), "the blow that broke it is judged as struck from it, in its frame");
        Assert.AreEqual(11, changes, "told once as it wraps, once as it breaks");

        stealth.Cloak(3f, 0f);
        Assert.IsFalse(stealth.HidesFrom(true), "keen eyes past their moment see through");
        Assert.IsTrue(stealth.HidesFrom(false));
    }

    [Test]
    public void MistbornWantsMist_OrTheNight()
    {
        float night = AtmosphereConditions.Night, fog = AtmosphereConditions.FogDensity;
        try
        {
            AtmosphereConditions.Night = 0f;
            AtmosphereConditions.FogDensity = 0f;
            Vector3 far = new Vector3(-90000f, 0f, -90000f);
            Assert.IsFalse(MistCover.Shelters(far), "a clear day in the open");
            AtmosphereConditions.Night = 1f;
            Assert.IsTrue(MistCover.Shelters(far), "anywhere at night");
            AtmosphereConditions.Night = 0f;
            AtmosphereConditions.FogDensity = TechniqueSettings.Current.MistbornMist * 2f;
            Assert.IsTrue(MistCover.Shelters(far), "in thick fog");
        }
        finally
        {
            AtmosphereConditions.Night = night;
            AtmosphereConditions.FogDensity = fog;
        }
    }

    [Test]
    public void AFriendInTheMist_IsSentAsNothing_AndAnyOtherStealthAsSomething()
    {
        body = new GameObject("Friend", typeof(CapsuleCollider));
        FriendHitbox friend = body.AddComponent<FriendHitbox>();
        friend.Visibility = 1f / 255f;
        Assert.IsFalse(friend.IsCloaked, "deep cover is still stealth");
        Assert.Greater(PlayerStealth.SeenBy(body.transform, false), 0f);
        friend.Visibility = 0f;
        Assert.IsTrue(friend.IsCloaked);
        Assert.AreEqual(0f, PlayerStealth.SeenBy(body.transform, false), "no creature sees a friend in the mist");
        Assert.IsTrue(PlayerStealth.HiddenFrom(body.transform, false));
    }
}
