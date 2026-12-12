using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In a world of several terrain tiles, a tile's trees and grass are drawn only while a camera could show them: Unity goes through every
/// painted tree of every terrain each time a camera draws, however far off they stand. With 800,000 trees on the world prototype's six
/// tiles that was 7-9 ms of each frame on the main thread, in Frostpeak without a tree in view too (measured 2026-12-12; the other things
/// far off, 57,000 renderers, cost under 1 ms). A tile shows at once when a camera nears it or turns to it, with no stutter, and goes
/// <see cref="KeptSeconds"/> after the last one has left. A scene with one terrain of trees is left alone. Made by WorldRendering.
/// </summary>
[DefaultExecutionOrder(1000)] // after the cameras have moved
public sealed class TileTrees : MonoBehaviour
{
    /// <summary>A tile this near a camera that looks down (metres, on the ground plane) is always shown: a quick turn.</summary>
    public const float Near = 80f;
    /// <summary>The same for a camera that looks out: low over the water it sees the trees round it mirrored, as far as the reflection
    /// probe draws them (FollowReflectionProbe).</summary>
    public const float NearLookingOut = 160f;
    /// <summary>The least and the most metres a tile's box is grown by when the view is asked for it: crowns over its edge, and shadows cast
    /// in from outside the view (<see cref="PadUnder"/>).</summary>
    public const float Pad = 40f, MostPad = 130f;
    private const float TallestTree = 45f;
    private const float ShadeTree = 27f; // a tall cedar, for how far the shadows fall
    private const float KeptSeconds = 2f;

    private sealed class Tile
    {
        public Terrain Terrain;
        public Bounds Box;
        public float LastNeeded;
        public bool Shown = true;
    }

    private static TileTrees current;
    private readonly List<Tile> tiles = new List<Tile>();
    private readonly Plane[] view = new Plane[6];
    private Camera[] cameras = new Camera[4];
    private float lowest;

    /// <summary>How many tiles' trees are drawn now, of how many: 0 of 0 where one terrain holds them all.</summary>
    public static (int shown, int tiles) Count => current == null ? (0, 0) : (current.tiles.FindAll(tile => tile.Shown).Count, current.tiles.Count);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    private void OnEnable() => current = this;

    private void OnDisable()
    {
        ShowAll();
        if (current == this)
        {
            current = null;
        }
    }

    /// <summary>The tiles of the scene entered.</summary>
    public void Gather()
    {
        ShowAll();
        tiles.Clear();
        lowest = float.MaxValue;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            TerrainData data = terrain.terrainData;
            if (data == null || data.treeInstanceCount == 0 || !terrain.drawTreesAndFoliage)
            {
                continue;
            }

            Bounds box = data.bounds;
            box.center += terrain.GetPosition();
            box.max += Vector3.up * TallestTree;
            lowest = Mathf.Min(lowest, box.min.y);
            tiles.Add(new Tile { Terrain = terrain, Box = box, LastNeeded = Time.unscaledTime });
        }

