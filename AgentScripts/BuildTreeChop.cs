using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Felling with a wide two-handed side chop (the user, 2026-12-08: "Do we have a wide two-handed sidechop we can use instead? ... The
/// hatchet should also be a two-handed tool"). Of the clips in the project, the Stylized pack's Combat_2H_Attack02 is the one that keeps both
/// hands on the haft, sweeps level across the front (0.84 m at 0.9-1.3 m high) and stands in place (Kevin Iglesias' Attack2H01/03 step
/// across the ground; Quaternius' TreeChopping_Loop swings one-handed). It is copied as a looping clip (work swings loop and are held by
/// WorkSpeed), put in the PlayerAnimator's Interaction layer as Chop Tree (and Chop Tree Left, mirrored, for the left-handed) on
/// Interaction = ChopTree (10), and given to the Chopping emote the residents fell with, so they swing as the player does.
/// unity command script run --file AgentScripts/BuildTreeChop.cs --entry BuildTreeChop.All
/// </summary>
public static class BuildTreeChop
{
    private const string Player = "Assets/_Project/Animation/Controllers/PlayerAnimator.controller";
    private const string Villager = "Assets/_Project/Animation/Controllers/Villager.controller";
    private const string Source = "Assets/StylizedCharacter/Animations/Character/Human/Male/A_Hu_M_BasePack.fbx";
    private const string SourceClip = "Combat_2H_Attack02";
    private const string Looping = "Assets/_Project/Animation/Clips/Chop Tree Side.anim";
    private const int ChopTree = 10;

    public static string All()
    {
        var report = new StringBuilder();
        AnimationClip clip = LoopingCopy(report);
        var player = AssetDatabase.LoadAssetAtPath<AnimatorController>(Player);
        report.Append(States(player, clip));
        // The emote loops by itself (residents felling): it strikes and comes back, never swinging through over the shoulder.
        AnimationClip strike = StrikeAndReturn(clip, report);
        report.Append(Emote(player, strike, "Player"));
        report.Append(Emote(AssetDatabase.LoadAssetAtPath<AnimatorController>(Villager), strike, "Villager"));
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static AnimationClip LoopingCopy(StringBuilder report)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(Looping);
        if (existing != null)
        {
            report.Append("Clip kept. ");
            return existing;
        }

        AnimationClip source = null;
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(Source))
        {
            if (asset is AnimationClip candidate && candidate.name == SourceClip)
            {
                source = candidate;
            }
        }

        AnimationClip copy = Object.Instantiate(source);
        copy.name = "Chop Tree Side";
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(copy);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(copy, settings);
        AssetDatabase.CreateAsset(copy, Looping);
        report.Append($"Looping copy of {SourceClip} made. ");
        return copy;
    }

    private const string StrikeClip = "Assets/_Project/Animation/Clips/Chop Tree Strike.anim";
    // The player's chop owns these (GatheringMinigameSettings: Chop Swing Contact, Return Seconds): the residents' strike stops and eases
    // back as the player's does. Rerun this after changing them.
    private static float Contact => GatheringMinigameSettings.Current.SwingContact(InteractionAnimation.ChopTree);
    private static float ReturnSeconds => GatheringMinigameSettings.Current.ReturnSeconds;
    private const float Rate = 60f;

    // The swing to just past contact, then the same path back to the start at a slower pace, as one looping clip: the residents' chop
    // (the Chopping emote) stops at the trunk as the player's does (the user, 2026-12-08), and the loop joins seamlessly.
    private static AnimationClip StrikeAndReturn(AnimationClip source, StringBuilder report)
    {
        var made = new AnimationClip { name = "Chop Tree Strike", frameRate = Rate };
        foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
            var keys = new System.Collections.Generic.List<Keyframe>();
            for (float time = 0f; time <= Contact + 1e-4f; time += 1f / Rate)
            {
                keys.Add(new Keyframe(time, curve.Evaluate(time)));
            }

            for (float back = 1f / Rate; back <= ReturnSeconds + 1e-4f; back += 1f / Rate)
            {
                float eased = Mathf.SmoothStep(0f, 1f, back / ReturnSeconds);
                keys.Add(new Keyframe(Contact + back, curve.Evaluate(Contact * (1f - eased))));
            }

            var built = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < built.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(built, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(built, i, AnimationUtility.TangentMode.ClampedAuto);
            }

            AnimationUtility.SetEditorCurve(made, binding, built);
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(made);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(made, settings);
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(StrikeClip);
        if (existing != null)
        {
            EditorUtility.CopySerialized(made, existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            report.Append("Strike clip remade. ");
            return existing;
        }

        AssetDatabase.CreateAsset(made, StrikeClip);
        report.Append("Strike clip made. ");
        return made;
    }

    // As Mine Wall Right and Left: from None while interacting with Interaction = 10 (handedness picks the side), back to None when
    // either changes. The swing is held and released through WorkSpeed (PlayerAnimationController's work swing).
    private static string States(AnimatorController controller, AnimationClip clip)
    {
        AnimatorStateMachine machine = null;
        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            if (layer.name == "Interaction")
            {
                machine = layer.stateMachine;
            }
        }

        AnimatorState none = Find(machine, "None");
        AnimatorState wall = Find(machine, "Mine Wall Right");
        int made = 0;
        foreach (bool left in new[] { false, true })
        {
            string name = left ? "Chop Tree Left" : "Chop Tree";
            AnimatorState state = Find(machine, name);
            if (state == null)
            {
                state = machine.AddState(name, new Vector3(290f, left ? 430f : 370f, 0f));
                made++;
            }

            state.motion = clip;
            state.mirror = left;
            state.speedParameter = "WorkSpeed";
            state.speedParameterActive = true;
            state.writeDefaultValues = wall.writeDefaultValues;
            foreach (AnimatorStateTransition old in none.transitions)
            {
                if (old.destinationState == state)
                {
                    none.RemoveTransition(old);
                }
            }

            foreach (AnimatorStateTransition old in state.transitions)
            {
                state.RemoveTransition(old);
            }

            AnimatorStateTransition into = none.AddTransition(state);
            Shape(into);
            into.AddCondition(AnimatorConditionMode.Equals, ChopTree, "Interaction");
            into.AddCondition(AnimatorConditionMode.If, 0f, "Interacting");
            into.AddCondition(left ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, "LeftHanded");
            AnimatorStateTransition stop = state.AddTransition(none);
            Shape(stop);
            stop.AddCondition(AnimatorConditionMode.IfNot, 0f, "Interacting");
            AnimatorStateTransition other = state.AddTransition(none);
            Shape(other);
            other.AddCondition(AnimatorConditionMode.NotEqual, ChopTree, "Interaction");
        }

        EditorUtility.SetDirty(controller);
        return $"Player: {made} chop states made. ";
    }

    private static void Shape(AnimatorStateTransition transition)
    {
        transition.hasExitTime = false;
        transition.duration = 0.2f;
    }

    private static string Emote(AnimatorController controller, AnimationClip clip, string label)
    {
        int set = 0;
        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            AnimatorState state = Find(layer.stateMachine, "Emote Chopping");
            if (state != null)
            {
                state.motion = clip;
                set++;
            }
        }

        EditorUtility.SetDirty(controller);
        return $"{label}: Emote Chopping swings two-handed ({set}). ";
    }

    private static AnimatorState Find(AnimatorStateMachine machine, string name)
    {
        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state.name == name)
            {
                return child.state;
            }
        }

        return null;
    }
}
