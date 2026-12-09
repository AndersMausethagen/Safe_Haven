using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The Biome Brush on a small flat terrain made for the test: plants and ground where it paints, nothing away
/// from water for a bank biome, and erasing what it grew.</summary>
public sealed class BiomeBrushTests
{
    private const string Folder = BiomeBrush.Folder;
    private GameObject terrainObject;
    private TerrainData data;

    [SetUp]
    public void MakeTerrain()
    {
        data = new TerrainData { heightmapResolution = 65, alphamapResolution = 64 };
        data.size = new Vector3(64f, 20f, 64f);
        data.SetDetailResolution(64, 16);
        TerrainLayer start = AssetDatabase.LoadAssetAtPath<BiomePreset>(Folder + "/Misty Woods Floor.asset").ground;
        data.terrainLayers = new[] { start };
        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = new Vector3(5000f, 0f, 5000f); // clear of anything in the open scene
        Physics.SyncTransforms();
    }

    [TearDown]
    public void RemoveTerrain()
    {
        Object.DestroyImmediate(terrainObject);
        Object.DestroyImmediate(data);
    }

    private Terrain Terrain => terrainObject.GetComponent<Terrain>();
    private Vector3 Middle => terrainObject.transform.position + new Vector3(32f, 0f, 32f);

    private static BiomePreset Preset(string name) => AssetDatabase.LoadAssetAtPath<BiomePreset>($"{Folder}/{name}.asset");

    private int Plants(BiomePreset biome)
    {
        int total = 0;
        foreach (BiomePreset.Detail detail in biome.details)
        {
            int index = System.Array.FindIndex(data.detailPrototypes, p => p.prototype == detail.prefab);
            if (index < 0) continue;
            int[,] cells = data.GetDetailLayer(0, 0, data.detailResolution, data.detailResolution, index);
            foreach (int cell in cells) total += cell;
        }

        return total;
    }

    [Test]
    public void TheMeadow_GrowsItsPlantsAndLaysItsGround_UnderTheBrushOnly()
    {
        BiomePreset meadow = Preset("Haven Meadow");
        BiomeBrush.PaintPlants(Terrain, meadow, Middle, 8f, 1f, false, new System.Random(3));
        BiomeBrush.PaintGround(Terrain, meadow, Middle, 8f, 1f);

        Assert.Greater(Plants(meadow), 20, "short grass and the rest grow");
        int grass = System.Array.FindIndex(data.detailPrototypes, p => p.prototype == meadow.details[0].prefab);
        Assert.AreEqual(0, data.GetDetailLayer(0, 0, 8, 8, grass).Cast<int>().Sum(), "nothing far outside the brush");

        int layer = System.Array.IndexOf(data.terrainLayers, meadow.ground);
        Assert.GreaterOrEqual(layer, 0, "its ground layer was added");
        float[,,] maps = data.GetAlphamaps(32, 32, 1, 1);
        Assert.Greater(maps[0, 0, layer], 0.3f, "its ground is laid in the middle");
        float sum = 0f;
        for (int l = 0; l < data.alphamapLayers; l++) sum += maps[0, 0, l];
        Assert.AreEqual(1f, sum, 0.01f, "the weights still add up");
    }

    [Test]
    public void ABankBiome_PaintsNothingAwayFromWater()
    {
        BiomePreset bank = Preset("Riverbank");
        Assert.Greater(bank.nearWater, 0f);
        BiomeBrush.PaintPlants(Terrain, bank, Middle, 8f, 1f, false, new System.Random(3));
        Assert.AreEqual(0, Plants(bank));
    }

    [Test]
    public void Erasing_ClearsTheBiomesPlants()
    {
        BiomePreset floor = Preset("Misty Woods Floor");
        BiomeBrush.PaintPlants(Terrain, floor, Middle, 8f, 1f, false, new System.Random(3));
        Assert.Greater(Plants(floor), 0);
        BiomeBrush.PaintPlants(Terrain, floor, Middle, 10f, 0f, true, new System.Random(3));
        Assert.AreEqual(0, Plants(floor));
    }

