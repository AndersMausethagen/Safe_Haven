using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>The scatter brush's preview tells the truth: an erase marks exactly what a Shift-dab there then takes, and with
/// a palette's ground rules the dots say where something may stand and where the rules refuse; after an undo or a rule
/// changed it is worked out again. In the test runner's own scene, far from anything.</summary>
public sealed class ScatterPreviewTests
{
    private const string EraseEverythingKey = "SafeHaven.ScatterBrush.EraseEverything";
    private static readonly Vector3 Centre = new Vector3(9032f, 0f, 9032f);
    private static readonly FieldInfo CurrentField = typeof(ScatterBrush).GetField("current", BindingFlags.NonPublic | BindingFlags.Static);
    private ScatterPalette palette;
    private ScatterBrush brush;
    private Object openBrush;
    private GameObject terrainObject;
    private TerrainData data;
    private bool eraseEverything, filterOn, ownsScatter;

    [SetUp]
    public void SetUp()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        Assume.That(GameObject.Find(ScatterBrush.RootName), Is.Null, "no scatter folder in the test scene");
        ownsScatter = true; // what the tests make under Level Scatter is theirs to remove
        eraseEverything = EditorPrefs.GetBool(EraseEverythingKey, false);
        filterOn = BrushFilter.On;
        EditorPrefs.SetBool(EraseEverythingKey, false);
        BrushFilter.On = false;

        data = new TerrainData { heightmapResolution = 33 };
        data.size = new Vector3(64f, 40f, 64f);
        var heights = new float[33, 33];
        for (int y = 0; y < 33; y++) for (int x = 0; x < 33; x++) heights[y, x] = 0.25f; // flat, 10 m up
        data.SetHeights(0, 0, heights);
        terrainObject = Terrain.CreateTerrainGameObject(data);
        terrainObject.transform.position = new Vector3(9000f, 0f, 9000f);
        Physics.SyncTransforms();

