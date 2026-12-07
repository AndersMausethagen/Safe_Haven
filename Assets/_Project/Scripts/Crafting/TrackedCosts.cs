using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// What the player is gathering for (UI gap F1, the UI review of 2026-12-07; Valheim and WoW track a recipe's materials): the recipes
/// tracked in the journal (JournalRecord.Tracked) and, for each, what it costs against what is had: carried and in the stash, on a raid
/// as at home, since what a raid is for is bringing the rest home. Read by the quest list and the recipe browser's Track button.
/// </summary>
public static class TrackedCosts
{
    /// <summary>The tracked recipes the player knows, newest last.</summary>
    public static List<RecipeDefinition> Recipes(GameObject player)
    {
        var found = new List<RecipeDefinition>();
        PlayerCrafting crafting = player != null ? player.GetComponent<PlayerCrafting>() : null;
        if (crafting == null || GameSession.Progress == null)
        {
            return found;
        }

        foreach (string id in GameSession.Progress.Journal.Tracked)
        {
            foreach (RecipeDefinition recipe in crafting.Recipes)
            {
                if (recipe != null && recipe.Id == id)
                {
                    found.Add(recipe);
                    break;
                }
            }
        }

        return found;
    }

    public static bool IsTracked(RecipeDefinition recipe) =>
        recipe != null && GameSession.Progress != null && GameSession.Progress.Journal.IsTracked(recipe.Id);

    public static void Track(RecipeDefinition recipe, bool on)
    {
        if (recipe != null && GameSession.Progress != null)
        {
            GameSession.Progress.Journal.Track(recipe.Id, on);
            Changed?.Invoke();
        }
    }

    /// <summary>Raised when something is tracked or let go (the quest list writes itself again).</summary>
    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Changed = null;

    /// <summary>What counts as had: carried and in the stash (on a raid too).</summary>
    public static MaterialPool Pool(GameObject player)
    {
        ResourceInventory resources = player != null ? player.GetComponent<ResourceInventory>() : null;
        ItemInventory items = player != null ? player.GetComponent<ItemInventory>() : null;
        return new MaterialPool(resources != null ? resources.Storage : null, items != null ? items.Container : null,
            GameSession.Stash != null ? GameSession.Stash.Resources : null, GameSession.Stash != null ? GameSession.Stash.Items : null);
    }

    /// <summary>
    /// The costs as one line of "name had/needed", each had in full in the good colour and the rest in the warning colour, those still
    /// short first; <paramref name="ready"/> when nothing is short.
    /// </summary>
    public static string CostLine(RecipeDefinition recipe, MaterialPool pool, out bool ready)
    {
        ready = true;
        UIStyle style = UIStyle.Current;
        var shortParts = new List<string>();
        var metParts = new List<string>();
        foreach (ResourceAmount cost in recipe.ResourceCost)
        {
            if (cost.Resource != null)
            {
                Add(cost.Resource.DisplayName, pool.Have(cost.Resource), cost.Amount, style, shortParts, metParts, ref ready);
            }
        }

        foreach (ItemAmount cost in recipe.ItemCost)
        {
            if (cost.Item != null)
            {
                Add(cost.Item.DisplayName, pool.Have(cost.Item), cost.Amount, style, shortParts, metParts, ref ready);
            }
        }

        shortParts.AddRange(metParts);
        return string.Join("  ·  ", shortParts);
    }

    private static void Add(string name, int have, int need, UIStyle style, List<string> shortParts, List<string> metParts, ref bool ready)
    {
        bool met = have >= need;
        ready &= met;
        string part = $"{name} <color={(met ? style.GoodHex : style.WarningHex)}>{Mathf.Min(have, 999)}/{need}</color>";
        (met ? metParts : shortParts).Add(part);
    }

    /// <summary>One material the tracked recipes call for: how many in all, and for what.</summary>
    public readonly struct Want
    {
        public Want(int need, string forWhat)
        {
            Need = need;
            For = forWhat;
        }

        public int Need { get; }
        public string For { get; }
    }

    /// <summary>
    /// What the tracked recipes call for, per material (an ItemDefinition or ResourceDefinition): the amounts added up over them and
    /// their names (the Stores flag these: Valheim's pinned recipe, WoW's tracked reagents).
    /// </summary>
    public static Dictionary<Object, Want> Wanted(IEnumerable<RecipeDefinition> recipes)
    {
        var targets = new List<WantedAtHome.Target>();
        foreach (RecipeDefinition recipe in recipes)
        {
            if (recipe != null)
            {
                var target = new WantedAtHome.Target { Name = recipe.DisplayName };
                target.Items.AddRange(recipe.ItemCost);
                target.Resources.AddRange(recipe.ResourceCost);
                targets.Add(target);
            }
        }

        return Wanted(targets);
    }

    /// <summary>The same for anything gathered for (WantedAtHome.Targets: the portal's next tier, tracked building levels, plans and
    /// tracked recipes), per material, added up over them, with their names.</summary>
    public static Dictionary<Object, Want> Wanted(IEnumerable<WantedAtHome.Target> targets)
    {
        var wanted = new Dictionary<Object, Want>();
        foreach (WantedAtHome.Target target in targets)
        {
            foreach (ResourceAmount cost in target.Resources)
            {
                AddWant(wanted, cost.Resource, cost.Amount, target.Name);
            }

            foreach (ItemAmount cost in target.Items)
            {
                AddWant(wanted, cost.Item, cost.Amount, target.Name);
            }
        }

        return wanted;
    }

    private static void AddWant(Dictionary<Object, Want> wanted, Object material, int amount, string forWhat)
    {
        if (material == null || amount <= 0)
        {
            return;
        }

        wanted[material] = wanted.TryGetValue(material, out Want had)
            ? new Want(had.Need + amount, System.Array.IndexOf(had.For.Split(new[] { ", " }, System.StringSplitOptions.None), forWhat) >= 0 ? had.For : had.For + ", " + forWhat)
            : new Want(amount, forWhat);
    }

    /// <summary>The quest list's section: each tracked recipe's name and its cost line ("ready" once everything is had).</summary>
    public static string TrackerSection(GameObject player)
    {
        List<RecipeDefinition> recipes = Recipes(player);
        if (recipes.Count == 0)
        {
            return "";
        }

        UIStyle style = UIStyle.Current;
        MaterialPool pool = Pool(player);
        var text = new StringBuilder();
        foreach (RecipeDefinition recipe in recipes)
        {
            string costs = CostLine(recipe, pool, out bool ready);
            text.Append(text.Length > 0 ? "\n\n" : "")
                .Append($"<b><color={style.AccentHex}>{recipe.DisplayName}</color></b>  <size=75%><color={style.MutedHex}>gathering</color></size>")
                .Append(ready ? $"\n<color={style.GoodHex}>• Everything is had: craft it</color>" : $"\n• {costs}");
        }

        return text.ToString();
    }
}
