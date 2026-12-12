using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Where in a land a way's source is looked for.</summary>
public enum WorldSourceSpot
{
    /// <summary>On the verge of a trunk road, seen from it.</summary>
    ByTheRoad,
    /// <summary>On the bank at a ford the road comes by.</summary>
    AtAFord,
    /// <summary>By a lake or a river.</summary>
    ByTheWater,
    /// <summary>In the woods off the road, with a path of its own.</summary>
    OffTheRoad,
}

/// <summary>
/// A way's known source in a land (the progression plan of 2026-12-12, Docs/WorldProgressionDesign_2026-12-12.md): the one place a raid's
/// tier is found for certain, without a fight, a wait or luck. It stands in the world as a LandFind that renews.
/// </summary>
[Serializable]
public sealed class WorldTraceSource
{
    [Tooltip("What it is called at the prompt: \"Moss by the first cedar\".")]
    public string name = "Source";
    [Tooltip("The plain Trace it gives (a raid and a tier, no tale).")]
    public ItemDefinition trace;
    public WorldSourceSpot spot;
    [Tooltip("Metres along the land's roads from where they come into it, least and most. 0, 0: anywhere in the land.")]
    public Vector2 into;
    [Tooltip("Metres off the road (off the water, for By The Water), least and most.")]
    public Vector2 away = new Vector2(6f, 10f);
    public string verb = "Take";
    [Tooltip("What the player says on taking it, or empty.")]
    [TextArea] public string takenLine;
    [Tooltip("What stands there: a thing that is told from its surroundings at a distance.")]
    public GameObject look;
}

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
    [Tooltip("A part of the Haven's own tile, past the kept ground (one of today's regions, by its name): its benches follow the ground " +
             "that lies there today, no cliff parts it from the other parts, and its boundary stone stands where the region's does.")]
    public bool ofTheHaven;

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

    [Header("Still water")]
    [Tooltip("Small lakes of its own (a tarn, a bog mere), each on one bench; a stream runs from each to the nearest water when one is " +
             "near enough and lies no higher. The large lakes lie on the world's rivers (Rivers).")]
    [Min(0)] public int meres;
    [Tooltip("A mere's radius, least and most, in metres (no larger than its bench has room for).")]
    public Vector2 mereRadius = new Vector2(14f, 24f);
    [Min(0.5f)] public float mereDepth = 1.8f;
    [Tooltip("Springs on its higher benches: a pool where the water rises and a stream down to the nearest water.")]
    [Min(0)] public int springs;
    [Tooltip("Its lakes' water. Empty: the Haven's.")]
    public Material stillWater;
    [Tooltip("The ground of its lakes' shores. Empty: the rivers' banks'.")]
    public TerrainLayer lakeBank;

    [Header("What is found there")]
    public List<HavenPointOfInterest> places = new List<HavenPointOfInterest>();
    public List<HavenCreatureBand> creatures = new List<HavenCreatureBand>();
    public List<HavenResourceBand> resources = new List<HavenResourceBand>();
    [Tooltip("Small scenes set beside its paths wherever a walk would pass nothing (a fallen giant, a waystone). Empty: none, and the " +
             "planner shows its dull walks.")]
    public List<GameObject> trailScenes = new List<GameObject>();
    [Tooltip("Rocks strewn on its ground (the Haven recipe's Mountain Rocks), in a part of the Haven.")]
    [Min(0)] public int rocks;

    [Header("The ways into the Mist, and the roads' forks")]
    [Tooltip("The known sources of the raids' Traces that lie in this land.")]
    public List<WorldTraceSource> sources = new List<WorldTraceSource>();
    [Tooltip("Roads that run on from its stone to the parts of it farthest from any road, each ending at one of its At Road End places: a " +
             "wide land is travelled by road, not only reached by one.")]
    [Min(0)] public int roadsOn;
    [Tooltip("What marks a fork of its roads (a signpost, a waystone). Empty: forks are not marked.")]
    public List<GameObject> forkMarks = new List<GameObject>();
    [Tooltip("What stands by the road a little before a fork, on the side the branch leaves. Empty: nothing tells of it.")]
    public List<GameObject> foreSigns = new List<GameObject>();
}

/// <summary>A point a world river runs by, or a lake it runs through there.</summary>
[Serializable]
public sealed class WorldRiverStop
{
    [Tooltip("World x and z; the river takes the nearest bench water can lie on.")]
    public Vector2 at;
    [Tooltip("A lake there, about this many metres from its middle to its shore (it fits itself to the benches round it). 0: the river " +
             "only runs by.")]
    [Min(0f)] public float lakeRadius;
    [Min(0.5f)] public float lakeDepth = 3f;
}

