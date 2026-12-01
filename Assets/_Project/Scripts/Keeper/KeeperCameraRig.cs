using UnityEngine;

/// <summary>
/// Where the Keeper's view looks (Docs/ColonyModeResearch_2026-11-21.md §4.3): the ground point in the middle of the screen,
/// which way the view faces and how far out it is zoomed. It pans along the ground faster the further out it is, turns
/// about the middle, keeps within a circle round the portal and steepens as it rises. Plain C# (KeeperViewTests); KeeperView
/// feeds it input and the camera reads it.
/// </summary>
public sealed class KeeperCameraRig
{
    /// <summary>The ground point the view is sent to (the middle of the screen once it settles).</summary>
    public Vector3 Target;
    /// <summary>Degrees about up the view faces.</summary>
    public float Yaw;
    /// <summary>0 zoomed fully in, 1 fully out of the usual range; past 1, up to 2, the strategic step (the map: KeeperLook).</summary>
    public float Zoom;

    public KeeperCameraRig(Vector3 target, float yaw, float zoom)
    {
        Target = target;
        Yaw = yaw;
        Zoom = Mathf.Clamp(zoom, 0f, 2f);
    }

    public float Distance(KeeperViewSettings settings) => DistanceAt(settings, Zoom);

    public float Pitch(KeeperViewSettings settings) => PitchAt(settings, Zoom);

    /// <summary>The furthest zoom: 2 with a strategic step past the usual range, else 1.</summary>
    public static float MostZoom(KeeperViewSettings settings) => settings.HasStrategicStep ? 2f : 1f;

    /// <summary>Metres from the camera to the middle of the view at <paramref name="zoom"/>: the usual range from 0 to 1, then on up to
    /// Strategic Distance from 1 to 2.</summary>
    public static float DistanceAt(KeeperViewSettings settings, float zoom) => zoom <= 1f
        ? Mathf.Lerp(settings.MinDistance, settings.MaxDistance, Mathf.Max(0f, zoom))
        : Mathf.Lerp(settings.MaxDistance, Mathf.Max(settings.MaxDistance, settings.StrategicDistance), Mathf.Min(1f, zoom - 1f));

    /// <summary>Degrees down from level at <paramref name="zoom"/>: steeper as it rises, steepest on the map.</summary>
    public static float PitchAt(KeeperViewSettings settings, float zoom) => zoom <= 1f
        ? Mathf.Lerp(settings.PitchNear, settings.PitchFar, Mathf.Max(0f, zoom))
        : Mathf.Lerp(settings.PitchFar, settings.PitchStrategic, Mathf.Min(1f, zoom - 1f));

    /// <summary>The zoom that puts the camera <paramref name="metres"/> from the middle of the view (benchmarks, probes).</summary>
    public static float ZoomFor(KeeperViewSettings settings, float metres)
    {
        if (metres <= settings.MaxDistance || !settings.HasStrategicStep)
        {
            return Mathf.InverseLerp(settings.MinDistance, settings.MaxDistance, metres);
        }

        return 1f + Mathf.InverseLerp(settings.MaxDistance, settings.StrategicDistance, metres);
    }

    /// <summary>Metres a second a full push pans at this zoom: in step with the distance, so the ground slides past the screen at
    /// the same pace near and far.</summary>
    public float PanSpeed(KeeperViewSettings settings) => settings.PanSpeed * Distance(settings) / Mathf.Max(1f, settings.MinDistance);

    /// <summary>Moves the target along the ground: <paramref name="push"/>.y away from the camera, .x to the right of the screen.</summary>
    public void Pan(Vector2 push, float deltaTime, KeeperViewSettings settings)
    {
        Target += PanDelta(Yaw, Vector2.ClampMagnitude(push, 1f), PanSpeed(settings) * deltaTime);
    }

    public void Turn(float degrees) => Yaw = Mathf.Repeat(Yaw + degrees, 360f);

    public void ZoomBy(float amount) => Zoom = Mathf.Clamp(Zoom + amount, 0f, MostZoom(KeeperViewSettings.Current));

    /// <summary>The same, within <paramref name="most"/> (tests).</summary>
    public void ZoomBy(float amount, float most) => Zoom = Mathf.Clamp(Zoom + amount, 0f, most);

    /// <summary>Keeps the target within <paramref name="radius"/> of <paramref name="centre"/> across the ground.</summary>
    public void KeepWithin(Vector3 centre, float radius) => Target = ClampToCircle(Target, centre, radius);

    /// <summary>The ground step for a push in screen terms, with the view facing <paramref name="yaw"/>.</summary>
    public static Vector3 PanDelta(float yaw, Vector2 push, float metres)
    {
        Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
        return (facing * Vector3.right * push.x + facing * Vector3.forward * push.y) * metres;
    }

    /// <summary><paramref name="point"/> pulled across the ground to within <paramref name="radius"/> of <paramref name="centre"/>; its height kept.</summary>
    public static Vector3 ClampToCircle(Vector3 point, Vector3 centre, float radius)
    {
        Vector3 across = point - centre;
        across.y = 0f;
        if (across.sqrMagnitude <= radius * radius)
        {
            return point;
        }

        Vector3 inside = centre + across.normalized * radius;
        inside.y = point.y;
        return inside;
    }
}
