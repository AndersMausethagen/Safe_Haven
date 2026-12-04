using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The knacks that need a reader of their own; everything else a knack does is a stat on the leader (CompanionKnack › Leader Buffs).
/// Add new kinds at the end.
/// </summary>
public enum KnackKind
{
    None = 0,
    /// <summary>The leader's weapon wears this share less (ArmourWear).</summary>
    WeaponCare = 1,
    /// <summary>A cart or barrow's load slows the leader this share less (PlayerTransport).</summary>
    CartLoad = 2,
    /// <summary>Bodies they helped bring down give one more of each of the knack's Items, at Amount's chance (LootOnDeath).</summary>
    Skinning = 3,
    /// <summary>Creatures show on the minimap this many metres further (MinimapHud).</summary>
    Tracks = 4,
    /// <summary>Holding a lit exit fills this share quicker (ExtractionPoint).</summary>
    HoldExit = 5,
}

/// <summary>
/// What a person's trade does on a raid, always on while they are up and near (Docs/RaidCompanionsResearch_2026-12-04.md §3.2): buffs on
/// the leader's stat sheet, and one knack with a reader of its own (CompanionKnacks).
/// </summary>
[Serializable]
public sealed class CompanionKnack
{
    public string name;
    [Tooltip("A HearthKit icon's name for its card.")]
    public string icon;
    [TextArea(1, 3)] public string text;
    [Tooltip("Stats the leader has while they are up and within the calling settings' Knack Reach.")]
    public List<SkillStatBuff> leaderBuffs = new List<SkillStatBuff>();
    public KnackKind special;
    [Tooltip("How much of the special: a share, a chance or metres, as its kind says.")]
    public float amount;
    [Tooltip("Skinning: the items a body gives one more of.")]
    public List<ItemDefinition> items = new List<ItemDefinition>();

    public bool IsSet => !string.IsNullOrWhiteSpace(name);
}
