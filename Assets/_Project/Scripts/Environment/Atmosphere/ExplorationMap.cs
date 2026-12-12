using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The scene's memory of what the player has seen. It covers all of the scene's terrain tiles, explores the ground around every
/// revealing VisibilitySource a few times a second, and hands the result to the fog of war (AtmosphereFeature) as a
/// texture. At home it is saved (Persist, with a SaveableEntity beside it); in a raid it starts dark every time, as the
/// map is turned and rolled anew. One per scene.
/// </summary>
[DisallowMultipleComponent]
public sealed class ExplorationMap : MonoBehaviour, ISaveable, ISharedState
{
    [Tooltip("Metres per cell. Smaller is sharper and costs more memory.")]
    [SerializeField, Min(0.25f)] private float cellSize = 1f;
    [Tooltip("Seconds between reveals.")]
    [SerializeField, Min(0.02f)] private float revealInterval = 0.2f;
    [Tooltip("Keep what was explored in the save (Safe Haven). Off: every visit starts unexplored (raids).")]
    [SerializeField] private bool persist;
    [Tooltip("Seconds newly seen ground takes to clear: the fog thins over a moment instead of vanishing in patches, which read as " +
             "the game catching up (the user, 2026-12-04).")]
    [SerializeField, Min(0f)] private float fadeSeconds = 1.5f;
    [Tooltip("The least share of a reveal's radius over which it fades out at its edge (wider than a sight's own edge: a gradient, " +
             "not a ring).")]
    [SerializeField, Range(0f, 1f)] private float revealSoftness = 0.7f;

    /// <summary>The most cells a map has: a world of tiles gets larger cells instead (2 m over 3 x 2 km), as the whole picture goes to the
    /// graphics card while ground is clearing.</summary>
    public const int MostCells = 2000000;

    [Serializable]
    private struct SavedState
    {
        public int width;
        public int height;
        public string bits;
        // Where the grid lay and its cells' size; 0 in saves from before the world of tiles, whose grid had this one's south-west corner
        // and cells of Cell Size.
        public float cell;
        public float x;
        public float z;
    }

    private ExplorationGrid grid;
    private Texture2D texture;
    // What is drawn: eases toward the grid's cells (what has been seen) in the regions still fading.
    private byte[] shown;
    private readonly List<RectInt> fading = new List<RectInt>();
    // Time since the last fade step (real time: the fog clears in a paused menu too); a step's length, not a clock's reading.
    private float sinceFade;
    private bool dirty;
    private float nextRevealAt;
    private const float FadeTick = 0.05f;
    private const int MostRegions = 24;

    /// <summary>The map in the loaded scene, or null.</summary>
    public static ExplorationMap Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    /// <summary>Raised with how many cells the player has just explored (for experience).</summary>
    public static event System.Action<int> Explored;

    public ExplorationGrid Grid => grid;
    public Texture2D Texture => texture;
    public string SaveKey => "exploration";

    // Each player's own in co-op.
    bool ISharedState.IsShared => false;

    int ISharedState.SharedMark => 0;

    /// <summary>Lifts the fog of war around a place the player hasn't been (a beacon, a rumour).</summary>
    public void RevealAround(Vector3 position, float radius)
    {
        Reveal(new Vector2(position.x, position.z), radius, 0.25f);
    }

    // Explores a circle; what changed fades in from there.
    // The grid is both what is drawn and what counts as explored (half-cleared and up: ExploredThreshold, the minimap's Found, the save's
    // bits, experience). A softer edge for the look (Reveal Softness) widens the circle so its halfway point stays where the source's own
    // softness put it: the gradient shows, and the explored ground is as wide as before (bug round 16: the soft edge had shrunk a
    // beacon's explored circle by nearly half).
    private void Reveal(Vector2 centerXZ, float radius, float softness)
    {
        float soft = Mathf.Max(softness, revealSoftness);
        float wide = WidenedFor(radius, softness, soft);
        if (!grid.Reveal(centerXZ, wide, soft))
        {
            return;
        }

        RectInt region = grid.CellsAround(centerXZ, wide);
        if (fading.Count >= MostRegions)
        {
            // Many at once (a fast run, several beacons): one region round them all.
            RectInt all = region;
            foreach (RectInt r in fading)
            {
                all.SetMinMax(Vector2Int.Min(all.min, r.min), Vector2Int.Max(all.max, r.max));
            }

            fading.Clear();
            region = all;
        }

        fading.Add(region);
    }

    /// <summary>The radius that, faded over <paramref name="drawn"/> of it, is half-cleared where <paramref name="radius"/> faded over
    /// <paramref name="own"/> was. Pure, for tests.</summary>
    public static float WidenedFor(float radius, float own, float drawn)
    {
        float half = 1f - Mathf.Clamp01(own) * 0.5f;
        return drawn <= own ? radius : radius * half / Mathf.Max(0.05f, 1f - Mathf.Clamp01(drawn) * 0.5f);
    }

    /// <summary>0–1 how explored the ground under a position is.</summary>
    public float ExploredAt(Vector3 position) => grid != null ? grid.At(new Vector2(position.x, position.z)) : 1f;

    private void Awake() => Build();

