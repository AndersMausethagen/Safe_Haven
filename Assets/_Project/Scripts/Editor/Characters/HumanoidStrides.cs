using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Humanoid monsters' feet kept on the ground, as BeastStrides does for beasts (combat animation analysis 2026-12-03, B7: a Shieldbearer
/// walking at 1.4 m/s moved its planted foot at 0.91 of its body speed; the Huldra's, 0.31). MonsterAnimationDriver plays a humanoid's
/// Locomotion at LocomotionRate, from its Walk Clip Speed and Run Clip Speed: how fast the feet of its walk and run move over the ground
/// at playback 1, per human-sized body. Every body but two had the KI clips' 1.86 and 4.08, yet the same walk covers 1.2 to 2.2 m/s
/// depending on the legs it is played on, and the Draug's and Shieldbearer's zombie walk was set to 0.66 where it measures 1.00. This
/// measures each humanoid prefab's own walk and run (its override's clips, on its own body: the speed a planted foot moves back under
/// it, BeastStrides.FeetSpeed, divided by its human scale) and writes them. HumanoidStrideTests checks the shipped prefabs.
/// </summary>
public static class HumanoidStrides
{
    private const string LocomotionState = "Locomotion";
    // The Locomotion tree's walk and run, by their thresholds (MonsterHumanoid: 1.86 and 4.08).
    private const float WalkThreshold = 1.86f;
    private const float RunThreshold = 4.08f;

    public sealed class Fit
    {
        public string Prefab;
        public MonsterAnimationDriver Driver;
        public float Walk, Run;
    }

    /// <summary>Every humanoid monster prefab with a Locomotion tree, its walk's and run's feet speeds per human-sized body.</summary>
    public static List<Fit> MeasureAll()
    {
        var fits = new List<Fit>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            MonsterAnimationDriver driver = prefab != null ? prefab.GetComponentInChildren<MonsterAnimationDriver>(true) : null;
            Animator animator = prefab != null ? prefab.GetComponentInChildren<Animator>(true) : null;
            if (driver == null || animator == null || animator.avatar == null || !animator.avatar.isHuman
                || !TryClips(animator.runtimeAnimatorController, out AnimationClip walk, out AnimationClip run))
            {
                continue;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Animator body = root.GetComponentInChildren<Animator>(true);
                float scale = Mathf.Max(0.05f, body.humanScale * body.transform.lossyScale.y);
                var feet = new List<Transform> { body.GetBoneTransform(HumanBodyBones.LeftFoot), body.GetBoneTransform(HumanBodyBones.RightFoot) };
                if (feet[0] == null || feet[1] == null)
                {
                    continue;
                }

                float walkFeet = BeastStrides.FeetSpeed(body, feet, walk) / scale;
                float runFeet = BeastStrides.FeetSpeed(body, feet, run) / scale;
                if (walkFeet > 0.1f && runFeet > 0.1f)
                {
                    fits.Add(new Fit { Prefab = path, Driver = driver, Walk = walkFeet, Run = runFeet });
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        return fits;
    }

    /// <summary>
    /// Writes the measured speeds to every humanoid driver, in its own prefab: base prefabs first and saved, then the variants, which
    /// get an override only where their own clips measure differently from what they inherit (a variant measured through its base
    /// used to write its numbers onto the base, the last one measured winning; review 2026-12-03). Returns a line a change.
    /// </summary>
    [MenuItem("Safe Haven/Tools/Fit Humanoid Strides")]
    public static string FitAll()
    {
        var report = new StringBuilder();
        List<Fit> fits = MeasureAll();
        foreach (bool variants in new[] { false, true })
        {
            foreach (Fit fit in fits)
            {
                bool variant = PrefabUtility.GetCorrespondingObjectFromSource(fit.Driver) != null;
                if (variant == variants)
                {
                    Write(fit, report);
                }
            }

            AssetDatabase.SaveAssets();
        }

        Debug.Log("[HumanoidStrides]\n" + report);
        return report.ToString();
    }

    private static void Write(Fit fit, StringBuilder report)
    {
        float walkTo = Mathf.Round(fit.Walk * 100f) / 100f;
        float runTo = Mathf.Round(fit.Run * 100f) / 100f;
        var data = new SerializedObject(fit.Driver);
        SerializedProperty walk = data.FindProperty("walkClipSpeed");
        SerializedProperty run = data.FindProperty("runClipSpeed");
        if (Mathf.Abs(walk.floatValue - walkTo) < 0.006f && Mathf.Abs(run.floatValue - runTo) < 0.006f)
        {
            return;
        }

        report.AppendLine($"{System.IO.Path.GetFileNameWithoutExtension(fit.Prefab)}: walk {walk.floatValue:0.00}->{walkTo:0.00}, run {run.floatValue:0.00}->{runTo:0.00}");
        walk.floatValue = walkTo;
        run.floatValue = runTo;
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(fit.Driver);
    }

    // The walk and run its Locomotion tree plays, through the body's override controller.
    private static bool TryClips(RuntimeAnimatorController runtime, out AnimationClip walk, out AnimationClip run)
    {
        walk = run = null;
        var overrides = runtime as AnimatorOverrideController;
        var controller = (overrides != null ? overrides.runtimeAnimatorController : runtime) as AnimatorController;
        if (controller == null || controller.layers.Length == 0)
        {
            return false;
        }

        foreach (ChildAnimatorState state in controller.layers[0].stateMachine.states)
        {
            if (state.state.name != LocomotionState || !(state.state.motion is BlendTree tree))
            {
                continue;
            }

            foreach (ChildMotion child in tree.children)
            {
                if (!(child.motion is AnimationClip clip))
                {
                    continue;
                }

                AnimationClip played = overrides != null && overrides[clip] != null ? overrides[clip] : clip;
                if (Mathf.Abs(child.threshold - WalkThreshold) < 0.05f)
                {
                    walk = played;
                }
                else if (Mathf.Abs(child.threshold - RunThreshold) < 0.05f)
                {
                    run = played;
                }
            }
        }

        return walk != null && run != null;
    }
}
