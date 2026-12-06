using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Swings the body's hanging bones that worn gear is weighted to: the robe chains round the hips (skirts, coats), the
/// cape chain down the back, the plates over the thighs. The clips don't move these bones, so without this a skirt
/// hangs stiff as a board. Each chain is a line of points that trails behind the body, falls under gravity and springs
/// back to where the body holds it, kept off the legs by capsules on the thighs and shins; the bones are then turned to
/// point along it. Profiles per chain kind in SecondaryMotionSettings.
/// <para>
/// ModularCharacter adds it in Play mode when a worn piece uses one of these bones (LocalSpawn's skirts and capes on
/// "swing bones", the pack's robes), and clears it when none does. Only the look: nothing in play depends on it. It
/// rests beyond the settings' distance from the camera.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Safe Haven/Characters/Secondary Motion")]
public sealed class SecondaryMotion : MonoBehaviour
{
    private static readonly Regex Numbered = new Regex(@"^(.*)_(\d+)$", RegexOptions.Compiled);

    private static readonly (HumanBodyBones from, HumanBodyBones to, float share)[] Legs =
    {
        (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 1f),
        (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 1f),
        (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.75f),
        (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.75f),
    };

    private sealed class Chain
    {
        public Transform[] bones;
        public Quaternion[] restLocal;
        public Vector3 tipLocal; // the last bone's end, in its own space
        public float[] length;   // bone i's length (head to its end)
        public Vector3[] point;  // where each bone's end is now
        public Vector3[] previous;
        public SecondaryMotionSettings.Profile profile;
        public bool started;
    }

    private readonly List<Chain> chains = new List<Chain>();
    private readonly Transform[] legFrom = new Transform[4];
    private readonly Transform[] legTo = new Transform[4];
    private Vector3 lastRoot;
    private float lastDt;

    public int ChainCount => chains.Count;

    /// <summary>Whether a bone is one this swings (by SecondaryMotionSettings' profiles).</summary>
    public static bool Swings(string boneName) => SecondaryMotionSettings.Current.For(boneName) != null;

    /// <summary>Adds, updates or clears the motion on <paramref name="owner"/> for the chains its worn meshes under
    /// <paramref name="parts"/> use. Play mode only: in the Editor the body is only being built.</summary>
    public static void Refresh(GameObject owner, IReadOnlyDictionary<string, Transform> bonesByName, Transform parts)
    {
        if (!Application.isPlaying || owner == null || parts == null)
        {
            return;
        }

        var used = new HashSet<string>();
        foreach (SkinnedMeshRenderer mesh in parts.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Transform[] meshBones = mesh.bones;
            bool[] carries = Carried(mesh.sharedMesh, meshBones.Length);
            for (int i = 0; i < meshBones.Length; i++)
            {
                if (meshBones[i] != null && (carries == null || carries[i]) && Swings(meshBones[i].name))
                {
                    used.Add(meshBones[i].name);
                }
            }
        }

        var motion = owner.GetComponent<SecondaryMotion>();
        if (used.Count == 0)
        {
            if (motion != null)
            {
                motion.Clear();
            }

            return;
        }

        if (motion == null)
        {
            motion = owner.AddComponent<SecondaryMotion>();
        }

        motion.Rebuild(bonesByName, used);
    }

    // Which of a mesh's bones carry some of its weight (the pack's meshes list the whole skeleton). Null when the mesh
    // can't be read on the CPU: then every listed bone counts.
    private static bool[] Carried(Mesh shared, int boneCount)
    {
        if (shared == null || !shared.isReadable)
        {
            return null;
        }

        var carries = new bool[boneCount];
        foreach (BoneWeight1 weight in shared.GetAllBoneWeights())
        {
            if (weight.weight > 0.01f && weight.boneIndex < boneCount)
            {
                carries[weight.boneIndex] = true;
            }
        }

        return carries;
    }

