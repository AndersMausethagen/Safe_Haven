using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Finer makes in one row (RecipeChoices; the user's answer 20 of 2026-12-10, items-8): which recipes share a row, the order of its
/// chips and their pictures, the pick kept by book id, the make a row shows when its pick can't be made, the name it then reads, and
/// on the shipped recipes that every finer make sits with its plain recipe, no recipe is lost from the list and no two makes in a row
/// read the same.
/// </summary>
public sealed class RecipeChoicesTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object asset in created)
        {
            Object.DestroyImmediate(asset);
        }

        created.Clear();
    }

    [Test]
    public void AFinerMake_SharesItsPlainRecipesRow_PlainFirst_WithTheSwappedMaterialOnEachChip()
    {
        ItemDefinition helm = Gear("Helm");
        ItemDefinition bar = Item("Bar"), plank = Item("Plank"), hardwood = Item("Hardwood Plank"), elderwood = Item("Elderwood Plank");
        RecipeDefinition elder = Recipe("helm_elderwood", helm, CraftingStationType.Anvil, 0.4f, 1, (bar, 2), (elderwood, 1));
        RecipeDefinition stew = Recipe("stew", Item("Stew"), CraftingStationType.Campfire, 0f, 1, (plank, 1));
        RecipeDefinition plain = Recipe("helm", helm, CraftingStationType.Anvil, 0f, 1, (bar, 2), (plank, 1));
        RecipeDefinition hard = Recipe("helm_hardwood", helm, CraftingStationType.Anvil, 0.25f, 1, (bar, 2), (hardwood, 1));
        Assert.Greater(elder.FineChance, hard.FineChance, "the finer makes count as finer: the helm wears");

        List<RecipeChoices.Group> rows = RecipeChoices.Build(new[] { elder, stew, plain, hard }, true);

        Assert.AreEqual(2, rows.Count, "one row for the helm's three makes, one for the stew");
        CollectionAssert.AreEqual(new[] { plain, hard, elder }, rows[0].Variants, "the row stands where its first make stood; plain first, then by Fine chance");
        CollectionAssert.AreEqual(new Object[] { plank, hardwood, elderwood }, rows[0].Marks, "each chip shows the material that sets its make apart");
        Assert.IsTrue(rows[0].HasChoice);
        Assert.AreEqual(plain.DisplayName, rows[0].Name);
        Assert.AreSame(stew, rows[1].First);
        Assert.IsFalse(rows[1].HasChoice, "a recipe with one make has no chips");

        List<RecipeChoices.Group> apart = RecipeChoices.Build(new[] { elder, stew, plain, hard }, false);
        CollectionAssert.AreEqual(new[] { elder, stew, plain, hard }, apart.ConvertAll(row => row.First), "with the chips off every make has its own row, in order");
        Assert.IsFalse(apart.Exists(row => row.HasChoice));
    }

    [Test]
    public void OnlyFinerMakes_Join_ARecipeAtAnotherStation_OrForAnotherCount_OrWithoutAFinerMake_KeepsItsOwnRow()
    {
        ItemDefinition helm = Gear("Helm");
        ItemDefinition leather = Item("Cured Leather");
        ItemDefinition hide = Item("Hide"), thickHide = Item("Thick Hide"), plank = Item("Plank"), hardwood = Item("Hardwood Plank");
        RecipeDefinition fromHide = Recipe("leather", leather, CraftingStationType.Loom, 0f, 1, (hide, 2));
        RecipeDefinition fromThickHide = Recipe("leather_thick", leather, CraftingStationType.Loom, 0f, 1, (thickHide, 1));
        RecipeDefinition plain = Recipe("helm", helm, CraftingStationType.Anvil, 0f, 1, (plank, 1));
        RecipeDefinition hard = Recipe("helm_hardwood", helm, CraftingStationType.Anvil, 0.25f, 1, (hardwood, 1));
        RecipeDefinition elsewhere = Recipe("helm_workshop", helm, CraftingStationType.Workbench, 0f, 1, (plank, 1));
        RecipeDefinition pair = Recipe("helm_pair", helm, CraftingStationType.Anvil, 0f, 2, (plank, 2));

        List<RecipeChoices.Group> rows = RecipeChoices.Build(new[] { fromHide, fromThickHide, plain, hard, elsewhere, pair }, true);

        Assert.AreEqual(5, rows.Count);
        int merged = 0;
        foreach (RecipeChoices.Group row in rows)
        {
            if (row.HasChoice)
            {
                merged++;
                CollectionAssert.AreEqual(new[] { plain, hard }, row.Variants);
            }
        }

        Assert.AreEqual(1, merged, "only the helm's finer make joined a row");
    }

    [Test]
    public void APick_IsFoundByItsBookId_AModulesThriftierCopyToo_AndAnUnknownPickShowsThePlainMake()
    {
        ItemDefinition helm = Gear("Helm");
        ItemDefinition plank = Item("Plank"), hardwood = Item("Hardwood Plank");
        RecipeDefinition plain = Recipe("helm", helm, CraftingStationType.Anvil, 0f, 1, (plank, 2));
        RecipeDefinition hard = Recipe("helm_hardwood", helm, CraftingStationType.Anvil, 0.25f, 1, (hardwood, 2));
        RecipeChoices.Group row = RecipeChoices.Build(new[] { plain, hard }, true)[0];

        Assert.AreSame(hard, RecipeChoices.Pick(row, hard.BookId));
        Assert.AreSame(plain, RecipeChoices.Pick(row, "a recipe no longer known"));
        Assert.AreSame(plain, RecipeChoices.Pick(row, null));

        // A module fitted swaps each make for its thriftier copy (RecipeVariants): a pick made before still finds its make.
        BuildingModuleDefinition module = Create<BuildingModuleDefinition>("Frame Saw");
        RecipeDefinition plainCopy = Create<RecipeDefinition>("helm copy");
        RecipeDefinition hardCopy = Create<RecipeDefinition>("helm_hardwood copy");
        RecipeDefinition.MakeThriftierCopy(plainCopy, plain, module);
        RecipeDefinition.MakeThriftierCopy(hardCopy, hard, module);
        RecipeChoices.Group copies = RecipeChoices.Build(new[] { hardCopy, plainCopy }, true)[0];
        Assert.AreEqual(row.Key, copies.Key, "the copies' row is kept under the same key");
        Assert.AreSame(hardCopy, RecipeChoices.Pick(copies, hard.BookId));
    }

    [Test]
    public void ARowShowsItsPick_WhileItCanBeMade_ElseAMakeThatCan_PlainFirst()
    {
        ItemDefinition helm = Gear("Helm");
        ItemDefinition plank = Item("Plank"), hardwood = Item("Hardwood Plank"), elderwood = Item("Elderwood Plank");
        RecipeDefinition plain = Recipe("helm", helm, CraftingStationType.Anvil, 0f, 1, (plank, 2));
        RecipeDefinition hard = Recipe("helm_hardwood", helm, CraftingStationType.Anvil, 0.25f, 1, (hardwood, 2));
        RecipeDefinition elder = Recipe("helm_elderwood", helm, CraftingStationType.Anvil, 0.4f, 1, (elderwood, 2));
        RecipeChoices.Group row = RecipeChoices.Build(new[] { plain, hard, elder }, true)[0];

        // Hardwood was picked once (picks outlive a game), its planks are gone, and the plain helm can be made: the row must not
        // read "Missing Hardwood Plank" in grey while the player holds all the plain one needs.
        Assert.AreSame(plain, RecipeChoices.Shown(row, hard.BookId, Only(plain)), "a pick that can't be made gives way to a make that can");
        Assert.AreSame(hard, RecipeChoices.Shown(row, hard.BookId, Only(plain, hard)), "the pick shows while it can be made");
        Assert.AreSame(plain, RecipeChoices.Shown(row, elder.BookId, Only(plain, hard)), "the plain make first among those that can");
        Assert.AreSame(hard, RecipeChoices.Shown(row, elder.BookId, Only(hard)), "then the least finer make that can");
        Assert.AreSame(elder, RecipeChoices.Shown(row, null, Only(elder)), "the plain make unpicked gives way too");
        Assert.AreSame(hard, RecipeChoices.Shown(row, hard.BookId, Only()), "nothing can be made: the pick, to show what it lacks");
        Assert.AreSame(hard, RecipeChoices.Shown(row, hard.BookId, null), "nothing tested (planning elsewhere): the pick");
    }

    [Test]
    public void ARowReadsTheMakeItShows_SoAQuickMakeNeverSpendsAFinerMaterialUnderThePlainName()
    {
        ItemDefinition helm = Gear("Helm");
        ItemDefinition plank = Item("Plank"), hardwood = Item("Hardwood Plank");
        RecipeDefinition plain = Recipe("helm", helm, CraftingStationType.Anvil, 0f, 1, (plank, 2));
        RecipeDefinition hard = Recipe("helm_hardwood", helm, CraftingStationType.Anvil, 0.25f, 1, (hardwood, 2));
        RecipeChoices.Group row = RecipeChoices.Build(new[] { plain, hard }, true)[0];

        Assert.AreEqual(row.Name, RecipeChoices.RowName(row, plain), "the plain make reads the row's name");
        string unnamed = RecipeChoices.RowName(row, hard);
        Assert.AreNotEqual(RecipeChoices.RowName(row, plain), unnamed, "a finer make without a name of its own still reads apart from the plain one");
        StringAssert.Contains(hardwood.DisplayName, unnamed, "by its chip's material");

        var data = new SerializedObject(hard);
        data.FindProperty("displayName").stringValue = "Helm (Hardwood)";
        data.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreEqual(hard.DisplayName, RecipeChoices.RowName(row, hard), "a finer make reads its own name");
        Assert.AreEqual(plain.DisplayName, RecipeChoices.RowName(RecipeChoices.Build(new[] { plain }, true)[0], plain), "a lone recipe reads its own name");
    }

    [Test]
    public void ThePicks_ReadBackAsWritten_AndWhatCantBeReadIsLeftOut()
    {
        var picks = new Dictionary<string, string> { { "helm@Anvilx1", "helm_hardwood" }, { "bow@Lodgex1", "bow_nykksmane" } };

        Dictionary<string, string> read = RecipeChoices.ReadPicks(RecipeChoices.WritePicks(picks));

        CollectionAssert.AreEquivalent(picks, read);
        Dictionary<string, string> rough = RecipeChoices.ReadPicks("nothing|=no key|no value=|sword@Anvilx1=sword_elderwood|");
        Assert.AreEqual(1, rough.Count);
        Assert.AreEqual("sword_elderwood", rough["sword@Anvilx1"]);
        Assert.AreEqual(0, RecipeChoices.ReadPicks(null).Count);
    }

    [Test]
    public void EveryShippedFinerMake_SharesARowWithItsPlainRecipe_AndNoRecipeIsLostFromTheList()
    {
        var recipes = new List<RecipeDefinition>();
        foreach (string guid in AssetDatabase.FindAssets("t:RecipeDefinition", new[] { "Assets/_Project/Data" }))
        {
            var recipe = AssetDatabase.LoadAssetAtPath<RecipeDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (recipe != null)
            {
                recipes.Add(recipe);
            }
        }

        List<RecipeChoices.Group> rows = RecipeChoices.Build(recipes, true);

        // Every recipe is in exactly one row: nothing is left out of the list or shown twice.
        var listed = new HashSet<RecipeDefinition>();
        int variants = 0;
        foreach (RecipeChoices.Group row in rows)
        {
            foreach (RecipeDefinition variant in row.Variants)
            {
                variants++;
                Assert.IsTrue(listed.Add(variant), $"{variant.name} is in two rows");
            }
        }

        Assert.AreEqual(recipes.Count, variants);
        CollectionAssert.AreEquivalent(recipes, listed);

        // A finer make with a plain recipe for the same item at the same station shares its row, after it.
        int finer = 0;
        foreach (RecipeDefinition recipe in recipes)
        {
            if (recipe.FineChance <= 0f)
            {
                continue;
            }

            RecipeDefinition plainOne = recipes.Find(other => other.FineChance <= 0f && RecipeChoices.KeyOf(other) == RecipeChoices.KeyOf(recipe));
            if (plainOne == null)
            {
                continue;
            }

            finer++;
            RecipeChoices.Group row = rows.Find(candidate => candidate.Contains(recipe));
            Assert.IsTrue(row.Contains(plainOne), $"{recipe.name} shares {plainOne.name}'s row");
            Assert.LessOrEqual(row.First.FineChance, 0f, $"{row.Name}'s row starts with a plain make");
        }

        Assert.Greater(finer, 0, "the shipped finer makes were checked");
        Assert.Less(rows.Count, recipes.Count, "the list is shorter by the finer makes");

        // The chips tell the makes apart: each shows a material its make uses, and no two in a row show the same one. The row's name
        // does too: no two makes in a row read the same, so a quick-make from the row says which material it spends.
        int chipRows = 0;
        int named = 0;
        foreach (RecipeChoices.Group row in rows)
        {
            if (!row.HasChoice)
            {
                continue;
            }

            chipRows++;
            var pictures = new HashSet<Object>();
            var names = new HashSet<string>();
            for (int i = 0; i < row.Variants.Count; i++)
            {
                Object mark = row.Marks[i];
                Assert.IsTrue(pictures.Add(mark), $"{row.Name}: two chips show {mark}");
                Assert.IsTrue(Uses(row.Variants[i], mark), $"{row.Variants[i].name}'s chip shows {mark}, which it doesn't use");
                string name = RecipeChoices.RowName(row, row.Variants[i]);
                Assert.IsTrue(names.Add(name), $"{row.Name}: two makes read \"{name}\"");
                named++;
            }
        }

        Assert.Greater(chipRows, 0);
        Assert.Greater(named, chipRows, "every make of every chip row was named");
    }

    // What the player could make now: only these.
    private static System.Predicate<RecipeDefinition> Only(params RecipeDefinition[] makeable)
    {
        var can = new List<RecipeDefinition>(makeable);
        return can.Contains;
    }

    private static bool Uses(RecipeDefinition recipe, Object material)
    {
        foreach (ItemAmount cost in recipe.ItemCost)
        {
            if (cost.Item != null && cost.Item == material)
            {
                return true;
            }
        }

        foreach (ResourceAmount cost in recipe.ResourceCost)
        {
            if (cost.Resource != null && cost.Resource == material)
            {
                return true;
            }
        }

        return false;
    }

    private ItemDefinition Item(string name)
    {
        ItemDefinition item = Create<ItemDefinition>(name);
        var data = new SerializedObject(item);
        data.FindProperty("category").intValue = (int)ItemCategory.Material;
        data.ApplyModifiedPropertiesWithoutUndo();
        return item;
    }

    // Gear that wears (armour), so a finer make's Fine chance counts.
    private ItemDefinition Gear(string name)
    {
        ItemDefinition item = Create<ItemDefinition>(name);
        var data = new SerializedObject(item);
        data.FindProperty("category").intValue = (int)ItemCategory.Equipment;
        data.FindProperty("armorSlot").intValue = (int)ArmorSlot.Head;
        data.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsTrue(item.HasDurability);
        return item;
    }

    private RecipeDefinition Recipe(string id, ItemDefinition output, CraftingStationType station, float fineChance, int amount,
        params (ItemDefinition item, int amount)[] costs)
    {
        RecipeDefinition recipe = Create<RecipeDefinition>(id);
        var data = new SerializedObject(recipe);
        data.FindProperty("id").stringValue = id;
        data.FindProperty("output").objectReferenceValue = output;
        data.FindProperty("station").intValue = (int)station;
        data.FindProperty("fineChance").floatValue = fineChance;
        data.FindProperty("outputAmount").intValue = amount;
        SerializedProperty list = data.FindProperty("itemCost");
        list.arraySize = costs.Length;
        for (int i = 0; i < costs.Length; i++)
        {
            SerializedProperty cost = list.GetArrayElementAtIndex(i);
            cost.FindPropertyRelative("item").objectReferenceValue = costs[i].item;
            cost.FindPropertyRelative("amount").intValue = costs[i].amount;
        }

        data.ApplyModifiedPropertiesWithoutUndo();
        return recipe;
    }

    private T Create<T>(string name) where T : ScriptableObject
    {
        var asset = ScriptableObject.CreateInstance<T>();
        asset.name = name;
        created.Add(asset);
        return asset;
    }
}
