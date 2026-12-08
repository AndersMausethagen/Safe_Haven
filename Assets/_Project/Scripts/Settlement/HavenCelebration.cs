using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The people at home gather to mark a milestone (Docs/BaseProgressionReview_2026-12-08.md R1, after Dragon Quest Builders 2's level-ups,
/// where everyone comes together): for a while after the portal is raised, a rank reached or a breach won, residents leave their work and
/// walk to the portal as they would to a festival's bonfire (ResidentLife), and each applauds once they stand there. Never in danger:
/// a creature hunting at home ends it for them (ResidentLife's danger comes first), and it ends by itself.
/// <para>Where it belongs: added to the home portal by HomePortal; started by HavenMilestones.</para>
/// </summary>
[DisallowMultipleComponent]
public sealed class HavenCelebration : MonoBehaviour
{
    private const float LookSeconds = 0.5f;
    private const float CheerWithin = 9f;

    private static readonly HashSet<ResidentLife> Cheered = new HashSet<ResidentLife>();
    private static float until = float.NegativeInfinity;
    private float nextLook;

    /// <summary>True while the people gather for a milestone.</summary>
    public static bool IsOn => Time.time < until;

    /// <summary>Where they gather, while it is on.</summary>
    public static Vector3 Place { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Cheered.Clear();
        until = float.NegativeInfinity;
        Place = Vector3.zero;
    }

    /// <summary>The people gather at <paramref name="at"/> for <paramref name="seconds"/> (a new milestone starts it again).</summary>
    public static void Begin(Vector3 at, float seconds)
    {
        Place = at;
        until = Time.time + Mathf.Max(0f, seconds);
        Cheered.Clear();
    }

    private void OnDisable() => until = float.NegativeInfinity;

    private void Update()
    {
        if (!IsOn || Time.time < nextLook)
        {
            return;
        }

        nextLook = Time.time + LookSeconds;
        EmoteDefinition cheer = Cheer();
        foreach (ResidentLife life in ResidentLife.All)
        {
            // Once each, when they stand among the others (CharacterGestures waits while they walk or hold a pose).
            if (life != null && !Cheered.Contains(life) && (life.transform.position - Place).sqrMagnitude < CheerWithin * CheerWithin
                && CharacterGestures.Play(life.transform, cheer))
            {
                Cheered.Add(life);
            }
        }
    }

    private static EmoteDefinition Cheer()
    {
        EmoteDefinition chosen = HavenSettings.Current.CelebrationEmote;
        if (chosen != null)
        {
            return chosen;
        }

        foreach (EmoteDefinition emote in CharacterCatalog.Current.Emotes)
        {
            if (emote != null && emote.name == "Applaud")
            {
                return emote;
            }
        }

        return null;
    }
}
