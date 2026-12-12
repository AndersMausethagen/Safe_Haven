using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The terrain under a point, for scenes made of several terrains (Terrain.activeTerrain is just one of them), and for terrain over
/// terrain: a small tile stacked over a valley at deck height, with holes cut to its path (Docs/TerrainOverpasses_2026-12-11.md). A
/// TerrainData has one height per (x, z), so where two terrains overlap the ground under a point is the highest surface at or below
/// it that is not in a hole there (<see cref="SurfaceBelow"/>). Where only one terrain holds the point, every answer is the one the
/// rectangle test gave before.
/// </summary>
public static class Terrains
{
    /// <summary>
    /// How far above the point a surface still counts as the ground under it: feet, hooves and marks sit a little below the drawn
    /// surface (displacement, footprints, rounding). A deck clears the ground under it by far more than this.
    /// </summary>
    public const float Reach = 1.5f;

    // One loaded terrain as it stood when the frame's list was gathered: terrains never move in play, and these reads are native calls.
    private struct Tile
    {
        public Terrain Terrain;
        public TerrainData Data;
        public Vector3 Origin, Size;
        public int HolesResolution;
        public bool Deck;
    }

    private static List<Terrain> active = new List<Terrain>();
    private static readonly List<Tile> tiles = new List<Tile>();
    private static int activeFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        active.Clear();
        tiles.Clear();
        activeFrame = -1;
    }

    /// <summary>The loaded terrains, as Terrain.activeTerrains, without its new array on every call (birds, hooves and
    /// water ask many times a frame). Gathered once a frame in play (or after <see cref="Invalidate"/>), on every call in edit mode,
    /// where each gathering is a new list, so one being read is never changed under its reader; an entry can be a terrain destroyed
    /// since, so check for null.</summary>
    public static IReadOnlyList<Terrain> Active
    {
        get
        {
            Gather();
            return active;
        }
    }

    private static void Gather()
    {
        bool stale = activeFrame != Time.frameCount;
#if UNITY_EDITOR
        // Time.frameCount stays 0 out of play, so a list cached there would never change (scenes opened, terrains added or removed).
        stale |= !Application.isPlaying;
#endif
        if (!stale)
        {
            return;
        }

        activeFrame = Time.frameCount;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            active = new List<Terrain>(active.Count); // a caller may still be going through the last one (edit mode only: no garbage in play)
        }