    // Review round 3: a stroke recorded the whole terrain for undo (some 20 MB a stroke in the Haven); now the rectangle
    // it changed, its untouched blocks inside that rectangle left as they are.
    [Test]
    public void AStroke_IsUndoneAndRedoneExactly_ByTheRectangleItChanged()
    {
        data.alphamapResolution = 256;
        data.SetDetailResolution(256, 16);
        BiomePreset meadow = Preset("Haven Meadow");
        BiomeBrush.EnsureLayer(data, meadow.ground);
        int[] plants = meadow.details.Where(d => d.prefab != null).Select(d => BiomeBrush.EnsureDetail(data, d.prefab)).ToArray();
        Assume.That(plants.All(i => i >= 0), "the meadow's plants go on the terrain");
        float[,,] mapsBefore = data.GetAlphamaps(0, 0, 256, 256);
        int[][,] plantsBefore = plants.Select(i => data.GetDetailLayer(0, 0, 256, 256, i)).ToArray();

        var random = new System.Random(5);
        Undo.IncrementCurrentGroup();
        var kept = new BiomeStrokeUndo(data, plants);
        try
        {
            foreach (Vector3 at in new[] { Middle + new Vector3(-23f, 0f, 0f), Middle + new Vector3(23f, 0f, 0f) }) // two blocks untouched between
            {
                BiomeBrush.CellRect(Terrain, at, 6f, data.alphamapResolution, out RectInt paint);
                BiomeBrush.CellRect(Terrain, at, 6f, data.detailResolution, out RectInt grown);
                kept.Touch(paint, grown);
                BiomeBrush.PaintGround(Terrain, meadow, at, 6f, 1f);
                BiomeBrush.PaintPlants(Terrain, meadow, at, 6f, 1f, false, random);
            }

            long whole = (long)mapsBefore.Length * sizeof(float) + plantsBefore.Sum(p => (long)p.Length * sizeof(int));
            Assert.AreEqual(whole / 4, kept.Kept, "4 of the 16 blocks were kept, not the whole terrain");
            kept.Record("Biome Paint (test)");
            float[,,] mapsAfter = data.GetAlphamaps(0, 0, 256, 256);
            int[][,] plantsAfter = plants.Select(i => data.GetDetailLayer(0, 0, 256, 256, i)).ToArray();
            CollectionAssert.AreNotEqual(mapsBefore, mapsAfter, "the stroke painted");

            Undo.PerformUndo();
            CollectionAssert.AreEqual(mapsBefore, data.GetAlphamaps(0, 0, 256, 256), "the ground as it was");
            for (int i = 0; i < plants.Length; i++) CollectionAssert.AreEqual(plantsBefore[i], data.GetDetailLayer(0, 0, 256, 256, plants[i]), "the plants as they were");

            Undo.PerformRedo();
            CollectionAssert.AreEqual(mapsAfter, data.GetAlphamaps(0, 0, 256, 256), "painted again");
            for (int i = 0; i < plants.Length; i++) CollectionAssert.AreEqual(plantsAfter[i], data.GetDetailLayer(0, 0, 256, 256, plants[i]));
        }
        finally
        {
            PaintUndoStep.Forget(data);
            Undo.ClearUndo(data); // the test's layer and plants added: nothing left on the undo list
        }
    }

    // Review round 3, 4: the Biome brush shows where it would lay its ground, as the Scatter brush does: a bank biome on
    // dry ground is refused all over; the meadow on open ground refuses nothing, so no dots.
    [Test]
    public void TheDots_SayWhereTheBiomeGoes()
    {
        Assume.That(BrushFilter.On, Is.False, "the brush filters off");
        var currentField = typeof(BiomeBrush).GetField("current", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        object open = currentField.GetValue(null); // an open Biome Brush window stays the World panel's brush
        var brush = ScriptableObject.CreateInstance<BiomeBrush>();
        try
        {
            brush.Use(Preset("Riverbank"), 6f);
            brush.UpdateDots(Terrain, Middle);
            Assert.Greater(brush.DotsRefused, 50, "no water near: red all over");
            Assert.AreEqual(0, brush.DotsAllowed);

            brush.Use(Preset("Haven Meadow"), 6f);
            brush.UpdateDots(Terrain, Middle);
            Assert.AreEqual(0, brush.DotsRefused + brush.DotsAllowed, "nothing refused: no dots");
        }
        finally
        {
            Object.DestroyImmediate(brush);
            currentField.SetValue(null, open);
        }
    }

    // The review: an erase added the biome's missing plants to clear them (and recorded the whole terrain to do it).
    [Test]
    public void Erasing_AddsNoPlantTheTerrainLacks()
    {
        BiomePreset floor = Preset("Misty Woods Floor");
        int before = data.detailPrototypes.Length;
        BiomeBrush.PaintPlants(Terrain, floor, Middle, 8f, 0f, true, new System.Random(3));
        Assert.AreEqual(before, data.detailPrototypes.Length);
    }
}
