using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a Valley map's walls and river hold beyond their ground (the user, 2026-12-02, Troll Valley): a waterfall spilling off the first
/// ledge into each alcove's pool (RaidLayoutValley.Features), the small falls below the head bridge (RaidLayoutRiver.FallAt), stones set
/// across every ford so it reads as a way over, and great trolls turned to stone on the first ledges looking down into the valley. Only to
/// look at: none of it has its own colliders (a stone troll stands in one plain capsule), so the navmesh is the ground's. Placed with the
/// bridges, after the water stands. Part of
/// RaidMapGenerator, in its own file.
/// </summary>
public static partial class RaidMapGenerator
{
    public const string ValleyDressingName = "Valley Dressing";

    // A waterfall: the sheet's width, its lip on the ledge and how far it is thrown out; the falls below the head bridge likewise.
    private const float WallFallWidth = 2.6f;
    private const float WallFallLip = 0.8f;
    private const float WallFallThrow = 0.7f;
    // A waterfall's pool lies this far under the alcove's floor in front of it.
    private const float FallPoolBelowFloor = 0.12f;
    private const float HeadFallLip = 0.6f;
    private const float HeadFallThrow = 0.9f;
    // Ford stones: one every this many metres across, set this much aside in turn, this wide, their tops this far above the water.
    private const float FordStoneEvery = 0.95f;
    private const float FordStoneAside = 0.3f;
    private const float FordStoneWidth = 1.05f;
    private const float FordStoneAbove = 0.12f;
    // Stone trolls keep this far from the walls' features (along the valley) and from clearings and sites.
    private const float TrollFromFeatures = 14f;
    private const float TrollFromPlaces = 12f;

    /// <param name="meshes">Takes the pool meshes made here, for the map to free with its ponds'.</param>
    public static void PlaceValleyDressing(RaidMap map, RaidLayoutPlan plan, RaidLayoutRules rules, List<Mesh> meshes)
    {
        RemoveOld(map.transform, ValleyDressingName);
        if (plan.Valley == null)
        {
            return;
        }

        var holder = new GameObject(ValleyDressingName).transform;
        holder.SetParent(map.transform, false);
        var random = new System.Random(RaidLayout.SeedFor(plan.Seed, "Valley Dressing"));
        Terrain terrain = map.Terrain;
        int falls = PlaceWaterfalls(holder, plan, rules, terrain, meshes);
        bool headFall = PlaceHeadFall(holder, plan, rules, terrain);
        int stones = PlaceFordStones(holder, plan, rules, terrain, random);
        int trolls = PlaceStoneTrolls(holder, plan, rules, terrain, random);
        Debug.Log($"Valley dressing: {falls} waterfalls, head falls {(headFall ? "yes" : "no")}, {stones} ford stones, {trolls} stone trolls.");
    }

    private static Vector3 World(Terrain terrain, Vector2 point) => RaidMapSurface.Ground(terrain, terrain.transform.position + new Vector3(point.x, 0f, point.y));

