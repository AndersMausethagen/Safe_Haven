using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Blows that read (combat animation round 2, 2026-12-03): the upper body bends away from a blow the way it travelled (HitJolt, F1 and
/// F2), a shove is a skid that slows to a stop (HitReaction), and a charge slows over its overrun past where it meant to meet
/// (MonsterAttacks.ChargePace).
/// </summary>
public sealed class HitJoltTests
{
    [Test]
    public void HitJolt_BendsTheUpperBodyTheWayTheBlowWent_AndLetsGo()
    {
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Characters/PlayerArmature.prefab");
        Avatar avatar = player.GetComponentInChildren<Animator>(true).avatar;
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(avatar));
        Assert.IsNotNull(model, "the player's avatar comes from a model");
        GameObject body = Object.Instantiate(model);
        body.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            Animator animator = body.GetComponentInChildren<Animator>();
            animator.avatar = avatar;
            var jolt = new HitJolt(animator);
            Assert.IsTrue(jolt.Works);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform[] bones = body.GetComponentsInChildren<Transform>();
            Quaternion[] rest = System.Array.ConvertAll(bones, b => b.localRotation);
            Vector3 headAtRest = head.position;
            float seconds = CombatFeelSettings.Current.HitJoltSeconds;

            // From behind: the blow travels the way the body faces.
            Vector3 blow = animator.transform.forward;
            jolt.Hit(blow, 1f, 0f);
            jolt.Apply(seconds * 0.25f);
            Vector3 moved = head.position - headAtRest;
            Assert.Greater(Vector3.Dot(moved, blow), 0.04f, "a blow from behind pitches the head forward");
            Assert.Less(Mathf.Abs(Vector3.Dot(moved, animator.transform.right)), 0.03f, "and not to a side");
            Restore(bones, rest);

            // A lighter blow while it shows doesn't cut it short or turn it.
            float strong = jolt.Bend;
            jolt.Hit(animator.transform.right, 0.2f, seconds * 0.25f);
            jolt.Apply(seconds * 0.25f);
            Assert.AreEqual(strong, jolt.Bend, 1e-3f);
            Restore(bones, rest);

            // A harder blow while it shows takes over from where the body is, not from straight (review 2026-12-03).
            jolt.Apply(seconds * 0.25f);
            Vector3 before = head.position;
            Assert.Greater((before - headAtRest).magnitude, 0.04f, "bent by the first blow");
            Restore(bones, rest);
            jolt.Hit(animator.transform.right, 1.25f, seconds * 0.25f);
            jolt.Apply(seconds * 0.25f);
            Assert.Less((head.position - before).magnitude, 0.01f, "no jump the frame it lands");
            Restore(bones, rest);

            // A frame the Animator didn't write (culled, paused) isn't bent again on top.
            jolt.Apply(seconds * 0.3f);
            Vector3 once = head.position;
            jolt.Apply(seconds * 0.3f);
            Assert.Less((head.position - once).magnitude, 1e-4f, "the bend doesn't pile up");
            Restore(bones, rest);

            // From the left: the blow travels right, so the head goes right.
            jolt.Clear();
            jolt.Hit(animator.transform.right, 1f, 1f);
            jolt.Apply(1f + seconds * 0.25f);
            Assert.Greater(Vector3.Dot(head.position - headAtRest, animator.transform.right), 0.04f, "a blow from the left bends it right");
            Restore(bones, rest);

            jolt.Apply(1f + seconds * 1.01f);
            Assert.AreEqual(0f, jolt.Bend, "it is over in Hit Jolt Seconds");
            Assert.Less((head.position - headAtRest).magnitude, 1e-4f, "and leaves the pose alone after");
        }
        finally
        {
            Object.DestroyImmediate(body);
        }
    }

    [Test]
    public void AShove_IsASkid_FastAtTheBlow_AtRestAtItsEnd()
    {
        const float metres = 1f;
        float seconds = HitReaction.KnockbackSecondsFor(metres);
        Assert.AreEqual(0f, HitReaction.KnockbackTravelled(0f, seconds, metres), 1e-5f);
        Assert.AreEqual(metres, HitReaction.KnockbackTravelled(seconds, seconds, metres), 1e-5f, "it covers the whole shove");
        Assert.AreEqual(metres, HitReaction.KnockbackTravelled(seconds * 2f, seconds, metres), 1e-5f, "and no more");
        float firstHalf = HitReaction.KnockbackTravelled(seconds * 0.5f, seconds, metres);
        Assert.Greater(firstHalf, 0.7f * metres, "most of it in its first half");
        float step = seconds * 0.05f;
        float start = HitReaction.KnockbackTravelled(step, seconds, metres) / step;
        float end = (metres - HitReaction.KnockbackTravelled(seconds - step, seconds, metres)) / step;
        Assert.Less(end, start * 0.15f, "slowing to a stop, not stopping dead");
    }

    [Test]
    public void ACharge_RunsFullPaceToWhereItMeets_ThenSlowsOverItsOverrun()
    {
        Assert.AreEqual(1f, MonsterAttacks.ChargePace(2f, 4f, 6.7f), "full pace before it meets");
        Assert.AreEqual(1f, MonsterAttacks.ChargePace(4f, 4f, 6.7f));
        float half = MonsterAttacks.ChargePace(5.35f, 4f, 6.7f);
        float end = MonsterAttacks.ChargePace(6.7f, 4f, 6.7f);
        Assert.Less(half, 1f, "slowing past it");
        Assert.Less(end, half);
        Assert.Greater(end, 0f, "but it still gets to the end of its run");
        Assert.AreEqual(1f, MonsterAttacks.ChargePace(3f, 4f, 4f), "a charge with no overrun runs at one pace");
    }

    [Test]
    public void ThePoseWritersAfterTheAnimator_RunInTheirOrder()
    {
        // The torso is aimed, then dead blending records and blends it, then the drivers bend it (HitJolt), then the feet are put
        // down. Each one's check for a frame the Animator didn't write relies on this order (technical animation review 2026-12-03).
        int Order(System.Type type)
        {
            var attribute = (DefaultExecutionOrder)System.Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
            return attribute != null ? attribute.order : 0;
        }

        System.Type[] stack =
        {
            typeof(SwingTorsoAim), typeof(PoseInertializer), typeof(PlayerAnimationController), typeof(FootGrounding), typeof(PlayerFootLock),
        };
        for (int i = 1; i < stack.Length; i++)
        {
            Assert.Less(Order(stack[i - 1]), Order(stack[i]), $"{stack[i - 1].Name} runs before {stack[i].Name}");
        }

        Assert.AreEqual(Order(typeof(PlayerAnimationController)), Order(typeof(MonsterAnimationDriver)), "both drivers bend at the same point");
    }

    private static void Restore(Transform[] bones, Quaternion[] rotations)
    {
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i].localRotation = rotations[i];
        }
    }
}
