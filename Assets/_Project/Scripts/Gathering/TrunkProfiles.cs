using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where each tree model's bark really is up its lower trunk: for a mesh, the trunk's centre and its radius in 16 directions at heights from
/// its foot, measured from the bark's own vertices in the Editor (AgentScripts/BuildTrunkProfiles.cs), since the meshes can't be read while
/// playing. The chop's notch is laid on it (ChoppableTree, TreeNotch): taken from the trunk's capsule collider it hovered outside the bark
/// where a trunk tapers, leans or isn't round (the user, 2026-12-08). Authored data, in mesh space.
/// </summary>
[CreateAssetMenu(fileName = "TrunkProfiles", menuName = "Safe Haven/Trunk Profiles")]
public sealed class TrunkProfiles : ScriptableObject
{
    public const int Directions = 16;

    [Serializable]
    public sealed class Profile
    {
        public Mesh mesh;
        [Tooltip("Mesh-space height of the first row, and the step between rows.")]
        public float start;
        public float step;
        [Tooltip("The trunk's centre (x, z) at each row, in mesh space.")]
        public Vector2[] centres = new Vector2[0];
        [Tooltip("Radius at each row and direction (row * Directions + direction), direction 0 along mesh +X, then on toward +Z in steps of 360/Directions degrees.")]
        public float[] radii = new float[0];

        public int Rows => centres.Length;
    }

    [SerializeField] private List<Profile> profiles = new List<Profile>();

    private Dictionary<Mesh, Profile> byMesh;

    public static TrunkProfiles Current => current != null ? current : current = Resources.Load<TrunkProfiles>("TrunkProfiles");
    private static TrunkProfiles current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    public IReadOnlyList<Profile> All => profiles;

    public void Set(List<Profile> made)
    {
        profiles = made;
        byMesh = null;
    }

    /// <summary>
    /// The trunk of <paramref name="tree"/> at <paramref name="height"/> metres above its base: its centre, and a function giving its radius
    /// toward a world direction at a height offset (metres) from the cut. Of the tree's meshes with a profile, the one whose measured rows
    /// reach the cut and whose centre lies nearest <paramref name="near"/> (the trunk's capsule) is taken, so a branch or a stump mesh beside
    /// it isn't; and none whose trunk sits or measures beyond 1.5 times <paramref name="radius"/> from the capsule (a model whose meshes
    /// are laid differently). False when none fits: the capsule's guess stands.
    /// </summary>
    public bool Fit(TreeParts tree, float height, Vector3 near, float radius, out Vector3 centre, out Func<Vector3, float, float> radiusToward)
    {
        centre = default;
        radiusToward = null;
        if (tree == null)
        {
            return false;
        }

        if (byMesh == null)
        {
            byMesh = new Dictionary<Mesh, Profile>();
            foreach (Profile profile in profiles)
            {
                if (profile != null && profile.mesh != null && profile.Rows > 0)
                {
                    byMesh[profile.mesh] = profile;
                }
            }
        }

        float best = float.MaxValue;
        float limit = Mathf.Max(0.05f, radius) * 1.5f;
        foreach (TreeParts.Part part in tree.Parts)
        {
            if (part.Mesh == null || !byMesh.TryGetValue(part.Mesh, out Profile found))
            {
                continue;
            }

            Matrix4x4 pose = part.Pose;
            Matrix4x4 back = pose.inverse;
            float localHeight = back.MultiplyPoint3x4(Vector3.up * height).y;
            float top = found.start + found.step * (found.Rows - 1);
            if (localHeight < found.start - found.step || localHeight > top + found.step)
            {
                continue;
            }

            Vector3 at = tree.Base + pose.MultiplyPoint3x4(Centre(found, localHeight, out _));
            float off = Vector2.Distance(new Vector2(at.x, at.z), new Vector2(near.x, near.z));
            float mean = 0f;
            for (int d = 0; d < Directions; d++)
            {
                mean += Radius(found, localHeight, d) / Directions;
            }

            mean *= pose.MultiplyVector(Vector3.right).magnitude;
            if (off > limit || mean > limit || off >= best)
            {
                continue;
            }

            best = off;
            centre = at;
            Profile chosen = found;
            Vector3 inMeshAt = back.MultiplyPoint3x4(at - tree.Base);
            Vector2 middle = new Vector2(inMeshAt.x, inMeshAt.z);
            float cut = localHeight;
            float scaleY = Mathf.Max(1e-4f, pose.MultiplyVector(Vector3.up).magnitude);
            radiusToward = (world, rise) =>
            {
                Vector3 local = back.MultiplyVector(new Vector3(world.x, 0f, world.z));
                local.y = 0f;
                if (local.sqrMagnitude < 1e-8f)
                {
                    return 0f;
                }

                local.Normalize();
                float h = cut + rise / scaleY;
                // The bark at that height, seen from the cut's centre: its own radius plus how far its centre has moved that way (a lean).
                Vector3 there = Centre(chosen, h, out float row);
                float shift = Vector2.Dot(new Vector2(there.x, there.z) - middle, new Vector2(local.x, local.z));
                float angle = Mathf.Repeat(Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg, 360f) / (360f / Directions);
                int first = Mathf.FloorToInt(angle) % Directions, second = (first + 1) % Directions;
                float inMesh = Mathf.Lerp(RadiusAtRow(chosen, row, first), RadiusAtRow(chosen, row, second), angle - Mathf.Floor(angle)) + shift;
                // Mesh units to world metres along that way (a model scaled on its prefab).
                return inMesh * pose.MultiplyVector(local).magnitude;
            };
        }

        return radiusToward != null;
    }

    private static float Row(Profile profile, float localHeight) =>
        Mathf.Clamp((localHeight - profile.start) / Mathf.Max(1e-4f, profile.step), 0f, profile.Rows - 1);

    // The trunk's centre at a mesh-space height (y = that height), and the fractional row it falls on.
    private static Vector3 Centre(Profile profile, float localHeight, out float row)
    {
        row = Row(profile, localHeight);
        int below = Mathf.FloorToInt(row), above = Mathf.Min(below + 1, profile.Rows - 1);
        Vector2 middle = Vector2.Lerp(profile.centres[below], profile.centres[above], row - below);
        return new Vector3(middle.x, localHeight, middle.y);
    }

    private static float Radius(Profile profile, float localHeight, int direction) => RadiusAtRow(profile, Row(profile, localHeight), direction);

    private static float RadiusAtRow(Profile profile, float row, int direction)
    {
        int below = Mathf.FloorToInt(row), above = Mathf.Min(below + 1, profile.Rows - 1);
        return Mathf.Lerp(profile.radii[below * Directions + direction], profile.radii[above * Directions + direction], row - below);
    }
}