    private static int PlaceWaterfalls(Transform holder, RaidLayoutPlan plan, RaidLayoutRules rules, Terrain terrain, List<Mesh> meshes)
    {
        RaidLayoutValley valley = plan.Valley;
        if (rules.WaterfallMaterial == null)
        {
            return 0;
        }

        int made = 0;
        foreach (RaidValleyFeature feature in valley.Features)
        {
            if (feature.Kind != RaidValleyFeatureKind.Waterfall)
            {
                continue;
            }

            // The water starts on the ledge a lip's length behind the back wall's top and falls out towards the valley's middle.
            Vector2 lipStart = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallBackWall + WallFallLip);
            Vector2 edge = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallBackWall);
            Vector2 outward = (edge - lipStart).normalized;
            // Its pool, sunk in the alcove's floor (RaidLayoutValley.ShapeFeatures): the water a hand under the floor in front of it.
            Vector2 poolAt = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallPoolMiddle);
            Vector2 front = RaidLayoutPlanner.FeaturePoint(valley, feature.Centre, feature.Bank, valley.FallPoolMiddle - RaidLayoutValley.FallPoolRadii.y - 0.6f);
            float poolLevel = World(terrain, front).y - FallPoolBelowFloor;
            Vector3 top = World(terrain, lipStart);
            float height = top.y - poolLevel;
            if (height < 1.5f)
            {
                continue;
            }

            Vector2 axis = (valley.At(feature.Centre + 1f, 0f) - valley.At(feature.Centre - 1f, 0f)).normalized;
            var shape = new RaidLayoutPond { Position = poolAt, Radii = RaidLayoutValley.FallPoolRadii, Turn = Mathf.Atan2(axis.y, axis.x) };
            var water = new GameObject("Waterfall Pool");
            water.transform.SetParent(holder, false);
            water.transform.position = new Vector3(terrain.transform.position.x + poolAt.x, poolLevel, terrain.transform.position.z + poolAt.y);
            // The pond mesh is laid round the pond's own position: put it at the water's middle.
            Mesh mesh = PondMesh(shape);
            meshes.Add(mesh);
            water.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = water.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = rules.PondMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            water.AddComponent<WaterSurface>().IsStill = true;

            var forward = new Vector3(outward.x, 0f, outward.y);
            // The sheet rises from the pool; its lip runs back from the edge (Waterfall's local space).
            MakeWaterfall(holder, rules, new Vector3(top.x, poolLevel, top.z) + forward * WallFallLip, forward, WallFallWidth, height, WallFallLip, WallFallThrow);
            made++;
        }

        return made;
    }

    // Across the river at its drop: the water spills over the step into the pool below it.
    private static bool PlaceHeadFall(Transform holder, RaidLayoutPlan plan, RaidLayoutRules rules, Terrain terrain)
    {
        if (rules.WaterfallMaterial == null || plan.Rivers.Count == 0)
        {
            return false;
        }

        RaidLayoutRiver river = plan.Rivers[0];
        int at = river.FallAt;
        if (at <= 0 || at >= river.Line.Count || river.FallDrop < 0.3f || river.Level.Length != river.Line.Count)
        {
            return false;
        }

        Vector2 above = river.Line[at - 1], below = river.Line[at];
        Vector2 flow = (below - above).normalized;
        Vector2 edge = Vector2.Lerp(above, below, 0.5f);
        float width = (river.HalfWidths[at - 1] + river.HalfWidths[at]) * 0.9f;
        Vector3 origin = terrain.transform.position;
        float pool = origin.y + river.Level[at];
        var forward = new Vector3(flow.x, 0f, flow.y);
        MakeWaterfall(holder, rules, new Vector3(origin.x + edge.x, pool, origin.z + edge.y), forward, width, river.FallDrop, HeadFallLip, HeadFallThrow)
            .name = "Head Falls";
        return true;
    }

    // Stepping stones across each ford, from bank to bank, their tops just above the water.
    private static int PlaceFordStones(Transform holder, RaidLayoutPlan plan, RaidLayoutRules rules, Terrain terrain, System.Random random)
    {
        GameObject[] kinds = rules.Valley.fordStones;
        if (kinds == null || kinds.Length == 0 || plan.Rivers.Count == 0)
        {
            return 0;
        }

        RaidLayoutRiver river = plan.Rivers[0];
        Vector3 origin = terrain.transform.position;
        int made = 0;
        foreach (RaidLayoutCrossing crossing in plan.Crossings)
        {
            if (crossing.Bridge)
            {
                continue;
            }

            river.Nearest(crossing.Position, out int segment, out float share, out _);
            float water = RaidLayoutRavine.At(river.HalfWidths, segment, share);
            float level = origin.y + Mathf.Lerp(river.Level[segment], river.Level[Mathf.Min(segment + 1, river.Level.Length - 1)], share);
            Vector2 across = crossing.Direction.normalized;
            var aside = new Vector2(-across.y, across.x);
            int i = 0;
            for (float s = -water + FordStoneEvery * 0.6f; s <= water - FordStoneEvery * 0.4f; s += FordStoneEvery, i++)
            {
                GameObject kind = kinds[random.Next(kinds.Length)];
                if (kind == null)
                {
                    continue;
                }

                Vector2 at = crossing.Position + across * s + aside * ((i % 2 == 0 ? 1f : -1f) * FordStoneAside + Range(random, -0.1f, 0.1f));
                GameObject stone = Object.Instantiate(kind, holder);
                stone.name = "Ford Stone";
                stone.transform.SetPositionAndRotation(origin + new Vector3(at.x, 0f, at.y), Quaternion.Euler(0f, Range(random, 0f, 360f), 0f));
                StripColliders(stone);
                Bounds bounds = BoundsOf(stone);
                float widest = Mathf.Max(0.05f, Mathf.Max(bounds.size.x, bounds.size.z));
                stone.transform.localScale = Vector3.one * (FordStoneWidth * Range(random, 0.85f, 1.15f) / widest);
                // Its top just above the water, wherever its pivot is.
                bounds = BoundsOf(stone);
                stone.transform.position += Vector3.up * (level + FordStoneAbove - bounds.max.y);
                made++;
            }
        }

        return made;
    }

    // Great trolls turned to stone on the first ledges, looking down into the valley, spread along it on alternating walls.
    private static int PlaceStoneTrolls(Transform holder, RaidLayoutPlan plan, RaidLayoutRules rules, Terrain terrain, System.Random random)
    {
        RaidValleyRule rule = rules.Valley;
        RaidLayoutValley valley = plan.Valley;
        if (rule.skylineTrolls.y <= 0 || rule.skylineTrollPrefabs == null || rule.skylineTrollPrefabs.Length == 0)
        {
            return 0;
        }

        int wanted = random.Next(rule.skylineTrolls.x, Mathf.Max(rule.skylineTrolls.x, rule.skylineTrolls.y) + 1);
        int bank = random.Next(2) == 0 ? 1 : -1;
        float bench = (valley.FirstFaceEnd + valley.FirstLedgeEnd) * 0.5f;
        int made = 0;
        for (int i = 0; i < wanted; i++, bank = -bank)
        {
            float slot = valley.Length * Mathf.Lerp(0.15f, 0.85f, wanted > 1 ? i / (wanted - 1f) : 0.5f);
            for (int tries = 0; tries < 6; tries++)
            {
                float along = slot + Range(random, -10f, 10f);
                Vector2 spot = RaidLayoutPlanner.FeaturePoint(valley, along, bank, bench);
                if (!TrollFits(plan, rules, along, bank, spot))
                {
                    continue;
                }

                GameObject kind = rule.skylineTrollPrefabs[random.Next(rule.skylineTrollPrefabs.Length)];
                if (kind == null)
                {
                    break;
                }

                Vector2 inward = (RaidLayoutPlanner.FeaturePoint(valley, along, bank, 0f) - spot).normalized;
                GameObject troll = Object.Instantiate(kind, holder);
                troll.name = "Stone Troll";
                StripColliders(troll);
                float yaw = Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg + Range(random, -20f, 20f);
                troll.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                Bounds bounds = BoundsOf(troll);
                float height = Range(random, rule.skylineTrollHeight.x, Mathf.Max(rule.skylineTrollHeight.x, rule.skylineTrollHeight.y));
                troll.transform.localScale = Vector3.one * (height / Mathf.Max(0.1f, bounds.size.y));
                // On the lowest ground under it, sunk a little, so no side floats over the ledge's lip.
                bounds = BoundsOf(troll);
                float reach = Mathf.Max(bounds.extents.x, bounds.extents.z) * 0.6f;
                float lowest = World(terrain, spot).y;
                foreach (Vector2 offset in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                {
                    lowest = Mathf.Min(lowest, World(terrain, spot + offset * reach).y);
                }

                Vector3 at = terrain.transform.position + new Vector3(spot.x, 0f, spot.y);
                troll.transform.position = at;
                bounds = BoundsOf(troll);
                troll.transform.position += Vector3.up * (lowest - bounds.min.y - height * 0.04f);
                // The bench can be walked (a ledge route climbs to it): one plain upright body, so nobody walks through a troll and the
                // navmesh goes round it. Its own object, so the troll's scale doesn't bend it.
                bounds = BoundsOf(troll);
                var body = new GameObject("Stone Troll Body").AddComponent<CapsuleCollider>();
                body.transform.SetParent(holder, false);
                body.transform.position = bounds.center;
                body.radius = Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.7f;
                body.height = Mathf.Max(bounds.size.y, body.radius * 2f);
                made++;
                break;
            }
        }

        return made;
    }

    private static bool TrollFits(RaidLayoutPlan plan, RaidLayoutRules rules, float along, int bank, Vector2 spot)
    {
        if (spot.x < rules.EdgeMargin || spot.y < rules.EdgeMargin || spot.x > plan.Size - rules.EdgeMargin || spot.y > plan.Size - rules.EdgeMargin)
        {
            return false;
        }

        foreach (RaidValleyFeature feature in plan.Valley.Features)
        {
            if (feature.Bank == bank && along > feature.From - TrollFromFeatures && along < feature.To + TrollFromFeatures)
            {
                return false;
            }
        }

        foreach (RaidLayoutRoom room in plan.Rooms)
        {
            if (Vector2.Distance(room.Position, spot) < room.Radius + TrollFromPlaces)
            {
                return false;
            }
        }

        foreach (RaidSite site in plan.Sites)
        {
            if (Vector2.Distance(site.Position * plan.Size, spot) < TrollFromPlaces)
            {
                return false;
            }
        }

        return true;
    }

    // At once, not at the frame's end: the navmesh is built from the colliders right after (RaidMap.Generate).
    private static void StripColliders(GameObject thing)
    {
        foreach (Collider collider in thing.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(collider);
        }
    }

    private static Bounds BoundsOf(GameObject thing)
    {
        Renderer[] renderers = thing.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(thing.transform.position, Vector3.one);
        }

        Bounds bounds = renderers[0].bounds;
        foreach (Renderer part in renderers)
        {
            if (!(part is ParticleSystemRenderer))
            {
                bounds.Encapsulate(part.bounds);
            }
        }

        return bounds;
    }
}
