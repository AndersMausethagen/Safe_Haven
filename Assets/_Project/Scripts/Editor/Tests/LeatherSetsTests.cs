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

    [TestCase("CopperScale", StatType.SlashResistance, StatType.BluntResistance)]
    [TestCase("IronMail", StatType.SlashResistance, StatType.BluntResistance)]
    [TestCase("Trollstone", StatType.BluntResistance, StatType.StabResistance)]
    [TestCase("Stalker", StatType.BluntResistance, StatType.StabResistance)]
    [TestCase("Veilwalker", StatType.BluntResistance, StatType.StabResistance)]
    public void EachSet_TakesSomeBlowsBetter_AndSomeWorse(string set, StatType strong, StatType weak)
    {
        List<ItemDefinition> pieces = Worn.Select(slot => All<ItemDefinition>().Single(i => i.name.StartsWith(set) && i.ArmorSlot == slot)).ToList();
        Assert.Greater(Total(pieces, strong), 0f, $"{set}: {strong}");
        Assert.Less(Total(pieces, weak), 0f, $"{set}: {weak} is its weakness");
    }

    [Test]
    public void HeavyArmour_HoldsItsGround_AndLightDoesNot()
    {
        var rules = Resources.Load<CombatTechniqueSettings>("CombatTechniqueSettings");
        Assert.IsNotNull(rules);
        Assert.AreEqual(0f, CombatTechniqueSettings.Footing(4.6f, 6f, 13.5f), "a leather kit: no footing");
        Assert.AreEqual(1f, CombatTechniqueSettings.Footing(17f, 6f, 13.5f), "iron mail: full footing");
        Assert.AreEqual(rules.FlinchShare, rules.FlinchShareAt(0f), 1e-5f, "light kits flinch as before");
        Assert.Greater(rules.FlinchShareAt(1f), rules.FlinchShare * 1.5f, "a heavy kit shrugs off the small blows");
        Assert.Greater(rules.KnockdownShareAt(1f), rules.KnockdownShare, "and takes more to floor");
        foreach (string hands in new[] { "CopperScaleGauntlets", "IronMailGauntlets", "MoonsilverGloves", "TrollstoneGauntlets" })
        {
            Assert.Less(Total(new[] { All<ItemDefinition>().Single(i => i.name == hands) }, StatType.BlockStaminaCost), 0f, $"{hands}: cheaper blocking");
        }
    }

    [Test]
    public void LightAndHeavyPieces_AreTold_ByWhatAKitOfThemDoesToTheDodge()
    {
        foreach (string set in new[] { "CuredLeather", "Stalker", "Silkshadow", "Veilwalker" })
        {
            foreach (ItemDefinition piece in Set(set))
            {
                Assert.IsTrue(GearSlots.IsLightPiece(piece, GearSlots.DefaultLightLoad), $"{piece.name} is a light piece");
            }
        }

        foreach (string heavy in new[] { "IronMailHauberk", "IronMailHelm", "CopperScaleHauberk", "TrollstoneHauberk" })
        {
            Assert.IsFalse(GearSlots.IsLightPiece(All<ItemDefinition>().Single(i => i.name == heavy), GearSlots.DefaultLightLoad), $"{heavy} is heavy");
        }

        Assert.IsFalse(GearSlots.IsKitArmour(Item("whetstone")));
    }

    [Test]
    public void ArcherCompanions_TakeTheLightChest_FightersTheMetalOne()
    {
        ItemDefinition leather = All<ItemDefinition>().Single(i => i.name == "StalkerJerkin");
        ItemDefinition metal = All<ItemDefinition>().Single(i => i.name == "IronMailHauberk");
        Assert.AreEqual(GearScore.Of(leather), GearScore.Of(metal), "a tie on score, so the tiebreak decides");

        ResidentDefinition archer = All<ResidentDefinition>().FirstOrDefault(r => r.RaidCompanion != null && r.RaidCompanion.IsRanged);
        ResidentDefinition fighter = All<ResidentDefinition>().FirstOrDefault(r => r.RaidCompanion != null && !r.RaidCompanion.IsRanged);
        Assert.IsNotNull(archer, "an archer companion to test with");
        Assert.IsNotNull(fighter, "a fighting companion to test with");
        var a = new ResidentRecord(archer); var f = new ResidentRecord(fighter);
        Assert.Greater(CompanionKit.Score(a, new ItemStack(leather, 1), false), CompanionKit.Score(a, new ItemStack(metal, 1), false), "the archer goes light");
        Assert.Greater(CompanionKit.Score(f, new ItemStack(metal, 1), false), CompanionKit.Score(f, new ItemStack(leather, 1), false), "the fighter goes metal");
    }

    [Test]
    public void IngotsAreWorthTheirMakings_AndTheTradersBuyWhatPiledUp()
    {
        foreach (RecipeDefinition smelt in All<RecipeDefinition>().Where(r => r.Output != null && r.Output.name.EndsWith("Ingot") && r.FineChance <= 0f))
        {
            int makings = smelt.ItemCost.Sum(c => c.Item.Value * c.Amount);
            Assert.GreaterOrEqual(smelt.Output.Value * smelt.OutputAmount, makings, $"{smelt.name}: the bar is worth its ore and charcoal");
        }

        var tinker = AssetDatabase.LoadAssetAtPath<TraderDefinition>("Assets/_Project/Data/Trade/Tinker.asset");
        var folk = AssetDatabase.LoadAssetAtPath<TraderDefinition>("Assets/_Project/Data/Trade/HiddenFolk.asset");
        bool Buys(TraderDefinition trader, string id) => TradeRules.Buys(trader, new ItemStack(Item(id), 1), TradeSettings.Current, out _);
        Assert.IsTrue(Buys(tinker, "tin_ingot") && Buys(tinker, "tin_ore"), "the Tinker buys tin, as she does copper and iron");
        Assert.IsTrue(Buys(folk, "silkweed") && Buys(folk, "greatwood") && Buys(folk, "bog_troll_hide"), "the Hidden Folk buy the old and deep things");
    }

    [Test]
    public void EachFinerMaterial_IsWorthMoreThanWhatItStandsFor()
    {
        // A finer make that cost less than the plain one would replace it (Grave Iron at 12 against a 15 Iron Ingot, review 2026-12-02).
        foreach (var (plain, finer) in new[] { ("rough_plank", "hardwood"), ("hardwood_planks", "greatwood"), ("iron_ingot", "graveiron"), ("plant_rope", "nykks_mane") })
        {
            Assert.Greater(Item(finer).Value, Item(plain).Value, $"{finer} over {plain}");
        }

        // Thick Hide stands in for two Cured Leather.
        Assert.Greater(Item("thick_hide").Value, Item("curedleather").Value);
    }

    [Test]
    public void ThePlanner_NamesTheLeadingBlow_OrSaysTheyAreMixed()
    {
        var two = new List<string> { "Troll", "Bog Troll" };
        var one = new List<string> { "Wolf" };
        Assert.AreEqual(StrikeKind.Blunt, RaidHarms.Leading(new[] { new RaidHarms.Blow(StrikeKind.Blunt, two), new RaidHarms.Blow(StrikeKind.Stab, one) }));
        Assert.AreEqual(StrikeKind.None, RaidHarms.Leading(new[] { new RaidHarms.Blow(StrikeKind.Blunt, one), new RaidHarms.Blow(StrikeKind.Slash, one) }), "a tie is mixed");
        Assert.AreEqual(StrikeKind.Stab, RaidHarms.Leading(new[] { new RaidHarms.Blow(StrikeKind.Stab, one) }));
        Assert.AreEqual("Blunt", RaidHarms.NameOf(StrikeKind.Blunt), "the resistance's own word");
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
