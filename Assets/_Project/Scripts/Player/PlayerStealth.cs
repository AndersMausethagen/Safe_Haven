using UnityEngine;

/// <summary>
/// How noticeable the player is to the eye: sneaking (hold Left Ctrl / left bumper) slows them down and makes them harder
/// to see; standing still helps a little; fighting makes them stand out. The sounds they make are PlayerNoise's. Numbers
/// are in PerceptionSettings (Systems Editor › World › Senses & Stealth).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerMovement))]
public sealed class PlayerStealth : MonoBehaviour
{
    private PlayerMovement movement;
    private PlayerDodge dodge;
    private PlayerStateMachine state;
    private Damageable health;
    private Combatant combatant;
    private bool sneakRequested;
    private float fightingUntil = -1f;
    private float veiledUntil = -1f;

    /// <summary>
    /// Hides the player for <paramref name="seconds"/> whatever they do: seen at a sliver of their sneaking visibility, so creatures
    /// lose sight of them and an ambush is possible again (Mistcloaked, a great enchantment).
    /// </summary>
    public void Veil(float seconds) => veiledUntil = Mathf.Max(veiledUntil, Time.time + seconds);

    /// <summary>True while a veil (Veil) hides the player.</summary>
    public bool IsVeiled => Time.time < veiledUntil;

    // Mistborn and Vanish (Sneaking): wrapped in mist, unseen by every eye but the keenest.
    private float cloakedAt = float.NegativeInfinity;
    private float cloakedUntil = float.NegativeInfinity;
    private float cloakKeenAfter;
    private int cloakBrokenFrame = -1;
    private bool cloakShown;