/// <summary>
/// A river of the world: the stops it runs by from where it rises, through their lakes, down the benches between them. The benches it
/// runs over are brought down where they must be, so it never climbs, lies in a valley and falls where it leaves a bench.
/// </summary>
[Serializable]
public sealed class WorldRiver
{
    public string name = "River";
    [Tooltip("Metres of water across where it rises and where it ends.")]
    public Vector2 width = new Vector2(4.5f, 8f);
    [Tooltip("Metres deep: past 0.7 it is waded only at its fords and crossed on its bridges.")]
    [Min(0.1f)] public float depth = 1.3f;
    public List<WorldRiverStop> stops = new List<WorldRiverStop>();
    [Tooltip("It runs on from its last stop into the Haven's lake, over the Haven tile's nearest open side. Off: it ends at its last stop.")]
    public bool intoHavenLake;
    [Tooltip("It is the upper course of one of the Haven's own rivers, cut where the kept ground ends: 1 is the first river of the Haven's " +
             "plan, 2 the second, streams after them. It takes that river's width and depth. 0: none.")]
    [Min(0)] public int havenRiver;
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
    [Tooltip("The atlas of today's Haven: its places beyond the kept ground are stood again near where they were, with their ids, names and " +
             "regions, and the regions' stones near theirs.")]
    public WorldAtlas atlas;
    [Tooltip("The Haven's lake and meres, their shores and islands are kept too: the lake is the world's low point, where the water runs.")]
    public bool keepLake = true;
    [Tooltip("The Haven's bog is kept whole, with its pools.")]
    public bool keepBog = true;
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
    [Tooltip("Metres of thicket (trunks, stumps, shrubs) on the playable side of the wall line; the player is stopped at its trunks.")]
    [Min(2f)] public float thicketDepth = 10f;
    [Tooltip("Metres of fringe (young trees, shrubs) past the thicket, lobed from about half to one and a half times this.")]
    [Min(0f)] public float fringeDepth = 18f;
    [Tooltip("Metres between the deep forest's trees (3.2: about one tree per 10 m²).")]
    [Min(1.5f)] public float deepSpacing = 3.2f;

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

    [Tooltip("How far before a fork the sign that tells of it stands, in metres, least and most.")]
    public Vector2 foreSignDistance = new Vector2(25f, 35f);
    [Tooltip("How far along the road a high place's second way comes back to it, least and most, in metres: the high way beside the low. " +
             "0, 0: high places have one way only.")]
    public Vector2 highWay = new Vector2(80f, 180f);
    [Tooltip("The fewest ways at a boundary stone, the road that comes to it counted: a lit stone is worth going to only when it leads on.")]
    [Min(1)] public int waysAtStone = 3;
    [Tooltip("What stands at a boundary stone on the world's tiles until the territory's own stones move there (step 5).")]
    public GameObject stoneLook;

    [Header("The ways into the Mist")]
    [Tooltip("What the world's Raid Trace Rules say: each raid that asks for a Trace, where its Traces are found, and the ways the portal " +
             "remembers for a while.")]
    public List<RaidTraceRules.Entry> raidWays = new List<RaidTraceRules.Entry>();
    [Tooltip("The ways answer in the ward's place (RaidTraceRules): only when every tier of every raid above has a source.")]
    public bool waysReplaceTheWard;

    [Header("Water")]
    public List<WorldRiver> rivers = new List<WorldRiver>();
    [Tooltip("A stream's width, least and most, in metres (from the lands' meres and springs).")]
    public Vector2 streamWidth = new Vector2(1.8f, 2.6f);
    [Tooltip("The longest stream, in metres over the benches: a mere farther from other water keeps its own.")]
    [Min(50f)] public float longestStream = 700f;
    [Tooltip("Metres of river with no crossing before a ford is laid, beside those where the ways cross.")]
    [Min(40f)] public float fordSpacing = 160f;
    [Tooltip("Where a trunk road crosses a river it goes over the bridge of these rules' valley (Troll Valley's). Empty: fords only.")]
    public RaidLayoutRules bridgeRules;
    [Tooltip("The beds' and the banks' ground: counted on each tile water lies on.")]
    public TerrainLayer riverBed;
    public TerrainLayer riverBank;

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
