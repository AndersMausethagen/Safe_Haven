using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>World Tools › Place: its keys (only ones Unity leaves free), the wheel, a painted row's spacing, and the key
/// list it shows (every key it answers is listed, so the help never lies).</summary>
public sealed class PrefabPlacerTests
{
    [SetUp]
    public void Remember() => PrefabPlacer.ResetExtras();

    [TearDown]
    public void Restore() => PrefabPlacer.ResetExtras();

    [Test]
    public void KeysRaiseSinkAndReset()
    {
        Assert.IsTrue(PrefabPlacer.HandleKey(KeyCode.PageUp, false));
        Assert.IsTrue(PrefabPlacer.HandleKey(KeyCode.PageDown, true));
        Assert.AreEqual(-0.4f, PrefabPlacer.ExtraHeight, 1e-4f, "up 0.1, Shift-down 0.5");
        PrefabPlacer.HandleWheel(1f, true, false);
        Assert.IsTrue(PrefabPlacer.HandleKey(KeyCode.Home, false));
        Assert.AreEqual((0f, 1f, 0f), (PrefabPlacer.ExtraYaw, PrefabPlacer.ExtraScale, PrefabPlacer.ExtraHeight), "Home undoes them");
    }

    [Test]
    public void UnitysOwnKeysAreLeftAlone()
    {
        // R scale tool, T rect tool, V vertex snapping, H visibility, Space playback, [ ] terrain brush, Backspace
        // ProBuilder, W/E/Q tools, F frame: taking them clashed with the Editor's own shortcuts.
        foreach (KeyCode key in new[] { KeyCode.R, KeyCode.T, KeyCode.V, KeyCode.H, KeyCode.Space, KeyCode.LeftBracket,
                                        KeyCode.RightBracket, KeyCode.Backspace, KeyCode.W, KeyCode.E, KeyCode.Q, KeyCode.F })
        {
            Assert.IsFalse(PrefabPlacer.HandleKey(key, false), $"{key} is the Editor's");
            Assert.IsFalse(PrefabPlacer.HandleKey(key, true), $"Shift+{key} is the Editor's");
        }
    }

    [Test]
    public void ShiftWheelResizesCtrlWheelTurnsAltWheelRaisesAPlainWheelZooms()
    {
        Assert.IsFalse(PrefabPlacer.HandleWheel(1f, false, false), "a plain wheel is the camera's zoom");
        Assert.IsTrue(PrefabPlacer.HandleWheel(-3f, true, false));
        Assert.Greater(PrefabPlacer.ExtraScale, 1f, "Shift + wheel up grows it");
        Assert.AreEqual(0f, PrefabPlacer.ExtraYaw, "and does not turn it");
        Assert.IsTrue(PrefabPlacer.HandleWheel(1f, false, true));
        Assert.AreEqual(15f, PrefabPlacer.ExtraYaw, 1e-4f, "Ctrl + wheel turns");
        Assert.IsTrue(PrefabPlacer.HandleWheel(-1f, false, false, true));
        Assert.AreEqual(0.1f, PrefabPlacer.ExtraHeight, 1e-4f, "Alt + wheel up raises");
    }

    // Shift + click erases, but Shift also resizes: a Shift hold that resized places on a click (never erasing the rock it
    // was set against), and the next hold erases again.
    [Test]
    public void AShiftHoldThatResized_PlacesOnAClick_AndTheNextHoldErases()
    {
        Assert.IsFalse(PrefabPlacer.ShiftErases(false));
        Assert.IsTrue(PrefabPlacer.ShiftErases(true), "Shift + click erases");
        PrefabPlacer.HandleWheel(-1f, true, false);
        Assert.IsFalse(PrefabPlacer.ShiftErases(true), "this hold resized: a click places");
        Assert.IsFalse(PrefabPlacer.ShiftErases(false), "let go");
        Assert.IsTrue(PrefabPlacer.ShiftErases(true), "a new hold erases");
        PrefabPlacer.HandleKey(WorldKeys.Get(WorldKeys.Action.Raise), true);
        Assert.IsFalse(PrefabPlacer.ShiftErases(true), "raising by 0.5 m uses the hold too");
        PrefabPlacer.ShiftErases(false);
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
    public void TheKeyListNamesEveryKeyThePlacerAnswers()
    {
        string listed = string.Join(" ", PrefabPlacer.Keys.Select(k => k.Keys));
        var named = new Dictionary<KeyCode, string>
        {
            { KeyCode.Tab, "Tab" }, { KeyCode.PageUp, "Page Up" }, { KeyCode.PageDown, "Page" }, { KeyCode.Home, "Home" },
            { KeyCode.B, "B" },
        };
        foreach (KeyCode key in System.Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>().Distinct())
        {
            bool answered = PrefabPlacer.HandleKey(key, false);
            PrefabPlacer.ResetExtras();
            if (!answered)
            {
                continue;
            }

            Assert.IsTrue(named.ContainsKey(key), $"{key} is answered but has no name here");
            StringAssert.Contains(named[key], listed, $"{key} is answered but not in the key list");
        }

        foreach (string move in new[] { "Esc", "Shift + wheel", "Ctrl + wheel", "Alt + wheel", "Shift + click", "Ctrl + drag" })
        {
            StringAssert.Contains(move, listed);
        }
    }
}
