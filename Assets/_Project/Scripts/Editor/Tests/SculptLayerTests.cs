using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Sculpt layers: Keep takes the sculpting made since Sculpt here into the layer and puts the terrain back (so it
/// is never folded into the ground as a hand edit), automatic builds wait meanwhile, and the build lays the sculpting on
/// at the layer's strength and wherever the layer is moved. On a flat terrain far from anything, in the test runner's
/// own scene.</summary>
public sealed class SculptLayerTests
{
    private static readonly Vector3 Origin = new Vector3(3000f, 0f, 3000f);
    private readonly List<Object> made = new List<Object>();
    private Terrain terrain;
    private TerrainData data;
    private SculptLayerFeature layer;
    private SculptData sculpt;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        data = new TerrainData { heightmapResolution = 129 };
        data.size = new Vector3(128f, 40f, 128f);
        var flat = new float[129, 129];
        for (int y = 0; y < 129; y++) for (int x = 0; x < 129; x++) flat[y, x] = 10f / 40f;
        data.SetHeights(0, 0, flat);
        GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = Origin - new Vector3(64f, 0f, 64f);
        terrain = terrainObject.GetComponent<Terrain>();
        made.Add(terrainObject);
        made.Add(data);
        var go = new GameObject("Test Sculpt Layer", typeof(SplineContainer));
        go.SetActive(false); // built by hand here, not by the World Builder
        go.transform.position = Origin + Vector3.up * 10f;
        made.Add(go);
        layer = go.AddComponent<SculptLayerFeature>();
        sculpt = ScriptableObject.CreateInstance<SculptData>(); // in memory: Keep writes no asset
        made.Add(sculpt);
        layer.Configure(new Vector2(20f, 20f), sculpt);
    }

    [TearDown]
    public void TearDown()
    {
        SculptSession.Cancel();
        // Undo records go before the objects do (one left pointing at a destroyed object crashed the Editor when the
        // test runner reverted it).
        foreach (Object o in made)
        {
            if (o is GameObject go && go != null)
            {
                foreach (Component c in go.GetComponentsInChildren<Component>(true)) UnityEditor.Undo.ClearUndo(c);
                UnityEditor.Undo.ClearUndo(go);
            }
            else if (o != null)
            {
                UnityEditor.Undo.ClearUndo(o);
            }
        }

        foreach (Object o in made)
        {
            if (o != null) Object.DestroyImmediate(o);
        }

        made.Clear();
    }

    private float GroundAt(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;

    // A 3 m bump at the layer's middle, as the terrain tools would raise it.
    private void SculptBump()
    {
        float[,] heights = data.GetHeights(0, 0, 129, 129);
        for (int y = 60; y <= 68; y++)
        {
            for (int x = 60; x <= 68; x++)
            {
                heights[y, x] = 13f / 40f;
            }
        }

        data.SetHeights(0, 0, heights);
    }

    private float BuiltAt(float x, float z)
    {
        var heightLayer = new HeightLayer(terrain, new RectInt(0, 0, 129, 129));
        for (int i = 0; i < heightLayer.Values.Length; i++) heightLayer.Base[i] = heightLayer.Values[i] = heightLayer.Original[i] = 10f;
        FeatureBuilder builder = FeatureBuilder.For(layer);
        builder.Prepare(new WorldSampler(new List<HeightLayer> { heightLayer }));
        builder.Heights(heightLayer);
        return heightLayer.Get(Mathf.RoundToInt(x - Origin.x + 64f), Mathf.RoundToInt(z - Origin.z + 64f));
    }

    [Test]
    public void KeepTakesTheSculptingIntoTheLayerAndPutsTheGroundBack()
    {
        bool pausedBefore = WorldBuilder.Paused;
        Assert.IsTrue(SculptSession.Start(layer));
        Assert.IsTrue(WorldBuilder.Paused, "automatic builds wait while sculpting");
        SculptBump();
        Assert.Greater(SculptSession.Keep(), 10, "samples changed");
        Assert.AreEqual(pausedBefore, WorldBuilder.Paused, "and go on after");
        Assert.AreEqual(10f, GroundAt(Origin.x, Origin.z), 0.01f, "the terrain as it was: never a hand edit");
        Assert.AreEqual(3f, sculpt.At(Vector2.zero), 0.05f, "the bump kept in the layer");
        Assert.AreEqual(13f, BuiltAt(Origin.x, Origin.z), 0.05f, "the build lays it on again");
    }

    [Test]
    public void CancelKeepsNothing()
    {
        SculptSession.Start(layer);
        SculptBump();
        SculptSession.Cancel();
        Assert.AreEqual(10f, GroundAt(Origin.x, Origin.z), 0.01f, "the ground back");
        Assert.IsTrue(sculpt.IsEmpty, "nothing kept");
        Assert.IsNull(SculptSession.Active);
    }

    [Test]
    public void TheSculptingFollowsTheLayerAtItsStrength()
    {
        SculptSession.Start(layer);
        SculptBump();
        SculptSession.Keep();

        var serialized = new UnityEditor.SerializedObject(layer);
        serialized.FindProperty("strength").floatValue = 0.5f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreEqual(11.5f, BuiltAt(Origin.x, Origin.z), 0.05f, "half as high at half strength");

        layer.transform.position += new Vector3(8f, 0f, 0f);
        Assert.AreEqual(11.5f, BuiltAt(Origin.x + 8f, Origin.z), 0.05f, "moved with the layer");
        Assert.AreEqual(10f, BuiltAt(Origin.x - 6f, Origin.z), 0.05f, "and gone from where it was");
    }

    [Test]
    public void ABuildDuringASessionKeepsTheStrokesInTheLayerFirst()
    {
        SculptSession.Start(layer);
        SculptBump();
        WorldBuilder.BuildChanged(false); // Build Now, mid-session
        Assert.IsNull(SculptSession.Active, "the session was kept");
        Assert.AreEqual(3f, sculpt.At(Vector2.zero), 0.05f, "into the layer");
        Assert.AreEqual(10f, GroundAt(Origin.x, Origin.z), 0.01f, "not left in the ground to be folded in as a hand edit");
    }

    [Test]
    public void ALayerTooWeakToShowItCannotBeSculptedInto()
    {
        var serialized = new UnityEditor.SerializedObject(layer);
        serialized.FindProperty("strength").floatValue = 0.01f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.IsFalse(SculptSession.Start(layer));
        Assert.IsNull(SculptSession.Active);
    }

    [Test]
    public void ADuplicatedLayerKeepsIntoDataOfItsOwn()
    {
        var copy = Object.Instantiate(layer.gameObject);
        made.Add(copy);
        SculptLayerFeature twin = copy.GetComponent<SculptLayerFeature>();
        Assert.AreSame(sculpt, twin.Data, "the copy shares the data at first");
        SculptSession.Start(layer);
        SculptBump();
        SculptSession.Keep();
        Assert.AreNotSame(sculpt, layer.Data, "Keep gave the sculpted layer its own");
        made.Add(layer.Data);
        Assert.IsTrue(sculpt.IsEmpty, "the twin's data untouched");
        Assert.AreEqual(3f, layer.Data.At(Vector2.zero), 0.05f);
    }

    [Test]
    public void OnlyTheSculptedRectangleIsStored()
    {
        SculptSession.Start(layer);
        SculptBump(); // 8 m across in a 20 m layer
        SculptSession.Keep();
        Assert.Less(sculpt.Width * sculpt.Height, 15 * 15, "the bump and a margin, not the whole layer");
        Assert.AreEqual(3f, sculpt.At(Vector2.zero), 0.05f);
        Assert.AreEqual(0f, sculpt.At(new Vector2(9f, 9f)), 1e-4f, "nothing out at the corner");
    }

    [Test]
    public void BakingPutsTheSculptingIntoTheGroundAndEmptiesTheLayer()
    {
        SculptSession.Start(layer);
        SculptBump();
        SculptSession.Keep();

        // An empty record of the ground: Bake builds the terrain first, which records the ground (10 m) under what shows.
        var world = terrain.gameObject.AddComponent<WorldTerrain>();
        var stash = ScriptableObject.CreateInstance<WorldTerrainStash>();
        made.Add(stash);
        world.Stash = stash;
        int cell = 64 * 129 + 64;
        layer.gameObject.SetActive(true); // a switched-off layer shows nothing to bake (and refuses)
        Assert.Greater(SculptSession.Bake(layer), 10, "cells took it");
        Assert.IsTrue(sculpt.IsEmpty, "the layer emptied");
        Assert.IsTrue(stash.TryGetHeight(cell, out float ground, out _));
        Assert.AreEqual(13f, ground * 40f, 0.05f, "the bump in the ground itself now");
    }

    [Test]
    public void ASwitchedOffLayerIsNotBakedAndKeepsItsSculpting()
    {
        SculptSession.Start(layer);
        SculptBump();
        SculptSession.Keep();
        Assert.AreEqual(0, SculptSession.Bake(layer), "inactive: nothing shows, nothing baked");
        Assert.IsFalse(sculpt.IsEmpty, "and nothing lost");
    }
}
