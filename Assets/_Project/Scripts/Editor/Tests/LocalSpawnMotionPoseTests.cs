using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// <see cref="LocalSpawnMotionPose"/>: LocalSpawn's live body (the Motion tab's live pose) becomes a Mecanim Humanoid
/// and moves a game character. The skeleton below is exactly what LocalSpawn's live_motion.unity_skeleton_message()
/// sends (2026-12-05); if LocalSpawn changes its body, paste its new message here.
/// </summary>
public sealed class LocalSpawnMotionPoseTests
{
    private const string Skeleton = @"{""type"":""humanoid_skeleton"",""names"":[""Hips"",""Spine"",""Spine1"",""Spine2"",""Neck"",""Head"",""HeadTop_End"",""LeftShoulder"",""LeftArm"",""LeftForeArm"",""LeftHand"",""LeftHandThumb1"",""LeftHandThumb2"",""LeftHandThumb3"",""LeftHandThumb4"",""LeftHandIndex1"",""LeftHandIndex2"",""LeftHandIndex3"",""LeftHandIndex4"",""LeftHandMiddle1"",""LeftHandMiddle2"",""LeftHandMiddle3"",""LeftHandMiddle4"",""LeftHandRing1"",""LeftHandRing2"",""LeftHandRing3"",""LeftHandRing4"",""LeftHandPinky1"",""LeftHandPinky2"",""LeftHandPinky3"",""LeftHandPinky4"",""LeftUpLeg"",""LeftLeg"",""LeftFoot"",""LeftToeBase"",""LeftToe_End"",""RightShoulder"",""RightArm"",""RightForeArm"",""RightHand"",""RightHandThumb1"",""RightHandThumb2"",""RightHandThumb3"",""RightHandThumb4"",""RightHandIndex1"",""RightHandIndex2"",""RightHandIndex3"",""RightHandIndex4"",""RightHandMiddle1"",""RightHandMiddle2"",""RightHandMiddle3"",""RightHandMiddle4"",""RightHandRing1"",""RightHandRing2"",""RightHandRing3"",""RightHandRing4"",""RightHandPinky1"",""RightHandPinky2"",""RightHandPinky3"",""RightHandPinky4"",""RightUpLeg"",""RightLeg"",""RightFoot"",""RightToeBase"",""RightToe_End""],""humans"":[""Hips"",""Spine"",""Chest"",""UpperChest"",""Neck"",""Head"","""",""LeftShoulder"",""LeftUpperArm"",""LeftLowerArm"",""LeftHand"",""Left Thumb Proximal"",""Left Thumb Intermediate"",""Left Thumb Distal"","""",""Left Index Proximal"",""Left Index Intermediate"",""Left Index Distal"","""",""Left Middle Proximal"",""Left Middle Intermediate"",""Left Middle Distal"","""",""Left Ring Proximal"",""Left Ring Intermediate"",""Left Ring Distal"","""",""Left Little Proximal"",""Left Little Intermediate"",""Left Little Distal"","""",""LeftUpperLeg"",""LeftLowerLeg"",""LeftFoot"",""LeftToes"","""",""RightShoulder"",""RightUpperArm"",""RightLowerArm"",""RightHand"",""Right Thumb Proximal"",""Right Thumb Intermediate"",""Right Thumb Distal"","""",""Right Index Proximal"",""Right Index Intermediate"",""Right Index Distal"","""",""Right Middle Proximal"",""Right Middle Intermediate"",""Right Middle Distal"","""",""Right Ring Proximal"",""Right Ring Intermediate"",""Right Ring Distal"","""",""Right Little Proximal"",""Right Little Intermediate"",""Right Little Distal"","""",""RightUpperLeg"",""RightLowerLeg"",""RightFoot"",""RightToes"",""""],""parents"":[-1,0,1,2,3,4,5,3,7,8,9,10,11,12,13,10,15,16,17,10,19,20,21,10,23,24,25,10,27,28,29,0,31,32,33,34,3,36,37,38,39,40,41,42,39,44,45,46,39,48,49,50,39,52,53,54,39,56,57,58,0,60,61,62,63],""pos"":[-0.0,0.955,0.0,-0.0,1.02625,0.0,-0.0,1.145,0.0,-0.0,1.26375,0.0,-0.0,1.44995,-0.00105,-0.0,1.563,-0.007,-0.0,1.7093,-0.0147,-0.045,1.43,0.0,-0.18,1.43,0.0,-0.45,1.43,0.0,-0.7,1.43,0.0,-0.72,1.42,0.035,-0.75,1.42,0.055,-0.78,1.42,0.075,-0.8,1.42,0.095,-0.785,1.43,0.025,-0.83,1.43,0.025,-0.855,1.43,0.025,-0.875,1.43,0.025,-0.79,1.43,0.0,-0.84,1.43,0.0,-0.87,1.43,0.0,-0.89,1.43,0.0,-0.785,1.43,-0.015,-0.83,1.43,-0.015,-0.855,1.43,-0.015,-0.875,1.43,-0.015,-0.775,1.43,-0.03,-0.81,1.43,-0.03,-0.83,1.43,-0.03,-0.845,1.43,-0.03,-0.09,0.93,0.0,-0.09,0.5,0.01,-0.09,0.08,0.0,-0.097,0.02,0.09,-0.1,0.02,0.15,0.045,1.43,0.0,0.18,1.43,0.0,0.45,1.43,0.0,0.7,1.43,0.0,0.72,1.42,0.035,0.75,1.42,0.055,0.78,1.42,0.075,0.8,1.42,0.095,0.785,1.43,0.025,0.83,1.43,0.025,0.855,1.43,0.025,0.875,1.43,0.025,0.79,1.43,0.0,0.84,1.43,0.0,0.87,1.43,0.0,0.89,1.43,0.0,0.785,1.43,-0.015,0.83,1.43,-0.015,0.855,1.43,-0.015,0.875,1.43,-0.015,0.775,1.43,-0.03,0.81,1.43,-0.03,0.83,1.43,-0.03,0.845,1.43,-0.03,0.09,0.93,0.0,0.09,0.5,0.01,0.09,0.08,0.0,0.097,0.02,0.09,0.1,0.02,0.15]}";
    private const string Player = "Assets/StylizedCharacter/Meshes/Character/Human/Male/SK_Hu_M_FullBody.fbx";

    private static LocalSpawnMotionPose.SkeletonMessage Parse()
    {
        return JsonUtility.FromJson<LocalSpawnMotionPose.SkeletonMessage>(Skeleton);
    }

    private static LocalSpawnMotionPose.PoseMessage Rest(LocalSpawnMotionPose.SkeletonMessage skeleton)
    {
        var rot = new float[skeleton.names.Length * 4];
        for (int i = 0; i < skeleton.names.Length; i++)
        {
            rot[i * 4] = 1f; // w first, as LocalSpawn sends it
        }

        return new LocalSpawnMotionPose.PoseMessage { type = "humanoid", rot = rot, hips = new[] { 0f, 0.955f, 0f } };
    }

    [Test]
    public void LocalSpawnsLiveBodyMakesAHumanoidAvatar()
    {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try
        {
            using (var body = new LocalSpawnMotionPose())
            {
                Assert.IsTrue(body.Build(Parse(), scene), body.Error);
                Assert.IsTrue(body.Ready);
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void ALoweredLeftArmLowersOnlyTheCharactersLeftHand()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Player);
        Assume.That(model, Is.Not.Null, "The player model is missing: " + Player);
        Scene scene = EditorSceneManager.NewPreviewScene();
        GameObject character = Object.Instantiate(model);
        SceneManager.MoveGameObjectToScene(character, scene);
        try
        {
            var animator = character.GetComponentInChildren<Animator>();
            Assume.That(animator != null && animator.avatar != null && animator.avatar.isHuman, "No Humanoid avatar");
            using (var body = new LocalSpawnMotionPose())
            {
                LocalSpawnMotionPose.SkeletonMessage skeleton = Parse();
                Assert.IsTrue(body.Build(skeleton, scene), body.Error);

                LocalSpawnMotionPose.PoseMessage frame = Rest(skeleton);
                Assert.IsTrue(body.Apply(frame) && body.Transfer(animator));
                float shoulder = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm).position.y;
                float leftRest = animator.GetBoneTransform(HumanBodyBones.LeftHand).position.y;
                float rightRest = animator.GetBoneTransform(HumanBodyBones.RightHand).position.y;
                Assert.AreEqual(shoulder, leftRest, 0.15f, "In LocalSpawn's T-pose the arms stay out to the sides");

                // The left arm points to -X in Unity's space; a quarter turn about +Z takes it straight down.
                Quaternion down = Quaternion.AngleAxis(90f, Vector3.forward);
                for (int i = 0; i < skeleton.names.Length; i++)
                {
                    string name = skeleton.names[i];
                    if (name == "LeftArm" || name == "LeftForeArm" || name.StartsWith("LeftHand"))
                    {
                        frame.rot[i * 4] = down.w;
                        frame.rot[i * 4 + 1] = down.x;
                        frame.rot[i * 4 + 2] = down.y;
                        frame.rot[i * 4 + 3] = down.z;
                    }
                }

                Assert.IsTrue(body.Apply(frame) && body.Transfer(animator));
                float leftDown = animator.GetBoneTransform(HumanBodyBones.LeftHand).position.y;
                float rightAfter = animator.GetBoneTransform(HumanBodyBones.RightHand).position.y;
                Assert.Less(leftDown, shoulder - 0.3f, "The left hand hangs below the shoulder");
                Assert.AreEqual(rightRest, rightAfter, 0.05f, "The right arm did not move");
            }
        }
        finally
        {
            Object.DestroyImmediate(character);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
