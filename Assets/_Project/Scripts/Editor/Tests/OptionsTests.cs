using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The settings: their ranges, presets and defaults, and the controls list against the Input Actions asset.</summary>
public sealed class OptionsTests
{
    // The systems review, 2026-11-21: a HUD setting can be shown over the game before it is saved; the preview saves nothing.
    [Test]
    public void APreview_ShowsAValue_WithoutSavingIt()
    {
        GameOption option = GameOptions.UiScale;
        float saved = option.Value;
        float other = Mathf.Approximately(saved, 1.25f) ? 1f : 1.25f;
        int heard = 0;
        void Count(GameOption changed)
        {
            if (changed == option)
            {
                heard++;
            }
        }

        GameOption.AnyChanged += Count;
        try
        {
            option.Preview(other);
            Assert.AreEqual(other, option.Value, 0.001f, "what the HUD reads during the preview");
            Assert.AreEqual(saved, PlayerPrefs.GetFloat("SafeHaven.Option.UiScale", saved), 0.001f);
            option.EndPreview();
            Assert.AreEqual(saved, option.Value, 0.001f, "back to the saved value");
            Assert.AreEqual(2, heard, "the HUD hears both changes");
        }
        finally
        {
            GameOption.AnyChanged -= Count;
            option.EndPreview();
        }
    }

    private readonly Dictionary<GameOption, float> before = new Dictionary<GameOption, float>();

    private static IEnumerable<GameOption> Everything()
    {
        return GameOptions.Gameplay.Concat(GameOptions.Graphics).Concat(GameOptions.Look).Concat(GameOptions.Controls).Concat(GameOptions.Accessibility)
            .Concat(new[] { GameOptions.Upscaling, GameOptions.VSync, GameOptions.FrameLimit, GameOptions.MuteUnfocused });
    }

    [SetUp]
    public void Remember()
    {
        foreach (GameOption option in Everything())
        {
            before[option] = option.Value;
        }
    }

    // The player's own preferences are in the same place, so they go back as they were.
    [TearDown]
    public void Restore()
    {
        foreach (KeyValuePair<GameOption, float> saved in before)
        {
            saved.Key.Value = saved.Value;
        }

        before.Clear();
        InputSystem.actions.RemoveAllBindingOverrides();
        InputRebinds.Load();
    }

    [Test]
    public void AValueStaysInItsRangeAndSnapsToItsStep()
    {
        GameOption option = GameOptions.RenderScale;
        option.Value = 5f;
        Assert.AreEqual(1f, option.Value, 0.001f);
        option.Value = 0f;
        Assert.AreEqual(0.5f, option.Value, 0.001f);
        option.Value = 0.77f;
        Assert.AreEqual(0.75f, option.Value, 0.001f);
    }

    // A saved Upscaling choice is its index: Unity 6.7's FSR 3, FSR 4 and Auto went after the five there were, and GraphicsOptions
    // finds each by the same index.
    [Test]
    public void UpscalingChoices_KeepTheirSavedIndices()
    {
        string[] choices = GameOptions.Upscaling.Choices;
        Assert.AreEqual(new[] { "Bilinear", "FSR", "STP", "DLSS", "FSR 2" }, choices.Take(5).ToArray(), "the choices saved before Unity 6.7");
        Assert.AreEqual("STP", choices[GraphicsOptions.StpChoice]);
        Assert.AreEqual("DLSS", choices[GraphicsOptions.DlssChoice]);
        Assert.AreEqual("FSR 2", choices[GraphicsOptions.Fsr2Choice]);
        Assert.AreEqual("FSR 3", choices[GraphicsOptions.Fsr3Choice]);
        Assert.AreEqual("FSR 4", choices[GraphicsOptions.Fsr4Choice]);
        Assert.AreEqual("Auto", choices[GraphicsOptions.AutoChoice]);
        Assert.AreEqual(GraphicsOptions.AutoChoice + 1, choices.Length, "every choice is one GraphicsOptions knows");
    }

