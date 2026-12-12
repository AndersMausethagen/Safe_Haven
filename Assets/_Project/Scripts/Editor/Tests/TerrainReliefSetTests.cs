using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One set of height maps for the tiles of a world (<see cref="TerrainReliefSet"/>, Docs/HavenWorldMapPlan_2026-12-11.md step 3.4): two
/// small terrains that share a ground, in a preview scene and a throwaway folder.
/// </summary>
public class TerrainReliefSetTests
{
    private string folder;
    private Scene scene;
    private readonly List<GameObject> made = new List<GameObject>();

    [SetUp]
    public void SetUp()
    {
        if (!SystemInfo.supportsTessellationShaders)
        {
            Assert.Ignore("Hardware tessellation is required.");
        }

        folder = "Assets/__TerrainReliefTest_" + System.Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
        scene = EditorSceneManager.NewPreviewScene();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in made)
        {
            if (go == null) continue;
            foreach (Component component in go.GetComponents<Component>()) Undo.ClearUndo(component);
            Undo.ClearUndo(go);
            Object.DestroyImmediate(go);
        }

        made.Clear();
        if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
        if (folder != null) AssetDatabase.DeleteAsset(folder);
    }

    // A ground whose height is one value all over (its mask's blue).
    private TerrainLayer Ground(string name, float height)
    {
        var mask = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
        Fill(mask, height);
        AssetDatabase.CreateAsset(mask, $"{folder}/{name} Mask.asset");
        var layer = new TerrainLayer { maskMapTexture = mask };
        AssetDatabase.CreateAsset(layer, $"{folder}/{name}.terrainlayer");
        return layer;
    }

    private static void Fill(Texture2D mask, float height)
    {
        var pixels = new Color[mask.width * mask.height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(0f, 0f, height, 0f);
        mask.SetPixels(pixels);
        mask.Apply();
    }

    private Terrain Tile(string name, TerrainReliefSet set, params TerrainLayer[] layers)
    {
        var data = new TerrainData { heightmapResolution = 33, size = new Vector3(8f, 2f, 8f), terrainLayers = layers };
        AssetDatabase.CreateAsset(data, $"{folder}/{name}.asset");
        GameObject go = Terrain.CreateTerrainGameObject(data);
        made.Add(go);
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<TerrainSurface>().Relief = set;
        return go.GetComponent<Terrain>();
    }

    // The height a tile's layer reads: the middle of the slice its baked settings name.
    private static float HeightOf(Terrain tile, int layer)
    {
        Material material = tile.materialTemplate;
        var settings = (Texture2D)material.GetTexture("_DisplacementLayers");
        int slice = Mathf.RoundToInt(settings.GetPixel(layer, 2).b) - 1;
        Assert.GreaterOrEqual(slice, 0, "the layer names its slice in the shared set");
        var masks = (Texture2DArray)material.GetTexture("_DisplacementMasks");
        return Mathf.HalfToFloat(masks.GetPixelData<ushort>(0, slice)[masks.width * masks.height / 2]);
    }

    [Test]
    public void TilesOfOneWorld_KeepEachGroundsHeightsOnce_AndEachReadsItsOwnGrounds()
    {
        TerrainLayer moss = Ground("Moss", 0.2f), rock = Ground("Rock", 0.8f), snow = Ground("Snow", 0.55f);
        TerrainReliefSet set = TerrainReliefBaker.EnsureSet($"{folder}/World Displacement Masks.asset");
        Terrain west = Tile("West", set, moss, rock), east = Tile("East", set, rock, snow);
        TerrainDisplacementEditor.Apply(west);
        TerrainDisplacementEditor.Apply(east);

        Assert.AreEqual(3, set.Slices.Count, "three grounds between the two tiles");
        Assert.AreEqual(3, set.Masks.depth);
        Assert.AreSame(west.materialTemplate.GetTexture("_DisplacementMasks"), east.materialTemplate.GetTexture("_DisplacementMasks"), "one array, still the first tile's after it grew");
        Assert.AreEqual(0.2f, HeightOf(west, 0), 0.01f, "west's moss");
        Assert.AreEqual(0.8f, HeightOf(west, 1), 0.01f, "west's rock");
        Assert.AreEqual(0.8f, HeightOf(east, 0), 0.01f, "east's rock, its first layer");
        Assert.AreEqual(0.55f, HeightOf(east, 1), 0.01f, "east's snow");
        Assert.IsNull(AssetDatabase.LoadAssetAtPath<Texture2DArray>($"{folder}/West Displacement Masks.asset"), "and no array of its own");

        // The small copies of the heights too: the far ground reads them (GetMip in the shader).
        Assert.Greater(set.Masks.mipmapCount, 1);
        Assert.AreEqual(0.55f, Mathf.HalfToFloat(set.Masks.GetPixelData<ushort>(set.Masks.mipmapCount - 1, 2)[0]), 0.01f, "the last slice's smallest mip");
    }

    [Test]
    public void AGroundAddedLater_MovesNoOtherGround_AndAChangedMapIsReadAgain()
    {
        TerrainLayer moss = Ground("Moss", 0.2f), rock = Ground("Rock", 0.8f), snow = Ground("Snow", 0.55f);
        string path = $"{folder}/World Displacement Masks.asset";
        TerrainReliefSet set = TerrainReliefBaker.EnsureSet(path);
        Terrain west = Tile("West", set, moss, rock), east = Tile("East", set, snow);
        TerrainDisplacementEditor.Apply(west);
        TerrainDisplacementEditor.Apply(east);

        // West paints a new ground in before the others: its layers shift, the slices do not.
        TerrainLayer mud = Ground("Mud", 0.35f);
        west.terrainData.terrainLayers = new[] { mud, moss, rock };
        TerrainDisplacementEditor.Apply(west);
        Assert.AreEqual(4, set.Slices.Count);
        Assert.AreEqual(0.35f, HeightOf(west, 0), 0.01f, "the new ground");
        Assert.AreEqual(0.2f, HeightOf(west, 1), 0.01f);
        Assert.AreEqual(0.8f, HeightOf(west, 2), 0.01f);
        Assert.AreEqual(0.55f, HeightOf(east, 0), 0.01f, "the other tile, not set up again, still reads its snow");

        // The rock's map drawn over: read again when either tile is refreshed, in the slice it had.
        var mask = rock.maskMapTexture;
        Fill(mask, 0.6f);
        EditorUtility.SetDirty(mask);
        AssetDatabase.SaveAssetIfDirty(mask);
        TerrainDisplacementEditor.Apply(west);
        Assert.AreEqual(4, set.Slices.Count);
        Assert.AreEqual(0.6f, HeightOf(west, 2), 0.01f, "the rock's new heights");

        // What is on disk is what was baked.
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Assert.AreEqual(0.6f, HeightOf(west, 2), 0.01f, "saved, not only in memory");
        Assert.AreEqual(0.55f, HeightOf(east, 0), 0.01f);
    }

    [Test]
    public void TheSameMap_AtAnotherContrast_IsAnotherSlice()
    {
        TerrainLayer rock = Ground("Rock", 0.8f);
        TerrainReliefSet set = TerrainReliefBaker.EnsureSet($"{folder}/World Displacement Masks.asset");
        Terrain west = Tile("West", set, rock), east = Tile("East", set, rock);
        TerrainDisplacementEditor.Apply(west);
        TerrainDisplacementEditor.Apply(east);
        east.GetComponent<TerrainSurface>().Profile.Find(rock).contrast = 0.5f;
        TerrainDisplacementEditor.Apply(east);
        Assert.AreEqual(0.8f, HeightOf(west, 0), 0.01f);
        Assert.AreEqual(0.65f, HeightOf(east, 0), 0.01f, "half the spread round the middle");
    }
}
