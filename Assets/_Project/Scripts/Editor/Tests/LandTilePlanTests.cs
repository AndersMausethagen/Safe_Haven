using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The land tile's ground (LandTilePlan, Docs/HavenWorldMapPlan_2026-12-11.md step 1.2), on a 1000 m tile east of the Haven's:
/// most of it is flat benches on every level; a cliff is a steep line; a scramble can be walked up; every bench can be walked to;
/// no two neighbouring benches are two steps apart; the shared edge is the neighbour's own heights; and a seed gives the same land.
/// </summary>
public class LandTilePlanTests
{
    private static readonly Vector2 Origin = new Vector2(500f, -500f);
    private const float Size = 1000f;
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

    private LandTileRecipe Recipe(int seed = 1211)
    {
        var recipe = ScriptableObject.CreateInstance<LandTileRecipe>();
        recipe.seed = seed;
        made.Add(recipe);
        return recipe;
    }

    // Away from the Haven's edge and the tile's other edges, where the benches are the plan's own.
    private static IEnumerable<Vector2> Inland(float spacing)
    {
        for (float z = Origin.y + 100f; z <= Origin.y + Size - 100f; z += spacing)
        {
            for (float x = Origin.x + 100f; x <= Origin.x + Size - 100f; x += spacing)
            {
                yield return new Vector2(x, z);
            }
        }
    }

    private static float Slope(LandTilePlan plan, Vector2 point, float step = 0.5f)
    {
        float dx = (plan.Height(point + new Vector2(step, 0f)) - plan.Height(point - new Vector2(step, 0f))) / (2f * step);
        float dz = (plan.Height(point + new Vector2(0f, step)) - plan.Height(point - new Vector2(0f, step))) / (2f * step);
        return new Vector2(dx, dz).magnitude;
    }

    [Test]
    public void MostOfTheLand_IsFlatBenches_OnEveryLevel()
    {
        LandTileRecipe recipe = Recipe();
        var plan = new LandTilePlan(recipe, Origin, Size);
        int flat = 0, all = 0;
        var seen = new HashSet<int>();
        foreach (Vector2 point in Inland(5f))
        {
            all++;
            float level = recipe.baseLevel + plan.Level(point) * recipe.step;
            if (Mathf.Abs(plan.Height(point) - level) <= recipe.benchRoll + 0.01f)
            {
                flat++;
                seen.Add(plan.Level(point));
            }
        }

        Assert.Greater(flat / (float)all, 0.85f, "share of the land that is bench");
        Assert.AreEqual(recipe.levels, seen.Count, "benches stand on every level");
    }

    [Test]
    public void ACliff_IsASteepLine()
    {
        var plan = new LandTilePlan(Recipe(), Origin, Size);
        int onCliff = 0, steep = 0;
        foreach (Vector2 point in Inland(2f))
        {
            if (plan.CliffDistance(point) == 0f)
            {
                onCliff++;
                steep += Slope(plan, point) >= 1f ? 1 : 0;
            }
        }

        Assert.Greater(onCliff, 1000, "there are cliffs");
        Assert.Greater(steep / (float)onCliff, 0.7f, "a cliff rises at 45 degrees or more");
    }

    [Test]
    public void EveryScramble_CanBeWalkedUp()
    {
        LandTileRecipe recipe = Recipe();
        var plan = new LandTilePlan(recipe, Origin, Size);
        Vector2[] scrambles = plan.Scrambles().Where(point => point.x > Origin.x + recipe.seamBlend && point.x < Origin.x + Size && point.y > Origin.y && point.y < Origin.y + Size).ToArray();

        Assert.Greater(scrambles.Length, 20);
        foreach (Vector2 middle in scrambles)
        {
            Assert.Less(Slope(plan, middle, 1f), Mathf.Tan(30f * Mathf.Deg2Rad), $"the scramble at {middle}");
        }
    }

