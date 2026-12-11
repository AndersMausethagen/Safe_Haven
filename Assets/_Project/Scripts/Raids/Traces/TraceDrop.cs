using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A land creature's Trace (map-plan step 1.5, the loop test): its kill can leave the land's Trace on its body with the rest of what it
/// carried (LootOnDeath asks it, IKillLootExtra). An elite's roll has the pity counter (RaidTraceRules › Sure After, per character:
/// RaidTraces.RollWithPity); a plain creature's has none. Added by LandCamp to the creatures it stands.
/// </summary>
[DisallowMultipleComponent]
[OnAFriendsCopy(CopyRule.Same, "personal loot: each game rolls its own Trace, as LootOnDeath rolls its own loot")]
public sealed class TraceDrop : MonoBehaviour, IKillLootExtra
{
    [Tooltip("The Trace it can leave.")]
    [SerializeField] private ItemDefinition trace;
    [Tooltip("The chance a kill leaves it.")]
    [SerializeField, Range(0f, 1f)] private float chance;
    [Tooltip("On: the pity counter holds (an elite's: sure after Raid Trace Rules › Sure After kills in a row without one).")]
    [SerializeField] private bool withPity;
    [Tooltip("Where it came from, for the playtest log: elite, camp.")]
    [SerializeField] private string source = "camp";

    public ItemDefinition Trace => trace;
    public float Chance => chance;
    public bool WithPity => withPity;

    public void Set(ItemDefinition item, float dropChance, bool pity, string from)
    {
        trace = item;
        chance = Mathf.Clamp01(dropChance);
        withPity = pity;
        source = from;
    }

    public void AddTo(List<ItemAmount> items)
    {
        if (trace == null || !trace.IsRaidTrace || items == null)
        {
            return;
        }

        RaidTraceRules rules = RaidTraceRules.Current;
        bool drops = withPity && rules != null
            ? RaidTraces.RollWithPity(GameSession.Progress, RaidTraces.PityKey(trace), chance, rules.SureAfter, Random.value)
            : Random.value < chance;
        if (!drops)
        {
            return;
        }

        items.Add(new ItemAmount(trace, 1));
        PlaytestLogger.Note(PlaytestLog.TraceFound, trace.Id, trace.RaidTrace.Tier, source);
    }
}
