using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the Haven has open right now, for the card of what a milestone opened (Docs/BaseProgressionReview_2026-12-08.md R3): the buildings
/// that can be raised, the next tiers that can be ordered of those standing, what can be made at the stations' tiers, and the raids' tiers
/// the ward holds open. Two snapshots, one before and one after, give what is new (<see cref="NewSince"/>), whatever opened it (a rank, a
/// tier, a building, a person come home), so no milestone needs its unlocks listed by hand. Pure reading of the scene and GameSession.Here.
/// </summary>
public sealed class HavenUnlocks
{
    /// <summary>One thing newly open: what to call it, its picture (may be null), the order it is shown in (lower first), and whether
    /// the picture is a painting to crop to the frame (a raid's place) rather than an icon laid whole.</summary>
    public readonly struct Opened
    {
        public readonly string Name;
        public readonly Sprite Picture;
        public readonly int Rank;
        public readonly bool Painting;

        public Opened(string name, Sprite picture, int rank, bool painting = false)
        {
            Name = name;
            Picture = picture;
            Rank = rank;
            Painting = painting;
        }
    }

    // The order kinds are shown in: places to go and buildings to raise lead, what can be made follows.
    private const int RaidRank = 0, BuildingRank = 1, LevelRank = 2, RecipeRank = 3;

    private readonly Dictionary<string, Opened> open = new Dictionary<string, Opened>();

    /// <summary>How many things are open.</summary>
    public int Count => open.Count;

    /// <summary>What <paramref name="player"/> has open now in the Haven loaded.</summary>
    public static HavenUnlocks Take(GameObject player)
    {
        var now = new HavenUnlocks();
        PlayerCrafting crafting = player != null ? player.GetComponent<PlayerCrafting>() : null;
        if (crafting != null)
        {
            now.ReadBuildings(crafting);
            now.ReadRecipes(crafting);
        }

        now.ReadLevels();
        now.ReadRaids();
        return now;
    }

    /// <summary>Takes in everything open in <paramref name="other"/> as well (HavenMilestones keeps what was ever open).</summary>
    public void Add(HavenUnlocks other)
    {
        foreach (KeyValuePair<string, Opened> entry in other.open)
        {
            open[entry.Key] = entry.Value;
        }
    }

    /// <summary>What is open now and wasn't in <paramref name="before"/>, in showing order.</summary>
    public List<Opened> NewSince(HavenUnlocks before)
    {
        var added = new List<Opened>();
        foreach (KeyValuePair<string, Opened> entry in open)
        {
            if (before == null || !before.open.ContainsKey(entry.Key))
            {
                added.Add(entry.Value);
            }
        }

        added.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : string.CompareOrdinal(a.Name, b.Name));
        return added;
    }

    private void ReadBuildings(PlayerCrafting crafting)
    {
        foreach (BuildingDefinition building in crafting.Buildings)
        {
            if (building != null && building.ShowInBuildMenu && crafting.IsKnown(building) && BuildingUnlocks.IsOpen(building))
            {
                open["building:" + building.name] = new Opened(building.DisplayName, building.Icon, BuildingRank);
            }
        }
    }

    // The next tier of each kind standing, when what it asks for stands (its materials aside: those are the player's to bring).
    private void ReadLevels()
    {
        foreach (BuildingObject standing in BuildingObject.Active)
        {
            BuildingDefinition kind = standing.Definition;
            if (kind == null || kind.Faction != Faction.Player || !standing.TryGetComponent(out Construction construction)
                || !construction.IsStanding)
            {
                continue;
            }

            int next = construction.Level + 1;
            BuildingLevel level = next <= kind.MaxLevel ? kind.UpgradeTo(next) : null;
            if (level != null && BuildingUnlocks.IsOpen(level))
            {
                open[$"level:{kind.name}:{next}"] = new Opened($"{kind.DisplayName} {Tiers.ToRoman(next)}", kind.Icon, LevelRank);
            }
        }
    }

    // What can be made where it is made: known, at a station that stands at the tier it asks (by hand: always).
    private void ReadRecipes(PlayerCrafting crafting)
    {
        var tiers = new Dictionary<CraftingStationType, int>();
        foreach (BuildingObject standing in BuildingObject.Active)
        {
            if (standing.TryGetComponent(out CraftingStation station) && station.Usable
                && (!standing.TryGetComponent(out Construction construction) || construction.IsStanding))
            {
                tiers[station.Type] = Mathf.Max(tiers.TryGetValue(station.Type, out int had) ? had : 0, station.Tier);
            }
        }

        foreach (RecipeDefinition recipe in crafting.KnownRecipes)
        {
            if (recipe == null || recipe.OutputIcon == null)
            {
                continue;
            }

            bool made = recipe.Station == CraftingStationType.None
                || (tiers.TryGetValue(recipe.Station, out int tier) && tier >= recipe.RequiredStationTier);
            if (made)
            {
                open["recipe:" + recipe.name] = new Opened(recipe.OutputName, recipe.OutputIcon, RecipeRank);
            }
        }
    }

    // Each raid's tiers the ward holds the way open to (RaidDifficulty › Ward Level Needed); the gear asked of the player is theirs.
    private void ReadRaids()
    {
        RaidPortal portal = HomePortal.Current != null ? HomePortal.Current.GetComponent<RaidPortal>() : null;
        if (portal == null || !portal.IsRepaired)
        {
            return;
        }

        int ward = GameSession.Here.WardLevel;
        foreach (RaidDefinition raid in portal.Destinations)
        {
            if (raid == null)
            {
                continue;
            }

            foreach (RaidDifficulty difficulty in raid.Difficulties)
            {
                if (difficulty != null && ward >= difficulty.wardLevelNeeded)
                {
                    open[$"raid:{raid.name}:{difficulty.tier}"] = new Opened($"{raid.DisplayName} {Tiers.ToRoman(difficulty.tier)}",
                        raid.PlaceArtwork, RaidRank, painting: true);
                }
            }
        }
    }
}
