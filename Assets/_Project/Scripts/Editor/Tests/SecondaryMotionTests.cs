using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Edit Mode tests for SecondaryMotion, the swing of the body's hanging bones: a robe chain trails behind when the
/// body moves, settles back where the body holds it, keeps its bones' lengths, and is left as it was when cleared.
/// </summary>
public sealed class SecondaryMotionTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object thing in created)
        {
            Object.DestroyImmediate(thing);
        }

        created.Clear();
    }

    // A body with one robe chain hanging from its hips: three bones of 0.2 m straight down.
    private (GameObject body, Dictionary<string, Transform> bones) Body()
    {
        var body = new GameObject("body");
        created.Add(body);
        var hips = new GameObject("Pelvis").transform;
        hips.SetParent(body.transform, false);
        hips.localPosition = new Vector3(0f, 1f, 0f);
        var bones = new Dictionary<string, Transform> { ["Pelvis"] = hips };
        Transform parent = hips;
        for (int i = 1; i <= 3; i++)
        {
            var bone = new GameObject($"Robe_Front_0{i}").transform;
            bone.SetParent(parent, false);
            bone.localPosition = i == 1 ? new Vector3(0f, 0f, 0.15f) : new Vector3(0f, -0.2f, 0f);
            bones[bone.name] = bone;
            parent = bone;
        }

        return (body, bones);
    }

    private static float HangAngle(Dictionary<string, Transform> bones) =>
        Vector3.Angle(Vector3.down, bones["Robe_Front_03"].position - bones["Robe_Front_01"].position);

    [Test]
    public void Chain_TrailsBehindAMove_ThenSettlesWhereTheBodyHoldsIt()
    {
        (GameObject body, Dictionary<string, Transform> bones) = Body();
        var motion = body.AddComponent<SecondaryMotion>();
        motion.Rebuild(bones, new[] { "Robe_Front_02" });
        Assert.AreEqual(1, motion.ChainCount);
        motion.Tick(1f / 60f);

        body.transform.position += new Vector3(0.3f, 0f, 0f); // a quick step to the side
        for (int i = 0; i < 3; i++)
        {
            motion.Tick(1f / 60f);
        }

        Vector3 hem = bones["Robe_Front_03"].position - bones["Robe_Front_01"].position;
        Assert.Less(hem.x, -0.01f, "the hem trails behind the step");
        Assert.AreEqual(0.2f, Vector3.Distance(bones["Robe_Front_02"].position, bones["Robe_Front_03"].position), 0.001f,
            "bones keep their length");

        for (int i = 0; i < 600; i++)
        {
            motion.Tick(1f / 60f);
        }

        Assert.Less(HangAngle(bones), 3f, "settled back, hanging as the body holds it");
    }

    [Test]
    public void Clear_PutsTheBonesBack_AndChainsOnlyForWornBones()
    {
        (GameObject body, Dictionary<string, Transform> bones) = Body();
        Quaternion rest = bones["Robe_Front_02"].localRotation;
        var motion = body.AddComponent<SecondaryMotion>();

        motion.Rebuild(bones, new[] { "Pelvis" });
        Assert.AreEqual(0, motion.ChainCount, "nothing worn on the chain: it isn't swung");

        motion.Rebuild(bones, new[] { "Robe_Front_01" });
        motion.Tick(1f / 60f);
        body.transform.position += new Vector3(0.5f, 0f, 0f);
        motion.Tick(1f / 60f);
        Assert.AreNotEqual(rest, bones["Robe_Front_02"].localRotation);

        motion.Clear();
        Assert.AreEqual(rest, bones["Robe_Front_02"].localRotation);
        Assert.AreEqual(0, motion.ChainCount);
    }
}
