using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What one pick at a bond rank changes (Docs/RaidCompanionsResearch_2026-12-04.md §3.3). Each kind is read by the one place it concerns:
/// the signature's cast (CompanionSignatureCaster) or how they fight (CompanionPeople.Apply, Companion). Add new kinds at the end: the
/// assets keep them as numbers.
/// </summary>
public enum CompanionPickKind
{
    /// <summary>The signature lasts this share longer (0.5 = half again).</summary>
    SignatureSeconds = 0,
    /// <summary>The signature reaches this share further.</summary>
    SignatureRadius = 1,
    /// <summary>The signature's heal, damage and buffs are this share stronger.</summary>
    SignaturePower = 2,
    /// <summary>The signature is ready again this share sooner (0.3 = 30% shorter wait).</summary>
    SignatureCooldown = 3,
    /// <summary>The signature also lays Status on the foes it reaches.</summary>
    SignatureStatus = 4,
    /// <summary>The signature also takes Status off whoever it heals or helps.</summary>
    SignatureCures = 5,
    /// <summary>The signature finds this many more targets (shots).</summary>
    SignatureTargets = 6,
    /// <summary>The signature's heal and buffs also come to the companion themselves.</summary>
    SignatureAlsoSelf = 7,
    /// <summary>While the signature lasts, the companion takes this share less physical damage.</summary>
    SignatureSelfGuard = 8,
    /// <summary>Once a raid, knocked down, they get up by themselves after a moment instead of bleeding out (Unbroken).</summary>
    GetsUpOnce = 9,
    /// <summary>Chance of reading a blow and stepping aside, added.</summary>
    Dodge = 10,
    /// <summary>They attack this share quicker.</summary>
    AttackSpeed = 11,
    /// <summary>This share more damage on every blow and arrow.</summary>
    Damage = 12,
    /// <summary>An archer shoots from this share further.</summary>
    Reach = 13,
    /// <summary>Their blows and arrows lay Status, at Amount's chance.</summary>
    HitsLayStatus = 14,
    /// <summary>They come to know creatures in this share of the kills (0.5 = half as many).</summary>
    LoreFaster = 15,
    /// <summary>This share more damage against creatures they know (lore I or better).</summary>
    DamageAgainstKnown = 16,
    /// <summary>Their arrows pass through branches and leaves: only stone and walls stop a shot.</summary>
    ClearShot = 17,
    /// <summary>The signature also heals the leader (and themselves, with Also Self) by this share of most health.</summary>
    SignatureHeal = 18,
}

/// <summary>One thing a pick changes: its kind, how much, and the status for the kinds that lay or cure one.</summary>
[Serializable]
public struct CompanionPickEffect
{
    public CompanionPickKind kind;
    public float amount;
    [Tooltip("For Signature Status, Signature Cures and Hits Lay Status.")]
    public StatusEffectDefinition status;

    public CompanionPickEffect(CompanionPickKind kind, float amount, StatusEffectDefinition status = null)
    {
        this.kind = kind;
        this.amount = amount;
        this.status = status;
    }
}

/// <summary>One side of a two-way pick at a bond rank: a name, a picture and a line, and what it changes.</summary>
[Serializable]
public sealed class CompanionPick
{
    public string name;
    [Tooltip("A HearthKit icon's name for the pick's card (Shield, Heart, Bow...).")]
    public string icon;
    [TextArea(1, 3)] public string text;
    public List<CompanionPickEffect> effects = new List<CompanionPickEffect>();

    public bool IsSet => !string.IsNullOrWhiteSpace(name);
}
