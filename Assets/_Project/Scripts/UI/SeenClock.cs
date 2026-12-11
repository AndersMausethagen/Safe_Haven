using UnityEngine;

/// <summary>
/// A notice's clock that runs only while the notice can be seen (Docs/GameplaySystemsAnalysis_2026-12-10.md, coop-v1): a moment's
/// wait, a fade in, a hold and a fade out, counted only while nothing covers it. A window opened over it (the stash, a station, the
/// oath card), a conversation, a pause or a cinematic keeps its time for when it shows again, so it always gets its whole hold on
/// screen. Back from under a window it fades in again rather than popping up. Plain C#, so the rule is tested without Unity's clock
/// (HomecomingCardTests). Used by the "While you were away" card (HomecomingCard).
/// </summary>
public sealed class SeenClock
{
    /// <summary>The most counted in one step: a long frame (a window built, a hitch on arriving) doesn't eat the wait or the fade.</summary>
    public const float LongestStep = 0.1f;

    private readonly float wait;
    private readonly float fade;
    private float hold;
    // Seconds seen since the wait ended (below 0 while waiting).
    private float age;
    private float alpha;

    /// <param name="wait">Seconds seen before it starts to fade in.</param>
    /// <param name="fade">Seconds of the fade in, and of the fade out.</param>
    public SeenClock(float wait, float fade)
    {
        this.wait = Mathf.Max(0f, wait);
        this.fade = Mathf.Max(0.01f, fade);
        End();
    }

    /// <summary>How opaque it is now, 0..1 (0 while covered).</summary>
    public float Alpha => alpha;

    /// <summary>True once its whole time has been seen, or it was ended: nothing more to show.</summary>
    public bool IsOver => age >= hold + fade;

    /// <summary>Starts it again: the wait, then <paramref name="holdSeconds"/> from the start of the fade in to the start of the fade out.</summary>
    public void Start(float holdSeconds)
    {
        hold = Mathf.Max(fade, holdSeconds);
        age = -wait;
        alpha = 0f;
    }

    /// <summary>Ends it at once, seen or not (the player left the place it was about).</summary>
    public void End()
    {
        age = hold + fade;
        alpha = 0f;
    }

    /// <summary>Moves it on by <paramref name="seconds"/> while it can be seen and returns its alpha; covered, it hides and its time
    /// stands still.</summary>
    public float Tick(float seconds, bool covered)
    {
        if (covered || IsOver)
        {
            alpha = 0f;
            return alpha;
        }

        float step = Mathf.Clamp(seconds, 0f, LongestStep);
        age += step;
        float target = age < 0f ? 0f : age < fade ? age / fade : age < hold ? 1f : Mathf.Clamp01(1f - (age - hold) / fade);
        // The first fade in and the fade out follow the target; only a return from under a window is eased.
        alpha = Mathf.Min(target, alpha + step / fade);
        return alpha;
    }
}
