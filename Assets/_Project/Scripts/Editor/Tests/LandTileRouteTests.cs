using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>A land tile's road line: straight on the flat, round a cliff by its one gentle way, ends kept, points evenly spaced.</summary>
public sealed class LandTileRouteTests
{
    private static readonly Rect Bounds = new Rect(0f, 0f, 400f, 300f);

    [Test]
    public void OnTheFlat_TheRoadRunsNearlyStraight()
    {
        List<Vector2> line = LandTileRoute.Find(_ => 0f, Bounds, new Vector2(20f, 150f), new Vector2(380f, 150f));
        Assert.AreEqual(new Vector2(20f, 150f), line[0]);
        Assert.AreEqual(new Vector2(380f, 150f), line[line.Count - 1]);
        Assert.Less(Length(line), 360f * 1.05f);
    }

    [Test]
    public void ACliff_IsClimbedByItsGentleWay()
    {
        // A 7 m cliff across the land at x = 200, but for a 30 m slope at z 230-260.
        float Ground(Vector2 p)
        {
            bool ramp = p.y > 230f && p.y < 260f;
            float width = ramp ? 30f : 2f;
            return 7f * Mathf.Clamp01((p.x - 200f) / width + 0.5f);
        }

        List<Vector2> line = LandTileRoute.Find(Ground, Bounds, new Vector2(20f, 60f), new Vector2(380f, 60f));
        float steepest = 0f;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Vector2 a = line[i], b = line[i + 1];
            int steps = Mathf.CeilToInt(Vector2.Distance(a, b));
            for (int s = 0; s < steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps), q = Vector2.Lerp(a, b, (s + 1f) / steps);
                steepest = Mathf.Max(steepest, Mathf.Abs(Ground(q) - Ground(p)) / Mathf.Max(0.01f, Vector2.Distance(p, q)));
            }
        }

        Assert.Less(steepest, 0.6f, "the road went up the cliff instead of round by the slope");
        Assert.IsTrue(line.Exists(p => p.y > 220f), "it went round by the slope");
    }

    [Test]
    public void ThePoints_AreAboutTheSpacingApart()
    {
        List<Vector2> line = LandTileRoute.Find(p => Mathf.PerlinNoise(p.x / 50f, p.y / 50f) * 4f, Bounds, new Vector2(10f, 10f), new Vector2(390f, 290f), spacing: 20f);
        for (int i = 0; i + 1 < line.Count; i++)
        {
            float gap = Vector2.Distance(line[i], line[i + 1]);
            Assert.Less(gap, 20f * 1.8f, $"gap {i}");
            Assert.Greater(gap, 3f, $"gap {i}");
        }
    }

    private static float Length(List<Vector2> line)
    {
        float length = 0f;
        for (int i = 1; i < line.Count; i++)
        {
            length += Vector2.Distance(line[i - 1], line[i]);
        }

        return length;
    }
}
