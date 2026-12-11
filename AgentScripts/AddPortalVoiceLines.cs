#error Retired 2026-12-11: run once; Assets/_Project/Resources/PortalVoiceSettings.asset is the source of truth now (AgentScripts/RETIRED.md). Make small targeted edits to it.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-off: the portal's voice (Docs/PortalRaidLines_2026-12-10.md, the 15 raid lines with the first version of each main line, and
/// the home-stay line of Docs/DeepDive2_FirstTwoHours_2026-12-10.md question 3, as the user approved them on 2026-12-10). Makes
/// Assets/_Project/Resources/PortalVoiceSettings.asset when it is missing and adds each line whose id it doesn't hold yet. It never
/// changes a row that is there, so it is safe to run again; afterwards the asset is the source of truth (AgentScripts/RETIRED.md).
/// Run with:
/// unity command script run --file AgentScripts/AddPortalVoiceLines.cs --entry AddPortalVoiceLines.Run
/// Then Safe Haven › Voice Lines: Find lines, speak the new ones (the portal's voice, calm), Add to the game.
/// </summary>
public static class AddPortalVoiceLines
{
    private const string AssetPath = "Assets/_Project/Resources/PortalVoiceSettings.asset";
    private const string Raids = "Assets/_Project/Data/Raids/";

    private struct Row
    {
        public string Id;
        public PortalMoment Moment;
        public string Raid;
        public int Stage;
        public bool Freed;
        public string Text;
    }

    private static Row R(string id, PortalMoment moment, string raid, int stage, string words, bool freed = false) =>
        new Row { Id = id, Moment = moment, Raid = raid, Stage = stage, Freed = freed, Text = "<i>" + words + "</i>" };

    private static readonly Row[] Lines =
    {
        R("arrive-woods", PortalMoment.Arrival, "MistyWoods", 0, "Into the mist again, little one. Take what you need, and listen for me."),
        R("arrive-valley", PortalMoment.Arrival, "TrollValley", 0, "The valley's old road. Walk softly, little one: the trolls sleep lightly, and I am far away."),
        R("arrive-marsh", PortalMoment.Arrival, "MossMarsh", 0, "The fen, little one. Lights walk on the water here, and none of them are mine."),
        R("stage1-woods", PortalMoment.Stage, "MistyWoods", 1, "The mist is waking, little one. It gives more now, and it will want more back."),
        R("stage1-valley", PortalMoment.Stage, "TrollValley", 1, "Listen. Stones moving on the slopes. The valley knows you are here, little one."),
        R("stage1-marsh", PortalMoment.Stage, "MossMarsh", 1, "The mist is dancing on the pools. That is the fen, looking for you."),
        R("stage2-woods", PortalMoment.Stage, "MistyWoods", 2, "Howling. Whatever was wandering is hunting now, little one, and it is hunting you."),
        R("stage2-valley", PortalMoment.Stage, "TrollValley", 2, "Feel that, under your feet? The trolls are awake, and they are coming down the valley."),
        R("stage2-marsh", PortalMoment.Stage, "MossMarsh", 2, "The peat is giving up its dead. What the fen drowned, it is sending after you, little one."),
        R("stage3", PortalMoment.Stage, null, 3, "Leave the rest, little one. Come home."),
        R("exit-lit", PortalMoment.ExitLit, null, 0, "I see your light, little one. Hold the circle. They will see it too."),
        R("portal-open", PortalMoment.PortalOpen, null, 0, "I am here, little one. Step through when you choose. I will wait."),
        R("portal-open-freed", PortalMoment.PortalOpen, null, 0, "I am here, little one. Bring them into my circle, and I will take them home first.", freed: true),
        R("overtime", PortalMoment.Overtime, null, 0, "Every stone is my door now. Stay if you must, little one, but I cannot hold them all for long."),
        R("overtime-closing", PortalMoment.OvertimeClosing, null, 0, "My doors are closing. I can catch you, little one, but not what you carry."),
        R("home-wait", PortalMoment.HomeStay, null, 0, "I can open the way, little one. Someone still waits for you in the mist."),
    };

    public static string Run()
    {
        var settings = AssetDatabase.LoadAssetAtPath<PortalVoiceSettings>(AssetPath);
        bool created = settings == null;
        if (created)
        {
            settings = ScriptableObject.CreateInstance<PortalVoiceSettings>();
            AssetDatabase.CreateAsset(settings, AssetPath);
        }

        var serialized = new SerializedObject(settings);
        SerializedProperty rows = serialized.FindProperty("lines");
        var have = new HashSet<string>();
        for (int i = 0; i < rows.arraySize; i++)
        {
            have.Add(rows.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue);
        }

        var added = new List<string>();
        var missingRaids = new List<string>();
        foreach (Row line in Lines)
        {
            if (have.Contains(line.Id))
            {
                continue;
            }

            RaidDefinition raid = null;
            if (!string.IsNullOrEmpty(line.Raid))
            {
                raid = AssetDatabase.LoadAssetAtPath<RaidDefinition>(Raids + line.Raid + ".asset");
                if (raid == null)
                {
                    // A biome line without its raid would be said in every raid: left out, and reported.
                    missingRaids.Add(line.Id + " (" + line.Raid + ")");
                    continue;
                }
            }

            int index = rows.arraySize;
            rows.arraySize = index + 1;
            SerializedProperty row = rows.GetArrayElementAtIndex(index);
            row.FindPropertyRelative("id").stringValue = line.Id;
            row.FindPropertyRelative("moment").enumValueIndex = (int)line.Moment;
            row.FindPropertyRelative("raid").objectReferenceValue = raid;
            row.FindPropertyRelative("stage").intValue = line.Stage;
            row.FindPropertyRelative("someoneFreed").boolValue = line.Freed;
            row.FindPropertyRelative("text").stringValue = line.Text;
            row.FindPropertyRelative("clip").objectReferenceValue = null;
            added.Add(line.Id);
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssetIfDirty(settings);
        return $"{(created ? "Made" : "Kept")} {AssetPath}: {added.Count} lines added ({string.Join(", ", added)}), {rows.arraySize} in all."
               + (missingRaids.Count > 0 ? " Raid missing, not added: " + string.Join(", ", missingRaids) : "");
    }
}
