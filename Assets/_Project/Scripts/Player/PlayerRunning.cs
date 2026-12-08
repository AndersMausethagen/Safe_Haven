using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Running on foot: hold the run key (Shift, the same key that gallops a horse) or hold Dodge on from a dodge (a pad's A or
/// Cross: its stick click is Sneak). A run is a third faster, costs stamina every second, turns the body the way it runs even with a
/// weapon drawn, carries the footsteps further and leads the view a little ahead. Run dry, the player is winded until the bar is
/// back to a share (RunningGait). Valheim, Enshrouded and Dragonwilds price speed in stamina the same way; here it is also priced in
/// noise, so a raid's run for the exit is a choice, not a default. A swing out of a run is a rush (CombatTechniqueSettings › Rush).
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
    // Toggle Run (Options › Gameplay): on from a press of the run key until another, a stop or running dry.
    private bool toggled;
    private bool wasPushed;
    private bool leading;

    /// <summary>True while running.</summary>
    public bool IsRunning => gait.Running;

    /// <summary>True from running dry until the stamina bar is back to Run Again From.</summary>
    public bool IsWinded => gait.Winded;

    /// <summary>A run asked for by code rather than a key (a scene hurrying the player along, a Play-mode probe): it still needs the
    /// move pushed, a free body and stamina, as a held key does.</summary>
    public bool Asked { get; set; }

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

        bool wants = Asked || RunKey(settings) || DodgeHeld(settings);
        bool running = gait.Tick(wants, FreeToRun(settings), stamina.Fraction, settings.RunAgainFrom);
        if (running)
        {
            // Running stands the player up out of a sneak, as Valheim's sprint does: one can't be both.
            if (stealth != null && stealth.IsSneaking)
            {
                stealth.SetSneaking(false);
            }

            stamina.Drain(stamina.RunCostPerSecond * stamina.CostScale * Time.deltaTime);
        }

        movement.IsRunning = running;
        movement.SetSpeedScale(this, running ? settings.RunSpeed : 1f);
        Lead(running);
    }

    // Shift on a keyboard, held, or pressed on and off with Toggle Run. On a pad the same action is the stick click, which on foot is
    // Sneak, so only the keyboard's counts here (a pad holds Dodge).
    private bool RunKey(PlayerMovementSettings settings)
    {
        InputAction run = GameInput.Run;
        if (run == null)
        {
            return false;
        }

        bool keyboard = !(run.activeControl?.device is Gamepad);
        if (!GameOptions.ToggleRun.On)
        {
            toggled = false;
            return keyboard && run.IsPressed();
        }

        bool pushed = movement.InputMagnitude >= settings.RunFromPush;
        toggled = RunningGait.Toggled(toggled, keyboard && run.WasPressedThisFrame(), pushed, wasPushed, gait.Winded);
        wasPushed = pushed;
        return toggled;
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

        // A pad's A in a window clicks (PadCursor): never a run.
        bool pressed = dodge.IsPressed() && !(PadCursor.IsActive && dodge.activeControl?.device is Gamepad);
        return RunningGait.DodgeHeld(pressed, Time.time - dodgePressedAt, settings.DodgeHeldToRun);
    }

    private bool FreeToRun(PlayerMovementSettings settings)
    {
        if (health != null && !health.IsAlive)
        {
            return false;
        }

        if (movement.IsSeated || movement.IsFloating || movement.IsDashing || movement.FacingLocked
            || movement.InputMagnitude < settings.RunFromPush)
        {
            return false;
        }

        if (state != null && (state.CurrentState != PlayerState.Free || state.IsSwimming || state.IsAboard))
        {
            return false;
        }

        return !(combat != null && combat.IsAttacking)
            && !(guard != null && guard.IsGuarding)
            && !(archery != null && (archery.IsAiming || archery.IsDrawing))
            && !(skills != null && skills.IsChanneling);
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
        toggled = false;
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
