using System.Collections.Generic;
using UnityEngine;

/// <summary>What a saga is sung for (MeadHallSagas): a deed counted from what the game already keeps.</summary>
public enum SagaDeed
{
    /// <summary>Creatures of the listed kinds slain, all told (CharacterProgress.TimesSlain).</summary>
    Slay,
    /// <summary>Different bosses beaten (their encounters won).</summary>
    Bosses,
    /// <summary>Breaches the Haven has won.</summary>
    BreachesWon,
    /// <summary>Raids come home from, extracted (the journal's last raids).</summary>
    CameHome,
    /// <summary>Raids come home from within Seconds.</summary>
    QuickReturns,
    /// <summary>People living in the Haven.</summary>
    PeopleHome,
}

/// <summary>
/// A saga of the Mead Hall (Docs/HavenOaths_2026-12-08.md): a deed done (Deed, Count) is sung at the Hall once it stands, and from then on
/// goes along on every raid as a lasting edge: stat bonuses, and a share more damage against the creatures it is sung of (a bane). Growth
/// earned by how one plays. Authored data in OathSettings › Sagas.
/// </summary>
[CreateAssetMenu(fileName = "Saga", menuName = "Safe Haven/Saga")]
public sealed class SagaDefinition : ScriptableObject
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [Tooltip("Kit icon (Resources/UIStyle icons).")]
    [SerializeField] private string icon = "Book";
    [Tooltip("What it is sung for, as the skald says it (\"Forty wolves felled\").")]
    [SerializeField] private string deedText;
    [SerializeField] private SagaDeed deed;
    [Tooltip("How many it takes.")]
    [SerializeField, Min(1)] private int count = 1;
    [Tooltip("Slay: the creatures counted (and those its bane bites).")]
    [SerializeField] private List<MonsterDefinition> creatures = new List<MonsterDefinition>();
    [Tooltip("Quick Returns: home within this many seconds.")]
    [SerializeField, Min(0)] private int seconds = 240;
    [Tooltip("A share more damage from the player's blows against Creatures (0.15: +15%).")]
    [SerializeField, Range(0f, 1f)] private float bane;
    [Tooltip("What it gives on every raid.")]
    [SerializeField] private List<StatBonus> bonuses = new List<StatBonus>();

    public string Id => string.IsNullOrWhiteSpace(id) ? name : id;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public string Icon => icon;
    public string DeedText => deedText;
    public SagaDeed Deed => deed;
    public int Count => count;
    public IReadOnlyList<MonsterDefinition> Creatures => creatures;
    public int Seconds => seconds;
    public float Bane => bane;
    public IReadOnlyList<StatBonus> Bonuses => bonuses;

#if UNITY_EDITOR
    /// <summary>For the content script (AgentScripts/BuildHavenOaths.cs).</summary>
    public void Author(string id, string displayName, string icon, string deedText, SagaDeed deed, int count, List<MonsterDefinition> creatures,
        int seconds, float bane, List<StatBonus> bonuses)
    {
        this.id = id;
        this.displayName = displayName;
        this.icon = icon;
        this.deedText = deedText;
        this.deed = deed;
        this.count = count;
        this.creatures = creatures;
        this.seconds = seconds;
        this.bane = bane;
        this.bonuses = bonuses;
    }
#endif
}
