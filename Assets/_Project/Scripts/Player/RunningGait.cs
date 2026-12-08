/// <summary>
/// The rules of running on foot, free of Unity so they can be tested alone: the player runs while they ask to, are free to, and have
/// stamina; running the bar dry leaves them winded, and they can't run again until it is back to a share (Run Again From), so an
/// empty bar never stutters between a run and a jog (Tarkov's and Valheim's runs both stop dead at empty; Tarkov's then waits).
/// </summary>
public sealed class RunningGait
{
    /// <summary>True while running.</summary>
    public bool Running { get; private set; }

    /// <summary>True from running dry until stamina is back to the share asked for.</summary>
    public bool Winded { get; private set; }

    /// <summary>
    /// One step. <paramref name="wants"/>: the run key held (or Dodge held, see <see cref="DodgeHeld"/>); <paramref name="free"/>: nothing
    /// stops it (no swing, guard, aim, swim, saddle, and the move pushed far enough); <paramref name="staminaShare"/>: the bar's fill, 0-1;
    /// <paramref name="againFrom"/>: the fill a winded player needs to run again. Returns whether they run now.
    /// </summary>
    public bool Tick(bool wants, bool free, float staminaShare, float againFrom)
    {
        if (Running && staminaShare <= 0f)
        {
            Winded = true;
        }
        else if (Winded && staminaShare >= againFrom)
        {
            Winded = false;
        }

        Running = wants && free && !Winded && staminaShare > 0f;
        return Running;
    }

    /// <summary>Stops at once (the component switched off, the player knocked down): winded or not stays as it was.</summary>
    public void Stop() => Running = false;

    /// <summary>
    /// Whether Dodge held this long asks for a run: a tap only dodges (the dodge goes on the press), held past <paramref name="need"/>
    /// seconds the player runs on out of it, as Dark Souls' run on its dodge button, but without waiting for the release to dodge.
    /// </summary>
    public static bool DodgeHeld(bool pressed, float heldFor, float need) => pressed && heldFor >= need;

    /// <summary>
    /// Toggle Run: whether a toggled run is on after this frame. A press of the run key flips it; coming to a stop (moving last frame,
    /// not now) or running dry puts it off, as most games' toggle sprint, so it never starts again by itself when the player moves on or
    /// the bar refills. A press while standing waits for the first step (the key a moment before the stick).
    /// </summary>
    public static bool Toggled(bool on, bool pressedNow, bool moving, bool wasMoving, bool winded)
    {
        if (pressedNow)
        {
            on = !on;
        }

        return on && !winded && !(wasMoving && !moving);
    }
}
