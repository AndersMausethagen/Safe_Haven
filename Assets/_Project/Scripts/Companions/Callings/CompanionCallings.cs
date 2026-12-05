using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The rules of a person's raid calling (Docs/RaidCompanionsResearch_2026-12-04.md §3.3): what their bond rank has opened (the Trusted pick
/// at Trusted, the stand once Oathbound), the picks owed and made, what the picks add up to, and creature lore from the kills counted
/// along (ResidentMarks' "kills:&lt;creature&gt;" deeds). Picks are deeds ("calling:trusted" = 1 or 2), so the forest keeps them: found
/// again, a stranger keeps their picks but not their rank, and the Trusted pick waits until they are Trusted again (the user's answer 5;
/// the signature itself comes with the first raid since the improvements of 2026-12-04).
/// Plain C#; numbers in CompanionCallingSettings.
/// </summary>
public static class CompanionCallings
{
    /// <summary>The deed an Oathbound companion's quest leaves (QuestDefinition › Reward Oath).</summary>
    public const string OathDeed = "calling:oath";

    /// <summary>Being Oathbound has been told (once).</summary>
    public const string ToldDeed = "calling:oath-told";

    /// <summary>The calling's heirloom has been given.</summary>
    public const string HeirloomDeed = "calling:heirloom";

    private static string PickDeed(CompanionPickTier tier) => tier == CompanionPickTier.Trusted ? "calling:trusted" : "calling:sworn";

    /// <summary>Their calling, or null for someone without one.</summary>
    public static CompanionCalling CallingOf(ResidentRecord record) => record?.Resident != null ? record.Resident.RaidCalling : null;

    /// <summary>How many bond ranks they hold now (0 below Trusted, 1 Trusted, 2 Sworn...).</summary>
    public static int RanksHeld(ResidentRecord record)
    {
        if (record == null)
        {
            return 0;
        }

        int bond = Mathf.FloorToInt(record.Bond + 0.0001f);
        int held = 0;
        // Indexed: asked every frame (the HUD's signature state) and per foe per think.
        IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        for (int i = 0; i < ranks.Count; i++)
        {
            if (ranks[i] != null && bond >= ranks[i].raids)
            {
                held++;
            }
        }

        return held;
    }

    /// <summary>True when <paramref name="tier"/>'s rank is held now.</summary>
    public static bool Holds(ResidentRecord record, CompanionPickTier tier) => RanksHeld(record) > (int)tier;

    /// <summary>
    /// The signature is theirs to use from their first raid along (the improvements of 2026-12-04: a companion's first raid showed only a
    /// stat; the signature now comes at once, and Trusted's pick shapes it).
    /// </summary>
    public static bool HasSignature(ResidentRecord record) => CallingOf(record) != null && CallingOf(record).Signature != null;

    /// <summary>Their own quest is done and the bond is at the settings' Oath Bond: the stand is theirs.</summary>
    public static bool IsOathbound(ResidentRecord record) =>
        record != null && record.DeedOf(OathDeed) > 0 && record.Bond + 0.0001f >= CompanionCallingSettings.Current.OathBond;

    /// <summary>
    /// Their own quest is done (QuestDefinition › Reward Oath): the oath is sworn, once. Oathbound now (the bond there too), their stand opens and the
    /// heirloom comes to the player (<paramref name="bag"/>, to give them in their kit or keep); otherwise both wait for the bond
    /// (<see cref="KeepOath"/>, as the bond grows). True when it was sworn now.
    /// </summary>
    public static bool Swear(ResidentRecord record, ItemInventory bag)
    {
        if (record?.Resident == null || record.DeedOf(OathDeed) > 0)
        {
            return false;
        }

        record.AddDeed(OathDeed, 1);
        KeepOath(record, bag);
        return true;
    }

