using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>
/// The ground light field for a painted scene (the Haven; Docs/LookAndFeelResearch_2026-11-18.md, the Haven's overhaul): what a generated
/// raid's map builds as it loads (GroundLightMap), worked out here behind the loading screen from the scene's own terrain and water: the
/// land's shade in hollows, the canopy's shade on the ground, wet shores at every pond, tarn and river, rocks sitting in the ground and
/// sun through the crowns. The scene's hours go on turning, so nothing in it is tied to one hour: the light thrown back from sunlit ground
/// is the ground's colour (its colour map, GrassTerrainColour) times how much of the day's sun reaches it, lit by the sun as it is now
/// (Graphics › Haven Sun Bounce), and the night's lift follows the clock (GroundLightMap › living hours).
/// <para>Where it belongs: one per painted scene. Over several terrains (the prologue's meadow and forest) the field lies over all of
/// them, their heights laid on one grid (FieldGround.Across), without bounce (the colour maps are one terrain's). Over a world of tiles
/// (Follows) the field is one square of it, <see cref="Window"/> metres a side, that moves with the player (GroundLightWindow,
/// GroundLightMap.Move), its colours from the tiles' joined picture. Its look is set here.</para>
/// </summary>
[DisallowMultipleComponent]
public sealed class SceneGroundLight : MonoBehaviour, ISceneSetup
{
    [Tooltip("The scene's terrain. Empty: every terrain in this scene, the field over all of them.")]
    [SerializeField] private Terrain terrain;
    [Tooltip("The field's look. Bounce is the day's: what sunlit ground throws back as the sun goes over (one terrain with a colour map).")]
    [SerializeField] private RaidGroundLight look = new RaidGroundLight(true, 0.25f, 0f, Color.white, 0.6f);
    [Tooltip("A world of tiles, larger than one field: the field lies over a square of Window metres round the player, over every terrain in the " +
             "scene, and moves with them. Off: over the terrains above, once.")]
    [SerializeField] private bool follows;

    /// <summary>Metres a side of the square that follows the player: the Haven's own tile, so at home the field is what it always was.</summary>
    public const float Window = 1000f;
    /// <summary>Metres over which it fades to open ground where the world goes on past it.</summary>
    public const float EdgeFade = 60f;
    private const float LookEverySeconds = 0.5f;

    // While it follows: every terrain's heights and the water, read once behind the loading screen, and the world they make up.
    private readonly List<FieldGround.Piece> pieces = new List<FieldGround.Piece>();
    private readonly List<ShoreGrid.Still> still = new List<ShoreGrid.Still>();
    private readonly List<Vector4[]> rivers = new List<Vector4[]>();
    private Rect world;

    /// <summary>After the scene's content (buildings from the save, resource nodes) and before the field's own late redraw.</summary>
    public int SetupOrder => 50;

    public RaidGroundLight Look => look;

    /// <summary>Whether the field follows the player over a world of tiles.</summary>
    public bool Follows
    {
        get => follows;
        set => follows = value;
    }

    public void Configure(Terrain on, RaidGroundLight with)
    {
        terrain = on;
        look = with;
    }

