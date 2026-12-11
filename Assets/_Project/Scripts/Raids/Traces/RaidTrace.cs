using System;
using UnityEngine;

/// <summary>
/// What makes an item a Trace (Docs/WorldAndRaidsResearch_2026-12-11.md §4.1, the user's answers of 2026-12-11): something of a place
/// that the portal can follow into the Mist. Where the home scene's <see cref="RaidTraceRules"/> ask for one, the raid it names opens at
/// its tier only with a Trace in the bag. The Trace is used up when the raid starts, as a rune is, and given back if the way doesn't open.
/// Where it was found sets the raid's tale: a rumour that comes up on top of the run's own and, for a darker Trace, a rule on the run.
/// </summary>
[Serializable]
public sealed class RaidTrace
{
    [Tooltip("The raid it opens. Empty: the item is no Trace.")]
    [SerializeField] private RaidDefinition raid;
    [Tooltip("The tier it opens (I = 1).")]
    [SerializeField, Range(1, Tiers.Max)] private int tier = 1;
    [Tooltip("Where it comes from, told in the briefing: \"from the old den in the woods east of the Haven\".")]
    [SerializeField] private string origin;
    [Tooltip("The raid's tale: a rumour from that raid's Raid Rumours pool, which comes up on top of the run's own when it still can " +
             "(the person sought not yet home, no hound yet for the den's pups). The hour and the extractions it waits for don't hold a tale back. " +
             "Empty: none.")]
    [SerializeField] private RaidRumourDefinition tale;
    [Tooltip("A darker Trace's rule on the run: a harder raid with more loot, like Hades' Heat. Empty: none.")]
    [SerializeField] private RaidModifierDefinition darkness;

    public RaidDefinition Raid => raid;
    public int Tier => tier;
    public string Origin => origin;
    public RaidRumourDefinition Tale => tale;
    public RaidModifierDefinition Darkness => darkness;

    /// <summary>A plain Trace: no tale and no darkness, only the way in.</summary>
    public bool IsPlain => tale == null && darkness == null;

    /// <summary>Whether it opens <paramref name="destination"/> at <paramref name="atTier"/>.</summary>
    public bool Opens(RaidDefinition destination, int atTier) => raid != null && raid == destination && tier == atTier;
}