        if (tiles.Count < 2)
        {
            tiles.Clear();
        }
    }

    /// <summary>
    /// The box on the ground plane (x and z) a camera sees down to the height <paramref name="lowest"/>. The planes of its view alone let
    /// a tile far to the side through: they meet it below the ground, a wide screen's at a hundred metres and more.
    /// </summary>
    public static Rect Seen(Camera camera, float lowest)
    {
        Vector3 eye = camera.transform.position, forward = camera.transform.forward;
        Vector2 low = new Vector2(eye.x, eye.z), high = low;
        for (int corner = 0; corner < 4; corner++)
        {
            Ray ray = camera.ViewportPointToRay(new Vector3(corner & 1, corner >> 1, 0f));
            float along = camera.farClipPlane / Mathf.Max(0.01f, Vector3.Dot(ray.direction, forward));
            if (ray.direction.y < -0.0001f)
            {
                along = Mathf.Min(along, Mathf.Max(0f, (lowest - ray.origin.y) / ray.direction.y));
            }

            Vector3 end = ray.GetPoint(along);
            low = Vector2.Min(low, new Vector2(end.x, end.z));
            high = Vector2.Max(high, new Vector2(end.x, end.z));
        }

        return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
    }

    /// <summary>How near a tile is always shown to a camera that looks this way.</summary>
    public static float NearFor(Vector3 forward) => forward.y > -0.5f ? NearLookingOut : Near;

    /// <summary>How far a tall tree's shadow falls under a light shining this way, between <see cref="Pad"/> and <see cref="MostPad"/>: long
    /// at dawn and dusk.</summary>
    public static float PadUnder(Vector3 light)
    {
        float down = Mathf.Max(0.01f, -light.y), along = new Vector2(light.x, light.z).magnitude;
        return Mathf.Clamp(ShadeTree * along / down, Pad, MostPad);
    }

    /// <summary>Whether a camera at <paramref name="eye"/> with this view could show a tile's trees, or their shadows.
    /// <paramref name="seen"/>: <see cref="Seen"/>; <paramref name="near"/>: <see cref="NearFor"/>; <paramref name="pad"/>:
    /// <see cref="PadUnder"/>.</summary>
    public static bool Needed(Plane[] view, Rect seen, Vector3 eye, Bounds tile, float treeDistance, float near, float pad)
    {
        float x = Mathf.Max(0f, Mathf.Abs(eye.x - tile.center.x) - tile.extents.x);
        float z = Mathf.Max(0f, Mathf.Abs(eye.z - tile.center.z) - tile.extents.z);
        float away = x * x + z * z;
        if (away <= near * near)
        {
            return true;
        }

        if (away > treeDistance * treeDistance)
        {
            return false;
        }

        tile.Expand(new Vector3(pad * 2f, 0f, pad * 2f));
        return tile.min.x <= seen.xMax && tile.max.x >= seen.xMin && tile.min.z <= seen.yMax && tile.max.z >= seen.yMin &&
               GeometryUtility.TestPlanesAABB(view, tile);
    }

    /// <summary>For a camera that draws a map from above now and then (SkyOcclusionMap): the trees of the tiles over <paramref name="area"/>
    /// (x and z) and no others, until <see cref="Restore"/>.</summary>
    public static void ShowOver(Rect area)
    {
        if (current == null)
        {
            return;
        }

        foreach (Tile tile in current.tiles)
        {
            Bounds box = tile.Box;
            Draw(tile, box.min.x - Pad < area.xMax && box.max.x + Pad > area.xMin && box.min.z - Pad < area.yMax && box.max.z + Pad > area.yMin);
        }
    }

    public static void Restore()
    {
        if (current == null)
        {
            return;
        }

        foreach (Tile tile in current.tiles)
        {
            Draw(tile, tile.Shown);
        }
    }

    private void LateUpdate()
    {
        if (tiles.Count == 0 || Camera.allCamerasCount == 0)
        {
            return;
        }

        if (cameras.Length < Camera.allCamerasCount)
        {
            cameras = new Camera[Camera.allCamerasCount];
        }

        float now = Time.unscaledTime;
        Light sun = RenderSettings.sun;
        float pad = sun != null ? PadUnder(sun.transform.forward) : Pad;
        int count = Camera.GetAllCameras(cameras);
        for (int c = 0; c < count; c++)
        {
            GeometryUtility.CalculateFrustumPlanes(cameras[c], view);
            Vector3 eye = cameras[c].transform.position;
            Rect seen = Seen(cameras[c], lowest);
            float near = NearFor(cameras[c].transform.forward);
            foreach (Tile tile in tiles)
            {
                if (tile.LastNeeded < now && tile.Terrain != null && Needed(view, seen, eye, tile.Box, tile.Terrain.treeDistance, near, pad))
                {
                    tile.LastNeeded = now;
                }
            }
        }

        foreach (Tile tile in tiles)
        {
            bool show = now - tile.LastNeeded <= KeptSeconds;
            if (show != tile.Shown)
            {
                tile.Shown = show;
                Draw(tile, show);
            }
        }
    }

    private void ShowAll()
    {
        foreach (Tile tile in tiles)
        {
            tile.Shown = true;
            Draw(tile, true);
        }
    }

    private static void Draw(Tile tile, bool trees)
    {
        if (tile.Terrain != null && tile.Terrain.drawTreesAndFoliage != trees)
        {
            tile.Terrain.drawTreesAndFoliage = trees;
        }
    }
}