    // DLSS under any MSAA drew a black world with only the UI on top (the user's build, 2026-11-19): DLSS and FSR 2 take MSAA off.
    [Test]
    public void DlssAndFsr2RunWithoutMsaa()
    {
        for (int choice = 0; choice <= 4; choice++)
        {
            Assert.AreEqual(1, GraphicsOptions.MsaaSamplesFor(choice, true), $"anti-aliasing choice {choice} under DLSS or FSR 2");
        }

        Assert.AreEqual(new[] { 1, 2, 4, 8, 1 }, Enumerable.Range(0, 5).Select(c => GraphicsOptions.MsaaSamplesFor(c, false)).ToArray(),
            "without them every choice keeps its own samples");
    }

#if ENABLE_UPSCALER_FRAMEWORK
    // Since Unity 6.7 URP skips a temporal upscaler under MSAA, so STP with MSAA on only stretched the picture (12-10). The
    // choices that take MSAA off are the ones URP itself calls temporal, asked of each upscaler rather than copied here.
    [Test]
    public void TheUpscalersThatTakeMsaaOff_AreTheOnesUrpCallsTemporal()
    {
        for (int choice = 0; choice < GraphicsOptions.AutoChoice; choice++)
        {
            string id = GraphicsOptions.UpscalerIdOf(choice);
            Assert.IsTrue(UnityEngine.Rendering.UpscalerRegistry.s_RegisteredUpscalers.TryGetValue(id, out var registered),
                $"URP has the upscaler \"{id}\" (choice {choice})");
            var upscaler = (UnityEngine.Rendering.IUpscaler)System.Activator.CreateInstance(registered.UpscalerType);
            Assert.AreEqual(upscaler.isTemporal, GraphicsOptions.AntiAliasesItself(id), $"{id}: MSAA off exactly when URP calls it temporal");
        }

        Assert.AreEqual("", GraphicsOptions.UpscalerIdOf(GraphicsOptions.AutoChoice), "Auto asks for none of its own");
    }
#endif

    [Test]
    public void AChangeIsReportedOnce()
    {
        GameOption option = GameOptions.DamageNumbers;
        int heard = 0;
        void Count(GameOption changed)
        {
            if (changed == option)
            {
                heard++;
            }
        }

        GameOption.AnyChanged += Count;
        option.Value = option.On ? 0f : 1f;
        float same = option.Value;
        option.Value = same;
        GameOption.AnyChanged -= Count;
        Assert.AreEqual(1, heard);
    }

    [Test]
    public void ValuesReadTheWayThePlayerExpects()
    {
        GameOptions.DamageNumbers.Value = 1f;
        Assert.AreEqual("On", GameOptions.DamageNumbers.ValueText);
        GameOptions.AntiAliasing.Value = 4f;
        Assert.AreEqual("TAA", GameOptions.AntiAliasing.ValueText, "temporal, as a choice");
        GameOptions.AntiAliasing.Value = 2f;
        Assert.AreEqual("4x MSAA", GameOptions.AntiAliasing.ValueText);
        GameOptions.ScreenShake.Value = 0.5f;
        Assert.AreEqual("50%", GameOptions.ScreenShake.ValueText);
    }

    // The user (2026-11-20): settings change only when saved. The Options screen edits a draft; nothing reaches the setting before Apply.
    [Test]
    public void ADraftChangesNothingUntilItIsSaved()
    {
        GameOption option = GameOptions.ScreenShake;
        option.Value = 1f;
        var draft = new OptionsDraft();
        draft.Set(option, 0.25f);
        Assert.AreEqual(1f, option.Value, 0.001f, "still the saved value");
        Assert.AreEqual(0.25f, draft.Get(option), 0.001f, "the screen shows the new one");
        Assert.IsTrue(draft.IsChanged(option));
        Assert.AreEqual(1, draft.Count);

        draft.Set(option, 1f);
        Assert.IsFalse(draft.HasChanges, "set back to what is saved, it is no change");

        draft.Set(option, 0.5f);
        draft.Discard();
        Assert.AreEqual(1f, option.Value, 0.001f, "discarded");
        Assert.IsFalse(draft.HasChanges);

        draft.Set(option, 0.5f);
        draft.Apply();
        Assert.AreEqual(0.5f, option.Value, 0.001f, "saved");
        Assert.IsFalse(draft.HasChanges, "nothing left unsaved after saving");
    }

