using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Creatures answering back (Docs/EnemyCombatResearch.md, phase C): felled when a weighty blow catches them reeling (or a charged or
/// crushing one breaks their poise); a shield that breaks under a stagger and splinters after two; the armed dead raising their weapon
/// against a flurry of light blows and answering a third into it; turning when badly hurt (fury, desperation, a cry as the cowardly run);
/// the nimble stepping aside from a bow held past its perfect release; and what elite affixes add (Unyielding, Watchful, Relentless).
/// A boss that topples (Monster Definition › Topple Seconds; Docs/HeartrootBossReview_2026-11-17.md C2) goes down whenever its poise breaks,
/// its poise growing for the next, and its first backstab while down strikes its heart (<see cref="HeartStrike"/>).
/// Part of MonsterAI, in its own file.
/// </summary>
public sealed partial class MonsterAI
{
    // Its weapon guard covers this much of the front, and comes up again at the soonest this long after it went down.
    private const float WeaponGuardArc = 140f;
    private const float WeaponGuardCooldown = 4f;
    // The third light blow into a raised guard draws a quick answer.
    private const int BlowsIntoGuardToAnswer = 3;
    // A felling blow (charged, or this share of its poise in one) floors an ordinary creature.
    private const float FellingPoiseShare = 0.75f;
    // Seconds a guard broken by a heavy blow or an art leaves it reeling back.
    private const float GuardBrokenRecoil = 0.5f;
    private static readonly Color AngryEyes = new Color(1.9f, 0.55f, 0.15f, 1f);

    private bool felling;
    private int guardBreaks;
    private bool shieldBroken;
    private readonly Queue<float> lightBlows = new Queue<float>();
    private float weaponGuardUntil = float.NegativeInfinity;
    private float nextWeaponGuardAt;
    private int blowsIntoGuard;
    private bool guardAnswerDue;
    private bool remoteGuarding;
    private bool hurtTurned;
    private bool criedFleeing;
    private GameObject furyBreath;
    private float nextArrowDodgeAt;
    private bool rolledForThisDraw;
    private float markedUntil = float.NegativeInfinity;
    private bool remoteMarked;
    private GameObject markRing;

    /// <summary>Marked by a perfect release from a bow with Hunter's Mark: it takes more poise from every blow until it fades.</summary>
    public bool IsMarked => CurrentState != State.Dead && (IsRemote ? remoteMarked : Time.time < markedUntil);

    // Poise a blow does while marked, as a multiplier.
    private float MarkScale => IsMarked ? CombatTechniqueSettings.Current.HuntersMarkPoise : 1f;

    // A marking blow (HitTechnique.Marking) landed: marked anew for Hunter's Mark Seconds. The host's game marks for everyone.
    private void NoteMark(in DamageInfo damage)
    {
        if (!IsRemote && (damage.Technique & HitTechnique.Marking) != 0 && CurrentState != State.Dead)
        {
            markedUntil = Time.time + CombatTechniqueSettings.Current.HuntersMarkSeconds;
        }
    }

    // The mark's thin ring at its feet while it holds.
    private void UpdateMarkRing()
    {
        bool marked = IsMarked;
        if (marked && markRing == null)
        {
            CombatFeelSettings feel = CombatFeelSettings.Current;
            Material material = GroundMarks.MaterialFor(feel);
            if (material == null)
            {
                return;
            }

            markRing = new GameObject("Hunter's Mark");
            markRing.transform.SetParent(transform, false);
            markRing.transform.localPosition = Vector3.up * 0.08f;
            float radius = TryGetComponent(out UnityEngine.AI.NavMeshAgent agent) ? agent.radius + 0.25f : 0.8f;
            // Its radius across and 1 up whatever the creature's own scale (a projected mark reaches up and down in metres).
            Vector3 scale = transform.lossyScale;
            markRing.transform.localScale = new Vector3(radius / Mathf.Max(0.1f, scale.x), 1f / Mathf.Max(0.1f, scale.y), radius / Mathf.Max(0.1f, scale.z));
            markRing.AddComponent<MeshFilter>().sharedMesh = GroundMarks.BandFor(feel, 360f, 0.08f);
            var renderer = markRing.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            GroundMarks.Shape(block, 360f, 0.92f, 0f, GroundMarks.Pattern.Solid, 0f);
            GroundMarks.Ground(block, transform.position);
            block.SetColor("_BaseColor", CombatFeelSettings.Current.HuntersMarkColor);
            block.SetColor("_Color", CombatFeelSettings.Current.HuntersMarkColor);
            renderer.SetPropertyBlock(block);
        }
        else if (!marked && markRing != null)
        {
            Destroy(markRing);
            markRing = null;
        }
    }

    /// <summary>
    /// Raised as a blow (or a parry, a backstab, a shove) rocks the body: the way it travelled and how hard, as MonsterPose takes it
    /// (1 is a strong blow). The animation driver bends a humanoid's upper body with it (HitJolt).
    /// </summary>
    public event System.Action<Vector3, float> BodyRocked;

    // The whole body tips away (MonsterPose) and the driver bends the spine with it.
    private void RockBody(Vector3 worldDirection, float strength)
    {
        pose?.Hit(worldDirection, strength, Time.time);
        BodyRocked?.Invoke(worldDirection, strength);
    }

    /// <summary>Raised when its raised shield takes a blow: the shield arm jolts.</summary>
    public event System.Action ShieldBlocked;

    /// <summary>Raised when its weapon guard turns a light blow aside.</summary>
    public event System.Action GuardTurnedAside;

    /// <summary>Raised when it turns, badly hurt (Monster Definition › When Hurt): a cry the body shows.</summary>
    public event System.Action TurnedHurt;

    /// <summary>True while it is down from a felling blow: its stagger is the longer Felled Seconds and it lies and gets up.</summary>
    public bool IsFelled { get; private set; }

    /// <summary>Seconds of its stagger left (0 when it isn't staggered).</summary>
    public float StaggerSecondsLeft => CurrentState == State.Staggered ? Mathf.Max(0f, staggerUntil - Time.time) : 0f;

    /// <summary>True while its weapon is raised to turn light blows aside (the armed dead, from Guard From Tier).</summary>
    public bool IsWeaponGuarding => CurrentState != State.Dead && (IsRemote ? remoteGuarding : Time.time < weaponGuardUntil);

    /// <summary>An elite's armour layer (Unyielding): nothing flinches, interrupts or staggers it until it breaks.</summary>
    public bool IsUnyielding { get; set; }

    /// <summary>Backstabs it knows about from the start and never forgets (a Watchful elite).</summary>
    public int BackstabsForeknown { get; set; }

    /// <summary>It always goes on into its follow-ups and holds its wind-ups (a Relentless elite).</summary>
    public bool Presses
    {
        get => attacks != null && attacks.AlwaysPresses;
        set
        {
            if (attacks != null)
            {
                attacks.AlwaysPresses = value;
            }
        }
    }

    /// <summary>True once it has turned, badly hurt.</summary>
    public bool HasTurnedHurt => hurtTurned;

    // Its shield's width now: none once it has splintered.
    private float ShieldArcNow => definition == null || shieldBroken ? 0f : definition.ShieldArc;

    // The raid's tier, for what the raid allows (the pressure budget).
    private static int RaidTierNow => GameSession.ActiveRaid != null ? GameSession.ActiveRaid.Tier : 0;

    // The tier it fights at, for what creatures only learn higher up: the raid's, and more for a Lost One's rank (MoveTierBonus).
    private int MoveTierNow => MonsterAttacks.KnownTier(RaidTierNow, moveTierBonus);

    /// <summary>The poise wear a friend's blow brings from their fire on their copy (CreatureHitMessage.PoiseWear), set by CreatureHost
    /// for that one blow; 1 otherwise.</summary>
    public float FriendPoiseWear { get; set; } = 1f;

    // A blow wore its poise down: a stagger when it breaks; felled when a weighty blow catches it reeling (that breaks what is left) or a
    // charged or crushing blow breaks it; a longer stagger when it breaks through a raised shield; toppled, for one that topples.
    private void TakeBlowOnPoise(in DamageInfo damage, DamageResult result)
    {
        if (IsUnyielding)
        {
            return;
        }

        bool reeling = IsReeling;
        bool weighty = GuardRules.FellsReeling(damage.Technique);
        // A fire that says so (a pitch brazier's spill, P4: Burning › Poise Wear) wears its poise faster; an ordinary fire doesn't.
        // A friend's blow brings their own fire's wear (FriendPoiseWear): the larger of the two, never both.
        float hit = damage.Poise * MarkScale * Mathf.Max(TryGetComponent(out Burning burning) ? burning.PoiseWear : 1f, FriendPoiseWear);
        bool broke = poise.Hit(hit, Time.time);
        if (!broke && reeling && weighty)
        {
            poise.Break(Time.time);
            broke = true;
        }

        if (!broke)
        {
            return;
        }

        CombatTechniqueSettings rules = CombatTechniqueSettings.Current;
        if (result.Blocked && ShieldArcNow > 0f)
        {
            GuardBroken(damage.Direction);
            return;
        }

        // A boss that topples (Monster Definition › Topple Seconds) goes down at every break, great beast or not: the payoff for the
        // parries and heavy blows that wore it down.
        if (Topples)
        {
            Topple(damage.Direction, definition.ToppleSeconds, true);
            return;
        }

        bool fells = !IsHeavyweight && ((damage.Technique & HitTechnique.Charged) != 0 || hit >= poise.Max * FellingPoiseShare || (reeling && weighty));
        if (fells)
        {
            Fell(damage.Direction);
        }
        else
        {
            Stagger(rules.StaggerSeconds);
        }
    }

    // Floored: the longer stagger, a full recoil for a body without a clip for it.
    private void Fell(Vector3 blowDirection)
    {
        felling = true;
        Stagger(CombatTechniqueSettings.Current.FelledSeconds);
        felling = false;
        RockBody(blowDirection, 1.2f);
    }

    // ----- Topples (Docs/HeartrootBossReview_2026-11-17.md C2) -----

    // A shake as it goes down, as strong as a stage changing (the review's C9).
    private const float ToppleShake = 0.6f;

    private bool toppling;
    private bool toppledNow;
    // Set by Topple round its stagger when the topple is a Topple After strike's (its Open After long), and kept while that topple lasts.
    private bool toppleForStrike;
    private bool strikeToppledNow;
    private bool heartStrikeDue;
    // Each attacker's first blow of the topple, and those whose first was a charged heavy or a weapon art: their heart strike counts
    // double (P2). Kept per attacker (tenth round): one creature-wide flag let a friend's or a companion's light blow spoil the player's.
    private readonly System.Collections.Generic.HashSet<Combatant> toppleFirstBlows = new System.Collections.Generic.HashSet<Combatant>();
    private readonly System.Collections.Generic.HashSet<Combatant> heartStrikeDoubled = new System.Collections.Generic.HashSet<Combatant>();
    private float toppleLength;
    private int toppledFrame = -1;
    // A boss's new stage began its reel on this frame, its health then this (ReelForStage): the blow that crossed the mark, handled
    // after it, still wears its poise down.
    private int stageReelFrame = -1;
    private float stageReelHealth;

    /// <summary>True when a break of its poise topples it rather than staggering it (a boss).</summary>
    public bool Topples => definition != null && definition.Topples;

    /// <summary>True while it lies toppled: a long stagger (it is felled too, so it falls, lies and gets up), its heart open to the
    /// Topple Strike. On a friend's copy, while the host's creature lies toppled.</summary>
    public bool IsToppled => toppledNow && CurrentState == State.Staggered;

    /// <summary>
    /// True while it lies toppled by a Topple After strike (the Heartroot's Take Root), for that strike's Open After rather than its Topple
    /// Seconds: co-op sends it (CreatureHost.StrikeToppleFlag), so a friend's copy lies exactly as long.
    /// </summary>
    public bool IsToppledByStrike => strikeToppledNow && IsToppled;

    // The Open After of a strike under way that ends in a topple (Monster Attack › Topple After), else 0.
    private float ToppleAfterNow => CurrentState == State.Attacking && attacks != null && attacks.Action != null && attacks.Action.toppleAfter
        ? attacks.Action.openAfter : 0f;

    /// <summary>True on the frame it toppled: the blow that broke it lands with a longer hit stop (CombatFeedback).</summary>
    public bool ToppledThisFrame => toppledFrame == Time.frameCount && IsToppled;

    /// <summary>Height of its chest above its feet, in metres: where its bark breaks and its topple is heard.</summary>
    public float ChestHeight => reelingTell != null ? reelingTell.ChestHeight : 1.1f;

    /// <summary>
    /// The topple as an opening: true while it lies toppled, with the seconds left and in all, so the pale green opening ring shows at its
    /// feet (AttackTelegraph) as it does after a strike.
    /// </summary>
    public bool TryGetToppleOpening(out float left, out float length)
    {
        left = StaggerSecondsLeft;
        length = Mathf.Max(toppleLength, left);
        return IsToppled && left > 0f && length > 0f;
    }

    // Down for the topple's length: felled (the knockdown, lying, the get up), its heart open to one strike, its poise grown when a break
    // brought it down (Monster Definition › Poise Growth: the next needs more). One that ends a Topple After strike (forStrike), or comes
    // while one is under way (a poise break, a stagger, a backstab during the Heartroot's Take Root), lasts that strike's Open After
    // whatever brought it on: the finale's kill window comes however its hold ends, and every game lies as long (IsToppledByStrike).
    private void Topple(Vector3 blowDirection, float seconds, bool grows, bool forStrike = false, ToppleCause cause = ToppleCause.Blows)
    {
        float strikes = cause == ToppleCause.Stage ? 0f : ToppleAfterNow;
        if (strikes > 0f)
        {
            seconds = strikes;
            forStrike = true;
        }

        if (definition == null || CurrentState == State.Dead || seconds <= 0f || IsUnyielding)
        {
            return;
        }

        topplesTaken += EarnedTopple(cause) ? 1 : 0;
        felling = true;
        toppling = true;
        toppleForStrike = forStrike;
        Stagger(seconds);
        felling = false;
        toppling = false;
        toppleForStrike = false;
        if (!IsToppled)
        {
            return;
        }

        if (grows)
        {
            poise?.Grow(definition.PoiseGrowth);
        }

        RockBody(blowDirection, 1.2f);
        LastToppleCause = forStrike ? ToppleCause.Strike : cause;
        BeganTopple(seconds);
    }

    /// <summary>What brought its last topple on (the boss's try row: PlaytestLog.BossTry). Read it when Toppled is raised.</summary>
    public ToppleCause LastToppleCause { get; private set; }

    /// <summary>
    /// Every summon of one call killed in time (Monster Attack › Bond Topple Seconds: the Heartroot's Rootlings): the roots it called tear
    /// out of it and it topples for <paramref name="seconds"/>, its heart open. Its poise doesn't grow: the call's cooldown already keeps
    /// these apart. Not on a friend's copy (the host's game decides, and the topple comes back from there).
    /// </summary>
    public void ToppleFromBond(float seconds)
    {
        if (IsRemote || !Topples || CurrentState == State.Dead)
        {
            return;
        }

        // Already down (the first Rootling's shock often floors it): it lies on for at least the call's topple, its heart open as it is.
        if (IsToppled)
        {
            StaggerAtLeast(seconds);
            return;
        }

        // Reeling (a stage's reel, a broken call): the roots tear out of it all the same, and it goes down from the reel.
        Topple(-transform.forward, seconds, false, false, ToppleCause.Bond);
    }

    // What every game shows of a topple, the host's and a friend's copy alike: the heart opens to one strike, the crack and the shake,
    // and those listening hear of it (its bark breaking, a boss's glow and line).
    private void BeganTopple(float seconds)
    {
        toppleLength = seconds;
        heartStrikeDue = true;
        toppleFirstBlows.Clear();
        heartStrikeDoubled.Clear();
        toppledFrame = Time.frameCount;
        CameraShake.Add(ToppleShake);
        AudioManager.Play(definition.ToppleSound, transform.position + Vector3.up * ChestHeight);
        Toppled?.Invoke(seconds);
        AnyToppled?.Invoke(this, seconds);
    }

    /// <summary>
    /// The heart strike (Monster Definition › Topple Strike): the first backstab <paramref name="by"/> lands while it lies toppled strikes its
    /// heart too, a blow of its own worth that share of its full health whatever its armour (sent as the damage that comes to that after
    /// its defenses: DamageCalculator.BeforeDefenses, so a friend's game sending it to the host lands the same). Later backstabs of the
    /// same topple add nothing. Call after the backstab has landed (PlayerCombat), never from inside a blow's handling.
    /// </summary>
    public void HeartStrike(Combatant by, Vector3 point, Vector3 direction)
    {
        // The blow that brought it down isn't one on it lying there (NoteToppleBlow's rule too): it opens the heart to the next (bug hunt
        // 2026-12-01: a backstab that floored the Heartroot spent the heart strike at once, at single strength).
        if (!IsToppled || ToppledThisFrame || !heartStrikeDue || definition.ToppleStrike <= 0f || damageable == null || !damageable.IsAlive
            || combatant == null)
        {
            return;
        }

        heartStrikeDue = false;
        float share = definition.ToppleStrike * (by != null && heartStrikeDoubled.Contains(by) ? 2f : 1f);
        float amount = DamageCalculator.BeforeDefenses(share * damageable.MaxHealth, DamageType.Physical, StrikeKind.None,
            combatant.Stats, combatant.Rules, damageable.TakenScale);
        // A finisher's weight (a strong hit's flash, sound and stop), not a backstab's: it isn't a second backstab to answer or remember.
        damageable.ApplyDamage(new DamageInfo(by, null, amount, DamageType.Physical, true, point, direction, 0f, HitTechnique.Finisher));
    }

    // About to break off the strike under way (a recoil, a backstab, a blow that interrupts it): one that ends in a topple (Topple After)
    // goes down for its Open After instead, as it would have at its end. Broken off, an opener is spent and its kill window never came.
    // True when it toppled.
    private bool ToppleInsteadOfBreakingOff()
    {
        if (ToppleAfterNow <= 0f)
        {
            return false;
        }

        Topple(-transform.forward, 0f, false);
        return IsToppled;
    }

    /// <summary>
    /// A boss's new stage that begins with a fall (Boss Phase › Fall Seconds): it goes down for <paramref name="seconds"/>, its heart open
    /// as in a topple, its poise not grown. Already down, it lies on at least that long. Not on a friend's copy.
    /// </summary>
    public void FallForStage(float seconds)
    {
        if (IsRemote || definition == null || CurrentState == State.Dead || seconds <= 0f)
        {
            return;
        }

        if (IsToppled)
        {
            StaggerAtLeast(seconds);
            return;
        }

        Topple(-transform.forward, seconds, false, false, ToppleCause.Stage);
    }

    /// <summary>
    /// A boss's new stage (BossEncounter) reels it for <paramref name="seconds"/>. Toppled (the blow that crossed the mark often lands in a
    /// topple), it stays down at least the reel: begun anew, the reel would stand it up into a plain stagger and end its topple early. The
    /// blow that crossed the mark is handled after this (Damageable raises HealthChanged before Damaged), and its poise still counts: a
    /// reel it began doesn't throw it away as a stagger it was already in would.
    /// </summary>
    public void ReelForStage(float seconds)
    {
        if (definition == null || CurrentState == State.Dead || seconds <= 0f)
        {
            return;
        }

        bool wasStaggered = CurrentState == State.Staggered;
        if (IsToppled)
        {
            StaggerAtLeast(seconds);
        }
        else
        {
            Stagger(seconds);
        }

        if (!wasStaggered && CurrentState == State.Staggered && damageable != null)
        {
            stageReelFrame = Time.frameCount;
            stageReelHealth = damageable.CurrentHealth;
        }
    }

    // Notes the topple's first blow (not a burning tick): a charged heavy or a weapon art doubles the heart strike to come.
    private void NoteToppleBlow(DamageInfo damage)
    {
        // The blow that brought it down (a stage's mark crossed, HealthChanged before Damaged) isn't the topple's first blow.
        if (!IsToppled || damage.Source == null || toppledFrame == Time.frameCount
            || (damage.Technique & HitTechnique.OverTime) != 0 || ((damage.Technique & HitTechnique.Finisher) != 0 && damage.Attack == null)
            || !toppleFirstBlows.Add(damage.Source))
        {
            return;
        }

        if ((damage.Technique & (HitTechnique.Charged | HitTechnique.WeaponArt)) != 0)
        {
            heartStrikeDoubled.Add(damage.Source);
        }
    }

    // True once, for the blow whose loss of health began a stage's reel just now (ReelForStage, this frame, at this health).
    private bool TakeStageReel()
    {
        bool reel = stageReelFrame == Time.frameCount && damageable != null && Mathf.Approximately(stageReelHealth, damageable.CurrentHealth);
        stageReelFrame = -1;
        return reel;
    }

    /// <summary>
    /// Its poise broken outright (a hammer's Crush on poise worn low): staggered for <paramref name="staggerSeconds"/>, or, for a creature
    /// that topples, toppled as any break of its poise topples it (its poise growing for the next). A friend's copy keeps no poise: there
    /// a creature that topples has the host's game break the real one's (<see cref="RemotePoiseBlow"/>), and the topple comes back in its
    /// poses; one that doesn't staggers here, which is told to the host as any stagger begun here is.
    /// </summary>
    public void Crushed(Vector3 blowDirection, float staggerSeconds)
    {
        if (definition == null || CurrentState == State.Dead || IsUnyielding)
        {
            return;
        }

        if (!Topples)
        {
            Stagger(staggerSeconds);
            return;
        }

        if (IsRemote)
        {
            RemotePoiseBlow?.Invoke(this, PoiseBlow.Crush);
            return;
        }

        if (CurrentState == State.Staggered)
        {
            return;
        }

        poise?.Break(Time.time);
        Topple(blowDirection, definition.ToppleSeconds, true, false, ToppleCause.Crush);
    }

    /// <summary>
    /// Co-op, in the host's game: what a friend's game did to its copy's poise, which it can't work out there (the copy keeps none), done
    /// to the real creature: a parry's share of its poise (and its reel back), a crush's break. Its state then shows everyone the outcome.
    /// </summary>
    /// <summary>A topple the player earned (worn poise, a parry, a crush), not a stage's or a strike's own: the later-topple
    /// discount counts only these (review 2026-12-03: the Hollow's finale kill window was being halved).</summary>
    public static bool EarnedTopple(ToppleCause cause) => cause == ToppleCause.Blows || cause == ToppleCause.Parry || cause == ToppleCause.Crush;

    public void TakeFriendsPoiseBlow(PoiseBlow blow)
    {
        if (IsRemote || definition == null || CurrentState == State.Dead)
        {
            return;
        }

        switch (blow)
        {
            case PoiseBlow.Parry:
                Parried(CombatTechniqueSettings.Current.ParryStagger);
                break;
            case PoiseBlow.Crush:
                if (CurrentState != State.Staggered)
                {
                    Crushed(-transform.forward, CombatTechniqueSettings.Current.StaggerSeconds);
                }

                break;
            case PoiseBlow.Cleave:
                if (poise != null)
                {
                    TakePoise(poise.BaseMax * CombatTechniqueSettings.Current.FriendCleavePoiseShare);
                }

                break;
        }
    }

    // Its poise broke through its raised shield: a longer stagger and the crash of it; enough of them and the shield splinters.
    private void GuardBroken(Vector3 blowDirection)
    {
        CombatTechniqueSettings rules = CombatTechniqueSettings.Current;
        Stagger(rules.StaggerSeconds * rules.GuardBrokenScale);
        AudioManager.Play(AudioManager.Sounds != null ? AudioManager.Sounds.GuardBreak : null, transform.position + Vector3.up * CenterHeight);
        guardBreaks++;
        if (!shieldBroken && guardBreaks >= rules.GuardBreaksToSplinter)
        {
            Splinter(blowDirection);
        }
    }

    // The shield splinters: it guards no more, and its model breaks apart.
    private void Splinter(Vector3 blowDirection)
    {
        shieldBroken = true;
        MonsterShieldPose shield = GetComponentInChildren<MonsterShieldPose>(true);
        if (shield != null)
        {
            shield.Splinter(blowDirection);
        }
    }

    /// <summary>True once its shield has splintered (co-op: the host's word, so friends' copies stop blocking with it too).</summary>
    public bool ShieldBroken => shieldBroken;

    // A light blow landed: enough of them in a short while and the armed dead raise their weapon to turn the next aside.
    private void NoteLightBlow(in DamageInfo damage, DamageResult result)
    {
        if (IsRemote || definition == null || definition.GuardAfterBlows <= 0 || result.Killed || IsWeaponGuarding
            || CurrentState == State.Attacking || CurrentState == State.Staggered || CurrentState == State.Hopping || CurrentState == State.Dead
            || !GuardRules.IsLight(damage.Technique))
        {
            return;
        }

        float now = Time.time;
        lightBlows.Enqueue(now);
        while (lightBlows.Count > 0 && now - lightBlows.Peek() > definition.GuardWithin)
        {
            lightBlows.Dequeue();
        }

        // Sooner, and at any tier, for one that has learned to (Learned: a Lost One's rank).
        if (now >= nextWeaponGuardAt && GuardRules.RaisesGuard(lightBlows.Count, GuardNeeds(definition, learned), MoveTierNow, GuardFromTier(definition, learned)))
        {
            weaponGuardUntil = now + definition.GuardSeconds;
            nextWeaponGuardAt = weaponGuardUntil + WeaponGuardCooldown;
            blowsIntoGuard = 0;
            lightBlows.Clear();
            movement.Stop();
        }
    }

    // Damageable asks before a hit: a light blow from the front is turned aside (part gets through); a heavy blow, an art or one from
    // its flank breaks the guard and it reels back. Null when its weapon guard isn't up.
    private GuardOutcome? WeaponGuard(in DamageInfo damage, out float letThrough)
    {
        letThrough = 1f;
        if (!IsWeaponGuarding)
        {
            return null;
        }

        bool inFront = GuardRules.ResolveShield(WeaponGuardArc, transform.forward, damage.Direction, HitTechnique.None) == GuardOutcome.Blocked;
        if (inFront && GuardRules.IsLight(damage.Technique))
        {
            letThrough = definition.GuardLetsThrough;
            GuardTurnedAside?.Invoke();
            CombatFeelSettings feel = CombatFeelSettings.Current;
            if (feel.BlockEffect != null)
            {
                PrefabPool.Spawn(feel.BlockEffect, damage.HitPoint, Quaternion.LookRotation(-damage.Direction.sqrMagnitude > 1e-4f ? -damage.Direction : transform.forward));
            }

            AudioManager.Play(AudioManager.Sounds != null ? AudioManager.Sounds.Block : null, damage.HitPoint);
            if (!IsRemote && ++blowsIntoGuard >= BlowsIntoGuardToAnswer)
            {
                guardAnswerDue = true;
            }

            return GuardOutcome.Blocked;
        }

        if (!IsRemote)
        {
            weaponGuardUntil = float.NegativeInfinity;
            AudioManager.Play(AudioManager.Sounds != null ? AudioManager.Sounds.GuardBreak : null, damage.HitPoint);
            Recoil(GuardBrokenRecoil);
        }

        return GuardOutcome.None;
    }

    // While its weapon guard is up it stands and faces its foe; the third light blow into it is answered with a quick strike (its own
    // wind-up and warning), the frame after, outside the blow's handling. True while the guard holds it.
    private bool UpdateWeaponGuard()
    {
        if (guardAnswerDue)
        {
            guardAnswerDue = false;
            weaponGuardUntil = float.NegativeInfinity;
            if (CanTarget(target))
            {
                Vector3 toTarget = FlatToTarget();
                int answer = attacks.ChooseAnswer(toTarget.magnitude);
                if (answer >= 0)
                {
                    BeginAttack(answer, toTarget);
                    return true;
                }
            }
        }

        if (!IsWeaponGuarding || !CanTarget(target))
        {
            return false;
        }

        SetState(State.Chasing);
        movement.Stop();
        movement.TurnTowards(FlatToTarget());
        return true;
    }

    // Badly hurt (Monster Definition › When Hurt), it turns once: fury or desperation, each with a cry and angry eyes. Read from its
    // health share, so a friend's copy shows it too; only the host's creature hurries its cooldowns.
    private void UpdateHurt()
    {
        if (hurtTurned || definition.HurtMood == HurtMood.None || definition.HurtBelow <= 0f || CurrentState == State.Dead
            || damageable.HealthFraction <= 0f || damageable.HealthFraction > definition.HurtBelow)
        {
            return;
        }

        hurtTurned = true;
        CryOut();
        Transform model = transform.Find("Model");
        CreatureLook.SetEyes(model != null ? model.gameObject : gameObject, AngryEyes);
        if (definition.HurtMood == HurtMood.Fury)
        {
            if (!IsRemote)
            {
                CooldownScale *= 0.85f;
            }

            GameObject breath = CombatFeelSettings.Current.FuryEffect;
            if (breath != null)
            {
                furyBreath = Instantiate(breath, transform);
                furyBreath.transform.localPosition = Vector3.up * (reelingTell != null ? reelingTell.ChestHeight + 0.4f : 1.6f);
            }
        }

        TurnedHurt?.Invoke();
    }

    private void CryOut()
    {
        AudioManager.Play(definition.HurtSound != null ? definition.HurtSound : definition.AttackSound, transform.position);
        RockBody(-transform.forward, 0.5f);
    }

    // A cowardly creature turning to run cries out as it goes, once.
    private void NoteFleeing()
    {
        if (!criedFleeing)
        {
            criedFleeing = true;
            CryOut();
        }
    }

    // The nimble step aside from a bow held on them past its perfect release: one chance per draw, never from a perfect release. So does
    // one that has learned to (Learned: a Lost One's rank).
    private bool DodgesArrow()
    {
        float chance = ArrowDodgeChance(definition, learned);
        if (IsHeld || chance <= 0f || targetComponent == null || !targetComponent.TryGetComponent(out PlayerArchery archery))
        {
            return false;
        }

        if (!archery.IsDrawing)
        {
            rolledForThisDraw = false;
            return false;
        }

        if (!GuardRules.SidestepsDraw(true, archery.Target == damageable, archery.Draw, archery.InPerfectWindow, rolledForThisDraw, Time.time >= nextArrowDodgeAt))
        {
            return false;
        }

        rolledForThisDraw = true;
        if (Random.value >= chance)
        {
            return false;
        }

        nextArrowDodgeAt = Time.time + CombatTechniqueSettings.Current.ArrowDodgeCooldown;
        Vector3 toFoe = FlatToTarget().normalized;
        BeginHop(Vector3.Cross(Vector3.up, toFoe) * (Random.value < 0.5f ? -1f : 1f));
        return true;
    }

    private void ClearAnswers()
    {
        if (markRing != null)
        {
            Destroy(markRing);
            markRing = null;
        }

        if (furyBreath != null)
        {
            Destroy(furyBreath);
            furyBreath = null;
        }
    }
}
