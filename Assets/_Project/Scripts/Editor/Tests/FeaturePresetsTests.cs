using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

/// <summary>Feature presets: a feature's settings saved as a preset come back on a new feature drawn with it, without the
/// old shape's per-knot values, and only onto a feature of the same kind. In the test runner's untitled scene; the preset
/// made is deleted after.</summary>
public sealed class FeaturePresetsTests
{
    private string madePath;
    private Object[] selectionBefore;
    private Tool toolBefore;
    private GameObject source;
    private GameObject drawn;

    [SetUp]
    public void Remember()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        selectionBefore = Selection.objects;
        toolBefore = Tools.current;
    }

    [TearDown]
    public void CleanUp()
    {
        WorldFeatureEditor.CancelDrawing(); // a feature with no shape is removed
        Tools.current = toolBefore == Tool.None || toolBefore == Tool.Custom ? Tool.Move : toolBefore;
        if (!string.IsNullOrEmpty(madePath))
        {
            AssetDatabase.DeleteAsset(madePath);
        }

        FeaturePresets.Forget();
        foreach (GameObject go in new[] { source, drawn })
        {
            if (go != null)
            {
                Object.DestroyImmediate(go);
            }
        }

        GameObject world = GameObject.Find("World");
        if (world != null && world.transform.childCount == 0)
        {
            Object.DestroyImmediate(world);
        }

        Selection.objects = selectionBefore;
    }

    private static RiverFeature River(string name, float width)
    {
        var go = new GameObject(name, typeof(SplineContainer));
        go.SetActive(false); // never built while the test runs
        var river = go.AddComponent<RiverFeature>();
        var serialized = new SerializedObject(river);
        serialized.FindProperty("freezeObjects").boolValue = true; // per feature: never carried by a preset
        serialized.FindProperty("width").floatValue = width;
        serialized.FindProperty("depth").floatValue = 0.4f;
        SerializedProperty perKnot = serialized.FindProperty("widthAtKnots.values");
        perKnot.arraySize = 3;
        perKnot.GetArrayElementAtIndex(1).floatValue = 9f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return river;
    }

    [Test]
    public void APresetBringsTheSettingsBackWithoutTheOldShape()
    {
        RiverFeature river = River("Test Creek Preset " + System.Guid.NewGuid().ToString("N").Substring(0, 6), 2.5f);
        source = river.gameObject;
        FeaturePresets.Preset preset = FeaturePresets.Save(river, river.name, "test");
        Assert.IsNotNull(preset, "saved and listed");
        madePath = AssetDatabase.GetAssetPath(preset.Prefab);
        Assert.AreEqual("River", preset.Kind);
        Assert.AreEqual("test", preset.Description);

        WorldFeature made = FeaturePresets.Use(preset);
        drawn = made.gameObject;
        Assert.IsInstanceOf<RiverFeature>(made);
        var serialized = new SerializedObject(made);
        Assert.AreEqual(2.5f, serialized.FindProperty("width").floatValue, 1e-4f, "the preset's width");
        Assert.AreEqual(0.4f, serialized.FindProperty("depth").floatValue, 1e-4f, "the preset's depth");
        Assert.AreEqual(0, serialized.FindProperty("widthAtKnots.values").arraySize, "no per-knot widths from the old shape");
        Assert.IsFalse(serialized.FindProperty("freezeObjects").boolValue, "Freeze Objects stays with the feature it was set on");
        Assert.AreEqual(0, made.Spline.Count, "no shape yet: it is drawn next");
        Assert.AreEqual(made.gameObject, Selection.activeGameObject, "selected, ready to draw");
        Assert.AreEqual(typeof(DrawTool), UnityEditor.EditorTools.ToolManager.activeToolType, "drawing holds the tool slot");
        Assert.IsTrue(SceneKeys.Dispatch(KeyCode.Escape, false, false, false), "Esc is the drawing's");
        Assert.IsTrue(made == null, "cancelled before it had a shape: removed");
        Assert.AreNotEqual(typeof(DrawTool), UnityEditor.EditorTools.ToolManager.activeToolType, "and the tool slot is handed back");
    }

    [Test]
    public void SettingsGoOnlyOntoTheSameKind()
    {
        RiverFeature river = River("Test River", 3f);
        source = river.gameObject;
        drawn = new GameObject("Test Path", typeof(SplineContainer));
        drawn.SetActive(false);
        var path = drawn.AddComponent<PathFeature>();
        Assert.Throws<System.ArgumentException>(() => FeaturePresets.CopySettings(river, path));
    }

    [Test]
    public void ThePresetsShippedWithTheProjectAreUsable()
    {
        foreach (FeaturePresets.Preset preset in FeaturePresets.For(null))
        {
            Assert.IsNotNull(preset.Feature, preset.Name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(preset.Description), $"{preset.Name} says what it is");
            Assert.AreEqual(0, preset.Feature.Spline != null ? preset.Feature.Spline.Count : 0, $"{preset.Name} has no shape of its own");
        }
    }
}
