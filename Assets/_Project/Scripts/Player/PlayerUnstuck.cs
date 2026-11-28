using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The pause menu's Unstuck (the user, 2026-11-28: "it has happened a few times that I got stuck and had to quit and lose a raid"):
/// moves the player a short way ahead onto walkable ground (the navmesh near a step forward, else to the side or back, else a little up
/// and on), off a horse first. A short wait between uses keeps it a way out, not a way through walls. Every use is a row in the playtest
/// log (Unstuck, with where from and to), so where people get stuck can be found and fixed.
/// </summary>
public static class PlayerUnstuck
{
    /// <summary>Seconds between uses.</summary>
    public const float WaitSeconds = 10f;

    // Tried in order: ahead, a little further, to each side, back. Metres along the player's facing and across it.
    private static readonly Vector2[] Steps =
    {
        new Vector2(0f, 1.5f), new Vector2(0f, 2.5f), new Vector2(1.5f, 1f), new Vector2(-1.5f, 1f), new Vector2(0f, -1.5f),
    };

    private const float SampleReach = 1.5f;
    // Ground found higher than this above the feet is a ledge, not a way out.
    private const float HighestStep = 2f;

    private static float nextAt;

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => nextAt = 0f;

    /// <summary>Seconds until it can be used again; 0 when it can.</summary>
    public static float WaitLeft => Mathf.Max(0f, nextAt - Time.unscaledTime);

    /// <summary>Frees <paramref name="player"/>. False, with a word to the player, when it can't now.</summary>
    public static bool Free(Player player)
    {
        if (player == null || player.Persistence == null || (player.TryGetComponent(out Damageable health) && !health.IsAlive))
        {
            return false;
        }

        if (WaitLeft > 0f)
        {
            GameMessages.Post($"Catch your breath first ({Mathf.CeilToInt(WaitLeft)} s).", MessageKind.Warning);
            return false;
        }

        if (player.TryGetComponent(out PlayerRiding riding) && riding.IsRiding)
        {
            riding.Dismount(thrown: false);
        }

        Transform body = player.transform;
        Vector3 from = body.position;
        // Everything solid but the player's own body.
        Vector3 to = WayOut(from, body.forward, Physics.DefaultRaycastLayers & ~(1 << player.gameObject.layer));
        player.Persistence.MoveTo(new PlayerPose(to, body.eulerAngles.y));
        nextAt = Time.unscaledTime + WaitSeconds;
        GameMessages.Post("You work yourself free.", MessageKind.Info);
        PlaytestLogger.Note("Unstuck", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, 0,
            $"from {Format(from)} to {Format(to)}");
        return true;
    }

    /// <summary>Where the player goes from <paramref name="from"/> facing <paramref name="facing"/>: walkable ground a step ahead, else
    /// to a side or back, each only with nothing solid between (<paramref name="blockers"/>: no way through a wall, a gate or a door,
    /// review 2026-11-29); else a little straight up.</summary>
    public static Vector3 WayOut(Vector3 from, Vector3 facing, int blockers = Physics.DefaultRaycastLayers)
    {
        facing.y = 0f;
        facing = facing.sqrMagnitude > 0.01f ? facing.normalized : Vector3.forward;
        Vector3 across = Vector3.Cross(Vector3.up, facing);
        Vector3 hip = Vector3.up * 1f;
        foreach (Vector2 step in Steps)
        {
            Vector3 wanted = from + facing * step.y + across * step.x;
            if (NavMesh.SamplePosition(wanted, out NavMeshHit hit, SampleReach, NavMesh.AllAreas) && hit.position.y - from.y < HighestStep
                && (hit.position - from).sqrMagnitude > 0.25f
                && !Physics.Linecast(from + hip, hit.position + hip, blockers, QueryTriggerInteraction.Ignore))
            {
                return hit.position + Vector3.up * 0.05f;
            }
        }

        return from + Vector3.up * 0.6f;
    }

    // Points, not the player's own decimal commas: the log is a CSV.
    private static string Format(Vector3 at) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} {1:0.0} {2:0.0}", at.x, at.y, at.z);
}
