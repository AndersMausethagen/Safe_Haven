using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Sculpting by hand is final and immediate, as in Unreal's Landscape mode: a stroke of Unity's terrain brushes (or any
/// script writing heights) never starts a World Builder build. Under a feature the stroke is kept too: the next build of
/// that feature takes it into the ground it keeps (WorldTerrainStash). At the end of each stroke what stands on the ground
/// there follows it, in the stroke's own undo step (World Builder rocks and plants, scattered and placed props: Unreal's
/// foliage does the same), and the terrain's built fingerprint moves with it, so an undo of anything else never mistakes
/// the stroke for builder output and rebuilds.
/// </summary>
[InitializeOnLoad]
public static class HandEdits
{
    private sealed class Stroke
    {
        public RectInt Cells;
        public int Group;
        public double LastAt;
        public int Undos;
        public bool Unsynced; // the last change is on the GPU only: the CPU heights a stroke reads come with the sync
    }

    // Biggest object that follows the ground by the height under its pivot: river water, a lake, a long wall's root don't.
    private const float MostFollowingSize = 30f;
    private const float MostSinkOrLift = 2f; // a pivot this far from the ground before the stroke stands on something else
    private const double SettleSeconds = 0.15;
    private const double MostSyncWait = 2.0; // a brush that never syncs is not waited for longer

    private static readonly Dictionary<Terrain, Stroke> strokes = new Dictionary<Terrain, Stroke>();
    private static readonly Dictionary<Terrain, float[,]> seen = new Dictionary<Terrain, float[,]>(); // whole heightmap

    /// <summary>Objects moved with the ground by the last stroke (tests and the report).</summary>
    public static int LastMoved { get; private set; }

    private static int undos; // undos and redos so far: a stroke that saw one is the undo's, not the user's

    static HandEdits()
    {
        Undo.undoRedoPerformed += () =>
        {
            undos++;
            seen.Clear();
        }; // heights put back: looked at again once nothing is being stroked
        UnityEditor.SceneManagement.EditorSceneManager.sceneClosed += _ => Forget();
        EditorApplication.update += Update;
    }

    /// <summary>A heightmap change the World Builder did not make itself (a brush stroke, a script).</summary>
    internal static void Note(Terrain terrain, RectInt region, bool synched = true)
    {
        if (!strokes.TryGetValue(terrain, out Stroke stroke))
        {
            strokes[terrain] = stroke = new Stroke { Cells = region, Group = Undo.GetCurrentGroup(), Undos = undos };
        }
        else
        {
            stroke.Cells = Union(stroke.Cells, region);
        }

        stroke.LastAt = EditorApplication.timeSinceStartup;
        stroke.Unsynced = !synched;
    }

    /// <summary>A stroke on this terrain is not finished yet.</summary>
    internal static bool Stroking(Terrain terrain) => strokes.ContainsKey(terrain);

    /// <summary>Heights were written by the builder or a session: what was seen of them is stale.</summary>
    internal static void Rewritten(Terrain terrain) => seen.Remove(terrain);

    public static void Forget()
    {
        seen.Clear();
        strokes.Clear();
    }

    /// <summary>Takes the heights of the terrain as they are now (before the next stroke). Done by itself for a selected
    /// World Builder terrain; public for tests.</summary>
    public static void See(Terrain terrain)
    {
        TerrainData data = terrain.terrainData;
        int size = data.heightmapResolution;
        seen[terrain] = data.GetHeights(0, 0, size, size);
    }

    private static void Update()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || WorldBuilder.Building)
        {
            return;
        }

        if (strokes.Count > 0 && GUIUtility.hotControl == 0)
        {
            double now = EditorApplication.timeSinceStartup;
            List<Terrain> done = null;
            foreach (KeyValuePair<Terrain, Stroke> entry in strokes)
            {
                double quiet = now - entry.Value.LastAt;
                if (quiet >= (entry.Value.Unsynced ? MostSyncWait : SettleSeconds)) (done ??= new List<Terrain>()).Add(entry.Key);
            }

            if (done != null)
            {
                foreach (Terrain terrain in done)
                {
                    Stroke stroke = strokes[terrain];
                    strokes.Remove(terrain);
                    if (terrain != null && terrain.terrainData != null) Finish(terrain, stroke);
                }
            }
        }

        // Before a stroke can start: the selected World Builder terrain's heights, and its connected tiles' (a brush paints
        // across the seam), so the stroke's change is known.
        if (strokes.Count == 0 && GUIUtility.hotControl == 0)
        {
            foreach (GameObject go in Selection.gameObjects)
            {
                if (go == null || !go.TryGetComponent(out Terrain selected) || go.GetComponent<WorldTerrain>() == null)
                {
                    continue;
                }

                foreach (Terrain terrain in Terrain.activeTerrains)
                {
                    bool tile = terrain == selected || (selected.allowAutoConnect && terrain.allowAutoConnect && terrain.groupingID == selected.groupingID);
                    if (tile && terrain.terrainData != null && !seen.ContainsKey(terrain) && terrain.GetComponent<WorldTerrain>() != null)
                    {
                        See(terrain);
                    }
                }
            }
        }
    }

    /// <summary>Ends every stroke now (before a build or a new action; Update does it once the mouse is up). True when there
    /// was one.</summary>
    public static bool FinishAll()
    {
        if (strokes.Count == 0)
        {
            return false;
        }

        foreach (KeyValuePair<Terrain, Stroke> entry in new List<KeyValuePair<Terrain, Stroke>>(strokes))
        {
            strokes.Remove(entry.Key);
            if (entry.Key != null && entry.Key.terrainData != null) Finish(entry.Key, entry.Value);
        }

        return true;
    }

    private static void Finish(Terrain terrain, Stroke stroke)
    {
        LastMoved = 0;
        if (SculptSession.Active != null || stroke.Undos != undos)
        {
            seen.Remove(terrain); // a sculpt session keeps its strokes in its layer and builds them itself
            return;
        }

        TerrainData data = terrain.terrainData;
        int size = data.heightmapResolution;
        RectInt cells = Clamp(new RectInt(stroke.Cells.x - 1, stroke.Cells.y - 1, stroke.Cells.width + 2, stroke.Cells.height + 2), size);
        if (cells.width <= 0 || cells.height <= 0)
        {
            return;
        }

        float[,] now = data.GetHeights(cells.x, cells.y, cells.width, cells.height);
        if (seen.TryGetValue(terrain, out float[,] old))
        {
            LastMoved = Follow(terrain, cells, old, now);
            for (int y = 0; y < cells.height; y++)
            {
                for (int x = 0; x < cells.width; x++)
                {
                    old[cells.y + y, cells.x + x] = now[y, x];
                }
            }
        }

        var world = terrain.GetComponent<WorldTerrain>();
        if (world != null && !string.IsNullOrEmpty(world.BuiltHeights))
        {
            string fingerprint = WorldBuilder.HeightsFingerprint(terrain);
            if (fingerprint != world.BuiltHeights) // a terrain loading is as built: nothing to record, the scene stays clean
            {
                Undo.RecordObject(world, "Sculpt");
                world.BuiltHeights = fingerprint;
            }
        }

        Undo.CollapseUndoOperations(stroke.Group); // the brush's heights, the objects and the fingerprint: one Ctrl+Z
    }

    // Moves what stands on the stroked ground by the ground's change under it.
    private static int Follow(Terrain terrain, RectInt cells, float[,] old, float[,] now)
    {
        TerrainData data = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        float step = data.size.x / (data.heightmapResolution - 1);
        float stepZ = data.size.z / (data.heightmapResolution - 1);
        var area = Rect.MinMaxRect(origin.x + cells.xMin * step, origin.z + cells.yMin * stepZ,
                                   origin.x + (cells.xMax - 1) * step, origin.z + (cells.yMax - 1) * stepZ);
        int moved = 0;
        foreach (Transform standing in Standing(terrain.gameObject.scene, area))
        {
            Vector3 p = standing.position;
            float gx = (p.x - origin.x) / step, gz = (p.z - origin.z) / stepZ;
            float before = Bilinear(old, gx, gz, 0, 0);
            float after = Bilinear(now, gx, gz, cells.x, cells.y);
            float delta = (after - before) * data.size.y;
            // Only what rests on the ground: a prop on a roof, a rock or a ledge stays where it is.
            if (Mathf.Abs(delta) < 0.001f || Mathf.Abs(p.y - (origin.y + before * data.size.y)) > MostSinkOrLift)
            {
                continue;
            }

            Undo.RecordObject(standing, "Sculpt");
            standing.position = p + Vector3.up * delta;
            moved++;
        }

        return moved;
    }

    /// <summary>What stands on the ground in the scene: placed and scattered props, and the objects each World Builder
    /// feature made (rocks, rubble, plants, wall pieces; not its water or anything bigger than a few dozen metres).</summary>
    internal static List<Transform> Standing(UnityEngine.SceneManagement.Scene scene, Rect area)
    {
        var found = new List<Transform>();
        foreach (GameObject prop in WorldSelect.Props(scene))
        {
            if (prop != null && Inside(prop.transform, area) && !TooBig(prop.transform)) found.Add(prop.transform);
        }

        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Exclude))
        {
            Transform root = feature.gameObject.scene == scene ? feature.GeneratedRoot(false) : null;
            if (root != null) Collect(root, area, found);
        }

        return found;
    }

    // A building, a lake or a long wall doesn't move by the ground under its pivot.
    private static bool TooBig(Transform transform)
    {
        Renderer renderer = transform.GetComponentInChildren<Renderer>();
        return renderer != null && Mathf.Max(renderer.bounds.size.x, renderer.bounds.size.z) > MostFollowingSize;
    }

    private static bool Inside(Transform transform, Rect area)
    {
        Vector3 p = transform.position;
        return area.Contains(new Vector2(p.x, p.z));
    }

    // The cheap tests first (active, a group to look into, where it stands), the costly ones only for what is in the area.
    private static void Collect(Transform parent, Rect area, List<Transform> into)
    {
        foreach (Transform child in parent)
        {
            if (!child.gameObject.activeInHierarchy)
            {
                continue;
            }

            bool solid = child.GetComponent<LODGroup>() != null || child.GetComponent<Renderer>() != null || child.GetComponent<Collider>() != null;
            if (!solid)
            {
                if (child.GetComponent<WaterSurface>() == null) Collect(child, area, into); // a river's water stays
                continue;
            }

            if (!Inside(child, area) || child.GetComponentInChildren<WaterSurface>(true) != null)
            {
                continue;
            }

            if (!TooBig(child)) into.Add(child);
        }
    }

    private static float Bilinear(float[,] heights, float gx, float gz, int offsetX, int offsetZ)
    {
        int h = heights.GetLength(0), w = heights.GetLength(1);
        float x = Mathf.Clamp(gx - offsetX, 0f, w - 1), z = Mathf.Clamp(gz - offsetZ, 0f, h - 1);
        int x0 = Mathf.Min((int)x, w - 1), z0 = Mathf.Min((int)z, h - 1);
        int x1 = Mathf.Min(x0 + 1, w - 1), z1 = Mathf.Min(z0 + 1, h - 1);
        float tx = x - x0, tz = z - z0;
        return Mathf.Lerp(Mathf.Lerp(heights[z0, x0], heights[z0, x1], tx), Mathf.Lerp(heights[z1, x0], heights[z1, x1], tx), tz);
    }

    private static RectInt Union(RectInt a, RectInt b) =>
        new RectInt(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
                    Mathf.Max(a.xMax, b.xMax) - Mathf.Min(a.xMin, b.xMin), Mathf.Max(a.yMax, b.yMax) - Mathf.Min(a.yMin, b.yMin));

    private static RectInt Clamp(RectInt r, int size)
    {
        int x0 = Mathf.Clamp(r.xMin, 0, size), y0 = Mathf.Clamp(r.yMin, 0, size);
        int x1 = Mathf.Clamp(r.xMax, 0, size), y1 = Mathf.Clamp(r.yMax, 0, size);
        return new RectInt(x0, y0, x1 - x0, y1 - y0);
    }
}
