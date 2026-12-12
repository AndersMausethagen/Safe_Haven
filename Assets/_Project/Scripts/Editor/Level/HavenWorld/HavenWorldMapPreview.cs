using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Draws a <see cref="HavenWorldMap"/> as a map, north up, and writes its measures: each land in its colour, shaded by its benches
/// like a relief map, the deep forest past the wall dark, the Haven's own plan inside the keep mask, the water with its falls, fords and bridges, the
/// tiles, the ways, crossings, stones, places, glades, creatures, resources and scenes, and what is wrong (ground nothing climbs to, walks that pass nothing, ways
/// that end at nothing, empty ground). Nothing here touches a scene (HavenWorldMapWindow shows it).
/// </summary>
public static class HavenWorldMapPreview
{
    [System.Flags]
    public enum Layers
    {
        Haven = 1,
        Cliffs = 2,
        Ways = 4,
        Glades = 8,
        Places = 16,
        Creatures = 32,
        Resources = 64,
        Scenes = 128,
        Tiles = 256,
        Problems = 512,
        Water = 1024,
        All = ~0,
    }

    private static readonly Color32 NoLand = new Color32(58, 58, 62, 255);
    private static readonly Color32 Rock = new Color32(86, 80, 76, 255);
    private static readonly Color32 Road = new Color32(232, 210, 158, 255);
    private static readonly Color32 Trail = new Color32(200, 174, 132, 255);
    private static readonly Color32 Scramble = new Color32(214, 190, 120, 255);
    private static readonly Color32 Place = new Color32(238, 84, 204, 255);
    private static readonly Color32 Source = new Color32(255, 206, 64, 255);
    private static readonly Color32 Hostile = new Color32(232, 62, 50, 255);
    private static readonly Color32 Game = new Color32(96, 232, 132, 255);
    private static readonly Color32 Wrong = new Color32(255, 40, 40, 255);
    private static readonly Color32 White = new Color32(255, 255, 255, 255);
    private static readonly Color32 Dark = new Color32(24, 22, 20, 255);
    private static readonly Color32 Water = new Color32(58, 116, 158, 255);
    private static readonly Color32 Shallows = new Color32(150, 206, 226, 255);
    private static readonly Color32 Planks = new Color32(120, 78, 44, 255);

    /// <summary>The map as a picture <paramref name="width"/> pixels wide (its height keeps the world's shape), north up.</summary>
    public static Texture2D Texture(HavenWorldMap map, int width, Layers layers)
    {
        int height = HeightFor(map, width);
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Haven World Map", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixels32(Render(map, width, layers));
        texture.Apply(false, false);
        return texture;
    }

    public static int HeightFor(HavenWorldMap map, int width) => Mathf.Max(1, Mathf.RoundToInt(width * map.Bounds.height / map.Bounds.width));

