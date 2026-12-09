using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What the Scatter Brush paints (Safe Haven > World > Place > Scatter Brush): weighted prefabs with their size range,
/// how much they follow the slope and how deep they sit, plus the spacing between them. Defaults live in
/// Data/Level/Palettes (forest trees, rocks and logs, wood and stone nodes, forage); make more with Create › Safe Haven ›
/// Level › Scatter Palette.</summary>
[CreateAssetMenu(menuName = "Safe Haven/Level/Scatter Palette", fileName = "Scatter Palette")]
public sealed class ScatterPalette : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;
        [Tooltip("Random uniform scale between these.")]
        public Vector2 scale = new Vector2(0.85f, 1.2f);
        [Tooltip("0 = upright, 1 = tilted fully with the ground's slope.")]
        [Range(0f, 1f)] public float alignToSlope = 0.3f;
        [Tooltip("Metres sunk into the ground so it does not hover on bumps.")]
        [Min(0f)] public float sink = 0.05f;
        public bool randomYaw = true;
    }

    public enum Water { Anywhere, OffWater, NearWater }

    /// <summary>Where this palette's objects may stand, wherever it is painted or grown (Unreal's per-foliage-type
    /// filters): a slope range, a height range, off the water or only near it, a ground layer. Off by default.</summary>
    [Serializable]
    public sealed class GroundRules
    {
        public bool on;
        [Tooltip("Steepness in degrees it keeps to (0 flat, 90 a wall).")]
        public Vector2 slope = new Vector2(0f, 90f);
        public bool useHeight;
        [Tooltip("World heights (metres) it keeps between, when Use Height is on.")]
        public Vector2 height = new Vector2(0f, 100f);
        public Water water = Water.Anywhere;
        [Tooltip("Metres from the water's edge that still count as near it.")]
        [Min(0.5f)] public float nearWater = 6f;
        [Tooltip("Only where this ground layer is painted (at least half); empty: any.")]
        public TerrainLayer layer;
    }

    public List<Entry> entries = new List<Entry>();
    [Tooltip("Where its objects may stand, wherever it is used (brush, areas, along paths and rivers).")]
    public GroundRules rules = new GroundRules();
    [Tooltip("Smallest distance between two painted objects (metres).")]
    [Min(0.1f)] public float spacing = 2f;

    /// <summary>A random entry by weight (null when there is nothing to paint).</summary>
    public Entry Pick(System.Random random) => Pick(random, null);

    /// <summary>A random entry by weight among those <paramref name="allowed"/> lets through (all when null): the Scatter
    /// Brush painting only the ticked ones. One random number either way.</summary>
    public Entry Pick(System.Random random, Func<Entry, bool> allowed)
    {
        float total = 0f;
        foreach (Entry entry in entries)
        {
            total += entry.prefab != null && (allowed == null || allowed(entry)) ? entry.weight : 0f;
        }

        float roll = (float)random.NextDouble() * total;
        foreach (Entry entry in entries)
        {
            if (entry.prefab == null || (allowed != null && !allowed(entry)))
            {
                continue;
            }

            roll -= entry.weight;
            if (roll <= 0f)
            {
                return entry;
            }
        }

        return null;
    }

    public bool Contains(GameObject prefab) => entries.Exists(e => e.prefab == prefab);
}
