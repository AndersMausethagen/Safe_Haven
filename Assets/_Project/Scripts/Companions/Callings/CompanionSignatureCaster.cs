using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A companion's raid calling at work (Docs/RaidCompanionsResearch_2026-12-04.md §3.2): their knack on the leader while they are up and
/// near, their signature (the companion key, the wheel, or by itself when its moment comes), their stand once a raid (holding the key),
/// and creature lore's warnings. Plain C#, made by <see cref="Companion.TakeUpCalling"/> for a raid and ticked by the Companion; the
/// picks are read as each cast goes (CompanionCallings), so nothing here is saved.
/// </summary>
public sealed class CompanionSignatureCaster
{
    private static readonly List<HitDetector.Hit> Found = new List<HitDetector.Hit>();
    private static readonly List<StatusEffectDefinition> Extra = new List<StatusEffectDefinition>();
    private static readonly List<MonsterAI> Aimed = new List<MonsterAI>();
    private static readonly int Everything = ~0;
    private const float CrowdReach = 4.5f;
    private const float WarnReach = 10f;

    // A reveal from any companion: every creature within Range of where it was called shows on the minimap until Until (MinimapHud).
    private static float revealUntil = -1f;
    private static float revealRange;
    private static Vector3 revealAt;
    // Whose it is: released at the raid's end, theirs goes with them (a Haven map showed creatures in a circle at the raid's coordinates).
    private static CompanionSignatureCaster revealBy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        revealUntil = -1f;
        revealRange = 0f;
        revealAt = Vector3.zero;
        revealBy = null;
        Found.Clear();
        Extra.Clear();
        Aimed.Clear();
    }

    /// <summary>True while a Reveal shows <paramref name="position"/> on the minimap.</summary>
    public static bool Reveals(Vector3 position)
    {
        if (Time.time >= revealUntil)
        {
            return false;
        }

        Vector3 offset = position - revealAt;
        offset.y = 0f;
        return offset.sqrMagnitude <= revealRange * revealRange;
    }

    private readonly Companion owner;
    private readonly ResidentRecord record;
    private readonly CompanionCalling calling;
    private readonly LeaseKey knackKey;
    private readonly LeaseKey buffKey;
    private readonly LeaseKey guardKey;
    private readonly List<(StatSheet sheet, float until)> buffs = new List<(StatSheet, float)>();
    private StatSheet knackOn;
    private float readyAt;
    private bool standUsed;
    private bool getUpUsed;
    private float heldSince = -1f;
    private bool holdAnswered;
    private bool heldByChord;
    private float lastFoeAt = float.NegativeInfinity;
    private float nextWarnAt;
    private float nextOpeningAt;
    private float selfGuardUntil = -1f;
    private float selfGuard;

    public CompanionSignatureCaster(Companion owner, ResidentRecord record)
    {
        this.owner = owner;
        this.record = record;
        calling = CompanionCallings.CallingOf(record);
        knackKey = new LeaseKey($"{owner.DisplayName}'s knack (CompanionSignatureCaster)");
        buffKey = new LeaseKey($"{owner.DisplayName}'s signature (CompanionSignatureCaster)");
        guardKey = new LeaseKey($"{owner.DisplayName}'s guard while it lasts (CompanionSignatureCaster)");
    }

    public CompanionCalling Calling => calling;
    public ResidentRecord Record => record;

    /// <summary>Their signature (from the first raid along), or null.</summary>
    public CompanionSignature Signature => CompanionCallings.HasSignature(record) ? calling.Signature : null;

    /// <summary>The stand, once Oathbound and not yet used this raid; else null.</summary>
    public CompanionSignature Stand => !standUsed && CompanionCallings.HasStand(record) ? calling.Stand : null;

    /// <summary>Seconds until the signature can go again (0: ready).</summary>
    public float CooldownLeft => Mathf.Max(0f, readyAt - Time.time);

    /// <summary>How far the wait has run, 0 just cast to 1 ready, for the HUD's ring.</summary>
    public float ReadyShare => Signature == null ? 0f : 1f - Mathf.Clamp01(CooldownLeft / Mathf.Max(1f, CooldownOf(Signature)));

    public bool IsReady => Signature != null && CooldownLeft <= 0f;

    /// <summary>Called this raid, by hand and by itself (results line and playtest row).</summary>
    public int Calls { get; private set; }
    public int CallsByItself { get; private set; }

    /// <summary>The knack has been at work at some point this raid (results line).</summary>
    public bool KnackWorked { get; private set; }

    /// <summary>Seconds this raid their knack worked for the player (a stat knack's results line).</summary>
    public float KnackSeconds { get; private set; }

    /// <summary>What a reader knack did this raid, in its kind's unit (wear saved, seconds, pieces, creatures: CompanionKnacks.Credit).</summary>
    public float KnackDone { get; private set; }

    private readonly HashSet<object> knackCounted = new HashSet<object>();

    /// <summary>Their knack did <paramref name="amount"/> more (CompanionKnacks.Credit).</summary>
    public void Credit(float amount) => KnackDone += Mathf.Max(0f, amount);

    /// <summary>As <see cref="Credit"/>, one for each <paramref name="key"/> (a creature spotted counts once).</summary>
    public void CreditOnce(object key)
    {
        if (knackCounted.Add(key))
        {
            KnackDone += 1f;
        }
    }

    /// <summary>What the knack did this raid, as the results line says it ("" when nothing).</summary>
    public string KnackWords()
    {
        CompanionKnack knack = calling != null ? calling.Knack : null;
        if (knack == null || !knack.IsSet || !KnackWorked)
        {
            return "";
        }

        switch (knack.special)
        {
            case KnackKind.WeaponCare:
                return KnackDone >= 1f ? $"{knack.name}: your weapon wore {KnackDone:0} less" : "";
            case KnackKind.CartLoad:
                return KnackDone >= 1f ? $"{knack.name}: eased the cart for {RaidStats.FormatTime(KnackDone)}" : "";
            case KnackKind.Skinning:
                return KnackDone >= 1f ? $"{knack.name}: {KnackDone:0} more from the bodies" : "";
            case KnackKind.Tracks:
                return KnackDone >= 1f ? $"{knack.name}: spotted {KnackDone:0} creature{(KnackDone >= 2f ? "s" : "")} early" : "";
            case KnackKind.HoldExit:
                return KnackDone >= 1f ? $"{knack.name}: held the exit {KnackDone:0} s quicker" : "";
            default:
                return KnackSeconds >= 30f ? $"{knack.name}: at your side {RaidStats.FormatTime(KnackSeconds)}" : "";
        }
    }

    /// <summary>The share less physical damage they take while a Signature Self Guard pick holds.</summary>
    public bool SelfGuarded => Time.time < selfGuardUntil;

    /// <summary>Unbroken (a Gets Up Once pick): true once a raid, the first time they go down; they get up by themselves.</summary>
    public bool TakeGetUpOnce()
    {
        if (getUpUsed || !CompanionCallings.Has(record, CompanionPickKind.GetsUpOnce))
        {
            return false;
        }

        getUpUsed = true;
        return true;
    }

    private float CooldownOf(CompanionSignature signature) =>
        signature.Cooldown * Mathf.Clamp(1f - CompanionCallings.Sum(record, CompanionPickKind.SignatureCooldown), 0.2f, 1f)
        * (CompanionCallings.WearsHeirloom(owner.Leader, Calling) ? 1f - CompanionCallingSettings.Current.HeirloomCooldownCut : 1f);

    private float Power => 1f + CompanionCallings.Sum(record, CompanionPickKind.SignaturePower);
    private float Seconds(CompanionSignature signature) => signature.Seconds * (1f + CompanionCallings.Sum(record, CompanionPickKind.SignatureSeconds));
    private float Radius(CompanionSignature signature) => signature.Radius * (1f + CompanionCallings.Sum(record, CompanionPickKind.SignatureRadius));

    // ----- Every frame and every think -----

    /// <summary>The key: a press calls the signature; held, an Oathbound companion's stand. Only for the local player's own companion.</summary>
    public void Update()
    {
        ExpireBuffs();
        // Every frame, before anything that stops the companion thinking: down, talking, paused, in a cinematic (review 2026-12-04:
        // a downed Eirik's Watchful stayed on the player while he bled out).
        KeepKnack(owner.Leader);
        if (owner.Leader == null || owner.Leader != Player.Current || owner.IsDowned)
        {
            heldSince = -1f;
            return;
        }

        UnityEngine.InputSystem.InputAction key = GameInput.CallCompanion;
        if (key == null)
        {
            return;
        }

        // On a controller, both bumpers together (PadChord): every pad button already has a meaning.
        // Only where the key itself would work: not under a window (PadCursor turns tabs with the bumpers) nor paused.
        bool chord = key.enabled && !PadCursor.IsActive && !GamePause.IsPaused && PadChord.PressedThisFrame;
        if (GameInput.WasPressed(key) || chord)
        {
            heldSince = Time.unscaledTime;
            holdAnswered = false;
            heldByChord = chord;
        }

        if (heldSince < 0f)
        {
            return;
        }

        bool held = heldByChord ? PadChord.Held : key.IsPressed();
        float heldFor = Time.unscaledTime - heldSince;
        if (!holdAnswered && held && heldFor >= CompanionCallingSettings.Current.StandHoldSeconds && Stand != null)
        {
            holdAnswered = true;
            heldSince = -1f;
            CallStand();
            return;
        }

        if (!held)
        {
            heldSince = -1f;
            if (!holdAnswered)
            {
                Call();
            }
        }
    }

    /// <summary>Their knack on the leader, the signature by itself when its moment comes, and warnings of creatures they know.</summary>
    public void Think(IReadOnlyList<MonsterAI> threats)
    {
        Player leader = owner.Leader;
        if (leader == null || owner.IsDowned)
        {
            return;
        }

        if (threats.Count > 0)
        {
            bool quietBefore = Time.time - lastFoeAt > CompanionCallingSettings.Current.QuietSeconds;
            lastFoeAt = Time.time;
            WarnOfKnown(leader, threats);
            CallOpening(leader, threats);
            if (IsReady && CompanionCallingSettings.Current.FiresByItself && !owner.IsKeepingLow && ItsMoment(Signature, leader, threats, quietBefore))
            {
                Cast(Signature, false);
            }
        }
        else if (IsReady && CompanionCallingSettings.Current.FiresByItself && Signature.Trigger == SignatureTrigger.LeaderLow
                 && leader.Health != null && leader.Health.HealthFraction < Signature.TriggerValue)
        {
            // A tonic after the fight is as welcome as one in it.
            Cast(Signature, false);
        }
    }

    /// <summary>The companion key or the wheel: the signature now, if it is ready. Says why not otherwise.</summary>
    public bool Call()
    {
        CompanionSignature signature = Signature;
        if (signature == null)
        {
            GameMessages.Post($"{owner.DisplayName} has nothing to call on.", MessageKind.Info);
            return false;
        }

        if (owner.IsDowned)
        {
            return false;
        }

        if (CooldownLeft > 0f)
        {
            GameMessages.Post($"{signature.DisplayName}: {Mathf.CeilToInt(CooldownLeft)} s", MessageKind.Info);
            return false;
        }

        return Cast(signature, true);
    }

    /// <summary>The stand, once a raid (holding the companion key, or the wheel).</summary>
    public bool CallStand()
    {
        CompanionSignature stand = Stand;
        if (stand == null || owner.IsDowned || !Cast(stand, true, isStand: true))
        {
            return false;
        }

        standUsed = true;
        return true;
    }

    /// <summary>Ready at once (the F1 menu's People tab).</summary>
    public void ResetCooldown() => readyAt = 0f;

    /// <summary>Takes the knack's and the signature's buffs off everyone (the raid is over, or they were lost or left).</summary>
    public void Release()
    {
        if (knackOn != null)
        {
            knackOn.RemoveModifiersFrom(knackKey);
            knackOn = null;
        }

        foreach ((StatSheet sheet, float _) in buffs)
        {
            sheet?.RemoveModifiersFrom(buffKey);
        }

        buffs.Clear();
        selfGuardUntil = -1f;
        selfGuard = 0f;
        if (owner != null && owner.Combatant != null)
        {
            owner.Combatant.Stats.RemoveModifiersFrom(guardKey);
        }

        if (revealBy == this)
        {
            revealUntil = -1f;
            revealBy = null;
        }
    }

    // ----- The knack -----

    /// <summary>True while their knack works for <paramref name="leader"/>: they are up, and near.</summary>
    public bool KnackWorksFor(Player leader)
    {
        if (calling == null || !calling.Knack.IsSet || leader == null || owner.IsDowned || owner.IsLost || !owner.isActiveAndEnabled)
        {
            return false;
        }

        Vector3 offset = leader.transform.position - owner.transform.position;
        offset.y = 0f;
        float reach = CompanionCallingSettings.Current.KnackReach;
        return offset.sqrMagnitude <= reach * reach;
    }

    private void KeepKnack(Player leader)
    {
        bool works = KnackWorksFor(leader);
        if (works)
        {
            KnackSeconds += Time.deltaTime;
        }

        StatSheet sheet = works && leader.Combatant != null ? leader.Combatant.Stats : null;
        if (sheet == knackOn)
        {
            return;
        }

        knackOn?.RemoveModifiersFrom(knackKey);
        knackOn = sheet;
        if (sheet == null)
        {
            return;
        }

        foreach (SkillStatBuff buff in calling.Knack.leaderBuffs)
        {
            sheet.AddModifier(new StatModifier(buff.stat, buff.op, buff.value, knackKey));
        }

        KnackWorked = true;
    }

    // ----- When it fires by itself -----

    private bool ItsMoment(CompanionSignature signature, Player leader, IReadOnlyList<MonsterAI> threats, bool quietBefore)
    {
        IDamageable leaderBody = leader.Health;
        switch (signature.Trigger)
        {
            case SignatureTrigger.LeaderLow:
                return leader.Health != null && leader.Health.HealthFraction < signature.TriggerValue;
            case SignatureTrigger.LeaderPressed:
                return CountOn(threats, leaderBody) >= Mathf.Max(1f, signature.TriggerValue);
            case SignatureTrigger.Crowded:
                return CountNear(threats, owner.transform.position, leader.transform.position) >= Mathf.Max(1f, signature.TriggerValue);
            case SignatureTrigger.HeavyAtLeader:
                return HeavyComing(threats, leaderBody, signature.TriggerValue);
            case SignatureTrigger.ChargeAtLeader:
                return ChargeComing(threats, leaderBody) != null;
            case SignatureTrigger.ToughFoe:
                return ToughFoe(threats) != null;
            case SignatureTrigger.FightBegins:
                return quietBefore;
            case SignatureTrigger.LeaderTired:
                return leader.TryGetComponent(out PlayerStamina stamina) && stamina.Fraction < signature.TriggerValue && CountOn(threats, leaderBody) > 0;
            default:
                return false;
        }
    }

    private static int CountOn(IReadOnlyList<MonsterAI> threats, IDamageable leader)
    {
        int count = 0;
        foreach (MonsterAI monster in threats)
        {
            count += monster != null && monster.IsEngaging(leader) ? 1 : 0;
        }

        return count;
    }

    private static int CountNear(IReadOnlyList<MonsterAI> threats, Vector3 self, Vector3 leader)
    {
        int count = 0;
        foreach (MonsterAI monster in threats)
        {
            if (monster != null && (Flat(monster.transform.position - self) <= CrowdReach || Flat(monster.transform.position - leader) <= CrowdReach))
            {
                count++;
            }
        }

        return count;
    }

    private static bool HeavyComing(IReadOnlyList<MonsterAI> threats, IDamageable leader, float poise)
    {
        foreach (MonsterAI monster in threats)
        {
            if (monster == null || !monster.IsClosingIn || !monster.IsEngaging(leader))
            {
                continue;
            }

            MonsterAttack action = monster.ActiveAction;
            AttackDefinition attack = monster.CurrentAttack;
            if ((action != null && action.kind == MonsterAttackKind.Charge) || (attack != null && (attack.PoiseDamage >= Mathf.Max(1f, poise) || attack.Impact >= 1.3f)))
            {
                return true;
            }
        }

        return false;
    }

    private static MonsterAI ChargeComing(IReadOnlyList<MonsterAI> threats, IDamageable leader)
    {
        foreach (MonsterAI monster in threats)
        {
            MonsterAttack action = monster != null ? monster.ActiveAction : null;
            if (action != null && action.kind == MonsterAttackKind.Charge && monster.IsEngaging(leader))
            {
                return monster;
            }
        }

        return null;
    }

    private static MonsterAI ToughFoe(IReadOnlyList<MonsterAI> threats)
    {
        foreach (MonsterAI monster in threats)
        {
            if (monster != null && (monster.GetComponent<EliteCreature>() != null || monster.GetComponent<BossEncounter>() != null))
            {
                return monster;
            }
        }

        return null;
    }

    // ----- Creature lore: a known creature's blow is called out -----

    private void WarnOfKnown(Player leader, IReadOnlyList<MonsterAI> threats)
    {
        if (Time.time < nextWarnAt || DialogueBox.Current == null)
        {
            return;
        }

        foreach (MonsterAI monster in threats)
        {
            if (monster == null || monster.Definition == null || !monster.IsClosingIn || !monster.IsEngaging(leader.Health)
                || Flat(monster.transform.position - leader.transform.position) > WarnReach || CompanionCallings.LoreOf(record, monster.Definition.Id) <= 0)
            {
                continue;
            }

            string[] lines = CompanionCallingSettings.Current.WarnLines;
            if (lines == null || lines.Length == 0)
            {
                return;
            }

            string line = string.Format(lines[Random.Range(0, lines.Length)], monster.Definition.DisplayName.ToLowerInvariant());
            if (DialogueBox.Current.Bark(owner.Speaker, line))
            {
                nextWarnAt = Time.time + CompanionCallingSettings.Current.WarnEvery;
            }

            return;
        }
    }

    // ----- Openings: a foe they staggered is the player's to finish -----

    // A staggered foe their own blow put there (it was hurt by them last), near the player: they call it, so the player turns for the
    // backstab or the finishing blow (the heavy's whole point). Once in Opening Every.
    private void CallOpening(Player leader, IReadOnlyList<MonsterAI> threats)
    {
        CompanionCallingSettings settings = CompanionCallingSettings.Current;
        if (Time.time < nextOpeningAt || DialogueBox.Current == null || settings.OpeningLines == null || settings.OpeningLines.Length == 0
            || !owner.TryGetComponent(out Damageable self))
        {
            return;
        }

        foreach (MonsterAI monster in threats)
        {
            if (monster == null || !monster.IsStaggered || monster.Definition == null || Flat(monster.transform.position - leader.transform.position) > WarnReach
                || !monster.HurtLately(out IDamageable by) || !ReferenceEquals(by, self))
            {
                continue;
            }

            string line = string.Format(settings.OpeningLines[Random.Range(0, settings.OpeningLines.Length)], monster.Definition.DisplayName.ToLowerInvariant());
            if (DialogueBox.Current.Bark(owner.Speaker, line))
            {
                nextOpeningAt = Time.time + settings.OpeningEvery;
                Openings++;
            }

            return;
        }
    }

    /// <summary>Foes they staggered and called out to the player this raid.</summary>
    public int Openings { get; private set; }

    // ----- Casting -----

    private bool Cast(CompanionSignature signature, bool called, bool isStand = false)
    {
        Player leader = owner.Leader;
        if (signature == null || leader == null)
        {
            return false;
        }

        bool done;
        switch (signature.Action)
        {
            case SignatureAction.Blow:
                done = Blow(signature);
                break;
            case SignatureAction.Shot:
                done = Shoot(signature, leader);
                break;
            case SignatureAction.Curse:
                done = Curse(signature, leader);
                break;
            case SignatureAction.Heal:
                done = HealLeader(signature, leader);
                break;
            case SignatureAction.Guard:
                done = Guard(signature, leader);
                break;
            case SignatureAction.Taunt:
                done = Taunt(signature);
                break;
            case SignatureAction.Rally:
                done = Rally(signature, leader);
                break;
            case SignatureAction.Reveal:
                done = Reveal(signature);
                break;
            default:
                done = false;
                break;
        }

        if (!done)
        {
            if (called)
            {
                GameMessages.Post($"{signature.DisplayName}: nothing for {owner.DisplayName} to do it to.", MessageKind.Info);
            }

            return false;
        }

        if (!isStand)
        {
            readyAt = Time.time + CooldownOf(signature);
        }

        float guard = Mathf.Min(0.8f, signature.SelfGuard + CompanionCallings.Sum(record, CompanionPickKind.SignatureSelfGuard));
        // The stronger and the longer of what is on them: the signature after the stand (Hold the Line after the Warden's Oath) must not
        // cut the stand's guard short (bug round 16).
        if (guard > 0f && owner.TryGetComponent(out Combatant self))
        {
            float until = Time.time + Seconds(signature);
            if (SelfGuarded)
            {
                guard = Mathf.Max(guard, selfGuard);
                until = Mathf.Max(until, selfGuardUntil);
            }

            selfGuardUntil = until;
            selfGuard = guard;
            self.Stats.RemoveModifiersFrom(guardKey);
            self.Stats.AddModifier(new StatModifier(StatType.PhysicalResistance, StatModifierOp.Flat, guard, guardKey));
        }

        Calls++;
        CallsByItself += called ? 0 : 1;
        owner.Body.PlayAttack();
        AudioManager.Play(signature.Sound, owner.transform.position);
        if (signature.Lines != null && signature.Lines.Length > 0 && DialogueBox.Current != null)
        {
            DialogueBox.Current.Bark(owner.Speaker, signature.Lines[Random.Range(0, signature.Lines.Length)]);
        }

        PlaytestLogger.Note(PlaytestLog.CallingUse, record?.Resident != null ? record.Resident.Id : owner.DisplayName, called ? 1 : 0, signature.DisplayName);
        return true;
    }

    private bool Blow(CompanionSignature signature)
    {
        if (signature.Attack == null || owner.Threats.Count == 0)
        {
            return false;
        }

        Vector3 self = owner.transform.position;
        Vector3 aim = owner.Engaged != null ? Flatten(owner.Engaged.transform.position - self) : owner.transform.forward;
        float weapon = owner.Definition != null ? owner.Definition.WeaponDamage : 8f;
        AttackResolver.Execute(owner.Combatant, signature.Attack, weapon * signature.DamageShare * Power, self, aim, Everything, 1f, 1f,
            HitTechnique.Melee | HitTechnique.Heavy | HitTechnique.Ability);
        LayOn(self, Radius(signature), signature);
        Show(signature, self, aim);
        return true;
    }

    private bool Shoot(CompanionSignature signature, Player leader)
    {
        ItemDefinition arrowItem = owner.Definition != null ? owner.Definition.Arrow : null;
        int count = signature.Targets + Mathf.RoundToInt(CompanionCallings.Sum(record, CompanionPickKind.SignatureTargets));
        Aimed.Clear();
        // A charge at the leader first, then whatever is on them, then the nearest.
        MonsterAI charging = ChargeComing(owner.Threats, leader.Health);
        if (charging != null)
        {
            Aimed.Add(charging);
        }

        AddNearest(leader.transform.position, count);
        if (Aimed.Count == 0 || signature.Attack == null)
        {
            return false;
        }

        Vector3 origin = owner.transform.position + Vector3.up * 1.4f;
        float weapon = owner.Definition != null ? owner.Definition.WeaponDamage : 8f;
        foreach (MonsterAI target in Aimed)
        {
            Vector3 at = target.TryGetComponent(out Collider body) ? body.bounds.center : target.transform.position + Vector3.up * 0.5f;
            if (arrowItem != null && arrowItem.Arrow != null && arrowItem.Arrow.Projectile != null)
            {
                ArrowDefinition arrow = arrowItem.Arrow;
                float speed = owner.Definition.ArrowSpeed * arrow.SpeedMultiplier;
                Vector3 direction = ArcheryRules.LaunchDirection(origin, at, speed, Physics.gravity.magnitude * arrow.GravityScale);
                ArrowProjectile projectile = PrefabPool.Spawn(arrow.Projectile, origin, Quaternion.LookRotation(direction));
                projectile.Launch(owner.Combatant, signature.Attack, arrowItem, arrow.Damage * owner.Definition.ArrowDamageShare * signature.DamageShare * Power,
                    direction * speed, HitTechnique.Shot | HitTechnique.Ability);
            }
            else
            {
                // A thrown snare from a hand without a bow: the blow lands where it is aimed.
                AttackResolver.Execute(owner.Combatant, signature.Attack, weapon * signature.DamageShare * Power, target.transform.position - Flatten(at - origin) * 0.5f,
                    Flatten(at - origin), Everything, 1f, 1f, HitTechnique.Ability);
            }

            if (target.TryGetComponent(out Damageable foe))
            {
                Extra.Clear();
                foreach (StatusEffectDefinition status in signature.Statuses)
                {
                    if (status != null)
                    {
                        Extra.Add(status);
                    }
                }

                CompanionCallings.StatusesOf(record, CompanionPickKind.SignatureStatus, Extra);
                foreach (StatusEffectDefinition status in Extra)
                {
                    StatusEffects.Apply(foe, status, owner.Combatant);
                }
            }
        }

        if (owner.Engaged == null && Aimed.Count > 0)
        {
            owner.transform.rotation = Quaternion.LookRotation(Flatten(Aimed[0].transform.position - owner.transform.position));
        }

        return true;
    }

    private bool Curse(CompanionSignature signature, Player leader)
    {
        MonsterAI target = owner.Engaged != null ? owner.Engaged : owner.LeaderTarget;
        if (target == null)
        {
            Aimed.Clear();
            AddNearest(leader.transform.position, 1);
            target = Aimed.Count > 0 ? Aimed[0] : null;
        }

        if (target == null)
        {
            return false;
        }

        Vector3 at = target.transform.position;
        LayOn(at, Radius(signature), signature);
        Show(signature, at, Flatten(at - owner.transform.position));
        return true;
    }

    private bool HealLeader(CompanionSignature signature, Player leader)
    {
        if (leader.Health == null)
        {
            return false;
        }

        float share = (signature.Heal + CompanionCallings.Sum(record, CompanionPickKind.SignatureHeal)) * Power;
        leader.Health.Heal(leader.Health.MaxHealth * share);
        Cure(leader.Health);
        if (signature.AlsoSelf || CompanionCallings.Has(record, CompanionPickKind.SignatureAlsoSelf))
        {
            HealSelfAndFriends(share);
        }

        Show(signature, leader.transform.position, leader.transform.forward);
        return true;
    }

    private void HealSelfAndFriends(float share)
    {
        foreach (Companion friend in Companion.Active)
        {
            if (friend != null && !friend.IsDowned && (friend == owner || Flat(friend.transform.position - owner.transform.position) <= 4f)
                && friend.TryGetComponent(out Damageable body))
            {
                body.Heal(body.MaxHealth * share);
                Cure(body);
            }
        }
    }

    private void Cure(Damageable body)
    {
        Extra.Clear();
        CompanionCallings.StatusesOf(record, CompanionPickKind.SignatureCures, Extra);
        if (Extra.Count > 0 && body != null && body.TryGetComponent(out StatusEffects effects))
        {
            effects.Cure(Extra);
        }
    }

    private bool Guard(CompanionSignature signature, Player leader)
    {
        if (leader.Combatant == null)
        {
            return false;
        }

        float seconds = Seconds(signature);
        Buff(leader.Combatant.Stats, signature.Buffs, seconds);
        // Blows meant for the leader turn on them: whatever is at the leader within reach.
        float reach = Radius(signature);
        foreach (MonsterAI monster in owner.Threats)
        {
            if (monster != null && monster.IsEngaging(leader.Health) && Flat(monster.transform.position - leader.transform.position) <= reach)
            {
                monster.Taunt(owner.Combatant, seconds, reach + 4f, opensBack: true);
            }
        }

        Show(signature, leader.transform.position, leader.transform.forward);
        return true;
    }

    private bool Taunt(CompanionSignature signature)
    {
        float reach = Radius(signature);
        float seconds = Seconds(signature);
        int called = 0;
        foreach (MonsterAI monster in owner.Threats)
        {
            if (monster != null && Flat(monster.transform.position - owner.transform.position) <= reach && monster.Taunt(owner.Combatant, seconds, reach + 4f, opensBack: true))
            {
                called++;
            }
        }

        if (called == 0)
        {
            return false;
        }

        LayOn(owner.transform.position, reach, signature);
        Show(signature, owner.transform.position, owner.transform.forward);
        return true;
    }

    private bool Rally(CompanionSignature signature, Player leader)
    {
        float seconds = Seconds(signature);
        if (leader.Combatant != null)
        {
            Buff(leader.Combatant.Stats, signature.Buffs, seconds);
        }

        if (signature.Stamina > 0f && leader.TryGetComponent(out PlayerStamina stamina))
        {
            stamina.Restore(stamina.Max * signature.Stamina * Power);
        }

        float heal = CompanionCallings.Sum(record, CompanionPickKind.SignatureHeal) * Power;
        if (heal > 0f && leader.Health != null)
        {
            leader.Health.Heal(leader.Health.MaxHealth * heal);
        }

        if ((signature.AlsoSelf || CompanionCallings.Has(record, CompanionPickKind.SignatureAlsoSelf)) && owner.TryGetComponent(out Combatant self))
        {
            Buff(self.Stats, signature.Buffs, seconds);
            if (heal > 0f && owner.TryGetComponent(out Damageable body))
            {
                body.Heal(body.MaxHealth * heal);
            }
        }

        LayOn(owner.transform.position, Radius(signature), signature);
        Show(signature, leader.transform.position, leader.transform.forward);
        return true;
    }

    private bool Reveal(CompanionSignature signature)
    {
        float range = signature.RevealRange * (1f + CompanionCallings.Sum(record, CompanionPickKind.SignatureRadius));
        float until = Time.time + Seconds(signature);
        // A wider reveal still running (the Hunter's Moon) stays, only lasting as long as the new one would: Raven's Mark firing by itself
        // as the fight began overwrote the stand's 80 m with its own 40 m (bug round 16).
        Vector3 apart = owner.transform.position - revealAt;
        apart.y = 0f;
        // Kept only where it already shows all the new one would (a Hunter's Moon 60 m back doesn't cover a Raven's Mark called here).
        if (Time.time < revealUntil && apart.magnitude + range <= revealRange)
        {
            revealUntil = Mathf.Max(revealUntil, until);
        }
        else
        {
            revealAt = owner.transform.position;
            revealRange = range;
            revealUntil = Mathf.Max(revealUntil, until);
            revealBy = this;
        }

        LayOn(owner.transform.position, signature.Radius, signature);
        Show(signature, owner.transform.position, owner.transform.forward);
        return true;
    }

    // The signature's own statuses and its picks' on every foe within reach of a place.
    private void LayOn(Vector3 at, float reach, CompanionSignature signature)
    {
        Extra.Clear();
        foreach (StatusEffectDefinition status in signature.Statuses)
        {
            if (status != null)
            {
                Extra.Add(status);
            }
        }

        CompanionCallings.StatusesOf(record, CompanionPickKind.SignatureStatus, Extra);
        if (Extra.Count == 0 || reach <= 0f || owner.Combatant == null)
        {
            return;
        }

        HitDetector.FindAround(at, reach, owner.Combatant.Faction, Everything, Found);
        foreach (HitDetector.Hit hit in Found)
        {
            if (hit.Target is Damageable foe && foe.Category == TargetCategory.Creature)
            {
                foreach (StatusEffectDefinition status in Extra)
                {
                    StatusEffects.Apply(foe, status, owner.Combatant);
                }
            }
        }

        Found.Clear();
    }

    private void AddNearest(Vector3 from, int count)
    {
        while (Aimed.Count < count)
        {
            MonsterAI best = null;
            float bestDistance = float.MaxValue;
            foreach (MonsterAI monster in owner.Threats)
            {
                float distance = monster != null && !Aimed.Contains(monster) ? Flat(monster.transform.position - from) : float.MaxValue;
                if (distance < bestDistance)
                {
                    best = monster;
                    bestDistance = distance;
                }
            }

            if (best == null)
            {
                return;
            }

            Aimed.Add(best);
        }
    }

    private void Buff(StatSheet sheet, IReadOnlyList<SkillStatBuff> given, float seconds)
    {
        if (sheet == null || given == null || given.Count == 0)
        {
            return;
        }

        // Called again, it is refreshed, not stacked.
        sheet.RemoveModifiersFrom(buffKey);
        foreach (SkillStatBuff buff in given)
        {
            sheet.AddModifier(new StatModifier(buff.stat, buff.op, buff.value > 0f ? buff.value * Power : buff.value, buffKey));
        }

        buffs.RemoveAll(entry => entry.sheet == sheet);
        buffs.Add((sheet, Time.time + seconds));
    }

    private void ExpireBuffs()
    {
        if (selfGuardUntil >= 0f && Time.time >= selfGuardUntil)
        {
            selfGuardUntil = -1f;
            selfGuard = 0f;
            if (owner.Combatant != null)
            {
                owner.Combatant.Stats.RemoveModifiersFrom(guardKey);
            }
        }

        for (int i = buffs.Count - 1; i >= 0; i--)
        {
            if (Time.time >= buffs[i].until || buffs[i].sheet == null)
            {
                buffs[i].sheet?.RemoveModifiersFrom(buffKey);
                buffs.RemoveAt(i);
            }
        }
    }

    private static void Show(CompanionSignature signature, Vector3 at, Vector3 aim)
    {
        if (signature.Look != null)
        {
            SkillFx.Release(signature.Look, at, aim.sqrMagnitude > 0.001f ? aim.normalized : Vector3.forward, null);
        }
    }

    private static Vector3 Flatten(Vector3 offset)
    {
        offset.y = 0f;
        return offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector3.forward;
    }

    private static float Flat(Vector3 offset)
    {
        offset.y = 0f;
        return offset.magnitude;
    }
}
