using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The skill bar's plate (the UI review of 2026-12-07): behind the slots, and a rule between the skills and the
/// consumables.</summary>
public sealed class SkillBarPlateTests
{
    [Test]
    public void ThePlateSitsBehindTheSlots_AndTheRuleBetweenSkillsAndConsumables()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/SkillHUD.prefab");
        Assert.IsNotNull(prefab, "SkillHUD prefab");
        var hud = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        try
        {
            SkillBarView view = hud.GetComponentInChildren<SkillBarView>(true);
            typeof(SkillBarView).GetMethod("BuildPlate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);

            var bar = (RectTransform)view.transform;
            Transform plate = bar.Find("Hearthline Plate");
            Transform first = bar.Find("Skill Slot 1");
            Assert.IsNotNull(plate, "a plate is built");
            Assert.Less(plate.GetSiblingIndex(), first.GetSiblingIndex(), "drawn before (behind) the slots");

            var rule = (RectTransform)bar.Find("Skill Item Rule");
            Assert.IsNotNull(rule, "a rule between the skills and the consumables");
            float x = Centre(bar, rule);
            float lastSkillRight = Edge(bar, (RectTransform)bar.Find($"Skill Slot {SkillLoadout.SkillSlotCount}"), true);
            float firstItemLeft = Edge(bar, (RectTransform)bar.Find($"Skill Slot {SkillLoadout.SkillSlotCount + 1}"), false);
            Assert.Greater(x, lastSkillRight - 0.01f, "right of the last skill");
            Assert.Less(x, firstItemLeft + 0.01f, "left of the first consumable");

            typeof(SkillBarView).GetMethod("BuildPlate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);
            int plates = 0;
            foreach (Transform child in bar)
            {
                plates += child.name == "Hearthline Plate" ? 1 : 0;
            }

            Assert.AreEqual(1, plates, "built once");
        }
        finally
        {
            Object.DestroyImmediate(hud);
        }
    }

    private static float Centre(RectTransform bar, RectTransform part) =>
        bar.InverseTransformPoint(part.TransformPoint(part.rect.center)).x;

    private static float Edge(RectTransform bar, RectTransform slot, bool right) =>
        bar.InverseTransformPoint(slot.TransformPoint(new Vector3(right ? slot.rect.xMax : slot.rect.xMin, 0f, 0f))).x;
}
