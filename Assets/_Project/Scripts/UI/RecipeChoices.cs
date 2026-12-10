using System;
using System.Collections.Generic;
using System.Text;
using Object = UnityEngine.Object;

/// <summary>
/// Finer makes in one row (items-8 of Docs/GameplaySystemsAnalysis_2026-12-10.md, the user's answer 20, "recipe chips"). A finer
/// make (RecipeDefinition.FineChance, Docs/WoodEconomy_2026-11-30.md) is a recipe asset of its own beside the plain one, the same
/// piece with Hardwood, Elderwood, Grave Iron, Thick Hide or Nykk's Mane for one material, so the lists showed "Bronze Sword" and
/// "Bronze Sword (Hardwood)": 27 extra rows. The browser now shows recipes that make the same thing at the same station as one
/// row when one of them is a finer make, with a chip per make: the picture of the material that sets it apart.
/// <para>
/// Only the list changes. Every recipe asset, its id, saves, worker orders and the queue's finer-wood chances stay as they were,
/// and every make can still be picked and made. Recipes that share an item for other reasons (Cured Leather from hide or thick
/// hide, a module's pair) keep their own rows. Gameplay › Recipe Material Chips off lists every make on its own row again.
/// Pure, for tests; RecipeBrowser keeps the last pick (PlayerPrefs, like its favourites).
/// </para>
/// </summary>
public static class RecipeChoices
{
    /// <summary>The makes one row stands for, the plain make first; a row with one make has no chips.</summary>
    public sealed class Group
    {
        private readonly List<RecipeDefinition> variants = new List<RecipeDefinition>();
        private readonly List<Object> marks = new List<Object>();

        internal Group(string key, RecipeDefinition first)
        {
            Key = key;
            variants.Add(first);
        }

        /// <summary>What the row's last pick is kept under: the item made, the station and how many (KeyOf).</summary>
        public string Key { get; }

        /// <summary>The makes, the plain one first and the finer ones after it, least Fine chance first.</summary>
        public IReadOnlyList<RecipeDefinition> Variants => variants;

        /// <summary>For each make in <see cref="Variants"/>, the material that sets it apart (its chip's picture).</summary>
        public IReadOnlyList<Object> Marks => marks;

        /// <summary>True when the row has more than one make to pick from.</summary>
        public bool HasChoice => variants.Count > 1;

        /// <summary>The plain make, or the first when every make the player knows is a finer one.</summary>
        public RecipeDefinition First => variants[0];

        /// <summary>What the row is called: the plain make's name, or the item's when only finer makes are known.</summary>
        public string Name => !HasChoice || First.FineChance <= 0f ? First.DisplayName : First.OutputName;

        public bool Contains(RecipeDefinition recipe) => recipe != null && variants.Contains(recipe);

