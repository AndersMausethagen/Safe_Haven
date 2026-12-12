using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// What each tile of a world has of its own, where one terrain used to have it for the whole place (map plan step 3.5): the grass's
/// ground colour, the mist's joined edges, who remembers a placed tree, and the Haven's look easing out by the next land.
/// </summary>
public class WorldTileStateTests
{
    private const float Side = 64f;
    // Far from whatever scene is open, so nothing of it joins.
    private static readonly Vector3 Corner = new Vector3(50000f, 0f, 50000f);

    private readonly List<Object> made = new List<Object>();
    private readonly List<(MonoBehaviour, string)> woken = new List<(MonoBehaviour, string)>();

    [TearDown]
    public void TearDown()
    {
        foreach ((MonoBehaviour each, string sleep) in woken)
        {
            if (each != null) Call(each, sleep);
        }

        woken.Clear();
        foreach (Object each in made)
        {
            if (each != null) Object.DestroyImmediate(each);
        }

        made.Clear();
    }

    private Terrain Tile(int x, int z, float side = Side)
    {
        var data = new TerrainData { heightmapResolution = 33, size = new Vector3(side, 10f, side) };
        made.Add(data);
        GameObject go = Terrain.CreateTerrainGameObject(data);
        made.Add(go);
        go.transform.position = Corner + new Vector3(x * Side, 0f, z * Side);
        go.hideFlags = HideFlags.DontSave;
        return go.GetComponent<Terrain>();
    }

    private static void Call(MonoBehaviour on, string method) =>
        on.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(on, null);

    // In the editor only ExecuteAlways scripts wake by themselves.
    private T Wake<T>(Terrain on) where T : MonoBehaviour
    {
        T added = on.gameObject.AddComponent<T>();
        if (typeof(T).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic) != null)
        {
            Call(added, "Awake");
        }

