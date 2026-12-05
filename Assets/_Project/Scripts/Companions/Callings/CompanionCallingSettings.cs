using UnityEngine;

/// <summary>
/// The numbers behind raid callings (Docs/RaidCompanionsResearch_2026-12-04.md §3): where knacks reach, creature lore, the oath, the
/// companion key's hold for a stand. Resources/CompanionCallingSettings, Systems Editor › People.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Settings/Companion Calling Settings", fileName = "CompanionCallingSettings")]
public sealed class CompanionCallingSettings : GameSettings<CompanionCallingSettings>
{
    [Header("Knacks")]
    [Tooltip("A knack works while they are up and within this many metres of the leader.")]
    [SerializeField, Min(1f)] private float knackReach = 25f;

    [Header("Signatures")]
    [Tooltip("Off: signatures fire only when called.")]
    [SerializeField] private bool firesByItself = true;
    [Tooltip("Seconds between a fight's end and a Fight Begins trigger counting the next one as new.")]
    [SerializeField, Min(1f)] private float quietSeconds = 20f;
    [Tooltip("Holding the companion key this long calls an Oathbound companion's stand instead of the signature.")]
    [SerializeField, Min(0.2f)] private float standHoldSeconds = 0.8f;

    [Header("Creature lore")]
    [Tooltip("Kills of one kind of creature to know it at I, II and III.")]
    [SerializeField] private int[] loreKills = { 10, 25, 50 };
    [Tooltip("A share more damage against a creature known at each level (I, II, III).")]
    [SerializeField] private float[] loreDamage = { 0f, 0.1f, 0.2f };
    [Tooltip("Seconds between two warnings of a known creature's blow.")]
    [SerializeField, Min(1f)] private float warnEvery = 10f;
    [Tooltip("Lines warning of a known creature's blow at the leader: {0} is the creature's name.")]
    [SerializeField] private string[] warnLines =
    {
        "Watch the {0}! It's winding up!",
        "The {0}! Here it comes!",
        "I know that look. The {0} is going for you!",
    };

    [Header("Openings")]
    [Tooltip("What a companion calls when their blow has staggered a foe: its back is the player's (a backstab, a finishing blow). {0} is " +
             "the creature's name.")]
    [SerializeField] private string[] openingLines =
    {
        "Now! The {0}'s open!",
        "Finish it!",
        "It's reeling. Go!",
    };
    [Tooltip("Seconds between two such calls from one companion.")]
    [SerializeField, Min(1f)] private float openingEvery = 8f;

    [Header("Oath")]
    [Tooltip("The bond an Oathbound companion needs, with their own quest done.")]
    [SerializeField, Min(1f)] private float oathBond = 12f;
    [Tooltip("Their heirloom worn by the player (any gear slot) with them along: their signature comes back this share sooner.")]
    [SerializeField, Range(0f, 0.5f)] private float heirloomCooldownCut = 0.2f;

    public float KnackReach => knackReach;
    public bool FiresByItself => firesByItself;
    public float QuietSeconds => quietSeconds;
    public float StandHoldSeconds => standHoldSeconds;
    public float WarnEvery => warnEvery;
    public string[] WarnLines => warnLines;
    public float OathBond => oathBond;
    public float HeirloomCooldownCut => heirloomCooldownCut;
    public string[] OpeningLines => openingLines;
    public float OpeningEvery => openingEvery;

    /// <summary>Kills needed for lore level <paramref name="level"/> (1-3).</summary>
    public int LoreKills(int level) => loreKills != null && level >= 1 && level <= loreKills.Length ? loreKills[level - 1] : int.MaxValue;

    /// <summary>The highest lore level written.</summary>
    public int LoreLevels => loreKills != null ? loreKills.Length : 0;

    /// <summary>A share more damage against a creature known at <paramref name="level"/>.</summary>
    public float LoreDamage(int level) => loreDamage != null && level >= 1 && level <= loreDamage.Length ? loreDamage[level - 1] : 0f;
}
