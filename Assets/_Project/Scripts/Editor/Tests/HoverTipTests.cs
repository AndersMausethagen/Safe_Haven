using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Saying what a picture is (the user, 2026-12-02: "When hovering over items in the UI, a popup should appear with text about what it is...
/// the upgraded rank should display the numbers the skill has, with a arrow... Gates and walls should show... how durable and how much hp"):
/// a haul's cards tell their thing on hover, a rank's offer shows the skill's own numbers before and after, and a wall says its health and
/// armour.
/// </summary>
public sealed class HoverTipTests
{
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void CleanUp()
    {
        foreach (Object thing in made)
        {
            if (thing != null)
            {
                Object.DestroyImmediate(thing);
            }
        }

        made.Clear();
    }

    private static T Asset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

    [Test]
    public void AHaulsCards_EachSayWhatTheyShow_AndTheMoreCardNamesTheRest()
    {
        var go = new GameObject("Haul Parent", typeof(RectTransform));
        made.Add(go);
        var parent = (RectTransform)go.transform;
        parent.sizeDelta = new Vector2(200f, 300f);
        ItemDefinition[] items = AssetDatabase.FindAssets("t:ItemDefinition", new[] { "Assets/_Project/Data/Items" })
            .Select(g => Asset<ItemDefinition>(AssetDatabase.GUIDToAssetPath(g))).Where(i => i != null && i.Icon != null && !string.IsNullOrWhiteSpace(i.Description)).Take(5).ToArray();
        Assert.AreEqual(5, items.Length);
        var haul = new KitHaul(parent, "Haul", 0f, 64f);
        // 200 wide holds two cards a row; one row: the second card stands for the other four.
        haul.Show("Costs", null, Color.white, "", items.Select(i => new ItemAmount(i, 2)).ToList(), new List<ResourceAmount>(), null, rows: 1);

        HoverTip[] tips = parent.GetComponentsInChildren<HoverTip>(false);
        Assert.AreEqual(2, tips.Length, "a tip on each card shown");
        HoverTips.Tip first = tips[0].Describe();
        Assert.AreEqual(items[0].DisplayName, first.Title, "the first card says what it is");
        Assert.AreEqual(items[0].Icon, first.Icon);
        StringAssert.Contains(items[0].Description.Split('.')[0], first.Body, "and what the bag says of it");
        HoverTips.Tip more = tips[1].Describe();
        foreach (ItemDefinition rest in items.Skip(1))
        {
            StringAssert.Contains(rest.DisplayName, more.Body, "the more card names those it stands for");
        }
    }

    [Test]
    public void ARanksOffer_ShowsTheSkillsOwnNumbers_EachWithAnArrowToWhatItBecomes()
    {
        CharacterProgress saved = GameSession.Progress;
        GameSession.UseProgressForTests(new CharacterProgress());
        try
        {
            var skill = Asset<SkillDefinition>("Assets/_Project/Data/Skills/FrostRune.asset");
            Assert.IsNotNull(skill.Attack, "a skill that deals damage");
            List<string> lines = AltarWork.RankNumbers(skill, 0, 1);
            string damage = lines.FirstOrDefault(l => l.StartsWith("Damage"));
            string cooldown = lines.FirstOrDefault(l => l.StartsWith("Cooldown"));
            Assert.IsNotNull(damage, string.Join(" | ", lines));
            Assert.IsNotNull(cooldown, string.Join(" | ", lines));
            (float before, float after) Numbers(string line)
            {
                MatchCollection found = Regex.Matches(Regex.Replace(line, "<[^>]+>", ""), @"\d+(\.\d+)?");
                Assert.AreEqual(2, found.Count, line);
                StringAssert.Contains("→", line);
                return (float.Parse(found[0].Value, System.Globalization.CultureInfo.InvariantCulture), float.Parse(found[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            }

            (float hitNow, float hitThen) = Numbers(damage);
            Assert.Greater(hitThen, hitNow, "a rank hits harder");
            Assert.AreEqual(hitNow * (1f + EssenceSettings.Current.PowerAt(1)), hitThen, Mathf.Max(1f, hitThen * 0.02f), "by the rank's power");
            (float coolNow, float coolThen) = Numbers(cooldown);
            Assert.Less(coolThen, coolNow, "and cools down sooner");

            var player = new GameObject("A test's player");
            made.Add(player);
            player.AddComponent<PlayerSkills>().Learn(skill, false);
            AltarOffer rankOne = AltarWork.Deepening(player).First(s => s.Title == skill.DisplayName).Offers.First(o => o.Title == "Rank I");
            StringAssert.Contains(damage, rankOne.Summary, "the altar shows them");
            Assert.AreEqual(skill, AltarWork.Deepening(player).First(s => s.Title == skill.DisplayName).Thing, "its row's hover is the skill");
        }
        finally
        {
            GameSession.UseProgressForTests(saved);
        }
    }

    [Test]
    public void AWall_SaysItsHealthAndArmour()
    {
        var palisade = Asset<BuildingDefinition>("Assets/_Project/Data/Buildings/Palisade.asset");
        Assert.IsNotNull(palisade.Prefab);
        var wall = (GameObject)PrefabUtility.InstantiatePrefab(palisade.Prefab);
        made.Add(wall);
        var building = wall.GetComponent<BuildingObject>();
        Assert.IsTrue(BuildingToughness.IsDefence(building), "a wall piece is a defence");
        var health = wall.GetComponent<Damageable>();
        string words = BuildingToughness.Describe(building);
        StringAssert.Contains($"/ {Mathf.CeilToInt(health.MaxHealth)}", words, "its most health");
        float armour = wall.GetComponent<Combatant>().Stats.Get(StatType.Armor);
        if (armour > 0f)
        {
            StringAssert.Contains($"Armour {armour:0}", words);
        }
    }
}
