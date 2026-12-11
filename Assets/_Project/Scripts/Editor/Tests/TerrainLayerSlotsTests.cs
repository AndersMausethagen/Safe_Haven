using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A terrain holds at most 16 ground layers (the user, 2026-12-11: "hold antall lag på maks 16, ellers blir spillet treigt").
/// Past 16 a layer gets no relief and the terrain a fifth control map; the Haven had 18, with Cedar Litter and Cedar Soil painted
/// as its 17th and 18th, flat. <see cref="TerrainLayerSlots"/> fits a new ground into an unpainted slot and compacts a terrain
/// past 16 without moving any paint.
/// </summary>
public sealed class TerrainLayerSlotsTests
{
    private const float Byte = 1f / 255f + 1e-4f; // control maps keep a weight as a byte
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void CleanUp()
    {
        foreach (Object item in created)
        {
            if (item != null)
            {
                Object.DestroyImmediate(item);
            }
        }

        created.Clear();
    }

    [Test]
    public void Compact_MovesPaintPastTheLimitIntoUnpaintedSlots_AndKeepsEveryWeight()
    {
        int[] unpainted = { 3, 5, 9, 15 };
        TerrainData data = Make(18, Enumerable.Range(0, 18).Except(unpainted).ToArray());
        TerrainLayer[] before = data.terrainLayers;
        Dictionary<TerrainLayer, float[,]> weights = Weights(data);

        Assert.IsTrue(TerrainLayerSlots.Compact(data, 16, out string report, out int[] source), report);

        TerrainLayer[] after = data.terrainLayers;
        Assert.AreEqual(16, after.Length, report);
        Assert.AreEqual(16, data.alphamapLayers, "one control channel a layer");
        Assert.Contains(before[16], after, "the painted 17th layer is kept");
        Assert.Contains(before[17], after, "the painted 18th layer is kept");
        for (int i = 0; i < 16; i++)
        {
            if (!unpainted.Contains(i))
            {
                Assert.AreSame(before[i], after[i], $"painted layer {i} stays at its index");
            }
        }

        CollectionAssert.IsSubsetOf(new[] { 9, 15 }.Select(i => before[i]).ToArray(), before.Except(after).ToArray(),
            "the latest-added unpainted slots give way first");
        Assert.Contains(before[3], after, "an older unpainted ground stays while it isn't needed");
        for (int i = 0; i < 16; i++)
        {
            Assert.AreSame(before[source[i]], after[i], $"the source map names where slot {i} came from");
        }

        Dictionary<TerrainLayer, float[,]> moved = Weights(data);
        foreach (KeyValuePair<TerrainLayer, float[,]> layer in weights)
        {
            if (!moved.TryGetValue(layer.Key, out float[,] now))
            {
                Assert.AreEqual(0f, Max(layer.Value), $"{layer.Key.name} left the terrain though painted");
                continue;
            }

            Assert.Less(Difference(layer.Value, now), Byte, $"{layer.Key.name}'s paint moved or changed");
        }
    }

    [Test]
    public void Compact_ChangesNothing_WhenMoreLayersArePaintedThanTheLimit()
    {
        TerrainData data = Make(18, Enumerable.Range(0, 17).ToArray());
        TerrainLayer[] before = data.terrainLayers;

        Assert.IsFalse(TerrainLayerSlots.Compact(data, 16, out string report, out _));
        StringAssert.Contains("17", report, "it says how many are painted");
        CollectionAssert.AreEqual(before, data.terrainLayers, "nothing changed");
    }

