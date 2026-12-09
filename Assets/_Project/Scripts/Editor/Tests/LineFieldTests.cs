using NUnit.Framework;
using UnityEngine;

/// <summary>LineField.Build is the World Builder's distance field: worked out row by row on several threads, its segment
/// distance written out and a closed line's inside found per row. Its every cell must still be what the plain definition
/// gives (the nearest segment by SplineLine.SegmentDistance, the first on a tie; its side, or SplineLine.Inside for a
/// closed line), or a build after this change would give different ground from the one before it.</summary>
public sealed class LineFieldTests
{
    // A winding line of many short segments (as features sample theirs, every half metre), on a grid fine enough that the
    // field takes the threaded path.
    private static SplineLine Winding(bool closed, int count, float radius)
    {
        var points = new Vector3[count];
        var knotT = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            float angle = t * Mathf.PI * 2f;
            float wobble = radius * (1f + 0.25f * Mathf.Sin(angle * 5f) + 0.1f * Mathf.Cos(angle * 13f));
            points[i] = closed
                ? new Vector3(1000.37f + Mathf.Cos(angle) * wobble, 0f, 2000.11f + Mathf.Sin(angle) * wobble)
                : new Vector3(1000.37f - radius + t * radius * 2f, 0f, 2000.11f + Mathf.Sin(angle * 3f) * radius * 0.4f);
            knotT[i] = t;
        }

        return new SplineLine(points, knotT, closed, 2);
    }

    private static void AssertAsDefined(SplineLine line, TerrainGrid grid, float reach, RectInt? clip = null)
    {
        // Clipped, a field holds only the clip's cells, each still as it is without the clip.
        LineField field = LineField.Build(line, grid, reach, clip);
        Assert.Greater(field.Rect.width * field.Rect.height, 20000, "big enough to be worked out on several threads");
        int reached = 0, inside = 0;
        for (int y = field.Rect.yMin; y < field.Rect.yMax; y++)
        {
            for (int x = field.Rect.xMin; x < field.Rect.xMax; x++)
            {
                Vector2 p = grid.World(x, y);
                float best = float.PositiveInfinity, bestFraction = 0f;
                int bestSegment = 0;
                sbyte side = 0;
                for (int s = 0; s + 1 < line.Count; s++)
                {
                    Vector2 a = SplineLine.Flat(line.Points[s]), b = SplineLine.Flat(line.Points[s + 1]);
                    float d = SplineLine.SegmentDistance(p, a, b, out float f);
                    if (d > reach || d >= best) continue;
                    best = d;
                    bestSegment = s;
                    bestFraction = f;
                    Vector2 direction = b - a, offset = p - (a + direction * f);
                    side = (sbyte)(direction.x * offset.y - direction.y * offset.x >= 0f ? 1 : -1);
                }

                if (!float.IsPositiveInfinity(best) && line.Closed)
                {
                    side = (sbyte)(line.Inside(p) ? 1 : -1);
                }

                int i = field.IndexOf(x, y);
                // A message only for a cell that differs: built for each of some 100 000 cells, they cost more than the checks.
                if (best != field.Distance[i]) Assert.Fail($"distance at {x},{y}: {field.Distance[i]:R}, defined {best:R}");
                if (float.IsPositiveInfinity(best)) continue;
                reached++;
                if (side > 0) inside++;
                if (bestSegment != field.Segment[i] || bestFraction != field.Fraction[i] || side != field.Side[i])
                {
                    Assert.Fail($"at {x},{y}: segment {field.Segment[i]}/{bestSegment}, fraction {field.Fraction[i]:R}/{bestFraction:R}, side {field.Side[i]}/{side}");
                }
            }
        }

        Assert.Greater(reached, 5000, "the line reaches many cells");
        Assert.Greater(inside, 1000, "both sides are met");
        Assert.Less(inside, reached - 1000, "both sides are met");
    }

    [Test]
    public void AnOpenLine_GivesEachCellItsNearestSegmentAsDefined()
    {
        AssertAsDefined(Winding(false, 400, 60f), new TerrainGrid(new Vector2(900f, 1900f), new Vector2(200f, 200f), 401, true), 9f,
                        new RectInt(0, 0, 260, 401)); // a build's or a preview's rectangle: part of the line's
    }

    [Test]
    public void AClosedOutline_GivesEachCellItsInsideAsDefined()
    {
        // Alphamap-style grid (samples in the cell middles), as paint and grass use.
        AssertAsDefined(Winding(true, 500, 40f), new TerrainGrid(new Vector2(900f, 1900f), new Vector2(200f, 200f), 320, false), 7f);
    }
}
