/// <summary>
/// The Insight a quest gives when it is done, by how hard it is (the user, 2026-11-28: "quest rewards on most quests should be a sum of
/// Insight, based on how difficult they are"): a base by its rank (main story most, side quests and rescues next, errands and Haven
/// work least), more for each step past the first and more again for each dangerous one (a kill, raids, a rescue, a breach held,
/// something torn down). A quest's own Experience, when set, is its amount instead. One rule for the payout (ExperienceTracker) and
/// the words that promise it (QuestDefinition.DescribeRewards). These are listed amounts: LevelingSettings › Insight Scale applies.
/// </summary>
public static class QuestInsight
{
    /// <summary>The listed Insight <paramref name="quest"/> gives.</summary>
    public static int Listed(QuestDefinition quest, LevelingSettings rules)
    {
        if (quest == null)
        {
            return 0;
        }

        if (quest.Experience > 0 || rules == null)
        {
            return quest.Experience;
        }

        int amount = quest.Rank switch
        {
            QuestRank.MainStory => rules.MainQuestInsight,
            QuestRank.SideQuest or QuestRank.Rescue => rules.SideQuestInsight,
            _ => rules.QuestExperience,
        };

        int steps = 0;
        foreach (QuestObjective objective in quest.Objectives)
        {
            if (objective == null)
            {
                continue;
            }

            if (steps++ > 0)
            {
                amount += rules.QuestStepInsight;
            }

            if (IsDangerous(objective.Type))
            {
                amount += rules.QuestDangerInsight;
            }
        }

        return amount;
    }

    private static bool IsDangerous(ObjectiveType type) => type is ObjectiveType.KillMonster or ObjectiveType.CompleteRaids
        or ObjectiveType.RescuePerson or ObjectiveType.DefendBreach or ObjectiveType.DestroyBuilding;
}