    /// <summary>
    /// Wraps the player in mist for <paramref name="seconds"/> (Sneaking's Mistborn, Vanish): no creature sees them, an elite or a boss
    /// only after <paramref name="keenAfter"/> seconds; those hunting them lose them and search where they were last seen. The first
    /// blow they land ends it, and counts as an ambush.
    /// </summary>
    public void Cloak(float seconds, float keenAfter)
    {
        if (seconds <= 0f)
        {
            return;
        }

        bool was = IsCloaked;
        // A new mist (Mistborn over Vanish's) starts the keen eyes' moment again.
        if (!was || Time.time + seconds > cloakedUntil)
        {
            cloakedAt = Time.time;
        }

        cloakedUntil = Mathf.Max(cloakedUntil, Time.time + seconds);
        cloakKeenAfter = keenAfter;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster != null)
            {
                monster.LoseSightOf(transform);
            }
        }

        if (!was)
        {
            cloakShown = true;
            CloakChanged?.Invoke(true);
        }
    }

    /// <summary>Ends the mist about the player at once (a blow landed).</summary>
    public void EndCloak()
    {
        if (!IsCloaked)
        {
            return;
        }

        cloakedUntil = float.NegativeInfinity;
        cloakBrokenFrame = Time.frameCount;
        ShowCloakEnded();
    }

    /// <summary>True while the mist of Mistborn or Vanish wraps the player.</summary>
    public bool IsCloaked => Time.time < cloakedUntil;

    /// <summary>Seconds of mist left.</summary>
    public float CloakLeft => Mathf.Max(0f, cloakedUntil - Time.time);

    /// <summary>How long the mist under way lasts in all, from when it wrapped the player (MistVeil's ring).</summary>
    public float CloakLength => IsCloaked ? Mathf.Max(0f, cloakedUntil - cloakedAt) : 0f;

    /// <summary>
    /// Whether the mist hides the player from a creature: every one, and an elite's or a boss's (<paramref name="keenEyed"/>) eye for
    /// its first seconds. Still true in the frame a blow broke it, so the blow that ends it is judged as struck from it.
    /// </summary>
    public bool HidesFrom(bool keenEyed) =>
        (IsCloaked || cloakBrokenFrame == Time.frameCount) && !(keenEyed && Time.time - cloakedAt >= cloakKeenAfter);

    /// <summary>Raised when the mist wraps the player (true) and when it lifts or a blow breaks it (false).</summary>
    public event System.Action<bool> CloakChanged;

    private void ShowCloakEnded()
    {
        if (cloakShown)
        {
            cloakShown = false;
            CloakChanged?.Invoke(false);
        }
    }

    private void Update()
    {
        if (cloakShown && !IsCloaked)
        {
            ShowCloakEnded();
        }
    }

    /// <summary>
    /// What a creature's eye makes of <paramref name="target"/> (1 = plainly): the player's or a friend's stealth, nothing at all while the
    /// mist hides them from it (<paramref name="keenEyed"/>: an elite's or a boss's eye, which sees through after a moment).
    /// </summary>
    public static float SeenBy(Transform target, bool keenEyed)
    {
        // Co-op: a friend's body carries their own game's stealth, and their mist (a visibility of nothing).
        if (target.TryGetComponent(out FriendHitbox friend))
        {
            if (friend.IsCloaked)
            {
                return keenEyed && Time.time - friend.CloakedSince >= TechniqueSettings.Current.KeenEyesAfter
                    ? PerceptionSettings.Current.SneakingVisibility : 0f;
            }

            return friend.Visibility;
        }

        Player player = Player.Current;
        if (player != null && player.Stealth != null && target.IsChildOf(player.transform))
        {
            PlayerStealth stealth = player.Stealth;
            if (stealth.IsCloaked)
            {
                return stealth.HidesFrom(keenEyed) ? 0f : stealth.UncloakedVisibility;
            }

            return stealth.Visibility;
        }

        return 1f;
    }

    /// <summary>Whether the mist hides <paramref name="target"/> (the player, a friend) from a creature's eye right now. Asked by every
    /// hunting creature often (MonsterSenses.CanSee): the cheap checks come first.</summary>
    public static bool HiddenFrom(Transform target, bool keenEyed)
    {
        if (target == null)
        {
            return false;
        }

        if (target.TryGetComponent(out FriendHitbox friend))
        {
            return friend.IsCloaked && !(keenEyed && Time.time - friend.CloakedSince >= TechniqueSettings.Current.KeenEyesAfter);
        }

        Player player = Player.Current;
        return player != null && player.Stealth != null && player.Stealth.HidesFrom(keenEyed) && target.IsChildOf(player.transform);
    }

    /// <summary>
    /// A blow by <paramref name="striker"/>, the local player wrapped in mist (or breaking out of it with this blow), unseen by a creature
    /// with these eyes: an ambush whatever it knew before (Mistborn: "the first hit counts as an ambush"). Only their own blow: never a
    /// companion's beside them, nor a friend's the host applies.
    /// </summary>
    public static bool StrikesUnseen(Combatant striker, bool keenEyed)
    {
        Player player = Player.Current;
        return striker != null && player != null && player.Stealth != null && striker == player.Combatant
            && player.Stealth.HidesFrom(keenEyed);
    }

    /// <summary>True while the player sneaks (held, and not dodging). Never in the saddle: the stick click that gallops a horse is the
    /// sneak's on a controller, and a galloping rider was seen as one sneaking, near-invisible.</summary>
    public bool IsSneaking => sneakRequested && (dodge == null || !dodge.IsDodging) && (movement == null || !movement.IsDashing) && (state == null || !state.IsAboard);

    private float cover = 1f;
    private float coverReadAt = -1f;

    /// <summary>How deep in cover the player stands (Concealment), as a visibility share: read a few times a second, as senses scan.</summary>
    public float Cover
    {
        get
        {
            if (Time.time >= coverReadAt)
            {
                coverReadAt = Time.time + 0.2f;
                cover = Concealment.ScaleAt(transform.position);
            }

            return cover;
        }
    }

    /// <summary>True while fighting, or shortly after a hit landed or was taken.</summary>
    public bool IsFighting => Time.time < fightingUntil;

    /// <summary>How visible the player is right now (1 = plainly; nothing at all in Mistborn's mist). Monsters see further and faster the
    /// higher it is.</summary>
    public float Visibility => IsCloaked ? 0f : UncloakedVisibility;

    /// <summary>
    /// What the summed Sneak Noise or Sneak Visibility stat (-0.2: 20% less) does, as a multiplier. Up to half off it is the plain sum,
    /// as before. Past that each more source still helps, but less (a curve that meets the line at -0.5 with the same slope), so the
    /// skill, a leather set, a jerky and two inscriptions together don't hit the floor and make each other pointless
    /// (Docs/FabricLeatherEconomy_2026-12-02.md). A penalty (above 0) stays the plain sum. Pure.
    /// </summary>
    public static float SneakScale(float stat)
    {
        float scale = stat >= -0.5f ? 1f + stat : 0.5f / (1f - 2f * (stat + 0.5f));
        return Mathf.Max(0.1f, scale);
    }

    /// <summary>How visible the player would be without the mist: what an elite's eye sees once it has seen through it.</summary>
    public float UncloakedVisibility
    {
        get
        {
            PerceptionSettings rules = PerceptionSettings.Current;
            if (IsVeiled)
            {
                return rules.SneakingVisibility * 0.15f;
            }

            if (IsFighting)
            {
                return rules.FightingVisibility;
            }

            if (IsSneaking)
            {
                // The Sneaking skill: a beginner crouches badly, a master hardly shows.
                float skill = combatant != null ? SneakScale(combatant.Stats.Get(StatType.SneakVisibility)) : 1f;
                return rules.SneakingVisibility * skill * Cover;
            }

            return movement.IsMoving ? rules.MovingVisibility : rules.StillVisibility;
        }
    }

    /// <summary>Raised when sneaking starts or stops.</summary>
    public event System.Action<bool> SneakChanged;

    private void Awake()
    {
        // Reading stealth from above (the local player's own: it checks it is theirs).
        if (!TryGetComponent(out StealthReadout _))
        {
            gameObject.AddComponent<StealthReadout>();
        }

        if (!TryGetComponent(out CastAimLine _) && TryGetComponent(out PlayerCombat _))
        {
            gameObject.AddComponent<CastAimLine>();
        }

        // Sneaking's techniques (Mistborn's mist, ambush rewards, Shadowrun, Vanish): the local player's own.
        if (!TryGetComponent(out PlayerSneakTechniques _) && TryGetComponent(out PlayerCombat _))
        {
            gameObject.AddComponent<PlayerSneakTechniques>();
        }

        movement = GetComponent<PlayerMovement>();
        dodge = GetComponent<PlayerDodge>();
        state = GetComponent<PlayerStateMachine>();
        health = GetComponent<Damageable>();
        combatant = GetComponent<Combatant>();
    }

    private void OnEnable()
    {
        Damageable.AnyDamaged += OnAnyDamaged;
    }

    private void OnDisable()
    {
        Damageable.AnyDamaged -= OnAnyDamaged;
        SetSneaking(false);
    }

    /// <summary>Starts or stops sneaking (the input holds it).</summary>
    public void SetSneaking(bool sneaking)
    {
        if (sneakRequested == sneaking)
        {
            return;
        }

        sneakRequested = sneaking;
        if (movement != null)
        {
            movement.SetSpeedScale(this, sneaking ? Mathf.Min(1f, PerceptionSettings.Current.SneakSpeedScale) : 1f);
        }

        SneakChanged?.Invoke(sneaking);
    }

    // Hits the player lands or takes make them stand out for a while.
    private void OnAnyDamaged(Damageable victim, DamageInfo damage, DamageResult result)
    {
        // Co-op: a copy of the host's creature dying at the host's word comes in this player's name (CreaturePuppets: Finish) but is no
        // blow of theirs: it neither breaks a fresh mist nor shows them fighting.
        if (result.Killed && victim != null && victim != health && victim.TryGetComponent(out MonsterAI copy) && copy.IsRemote)
        {
            return;
        }

        if (victim == health || (combatant != null && damage.Source == combatant))
        {
            // The first blow the player lands breaks Mistborn's mist (it is judged as struck from it: HidesFrom, this frame).
            if (victim != health && !damage.IsOverTime)
            {
                EndCloak();
            }

            // A clean kill from the shadows can leave the player hidden (Perception Settings › Ambush Kill Fighting).
            PlayerNoise sounds = GetComponent<PlayerNoise>();
            if (!PerceptionSettings.Current.AmbushKillFighting && sounds != null && sounds.IsAmbushKill(victim, damage, result))
            {
                return;
            }

            fightingUntil = Time.time + PerceptionSettings.Current.FightingSeconds;
        }
    }
}
