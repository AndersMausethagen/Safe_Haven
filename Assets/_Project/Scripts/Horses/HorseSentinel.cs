using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sentinel (Docs/TamingResearch_2026-12-05.md §4): a horse of the player's at HorseSettings › Sentinel Bond, ridden or near them, snorts
/// toward a creature within Sentinel Reach that hasn't noticed anyone yet (idle, asleep or only looking about), before the rider sees it:
/// the creature shows on the minimap for Sentinel Seconds and the message says which way. Each creature once. Plain C#, owned and
/// ticked by its Horse.
/// </summary>
public sealed class HorseSentinel
{
    private const float Every = 0.5f;
    private readonly Horse horse;
    private readonly HashSet<MonsterAI> warned = new HashSet<MonsterAI>();
    private float next;

    public HorseSentinel(Horse horse) => this.horse = horse;

    /// <summary>True when a horse at this bond watches for its rider.</summary>
    public static bool Watches(float bond, HorseSettings settings) => bond >= settings.SentinelBond;

    /// <summary>True for a creature a sentinel horse warns of: alive, of the enemy, and not yet after anyone.</summary>
    public static bool Unnoticing(MonsterAI.State state) => state == MonsterAI.State.Idle || state == MonsterAI.State.Investigating || state == MonsterAI.State.Returning;

    public void Tick()
    {
        if (Time.time < next)
        {
            return;
        }

        next = Time.time + Every;
        HorseSettings settings = HorseSettings.Current;
        Player player = Player.Current;
        if (player == null || horse.IsPuppet || !horse.IsTamed || !horse.IsMine || !horse.IsAlive || horse.IsStabled
            || !Watches(horse.CurrentBond(), settings))
        {
            return;
        }

        bool near = horse.Rider != null || (player.transform.position - horse.transform.position).sqrMagnitude <= settings.SentinelNear * settings.SentinelNear;
        if (!near)
        {
            return;
        }

        // A horse that lives long at home meets many creatures: the gone ones are let go.
        if (warned.Count > 32)
        {
            warned.RemoveWhere(creature => creature == null || creature.CurrentState == MonsterAI.State.Dead);
        }

        float reach = settings.SentinelReach * settings.SentinelReach;
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || warned.Contains(creature) || !Unnoticing(creature.CurrentState)
                || (creature.transform.position - horse.transform.position).sqrMagnitude > reach
                || !creature.TryGetComponent(out Combatant side) || side.Faction != Faction.Enemy)
            {
                continue;
            }

            warned.Add(creature);
            MinimapSightings.Show(creature, settings.SentinelSeconds);
            if (horse.Definition != null && horse.Definition.Snort != null)
            {
                AudioManager.Play(horse.Definition.Snort, horse.transform.position);
            }

            string way = RumourWay.CompassPoint(creature.transform.position - horse.transform.position);
            GameMessages.Post($"{horse.HorseName} snorts toward the {way}: something is there.", MessageKind.Warning);
            return;
        }
    }
}
