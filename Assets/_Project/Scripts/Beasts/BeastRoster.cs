using System;
using System.Collections.Generic;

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
    /// <summary>The animal moments the portal has spoken of (AnimalTalk), each once a game.</summary>
    public List<string> portalSaid = new List<string>();

    public BeastRoster Copy() => new BeastRoster
    {
        raven = (raven ?? new RavenRecord()).Copy(),
        portalSaid = new List<string>(portalSaid ?? new List<string>()),
    };

    /// <summary>Takes on what a save had (a save from before any of this: a fresh roster).</summary>
    public void CopyFrom(BeastRoster saved)
    {
        raven = saved?.raven != null ? saved.raven.Copy() : new RavenRecord();
        portalSaid = saved?.portalSaid != null ? new List<string>(saved.portalSaid) : new List<string>();
    }
}

/// <summary>
/// The Haven's hound (Docs/TamingResearch_2026-12-05.md §5.2): a wolf pup brought home from a den that grows up over raids, then goes along
/// on them. It lives at the Haven as the horses do, so it is kept on the SettlementState and saved with it; lost on a raid, it goes on the
/// Haven's ledger (LostBeast) with this record as its state, and comes back with it.
/// </summary>
[Serializable]
public sealed class HoundRecord
{
    public bool owned;
    public string name = "";
    /// <summary>Its bond, 0-100: grows with raids along, fetches and a pat a day. What it does at each step is in BeastSettings.</summary>
    public float bond;
    /// <summary>How grown it is: Pup Size when it comes home, 1 grown (HoundRules.AfterRaid, a step a raid).</summary>
    public float growth = 1f;
    /// <summary>The day it was last patted (one pat a day grows the bond).</summary>
    public float lastPat = -99f;
    /// <summary>The player has been asked its name (once, the first time it is home).</summary>
    public bool named;
    /// <summary>Left at home when the player goes on a raid (the player's choice, from its journal entry).</summary>
    public bool staysHome;
    /// <summary>It wears the Hound Harness (buckled on from the bag; it keeps it, lost or not).</summary>
    public bool harnessed;

    public bool IsGrown => growth >= 0.999f;

    public HoundRecord Copy() => (HoundRecord)MemberwiseClone();
}
