using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One good thing that happened while the player was away (the Keeper's view, Docs/ColonyModeResearch_2026-11-21.md §4.5, after
/// Darkest Dungeon's town events, only ever kind): on coming home from a raid, with a chance, one gift is drawn from those whose job
/// someone at home has; its item goes into the chests and its line heads the homecoming card. Lives at Resources/HomecomingSettings.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Settings/Homecoming Settings", fileName = "HomecomingSettings")]
public sealed class HomecomingSettings : GameSettings<HomecomingSettings>
{
    [Serializable]
    public sealed class Gift
    {
        [Tooltip("Someone at home with this job gives it (their name is {name} in the line).")]
        public JobDefinition job;
        public ItemDefinition item;
        [Min(1)] public int amount = 1;
        [TextArea(1, 3)] public string line = "{name} made something while you were away.";
        [Min(0f)] public float weight = 1f;
    }

    /// <summary>
    /// Someone met in a raid comes by the Haven's gate while the player is away, once (Docs/RaidEventsPlan_2026-11-26.md E4, the user's
    /// answer: a consequence may show at home, small and rare): the pedlar freed, the dairymaid brought out.
    /// </summary>
    [Serializable]
    public sealed class MarkVisit
    {
        [Tooltip("The journal mark that brings them (a raid choice's Set Mark).")]
        public string needsMark;
        [Tooltip("Set once they have come: never twice.")]
        public string doneMark;
        public ItemDefinition item;
        [Min(1)] public int amount = 1;
        [TextArea(1, 3)] public string line = "Someone you met out there came by the gate and left something.";
    }

    [Tooltip("Visits a raid's choices bring to the gate: the first one due comes, on the next homecoming.")]
    [SerializeField] private List<MarkVisit> visits = new List<MarkVisit>();

    public IReadOnlyList<MarkVisit> Visits => visits;

    [Tooltip("How likely a gift is on coming home from a raid.")]
    [SerializeField, Range(0f, 1f)] private float chance = 0.6f;
    [SerializeField] private List<Gift> gifts = new List<Gift>();
    [Tooltip("A raid shorter than this (seconds in it) brings no gift: turning straight back is no time away.")]
    [SerializeField, Min(0f)] private float minAwaySeconds = 180f;

    [Header("What the people say of the raid (a word in passing, once each homecoming)")]
    [Tooltip("About what the player carries that their work uses: {0} how many, {1} what, {2} their workplace.")]
    [SerializeField] private string[] broughtLines =
    {
        "\"{0} {1}? The {2} will be busy for a while.\"",
        "\"That's {1} you've got. Leave it in the chests and I'll put it to use at the {2}.\"",
        "\"{1}! Just what the {2} was short of.\"",
    };
    [Tooltip("When the player came home beaten, or pulled home by the portal as the raid ran out.")]
    [SerializeField] private string[] fellLines =
    {
        "\"You came back. That's the part that matters. The rest we can make again.\"",
        "\"Sit by the fire a while before the next one. The woods will wait.\"",
    };
    [Tooltip("From the one who went along on it.")]
    [SerializeField] private string[] alongLines =
    {
        "\"We made it back. I'll tell it better at the fire.\"",
        "\"My legs still think we're out there.\"",
    };

    [Header("Those still out there (MissingWords)")]
    [Tooltip("What is said at home of someone who is still missing, once each: the rescues in the order they come, then the rest. At most " +
             "one a homecoming, the first that is due.")]
    [SerializeField] private List<MissingWord> missing = new List<MissingWord>();

    public IReadOnlyList<MissingWord> Missing => missing;
    public float Chance => chance;
    public string[] BroughtLines => broughtLines;
    public string[] FellLines => fellLines;
    public string[] AlongLines => alongLines;
    public float MinAwaySeconds => minAwaySeconds;
    public IReadOnlyList<Gift> Gifts => gifts;
}

/// <summary>Draws the homecoming's gift (HomecomingSettings). Plain rules apart from the stash it fills; HomecomingTests.</summary>
public static class AwayGifts
{
    /// <summary>
    /// The gift's line (with what it gave) and its item put in the chests (what they can't take waits for <paramref name="home"/>'s
    /// portal: ItemDelivery.ToStores), or null when none comes: by chance, from the gifts whose job
    /// someone at home has (not one away with the player), weighted. <paramref name="roll"/> and <paramref name="pick"/> are 0-1.
    /// <paramref name="share"/> scales the chance: a quick raid gave them less time (RaidPacingSettings.TimeAwayShare).
    /// </summary>
    public static string Draw(HomecomingSettings settings, SettlementState home, StashStorage stash, float roll, float pick, ResidentDefinition away = null,
        float share = 1f, ICollection<ResidentDefinition> wereOut = null)
    {
        if (settings == null || home == null || stash == null || roll >= settings.Chance * share)
        {
            return null;
        }

        var open = new List<(HomecomingSettings.Gift gift, ResidentRecord who)>();
        float total = 0f;
        foreach (HomecomingSettings.Gift gift in settings.Gifts)
        {
            ResidentRecord who = gift != null && gift.item != null && gift.weight > 0f ? WithJob(home, gift.job, away, wereOut) : null;
            if (who != null)
            {
                open.Add((gift, who));
                total += gift.weight;
            }
        }

        float at = Mathf.Clamp01(pick) * total;
        foreach ((HomecomingSettings.Gift gift, ResidentRecord who) in open)
        {
            at -= gift.weight;
            if (at > 0f)
            {
                continue;
            }

            // All of it comes: what the full chests can't take is set down at the portal, and the line says so (people-v1: that share was
            // dropped unsaid, and chests with no room at all lost the gift).
            int setDown = ItemDelivery.ToStores(gift.item, gift.amount, stash.Items, home);
            PlaytestLogger.Note(PlaytestLog.CameHome, "Gift", gift.amount, gift.item.Id);
            string name = who.Resident != null ? who.Resident.DisplayName : "Someone";
            return $"{gift.line.Replace("{name}", name)} (+{gift.amount} {gift.item.DisplayName}{AlsoSetDown(setDown)})";
        }

        return null;
    }

    // ", 2 set down at the portal: the chests were full" after what came, or "".
    private static string AlsoSetDown(int pieces) => pieces > 0 ? ", " + ItemDelivery.SetDownWords(pieces) : "";

    /// <summary>The first visit due, into one's own Haven (GameSession.Home): see the overload.</summary>
    public static string Visit(HomecomingSettings settings, StashStorage stash, Func<string, bool> hasMark, Action<string> noteMark) =>
        Visit(settings, stash, GameSession.Home, hasMark, noteMark);

    /// <summary>
    /// The first visit due (its mark held, not yet come): its item put in the chests and its line, with what it left; the done mark
    /// noted. Null when none is due. What the chests can't take of it waits for <paramref name="home"/>'s portal. Plain apart from the
    /// stash, the home and the marks it is handed; HomecomingTests.
    /// </summary>
    public static string Visit(HomecomingSettings settings, StashStorage stash, SettlementState home, Func<string, bool> hasMark, Action<string> noteMark)
    {
        if (settings == null || stash == null || hasMark == null || noteMark == null)
        {
            return null;
        }

        foreach (HomecomingSettings.MarkVisit visit in settings.Visits)
        {
            if (visit == null || string.IsNullOrEmpty(visit.needsMark) || !hasMark(visit.needsMark)
                || (!string.IsNullOrEmpty(visit.doneMark) && hasMark(visit.doneMark)))
            {
                continue;
            }

            // What they leave goes in first: chests too full to take any of it, and they come again another time (the visit isn't spent on
            // nothing). Room for some, and the rest is set down at the portal, said in the line (people-v1: it was dropped unsaid).
            int given = visit.item != null ? stash.Items.Add(visit.item, visit.amount) : 0;
            if (visit.item != null && given <= 0)
            {
                continue;
            }

            int setDown = visit.item != null && given < visit.amount ? ItemDelivery.ToStores(visit.item, visit.amount - given, null, home) : 0;
            given += setDown;
            if (!string.IsNullOrEmpty(visit.doneMark))
            {
                noteMark(visit.doneMark);
            }

            PlaytestLogger.Note(PlaytestLog.CameHome, "Visit", given, visit.needsMark);
            return given > 0 ? $"{visit.line} (+{given} {visit.item.DisplayName}{AlsoSetDown(setDown)})" : visit.line;
        }

        return null;
    }

    private static ResidentRecord WithJob(SettlementState home, JobDefinition job, ResidentDefinition away, ICollection<ResidentDefinition> wereOut)
    {
        // Someone who was at home and at work meanwhile (not away on a foray, out at an outpost or along). Who was out is taken as the
        // raid ended (wereOut): once home, ResidentsOut no longer sees the parties and outposts the raid sent.
        foreach (ResidentRecord record in ResidentsOut.Working(home, away))
        {
            if (job != null && record.Job == job && (wereOut == null || !wereOut.Contains(record.Resident)))
            {
                return record;
            }
        }

        return null;
    }
}
