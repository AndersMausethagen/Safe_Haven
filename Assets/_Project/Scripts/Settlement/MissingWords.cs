using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What someone at home says of one who is still out there, on the homecoming card, once each (Docs/AfterHeartrootAndKeepersView_2026-12-12.md
/// §6: the story can run on past the people, eight rescues left to the end). Two kinds: a word that comes once a quest is done (Bjarne
/// of Tor, once the road north is told), and one that comes after a rescue has been passed by on so many expeditions. Data in
/// HomecomingSettings.
/// </summary>
[Serializable]
public sealed class MissingWord
{
    [Tooltip("What it is remembered by, once said. Never change it.")]
    public string id;
    [Tooltip("Whose rescue it is of: said only while that rescue's quest is under way. Empty: whoever is next on the road home, as the " +
             "other words' rescues have it ({next} in the line).")]
    public RaidRumourDefinition rescue;
    [Tooltip("Who says it: they must be home. Empty: nobody in particular.")]
    public ResidentDefinition says;
    [Tooltip("Not before this quest is done. Empty: no matter.")]
    public QuestDefinition after;
    [Tooltip("Said once the player has come home this many times from raids where the one sought could not be found. 0: at the first " +
             "homecoming.")]
    [Min(0)] public int passedBy;
    [Tooltip("The card's line. {next}: the one who is next, or what has to be done before they can be looked for.")]
    [TextArea(1, 3)] public string line;
}

/// <summary>The rules of <see cref="MissingWord"/>. What has been said, and how often someone was passed by, are marks in the journal
/// (JournalRecord.NoteNoticed), so they are kept with the character. Plain, for tests.</summary>
public static class MissingWords
{
    private const string Mark = "missing:";

    /// <summary>The next person on the road home, as <paramref name="words"/> have them in order: the first rescue whose person isn't home
    /// though the one before is. Null when none is left.</summary>
    public static RaidRumourDefinition Next(IReadOnlyList<MissingWord> words, IHavenView home)
    {
        foreach (MissingWord word in words)
        {
            if (word != null && word.rescue != null && IsNext(word.rescue, home))
            {
                return word.rescue;
            }
        }

        return null;
    }

    private static bool IsNext(RaidRumourDefinition rescue, IHavenView home) =>
        rescue.Seeks != null && !home.HasResident(rescue.Seeks) && (rescue.AfterHome == null || home.HasResident(rescue.AfterHome));

    /// <summary>
    /// Home from a raid: the word to say now, or null. <paramref name="foundThere"/> tells whether a rescue could have been found on the raid
    /// just gone; one that couldn't was passed by, which is counted here. The word is marked as said.
    /// </summary>
    public static string Tell(IReadOnlyList<MissingWord> words, IHavenView home, QuestLog quests, JournalRecord journal, Func<RaidRumourDefinition, bool> foundThere)
    {
        if (words == null || home == null || quests == null || journal == null)
        {
            return null;
        }

        CountPassedBy(words, home, quests, journal, foundThere);
        foreach (MissingWord word in words)
        {
            if (word == null || string.IsNullOrEmpty(word.id) || string.IsNullOrEmpty(word.line) || journal.HasNoticed(Mark + word.id)
                || (word.says != null && home.Find(word.says) == null)
                || (word.after != null && quests.StatusOf(word.after) != QuestStatus.Completed))
            {
                continue;
            }

            RaidRumourDefinition next = word.rescue != null ? word.rescue : Next(words, home);
            if (next == null || !IsNext(next, home) || (word.rescue != null && !UnderWay(next, quests))
                || (word.passedBy > 0 && !journal.HasNoticed(PassedMark(next, word.passedBy))))
            {
                continue;
            }

            journal.NoteNoticed(Mark + word.id);
            return word.line.Replace("{next}", NextWords(next, quests));
        }

        return null;
    }

    private static bool UnderWay(RaidRumourDefinition rescue, QuestLog quests) =>
        rescue.WhileQuest == null || quests.StatusOf(rescue.WhileQuest) == QuestStatus.Active;

    private static string PassedMark(RaidRumourDefinition rescue, int times) => $"{Mark}{rescue.Id}:passed:{times}";

    // One mark for each time, up to what the words ask: the journal keeps marks, not numbers.
    private static void CountPassedBy(IReadOnlyList<MissingWord> words, IHavenView home, QuestLog quests, JournalRecord journal, Func<RaidRumourDefinition, bool> foundThere)
    {
        RaidRumourDefinition next = Next(words, home);
        if (next == null || !UnderWay(next, quests) || foundThere == null || foundThere(next))
        {
            return;
        }

        int most = 0;
        foreach (MissingWord word in words)
        {
            most = word != null && word.rescue == next ? Mathf.Max(most, word.passedBy) : most;
        }

        for (int times = 1; times <= most; times++)
        {
            if (journal.NoteNoticed(PassedMark(next, times)))
            {
                return;
            }
        }
    }

    // Their name once their rescue is under way (its quest says it too); before that, the quest that must come first.
    private static string NextWords(RaidRumourDefinition next, QuestLog quests)
    {
        if (UnderWay(next, quests))
        {
            return next.WhileQuest == null ? $"{next.Seeks.DisplayName} is next." : $"{next.Seeks.DisplayName} is next ({next.WhileQuest.DisplayName}).";
        }

        foreach (QuestDefinition first in next.WhileQuest.Prerequisites)
        {
            if (first != null && quests.StatusOf(first) != QuestStatus.Completed)
            {
                return $"First: {first.DisplayName}.";
            }
        }

        return $"Next: {next.WhileQuest.DisplayName}.";
    }
}
