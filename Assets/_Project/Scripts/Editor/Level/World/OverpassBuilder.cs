using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds an <see cref="OverpassFeature"/> (Docs/TerrainOverpasses_2026-12-11.md, step 2): its own small terrain tile at deck height
/// over the line (an <see cref="OverpassDeck"/>, the feature's "Deck" child, its TerrainData kept in an Overpasses folder beside the
/// ground's), cut away (holes) everywhere but the deck, the path and its edge painted, the ground's shader and displacement on it; a
/// rock underside under it, rock pieces along both sides and cover along both edges. The ground under it is never reshaped: trees
/// through the deck and grass poking up through it are cleared. The deck's shape is worked out by <see cref="Shape"/> from plain
/// numbers (tested without terrains).
/// </summary>
public sealed class OverpassBuilder : FeatureBuilder
{
    public const string DeckName = "Deck";

    /// <summary>A deck closer than this above the ground is a hole there: the ground shows, and walkers step from one onto the other.</summary>
    public const float MinGap = 0.15f;

    /// <summary>How far the shoulder falls from the path's edge to the deck's edge (metres).</summary>
    public const float EdgeDrop = 0.35f;

    /// <summary>Past the line's ends the deck falls this many metres a metre, into the bank (holes there).</summary>
    public const float EndFall = 2f;

    /// <summary>Grass under a deck closer than this is cleared (it would poke up through it).</summary>
    public const float GrassClearance = 2f;

    /// <summary>A deck within this of the ground near its holes (its ends on the banks, its sides where a bank falls away slowly)
    /// settles into the ground there (<see cref="Settle"/>) instead of standing on it as a step; above it, its edge stands, dressed
    /// with rocks and the underside.</summary>
    public const float SettleGap = 0.3f;

    /// <summary>The settling fades out over this much more gap: rocks stand along the edge only past it, where it never settles.</summary>
    public const float SettleFade = 0.3f;

    // The settling reaches this far in from the holes, and goes this far under the ground.
    private const float SettleWidth = 1f, SettleSink = 0.05f;

    // The tile reaches this far past the deck's edge (the last cells' corners), and its cells are at most this big.
    private const float Margin = 1.5f;
    private const float Cell = 0.5f;
    private const float MinSide = 8f;

    private readonly OverpassFeature overpass;
    private WorldSampler sampler;
    private float startY, endY;

    public OverpassBuilder(OverpassFeature overpass) : base(overpass)
    {
        this.overpass = overpass;
    }

    private float Half => overpass.Width * 0.5f;
    private float Outer => Half + overpass.Shoulder;
    private bool HasLine => Line != null && Line.Count >= 2 && Line.Length >= 1f;

    public override void Prepare(WorldSampler ground)
    {
        base.Prepare(ground);
        sampler = ground;
        if (HasLine)
        {
            startY = ground.Height(SplineLine.Flat(Line.Points[0]));
            endY = ground.Height(SplineLine.Flat(Line.Points[Line.Count - 1]));
        }
    }

    // ------------------------------------------------------------------ the deck's shape (plain numbers)

    /// <summary>Height of the middle of the path a distance along the line: straight from end to end, plus the arch; past the ends it
    /// falls into the bank.</summary>
    public static float DeckY(float along, float length, float startY, float endY, float rise)
    {
        float t = length > 0f ? Mathf.Clamp01(along / length) : 0f;
        float y = Mathf.Lerp(startY, endY, t) + rise * Mathf.Sin(Mathf.PI * t);
        float beyond = along < 0f ? -along : along > length ? along - length : 0f;
        return y - beyond * EndFall;
    }

    /// <summary>The deck's surface a distance across from the middle of the path: flat over the path, falling over the shoulder to
    /// <see cref="EdgeDrop"/> below at the deck's edge, and on down past it (cells there are holes; their corners still need a height).</summary>
    public static float Surface(float middleY, float across, float halfWidth, float shoulder)
    {
        if (across <= halfWidth)
        {
            return middleY;
        }

        if (across <= halfWidth + shoulder && shoulder > 0f)
        {
            float s = (across - halfWidth) / shoulder;
            return middleY - EdgeDrop * s * s * (3f - 2f * s);
        }

        return middleY - EdgeDrop - (across - halfWidth - shoulder);
    }

    /// <summary>Whether the deck stands at a spot: within its edge, and above the ground there by more than <see cref="MinGap"/>.</summary>
    public static bool Solid(float surface, float across, float outer, float ground) => across <= outer && surface - ground > MinGap;

