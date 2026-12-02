using UnityEngine;

/// <summary>
/// How a valley's bridge sits over its crossing (RaidValleyRule's bridge): its scale for the water it spans, how far its ends reach and
/// where its deck meets each bank (its landing). One place for it, so the planner (which crossings can carry one), the field (the ground
/// shaped to it: RaidLayoutField.Bridges) and the placement (RaidMapGenerator.PlaceBridges) agree. Plain arithmetic.
/// <para>
/// The user, 2026-12-02: "a lot of the bridges don't fit the terrain. Some end in a cliff or can't be walked upon." The arch was set by its
/// higher bank with the ground left as it was: its ends buried a metre and more in one bank and hanging over the other, the river's steep
/// cut under them. Now the ground fits the bridge: both banks levelled to one landing height where the deck meets them.
/// </para>
/// </summary>
public static class RaidBridgeFit
{
    /// <summary>Metres a bridge reaches past the water's edge onto each bank, as wanted (its scale may keep it from that).</summary>
    public const float OntoBank = 4f;
    public const float ScaleLeast = 0.8f;
    public const float ScaleMost = 1.4f;
    /// <summary>Least metres of dry bank between the water's edge and a landing: less, and the crossing is a ford, not a bridge.</summary>
    public const float LeastDryLanding = 1f;

    /// <summary>The bridge's scale over water <paramref name="waterHalf"/> metres either side of the middle.</summary>
    public static float Scale(RaidValleyRule rule, float waterHalf) =>
        Mathf.Clamp(2f * (waterHalf + OntoBank) / Mathf.Max(1f, rule.bridgeLength), ScaleLeast, ScaleMost);

    /// <summary>Metres from the middle to each end of the bridge.</summary>
    public static float HalfLength(RaidValleyRule rule, float scale) => rule.bridgeLength * scale * 0.5f;

    /// <summary>Metres from the middle to each landing: where the deck meets the bank, a little in from its end.</summary>
    public static float Landing(RaidValleyRule rule, float scale) => HalfLength(rule, scale) - rule.bridgeLanding.x * scale;

    /// <summary>The deck's height at its landings above the bridge's pivot.</summary>
    public static float LandingAbovePivot(RaidValleyRule rule, float scale) => rule.bridgeLanding.y * scale;

    /// <summary>Half the deck's walking width.</summary>
    public static float DeckHalfWidth(RaidValleyRule rule, float scale) => rule.bridgeWidth * scale * 0.5f;

    /// <summary>True when a bridge can span water <paramref name="waterHalf"/> metres either side of the middle with dry bank at both landings.</summary>
    public static bool Spans(RaidValleyRule rule, float waterHalf) => Landing(rule, Scale(rule, waterHalf)) >= waterHalf + LeastDryLanding;
}
