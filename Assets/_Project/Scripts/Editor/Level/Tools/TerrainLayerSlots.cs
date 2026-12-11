using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Keeps a terrain within <see cref="Max"/> ground layers (16), so the game stays quick. Past 16 a layer gets no relief (the
/// displacement array holds the first 16) and the terrain needs a fifth control map; the one-pass shader reads at most 14
/// *painted* layers (TerrainSurface.MaxSinglePassLayers, guarded by the painters). A layer needed on a full terrain takes the
/// slot of one with no paint, so nothing painted moves: a control map's channel is a byte, so "no paint" is exactly zero. A
/// channel counts as painted too while the World Builder's stash keeps weight in it (ground under a feature's paint, which a
/// moved feature gives back), and a compaction moves the stash's channels with the terrain's.
/// </summary>
public static class TerrainLayerSlots
{
    public const int Max = TerrainSurface.MaxLayers;

    /// <summary>The terrain's index of <paramref name="layer"/>, added when missing (see <see cref="Slot"/>). -1 when every slot
    /// is painted or kept. The caller records undo first.</summary>
    public static int Ensure(TerrainData data, TerrainLayer layer, ICollection<TerrainLayer> keep = null)
    {
        int slot = Slot(data, layer, keep);
        if (slot >= 0)
        {
            Put(data, layer, slot);
        }

        return slot;
    }

    /// <summary>Where <paramref name="layer"/> is or would go, changing nothing: its index when the terrain has it; the end while
    /// there are fewer than <see cref="Max"/>; else the slot (below <see cref="Max"/>, the latest-added first) of a layer with no
    /// paint that <paramref name="keep"/> does not hold; -1 when there is none.</summary>
    public static int Slot(TerrainData data, TerrainLayer layer, ICollection<TerrainLayer> keep = null)
    {
        TerrainLayer[] layers = data.terrainLayers;
        int index = System.Array.IndexOf(layers, layer);
        if (index >= 0 || layer == null)
        {
            return index;
        }

        if (layers.Length < Max)
        {
            return layers.Length;
        }

        bool[] painted = Painted(data);
        for (int i = Mathf.Min(layers.Length, Max) - 1; i >= 0; i--) // the latest-added first: the oldest grounds stay where tools expect them
        {
            if (!painted[i] && (layers[i] == null || keep == null || !keep.Contains(layers[i])))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Puts <paramref name="layer"/> at <paramref name="slot"/> as <see cref="Slot"/> gave it.</summary>
    public static void Put(TerrainData data, TerrainLayer layer, int slot)
    {
        TerrainLayer[] layers = data.terrainLayers;
        if (slot < 0 || slot < layers.Length && layers[slot] == layer)
        {
            return;
        }

        if (slot >= layers.Length)
        {
            data.terrainLayers = layers.Append(layer).ToArray();
            return;
        }

        Debug.Log($"{data.name}: {layer.name} takes the slot of {Name(layers[slot])}, which has no paint (a terrain holds at most " +
                  $"{Max} ground layers).", data);
        layers[slot] = layer;
        data.terrainLayers = layers;
    }

    /// <summary>Which layers hold paint: on the terrain's control maps, or kept in the World Builder's stash of any open terrain
    /// that uses <paramref name="data"/>.</summary>
    public static bool[] Painted(TerrainData data)
    {
        bool[] painted = TerrainSurface.PaintedLayers(data);
        foreach (WorldTerrain world in Object.FindObjectsByType<WorldTerrain>(FindObjectsInactive.Include))
        {
            Terrain terrain = world.GetComponent<Terrain>();
            if (terrain == null || terrain.terrainData != data || world.Stash == null)
            {
                continue;
            }

            bool[] kept = world.Stash.AlphaLayersInUse();
            for (int i = 0; i < painted.Length && i < kept.Length; i++)
            {
                painted[i] |= kept[i];
            }
        }

        return painted;
    }

    /// <summary>Brings a terrain with more than <paramref name="max"/> layers down to it. A painted layer past the limit moves
    /// into the slot of one with no paint (its control-map channel with it); the others past the limit go. Nothing painted
    /// changes. <paramref name="source"/> gives each new slot's old index, for whatever else keeps weights by channel (the World
    /// Builder's stash). False, changing nothing, when more than <paramref name="max"/> layers are painted. The caller records
    /// undo.</summary>
    public static bool Compact(TerrainData data, int max, out string report, out int[] source, bool[] painted = null)
    {
        TerrainLayer[] layers = data.terrainLayers;
        source = null;
        if (layers.Length <= max)
        {
            report = $"{data.name}: {layers.Length} ground layers, within {max}";
            return true;
        }

        painted = painted != null ? (bool[])painted.Clone() : TerrainSurface.PaintedLayers(data);
        int paintedCount = painted.Count(p => p);
        if (paintedCount > max)
        {
            report = $"{data.name}: {paintedCount} of its {layers.Length} ground layers are painted, more than {max}. Fold the " +
                     "least-used layer's paint into a neighbour first.";
            return false;
        }

        var slots = new TerrainLayer[max];
        source = new int[max];
        for (int i = 0; i < max; i++)
        {
            slots[i] = layers[i];
            source[i] = i;
        }

        var notes = new List<string>();
        int free = max - 1; // the latest-added unpainted slot first, so the oldest grounds stay
        for (int i = max; i < layers.Length; i++)
        {
            if (!painted[i])
            {
                notes.Add($"dropped {Name(layers[i])} (no paint)");
                continue;
            }

            // There is always a free slot: the painted layers below the limit plus those moved so far are fewer than max.
            while (painted[free])
            {
                free--;
            }

            notes.Add($"moved {Name(layers[i])} from {i} to {free}, in place of {Name(layers[free])} (no paint)");
            slots[free] = layers[i];
            source[free] = i;
            painted[free] = true;
        }

        int width = data.alphamapWidth, height = data.alphamapHeight;
        float[,,] maps = data.GetAlphamaps(0, 0, width, height);
        var compact = new float[height, width, max];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int s = 0; s < max; s++)
                {
                    compact[y, x, s] = maps[y, x, source[s]];
                }
            }
        }

        data.terrainLayers = slots;
        data.SetAlphamaps(0, 0, compact);
        report = $"{data.name}: {layers.Length} ground layers to {max}: {string.Join("; ", notes)}";
        return true;
    }

    /// <summary>Compacts each terrain in the open scenes that holds more than <see cref="Max"/> ground layers, with undo, and
    /// rebuilds its displacement.</summary>
    [MenuItem("Safe Haven/World/Fit Ground Layers to 16")]
    public static void FitOpenTerrains()
    {
        int changed = 0;
        foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
        {
            if (Fit(terrain))
            {
                changed++;
            }
        }

        Debug.Log(changed > 0 ? $"Fit Ground Layers: {changed} terrain(s) brought down to {Max} layers." : $"Fit Ground Layers: every terrain holds at most {Max} layers.");
    }

    /// <summary>Compacts one terrain to <see cref="Max"/> ground layers with undo, moving its World Builder stash's channels with
    /// it; true when it changed.</summary>
    public static bool Fit(Terrain terrain)
    {
        TerrainData data = terrain != null ? terrain.terrainData : null;
        if (data == null || data.terrainLayers.Length <= Max)
        {
            return false;
        }

        WorldTerrain world = terrain.GetComponent<WorldTerrain>();
        WorldTerrainStash stash = world != null ? world.Stash : null;
        if (stash != null && stash.AlphaLayers != 0 && stash.AlphaLayers != data.terrainLayers.Length)
        {
            Debug.LogWarning($"{terrain.name}: its World Builder stash keeps {stash.AlphaLayers} channels for {data.terrainLayers.Length} " +
                             "layers, so it can't be moved with them. Build the world once, then fit.", terrain);
            return false;
        }

        var undo = new List<Object> { data };
        undo.AddRange(data.alphamapTextures);
        if (stash != null)
        {
            undo.Add(stash);
        }

        Undo.RegisterCompleteObjectUndo(undo.ToArray(), "Fit Ground Layers");
        bool done = Compact(data, Max, out string report, out int[] source, Painted(data));
        if (!done)
        {
            Debug.LogWarning(report, terrain);
            return false;
        }

        if (stash != null && stash.AlphaLayers != 0)
        {
            stash.RemapAlphaLayers(source);
            EditorUtility.SetDirty(stash);
        }

        Debug.Log(report, terrain);
        EditorUtility.SetDirty(data);
        GroundLayerPainter.RefreshDisplacement(terrain);
        TerrainSurface surface = terrain.GetComponent<TerrainSurface>();
        if (surface != null)
        {
            surface.Apply();
        }

        return true;
    }

    private static string Name(TerrainLayer layer) => layer != null ? layer.name : "a missing layer";
}
