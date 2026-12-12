using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The Keeper's view (Docs/ColonyModeResearch_2026-11-21.md): when it opens and gives the player back their feet (KeeperViewRules),
/// how its camera moves (KeeperCameraRig), its keys (the Keeper map and System › Keeper View, on virtual devices), which keys may
/// share a key with them (InputRebinds.CanMeet) and the window keys it keeps working (PlayerControl.WindowKeyPaths).
/// </summary>
public sealed class KeeperViewTests : InputTestFixture
{
    private const string ActionsPath = "Assets/_Project/Input/InputSystem_Actions.inputactions";
    private InputActionAsset actions;
    private bool wasEnabled;

    public override void Setup()
    {
        base.Setup();
        actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
        if (InputSystem.actions != actions)
        {
            InputSystem.actions = actions;
        }

        wasEnabled = actions.enabled;
        actions.Enable();
    }

    public override void TearDown()
    {
        if (!wasEnabled)
        {
            actions.Disable();
        }

        base.TearDown();
        InputSystem.actions = actions;
    }

    private static KeeperSituation Calm(bool atHome = true, bool unlocked = true, bool breach = false, bool cinematic = false,
        bool dialogue = false, bool afloat = false, bool hunted = false, bool hurt = false, bool held = false) =>
        new KeeperSituation(atHome, unlocked, breach, cinematic, dialogue, afloat, hunted, hurt, held);

    // ----- Rules -----

    [Test]
    public void ANotePutAway_StaysAwayAsItsNumbersMove_ButANewMatterShows()
    {
        Assert.AreEqual(KeeperAlerts.AwayKey("Field", "3 fields dry", 1), KeeperAlerts.AwayKey("Field", "12 fields dry", 1),
            "a count moving on keeps it put away");
        Assert.AreEqual(KeeperAlerts.AwayKey("Breach", "Breach in 2:00", 0), KeeperAlerts.AwayKey("Breach", "Breach in 1:59", 0),
            "so does a countdown");
        Assert.AreNotEqual(KeeperAlerts.AwayKey("Field", "3 fields dry", 1), KeeperAlerts.AwayKey("Field", "3 fields burning", 1),
            "other words: a new matter, shown");
        Assert.AreNotEqual(KeeperAlerts.AwayKey("Field", "3 fields dry", 1), KeeperAlerts.AwayKey("Field", "3 fields dry", 0),
            "grown more urgent: shown again");
    }

    [Test]
    public void Opens_OnlyAtHome_OnceTheStoryHasOpenedIt()
    {
        Assert.IsNull(KeeperViewRules.WhyNot(Calm()), "at home, unlocked and calm: it opens");
        StringAssert.Contains("only at home", KeeperViewRules.WhyNot(Calm(atHome: false)));
        StringAssert.Contains("later in the story", KeeperViewRules.WhyNot(Calm(unlocked: false)));
    }

    // The user, 2026-12-12: the view from the first talk with the portal. A look over the clearing at first, so it shows nothing yet to
    // be found; the rest comes with Bjarne's lesson. Tidings stay where they were: they began with the view, and would come in the opening.
    [Test]
    public void FromTheFirstTalkWithThePortal_ItLooksOverTheClearing_AndReachesFartherLater()
    {
        KeeperViewSettings settings = KeeperViewSettings.Current;
        QuestDefinition camp = Quest("FirstCamp");
        QuestDefinition eye = Quest("TheKeepersEye");
        Assert.AreEqual(camp, settings.UnlockedBy);
        var log = new QuestLog();
        log.TryStart(camp, true);
        KeeperViewSettings.EarlyReach clearing = settings.EarlyNow(log);
        Assert.IsNotNull(clearing, "the hearth still cold: a look over the clearing");
        Assert.IsTrue(clearing.lookOnly, "nobody to order about");
        Assert.LessOrEqual(clearing.boundsRadius, 60f);
        Assert.Less(clearing.maxDistance, settings.StrategicDistance, "no step up to the map of the lands");

        var lit = new QuestLog();
        lit.Restore(camp, QuestStatus.Completed, null);
        KeeperViewSettings.EarlyReach meadows = settings.EarlyNow(lit);
        Assert.IsNotNull(meadows, "the hearth lit, Bjarne not home: farther, not all");
        Assert.Greater(meadows.boundsRadius, clearing.boundsRadius);
        Assert.Less(meadows.boundsRadius, settings.BoundsRadius);

        lit.TryStart(eye, true);
        Assert.IsNull(settings.EarlyNow(lit), "The Keeper's Eye has started: all of it");
        Assert.AreEqual(eye, HavenTidingSettings.Current.StartsAfter, "tidings wait for a settled Haven, not for the camera");
    }

