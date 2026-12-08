using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Briar Ward's oath (Docs/HavenOaths_2026-12-08.md), with the thornwarden's grove standing (HavenOaths.TierIn):
/// <list type="bullet">
/// <item>In a breach, each attacker that crosses the ward is caught once in its thorns (OathSettings › Briar Snare: a hold and a bleed),
/// as Watch looks over the war band each second (WardBreachDirector).</item>
/// <item>The grove grows Briar Seeds while the player is away, into the stash at the homecoming, up to Seeds A Tier for each of its tiers.
/// A seed used (RaidOathPowers.UseItem) bursts into a ring of thorns round the player that catches everything hostile in it (Seed
/// Snare), in a raid or a breach: an escape or an ambush.</item>
/// </list>
/// Plain rules over the breach's attackers; nothing saved but the seeds themselves.
/// </summary>
public static class BriarWard
{
    /// <summary>Seeds the grove keeps ready, by its tier.</summary>
    public const int SeedsATier = 2;

    /// <summary>Marks an attacker the ward's thorns have caught this breach, so each is caught once.</summary>
    private sealed class Caught : MonoBehaviour
    {
    }

    /// <summary>True while the player's own Haven has the grove (sworn and raised).</summary>
    public static bool Stands(SettlementState home) => HavenOaths.TierIn(home, OathSettings.BriarWard, HavenSettings.Current) > 0;

    /// <summary>Catches each of <paramref name="attackers"/> once as it comes inside the ward.</summary>
    public static void Watch(IReadOnlyList<MonsterAI> attackers, HomePortal portal)
    {
        StatusEffectDefinition snare = OathSettings.Current.BriarSnare;
        if (portal == null || snare == null || HavenVisit.IsVisiting || !Stands(GameSession.Home))
        {
            return;
        }

        float reach = portal.WardRadius;
        Vector3 centre = portal.transform.position;
        foreach (MonsterAI ai in attackers)
        {
            if (ai == null || ai.CurrentState == MonsterAI.State.Dead || ai.GetComponent<Caught>() != null || !Inside(ai.transform.position, centre, reach))
            {
                continue;
            }

            ai.gameObject.AddComponent<Caught>();
            if (ai.TryGetComponent(out Damageable body))
            {
                StatusEffects.Apply(body, snare, null);
                Effect(ai.transform.position, 0.6f);
            }
        }
    }

    /// <summary>True when <paramref name="at"/> is within <paramref name="reach"/> of <paramref name="centre"/> on the ground. Pure, for tests.</summary>
    public static bool Inside(Vector3 at, Vector3 centre, float reach)
    {
        Vector2 offset = new Vector2(at.x - centre.x, at.z - centre.z);
        return offset.sqrMagnitude <= reach * reach;
    }

    /// <summary>A Briar Seed bursting round <paramref name="user"/>: everything hostile within Seed Radius is caught.</summary>
    public static bool Burst(GameObject user)
    {
        OathSettings settings = OathSettings.Current;
        if (user == null || settings.SeedSnare == null)
        {
            return false;
        }

        Vector3 at = user.transform.position;
        user.TryGetComponent(out Combatant by);
        var seen = new HashSet<MonsterAI>();
        foreach (Collider hit in Physics.OverlapSphere(at, settings.SeedRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            MonsterAI ai = hit.GetComponentInParent<MonsterAI>();
            if (ai == null || !seen.Add(ai) || ai.CurrentState == MonsterAI.State.Dead || !ai.TryGetComponent(out Damageable body))
            {
                continue;
            }

            StatusEffects.Apply(body, settings.SeedSnare, by);
        }

        Effect(at, 1f);
        GameMessages.Post(seen.Count > 0 ? $"Thorns burst up and catch {seen.Count}." : "Thorns burst up round you.", MessageKind.Gain);
        return true;
    }

    private static void Effect(Vector3 at, float size)
    {
        OathSettings settings = OathSettings.Current;
        AudioManager.Play(settings.BriarSound, at);
        if (settings.BriarEffect != null)
        {
            GameObject made = Object.Instantiate(settings.BriarEffect, at, Quaternion.identity);
            made.transform.localScale *= size;
            Object.Destroy(made, 5f);
        }
    }

    /// <summary>How many seeds the grove adds to make <paramref name="had"/> up to its store at <paramref name="tier"/>. Pure, for tests.</summary>
    public static int SeedsGrown(int tier, int had) => tier <= 0 ? 0 : Mathf.Max(0, tier * SeedsATier - had);

    /// <summary>The homecoming: the grove's seeds into the stash, up to its store counting those in the stash and the bag both (so
    /// carrying them doesn't make room for more). A line for the homecoming card, or null.</summary>
    public static string GrowSeeds(SettlementState home, StashStorage stash)
    {
        ItemDefinition seed = OathSettings.Current.BriarSeed;
        int tier = HavenOaths.TierIn(home, OathSettings.BriarWard, HavenSettings.Current);
        if (seed == null || stash == null || tier <= 0)
        {
            return null;
        }

        int carried = Player.Current != null && Player.Current.TryGetComponent(out ItemInventory bag) ? bag.Container.Count(seed) : 0;
        int grown = SeedsGrown(tier, stash.Items.Count(seed) + carried);
        int added = grown > 0 ? stash.Items.Add(seed, grown) : 0;
        return added > 0 ? $"The briar grove put by {added} {seed.DisplayName}{(added == 1 ? "" : "s")}." : null;
    }
}
