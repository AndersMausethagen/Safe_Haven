/// <summary>
/// A resident's bond with the player (Docs/PeopleSystemReview_2026-11-23.md §1.1, the user's go-ahead of 2026-11-23): not only raids along
/// but a lesson taken, an ask answered, a wish met, kit given, a gift they love, a hard mark healed, help in a breach and a friend brought
/// home from the forest all grow it (PeopleSettings › Bond). The bond ranks (SettlementSettings › Bond Ranks: Trusted, Sworn; their
/// thresholds read as bond, a raid along being one) follow it, and each rank reached owes a passion pick once, and its own line once (2026-12-10).
/// Found again after the forest, they come home strangers: the bond starts again (their picks are not paid twice, their lines not said twice).
/// </summary>
public static class PeopleBond
{
    /// <summary>Their bond rank now, or null below the first.</summary>
    public static CompanionBondRank Rank(ResidentRecord record) =>
        record == null ? null : CompanionBond.RankFor(UnityEngine.Mathf.FloorToInt(record.Bond + 0.0001f), SettlementSettings.Current.BondRanks);

    /// <summary>
    /// The bond grows by <paramref name="amount"/> (<paramref name="why"/> for the log). A rank reached is told and owes a passion pick.
    /// True when it rose into a new rank.
    /// </summary>
    public static bool Grow(ResidentRecord record, float amount, string why)
    {
        if (record == null || record.Resident == null || amount <= 0f)
        {
            return false;
        }

        CompanionBondRank before = Rank(record);
        record.Bond += amount;
        CompanionBondRank after = Rank(record);
        // An oath sworn before the bond was there is kept once it is (CompanionCallings).
        CompanionCallings.KeepOath(record, Player.Current != null ? Player.Current.Bag : null);
        PlaytestLogger.Note(PlaytestLog.Bond, record.Resident.Id, UnityEngine.Mathf.RoundToInt(record.Bond * 100f), why);
        if (after == null || after == before)
        {
            return false;
        }

        bool owed = OweReachedRanks(record) > 0;
        // And its own line, said at the next talk, whatever raised the bond (TakeRankLine).
        OweRankLines(record);
        // The passion is promised only when a pick was owed now (found again and rising through a rank a second time owes none).
        PeopleNews.Tell($"{record.Resident.DisplayName} is {after.name} with you now" + (owed ? ": there is a passion they would grow." : "."),
            MessageKind.Gain);
        return true;
    }

    /// <summary>
    /// Owes the passion pick of every bond rank the bond reaches and has not paid yet: the one just reached, one passed on the way (a
    /// bond that jumped two ranks), and on load the ranks a save from before picks already held (bug hunt, 2026-11-25: a companion at 3
    /// raids in an old save was Trusted for good and never owed Trusted's pick, as a pick was only owed on crossing a rank). How many.
    /// </summary>
    public static int OweReachedRanks(ResidentRecord record)
    {
        int owed = 0;
        if (record == null || record.Resident == null)
        {
            return owed;
        }

        int bond = UnityEngine.Mathf.FloorToInt(record.Bond + 0.0001f);
        foreach (CompanionBondRank rank in SettlementSettings.Current.BondRanks)
        {
            if (rank != null && bond >= rank.raids && ResidentTalents.OwePick(record, rank.name))
            {
                owed++;
            }
        }

        return owed;
    }

    // ----- Rank lines (Docs/BondRankUpLines_2026-12-10.md, the user's answers of 2026-12-10) -----
    // Each rank reached owes its own line once, kept as a deed per rank as the picks are: owed when the rank is reached (Grow), said at
    // the next talk before any raid memory (ResidentNpc.Remembered). A deed goes through the forest with them (SettlementState.FindAgain),
    // so someone found again who climbs back to a rank doesn't say its line twice.

    /// <summary>A rank's line deed: reached, its line not said yet.</summary>
    public const int RankLineOwed = 1;
    /// <summary>A rank's line deed: said, or counted as said (reached in a save from before rank lines). Never said again by this person.</summary>
    public const int RankLineSaid = 2;

    /// <summary>The deed that keeps a rank's line (RankLineOwed, then RankLineSaid).</summary>
    public static string RankLineDeed(CompanionBondRank rank) => "rankline:" + rank.name;