    public static Color32[] Render(HavenWorldMap map, int width, Layers layers)
    {
        int height = HeightFor(map, width);
        float metre = width / map.Bounds.width;
        var heights = new float[width * height];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                heights[y * width + x] = map.Height(At(map, x, y, metre));
            }
        });

        // The Haven's own plan, drawn as its planner draws it, shown inside the keep mask.
        Color32[] haven = null;
        int havenSize = 0;
        Vector2 havenCorner = Vector2.zero;
        if (map.Haven != null && (layers & Layers.Haven) != 0)
        {
            havenSize = Mathf.RoundToInt(map.Haven.Recipe.size * metre);
            havenCorner = new Vector2(-map.Haven.Half, -map.Haven.Half);
            haven = HavenWorldPreview.Render(map.Haven, havenSize, HavenWorldPreview.Layers.All & ~HavenWorldPreview.Layers.Mist & ~HavenWorldPreview.Layers.Problems);
        }

        var pixels = new Color32[width * height];
        bool problems = (layers & Layers.Problems) != 0, cliffs = (layers & Layers.Cliffs) != 0, water = (layers & Layers.Water) != 0;
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                Vector2 point = At(map, x, y, metre);
                float h = heights[y * width + x];
                float dx = heights[y * width + Mathf.Min(width - 1, x + 1)] - heights[y * width + Mathf.Max(0, x - 1)];
                float dy = heights[Mathf.Min(height - 1, y + 1) * width + x] - heights[Mathf.Max(0, y - 1) * width + x];
                float run = 2f / metre;
                float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dy * dy) / run) * Mathf.Rad2Deg;
                int land = map.LandOf(point);
                WorldLand rules = map.Land(land);
                Color colour = rules != null ? (Color)rules.key : (Color)NoLand;
                if (rules != null)
                {
                    // The woods darken a land's colour; an open glade shows it light.
                    colour = Color.Lerp(colour, colour * 0.6f, rules.woodsDensity * 0.7f);
                    float open = 0f;
                    foreach (HavenWorldPlan.Glade glade in map.Glades)
                    {
                        if ((glade.Centre - point).sqrMagnitude < glade.Radius * glade.Radius * 1.9f)
                        {
                            open = Mathf.Max(open, glade.Open(point));
                        }
                    }

                    colour = Color.Lerp(colour, (Color)rules.key * 1.15f, open * 0.8f);
                }

                // Each bench a shade lighter than the one below; lit from the north-west; rock where it is steep.
                colour *= 1f + 0.04f * Mathf.Clamp(h / map.Recipe.step, -2f, 10f);
                colour *= Mathf.Clamp(0.9f + (dy - dx) / run * 0.45f, 0.45f, 1.3f);
                if (cliffs)
                {
                    colour = Color.Lerp(colour, Rock, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 48f, slope)) * 0.85f);
                }

                if (water)
                {
                    foreach (HavenWorldMap.Lake lake in map.Lakes)
                    {
                        float far = lake.Radius * 1.6f + 10f;
                        if ((lake.Centre - point).sqrMagnitude < far * far && lake.Edge(point) < 0f)
                        {
                            colour = Color.Lerp(Shallows, Water, Mathf.Clamp01(-lake.Edge(point) / 6f));
                        }
                    }
                }

                float keep = map.KeepWeight(point);
                if (haven != null && keep > 0f)
                {
                    int hx = Mathf.FloorToInt((point.x - havenCorner.x) * metre), hy = Mathf.FloorToInt((point.y - havenCorner.y) * metre);
                    if (hx >= 0 && hy >= 0 && hx < havenSize && hy < havenSize)
                    {
                        colour = Color.Lerp(colour, haven[hy * havenSize + hx], keep);
                    }
                }

                bool playable = map.Playable(point);
                if (!playable)
                {
                    // The deep forest past the wall.
                    colour *= 0.45f;
                }

                if (problems && playable && keep <= 0f && !map.Reachable(point) && !map.DeepAt(point) && (x + y) % 6 < 3)
                {
                    colour = Color.Lerp(colour, (Color)Wrong, 0.6f);
                }

                if (keep > 0.4f && keep < 0.6f)
                {
                    colour = Color.Lerp(colour, Color.white, 0.5f);
                }

                colour.a = 1f;
                pixels[y * width + x] = colour;
            }
        });

        var canvas = new HavenWorldPreview.Canvas(pixels, width, height, metre, map.Bounds.min);
        if ((layers & Layers.Tiles) != 0)
        {
            var grid = new Color32(255, 255, 255, 90);
            for (int tx = 0; tx <= map.Recipe.tiles.x; tx++)
            {
                float x = map.Recipe.origin.x + tx * map.Recipe.tileSize;
                canvas.Line(new List<Vector2> { new Vector2(x, map.Bounds.yMin), new Vector2(x, map.Bounds.yMax) }, grid, 1f);
            }

            for (int ty = 0; ty <= map.Recipe.tiles.y; ty++)
            {
                float y = map.Recipe.origin.y + ty * map.Recipe.tileSize;
                canvas.Line(new List<Vector2> { new Vector2(map.Bounds.xMin, y), new Vector2(map.Bounds.xMax, y) }, grid, 1f);
            }
        }

        if (water)
        {
            foreach (HavenWorldMap.River river in map.Rivers)
            {
                for (int i = 0; i + 1 < river.Line.Count; i++)
                {
                    canvas.Line(new List<Vector2> { river.Line[i], river.Line[i + 1] }, Water, Mathf.Max(1.4f, (river.Widths[i] + river.Widths[i + 1]) * 0.5f * metre));
                }
            }

            foreach (Vector2 fall in map.Falls)
            {
                canvas.Disc(fall, 2.6f, White);
            }
        }

        if ((layers & Layers.Glades) != 0)
        {
            foreach (HavenWorldPlan.Glade glade in map.Glades)
            {
                canvas.Ring(glade.Centre, glade.Radius * metre, HavenWorldPreview.GladeColour(glade.Kind), 1.2f);
            }
        }

        if (cliffs)
        {
            foreach (Vector2 scramble in map.Scrambles)
            {
                if (map.KeepWeight(scramble) <= 0f)
                {
                    canvas.Disc(scramble, 1.6f, Scramble);
                }
            }

            foreach ((Vector2 at, int _, int _) in map.Crossings)
            {
                canvas.Ring(at, 5f, White, 1.4f);
            }
        }

        if ((layers & Layers.Ways) != 0)
        {
            for (int w = 0; w < map.Ways.Count; w++)
            {
                HavenWorldMap.WayKind kind = map.WayKinds[w];
                if (kind == HavenWorldMap.WayKind.Kept && haven != null)
                {
                    continue;
                }

                bool road = kind == HavenWorldMap.WayKind.Road || kind == HavenWorldMap.WayKind.Kept;
                canvas.Line(map.Ways[w], road ? Road : Trail, road ? Mathf.Max(2f, map.Recipe.roadWidth * metre) : 1.2f);
            }
        }

        if (water)
        {
            foreach (HavenWorldMap.WaterCrossing crossing in map.WaterCrossings)
            {
                if (crossing.Kind == HavenWorldMap.CrossingKind.Bridge)
                {
                    Vector2 half = crossing.Over * (crossing.Width * 0.5f + 4f);
                    canvas.Line(new List<Vector2> { crossing.At - half, crossing.At + half }, Planks, 5f);
                }
                else
                {
                    canvas.Disc(crossing.At, crossing.Way < 0 ? 2.4f : 1.8f, Shallows);
                }
            }
        }

        if ((layers & Layers.Scenes) != 0)
        {
            foreach (HavenWorldPlan.Placed scene in map.Scenes)
            {
                canvas.Disc(scene.At, 1.2f, new Color32(250, 246, 226, 255));
            }
        }

        if ((layers & Layers.Resources) != 0)
        {
            foreach (HavenWorldPlan.Node node in map.Nodes)
            {
                canvas.Disc(node.At, 1.3f, HavenWorldPreview.NodeColour(node.Band.kind));
            }
        }

        if ((layers & Layers.Creatures) != 0)
        {
            foreach (HavenWorldPlan.Zone zone in map.Zones)
            {
                Color32 colour = zone.Band.peaceful ? Game : Hostile;
                canvas.Ring(zone.At, Mathf.Max(3f, zone.Radius * metre), colour, 1.4f);
            }
        }

        if ((layers & Layers.Places) != 0)
        {
            foreach (HavenWorldPlan.Poi place in map.Places)
            {
                canvas.Diamond(place.At, 5f, White);
                canvas.Diamond(place.At, 3.6f, Place);
            }

            foreach ((int _, Vector2 at) in map.Stones)
            {
                canvas.Diamond(at, 7f, Dark);
                canvas.Diamond(at, 5f, White);
            }

            foreach (HavenWorldMap.WaySign sign in map.Signs)
            {
                canvas.Disc(sign.At, sign.Fore ? 1.2f : 2f, White);
            }

            foreach (HavenWorldMap.Source source in map.Sources)
            {
                canvas.Disc(source.At, 5.5f, Dark);
                canvas.Disc(source.At, 4f, Source);
            }

            canvas.Disc(Vector2.zero, 3f, White);
        }

        if (problems)
        {
            foreach ((Vector2 from, Vector2 to, float _, int _) in map.DullWalks)
            {
                canvas.Line(new List<Vector2> { from, to }, Wrong, 2.2f);
            }

            foreach (Vector2 end in map.DeadEnds)
            {
                canvas.Cross(end, 12f, Wrong);
            }

            foreach (Vector2 empty in map.EmptyGround)
            {
                canvas.Disc(empty, 1f, new Color32(255, 120, 255, 255));
            }
        }

        return pixels;
    }

    private static Vector2 At(HavenWorldMap map, int x, int y, float metre) => map.Bounds.min + new Vector2(x + 0.5f, y + 0.5f) / metre;

    /// <summary>What the world holds and how each land, border and tile measures up, a line each.</summary>
    public static string Stats(HavenWorldMap map)
    {
        HavenWorldMapRecipe recipe = map.Recipe;
        var text = new StringBuilder();
        text.AppendLine($"Seed {map.Seed}: {recipe.tiles.x} × {recipe.tiles.y} tiles of {recipe.tileSize:0} m; {map.Benches.Length} benches, " +
                        $"{map.Scrambles.Count} scrambles, {map.Crossings.Count} crossings, {map.Stones.Count} boundary stones");
        if (map.PictureSize != map.PictureSizeNeeded)
        {
            text.AppendLine($"THE LAND MAP is {map.PictureSize.x} × {map.PictureSize.y} px; at {recipe.metresPerPixel:0.#} m a pixel the world needs " +
                            $"{map.PictureSizeNeeded.x} × {map.PictureSizeNeeded.y} (no land where it does not reach).");
        }
        foreach (HavenWorldMap.LandReport land in map.LandReports)
        {
            WorldLand rules = recipe.lands[land.Land];
            text.AppendLine();
            text.AppendLine($"{rules.name} (ring {rules.ring}): {land.Area:0.00} km² to walk, {land.ReachableShare * 100f:0.0}% reached");
            text.AppendLine($"  {land.Stones} stones, places {land.Places} of {land.PlacesAsked}" + (land.PlacesWithoutPrefab > 0 ? $" ({land.PlacesWithoutPrefab} without a prefab)" : "") +
                            $", {land.Glades} glades, {land.Zones} creature zones, {land.Nodes} resource points, {land.Scenes} scenes");
            text.AppendLine($"  ways {land.WayMetres / 1000f:0.0} km; longest dull walk {land.LongestDullWalk:0} m ({land.DullWalks} over {recipe.longestDullWalk:0} m); " +
                            $"{land.DeadEnds} dead ends; empty ground {land.EmptyShare * 100f:0.0}%");
            text.AppendLine($"  longest walk to the next find {land.LongestToAFind:0} m (at most {HavenWorldMap.LongestToAFind:0}: forty seconds)");
            text.AppendLine($"  {land.Forks} forks of the roads ({land.MarkedForks} marked); longest road without a choice {land.LongestWithoutChoice:0} m; " +
                            $"at least {land.FewestWaysAtStone} ways at a stone; {land.Sources} of {land.SourcesAsked} Trace sources");
            text.AppendLine($"  water {land.WaterShare * 100f:0.0}%: {land.Lakes} lakes, {land.RiverMetres / 1000f:0.0} km of rivers and streams, {land.Falls} falls, " +
                            $"{land.Fords} fords, {land.Bridges} bridges" + (land.DrownedMetres > 0f ? $"; {land.DrownedMetres:0} m OF WAY IN DEEP WATER" : ""));
        }

        if (map.Sources.Count + map.SourceProblems.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("The ways into the Mist:");
            foreach (HavenWorldMap.Source source in map.Sources)
            {
                RaidTrace way = source.Rule.trace.RaidTrace;
                text.AppendLine($"  {(way.Raid != null ? way.Raid.DisplayName : "no raid")} {way.Tier}: {source.Rule.name}, {map.LandName(source.Land)} ({source.At.x:0}, {source.At.y:0}), " +
                                $"{source.Into:0} m into the land, {source.FromHome:0} m of road from home");
            }

            foreach (string problem in map.SourceProblems)
            {
                text.AppendLine("  MISSING: " + problem);
            }
        }

        foreach (string problem in map.HavenProblems)
        {
            text.AppendLine();
            text.Append("TODAY'S HAVEN: " + problem);
        }

        foreach (string problem in map.WaterProblems)
        {
            text.AppendLine();
            text.Append("WATER: " + problem);
        }

        if (map.BorderReports.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Borders:");
            foreach (HavenWorldMap.BorderReport border in map.BorderReports)
            {
                text.AppendLine($"  {map.LandName(border.A)} | {map.LandName(border.B)}: {border.Crossings} crossings" +
                                (border.OpenMetres > 0f ? $", {border.OpenMetres:0} m on one level (no cliff)" : ""));
            }
        }

        text.AppendLine();
        text.AppendLine("Tiles (painted layers of 14, slots of 16):");
        foreach (HavenWorldMap.TileReport tile in map.TileReports)
        {
            string flag = tile.Painted > 14 || tile.Total > 16 ? "  OVER" : "";
            text.AppendLine($"  {tile.Tile.x},{tile.Tile.y}: {tile.Painted} painted, {tile.Total} slots{flag} - " +
                            string.Join(", ", tile.Lands.Select(l => $"{map.LandName(l.land)} {l.share * 100f:0}%")));
        }

        return text.ToString().TrimEnd();
    }
}
