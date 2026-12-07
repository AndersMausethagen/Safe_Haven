using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// What the message feed has said, kept after its lines fade (UI gap F6, the UI review of 2026-12-07; WoW's chat log, D4's notifications):
/// the last <see cref="Most"/> messages with their picture and when they came, read in the journal's Messages tab. A pickup that adds to
/// its line ("+5 Oak Wood") is one entry, brought up to date. For this session only: what matters for longer is in the Haven's log.
/// </summary>
public static class MessageHistory
{
    public const int Most = 60;

    public struct Entry
    {
        public string Text;
        public MessageKind Kind;
        public Sprite Icon;
        public float At;
        public object Key;
        /// <summary>Its own number, kept as older ones drop off (the journal keeps its choice by it).</summary>
        public int Id;
    }

    // A line the feed is still adding to may have had others come after it: looked for this far back, while it is this fresh.
    private const int MergeBack = 6;
    private const float MergeSeconds = 12f;
    private static int nextId;

    private static readonly List<Entry> entries = new List<Entry>();
    private static readonly Regex Tags = new Regex("<[^>]+>");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        entries.Clear();
        nextId = 0;
    }

    /// <summary>Oldest first.</summary>
    public static IReadOnlyList<Entry> Entries => entries;

    /// <summary>Notes a message; one with the same <paramref name="key"/> as the newest is brought up to date instead.</summary>
    public static void Note(string text, MessageKind kind, Sprite icon = null, object key = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var entry = new Entry { Text = text, Kind = kind, Icon = icon, At = Time.unscaledTime, Key = key };
        // The feed's "+2 Oak Wood" grown to "+5" with another message between: the one entry brought up to date, not a second "+5"
        // under the "+2" that read as seven.
        for (int i = entries.Count - 1; key != null && i >= 0 && i >= entries.Count - MergeBack; i--)
        {
            if (Equals(entries[i].Key, key) && entry.At - entries[i].At < MergeSeconds)
            {
                entry.Id = entries[i].Id;
                entries[i] = entry;
                return;
            }
        }

        entry.Id = nextId++;

        entries.Add(entry);
        if (entries.Count > Most)
        {
            entries.RemoveAt(0);
        }
    }

    /// <summary>The journal's Messages page: newest first, each with its picture and how long ago.</summary>
    public static List<HavenShelf> Shelves(out string summary)
    {
        var shelf = new HavenShelf("This session");
        UIStyle style = UIStyle.Current;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            Entry entry = entries[i];
            string plain = Tags.Replace(entry.Text, "");
            shelf.Entries.Add(new HavenEntry
            {
                Key = entry.Id,
                Name = plain,
                Line = Ago(Time.unscaledTime - entry.At),
                Icon = entry.Icon != null ? entry.Icon : style.Icon(entry.Kind == MessageKind.Warning ? "Cross" : entry.Kind == MessageKind.Gain ? "Bags" : "Spark"),
                IconTint = entry.Icon != null ? (Color?)null : entry.Kind == MessageKind.Warning ? style.Warning : style.Accent,
                State = entry.Kind == MessageKind.Warning ? HavenEntryState.Attention : HavenEntryState.Good,
                Description = "", // the line says it all; the detail shows it as its title
            });
        }

        summary = entries.Count == 0 ? "Nothing said yet this session." : $"The last {entries.Count} things the game told you, newest first.";
        return new List<HavenShelf> { shelf };
    }

    /// <summary>"just now", "3 min ago", "1 h ago". Pure, for tests.</summary>
    public static string Ago(float seconds) =>
        seconds < 45f ? "just now" : seconds < 3600f ? $"{Mathf.Max(1, Mathf.RoundToInt(seconds / 60f))} min ago" : $"{Mathf.RoundToInt(seconds / 3600f)} h ago";
}
