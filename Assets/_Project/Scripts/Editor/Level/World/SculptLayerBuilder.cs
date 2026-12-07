using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Builds a <see cref="SculptLayerFeature"/>: its kept sculpting added to the ground under its footprint (turned,
/// sized and weakened with the layer).</summary>
public sealed class SculptLayerBuilder : FeatureBuilder
{
    private readonly SculptLayerFeature sculpt;

    public SculptLayerBuilder(SculptLayerFeature sculpt) : base(sculpt)
    {
        this.sculpt = sculpt;
    }

    public override void Heights(HeightLayer layer)
    {
        SculptData data = sculpt.Data;
        if (data == null || data.IsEmpty || Mathf.Approximately(sculpt.Strength, 0f))
        {
            return;
        }

        Bounds b = Feature.WorldBounds();
        RectInt cells = layer.Grid.Cells(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
        float rise = sculpt.Strength * Mathf.Abs(sculpt.transform.lossyScale.y);
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                float change = data.At(sculpt.ToLocal(layer.Grid.World(x, y))) * rise;
                if (Mathf.Abs(change) > 1e-5f)
                {
                    layer.Set(x, y, layer.Get(x, y) + change);
                }
            }
        }
    }
}

/// <summary>
/// Sculpting into a <see cref="SculptLayerFeature"/>: Start copies the terrain under its footprint and pauses automatic
/// builds; the user sculpts with Unity's terrain tools; Keep takes the difference into the layer's data, puts the terrain
/// back as it was (so the World Builder never takes the sculpting for a hand edit) and builds, which lays it on again
/// through the layer. Cancel puts the terrain back and keeps nothing. A reload, Play mode or the scene closing cancels.
/// </summary>
[InitializeOnLoad]
public static class SculptSession
{
    public const string Folder = "Assets/_Project/Data/World/Sculpts";

    private static readonly List<(Terrain Terrain, RectInt Rect, float[,] Heights)> saved = new List<(Terrain, RectInt, float[,])>();
    private static bool wasPaused;

    /// <summary>The layer being sculpted into (null: none).</summary>
    public static SculptLayerFeature Active { get; private set; }

    static SculptSession()
    {
        AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Cancel();
        };
        EditorSceneManager.sceneClosing += (scene, removing) =>
        {
            if (Active != null && Active.gameObject.scene == scene) Cancel();
        };
    }

    private static Rect Footprint(SculptLayerFeature layer)
    {
        Bounds b = layer.WorldBounds();
        return Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
    }

    /// <summary>Starts sculpting into the layer; false when no terrain lies under it.</summary>
    public static bool Start(SculptLayerFeature layer)
    {
        Cancel();
        Rect area = Footprint(layer);
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null || terrain.gameObject.scene != layer.gameObject.scene ||
                !WorldBuilder.FlatRect(terrain).Overlaps(area))
            {
                continue;
            }

            RectInt rect = TerrainGrid.Heights(terrain).Cells(area);
            if (rect.width > 0 && rect.height > 0)
            {
                saved.Add((terrain, rect, terrain.terrainData.GetHeights(rect.x, rect.y, rect.width, rect.height)));
            }
        }

        if (saved.Count == 0)
        {
            return false;
        }

        StampDragPreview.Restore(); // never copy a stamp drag's preview
        wasPaused = WorldBuilder.Paused;
        WorldBuilder.Paused = true; // the sculpting is not a hand edit to fold into the ground
        Active = layer;
        return true;
    }

    /// <summary>Keeps the sculpting made since Start in the layer (added to what it kept before), puts the terrain back
    /// and builds. Returns how many samples changed.</summary>
    public static int Keep()
    {
        SculptLayerFeature layer = Active;
        if (layer == null)
        {
            return 0;
        }

        // A grid as fine as the finest terrain under it, over the footprint, in the layer's own space.
        float spacing = float.MaxValue;
        foreach ((Terrain terrain, RectInt _, float[,] _) in saved)
        {
            if (terrain != null) spacing = Mathf.Min(spacing, TerrainGrid.Heights(terrain).Spacing.x);
        }

        Vector3 scale = layer.transform.lossyScale;
        float step = spacing / Mathf.Max(0.01f, Mathf.Abs(scale.x));
        Vector2 corner = -layer.Size * 0.5f;
        int columns = Mathf.Max(2, Mathf.CeilToInt(layer.Size.x / step) + 1), rows = Mathf.Max(2, Mathf.CeilToInt(layer.Size.y / step) + 1);
        float[] now = Sample(layer, corner, step, columns, rows);
        Restore();
        float[] before = Sample(layer, corner, step, columns, rows);

        SculptData data = layer.Data;
        var total = new float[columns * rows];
        int changed = 0;
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                int k = j * columns + i;
                float delta = float.IsNaN(now[k]) || float.IsNaN(before[k]) ? 0f : now[k] - before[k];
                if (Mathf.Abs(delta) > 1e-4f) changed++;
                float kept = data != null ? data.At(corner + new Vector2(i * step, j * step)) : 0f;
                // What was kept before shows at its strength; the new sculpting is what it shows now, so it is kept at 1/strength.
                total[k] = kept + delta / Mathf.Max(0.01f, layer.Strength * Mathf.Abs(scale.y));
            }
        }

        if (data == null)
        {
            System.IO.Directory.CreateDirectory(Folder);
            data = ScriptableObject.CreateInstance<SculptData>();
            AssetDatabase.CreateAsset(data, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{layer.name}.asset"));
            var serialized = new SerializedObject(layer);
            serialized.FindProperty("data").objectReferenceValue = data;
            serialized.ApplyModifiedProperties();
        }

        Undo.RecordObject(data, "Keep Sculpting");
        data.Set(corner, step, columns, rows, total);
        EditorUtility.SetDirty(data);
        if (EditorUtility.IsPersistent(data)) AssetDatabase.SaveAssetIfDirty(data);
        End();
        WorldBuilder.Schedule(0.05);
        return changed;
    }

    /// <summary>Puts the terrain back as it was at Start and keeps nothing.</summary>
    public static void Cancel()
    {
        if (Active == null && saved.Count == 0)
        {
            return;
        }

        Restore();
        End();
    }

    private static void Restore()
    {
        foreach ((Terrain terrain, RectInt rect, float[,] heights) in saved)
        {
            if (terrain != null && terrain.terrainData != null)
            {
                terrain.terrainData.SetHeights(rect.x, rect.y, heights);
            }
        }
    }

    private static void End()
    {
        saved.Clear();
        Active = null;
        WorldBuilder.Paused = wasPaused;
    }

    // The ground's height at each grid point (NaN off every terrain).
    private static float[] Sample(SculptLayerFeature layer, Vector2 corner, float step, int columns, int rows)
    {
        var heights = new float[columns * rows];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                Vector2 world = layer.ToWorld(corner + new Vector2(i * step, j * step));
                Terrain terrain = null;
                foreach ((Terrain t, RectInt _, float[,] _) in saved)
                {
                    if (t != null && WorldBuilder.FlatRect(t).Contains(world)) { terrain = t; break; }
                }

                heights[j * columns + i] = terrain != null
                    ? terrain.SampleHeight(new Vector3(world.x, 0f, world.y)) + terrain.transform.position.y
                    : float.NaN;
            }
        }

        return heights;
    }
}