    [Test]
    public void ADraftAppliesItsFirstChangesFirst()
    {
        var draft = new OptionsDraft();
        var applied = new List<string>();
        draft.Set("member", "Member", () => 0f, value => applied.Add("member"), 1f);
        draft.Set("preset", "Preset", () => 0f, value => applied.Add("preset"), 1f, first: true);
        draft.Set("other", "Other", () => 0f, value => applied.Add("other"), 1f);
        CollectionAssert.AreEqual(new[] { "Member", "Preset", "Other" }, draft.Labels(), "listed in the order changed");
        draft.Apply();
        CollectionAssert.AreEqual(new[] { "preset", "member", "other" }, applied, "the preset before the settings it sets");
    }

    [Test]
    public void TheDraftFindsThePresetItsValuesMatch()
    {
        var draft = new OptionsDraft();
        for (int i = 0; i < GameOptions.PresetMembers.Count; i++)
        {
            draft.Set(GameOptions.PresetMembers[i], GameOptions.PresetValue(GameOptions.PresetLow, i));
        }

        Assert.AreEqual(GameOptions.PresetLow, GameOptions.MatchingPreset(draft.Get));
        draft.Set(GameOptions.GrassDensity, 0.55f);
        Assert.AreEqual(GameOptions.PresetCustom, GameOptions.MatchingPreset(draft.Get));
    }

    [Test]
    public void TheDefaultsAreTheGameAsMade()
    {
        foreach (GameOption member in GameOptions.PresetMembers)
        {
            member.ResetToDefault();
        }

        Assert.AreEqual(GameOptions.PresetUltra, GameOptions.MatchingPreset(), "defaults must be the Ultra preset");
        Assert.AreEqual(1f, GameOptions.RenderScale.Value, 0.001f);
        Assert.AreEqual(2, GameOptions.AntiAliasing.Index, "4x MSAA, as in the render asset");
        Assert.IsTrue(GameOptions.AmbientOcclusion.On);
        Assert.AreEqual(TerrainSurface.DetailQuality.Ultra, (TerrainSurface.DetailQuality)GameOptions.TerrainDetail.Index);
    }

    [Test]
    public void EveryPresetIsRecognisedAndATweakIsCustom(
        [Values(GameOptions.PresetLow, GameOptions.PresetMedium, GameOptions.PresetHigh, GameOptions.PresetUltra)] int preset)
    {
        GameOptions.ApplyPreset(preset);
        Assert.AreEqual(preset, GameOptions.MatchingPreset());
        GameOptions.GrassDensity.Value = 0.55f;
        Assert.AreEqual(GameOptions.PresetCustom, GameOptions.MatchingPreset());
    }

    [Test]
    public void DialogueSpeedAndSubtitlesFollowTheSetting()
    {
        GameOptions.TextSpeed.Value = 3f;
        Assert.IsTrue(float.IsInfinity(GameOptions.DialogueLettersPerSecond(55f)));
        GameOptions.TextSpeed.Value = 1f;
        Assert.AreEqual(55f, GameOptions.DialogueLettersPerSecond(55f), 0.001f);
        Assert.AreEqual(1f, GameOptions.SubtitleHold, 0.001f);
        GameOptions.TextSpeed.Value = 0f;
        Assert.Greater(GameOptions.SubtitleHold, 1f);
    }