    [Test]
    public void EveryBench_CanBeWalkedTo()
    {
        LandTileRecipe recipe = Recipe();
        var plan = new LandTilePlan(recipe, Origin, Size);
        const float cell = 2f;
        float west = Origin.x + recipe.seamBlend, span = Origin.x + Size - west;
        int columns = Mathf.FloorToInt(span / cell), rows = Mathf.FloorToInt(Size / cell);
        var heights = new float[columns * rows];
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                heights[r * columns + c] = plan.Height(new Vector2(west + (c + 0.5f) * cell, Origin.y + (r + 0.5f) * cell));
            }
        }

        // Walkable: a rise of at most 40 degrees between neighbouring cells, as the Haven's planner counts it.
        float rise = cell * Mathf.Tan(40f * Mathf.Deg2Rad);
        var reached = new bool[heights.Length];
        var open = new Queue<int>();
        int start = rows / 2 * columns + columns / 2;
        reached[start] = true;
        open.Enqueue(start);
        while (open.Count > 0)
        {
            int at = open.Dequeue();
            int r = at / columns, c = at % columns;
            foreach (int next in new[] { c > 0 ? at - 1 : -1, c < columns - 1 ? at + 1 : -1, r > 0 ? at - columns : -1, r < rows - 1 ? at + columns : -1 })
            {
                if (next >= 0 && !reached[next] && Mathf.Abs(heights[next] - heights[at]) <= rise)
                {
                    reached[next] = true;
                    open.Enqueue(next);
                }
            }
        }

        int benchCells = 0, benchReached = 0;
        for (int i = 0; i < heights.Length; i++)
        {
            Vector2 point = new Vector2(west + (i % columns + 0.5f) * cell, Origin.y + (i / columns + 0.5f) * cell);
            if (plan.CliffDistance(point) > 0f)
            {
                benchCells++;
                benchReached += reached[i] ? 1 : 0;
            }
        }

        Assert.Greater(benchReached / (float)benchCells, 0.97f, "share of the benches that can be walked to from the middle");
    }

    [Test]
    public void NeighbouringBenches_AreNeverTwoStepsApart()
    {
        LandTileRecipe recipe = Recipe();
        var plan = new LandTilePlan(recipe, Origin, Size);
        // A one-step cliff rises step / riserWidth a metre; two steps would be twice that.
        float steepest = recipe.step / recipe.riserWidth;
        float most = 0f;
        foreach (Vector2 point in Inland(3f))
        {
            most = Mathf.Max(most, Mathf.Abs(plan.Height(point + new Vector2(1f, 0f)) - plan.Height(point)),
                Mathf.Abs(plan.Height(point + new Vector2(0f, 1f)) - plan.Height(point)));
        }

        Assert.Less(most, steepest * 1.3f, "the steepest metre anywhere inland");
    }

    [Test]
    public void TheSharedEdge_IsTheNeighboursOwnHeights()
    {
        LandTileRecipe recipe = Recipe();
        var edge = new float[1025];
        for (int i = 0; i < edge.Length; i++)
        {
            edge[i] = 42f + 20f * Mathf.Sin(i * 0.05f);
        }

        var plan = new LandTilePlan(recipe, Origin, Size, edge);
        var alone = new LandTilePlan(recipe, Origin, Size);
        for (int i = 0; i < edge.Length; i += 16)
        {
            float z = Origin.y + i / (edge.Length - 1f) * Size;
            Assert.AreEqual(edge[i], plan.Height(new Vector2(Origin.x, z)), 1e-3f, $"on the seam at z = {z}");
            Vector2 past = new Vector2(Origin.x + recipe.seamBlend + 1f, z);
            Assert.AreEqual(alone.Height(past), plan.Height(past), 1e-4f, "past the blend the land is its own");
        }
    }

    [Test]
    public void ASeed_GivesTheSameLand()
    {
        var first = new LandTilePlan(Recipe(5), Origin, Size);
        var again = new LandTilePlan(Recipe(5), Origin, Size);
        var other = new LandTilePlan(Recipe(6), Origin, Size);
        Vector2[] points = Inland(97f).ToArray();

        Assert.IsTrue(points.All(point => first.Height(point) == again.Height(point)));
        Assert.IsTrue(points.Any(point => Mathf.Abs(first.Height(point) - other.Height(point)) > 1f));
    }
}
