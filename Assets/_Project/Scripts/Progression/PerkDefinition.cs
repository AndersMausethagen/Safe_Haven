using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// One perk: a passive bonus chosen at a skill's milestone (ProficiencyDefinition › Milestones), one of two on offer.
/// Its bonuses become stat modifiers on the player while it is chosen (PlayerProficiencies). Perks can be chosen again
/// for free beside the portal. Once the talents of the four trees; the script keeps their GUID.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Progression/Perk", fileName = "Perk")]
public sealed class PerkDefinition : ScriptableObject
{
    [Tooltip("Saved in the player's progress. Never change it once players have it.")]
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField, TextArea(2, 4)] private string description;
    [SerializeField] private Sprite icon;
    [Tooltip("A new way of doing something the perk teaches, carried out by the system it changes. None for a perk of bonuses only.")]
    [SerializeField] private PerkTechnique technique;
    [Tooltip("Added to the player's stats while the perk is chosen.")]
    [FormerlySerializedAs("perRank")]
    [SerializeField] private List<StatBonus> bonuses = new List<StatBonus>();
    [Tooltip("A skill for the bar the perk teaches: learned when the perk is held (PlayerProficiencies), and kept. None for most perks.")]
    [SerializeField] private SkillDefinition grantsSkill;
    [Tooltip("A spirit's lasting gift the perk teaches (SpiritBonds: \"nokk\", the Nøkk's air): given when the perk is held if the " +
             "player hasn't learnt it, and kept. Empty for most perks.")]
    [SerializeField] private string grantsSpiritGift = "";

    public string Id => string.IsNullOrEmpty(id) ? name : id;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public string Description => description;
    public Sprite Icon => icon;
    public IReadOnlyList<StatBonus> Bonuses => bonuses;
    public PerkTechnique Technique => technique;
    public bool IsTechnique => technique != PerkTechnique.None;

    /// <summary>
    /// What the player is told a technique perk is: its tag on the perk cards and its first-use banner ("Feat"). Not "Technique", which
    /// names the skill bar's weapon skills (SkillKind.Technique; the user's answer 20, 2026-12-10, Docs/GameplaySystemsAnalysis_2026-12-10.md
    /// progression-5). Words only: the ids, the field and <see cref="IsTechnique"/> keep their name.
    /// </summary>
    public const string TechniqueTag = "Feat";
    public SkillDefinition GrantsSkill => grantsSkill;
    public string GrantsSpiritGift => grantsSpiritGift;

    /// <summary>Sets the perk up (editor tools and tests).</summary>
    public void Configure(string perkId, string label, string text, params StatBonus[] perkBonuses) =>
        Configure(perkId, label, text, PerkTechnique.None, perkBonuses);

    /// <summary>Sets up a perk that teaches a technique (editor tools and tests).</summary>
    public void Configure(string perkId, string label, string text, PerkTechnique teaches, params StatBonus[] perkBonuses)
    {
        technique = teaches;
        id = perkId;
        displayName = label;
        description = text;
        bonuses = new List<StatBonus>(perkBonuses);
    }

    /// <summary>Sets the spirit's gift it teaches (editor tools and tests).</summary>
    public void SetSpiritGift(string gift) => grantsSpiritGift = gift ?? "";

    /// <summary>"+5% Movement Speed, +10 Health".</summary>
    public string DescribeBonuses()
    {
        var parts = new List<string>();
        foreach (StatBonus bonus in bonuses)
        {
            parts.Add(bonus.Describe());
        }

        return string.Join(", ", parts);
    }
}
