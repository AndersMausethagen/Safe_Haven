using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A home scene's word that its lands find the ways into the Mist (map-plan step 1.5, the loop test): each raid listed here opens
/// only with a Trace of the chosen tier in the bag (RaidTraces). Raids not listed keep the rules they had. A scene without this
/// component (the live Haven, for now) asks for no Trace. The ward's gate stays beside it until Ways replace it
/// (Docs/WorldAndRaidsResearch_2026-12-11.md §7: nothing is taken away before its replacement exists).
/// </summary>
[DisallowMultipleComponent]
public sealed class RaidTraceRules : MonoBehaviour
{
    [Serializable]
    public sealed class Entry
    {
        [Tooltip("A raid that asks for a Trace here.")]
        public RaidDefinition raid;
        [Tooltip("Where its Traces are found, told in the briefing when the bag holds none: \"in the woods east of the Haven\".")]
        [TextArea] public string whereToLook;
    }

    [Tooltip("The raids that open only with a Trace here.")]
    [SerializeField] private List<Entry> raids = new List<Entry>();
    [Tooltip("The pity counter: this many kills of a land's elites in a row always leave its Trace, the last one for sure (4: three without, " +
             "then the fourth drops it; per character, per raid and tier). Path of Exile 2's key drought is the lesson.")]
    [SerializeField, Min(1)] private int sureAfter = 4;

    /// <summary>The rules of the scene open now, or null where no raid asks for a Trace.</summary>
    public static RaidTraceRules Current { get; private set; }

    public int SureAfter => sureAfter;

    // Entering Play doesn't reload scripts in this project.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    /// <summary>Whether <paramref name="raid"/> opens only with a Trace here.</summary>
    public bool Asks(RaidDefinition raid) => EntryFor(raid) != null;

    /// <summary>Where the raid's Traces are found, or null.</summary>
    public string WhereToLook(RaidDefinition raid)
    {
        Entry entry = EntryFor(raid);
        return entry != null && !string.IsNullOrWhiteSpace(entry.whereToLook) ? entry.whereToLook : null;
    }

    private Entry EntryFor(RaidDefinition raid)
    {
        if (raid == null)
        {
            return null;
        }

        foreach (Entry entry in raids)
        {
            if (entry != null && entry.raid == raid)
            {
                return entry;
            }
        }

        return null;
    }
}
