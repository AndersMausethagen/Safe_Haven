using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The playtest of 2026-11-30:
/// - Repairs are ordered, then hammered over time by how hurt a building is (no mending all at once from the portal).
/// - Residents work a tree as the player does: it falls and is cut up, their logs come a share with each step, and they swing an axe,
///   not their job's hammer ("the NPC should act a lot like the player ... no items should teleport, no shortcut on work").
/// </summary>
public sealed class ResidentWorkLikePlayerTests
{
    private GameObject holder;
    private BuildingDefinition definition;

    [TearDown]
    public void TearDown()
    {
        if (holder != null) Object.DestroyImmediate(holder);
        if (definition != null) Object.DestroyImmediate(definition);
    }

    [Test]
    public void ARepairOrder_IsSaved_AndABuildingWithoutOneSavesAsBefore()
    {
        definition = ScriptableObject.CreateInstance<BuildingDefinition>();
        definition.name = "Test Hut";
        definition.ConfigureBuildingUp(6f, 5, new[] { new BuildingLevel { title = "Sturdy", work = 8f } });
        holder = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var building = holder.AddComponent<BuildingObject>();
        var data = new SerializedObject(building);
        data.FindProperty("definition").objectReferenceValue = definition;
        data.ApplyModifiedPropertiesWithoutUndo();
        Construction construction = holder.AddComponent<Construction>();

        construction.RestoreState("1,1,0,1");
        Assert.IsFalse(construction.RepairOrdered);
        Assert.AreEqual("1,1,0,1", construction.CaptureState(), "no repair: saved as it always was");

        construction.RestoreState("1,1,0,1,,,r0.4");
        Assert.IsTrue(construction.RepairOrdered, "an ordered repair comes back from a save");
        Assert.AreEqual("1,1,0,1,,,r0.4", construction.CaptureState(), "with the share it paid for, so later harm isn't mended free");

        construction.RestoreState("1,1,0,1,,,r");
        Assert.AreEqual("1,1,0,1,,,r1", construction.CaptureState(), "a bare order: all of it");

        construction.RestoreState("1,1,0,1");
        Assert.IsFalse(construction.RepairOrdered, "and goes with a save without one");
    }

    [Test]
    public void ARepair_TakesLongerForABiggerBuilding_AndAWholeRepairNeverNothing()
    {
        ConstructionSettings settings = ConstructionSettings.Current;
        var hut = ScriptableObject.CreateInstance<BuildingDefinition>();
        var hall = ScriptableObject.CreateInstance<BuildingDefinition>();
        var fence = ScriptableObject.CreateInstance<BuildingDefinition>();
        try
        {
            hut.ConfigureBuildingUp(20f, 5, new BuildingLevel[0]);
            hall.ConfigureBuildingUp(120f, 5, new BuildingLevel[0]);
            fence.ConfigureBuildingUp(0f, 5, new BuildingLevel[0]);
            Assert.Greater(settings.FullRepairWork(hall), settings.FullRepairWork(hut), "a hall takes longer to mend than a hut");
            Assert.Less(settings.FullRepairWork(hall), 120f, "mending takes less than building it");
            Assert.Greater(settings.FullRepairWork(fence), 0f, "even a piece that stands at once takes some hammering");
        }
        finally
        {
            Object.DestroyImmediate(hut);
            Object.DestroyImmediate(hall);
            Object.DestroyImmediate(fence);
        }
    }

    [Test]
    public void ATreesLogs_AreSpreadOverTheWork_AndAllArrive()
    {
        var oak = ScriptableObject.CreateInstance<ItemDefinition>();
        var hard = ScriptableObject.CreateInstance<ItemDefinition>();
        try
        {
            var owed = new List<ItemAmount> { new ItemAmount(oak, 7), new ItemAmount(hard, 2) };
            var steps = new List<int>();
            int total = 0;
            for (int left = 5; left >= 1; left--)
            {
                int now = RingWork.ShareOf(owed, left).Sum(a => a.Amount);
                steps.Add(now);
                total += now;
            }

            Assert.AreEqual(9, total, "every log the tree owed, no more");
            Assert.IsEmpty(owed);
            Assert.IsTrue(steps.All(n => n >= 1 && n <= 2), $"an even share each step: {string.Join(",", steps)}");

            owed.Add(new ItemAmount(oak, 4));
            Assert.AreEqual(4, RingWork.ShareOf(owed, 1).Sum(a => a.Amount), "the last step takes the rest (the player cut the others)");
        }
        finally
        {
            Object.DestroyImmediate(oak);
            Object.DestroyImmediate(hard);
        }
    }

    [Test]
    public void AtATreeOrRock_AnyoneSwingsAnAxeOrPick_WithItsSound()
    {
        WorkerSettings settings = WorkerSettings.Current;
        Assert.IsNotNull(settings.FellingGesture, "a felling gesture, not the job's hammering");
        Assert.IsNotNull(settings.QuarryGesture);
        foreach (JobDefinition job in settings.Fellers.Concat(settings.Quarriers).Where(j => j != null))
        {
            Assert.AreNotEqual(job.WorkGesture, settings.FellingGesture, $"{job.name}'s own gesture is not the axe: the setting is what shows it");
        }

        foreach (EmoteDefinition swing in new[] { settings.FellingGesture, settings.QuarryGesture })
        {
            var clip = new SerializedObject(swing).FindProperty("clip").objectReferenceValue as AnimationClip;
            Assert.IsNotNull(clip, swing.name);
            Assert.IsTrue(clip.humanMotion, $"{swing.name} plays on any resident (humanoid)");
        }

        Assert.IsNotNull(settings.FellingSound);
        Assert.IsNotNull(settings.QuarrySound);
        Assert.Greater(settings.SectionSeconds, 0f);
    }

    [Test]
    public void ThePortal_NoLongerMendsEverythingAtOnce()
    {
        string portal = System.IO.File.ReadAllText("Assets/_Project/Scripts/Settlement/HomePortalMenu.cs");
        StringAssert.DoesNotContain("MendAction", portal);
        StringAssert.DoesNotContain("OneByOneAction", portal);
        string repairs = System.IO.File.ReadAllText("Assets/_Project/Scripts/Settlement/BuildingRepairs.cs");
        StringAssert.DoesNotContain("health.Heal(", repairs, "repairs are hammered (Construction), never healed at once");
    }
}
