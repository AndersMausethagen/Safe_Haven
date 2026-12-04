using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Both bumpers pressed together on a controller: calling on the companion (CompanionSignatureCaster; held, their stand). Every pad
/// button already has a meaning, so the call is a chord: LB and RB pressed within <see cref="Window"/> of each other. A bumper held on
/// its own first (a wheel open) and the other pressed later is not the chord. From the chord until both are up again, the bumpers' own
/// taps and holds (swap weapon, draw, the two wheels) are swallowed: PlayerInputHandler.PadBusy asks <see cref="Swallows"/>.
/// The keyboard is untouched (the call is Player › CallCompanion, Q). Read lazily, once a frame, by whoever asks first.
/// </summary>
public static class PadChord
{
    /// <summary>Seconds between the two bumpers going down for them to count as pressed together.</summary>
    public const float Window = 0.15f;

    private static int tickedFrame = -1;
    private static bool leftWas;
    private static bool rightWas;
    private static float leftDown = float.NegativeInfinity;
    private static float rightDown = float.NegativeInfinity;
    private static bool latched;
    private static bool held;
    private static int pressedFrame = -1;
    private static int releasedFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        tickedFrame = -1;
        leftWas = rightWas = false;
        leftDown = rightDown = float.NegativeInfinity;
        latched = held = false;
        pressedFrame = releasedFrame = -1;
    }

    /// <summary>The chord went down this frame.</summary>
    public static bool PressedThisFrame
    {
        get
        {
            Tick();
            return pressedFrame == Time.frameCount;
        }
    }

    /// <summary>Both bumpers still down since the chord.</summary>
    public static bool Held
    {
        get
        {
            Tick();
            return held;
        }
    }

    /// <summary>True from the chord until both bumpers are up, and on the frame they come up (a tap fires on its release).</summary>
    public static bool Swallows
    {
        get
        {
            Tick();
            return latched || releasedFrame == Time.frameCount;
        }
    }

    /// <summary>What the prompts show for the chord on a pad: the two bumpers' glyphs.</summary>
    public static string Label
    {
        get
        {
            string left = ControllerGlyphs.For("<Gamepad>/leftShoulder", InputDevices.Family) ?? "LB";
            string right = ControllerGlyphs.For("<Gamepad>/rightShoulder", InputDevices.Family) ?? "RB";
            return $"{left}+{right}";
        }
    }

    /// <summary>Reads the bumpers once this frame. Called by PlayerInputHandler every frame, so a press is timed when it happens.</summary>
    public static void Tick()
    {
        if (tickedFrame == Time.frameCount)
        {
            return;
        }

        tickedFrame = Time.frameCount;
        Gamepad pad = Gamepad.current;
        Step(pad != null && pad.leftShoulder.isPressed, pad != null && pad.rightShoulder.isPressed, Time.unscaledTime, Time.frameCount);
    }

    /// <summary>One read of the bumpers: <paramref name="left"/> and <paramref name="right"/> down at <paramref name="now"/> on frame
    /// <paramref name="frame"/>. Tick feeds it the pad; tests feed it presses.</summary>
    public static void Step(bool left, bool right, float now, int frame)
    {
        if (left && !leftWas)
        {
            leftDown = now;
        }

        if (right && !rightWas)
        {
            rightDown = now;
        }

        leftWas = left;
        rightWas = right;
        if (!latched && left && right && Together(leftDown, rightDown))
        {
            latched = true;
            held = true;
            pressedFrame = frame;
        }

        if (held && !(left && right))
        {
            held = false;
        }

        if (latched && !left && !right)
        {
            latched = false;
            releasedFrame = frame;
        }
    }

    /// <summary>As <see cref="PressedThisFrame"/> and <see cref="Swallows"/> on <paramref name="frame"/>, without reading the pad (tests).</summary>
    public static bool PressedOn(int frame) => pressedFrame == frame;

    public static bool SwallowsOn(int frame) => latched || releasedFrame == frame;

    /// <summary>Forgets every press (tests, a new play session).</summary>
    public static void Reset() => ResetStatics();

    /// <summary>Two presses close enough to be one chord. Pure, for tests.</summary>
    public static bool Together(float leftDownAt, float rightDownAt) => Mathf.Abs(leftDownAt - rightDownAt) <= Window;
}
