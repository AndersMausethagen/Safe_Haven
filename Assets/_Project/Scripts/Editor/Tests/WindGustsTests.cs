using NUnit.Framework;
using UnityEngine;

/// <summary>The gust fronts the grass, the trees and the wind's sound share (WindGusts, Shaders/WindGusts.hlsl).</summary>
public sealed class WindGustsTests
{
    [Test]
    public void GustFronts_ComeAndGo_InBandsAcrossTheWind()
    {
        Vector2 east = Vector2.right;
        float min = 1f, max = 0f;
        for (int i = 0; i < 400; i++)
        {
            float g = WindGusts.Front(new Vector2(i * 1.7f, 13f), east, WindGusts.Scale, WindGusts.Speed, WindGusts.Calm, 10f);
            Assert.That(g, Is.InRange(0f, 1f));
            min = Mathf.Min(min, g);
            max = Mathf.Max(max, g);
        }

        Assert.Less(min, 0.05f, "calm between the fronts");
        Assert.Greater(max, 0.6f, "and fronts where they pass");

        // A place is in and out of fronts as they roll by.
        float lowest = 1f, highest = 0f;
        for (int t = 0; t < 200; t++)
        {
            float g = WindGusts.Front(new Vector2(40f, 13f), east, WindGusts.Scale, WindGusts.Speed, WindGusts.Calm, t * 0.25f);
            lowest = Mathf.Min(lowest, g);
            highest = Mathf.Max(highest, g);
        }

        Assert.Greater(highest - lowest, 0.4f, "a front passes the same spot within a minute");
    }

    [Test]
    public void AFront_TravelsDownwind()
    {
        // With no calm patches and the crossfade at its middle (one phase only), the field a second later is the field shifted
        // Speed metres downwind.
        Vector2 east = Vector2.right;
        float time = 128f / WindGusts.Speed; // travelled = 128: phase a alone (weight 1)
        for (int i = 0; i < 20; i++)
        {
            var at = new Vector2(i * 3.1f, 7f);
            float now = WindGusts.Front(at, east, WindGusts.Scale, WindGusts.Speed, 0f, time);
            float later = WindGusts.Front(at + east * (WindGusts.Speed * 0.01f), east, WindGusts.Scale, WindGusts.Speed, 0f, time + 0.01f);
            Assert.AreEqual(now, later, 0.02f, "carried downwind at the front speed");
        }
    }
}
