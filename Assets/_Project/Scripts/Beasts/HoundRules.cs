using UnityEngine;

/// <summary>
/// The hound's rules as plain C#, tested (Docs/TamingResearch_2026-12-05.md §5.2): a pup grows a step each raid the player comes home from
/// until grown; a grown hound goes along and, up when the raid ends, finds its way home as a companion does; its bond opens Fetch, Track
/// and Hold, and at Faithful Bond it is never lost.
/// </summary>
public static class HoundRules
{
    /// <summary>Its health: less while small, more in the Hound Harness.</summary>
    public static float MaxHealth(HoundRecord record, float growth, BeastSettings settings) =>
        settings.HoundHealth * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(growth)) * (record != null && record.harnessed ? settings.HarnessHealthScale : 1f);

    /// <summary>Its armour: the Hound Harness's, none without it.</summary>
    public static float Armour(HoundRecord record, BeastSettings settings) => record != null && record.harnessed ? settings.HarnessArmour : 0f;

    public const float MostBond = 100f;

    /// <summary>A new pup of the Haven's: owned, small, a little fond already.</summary>
    public static HoundRecord NewPup(BeastSettings settings) => new HoundRecord
    {
        owned = true,
        name = settings.HoundName,
        bond = settings.HoundBondWhenFound,
        growth = settings.PupSize,
    };

    /// <summary>A raid is over: a pup grows a step (Raids To Grow from Pup Size to grown); one along grows fonder.</summary>
    public static void AfterRaid(HoundRecord hound, bool wentAlong, BeastSettings settings)
    {
        if (hound == null || !hound.owned)
        {
            return;
        }

        if (!hound.IsGrown)
        {
            float step = (1f - settings.PupSize) / Mathf.Max(1, settings.RaidsToGrow);
            hound.growth = Mathf.Min(1f, hound.growth + step + 0.0001f);
        }

        if (wentAlong)
        {
            Befriend(hound, settings.HoundBondPerRaid);
        }
    }

    public static void Befriend(HoundRecord hound, float amount) => hound.bond = Mathf.Clamp(hound.bond + amount, 0f, MostBond);

    /// <summary>A pat: once a day it grows fonder. True when it counted.</summary>
    public static bool Pat(HoundRecord hound, float today, BeastSettings settings)
    {
        if (hound == null || Mathf.Floor(today) <= Mathf.Floor(hound.lastPat))
        {
            return false;
        }

        hound.lastPat = today;
        Befriend(hound, settings.HoundBondPerPat);
        return true;
    }

    /// <summary>True when it goes along on a raid: the Haven's, grown, and not left at home by the player.</summary>
    public static bool GoesAlong(HoundRecord hound) => hound != null && hound.owned && hound.IsGrown && !hound.staysHome;

    public static bool Fetches(float bond, BeastSettings settings) => bond >= settings.FetchBond;
    public static bool Tracks(float bond, BeastSettings settings) => bond >= settings.TrackBond;
    public static bool Holds(float bond, BeastSettings settings) => bond >= settings.HoldBond;
    public static bool IsFaithful(float bond, BeastSettings settings) => bond >= settings.HoundFaithfulBond;

    /// <summary>Brought out by the player: up and near them at an extraction.</summary>
    public static bool Brought(bool extracted, bool up, bool near) => extracted && up && near;

    /// <summary>
    /// How the raid's end leaves the hound along: home, or lost. It follows the companion's rule (the user, 2026-12-10, answer 21;
    /// RaidCompanions.Settle): up as the raid ends, it finds its way home however the raid ended and wherever it is; down, it stays out
    /// there. Faithful: always home. BeastSettings › Hound Finds Its Way Home off: the old rule, home only when brought out.
    /// </summary>
    public static bool ComesHome(bool extracted, bool up, bool near, float bond, BeastSettings settings) =>
        IsFaithful(bond, settings) || (settings.HoundFindsItsWayHome ? up : Brought(extracted, up, near));

    /// <summary>
    /// A lost hound found on this raid (FoundBeasts): home when the player gets out with it following and up, however far behind, as a
    /// found companion is (RaidCompanions.SettleTheLost). The old rule (Hound Finds Its Way Home off): brought out, up and near.
    /// </summary>
    public static bool FoundComesHome(bool extracted, bool following, bool up, bool near, BeastSettings settings) =>
        following && (settings.HoundFindsItsWayHome ? extracted && up : Brought(extracted, up, near));
}
