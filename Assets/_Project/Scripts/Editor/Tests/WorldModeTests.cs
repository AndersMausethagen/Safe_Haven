using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>World mode: placing and the brushes hold Unity's tool slot. Starting one takes it (so no Move handles are
/// left to drag by mistake), Esc gives it back to the tool used before, picking another tool stops the work, and only one
/// works at a time.</summary>
public sealed class WorldModeTests
{
    private const string Rock = "Assets/_Project/Art/World/Props/Shard Rock/Shard Rock A.prefab";
    private Tool toolBefore;
    private WorldToolsWindow.FoliageKind foliageBefore;

    [SetUp]
    public void Remember()
    {
        toolBefore = Tools.current;
        foliageBefore = WorldToolsWindow.Foliage;
        Tools.current = Tool.Rotate; // a tool to come back to that is not the default Move
    }

    [TearDown]
    public void Restore()
    {
        PrefabPlacer.Stop();
        ScatterBrush.StopPainting();
        WorldToolsWindow.Foliage = foliageBefore; // the brushes are drawn inside World Tools › Foliage, never closed
        Tools.current = toolBefore == Tool.None ? Tool.Move : toolBefore;
    }

    private static GameObject LoadRock()
    {
        var rock = AssetDatabase.LoadAssetAtPath<GameObject>(Rock);
        Assert.IsNotNull(rock, Rock);
        return rock;
    }

    [Test]
    public void PlacingTakesTheToolSlotAndEscGivesItBack()
    {
        PrefabPlacer.Start(LoadRock());
        Assert.AreEqual(typeof(PlaceTool), ToolManager.activeToolType, "placing holds the tool slot");
        Assert.IsTrue(SceneKeys.Dispatch(KeyCode.Escape, false, false, false), "Esc is the placer's");
        Assert.IsNull(PrefabPlacer.Active, "Esc stopped placing");
        Assert.AreEqual(Tool.Rotate, Tools.current, "back to the tool used before");
        Assert.IsFalse(SceneKeys.Dispatch(KeyCode.Escape, false, false, false), "nothing listens once stopped");
    }

    [Test]
    public void PickingAnotherToolStopsPlacing()
    {
        PrefabPlacer.Start(LoadRock());
        Tools.current = Tool.Scale;
        Assert.IsNull(PrefabPlacer.Active, "picking Scale ended placing");
        Assert.AreEqual(Tool.Scale, Tools.current, "and Scale is kept (not switched back)");
    }

    [Test]
    public void KeysWithCtrlOrAltStayTheEditors()
    {
        PrefabPlacer.Start(LoadRock());
        Assert.IsFalse(SceneKeys.Dispatch(KeyCode.Escape, false, true, false), "Ctrl+Esc");
        Assert.IsFalse(SceneKeys.Dispatch(KeyCode.Tab, false, false, true), "Alt+Tab");
        Assert.IsNotNull(PrefabPlacer.Active, "still placing");
    }

    [Test]
    public void OnlyOneWorldToolWorksAtATime()
    {
        GameObject rock = LoadRock();
        PrefabPlacer.Start(rock);
        ScatterBrush.OpenWith(rock);
        Assert.IsTrue(ScatterBrush.IsPainting, "the brush paints");
        Assert.AreEqual(typeof(ScatterTool), ToolManager.activeToolType);
        Assert.IsNull(PrefabPlacer.Active, "the brush taking over stopped placing");

        PrefabPlacer.Start(rock);
        Assert.IsFalse(ScatterBrush.IsPainting, "placing again stopped the brush");
        Assert.AreEqual(typeof(PlaceTool), ToolManager.activeToolType);
    }

    // Review round 3, 8: Place › right-click › Scatter this paints every look of a rock with several.
    [Test]
    public void ScatterThis_PaintsEveryLook()
    {
        PrefabCatalog.Entry entry = PrefabCatalog.All.FirstOrDefault(e => e.Looks.Count > 1);
        Assume.That(entry, Is.Not.Null, "a catalogue entry with several looks");
        ScatterBrush.OpenWith(entry.Looks);
        Assert.IsTrue(ScatterBrush.IsPainting);
        CollectionAssert.AreEquivalent(entry.Looks.Distinct(), ScatterBrush.PaintingWith.entries.Select(e => e.prefab));
    }

    [Test]
    public void TheBrushStopsOnEsc_AndWhenFoliageShowsAnotherBrush()
    {
        ScatterBrush.OpenWith(LoadRock());
        Assert.IsTrue(ScatterBrush.IsPainting, "Scatter this paints at once");
        Assert.AreEqual(WorldToolsWindow.FoliageKind.Props, WorldToolsWindow.Foliage, "with its panel showing");
        Assert.IsTrue(SceneKeys.Dispatch(KeyCode.Escape, false, false, false));
        Assert.IsFalse(ScatterBrush.IsPainting);
        Assert.AreEqual(Tool.Rotate, Tools.current, "back to the tool used before");

        ScatterBrush.OpenWith(LoadRock());
        Assert.IsTrue(ScatterBrush.IsPainting);
        WorldToolsWindow.Foliage = WorldToolsWindow.FoliageKind.Grass;
        Assert.IsFalse(ScatterBrush.IsPainting, "a brush whose panel is gone paints nothing");
        Assert.IsFalse(SceneKeys.Dispatch(KeyCode.Escape, false, false, false), "and listens to no keys");
    }

    [Test]
    public void TypingInAFieldKeepsItsKeys()
    {
        // Esc and Tab in a number field of a panel in the Scene view belong to the field (cancel, next field).
        var number = new FloatField();
        UnityEngine.UIElements.VisualElement inner = number.Q(className: "unity-base-text-field__input");
        Assert.IsNotNull(inner, "the field's input element");
        Assert.IsTrue(SceneKeys.IsTextInput(inner));
        Assert.IsTrue(SceneKeys.IsTextInput(new UnityEngine.UIElements.TextField()));
        Assert.IsFalse(SceneKeys.IsTextInput(new UnityEngine.UIElements.Button()), "a button is no text field");
        Assert.IsFalse(SceneKeys.IsTextInput(null));
    }

    [Test]
    public void BrushSizeStepsAndStaysInRange()
    {
        Assert.AreEqual(6f, ScatterBrush.Resize(5f, 1f, 0.5f), 1e-4f);
        Assert.AreEqual(5f / 1.2f, ScatterBrush.Resize(5f, -3f, 0.5f), 1e-4f, "one step whatever the wheel's size");
        Assert.AreEqual(40f, ScatterBrush.Resize(39f, 1f, 0.5f), 1e-4f);
        Assert.AreEqual(1f, ScatterBrush.Resize(1.1f, -1f, 1f), 1e-4f);
    }
}
