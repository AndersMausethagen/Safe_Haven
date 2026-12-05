using UnityEngine;

/// <summary>
/// What one person brings on a raid besides how they fight (Docs/RaidCompanionsResearch_2026-12-04.md §3, the user's "as recommended"
/// of 2026-12-04): a knack from their trade, always on; a signature, called or firing by itself, from the first raid; a pick of two at
/// Trusted (changes to the signature) and at Sworn (changes to how they fight); and once their own quest is done, a stand, once a raid.
/// How they fight is their ResidentDefinition › Raid Companion (a style: Shield, Blade, Heavy, Bow, Support). On ResidentDefinition ›
/// Raid Calling. Create > Safe Haven > Companions > Calling.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Companions/Calling", fileName = "Calling")]
public sealed class CompanionCalling : ScriptableObject
{
    [Tooltip("The style's name as their card shows it (Shield, Blade, Heavy, Bow, Support).")]
    [SerializeField] private string style;
    [Tooltip("A HearthKit icon's name for the style's card.")]
    [SerializeField] private string styleIcon = "Sword";
    [SerializeField, TextArea(1, 3)] private string styleText;
    [SerializeField] private CompanionKnack knack = new CompanionKnack();
    [Tooltip("Called with the companion key (or the wheel), and by itself when its moment comes. From bond rank Trusted.")]
    [SerializeField] private CompanionSignature signature;
    [Tooltip("The pick at Trusted: two changes to the signature.")]
    [SerializeField] private CompanionPick trustedA = new CompanionPick();
    [SerializeField] private CompanionPick trustedB = new CompanionPick();
    [Tooltip("The pick at Sworn: two changes to how they fight.")]
    [SerializeField] private CompanionPick swornA = new CompanionPick();
    [SerializeField] private CompanionPick swornB = new CompanionPick();
    [Tooltip("Oathbound (their own quest done and the calling settings' Oath Bond reached): once a raid, holding the companion key.")]
    [SerializeField] private CompanionSignature stand;
    [Tooltip("Optional: given when they become Oathbound (a piece of jewellery). Worn by the player with them along, their signature comes " +
             "back sooner (Calling Settings › Heirloom Cooldown Cut).")]
    [SerializeField] private ItemDefinition heirloom;

    public string Style => style;
    public string StyleIcon => string.IsNullOrWhiteSpace(styleIcon) ? "Sword" : styleIcon;
    public string StyleText => styleText;
    public CompanionKnack Knack => knack;
    public CompanionSignature Signature => signature;
    public CompanionSignature Stand => stand;
    public ItemDefinition Heirloom => heirloom;

    /// <summary>One side of a rank's pick: <paramref name="tier"/>'s first (<paramref name="second"/> false) or second.</summary>
    public CompanionPick Pick(CompanionPickTier tier, bool second) =>
        tier == CompanionPickTier.Trusted ? (second ? trustedB : trustedA) : (second ? swornB : swornA);

    /// <summary>True when <paramref name="tier"/> has both sides written.</summary>
    public bool HasPick(CompanionPickTier tier) => Pick(tier, false) != null && Pick(tier, false).IsSet && Pick(tier, true) != null && Pick(tier, true).IsSet;
}

/// <summary>The bond ranks that ask for a pick.</summary>
public enum CompanionPickTier
{
    Trusted = 0,
    Sworn = 1,
}
