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
        [Tooltip("Radius at each row and direction (row * Directions + direction), direction 0 along +X, counter-clockwise seen from above.")]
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
    /// toward a world direction. False when none of its meshes has a profile (the capsule's guess stands).
    /// </summary>
    public bool Fit(TreeParts tree, float height, out Vector3 centre, out Func<Vector3, float> radiusToward)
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

        foreach (TreeParts.Part part in tree.Parts)
        {
            if (part.Mesh == null || !byMesh.TryGetValue(part.Mesh, out Profile found))
            {
                continue;
            }

            Matrix4x4 pose = part.Pose;
            Matrix4x4 back = pose.inverse;
            float localHeight = back.MultiplyPoint3x4(Vector3.up * height).y;
            float row = Mathf.Clamp((localHeight - found.start) / Mathf.Max(1e-4f, found.step), 0f, found.Rows - 1);
            int below = Mathf.FloorToInt(row);
            int above = Mathf.Min(below + 1, found.Rows - 1);
            float t = row - below;
            Vector2 middle = Vector2.Lerp(found.centres[below], found.centres[above], t);
            centre = tree.Base + pose.MultiplyPoint3x4(new Vector3(middle.x, localHeight, middle.y));
            Profile profileFound = found;
            radiusToward = world =>
            {
                Vector3 local = back.MultiplyVector(new Vector3(world.x, 0f, world.z));
                local.y = 0f;
                if (local.sqrMagnitude < 1e-8f)
                {
                    return 0f;
                }

                float angle = Mathf.Repeat(Mathf.Atan2(local.z, local.x) * Mathf.Rad2Deg, 360f) / (360f / Directions);
                int first = Mathf.FloorToInt(angle) % Directions, second = (first + 1) % Directions;
                float across = angle - Mathf.Floor(angle);
                float Radius(int r) => Mathf.Lerp(profileFound.radii[r * Directions + first], profileFound.radii[r * Directions + second], across);
                float inMesh = Mathf.Lerp(Radius(below), Radius(above), t);
                // Mesh units to world metres along that way (a model scaled on its prefab).
                return inMesh * pose.MultiplyVector(local.normalized).magnitude;
            };
            return true;
        }

        return false;
    }
}
