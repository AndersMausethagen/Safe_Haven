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
    public void BarredGround_IsGoneRound_AndAWayThroughNoneOfItIsNull()
    {
        // A barred block across the middle but for a gap at z 250-300 (a forest wall's bands, say).
        bool Barred(Vector2 p) => p.x > 150f && p.x < 250f && p.y < 250f;
        List<Vector2> line = LandTileRoute.Find(_ => 0f, Bounds, new Vector2(20f, 60f), new Vector2(380f, 60f), barred: Barred);
        Assert.IsNotNull(line);
        // The smoothed line may round a corner of it by a few metres (the tile keeps a 12 m margin), never cross it.
        bool Deep(Vector2 p) => p.x > 160f && p.x < 240f && p.y < 240f;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            for (float t = 0f; t <= 1f; t += 0.05f)
            {
                Assert.IsFalse(Deep(Vector2.Lerp(line[i], line[i + 1], t)), $"the road crosses barred ground near {line[i]}");
            }
        }

        Assert.IsTrue(line.Exists(p => p.y > 240f), "it went round by the gap");
        Assert.IsNull(LandTileRoute.Find(_ => 0f, Bounds, new Vector2(20f, 60f), new Vector2(380f, 60f), barred: p => p.x > 150f && p.x < 250f),
            "no way at all: no road");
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