    /// <summary>Every rank the bond reaches whose line was never owed now owes it: the one just reached, and one passed on the way (a bond
    /// that jumped two ranks). Nothing with Rank Line Each Rank off (PeopleSettings). How many.</summary>
    public static int OweRankLines(ResidentRecord record)
    {
        int owed = 0;
        if (record == null || record.Resident == null || !PeopleSettings.Current.RankLineEachRank)
        {
            return owed;
        }

        int bond = UnityEngine.Mathf.FloorToInt(record.Bond + 0.0001f);
        foreach (CompanionBondRank rank in SettlementSettings.Current.BondRanks)
        {
            if (rank != null && bond >= rank.raids && record.DeedOf(RankLineDeed(rank)) == 0)
            {
                record.AddDeed(RankLineDeed(rank), RankLineOwed);
                owed++;
            }
        }

        return owed;
    }

    /// <summary>True while <paramref name="rank"/>'s line waits to be said: owed, and the bond is at the rank now (a line owed when the
    /// forest took them waits until they have climbed back to it).</summary>
    public static bool OwesRankLine(ResidentRecord record, CompanionBondRank rank) =>
        record != null && rank != null && PeopleSettings.Current.RankLineEachRank && record.DeedOf(RankLineDeed(rank)) == RankLineOwed
        && UnityEngine.Mathf.FloorToInt(record.Bond + 0.0001f) >= rank.raids;

