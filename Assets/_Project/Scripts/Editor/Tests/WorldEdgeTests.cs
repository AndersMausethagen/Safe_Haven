using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The edge of the Haven's world (WorldEdge, WorldEdgeLine, HavenWorldTiles.Edge; map plan step 4): one closed line as far in from the
/// world's edge as the plan's wall, against the clock, its corners rounded; a point past it is brought back to it and slides along it; the
/// deep forest behind it is covered with Not-Walkable volumes and none of the playable ground is; and on the real map everything that is
/// planned lies inside it.
/// </summary>
public class WorldEdgeTests
{
    private static readonly Rect World = new Rect(-500f, -500f, 3000f, 2000f);

    // A wall that wanders 15 m either way about 70 m in.
    private static float Inset(Vector2 point) => 70f + (Mathf.PerlinNoise(point.x / 90f + 40f, point.y / 90f + 40f) - 0.5f) * 30f;

    private static float FromEdge(Vector2 p) => Mathf.Min(Mathf.Min(p.x - World.xMin, World.xMax - p.x), Mathf.Min(p.y - World.yMin, World.yMax - p.y));

    private static WorldEdgeLine Line() => new WorldEdgeLine(WorldEdgeLine.Trace(World, Inset));

    [Test]
    public void TheLine_RunsWhereTheWallStands_OnceRoundTheWorld()
    {
        WorldEdgeLine line = Line();
        float area = 0f, turns = 0f;
        for (int i = 0; i < line.Points.Count; i++)
        {
            Vector2 a = line.Points[i], b = line.Points[(i + 1) % line.Points.Count], c = line.Points[(i + 2) % line.Points.Count];
            area += (a.x * b.y - b.x * a.y) * 0.5f;
            turns += Vector2.SignedAngle(b - a, c - b);
            Assert.Less(Vector2.Distance(a, b), 40f, $"no gap after {a}");
            float off = FromEdge(a) - Inset(a);
            Assert.That(off, Is.InRange(-0.1f, 12f), $"at {a}: on the wall, or a little inside it at a rounded corner");
        }

        Assert.Greater(area, 2800f * 1800f * 0.95f, "against the clock, round the whole world");
        Assert.AreEqual(360f, turns, 1f, "once round, crossing itself nowhere");
        Assert.Greater(line.Points.Count(p => FromEdge(p) - Inset(p) < 0.1f) / (float)line.Points.Count, 0.95f, "on the wall but for the corners");
    }

    [Test]
    public void Depth_TellsTheSide_AndHowFarIn()
    {
        WorldEdgeLine line = Line();
        Vector2 a = line.Points[40], b = line.Points[41], inwards = WorldEdgeLine.Inwards(a, b), middle = (a + b) * 0.5f;
        Assert.AreEqual(6f, line.Depth(middle + inwards * 6f), 1f);
        Assert.AreEqual(-6f, line.Depth(middle - inwards * 6f), 1f);
        Assert.AreEqual(WorldEdgeLine.Known, line.Depth(World.center), 0.01f, "far inside");
        Assert.AreEqual(-WorldEdgeLine.Known, line.Depth(World.min + Vector2.one), 0.01f, "the world's very corner");
    }

    [Test]
    public void PastTheEdge_APointIsBroughtBack_AndSlidesAlong()
    {
        var stop = new WorldOutline(Line().Inside(7f));
        var inside = new Vector2(1000f, 600f);
        Assert.AreEqual(inside, stop.Keep(inside));

        // Walking east against the south edge, pressed into it: it moves on east, never out.
        Vector2 at = new Vector2(300f, -440f);
        for (int step = 0; step < 400; step++)
        {
            at = stop.Keep(at + new Vector2(0.1f, -0.1f));
            stop.Nearest(at, out float off);
            Assert.IsTrue(stop.Contains(at) || off < 0.01f, $"out at {at}");
        }

        Assert.Greater(at.x, 320f, "it slid along the edge");
        Vector2 far = stop.Keep(new Vector2(-900f, 100f));
        Assert.That(FromEdge(far), Is.InRange(50f, 110f), "from far outside, onto the line");
    }

    [Test]
    public void TheVolumes_CoverTheDeepForest_AndNothingThatIsWalked()
    {
        WorldEdgeLine line = Line();
        List<Vector2> stop = line.Inside(7f);
        var within = new WorldOutline(stop);
        List<Rect> columns = HavenWorldTiles.DeepColumns(World, stop);
        for (float x = World.xMin + 3f; x < World.xMax; x += 13f)
        {
            for (float y = World.yMin + 3f; y < World.yMax; y += 13f)
            {
                var point = new Vector2(x, y);
                bool covered = columns.Exists(column => column.Contains(point));
                if (within.Contains(point))
                {
                    Assert.IsFalse(covered, $"{point} is walked");
                }
                else if (!covered)
                {
                    // The volumes along the line itself reach 24 m out.
                    within.Nearest(point, out float off);
                    Assert.Less(off, 23f, $"{point} is in neither");
                }
            }
        }
    }

