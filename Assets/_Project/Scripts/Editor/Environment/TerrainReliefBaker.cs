using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Reads ground layers' heights into the half-float slices the terrain shader displaces by, at one resolution: for a terrain's own array
/// (TerrainDisplacementEditor) or for a <see cref="TerrainReliefSet"/> several terrains share.
/// </summary>
internal sealed class TerrainReliefBaker : IDisposable
{
    private readonly int resolution;
    private readonly RenderTexture previous, target;
    private readonly Texture2D readback;
    private readonly ushort[] heights;

    public TerrainReliefBaker(int resolution)
    {
        this.resolution = resolution;
        previous = RenderTexture.active;
        target = RenderTexture.GetTemporary(resolution, resolution, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        readback = new Texture2D(resolution, resolution, TextureFormat.RGBAFloat, false, true);
        heights = new ushort[resolution * resolution];
    }

    public void Dispose()
    {
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        UnityEngine.Object.DestroyImmediate(readback);
    }

    /// <summary>What a layer's heights are read from: the profile's own height map, else its mask's blue channel (its map null: flat).</summary>
    public static TerrainReliefSet.Source SourceOf(TerrainLayer layer, TerrainSurfaceProfile.Layer entry) => entry.heightMap != null
        ? new TerrainReliefSet.Source { map = entry.heightMap, channel = (int)entry.channel, contrast = entry.contrast }
        : new TerrainReliefSet.Source { map = layer.maskMapTexture, channel = 2, contrast = entry.contrast, mask = true };

    public static Texture2DArray NewMasks(int resolution, int slices, string name) =>
        new Texture2DArray(resolution, resolution, slices, TextureFormat.RHalf, true, true)
        {
            name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
        };

    /// <summary>Bakes a source into a slice's full-size heights (the array's mips are made when it is applied).</summary>
    public void Bake(TerrainReliefSet.Source source, Texture2DArray masks, int slice)
    {
        // A mask's height is read from its file, at full precision, not from the imported texture: the masks are block-compressed for the
        // game (BC7), and compression steps the height, which tessellation shows.
        Texture2D fromFile = source.mask ? TerrainDisplacementEditor.SourcePixels(source.map) : null;
        Graphics.Blit(fromFile != null ? fromFile : source.map != null ? source.map : Texture2D.grayTexture, target);
        if (fromFile != null)
        {
            UnityEngine.Object.DestroyImmediate(fromFile);
        }

        RenderTexture.active = target;
        readback.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
        readback.Apply(false);
        Color[] pixels = readback.GetPixels();
        for (int p = 0; p < pixels.Length; p++)
        {
            heights[p] = Mathf.FloatToHalf(Mathf.Clamp01((pixels[p][source.channel] - 0.5f) * source.contrast + 0.5f));
        }

        masks.SetPixelData(heights, 0, slice);
    }

    /// <summary>
    /// The slice of <paramref name="set"/> each source lies in. Sources the set lacks, and those whose files changed since, are baked into
    /// it: the set grows by whole slices and never moves one, so the terrains already reading it stay right. The set is saved.
    /// </summary>
    public static int[] SlicesOf(TerrainReliefSet set, IReadOnlyList<TerrainReliefSet.Source> sources)
    {
        string path = AssetDatabase.GetAssetPath(set);
        if (string.IsNullOrEmpty(path))
        {
            throw new InvalidOperationException("Save the Terrain Relief Set as an asset first.");
        }

        var found = new int[sources.Count];
        var stale = new List<int>();
        int had = set.Masks != null && set.Masks.width == set.Resolution ? Mathf.Min(set.Masks.depth, set.Slices.Count) : 0;
        for (int i = 0; i < sources.Count; i++)
        {
            TerrainReliefSet.Source source = sources[i];
            found[i] = set.Slices.FindIndex(slice => slice.source.Equals(source));
            if (found[i] < 0)
            {
                found[i] = set.Slices.Count;
                set.Slices.Add(new TerrainReliefSet.Slice { source = source });
            }

            string version = Version(source.map);
            TerrainReliefSet.Slice slice = set.Slices[found[i]];
            // A map with no file (made in memory) has no version to go by: baked each time.
            if (version.Length == 0 || slice.version != version)
            {
                stale.Add(found[i]);
                slice.version = version;
            }
        }

        // An array lost or of another resolution: every slice again.
        if (had < set.Slices.Count)
        {
            stale.AddRange(Enumerable.Range(0, set.Slices.Count).Where(slice => slice >= had));
        }

        if (stale.Count == 0)
        {
            return found;
        }

        Texture2DArray masks = set.Masks;
        if (had != set.Slices.Count || masks.depth != set.Slices.Count)
        {
            Texture2DArray grown = NewMasks(set.Resolution, set.Slices.Count, set.name + " Array");
            for (int slice = 0; slice < had; slice++)
            {
                grown.SetPixelData(masks.GetPixelData<ushort>(0, slice), 0, slice);
            }

            masks = grown;
        }

        using (var baker = new TerrainReliefBaker(set.Resolution))
        {
            foreach (int slice in stale.Distinct())
            {
                baker.Bake(set.Slices[slice].source, masks, slice);
            }
        }

        masks.Apply(true, false);
        if (set.Masks == null)
        {
            AssetDatabase.AddObjectToAsset(masks, set);
            set.Masks = masks;
        }
        else if (set.Masks != masks)
        {
            // Into the array the materials already point at.
            EditorUtility.CopySerialized(masks, set.Masks);
            UnityEngine.Object.DestroyImmediate(masks);
        }

        EditorUtility.SetDirty(set.Masks);
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssetIfDirty(set);
        return found;
    }

    // The map's file and import settings; empty for a map that is no asset's file, and for none.
    private static string Version(Texture2D map)
    {
        string path = map != null ? AssetDatabase.GetAssetPath(map) : null;
        return map == null ? "none" : string.IsNullOrEmpty(path) ? "" : AssetDatabase.GetAssetDependencyHash(path).ToString();
    }

    /// <summary>The set at <paramref name="path"/>, made when there is none.</summary>
    public static TerrainReliefSet EnsureSet(string path)
    {
        var set = AssetDatabase.LoadAssetAtPath<TerrainReliefSet>(path);
        if (set != null)
        {
            return set;
        }

        set = ScriptableObject.CreateInstance<TerrainReliefSet>();
        set.name = Path.GetFileNameWithoutExtension(path);
        AssetDatabase.CreateAsset(set, path);
        return set;
    }
}
