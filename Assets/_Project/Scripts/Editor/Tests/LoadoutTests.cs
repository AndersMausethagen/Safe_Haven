using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Saved kits on the planner's "Your kit" page (Loadouts) and its kit check.</summary>
public sealed class LoadoutTests
{
    private const string Items = "Assets/_Project/Data/Items/";

    private static ItemDefinition Item(string name) => AssetDatabase.LoadAssetAtPath<ItemDefinition>(Items + name + ".asset");

    private static SkillDefinition FirstSkillFor(int index) => AssetDatabase.FindAssets("t:SkillDefinition")
        .Select(guid => AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
        .First(skill => skill != null && SkillLoadout.Fits(index, skill));

    [Test]
    public void ASavedKit_IsWornAgain_FromTheBagAndStash_BestPieceFirst_TwoHanderClearingTheOffHand()
    {
        ItemDefinition bow = Item("CrudeWoodenBow"), axe = Item("WoodsmansAxe"), torch = Item("HandTorch");
        Assert.IsTrue(bow.Weapon.RequiresBothHands && !axe.Weapon.RequiresBothHands && torch.Weapon.CanUseOffHand);
        SkillDefinition art = FirstSkillFor(0);

        // Saved with the bow in hand and a skill on slot 1.
        var gear = new GearSet();
        var bag = new ItemContainer(8, 8);
        var stash = new ItemContainer(8, 8);
        var bar = new SkillLoadout();
        bag.SetSlot(0, new ItemStack(bow, 1));
        Assert.IsTrue(gear.EquipTo(bag, 0, GearSlot.MainHand, out _));
        bar.Equip(0, art);
        SavedLoadout saved = Loadouts.Capture(gear, bar);
        Assert.AreEqual(bow.DisplayName, saved.Name);
        Assert.AreEqual(bow.Id, saved.Gear[GearSlot.MainHand]);

        // Now the axe and the torch are worn, the bar is empty; the bow is in the stash, a worn and a fresh copy of it.
        Assert.IsTrue(Loadouts.PutAway(gear, GearSlot.MainHand, bag, null));
        bag.SetSlot(0, ItemStack.Empty);
        stash.SetSlot(2, new ItemStack(bow, 1).WithDurability(0.3f));
        stash.SetSlot(5, new ItemStack(bow, 1));
        bag.SetSlot(1, new ItemStack(axe, 1));
        bag.SetSlot(2, new ItemStack(torch, 1));
        Assert.IsTrue(gear.EquipTo(bag, 1, GearSlot.MainHand, out _));
        Assert.IsTrue(gear.EquipTo(bag, 2, GearSlot.OffHand, out _));
        bar.Clear(0);

        List<string> missing = Loadouts.Wear(saved, gear, bag, stash, bar, new[] { art }, id => null);
        Assert.IsEmpty(missing);
        Assert.AreEqual(bow, gear.Get(GearSlot.MainHand).Item);
        Assert.AreEqual(1f, gear.Get(GearSlot.MainHand).Durability, 0.001f, "the better of the two bows");
        Assert.IsTrue(gear.Get(GearSlot.OffHand).IsEmpty, "the torch went away for the two-hander");
        Assert.AreEqual(1, bag.Count(torch), "into the bag");
        Assert.AreEqual(1, stash.Count(axe), "the axe went where the bow came from");
        Assert.AreEqual(art, bar.Get(0));
    }

    [Test]
    public void WearingAKit_SaysWhatIsMissing_AndLeavesUnknownSkillsOff()
    {
        ItemDefinition bow = Item("CrudeWoodenBow");
        SkillDefinition art = FirstSkillFor(0);
        var saved = new SavedLoadout("Bow");
        saved.Gear[GearSlot.MainHand] = bow.Id;
        saved.Bar[0] = SavedLoadout.SkillPrefix + art.Id;
        var gear = new GearSet();
        var bar = new SkillLoadout();

        List<string> missing = Loadouts.Wear(saved, gear, new ItemContainer(4, 4), null, bar, new SkillDefinition[0], id => id == bow.Id ? bow : null);
        CollectionAssert.AreEqual(new[] { bow.DisplayName }, missing);
        Assert.IsNull(bar.Get(0), "a skill no longer known isn't put on the bar");
    }

    [Test]
    public void TheKitCheck_FindsNoWeapon_ABreakingPiece_EmptySkillSlots_AndNothingLeftToUse()
    {
        ItemDefinition axe = Item("WoodsmansAxe");
        SkillDefinition art = FirstSkillFor(0);
        var gear = new GearSet();
        var bar = new SkillLoadout();
        List<string> problems = Loadouts.Check(gear, bar, new[] { art }, item => 0);
        CollectionAssert.Contains(problems, "no weapon in hand");
        CollectionAssert.Contains(problems, "an empty skill slot");

        var bag = new ItemContainer(4, 4);
        bag.SetSlot(0, new ItemStack(axe, 1).WithDurability(0.1f));
        Assert.IsTrue(gear.EquipTo(bag, 0, GearSlot.MainHand, out _));
        bar.Equip(0, art);
        problems = Loadouts.Check(gear, bar, new[] { art }, item => 0);
        CollectionAssert.AreEqual(new[] { $"{axe.DisplayName} nearly broken" }, problems);
    }

    [Test]
    public void SavedKits_SurviveASave()
    {
        var progress = new CharacterProgress();
        var kit = new SavedLoadout("Bow");
        kit.Gear[GearSlot.MainHand] = "CrudeWoodenBow";
        kit.Gear[GearSlot.Chest] = "SomeTunic";
        kit.Bar[0] = SavedLoadout.SkillPrefix + "Skill";
        kit.Bar[6] = SavedLoadout.ItemPrefix + "Bandage";
        progress.SetLoadout(2, kit);

        SaveData data = SaveMapper.ToSaveData(null, new StashStorage(), "SafeHaven", null, DateTime.UtcNow, null, new QuestLog(), new SettlementState(), null, progress);
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        CharacterProgress loaded = SaveMapper.FromSaveData(data, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName)).Progress;

        Assert.IsNull(loaded.GetLoadout(0));
        SavedLoadout back = loaded.GetLoadout(2);
        Assert.IsNotNull(back);
        Assert.AreEqual("Bow", back.Name);
        CollectionAssert.AreEquivalent(kit.Gear, back.Gear);
        CollectionAssert.AreEqual(kit.Bar, back.Bar);
    }
}