    [Test]
    public void TheFrameLimitListMatchesItsNames()
    {
        GameOptions.FrameLimit.Value = 0f;
        Assert.AreEqual(-1, GameOptions.FrameRate);
        for (int i = 1; i < GameOptions.FrameLimit.Choices.Length; i++)
        {
            GameOptions.FrameLimit.Value = i;
            Assert.AreEqual(GameOptions.FrameLimit.Choices[i], GameOptions.FrameRate.ToString());
        }
    }

    [Test]
    public void ScreenShakeOffAddsNone()
    {
        // With shake on, a blow is felt: without this half, a CameraShake that never shook would pass as well.
        GameOptions.ScreenShake.Value = 1f;
        CameraShake.Add(0.5f);
        Assert.GreaterOrEqual(CameraShake.Trauma, 0.45f, "shake on: a blow shakes the view");

        GameOptions.ScreenShake.Value = 0f;
        float start = CameraShake.Trauma;
        CameraShake.Add(0.5f);
        Assert.LessOrEqual(CameraShake.Trauma, start);
    }

    [Test]
    public void EveryRowHasAnActionAndAKeySomewhere()
    {
        foreach (RebindRow row in InputRebinds.Rows)
        {
            InputAction action = InputSystem.actions.FindAction(row.ActionPath);
            Assert.IsNotNull(action, row.ActionPath);
            Assert.IsTrue(InputRebinds.HasBinding(row, GameInput.KeyboardMouse) || InputRebinds.HasBinding(row, GameInput.Gamepad), row.Label + " has no key at all");
        }
    }

    [Test]
    public void TheControlsListCoversEveryPlayerAction()
    {
        var listed = new HashSet<string>(InputRebinds.Rows.Select(row => row.ActionPath));
        foreach (InputAction action in InputSystem.actions.FindActionMap("Player").actions)
        {
            Assert.IsTrue(listed.Contains("Player/" + action.name), action.name + " can't be rebound");
        }
    }

    [Test]
    public void TheRowsDontShareAKeyOutOfTheBox()
    {
        // A key may repeat only between rows that never work at the same moment (InputRebinds.CanMeet: build mode's own map, the
        // Keeper's view's map while walking is held), as rebinding allows.
        var seen = new Dictionary<string, List<RebindRow>>();
        int shared = 0;
        foreach (RebindRow row in InputRebinds.Rows)
        {
            if (!InputRebinds.HasBinding(row, GameInput.KeyboardMouse))
            {
                continue;
            }

            InputAction action = InputSystem.actions.FindAction(row.ActionPath);
            string path = action.bindings[InputRebinds.BindingIndex(action, row.Part, GameInput.KeyboardMouse)].effectivePath.ToLowerInvariant();
            if (row.Section == "Camera and Building")
            {
                // Build mode has its own map, so its keys may repeat those of the others.
                continue;
            }

            if (!seen.TryGetValue(path, out List<RebindRow> before))
            {
                seen[path] = before = new List<RebindRow>();
            }

            foreach (RebindRow other in before)
            {
                Assert.IsFalse(InputRebinds.CanMeet(row, other), $"{row.Label} and {other.Label} share {path} and work at the same moment");
                shared++;
            }

            before.Add(row);
        }

        Assert.Greater(seen.Count, 20, "the keyboard rows were read");
        Assert.Greater(shared, 0, "the Keeper's view repeats walking's keys, which this rule allows");
    }

    [Test]
    public void AKeyInUseIsFound()
    {
        RebindRow dodge = InputRebinds.Rows.First(row => row.ActionPath == "Player/Dodge");
        RebindRow interact = InputRebinds.Rows.First(row => row.ActionPath == "Player/Interact");
        InputAction action = InputSystem.actions.FindAction(interact.ActionPath);
        string key = action.bindings[InputRebinds.BindingIndex(action, null, GameInput.KeyboardMouse)].effectivePath;
        Assert.IsTrue(InputRebinds.TryFindConflict(dodge, GameInput.KeyboardMouse, key, out RebindRow other));
        Assert.AreEqual("Interact", other.Label);
        Assert.IsFalse(InputRebinds.TryFindConflict(interact, GameInput.KeyboardMouse, key, out _), "a row doesn't conflict with itself");
    }

