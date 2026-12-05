using System;
using UnityEngine;

/// <summary>
/// LocalSpawn's live body as a Mecanim Humanoid (2026-12-05), for <see cref="LocalSpawnMotionLinkWindow"/>.
/// LocalSpawn's Motion tab streams its live pose over the live link (LocalSpawn's live_link.py, live_motion.py):
/// once, "humanoid_skeleton" (the body's joints in a T-pose, already in Unity's left-handed space, with their
/// Humanoid names); then, per frame, "humanoid" (each joint's world turn away from that T-pose, w x y z, and the
/// hips' place). This class builds a hidden copy of that body with its own avatar, poses it from each frame and
/// moves the pose onto any Humanoid character through <see cref="HumanPoseHandler"/>, the same way Mecanim moves a
/// clip from one Humanoid onto another, so a character's own proportions and rest pose are respected.
/// </summary>
public sealed class LocalSpawnMotionPose : IDisposable
{
    [Serializable]
    public sealed class Header
    {
        public string type;
    }

    [Serializable]
    public sealed class SkeletonMessage
    {
        public string type;
        public string[] names;
        public string[] humans;
        public int[] parents;
        public float[] pos;
    }

    [Serializable]
    public sealed class PoseMessage
    {
        public string type;
        public float[] rot;
        public float[] hips;
    }

    private GameObject root;
    private Transform[] joints;
    private Avatar avatar;
    private HumanPoseHandler source;
    private HumanPoseHandler target;
    private Animator targetAnimator;
    private HumanPose pose;
    private int hips = -1;

    public bool Ready => source != null;
    public string Error { get; private set; } = "";

    /// <summary>
    /// Builds the body and its avatar from the skeleton message; false (and <see cref="Error"/>) on failure. Give a
    /// preview scene so the hidden body never touches (or dirties) the open scene.
    /// </summary>
    public bool Build(SkeletonMessage skeleton, UnityEngine.SceneManagement.Scene scene = default)
    {
        DisposeBody();
        int count = skeleton?.names?.Length ?? 0;
        if (count == 0 || skeleton.parents == null || skeleton.parents.Length != count || skeleton.pos == null
            || skeleton.pos.Length != count * 3 || skeleton.humans == null || skeleton.humans.Length != count)
        {
            Error = "The live body's skeleton message is incomplete.";
            return false;
        }

        root = new GameObject("LocalSpawn live body") { hideFlags = HideFlags.HideAndDontSave };
        if (scene.IsValid())
        {
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        }

        joints = new Transform[count];
        var skeletonBones = new SkeletonBone[count + 1];
        skeletonBones[0] = new SkeletonBone
        {
            name = root.name, position = Vector3.zero, rotation = Quaternion.identity, scale = Vector3.one,
        };
        var humanBones = new System.Collections.Generic.List<HumanBone>();
        for (int i = 0; i < count; i++)
        {
            int parent = skeleton.parents[i];
            if (parent >= i)
            {
                Error = "The live body's joints must come after their parents.";
                DisposeBody();
                return false;
            }

            var joint = new GameObject(skeleton.names[i]) { hideFlags = HideFlags.HideAndDontSave }.transform;
            joint.SetParent(parent < 0 ? root.transform : joints[parent], false);
            joint.position = Position(skeleton.pos, i);
            joint.rotation = Quaternion.identity;
            joints[i] = joint;
            skeletonBones[i + 1] = new SkeletonBone
            {
                name = joint.name, position = joint.localPosition, rotation = Quaternion.identity, scale = Vector3.one,
            };
            if (!string.IsNullOrEmpty(skeleton.humans[i]))
            {
                humanBones.Add(new HumanBone
                {
                    boneName = skeleton.names[i], humanName = skeleton.humans[i],
                    limit = new HumanLimit { useDefaultValues = true },
                });
            }

            if (skeleton.humans[i] == "Hips")
            {
                hips = i;
            }
        }

        var description = new HumanDescription
        {
            human = humanBones.ToArray(), skeleton = skeletonBones, upperArmTwist = 0.5f, lowerArmTwist = 0.5f,
            upperLegTwist = 0.5f, lowerLegTwist = 0.5f, armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f,
            hasTranslationDoF = false,
        };
        avatar = AvatarBuilder.BuildHumanAvatar(root, description);
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            Error = "Unity could not make a Humanoid avatar from the live body.";
            DisposeBody();
            return false;
        }

        avatar.hideFlags = HideFlags.HideAndDontSave;
        source = new HumanPoseHandler(avatar, root.transform);
        Error = "";
        return true;
    }

    /// <summary>Poses the hidden body from one frame (each joint's world turn from the T-pose, and the hips' place).</summary>
    public bool Apply(PoseMessage frame)
    {
        if (!Ready || frame?.rot == null || frame.rot.Length != joints.Length * 4)
        {
            return false;
        }

        for (int i = 0; i < joints.Length; i++)
        {
            int k = i * 4;
            joints[i].rotation = new Quaternion(frame.rot[k + 1], frame.rot[k + 2], frame.rot[k + 3], frame.rot[k]);
        }

        if (hips >= 0 && frame.hips != null && frame.hips.Length == 3)
        {
            joints[hips].position = new Vector3(frame.hips[0], frame.hips[1], frame.hips[2]);
        }

        return true;
    }

    /// <summary>The hidden body's pose onto a Humanoid character (its Animator needs a human avatar).</summary>
    public bool Transfer(Animator character)
    {
        if (!Ready || character == null || character.avatar == null || !character.avatar.isHuman)
        {
            return false;
        }

        if (character != targetAnimator)
        {
            target?.Dispose();
            target = new HumanPoseHandler(character.avatar, character.transform);
            targetAnimator = character;
        }

        source.GetHumanPose(ref pose);
        // The preview keeps the character over its own spot: only the height and facing of the body come along.
        pose.bodyPosition = new Vector3(0f, pose.bodyPosition.y, 0f);
        target.SetHumanPose(ref pose);
        return true;
    }

    private static Vector3 Position(float[] values, int index)
    {
        return new Vector3(values[index * 3], values[index * 3 + 1], values[index * 3 + 2]);
    }

    private void DisposeBody()
    {
        source?.Dispose();
        source = null;
        if (avatar != null)
        {
            UnityEngine.Object.DestroyImmediate(avatar);
        }

        avatar = null;
        if (root != null)
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        root = null;
        joints = null;
        hips = -1;
    }

    public void Dispose()
    {
        DisposeBody();
        target?.Dispose();
        target = null;
        targetAnimator = null;
    }
}
