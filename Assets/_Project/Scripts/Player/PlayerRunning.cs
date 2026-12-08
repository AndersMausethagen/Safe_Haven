using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Running on foot: hold the run key (Shift, the same key that gallops a horse), click the move stick while it is pushed (a pad: the
/// click below that push still sneaks), or hold Dodge on from a dodge. A run is a third faster, costs stamina every second, turns the
/// body the way it runs even with a weapon drawn, carries the footsteps further and leads the view a little ahead. Run dry, the player is
/// winded until the bar is back to a share (RunningGait), and hears it. Valheim, Enshrouded and Dragonwilds price speed in stamina the same
/// way; here it is also priced in noise, so a raid's run for the exit is a choice, not a default. A swing out of a run is a rush
/// (CombatTechniqueSettings › Rush).
/// <para>
/// Where it belongs: on the PlayerArmature next to PlayerMovement, which it drives through a speed scale and
/// <see cref="PlayerMovement.IsRunning"/>. Numbers: PlayerMovementSettings › Running, PlayerStaminaSettings › Run Cost Per Second,
/// PlayerCameraSettings › Run Lead. Nothing is saved.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerMovement))]
public sealed class PlayerRunning : MonoBehaviour
{
    // The share of the speed it means to go that the body must actually cover for a run to cost stamina and be heard: pressed against a
    // wall, it isn't running. Of the speed meant, not of Move Speed: slows stacked under the hold rule (heavy gear, a full bag) still pay.
    private const float CoveringShare = 0.8f;
    // The least time between two "too tired" sounds (going winded, a run asked for while winded).
    private const float TiredSoundSeconds = 0.6f;

    private readonly RunningGait gait = new RunningGait();
    private PlayerMovement movement;
    private PlayerStateMachine state;
    private PlayerStamina stamina;
    private PlayerCombat combat;
    private PlayerGuard guard;
    private PlayerArchery archery;
    private PlayerSkills skills;
    private PlayerStealth stealth;
    private Damageable health;
    private float dodgePressedAt = float.NegativeInfinity;
    // Toggle Run (Options › Gameplay) on the keyboard, and a pad's stick click: on until another press, a stop or running dry.
    private bool toggled;
    private bool padToggled;
    private bool padClicked;
    private bool wasPushed;
    private bool leading;
    private bool covering;
    private float tiredSoundAt = float.NegativeInfinity;

    /// <summary>True while running: asked for, free to, with stamina, and covering the ground.</summary>
    public bool IsRunning => gait.Running && covering;

    /// <summary>True from running dry until the stamina bar is back to Run Again From.</summary>
    public bool IsWinded => gait.Winded;

    /// <summary>A run asked for by code rather than a key (a scene hurrying the player along, a Play-mode probe): it still needs the
    /// move pushed, a free body and stamina, as a held key does.</summary>
    public bool Asked { get; set; }

    /// <summary>
    /// A pad's stick click with the stick pushed past Run From Push (PlayerInputHandler, which sneaks on a lighter push): starts a run,
    /// or ends the one going, as Valheim's and Enshrouded's pads do. True when it was taken as a run's click.
    /// </summary>
    public bool PadClick()
    {
        PlayerMovementSettings settings = movement.Settings;
        if (settings == null || movement.InputMagnitude < settings.RunFromPush || Blocked())
        {
            return false;
        }

        // Taken only to end the run going or to start one that can start: otherwise the click is a sneak's, not lost (winded, mid-swing).
        bool canStart = !gait.Winded && stamina != null && !stamina.IsEmpty && FreeToRun(settings);
        if (!padToggled && !canStart)
        {
            return false;
        }

        padClicked = true;
        return true;
    }

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        state = GetComponent<PlayerStateMachine>();
        stamina = GetComponent<PlayerStamina>();
        combat = GetComponent<PlayerCombat>();
        guard = GetComponent<PlayerGuard>();
        archery = GetComponent<PlayerArchery>();
        skills = GetComponent<PlayerSkills>();
        stealth = GetComponent<PlayerStealth>();
        health = GetComponent<Damageable>();
    }

    private void OnDisable() => Halt();

    private void Update()
    {
        PlayerMovementSettings settings = movement.Settings;
        if (settings == null || stamina == null)
        {
            return;
        }

        // In the saddle, building or in a window the run key means something else (a canter, a fine turn, a split stack): nothing is
        // read, and a toggled run is put off, so a canter's taps or a split never leave the player running on foot.
        if (Blocked())
        {
            toggled = padToggled = padClicked = false;
            wasPushed = false;
            Apply(settings, gait.Tick(false, false, stamina.Fraction, settings.RunAgainFrom));
            return;
        }

        bool pushed = movement.InputMagnitude >= settings.RunFromPush;
        bool asked = RunKey(settings, pushed, out bool pressed) | Pad(pushed) | DodgeHeld(settings);
        bool wasWinded = gait.Winded;
        bool running = gait.Tick(Asked || asked, FreeToRun(settings), stamina.Fraction, settings.RunAgainFrom);
        wasPushed = pushed;

        // Too tired: heard as the run gives out, and when one is asked for while winded (a refused dodge's sound), so the key isn't simply dead.
        if ((gait.Winded && !wasWinded) || (gait.Winded && (pressed || padClicked)))
        {
            Tired();
        }

        padClicked = false;
        Apply(settings, running);
    }

    private void Apply(PlayerMovementSettings settings, bool running)
    {
        // A run held against a wall or a body costs nothing and isn't heard: only one covering the ground does.
        covering = running && movement.HorizontalSpeed > 0.1f && movement.MovedSpeed >= movement.HorizontalSpeed * CoveringShare;
        if (running)
        {
            // Running stands the player up out of a sneak, as Valheim's sprint does: one can't be both.
            if (stealth != null && stealth.IsSneaking)
            {
                stealth.SetSneaking(false);
            }

            if (covering)
            {
                stamina.Drain(stamina.RunCostPerSecond * stamina.CostScale * Time.deltaTime);
            }
        }

        movement.IsRunning = running;
        movement.SetSpeedScale(this, running ? settings.RunSpeed : 1f);
        Lead(running);
    }

    // What the run key and its other uses can't share: the saddle, the oars, a seat, building, a window (but a body's loot window, which
    // stays open in a fight).
    private bool Blocked() =>
        (state != null && (state.IsAboard || state.IsSwimming)) || movement.IsSeated || BuildPlacer.IsBusy
        || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen && !UIStateManager.Current.OnlyOpen(UIWindowId.Loot));

    // Shift on a keyboard, held, or pressed on and off with Toggle Run. A pad's own binding of the action is the stick click that sneaks
    // on foot, so it doesn't count here (the click is PadClick's); a pad control rebound onto it (a bumper, R3) does.
    private bool RunKey(PlayerMovementSettings settings, bool pushed, out bool pressed)
    {
        pressed = false;
        InputAction run = GameInput.Run;
        if (run == null)
        {
            return false;
        }

        bool counts = !IsSneakClick(run.activeControl);
        pressed = counts && run.WasPressedThisFrame();
        if (!GameOptions.ToggleRun.On)
        {
            toggled = false;
            return counts && run.IsPressed();
        }

        toggled = RunningGait.Toggled(toggled, pressed, pushed, wasPushed, gait.Winded);
        return toggled;
    }

    private static bool IsSneakClick(InputControl control)
    {
        InputAction sneak = GameInput.Sneak;
        if (control == null || sneak == null || !(control.device is Gamepad))
        {
            return false;
        }

        foreach (InputControl sneaking in sneak.controls)
        {
            if (sneaking == control)
            {
                return true;
            }
        }

        return false;
    }

    // The stick's click: on until clicked again, the stick let go or the bar run dry.
    private bool Pad(bool pushed)
    {
        padToggled = RunningGait.Toggled(padToggled, padClicked, pushed, wasPushed, gait.Winded);
        return padToggled;
    }

    // Dodge held past the dodge itself (a pad's A, the keyboard's Space): the dodge went on the press, the run follows from it.
    private bool DodgeHeld(PlayerMovementSettings settings)
    {
        InputAction dodge = GameInput.Dodge;
        if (dodge == null)
        {
            return false;
        }

        if (dodge.WasPressedThisFrame())
        {
            dodgePressedAt = Time.time;
        }

        return RunningGait.DodgeHeld(dodge.IsPressed(), Time.time - dodgePressedAt, settings.DodgeHeldToRun);
    }

    private bool FreeToRun(PlayerMovementSettings settings)
    {
        if (health != null && !health.IsAlive)
        {
            return false;
        }

        if (movement.IsFloating || movement.IsDashing || movement.FacingLocked || movement.InputMagnitude < settings.RunFromPush)
        {
            return false;
        }

        // Whatever else holds the player back (a flinch or a knockdown, a stun, a skill held still, eating, fishing, a burden in the
        // hands) holds the run too, without a list of them to keep up (the review of 2026-12-08: a floored player ran on the spot).
        // A sneak's own slowness doesn't count: a run stands the player up out of it (Apply).
        if (movement.SlowestScale(this, stealth) <= settings.RunHeldBelow)
        {
            return false;
        }

        if (state != null && state.CurrentState != PlayerState.Free)
        {
            return false;
        }

        return !(combat != null && (combat.IsAttacking || combat.IsFlinching))
            && !(guard != null && (guard.IsGuarding || guard.IsStunned))
            && !(archery != null && (archery.IsAiming || archery.IsDrawing))
            && !(skills != null && skills.IsChanneling);
    }

    private void Tired()
    {
        if (Time.time - tiredSoundAt < TiredSoundSeconds)
        {
            return;
        }

        tiredSoundAt = Time.time;
        AudioManager.Play(AudioManager.Sounds != null ? AudioManager.Sounds.OutOfStamina : null, transform.position);
    }

    // A little more of the way ahead in sight while running, eased in and out by the camera.
    private void Lead(bool running)
    {
        PlayerCameraController view = PlayerCameraController.Current;
        if (view == null)
        {
            return;
        }

        Vector3 ahead = movement.HorizontalVelocity;
        ahead.y = 0f;
        bool lead = running && view.Settings != null && view.Settings.RunLead > 0f && ahead.sqrMagnitude > 1f;
        if (lead)
        {
            view.SetLead(this, ahead.normalized * view.Settings.RunLead);
            leading = true;
        }
        else if (leading)
        {
            view.SetLead(this, Vector3.zero);
            leading = false;
        }
    }

    private void Halt()
    {
        gait.Stop();
        Asked = false;
        toggled = padToggled = padClicked = false;
        covering = false;
        if (movement != null)
        {
            movement.IsRunning = false;
            movement.SetSpeedScale(this, 1f);
        }

        if (leading && PlayerCameraController.Current != null)
        {
            PlayerCameraController.Current.SetLead(this, Vector3.zero);
        }

        leading = false;
    }
}