    /// <summary>The chains among <paramref name="bonesByName"/> that <paramref name="used"/> names a bone of, each from
    /// its root down (Robe_Front_01, _02...; a bone with no number swings alone).</summary>
    public void Rebuild(IReadOnlyDictionary<string, Transform> bonesByName, ICollection<string> used)
    {
        Clear();
        SecondaryMotionSettings settings = SecondaryMotionSettings.Current;
        var groups = new Dictionary<string, SortedList<int, Transform>>();
        foreach (KeyValuePair<string, Transform> pair in bonesByName)
        {
            if (pair.Value == null || settings.For(pair.Key) == null)
            {
                continue;
            }

            Match match = Numbered.Match(pair.Key);
            string stem = match.Success ? match.Groups[1].Value : pair.Key;
            int order = match.Success ? int.Parse(match.Groups[2].Value) : 0;
            if (!groups.TryGetValue(stem, out SortedList<int, Transform> list))
            {
                groups[stem] = list = new SortedList<int, Transform>();
            }

            list[order] = pair.Value;
        }

        foreach (KeyValuePair<string, SortedList<int, Transform>> group in groups)
        {
            var bones = new List<Transform>(group.Value.Values);
            bool worn = false;
            foreach (Transform bone in bones)
            {
                worn |= used.Contains(bone.name);
            }

            if (worn)
            {
                chains.Add(Make(bones.ToArray(), settings.For(bones[0].name)));
            }
        }

        Animator animator = GetComponent<Animator>();
        for (int i = 0; i < Legs.Length; i++)
        {
            legFrom[i] = animator != null && animator.isHuman ? animator.GetBoneTransform(Legs[i].from) : null;
            legTo[i] = animator != null && animator.isHuman ? animator.GetBoneTransform(Legs[i].to) : null;
        }

        lastRoot = transform.position;
    }

    /// <summary>Puts every bone back as the body holds it and forgets the chains.</summary>
    public void Clear()
    {
        foreach (Chain chain in chains)
        {
            Restore(chain);
        }

        chains.Clear();
    }

    private static Chain Make(Transform[] bones, SecondaryMotionSettings.Profile profile)
    {
        var chain = new Chain
        {
            bones = bones,
            restLocal = new Quaternion[bones.Length],
            length = new float[bones.Length],
            point = new Vector3[bones.Length],
            previous = new Vector3[bones.Length],
            profile = profile,
        };
        for (int i = 0; i < bones.Length; i++)
        {
            chain.restLocal[i] = bones[i].localRotation;
        }

        Transform last = bones[bones.Length - 1];
        Vector3 end = bones.Length > 1
            ? last.position + (last.position - bones[bones.Length - 2].position) // as long again as the bone before it
            : last.position + Vector3.down * profile.singleLength;            // a lone plate hangs down
        chain.tipLocal = last.InverseTransformPoint(end);
        for (int i = 0; i < bones.Length; i++)
        {
            chain.length[i] = Vector3.Distance(bones[i].position, End(chain, i));
        }

        return chain;
    }

    // Where bone i ends as the bones are posed now: its child's head, or the last bone's tip.
    private static Vector3 End(Chain chain, int i) =>
        i + 1 < chain.bones.Length ? chain.bones[i + 1].position : chain.bones[i].TransformPoint(chain.tipLocal);

    private static void Restore(Chain chain)
    {
        for (int i = 0; i < chain.bones.Length; i++)
        {
            if (chain.bones[i] != null)
            {
                chain.bones[i].localRotation = chain.restLocal[i];
            }
        }
    }

    private void LateUpdate() => Tick(Time.deltaTime);

    /// <summary>One step of the swing, after the clips posed the body (LateUpdate; tests call it with their own step).</summary>
    public void Tick(float dt)
    {
        if (chains.Count == 0)
        {
            return;
        }

        SecondaryMotionSettings settings = SecondaryMotionSettings.Current;
        Camera view = Application.isPlaying ? Camera.main : null; // far from the camera it rests (only in play)
        bool rest = view != null && (view.transform.position - transform.position).sqrMagnitude > settings.RestBeyond * settings.RestBeyond;
        Vector3 root = transform.position;
        Vector3 moved = root - lastRoot;
        lastRoot = root;
        bool snap = moved.sqrMagnitude > settings.SnapDistance * settings.SnapDistance;
        float scale = TryGetComponent(out Animator animator) && animator.isHuman ? animator.humanScale : 1f;

        foreach (Chain chain in chains)
        {
            if (chain.bones[0] == null)
            {
                continue;
            }

            // The clips leave these bones alone: put them back as the body holds them, then swing from there.
            Restore(chain);
            if (rest)
            {
                chain.started = false;
                continue;
            }

            Vector3 shift = moved;
            if (!chain.started || snap)
            {
                for (int i = 0; i < chain.bones.Length; i++)
                {
                    chain.point[i] = chain.previous[i] = End(chain, i);
                }

                chain.started = true;
                shift = Vector3.zero; // started afresh where the body holds it: the move is already in it
            }

            if (dt > 0f)
            {
                Step(chain, dt, shift, settings.ThighRadius * scale);
            }

            Pose(chain);
        }

        if (dt > 0f)
        {
            lastDt = dt;
        }
    }

