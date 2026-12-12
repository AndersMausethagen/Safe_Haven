using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The whole world's plan (HavenWorldMap, Docs/HavenWorldMapPlan_2026-12-11.md step 2). On a small world of two lands: a seed gives the
/// same world; no two neighbouring benches are two steps apart, even between lands far apart in height; a border's cliff is climbed, on
/// foot or by a way, only at its crossings; a tile counts its holder's layers and only its neighbours' border grounds; a colour that is
/// no land's is not walked; every way stays inside the forest wall; every stretch of a land gets
/// a road to its stone and every place a way to it. With the Haven's own plan: the kept Haven is its own ground and paths. On the real
/// recipe: every tile keeps within the layer cap (the user: at most 16 layers, 14 painted) and a replan takes under five seconds.
/// </summary>
public class HavenWorldMapTests
{
    private const string RealRecipe = "Assets/_Project/Data/World/Lands/Haven World Map.asset";
    private static readonly Color32 HomeKey = new Color32(150, 196, 96, 255), WoodsKey = new Color32(52, 112, 78, 255);
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void Clean()
    {
        foreach (Object thing in made)
        {
            Object.DestroyImmediate(thing);
        }

        made.Clear();
    }

    // Two tiles, 2 km by 1 km: the portal's tile and one east of it.
    private HavenWorldMapRecipe Recipe(int woodsFirstLevel = 3)
    {
        var recipe = ScriptableObject.CreateInstance<HavenWorldMapRecipe>();
        recipe.tiles = new Vector2Int(2, 1);
        recipe.seed = 77;
        recipe.lands.Add(Land("Home", HomeKey, 0, 0, 2));
        recipe.lands.Add(Land("Woods", WoodsKey, 1, woodsFirstLevel, 3));
        made.Add(recipe);
        return recipe;
    }

    private static WorldLand Land(string name, Color32 key, int ring, int first, int levels)
    {
        var land = new WorldLand { name = name, key = key, ring = ring, firstLevel = first, levels = levels, gladeShare = 0.2f };
        land.places.Add(new HavenPointOfInterest { name = name + " Ruin", count = 3, clearing = 10f, distance = Vector2.zero });
        land.creatures.Add(new HavenCreatureBand { name = name + " Wolves", zones = 3, distance = Vector2.zero });
        land.resources.Add(new HavenResourceBand { name = name + " Stone", clusters = 4, distance = Vector2.zero });
        return land;
    }

