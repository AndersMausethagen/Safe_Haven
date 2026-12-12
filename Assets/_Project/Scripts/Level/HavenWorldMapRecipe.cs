using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One land of the Haven's world (Docs/HavenWorldMapPlan_2026-12-11.md, step 2): its colour on the land map, the ring that opens it,
/// the benches it climbs in, its ground and forest, and what is found there. Distances in its places, creatures and resources are
/// metres from the portal, as in the Haven's recipe; 0, 0 means anywhere in the land.
/// </summary>
[Serializable]
public sealed class WorldLand
{
    public string name = "Land";
    [Tooltip("Its colour on the land map: every pixel of this colour belongs to this land.")]
    public Color32 key = new Color32(60, 120, 70, 255);
    [Tooltip("The ring that opens it (HavenRings): 0 home, 1 the near ring, 2 the outer ring, 3 the last.")]
    [Range(0, 3)] public int ring = 1;

    [Header("Benches")]
    [Tooltip("The lowest bench's level, in terrace steps above the portal's ground.")]
    public int firstLevel = 2;
    [Tooltip("How many levels its benches stand on.")]
    [Min(1)] public int levels = 3;
    [Tooltip("Metres across one rise of the land through all its levels: large gives broad stairs of benches, small a patchwork.")]
    [Min(50f)] public float levelScale = 380f;
    [Tooltip("Share of its benches that hold a glade.")]
    [Range(0f, 1f)] public float gladeShare = 0.18f;

    [Header("Ground")]
    [Tooltip("The raids' forest whose trees, undergrowth and rocks grow here.")]
    public RaidMapDefinition woods;
    [Tooltip("How dense the woods grow, 0 to 1.")]
    [Range(0f, 1f)] public float woodsDensity = 0.9f;
    [Tooltip("The paint rules its ground is painted by: their layers count towards each tile's 14.")]
    public List<TerrainPaintRules> paint = new List<TerrainPaintRules>();
    [Tooltip("Other ground layers it needs (rock on the steep, a river's bed): they count too.")]
    public List<TerrainLayer> grounds = new List<TerrainLayer>();
    [Tooltip("The few layers it is painted with where it reaches onto a tile another land holds most of (its floor, its path), so a " +
             "tile where lands meet stays within 14. Empty: all its layers.")]
    public List<TerrainLayer> borderGrounds = new List<TerrainLayer>();
    [Tooltip("How much mist always lies over it, 0 to 1.")]
    [Range(0f, 1f)] public float mist = 0.55f;

    [Header("What is found there")]
    public List<HavenPointOfInterest> places = new List<HavenPointOfInterest>();
    public List<HavenCreatureBand> creatures = new List<HavenCreatureBand>();
    public List<HavenResourceBand> resources = new List<HavenResourceBand>();
    [Tooltip("Small scenes set beside its paths wherever a walk would pass nothing (a fallen giant, a waystone). Empty: none, and the " +
             "planner shows its dull walks.")]
    public List<GameObject> trailScenes = new List<GameObject>();
}

/// <summary>
/// The Haven's whole world as lands (Docs/HavenWorldMapPlan_2026-12-11.md, step 2): a rectangle of terrain tiles, the lands painted on a
/// small picture the planner reads (a pixel per <see cref="metresPerPixel"/>), a section per land, and the keep mask that protects
/// today's Haven. Safe Haven › World › Haven World Map Planner shows the world it plans and measures it. Nothing here runs in the game.
/// </summary>
[CreateAssetMenu(fileName = "Haven World Map", menuName = "Safe Haven/World/Haven World Map")]
public sealed class HavenWorldMapRecipe : ScriptableObject
{
    [Header("The world")]
    [Tooltip("World x and z of the south-west corner of the first tile (the Haven's tile is 0, 0, centred on the portal).")]
    public Vector2 origin = new Vector2(-500f, -500f);
    [Tooltip("Tiles east and north.")]
    public Vector2Int tiles = new Vector2Int(3, 2);
    [Min(100f)] public float tileSize = 1000f;
    [Tooltip("The lands, north up: each pixel is the Key colour of one land (Safe Haven › World › Haven World Map Planner paints it).")]
    public Texture2D landMap;
    [Tooltip("Metres a pixel of the land map covers, from the world's south-west corner (the planner warns when the picture's size does " +
             "not fit the world's).")]
    [Min(1f)] public float metresPerPixel = 10f;
    public int seed = 1212;