    private static QuestDefinition Quest(string name) =>
        AssetDatabase.LoadAssetAtPath<QuestDefinition>($"Assets/_Project/Data/Quests/{name}.asset");

    [Test]
    public void DoesNotOpen_InAFight_Afloat_OrWhileSomethingElseHasThePlayer()
    {
        Assert.IsNotEmpty(KeeperViewRules.WhyNot(Calm(breach: true)));
        Assert.IsNotEmpty(KeeperViewRules.WhyNot(Calm(hunted: true)));
        Assert.IsNotEmpty(KeeperViewRules.WhyNot(Calm(hurt: true)));
        Assert.IsNotEmpty(KeeperViewRules.WhyNot(Calm(afloat: true)));
        // A cinematic, a conversation or another hold: refused without a word.
        Assert.AreEqual(string.Empty, KeeperViewRules.WhyNot(Calm(cinematic: true)));
        Assert.AreEqual(string.Empty, KeeperViewRules.WhyNot(Calm(dialogue: true)));
        Assert.AreEqual(string.Empty, KeeperViewRules.WhyNot(Calm(held: true)));
    }

    [Test]
    public void GivesTheFeetBack_WhenHuntedHurtBreachedOrACinematicBegins()
    {
        Assert.IsNull(KeeperViewRules.WhyLeave(Calm()), "calm: it stays open");
        Assert.IsNull(KeeperViewRules.WhyLeave(Calm(afloat: true)), "afloat can't happen in the view and is no reason to leave");
        StringAssert.Contains("breached", KeeperViewRules.WhyLeave(Calm(breach: true)));
        StringAssert.Contains("after you", KeeperViewRules.WhyLeave(Calm(hunted: true)));
        StringAssert.Contains("hurt", KeeperViewRules.WhyLeave(Calm(hurt: true)));
        Assert.AreEqual(string.Empty, KeeperViewRules.WhyLeave(Calm(cinematic: true)));
        Assert.AreEqual(string.Empty, KeeperViewRules.WhyLeave(Calm(dialogue: true)));
        Assert.AreEqual(string.Empty, KeeperViewRules.WhyLeave(Calm(atHome: false)), "leaving the Haven closes it");
    }

    // ----- The camera rig -----

    [Test]
    public void Pan_MovesAlongTheGroundAsTheViewFaces()
    {
        Vector3 ahead = KeeperCameraRig.PanDelta(0f, Vector2.up, 2f);
        Assert.That(ahead.z, Is.EqualTo(2f).Within(1e-4f));
        Assert.That(ahead.x, Is.EqualTo(0f).Within(1e-4f));
        Vector3 turned = KeeperCameraRig.PanDelta(90f, Vector2.up, 2f);
        Assert.That(turned.x, Is.EqualTo(2f).Within(1e-4f), "facing east, forward is +x");
        Vector3 right = KeeperCameraRig.PanDelta(0f, Vector2.right, 1f);
        Assert.That(right.x, Is.EqualTo(1f).Within(1e-4f));
        Assert.That(ahead.y + turned.y + right.y, Is.EqualTo(0f).Within(1e-4f), "panning never lifts the view");
    }

    [Test]
    public void Rig_KeepsWithinTheHaven_AndPansFasterFurtherOut()
    {
        Vector3 kept = KeeperCameraRig.ClampToCircle(new Vector3(300f, 7f, 0f), Vector3.zero, 200f);
        Assert.That(kept.x, Is.EqualTo(200f).Within(1e-3f));
        Assert.AreEqual(7f, kept.y, "its height is kept");
        Assert.AreEqual(new Vector3(10f, 0f, 10f), KeeperCameraRig.ClampToCircle(new Vector3(10f, 0f, 10f), Vector3.zero, 200f));

        var settings = ScriptableObject.CreateInstance<KeeperViewSettings>();
        try
        {
            var rig = new KeeperCameraRig(Vector3.zero, 0f, 0f);
            float near = rig.PanSpeed(settings);
            float nearPitch = rig.Pitch(settings);
            rig.ZoomBy(5f, 1f);
            Assert.AreEqual(1f, rig.Zoom, "zoom stops at fully out");
            Assert.Greater(rig.PanSpeed(settings), near, "further out pans faster");
            Assert.Greater(rig.Pitch(settings), nearPitch, "steeper from higher up");
            Assert.AreEqual(settings.MaxDistance, rig.Distance(settings));

            // The strategic step (the map) goes on past the usual range, steeper still, and its zoom is found from metres.
            Assume.That(settings.HasStrategicStep);
            float usualPitch = rig.Pitch(settings);
            rig.ZoomBy(5f, KeeperCameraRig.MostZoom(settings));
            Assert.AreEqual(2f, rig.Zoom, "the map's top");
            Assert.AreEqual(settings.StrategicDistance, rig.Distance(settings), 1e-3f);
            Assert.Greater(rig.Pitch(settings), usualPitch, "steeper on the map");
            Assert.AreEqual(settings.StrategicFrom, KeeperCameraRig.DistanceAt(settings, KeeperCameraRig.ZoomFor(settings, settings.StrategicFrom)), 1e-3f);
            Assert.AreEqual(30f, KeeperCameraRig.DistanceAt(settings, KeeperCameraRig.ZoomFor(settings, 30f)), 1e-3f);
            rig.Turn(370f);
            Assert.That(rig.Yaw, Is.EqualTo(10f).Within(1e-3f));
        }
        finally
        {
            Object.DestroyImmediate(settings);
        }
    }