    // The land map at 10 m a pixel, each pixel the colour the function gives its middle.
    private static Color32[] Picture(HavenWorldMapRecipe recipe, System.Func<Vector2, Color32> colour, out int width, out int height)
    {
        width = Mathf.RoundToInt(recipe.Bounds.width / 10f);
        height = Mathf.RoundToInt(recipe.Bounds.height / 10f);
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixels[y * width + x] = colour(recipe.origin + new Vector2(x + 0.5f, y + 0.5f) * 10f);
            }
        }

        return pixels;
    }

    // Home on the portal's tile, the woods east of it.
    private HavenWorldMap TwoLands(HavenWorldMapRecipe recipe, int? seed = null, System.Func<Vector2, Color32> colour = null)
    {
        Color32[] pixels = Picture(recipe, colour ?? (point => point.x < 500f ? HomeKey : WoodsKey), out int width, out int height);
        return HavenWorldMap.Make(recipe, pixels, width, height, null, seed);
    }

    private static IEnumerable<Vector2> Grid(Rect area, float spacing)
    {
        for (float y = area.yMin + spacing * 0.5f; y < area.yMax; y += spacing)
        {
            for (float x = area.xMin + spacing * 0.5f; x < area.xMax; x += spacing)
            {
                yield return new Vector2(x, y);
            }
        }
    }

    [Test]
    public void ASeed_GivesTheSameWorld()
    {
        HavenWorldMapRecipe recipe = Recipe();
        HavenWorldMap first = TwoLands(recipe), again = TwoLands(recipe), other = TwoLands(recipe, 78);
        List<Vector2> points = Grid(recipe.Bounds, 97f).ToList();
        Assert.IsTrue(points.All(point => first.Height(point) == again.Height(point)), "the same ground");
        Assert.AreEqual(first.Ways.Count, again.Ways.Count, "the same ways");
        Assert.IsTrue(first.Ways.Zip(again.Ways, (a, b) => a.SequenceEqual(b)).All(same => same), "each way the same line");
        Assert.IsTrue(first.Places.Select(place => place.At).SequenceEqual(again.Places.Select(place => place.At)), "the same places");
        Assert.IsTrue(points.Any(point => Mathf.Abs(first.Height(point) - other.Height(point)) > 1f), "another seed, another world");
    }

    [Test]
    public void NeighbouringBenches_AreNeverTwoStepsApart_EvenBetweenLandsFarApart()
    {
        HavenWorldMap map = TwoLands(Recipe(woodsFirstLevel: 7));
        Assert.Greater(map.Edges.Count, 200);
        foreach (HavenWorldMap.Edge edge in map.Edges)
        {
            Assert.LessOrEqual(Mathf.Abs(map.Benches[edge.A].Level - map.Benches[edge.B].Level), 1, $"benches {edge.A} and {edge.B}");
        }

        Assert.GreaterOrEqual(map.Benches.Where(bench => bench.Land == 1).Max(bench => bench.Level), 7, "the woods still climb to their own levels");
    }

    // Where a walk over the ground or along a way passes from one land into the other up or down a cliff: it must be at a crossing.
    [Test]
    public void ABorder_IsClimbedOnFootOrByAWay_OnlyAtItsCrossings()
    {
        HavenWorldMapRecipe recipe = Recipe();
        HavenWorldMap map = TwoLands(recipe);
        List<Vector2> crossings = map.Crossings.Where(crossing => HavenWorldMap.Pair(crossing.a, crossing.b) == (0, 1)).Select(crossing => crossing.at).ToList();
        Assert.GreaterOrEqual(crossings.Count, 1, "the border can be crossed");
        Assert.Greater(map.Edges.Count(edge => edge.Closed), 0, "the rest of the border's scrambles are closed");
        bool AtACrossing(Vector2 point) => crossings.Any(crossing => Vector2.Distance(crossing, point) < 40f);
        bool Climbs(Vector2 a, Vector2 b) => map.LandOf(a) >= 0 && map.LandOf(b) >= 0 && map.LandOf(a) != map.LandOf(b) && map.Level(a) != map.Level(b);

        // On foot: over a 5 m grid from the portal, onto ground no steeper than can be stood on, a step rising at most 3.4 m.
        const float cell = 5f, rise = 3.4f;
        Rect bounds = recipe.Bounds;
        int columns = Mathf.FloorToInt(bounds.width / cell), rows = Mathf.FloorToInt(bounds.height / cell);
        Vector2 Point(int k) => bounds.min + new Vector2(k % columns + 0.5f, k / columns + 0.5f) * cell;
        var height = new float[columns * rows];
        var open = new bool[columns * rows];
        for (int k = 0; k < height.Length; k++)
        {
            height[k] = map.Height(Point(k));
            open[k] = map.Playable(Point(k));
        }

        IEnumerable<int> Around(int k)
        {
            int x = k % columns, y = k / columns;
            if (x + 1 < columns) yield return k + 1;
            if (x > 0) yield return k - 1;
            if (y + 1 < rows) yield return k + columns;
            if (y > 0) yield return k - columns;
        }

        bool Standable(int k) => open[k] && Around(k).All(n => Mathf.Abs(height[n] - height[k]) <= rise);
        var found = new bool[height.Length];
        var queue = new Queue<int>();
        int start = Enumerable.Range(0, height.Length).Where(Standable).OrderBy(k => Point(k).sqrMagnitude).First();
        found[start] = true;
        queue.Enqueue(start);
        var entered = new List<Vector2>();
        while (queue.Count > 0)
        {
            int k = queue.Dequeue();
            foreach (int n in Around(k).Where(n => !found[n] && Standable(n) && Mathf.Abs(height[n] - height[k]) <= rise))
            {
                found[n] = true;
                queue.Enqueue(n);
                if (Climbs(Point(k), Point(n)))
                {
                    entered.Add((Point(k) + Point(n)) * 0.5f);
                }
            }
        }

        Assert.Greater(entered.Count, 0, "the woods are walked into");
        foreach (Vector2 point in entered)
        {
            Assert.IsTrue(AtACrossing(point), $"walked up or down the border at {point}, no crossing near");
        }

        // By a way: every 2 m along each way, over a few worlds (a spur from the other land's road up the cliff came up in 3 of 5).
        for (int seed = 77; seed < 82; seed++)
        {
            HavenWorldMap world = seed == 77 ? map : TwoLands(recipe, seed);
            List<Vector2> at = world.Crossings.Select(crossing => crossing.at).ToList();
            for (int w = 0; w < world.Ways.Count; w++)
            {
                List<Vector2> way = world.Ways[w];
                for (int i = 0; i + 1 < way.Count; i++)
                {
                    float length = Vector2.Distance(way[i], way[i + 1]);
                    for (float d = 0f; d + 2f <= length; d += 2f)
                    {
                        Vector2 a = Vector2.Lerp(way[i], way[i + 1], d / length), b = Vector2.Lerp(way[i], way[i + 1], (d + 2f) / length);
                        bool climbs = world.LandOf(a) >= 0 && world.LandOf(b) >= 0 && world.LandOf(a) != world.LandOf(b) && world.Level(a) != world.Level(b);
                        Assert.IsFalse(climbs && !at.Any(crossing => Vector2.Distance(crossing, a) < 40f),
                                       $"seed {seed}: way {w} ({world.WayKinds[w]}) climbs the border at {a}, no crossing near");
                    }
                }
            }
        }
    }

    // A tile counts all the layers of the land that holds most of it, only the border grounds of the others, the layers every tile
    // holds and the ways' ground; a land without border grounds counts whole, and a tile can then go over the cap.
    [Test]
    public void ATile_CountsItsHoldersLayers_AndOnlyItsNeighboursBorderGrounds()
    {
        HavenWorldMapRecipe recipe = Recipe();
        List<TerrainLayer> home = Layers("Home", 8), woods = Layers("Woods", 9);
        TerrainLayer rock = Layers("Cliff Rock", 1)[0], path = Layers("Path", 1)[0];
        recipe.lands[0].grounds.AddRange(home);
        recipe.lands[0].borderGrounds.Add(home[0]);
        recipe.lands[1].grounds.AddRange(woods);
        recipe.lands[1].borderGrounds.AddRange(woods.Take(2));
        recipe.everyTile.Add(rock);
        recipe.roadGround = path;
        HavenWorldMap map = TwoLands(recipe);
        HavenWorldMap.TileReport west = map.TileReports.Single(tile => tile.Tile == new Vector2Int(0, 0));
        HavenWorldMap.TileReport east = map.TileReports.Single(tile => tile.Tile == new Vector2Int(1, 0));
        Assert.AreEqual(0, west.Lands[0].land, "home holds the portal's tile");
        Assert.AreEqual(1, east.Lands[0].land, "the woods hold the east tile");
        Assert.IsTrue(west.Lands.Count > 1 || east.Lands.Count > 1, "the lands reach over the tiles' seam");

        CollectionAssert.IsSubsetOf(home.Append(rock).Append(path).ToList(), west.Layers);
        CollectionAssert.IsSubsetOf(woods.Append(rock).Append(path).ToList(), east.Layers);
        Assert.IsFalse(west.Layers.Intersect(woods.Skip(2)).Any(), "only the woods' border grounds where home holds the tile");
        Assert.IsFalse(east.Layers.Intersect(home.Skip(1)).Any(), "only home's border ground where the woods hold the tile");
        Assert.LessOrEqual(Mathf.Max(west.Painted, east.Painted), 14);

        recipe.lands[1].borderGrounds.Clear();
        HavenWorldMap whole = TwoLands(recipe);
        Assert.Greater(whole.TileReports.Max(tile => tile.Painted), 14, "the woods counted whole where they reach onto home's tile");
    }

    private List<TerrainLayer> Layers(string name, int count)
    {
        var list = new List<TerrainLayer>();
        for (int i = 0; i < count; i++)
        {
            var layer = new TerrainLayer { name = $"{name} {i + 1}" };
            made.Add(layer);
            list.Add(layer);
        }

        return list;
    }

    [Test]
    public void AColourThatIsNoLand_IsNotWalked()
    {
        var hole = new Rect(800f, -250f, 400f, 400f);
        HavenWorldMap map = TwoLands(Recipe(), colour: point => hole.Contains(point) ? new Color32(0, 0, 0, 255) : point.x < 500f ? HomeKey : WoodsKey);
        var inside = new Rect(hole.x + 110f, hole.y + 110f, hole.width - 220f, hole.height - 220f);
        foreach (Vector2 point in Grid(inside, 20f))
        {
            Assert.AreEqual(-1, map.LandOf(point), $"no land at {point}");
            Assert.IsFalse(map.Playable(point), $"not walked at {point}");
        }

        Assert.IsFalse(map.Ways.SelectMany(way => way).Any(point => inside.Contains(point)), "no way runs through it");
    }

    [Test]
    public void EveryWay_StaysInsideTheForestWall()
    {
        HavenWorldMapRecipe recipe = Recipe();
        HavenWorldMap map = TwoLands(recipe);
        Assert.IsFalse(map.Playable(new Vector2(1000f, recipe.Bounds.yMin + 10f)), "the deep forest at the edge");
        Assert.IsTrue(map.Playable(new Vector2(1000f, 0f)), "the middle of the world");
        for (int w = 0; w < map.Ways.Count; w++)
        {
            foreach (Vector2 point in map.Ways[w])
            {
                Assert.IsTrue(map.Playable(point), $"way {w} ({map.WayKinds[w]}) at {point}");
            }
        }
    }

    [Test]
    public void EveryStretchOfLand_GetsARoadToItsStone_AndEveryPlaceAWay()
    {
        HavenWorldMap map = TwoLands(Recipe());
        Assert.IsTrue(map.Stones.Any(stone => stone.land == 1), "the woods have a stone");
        Assert.IsFalse(map.Stones.Any(stone => stone.land == 0), "the home land's roads start at the portal");
        foreach ((int land, Vector2 at) in map.Stones)
        {
            Assert.IsTrue(map.Ways.Where((way, w) => map.WayKinds[w] == HavenWorldMap.WayKind.Road).Any(way => Vector2.Distance(way[way.Count - 1], at) < 1f),
                          $"a road ends at the stone of land {land}");
        }

        Assert.AreEqual(6, map.Places.Count, "every place found room");
        foreach (HavenWorldPlan.Poi place in map.Places)
        {
            Assert.IsTrue(HavenWorldPlan.Near(map.Ways, place.At, 5f), $"a way to {place.Rule.name} at {place.At}");
        }

        foreach (HavenWorldMap.LandReport land in map.LandReports)
        {
            Assert.Greater(land.ReachableShare, 0.9f, $"share of {map.LandName(land.Land)} that can be walked to");
        }
    }

    [Test]
    public void TheKeptHaven_IsTheHavensOwnGroundAndPaths()
    {
        var real = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        Assert.IsNotNull(real, RealRecipe);
        HavenWorldMapRecipe recipe = Recipe();
        recipe.keepPoints.Add(new Vector2(-380f, 300f));
        HavenWorldPlan haven = HavenWorldPlan.Make(real.haven);
        Color32[] pixels = Picture(recipe, point => point.x < 500f ? HomeKey : WoodsKey, out int width, out int height);
        HavenWorldMap map = HavenWorldMap.Make(recipe, pixels, width, height, haven);

        foreach (Vector2 point in Grid(new Rect(-240f, -240f, 480f, 480f), 23f).Where(point => point.magnitude < recipe.keepRadius - 1f)
                                      .Append(new Vector2(-380f, 300f) + Vector2.one * (recipe.keepStamp - 2f) * 0.7f))
        {
            Assert.AreEqual(haven.Height(point), map.Height(point), 1e-4f, $"the Haven's ground at {point}");
        }

        List<Vector2> outer = Grid(new Rect(-450f, -450f, 900f, 900f), 31f).Where(point => map.KeepWeight(point) <= 0f).ToList();
        Assert.Greater(outer.Count, 200);
        Assert.Greater(outer.Count(point => Mathf.Abs(haven.Height(point) - map.Height(point)) > 1f), outer.Count / 4, "beyond the mask it is planned again");

        int inside = haven.Paths.Count(path => path.TrueForAll(point => map.KeepWeight(point) >= 0.999f));
        Assert.Greater(inside, 3);
        Assert.AreEqual(inside + haven.PathKinds.Where((kind, p) => kind == HavenWorldPlan.PathKind.Road && !haven.Paths[p].TrueForAll(point => map.KeepWeight(point) >= 0.999f)).Count(),
                        map.WayKinds.Count(kind => kind == HavenWorldMap.WayKind.Kept), "the Haven's paths inside the mask kept, its roads up to its edge");
    }

    // A source stands where its land asks for it, at most its own distance off the road and no nearer, far from what prowls; one whose
    // spot the land does not have is reported, not left out in silence.
    [Test]
    public void ASource_StandsByTheRoadItsLandAsksFor_AndOneWithoutASpotIsReported()
    {
        HavenWorldMapRecipe recipe = Recipe();
        recipe.lands[1].creatures[0].zones = 12;
        recipe.lands[1].sources.Add(Source("Moss", WorldSourceSpot.ByTheRoad, new Vector2(20f, 200f), new Vector2(6f, 10f)));
        recipe.lands[1].sources.Add(Source("Bark", WorldSourceSpot.OffTheRoad, Vector2.zero, new Vector2(40f, 90f)));
        recipe.lands[1].sources.Add(Source("Peat", WorldSourceSpot.ByTheWater, Vector2.zero, new Vector2(4f, 9f)));
        HavenWorldMap map = TwoLands(recipe);
        Assert.AreEqual(2, map.Sources.Count, "the small world has no water");
        Assert.AreEqual(1, map.SourceProblems.Count);
        StringAssert.Contains("Peat", map.SourceProblems[0]);

        List<List<Vector2>> roads = map.Ways.Where((way, w) => map.WayKinds[w] == HavenWorldMap.WayKind.Road).ToList();
        HavenWorldMap.Source moss = map.Sources.Single(source => source.Rule.name == "Moss"), bark = map.Sources.Single(source => source.Rule.name == "Bark");
        Assert.IsTrue(HavenWorldPlan.Near(roads, moss.At, 10.5f), "on the road's verge");
        Assert.IsFalse(HavenWorldPlan.Near(roads, moss.At, 4f), "not on its tread");
        Assert.That(moss.Into, Is.InRange(20f, 200f), "as far into the land as asked");
        Assert.IsFalse(HavenWorldPlan.Near(roads, bark.At, 15f), "off the road");
        Assert.IsTrue(HavenWorldPlan.Near(map.Ways, bark.At, 6f), "with a path of its own");
        foreach (HavenWorldMap.Source source in map.Sources)
        {
            Assert.AreEqual(1, map.LandOf(source.At));
            Assert.IsTrue(map.Reachable(source.At), $"{source.Rule.name} can be walked to");
        }

        Assert.Greater(map.Zones.Count(zone => zone.Band == recipe.lands[1].creatures[0]), 6, "the woods are full of wolves");
        AssertCalmRoundSources(map);
    }

    private static void AssertCalmRoundSources(HavenWorldMap map)
    {
        foreach (HavenWorldMap.Source source in map.Sources)
        {
            Assert.IsFalse(map.Zones.Any(zone => Vector2.Distance(zone.At, source.At) < HavenWorldMap.SourceCalm), $"nothing prowls at {source.Rule.name}");
        }
    }

    private WorldTraceSource Source(string name, WorldSourceSpot spot, Vector2 into, Vector2 away)
    {
        var item = ScriptableObject.CreateInstance<ItemDefinition>();
        item.name = name;
        made.Add(item);
        return new WorldTraceSource { name = name, trace = item, spot = spot, into = into, away = away };
    }

    // A choice of road is seen before it is made: a mark between the ways at each fork, clear of their treads, and a sign on the road
    // before it; and a boundary stone is a place with ways on, not the end of one.
    [Test]
    public void AForkOfTheRoads_IsMarked_WithASignBeforeIt_AndAStoneLeadsOn()
    {
        HavenWorldMapRecipe recipe = Recipe();
        var post = new GameObject("Post");
        var cairn = new GameObject("Cairn");
        made.Add(post);
        made.Add(cairn);
        foreach (WorldLand land in recipe.lands)
        {
            land.forkMarks.Add(post);
            land.foreSigns.Add(cairn);
        }

        HavenWorldMap map = TwoLands(recipe);
        Assert.Greater(map.Forks.Count, 1);
        Assert.IsTrue(map.Forks.All(fork => fork.Arms.Count >= 3), "a fork is a choice of at least two ways on");
        foreach (HavenWorldMap.Fork fork in map.Forks)
        {
            Assert.IsTrue(fork.Marked, $"the fork at {fork.At} is marked");
        }

        foreach (HavenWorldMap.WaySign sign in map.Signs)
        {
            Assert.IsFalse(HavenWorldPlan.Near(map.Ways, sign.At, recipe.roadWidth * 0.5f), $"no sign on a tread ({sign.At})");
            float away = map.Forks.Min(fork => Vector2.Distance(fork.At, sign.At));
            Assert.That(away, sign.Fore ? Is.InRange(12f, recipe.foreSignDistance.y + 6f) : Is.LessThan(10f), $"{(sign.Fore ? "before" : "at")} its fork ({sign.At})");
        }

        Assert.Greater(map.Signs.Count(sign => sign.Fore), map.Forks.Count / 2, "most forks are told of");
        foreach ((int _, Vector2 at) in map.Stones)
        {
            Assert.GreaterOrEqual(map.WaysAt(at), recipe.waysAtStone, $"ways at the stone {at}");
        }
    }

    // The progression plan's table (2026-12-12): every way the portal will ask a Trace for has one sure source in the world, the first
    // of each raid in the land its story opens, and none of it stands among what prowls.
    [Test]
    public void TheRealWorld_HoldsASureSourceForEveryWay_AndMarksItsForks()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        HavenWorldMap map = HavenWorldMap.Make(recipe, HavenWorldPlan.Make(recipe.haven));
        CollectionAssert.IsEmpty(map.SourceProblems);
        CollectionAssert.IsEmpty(map.WaterProblems);
        Assert.Greater(recipe.raidWays.Count, 0);
        foreach (RaidTraceRules.Entry entry in recipe.raidWays)
        {
            foreach (int tier in entry.raid.Difficulties.Select(difficulty => difficulty.tier))
            {
                List<HavenWorldMap.Source> own = map.Sources.Where(source => source.Rule.trace.RaidTrace.Opens(entry.raid, tier)).ToList();
                Assert.AreEqual(1, own.Count, $"{entry.raid.name} {tier}");
                Assert.IsTrue(own[0].Rule.trace.RaidTrace.IsPlain, $"{entry.raid.name} {tier}: a source that renews gives a plain Trace");
                Assert.AreEqual(0, own[0].Rule.trace.Value, $"{entry.raid.name} {tier}: what renews is worth nothing to a trader");
            }
        }

        HavenWorldMap.Source first = map.Sources.OrderBy(source => source.FromHome).First();
        Assert.AreEqual(1, first.Rule.trace.RaidTrace.Tier, "the nearest source is the first way's");
        AssertCalmRoundSources(map);
        Assert.IsTrue(map.Forks.All(fork => fork.Marked), "every fork of its roads is marked");
        Assert.IsTrue(map.Stones.All(stone => map.WaysAt(stone.at) >= recipe.waysAtStone), "every stone leads on");
        foreach (HavenWorldMap.LandReport land in map.LandReports)
        {
            // The parts of the Haven ask for more than may fit on their little ground: TheHavensRing_... counts theirs.
            Assert.IsTrue(map.OfTheHaven(land.Land) || land.Places == land.PlacesAsked, $"{map.LandName(land.Land)}: every place found room");
            Assert.AreEqual(0, land.DullWalks, $"{map.LandName(land.Land)}: no walk passes nothing");
            Assert.AreEqual(0, land.DeadEnds, $"{map.LandName(land.Land)}: every way ends at something");
            Assert.LessOrEqual(land.LongestToAFind, HavenWorldMap.LongestToAFind, $"{map.LandName(land.Land)}: metres from one find to the next");
        }
    }

    // The user's terms for the Haven's new ring (the map plan's step 5): no poorer than the ground it takes the place of, and nothing of
    // today's lost: each place stands again near its old spot with its id, each region has its stone, each river its upper course.
    [Test]
    public void TheHavensRing_HoldsAtLeastAsMuchAsTodays_AndEveryPlaceOfIt()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        HavenWorldPlan haven = HavenWorldPlan.Make(recipe.haven);
        HavenWorldMap map = HavenWorldMap.Make(recipe, haven);
        var tile = new Rect(-500f, -500f, 1000f, 1000f);
        bool Ring(Vector2 point) => tile.Contains(point) && map.KeepWeight(point) < 0.5f;
        CollectionAssert.IsEmpty(map.HavenProblems);

        Assert.GreaterOrEqual(map.Places.Count(place => Ring(place.At)), haven.Pois.Count(place => Ring(place.At)), "places");
        Assert.GreaterOrEqual(map.Glades.Count(glade => Ring(glade.Centre)), haven.Glades.Count(glade => Ring(glade.Centre)), "glades");
        Assert.GreaterOrEqual(map.Zones.Count(zone => Ring(zone.At)), haven.Zones.Count(zone => Ring(zone.At)), "creature zones");
        Assert.GreaterOrEqual(map.Nodes.Count(node => Ring(node.At)), haven.Nodes.Count(node => Ring(node.At)), "things to gather");
        Assert.GreaterOrEqual(map.Scenes.Count(scene => Ring(scene.At)), haven.TrailScenes.Count(scene => Ring(scene.At)), "small scenes by the ways");

        foreach (WorldAtlas.Place today in recipe.atlas.Places.Where(place => tile.Contains(place.at)))
        {
            List<HavenWorldPlan.Poi> again = map.Todays.Where(pair => pair.Value.id == today.id).Select(pair => pair.Key).ToList();
            if (again.Count == 0)
            {
                Assert.Greater(map.KeepWeight(today.at), 0.89f, $"{today.name} stands on kept ground, or it is stood again");
                continue;
            }

            Assert.AreEqual(1, again.Count, today.name);
            Assert.Less(Vector2.Distance(again[0].At, today.at), 100f, $"{today.name} is found about where it was");
            Assert.IsTrue(HavenWorldPlan.Near(map.Ways, again[0].At, again[0].Rule.clearing + 12f), $"a way to {today.name}");
            Assert.IsTrue(map.OfTheHaven(map.LandOf(again[0].At)), $"{today.name} in a part of the Haven");
        }

        foreach (WorldAtlas.Region region in recipe.atlas.Regions.Where(region => region.stoneAt != Vector2.zero))
        {
            int land = recipe.lands.FindIndex(rules => rules.name == region.name);
            if (land < 0)
            {
                // The fen, the lake and the high tarn lie on kept ground, and so do their stones.
                Assert.GreaterOrEqual(map.KeepWeight(region.stoneAt), 0.79f, $"{region.name} is no land of the new ring, so its stone stays");
                continue;
            }

            Assert.IsTrue(recipe.lands[land].ofTheHaven, region.name);
            Assert.AreEqual(map.KeepWeight(region.stoneAt) >= 0.8f ? 0 : 1, map.Stones.Count(stone => stone.land == land), $"{region.name} has its one stone, kept or new");
        }

        Assert.AreEqual(0f, map.KeepWeight(new Vector2(0f, 450f)), "this far north the ground is new");
        Assert.AreEqual(1f, map.KeepWeight(haven.BogCentre), "the bog stays");
        Assert.AreEqual(1f, map.KeepWeight(haven.Lake.Position), "and the lake");
    }

    // What a save holds of the Haven's lands is known by these ids and names.
    [Test]
    public void TheNewAtlas_KeepsEveryPlaceAndRegionOfTodays_WhereTheMapStandsThem()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        HavenWorldMap map = HavenWorldMap.Make(recipe, HavenWorldPlan.Make(recipe.haven));
        WorldAtlas today = recipe.atlas, baked = ScriptableObject.CreateInstance<WorldAtlas>();
        string Region(WorldAtlas atlas, Vector2 at) => atlas.RegionAt(new Vector3(at.x, 0f, at.y))?.name;
        try
        {
            Assert.Throws<System.ArgumentException>(() => HavenWorldAtlas.Bake(map, today, today));
            HavenWorldAtlas.Bake(map, today, baked);
            CollectionAssert.AreEqual(today.Regions.Select(region => region.name), baked.Regions.Select(region => region.name));
            CollectionAssert.AllItemsAreUnique(baked.Places.Select(place => place.id));
            CollectionAssert.AllItemsAreUnique(baked.Places.Select(place => place.name));
            Assert.Greater(baked.Places.Count, today.Places.Count, "the ring has places of its own");
            Assert.AreEqual(Region(today, Vector2.zero), Region(baked, Vector2.zero), "home is home");
            foreach (WorldAtlas.Place place in today.Places)
            {
                WorldAtlas.Place now = baked.Places.Single(each => each.id == place.id);
                Assert.AreEqual((place.name, place.kind), (now.name, now.kind));
                Assert.AreEqual(Region(today, place.at), Region(baked, now.at), $"{place.name} counts for the region it did");
            }

            foreach (WorldAtlas.Region region in baked.Regions.Where(region => region.stoneAt != Vector2.zero))
            {
                Assert.AreEqual(region.name, Region(baked, region.stoneAt), $"the stone of {region.name} stands in it");
            }
        }
        finally
        {
            Object.DestroyImmediate(baked);
        }
    }

    [Test]
    public void TheRealWorld_KeepsEveryTileWithinTheLayerCap_AndReplansInUnderFiveSeconds()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(RealRecipe);
        Assert.IsNotNull(recipe, RealRecipe);
        Assert.IsTrue(HavenWorldMap.ReadLandMap(recipe, out _, out _, out _), "the land map can be read");
        // The planner keeps the Haven's plan while only the world's recipe changes, so a replan is the world and its picture.
        HavenWorldPlan haven = HavenWorldPlan.Make(recipe.haven);
        long best = long.MaxValue;
        HavenWorldMap map = null;
        for (int run = 0; run < 2; run++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            map = HavenWorldMap.Make(recipe, haven);
            HavenWorldMapPreview.Render(map, 1152, HavenWorldMapPreview.Layers.All);
            best = System.Math.Min(best, clock.ElapsedMilliseconds);
        }

        Assert.AreEqual(recipe.tiles.x * recipe.tiles.y, map.TileReports.Count);
        foreach (HavenWorldMap.TileReport tile in map.TileReports)
        {
            // A land lies whole on each tile it reaches, or a straight line of other ground shows at the seam (the meadows next to the Haven
            // have more grounds than there is room for).
            foreach ((int land, float _) in tile.Lands.Where(pair => pair.land != map.HomeLand && tile.Tile != Vector2Int.zero))
            {
                Assert.IsTrue(tile.Whole.Contains(land), $"tile {tile.Tile}: {map.LandName(land)} with all its grounds");
                CollectionAssert.IsSubsetOf(HavenWorldMap.LayersOf(recipe.lands[land]).ToList(), tile.Layers);
            }

            Assert.LessOrEqual(tile.Painted, 14, $"tile {tile.Tile}: painted layers ({string.Join(", ", tile.Layers.Select(layer => layer.name))})");
            Assert.LessOrEqual(tile.Total, 16, $"tile {tile.Tile}: layer slots");
        }

        Assert.Less(best, 5000, "a replan with its picture, in milliseconds");
        foreach (HavenWorldMap.LandReport land in map.LandReports.Where(land => land.Land != map.HomeLand && !map.OfTheHaven(land.Land)))
        {
            Assert.Greater(land.Stones, 0, $"{map.LandName(land.Land)} has a road to it");
        }
    }
}
