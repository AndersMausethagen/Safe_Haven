using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The build menu's organisation (the review of 2026-12-05): what goes together stands together in a tab, and what holds the Haven
/// has a tab of its own. Read from the game's own buildings.</summary>
public sealed class BuildMenuTests
{
    private static List<BuildingDefinition> Tab(BuildCategory category)
    {
        var list = new List<BuildingDefinition>();
        foreach (BuildingDefinition building in ContentDatabase.Current.Buildings)
        {
            if (building != null && building.ShowInBuildMenu && BuildCategories.Of(building) == category)
            {
                list.Add(building);
            }
        }

        list.Sort(BuildCategories.CompareInTab);
        return list;
    }

    [Test]
    public void AStationsExtensions_StandRightAfterIt()
    {
        List<BuildingDefinition> stations = Tab(BuildCategory.Stations);
        int checkedOnes = 0;
        for (int i = 0; i < stations.Count; i++)
        {
            BuildingDefinition parent = stations[i].Extends;
            if (parent == null || !stations.Contains(parent))
            {
                continue;
            }

            int at = stations.IndexOf(parent);
            Assert.Greater(i, at, $"{stations[i].name} comes after its {parent.name}");
            for (int between = at + 1; between < i; between++)
            {
                Assert.AreEqual(parent, stations[between].Extends, $"only {parent.name}'s own add-ons between it and {stations[i].name}, not {stations[between].name}");
            }

            checkedOnes++;
        }

        Assert.Greater(checkedOnes, 3, "the game has add-ons to check");
    }

    [Test]
    public void AWallsGate_StandsRightAfterIt()
    {
        List<BuildingDefinition> walls = Tab(BuildCategory.Walls);
        int gates = 0;
        foreach (BuildingDefinition wall in walls)
        {
            if (wall.GateVersion != null && walls.Contains(wall.GateVersion))
            {
                Assert.AreEqual(walls.IndexOf(wall) + 1, walls.IndexOf(wall.GateVersion), $"{wall.GateVersion.name} right after {wall.name}");
                gates++;
            }
        }

        Assert.Greater(gates, 2);
    }

    [Test]
    public void WhatHoldsTheHaven_HasTheDefenceTab()
    {
        int defences = 0;
        foreach (BuildingDefinition building in ContentDatabase.Current.Buildings)
        {
            if (building == null || building.Prefab == null)
            {
                continue;
            }

            bool holds = building.Prefab.GetComponent<SpikeTrap>() != null || building.Prefab.GetComponent<WardTotem>() != null
                         || building.Prefab.GetComponent<WatchPostArcher>() != null || building.Prefab.GetComponent<TorchFuel>() != null;
            if (holds)
            {
                Assert.AreEqual(BuildCategory.Defence, BuildCategories.Of(building), $"{building.name} keeps the Haven: on the Defence tab");
                defences++;
            }
        }

        Assert.GreaterOrEqual(defences, 4);
        Assert.AreEqual("Defence", BuildCategories.Name(BuildCategory.Defence));
    }

    [Test]
    public void AnEffectsTime_IsAFewLetters()
    {
        Assert.AreEqual("1h", PlayerConditionsView.Short(3700f));
        Assert.AreEqual("4m", PlayerConditionsView.Short(230f));
        Assert.AreEqual("38s", PlayerConditionsView.Short(37.2f));
        Assert.AreEqual("", PlayerConditionsView.Short(-1f), "the mist's grip: no time");
    }
}
