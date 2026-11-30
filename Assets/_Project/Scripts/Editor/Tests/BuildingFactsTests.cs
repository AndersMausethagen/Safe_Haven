using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The build menu's hover says what each building does (BuildingFacts; the user, 2026-11-30: "it's kind of vague on some of the
/// buildings").</summary>
public sealed class BuildingFactsTests
{
    private static IEnumerable<BuildingDefinition> BuildMenu()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:BuildingDefinition"))
        {
            var building = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (building != null && building.ShowInBuildMenu)
            {
                yield return building;
            }
        }
    }

    private static List<string> Facts(BuildingDefinition building) =>
        BuildingFacts.Of(building, ContentDatabase.Current, YardSettings.Current != null ? YardSettings.Current.Roles : null);

    [Test]
    public void EveryBuildingThatIsNotADecoration_SaysWhatItDoes_BesidesItsRenown()
    {
        var vague = new List<string>();
        foreach (BuildingDefinition building in BuildMenu())
        {
            if (building.Decoration)
            {
                continue;
            }

            List<string> facts = Facts(building);
            // What every building says (its renown, its tiers) doesn't tell what it is for.
            facts.RemoveAll(line => (line.StartsWith("+") && line.Contains("renown")) || line.StartsWith("Upgrades through"));
            if (facts.Count == 0)
            {
                vague.Add(building.name);
            }
        }

        CollectionAssert.IsEmpty(vague, "say what these do: BuildingDefinition › What It Does");
    }

    [Test]
    public void AStation_SaysWhatItMakesAndWhoWorksIt_AndAnAddOnNamesItsStation()
    {
        BuildingDefinition smithy = null, bellows = null;
        foreach (BuildingDefinition building in BuildMenu())
        {
            smithy = building.name == "Forge" ? building : smithy;
            bellows = building.name == "Bellows" ? building : bellows;
        }

        Assume.That(smithy != null && bellows != null);
        List<string> facts = Facts(smithy);
        Assert.IsTrue(facts.Exists(line => line.StartsWith("Makes ") && line.Contains("more")), string.Join(" | ", facts));
        Assert.IsTrue(facts.Exists(line => line.StartsWith("Work for a Smith")), string.Join(" | ", facts));
        Assert.IsTrue(Facts(bellows).Exists(line => line.StartsWith("Set beside a " + smithy.DisplayName + ":") && line.Contains("%")),
            string.Join(" | ", Facts(bellows)));
        Assert.AreEqual("an", BuildingFacts.Article("Alchemist"));
        Assert.AreEqual("a", BuildingFacts.Article("Smith"));

        string tip = BuildMenuWindow.TipBody(smithy, UIStyle.Current);
        Assert.IsTrue(tip.StartsWith(BuildCategories.Name(BuildCategories.Of(smithy))), "the kind comes first, beside the picture");
        Assert.IsTrue(tip.Contains(smithy.Description), "and the description last");
    }
}
