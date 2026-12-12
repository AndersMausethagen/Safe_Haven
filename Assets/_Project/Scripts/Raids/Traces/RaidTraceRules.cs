using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A home scene's word that its lands find the ways into the Mist (map-plan step 1.5, the loop test): each raid listed here opens
/// only with a Trace of the chosen tier in the bag (RaidTraces). Raids not listed keep the rules they had. A scene without this
/// component (the live Haven, for now) asks for no Trace. The ward's gate stays beside it until the lands hold a source for every way
/// (Docs/WorldAndRaidsResearch_2026-12-11.md §7: nothing is taken away before its replacement exists); then Ways Replace The Ward says so.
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
        [Tooltip("Ways the portal keeps open on its own for a while (the progression plan of 2026-12-12): once a Trace has been followed " +
                 "there, the way stands without one until a quest is done, so a fall on a story's first way never sends the player to look again.")]
        public List<Imprint> imprints = new List<Imprint>();
    }

    /// <summary>A way the portal remembers: it stands in for a plain Trace that is missing, and gives no tale and no thing.</summary>
    [Serializable]
    public sealed class Imprint
    {
        [Range(1, Tiers.Max)] public int tier = 1;
        [Tooltip("The way is remembered until this quest is done (Bring Ingrid Home, The Toll).")]
        public QuestDefinition until;
    }

    [Tooltip("The raids that open only with a Trace here.")]
    [SerializeField] private List<Entry> raids = new List<Entry>();
    [Tooltip("The pity counter: this many kills of a land's elites in a row always leave its Trace, the last one for sure (4: three without, " +
             "then the fourth drops it; per character, per raid and tier). Path of Exile 2's key drought is the lesson.")]
    [SerializeField, Min(1)] private int sureAfter = 4;
    [Tooltip("On: the ways take over the ward's gate here. The raids listed above ask for their Trace and the gear, and a boss's first fight " +
             "for its story and the gear; neither asks for a ward level. Rematches and raids not listed still do. Only where every tier has a " +
             "source that can be reached.")]
    [SerializeField] private bool waysReplaceTheWard;

    /// <summary>The rules of the scene open now, or null where no raid asks for a Trace.</summary>
    public static RaidTraceRules Current { get; private set; }

    public int SureAfter => sureAfter;
    public bool WaysReplaceTheWard => waysReplaceTheWard;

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

    /// <summary>Whether the ways answer for <paramref name="raid"/> in the ward's place (Ways Replace The Ward): a raid listed here, or a
    /// boss not yet <paramref name="beaten"/>, whose own story is its door.</summary>
    public bool TakesOverTheWard(RaidDefinition raid, bool beaten) =>
        waysReplaceTheWard && raid != null && (raid.IsEncounter ? !beaten : Asks(raid));

    /// <summary>The imprint that keeps <paramref name="raid"/>'s way at <paramref name="tier"/> open, or null: a Trace has been followed there
    /// by this character (<see cref="RaidTraces.NoteFollowed"/>) and its quest isn't done.</summary>
    public Imprint ImprintOf(RaidDefinition raid, int tier, CharacterProgress progress, QuestLog quests)
    {
        Entry entry = EntryFor(raid);
        if (entry == null || progress == null || quests == null || !RaidTraces.HasFollowed(progress, raid, tier))
        {
            return null;
        }

        foreach (Imprint imprint in entry.imprints)
        {
            if (imprint != null && imprint.tier == tier && imprint.until != null && quests.StatusOf(imprint.until) != QuestStatus.Completed)
            {
                return imprint;
            }
        }

        return null;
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