        Call(added, "OnEnable");
        woken.Add((added, "OnDisable"));
        return added;
    }

    private Texture2D Plain(Color colour)
    {
        var map = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        var pixels = new Color[64];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = colour;
        map.SetPixels(pixels);
        map.Apply();
        made.Add(map);
        return map;
    }

    // The colour the grass shader would read at a spot in the world.
    private static Color GroundAt(Vector3 at)
    {
        Vector4 rect = Shader.GetGlobalVector("_GrassTerrainRect");
        var uv = new Vector2((at.x - rect.x) * rect.z, (at.z - rect.y) * rect.w);
        Texture map = Shader.GetGlobalTexture("_GrassTerrainColor");
        RenderTexture copy = RenderTexture.GetTemporary(map.width, map.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(map, copy);
        RenderTexture before = RenderTexture.active;
        RenderTexture.active = copy;
        var read = new Texture2D(map.width, map.height, TextureFormat.RGBA32, false);
        read.ReadPixels(new Rect(0, 0, map.width, map.height), 0, 0);
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(copy);
        Color colour = read.GetPixelBilinear(uv.x, uv.y);
        Object.DestroyImmediate(read);
        return colour;
    }

    [Test]
    public void TheGrass_ReadsEachTilesOwnGround_AndOnlyTheTilesThatTouch()
    {
        Terrain west = Tile(0, 0), east = Tile(1, 0), north = Tile(0, 1), apart = Tile(9, 9);
        var colours = new[] { Color.red, Color.blue, Color.green, Color.white };
        var tiles = new[] { apart, west, east, north };
        GrassTerrainColour last = null;
        for (int i = 0; i < tiles.Length; i++)
        {
            last = tiles[i].gameObject.AddComponent<GrassTerrainColour>();
            last.ColourMap = Plain(tiles[i] == apart ? Color.white : colours[i - 1]);
        }

        Vector3 middle = new Vector3(Side * 0.5f, 0f, Side * 0.5f);
        Assert.AreSame(last, GrassTerrainColour.Current);
        Assert.AreEqual(1f, Shader.GetGlobalFloat("_GrassTerrainColorOn"));
        AssertColour(Color.red, GroundAt(west.transform.position + middle), "the west tile's ground");
        AssertColour(Color.blue, GroundAt(east.transform.position + middle), "the east tile's");
        AssertColour(Color.green, GroundAt(north.transform.position + middle), "the north tile's");
        Vector4 rect = Shader.GetGlobalVector("_GrassTerrainRect");
        Assert.AreEqual(2f * Side, 1f / rect.z, 0.1f, "the picture lies over the three that touch, not out to the one far off");
        Assert.AreEqual(1f, GroundAt(Corner + new Vector3(1.5f * Side, 0f, 1.5f * Side)).a, 0.01f, "the corner with no tile is dry land");

        // Painting shows at once; the file baked after takes over.
        GrassTerrainColour painted = east.GetComponent<GrassTerrainColour>();
        painted.Painting = Plain(Color.black);
        AssertColour(Color.black, GroundAt(east.transform.position + middle), "the stroke just painted");
        painted.ColourMap = Plain(Color.yellow);
        AssertColour(Color.yellow, GroundAt(east.transform.position + middle), "then the map baked of it");

        // One left: its own map, as a place with one terrain has.
        painted.enabled = false;
        north.GetComponent<GrassTerrainColour>().enabled = false;
        AssertColour(Color.red, GroundAt(west.transform.position + middle), "the one left");
        Assert.AreSame(west.GetComponent<GrassTerrainColour>().ColourMap, Shader.GetGlobalTexture("_GrassTerrainColor"));
    }

    private static void AssertColour(Color expected, Color actual, string what)
    {
        Assert.AreEqual(expected.r, actual.r, 0.02f, what + " (red)");
        Assert.AreEqual(expected.g, actual.g, 0.02f, what + " (green)");
        Assert.AreEqual(expected.b, actual.b, 0.02f, what + " (blue)");
    }

    [Test]
    public void Mist_JoinsOnlyTheSidesAnotherTileCovers()
    {
        var middle = Tile(0, 0).gameObject.AddComponent<TerrainMist>();
        Assert.AreEqual(Vector4.zero, middle.Joins(), "alone, every edge thins out");
        Tile(1, 0).gameObject.AddComponent<TerrainMist>();
        Tile(0, -1).gameObject.AddComponent<TerrainMist>();
        Assert.AreEqual(new Vector4(0f, 1f, 1f, 0f), middle.Joins(), "east and south (west, south, east, north)");
        // A smaller ground by the north edge covers only part of it, and one lying on the tile joins nothing.
        Tile(0, 1, Side * 0.5f).gameObject.AddComponent<TerrainMist>();
        Tile(0, 0, Side * 0.5f).gameObject.AddComponent<TerrainMist>();
        Assert.AreEqual(new Vector4(0f, 1f, 1f, 0f), middle.Joins());
    }

    [Test]
    public void APlacedTree_IsRememberedByTheLandItStandsOn_AndOnlyByOne()
    {
        TerrainTreeMemory west = Wake<TerrainTreeMemory>(Tile(0, 0));
        Vector3 onWest = Corner + new Vector3(10f, 0f, 10f), onEast = onWest + new Vector3(Side, 0f, 0f), off = onWest + new Vector3(0f, 0f, 5f * Side);
        Assert.IsTrue(west.Keeps(onWest) && west.Keeps(onEast) && west.Keeps(off), "alone, the Haven keeps every placed node, as it always has");

        TerrainTreeMemory east = Wake<TerrainTreeMemory>(Tile(1, 0)), north = Wake<TerrainTreeMemory>(Tile(0, 1));
        foreach ((Vector3 at, TerrainTreeMemory keeper, string what) in new[]
                 {
                     (onWest, west, "on the west land"), (onEast, east, "on the east land"),
                     (Corner + new Vector3(Side, 0f, 10f), east, "on the line between them"), (off, west, "on no land: the first one's"),
                 })
        {
            foreach (TerrainTreeMemory each in new[] { west, east, north })
            {
                Assert.AreEqual(each == keeper, each.Keeps(at), $"{what}: {each.transform.position - Corner}");
            }
        }
    }

    [Test]
    public void ASapling_IsPlantedOnTheLandUnderTheSpot()
    {
        Assert.IsNull(PlantedTrees.At(Corner), "nothing takes root where no land is");
        PlantedTrees west = Wake<PlantedTrees>(Tile(0, 0)), east = Wake<PlantedTrees>(Tile(1, 0));
        Assert.IsTrue(PlantedTrees.Anywhere);
        Assert.AreSame(west, PlantedTrees.At(Corner + new Vector3(10f, 0f, 10f)));
        Assert.AreSame(east, PlantedTrees.At(Corner + new Vector3(Side + 10f, 0f, 10f)));
        Assert.IsFalse(PlantedTrees.CanPlantAt(Corner - new Vector3(10f, 0f, 0f), null, out string why));
        StringAssert.Contains("take root", why);
    }

    [Test]
    public void TheHavensLook_EasesOutByTheNextLand_AndNowhereElse()
    {
        const int size = 100;
        var area = new Rect(-500f, -500f, 1000f, 1000f); // 10 m a texel
        foreach (float alone in HavenLand.Inland(Vector4.zero, area, size))
        {
            Assert.AreEqual(1f, alone, "the Haven alone has its look to its edge");
        }

        float[] eased = HavenLand.Inland(new Vector4(0f, 0f, 1f, 0f), area, size);
        Assert.Less(eased[50 * size + 99], 0.1f, "by the east land, hardly any");
        Assert.AreEqual(1f, eased[50 * size + 99 - Mathf.CeilToInt(HavenLand.NextLandEase / 10f)], "whole again a little way in");
        Assert.AreEqual(1f, eased[50 * size], "the west edge has no land beyond it");
        Assert.Less(eased[50 * size + 98], eased[50 * size + 96], "easing, not a step");
    }
}
