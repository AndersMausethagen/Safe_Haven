using System.Collections.Generic;

/// <summary>
/// The portal's raid lines this character has heard (Docs/PortalRaidLines_2026-12-10.md, the user's answer 1 of 2026-12-10): each by its
/// id, with the raid it was heard on (JournalRecord.RaidsEver as it stood: the raids run before it). A heard line rests for the character's
/// next raids (PortalVoiceSettings › Rest Raids), so the portal speaks once or twice a raid, not at every moment. Each character's own
/// (CharacterProgress), kept like the portal's animal lines (BeastRoster.portalSaid) and saved by SaveMapper; a save from before it has
/// heard nothing. Plain C#, tested in PortalVoiceTests.
/// </summary>
public sealed class PortalLinesHeard
{
    private readonly Dictionary<string, int> heard = new Dictionary<string, int>();

    /// <summary>Every line heard, by id, with the raid it was last heard on.</summary>
    public IReadOnlyDictionary<string, int> All => heard;

    /// <summary>Notes the line <paramref name="id"/> heard on raid <paramref name="raid"/> (the raids run before it).</summary>
    public void Note(string id, int raid)
    {
        if (!string.IsNullOrEmpty(id))
        {
            heard[id] = raid;
        }
    }

    /// <summary>
    /// True while the line <paramref name="id"/> rests on raid <paramref name="raidNow"/>: it was heard on this raid or on one of the
    /// <paramref name="restRaids"/> before it. A count that went back (a save from elsewhere) frees it.
    /// </summary>
    public bool Rests(string id, int raidNow, int restRaids) =>
        !string.IsNullOrEmpty(id) && heard.TryGetValue(id, out int at) && raidNow >= at && raidNow - at <= restRaids;

    /// <summary>Takes on what a save had.</summary>
    public void Restore(IEnumerable<KeyValuePair<string, int>> saved)
    {
        heard.Clear();
        if (saved == null)
        {
            return;
        }

        foreach (KeyValuePair<string, int> line in saved)
        {
            Note(line.Key, line.Value);
        }
    }
}
