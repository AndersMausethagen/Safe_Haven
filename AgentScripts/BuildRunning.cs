using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Running on foot (PlayerRunning, 2026-12-08): puts the Stylized pack's Sprint_Forward into the player's locomotion trees at the speed
/// of a run, and PlayerRunning on the PlayerArmature. Safe to run again: a tree that has the sprint already keeps it, and its point
/// follows PlayerMovementSettings' run speed.
/// unity command script run --file AgentScripts/BuildRunning.cs --entry BuildRunning.All
/// </summary>
public static class BuildRunning
{
    private const string ControllerPath = "Assets/_Project/Animation/Controllers/PlayerAnimator.controller";
    private const string ClipsPath = "Assets/StylizedCharacter/Animations/Character/Human/Male/A_Hu_M_BasePack.fbx";
    private const string PlayerPrefab = "Assets/_Project/Prefabs/Characters/PlayerArmature.prefab";
    private const string SettingsPath = "Assets/_Project/Data/Player/PlayerMovementSettings.asset";
    private const string SprintClip = "Sprint_Forward";

    public static string All()
    {
        var report = new StringBuilder();
        var settings = AssetDatabase.LoadAssetAtPath<PlayerMovementSettings>(SettingsPath);
        float runSpeed = settings != null ? settings.MoveSpeed * settings.RunSpeed : 6.75f;
        report.Append(Trees(runSpeed)).Append(' ');
        report.Append(Prefab());
        return report.ToString();
    }

    // The plain Locomotion trees (1D on Speed: idle, walk, run) get the sprint as their last point; the combat strafe trees (2D on
    // MoveX/MoveZ) get it straight ahead, beyond the forward run. The swing-legs trees play only under a swing, when nobody runs.
    private static string Trees(float runSpeed)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        AnimationClip sprint = null;
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(ClipsPath))
        {
            if (asset is AnimationClip clip && clip.name == SprintClip)
            {
                sprint = clip;
            }
        }

        if (controller == null || sprint == null)
        {
            return $"Missing: controller {controller != null}, {SprintClip} {sprint != null}.";
        }

        int added = 0, moved = 0;
        foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
        {
            if ((child.state.name == "Locomotion" || child.state.name == "Combat Locomotion") && child.state.motion is BlendTree top)
            {
                Walk(top, sprint, runSpeed, ref added, ref moved);
            }
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssetIfDirty(controller);
        return $"Sprint at {runSpeed:0.00} m/s: {added} trees given it, {moved} moved.";
    }

    private static void Walk(BlendTree tree, AnimationClip sprint, float runSpeed, ref int added, ref int moved)
    {
        ChildMotion[] children = tree.children;
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].motion is BlendTree inner && !inner.name.StartsWith("Combat Locomotion"))
            {
                Walk(inner, sprint, runSpeed, ref added, ref moved);
            }
        }

        bool plain = tree.blendType == BlendTreeType.Simple1D && tree.blendParameter == "Speed";
        bool strafe = tree.blendType == BlendTreeType.FreeformDirectional2D && tree.name.StartsWith("Combat Strafe");
        if (!plain && !strafe)
        {
            return;
        }

        var list = new List<ChildMotion>(children);
        int at = list.FindIndex(c => c.motion == sprint);
        if (at >= 0)
        {
            ChildMotion own = list[at];
            if (plain && !Mathf.Approximately(own.threshold, runSpeed) || strafe && own.position != new Vector2(0f, runSpeed))
            {
                own.threshold = runSpeed;
                own.position = new Vector2(0f, runSpeed);
                list[at] = own;
                moved++;
            }
        }
        else
        {
            list.Add(new ChildMotion { motion = sprint, threshold = runSpeed, position = new Vector2(0f, runSpeed), timeScale = 1f });
            added++;
        }

        if (plain)
        {
            tree.useAutomaticThresholds = false;
        }

        tree.children = list.ToArray();
        EditorUtility.SetDirty(tree);
    }

    private static string Prefab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
        try
        {
            if (root.GetComponent<PlayerRunning>() != null)
            {
                return "PlayerArmature has PlayerRunning already.";
            }

            root.AddComponent<PlayerRunning>();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            return "PlayerRunning added to PlayerArmature.";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