    [Test]
    public void TiltShift_BlursABandOfTheScreen_NotADepthTheViewNeverShows()
    {
        // The user, 2026-12-01: the first tilt-shift was "barely noticeable" (fixed depth shares the steep view never reached). The
        // band is worked out from the camera's tilt: the middle row is the middle's distance, higher rows deeper, the top row deepest.
        Assert.AreEqual(40f, KeeperLook.DepthAtRow(40f, 55f, 40f, 0.5f), 1e-3f, "the middle of the screen is the middle of the view");
        float from = KeeperLook.DepthAtRow(40f, 55f, 40f, 0.6f);
        float top = KeeperLook.DepthAtRow(40f, 55f, 40f, 1f);
        Assert.Greater(from, 40f);
        Assert.Greater(top, from, "the blur grows toward the top edge");
        Assert.Less(KeeperLook.DepthAtRow(40f, 74f, 40f, 1f) / 40f, top / 40f, "steeper (the map), the top edge is less deep");
        Assert.Greater(KeeperLook.DepthAtRow(40f, 15f, 40f, 1f), 1000f, "a row at or over the horizon reads far");
    }

    // URP gives a camera with a stack no jitter (UniversalCameraData.IsTemporalAAEnabled), so stacking the lines camera under TAA
    // or a temporal upscaler took the whole Keeper's view's smoothing away (the 12-10 review of the 6.7 upgrade).
    [Test]
    public void TheLinesCamera_IsStackedOnlyWhenNothingSmoothsOverTime()
    {
        TestScenes.StartClean();
        var owner = new GameObject("Keeper view (test)");
        var camera = new GameObject("Keeper camera (test)").AddComponent<Camera>();
        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        var settings = ScriptableObject.CreateInstance<KeeperViewSettings>();
        var look = new KeeperLook();
        GameOptions.KeeperDepthOfField.Preview(1f);
        try
        {
            GraphicsOptions.OwnAntiAliasing = false;
            data.antialiasing = AntialiasingMode.None;
            look.Update(owner.transform, camera, 0.4f, 30f, settings);
            Assert.AreEqual(1, data.cameraStack.Count, "with MSAA or none, the lines go over the blur on their own camera");
            Assert.AreEqual(0, camera.cullingMask & (1 << KeeperLook.LineLayer), "which alone draws their layer");

            data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
            look.Update(owner.transform, camera, 0.4f, 30f, settings);
            Assert.AreEqual(0, data.cameraStack.Count, "under TAA the view's camera keeps no stack, and so its jitter");
            // A new camera sees Everything (-1), as the game's does: that mask once read as "none saved" and the layer never came back.
            Assert.AreNotEqual(0, camera.cullingMask & (1 << KeeperLook.LineLayer), "and draws the lines itself again");

            data.antialiasing = AntialiasingMode.None;
            GraphicsOptions.OwnAntiAliasing = true;
            look.Update(owner.transform, camera, 0.4f, 30f, settings);
            Assert.AreEqual(0, data.cameraStack.Count, "nor under an upscaler that anti-aliases over frames (STP, DLSS, FSR)");
        }
        finally
        {
            GraphicsOptions.OwnAntiAliasing = false;
            GameOptions.KeeperDepthOfField.EndPreview();
            look.Release();
            foreach (Volume volume in owner.GetComponentsInChildren<Volume>(true))
            {
                if (volume.sharedProfile == null)
                {
                    continue;
                }

                foreach (VolumeComponent component in volume.sharedProfile.components)
                {
                    Object.DestroyImmediate(component);
                }

                Object.DestroyImmediate(volume.sharedProfile);
            }

            Object.DestroyImmediate(owner);
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(settings);
            TestScenes.StartClean();
        }
    }