    /// <summary>Oathbound and the heirloom not yet given: given now, and told. Called as the oath is sworn and as the bond grows.</summary>
    public static void KeepOath(ResidentRecord record, ItemInventory bag)
    {
        CompanionCalling calling = CallingOf(record);
        if (calling == null || !IsOathbound(record))
        {
            return;
        }

        if (record.DeedOf(ToldDeed) == 0)
        {
            record.AddDeed(ToldDeed, 1);
            string stand = calling.Stand != null ? $": {calling.Stand.DisplayName}, once a raid (hold {GameInput.KeyLabel(GameInput.CallCompanion)})" : "";
            PeopleNews.Tell($"{record.Resident.DisplayName} is Oathbound{stand}.", MessageKind.Gain);
        }

        // The heirloom is handed over at home, in the player's own Haven (a raid's end grows the bond after the bag is taken home: given
        // then, it was lost; review 2026-12-04); counted as given only once it is. As any reward arrives (ItemDelivery): never lost to a full bag.
        if (calling.Heirloom != null && bag != null && record.DeedOf(HeirloomDeed) == 0 && GameSession.ActiveRaid == null && Place.InOwnHaven)
        {
            record.AddDeed(HeirloomDeed, 1);
            ItemDelivery.Give(bag, new ItemStack(calling.Heirloom, 1), ArrivalCause.Rewarded, toStash: true, bag.transform);
            PeopleNews.Tell($"{record.Resident.DisplayName} gives you {calling.Heirloom.DisplayName}.", MessageKind.Gain);
        }
    }