    [Test]
    public void Ensure_OnAFullTerrain_TakesAnUnpaintedSlotThatIsNotKept_AndMovesNoPaint()
    {
        TerrainData data = Make(16, Enumerable.Range(0, 16).Except(new[] { 4, 11 }).ToArray());
        TerrainLayer kept = data.terrainLayers[11];
        Dictionary<TerrainLayer, float[,]> weights = Weights(data);
        TerrainLayer fresh = Layer("Fresh");

        Assert.AreEqual(4, TerrainLayerSlots.Ensure(data, fresh, new[] { kept }), "the free slot that isn't kept");
        Assert.AreEqual(16, data.terrainLayers.Length);
        Assert.AreSame(fresh, data.terrainLayers[4]);
        Assert.AreSame(kept, data.terrainLayers[11]);
        Dictionary<TerrainLayer, float[,]> now = Weights(data);
        foreach (KeyValuePair<TerrainLayer, float[,]> layer in weights.Where(w => now.ContainsKey(w.Key)))
        {
            Assert.Less(Difference(layer.Value, now[layer.Key]), Byte, $"{layer.Key.name}'s paint moved");
        }

        Assert.AreEqual(0f, Max(now[fresh]), "the new ground starts with no paint");
        Assert.AreEqual(-1, TerrainLayerSlots.Ensure(data, Layer("Another"), new[] { kept, fresh }), "no slot left that isn't painted or kept");
        Assert.AreEqual(16, data.terrainLayers.Length, "never a 17th");
    }

    [Test]
    public void Ensure_BelowTheLimit_AddsOnTheEnd()
    {
        TerrainData data = Make(5, 0, 1, 2);
        TerrainLayer fresh = Layer("Fresh");

        Assert.AreEqual(5, TerrainLayerSlots.Ensure(data, fresh));
        Assert.AreEqual(6, data.terrainLayers.Length);
        Assert.AreEqual(5, TerrainLayerSlots.Ensure(data, fresh), "a layer it has keeps its index");
    }

    // The review of 12-11: the World Builder's stash keeps ground under features' paint by channel. A fit that moved the terrain's
    // channels but not the stash's would hand Cedar Litter's kept weight to another ground at the next build.
    [Test]
    public void Fit_MovesTheWorldBuildersStashWithTheChannels()
    {
        int[] unpainted = { 3, 5, 9, 15 };
        TerrainData data = Make(18, Enumerable.Range(0, 18).Except(unpainted).ToArray());
        TerrainLayer[] before = data.terrainLayers;
        WorldTerrainStash stash = Stash(data, 18);
        float[] baseWeights = new float[18], lastWeights = new float[18];
        baseWeights[16] = 0.6f; baseWeights[2] = 0.4f; // ground kept under a feature: the 17th layer and a low one
        lastWeights[17] = 1f; // what the feature last left: the 18th
        stash.SetAlpha(40, baseWeights, lastWeights);
        Terrain terrain = TerrainFor(data, stash);

        Assert.IsTrue(TerrainLayerSlots.Fit(terrain));

        TerrainLayer[] after = data.terrainLayers;
        Assert.AreEqual(16, stash.AlphaLayers, "the stash keeps one channel a layer");
        float[] keptBase = new float[16], keptLast = new float[16];
        Assert.IsTrue(stash.TryGetAlpha(40, keptBase, keptLast));
        Assert.AreEqual(0.6f, keptBase[System.Array.IndexOf(after, before[16])], Byte, "the 17th layer's kept weight moved with it");
        Assert.AreEqual(0.4f, keptBase[System.Array.IndexOf(after, before[2])], Byte, "a layer that stayed keeps its weight");
        Assert.AreEqual(1f, keptLast[System.Array.IndexOf(after, before[17])], Byte, "the 18th layer's last weight moved with it");
        Assert.AreEqual(1f, keptBase.Sum(), 2 * Byte, "no weight lost or doubled");
    }

    [Test]
    public void Ensure_NeverTakesASlotTheStashStillHolds()
    {
        TerrainData data = Make(16, Enumerable.Range(0, 16).Except(new[] { 4, 11 }).ToArray());
        WorldTerrainStash stash = Stash(data, 16);
        float[] baseWeights = new float[16], lastWeights = new float[16];
        baseWeights[11] = 1f; // Layer 11 shows nowhere, but lies under a feature's paint
        stash.SetAlpha(7, baseWeights, lastWeights);
        TerrainFor(data, stash);

        Assert.AreEqual(4, TerrainLayerSlots.Ensure(data, Layer("Fresh")), "the empty slot nothing keeps, not 11");
    }

