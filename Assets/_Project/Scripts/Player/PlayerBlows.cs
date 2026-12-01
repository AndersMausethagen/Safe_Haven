using UnityEngine;

/// <summary>
/// What a player's blow adds however it is delivered (a blade, an arrow, a staff's cast, a thrown weapon): a blow from the
/// shadows is a sure critical, and Ambush Damage adds to it; and what such a blow does to a creature caught unaware, for
/// Silent Takedown before the blow and as it lands. Every path asks here, so none forgets one (Docs/BugPatterns.md, guard 7:
/// thrown weapons had no sneak attack, the focus ring's takedown estimate left out Ambush Damage). ConventionTests keeps
/// PlayerProficiencies.CaughtUnaware and AmbushScale to this class.
/// </summary>
public static class PlayerBlows
{
    /// <summary>A blow by <paramref name="attacker"/> reaching <paramref name="target"/> from <paramref name="from"/>: true for a sure
    /// critical (<paramref name="forced"/> by the swing, a counter say, or the target caught unaware), with what Ambush Damage multiplies
    /// it by.</summary>
    public static bool FromTheShadows(Combatant attacker, IDamageable target, Vector3 from, bool forced, out float ambushScale) =>
        FromTheShadows(attacker, target, from, forced, false, out ambushScale);

    /// <summary>
    /// As above, for a blow that is <paramref name="ranged"/> or not. The local player's Sneaking techniques add to it: out of Mistborn's
    /// mist every blow is an ambush; Backstabber, any blow to a creature's back hits harder; Headshot, a ranged blow at a foe that isn't
    /// fighting them hits far harder and is sure to crit.
    /// </summary>
    public static bool FromTheShadows(Combatant attacker, IDamageable target, Vector3 from, bool forced, bool ranged, out float ambushScale)
    {
        MonsterAI monster = target is Component body && body != null && body.TryGetComponent(out MonsterAI found) ? found : null;
        bool mine = attacker != null && Player.Current != null && attacker.gameObject == Player.Current.gameObject;
        // An arrow's origin is along its flight, not the shooter: out of the mist it is judged by who shot it.
        bool unseen = mine && monster != null && Player.Current.Stealth != null && Player.Current.Stealth.HidesFrom(monster.KeenEyed);
        bool caught = unseen || PlayerProficiencies.CaughtUnaware(target, from);
        ambushScale = attacker == null ? 1f
            : unseen ? 1f + Mathf.Max(0f, attacker.Stats.Get(StatType.AmbushDamage))
            : PlayerProficiencies.AmbushScale(attacker.Stats, target, from);
        if (mine && monster != null)
        {
            ambushScale *= SneakingScale(monster, from, ranged, ref caught);
        }

        return forced || caught;
    }

    // Backstabber and Headshot (Sneaking 20), for the local player's blow at a creature.
    private static float SneakingScale(MonsterAI monster, Vector3 from, bool ranged, ref bool caught)
    {
        TechniqueSettings rules = TechniqueSettings.Current;
        float scale = 1f;
        if (Techniques.Has(PerkTechnique.Backstabber)
            && StrikeRules.IsBehind(monster.transform.position, monster.transform.forward, from, CombatTechniqueSettings.Current.BackstabArc))
        {
            scale *= rules.Backstabber;
            Techniques.Used(PerkTechnique.Backstabber);
        }

        if (ranged && Techniques.Has(PerkTechnique.Headshot) && (caught || monster.IsOffGuard))
        {
            scale *= rules.Headshot;
            caught = true;
            Techniques.Used(PerkTechnique.Headshot);
        }

        return scale;
    }

    /// <summary>Whether a blow from <paramref name="from"/> would catch <paramref name="target"/> unaware (what outlines and the focus
    /// ring show).</summary>
    public static bool CatchesUnaware(IDamageable target, Vector3 from) => PlayerProficiencies.CaughtUnaware(target, from)
        // Out of Mistborn's mist, every creature whose eyes it fools is caught unaware.
        || (target is Component body && body != null && body.TryGetComponent(out MonsterAI monster) && Player.Current != null
            && Player.Current.Stealth != null && Player.Current.Stealth.HidesFrom(monster.KeenEyed));

    /// <summary>
    /// What <paramref name="attack"/> does to <paramref name="body"/> caught unaware: as the blow leaves the hand (no lucky critical),
    /// times <paramref name="multiplier"/> (the swing's, with the Melee skill and Ambush Damage), through its defenses, and as much
    /// more as being caught unaware adds (Perception Settings › Ambush Damage Taken, which the blow is judged by as it lands).
    /// </summary>
    public static float UnawareBlowWorth(Combatant attacker, Damageable body, AttackDefinition attack, float weaponDamage, float multiplier)
    {
        if (attacker == null || body == null || attack == null || !body.TryGetComponent(out Combatant theirs))
        {
            return 0f;
        }

        float outgoing = DamageCalculator.CalculateOutgoing(attacker.Stats, attacker.Rules, attack, weaponDamage, body.Category, 1f, out _) * multiplier
            * DamageCalculator.DealtScale(attacker, body.Category);
        return DamageCalculator.Mitigate(outgoing, attack.DamageType, StrikeKindExtensions.Of(attacker, attack), theirs.Stats, theirs.Rules)
            * PerceptionSettings.Current.AmbushDamageTaken * body.StatusTakenScale;
    }
}