    /// <summary>True when <paramref name="leader"/> wears <paramref name="calling"/>'s heirloom in any gear slot.</summary>
    public static bool WearsHeirloom(Player leader, CompanionCalling calling)
    {
        ItemDefinition heirloom = calling != null ? calling.Heirloom : null;
        GearSet gear = heirloom != null && leader != null && leader.Equipment != null ? leader.Equipment.Gear : null;
        if (gear == null)
        {
            return false;
        }

        for (int i = 0; i < gear.Slots.SlotCount; i++)
        {
            ItemStack worn = gear.Slots.GetSlot(i);
            if (worn.Item == heirloom)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// How far to Oathbound, once the oath is sworn and the bond is short of it: "Oathbound at bond 12 (now 9)". Empty otherwise (not
    /// sworn, or Oathbound already). Bond grows on raids along, with gifts, kit and lessons, so it is said as bond, not as raids.
    /// </summary>
    public static string OathWords(ResidentRecord record)
    {
        if (record == null || CallingOf(record) == null || record.DeedOf(OathDeed) == 0 || IsOathbound(record))
        {
            return "";
        }

        return $"Oathbound at bond {Mathf.CeilToInt(CompanionCallingSettings.Current.OathBond - 0.0001f)} (now {Mathf.FloorToInt(record.Bond + 0.0001f)})";
    }

    /// <summary>The stand is theirs to use (Oathbound, and a calling with one).</summary>
    public static bool HasStand(ResidentRecord record) => CallingOf(record) != null && CallingOf(record).Stand != null && IsOathbound(record);

    /// <summary>The side picked at <paramref name="tier"/>: 0 none yet, 1 the first, 2 the second.</summary>
    public static int Picked(ResidentRecord record, CompanionPickTier tier) => record != null ? record.DeedOf(PickDeed(tier)) : 0;

    /// <summary>The pick made at <paramref name="tier"/>, or null.</summary>
    public static CompanionPick PickMade(ResidentRecord record, CompanionPickTier tier)
    {
        int side = Picked(record, tier);
        CompanionCalling calling = CallingOf(record);
        return side > 0 && calling != null && calling.HasPick(tier) ? calling.Pick(tier, side == 2) : null;
    }

    /// <summary>A pick is waiting at <paramref name="tier"/>: the rank held, both sides written, none made.</summary>
    public static bool IsOwed(ResidentRecord record, CompanionPickTier tier) =>
        CallingOf(record) != null && CallingOf(record).HasPick(tier) && Holds(record, tier) && Picked(record, tier) == 0;

    /// <summary>How many picks wait.</summary>
    public static int OwedCount(ResidentRecord record) =>
        (IsOwed(record, CompanionPickTier.Trusted) ? 1 : 0) + (IsOwed(record, CompanionPickTier.Sworn) ? 1 : 0);

    /// <summary>The player's pick at <paramref name="tier"/> (<paramref name="second"/>: the second side). False when none is owed.</summary>
    public static bool Choose(ResidentRecord record, CompanionPickTier tier, bool second)
    {
        if (!IsOwed(record, tier))
        {
            return false;
        }

        record.AddDeed(PickDeed(tier), second ? 2 : 1);
        CompanionPick pick = PickMade(record, tier);
        PlaytestLogger.Note(PlaytestLog.CallingPick, record.Resident.Id, (int)tier, pick != null ? pick.name : "");
        return true;
    }

    /// <summary>Everything their picks add of <paramref name="kind"/>. The Trusted pick changes the signature, so it counts only while
    /// they are Trusted; the Sworn pick is how they fight, and the forest leaves it (the body remembers).</summary>
    public static float Sum(ResidentRecord record, CompanionPickKind kind)
    {
        float total = 0f;
        AddFrom(PickMade(record, CompanionPickTier.Trusted), kind, Holds(record, CompanionPickTier.Trusted), ref total);
        AddFrom(PickMade(record, CompanionPickTier.Sworn), kind, true, ref total);
        return total;
    }

    /// <summary>True when one of their picks has <paramref name="kind"/>.</summary>
    public static bool Has(ResidentRecord record, CompanionPickKind kind)
    {
        foreach (CompanionPickEffect effect in Effects(record))
        {
            if (effect.kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The statuses their picks name for <paramref name="kind"/> (Signature Status, Signature Cures, Hits Lay Status).</summary>
    public static void StatusesOf(ResidentRecord record, CompanionPickKind kind, List<StatusEffectDefinition> into)
    {
        foreach (CompanionPickEffect effect in Effects(record))
        {
            if (effect.kind == kind && effect.status != null && !into.Contains(effect.status))
            {
                into.Add(effect.status);
            }
        }
    }

    /// <summary>The effects of the picks that count now (see <see cref="Sum"/>).</summary>
    public static IEnumerable<CompanionPickEffect> Effects(ResidentRecord record)
    {
        CompanionPick trusted = Holds(record, CompanionPickTier.Trusted) ? PickMade(record, CompanionPickTier.Trusted) : null;
        CompanionPick sworn = PickMade(record, CompanionPickTier.Sworn);
        if (trusted != null)
        {
            foreach (CompanionPickEffect effect in trusted.effects)
            {
                yield return effect;
            }
        }

        if (sworn != null)
        {
            foreach (CompanionPickEffect effect in sworn.effects)
            {
                yield return effect;
            }
        }
    }

    private static void AddFrom(CompanionPick pick, CompanionPickKind kind, bool counts, ref float total)
    {
        if (pick == null || !counts)
        {
            return;
        }

        foreach (CompanionPickEffect effect in pick.effects)
        {
            if (effect.kind == kind)
            {
                total += effect.amount;
            }
        }
    }

    // ----- Creature lore (Dragon's Dogma's pawns: they learn what they fight) -----

    /// <summary>How well they know a creature (0-3), from the kills of it counted along; Lore Faster brings it sooner.</summary>
    public static int LoreOf(ResidentRecord record, string creatureId)
    {
        if (record == null || string.IsNullOrEmpty(creatureId))
        {
            return 0;
        }

        return LoreLevel(record.DeedOf("kills:" + creatureId), Sum(record, CompanionPickKind.LoreFaster));
    }

    /// <summary>The lore level <paramref name="kills"/> make, with <paramref name="faster"/> (0.5: half the kills needed).</summary>
    public static int LoreLevel(int kills, float faster)
    {
        CompanionCallingSettings settings = CompanionCallingSettings.Current;
        float scale = Mathf.Clamp(1f - faster, 0.1f, 1f);
        int level = 0;
        for (int i = 1; i <= settings.LoreLevels; i++)
        {
            if (kills >= Mathf.CeilToInt(settings.LoreKills(i) * scale))
            {
                level = i;
            }
        }

        return level;
    }

    /// <summary>A share more damage against <paramref name="creatureId"/>: its lore level's, and Damage Against Known once known.</summary>
    public static float LoreDamage(ResidentRecord record, string creatureId)
    {
        int level = LoreOf(record, creatureId);
        return level <= 0 ? 0f : CompanionCallingSettings.Current.LoreDamage(level) + Sum(record, CompanionPickKind.DamageAgainstKnown);
    }

    /// <summary>The creatures they know, best first, as (id, level), for their card.</summary>
    public static List<(string id, int level)> Known(ResidentRecord record)
    {
        var known = new List<(string, int)>();
        if (record == null)
        {
            return known;
        }

        float faster = Sum(record, CompanionPickKind.LoreFaster);
        foreach (KeyValuePair<string, int> deed in record.Deeds)
        {
            if (deed.Key.StartsWith("kills:"))
            {
                int level = LoreLevel(deed.Value, faster);
                if (level > 0)
                {
                    known.Add((deed.Key.Substring(6), level));
                }
            }
        }

        known.Sort((a, b) => b.Item2 != a.Item2 ? b.Item2.CompareTo(a.Item2) : string.CompareOrdinal(a.Item1, b.Item1));
        return known;
    }

    /// <summary>A lore level as the card writes it: I, II, III.</summary>
    public static string Numeral(int level) => level <= 0 ? "" : level == 1 ? "I" : level == 2 ? "II" : level == 3 ? "III" : level.ToString();
}