    [Test]
    public void Slot_OnATerrainStillPast16_IsBelow16()
    {
        TerrainData data = Make(18, Enumerable.Range(0, 18).Except(new[] { 5, 17 }).ToArray());

        Assert.AreEqual(5, TerrainLayerSlots.Slot(data, Layer("Fresh")), "slot 17 would get no relief");
    }

    [Test]
    public void EveryTerrainInTheProject_HoldsAtMost16GroundLayers()
    {
        var found = new List<string>();
        var over = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:TerrainData", new[] { "Assets/_Project" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (data == null)
            {
                continue;
            }

            found.Add(path);
            if (data.terrainLayers.Length > TerrainLayerSlots.Max)
            {
                over.Add($"{path}: {data.terrainLayers.Length}");
            }
        }

        Assert.Greater(found.Count, 5, "canary: the project's terrains were found");
        Assert.IsEmpty(over, $"terrains past {TerrainLayerSlots.Max} ground layers (Safe Haven › World › Fit Ground Layers to 16)");
    }

    // A terrain whose painted layers share every cell: each cell gives 0.6 to one painted layer and 0.4 to the next.
    private TerrainData Make(int count, params int[] painted)
    {
        var data = new TerrainData { name = "__LayerSlots", heightmapResolution = 33, alphamapResolution = 16, size = new Vector3(16, 10, 16) };
        created.Add(data);
        data.terrainLayers = Enumerable.Range(0, count).Select(i => Layer("Layer " + i)).ToArray();
        var maps = new float[16, 16, count];
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int cell = y * 16 + x;
                maps[y, x, painted[cell % painted.Length]] += 0.6f;
                maps[y, x, painted[(cell + 1) % painted.Length]] += 0.4f;
            }
        }

        data.SetAlphamaps(0, 0, maps);
        bool[] check = TerrainSurface.PaintedLayers(data);
        Assert.AreEqual(painted.Length, check.Count(p => p), "canary: the painted layers read as painted");
        return data;
    }

    private WorldTerrainStash Stash(TerrainData data, int layers)
    {
        var stash = ScriptableObject.CreateInstance<WorldTerrainStash>();
        created.Add(stash);
        stash.Prepare(data.heightmapResolution, data.alphamapResolution, layers, 16);
        return stash;
    }

    private Terrain TerrainFor(TerrainData data, WorldTerrainStash stash)
    {
        var go = new GameObject("__LayerSlotsTerrain");
        created.Add(go);
        Terrain terrain = go.AddComponent<Terrain>();
        terrain.terrainData = data;
        go.AddComponent<WorldTerrain>().Stash = stash;
        return terrain;
    }

    private TerrainLayer Layer(string name)
    {
        var layer = new TerrainLayer { name = name };
        created.Add(layer);
        return layer;
    }

    private static Dictionary<TerrainLayer, float[,]> Weights(TerrainData data)
    {
        float[,,] maps = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        TerrainLayer[] layers = data.terrainLayers;
        var weights = new Dictionary<TerrainLayer, float[,]>();
        for (int l = 0; l < layers.Length; l++)
        {
            var channel = new float[data.alphamapHeight, data.alphamapWidth];
            for (int y = 0; y < data.alphamapHeight; y++)
            {
                for (int x = 0; x < data.alphamapWidth; x++)
                {
                    channel[y, x] = maps[y, x, l];
                }
            }

            weights[layers[l]] = channel;
        }

        return weights;
    }

    private static float Difference(float[,] a, float[,] b)
    {
        float most = 0f;
        for (int y = 0; y < a.GetLength(0); y++)
        {
            for (int x = 0; x < a.GetLength(1); x++)
            {
                most = Mathf.Max(most, Mathf.Abs(a[y, x] - b[y, x]));
            }
        }

        return most;
    }

    private static float Max(float[,] channel) => channel.Cast<float>().DefaultIfEmpty(0f).Max();
}