    public IEnumerator Setup()
    {
        GroundLightMap map = GroundLightMap.Current;
        List<Terrain> terrains = Terrains();
        if (map == null || terrains.Count == 0 || look == null || !look.Enabled)
        {
            yield break;
        }

        // The largest is the field's own terrain (its paint, its heightmap for the rocks' feet until the player stands elsewhere).
        Terrain ground = terrains[0];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int frames = 0;

        // The water, read on the main thread (transforms and renderers), laid out off it.
        still.Clear();
        rivers.Clear();
        foreach (WaterSurface water in WaterSurface.Surfaces)
        {
            if (water == null || !water.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (water.HasCentreline)
            {
                rivers.Add(water.WorldCentreline());
            }
            else if (water.TryGetComponent(out Renderer drawn))
            {
                Bounds bounds = drawn.bounds;
                still.Add(new ShoreGrid.Still(new Rect(bounds.min.x, bounds.min.z, bounds.size.x, bounds.size.z), bounds.max.y));
            }
        }

        // Heights read here (the terrains' own), laid out off the main thread: over several terrains, on one grid first.
        FieldGround one = terrains.Count == 1 ? FieldGround.Of(ground) : null;
        pieces.Clear();
        if (one == null)
        {
            foreach (Terrain each in terrains)
            {
                pieces.Add(FieldGround.Piece.Of(each));
            }
        }

        bool moves = follows && one == null;
        Rect square = default;
        if (moves)
        {
            world = World(pieces);
            Vector3 at = Player.Current != null ? Player.Current.transform.position : ground.GetPosition() + ground.terrainData.size * 0.5f;
            square = GroundLightWindow.Round(world, Window, new Vector2(at.x, at.z));
        }

        Task<(FieldGround, ShoreGrid)> laying = Lay(one, moves ? square : (Rect?)null);
        while (!laying.IsCompleted)
        {
            frames++;
            yield return null;
        }

        long laidMs = clock.ElapsedMilliseconds;

        if (laying.IsFaulted)
        {
            Debug.LogError($"Scene ground light: the ground could not be laid out ({laying.Exception?.GetBaseException().Message}); no field.", this);
            yield break;
        }

        (FieldGround laid, ShoreGrid shores) = laying.Result;
        // The ground's colours for the light it throws back: the terrain's colour map, read back once (one terrain only).
        Color32[] colours = null;
        Vector2Int colourSize = default;
        if (terrains.Count == 1 && look.Bounce > 0f && ground.TryGetComponent(out GrassTerrainColour paint) && paint.ColourMap != null)
        {
            colours = ReadBack(paint.ColourMap, ColourSide, new Vector2(1f, 1f), Vector2.zero, out colourSize);
        }
        else if (moves)
        {
            IEnumerator reading = ReadColoursOf(square);
            while (reading.MoveNext())
            {
                frames++;
                yield return null;
            }

            colours = squareColours;
            colourSize = new Vector2Int(ColourSide, ColourSide);
        }

        var scene = new RaidGroundLight(true, look.Relief, colours != null ? look.Bounce : 0f, look.BounceTint, look.Sunflecks);
        long beforeBuildMs = clock.ElapsedMilliseconds;
        yield return map.Build(ground, colours, UnderWater(shores), shores.At, scene, true, terrains.Count > 1 ? laid : null, terrains,
            colourSize, moves ? GroundLightWindow.OpenEdges(world, square, EdgeFade) : default);
        if (moves && map.HasField)
        {
            StartCoroutine(Follow());
        }

        Debug.Log($"Scene ground light in {clock.ElapsedMilliseconds} ms: ground and shores laid out {laidMs} ms ({frames} frames), " +
                  $"colours read {beforeBuildMs - laidMs} ms, the field {clock.ElapsedMilliseconds - beforeBuildMs} ms.", this);
    }

    // The ground and its shores laid out off the main thread: one terrain's own, all of them, or one square of the world.
    private Task<(FieldGround, ShoreGrid)> Lay(FieldGround one, Rect? square) => Task.Run(() =>
    {
        FieldGround field = one ?? (square.HasValue ? FieldGround.Over(pieces, AcrossResolution, square.Value) : FieldGround.Across(pieces, AcrossResolution));
        int cells = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Max(field.Size.x, field.Size.z))), 256, 1024);
        return (field, ShoreGrid.Build(field.Heights, field.Size, field.Origin, cells, still, rivers, GroundLightMap.ShoreReach));
    });

    private static System.Func<Vector2, bool> UnderWater(ShoreGrid shores) => point =>
    {
        Vector2 shore = shores.At(point);
        return !float.IsNaN(shore.x) && shore.y <= 0f;
    };

    private static Rect World(List<FieldGround.Piece> of)
    {
        Rect all = default;
        for (int i = 0; i < of.Count; i++)
        {
            var own = new Rect(of[i].Position.x, of[i].Position.z, of[i].Size.x, of[i].Size.z);
            all = i == 0 ? own : Rect.MinMaxRect(Mathf.Min(all.xMin, own.xMin), Mathf.Min(all.yMin, own.yMin),
                Mathf.Max(all.xMax, own.xMax), Mathf.Max(all.yMax, own.yMax));
        }

        return all;
    }

    // Reads the tiles' joined picture over one square into squareColours, for the light its ground throws back: null without one, or with
    // no bounce. Waits for the graphics card instead of stopping the frame, as it runs while the player walks.
    private IEnumerator ReadColoursOf(Rect square)
    {
        squareColours = null;
        if (look.Bounce <= 0f || !GrassTerrainColour.TryPicture(out Texture picture, out Rect over))
        {
            yield break;
        }

        var scale = new Vector2(square.width / over.width, square.height / over.height);
        var offset = new Vector2((square.xMin - over.xMin) / over.width, (square.yMin - over.yMin) / over.height);
        if (!SystemInfo.supportsAsyncGPUReadback)
        {
            squareColours = ReadBack(picture, ColourSide, scale, offset, out _);
            yield break;
        }

        RenderTexture before = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(new RenderTextureDescriptor(ColourSide, ColourSide, GraphicsFormat.R8G8B8A8_SRGB, 0));
        Graphics.Blit(picture, target, scale, offset);
        RenderTexture.active = before;
        // The request holds what it reads, so the target can go back to the pool at once.
        AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(target, 0);
        RenderTexture.ReleaseTemporary(target);
        while (!request.done)
        {
            yield return null;
        }

        if (!request.hasError)
        {
            squareColours = request.GetData<Color32>().ToArray();
        }
    }

    private Color32[] squareColours;

    // The field kept under the player: as they near its square's edge the next one is worked out in the background and takes its place.
    private IEnumerator Follow()
    {
        var pause = new WaitForSecondsRealtime(LookEverySeconds);
        while (true)
        {
            yield return pause;
            GroundLightMap map = GroundLightMap.Current;
            if (Player.Current == null || map == null || !map.CanMove)
            {
                continue;
            }

            Vector3 here = Player.Current.transform.position;
            var at = new Vector2(here.x, here.z);
            if (!GroundLightWindow.Outgrown(world, map.FieldArea, at))
            {
                continue;
            }

            Rect square = GroundLightWindow.Round(world, Window, at);
            if (square == map.FieldArea)
            {
                continue;
            }

            Task<(FieldGround, ShoreGrid)> laying = Lay(null, square);
            while (!laying.IsCompleted)
            {
                yield return null;
            }

            if (laying.IsFaulted)
            {
                Debug.LogError($"Scene ground light: the next square could not be laid out ({laying.Exception?.GetBaseException().Message}); the field stays.", this);
                yield break;
            }

            (FieldGround laid, ShoreGrid shores) = laying.Result;
            IEnumerator reading = ReadColoursOf(square);
            while (reading.MoveNext())
            {
                yield return null;
            }

            if (map == null)
            {
                continue;
            }

            // Not waited for: a routine that waits for one that is stopped or fails never wakes. Until it is done the map can't move.
            map.StartCoroutine(map.Move(laid, squareColours, new Vector2Int(ColourSide, ColourSide), UnderWater(shores), shores.At, look,
                GroundLightWindow.OpenEdges(world, square, EdgeFade)));
        }
    }

    /// <summary>The side the colour map is read back at: finer than the field's bounce needs (it spreads over metres).</summary>
    public const int ColourSide = 512;

    // A colour map, readable or not, or a part of one (scale and offset in its 0-1), copied down to side x side through the GPU and
    // read back (sRGB, as a raid's paint colours are).
    private static Color32[] ReadBack(Texture source, int side, Vector2 scale, Vector2 offset, out Vector2Int size)
    {
        RenderTexture target = RenderTexture.GetTemporary(side, side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture before = RenderTexture.active;
        var copy = new Texture2D(side, side, TextureFormat.RGBA32, false, false);
        try
        {
            Graphics.Blit(source, target, scale, offset);
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(0, 0, side, side), 0, 0, false);
            copy.Apply(false);
            size = new Vector2Int(side, side);
            return copy.GetPixels32();
        }
        finally
        {
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            Destroy(copy);
        }
    }

    /// <summary>Samples a side of the grid that several terrains are laid on (0.5 m apart over the prologue's 500 m).</summary>
    public const int AcrossResolution = 1025;

    /// <summary>The terrains the field lies over: the one set, or every terrain in this scene, the largest first. Never an overpass's deck:
    /// the field is the land's, and knows one height a point.</summary>
    public List<Terrain> Terrains()
    {
        var found = new List<Terrain>();
        if (terrain != null && !follows)
        {
            if (terrain.terrainData != null)
            {
                found.Add(terrain);
            }

            return found;
        }

        foreach (Terrain each in Terrain.activeTerrains)
        {
            if (each != null && each.terrainData != null && each.gameObject.scene == gameObject.scene && !OverpassDeck.Is(each))
            {
                found.Add(each);
            }
        }

        // Over a world of tiles the one set (the Haven's own) comes first, else the largest.
        found.Sort((a, b) => (a == terrain) != (b == terrain) ? (a == terrain ? -1 : 1)
            : (b.terrainData.size.x * b.terrainData.size.z).CompareTo(a.terrainData.size.x * a.terrainData.size.z));
        return found;
    }
}