    /// <summary>
    /// The line of the lowest rank whose line waits, now said: one a talk, so a bond that jumped two ranks says Trusted's, then Sworn's.
    /// Their own Rose In Rank line at the rank's place, else the general one (<paramref name="general"/>). Null when none waits (a rank
    /// with no line at all is counted as said).
    /// </summary>
    public static string TakeRankLine(ResidentRecord record, System.Collections.Generic.IReadOnlyList<CompanionMemoryLines> general)
    {
        if (record == null || record.Resident == null)
        {
            return null;
        }

        System.Collections.Generic.IReadOnlyList<CompanionBondRank> ranks = SettlementSettings.Current.BondRanks;
        for (int i = 0; i < ranks.Count; i++)
        {
            if (OwesRankLine(record, ranks[i]))
            {
                MarkRankLineSaid(record, ranks[i]);
                string line = CompanionBond.RankLineFor(i, record.Resident.Id, record.Resident.MemoryLines, general);
                if (line != null)
                {
                    return line;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// On load (SaveMapper), what a save from before rank lines left is settled, once and in this order: a Rose In Rank raid memory still
    /// waiting becomes the line of the rank they hold, owed (TurnRankMemoryIntoLine), then every rank reached before with no line deed
    /// counts as said (CountReachedRankLinesSaid).
    /// </summary>
    public static void SettleRankLinesOnLoad(ResidentRecord record)
    {
        TurnRankMemoryIntoLine(record);
        CountReachedRankLinesSaid(record);
    }

    /// <summary>
    /// A Rose In Rank raid memory waiting to be said (left by a save from before rank lines, or by Rank Line Each Rank off: on, a raid that
    /// crosses a rank keeps its other memory) becomes the line of the rank they hold, owed, said once by TakeRankLine as every rank line is,
    /// lowest first. The memory goes, so the rank is not said twice: said from the memory at the talk, a rise to Sworn before that talk
    /// said Sworn's line twice and Trusted's never (review of 2026-12-10). A held rank whose line is already owed or said owes nothing more.
    /// Nothing with Rank Line Each Rank off, or below the first rank. True when the memory was turned.
    /// </summary>
    public static bool TurnRankMemoryIntoLine(ResidentRecord record)
    {
        if (record == null || record.Resident == null || record.Memory != CompanionMemory.RoseInRank || !PeopleSettings.Current.RankLineEachRank)
        {
            return false;
        }

        CompanionBondRank held = Rank(record);
        if (held == null)
        {
            return false;
        }

        if (record.DeedOf(RankLineDeed(held)) == 0)
        {
            record.AddDeed(RankLineDeed(held), RankLineOwed);
        }

        record.Memory = CompanionMemory.None;
        return true;
    }

    /// <summary>
    /// On load: a rank reached with no line deed was reached before rank lines (a save from before 2026-12-10, or with Rank Line Each Rank
    /// off), and its line counts as said, so an old save doesn't suddenly owe lines for ranks reached long ago. Reached: held now, or its
    /// passion pick was owed once (ResidentTalents.PickDeed, kept through the forest), so someone found again before rank lines and climbing
    /// back doesn't say a line they said in the old way (the user's answer 5: once per person). With Picks At Bond Ranks off there is no such
    /// evidence for a rank not held. A rank reached since owes its line as a deed, which this leaves alone. How many.
    /// </summary>
    public static int CountReachedRankLinesSaid(ResidentRecord record)
    {
        int counted = 0;
        if (record == null || record.Resident == null)
        {
            return counted;
        }

        int bond = UnityEngine.Mathf.FloorToInt(record.Bond + 0.0001f);
        foreach (CompanionBondRank rank in SettlementSettings.Current.BondRanks)
        {
            if (rank != null && (bond >= rank.raids || record.DeedOf(ResidentTalents.PickDeed(rank.name)) > 0) && record.DeedOf(RankLineDeed(rank)) == 0)
            {
                record.AddDeed(RankLineDeed(rank), RankLineSaid);
                counted++;
            }
        }

        return counted;
    }

    /// <summary>
    /// On load, for someone the forest has (SaveMapper): a rank whose passion pick was owed (ResidentTalents.PickDeed) with no line deed was
    /// reached before rank lines, and its line counts as said, so found again and climbing back they don't say it twice. A line still owed
    /// when the forest took them stays owed. How many.
    /// </summary>
    public static int CountReachedRankLinesSaid(FallenRecord lost)
    {
        int counted = 0;
        if (lost?.Deeds == null)
        {
            return counted;
        }

        foreach (CompanionBondRank rank in SettlementSettings.Current.BondRanks)
        {
            if (rank != null && lost.Deeds.TryGetValue(ResidentTalents.PickDeed(rank.name), out int picked) && picked > 0
                && (!lost.Deeds.TryGetValue(RankLineDeed(rank), out int line) || line == 0))
            {
                lost.Deeds[RankLineDeed(rank)] = RankLineSaid;
                counted++;
            }
        }

        return counted;
    }

    /// <summary>Every rank they hold owes its line again, said or not (a cheat: PeopleCheats.RankLinesAgain, to hear them on an old save). How many.</summary>
    public static int OweHeldRankLinesAgain(ResidentRecord record)
    {
        int owed = 0;
        if (record == null || record.Resident == null)
        {
            return owed;
        }

        int bond = UnityEngine.Mathf.FloorToInt(record.Bond + 0.0001f);
        foreach (CompanionBondRank rank in SettlementSettings.Current.BondRanks)
        {
            if (rank != null && bond >= rank.raids)
            {
                record.ForgetDeed(RankLineDeed(rank));
                record.AddDeed(RankLineDeed(rank), RankLineOwed);
                owed++;
            }
        }

        // Each held rank says its own line now: a Rose In Rank memory still waiting would say a rank once more.
        if (owed > 0 && record.Memory == CompanionMemory.RoseInRank && PeopleSettings.Current.RankLineEachRank)
        {
            record.Memory = CompanionMemory.None;
        }

        return owed;
    }

    private static void MarkRankLineSaid(ResidentRecord record, CompanionBondRank rank)
    {
        int had = record.DeedOf(RankLineDeed(rank));
        if (had < RankLineSaid)
        {
            record.AddDeed(RankLineDeed(rank), RankLineSaid - had);
        }
    }

    /// <summary>A friend of theirs (Friendly or better) was brought home from the forest by the player: their bond grows.</summary>
    public static void FriendBroughtHome(SettlementState home, ResidentDefinition found)
    {
        if (home == null || found == null)
        {
            return;
        }

        foreach (ResidentRecord other in home.Residents)
        {
            if (other.Resident != found && PeopleStandings.LevelOf(home.StandingOf(found.Id, other.Resident.Id)) >= 1)
            {
                Grow(other, PeopleSettings.Current.BondFriendHome, "friend brought home");
            }
        }
    }

    /// <summary>True when <paramref name="record"/> is one of the player's own people (in their own Haven's state), not a copy of a friend's:
    /// what quests count (GameEventKind.PersonRanked and the like).</summary>
    public static bool IsOwn(ResidentRecord record) =>
        record?.Resident != null && GameSession.Home != null && GameSession.Home.Find(record.Resident) == record;
}
