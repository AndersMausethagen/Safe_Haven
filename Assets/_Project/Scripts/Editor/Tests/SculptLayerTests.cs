using System.Linq;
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
    private Object[] selectedBefore;
    private SculptLayerFeature activeBefore;
    private bool pausedBefore;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        activeBefore = ActiveSculptLayer.Layer;
        pausedBefore = WorldBuilder.Paused;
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
        ActiveSculptLayer.Layer = activeBefore; // the user's own active layer, if any, back
        WorldBuilder.Paused = pausedBefore;
        if (selectedBefore != null) UnityEditor.Selection.objects = selectedBefore;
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

    [Test]
    public void PaintIsKeptInTheLayerAndLaidOnAgainAtItsStrength()
    {
        var grass = new TerrainLayer { name = "Test Grass" };
        var rock = new TerrainLayer { name = "Test Rock" };
        made.Add(grass);
        made.Add(rock);
        data.terrainLayers = new[] { grass, rock };
        int size = data.alphamapResolution;
        var all = new float[size, size, 2];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) all[y, x, 0] = 1f; // grass everywhere
        data.SetAlphamaps(0, 0, all);

        SculptSession.Start(layer);
        int middle = size / 2;
        var patch = new float[6, 6, 2];
        for (int y = 0; y < 6; y++) for (int x = 0; x < 6; x++) patch[y, x, 1] = 1f; // rock painted in the middle
        data.SetAlphamaps(middle - 3, middle - 3, patch);
        SculptSession.Keep();

        Assert.AreEqual(1f, data.GetAlphamaps(middle, middle, 1, 1)[0, 0, 0], 1e-3f, "the terrain's paint put back");
        Assert.IsTrue(sculpt.HasPaint, "the painting kept in the layer");
        Assert.IsTrue(sculpt.PaintLayers.Contains(rock));

        var paint = new PaintLayer(terrain, new RectInt(0, 0, size, size));
        FeatureBuilder builder = FeatureBuilder.For(layer);
        builder.Prepare(new WorldSampler(new List<HeightLayer>()));
        builder.Paint(paint);
        int cell = paint.IndexOf(middle, middle) * paint.Layers;
        Assert.AreEqual(1f, paint.Values[cell + 1], 0.05f, "the build paints the rock again");
        int edge = paint.IndexOf(2, 2) * paint.Layers;
        Assert.AreEqual(0f, paint.Values[edge + 1], 1e-3f, "and nowhere it was not painted");
    }

    [Test]
    public void PaintingWithALayerNewToTheTerrainIsKeptAndTheTerrainGoesBack()
    {
        var grass = new TerrainLayer { name = "Test Grass" };
        var rock = new TerrainLayer { name = "Test New Rock" };
        made.Add(grass);
        made.Add(rock);
        data.terrainLayers = new[] { grass };
        int size = data.alphamapResolution;
        var all = new float[size, size, 1];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) all[y, x, 0] = 1f;
        data.SetAlphamaps(0, 0, all);

        SculptSession.Start(layer);
        data.terrainLayers = new[] { grass, rock }; // as the Paint Texture tool adds the layer it paints with
        int middle = size / 2;
        var patch = new float[6, 6, 2];
        for (int y = 0; y < 6; y++) for (int x = 0; x < 6; x++) patch[y, x, 1] = 1f;
        data.SetAlphamaps(middle - 3, middle - 3, patch);
        SculptSession.Keep();

        float[,,] after = data.GetAlphamaps(middle, middle, 1, 1);
        Assert.AreEqual(1f, after[0, 0, 0], 1e-3f, "grass back in the middle");
        Assert.AreEqual(0f, after[0, 0, 1], 1e-3f, "the new layer's stroke gone from the terrain");
        Assert.IsTrue(sculpt.PaintLayers.Contains(rock), "and kept in the layer");
    }

    [Test]
    public void KeepWithNothingSculptedMakesNoDataAndBuildsNothing()
    {
        layer.Configure(new Vector2(20f, 20f), null);
        Assert.IsTrue(SculptSession.Start(layer));
        Assert.AreEqual(0, SculptSession.Keep());
        Assert.IsNull(layer.Data, "no sculpt asset made for a session with no strokes (the active layer opens one per terrain selection)");
    }

    [Test]
    public void KeepWithNothingSculptedLeavesWhatTheLayerKeptUntouched()
    {
        SculptSession.Start(layer);
        SculptBump();
        SculptSession.Keep();
        float kept = sculpt.At(new Vector2(3.3f, -2.7f)), middle = sculpt.At(Vector2.zero);
        Assert.IsTrue(SculptSession.Start(layer));
        Assert.AreEqual(0, SculptSession.Keep());
        Assert.AreEqual(kept, sculpt.At(new Vector2(3.3f, -2.7f)), "not resampled");
        Assert.AreEqual(middle, sculpt.At(Vector2.zero));
    }

    [Test]
    public void SelectingTheTerrainUnderTheActiveLayerSculptsIntoItAndLeavingKeeps()
    {
        selectedBefore = UnityEditor.Selection.objects;
        layer.gameObject.SetActive(true); // an active layer must show
        ActiveSculptLayer.Layer = layer;
        UnityEditor.Selection.activeGameObject = layer.gameObject;
        Assert.IsFalse(ActiveSculptLayer.Open(), "the layer selected, not the terrain: nothing opens");

        UnityEditor.Selection.activeGameObject = terrain.gameObject;
        Assert.IsTrue(ActiveSculptLayer.Open(), "the terrain selected: a session opens by itself");
        Assert.AreEqual(layer, SculptSession.Active);
        Assert.IsTrue(SculptSession.Automatic);
        SculptBump();

        UnityEditor.Selection.activeGameObject = layer.gameObject;
        ActiveSculptLayer.OnSelectionChanged();
        Assert.IsNull(SculptSession.Active, "selecting something else keeps");
        Assert.AreEqual(10f, GroundAt(Origin.x, Origin.z), 0.01f, "the terrain back: never a hand edit");
        Assert.AreEqual(3f, sculpt.At(Vector2.zero), 0.05f, "the bump kept in the active layer");
    }

    [Test]
    public void ASessionStartedByHandIsNotKeptWhenTheSelectionChanges()
    {
        selectedBefore = UnityEditor.Selection.objects;
        layer.gameObject.SetActive(true);
        ActiveSculptLayer.Layer = layer;
        Assert.IsTrue(SculptSession.Start(layer));
        UnityEditor.Selection.activeGameObject = terrain.gameObject;
        ActiveSculptLayer.OnSelectionChanged();
        UnityEditor.Selection.activeGameObject = layer.gameObject;
        ActiveSculptLayer.OnSelectionChanged();
        Assert.AreEqual(layer, SculptSession.Active, "Sculpt here waits for Keep");
        Assert.IsFalse(SculptSession.Automatic);
    }

    [Test]
    public void PuttingTheGroundBackIsNeverTakenForAHandEdit()
    {
        var told = new List<bool>();
        TerrainCallbacks.HeightmapChangedCallback note = (t, region, synched) => { if (t == terrain) told.Add(SculptSession.Writing); };
        TerrainCallbacks.heightmapChanged += note;
        try
        {
            SculptSession.Start(layer);
            SculptBump();
            told.Clear();
            SculptSession.Keep();
        }
        finally
        {
            TerrainCallbacks.heightmapChanged -= note;
        }

        Assert.IsNotEmpty(told, "Keep put the ground back");
        Assert.IsTrue(told.TrueForAll(writing => writing), "while saying so (the World Builder skips it)");
    }

    [Test]
    public void ResumingTheBuilderDuringASessionIsNotUndoneWhenItEnds()
    {
        WorldBuilder.Paused = true; // paused (a drift) before the session
        SculptSession.Start(layer);
        WorldBuilder.Paused = false; // Resume in World Tools while it is open
        SculptSession.Cancel();
        Assert.IsFalse(WorldBuilder.Paused);
    }

    [Test]
    public void ALayerDeletedMidSessionPutsTheGroundBackAndBuildsGoOn()
    {
        bool before = WorldBuilder.Paused;
        SculptSession.Start(layer);
        SculptBump();
        made.Remove(layer.gameObject);
        UnityEditor.Undo.ClearUndo(layer.gameObject);
        Object.DestroyImmediate(layer.gameObject);
        Assert.IsTrue(SculptSession.KeepIfActive(), "a destroyed layer's session still ends");
        Assert.IsTrue((object)SculptSession.Active == null);
        Assert.AreEqual(before, WorldBuilder.Paused, "builds go on");
        Assert.AreEqual(10f, GroundAt(Origin.x, Origin.z), 0.01f, "the ground back");
    }
}