        palette = ScriptableObject.CreateInstance<ScatterPalette>();
        palette.name = "Preview Test Palette";
        openBrush = (Object)CurrentField.GetValue(null); // an open Scatter Brush window stays the World panel's brush
        brush = ScriptableObject.CreateInstance<ScatterBrush>();
        brush.Use(palette, 5f);
    }

    [TearDown]
    public void TearDown()
    {
        if (!ownsScatter)
        {
            return; // SetUp's Assume stopped it before anything was made or any setting changed
        }

        ownsScatter = false;
        if (brush != null) Object.DestroyImmediate(brush);
        CurrentField.SetValue(null, openBrush);
        var created = new List<Object>();
        GameObject root = GameObject.Find(ScatterBrush.RootName);
        if (root != null)
        {
            foreach (Transform each in root.GetComponentsInChildren<Transform>(true)) created.Add(each.gameObject);
        }

        created.Add(terrainObject);
        created.Add(data);
        created.Add(palette);
        TestCleanup.Destroy(created);
        EditorPrefs.SetBool(EraseEverythingKey, eraseEverything);
        BrushFilter.On = filterOn;
    }

    private static Transform Stones(Transform folder)
    {
        foreach (Vector3 offset in new[]
                 {
                     new Vector3(0f, 0f, 0f), new Vector3(3f, 0f, 1f), new Vector3(-2f, 0f, -4f), new Vector3(0f, 0f, 4.5f), // inside 5 m
                     new Vector3(6f, 0f, 0f), new Vector3(-4f, 0f, 4f),                                                       // outside
                 })
        {
            var stone = new GameObject("Stone");
            stone.transform.SetParent(folder, false);
            stone.transform.position = Centre + offset + Vector3.up * 10f;
        }

        return folder;
    }

    // World Tools review round 3: an erase where nothing was painted made the folders (and an unsaved scene); a hidden
    // "Level Scatter" was missed (GameObject.Find sees only active ones), so the next dab made a second root.
    [Test]
    public void AnEraseMakesNothing_AndAHiddenFolder_IsStillTheOnePaintedInto()
    {
        brush.Dab(Centre, true);
        Assert.IsNull(ScatterBrush.Root(false), "an erase over nothing makes no folder");

        Transform folder = Stones(ScatterBrush.Folder(palette, true));
        Transform root = folder.parent;
        root.gameObject.SetActive(false); // hidden to look at the ground
        try
        {
            Assert.AreEqual(folder, ScatterBrush.Folder(palette, true), "the hidden folder, not a second one");
            brush.Dab(Centre, true);
            Assert.AreEqual(2, folder.childCount, "and an erase reaches what is in it");
        }
        finally
        {
            root.gameObject.SetActive(true); // the TearDown finds it by name
        }
    }

    // The Biome brush painted a palette's props without its ground rules, which hold "wherever it is used".
    [Test]
    public void TheBiomeBrush_KeepsThePalettesGroundRules()
    {
        GameObject prefab = AssetDatabase.FindAssets("t:" + nameof(ScatterPalette))
            .Select(g => AssetDatabase.LoadAssetAtPath<ScatterPalette>(AssetDatabase.GUIDToAssetPath(g)))
            .SelectMany(p => p.entries).Select(e => e.prefab).FirstOrDefault(g => g != null);
        Assume.That(prefab, Is.Not.Null, "a palette prop to paint");
        palette.entries.Add(new ScatterPalette.Entry { prefab = prefab });
        var biome = ScriptableObject.CreateInstance<BiomePreset>();
        biome.props.Add(new BiomePreset.Props { palette = palette, tries = 20, slope = new Vector2(0f, 90f) });
        try
        {
            palette.rules.on = true;
            palette.rules.useHeight = true;
            palette.rules.height = new Vector2(0f, 5f); // the ground is 10 m up: refused
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            Assert.AreEqual(0, BiomeBrush.PaintProps(terrain, biome, Centre, 5f, 1f, new System.Random(4)).Count, "the rules say no here");
            palette.rules.on = false;
            Assert.Greater(BiomeBrush.PaintProps(terrain, biome, Centre, 5f, 1f, new System.Random(4)).Count, 0, "and without them it paints");
        }
        finally
        {
            Object.DestroyImmediate(biome);
        }
    }

    [Test]
    public void TheEraseMarks_AreWhatAShiftDabTakes_AndComeBackWithAnUndo()
    {
        Transform folder = Stones(ScatterBrush.Folder(palette, true));
        brush.UpdatePreview(Centre, true);
        Assert.AreEqual(4, brush.PreviewErases, "the four inside the brush are marked");
        Undo.IncrementCurrentGroup();
        brush.Dab(Centre, true);
        Assert.AreEqual(2, folder.childCount, "and a Shift-dab took those four");
        brush.UpdatePreview(Centre, true);
        Assert.AreEqual(0, brush.PreviewErases, "nothing left to mark");

        Undo.PerformUndo(); // the four come back while the brush hasn't moved
        Assert.AreEqual(6, folder.childCount);
        brush.UpdatePreview(Centre, true);
        Assert.AreEqual(4, brush.PreviewErases, "marked again after the undo");
    }

    [Test]
    public void ErasingEveryPalettes_MarksTheOthersBeforeThisPaletteHasAFolder()
    {
        var other = ScriptableObject.CreateInstance<ScatterPalette>();
        other.name = "Preview Test Other";
        try
        {
            Stones(ScatterBrush.Folder(other, true));
            EditorPrefs.SetBool(EraseEverythingKey, true);
            Assume.That(ScatterBrush.Folder(palette, false), Is.Null, "this palette has painted nothing here yet");
            brush.UpdatePreview(Centre, true);
            Assert.AreEqual(4, brush.PreviewErases, "the other palette's four under the brush");
            brush.Dab(Centre, true);
            Assert.AreEqual(2, ScatterBrush.Folder(other, false).childCount, "and the dab took them");
        }
        finally
        {
            Object.DestroyImmediate(other);
        }
    }

    [Test]
    public void WithGroundRules_TheDotsSayWhereItMayStand_AndFollowARuleChanged()
    {
        palette.rules.on = true;
        palette.rules.useHeight = true;
        palette.rules.height = new Vector2(0f, 5f); // the ground is 10 m up: refused
        brush.UpdatePreview(Centre, false);
        Assert.Greater(brush.PreviewRefused, 50, "red dots across the brush");
        Assert.AreEqual(0, brush.PreviewAllowed);

        palette.rules.height = new Vector2(5f, 20f);
        EditorUtility.SetDirty(palette); // as the Inspector does
        brush.UpdatePreview(Centre, false); // the brush hasn't moved
        Assert.Greater(brush.PreviewAllowed, 50, "green dots across the brush");
        Assert.AreEqual(0, brush.PreviewRefused);
    }

    [Test]
    public void WithoutFilters_NoDotsAreDrawn()
    {
        brush.UpdatePreview(Centre, false);
        Assert.AreEqual(0, brush.PreviewAllowed + brush.PreviewRefused, "anywhere in the circle may take one: dots would only clutter");
    }

    [Test]
    public void TheFillTarget_IsWhatTheSpacingCanHold()
    {
        // 30 per 100 m² in a 10 m circle is 94, but 4 m apart only some 14 fit: a dab stops there, and the label says so.
        Assert.AreEqual(94, Mathf.RoundToInt(ScatterBrush.FillExact(30f, 10f, 0.5f)));
        Assert.AreEqual(14, Mathf.RoundToInt(ScatterBrush.FillExact(30f, 10f, 4f)));
    }
}
