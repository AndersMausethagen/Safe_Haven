using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Quests pay Insight by how hard they are (the user, 2026-11-28): the rule's order on the shipped LevelingSettings, not its numbers.
/// </summary>
public sealed class QuestInsightTests
{
    private static QuestDefinition Quest(QuestRank rank, params ObjectiveType[] steps)
    {
        var quest = ScriptableObject.CreateInstance<QuestDefinition>();
        var serialized = new SerializedObject(quest);
        serialized.FindProperty("rank").enumValueIndex = (int)rank;
        SerializedProperty objectives = serialized.FindProperty("objectives");
        objectives.arraySize = steps.Length;
        for (int i = 0; i < steps.Length; i++)
        {
            objectives.GetArrayElementAtIndex(i).FindPropertyRelative("type").enumValueIndex = (int)steps[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        return quest;
    }

    [Test]
    public void HarderQuests_PayMoreInsight_AndEveryQuestPaysSome()
    {
        LevelingSettings rules = LevelingSettings.Current;
        Assert.IsNotNull(rules);
        QuestDefinition errand = Quest(QuestRank.Optional, ObjectiveType.CraftItem);
        QuestDefinition hunt = Quest(QuestRank.Optional, ObjectiveType.KillMonster);
        QuestDefinition longer = Quest(QuestRank.Optional, ObjectiveType.CraftItem, ObjectiveType.CraftItem);
        QuestDefinition story = Quest(QuestRank.MainStory, ObjectiveType.CraftItem);
        try
        {
            int errandInsight = QuestInsight.Listed(errand, rules);
            Assert.Greater(ExperienceTracker.InsightWorth(errandInsight), 0, "even an errand pays Insight once scaled");
            Assert.Greater(QuestInsight.Listed(hunt, rules), errandInsight, "a dangerous step pays more");
            Assert.Greater(QuestInsight.Listed(longer, rules), errandInsight, "another step pays more");
            Assert.Greater(QuestInsight.Listed(story, rules), errandInsight, "the main story pays most");
            StringAssert.Contains("Insight", story.DescribeRewards(), "the reward is promised in its words");
        }
        finally
        {
            Object.DestroyImmediate(errand);
            Object.DestroyImmediate(hunt);
            Object.DestroyImmediate(longer);
            Object.DestroyImmediate(story);
        }
    }

    [Test]
    public void AQuestsOwnExperience_IsItsInsight()
    {
        QuestDefinition quest = Quest(QuestRank.MainStory, ObjectiveType.KillMonster);
        try
        {
            var serialized = new SerializedObject(quest);
            serialized.FindProperty("experience").intValue = 7;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.AreEqual(7, QuestInsight.Listed(quest, LevelingSettings.Current));
        }
        finally
        {
            Object.DestroyImmediate(quest);
        }
    }
}