    [Test]
    public void TheRealMap_PlansNothingPastItsEdge()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<HavenWorldMapRecipe>(HavenWorldTiles.MapPath);
        HavenWorldMap map = HavenWorldMap.Make(recipe, HavenWorldPlan.Make(recipe.haven));
        WorldEdgeLine edge = WorldEdgeLine.Of(map);
        List<Vector2> line = HavenWorldTiles.StopLine(map, edge);
        var stop = new WorldOutline(line);
        var planned = map.Places.Select(p => (p.Rule.name, p.At)).Concat(map.Stones.Select(s => ("a stone", s.at)))
            .Concat(map.Sources.Select(s => ("a source", s.At))).Concat(map.Signs.Select(s => ("a sign", s.At)))
            .Concat(map.Glades.Select(g => ("a glade", g.Centre))).Concat(map.Ways.SelectMany(way => way).Select(p => ("a way", p))).ToList();
        Assert.Greater(planned.Count, 100);
        CollectionAssert.IsEmpty(planned.Where(thing => !stop.Contains(thing.Item2)).Select(thing => $"{thing.Item1} at {thing.Item2}").Take(20));

        // Nor does the wall touch the woods away from it: only a strip along the line is cleared for it.
        // And the NavMesh volumes leave no hole behind the line.
        List<Rect> columns = HavenWorldTiles.DeepColumns(map.Bounds, line);
        var bald = new List<Vector2>();
        var holes = new List<string>();
        for (float x = map.Bounds.xMin + 3f; x < map.Bounds.xMax; x += 11f)
        {
            for (float y = map.Bounds.yMin + 3f; y < map.Bounds.yMax; y += 11f)
            {
                var point = new Vector2(x, y);
                stop.Nearest(point, out float off);
                if (stop.Contains(point))
                {
                    if (off > 60f && !HavenWorldTiles.KeepsItsWoods(map, edge, point))
                    {
                        bald.Add(point);
                    }
                }
                else if (off > HavenWorldTiles.VolumeDepth - 1f && !columns.Exists(column => column.Contains(point)))
                {
                    holes.Add($"{point}: {off:F0} m");
                }
            }
        }

        CollectionAssert.IsEmpty(bald.Take(10), $"{bald.Count} points of the inner woods cleared");
        CollectionAssert.IsEmpty(holes.Take(10), $"{holes.Count} points in no volume");
    }

    [Test]
    public void TheEdge_EndsTheStepsThatGoPastIt_AndNoOthers()
    {
        var holder = new GameObject("World Edge") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            holder.SetActive(false);
            WorldEdge edge = holder.AddComponent<WorldEdge>();
            edge.Lay(new[] { new Vector2(0f, 0f), new Vector2(100f, 0f), new Vector2(100f, 100f), new Vector2(0f, 100f) });
            typeof(WorldEdge).GetProperty(nameof(WorldEdge.Current)).SetValue(null, edge);

            var step = new Vector3(0.1f, -0.02f, -0.1f);
            Assert.AreEqual(step, WorldEdge.Hold(new Vector3(50f, 3f, 50f), step), "away from the edge");
            Vector3 held = WorldEdge.Hold(new Vector3(50f, 3f, 0.04f), step);
            Assert.AreEqual(0.1f, held.x, 0.001f, "along the edge it goes on");
            Assert.AreEqual(-0.04f, held.z, 0.001f, "it ends at the edge");
            Assert.AreEqual(-0.02f, held.y, 0.001f, "it still falls to the ground");
            Assert.IsTrue(WorldEdge.Allows(new Vector3(50f, 0f, 1f)));
            Assert.IsFalse(WorldEdge.Allows(new Vector3(50f, 0f, -1f)));
        }
        finally
        {
            typeof(WorldEdge).GetProperty(nameof(WorldEdge.Current)).SetValue(null, null);
            Object.DestroyImmediate(holder);
        }
    }

    [Test]
    public void ThePortal_HasAWordForTheEdge()
    {
        Assert.IsTrue(PortalVoiceSettings.Current.TryPick(PortalMoment.WorldEdge, null, 0, false, out PortalVoiceLine line));
        StringAssert.StartsWith("<i>", line.text);
    }
}