    /// <summary>Measures the ground again, for a map grown after this woke (a large raid). Nothing has been explored yet.</summary>
    public void Refit()
    {
        if (texture != null)
        {
            Destroy(texture);
        }

        Build();
    }

    private void Build()
    {
        Rect area = AreaFromTerrain();
        grid = new ExplorationGrid(area, CellFor(area, cellSize));
        shown = new byte[grid.Cells.Length];
        fading.Clear();
        texture = new Texture2D(grid.Width, grid.Height, TextureFormat.R8, false, true)
        {
            name = "Exploration",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave,
        };
        dirty = true;
    }

    /// <summary>The side of a cell over <paramref name="area"/>: <paramref name="wanted"/>, wider by half a metre at a time until the map has no more than
    /// <see cref="MostCells"/>. Pure, for tests.</summary>
    public static float CellFor(Rect area, float wanted)
    {
        float cell = Mathf.Max(0.1f, wanted);
        while (area.width / cell * (area.height / cell) > MostCells)
        {
            cell = Mathf.Floor(cell * 2f) * 0.5f + 0.5f;
        }

        return cell;
    }

    private void OnEnable()
    {
        Current = this;
    }

    private void OnDisable()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    private void OnDestroy()
    {
        if (texture != null)
        {
            Destroy(texture);
        }
    }

    private void Update()
    {
        if (Time.time >= nextRevealAt)
        {
            nextRevealAt = Time.time + revealInterval;
            foreach (VisibilitySource source in VisibilitySource.Active)
            {
                if (source.Reveals)
                {
                    Vector3 position = source.transform.position;
                    Reveal(new Vector2(position.x, position.z), source.RevealRadius, source.Softness);
                }
            }
        }

        if (grid.NewlyExplored > 0)
        {
            // Counted in cells of Cell Size, so the same ground gives the same experience where a large world's cells are larger.
            float share = grid.CellSize / Mathf.Max(0.1f, cellSize);
            int explored = Mathf.RoundToInt(grid.NewlyExplored * share * share);
            grid.NewlyExplored = 0;
            Explored?.Invoke(explored);
        }

        // Newly seen ground clears over Fade Seconds, a little each tick (small steps read as a smooth gradient, not patches).
        sinceFade += Time.unscaledDeltaTime;
        if (fading.Count > 0 && sinceFade >= FadeTick)
        {
            float elapsed = Mathf.Min(sinceFade, 0.25f);
            sinceFade = 0f;
            int step = fadeSeconds <= 0f ? 255 : Mathf.Max(1, Mathf.CeilToInt(255f * elapsed / fadeSeconds));
            for (int i = fading.Count - 1; i >= 0; i--)
            {
                if (!grid.FadeToward(shown, fading[i], step))
                {
                    fading.RemoveAt(i);
                }
            }

            dirty = true;
        }
        else if (fading.Count == 0)
        {
            sinceFade = 0f;
        }

        if (dirty)
        {
            dirty = false;
            texture.SetPixelData(shown, 0);
            texture.Apply(false, false);
        }
    }

    public string CaptureState()
    {
        if (!persist || grid == null)
        {
            return null;
        }

        return JsonUtility.ToJson(new SavedState
        {
            width = grid.Width, height = grid.Height, bits = grid.ToBits(), cell = grid.CellSize, x = grid.Area.xMin, z = grid.Area.yMin,
        });
    }

    public void RestoreState(string state)
    {
        if (!persist || grid == null || string.IsNullOrEmpty(state))
        {
            return;
        }

        SavedState saved = JsonUtility.FromJson<SavedState>(state);
        bool old = saved.cell <= 0f;
        Vector2 corner = old ? grid.Area.min : new Vector2(saved.x, saved.z);
        float cell = old ? cellSize : saved.cell;
        bool same = saved.width == grid.Width && saved.height == grid.Height && Mathf.Approximately(cell, grid.CellSize)
            && (corner - grid.Area.min).sqrMagnitude < 0.01f;
        // A Haven's own map from before its world grew, or the other way round: what was seen is known where it lies.
        if (same ? grid.FromBits(saved.bits) : grid.FromBitsOf(saved.bits, corner, cell, saved.width, saved.height))
        {
            // Loaded ground shows as it was left, at once.
            Array.Copy(grid.Cells, shown, shown.Length);
            fading.Clear();
            dirty = true;
        }
    }

    // Every terrain tile in the scene together, or a 200 m square around this object when there is none.
    private Rect AreaFromTerrain()
    {
        bool any = false;
        float xMin = 0f, zMin = 0f, xMax = 0f, zMax = 0f;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null)
            {
                continue;
            }

            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            xMin = any ? Mathf.Min(xMin, origin.x) : origin.x;
            zMin = any ? Mathf.Min(zMin, origin.z) : origin.z;
            xMax = any ? Mathf.Max(xMax, origin.x + size.x) : origin.x + size.x;
            zMax = any ? Mathf.Max(zMax, origin.z + size.z) : origin.z + size.z;
            any = true;
        }

        if (any)
        {
            return Rect.MinMaxRect(xMin, zMin, xMax, zMax);
        }

        Vector3 center = transform.position;
        return new Rect(center.x - 100f, center.z - 100f, 200f, 200f);
    }
}
