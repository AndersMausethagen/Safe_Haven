using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bakes the Haven's atlas (its regions, stones and places) for a world whose map makes the Haven's outer ring anew (the map plan's step 5):
/// today's atlas where the ground is kept, the map's parts of the Haven past it. Every region keeps its name, and every place its id, name
/// and kind, so a save's lit stones and found places hold; only where they stand changes. The ring's new places are added with ids of their
/// own. The rest of the world is no region yet: it stays off the Haven's atlas.
/// </summary>
public static class HavenWorldAtlas
{
    private const int SmoothPasses = 3;
    // Metres round a moved place, past its own, that stay in the region it always was in: what is held there is counted by region.
    private const float OwnGround = 14f;

    // A kind that stands in the ring besides today's: a name of its own for each, in order round the compass from the north. When they run
    // out, the land's name goes before the kind's.
    private static readonly Dictionary<string, string[]> Names = new Dictionary<string, string[]>
    {
        ["Empty Seter"] = new[] { "Empty Seter", "Snowbound Seter" },
        ["Shepherd's Fold"] = new[] { "High Fold", "Wether Fold" },
        ["Woodland Camp"] = new[] { "Birchbark Camp", "Tar Burner's Camp", "Fowler's Camp" },
        ["Burnt Farmstead"] = new[] { "Ash Croft", "Cinder Croft" },
        ["Old Barrow"] = new[] { "Thistle Barrow", "Sunken Barrow" },
        ["Lookout Cairn"] = new[] { "Pine Cairn", "Storm Cairn", "Widow's Cairn" },
        ["Ruined Watchtower"] = new[] { "Leaning Tower", "Crow Tower" },
        ["Elder Cedar"] = new[] { "Crow's Cedar", "Widow Cedar" },
        ["Old Quarry"] = new[] { "Cold Quarry", "Split Quarry" },
        ["Wayfarer's Stones"] = new[] { "Drover's Stones", "Mourner's Stones" },
        ["Standing Stones"] = new[] { "Leaning Stones", "Silent Stones" },
        ["Wolf Den"] = new[] { "Old Den", "Split Den" },
    };

    internal const string NewPlaceId = "haven.ring.";

    /// <summary>Bakes into <paramref name="into"/> (which may be a fresh one, never <paramref name="today"/>); a report.</summary>
    public static string Bake(HavenWorldMap map, WorldAtlas today, WorldAtlas into)
    {
        if (into == today)
        {
            throw new System.ArgumentException("Today's atlas is read for the new one, so it can't be written over.");
        }

        int size = today.GridSize;
        Rect area = today.Area;
        List<WorldAtlas.Region> was = today.Regions.ToList();
        var grid = new byte[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(area.xMin + (x + 0.5f) / size * area.width, area.yMin + (y + 0.5f) / size * area.height);
                byte own = today.RegionAtCell(x, y);
                int land = map.KeepsHaven(point) ? -1 : map.LandOf(point);
                int part = map.OfTheHaven(land) ? was.FindIndex(region => region.name == map.LandName(land)) : -1;
                grid[y * size + x] = part >= 0 ? (byte)part : own;
            }
        }

        for (int pass = 0; pass < SmoothPasses; pass++)
        {
            grid = Smoothed(grid, size);
        }

        foreach (KeyValuePair<HavenWorldPlan.Poi, WorldAtlas.Place> pair in map.Todays)
        {
            WorldAtlas.Region own = today.RegionAt(new Vector3(pair.Value.at.x, 0f, pair.Value.at.y));
            byte region = (byte)was.IndexOf(own);
            float reach = pair.Value.radius + OwnGround;
            for (int i = 0; own != null && i < grid.Length; i++)
            {
                var point = new Vector2(area.xMin + (i % size + 0.5f) / size * area.width, area.yMin + (i / size + 0.5f) / size * area.height);
                if ((point - pair.Key.At).sqrMagnitude < reach * reach && !map.KeepsHaven(point))
                {
                    grid[i] = region;
                }
            }
        }

        var regions = new List<WorldAtlas.Region>();
        for (int i = 0; i < was.Count; i++)
        {
            int region = i, cells = grid.Count(cell => cell == region);
            int stone = map.Stones.FindIndex(each => map.OfTheHaven(each.land) && map.LandName(each.land) == was[region].name);
            regions.Add(new WorldAtlas.Region
            {
                name = was[i].name, share = cells / (float)grid.Length, label = cells > 0 ? Middle(grid, size, i, area) : was[i].label,
                stoneAt = stone >= 0 ? map.Stones[stone].at : was[i].stoneAt,
            });
        }

        Dictionary<string, HavenWorldPlan.Poi> moved = map.Todays.ToDictionary(pair => pair.Value.id, pair => pair.Key);
        WorldAtlas.Place Again(WorldAtlas.Place place) => new WorldAtlas.Place
        {
            id = place.id, name = place.name, kind = place.kind, at = moved.TryGetValue(place.id, out HavenWorldPlan.Poi now) ? now.At : place.at,
            radius = place.radius, clearing = place.clearing, region = place.region,
        };
        List<WorldAtlas.Place> baked = today.Baked.Select(Again).ToList();
        List<WorldAtlas.Place> added = NewPlaces(map, baked.Concat(today.Authored).Select(place => place.name));
        baked.AddRange(added);
        into.Set(area, size, grid, regions, baked);
        into.SetAuthored(today.Authored.Select(Again).ToList());
        EditorUtility.SetDirty(into);
        return $"atlas: {regions.Count} regions, {into.Places.Count} places ({moved.Count} moved, {added.Count} new: {string.Join(", ", added.Select(place => place.name))})";
    }

    // The places the map adds in the ring, numbered by kind in order round the compass, each with a name no other place has.
    private static List<WorldAtlas.Place> NewPlaces(HavenWorldMap map, IEnumerable<string> taken)
    {
        var names = new HashSet<string>(taken);
        var places = new List<WorldAtlas.Place>();
        foreach (IGrouping<string, HavenWorldPlan.Poi> kind in map.Places
                     .Where(place => map.OnHavenTile(place.At) && !map.KeepsHaven(place.At) && !map.Todays.ContainsKey(place)).GroupBy(place => place.Rule.name))
        {
            int n = 0;
            foreach (HavenWorldPlan.Poi place in kind.OrderBy(each => HavenWorldPlan.BearingOf(each.At)))
            {
                string land = map.LandName(map.LandOf(place.At));
                string name = Names.TryGetValue(kind.Key, out string[] own) && n < own.Length ? own[n] : kind.Key;
                if (!names.Add(name))
                {
                    name = $"{land} {kind.Key}";
                    for (int more = 2; !names.Add(name); more++)
                    {
                        name = $"{land} {kind.Key} {more}";
                    }
                }

                places.Add(new WorldAtlas.Place
                {
                    id = $"{NewPlaceId}{Regex.Replace(kind.Key.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_')}.{n++}", name = name, kind = kind.Key, at = place.At,
                    radius = Mathf.Max(18f, place.Rule.clearing + 10f),
                });
            }
        }

        return places;
    }

    // Each cell takes the region most of its 5x5 neighbours have: borders follow the land, not its noise.
    private static byte[] Smoothed(byte[] grid, int size)
    {
        var smoothed = new byte[grid.Length];
        System.Threading.Tasks.Parallel.For(0, size, () => new int[256], (y, _, counts) =>
        {
            for (int x = 0; x < size; x++)
            {
                System.Array.Clear(counts, 0, counts.Length);
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        counts[grid[Mathf.Clamp(y + dy, 0, size - 1) * size + Mathf.Clamp(x + dx, 0, size - 1)]]++;
                    }
                }

                byte best = grid[y * size + x];
                for (int i = 0; i < 256; i++)
                {
                    best = counts[i] > counts[best] ? (byte)i : best;
                }

                smoothed[y * size + x] = best;
            }

            return counts;
        }, _ => { });
        return smoothed;
    }

    // Where a region's name goes: the cell of it furthest from its borders and the map's edge (a breadth-first walk in from both).
    private static Vector2 Middle(byte[] grid, int size, int region, Rect area)
    {
        var distance = new int[grid.Length];
        var queue = new Queue<int>();
        for (int i = 0; i < grid.Length; i++)
        {
            int x = i % size, y = i / size;
            bool inside = grid[i] == region && x > 0 && y > 0 && x < size - 1 && y < size - 1;
            distance[i] = inside ? int.MaxValue : 0;
            if (!inside)
            {
                queue.Enqueue(i);
            }
        }

        int best = -1;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue(), x = i % size, y = i / size;
            foreach (int n in new[] { x > 0 ? i - 1 : -1, x < size - 1 ? i + 1 : -1, y > 0 ? i - size : -1, y < size - 1 ? i + size : -1 })
            {
                if (n >= 0 && distance[n] == int.MaxValue)
                {
                    distance[n] = distance[i] + 1;
                    queue.Enqueue(n);
                    best = n;
                }
            }
        }

        best = best < 0 ? System.Array.IndexOf(grid, (byte)region) : best;
        return new Vector2(area.xMin + (best % size + 0.5f) / size * area.width, area.yMin + (best / size + 0.5f) / size * area.height);
    }
}
