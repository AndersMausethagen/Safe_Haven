using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A place the action view's distance haze (DistanceHaze) thins over, so it can be found from afar: the portal home, a raid's
/// ways out (both add one themselves), a tall ruin, a quest's place. Within Radius of it the haze is cut by Clarity, fading out
/// at the edge. The nearest <see cref="AtmosphereFeature.MaxHazeLandmarks"/> to the camera count.
/// </summary>
[AddComponentMenu("Safe Haven/Environment/Haze Landmark")]
public sealed class HazeLandmark : MonoBehaviour
{
    [Tooltip("Metres round it over which the haze thins.")]
    [SerializeField, Min(1f)] private float radius = 12f;
    [Tooltip("How much of the haze is taken away at its heart (1: none left).")]
    [SerializeField, Range(0f, 1f)] private float clarity = 0.8f;
    [Tooltip("Metres above its pivot the clear patch is centred on (the middle of a tall thing).")]
    [SerializeField] private float height = 3f;

    private static readonly List<HazeLandmark> active = new List<HazeLandmark>();

    /// <summary>Every landmark switched on.</summary>
    public static IReadOnlyList<HazeLandmark> Active => active;

    public float Radius => radius;
    public float Clarity => clarity;
    public Vector3 Centre => transform.position + Vector3.up * height;

    /// <summary>The landmark on <paramref name="on"/>, added with these values if it has none (a designer's own is kept).</summary>
    public static HazeLandmark Ensure(GameObject on, float radius, float height)
    {
        if (on.TryGetComponent(out HazeLandmark landmark))
        {
            return landmark;
        }

        landmark = on.AddComponent<HazeLandmark>();
        landmark.radius = radius;
        landmark.height = height;
        return landmark;
    }

    private void OnEnable() => active.Add(this);

    private void OnDisable() => active.Remove(this);

    // Entering Play doesn't reload scripts in this project: the last session's landmarks go.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => active.Clear();
}
