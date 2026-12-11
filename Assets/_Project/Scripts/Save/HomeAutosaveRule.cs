/// <summary>
/// When the game saves on its own at home (HomeAutosave; review 2026-12-10, coop-1): once <see cref="Interval"/> seconds have been spent at
/// home since the last save, and soon after something worth keeping happens there (a building placed or finished, a dawn), once that has
/// settled for <see cref="Settle"/> seconds (a run of placements saves once, after the last) and no sooner than <see cref="LeastGap"/>
/// after the last save. Any save of the journey (F5, the menu, a raid's, this one's) starts the count again. Plain C#, so its timing is
/// tested without a scene: HomeAutosave hands it the time, where the player is and the saves made, and asks it whether one is due.
/// </summary>
public sealed class HomeAutosaveRule
{
    /// <summary>Twelve minutes at home: a home stretch is 15-25 minutes (Valheim saves every 30 and after sleeping).</summary>
    public const float DefaultInterval = 12f * 60f;

    /// <summary>A few seconds after the last building or the dawn, so the next placement can begin first.</summary>
    public const float DefaultSettle = 4f;

    /// <summary>At most one save a minute for what happens: a busy building spree doesn't hitch the game every few seconds.</summary>
    public const float DefaultLeastGap = 60f;

    private float sinceSave;
    private float sinceAsked = -1f;
    private float wait;
    private object dayOf;
    private int day;

    public HomeAutosaveRule(float interval = DefaultInterval, float settle = DefaultSettle, float leastGap = DefaultLeastGap)
    {
        Interval = interval;
        Settle = settle;
        LeastGap = leastGap;
    }

    /// <summary>Seconds at home between saves when nothing else asks for one.</summary>
    public float Interval { get; }

    /// <summary>Seconds a building or a dawn settles before its save.</summary>
    public float Settle { get; }

    /// <summary>The fewest seconds between the last save and one a building or a dawn asks for.</summary>
    public float LeastGap { get; }

    /// <summary>Seconds spent at home since the last save.</summary>
    public float AtHome { get; private set; }

    /// <summary>True while something that happened at home waits for its save.</summary>
    public bool Asked => sinceAsked >= 0f;

    /// <summary>True when a save is due now: the interval spent at home, or what was asked for settled and the last save far enough
    /// behind. Never in the wait after a save that failed.</summary>
    public bool Due => wait <= 0f && (AtHome >= Interval || (Asked && sinceAsked >= Settle && sinceSave >= LeastGap));

    /// <summary>Something worth keeping happened at home (a building placed or finished, a dawn): saved once it has settled. Asked again
    /// meanwhile, the settling starts over.</summary>
    public void Ask() => sinceAsked = 0f;

    /// <summary>
    /// The day count of the Haven being kept: a rise on the same Haven is a dawn (or dawns), and asks for a save. Another Haven (a game
    /// loaded, a new one) only sets where the count starts.
    /// </summary>
    public void SeeDay(object haven, int days)
    {
        if (haven != null && ReferenceEquals(haven, dayOf) && days > day)
        {
            Ask();
        }

        dayOf = haven;
        day = days;
    }

    /// <summary>Moves the clock on <paramref name="seconds"/>; <paramref name="atHome"/>: they were spent at home (they count towards
    /// the interval).</summary>
    public void Tick(float seconds, bool atHome)
    {
        if (seconds <= 0f)
        {
            return;
        }

        sinceSave += seconds;
        wait -= seconds;
        if (atHome)
        {
            AtHome += seconds;
        }

        if (Asked)
        {
            sinceAsked += seconds;
        }
    }

    /// <summary>The journey was written (any save): the count starts again, and what was asked for is in it.</summary>
    public void Saved()
    {
        AtHome = 0f;
        sinceSave = 0f;
        sinceAsked = -1f;
        wait = 0f;
    }

    /// <summary>A save was tried and couldn't be written: tried again no sooner than <see cref="LeastGap"/>, not every frame.</summary>
    public void Failed() => wait = LeastGap;

    /// <summary>Another game begins (a save loaded, a new game, a friend's Haven): nothing of the last one waits, and it was just read
    /// from its save, or has none yet.</summary>
    public void Forget()
    {
        Saved();
        dayOf = null;
        day = 0;
    }
}
