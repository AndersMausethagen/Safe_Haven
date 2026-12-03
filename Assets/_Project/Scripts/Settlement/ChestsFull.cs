using UnityEngine;

/// <summary>
/// Says so when the chests are full and a worker's finished work has to wait at their station (found 2026-12-03 in a mid-game save: the
/// work piled up where it was made and the workers stopped carrying it, with no word). Now and then, not every look.
/// </summary>
public static class ChestsFull
{
    private const float QuietSeconds = 180f;
    private static float nextTell;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => nextTell = 0f;

    /// <summary>The chests have no room for <paramref name="item"/>, finished at <paramref name="where"/>.</summary>
    public static void Tell(ItemDefinition item, string where)
    {
        if (item == null || HavenVisit.IsVisiting || Time.time < nextTell)
        {
            return;
        }

        nextTell = Time.time + QuietSeconds;
        string at = string.IsNullOrEmpty(where) ? "where it was made" : $"at the {where}";
        GameMessages.Post($"The chests are full: {item.DisplayName} waits {at}. Build another chest or make room.", MessageKind.Warning);
    }
}