    /// <summary>The tile's heightmap resolution for its longest side: cells of at most half a metre, 33 to 1025.</summary>
    public static int Resolution(float side)
    {
        int cells = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.CeilToInt(side / Cell - 0.001f)));
        return Mathf.Min(cells, 1024) + 1;
    }

    /// <summary>The deck tile as worked out: where it lies, its heights (0-1 of its height), its holes and its paint.</summary>
    public sealed class DeckShape
    {
        public Vector2 Origin, Size;
        public float Bottom, Height;
        public int Resolution;
        public float[,] Heights;  // [z, x], 0-1
        public bool[,] Deck;      // [z, x] per cell, true = deck (not a hole)
        public float[,,] Paint;   // [z, x, layer]
        public int DeckCells;
    }

    /// <summary>
    /// The deck over a line: <paramref name="groundAt"/> gives the ground's height at a point. The path's layer is 0, the edge's 1
    /// (<paramref name="layers"/> = 1 when both are the same).
    /// </summary>
    public static DeckShape Shape(SplineLine line, float halfWidth, float shoulder, float rise, float startY, float endY,
                                  System.Func<Vector2, float> groundAt, int layers)
    {
        float outer = halfWidth + shoulder;
        Rect bounds = line.FlatBounds(outer + Margin);
        float x0 = Mathf.Floor(bounds.xMin / Cell) * Cell, z0 = Mathf.Floor(bounds.yMin / Cell) * Cell;
        var size = new Vector2(Mathf.Max(Mathf.Ceil(bounds.xMax / Cell) * Cell - x0, MinSide), Mathf.Max(Mathf.Ceil(bounds.yMax / Cell) * Cell - z0, MinSide));
        int resolution = Resolution(Mathf.Max(size.x, size.y));
        var origin = new Vector2(x0, z0);
        float bottom = Mathf.Min(startY, endY) - EdgeDrop - Margin - 1f;
        float top = Mathf.Max(startY, endY) + Mathf.Max(rise, 0f) + 0.5f;
        var shape = new DeckShape
        {
            Origin = origin, Size = size, Bottom = bottom, Height = Mathf.Max(top - bottom, 1f), Resolution = resolution,
            Heights = new float[resolution, resolution], Deck = new bool[resolution - 1, resolution - 1],
            Paint = new float[resolution - 1, resolution - 1, Mathf.Max(layers, 1)],
        };

        // Heights at the grid's corners.
        var corners = new TerrainGrid(origin, size, resolution, true);
        LineField field = LineField.Build(line, corners, outer + Margin);
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float y = bottom;
                if (field.Contains(x, z) && !float.IsPositiveInfinity(field.Distance[field.IndexOf(x, z)]))
                {
                    int i = field.IndexOf(x, z);
                    Locate(line, corners.World(x, z), field.Segment[i], field.Fraction[i], field.Distance[i], out float along, out float across);
                    y = Surface(DeckY(along, line.Length, startY, endY, rise), across, halfWidth, shoulder);
                }

                shape.Heights[z, x] = Mathf.Clamp01((y - bottom) / shape.Height);
            }
        }

        // Holes and paint per cell, read at its middle.
        var cells = new TerrainGrid(origin, size, resolution - 1, false);
        field = LineField.Build(line, cells, outer + Margin);
        for (int z = 0; z < resolution - 1; z++)
        {
            for (int x = 0; x < resolution - 1; x++)
            {
                shape.Paint[z, x, 0] = 1f;
                if (!field.Contains(x, z) || float.IsPositiveInfinity(field.Distance[field.IndexOf(x, z)]))
                {
                    continue;
                }

                int i = field.IndexOf(x, z);
                Vector2 at = cells.World(x, z);
                Locate(line, at, field.Segment[i], field.Fraction[i], field.Distance[i], out float along, out float across);
                float surface = Surface(DeckY(along, line.Length, startY, endY, rise), across, halfWidth, shoulder);
                if (Solid(surface, across, outer, groundAt(at)))
                {
                    shape.Deck[z, x] = true;
                    shape.DeckCells++;
                }

                if (layers > 1)
                {
                    // The path's own ground fading into the edge's over a metre at its side.
                    float path = 1f - Mathf.SmoothStep(0f, 1f, across - (halfWidth - 0.5f));
                    shape.Paint[z, x, 0] = path;
                    shape.Paint[z, x, 1] = 1f - path;
                }
            }
        }

        Settle(shape, corners, groundAt);
        return shape;
    }

    /// <summary>
    /// Where the deck lies within <see cref="SettleGap"/> of the ground, the corners near its holes go down to just under the ground,
    /// less and less over <see cref="SettleWidth"/> from them: the deck meets the ground in a smooth line (the ground covers the hole
    /// cells' stepped edge) instead of standing on it as a slab. Corners standing higher, over the valley, keep their height.
    /// </summary>
    private static void Settle(DeckShape shape, TerrainGrid corners, System.Func<Vector2, float> groundAt)
    {
        int n = shape.Resolution;
        float cx = shape.Size.x / (n - 1), cz = shape.Size.y / (n - 1), diagonal = Mathf.Sqrt(cx * cx + cz * cz);
        bool DeckCell(int x, int z) => x >= 0 && z >= 0 && x < n - 1 && z < n - 1 && shape.Deck[z, x];

        // How far each corner is from the nearest corner touching a hole (a chamfer distance in metres, two passes).
        var distance = new float[n, n];
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                bool touchesHole = !DeckCell(x - 1, z - 1) || !DeckCell(x, z - 1) || !DeckCell(x - 1, z) || !DeckCell(x, z);
                distance[z, x] = touchesHole ? 0f : float.PositiveInfinity;
            }
        }

        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                float d = distance[z, x];
                if (x > 0) d = Mathf.Min(d, distance[z, x - 1] + cx);
                if (z > 0) d = Mathf.Min(d, distance[z - 1, x] + cz);
                if (x > 0 && z > 0) d = Mathf.Min(d, distance[z - 1, x - 1] + diagonal);
                if (x < n - 1 && z > 0) d = Mathf.Min(d, distance[z - 1, x + 1] + diagonal);
                distance[z, x] = d;
            }
        }

        for (int z = n - 1; z >= 0; z--)
        {
            for (int x = n - 1; x >= 0; x--)
            {
                float d = distance[z, x];
                if (x < n - 1) d = Mathf.Min(d, distance[z, x + 1] + cx);
                if (z < n - 1) d = Mathf.Min(d, distance[z + 1, x] + cz);
                if (x < n - 1 && z < n - 1) d = Mathf.Min(d, distance[z + 1, x + 1] + diagonal);
                if (x > 0 && z < n - 1) d = Mathf.Min(d, distance[z + 1, x - 1] + diagonal);
                distance[z, x] = d;
            }
        }

        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                bool deckCorner = DeckCell(x - 1, z - 1) || DeckCell(x, z - 1) || DeckCell(x - 1, z) || DeckCell(x, z);
                if (!deckCorner || distance[z, x] >= SettleWidth)
                {
                    continue;
                }

                float y = shape.Bottom + shape.Heights[z, x] * shape.Height;
                float ground = groundAt(corners.World(x, z));
                if (float.IsInfinity(ground) || float.IsNaN(ground))
                {
                    continue;
                }

                float near = 1f - Mathf.SmoothStep(0f, 1f, distance[z, x] / SettleWidth);
                float close = 1f - Mathf.SmoothStep(0f, 1f, (y - ground - SettleGap) / SettleFade);
                float settled = Mathf.Lerp(y, Mathf.Min(y, ground - SettleSink), near * close);
                shape.Heights[z, x] = Mathf.Clamp01((settled - shape.Bottom) / shape.Height);
            }
        }
    }

    /// <summary>Where a point is against the line: how far along it (below 0 before its start, past its length after its end) and how
    /// far to its side (square to it past the ends, where the field's distance is to the end point).</summary>
    public static void Locate(SplineLine line, Vector2 point, int segment, float fraction, float distance, out float along, out float across)
    {
        int last = line.Count - 1;
        along = line.Along[segment] + fraction * (line.Along[Mathf.Min(segment + 1, last)] - line.Along[segment]);
        across = distance;
        if (segment == 0 && fraction <= 0f)
        {
            Beyond(line, 0, point, -1f, ref along, ref across);
        }
        else if (segment + 1 >= last && fraction >= 1f)
        {
            Beyond(line, last, point, 1f, ref along, ref across);
        }
    }

    private static void Beyond(SplineLine line, int end, Vector2 point, float sign, ref float along, ref float across)
    {
        Vector2 at = SplineLine.Flat(line.Points[end]);
        Vector2 direction = line.Directions[end];
        Vector2 offset = point - at;
        float past = Vector2.Dot(offset, direction);
        if (past * sign <= 0f)
        {
            return;
        }

        along = (end == 0 ? 0f : line.Length) + past;
        across = Mathf.Abs(direction.x * offset.y - direction.y * offset.x);
    }

    // ------------------------------------------------------------------ the valley under it

    // The deck's surface and whether it stands, at a point (from the ends' heights as last worked out).
    private bool DeckAt(Vector2 xz, float ground, out float surface)
    {
        float d = Line.Nearest(xz, out int s, out float f);
        Locate(Line, xz, s, f, d, out float along, out float across);
        surface = Surface(DeckY(along, Line.Length, startY, endY, overpass.Rise), across, Half, overpass.Shoulder);
        return Solid(surface, across, Outer, ground);
    }

    public override void ClearDetails(ClearLayer layer)
    {
        if (!HasLine)
        {
            return;
        }

        ForField(layer.Grid, layer.Rect, Outer + 0.5f, (x, y, d, s, f, side) =>
        {
            Vector2 at = layer.Grid.World(x, y);
            float ground = sampler.Height(at);
            Locate(Line, at, s, f, d, out float along, out float across);
            float surface = Surface(DeckY(along, Line.Length, startY, endY, overpass.Rise), across, Half, overpass.Shoulder);
            if (across <= Outer + 0.5f && surface - ground > MinGap && surface - ground < GrassClearance)
            {
                layer.Clear[layer.IndexOf(x, y)] = true;
            }
        });
    }

    /// <summary>Trees through the deck and on its path go (a tree needs far more room under a deck than any valley here gives).</summary>
    public override bool ClearsTree(Vector2 xz) => HasLine && Line.Nearest(xz, out _, out _) < Outer + 1.5f;

    /// <summary>Forests keep away from the deck's edge as from a path's (AreaBuilder).</summary>
    public override float EdgeDistance(Vector2 xz) => HasLine ? Mathf.Max(0f, Line.Nearest(xz, out _, out _) - Outer) : float.PositiveInfinity;

    // ------------------------------------------------------------------ objects: the deck tile, its underside, rocks and cover

    public override void Objects(Transform root, BuildContext context)
    {
        if (!HasLine)
        {
            RemoveDeck();
            return;
        }

        Vector2 start = SplineLine.Flat(Line.Points[0]);
        Terrain ground = WorldGround.TerrainAt(start);
        if (ground == null)
        {
            ground = WorldGround.TerrainAt(SplineLine.Flat(Line.Points[Line.Count / 2]));
        }

        if (ground == null || ground.terrainData == null)
        {
            Debug.LogWarning($"{overpass.name}: no ground under the line, so no deck.", overpass);
            RemoveDeck();
            return;
        }

        // The ends from the finished ground (the build's own heights may have moved a little since Prepare).
        startY = GroundY(start, startY);
        endY = GroundY(SplineLine.Flat(Line.Points[Line.Count - 1]), endY);

        TerrainLayer edge = overpass.EdgeGround != null ? overpass.EdgeGround : DominantLayer(ground, start);
        TerrainLayer path = overpass.PathGround != null ? overpass.PathGround : edge;
        var layers = new List<TerrainLayer>();
        if (path != null) layers.Add(path);
        if (edge != null && edge != path) layers.Add(edge);

        DeckShape shape = Shape(Line, Half, overpass.Shoulder, overpass.Rise, startY, endY, xz => GroundY(xz, float.NegativeInfinity), layers.Count);
        Terrain deck = MakeDeck(ground, shape, layers.ToArray());
        if (deck == null)
        {
            return;
        }

        // The rocks first: the underside's side walls reach as deep as they hang, so their backs are inside it.
        CliffKit kit = overpass.UndersideRocks != null ? overpass.UndersideRocks : WorldAssets.RockFaces();
        float[][] rockDepths = { new float[Rings], new float[Rings] };
        if (kit != null && kit.Pieces.Count > 0)
        {
            StandSideRocks(root, kit, rockDepths);
            rockDepths[0] = SmoothReach(rockDepths[0], ReachSmoothing);
            rockDepths[1] = SmoothReach(rockDepths[1], ReachSmoothing);
        }

        MakeUnderside(root, rockDepths, deck);

        LayCover(root, context, deck);
    }

    private static float GroundY(Vector2 xz, float otherwise) => WorldGround.TryGround(xz, out Vector3 point, out _) ? point.y : otherwise;

    // The deck tile's height at a point as built (holes or not).
    private static float DeckHeight(Terrain deck, Vector2 xz) => deck.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + deck.GetPosition().y;

    // The ground layer most painted at a point of a terrain.
    private static TerrainLayer DominantLayer(Terrain terrain, Vector2 xz)
    {
        TerrainData data = terrain.terrainData;
        TerrainLayer[] layers = data.terrainLayers;
        if (layers.Length == 0)
        {
            return null;
        }

        Vector2 g = TerrainGrid.Alphas(terrain).GridPosition(xz);
        int x = Mathf.Clamp(Mathf.RoundToInt(g.x), 0, data.alphamapWidth - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt(g.y), 0, data.alphamapHeight - 1);
        float[,,] here = data.GetAlphamaps(x, y, 1, 1);
        int best = 0;
        for (int l = 1; l < layers.Length; l++)
        {
            if (here[0, 0, l] > here[0, 0, best]) best = l;
        }

        return layers[best];
    }

    /// <summary>Finds or makes the deck tile (the feature's "Deck" child) and writes the shape into its own TerrainData.</summary>
    private Terrain MakeDeck(Terrain ground, DeckShape shape, TerrainLayer[] layers)
    {
        TerrainData data = DeckData(ground);
        Undo.RegisterCompleteObjectUndo(data, "Build World");
        if (data.heightmapResolution != shape.Resolution)
        {
            data.heightmapResolution = shape.Resolution; // before the size: a new resolution resets it
        }

        if (data.alphamapResolution != shape.Resolution - 1)
        {
            data.alphamapResolution = shape.Resolution - 1;
        }

        if (data.baseMapResolution != Mathf.Clamp(shape.Resolution - 1, 16, 1024))
        {
            data.baseMapResolution = Mathf.Clamp(shape.Resolution - 1, 16, 1024);
        }

        if (data.detailResolution != shape.Resolution - 1)
        {
            data.SetDetailResolution(shape.Resolution - 1, 16); // grass painted on the deck later: half-metre cells
        }

        data.size = new Vector3(shape.Size.x, shape.Height, shape.Size.y);
        if (!data.terrainLayers.SequenceEqual(layers))
        {
            data.terrainLayers = layers;
        }

        data.SetHeights(0, 0, shape.Heights);
        data.SetHoles(0, 0, shape.Deck);
        if (layers.Length > 0)
        {
            data.SetAlphamaps(0, 0, shape.Paint);
        }

        GameObject holder = DeckObject();
        Terrain deck = holder != null ? holder.GetComponent<Terrain>() : null;
        if (deck == null)
        {
            if (holder != null)
            {
                Undo.DestroyObjectImmediate(holder); // a "Deck" that lost its terrain: made afresh
            }

            GameObject made = Terrain.CreateTerrainGameObject(data);
            made.name = DeckName;
            made.transform.SetParent(overpass.transform, false);
            made.AddComponent<OverpassDeck>();
            Undo.RegisterCreatedObjectUndo(made, "Build World");
            deck = made.GetComponent<Terrain>();
        }
        else
        {
            var recorded = new List<Object> { deck, deck.transform };
            if (deck.TryGetComponent(out TerrainCollider existing))
            {
                recorded.Add(existing);
            }

            Undo.RecordObjects(recorded.ToArray(), "Build World");
            if (!deck.TryGetComponent(out OverpassDeck _))
            {
                Undo.AddComponent<OverpassDeck>(deck.gameObject);
            }
        }

        deck.terrainData = data;
        if (deck.TryGetComponent(out TerrainCollider collider))
        {
            collider.terrainData = data;
            if (ground.TryGetComponent(out TerrainCollider groundCollider))
            {
                collider.sharedMaterial = groundCollider.sharedMaterial;
            }
        }

        deck.transform.SetPositionAndRotation(new Vector3(shape.Origin.x, shape.Bottom, shape.Origin.y), Quaternion.identity);
        CopySettings(ground, deck);
        Dress(ground, deck);
        deck.Flush();
        return deck;
    }

    /// <summary>The feature's deck: its child with an OverpassDeck (renamed or not), else the child named "Deck".</summary>
    private GameObject DeckObject()
    {
        foreach (Transform child in overpass.transform)
        {
            if (child.TryGetComponent(out OverpassDeck _))
            {
                return child.gameObject;
            }
        }

        Transform named = overpass.transform.Find(DeckName);
        return named != null ? named.gameObject : null;
    }

    // A line too short to cross anything, or with no ground under it, leaves no deck standing: its holes and collider would stay over a
    // valley no longer crossed (the 12-11 review's 4). Its TerrainData stays on the feature for the next build.
    private void RemoveDeck()
    {
        GameObject holder = DeckObject();
        if (holder != null)
        {
            Undo.DestroyObjectImmediate(holder);
        }
    }

    /// <summary>The deck's own TerrainData: the one kept on the feature, unless another overpass holds it too (a duplicated feature),
    /// else a new one beside the ground's (an asset when the ground's data is one).</summary>
    private TerrainData DeckData(Terrain ground)
    {
        TerrainData data = overpass.Deck;
        bool shared = data != null && Object.FindObjectsByType<OverpassFeature>(FindObjectsInactive.Include)
                                               .Any(other => other != overpass && other.Deck == data);
        if (data != null && !shared)
        {
            return data;
        }

        data = new TerrainData { name = $"{overpass.name} Deck" };
        string groundPath = AssetDatabase.GetAssetPath(ground.terrainData);
        if (!string.IsNullOrEmpty(groundPath))
        {
            string folder = Path.GetDirectoryName(groundPath).Replace('\\', '/') + "/Overpasses";
            Directory.CreateDirectory(folder);
            AssetDatabase.CreateAsset(data, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{data.name}.asset"));
        }

        Undo.RecordObject(overpass, "Build World");
        overpass.Deck = data;
        return data;
    }

    // The ground's look and behaviour on the deck (it is the same ground, a level up).
    private static void CopySettings(Terrain ground, Terrain deck)
    {
        deck.heightmapPixelError = ground.heightmapPixelError;
        deck.basemapDistance = ground.basemapDistance;
        deck.shadowCastingMode = ground.shadowCastingMode;
        deck.reflectionProbeUsage = ground.reflectionProbeUsage;
        deck.renderingLayerMask = ground.renderingLayerMask;
        deck.treeDistance = ground.treeDistance;
        deck.detailObjectDistance = ground.detailObjectDistance;
        deck.detailObjectDensity = ground.detailObjectDensity;
        deck.allowAutoConnect = false; // never one of the ground's neighbours: it lies over them
        deck.groupingID = ground.groupingID + 1000;
        deck.gameObject.layer = ground.gameObject.layer;
        GameObjectUtility.SetStaticEditorFlags(deck.gameObject, GameObjectUtility.GetStaticEditorFlags(ground.gameObject));
    }

    /// <summary>The ground's shader on the deck, with displacement made for the deck's own layers and size (redone only when they
    /// changed: the masks are an asset, rewritten each time), and its surface quality.</summary>
    private static void Dress(Terrain ground, Terrain deck)
    {
        Material groundMaterial = ground.materialTemplate;
        bool world = groundMaterial != null && groundMaterial.shader.name == TerrainDisplacementEditor.ShaderName;
        if (!world || !EditorUtility.IsPersistent(deck.terrainData) || !SystemInfo.supportsTessellationShaders
            || deck.terrainData.terrainLayers.Length == 0)
        {
            // A plain ground (URP's terrain), or a deck kept in memory (built in Play or a test): the ground's own material. A deck
            // saved with its scene keeps a reference that saves (no tessellation in a -nographics run, or no layers yet).
            // That shared reference cannot fade over the player without the ground fading too, so only a deck with a material of its
            // own does (the one made below, or the copy).
            deck.materialTemplate = EditorUtility.IsPersistent(deck.terrainData)
                ? groundMaterial
                : InMemoryDeckMaterial(groundMaterial, deck.materialTemplate);
            return;
        }

        // Its heights come from where the ground's do: the set the ground shares with its world's other tiles, if it does.
        TerrainReliefSet relief = ground.TryGetComponent(out TerrainSurface under) ? under.Relief : null;
        bool moved = (deck.TryGetComponent(out TerrainSurface over) ? over.Relief : null) != relief;
        if (moved || StaleDisplacement(deck))
        {
            if (moved)
            {
                over = over != null ? over : Undo.AddComponent<TerrainSurface>(deck.gameObject);
                Undo.RecordObject(over, "Build World");
                over.Relief = relief;
            }

            if (deck.materialTemplate == null || deck.materialTemplate.shader.name != TerrainDisplacementEditor.ShaderName)
            {
                deck.materialTemplate = groundMaterial; // copied by Apply into the deck's own material the first time
            }

            TerrainDisplacementEditor.Apply(deck);
        }

        if (deck.materialTemplate != groundMaterial)
        {
            MarkSeeThrough(deck.materialTemplate);
        }

        if (ground.TryGetComponent(out TerrainSurface groundSurface) && deck.TryGetComponent(out TerrainSurface surface))
        {
            var serialized = new SerializedObject(surface);
            serialized.FindProperty("quality").enumValueIndex = (int)groundSurface.Quality;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            surface.Apply();
        }
    }

    private const string DeckCopy = " (Deck)";

    /// <summary>A copy of the ground's material for a deck with no TerrainSurface of its own (its data kept in memory: built in Play or a
    /// test), the one it has brought up to date rather than a second made. Nothing binds the layers the ground's one-pass mix
    /// (_WORLD_ALL_LAYERS) reads for such a deck, and with that mix on it drew black (measured 2026-12-11), so the copy is drawn four
    /// layers a pass; and it fades over the player below it, which the ground's own material must not.</summary>
    private static Material InMemoryDeckMaterial(Material ground, Material current)
    {
        if (ground == null)
        {
            return null;
        }

        bool ours = current != null && current != ground && !EditorUtility.IsPersistent(current) && current.name == ground.name + DeckCopy;
        Material copy = ours ? current : new Material(ground)
        {
            name = ground.name + DeckCopy,
            hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild, // unloaded once no deck holds it
        };
        if (ours)
        {
            copy.shader = ground.shader;
            copy.CopyPropertiesFromMaterial(ground);
        }

        copy.DisableKeyword(TerrainSurface.AllLayersKeyword);
        MarkSeeThrough(copy);
        return copy;
    }

    // ------------------------------------------------------------------ fading over the player (step 4)

    /// <summary>The toggle, on the terrain shader and the Mesh Surface alike, for a surface that fades over the player below it, as
    /// roofs do (SeeThrough.hlsl): the deck, its underside and the rocks on it, so the top-down camera never loses someone under a
    /// deck. Only what is over the player's head fades, so a player crossing the deck keeps the walkway behind them.</summary>
    public const string SeeThroughProperty = "_SeeThroughOccluder";

    /// <summary>Its keyword: a variant only the overpass's own materials draw with. The rest of the ground and every other rock keep
    /// a fragment with no discard (at the default 4x MSAA URP has no depth priming, and a discard would cost them early depth).</summary>
    public const string SeeThroughKeyword = "_SEE_THROUGH_OCCLUDER";

    private const string TwinSuffix = " (See-Through)";

    /// <summary>A deck's own material, or the underside's: marked to fade over the player (saved at once when it is an asset). A
    /// shader with no such toggle (URP's own terrain) is left alone.</summary>
    public static void MarkSeeThrough(Material material)
    {
        if (material == null || !material.HasProperty(SeeThroughProperty)
            || (material.GetFloat(SeeThroughProperty) == 1f && material.IsKeywordEnabled(SeeThroughKeyword)))
        {
            return;
        }

        material.SetFloat(SeeThroughProperty, 1f);
        material.EnableKeyword(SeeThroughKeyword);
        if (EditorUtility.IsPersistent(material))
        {
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }
    }

    /// <summary>A Mesh Surface material's twin that fades over the player, for the rocks laid on a deck: a Material Variant of it (every
    /// property follows the original), kept beside the underside's material. A variant holds its keywords as its own, so the original's
    /// are copied over at every build: a keyword switched on the original later (snow, say) reaches the twin at the next build of an
    /// overpass. Any other material is given back as it is (Layered Lit, the side rocks', fades already).</summary>
    public static Material SeeThroughTwin(Material original)
    {
        if (original == null || original.shader == null || original.shader.name != MeshSurface.ShaderName
            || original.IsKeywordEnabled(SeeThroughKeyword) || !EditorUtility.IsPersistent(original))
        {
            return original;
        }

        Material twin = FindTwin(original);
        if (twin == null)
        {
            string folder = TwinFolder();
            twin = new Material(original) { name = original.name + TwinSuffix };
            twin.parent = original;
            AssetDatabase.CreateAsset(twin, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{twin.name}.mat"));
        }

        var keywords = new HashSet<string>(original.shaderKeywords) { SeeThroughKeyword };
        bool changed = !keywords.SetEquals(twin.shaderKeywords) || twin.GetFloat(SeeThroughProperty) != 1f
                       || twin.enableInstancing != original.enableInstancing || twin.renderQueue != original.renderQueue;
        if (changed)
        {
            // The keywords last: a property set on a variant resets its keywords (a new twin lost its own to SetFloat, measured).
            twin.SetFloat(SeeThroughProperty, 1f);
            twin.enableInstancing = original.enableInstancing;
            twin.renderQueue = original.renderQueue;
            twin.shaderKeywords = keywords.ToArray();
            EditorUtility.SetDirty(twin);
            AssetDatabase.SaveAssetIfDirty(twin);
        }

        return twin;
    }

    private static string TwinFolder()
    {
        string parent = Path.GetDirectoryName(TerrainRock.CliffRockPath).Replace('\\', '/');
        const string Name = "Overpass See-Through";
        if (!AssetDatabase.IsValidFolder($"{parent}/{Name}"))
        {
            AssetDatabase.CreateFolder(parent, Name);
        }

        return $"{parent}/{Name}";
    }

    // The twin made before: by its name, else any material in the folder whose parent is the original (renamed, or a name taken twice).
    private static Material FindTwin(Material original)
    {
        string folder = TwinFolder();
        var named = AssetDatabase.LoadAssetAtPath<Material>($"{folder}/{original.name}{TwinSuffix}.mat");
        if (named != null && named.parent == original)
        {
            return named;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (material != null && material.parent == original)
            {
                return material;
            }
        }

        return null;
    }

    // A placed object's Mesh Surface materials swapped for their twins, recorded as an override on the prefab instance (or the
    // prefab's own materials would come back at the next prefab change).
    private static void UseSeeThroughTwins(GameObject instance)
    {
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                Material twin = SeeThroughTwin(materials[i]);
                changed |= twin != materials[i];
                materials[i] = twin;
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
                if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
        }
    }

    // Whether the deck's displacement material no longer fits its data: none yet, another size, other layers or other paint maps.
    private static bool StaleDisplacement(Terrain deck)
    {
        Material material = deck.materialTemplate;
        TerrainData data = deck.terrainData;
        string own = Path.ChangeExtension(AssetDatabase.GetAssetPath(data), null) + " Displacement.mat";
        if (material == null || AssetDatabase.GetAssetPath(material) != own || !deck.TryGetComponent(out TerrainSurface _))
        {
            return true;
        }

        Vector4 size = material.GetVector("_DisplacementTerrainSize");
        if (!Mathf.Approximately(size.x, data.size.x) || !Mathf.Approximately(size.y, data.size.z)
            || Mathf.RoundToInt(material.GetFloat("_DisplacementLayerCount")) != Mathf.Min(16, data.terrainLayers.Length))
        {
            return true;
        }

        Texture2D[] controls = data.alphamapTextures;
        for (int i = 0; i < 4; i++)
        {
            Texture expected = i < controls.Length ? controls[i] : Texture2D.blackTexture;
            if (material.GetTexture("_DisplacementControl" + i) != expected)
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ underside

    /// <summary>The underside's thickness a distance along (thickest at the middle, a third of it at the banks).</summary>
    public static float Depth(float along, float length, float thickness)
    {
        float t = length > 0f ? Mathf.Clamp01(along / length) : 0f;
        return thickness * (0.35f + 0.65f * Mathf.Sin(Mathf.PI * t));
    }

    // Cross-sections each way the rocks' reach is smoothed over (4 = 2 m): the underside's foot runs in a line under them.
    private const int ReachSmoothing = 4;

    // The underside's cross-sections, one every Cell along the line (StandSideRocks measures the rocks at the same places).
    private int Rings => Mathf.Max(2, Mathf.CeilToInt(Line.Length / Cell) + 1);

    private float RingAlong(int ring) => Mathf.Min(ring * Cell, Line.Length);

    // The underside's top along the deck's edges a distance along: just under the edge of the deck tile.
    private float UndersideTop(float along) => DeckY(along, Line.Length, startY, endY, overpass.Rise) - EdgeDrop - 0.05f;

    // Across the underside from the left edge to the right: the share of the deck's half-width at each point. Each side is a wall
    // (top and foot at the same place) as deep as the rocks in front of it hang, then the keel under it, deepest at the middle and
    // always below the walls' feet: the underside is convex, so the backs of the far side's rocks never show from under the deck.
    private static readonly float[] SectionAcross = { 1f, 1f, 0.55f, 0f, -0.55f, -1f, -1f };

    /// <summary>The underside's depth below its top at each point of <see cref="SectionAcross"/>: the side walls reach the rocks'
    /// feet (<paramref name="leftRocks"/>, <paramref name="rightRocks"/>, 0 where none stand), the keel goes deeper.</summary>
    public static void SectionDepths(float depth, float leftRocks, float rightRocks, float[] into)
    {
        float leftWall = Mathf.Max(depth * 0.6f, leftRocks);
        float rightWall = Mathf.Max(depth * 0.6f, rightRocks);
        float leftKeel = Mathf.Max(depth * 0.85f, leftWall + 0.25f);
        float rightKeel = Mathf.Max(depth * 0.85f, rightWall + 0.25f);
        into[0] = 0f;
        into[1] = leftWall;
        into[2] = leftKeel;
        into[3] = Mathf.Max(depth, Mathf.Max(leftKeel, rightKeel) + 0.15f);
        into[4] = rightKeel;
        into[5] = rightWall;
        into[6] = 0f;

        // Each point between the walls at least as deep as the straight line between its neighbours on the upper hull: with one side's
        // rocks hanging much deeper the section bent inwards at the other keel (the 12-11 review's 6). Walls and tops stay as they are.
        int[] hull = new int[5];
        int count = 0;
        for (int k = 1; k <= 5; k++)
        {
            while (count >= 2 && HullTurn(into, hull[count - 2], hull[count - 1], k) >= 0f)
            {
                count--;
            }

            hull[count++] = k;
        }

        for (int h = 0; h + 1 < count; h++)
        {
            int a = hull[h], b = hull[h + 1];
            for (int k = a + 1; k < b; k++)
            {
                float t = (SectionAcross[k] - SectionAcross[a]) / (SectionAcross[b] - SectionAcross[a]);
                into[k] = Mathf.Max(into[k], Mathf.Lerp(into[a], into[b], t));
            }
        }
    }

    // The turn from a to b to c over (across, depth), walking from the left wall to the right: below zero where b lies above the line a-c.
    private static float HullTurn(float[] depths, int a, int b, int c)
    {
        float ax = -SectionAcross[a], bx = -SectionAcross[b], cx = -SectionAcross[c];
        return (bx - ax) * (depths[c] - depths[a]) - (depths[b] - depths[a]) * (cx - ax);
    }

    /// <summary>A rock keel under the deck, from edge to edge, tucked just under the deck's edge and never deeper than a little into
    /// the valley floor. It has a collider: walkers under a low deck meet rock, not the inside of the tile.</summary>
    private void MakeUnderside(Transform root, float[][] rockDepths, Terrain deck)
    {
        Material rock = UndersideMaterial();
        float tile = TerrainRock.CliffRock != null ? Mathf.Max(TerrainRock.CliffRock.tileSize.x, 0.5f) : 4f;
        int rings = Rings;
        int across = SectionAcross.Length;
        int keel = across / 2;
        Vector3 pivot = Line.Points[0];
        var vertices = new List<Vector3>(rings * across);
        var uvs = new List<Vector2>(rings * across);
        var outwards = new List<Vector3>(rings * across);
        var down = new float[across];
        var heights = new float[across];
        var places = new Vector2[across];
        var endDirections = new Vector2[2];
        for (int r = 0; r < rings; r++)
        {
            float along = RingAlong(r);
            int s = SegmentAt(along, out float f);
            Vector2 middle = SplineLine.Flat(Line.PointAt(s, f));
            Vector2 direction = Line.Directions[s];
            if (r == 0) endDirections[0] = -direction;
            if (r == rings - 1) endDirections[1] = direction;
            var left = new Vector2(-direction.y, direction.x);
            float edgeTop = UndersideTop(along);
            SectionDepths(Depth(along, Line.Length, overpass.Thickness), rockDepths[0][r], rockDepths[1][r], down);
            for (int k = 0; k < across; k++)
            {
                places[k] = middle + left * (Outer * SectionAcross[k]);
                heights[k] = edgeTop - down[k];
                if (k > 0 && k < across - 1)
                {
                    heights[k] = Mathf.Max(heights[k], GroundY(places[k], float.NegativeInfinity) - 0.4f); // a little into a valley floor it would reach
                }
            }

            // The tops just under the deck's edge as built (it settles into the ground where it lies close over it), and each point
            // under the one outside it: the section stays convex where the tops came down.
            heights[0] = Mathf.Min(edgeTop, DeckHeight(deck, places[0]) - 0.05f);
            heights[across - 1] = Mathf.Min(edgeTop, DeckHeight(deck, places[across - 1]) - 0.05f);
            for (int k = 1; k <= keel; k++) heights[k] = Mathf.Min(heights[k], heights[k - 1] - 0.05f);
            for (int k = across - 2; k >= keel; k--) heights[k] = Mathf.Min(heights[k], heights[k + 1] - 0.05f);

            float perimeter = 0f;
            Vector3 previous = default;
            for (int k = 0; k < across; k++)
            {
                bool top = k == 0 || k == across - 1;
                Vector2 xz = places[k];
                var point = new Vector3(xz.x, heights[k], xz.y);
                perimeter += k == 0 ? 0f : Vector3.Distance(previous, point);
                previous = point;
                vertices.Add(point - pivot);
                uvs.Add(new Vector2(along / tile, perimeter / tile));
                Vector2 side = left * SectionAcross[k];
                outwards.Add(new Vector3(side.x, top ? -0.2f : -1f, side.y).normalized);
            }
        }

        var triangles = new List<int>((rings - 1) * (across - 1) * 6);
        for (int r = 0; r + 1 < rings; r++)
        {
            for (int k = 0; k + 1 < across; k++)
            {
                int a = r * across + k, b = a + 1, c = a + across, d = c + 1;
                Vector3 outward = outwards[a] + outwards[b];
                AddFacing(vertices, triangles, a, c, b, outward);
                AddFacing(vertices, triangles, b, c, d, outward);
            }
        }

        // Both ends closed (where a bank falls away beside an end the inside showed): a fan from the keel point, on vertices of their
        // own so the flat end does not soften the sides' shading.
        for (int end = 0; end < 2; end++)
        {
            int ring = end == 0 ? 0 : rings - 1;
            Vector2 facing = endDirections[end];
            var outward = new Vector3(facing.x, 0f, facing.y);
            var sideways = new Vector3(-facing.y, 0f, facing.x);
            int start = vertices.Count;
            for (int k = 0; k < across; k++)
            {
                Vector3 vertex = vertices[ring * across + k];
                vertices.Add(vertex);
                uvs.Add(new Vector2(Vector3.Dot(vertex, sideways) / tile, vertex.y / tile));
            }

            for (int k = 0; k + 1 < across; k++)
            {
                if (k != keel && k + 1 != keel)
                {
                    AddFacing(vertices, triangles, start + keel, start + k, start + k + 1, outward);
                }
            }

            AddFacing(vertices, triangles, start + keel, start + across - 1, start, outward); // up to the top edge
        }

        var mesh = new Mesh { name = overpass.name + " Underside", indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        var go = new GameObject("Underside");
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(pivot, Quaternion.identity);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = rock;
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic); // occlusion is the GPU Resident Drawer's (no baked occlusion)
    }

    // A triangle that faces the given way (Unity's front faces turn with the clock seen from their front).
    private static void AddFacing(List<Vector3> vertices, List<int> triangles, int a, int b, int c, Vector3 outward)
    {
        Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
        if (Vector3.Dot(normal, outward) < 0f)
        {
            (b, c) = (c, b);
        }

        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    private const string UndersideMaterialName = "Overpass Underside.mat";

    /// <summary>Cliff Rock (the ground's steepest rock) on the Mesh Surface shader, made once beside the Cliff Rock layer.</summary>
    private static Material UndersideMaterial()
    {
        string path = Path.GetDirectoryName(TerrainRock.CliffRockPath).Replace('\\', '/') + "/" + UndersideMaterialName;
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
        {
            if (material.shader != null && material.shader.name == MeshSurface.ShaderName)
            {
                MarkSeeThrough(material); // one made before step 4
            }

            return material;
        }

        TerrainLayer layer = TerrainRock.CliffRock;
        Shader shader = Shader.Find("Safe Haven/Mesh Surface (Tessellated)");
        if (layer == null || shader == null)
        {
            return AssetDatabase.GetBuiltinExtraResource<Material>("Default-Diffuse.mat");
        }

        material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path), enableInstancing = true };
        MarkSeeThrough(material); // it fades over the player below the deck (not an asset yet: nothing saved)
        material.SetTexture("_BaseMap", layer.diffuseTexture);
        if (layer.normalMapTexture != null)
        {
            material.SetTexture("_BumpMap", layer.normalMapTexture);
            material.SetFloat("_BumpScale", layer.normalScale);
        }

        if (layer.maskMapTexture != null)
        {
            // A terrain layer's mask: metallic (R), occlusion (G), height (B), smoothness (A).
            material.SetTexture("_MetallicGlossMap", layer.maskMapTexture);
            material.SetTexture("_OcclusionMap", layer.maskMapTexture);
            material.SetTexture("_HeightMap", layer.maskMapTexture);
            material.SetVector("_HeightChannel", new Vector4(0f, 0f, 1f, 0f));
        }

        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    // ------------------------------------------------------------------ rocks along the sides

    /// <summary>Rock-face pieces along both sides of the underside, each as tall as the underside is deep there, its finished side
    /// out and its top just at the deck's edge; none where the deck lies on the ground. Writes how far below the underside's top
    /// each side's rocks reach at every cross-section (<paramref name="rockDepths"/>: [0] the left side, [1] the right).</summary>
    private void StandSideRocks(Transform root, CliffKit kit, float[][] rockDepths)
    {
        var shapes = new Dictionary<GameObject, CragWall.Shape>();
        foreach (float side in new[] { 1f, -1f })
        {
            float[] reach = rockDepths[side > 0f ? 0 : 1];
            float along = 0f;
            int guard = 0;
            while (along < Line.Length && guard++ < 2000)
            {
                CliffKit.Piece piece = kit.Pick(Random);
                if (piece == null || piece.prefab == null)
                {
                    return;
                }

                float depth = VisibleDepth(along, side, out float clearance);
                if (clearance < SettleGap + SettleFade || depth < 0.6f)
                {
                    along += 1f; // the deck's edge settles into the ground here (Settle): nothing to cover
                    continue;
                }

                CragWall.Shape shape = CragWall.ShapeOf(piece, shapes);
                float scale = Mathf.Clamp(depth / Mathf.Max(shape.Size.y, 0.1f) * Mathf.Lerp(0.95f, 1.2f, (float)Random.NextDouble()), 0.3f, 4f);
                float width = Mathf.Max(shape.Size.x * scale, 0.5f);
                along = Mathf.Min(along + width * 0.5f, Line.Length);
                int s = SegmentAt(along, out float f);
                Vector2 direction = Line.Directions[s];
                Vector2 outward2 = new Vector2(-direction.y, direction.x) * side;
                Vector2 edge = SplineLine.Flat(Line.PointAt(s, f)) + outward2 * Outer;
                var outward = new Vector3(outward2.x, 0f, outward2.y);
                float edgeTop = DeckY(along, Line.Length, startY, endY, overpass.Rise) - EdgeDrop;

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(piece.prefab, root);
                float yaw = ((float)Random.NextDouble() - 0.5f) * 14f;
                float lean = 3f + (float)Random.NextDouble() * 5f;
                instance.transform.SetPositionAndRotation(new Vector3(edge.x, edgeTop, edge.y),
                    Quaternion.LookRotation(outward) * Quaternion.Euler(-lean, yaw, 0f) * shape.Stand);
                instance.transform.localScale = piece.prefab.transform.localScale * scale;
                CragWall.Extent(instance, shape, outward, shape.Boulder ? 0.82f : 0.7f, out float frontmost, out float top);
                float wantedFront = Vector3.Dot(new Vector3(edge.x, 0f, edge.y), outward) + 0.15f;
                instance.transform.position += outward * (wantedFront - frontmost) + Vector3.up * (edgeTop + 0.05f - top);
                MarkReach(instance, shape, new Vector3(direction.x, 0f, direction.y), along, reach);
                along += width * 0.3f; // to this piece's far end, back by an overlap
            }
        }
    }

    // How far below the underside's top a placed rock reaches (its mesh's own points, not its renderer's bounds: those are padded
    // for displacement), written to every cross-section it spans along the line.
    private void MarkReach(GameObject instance, CragWall.Shape shape, Vector3 direction, float along, float[] reach)
    {
        Vector3[] points = shape.Points;
        if (points == null || points.Length == 0)
        {
            return;
        }

        Matrix4x4 toWorld = instance.transform.localToWorldMatrix;
        Vector3 centre = instance.transform.position;
        float bottom = float.PositiveInfinity, from = float.PositiveInfinity, to = float.NegativeInfinity;
        foreach (Vector3 point in points)
        {
            Vector3 world = toWorld.MultiplyPoint3x4(point);
            bottom = Mathf.Min(bottom, world.y);
            float offset = Vector3.Dot(world - centre, direction);
            from = Mathf.Min(from, offset);
            to = Mathf.Max(to, offset);
        }

        int first = Mathf.Max(0, Mathf.FloorToInt((along + from) / Cell));
        int last = Mathf.Min(reach.Length - 1, Mathf.CeilToInt((along + to) / Cell));
        for (int r = first; r <= last; r++)
        {
            reach[r] = Mathf.Max(reach[r], UndersideTop(RingAlong(r)) - bottom + 0.1f);
        }
    }

    /// <summary>The rocks' reach along one side made smooth, so the underside's foot runs in a line, not in steps: the most within
    /// <paramref name="radius"/> cross-sections each way, then the mean over the same span. Never less than the reach at any point
    /// (every value the mean takes there is at least it), so no rock's foot ever hangs below the wall behind it.</summary>
    public static float[] SmoothReach(float[] reach, int radius)
    {
        int n = reach.Length;
        var most = new float[n];
        for (int i = 0; i < n; i++)
        {
            float m = 0f;
            for (int j = Mathf.Max(0, i - radius); j <= Mathf.Min(n - 1, i + radius); j++)
            {
                m = Mathf.Max(m, reach[j]);
            }

            most[i] = m;
        }

        var smooth = new float[n];
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            int count = 0;
            for (int j = Mathf.Max(0, i - radius); j <= Mathf.Min(n - 1, i + radius); j++)
            {
                sum += most[j];
                count++;
            }

            smooth[i] = sum / count;
        }

        return smooth;
    }

    // How deep the underside shows at one side a distance along: its depth there, or less where the valley floor comes up to it;
    // and how high the deck's edge stands over the ground there (below SettleGap the edge settles into the ground: no rocks).
    private float VisibleDepth(float along, float side, out float clearance)
    {
        int s = SegmentAt(Mathf.Clamp(along, 0f, Line.Length), out float f);
        Vector2 direction = Line.Directions[s];
        Vector2 edge = SplineLine.Flat(Line.PointAt(s, f)) + new Vector2(-direction.y, direction.x) * (side * Outer);
        float edgeTop = DeckY(along, Line.Length, startY, endY, overpass.Rise) - EdgeDrop;
        clearance = edgeTop - GroundY(edge, float.NegativeInfinity);
        return Mathf.Min(Depth(along, Line.Length, overpass.Thickness), clearance + 0.3f);
    }

    // ------------------------------------------------------------------ cover along the edges

    /// <summary>Rocks and plants on the deck's shoulders, over the stepped edge of the holes: set on the deck where it stands, on the
    /// ground where the deck is a hole (the banks).</summary>
    private int LayCover(Transform root, BuildContext context, Terrain deck)
    {
        ScatterPalette palette = overpass.EdgeCover;
        if (palette == null || overpass.EdgeCoverPer10m <= 0f)
        {
            return 0;
        }

        int wanted = Mathf.RoundToInt(Line.Length / 10f * overpass.EdgeCoverPer10m);
        int placed = 0;
        for (int attempt = 0; attempt < wanted * 4 && placed < wanted; attempt++)
        {
            float along = (float)Random.NextDouble() * Line.Length;
            int s = SegmentAt(along, out float f);
            Vector2 direction = Line.Directions[s];
            float side = Random.NextDouble() < 0.5 ? -1f : 1f;
            float across = Mathf.Lerp(Half + 0.3f, Outer + 0.2f, (float)Random.NextDouble());
            Vector2 xz = SplineLine.Flat(Line.PointAt(s, f)) + new Vector2(-direction.y, direction.x) * (side * across);
            ScatterPalette.Entry entry = palette.Pick(Random);
            float clear = entry != null ? Mathf.Max(palette.spacing * 0.5f, WorldScatter.Footprint(entry)) : 0f;
            if (entry == null || !context.Spacing.IsFree(xz, clear))
            {
                continue;
            }

            // Nothing that reaches over the walkway: the Haven's rubble has boulders 6 m across, and three stood on the path of a deck
            // over a pond (2026-12-11).
            if (across - WorldScatter.Footprint(entry) < Half)
            {
                continue;
            }

            // On the deck tile as built (its edges settle into the ground: Settle), never under the ground.
            float ground = GroundY(xz, float.NegativeInfinity);
            bool onDeck = DeckAt(xz, ground, out float surface);
            if (!onDeck && surface - ground > SettleGap + SettleFade)
            {
                continue; // beside the deck over the valley: nothing to lie on up here
            }

            float y = onDeck ? Mathf.Max(ground, DeckHeight(deck, xz)) : ground;
            if (float.IsNegativeInfinity(y))
            {
                continue;
            }

            UseSeeThroughTwins(WorldScatter.Place(entry, new Vector3(xz.x, y, xz.y), Vector3.up, root, Random)); // as the deck it lies on
            context.Spacing.Add(xz, clear);
            placed++;
        }

        return placed;
    }
}
