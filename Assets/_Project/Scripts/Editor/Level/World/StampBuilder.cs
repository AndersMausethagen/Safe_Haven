using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds a <see cref="StampFeature"/>: its shape into the terrain heights under its footprint (turned and
/// sized with its object), blended with the ground as it is, and its paint layer where it shapes.</summary>
public sealed class StampBuilder : FeatureBuilder
{
    private readonly StampFeature stamp;

    public StampBuilder(StampFeature stamp) : base(stamp)
    {
        this.stamp = stamp;
    }

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (stamp.Paint != null) yield return stamp.Paint;
        }
    }

    /// <summary>The stamp at a world point: its height share and fade weight (both 0 outside the footprint).</summary>
    public (float Share, float Weight) At(Vector2 world)
    {
        // Turned by its yaw only (tilting it with the Rotate tool would skew the footprint), sized by its scale on the ground.
        Transform t = stamp.transform;
        Vector3 offset = Quaternion.Euler(0f, -t.eulerAngles.y, 0f) * new Vector3(world.x - t.position.x, 0f, world.y - t.position.z);
        Vector3 scale = t.lossyScale;
        float x = offset.x / Mathf.Max(0.5f, stamp.Size.x * 0.5f * Mathf.Abs(scale.x));
        float z = offset.z / Mathf.Max(0.5f, stamp.Size.y * 0.5f * Mathf.Abs(scale.z));
        return stamp.Sample(x, z);
    }

    /// <summary>The ground's new height at a point from its height now (the blend), for the build and the drag preview.</summary>
    public static float Blend(StampFeature stamp, float ground, float share, float weight)
    {
        if (weight <= 0f)
        {
            return ground;
        }

        float rise = stamp.Height * stamp.transform.lossyScale.y * share;
        float top = stamp.transform.position.y + rise;
        float target = stamp.Mode switch
        {
            StampFeature.Blend.Add => ground + rise,
            StampFeature.Blend.Raise => Mathf.Max(ground, top),
            StampFeature.Blend.Lower => Mathf.Min(ground, top),
            _ => top,
        };
        return Mathf.Lerp(ground, target, weight);
    }

    public override void Heights(HeightLayer layer)
    {
        RectInt cells = layer.Grid.Cells(FootprintRect());
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                (float share, float weight) = At(layer.Grid.World(x, y));
                if (weight <= 0f)
                {
                    continue;
                }

                float h = layer.Get(x, y);
                float after = Blend(stamp, h, share, weight);
                if (!Mathf.Approximately(after, h))
                {
                    layer.Set(x, y, after);
                }
            }
        }
    }

    public override void Paint(PaintLayer layer)
    {
        int index = layer.LayerIndex(stamp.Paint);
        if (index < 0)
        {
            return;
        }

        RectInt cells = layer.Grid.Cells(FootprintRect());
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                (_, float weight) = At(layer.Grid.World(x, y));
                if (weight > 0f)
                {
                    layer.Paint(x, y, index, weight);
                }
            }
        }
    }

    public const string CaptureFolder = "Assets/_Project/Data/World/Stamps";

    /// <summary>
    /// "Capture the ground here" (Unreal's Landscape Patch has it as Reinitialize): the terrain under the stamp's footprint
    /// (turned with it) baked into a 16-bit height map in Data/World/Stamps, and the stamp set to it: Texture shape, Set,
    /// its base at the lowest point and its height the rise to the highest. The ground stays as it is; the stamp is a copy
    /// to move elsewhere or to keep a landform through later edits. Returns the height map, or null with no terrain under it.
    /// </summary>
    public static Texture2D Capture(StampFeature stamp, int resolution = 129)
    {
        var heights = new float[resolution * resolution];
        float low = float.MaxValue, high = float.MinValue;
        Transform t = stamp.transform;
        Quaternion yaw = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
        Vector3 scale = t.lossyScale;
        for (int j = 0; j < resolution; j++)
        {
            for (int i = 0; i < resolution; i++)
            {
                Vector3 local = new Vector3((i / (float)(resolution - 1) - 0.5f) * stamp.Size.x * Mathf.Abs(scale.x), 0f,
                                            (j / (float)(resolution - 1) - 0.5f) * stamp.Size.y * Mathf.Abs(scale.z));
                Vector3 world = t.position + yaw * local;
                Terrain terrain = WorldGround.TerrainAt(new Vector2(world.x, world.z));
                if (terrain == null)
                {
                    return null;
                }

                float h = terrain.transform.position.y + terrain.SampleHeight(world);
                heights[j * resolution + i] = h;
                low = Mathf.Min(low, h);
                high = Mathf.Max(high, h);
            }
        }

        float range = Mathf.Max(0.01f, high - low);
        var map = new Texture2D(resolution, resolution, TextureFormat.R16, false, true);
        var pixels = new ushort[heights.Length];
        for (int k = 0; k < heights.Length; k++)
        {
            pixels[k] = (ushort)Mathf.RoundToInt(Mathf.Clamp01((heights[k] - low) / range) * 65535f);
        }

        map.SetPixelData(pixels, 0);
        map.Apply();
        System.IO.Directory.CreateDirectory(CaptureFolder);
        string path = UnityEditor.AssetDatabase.GenerateUniqueAssetPath($"{CaptureFolder}/{stamp.name} Capture.png");
        System.IO.File.WriteAllBytes(path, map.EncodeToPNG());
        Object.DestroyImmediate(map);
        UnityEditor.AssetDatabase.ImportAsset(path, UnityEditor.ImportAssetOptions.ForceSynchronousImport);
        if (UnityEditor.AssetImporter.GetAtPath(path) is UnityEditor.TextureImporter importer)
        {
            importer.textureType = UnityEditor.TextureImporterType.SingleChannel;
            importer.sRGBTexture = false;
            importer.isReadable = true;
            importer.mipmapEnabled = false;
            importer.textureCompression = UnityEditor.TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            var settings = importer.GetDefaultPlatformTextureSettings();
            settings.format = UnityEditor.TextureImporterFormat.R16;
            importer.SetPlatformTextureSettings(settings);
            importer.SaveAndReimport();
        }

        var captured = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        UnityEditor.Undo.RecordObjects(new Object[] { stamp, t }, "Capture the ground");
        var serialized = new UnityEditor.SerializedObject(stamp);
        serialized.FindProperty("shape").enumValueIndex = (int)StampFeature.Shape.Texture;
        serialized.FindProperty("heightMap").objectReferenceValue = captured;
        serialized.FindProperty("height").floatValue = range / Mathf.Max(0.01f, Mathf.Abs(scale.y));
        serialized.FindProperty("blend").enumValueIndex = (int)StampFeature.Blend.Set;
        serialized.FindProperty("roundness").floatValue = 0f; // the whole box: a captured landform is square
        serialized.ApplyModifiedProperties();
        t.position = new Vector3(t.position.x, low, t.position.z);
        return captured;
    }

    /// <summary>The footprint's box on the ground (world x, z).</summary>
    public Rect FootprintRect()
    {
        Bounds b = Feature.WorldBounds();
        return Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
    }
}
