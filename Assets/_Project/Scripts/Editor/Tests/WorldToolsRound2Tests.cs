using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>The World Tools round-2 fixes (2026-12-10): ground painted with a layer the terrain had not painted yet.</summary>
public sealed class WorldToolsRound2Tests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown() => TestCleanup.Destroy(created);

    // The one-pass terrain gave slots only to layers with paint, and a stroke did not bind again: the first stroke of an
    // unpainted layer (the Haven's Mossy Ground) drew black.
    [Test]
    public void AStrokeOfAnUnpaintedLayer_GivesItASlotInTheOnePassTerrain()
    {
        Terrain terrain = MakeTerrain(6, out TerrainData data);
        var surface = terrain.gameObject.AddComponent<TerrainSurface>();
        surface.Apply();
        var block = new MaterialPropertyBlock();
        terrain.GetSplatMaterialPropertyBlock(block);
        Assert.AreEqual(1f, block.GetFloat("_WorldAllLayers"), "canary: the terrain draws in one pass");
        Assert.AreEqual(5f, block.GetFloat("_WorldSlotCount"), "canary: the unpainted sixth layer has no slot");

        var stroke = new float[4, 4, 6];
        for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) stroke[y, x, 5] = 1f;
        data.SetAlphamaps(8, 8, stroke);
        // The brush's own callback, as a synced stroke sends it (SetAlphamaps may or may not send one itself).
        typeof(TerrainSurface).GetMethod("OnTextureChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(surface, new object[] { terrain, TerrainData.AlphamapTextureName, new RectInt(8, 8, 4, 4), true });

        terrain.GetSplatMaterialPropertyBlock(block);
        Assert.AreEqual(6f, block.GetFloat("_WorldSlotCount"), "the newly painted layer took a slot");
    }

    [Test]
    public void PaintedTwin_IsAPaintedLayerThatLooksTheSame_NeverAnUnpaintedOrDifferentOne()
    {
        Terrain terrain = MakeTerrain(3, out TerrainData data);
        TerrainLayer[] layers = data.terrainLayers;
        var copy = new TerrainLayer { diffuseTexture = layers[1].diffuseTexture, tileSize = layers[1].tileSize, name = "Copy" };
        created.Add(copy);
        bool[] painted = { true, true, false };
        Assert.AreEqual(layers[1], GroundLayerPainter.PaintedTwin(data, painted, copy));
        Assert.IsNull(GroundLayerPainter.PaintedTwin(data, new[] { true, false, false }, copy), "an unpainted look-alike is no help");
        copy.tileSize = layers[1].tileSize * 2f;
        Assert.IsNull(GroundLayerPainter.PaintedTwin(data, painted, copy), "tiled differently, it does not look the same");
    }

    // The Haven's twin layers (2026-12-10): Old Moss is not painted yet; Lush Moss and Cedar Moss, painted, wear the same
    // textures, tint and tiling (Mossy Ground's only twin, Cedar Rock, is unpainted too: it becomes a 15th layer, with a warning).
    [Test]
    public void TheHavensOldMoss_IsPaintedAsAPaintedTwinThatLooksTheSame()
    {
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/_Project/Art/Terrain/SafeHaven/Haven World Terrain.asset");
        Assert.IsNotNull(data);
        bool[] painted = TerrainSurface.PaintedLayers(data);
        TerrainLayer moss = data.terrainLayers.FirstOrDefault(l => l != null && l.name == "Haven Old Moss");
        Assert.IsNotNull(moss, "the Haven has Old Moss");
        TerrainLayer twin = GroundLayerPainter.PaintedTwin(data, painted, moss);
        int index = System.Array.IndexOf(data.terrainLayers, moss);
        Assert.IsTrue(painted[index] || twin != null && (twin.name == "Haven Lush Moss" || twin.name == "Cedar Moss"),
            $"Old Moss is painted, or its twin is Lush Moss or Cedar Moss (got {(twin != null ? twin.name : "none")})");
    }

    // Each water asked only inside its own box: the same mask as asking every water about every cell (6.3 s in the Haven).
    [Test]
    public void TheDryMask_IsTheSameAsAskingEveryWaterEverywhere()
    {
        Terrain terrain = Object.FindObjectsByType<Terrain>().FirstOrDefault(t => t.GetComponent<GrassTerrainColour>() != null);
        if (terrain == null || Object.FindObjectsByType<WaterSurface>().Length == 0)
        {
            Assert.Ignore("needs an open scene with a grass terrain and water (the Haven)");
        }

        bool[] fast = GrassSetup.DryMask(terrain), every = GrassSetup.DryMaskEveryCell(terrain);
        Assert.Greater(every.Count(d => !d), 0, "canary: some ground is under water");
        Assert.AreEqual(0, Enumerable.Range(0, every.Length).Count(i => fast[i] != every[i]), "cells where the masks differ");
    }

    // Item 4 (the user, 12-09: "low poly trees and neon green trees instead of what we actually spawn"): no palette or
    // biome paints the first low-poly forest or the generated oaks any more.
    [Test]
    public void NoPaletteOrBiome_PaintsTheOldLowPolyForestOrTheGeneratedOaks()
    {
        string[] old = { "Assets/_Project/Art/Forest/Prefabs/", "Assets/_Project/Models/Generated/Vegetation/" };
        var found = new List<string>();
        var palettes = UnityEditor.AssetDatabase.FindAssets("t:ScatterPalette").Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<ScatterPalette>(UnityEditor.AssetDatabase.GUIDToAssetPath(g))).ToList();
        Assert.Greater(palettes.Count, 10, "canary: the palettes are found");
        foreach (ScatterPalette palette in palettes)
        {
            foreach (ScatterPalette.Entry entry in palette.entries.Where(e => e.prefab != null))
            {
                string path = UnityEditor.AssetDatabase.GetAssetPath(entry.prefab);
                if (old.Any(path.StartsWith)) found.Add($"{palette.name}: {entry.prefab.name}");
            }
        }

        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:BiomePreset"))
        {
            var biome = UnityEditor.AssetDatabase.LoadAssetAtPath<BiomePreset>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            foreach (BiomePreset.Detail detail in biome.details.Where(d => d.prefab != null))
            {
                if (old.Any(UnityEditor.AssetDatabase.GetAssetPath(detail.prefab).StartsWith)) found.Add($"{biome.name}: {detail.prefab.name}");
            }
        }

        CollectionAssert.IsEmpty(found);
    }

    [Test]
    public void APalettesTile_DropsTheWordsItsGroupShares()
    {
        Assert.AreEqual("Haven Lake ", ScatterBrush.SharedWords(new[] { "Haven Lake Trees", "Haven Lake Young Trees", "Haven Lake Ferns" }));
        Assert.AreEqual("", ScatterBrush.SharedWords(new[] { "Haven Trees", "Forage" }));
        Assert.AreEqual("", ScatterBrush.SharedWords(new[] { "Haven Lake" }), "one name keeps all its words");
        Assert.AreEqual("Haven ", ScatterBrush.SharedWords(new[] { "Haven Lake", "Haven Lake Trees" }), "a name never loses its last word");
    }

    // Item 3: Ctrl + wheel sets the density, within its range.
    [Test]
    public void CtrlWheel_MakesTheBrushDenserOrSparser_WithinItsRange()
    {
        ScatterBrush brush = ScriptableObject.CreateInstance<ScatterBrush>();
        created.Add(brush);
        var densify = typeof(ScatterBrush).GetMethod("Densify", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var perHundred = typeof(ScatterBrush).GetField("perHundred", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        float start = (float)perHundred.GetValue(brush);
        densify.Invoke(brush, new object[] { 1f });
        Assert.Greater((float)perHundred.GetValue(brush), start, "denser");
        for (int i = 0; i < 100; i++) densify.Invoke(brush, new object[] { 1f });
        Assert.AreEqual(400f, (float)perHundred.GetValue(brush), 1e-3f, "up to 400 per 100 m²");
        for (int i = 0; i < 100; i++) densify.Invoke(brush, new object[] { -1f });
        Assert.AreEqual(0.1f, (float)perHundred.GetValue(brush), 1e-4f, "down to 0.1");
    }

    // A terrain with the World shader and n layers, each with a texture of its own; every layer but the last painted somewhere.
    private Terrain MakeTerrain(int count, out TerrainData data)
    {
        Shader shader = Shader.Find("Safe Haven/Terrain (World)");
        Assert.IsNotNull(shader, "the World terrain shader");
        var material = new Material(shader);
        created.Add(material);
        data = new TerrainData { alphamapResolution = 33, size = new Vector3(32f, 10f, 32f) };
        created.Add(data);
        var layers = new TerrainLayer[count];
        for (int i = 0; i < count; i++)
        {
            var texture = new Texture2D(4, 4);
            created.Add(texture);
            layers[i] = new TerrainLayer { diffuseTexture = texture, tileSize = new Vector2(4f, 4f), name = "Layer " + i };
            created.Add(layers[i]);
        }

        data.terrainLayers = layers;
        int size = data.alphamapResolution;
        var weights = new float[size, size, count];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) weights[y, x, Mathf.Min(count - 2, x / 6)] = 1f;
        data.SetAlphamaps(0, 0, weights);
        GameObject go = Terrain.CreateTerrainGameObject(data);
        created.Add(go);
        var terrain = go.GetComponent<Terrain>();
        terrain.materialTemplate = material;
        return terrain;
    }
}
