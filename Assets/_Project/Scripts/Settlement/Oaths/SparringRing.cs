using UnityEngine;

/// <summary>
/// The Sparring Ring's oath (Docs/HavenOaths_2026-12-08.md), with the Ring standing: each dawn at home, everyone living there who fights
/// (a resident with a way of fighting, not away) drills, practising their fighting skill Drill Share of a raid along's practice for each
/// tier of the Ring (ResidentTalents), so the Haven's people grow into defenders and companions by themselves. Its straw warrior
/// (SparringDummy) is for the player.
/// </summary>
public static class SparringRing
{
    /// <summary>How much practice a dawn's drill gives at <paramref name="tier"/>, against a raid along's <paramref name="raidPractice"/>. Pure.</summary>
    public static float DrillPractice(int tier, float raidPractice, float share) => tier <= 0 ? 0f : raidPractice * share * tier;

    /// <summary>The dawn's drill. Returns how many drilled.</summary>
    public static int Drill(SettlementState home)
    {
        int tier = HavenOaths.TierIn(home, OathSettings.SparringRing, HavenSettings.Current);
        if (home == null || tier <= 0)
        {
            return 0;
        }

        LevelingSettings rules = LevelingSettings.Current;
        PeopleSettings people = PeopleSettings.Current;
        int drilled = 0;
        foreach (ResidentRecord record in home.Residents)
        {
            if (record == null || record.IsAway || record.Resident == null || record.Resident.RaidCompanion == null)
            {
                continue;
            }

            float practice = DrillPractice(tier, rules.TierExperience(tier) * people.RaidPractice, OathSettings.Current.DrillShare);
            ResidentTalents.Practise(record, ResidentTalents.FightSkill(record), tier, practice);
            drilled++;
        }

        return drilled;
    }
}
