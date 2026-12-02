using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Leather and fabric (Docs/FabricLeatherEconomy_2026-12-02.md, the user's "leather should not be replaced by iron or other metal
/// armour, but be a lighter alternative that's more for sneaking and ranged combat"): at every tier from II a light leather set stands
/// beside the metal one: less armour, light enough to quickstep with the tier's bow, and the hunter's stats the metal lacks. It scores
/// as the metal set does, and leaves the tier's balance kit (the metal set) as it was.
/// </summary>
public sealed class LeatherSetsTests
{
    private static List<T> All<T>() where T : Object =>
        AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/_Project/Data" })
            .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g))).Where(a => a != null).ToList();

    private static ItemDefinition Item(string id) => All<ItemDefinition>().First(i => i.Id == id);

    private static readonly ArmorSlot[] Worn = { ArmorSlot.Head, ArmorSlot.Chest, ArmorSlot.Hands, ArmorSlot.Waist, ArmorSlot.Feet };

    // The hunter's stats: quieter, harder to see, a harder first blow, a faster or harder arrow.
    private static readonly StatType[] Hunters = { StatType.SneakNoise, StatType.SneakVisibility, StatType.AmbushDamage, StatType.ArrowDamage, StatType.DrawSpeed };

    private static List<ItemDefinition> Set(string prefix) =>
        Worn.Select(slot => All<ItemDefinition>().Single(i => i.name.StartsWith(prefix) && i.ArmorSlot == slot)).ToList();

    private static float Total(IEnumerable<ItemDefinition> set, StatType stat) =>
        set.Sum(i => i.StatBonuses.Where(b => b.stat == stat).Sum(b => b.value));

    [TestCase(2, "CuredLeather", "CopperScale")]
    [TestCase(3, "Stalker", "IronMail")]
    [TestCase(4, "Silkshadow", "Moonsilver")]
    [TestCase(5, "Veilwalker", "Trollstone")]
    public void EachTier_HasALightLeatherSet_BesideItsMetalOne(int tier, string leather, string metal)
    {
        List<ItemDefinition> light = Set(leather);
        List<ItemDefinition> heavy = Worn.Select(slot => All<ItemDefinition>()
            .Single(i => i.name.StartsWith(metal) && i.ArmorSlot == slot)).ToList();
        foreach (ItemDefinition piece in light)
        {
            Assert.AreEqual(tier, piece.Tier, piece.name);
            Assert.IsNotNull(piece.Icon, $"{piece.name}: an icon");
            Assert.IsNotNull(piece.WornLook, $"{piece.name}: a look when worn");
            Assert.IsTrue(piece.StatBonuses.Any(b => Hunters.Contains(b.stat) || b.stat == StatType.MoveSpeed || b.stat == StatType.MaxStamina),
                $"{piece.name}: something for the sneak or the bow");
            ItemDefinition twin = heavy.First(h => h.ArmorSlot == piece.ArmorSlot);
            Assert.AreEqual(GearScore.Of(twin), GearScore.Of(piece), $"{piece.name}: scores as {twin.name}, so it is the tier's gear too");
        }

        float share = Total(light, StatType.Armor) / Total(heavy, StatType.Armor);
        Assert.That(share, Is.InRange(0.55f, 0.75f), $"{leather}: lighter armour than {metal}, not a match for it ({share:P0})");
        Assert.Less(Total(light, StatType.SneakNoise), 0f, $"{leather}: quieter");

        // Light enough to quickstep with the tier's bow and three pieces of jewellery: the leather set's real gift.
        var movement = AssetDatabase.LoadAssetAtPath<PlayerMovementSettings>("Assets/_Project/Data/Player/PlayerMovementSettings.asset");
        float bow = All<ItemDefinition>().Where(i => i.IsWeapon && i.Weapon.IsBow && i.Tier == tier).Select(i => i.Weight).DefaultIfEmpty(0f).Max();
        float load = light.Sum(i => i.Weight) + bow * PlayerEquipment.BowLoadShare + 0.3f;
        Assert.LessOrEqual(load, movement.LightLoad, $"{leather}: with the bow it is a quickstep, not a roll");
        Assert.Greater(heavy.Sum(i => i.Weight), light.Sum(i => i.Weight), $"{leather}: lighter than {metal}");
    }

    [TestCase(3, "Stalker", "IronMail")]
    [TestCase(4, "Silkshadow", "Moonsilver")]
    [TestCase(5, "Veilwalker", "Trollstone")]
    public void TheLeatherSets_LeaveTheTiersBalanceKitAsItWas_AndAreMadeAtTheHuntersLodge(int tier, string leather, string metal)
    {
        GearBalance.Kit kit = GearBalance.KitOf(tier, GearBalance.AllGear());
        Assert.IsFalse(kit.Pieces.Any(p => p.name.StartsWith(leather)), $"tier {tier}'s balance kit is still {metal}");
        Assert.IsTrue(kit.Pieces.Any(p => p.name.StartsWith(metal)), $"tier {tier}'s balance kit is still {metal}");

        foreach (ItemDefinition piece in Set(leather))
        {
            RecipeDefinition recipe = All<RecipeDefinition>().Single(r => r.Output == piece);
            RecipeDefinition twin = All<RecipeDefinition>().First(r => r.Output != null && r.Output.name.StartsWith(metal) && r.Output.ArmorSlot == piece.ArmorSlot);
            Assert.AreEqual(CraftingStationType.Tannery, recipe.Station, $"{piece.name}: the Hunter's Lodge, where bows are strung");
            Assert.AreEqual(twin.RequiredStationTier, recipe.RequiredStationTier, $"{piece.name}: comes with {twin.Output.name}, not a station upgrade later");
        }
    }

    [Test]
    public void EachLeatherTier_IsAtLeastAsQuickAsTheOneBefore_AndNoneGuardsAgainstFire()
    {
        float before = 0f;
        foreach (string set in new[] { "CuredLeather", "Stalker", "Silkshadow", "Veilwalker" })
        {
            List<ItemDefinition> pieces = Set(set);
            float speed = Total(pieces, StatType.MoveSpeed);
            Assert.GreaterOrEqual(speed, before, $"{set}: not slower than the tier before");
            before = speed;
            // No metal chest guards against fire: a leather one that did would be everyone's chest for a fire raid.
            Assert.AreEqual(0f, Total(pieces, StatType.FireResistance), set);
        }
    }

    [Test]
    public void SneakBonuses_KeepCounting_PastHalf_WithoutHittingTheFloor()
    {
        // Unchanged up to half off, and for a penalty.
        Assert.AreEqual(1.3f, PlayerStealth.SneakScale(0.3f), 1e-4f);
        Assert.AreEqual(0.8f, PlayerStealth.SneakScale(-0.2f), 1e-4f);
        Assert.AreEqual(0.5f, PlayerStealth.SneakScale(-0.5f), 1e-4f);
        // A master sneak in Veilwalker with jerky (-1.02), and two inscriptions more (-1.47): still above the floor, and each step helps.
        float master = PlayerStealth.SneakScale(-1.02f), more = PlayerStealth.SneakScale(-1.47f);
        Assert.Greater(master, 0.1f);
        Assert.Greater(more, 0.1f);
        Assert.Less(more, master, "a further source still helps");
        Assert.Greater(master, 0.15f, "but less than the plain sum would");
    }

    [Test]
    public void TheReadyPage_SaysWhenALightKitCarriesABlade()
    {
        Assert.IsTrue(RaidReadiness.LightKitWithBlade(4.6f, 6f, bowInHand: false, armourPieces: 5, tier: 3));
        Assert.IsFalse(RaidReadiness.LightKitWithBlade(4.6f, 6f, bowInHand: true, armourPieces: 5, tier: 3), "a bow is what leather is for");
        Assert.IsFalse(RaidReadiness.LightKitWithBlade(17f, 6f, bowInHand: false, armourPieces: 5, tier: 3), "metal");
        Assert.IsFalse(RaidReadiness.LightKitWithBlade(3f, 6f, bowInHand: false, armourPieces: 5, tier: 1), "tier I has no metal to wear instead");
        Assert.IsFalse(RaidReadiness.LightKitWithBlade(1f, 6f, bowInHand: false, armourPieces: 1, tier: 3), "hardly any armour is another matter");
    }

    [Test]
    public void SpinningAndCuring_AddWorth()
    {
        foreach (RecipeDefinition recipe in All<RecipeDefinition>().Where(r => r.Output != null
                     && (r.Output.Id == "plant_rope" || r.Output.Id == "linen" || r.Output.Id == "curedleather")))
        {
            int input = recipe.ItemCost.Where(c => c.Item.Id != "sticks").Sum(c => c.Item.Value * c.Amount);
            Assert.GreaterOrEqual(recipe.Output.Value * recipe.OutputAmount, input, $"{recipe.name}: the spun or cured goods are worth their makings");
        }
    }

    [Test]
    public void TheBogHideWaterskin_HoldsTwiceAPlainOne_AndIsMadeFromBogTrollHide()
    {
        ItemDefinition plain = Item("waterskin"), bog = Item("boghide_waterskin");
        Assert.AreEqual(2f * plain.WaterCapacity, bog.WaterCapacity, 0.01f);
        RecipeDefinition recipe = All<RecipeDefinition>().Single(r => r.Output == bog);
        Assert.IsTrue(recipe.ItemCost.Any(c => c.Item.Id == "bog_troll_hide"));

        // A well counts it as two plain skins, so it doesn't hand out plain ones beside it.
        var bag = new ItemContainer(6, 1);
        bag.SetSlot(0, new ItemStack(bog, 1));
        Assert.AreEqual(2, WaterSource.ContainersHeld(bag, plain));
        bag.SetSlot(1, new ItemStack(plain, 1));
        Assert.AreEqual(3, WaterSource.ContainersHeld(bag, plain));

        // A plot takes the same water from either, so the big one waters twice the plots.
        var farm = Resources.Load<FarmSettings>("FarmSettings");
        Assert.AreEqual(Fields.PlotShareOf(plain, farm) / 2f, Fields.PlotShareOf(bog, farm), 1e-4f);
    }

    [Test]
    public void WildFlax_GrowsInTheHaven()
    {
        // One line per placed instance (its overrides mention the guid many more times).
        string source = "m_SourcePrefab: {fileID: 100100000, guid: " + AssetDatabase.AssetPathToGUID("Assets/_Project/Prefabs/Resources/FlaxNode.prefab");
        int count = File.ReadAllLines("Assets/_Project/Scenes/SafeHaven.unity").Count(line => line.Trim().StartsWith(source, System.StringComparison.Ordinal));
        Assert.GreaterOrEqual(count, 6, "two patches of wild flax at home, so the first Linen and the farm's first seed need no raid");
    }
}
