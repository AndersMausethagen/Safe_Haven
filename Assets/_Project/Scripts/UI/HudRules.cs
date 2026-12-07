using UnityEngine;

/// <summary>
/// What the HUD shows when nothing is happening (Options › Gameplay › HUD; the HUD review of 2026-11-18, the user: "right now its
/// cluttered"). Full is the HUD as it always was: everything all the time. Contextual, the default, shows a thing when it matters
/// (bars that aren't full or are in a fight, the noise meter when something can hear, the day's timeline before nightfall and dawn,
/// filled slots) and the rest small. Minimal is Contextual with the quest list kept to the quest followed. Each HUD piece asks here
/// rather than reading the option, so the three mean the same everywhere.
/// </summary>
public static class HudRules
{
    public enum Density
    {
        Full = 0,
        Contextual = 1,
        Minimal = 2,
    }

    /// <summary>The density chosen in the options.</summary>
    public static Density Current => (Density)Mathf.Clamp(GameOptions.Hud.Index, 0, 2);

    /// <summary>Everything all the time, as before the review.</summary>
    public static bool ShowsEverything => Current == Density.Full;

    /// <summary>The quest list kept to the quest followed.</summary>
    public static bool IsMinimal => Current == Density.Minimal;

    /// <summary>A fight is on: something hunts the player's side, or a creature is engaging the player (one circling and waiting to
    /// pounce counts: the wolves of the UI review of 2026-12-07 did not, and the quest list stayed bright while the player's own bar
    /// was up). It holds a moment after, so the HUD doesn't flicker between one wolf's lunge and the next. What a fight needs (bars,
    /// the noise meter, the quest list faded) asks here, so every HUD piece agrees.</summary>
    public static bool InAFight
    {
        get
        {
            float now = Time.unscaledTime;
            if (now >= nextFightCheck || now < nextFightCheck - FightCheckSeconds)
            {
                nextFightCheck = now + FightCheckSeconds;
                fightUntil = Holds(EngagedNow(), now, fightUntil, FightLingerSeconds);
            }

            return now < fightUntil;
        }
    }

    private const float FightCheckSeconds = 0.2f;
    private const float FightLingerSeconds = 2.5f;
    private static float nextFightCheck = float.NegativeInfinity;
    private static float fightUntil = float.NegativeInfinity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetFight()
    {
        nextFightCheck = float.NegativeInfinity;
        fightUntil = float.NegativeInfinity;
    }

    /// <summary>Until when a fight holds: pushed on while engaged, else kept as it was.</summary>
    public static float Holds(bool engaged, float now, float until, float linger) => engaged ? Mathf.Max(until, now + linger) : until;

    private static bool EngagedNow()
    {
        if (MonsterAI.AnyHuntingPlayerSide())
        {
            return true;
        }

        Damageable player = Player.Current != null ? Player.Current.Health : null;
        if (player == null)
        {
            return false;
        }

        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster != null && monster.IsEngaging(player))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The minimap's size against the one it was built at (Full keeps it as it was).</summary>
    public static float MinimapScale => ShowsEverything ? 1f : 0.75f;
}