    [Header("The Haven (kept)")]
    [Tooltip("The Haven's own recipe: inside the keep mask the world is the Haven's plan.")]
    public HavenWorldRecipe haven;
    [Tooltip("The Haven's terrain: its painted layers count on its tile.")]
    public TerrainData havenTerrain;
    [Tooltip("Metres round the portal kept as the Haven is: the yard, shelves, knolls, stream, pond and buildings.")]
    [Min(0f)] public float keepRadius = 250f;
    [Tooltip("The Haven's lake, its shore and islands are kept too: it is the world's low point, where the water runs.")]
    public bool keepLake = true;
    [Tooltip("Metres over which the kept ground blends into the new.")]
    [Min(1f)] public float keepBlend = 50f;
    [Tooltip("Metres kept round each of the Keep Points.")]
    [Min(0f)] public float keepStamp = 20f;
    [Tooltip("Story and quest objects beyond the keep radius, world x and z: the ground round each is kept (the planner's Take From " +
             "The Haven Scene fills this from 05 Gameplay and 06 Story & Events).")]
    public List<Vector2> keepPoints = new List<Vector2>();

    [Header("Benches")]
    [Tooltip("Metres from one bench up to the next (the Haven's terrace step).")]
    [Min(1f)] public float step = 7f;
    [Tooltip("Metres between the middles of neighbouring benches: they come out about 60-150 m across.")]
    [Min(20f)] public float cellSpacing = 105f;
    [Range(0f, 0.45f)] public float cellJitter = 0.38f;
    [Tooltip("Metres across a cliff between two benches, from its foot to its lip.")]
    [Min(0.5f)] public float riserWidth = 3.5f;
    [Tooltip("Metres across the slope where a cliff crumbles into a way up, about the middle of a shared edge.")]
    [Min(4f)] public float scrambleWidth = 22f;
    [Tooltip("Metres of a shared edge, about its middle, that are scramble.")]
    [Min(2f)] public float scrambleLength = 16f;
    [Tooltip("Metres a cliff line wanders off the straight edge between two benches.")]
    [Min(0f)] public float edgeWander = 10f;
    [Min(10f)] public float edgeWanderScale = 110f;
    [Tooltip("Metres the benches roll up and down.")]
    [Min(0f)] public float benchRoll = 0.3f;

    [Header("Borders")]
    [Tooltip("Ways up the cliff between two lands, least and most: the roads' crossings first, the rest spread along the border.")]
    public Vector2Int crossings = new Vector2Int(2, 3);
    [Tooltip("Metres apart two crossings of the same border stand, at least.")]
    [Min(20f)] public float crossingSpacing = 150f;

    [Header("Edge")]
    [Tooltip("How far inside the world's edge the forest wall runs, in metres: past it is the deep forest nobody walks.")]
    [Min(10f)] public float wallInset = 70f;
    [Tooltip("The same on the Haven's tile, where today's rim already closes the world (its rim's width keeps the playable ground as it is).")]
    [Min(10f)] public float havenWallInset = 45f;
    [Tooltip("How far the wall line wanders about its inset, either way, in metres.")]
    [Min(0f)] public float wallWander = 15f;

    [Header("Ways")]
    [Min(1f)] public float roadWidth = 3f;
    [Min(1f)] public float trailWidth = 1.7f;
    [Tooltip("A glade's radius, least and most, in metres.")]
    public Vector2 gladeRadius = new Vector2(16f, 30f);
    [Tooltip("Chance a glade gets a second trail, to the nearest glade or path.")]
    [Range(0f, 1f)] public float gladeLinks = 0.55f;
    [Tooltip("How far a walk goes with nothing on it before a scene is set beside the path, least and most, in metres.")]
    public Vector2 trailSceneSpacing = new Vector2(45f, 70f);
    [Tooltip("The longest walk along a path with nothing to come across, in metres: the planner marks any longer one in red.")]
    [Min(20f)] public float longestDullWalk = 90f;

    [Header("Ground on every tile")]
    [Tooltip("Layers every tile holds whatever its lands (Cliff Rock on the cliffs).")]
    public List<TerrainLayer> everyTile = new List<TerrainLayer>();
    [Tooltip("The ways' ground (roads, spurs and trails): counted on each tile a way of the world's own crosses.")]
    public TerrainLayer roadGround;

    [Header("Lands")]
    public List<WorldLand> lands = new List<WorldLand>();

    /// <summary>The world's rectangle, world x and z.</summary>
    public Rect Bounds => new Rect(origin, new Vector2(tiles.x, tiles.y) * tileSize);
}