#endif
        Terrain.GetActiveTerrains(active);
        tiles.Clear();
        for (int i = 0; i < active.Count; i++)
        {
            Terrain terrain = active[i];
            TerrainData data = terrain != null ? terrain.terrainData : null;
            if (data != null)
            {
                tiles.Add(new Tile
                {
                    Terrain = terrain, Data = data, Origin = terrain.GetPosition(), Size = data.size, HolesResolution = data.holesResolution,
                    Deck = OverpassDeck.Is(terrain),
                });
            }
        }
    }

    /// <summary>
    /// Gathers the terrains again at the next lookup, not at the next frame: for code that gives a terrain new data, a new size or a
    /// new place in play (RaidMap, RuntimeTerrain.Own), so lookups later in the same frame do not read the old ones.
    /// </summary>
    public static void Invalidate()
    {
        activeFrame = -1;
    }

    /// <summary>
    /// The terrain whose surface is the ground under <paramref name="point"/> (<see cref="SurfaceBelow"/>); where every terrain holding
    /// it has a hole there, the first whose area holds it; the active terrain when none does.
    /// </summary>
    public static Terrain Under(Vector3 point)
    {
        if (SurfaceBelow(point, out Terrain terrain, out _))
        {
            return terrain;
        }

        Terrain area = FirstHolding(point);
        return area != null ? area : Main;
    }

    /// <summary>
    /// A terrain for a tool with nothing better to go by (nothing selected, nothing in view): Unity's active terrain, unless that is an
    /// overpass deck (a small tile over a valley, <see cref="OverpassDeck"/>), then the largest other loaded terrain. In a world of
    /// several tiles it is any of them, so code that plays asks for the ground where it stands (<see cref="SurfaceBelow"/>,
    /// <see cref="LandAt"/>): ConventionTests keeps it out.
    /// </summary>
    public static Terrain Main
    {
        get
        {
            Terrain main = Terrain.activeTerrain;
            if (main == null || !OverpassDeck.Is(main))
            {
                return main;
            }

            Gather();
            Terrain best = null;
            float bestArea = 0f;
            for (int i = 0; i < tiles.Count; i++)
            {
                Tile tile = tiles[i];
                float area = tile.Size.x * tile.Size.z;
                if (tile.Terrain != null && area > bestArea && !tile.Deck)
                {
                    best = tile.Terrain;
                    bestArea = area;
                }
            }

            return best != null ? best : main;
        }
    }

    /// <summary>As <see cref="Under"/>, but null when no terrain's area holds the point (no fallback to the active terrain).</summary>
    public static Terrain At(Vector3 point) => SurfaceBelow(point, out Terrain terrain, out _) ? terrain : FirstHolding(point);

    /// <summary>The land itself at (x, z), whatever height the point has: the terrain whose area holds it, never an overpass deck; null
    /// off every terrain.</summary>
    public static Terrain LandAt(Vector3 point)
    {
        Gather();
        for (int i = 0; i < tiles.Count; i++)
        {
            if (!tiles[i].Deck && Holds(tiles[i], point, out _) && tiles[i].Terrain != null)
            {
                return tiles[i].Terrain;
            }
        }

        return null;
    }

    /// <summary>The height of the land itself at (x, z) (<see cref="LandAt"/>): false, and the point's own height, off every terrain.</summary>
    public static bool LandHeight(Vector3 point, out float height)
    {
        Terrain land = LandAt(point);
        height = land != null ? land.SampleHeight(point) + land.GetPosition().y : point.y;
        return land != null;
    }

    /// <summary>The nearest place a ray meets the land itself (<see cref="LandAt"/>: any tile, never an overpass deck).</summary>
    public static bool RaycastLand(Ray ray, float distance, out RaycastHit hit)
    {
        Gather();
        hit = default;
        bool found = false;
        for (int i = 0; i < tiles.Count; i++)
        {
            if (tiles[i].Deck || tiles[i].Terrain == null || !tiles[i].Terrain.TryGetComponent(out TerrainCollider collider)
                || !collider.Raycast(ray, out RaycastHit on, found ? hit.distance : distance))
            {
                continue;
            }

            hit = on;
            found = true;
        }

        return found;
    }

    /// <summary>
    /// The height of the ground <see cref="Under"/> takes for <paramref name="point"/>, in one lookup where there is a surface: false
    /// (and the point's own height) only when no terrain is loaded. Off every terrain, or in a hole on all of them, it is the height of
    /// the terrain Under falls back to (clamped to its edge), as callers of Under read it before.
    /// </summary>
    public static bool HeightUnder(Vector3 point, out float height)
    {
        if (SurfaceBelow(point, out _, out height))
        {
            return true;
        }

        Terrain terrain = Under(point);
        if (terrain == null || terrain.terrainData == null)
        {
            height = point.y;
            return false;
        }

        height = terrain.SampleHeight(point) + terrain.GetPosition().y;
        return true;
    }

    /// <summary>The height of the ground under <paramref name="point"/> (<see cref="SurfaceBelow"/>), or <paramref name="fallback"/>.</summary>
    public static float GroundHeight(Vector3 point, float fallback) => SurfaceBelow(point, out _, out float height) ? height : fallback;

    /// <summary>
    /// The height of the ground seen from above at world (<paramref name="x"/>, <paramref name="z"/>), for callers with no height of
    /// their own (map points, overlay rings): the top surface, a deck where one crosses. Or <paramref name="fallback"/>.
    /// </summary>
    public static float GroundSeenFromAbove(float x, float z, float fallback) => GroundHeight(new Vector3(x, Sky, z), fallback);

    // Above any ground: every surface is "at or below" it.
    private const float Sky = 100000f;

    /// <summary>
    /// The ground under <paramref name="point"/>: of the terrains whose area holds it and that have no hole there, the highest surface
    /// at or below the point (up to <see cref="Reach"/> above it); when every such surface is higher (a point under the ground), the
    /// lowest of them. False when no terrain holds the point, or every one that does has a hole there.
    /// </summary>
    public static bool SurfaceBelow(Vector3 point, out Terrain terrain, out float height)
    {
        Gather();
        var pick = SurfacePick.Start;
        for (int i = 0; i < tiles.Count; i++)
        {
            Tile tile = tiles[i];
            if (!Holds(tile, point, out Vector2 uv) || tile.Terrain == null || tile.Data == null)
            {
                continue;
            }

            float surface = tile.Terrain.SampleHeight(point) + tile.Origin.y;
            pick.Consider(i, surface, InHole(tile, uv), point.y);
        }

        if (pick.Chosen < 0)
        {
            terrain = null;
            height = point.y;
            return false;
        }

        terrain = tiles[pick.Chosen].Terrain;
        height = pick.ChosenHeight;
        return true;
    }

    private static Terrain FirstHolding(Vector3 point)
    {
        Gather();
        for (int i = 0; i < tiles.Count; i++)
        {
            if (Holds(tiles[i], point, out _) && tiles[i].Terrain != null)
            {
                return tiles[i].Terrain;
            }
        }

        return null;
    }

    // Whether the terrain's area holds the point in x-z, and where (0-1 across the terrain).
    private static bool Holds(in Tile tile, Vector3 point, out Vector2 uv)
    {
        uv = new Vector2(tile.Size.x > 0 ? (point.x - tile.Origin.x) / tile.Size.x : -1, tile.Size.z > 0 ? (point.z - tile.Origin.z) / tile.Size.z : -1);
        return uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;
    }

    // A hole there (the Holes brush; TerrainData keeps the mask on the CPU, so this costs no read-back). A terrain without holes answers false.
    private static bool InHole(in Tile tile, Vector2 uv)
    {
        int resolution = tile.HolesResolution;
        if (resolution <= 0)
        {
            return false;
        }

        int x = Mathf.Clamp((int)(uv.x * resolution), 0, resolution - 1);
        int z = Mathf.Clamp((int)(uv.y * resolution), 0, resolution - 1);
        return tile.Data.IsHole(x, z);
    }

    /// <summary>
    /// Picks the ground among the surfaces that hold a point, one at a time and without allocating: the highest at or below the point
    /// (up to <see cref="Reach"/> above), else the lowest above it; surfaces in a hole never count.
    /// </summary>
    internal struct SurfacePick
    {
        public int Below, Above;
        public float BelowHeight, AboveHeight;

        public static SurfacePick Start => new SurfacePick { Below = -1, Above = -1 };

        public int Chosen => Below >= 0 ? Below : Above;

        public float ChosenHeight => Below >= 0 ? BelowHeight : AboveHeight;

        public void Consider(int index, float height, bool hole, float pointY)
        {
            if (hole)
            {
                return;
            }

            if (height <= pointY + Reach)
            {
                if (Below < 0 || height > BelowHeight)
                {
                    Below = index;
                    BelowHeight = height;
                }
            }
            else if (Above < 0 || height < AboveHeight)
            {
                Above = index;
                AboveHeight = height;
            }
        }
    }
}
