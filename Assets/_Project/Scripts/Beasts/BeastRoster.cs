using System;

/// <summary>
/// The player's own raven (Docs/TamingResearch_2026-12-05.md §5.1): how far the courting has gone, and once it is theirs, its bond.
/// Each player's own (CharacterProgress), so in co-op each friend courts and keeps their own. Saved as it is.
/// </summary>
[Serializable]
public sealed class RavenRecord
{
    /// <summary>Shares left for it, each on a different outing (RavenRules.GiftsToTame tames it).</summary>
    public int gifts;
    /// <summary>The outing of the last share (RavenRules.OutingKey): one share an outing.</summary>
    public string lastGiftOuting = "";
    public bool tamed;
    /// <summary>Its bond, 0-100: grows with each flight. What it does at each step is in BeastSettings.</summary>
    public float bond;
    public string name = "";
    public int flights;

    public RavenRecord Copy() => (RavenRecord)MemberwiseClone();
}

/// <summary>
/// The player's animals that live with them rather than in the world (the raven; the hound next): kept on their CharacterProgress and saved
/// with it. Horses are things in the Haven's world (Horse), and lost animals are the Haven's ledger (LostBeast).
/// </summary>
[Serializable]
public sealed class BeastRoster
{
    public RavenRecord raven = new RavenRecord();

    public BeastRoster Copy() => new BeastRoster { raven = (raven ?? new RavenRecord()).Copy() };

    /// <summary>Takes on what a save had (a save from before any of this: a fresh roster).</summary>
    public void CopyFrom(BeastRoster saved)
    {
        raven = saved?.raven != null ? saved.raven.Copy() : new RavenRecord();
    }
}
