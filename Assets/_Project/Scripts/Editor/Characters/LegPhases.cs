using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// The two leg sets under the player's swings step together (technical animation review 2026-12-03, A5). Each stance's Combat Legs
/// blends, on Swing Legs, the Stylized strafes (Combat Strafe) with the attack pack's own walk (Combat Locomotion &lt;stance&gt;), both
/// played at the same normalized time; where a clip puts its left foot down differs between the packs, so each swap crossed the feet
/// mid-stride. This measures, on the player's rig, where in each clip the left foot reaches furthest along the way it walks (its
/// contact), and sets each swing-legs clip's Cycle Offset so its contact falls where the strafe's at the same place in the tree does.
/// Safe Haven › Tools › Fit Leg Phases; LegPhaseTests keeps it.
/// </summary>
public static class LegPhases
{
    private const string ControllerPath = "Assets/_Project/Animation/Controllers/PlayerAnimator.controller";
    private const string PlayerPath = "Assets/_Project/Prefabs/Characters/PlayerArmature.prefab";
    private const int Samples = 48;

    public sealed class Pair
    {
        public string Tree;
        public Vector2 Position;
        public float Strafe;
        public float Swing;
        public float SwingOffset;

        /// <summary>How far apart the two contacts fall, as a share of the cycle (0 to 0.5).</summary>
        public float Apart(float swingOffset) => Mathf.Abs(Mathf.DeltaAngle(Strafe * 360f, (Swing + swingOffset) * 360f)) / 360f;

        /// <summary>The swing clip's offset that puts its contact on the strafe's.</summary>
        public float Fitted => Mathf.Repeat(Strafe - Swing, 1f);
    }

    /// <summary>Every walk and run at the same place in both trees of each stance's Combat Legs.</summary>
    public static List<Pair> MeasureAll()
    {
        var pairs = new List<Pair>();
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
        Avatar avatar = player.GetComponentInChildren<Animator>(true).avatar;
        GameObject body = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(avatar)));
        // Not part of the open scene: a sampled body there dirtied it (the save popup at the next test run).
        body.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Animator animator = body.GetComponentInChildren<Animator>();
            animator.avatar = avatar;
            Transform foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            foreach ((BlendTree strafe, BlendTree swing) in LegTrees(controller))
            {
                foreach (ChildMotion swingChild in swing.children)
                {
                    if (!(swingChild.motion is AnimationClip swingClip) || swingChild.position.sqrMagnitude < 0.01f)
                    {
                        continue;
                    }

                    foreach (ChildMotion strafeChild in strafe.children)
                    {
                        if (!(strafeChild.motion is AnimationClip strafeClip) || (strafeChild.position - swingChild.position).sqrMagnitude > 0.01f)
                        {
                            continue;
                        }

                        Vector3 way = new Vector3(swingChild.position.x, 0f, swingChild.position.y).normalized;
                        pairs.Add(new Pair
                        {
                            Tree = swing.name,
                            Position = swingChild.position,
                            Strafe = Mathf.Repeat(Contact(animator, foot, strafeClip, way) + strafeChild.cycleOffset, 1f),
                            Swing = Contact(animator, foot, swingClip, way),
                            SwingOffset = swingChild.cycleOffset,
                        });
                    }
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(body);
        }

        return pairs;
    }

    /// <summary>Writes the fitted offsets into the swing-legs trees. Returns a line a change.</summary>
    [MenuItem("Safe Haven/Tools/Fit Leg Phases")]
    public static string FitAll()
    {
        var report = new StringBuilder();
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        List<Pair> pairs = MeasureAll();
        foreach ((BlendTree _, BlendTree swing) in LegTrees(controller))
        {
            ChildMotion[] children = swing.children;
            bool changed = false;
            for (int i = 0; i < children.Length; i++)
            {
                Pair pair = pairs.Find(p => p.Tree == swing.name && (p.Position - children[i].position).sqrMagnitude < 0.01f);
                if (pair == null || pair.Apart(children[i].cycleOffset) <= 0.02f)
                {
                    continue;
                }

                report.AppendLine($"{swing.name} {children[i].position}: offset {children[i].cycleOffset:0.00} -> {pair.Fitted:0.00}");
                children[i].cycleOffset = pair.Fitted;
                changed = true;
            }

            if (changed)
            {
                swing.children = children;
                EditorUtility.SetDirty(swing);
            }
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[LegPhases]\n" + report);
        return report.ToString();
    }

    // Each stance's (Combat Strafe, attack pack's walk) under Combat Locomotion > Combat Legs <stance> on the base layer.
    private static IEnumerable<(BlendTree strafe, BlendTree swing)> LegTrees(AnimatorController controller)
    {
        foreach (ChildAnimatorState state in controller.layers[0].stateMachine.states)
        {
            if (state.state.name != "Combat Locomotion" || !(state.state.motion is BlendTree stances))
            {
                continue;
            }

            foreach (ChildMotion stance in stances.children)
            {
                if (!(stance.motion is BlendTree legs) || legs.children.Length < 2)
                {
                    continue;
                }

                if (legs.children[0].motion is BlendTree strafe && legs.children[1].motion is BlendTree swing)
                {
                    yield return (strafe, swing);
                }
            }
        }
    }

    // Where in the clip (0 to 1) the left foot is furthest along the way it walks, relative to the body: the step's contact.
    private static float Contact(Animator animator, Transform foot, AnimationClip clip, Vector3 way)
    {
        float best = float.MinValue, at = 0f;
        for (int i = 0; i < Samples; i++)
        {
            float t = (float)i / Samples;
            clip.SampleAnimation(animator.gameObject, t * clip.length);
            float along = Vector3.Dot(animator.transform.InverseTransformPoint(foot.position), way);
            if (along > best)
            {
                best = along;
                at = t;
            }
        }

        return at;
    }
}
