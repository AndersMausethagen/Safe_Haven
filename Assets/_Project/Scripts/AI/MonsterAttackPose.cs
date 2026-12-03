using UnityEngine;

/// <summary>
/// How a monster's body moves around an attack, so the attack reads even without animations of its own: during the
/// wind-up it coils (leans back, draws back and crouches, slowly at first and faster near the end), at the hit it snaps
/// forward and stretches, then settles. While staggered it sways and sags. MonsterAI applies it to the monster's
/// Model; the numbers are deliberately broad, since the camera sees monsters from far above. Plain functions, tested.
/// </summary>
public static class AttackPose
{
    public const float StrikeSeconds = 0.15f;
    public const float SettleSeconds = 0.3f;

    public readonly struct Pose
    {
        /// <summary>Degrees the body pitches back (positive) or forward (negative).</summary>
        public readonly float Lean;
        /// <summary>Metres along the attack direction: negative draws back, positive lunges.</summary>
        public readonly float Shift;
        /// <summary>Height scale: below 1 crouches, above 1 stretches (width compensates).</summary>
        public readonly float Height;
        /// <summary>Degrees of side-to-side sway (staggered).</summary>
        public readonly float Sway;

        public Pose(float lean, float shift, float height, float sway)
        {
            Lean = lean;
            Shift = shift;
            Height = height;
            Sway = sway;
        }

        public static Pose Rest => new Pose(0f, 0f, 1f, 0f);
    }

    /// <summary>The pose <paramref name="elapsed"/> seconds into an attack whose hit lands at <paramref name="hitDelay"/>.</summary>
    public static Pose Attack(float elapsed, float hitDelay, float strength = 1f)
    {
        if (hitDelay <= 0f || elapsed < 0f)
        {
            return Pose.Rest;
        }

        if (elapsed < hitDelay)
        {
            float coil = elapsed / hitDelay;
            coil *= coil; // slow to start, committed at the end
            return new Pose(16f * coil * strength, -0.2f * coil * strength, 1f - 0.1f * coil * strength, 0f);
        }

        float after = elapsed - hitDelay;
        if (after < StrikeSeconds)
        {
            // From the coil at the pace it was coiling (still going back for an instant, the whip's anticipation) to the lunge, arriving
            // at rest: it started at its fastest the other way, a reversal in one frame (technical animation review 2026-12-03, A3).
            float u = after / StrikeSeconds;
            float coiling = StrikeSeconds / hitDelay;
            return new Pose(Hermite(16f, 32f * coiling, -12f, u) * strength, Hermite(-0.2f, -0.4f * coiling, 0.3f, u) * strength,
                1f + Hermite(-0.1f, -0.2f * coiling, 0.06f, u) * strength, 0f);
        }

        float settle = Mathf.Clamp01((after - StrikeSeconds) / SettleSeconds);
        float ease = 1f - (1f - settle) * (1f - settle);
        return new Pose(Mathf.Lerp(-12f, 0f, ease) * strength, Mathf.Lerp(0.3f, 0f, ease) * strength, 1f + Mathf.Lerp(0.06f, 0f, ease) * strength, 0f);
    }

    /// <summary>
    /// A charge's pose <paramref name="after"/> seconds past its Hit Delay: the whole body moves then, so it doesn't snap forward;
    /// the coil lets go over the strike's time, quickly at first. It used to drop to rest in one frame, a pop of some 50 cm at a
    /// Draug's or a Shieldbearer's hands as its run began (combat animation analysis 2026-12-03, B6).
    /// </summary>
    public static Pose ChargeRelease(float after, float strength = 1f)
    {
        float t = Mathf.Clamp01(after / StrikeSeconds);
        float left = (1f - t) * (1f - t);
        return new Pose(16f * left * strength, -0.2f * left * strength, 1f - 0.1f * left * strength, 0f);
    }

    public const float CarrySeconds = 0.15f;

    /// <summary>
    /// <paramref name="now"/> with what is left, <paramref name="elapsed"/> seconds on, of a pose it replaced (<paramref name="carried"/>):
    /// a new blow, a broken-off attack or a stagger took over from a body still lunging or coiled, and starting from rest dropped it
    /// in one frame (combat animation analysis 2026-12-03: 36-43 cm at the Huldra's claw and the Lost's sword in a quick combo,
    /// where the next blow came before the last one's lunge had settled). The carried pose eases out over Carry Seconds.
    /// </summary>
    public static Pose WithCarry(Pose now, Pose carried, float elapsed)
    {
        float t = Mathf.Clamp01(elapsed / CarrySeconds);
        float left = (1f - t) * (1f - t);
        if (left <= 0f)
        {
            return now;
        }

        return new Pose(now.Lean + carried.Lean * left, now.Shift + carried.Shift * left, now.Height + (carried.Height - 1f) * left,
            now.Sway + carried.Sway * left);
    }

    // A cubic from p0, leaving at slope m0 (per unit of u), to p1, arriving flat.
    private static float Hermite(float p0, float m0, float p1, float u)
    {
        float u2 = u * u, u3 = u2 * u;
        return (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * m0 + (-2f * u3 + 3f * u2) * p1;
    }

    /// <summary>The pose <paramref name="elapsed"/> seconds into a stagger lasting <paramref name="seconds"/>.</summary>
    public static Pose Stagger(float elapsed, float seconds)
    {
        if (seconds <= 0f || elapsed < 0f || elapsed >= seconds)
        {
            return Pose.Rest;
        }

        float left = 1f - elapsed / seconds;
        float knock = Mathf.Clamp01(elapsed / 0.08f); // thrown back at once, recovering over the stagger
        return new Pose(14f * knock * left, -0.25f * knock * left, 1f - 0.08f * left, Mathf.Sin(elapsed * 13f) * 9f * left);
    }
}
