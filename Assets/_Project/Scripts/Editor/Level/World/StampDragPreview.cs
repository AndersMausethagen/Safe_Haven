using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The ground follows a terrain stamp while it is dragged (Unreal's Landscape Patch does): while a selected stamp is moved,
/// turned, sized or its shape changed with a handle or slider, the heights under it are worked out again (only where it
/// is and where it was) and shown, without undo, paint, grass or objects. Each terrain's heights are copied before its
/// first preview and put back before anything builds, saves or closes (the World Builder's every way in, a scene closing
/// or saving, assets saving, a script reload, Play mode), so the build sees the ground as it was: its undo record is
/// right and the preview is never taken for a hand edit. The full work (paint, grass, objects, room above) follows on
/// release as always.
/// </summary>
[InitializeOnLoad]
public static class StampDragPreview
{
    private const double MinInterval = 1.0 / 30.0;
    private const double SyncAfter = 0.3; // seconds without a change before colliders and bounds catch up

    private sealed class Copy
    {
        public Terrain Terrain;
        public float[,] Heights;   // the whole heightmap as it was before the drag (normalised)
        public HeightLayer Ground; // the whole terrain's ground under the features, for sampling outside the area
    }

    private readonly struct Pose : System.IEquatable<Pose>
    {
        private readonly Matrix4x4 place;
        private readonly Vector4 shape;
        private readonly int kind, heightMap;

        public Pose(StampFeature stamp)
        {
            place = stamp.transform.localToWorldMatrix;
            shape = new Vector4(stamp.Size.x, stamp.Size.y, stamp.Height, stamp.Falloff + stamp.Roundness * 10f);
            kind = (int)stamp.Kind * 16 + (int)stamp.Mode;
            heightMap = stamp.HeightMap != null ? stamp.HeightMap.GetHashCode() : 0;
        }

        public bool Equals(Pose other) => place == other.place && shape == other.shape && kind == other.kind && heightMap == other.heightMap;
        public override bool Equals(object obj) => obj is Pose other && Equals(other);
        public override int GetHashCode() => place.GetHashCode() ^ shape.GetHashCode() ^ kind;
    }

    private static readonly Dictionary<TerrainData, Copy> before = new Dictionary<TerrainData, Copy>();
    private static readonly Dictionary<StampFeature, Pose> restingPose = new Dictionary<StampFeature, Pose>();
    private static readonly Dictionary<StampFeature, Pose> previewedPose = new Dictionary<StampFeature, Pose>();
    private static readonly List<StampFeature> selected = new List<StampFeature>();
    private static Rect area;
    private static bool hasArea, held, synced = true;
    private static double nextAt, lastWriteAt;
    private static Vector3 labelAt;

    /// <summary>True while the preview writes heights (the World Builder then hears no hand edit).</summary>
    public static bool Writing { get; private set; }

    /// <summary>True while terrains carry preview heights that must go back before the next build.</summary>
    public static bool Active => before.Count > 0;

    /// <summary>True when the last preview went above or below a terrain's height range (the build makes room).</summary>
    public static bool Clamped { get; private set; }

    /// <summary>Milliseconds the last preview took.</summary>
    public static double LastMilliseconds { get; private set; }

    static StampDragPreview()
    {
        AssemblyReloadEvents.beforeAssemblyReload += Restore;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Restore();
        };
        EditorSceneManager.sceneClosing += (scene, removing) => Restore();
        EditorSceneManager.sceneSaving += (scene, path) => Restore();
        SceneView.duringSceneGui += DrawClampNote;
    }

    /// <summary>Called by the World Builder every Editor update (<paramref name="dragging"/>: a handle is held). Notes
    /// where the selected stamps rest as a handle is taken, and previews the ones it has changed since.</summary>
    public static void Update(bool dragging)
    {
        if (!dragging)
        {
            held = false;
            if (!Active && hasArea)
            {
                Clear(); // a drag that previewed nothing (no terrain to write) leaves nothing behind
            }

            return; // nothing allocated while no handle is held
        }

        GameObject active = Selection.activeGameObject;
        if (active == null || !active.TryGetComponent(out StampFeature _) || SculptSession.Active != null)
        {
            return; // no stamp held, or sculpting into a layer (whose Keep reads the terrain as it is)
        }

        Collect();
        if (!held)
        {
            held = true;
            restingPose.Clear();
            foreach (StampFeature stamp in selected) restingPose[stamp] = new Pose(stamp);
            return;
        }

        if (Active && !synced && EditorApplication.timeSinceStartup - lastWriteAt > SyncAfter)
        {
            Sync(); // paused: colliders and bounds follow, so picking and placing hit the new ground
        }

        if (EditorApplication.timeSinceStartup < nextAt)
        {
            return;
        }

        var changed = new List<StampFeature>();
        foreach (StampFeature stamp in selected)
        {
            var pose = new Pose(stamp);
            // Against the last preview when there is one (so a stamp brought back to where it rested is shown there too).
            bool known = previewedPose.TryGetValue(stamp, out Pose last) || restingPose.TryGetValue(stamp, out last);
            if (known && !pose.Equals(last))
            {
                changed.Add(stamp);
            }
            else if (!known)
            {
                restingPose[stamp] = pose;
            }
        }

        if (changed.Count > 0)
        {
            Preview(changed);
            nextAt = EditorApplication.timeSinceStartup + System.Math.Max(MinInterval, 1.5 * LastMilliseconds / 1000.0);
        }
    }

    /// <summary>The ground around the given stamps as a build would make it, shown on the terrains (no undo, nothing
    /// saved). Returns how many terrains it changed.</summary>
    public static int Preview(IEnumerable<StampFeature> stamps)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        List<StampFeature> list = stamps.Where(s => s != null).ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        UnityEngine.SceneManagement.Scene scene = list[0].gameObject.scene;
        foreach (StampFeature stamp in list)
        {
            Grow(Flat(stamp.WorldBounds()));
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                var world = terrain.GetComponent<WorldTerrain>();
                if (world != null && terrain.gameObject.scene == scene)
                {
                    foreach (WorldTerrain.Built built in world.BuiltFeatures.Where(b => b.feature == stamp))
                    {
                        Grow(Flat(built.bounds)); // where it stood at the last build: that ground goes back too
                    }
                }
            }

            previewedPose[stamp] = new Pose(stamp);
        }

        labelAt = list[0].transform.position;
        int changed = 0;
        UnityEngine.SceneManagement.Scene scope = WorldGround.Scope;
        WorldGround.Scope = scene; // another open scene on the same coordinates is none of its business
        Writing = true;
        try
        {
            List<WorldFeature> shaping = WorldBuilder.LiveFeatures()
                .Where(f => f.gameObject.scene == scene && f.ShapesTerrain && f.AffectsHeights && Flat(f.WorldBounds()).Overlaps(area)).ToList();
            var layers = new List<HeightLayer>();
            var grounds = new List<HeightLayer>();
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                var world = terrain.GetComponent<WorldTerrain>();
                if (world == null || !world.BuildAutomatically || terrain.gameObject.scene != scene || terrain.terrainData == null ||
                    !WorldBuilder.FlatRect(terrain).Overlaps(area))
                {
                    continue;
                }

                Copy copy = CopyOf(terrain, world.Stash);
                layers.Add(Read(copy, TerrainGrid.Heights(terrain).Cells(area)));
                grounds.Add(copy.Ground);
            }

            // Features sample the worked area first, then the ground under every feature elsewhere (never the terrain as
            // built, where a river would read its own carved bed).
            var sampler = new WorldSampler(layers.Concat(grounds).ToList());
            LakeBuilder.ThisBuild.Clear();
            IslandBuilder.ThisBuild.Clear();
            foreach (FeatureBuilder builder in shaping.Select(FeatureBuilder.For).Where(b => b != null))
            {
                builder.Prepare(sampler);
                if (builder is ErosionBuilder erosion) erosion.ReuseOnly = true; // its last wear: no rain every drag frame
                foreach (HeightLayer layer in layers)
                {
                    builder.Heights(layer);
                }
            }

            Clamped = false;
            foreach (HeightLayer layer in layers)
            {
                if (Write(layer)) changed++;
            }
        }
        finally
        {
            Writing = false;
            WorldGround.Scope = scope;
        }

        lastWriteAt = EditorApplication.timeSinceStartup;
        synced = false;
        LastMilliseconds = watch.Elapsed.TotalMilliseconds;
        return changed;
    }

    /// <summary>Puts every previewed terrain's heights back as they were before the drag (the worked area only).</summary>
    public static void Restore()
    {
        if (before.Count > 0)
        {
            Writing = true;
            try
            {
                foreach (KeyValuePair<TerrainData, Copy> pair in before)
                {
                    TerrainData data = pair.Key;
                    if (data == null || pair.Value.Terrain == null)
                    {
                        if (data != null) data.SetHeights(0, 0, pair.Value.Heights); // its terrain went: the data goes back whole
                        continue;
                    }

                    RectInt rect = TerrainGrid.Heights(pair.Value.Terrain).Cells(area);
                    if (rect.width == 0 || rect.height == 0) continue;
                    var block = new float[rect.height, rect.width];
                    for (int y = 0; y < rect.height; y++)
                    {
                        for (int x = 0; x < rect.width; x++)
                        {
                            block[y, x] = pair.Value.Heights[rect.y + y, rect.x + x];
                        }
                    }

                    data.SetHeights(rect.x, rect.y, block);
                }
            }
            finally
            {
                Writing = false;
            }
        }

        Clear();
    }

    private static void Clear()
    {
        before.Clear();
        previewedPose.Clear();
        hasArea = false;
        Clamped = false;
        synced = true;
        nextAt = 0;
    }

    private static void Sync()
    {
        Writing = true;
        try
        {
            foreach (TerrainData data in before.Keys)
            {
                if (data != null) data.SyncHeightmap();
            }
        }
        finally
        {
            Writing = false;
            synced = true;
        }
    }

    private static void Collect()
    {
        selected.Clear();
        foreach (GameObject go in Selection.gameObjects)
        {
            if (go != null && go.TryGetComponent(out StampFeature stamp) && stamp.isActiveAndEnabled)
            {
                selected.Add(stamp);
            }
        }
    }

    private static void Grow(Rect rect)
    {
        area = hasArea ? Rect.MinMaxRect(Mathf.Min(area.xMin, rect.xMin), Mathf.Min(area.yMin, rect.yMin),
                                         Mathf.Max(area.xMax, rect.xMax), Mathf.Max(area.yMax, rect.yMax)) : rect;
        hasArea = true;
    }

    // The terrain's heights as they were before the drag, and its ground under the features (the stash's base, moved by
    // any hand edit since the last build), made once per drag.
    private static Copy CopyOf(Terrain terrain, WorldTerrainStash stash)
    {
        TerrainData data = terrain.terrainData;
        if (before.TryGetValue(data, out Copy copy))
        {
            return copy;
        }

        int resolution = data.heightmapResolution;
        copy = new Copy { Terrain = terrain, Heights = data.GetHeights(0, 0, resolution, resolution) };
        copy.Ground = Read(copy, new RectInt(0, 0, resolution, resolution), stash);
        before[data] = copy;
        return copy;
    }

    private static HeightLayer Read(Copy copy, RectInt rect) => Read(copy, rect, copy.Terrain.GetComponent<WorldTerrain>().Stash);

    // Heights from the copy (never from the terrain as previewed) as the build reads them.
    private static HeightLayer Read(Copy copy, RectInt rect, WorldTerrainStash stash)
    {
        TerrainData data = copy.Terrain.terrainData;
        int resolution = data.heightmapResolution;
        var layer = new HeightLayer(copy.Terrain, rect);
        float scale = data.size.y, offset = copy.Terrain.transform.position.y;
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                int i = y * rect.width + x;
                float current = copy.Heights[rect.y + y, rect.x + x];
                float ground = current;
                if (stash != null && stash.TryGetHeight((rect.y + y) * resolution + rect.x + x, out float baseHeight, out float last))
                {
                    ground = WorldBuilder.AbsorbHeight(baseHeight, last, current);
                }

                layer.Original[i] = current * scale + offset;
                layer.Base[i] = ground * scale + offset;
                layer.Values[i] = layer.Base[i];
            }
        }

        return layer;
    }

    private static bool Write(HeightLayer layer)
    {
        RectInt rect = layer.Rect;
        if (rect.width == 0 || rect.height == 0)
        {
            return false;
        }

        TerrainData data = layer.Terrain.terrainData;
        float scale = data.size.y, offset = layer.Terrain.transform.position.y;
        var heights = new float[rect.height, rect.width];
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                int i = y * rect.width + x;
                float normalised = ((layer.Touched[i] ? layer.Values[i] : layer.Base[i]) - offset) / scale;
                if (normalised < 0f || normalised > 1f) Clamped = true; // the build makes room; the preview cannot
                heights[y, x] = Mathf.Clamp01(normalised);
            }
        }

        data.SetHeightsDelayLOD(rect.x, rect.y, heights);
        return true;
    }

    private static void DrawClampNote(SceneView view)
    {
        if (!Active || !Clamped)
        {
            return;
        }

        Handles.BeginGUI();
        Vector2 at = HandleUtility.WorldToGUIPoint(labelAt) + new Vector2(14f, -28f);
        GUI.Label(new Rect(at.x, at.y, 300f, 20f), "Clipped at the terrain's height: it grows to fit on release", EditorStyles.helpBox);
        Handles.EndGUI();
    }

    private static Rect Flat(Bounds bounds) => WorldBuilder.FlatRect(bounds);

    /// <summary>Puts the terrains back before Unity saves any asset (their heights must never be saved as previewed).</summary>
    private sealed class SaveGuard : AssetModificationProcessor
    {
        private static string[] OnWillSaveAssets(string[] paths)
        {
            Restore();
            return paths;
        }
    }
}
