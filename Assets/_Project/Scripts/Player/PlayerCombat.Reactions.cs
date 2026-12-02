using UnityEngine;

/// <summary>
/// What happens to the player's swings when the fight answers: a dodge cuts a swing short, a real hit makes the player
/// flinch and lose a swing still winding up, a monster's parry throws them back, and a perfect dodge readies a counter.
/// Being hit, guarding and landing blows keep the game in Combat (PlayerCombatMode). Part of PlayerCombat, in its own
/// file.
/// </summary>
public sealed partial class PlayerCombat
{
    // Dodging is the way out of trouble, so it cuts a swing short; a swing that hadn't landed yet deals no damage. The
    // chain survives it, so dodge-cancelled combos still count if the next press is in time. Cutting a wind-up short locks
    // attacking for a moment (Cancel Lockout), so swing-dodge-swing can't fish for the dodge's invulnerability.
    private void OnDodged(Vector3 direction)
    {
        // A charging heavy dodged out of is a feint (Elden Ring), not a cancel fished for: no lockout. So is a light swing held
        // at the top of its swing while the hold decides (WaitsForHold): the same press, the same feint.
        if (activeKind != SwingKind.None && hitPending && !IsHoldingSwing && Rules.CancelLockout > 0f)
        {
            attackLockedUntil = Time.time + Rules.CancelLockout;
        }

        lastDodgeDirection = direction;
        // Out of the flinch's tail (CanDodge let it through): the dodge ends it.
        if (IsFlinching && flinchCuttable)
        {
            flinchUntil = Time.time;
        }

        EndSwing();
        queuedKind = SwingKind.None;
        pressTime = -1f;
    }

    // The player is no super soldier: a real hit (not blocked) staggers them for a moment, and a swing still winding up
    // is lost. Trading blows loses; read the telegraph, guard or get out of the way.
    private void OnHurt(DamageInfo damage, DamageResult result)
    {
        // Being attacked is a fight, whether or not the player hits back.
        if (!damage.IsOverTime && damage.Source != null)
        {
            EnterCombat();
        }

        if (result.Blocked || result.Killed || damage.IsOverTime || health == null)
        {
            return;
        }

        // A heavy hit buys a moment to answer before the next lands (anti-overwhelm, 2026-11-14).
        if (result.Damage >= health.MaxHealth * Rules.HeavyHitShare && Rules.HeavyHitInvulnerable > 0f)
        {
            heavyHitSafeUntil = Time.time + Rules.HeavyHitInvulnerable;
            if (!heavyHitSafe)
            {
                heavyHitSafe = true;
                health.AddInvulnerability(this);
            }
        }

        // Inside the grace after a flinch the hit still hurts, but doesn't stagger again.
        // Heavy armour holds its ground: the heavier the kit past a quickstep's, the bigger a blow must be to stagger (Footing).
        if (result.Damage < health.MaxHealth * Rules.FlinchShareAt(Footing) || IsPushingThrough || Time.time < flinchGraceUntil)
        {
            return;
        }

        // A warded blow (Unyielding, a great enchantment) hurts but doesn't stagger: the ward is spent on it.
        if (FlinchWarded)
        {
            FlinchWarded = false;
            return;
        }

        bool lostSwing = activeKind != SwingKind.None && (hitPending || Floors(result));
        if (lostSwing)
        {
            EndSwing();
        }

        // A huge blow floors the player: down for longer, untouchable meanwhile, so it isn't followed by a free combo.
        bool floored = Floors(result);
        float seconds = floored ? Rules.KnockdownSeconds : Rules.FlinchSeconds;
        queuedKind = SwingKind.None;
        pressTime = -1f;
        flinchUntil = Time.time + seconds;
        flinchGraceUntil = flinchUntil + Rules.FlinchGrace;
        StartFlinch(cuttable: !floored);
        movement.SetSpeedScale(Flinch, floored ? 0f : 0.25f);
        if (floored)
        {
            heavyHitSafeUntil = Mathf.Max(heavyHitSafeUntil, flinchUntil);
            if (!heavyHitSafe)
            {
                heavyHitSafe = true;
                health.AddInvulnerability(this);
            }

            KnockedDown?.Invoke(seconds);
        }

        Flinched?.Invoke(seconds, lostSwing);
    }

    private bool Floors(DamageResult result) => Rules.KnockdownShare < 1f && result.Damage >= health.MaxHealth * Rules.KnockdownShareAt(Footing);

