using System.Collections.Generic;
using UnityEngine;

/// <summary>What a signature does when called (CompanionSignatureCaster). Add new kinds at the end.</summary>
public enum SignatureAction
{
    /// <summary>A blow round the companion (Attack, through AttackResolver): Hild's Ground Strike.</summary>
    Blow = 0,
    /// <summary>An arrow at a foe with the signature's Attack (its status): Asa's Pinning Shot, Gunnar's Snare.</summary>
    Shot = 1,
    /// <summary>Status on every foe within Radius of their target: Liv's Frost Rune.</summary>
    Curse = 2,
    /// <summary>Heals the leader by Heal's share of their most health: Ingrid's Tonic.</summary>
    Heal = 3,
    /// <summary>The leader takes less (Buffs) for Seconds, and foes at them turn on the companion: Bjarne's Brace.</summary>
    Guard = 4,
    /// <summary>Every foe within Radius turns on the companion for Seconds: Eirik's Hold the Line.</summary>
    Taunt = 5,
    /// <summary>Buffs on the leader (and with Also Self the companion), stamina back: Sigrid's Rally, Yrsa's Hot Broth.</summary>
    Rally = 6,
    /// <summary>Every creature within Reveal Range shows on the minimap for Seconds: Runa's Raven's Mark.</summary>
    Reveal = 7,
}

/// <summary>When a signature fires by itself (the user's answer: called, and by itself when the moment is obvious). Add new kinds at the end.</summary>
public enum SignatureTrigger
{
    /// <summary>Only when called.</summary>
    Never = 0,
    /// <summary>The leader's health is below Trigger Value's share.</summary>
    LeaderLow = 1,
    /// <summary>At least Trigger Value foes are on the leader.</summary>
    LeaderPressed = 2,
    /// <summary>At least Trigger Value foes are within 4.5 m of the companion or the leader.</summary>
    Crowded = 3,
    /// <summary>A heavy blow or a charge is coming at the leader.</summary>
    HeavyAtLeader = 4,
    /// <summary>A foe charges the leader.</summary>
    ChargeAtLeader = 5,
    /// <summary>An elite or a boss is in the fight.</summary>
    ToughFoe = 6,
    /// <summary>A fight begins after a quiet while.</summary>
    FightBegins = 7,
    /// <summary>The leader's stamina is below Trigger Value's share in a fight.</summary>
    LeaderTired = 8,
}

/// <summary>
/// A companion's one called action (Docs/RaidCompanionsResearch_2026-12-04.md §3.2): what it does, how often, and when it fires by itself.
/// Shared and never changed in play; a pick's changes are read as it is cast (CompanionCallings). Create > Safe Haven > Companions >
/// Signature.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Companions/Signature", fileName = "Signature")]
public sealed class CompanionSignature : ScriptableObject
{
    [SerializeField] private string displayName;
    [SerializeField, TextArea(1, 3)] private string description;
    [Tooltip("A HearthKit icon's name for its card and the HUD.")]
    [SerializeField] private string icon = "Star";

    [Header("What it does")]
    [SerializeField] private SignatureAction action;
    [SerializeField, Min(1f)] private float cooldown = 40f;
    [Tooltip("Blow: the blow round them. Shot: what the arrow does (its status). Optional otherwise.")]
    [SerializeField] private AttackDefinition attack;
    [Tooltip("Blow and Shot: the share of their weapon's damage it does.")]
    [SerializeField, Min(0f)] private float damageShare = 1f;
    [Tooltip("Laid on the foes it reaches (Curse; Blow and Rally as well, within Radius).")]
    [SerializeField] private List<StatusEffectDefinition> statuses = new List<StatusEffectDefinition>();
    [Tooltip("Metres it reaches: round the target (Curse), round the companion (Taunt, Blow's statuses, Rally's statuses), at the leader (Guard).")]
    [SerializeField, Min(0f)] private float radius = 6f;
    [Tooltip("How long it lasts: buffs, a taunt, a reveal.")]
    [SerializeField, Min(0f)] private float seconds = 8f;
    [Tooltip("Heal: the share of the leader's most health it gives back.")]
    [SerializeField, Range(0f, 1f)] private float heal;
    [Tooltip("Rally: the share of the leader's stamina it gives back.")]
    [SerializeField, Range(0f, 1f)] private float stamina;
    [Tooltip("Guard and Rally: what the leader has while it lasts.")]
    [SerializeField] private List<SkillStatBuff> buffs = new List<SkillStatBuff>();
    [Tooltip("Rally and Heal: the companion has the buffs and the heal too.")]
    [SerializeField] private bool alsoSelf;
    [Tooltip("While it lasts the companion takes this share less physical damage: what it draws onto itself (Taunt, Guard) mustn't simply " +
             "kill it (three draugs took Eirik from full to nothing inside his first Hold the Line, 2026-12-04).")]
    [SerializeField, Range(0f, 0.8f)] private float selfGuard;
    [Tooltip("Shot: how many foes it shoots at, nearest the leader first.")]
    [SerializeField, Min(1)] private int targets = 1;
    [Tooltip("Reveal: metres round the companion in which every creature shows.")]
    [SerializeField, Min(0f)] private float revealRange = 40f;

    [Header("By itself")]
    [SerializeField] private SignatureTrigger trigger;
    [Tooltip("The trigger's number: a share (Leader Low, Leader Tired) or a count of foes (Leader Pressed, Crowded).")]
    [SerializeField] private float triggerValue = 0.3f;

    [Header("Look and sound")]
    [Tooltip("A player skill whose cast and release this borrows (SkillFx), at the place it works.")]
    [SerializeField] private SkillDefinition look;
    [SerializeField] private SoundDefinition sound;
    [Tooltip("What they call out as it goes (one at random).")]
    [SerializeField] private string[] lines = new string[0];

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public string Description => description;
    public string Icon => string.IsNullOrWhiteSpace(icon) ? "Star" : icon;
    public SignatureAction Action => action;
    public float Cooldown => cooldown;
    public AttackDefinition Attack => attack;
    public float DamageShare => damageShare;
    public IReadOnlyList<StatusEffectDefinition> Statuses => statuses;
    public float Radius => radius;
    public float Seconds => seconds;
    public float Heal => heal;
    public float Stamina => stamina;
    public IReadOnlyList<SkillStatBuff> Buffs => buffs;
    public bool AlsoSelf => alsoSelf;
    public int Targets => targets;
    public float SelfGuard => selfGuard;
    public float RevealRange => revealRange;
    public SignatureTrigger Trigger => trigger;
    public float TriggerValue => triggerValue;
    public SkillDefinition Look => look;
    public SoundDefinition Sound => sound;
    public string[] Lines => lines;
}
