using UnityEngine;

/// <summary>
/// Fighting a crowd rather than running from it (combat review 2026-12-03): a kill with a crowd still on the player gives momentum
/// back, some stamina and health and a moment the next blow won't flinch them (B11; Doom's Glory Kills are the model: the reward is
/// in the fight), and a chain's finishing blow wears the poise of every creature in its arc, not only those it strikes (B12).
/// Numbers in CombatTechniqueSettings (Momentum, Cleaving Finisher). Part of PlayerCombat, in its own file.
/// </summary>
public sealed partial class PlayerCombat
{
    private void OnAnyDied(Damageable victim, DamageInfo damage)
    {
        // Not while downed in co-op: a kill there would heal the player up past the rise that needs a friend (review 2026-12-03).
        if (victim == null || combatant == null || damage.Source != combatant || health == null || !health.IsAlive || CoopDowned.IsDown
            || !victim.TryGetComponent(out MonsterAI _))
        {
            return;
        }

        CombatTechniqueSettings rules = Rules;
        // The one just killed no longer engages: the crowd is the others, and it.
        int crowd = MonsterAI.CountAt(health, transform.position, rules.CrowdRadius) + 1;
        if (!CrowdMomentum.Earns(crowd, rules.MomentumCrowd))
        {
            return;
        }

        if (stamina != null)
        {
            stamina.Restore(stamina.Max * rules.MomentumStamina);
        }

        health.Heal(health.MaxHealth * rules.MomentumHealth);
        flinchGraceUntil = Mathf.Max(flinchGraceUntil, Time.time + rules.MomentumFlinchGuard);
    }

    private readonly System.Collections.Generic.List<MonsterAI> cleaveStruck = new System.Collections.Generic.List<MonsterAI>();

    // A finisher's arc: those it struck take its blow; every other creature fighting the player inside its reach and arc has
    // Finisher Cleave Poise of its poise worn.
    private void CleaveWithFinisher(Vector3 origin, Vector3 direction, AttackDefinition attack, float poise,
        System.Collections.Generic.List<HitDetector.Hit> struck)
    {
        float share = Rules.FinisherCleavePoise;
        if (share <= 0f || attack == null || poise <= 0f || health == null)
        {
            return;
        }

        cleaveStruck.Clear();
        foreach (HitDetector.Hit hit in struck)
        {
            if (hit.Target is Component body && body != null && body.TryGetComponent(out MonsterAI monster))
            {
                cleaveStruck.Add(monster);
            }
        }

        MonsterAI.WearPoiseInArc(health, origin, direction, attack.Range, attack.Arc, poise * share, cleaveStruck);
    }

    /// <summary>The rule, kept pure for tests.</summary>
    public static class CrowdMomentum
    {
        public static bool Earns(int crowd, int crowdAtLeast) => crowdAtLeast > 0 && crowd >= crowdAtLeast;
    }
}