    private void Step(Chain chain, float dt, Vector3 moved, float thighRadius)
    {
        SecondaryMotionSettings.Profile p = chain.profile;
        float frames = dt * 60f;
        // The carried speed is per step: a longer step than the last carries proportionally more (no kick on a spike).
        float keep = Mathf.Pow(1f - p.damping, frames) * Mathf.Clamp(lastDt > 0f ? dt / lastDt : 1f, 0f, 2f);
        // The spring pulls as an acceleration (times the step squared), so it swings at the same rate at any frame rate.
        float spring = Mathf.Min(1f, p.stiffness * frames * frames);
        Vector3 fall = Physics.gravity * (p.gravity * dt * dt);
        Vector3 head = chain.bones[0].position;
        for (int i = 0; i < chain.bones.Length; i++)
        {
            Vector3 held = End(chain, i); // the pose's own place for this point (bones are restored)
            Vector3 velocity = (chain.point[i] - chain.previous[i]) * keep;
            chain.previous[i] = chain.point[i] + moved * p.followsMovement;
            Vector3 next = chain.point[i] + moved * p.followsMovement + velocity + fall;
            next += (held - next) * spring;

            // Its length from the point above, no further than the profile's angle from where the body holds it.
            Vector3 from = i == 0 ? head : chain.point[i - 1];
            Vector3 heldFrom = i == 0 ? head : End(chain, i - 1);
            Vector3 heldWay = (held - heldFrom).normalized;
            Vector3 way = next - from;
            way = way.sqrMagnitude > 1e-10f ? way.normalized : heldWay;
            if (Vector3.Angle(heldWay, way) > p.maxAngle)
            {
                way = Vector3.RotateTowards(heldWay, way, p.maxAngle * Mathf.Deg2Rad, 0f);
            }

            next = from + way * chain.length[i];
            next = OffTheLegs(next, held, p.radius, thighRadius);
            chain.point[i] = from + (next - from).normalized * chain.length[i];
        }
    }

    // Pushed out of the thigh and shin capsules, never further than where the body holds it (a thigh plate already
    // lies inside the thigh's capsule at rest, and must not flare out standing still).
    private Vector3 OffTheLegs(Vector3 point, Vector3 held, float radius, float thighRadius)
    {
        for (int i = 0; i < Legs.Length; i++)
        {
            if (legFrom[i] == null || legTo[i] == null)
            {
                continue;
            }

            Vector3 a = legFrom[i].position, b = legTo[i].position;
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            Vector3 closest = a + ab * t;
            float keepOff = thighRadius * Legs[i].share + radius;
            float heldT = Mathf.Clamp01(Vector3.Dot(held - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            keepOff = Mathf.Min(keepOff, Vector3.Distance(held, a + ab * heldT));
            Vector3 away = point - closest;
            float distance = away.magnitude;
            if (distance < keepOff)
            {
                point = closest + (distance > 1e-5f ? away / distance : transform.forward) * keepOff;
            }
        }

        return point;
    }

    // Each bone turned so its end points at its point, from the root down (turning one moves the ones below it).
    private static void Pose(Chain chain)
    {
        for (int i = 0; i < chain.bones.Length; i++)
        {
            Transform bone = chain.bones[i];
            Vector3 now = End(chain, i) - bone.position;
            Vector3 wanted = chain.point[i] - bone.position;
            if (now.sqrMagnitude > 1e-10f && wanted.sqrMagnitude > 1e-10f)
            {
                bone.rotation = Quaternion.FromToRotation(now, wanted) * bone.rotation;
            }
        }
    }

    // Disabled (a ragdoll, a hidden body): the bones as the body holds them; swinging starts afresh when enabled.
    private void OnDisable()
    {
        foreach (Chain chain in chains)
        {
            Restore(chain);
            chain.started = false;
        }
    }
}
