using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How the body's hanging bones swing (SecondaryMotion): the robe chains round the hips that skirts and coats hang on,
/// the cape chain down the back, the plates over the thighs. One profile per chain kind, found by the bone name's
/// start. Springy and light for cloth, stiff and heavy for plate.
/// </summary>
[CreateAssetMenu(fileName = "SecondaryMotionSettings", menuName = "Safe Haven/Settings/Secondary Motion Settings")]
public sealed class SecondaryMotionSettings : GameSettings<SecondaryMotionSettings>
{
    [Serializable]
    public sealed class Profile
    {
        [Tooltip("Bones whose name starts with this swing by this profile (Robe, Cape, LegPlate).")]
        public string prefix = "Robe";
        [Tooltip("How strongly it springs back to where the body holds it, each 1/60 s (0: hangs free, 1: rigid).")]
        [Range(0f, 1f)] public float stiffness = 0.08f;
        [Tooltip("How quickly a swing dies down, each 1/60 s.")]
        [Range(0f, 1f)] public float damping = 0.15f;
        [Tooltip("Times gravity: heavy plate hangs, light cloth less.")]
        [Min(0f)] public float gravity = 1f;
        [Tooltip("How much of the body's own movement it moves with at once (1: never trails behind a run).")]
        [Range(0f, 1f)] public float followsMovement = 0.5f;
        [Tooltip("Most degrees a bone swings away from where the body holds it.")]
        [Range(0f, 180f)] public float maxAngle = 60f;
        [Tooltip("Metres it keeps off the legs (added to their capsules).")]
        [Min(0f)] public float radius = 0.04f;
        [Tooltip("Hanging length of a single bone with no child (a thigh plate), in metres.")]
        [Min(0.01f)] public float singleLength = 0.25f;
    }

    [SerializeField] private List<Profile> profiles = new List<Profile>
    {
        // Measured on a 5 m/s run (CopperScale's cape, a robe's back chain): the cape streams back about 28 degrees and
        // swings 9 forward when the runner stops; a skirt trails about 11 more than at rest.
        new Profile { prefix = "Robe", stiffness = 0.05f, damping = 0.15f, gravity = 1f, followsMovement = 0.3f, maxAngle = 60f, radius = 0.04f },
        new Profile { prefix = "Cape", stiffness = 0.02f, damping = 0.12f, gravity = 1f, followsMovement = 0.1f, maxAngle = 80f, radius = 0.03f },
        new Profile { prefix = "LegPlate", stiffness = 0.3f, damping = 0.3f, gravity = 1f, followsMovement = 0.3f, maxAngle = 35f, radius = 0.05f },
    };

    [Tooltip("Thigh capsule radius at a 1.8 m body, in metres (the shin's is three quarters of it): the legs push the chains aside.")]
    [SerializeField, Min(0.01f)] private float thighRadius = 0.09f;
    [Tooltip("Beyond this many metres from the camera the chains hang still (as the body holds them).")]
    [SerializeField, Min(5f)] private float restBeyond = 45f;
    [Tooltip("A character moved further than this in one frame (a teleport, a respawn) starts its swing afresh.")]
    [SerializeField, Min(0.5f)] private float snapDistance = 2f;

    public float ThighRadius => thighRadius;
    public float RestBeyond => restBeyond;
    public float SnapDistance => snapDistance;

    /// <summary>The profile for a bone, by its name's start; null when it does not swing.</summary>
    public Profile For(string boneName)
    {
        foreach (Profile profile in profiles)
        {
            if (profile != null && !string.IsNullOrEmpty(profile.prefix) && boneName.StartsWith(profile.prefix, StringComparison.Ordinal))
            {
                return profile;
            }
        }

        return null;
    }
}
