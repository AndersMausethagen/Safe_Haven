using UnityEngine;

/// <summary>
/// One land tile beside the Haven's (Docs/HavenWorldMapPlan_2026-12-11.md, step 1.2): where it lies on the world's grid, its look,
/// its benches (V Rising's cells: flat rooms 60-150 m across on a few levels, a cliff line between two of them, a scramble up each
/// shared edge) and its forest. Made into a terrain by Safe Haven › World › Haven Prototype › Make Land Tile, in the prototype scene.
/// </summary>
[CreateAssetMenu(fileName = "Land Tile", menuName = "Safe Haven/World/Land Tile Recipe")]
public sealed class LandTileRecipe : ScriptableObject
{
    [Header("Where")]
    [Tooltip("The tile on the world's grid, counted from the Haven's tile (0, 0): (1, 0) lies east of it, (0, 1) north.")]
    public Vector2Int tile = new Vector2Int(1, 0);
    [Tooltip("The World Look it wears (its paint rules, grounds, terrain material and rock): \"Mossy Forest\" or \"Forest Lake\".")]
    public string look = "Mossy Forest";
    public int seed = 1211;

    [Header("Benches")]
    [Tooltip("Metres above the portal's ground of the lowest bench.")]
    public float baseLevel = 13.8f;
    [Tooltip("How many levels the benches stand on.")]
    [Min(1)] public int levels = 3;
    [Tooltip("Metres from one bench up to the next (the Haven's terrace step).")]
    [Min(1f)] public float step = 7f;
    [Tooltip("Metres between the middles of neighbouring benches: they come out about 60-150 m across.")]
    [Min(20f)] public float cellSpacing = 105f;
    [Tooltip("How far a bench's middle strays from a regular grid, as a share of the spacing.")]
    [Range(0f, 0.45f)] public float cellJitter = 0.38f;
    [Tooltip("Metres across one rise of the land through all its levels: large gives broad stairs of benches, small a patchwork.")]
    [Min(50f)] public float levelScale = 380f;
    [Tooltip("Metres across a cliff between two benches, from its foot to its lip: a line seen from above.")]
    [Min(0.5f)] public float riserWidth = 3.5f;
    [Tooltip("Where two benches meet, the cliff crumbles into a slope this many metres across around the middle of their shared edge, " +
             "so no bench is cut off.")]
    [Min(4f)] public float scrambleWidth = 22f;
    [Tooltip("Metres of a shared edge, about its middle, that are scramble.")]
    [Min(2f)] public float scrambleLength = 16f;
    [Tooltip("Metres a cliff line wanders off the straight edge between two benches, so from above they read as worn rock, not cut polygons.")]
    [Min(0f)] public float edgeWander = 10f;
    [Tooltip("Metres between one bend of a wandering cliff line and the next.")]
    [Min(10f)] public float edgeWanderScale = 110f;
    [Tooltip("Metres the benches roll up and down, so they never look like glass.")]
    [Min(0f)] public float benchRoll = 0.3f;
    [Tooltip("Metres from the edge shared with the Haven's tile over which the land eases into the Haven's heights: no step at the seam.")]
    [Min(1f)] public float seamBlend = 80f;

    [Header("Road")]
    [Tooltip("Where the land's road begins, in world metres (x, z): the end of a Haven path near the seam. The same as Road To for no road.")]
    public Vector2 roadFrom = new Vector2(427f, -221f);
    [Tooltip("Where it ends, in world metres (x, z): at the tile's far edge, for the next tile's road to meet.")]
    public Vector2 roadTo = new Vector2(1490f, -200f);
    [Tooltip("Metres across the road's tread (the Haven's roads are 3).")]
    [Min(1f)] public float roadWidth = 3f;
    [Tooltip("Metres either side of the tread kept free of trees: a crown spreads 4-6 m, so from above the road shows through the woods.")]
    [Min(0f)] public float roadClearing = 6f;

    [Header("Overpass")]
    [Tooltip("Where a ravine crosses the road under an overpass (a bridge deck), as a share of the road's length on this tile; " +
             "the straightest, flattest place near it is taken. 0: no ravine.")]
    [Range(0f, 0.9f)] public float overpassAt = 0.45f;
    [Tooltip("How deep the ravine under the overpass is, in metres.")]
    [Min(2f)] public float ravineDepth = 9f;
    [Tooltip("Metres across the ravine's floor.")]
    [Min(1f)] public float ravineFloor = 4f;
    [Tooltip("How far the ravine runs either side of the road, in metres.")]
    [Min(15f)] public float ravineReach = 70f;

    [Header("Forest Wall")]
    [Tooltip("Where a stretch of the forest wall starts along the tile's south edge, in world metres (x).")]
    public float wallFrom = 650f;
    [Tooltip("How long the stretch is, in metres (0: no wall).")]
    [Min(0f)] public float wallLength = 300f;
    [Tooltip("How far inside the tile's edge the wall line runs, in metres: the deep forest lies between it and the edge.")]
    [Min(10f)] public float wallInset = 70f;
    [Tooltip("How far the wall line wanders about its inset, either way, in metres.")]
    [Min(0f)] public float wallWander = 15f;
    [Tooltip("Metres of thicket (trunks, stumps, shrubs) on the playable side of the wall line.")]
    [Min(2f)] public float thicketDepth = 10f;
    [Tooltip("Metres of fringe (young cedars, shrubs) past the thicket, lobed from about half to one and a half times this.")]
    [Min(0f)] public float fringeDepth = 18f;
    [Tooltip("Metres between the deep forest's trees (3.2: about one tree per 10 m²).")]
    [Min(1.5f)] public float deepSpacing = 3.2f;
    [Tooltip("How far the skirt of forest reaches past the tile's edge, for the horizon (0: none).")]
    [Min(0f)] public float skirtDepth = 200f;

    [Header("Forest")]
    [Tooltip("The raids' forest whose trees, undergrowth and rocks are painted as terrain trees.")]
    public RaidMapDefinition woods;
    [Tooltip("How dense the woods grow, 0 to 1.")]
    [Range(0f, 1f)] public float woodsDensity = 0.9f;
    [Tooltip("Share of the benches that are glades, open of trees.")]
    [Range(0f, 1f)] public float gladeShare = 0.15f;
    [Tooltip("No tree this many metres from a cliff, above or below it: from above its line shows through the woods.")]
    [Min(0f)] public float cliffClearing = 4.5f;
}
