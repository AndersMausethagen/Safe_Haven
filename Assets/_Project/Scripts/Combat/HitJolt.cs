using UnityEngine;

/// <summary>
/// A humanoid body's upper half bent away from a blow, over whatever it is playing (combat animation analysis 2026-12-03, F1 and F2):
/// the spine, chest and head tip the way the blow travelled, snap out and come back with a small overshoot (MonsterPose.RecoilCurve,
/// the shape monsters' whole-body recoil already has). There are no directional hit clips for people in the project (the
/// H_Get Hit_* set is the Malbers horse's), and the flinch clips all take a blow from the front; this tells where the blow came from
/// (from behind the body pitches forward, from a side it bends over), and shows hits that play no flinch at all (a swing that goes
/// on, a dodge, a strike's armour) without cutting what plays.
/// Plain C#, owned by the body's animation driver (PlayerAnimationController, MonsterAnimationDriver), applied in its LateUpdate:
/// after the Animator, PoseInertializer and SwingTorsoAim, before the feet are locked. The numbers are CombatFeelSettings' Hit Jolt.
/// </summary>
public sealed class HitJolt
{
    // Shares of the bend up the spine, each bone carrying the ones above: the chest moves most, the head follows.
    private static readonly HumanBodyBones[] Bones =
    {
        HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
    };
    private static readonly float[] Shares = { 0.3f, 0.3f, 0.2f, 0.1f, 0.1f };

    private readonly Transform body;
    private readonly Transform[] bones = new Transform[Bones.Length];
    private readonly float[] shares = new float[Bones.Length];
    private Vector3 direction;
    private float degrees;
    private float start = -1f;
    // The bend a newer blow took over from, fading out while the new one rises: starting the new curve at rest dropped the spine
    // straight in a frame (review 2026-12-03). A vector: the way it leans, times its degrees.
    private Vector3 carry;
    private float carryStart = -1f;
    private const float CarrySeconds = 0.12f;
    // The bones as the bend left them, and as they were before it: taken back off (Unbend) before the next frame's pose is read, so a
    // frame the Animator doesn't write (culled, paused) shows the pose as it was, not a bend that PoseInertializer then reads as a
    // written pose and blends again, and that the next bend piles onto (bug round 16).
    private readonly Quaternion[] left = new Quaternion[Bones.Length];
    private readonly Quaternion[] before = new Quaternion[Bones.Length];
    private bool bent;

    public HitJolt(Animator animator)
    {
        body = animator.transform;
        if (!animator.isHuman)
        {
            return;
        }

        float total = 0f;
        for (int i = 0; i < Bones.Length; i++)
        {
            bones[i] = animator.GetBoneTransform(Bones[i]);
            total += bones[i] != null ? Shares[i] : 0f;
        }

        // A rig without an upper chest or a neck shares the whole bend among the bones it has.
        for (int i = 0; i < Bones.Length; i++)
        {
            shares[i] = bones[i] != null && total > 0f ? Shares[i] / total : 0f;
        }
    }

    /// <summary>Whether the body has a spine to bend.</summary>
    public bool Works => bones[0] != null;

    /// <summary>Degrees the chest is bent now (probes, tests).</summary>
    public float Bend { get; private set; }

    /// <summary>
    /// A blow travelling <paramref name="worldDirection"/>, bending the body <paramref name="strength"/> times Hit Jolt Degrees. A
    /// weaker blow than the one still showing doesn't cut it short.
    /// </summary>
    public void Hit(Vector3 worldDirection, float strength, float now)
    {
        worldDirection.y = 0f;
        float wanted = strength * CombatFeelSettings.Current.HitJoltDegrees;
        if (!Works || worldDirection.sqrMagnitude < 0.0001f || wanted <= 0f || wanted < Now(now))
        {
            return;
        }

        carry = Lean(now);
        carryStart = now;
        direction = worldDirection.normalized;
        degrees = wanted;
        start = now;
    }

    public void Clear()
    {
        start = carryStart = -1f;
        carry = Vector3.zero;
        Bend = 0f;
        bent = false;
    }

    /// <summary>
    /// Takes the last bend back off the bones the Animator hasn't written since (a culled or paused frame), so whatever reads the pose
    /// before <see cref="Apply"/> (PoseInertializer) reads the pose, not the bend. Call in the body's Update, before the Animator.
    /// </summary>
    public void Unbend()
    {
        if (!bent)
        {
            return;
        }

        bent = false;
        if (!Unwritten())
        {
            return;
        }

        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null && shares[i] > 0f)
            {
                bones[i].localRotation = before[i];
            }
        }
    }

    /// <summary>Bends the bones as the jolt has them at <paramref name="now"/>. Call after the pose is written for the frame.</summary>
    public void Apply(float now)
    {
        Unbend();
        Bend = Now(now);
        start = start >= 0f && now - start >= CombatFeelSettings.Current.HitJoltSeconds ? -1f : start;
        Vector3 lean = Lean(now);
        float total = lean.magnitude;
        if (total < 0.01f)
        {
            return;
        }

        // Tipped about the line across the blow, so the top goes the way the blow went (as MonsterPose tips a monster).
        Vector3 axis = Vector3.Cross(body.up, lean / total);
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null && shares[i] > 0f)
            {
                before[i] = bones[i].localRotation;
            }
        }

        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null && shares[i] > 0f)
            {
                bones[i].rotation = Quaternion.AngleAxis(total * shares[i], axis) * bones[i].rotation;
            }
        }

        // Read once all are bent: a parent's turn moves its children's world rotation, never their local one.
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null && shares[i] > 0f)
            {
                left[i] = bones[i].localRotation;
            }
        }

        bent = true;
    }

    // The way and how far the body leans now, the blow's bend and what is left of the one it took over from.
    private Vector3 Lean(float now)
    {
        Vector3 lean = direction * Now(now);
        if (carryStart >= 0f)
        {
            // Eased out, flat at both ends (technical animation review 2026-12-03, A7).
            float fade = 1f - PoseInertializer.Ease((now - carryStart) / CarrySeconds);
            if (fade <= 0f)
            {
                carryStart = -1f;
                carry = Vector3.zero;
            }
            else
            {
                lean += carry * fade;
            }
        }

        return lean;
    }

    // Every bent bone still as the bend left it: the Animator wrote nothing this frame.
    private bool Unwritten()
    {
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] != null && shares[i] > 0f && Quaternion.Dot(bones[i].localRotation, left[i]) < 0.999999f)
            {
                return false;
            }
        }

        return true;
    }

    // The bend at a moment: the recoil's snap out and back.
    private float Now(float now)
    {
        if (start < 0f)
        {
            return 0f;
        }

        float seconds = CombatFeelSettings.Current.HitJoltSeconds;
        return degrees * MonsterPose.RecoilCurve((now - start) / Mathf.Max(0.05f, seconds));
    }
}
