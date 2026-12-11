using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What one creature knows beyond its kind (<see cref="MonsterAI.Learned"/>): a Lost One's rank (LostOneRules.MovesLearned; the user,
/// 2026-12-10: ranks add moves, not health). Each is a floor on its kind's own, so it never knows less than its body, and none waits for
/// the raid's tier: 0 (the default) changes nothing. Read by the same rules that roll its strikes, book what they cost and raise its guard
/// (<see cref="MonsterAttacks.ComboChance"/>, <see cref="MonsterAttacks.HoldChance"/>, <see cref="MonsterAI.GuardNeeds"/>,
/// <see cref="MonsterAI.ArrowDodgeChance"/>), and by <see cref="CreatureRepertoire"/>. Set on the host's creature only: a friend's copy
/// plays its strikes, guard and steps as the host's creature chose them.
/// </summary>
public readonly struct LearnedMoves
{
    public LearnedMoves(float holdChance, float comboChance, float arrowDodge, int guardAfterBlows)
    {
        HoldChance = Mathf.Clamp01(holdChance);
        ComboChance = Mathf.Clamp01(comboChance);
        ArrowDodge = Mathf.Clamp01(arrowDodge);
        GuardAfterBlows = Mathf.Max(0, guardAfterBlows);
    }

    /// <summary>The least chance it holds a close wind-up before letting the blow go: a roll on reflex comes too soon.</summary>
    public float HoldChance { get; }

    /// <summary>The least chance it goes on into a close strike's follow-ups, at any tier.</summary>
    public float ComboChance { get; }

    /// <summary>The least chance it steps aside from a bow held on it past the perfect release.</summary>
    public float ArrowDodge { get; }

    /// <summary>
    /// Light blows within its Guard Within that make it raise its weapon, at any tier, when fewer than its kind's. Only for a body that
    /// guards at all (Guard After Blows above 0). 0: its kind's.
    /// </summary>
    public int GuardAfterBlows { get; }

    /// <summary>Nothing beyond its kind.</summary>
    public static LearnedMoves None => default;
}

/// <summary>
/// What a creature can do in a fight at a raid's tier, as named amounts where more is more (a move it knows: 1; how often it strings or
/// holds a strike; how readily it guards or steps aside), each worked out by the very rule the creature fights by. Pure, for tests and
/// the designer: two creatures of one body compare move by move (a Lost One's rank must know more than the rank below at every tier).
/// </summary>
public static class CreatureRepertoire
{
    /// <param name="raidTier">The raid's tier (0 out of one).</param>
    /// <param name="tierBonus">Tiers above the raid's it fights at (<see cref="MonsterAI.MoveTierBonus"/>).</param>
    /// <param name="elite">An elite (a Lost One is one): never open while striking, so it never flanks.</param>
    public static Dictionary<string, float> Of(MonsterDefinition definition, int raidTier, int tierBonus, LearnedMoves learned, bool elite)
    {
        var moves = new Dictionary<string, float>();
        if (definition == null)
        {
            return moves;
        }

        int tier = MonsterAttacks.KnownTier(raidTier, tierBonus);
        for (int i = 0; i < definition.Attacks.Count; i++)
        {
            MonsterAttack action = definition.Attacks[i];
            if (action == null || action.attack == null)
            {
                continue;
            }

            string name = $"{i}: {action.attack.name}";
            bool known = action.KnownAt(tier);
            moves[name] = known ? 1f : 0f;
            moves[name + ", follow-ups"] = known ? MonsterAttacks.ComboChance(action, tier, 0f, learned) : 0f;
            moves[name + ", held wind-up"] = known ? MonsterAttacks.HoldChance(action, 0f, learned) : 0f;
        }

        int needs = MonsterAI.GuardNeeds(definition, learned);
        moves["weapon guard"] = GuardRules.RaisesGuard(needs, needs, tier, MonsterAI.GuardFromTier(definition, learned)) ? 1f / needs : 0f;
        moves["flank"] = MonsterAI.FlanksAt(definition, tier, elite) ? 1f : 0f;
        moves["whiff punish"] = tier >= MonsterAI.WhiffPunishFromTier ? 1f : 0f;
        moves["arrow side step"] = MonsterAI.ArrowDodgeChance(definition, learned);
        return moves;
    }
}
