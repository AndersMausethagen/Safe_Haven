using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Painted things that are only decoration where they are painted elsewhere, but solid and gathered in remembered places (the Haven,
/// TerrainTreeMemory): the user, 2026-11-29, "a lot of painted rocks and stones on the haven terrain without collision. They should
/// have collision and be mineable". The raids paint the same stones, and cairns and waystones are built of them, so their prefabs stay
/// as they are; a remembered place's runtime terrain draws them as their gatherable twins instead (<see cref="Apply"/>), which
/// TerrainNodeHarvesting then gathers and PaintedColliders makes solid.
/// </summary>
[CreateAssetMenu(fileName = "PaintedGatheringSettings", menuName = "Safe Haven/Settings/Painted Gathering Settings")]
public sealed class PaintedGatheringSettings : GameSettings<PaintedGatheringSettings>
{
    [Serializable]
    public struct Twin
    {
        [Tooltip("The painted decoration (the raids' undergrowth).")]
        public GameObject painted;
        [Tooltip("What it is in a remembered place: the same model with a collider and a gathering node (ResourceNode › Keep Own Model).")]
        public GameObject gatherable;
    }

    [SerializeField] private List<Twin> inRememberedPlaces = new List<Twin>();

    public IReadOnlyList<Twin> InRememberedPlaces => inRememberedPlaces;

    /// <summary>
    /// In a remembered place, paints each decoration listed as its gatherable twin, on the terrain's runtime copy (the scene's asset is
    /// never changed). True when anything changed.
    /// </summary>
    public static bool Apply(Terrain terrain)
    {
        PaintedGatheringSettings settings = Current;
        if (terrain == null || terrain.terrainData == null || settings == null || settings.inRememberedPlaces.Count == 0
            || !terrain.TryGetComponent(out TerrainTreeMemory _))
        {
            return false;
        }

        TreePrototype[] prototypes = terrain.terrainData.treePrototypes;
        bool any = false;
        for (int p = 0; p < prototypes.Length; p++)
        {
            foreach (Twin twin in settings.inRememberedPlaces)
            {
                if (twin.painted != null && twin.gatherable != null && prototypes[p].prefab == twin.painted)
                {
                    any = true;
                }
            }
        }

        if (!any)
        {
            return false;
        }

        RuntimeTerrain.Own(terrain);
        TerrainData data = terrain.terrainData;
        prototypes = data.treePrototypes;
        for (int p = 0; p < prototypes.Length; p++)
        {
            foreach (Twin twin in settings.inRememberedPlaces)
            {
                if (twin.painted != null && twin.gatherable != null && prototypes[p].prefab == twin.painted)
                {
                    prototypes[p].prefab = twin.gatherable;
                }
            }
        }

        data.treePrototypes = prototypes;
        return true;
    }
}