    // ----- Keys -----

    [Test]
    public void Backquote_OpensTheView_AndTheKeeperKeysReachTheirActions()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        (Key key, InputAction action)[] cases =
        {
            (Key.Backquote, GameInput.KeeperView), (Key.Space, GameInput.KeeperFindMe), (Key.F, GameInput.KeeperFollow),
            (Key.Digit6, GameInput.KeeperClearArea),
        };

        foreach ((Key key, InputAction action) in cases)
        {
            Assert.IsNotNull(action);
            Press(keyboard[key]);
            Assert.IsTrue(action.WasPressedThisFrame(), $"{key} should press {action.actionMap.name}/{action.name}");
            Release(keyboard[key]);
        }

        Press(keyboard.wKey);
        Assert.AreEqual(Vector2.up, GameInput.KeeperPan.ReadValue<Vector2>());
        Release(keyboard.wKey);
        Press(keyboard.qKey);
        Assert.Less(GameInput.KeeperTurn.ReadValue<float>(), 0f, "Q turns left");
        Release(keyboard.qKey);
        Press(keyboard.eKey);
        Assert.Greater(GameInput.KeeperTurn.ReadValue<float>(), 0f, "E turns right");
        Release(keyboard.eKey);
        Press(mouse.leftButton);
        Assert.IsTrue(GameInput.KeeperSelect.WasPressedThisFrame(), "the left button picks");
        Release(mouse.leftButton);
        Press(mouse.middleButton);
        Assert.IsTrue(GameInput.KeeperDrag.IsPressed(), "the middle button drags the ground");
        Release(mouse.middleButton);
    }

    [Test]
    public void OnAPad_TheDpadWalksTheOrdersAndThePeople_AndTheBumpersTheAlerts()
    {
        var pad = InputSystem.AddDevice<Gamepad>();
        (UnityEngine.InputSystem.Controls.ButtonControl button, InputAction action, float sign)[] cases =
        {
            (pad.dpad.left, GameInput.KeeperCommand, -1f), (pad.dpad.right, GameInput.KeeperCommand, 1f),
            (pad.dpad.up, GameInput.KeeperPerson, -1f), (pad.dpad.down, GameInput.KeeperPerson, 1f),
            (pad.leftShoulder, GameInput.KeeperAlert, -1f), (pad.rightShoulder, GameInput.KeeperAlert, 1f),
        };

        foreach (var (button, action, sign) in cases)
        {
            Assert.IsNotNull(action);
            Press(button);
            Assert.IsTrue(action.WasPressedThisFrame(), $"{button.name} presses {action.name}");
            Assert.AreEqual(sign, Mathf.Sign(action.ReadValue<float>()), $"{button.name} goes the right way along {action.name}");
            Release(button);
        }

        // RT is the context (a tap its default, held its radial), LT the box (Docs/KeepersViewUX_2026-11-30.md step 8).
        Press(pad.rightTrigger);
        Assert.IsTrue(GameInput.KeeperContext.WasPressedThisFrame(), "RT gives the context");
        Release(pad.rightTrigger);
        Press(pad.leftTrigger);
        Assert.IsTrue(GameInput.KeeperBox.IsPressed(), "LT holds a box");
        Release(pad.leftTrigger);

        // The keyboard steps through the people (, and .) and the alerts ([ and ]) too (the user, 2026-12-01: "still a lot of buttons to
        // press"); the orders' axis, the context and the box stay the pad's (the bar is clicked or has its own keys, the right-click is the
        // context).
        var keyboard = InputSystem.AddDevice<Keyboard>();
        (UnityEngine.InputSystem.Controls.KeyControl key, InputAction action, float sign)[] keys =
        {
            (keyboard.commaKey, GameInput.KeeperPerson, -1f), (keyboard.periodKey, GameInput.KeeperPerson, 1f),
            (keyboard.leftBracketKey, GameInput.KeeperAlert, -1f), (keyboard.rightBracketKey, GameInput.KeeperAlert, 1f),
        };

        foreach (var (key, action, sign) in keys)
        {
            Press(key);
            Assert.IsTrue(action.WasPressedThisFrame(), $"{key.name} presses {action.name}");
            Assert.AreEqual(sign, Mathf.Sign(action.ReadValue<float>()), $"{key.name} goes the right way along {action.name}");
            Release(key);
        }

        foreach (InputAction action in new[] { GameInput.KeeperCommand, GameInput.KeeperContext, GameInput.KeeperBox })
        {
            foreach (InputBinding binding in action.bindings)
            {
                StringAssert.DoesNotStartWith("<Keyboard>", binding.path);
            }
        }
    }

    // The bar's last click-only orders on keys (the user, 2026-12-01): repair on U, clearing every ring or post on Ctrl beside the
    // number that draws them (6 clears an area, 4 sets a post: KeeperView.Shortcuts asks the Ctrl ones first).
    [Test]
    public void TheBarsLastOrders_HaveKeys()
    {
        var keyboard = InputSystem.AddDevice<Keyboard>();
        Press(keyboard.uKey);
        Assert.IsTrue(GameInput.KeeperRepair.WasPressedThisFrame(), "U orders a repair");
        Release(keyboard.uKey);

        foreach (var (key, action) in new[] { (keyboard.digit6Key, GameInput.KeeperClearRings), (keyboard.digit4Key, GameInput.KeeperClearPosts) })
        {
            Press(key);
            Assert.IsFalse(action.WasPressedThisFrame(), $"{key.name} alone doesn't clear");
            Release(key);
            Press(keyboard.leftCtrlKey);
            Press(key);
            Assert.IsTrue(action.WasPressedThisFrame(), $"Ctrl+{key.name} clears");
            Release(key);
            Release(keyboard.leftCtrlKey);
            Assert.AreEqual($"Ctrl+{key.displayName}", GameInput.KeyLabel(action, GameInput.KeyboardMouse), "named whole on the bar");
        }
    }

    [Test]
    public void KeeperKeys_ShareKeysWithWalking_ButNotWithWindowOrSystemKeys()
    {
        RebindRow Row(string path) => new RebindRow("", "", path);
        Assert.IsFalse(InputRebinds.CanMeet(Row("Keeper/Pan"), Row("Player/Move")), "WASD pans the view and walks: never at once");
        Assert.IsFalse(InputRebinds.CanMeet(Row("Keeper/Turn"), Row("Player/Interact")), "E turns the view; Interact is held meanwhile");
        Assert.IsTrue(InputRebinds.CanMeet(Row("Keeper/FindMe"), Row("Player/Haven")), "the Haven key works in the view");
        Assert.IsTrue(InputRebinds.CanMeet(Row("Keeper/Select"), Row("System/QuickSave")), "System keys always work");
        Assert.IsTrue(InputRebinds.CanMeet(Row("Keeper/Pan"), Row("Keeper/Follow")));
        Assert.IsFalse(InputRebinds.CanMeet(Row("Keeper/Pan"), Row("Build/Rotate")), "the view's keys wait while a building is placed");
        Assert.IsTrue(InputRebinds.CanMeet(Row("Keeper/Drag"), Row("Camera/Orbit")), "the view turns on the camera's own button");
        Assert.IsFalse(InputRebinds.CanMeet(Row("Keeper/Drag"), Row("Camera/ToggleStyle")), "the style key does nothing in the view");
        Assert.IsTrue(InputRebinds.CanMeet(Row("Player/Move"), Row("Player/Dodge")), "the rest as before");
        Assert.IsFalse(InputRebinds.CanMeet(Row("Player/Move"), Row("Build/Rotate")), "build keys as before");
    }

    [Test]
    public void EveryKeptWindowKey_IsAnsweredInTheView()
    {
        foreach (string path in PlayerControl.WindowKeyPaths)
        {
            Assert.IsTrue(WindowKeys.Answers(path), $"{path} is kept in the view but nothing there opens it (WindowKeys)");
        }

        Assert.IsFalse(WindowKeys.Answers("Player/Attack"), "the canary: a key that isn't a window's");
        CollectionAssert.Contains(PlayerControl.WindowKeyPaths, "Player/WindowsWheel", "a controller reaches the windows from the view");
    }

    [Test]
    public void BuildersGoToAScaffold_InStepWithTheWorkLeft()
    {
        Assert.AreEqual(1, ResidentLife.BuildersFor(6f), "a flower bed takes one");
        Assert.AreEqual(2, ResidentLife.BuildersFor(25f));
        Assert.AreEqual(3, ResidentLife.BuildersFor(100f), "a hall takes three");
    }

    [Test]
    public void EveryKeptWindowKey_IsARealActionAndARebindRow()
    {
        Assert.Greater(PlayerControl.WindowKeyPaths.Length, 5);
        foreach (string path in PlayerControl.WindowKeyPaths)
        {
            Assert.IsNotNull(actions.FindAction(path), path);
            bool listed = false;
            foreach (RebindRow row in InputRebinds.Rows)
            {
                listed |= row.ActionPath == path;
            }

            Assert.IsTrue(listed, $"{path} can be rebound");
        }
    }
}