        /// <summary>True when any make passes <paramref name="test"/>.</summary>
        public bool Any(Predicate<RecipeDefinition> test)
        {
            foreach (RecipeDefinition variant in variants)
            {
                if (test(variant))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The make <paramref name="bookId"/> names (RecipeDefinition.BookId, so a module's thriftier copy is found by its
        /// recipe's id), or null.</summary>
        public RecipeDefinition Find(string bookId)
        {
            if (string.IsNullOrEmpty(bookId))
            {
                return null;
            }

            foreach (RecipeDefinition variant in variants)
            {
                if (variant.BookId == bookId)
                {
                    return variant;
                }
            }

            return null;
        }

        internal void Add(RecipeDefinition recipe) => variants.Add(recipe);

        // Plain first, then by Fine chance, each kept in the list's order (an insertion sort: stable, and a row has two or three).
        internal void Finish()
        {
            for (int i = 1; i < variants.Count; i++)
            {
                RecipeDefinition moving = variants[i];
                int j = i - 1;
                while (j >= 0 && variants[j].FineChance > moving.FineChance)
                {
                    variants[j + 1] = variants[j];
                    j--;
                }

                variants[j + 1] = moving;
            }

            marks.Clear();
            foreach (RecipeDefinition variant in variants)
            {
                marks.Add(MarkOf(variant, variants));
            }
        }
    }

    /// <summary>The key of what <paramref name="recipe"/> makes: the item, the station and how many. Null for a resource
    /// (no finer makes) or no recipe.</summary>
    public static string KeyOf(RecipeDefinition recipe) =>
        recipe == null || recipe.Output == null ? null : $"{recipe.Output.Id}@{recipe.Station}x{recipe.OutputAmount}";

    /// <summary>
    /// The rows for <paramref name="recipes"/>, in their order (a row stands where its first make stood). With
    /// <paramref name="merge"/>, the makes of an item that has a finer make share one row; without it every recipe has its own,
    /// as the lists were before.
    /// </summary>
    public static List<Group> Build(IEnumerable<RecipeDefinition> recipes, bool merge)
    {
        var groups = new List<Group>();
        if (recipes == null)
        {
            return groups;
        }

        var listed = new List<RecipeDefinition>();
        HashSet<string> finer = merge ? new HashSet<string>(StringComparer.Ordinal) : null;
        foreach (RecipeDefinition recipe in recipes)
        {
            if (recipe == null)
            {
                continue;
            }

            listed.Add(recipe);
            string key = merge && recipe.FineChance > 0f ? KeyOf(recipe) : null;
            if (key != null)
            {
                finer.Add(key);
            }
        }

        var byKey = new Dictionary<string, Group>(StringComparer.Ordinal);
        foreach (RecipeDefinition recipe in listed)
        {
            string key = merge ? KeyOf(recipe) : null;
            if (key != null && finer.Contains(key))
            {
                if (byKey.TryGetValue(key, out Group joined))
                {
                    joined.Add(recipe);
                    continue;
                }

                var group = new Group(key, recipe);
                byKey.Add(key, group);
                groups.Add(group);
                continue;
            }

            groups.Add(new Group(KeyOf(recipe) ?? recipe.BookId, recipe));
        }

        foreach (Group group in groups)
        {
            group.Finish();
        }

        return groups;
    }

    /// <summary>The make a row shows: the one <paramref name="remembered"/> names (a BookId), else the plain one.</summary>
    public static RecipeDefinition Pick(Group group, string remembered)
    {
        if (group == null)
        {
            return null;
        }

        RecipeDefinition found = group.Find(remembered);
        return found != null ? found : group.First;
    }

    /// <summary>
    /// The make a row shows while another row is looked at: the remembered pick (else the plain make) while it can be made or no
    /// make in the row can; else the first make that can be, plain first. What can be made stands out whatever the Can Make filter,
    /// and the pick stays remembered for when it can be made again. With <paramref name="canMake"/> null, the pick.
    /// </summary>
    public static RecipeDefinition Shown(Group group, string remembered, Predicate<RecipeDefinition> canMake)
    {
        RecipeDefinition pick = Pick(group, remembered);
        if (pick == null || canMake == null || canMake(pick))
        {
            return pick;
        }

        foreach (RecipeDefinition variant in group.Variants)
        {
            if (canMake(variant))
            {
                return variant;
            }
        }

        return pick;
    }

    /// <summary>
    /// The name a row reads with <paramref name="shown"/> on it: the make's own ("Bronze Sword (Hardwood)"), so a quick-make from the
    /// row never spends a finer material under the plain name. A finer make without a name of its own gets its chip's material after
    /// the item's ("Bronze Sword (Hardwood Plank)"), so no two makes in a row read the same.
    /// </summary>
    public static string RowName(Group group, RecipeDefinition shown)
    {
        if (shown == null)
        {
            return group != null ? group.Name : "";
        }

        string name = shown.DisplayName;
        if (group == null || shown.FineChance <= 0f || name != shown.OutputName)
        {
            return name;
        }

        for (int i = 0; i < group.Variants.Count; i++)
        {
            if (group.Variants[i] == shown && group.Marks[i] is IStackDefinition material && group.Marks[i] != shown.OutputDefinition)
            {
                return $"{name} ({material.DisplayName})";
            }
        }

        return name;
    }

    /// <summary>
    /// The material that tells <paramref name="variant"/> apart from the other makes in <paramref name="variants"/>: for a finer make
    /// the first material the plain make doesn't use (Hardwood Plank), for the plain make the first of its own that another make
    /// swaps out (Fine Plank). The item made when nothing differs.
    /// </summary>
    public static Object MarkOf(RecipeDefinition variant, IReadOnlyList<RecipeDefinition> variants)
    {
        if (variant == null)
        {
            return null;
        }

        RecipeDefinition plain = variants != null && variants.Count > 0 ? variants[0] : variant;
        foreach (Object material in Materials(variant))
        {
            bool sets = false;
            if (variant != plain)
            {
                sets = !Uses(plain, material);
            }
            else
            {
                foreach (RecipeDefinition other in variants)
                {
                    sets |= other != variant && !Uses(other, material);
                }
            }

            if (sets)
            {
                return material;
            }
        }

        return variant.OutputDefinition;
    }

    private static IEnumerable<Object> Materials(RecipeDefinition recipe)
    {
        foreach (ItemAmount cost in recipe.ItemCost)
        {
            if (cost.Item != null)
            {
                yield return cost.Item;
            }
        }

        foreach (ResourceAmount cost in recipe.ResourceCost)
        {
            if (cost.Resource != null)
            {
                yield return cost.Resource;
            }
        }
    }

    private static bool Uses(RecipeDefinition recipe, Object material)
    {
        foreach (Object used in Materials(recipe))
        {
            if (used == material)
            {
                return true;
            }
        }

        return false;
    }

    // ----- The last picks, as kept in PlayerPrefs: "key=bookId|key=bookId" -----

    /// <summary>The picks in <paramref name="saved"/>; entries it can't read are left out.</summary>
    public static Dictionary<string, string> ReadPicks(string saved)
    {
        var picks = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(saved))
        {
            return picks;
        }

        foreach (string entry in saved.Split('|'))
        {
            int at = entry.IndexOf('=');
            if (at > 0 && at < entry.Length - 1)
            {
                picks[entry.Substring(0, at)] = entry.Substring(at + 1);
            }
        }

        return picks;
    }

    /// <summary>The picks as <see cref="ReadPicks"/> reads them, in key order.</summary>
    public static string WritePicks(IReadOnlyDictionary<string, string> picks)
    {
        if (picks == null || picks.Count == 0)
        {
            return "";
        }

        var keys = new List<string>(picks.Keys);
        keys.Sort(StringComparer.Ordinal);
        var text = new StringBuilder();
        foreach (string key in keys)
        {
            string value = picks[key];
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(value) || key.IndexOf('|') >= 0 || key.IndexOf('=') >= 0 || value.IndexOf('|') >= 0)
            {
                continue;
            }

            if (text.Length > 0)
            {
                text.Append('|');
            }

            text.Append(key).Append('=').Append(value);
        }

        return text.ToString();
    }
}
