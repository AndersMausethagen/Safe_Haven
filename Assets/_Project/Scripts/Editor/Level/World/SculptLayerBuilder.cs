using System.Collections.Generic;
using System.Linq;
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

    public override IEnumerable<TerrainLayer> PaintLayers
    {
        get
        {
            if (sculpt.Data == null) yield break;
            foreach (TerrainLayer layer in sculpt.Data.PaintLayers)
            {
                if (layer != null) yield return layer;
            }
        }
    }

    /// <summary>The kept paint: each painted cell blended toward the weights painted there, at the layer's strength.</summary>
    public override void Paint(PaintLayer layer)
    {
        SculptData data = sculpt.Data;
        if (data == null || !data.HasPaint || sculpt.Strength <= 0f)
        {
            return;
        }

        var indices = new int[data.PaintLayers.Count];
        for (int l = 0; l < indices.Length; l++) indices[l] = layer.LayerIndex(data.PaintLayers[l]);
        var weights = new float[indices.Length];
        var target = new float[layer.Layers];
        float share = Mathf.Clamp01(sculpt.Strength);
        Bounds b = Feature.WorldBounds();
        RectInt cells = layer.Grid.Cells(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z));
        for (int y = Mathf.Max(cells.yMin, layer.Rect.yMin); y < Mathf.Min(cells.yMax, layer.Rect.yMax); y++)
        {
            for (int x = Mathf.Max(cells.xMin, layer.Rect.xMin); x < Mathf.Min(cells.xMax, layer.Rect.xMax); x++)
            {
                if (!data.PaintAt(sculpt.ToLocal(layer.Grid.World(x, y)), weights))
                {
                    continue;
                }

                // The layers the user painted to their weights; the others give way in proportion.
                int offset = layer.IndexOf(x, y) * layer.Layers;
                float set = 0f, rest = 0f;
                System.Array.Clear(target, 0, target.Length);
                var fixedLayer = new bool[layer.Layers];
                for (int l = 0; l < indices.Length; l++)
                {
                    if (indices[l] >= 0 && weights[l] >= 0f) { target[indices[l]] = weights[l]; fixedLayer[indices[l]] = true; set += weights[l]; }
                }

                for (int l = 0; l < layer.Layers; l++) if (!fixedLayer[l]) rest += layer.Values[offset + l];
                float scale = rest > 1e-5f ? Mathf.Max(0f, 1f - set) / rest : 0f;
                for (int l = 0; l < layer.Layers; l++)
                {
                    float wanted = fixedLayer[l] ? target[l] : layer.Values[offset + l] * scale;
                    layer.Values[offset + l] = Mathf.Lerp(layer.Values[offset + l], wanted, share);
                }

                layer.Touched[layer.IndexOf(x, y)] = true;
            }
        }
    }

    public override void Heights(HeightLayer layer)
    {
        SculptData data = sculpt.Data;
        if (data == null || !data.HasHeights || Mathf.Approximately(sculpt.Strength, 0f))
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
    private static readonly List<(Terrain Terrain, RectInt Rect, float[,,] Maps, TerrainLayer[] Layers)> savedPaint = new List<(Terrain, RectInt, float[,,], TerrainLayer[])>();
    private static bool wasPaused;

    /// <summary>The layer being sculpted into (null: none).</summary>
    public static SculptLayerFeature Active { get; private set; }

    /// <summary>The open session was started by <see cref="ActiveSculptLayer"/> (the terrain selected), not by Sculpt
    /// here: it is kept when the terrain is no longer selected.</summary>
    public static bool Automatic { get; private set; }

    /// <summary>A session ended (kept or cancelled).</summary>
    public static event System.Action Ended;

    /// <summary>The session is putting the terrain back (no hand edit: the World Builder must not take it for one).</summary>
    public static bool Writing { get; private set; }

    private static bool keptAnything; // the last Keep took something into its layer

    static SculptSession()
    {
        // Whatever ends the session unasked keeps the sculpting (a compile, Play to try the ground, another scene, a
        // save, quitting): throwing strokes away without asking lost work.
        AssemblyReloadEvents.beforeAssemblyReload += () => KeepIfActive();
        EditorApplication.playModeStateChanged += state =>
        {
            // Kept strokes reach the ground only through a build, and none is scheduled on the way into Play: built now,
            // so Play shows them (unless the builder is paused by hand).
            if (state == PlayModeStateChange.ExitingEditMode && KeepIfActive() && keptAnything && !WorldBuilder.Paused) WorldBuilder.BuildNow();
        };
        EditorSceneManager.sceneClosing += (scene, removing) =>
        {
            if (Active != null && Active.gameObject.scene == scene) KeepIfActive();
        };
        EditorSceneManager.sceneSaving += (scene, path) => KeepIfActive(false);
        EditorApplication.wantsToQuit += () =>
        {
            KeepIfActive();
            return true;
        };
    }

    /// <summary>Keeps the open session's sculpting (every way into a build, a save, a reload, Play mode). False when none
    /// is open.</summary>
    public static bool KeepIfActive(bool saveData = true)
    {
        if ((object)Active == null)
        {
            return false; // (a destroyed layer still counts: Keep puts its ground back and ends the session)
        }

        Keep(saveData);
        return true;
    }

    /// <summary>Below this a layer's strength is too weak to sculpt into (the strokes would be kept many times over).</summary>
    public const float WeakestToSculpt = 0.05f;

    private static Rect Footprint(SculptLayerFeature layer)
    {
        Bounds b = layer.WorldBounds();
        return Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
    }

    /// <summary>Starts sculpting into the layer; false when no terrain lies under it.</summary>
    public static bool Start(SculptLayerFeature layer, bool automatic = false)
    {
        KeepIfActive();
        if (layer.Strength < WeakestToSculpt)
        {
            return false;
        }

        Rect area = Footprint(layer);
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null || terrain.gameObject.scene != layer.gameObject.scene ||
                WorldBuilder.NotGround(terrain) || !WorldBuilder.FlatRect(terrain).Overlaps(area))
            {
                continue; // a sculpt layer shapes the ground: an overpass's deck is its feature's
            }

            RectInt rect = TerrainGrid.Heights(terrain).Cells(area);
            if (rect.width > 0 && rect.height > 0)
            {
                saved.Add((terrain, rect, terrain.terrainData.GetHeights(rect.x, rect.y, rect.width, rect.height)));
            }

            RectInt paintRect = TerrainGrid.Alphas(terrain).Cells(area);
            if (paintRect.width > 0 && paintRect.height > 0 && terrain.terrainData.alphamapLayers > 0)
            {
                savedPaint.Add((terrain, paintRect, terrain.terrainData.GetAlphamaps(paintRect.x, paintRect.y, paintRect.width, paintRect.height), terrain.terrainData.terrainLayers));
            }
        }

        if (saved.Count == 0)
        {
            savedPaint.Clear();
            return false;
        }

        StampDragPreview.Restore(); // never copy a stamp drag's preview
        wasPaused = WorldBuilder.Paused;
        WorldBuilder.Paused = true; // the sculpting is not a hand edit to fold into the ground
        Active = layer;
        Automatic = automatic;
        return true;
    }

    /// <summary>Keeps the sculpting made since Start in the layer (added to what it kept before, fading out over the
    /// last tenth of its footprint so a stroke across its edge leaves no step), puts the terrain back and builds. Returns
    /// how many samples changed. Nothing sculpted or painted: the layer is left as it was (no data made, no build).</summary>
    public static int Keep(bool saveData = true)
    {
        SculptLayerFeature layer = Active;
        keptAnything = false;
        if (layer == null)
        {
            if ((object)layer != null || saved.Count > 0 || savedPaint.Count > 0)
            {
                Cancel(); // the layer was deleted mid-session: its ground back, builds on again, nothing left behind
            }

            return 0;
        }

        bool changedAny = false;
        try
        {
            // A grid as fine as the finest terrain under it, over the footprint, in the layer's own space.
            float spacing = float.MaxValue;
            foreach ((Terrain terrain, RectInt _, float[,] _) in saved)
            {
                if (terrain != null) spacing = Mathf.Min(spacing, TerrainGrid.Heights(terrain).Spacing.x);
            }

            Vector3 scale = layer.transform.lossyScale;
            float step = spacing / Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
            Vector2 corner = -layer.Size * 0.5f;
            int columns = Mathf.Max(2, Mathf.CeilToInt(layer.Size.x / step) + 1), rows = Mathf.Max(2, Mathf.CeilToInt(layer.Size.y / step) + 1);
            float[] now = Sample(layer, corner, step, columns, rows);
            changedAny = KeepPaint(layer); // before the paint is put back
            Restore();
            float[] before = Sample(layer, corner, step, columns, rows);

            SculptData data = layer.Data;
            int moved = 0;
            for (int k = 0; k < now.Length; k++)
            {
                if (!float.IsNaN(now[k]) && !float.IsNaN(before[k]) && Mathf.Abs(now[k] - before[k]) > 1e-4f) moved++;
            }

            if (moved == 0)
            {
                // Nothing sculpted: what the layer kept stays as it was (resampling it would only blur it); repainted, saved.
                if (changedAny && saveData && layer.Data != null && EditorUtility.IsPersistent(layer.Data)) AssetDatabase.SaveAssetIfDirty(layer.Data);
                return 0;
            }

            changedAny = true;
            float show = Mathf.Max(WeakestToSculpt, layer.Strength * Mathf.Abs(scale.y));
            var total = new float[columns * rows];
            int changed = 0;
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < columns; i++)
                {
                    int k = j * columns + i;
                    float delta = float.IsNaN(now[k]) || float.IsNaN(before[k]) ? 0f : now[k] - before[k];
                    float edge = Mathf.Min(Mathf.Min(i, columns - 1 - i) / (float)(columns - 1), Mathf.Min(j, rows - 1 - j) / (float)(rows - 1));
                    delta *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 0.1f));
                    if (Mathf.Abs(delta) > 1e-4f) changed++;
                    float kept = data != null ? data.At(corner + new Vector2(i * step, j * step)) : 0f;
                    // What was kept shows at its strength; the new strokes are what shows now, so kept at 1/strength.
                    total[k] = kept + delta / show;
                }
            }

            data = OwnData(layer, data);
            Undo.RecordObject(data, "Keep Sculpting");
            Crop(data, corner, step, columns, rows, total);
            EditorUtility.SetDirty(data);
            if (saveData && EditorUtility.IsPersistent(data)) AssetDatabase.SaveAssetIfDirty(data);
            return changed;
        }
        finally
        {
            keptAnything = changedAny;
            End(clearUndo: changedAny);
            if (changedAny) WorldBuilder.Schedule(0.05);
        }
    }

    // The layer's own data: made when it has none, copied when another layer shares it (a duplicated layer), so Keep on
    // one never changes the other.
    private static SculptData OwnData(SculptLayerFeature layer, SculptData data)
    {
        bool shared = data != null && Object.FindObjectsByType<SculptLayerFeature>(FindObjectsInactive.Include)
            .Any(other => other != layer && other.Data == data);
        if (data != null && !shared)
        {
            return data;
        }

        SculptData own;
        if (data != null && EditorUtility.IsPersistent(data))
        {
            System.IO.Directory.CreateDirectory(Folder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{layer.name}.asset");
            AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(data), path);
            own = AssetDatabase.LoadAssetAtPath<SculptData>(path);
        }
        else
        {
            own = data != null ? Object.Instantiate(data) : ScriptableObject.CreateInstance<SculptData>();
            if (data == null || EditorUtility.IsPersistent(layer) || layer.gameObject.scene.IsValid() && !string.IsNullOrEmpty(layer.gameObject.scene.path))
            {
                System.IO.Directory.CreateDirectory(Folder);
                AssetDatabase.CreateAsset(own, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{layer.name}.asset"));
            }
        }

        var serialized = new SerializedObject(layer);
        serialized.FindProperty("data").objectReferenceValue = own;
        serialized.ApplyModifiedProperties();
        return own;
    }

    // Only the rectangle that holds any sculpting is kept (a big layer with one small stroke stays small on disk).
    private static void Crop(SculptData data, Vector2 corner, float step, int columns, int rows, float[] values)
    {
        int x0 = columns, x1 = -1, y0 = rows, y1 = -1;
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                if (Mathf.Abs(values[j * columns + i]) > 1e-4f)
                {
                    x0 = Mathf.Min(x0, i); x1 = Mathf.Max(x1, i);
                    y0 = Mathf.Min(y0, j); y1 = Mathf.Max(y1, j);
                }
            }
        }

        if (x1 < 0)
        {
            data.ClearHeights();
            return;
        }

        // One sample of margin (zero) round it, so the change fades to nothing between samples, not at a cut.
        x0 = Mathf.Max(0, x0 - 1); y0 = Mathf.Max(0, y0 - 1);
        x1 = Mathf.Min(columns - 1, x1 + 1); y1 = Mathf.Min(rows - 1, y1 + 1);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var cropped = new float[w * h];
        for (int j = 0; j < h; j++)
        {
            for (int i = 0; i < w; i++)
            {
                cropped[j * w + i] = values[(y0 + j) * columns + x0 + i];
            }
        }

        data.Set(corner + new Vector2(x0 * step, y0 * step), step, w, h, cropped);
    }

    /// <summary>
    /// Bakes the layer into the ground (Unreal's collapse): its sculpting, as the last build laid it, goes into the ground
    /// the World Builder keeps under the features (each terrain's stash), and the layer is emptied; the next build lays the
    /// same ground without it. Builds first if anything is pending, so the stash holds what shows. Returns how many cells
    /// took it.
    /// </summary>
    public static int Bake(SculptLayerFeature layer)
    {
        KeepIfActive();
        SculptData data = layer.Data;
        if (data == null || !data.HasHeights || !layer.isActiveAndEnabled || layer.Strength < WeakestToSculpt)
        {
            return 0; // nothing showing to bake (a switched-off or 0-strength layer would lose its sculpting)
        }

        Bounds b = layer.WorldBounds();
        Rect area = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
        var terrains = new List<Terrain>();
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            var world = terrain != null ? terrain.GetComponent<WorldTerrain>() : null;
            if (world != null && terrain.gameObject.scene == layer.gameObject.scene && WorldBuilder.FlatRect(terrain).Overlaps(area))
            {
                terrains.Add(terrain);
                WorldBuilder.RebuildTerrain(terrain); // built now, even where automatic builds are off: the stash as it shows
            }
        }

        int baked = 0, wanted = 0;
        float rise = layer.Strength * Mathf.Abs(layer.transform.lossyScale.y);
        foreach (Terrain terrain in terrains)
        {
            var world = terrain.GetComponent<WorldTerrain>();
            if (world.Stash == null)
            {
                continue;
            }

            TerrainGrid grid = TerrainGrid.Heights(terrain);
            RectInt cells = grid.Cells(area);
            int resolution = terrain.terrainData.heightmapResolution;
            float scale = terrain.terrainData.size.y;
            Undo.RegisterCompleteObjectUndo(world.Stash, "Bake Sculpting");
            for (int y = cells.yMin; y < cells.yMax; y++)
            {
                for (int x = cells.xMin; x < cells.xMax; x++)
                {
                    float change = data.At(layer.ToLocal(grid.World(x, y))) * rise;
                    if (Mathf.Abs(change) <= 1e-5f)
                    {
                        continue;
                    }

                    wanted++;
                    int cell = y * resolution + x;
                    if (world.Stash.TryGetHeight(cell, out float baseHeight, out float last))
                    {
                        world.Stash.SetHeight(cell, baseHeight + change / scale, last);
                        baked++;
                    }
                }
            }

            EditorUtility.SetDirty(world.Stash);
        }

        if (baked < wanted)
        {
            // Some cells the ground's record doesn't hold (off every terrain, or unbuilt): the layer keeps its sculpting,
            // what was baked stays baked (undo takes both back).
            Debug.LogWarning($"Sculpt layer {layer.name}: {wanted - baked} of {wanted} cells could not be baked (no terrain or no build there); " +
                             "the layer keeps its sculpting.", layer);
            WorldBuilder.Schedule(0.05);
            return baked;
        }

        Undo.RecordObject(data, "Bake Sculpting");
        data.ClearHeights(); // its heights only: its paint stays in the layer
        EditorUtility.SetDirty(data);
        WorldBuilder.Schedule(0.05);
        return baked;
    }

    /// <summary>Puts the terrain back as it was at Start and keeps nothing.</summary>
    public static void Cancel()
    {
        if ((object)Active == null && saved.Count == 0 && savedPaint.Count == 0)
        {
            return;
        }

        try
        {
            Restore();
        }
        finally
        {
            End();
        }
    }

    private static void Restore()
    {
        Writing = true;
        try
        {
            RestoreAll();
        }
        finally
        {
            Writing = false;
        }
    }

    private static void RestoreAll()
    {
        foreach ((Terrain terrain, RectInt rect, float[,] heights) in saved)
        {
            if (terrain != null && terrain.terrainData != null)
            {
                terrain.terrainData.SetHeights(rect.x, rect.y, heights);
            }
        }

        foreach ((Terrain terrain, RectInt rect, float[,,] maps, TerrainLayer[] layers) in savedPaint)
        {
            if (terrain == null || terrain.terrainData == null)
            {
                continue;
            }

            // By layer, not by number: the paint tool may have added a layer since (it then goes back to none here).
            TerrainLayer[] now = terrain.terrainData.terrainLayers;
            var back = new float[maps.GetLength(0), maps.GetLength(1), now.Length];
            for (int l = 0; l < now.Length; l++)
            {
                int was = System.Array.IndexOf(layers, now[l]);
                if (was < 0) continue;
                for (int y = 0; y < maps.GetLength(0); y++)
                    for (int x = 0; x < maps.GetLength(1); x++)
                        back[y, x, l] = maps[y, x, was];
            }

            terrain.terrainData.SetAlphamaps(rect.x, rect.y, back);
        }
    }

    // The paint changed since Start, sample by sample over the footprint (as fine as the finest terrain paint): for each
    // sample the layers whose weight the user changed, at their new weight (-2: a layer left as it was, which gives way in
    // proportion when the layer is laid, so a road's paint under the strokes still follows the road). Samples not
    // repainted keep what the layer held before. Cropped to the painted rectangle. False when nothing was repainted.
    private static bool KeepPaint(SculptLayerFeature layer)
    {
        if (savedPaint.Count == 0)
        {
            return false;
        }

        float spacing = float.MaxValue;
        var now = new Dictionary<Terrain, (float[,,] Maps, TerrainLayer[] Layers)>();
        foreach ((Terrain terrain, RectInt rect, float[,,] _, TerrainLayer[] _) in savedPaint)
        {
            if (terrain == null) continue;
            spacing = Mathf.Min(spacing, TerrainGrid.Alphas(terrain).Spacing.x);
            now[terrain] = (terrain.terrainData.GetAlphamaps(rect.x, rect.y, rect.width, rect.height), terrain.terrainData.terrainLayers);
        }

        Vector3 scale = layer.transform.lossyScale;
        float step = spacing / Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
        Vector2 corner = -layer.Size * 0.5f;
        int columns = Mathf.Max(1, Mathf.CeilToInt(layer.Size.x / step) + 1), rows = Mathf.Max(1, Mathf.CeilToInt(layer.Size.y / step) + 1);
        var layers = new List<TerrainLayer>();
        SculptData old = layer.Data;
        if (old != null) layers.AddRange(old.PaintLayers);
        foreach (var current in now.Values)
        {
            foreach (TerrainLayer l in current.Layers) if (l != null && !layers.Contains(l)) layers.Add(l);
        }

        int n = layers.Count;
        var weights = new float[columns * rows * n];
        for (int i = 0; i < weights.Length; i++) weights[i] = -2f;
        var oldWeights = new float[old != null ? old.PaintLayers.Count : 0];
        int painted = 0, x0 = columns, x1 = -1, y0 = rows, y1 = -1;
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                Vector2 local = corner + new Vector2(i * step, j * step);
                int at = (j * columns + i) * n;
                bool any = PaintedAt(layer.ToWorld(local), layers, now, weights, at);
                if (any)
                {
                    painted++;
                }
                else if (old != null && old.PaintAt(local, oldWeights))
                {
                    for (int l = 0; l < oldWeights.Length; l++) weights[at + layers.IndexOf(old.PaintLayers[l])] = oldWeights[l];
                    any = true;
                }

                if (any)
                {
                    x0 = Mathf.Min(x0, i); x1 = Mathf.Max(x1, i); y0 = Mathf.Min(y0, j); y1 = Mathf.Max(y1, j);
                }
            }
        }

        if (painted == 0)
        {
            return false; // what the layer kept stays as it was
        }

        SculptData data = OwnData(layer, old);
        Undo.RecordObject(data, "Keep Painting");
        if (x1 < 0)
        {
            data.ClearPaint();
        }
        else
        {
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            var cropped = new float[w * h * n];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    System.Array.Copy(weights, ((y0 + j) * columns + x0 + i) * n, cropped, (j * w + i) * n, n);
            data.SetPaint(layers, corner + new Vector2(x0 * step, y0 * step), step, w, h, cropped);
        }

        EditorUtility.SetDirty(data);
        return true;
    }

    // The layers whose weight changed at a world point since Start, written at `at` (true); false where none did.
    private static bool PaintedAt(Vector2 world, List<TerrainLayer> layers, Dictionary<Terrain, (float[,,] Maps, TerrainLayer[] Layers)> now,
                                  float[] weights, int at)
    {
        foreach ((Terrain terrain, RectInt rect, float[,,] maps, TerrainLayer[] before) in savedPaint)
        {
            if (terrain == null || !WorldBuilder.FlatRect(terrain).Contains(world) || !now.TryGetValue(terrain, out var current)) continue;
            Vector2 g = TerrainGrid.Alphas(terrain).GridPosition(world);
            int x = Mathf.RoundToInt(g.x) - rect.x, y = Mathf.RoundToInt(g.y) - rect.y;
            if (x < 0 || y < 0 || x >= rect.width || y >= rect.height) return false;
            bool any = false;
            for (int l = 0; l < current.Layers.Length; l++)
            {
                // By layer, not by number: a layer the paint tool added since had no weight before.
                int was = System.Array.IndexOf(before, current.Layers[l]);
                float then = was >= 0 && was < maps.GetLength(2) ? maps[y, x, was] : 0f;
                float value = current.Maps[y, x, l];
                if (Mathf.Abs(value - then) >= 0.02f)
                {
                    weights[at + layers.IndexOf(current.Layers[l])] = value;
                    any = true;
                }
            }

            return any;
        }

        return false;
    }

    // clearUndo: the session's strokes must not come back by undo onto the rebuilt ground. Only when something was kept
    // (or the strokes thrown away): an empty session leaves the terrain's undo (hand strokes outside any layer) alone.
    private static void End(bool clearUndo = true)
    {
        savedPaint.Clear();
        foreach ((Terrain terrain, RectInt _, float[,] _) in clearUndo ? saved : new List<(Terrain, RectInt, float[,])>())
        {
            if (terrain == null || terrain.terrainData == null) continue;
            Undo.ClearUndo(terrain.terrainData);
            PaintUndoStep.Forget(terrain.terrainData); // and the builds' paint steps (their own undo)
            foreach (Texture2D map in terrain.terrainData.alphamapTextures) Undo.ClearUndo(map); // the paint tool's strokes too
        }

        saved.Clear();
        Active = null;
        Automatic = false;
        // Back to how it was, unless the builder was resumed meanwhile (Build them / Resume in World Tools): never paused again.
        if (WorldBuilder.Paused) WorldBuilder.Paused = wasPaused;
        Ended?.Invoke();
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

/// <summary>Keeps an open sculpt session before Unity saves any asset (the terrain must never be saved as sculpted
/// outside its layer).</summary>
public sealed class SculptSaveGuard : AssetModificationProcessor
{
    private static string[] OnWillSaveAssets(string[] paths)
    {
        SculptSession.KeepIfActive(false); // no save of its own inside Unity's save
        return paths;
    }
}
