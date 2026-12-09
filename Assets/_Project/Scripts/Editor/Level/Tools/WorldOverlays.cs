using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Scene view overlays for a top-down game (the World Tools review's B6), each switched on in World Tools › Overlays and
/// kept in EditorPrefs:
/// <list type="bullet">
/// <item><b>Too steep to walk</b>: ground round the view's middle steeper than the NavMesh agent can climb, in red.</item>
/// <item><b>NavMesh islands</b>: walkable pieces not joined to the largest one (a player or a creature put there can't get
/// out, or in), in orange, found when asked (Find).</item>
/// <item><b>Tall blockers</b>: what stands taller than the gameplay camera sees past (cliffs, crowns, roofs) round the view's
/// middle, outlined: where the player can walk out of sight.</item>
/// <item><b>Prop surfaces</b>: <see cref="SurfaceOverlay"/>.</item>
/// </list>
/// Drawn only; nothing in the scene changes.
/// </summary>
[InitializeOnLoad]
public static class WorldOverlays
{
    private const float SlopeRadius = 70f;
    private const float SlopeStep = 1.5f;
    private const float BlockerRadius = 80f;

    private static readonly List<Vector3> steep = new List<Vector3>();
    private static Vector3 steepAt = Vector3.positiveInfinity;
    private static double steepTime;
    private static Vector3[] islands = new Vector3[0];
    private static readonly List<Bounds> blockers = new List<Bounds>();
    private static Vector3 blockersAt = Vector3.positiveInfinity;

    public static bool Steep { get => EditorPrefs.GetBool("SafeHaven.Overlay.Steep", false); set => Set("SafeHaven.Overlay.Steep", value); }
    public static bool Islands { get => EditorPrefs.GetBool("SafeHaven.Overlay.Islands", false); set => Set("SafeHaven.Overlay.Islands", value); }
    public static bool Blockers { get => EditorPrefs.GetBool("SafeHaven.Overlay.Blockers", false); set => Set("SafeHaven.Overlay.Blockers", value); }

    /// <summary>Height the gameplay camera sees past (metres above the ground under it).</summary>
    public static float BlockerHeight { get => EditorPrefs.GetFloat("SafeHaven.Overlay.BlockerHeight", 4f); set => EditorPrefs.SetFloat("SafeHaven.Overlay.BlockerHeight", value); }

    /// <summary>NavMesh pieces found by the last Find, and their triangles.</summary>
    public static int IslandCount { get; private set; }

    static WorldOverlays()
    {
        SceneView.duringSceneGui += Draw;
    }

    private static void Set(string key, bool on)
    {
        EditorPrefs.SetBool(key, on);
        steepAt = blockersAt = Vector3.positiveInfinity;
        SceneView.RepaintAll();
    }

    /// <summary>The overlay switches (World Tools).</summary>
    public static void DrawControls()
    {
        Steep = EditorGUILayout.ToggleLeft(new GUIContent("Too steep to walk", $"Red where the ground is steeper than the NavMesh agent climbs ({AgentSlope():0}°)"), Steep);
        using (new EditorGUILayout.HorizontalScope())
        {
            Islands = EditorGUILayout.ToggleLeft(new GUIContent("NavMesh islands", "Orange: walkable pieces cut off from the main one"), Islands, GUILayout.Width(140f));
            if (GUILayout.Button(new GUIContent("Find", "Read the baked NavMesh again"), EditorStyles.miniButton, GUILayout.Width(44f)))
            {
                FindIslands();
                Islands = true;
            }

            if (IslandCount > 0)
            {
                EditorGUILayout.LabelField($"{IslandCount} cut off", EditorStyles.miniLabel);
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            Blockers = EditorGUILayout.ToggleLeft(new GUIContent("Tall blockers", "Outlined: what stands taller than the gameplay camera sees past"), Blockers, GUILayout.Width(140f));
            BlockerHeight = EditorGUILayout.Slider(BlockerHeight, 2f, 12f);
        }

        SurfaceOverlay.DrawControl();
        GameCameraOverlay.DrawControl();
    }

    private static float AgentSlope()
    {
        NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(0);
        return settings.agentSlope > 0f ? settings.agentSlope : 45f;
    }

    private static void Draw(SceneView view)
    {
        if (Event.current.type != EventType.Repaint || (!Steep && !Islands && !Blockers))
        {
            return;
        }

        Vector3 middle = view.pivot;
        if (Steep)
        {
            DrawSteep(middle);
        }

        if (Islands && islands.Length > 0)
        {
            Handles.color = new Color(1f, 0.55f, 0.1f, 0.45f);
            for (int i = 0; i + 2 < islands.Length; i += 3)
            {
                Handles.DrawAAConvexPolygon(islands[i], islands[i + 1], islands[i + 2]);
            }
        }

        if (Blockers)
        {
            DrawBlockers(middle);
        }
    }

    // Ground steeper than the agent climbs, sampled on a grid round the view's middle (again when the view moves on).
    private static void DrawSteep(Vector3 middle)
    {
        if ((middle - steepAt).sqrMagnitude > 16f || EditorApplication.timeSinceStartup - steepTime > 5.0)
        {
            steepAt = middle;
            steepTime = EditorApplication.timeSinceStartup;
            steep.Clear();
            float limit = AgentSlope();
            for (float x = -SlopeRadius; x <= SlopeRadius; x += SlopeStep)
            {
                for (float z = -SlopeRadius; z <= SlopeRadius; z += SlopeStep)
                {
                    var xz = new Vector2(middle.x + x, middle.z + z);
                    Terrain terrain = WorldGround.TerrainAt(xz);
                    if (terrain == null)
                    {
                        continue;
                    }

                    TerrainData data = terrain.terrainData;
                    Vector3 local = new Vector3(xz.x, 0f, xz.y) - terrain.transform.position;
                    float u = local.x / data.size.x, v = local.z / data.size.z;
                    if (data.GetSteepness(u, v) > limit)
                    {
                        steep.Add(new Vector3(xz.x, terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y + 0.15f, xz.y));
                    }
                }
            }
        }

        Handles.color = new Color(0.95f, 0.15f, 0.1f, 0.5f);
        float half = SlopeStep * 0.45f;
        foreach (Vector3 point in steep)
        {
            Handles.DrawAAConvexPolygon(point + new Vector3(-half, 0f, -half), point + new Vector3(half, 0f, -half),
                                        point + new Vector3(half, 0f, half), point + new Vector3(-half, 0f, half));
        }
    }

    /// <summary>Reads the baked NavMesh and keeps every triangle not joined to the largest piece (joined: sharing a corner).</summary>
    public static int FindIslands()
    {
        NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
        Vector3[] vertices = mesh.vertices;
        int[] indices = mesh.indices;
        int triangles = indices.Length / 3;
        // Corners welded by place (the triangulation repeats vertices per tile).
        var weld = new Dictionary<Vector3Int, int>();
        var corner = new int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var key = new Vector3Int(Mathf.RoundToInt(vertices[i].x * 20f), Mathf.RoundToInt(vertices[i].y * 20f), Mathf.RoundToInt(vertices[i].z * 20f));
            if (!weld.TryGetValue(key, out int id))
            {
                id = weld.Count;
                weld[key] = id;
            }

            corner[i] = id;
        }

        // Union-find over the welded corners.
        var parent = Enumerable.Range(0, weld.Count).ToArray();
        int Find(int a)
        {
            while (parent[a] != a)
            {
                parent[a] = parent[parent[a]];
                a = parent[a];
            }

            return a;
        }

        for (int t = 0; t < triangles; t++)
        {
            int a = Find(corner[indices[t * 3]]), b = Find(corner[indices[t * 3 + 1]]), c = Find(corner[indices[t * 3 + 2]]);
            parent[b] = a;
            parent[Find(c)] = a;
        }

        var area = new Dictionary<int, float>();
        for (int t = 0; t < triangles; t++)
        {
            Vector3 p0 = vertices[indices[t * 3]], p1 = vertices[indices[t * 3 + 1]], p2 = vertices[indices[t * 3 + 2]];
            int root = Find(corner[indices[t * 3]]);
            area[root] = (area.TryGetValue(root, out float had) ? had : 0f) + Vector3.Cross(p1 - p0, p2 - p0).magnitude * 0.5f;
        }

        int main = area.Count > 0 ? area.OrderByDescending(pair => pair.Value).First().Key : -1;
        var cut = new List<Vector3>();
        var pieces = new HashSet<int>();
        for (int t = 0; t < triangles; t++)
        {
            int root = Find(corner[indices[t * 3]]);
            if (root == main)
            {
                continue;
            }

            pieces.Add(root);
            cut.Add(vertices[indices[t * 3]] + Vector3.up * 0.1f);
            cut.Add(vertices[indices[t * 3 + 1]] + Vector3.up * 0.1f);
            cut.Add(vertices[indices[t * 3 + 2]] + Vector3.up * 0.1f);
        }

        islands = cut.ToArray();
        IslandCount = pieces.Count;
        SceneView.RepaintAll();
        return IslandCount;
    }

    // Renderers standing taller than the camera sees past, round the view's middle: their bounds outlined.
    private static void DrawBlockers(Vector3 middle)
    {
        if ((middle - blockersAt).sqrMagnitude > 25f)
        {
            blockersAt = middle;
            blockers.Clear();
            float height = BlockerHeight;
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (renderer is ParticleSystemRenderer || !renderer.enabled || renderer.gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene())
                {
                    continue;
                }

                Bounds bounds = renderer.bounds;
                Vector2 flat = new Vector2(bounds.center.x - middle.x, bounds.center.z - middle.z);
                if (flat.sqrMagnitude > BlockerRadius * BlockerRadius || bounds.size.y < height)
                {
                    continue;
                }

                float ground = WorldGround.TryGround(new Vector2(bounds.center.x, bounds.center.z), out Vector3 point, out _) ? point.y : bounds.min.y;
                if (bounds.max.y - ground >= height)
                {
                    blockers.Add(bounds);
                }
            }
        }

        Handles.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        foreach (Bounds bounds in blockers)
        {
            Handles.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
