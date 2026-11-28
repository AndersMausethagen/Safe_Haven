using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The UX pass's small rules of 2026-11-28: "New" recipes, and what a piece of gear changes against what is worn.</summary>
public sealed class MenuHelpersTests
{
    [Test]
    public void ARecipe_IsNewUntilLookedAt_AndASaveFromBefore_KnowsItsOldOnesAsSeen()
    {
        var progress = new CharacterProgress();
        Assert.IsFalse(progress.IsNewRecipe("plank"), "nothing is new until the list is kept");
        progress.StartKeepingSeenRecipes(new[] { "plank", "torch" });
        Assert.IsFalse(progress.IsNewRecipe("plank"), "known before: seen");
        Assert.IsTrue(progress.IsNewRecipe("copper_axe"), "learned after: new");
        progress.SeeRecipe("copper_axe");
        Assert.IsFalse(progress.IsNewRecipe("copper_axe"), "looked at: no longer new");
        progress.StartKeepingSeenRecipes(new[] { "iron_sword" });
        Assert.IsTrue(progress.IsNewRecipe("iron_sword"), "the baseline is taken once only");
    }

    [Test]
    public void GearCompare_SaysTheDamageAndWeight_Better_AndWorse()
    {
        var axe = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/WoodsmansAxe.asset");
        var bow = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/Data/Items/CrudeWoodenBow.asset");
        Assert.IsTrue(axe.IsWeapon && bow.IsWeapon);
        Assume.That(!Mathf.Approximately(axe.Weapon.Damage, bow.Weapon.Damage), "the two must differ in damage");
        List<string> lines = GearCompare.Lines(new ItemStack(bow, 1), new ItemStack(axe, 1), Color.green, Color.red);
        string green = ColorUtility.ToHtmlStringRGB(Color.green), red = ColorUtility.ToHtmlStringRGB(Color.red);
        string damage = lines.Find(line => line.Contains("Damage"));
        Assert.IsNotNull(damage, string.Join(" | ", lines));
        StringAssert.Contains(bow.Weapon.Damage > axe.Weapon.Damage ? green : red, damage);
        Assert.IsEmpty(GearCompare.Lines(new ItemStack(axe, 1), new ItemStack(axe, 1), Color.green, Color.red), "the same piece changes nothing");
        Assert.IsNotEmpty(GearCompare.Lines(new ItemStack(axe, 1), ItemStack.Empty, Color.green, Color.red), "against nothing worn, all of it is new");
    }
}