    [Test]
    public void BuildKeysDontCountAsInUseElsewhere()
    {
        RebindRow rotate = InputRebinds.Rows.First(row => row.ActionPath == "Build/Rotate");
        RebindRow interact = InputRebinds.Rows.First(row => row.ActionPath == "Player/Interact");
        InputAction action = InputSystem.actions.FindAction(interact.ActionPath);
        string key = action.bindings[InputRebinds.BindingIndex(action, null, GameInput.KeyboardMouse)].effectivePath;
        Assert.IsFalse(InputRebinds.TryFindConflict(rotate, GameInput.KeyboardMouse, key, out _));
    }

    [Test]
    public void ARebindShowsInTheLabelsAndResetBringsItBack()
    {
        InputAction action = GameInput.SwapWeapon;
        string original = GameInput.KeyLabel(action);
        action.ApplyBindingOverride(InputRebinds.BindingIndex(action, null, GameInput.KeyboardMouse), "<Keyboard>/k");
        Assert.AreEqual("K", GameInput.KeyLabel(action));
        InputSystem.actions.RemoveAllBindingOverrides();
        Assert.AreEqual(original, GameInput.KeyLabel(action));
    }

    [Test]
    public void UltraShadows_AreTheDefault()
    {
        // The ground's own relief shadows only resolve in an 8K sun shadow map at the usual top-down zoom (2026-11-09).
        // The top choice is the default, however many choices there are and whatever they are called.
        Assert.AreEqual(GameOptions.Shadows.Choices.Length - 1, GameOptions.Shadows.Default, 1e-4f);
    }

    // Surface Cache GI (URP 17.7) on DirectX 11 runs on URP's compute ray tracing by itself, about +46 ms a frame (12-10): it may run
    // only built in, on Direct3D 12 with hardware ray queries this player can use, and asked for. Each case holds back exactly one
    // of those, so a check that went missing lets that case through.
    [Test]
    public void RayTracedLight_RunsOnlyBuiltIn_OnDirect3D12HardwareRayTracing_WhenAskedFor()
    {
        const UnityEngine.Rendering.GraphicsDeviceType Dx12 = UnityEngine.Rendering.GraphicsDeviceType.Direct3D12;
        Assert.IsTrue(GraphicsOptions.RayTracedLightDecision(true, Dx12, true, true, true, true, out string why), why);
        Assert.IsNotEmpty(why, "says why it runs");

        var heldBack = new (string name, bool built, UnityEngine.Rendering.GraphicsDeviceType api, bool rayTracing, bool inline, bool backend, bool asked)[]
        {
            ("not built in", false, Dx12, true, true, true, true),
            ("DirectX 11 with ray tracing", true, UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, true, true, true, true),
            ("Vulkan with ray tracing", true, UnityEngine.Rendering.GraphicsDeviceType.Vulkan, true, true, true, true),
            ("DirectX 12 without ray tracing", true, Dx12, false, true, true, true),
            ("DirectX 12 without inline ray tracing", true, Dx12, true, false, true, true),
            ("DirectX 12 without the hardware backend in the player", true, Dx12, true, true, false, true),
            ("DirectX 12 with inline ray tracing, not asked for", true, Dx12, true, true, true, false),
        };
        foreach (var held in heldBack)
        {
            Assert.IsFalse(GraphicsOptions.RayTracedLightDecision(held.built, held.api, held.rayTracing, held.inline, held.backend, held.asked,
                out string reason), held.name);
            Assert.IsNotEmpty(reason, $"{held.name}: says why it is off");
            Assert.AreNotEqual(why, reason, $"{held.name}: says why it is off, not why it would run");
        }
    }
}
