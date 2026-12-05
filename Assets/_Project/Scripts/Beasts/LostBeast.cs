using System;

/// <summary>The kinds of the player's animals.</summary>
public enum BeastKind
{
    Horse = 0,
    Hound = 1,
}

/// <summary>
/// An animal of the player's lost on a raid (Docs/TamingResearch_2026-12-05.md, the user's ruling 2026-12-05: "lets try having the ability
/// be able to get animals back"). Left behind, or run off wounded, it is out there: a rumour on a later raid says where (RaidRumourDefinition
/// › Seeks Lost Beast), and brought to an exit it comes home with a share of its bond. One that finds its way home by itself (a faithful
/// horse) is kept here as Coming Home until the Haven next loads. Kept on the SettlementState and saved as it is.
/// </summary>
[Serializable]
public sealed class LostBeast
{
    public BeastKind kind;
    /// <summary>Its prefab's id (ContentDatabase.FindPrefab) and its saved state (its ISaveable capture), as HorseTravel carries a horse.</summary>
    public string prefabId;
    public string state;
    public string name;
    public float health = 1f;
    /// <summary>The successful extractions when it was lost: who has been lost longest is sought first.</summary>
    public int lostAt;
    /// <summary>Found, or coming home by itself: it arrives at the Haven's portal when the Haven next loads.</summary>
    public bool comingHome;

    public LostBeast Copy() => (LostBeast)MemberwiseClone();
}
