using UnityEngine;

/// <summary>
/// The F1 menu's People tab (Docs/PeopleSystemReview_2026-11-23.md §2.9): reach the people's states a playtest must see quickly (inspired,
/// a pick owed, a mark, friends and rivals, a rank) without weeks of play. Each is a cheat: the run's log marks it (Cheats.Used).
/// Only one's own Haven, as the people are its.
/// </summary>
public static class PeopleCheats
{
    private const string NotHome = "Only in your own Haven.";

    private static SettlementState Home => Place.InOwnHaven ? GameSession.Home : null;

    public static string InspireEveryone()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        foreach (ResidentRecord record in home.Residents)
        {
            record.Inspiration = Inspirations.Choose(record, Random.value);
            record.InspiredOn = home.DaysPassed;
        }

        return Cheats.Done("People: inspire", $"{home.Residents.Count} inspired.");
    }

    public static string MorningNow()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        PeopleDay.MorningNow(home);
        return Cheats.Done("People: morning", "A people's morning: friendships near work, Bright ones may wake inspired.");
    }

    public static string JobLevels(int levels)
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        LevelingSettings rules = LevelingSettings.Current;
        foreach (ResidentRecord record in home.Residents)
        {
            ProficiencyDefinition skill = ResidentTalents.JobSkill(record);
            if (skill != null)
            {
                int to = Mathf.Min(rules.MaxLevel, ResidentTalents.LevelOf(record, skill) + levels);
                record.Talents.SetExperience(skill.Id, rules.TotalExperienceFor(to));
            }
        }

        return Cheats.Done("People: levels", $"+{levels} levels in everyone's job skill.");
    }

    public static string PickEach()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        foreach (ResidentRecord record in home.Residents)
        {
            record.Talents.SetPicksOwed(record.Talents.PicksOwed + 1);
        }

        return Cheats.Done("People: picks", "Each has a passion to grow: talk to them, or their window's Talents.");
    }

    public static string BondEach(float amount)
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        foreach (ResidentRecord record in home.Residents)
        {
            PeopleBond.Grow(record, amount, "cheat");
        }

        return Cheats.Done("People: bond", $"Everyone's bond +{amount:0.#}.");
    }

    /// <summary>Each one says the lines of the bond ranks they hold again, one a talk (PeopleBond.OweHeldRankLinesAgain): to hear them on
    /// a save from before rank lines, where held ranks count as said.</summary>
    public static string RankLinesAgain()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        int owed = 0;
        foreach (ResidentRecord record in home.Residents)
        {
            owed += PeopleBond.OweHeldRankLinesAgain(record);
        }

        return Cheats.Done("People: rank lines", $"{owed} rank lines to hear again: talk to them.");
    }

    /// <summary>Everyone's own quest counts as done and the bond reaches the oath: a calling's stand opens (CompanionCallings).</summary>
    public static string OathEach()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        float oath = CompanionCallingSettings.Current.OathBond;
        foreach (ResidentRecord record in home.Residents)
        {
            if (record.DeedOf(CompanionCallings.OathDeed) == 0)
            {
                record.AddDeed(CompanionCallings.OathDeed, 1);
            }

            PeopleBond.Grow(record, Mathf.Max(0f, oath - record.Bond), "cheat: oath");
        }

        return Cheats.Done("People: oath", "Everyone is Oathbound: a calling with a stand has it (hold the companion key on a raid).");
    }

    /// <summary>Kills of every creature the journal lists, for everyone: creature lore comes sooner (CompanionCallings.LoreOf).</summary>
    public static string LoreEach(int kills)
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        foreach (ResidentRecord record in home.Residents)
        {
            foreach (MonsterDefinition creature in JournalSettings.Current.Creatures)
            {
                if (creature != null && !string.IsNullOrEmpty(creature.Id))
                {
                    record.AddDeed("kills:" + creature.Id, kills);
                }
            }
        }

        return Cheats.Done("People: lore", $"+{kills} kills of every creature for everyone.");
    }

    /// <summary>Every companion's signature is ready again (on a raid).</summary>
    public static string SignatureReady()
    {
        int ready = 0;
        foreach (Companion companion in Companion.Active)
        {
            if (companion != null && companion.Calling != null)
            {
                companion.Calling.ResetCooldown();
                ready++;
            }
        }

        return ready > 0 ? Cheats.Done("People: signature", "The companion's signature is ready.") : "No companion with a calling here.";
    }

    public static string MarkEach(string markId)
    {
        SettlementState home = Home;
        MarkDefinition mark = ResidentMarks.Find(markId);
        if (home == null || mark == null)
        {
            return home == null ? NotHome : $"No mark {markId}.";
        }

        foreach (ResidentRecord record in home.Residents)
        {
            ResidentMarks.Give(record, mark);
        }

        return Cheats.Done("People: mark", $"Everyone carries {mark.DisplayName}.");
    }

    public static string HealEveryMark()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        int healed = 0;
        foreach (ResidentRecord record in home.Residents)
        {
            foreach (MarkDefinition mark in ResidentMarks.Of(record))
            {
                if (!mark.Good && record.RemoveMark(mark.Id))
                {
                    healed++;
                }
            }
        }

        return Cheats.Done("People: heal", $"{healed} hard marks gone.");
    }

    /// <summary>Every standing pushed to its end: friends (Friendly or better) become Friends, frictions (Cool or worse) Rivals.</summary>
    public static string Extremes()
    {
        SettlementState home = Home;
        if (home == null)
        {
            return NotHome;
        }

        int changed = 0;
        foreach (ResidentRecord a in home.Residents)
        {
            foreach (ResidentRecord b in home.Residents)
            {
                if (a == b || string.CompareOrdinal(a.Resident.Id, b.Resident.Id) > 0)
                {
                    continue;
                }

                int level = PeopleStandings.LevelOf(home, a, b);
                if (level != 0)
                {
                    home.SetStanding(a.Resident.Id, b.Resident.Id, level > 0 ? 2f : -2f);
                    changed++;
                }
            }
        }

        return Cheats.Done("People: standings", $"{changed} pairs are Friends or Rivals now.");
    }

    public static string SceneSoon()
    {
        if (Home == null || SmallScenes.Current == null)
        {
            return NotHome;
        }

        SmallScenes.Current.Soon();
        return Cheats.Done("People: scene", "A small scene starts as soon as two who may are free.");
    }
}
