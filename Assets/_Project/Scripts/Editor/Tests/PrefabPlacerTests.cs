using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>World Tools › Place: its keys, the wheel, a painted row's spacing, and the key list it shows (every key it
/// answers is listed, so the help never lies).</summary>
public sealed class PrefabPlacerTests
{
    private bool align;
    private bool faceOut;
    private bool showKeys;

    [SetUp]
    public void Remember()
    {
        align = PlacementSettings.AlignToSlope;
        faceOut = PlacementSettings.FaceOutOfSlope;
        showKeys = PlacementSettings.ShowKeys;
        PrefabPlacer.ResetExtras();
    }

    [TearDown]
    public void Restore()
    {
        PlacementSettings.AlignToSlope = align;
        PlacementSettings.FaceOutOfSlope = faceOut;
        PlacementSettings.ShowKeys = showKeys;
        PrefabPlacer.ResetExtras();
    }

    [Test]
    public void KeysTurnResizeRaiseAndToggle()
    {
        Assert.IsTrue(PrefabPlacer.HandleKey(KeyCode.R, false));
        Assert.IsTrue(PrefabPlacer.HandleKey(KeyCode.R, false));
        Assert.IsTrue(PrefabPlacer.HandleKey(KeyCode.R, true));
        Assert.AreEqual(15f, PrefabPlacer.ExtraYaw, 1e-4f, "R twice, Shift+R once");
        PrefabPlacer.HandleKey(KeyCode.RightBracket, false);
        Assert.AreEqual(1.1f, PrefabPlacer.ExtraScale, 1e-4f);
        PrefabPlacer.HandleKey(KeyCode.LeftBracket, false);
        Assert.AreEqual(1f, PrefabPlacer.ExtraScale, 1e-4f);
        PrefabPlacer.HandleKey(KeyCode.PageUp, false);
        PrefabPlacer.HandleKey(KeyCode.PageDown, true);
        Assert.AreEqual(-0.4f, PrefabPlacer.ExtraHeight, 1e-4f, "up 0.1, Shift-down 0.5");
        PrefabPlacer.HandleKey(KeyCode.T, false);
        Assert.AreEqual(!align, PlacementSettings.AlignToSlope);
        PrefabPlacer.HandleKey(KeyCode.O, false);
        Assert.AreEqual(!faceOut, PlacementSettings.FaceOutOfSlope);
        PrefabPlacer.HandleKey(KeyCode.Backspace, false);
        Assert.AreEqual((0f, 1f, 0f), (PrefabPlacer.ExtraYaw, PrefabPlacer.ExtraScale, PrefabPlacer.ExtraHeight), "Backspace undoes them");
        Assert.IsFalse(PrefabPlacer.HandleKey(KeyCode.W, false), "W, E, Q... stay the Scene view's");
    }

    [Test]
    public void ShiftWheelTurnsCtrlWheelResizesAPlainWheelZooms()
    {
        Assert.IsFalse(PrefabPlacer.HandleWheel(1f, false, false), "a plain wheel is the camera's zoom");
        Assert.IsTrue(PrefabPlacer.HandleWheel(1f, true, false));
        Assert.AreEqual(15f, PrefabPlacer.ExtraYaw, 1e-4f);
        Assert.IsTrue(PrefabPlacer.HandleWheel(-3f, false, true));
        Assert.Greater(PrefabPlacer.ExtraScale, 1f, "wheel up (negative delta) grows it");
    }

    [Test]
    public void APaintedRowIsEvenlySpacedHoweverFastTheDrag()
    {
        float carried = 0f;
        var points = new List<Vector3>();
        // A slow drag in many small moves and one fast move cover the same 10 m.
        for (int i = 0; i < 20; i++)
        {
            points.AddRange(PrefabPlacer.StrokePoints(new Vector3(i * 0.5f, 0f, 0f), new Vector3((i + 1) * 0.5f, 0f, 0f), 2f, ref carried));
        }

        float fastCarried = 0f;
        List<Vector3> fast = PrefabPlacer.StrokePoints(Vector3.zero, new Vector3(10f, 0f, 0f), 2f, ref fastCarried);
        CollectionAssert.AreEqual(fast.Select(p => Mathf.Round(p.x * 100f)).ToList(), points.Select(p => Mathf.Round(p.x * 100f)).ToList());
        CollectionAssert.AreEqual(new[] { 2f, 4f, 6f, 8f, 10f }, fast.Select(p => Mathf.Round(p.x * 100f) / 100f).ToList());
    }

    [Test]
    public void ThePlacingKeysAreShortcutsThatWinWhilePlacing()
    {
        // The Shortcut Manager sees keys before the Scene view: R (scale tool), T (rect tool) and V would never arrive
        // otherwise. In their own context they win while placing, and can be rebound under Edit › Shortcuts.
        var ids = UnityEditor.ShortcutManagement.ShortcutManager.instance.GetAvailableShortcutIds().ToList();
        foreach (string id in new[] { "Turn", "Turn Back", "Smaller", "Larger", "Raise", "Sink", "Next Look", "Previous Look",
                                      "Re-roll", "Tilt With Slope", "Face Out of Slope", "Reset Changes", "Show Keys", "Stop" })
        {
            CollectionAssert.Contains(ids, "Safe Haven/Placing/" + id);
        }
    }

    [Test]
    public void TheKeyListNamesEveryKeyThePlacerAnswers()
    {
        string listed = string.Join(" ", PrefabPlacer.Keys.Select(k => k.Keys));
        var named = new Dictionary<KeyCode, string>
        {
            { KeyCode.R, "R" }, { KeyCode.LeftBracket, "[" }, { KeyCode.RightBracket, "]" }, { KeyCode.PageUp, "Page Up" },
            { KeyCode.PageDown, "Page Down" }, { KeyCode.V, "V" }, { KeyCode.Space, "Space" }, { KeyCode.T, "T" },
            { KeyCode.O, "O" }, { KeyCode.Backspace, "Backspace" }, { KeyCode.H, "H" },
        };
        foreach (KeyCode key in System.Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>().Distinct())
        {
            bool answered = PrefabPlacer.HandleKey(key, false);
            Restore();
            Remember();
            if (!answered)
            {
                continue;
            }

            Assert.IsTrue(named.ContainsKey(key), $"{key} is answered but has no name here");
            StringAssert.Contains(named[key], listed, $"{key} is answered but not in the key list");
        }

        StringAssert.Contains("Esc", listed);
        StringAssert.Contains("Ctrl + click", listed);
        StringAssert.Contains("Shift + drag", listed);
    }
}
