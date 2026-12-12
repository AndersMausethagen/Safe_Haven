using NUnit.Framework;
using UnityEngine;

/// <summary>The M map's closer look (WorldMapView): it opens on a kilometre round the player in a larger world, the wheel keeps the ground
/// under the pointer, and it never shows past the world's edge.</summary>
public sealed class WorldMapViewTests
{
    private static readonly Rect Haven = new Rect(-500f, -500f, 1000f, 1000f);
    private static readonly Rect World = new Rect(-500f, -500f, 3000f, 2000f);

    [Test]
    public void OneTerrain_OpensWhole_AndAWorldOnAKilometre()
    {
        var home = new WorldMapView(Haven, new Vector2(200f, 0f));
        Assert.AreEqual(Haven, home.Shown);
        Assert.IsFalse(home.IsClose);
        var world = new WorldMapView(World, new Vector2(1200f, 600f));
        Assert.AreEqual(1000f, world.Shown.height, 0.01f);
        Assert.AreEqual(1500f, world.Shown.width, 0.01f, "three by two, as the map is");
        Assert.AreEqual(1200f, world.Shown.center.x, 0.01f);
        Assert.AreEqual(World.min, new WorldMapView(World, Vector2.zero).Shown.min, "by the portal: kept within the world");
    }

    [Test]
    public void TheWheel_KeepsTheGroundUnderThePointer_AndStaysInTheWorld()
    {
        var view = new WorldMapView(World, new Vector2(1000f, 500f));
        var at = new Vector2(0.7f, 0.4f);
        Vector2 under = view.Under(at);
        view.Zoom(2f, at);
        for (int i = 0; i < 60; i++)
        {
            view.Tick(1f / 60f);
            Assert.Less((view.Under(at) - under).magnitude, 1f, "under the pointer all the way in");
        }

        Assert.Less(view.Shown.height, 700f);
        Assert.Less((view.On(under) - at).magnitude, 0.001f);
        view.Zoom(50f, at);
        Settle(view);
        Assert.AreEqual(WorldMapView.Closest, view.Shown.height, 0.5f, "no closer than that");
        view.Drag(new Vector2(-40f, 40f));
        Settle(view);
        Assert.IsTrue(view.Shown.xMax <= World.xMax + 0.01f && view.Shown.yMin >= World.yMin - 0.01f, "nor past the world's edge");
        view.Zoom(-50f, at);
        Settle(view);
        Assert.AreEqual(World.size, view.Shown.size, "all the way out: the whole world");
        Assert.AreEqual(new Vector4(0f, 0f, 1f, 1f), view.Share);
    }

    private static void Settle(WorldMapView view)
    {
        for (int i = 0; i < 120; i++)
        {
            view.Tick(1f / 60f);
        }
    }
}