    /// <summary>How firmly the worn armour plants the player, 0 (a light kit) to 1 (a heavy one): CombatTechniqueSettings.Footing.</summary>
    public float Footing
    {
        get
        {
            if (footingEquipment == null)
            {
                footingEquipment = GetComponent<PlayerEquipment>();
            }

            PlayerMovementSettings settings = movement != null ? movement.Settings : null;
            return footingEquipment == null || settings == null ? 0f
                : CombatTechniqueSettings.Footing(ArmourLoad(footingEquipment), settings.LightLoad - GearSlots.BowAndJewelleryAllowance, settings.HeavyLoad);
        }
    }

    private PlayerEquipment footingEquipment;

    /// <summary>The weight of the worn armour alone (head, body, hands, waist, feet): what plants the player, not a heavy shield or
    /// a greatsword carried with a light kit (review 2026-12-02).</summary>
    public static float ArmourLoad(PlayerEquipment equipment)
    {
        float load = 0f;
        foreach (GearSlot slot in KitSlots)
        {
            ItemStack stack = equipment.Gear.Get(slot);
            if (!stack.IsEmpty)
            {
                load += stack.Item.Weight;
            }
        }

        return load;
    }

    private static readonly GearSlot[] KitSlots = { GearSlot.Head, GearSlot.Chest, GearSlot.Hands, GearSlot.Waist, GearSlot.Feet };

    /// <summary>Raised when a huge blow floors the player, with how long they are down.</summary>
    public event System.Action<float> KnockedDown;

    /// <summary>Loses their footing for a moment (a troll's stomp shaking the ground under them, GroundImpacts): a flinch
    /// that breaks off a swing still winding up.</summary>
    public void Stumble(float seconds)
    {
        if (seconds <= 0f || IsFlinching || Time.time < flinchGraceUntil)
        {
            return;
        }

        bool lostSwing = activeKind != SwingKind.None && hitPending;
        if (lostSwing)
        {
            EndSwing();
        }

        queuedKind = SwingKind.None;
        pressTime = -1f;
        flinchUntil = Time.time + seconds;
        flinchGraceUntil = flinchUntil + Rules.FlinchGrace;
        StartFlinch(cuttable: true);
        movement.SetSpeedScale(Flinch, 0.25f);
        Flinched?.Invoke(seconds, lostSwing);
    }

    // A flinch nothing can answer was the pack's free blow (Docs/CombatFeelReview_2026-11-19.md §5): a second wolf's bite landed inside
    // the 0.45 s when neither dodge nor guard works. No new strike at the player starts until it is over (and Flinch Turn Grace after),
    // and a dodge may cut a plain flinch short from Flinch Dodge After into it (not a knockdown, nor a parry thrown back: Rebuff).
    private float flinchStartedAt = float.NegativeInfinity;
    private bool flinchCuttable;

    private void StartFlinch(bool cuttable)
    {
        flinchStartedAt = Time.time;
        flinchCuttable = cuttable;
        MonsterAI.HoldTurns(flinchUntil + Rules.FlinchTurnGrace);
    }

    /// <summary>True in a flinch's tail that a dodge may cut short.</summary>
    private bool InCuttableFlinchTail => IsFlinching && flinchCuttable && Time.time >= flinchStartedAt + Rules.FlinchDodgeAfter;

    /// <summary>Thrown back by a monster's parry of the blow that just landed. The swing has already been spent, so it plays out.</summary>
    public void Rebuff(float seconds)
    {
        queuedKind = SwingKind.None;
        pressTime = -1f;
        flinchUntil = Time.time + seconds;
        flinchCuttable = false;
        movement.SetSpeedScale(Flinch, 0.25f);
        Flinched?.Invoke(seconds, false);
    }

    private void OnGuarded(DamageInfo damage, GuardOutcome outcome) => EnterCombat();

    // A hit evaded during the dodge's invulnerability is a perfect dodge: it readies a counter.
    private void OnEvaded(DamageInfo damage)
    {
        if (damage.Source != null)
        {
            EnterCombat();
        }

        if (dodge != null && dodge.IsDodging && damage.Source != null)
        {
            GrantCounter();
            PerfectDodge?.Invoke(damage);
        }
    }

    private void OnDamageDealt(IDamageable target, DamageInfo damage, DamageResult result) => mode.NoteActivity();

    /// <summary>Enters (or stays in) GameState.Combat as if attacking, e.g. while drawing a bow.</summary>
    public void KeepInCombat() => EnterCombat();

    private void EnterCombat() => mode.Enter();

    /// <summary>The fight is won: the game leaves Combat now (CombatFeedback, the last foe near felled).</summary>
    public void EndFight() => mode?.EndNow();
}
