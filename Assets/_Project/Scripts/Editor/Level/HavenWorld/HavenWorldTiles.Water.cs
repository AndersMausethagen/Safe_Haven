using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

/// <summary>
/// The world's water on its tiles: the map's lakes, rivers and streams as World Builder features under "World Water", set up as the
/// Haven's own are, and a bridge at each crossing the map gives one. The features dig, paint and clear their ground when the World
/// Builder builds them with the ways (paths first, so a ford lies over the path that runs through it).
/// </summary>
public static partial class HavenWorldTiles
{
    public const string WaterName = "World Water";
    private const string BridgesName = "World Bridges";
    private const float WaterClearing = 5f; // metres from the water kept free of trees, so it is seen from above

    // The features, not yet built.
    private static string LayWater(HavenWorldMap map, Terrain haven)
    {
        if (map.Lakes.Count == 0 && map.Rivers.Count == 0)
        {
            return "no water planned";
        }

        var root = new GameObject(WaterName).transform;
        root.SetParent(haven.transform.parent, false);
        WorldLook look = WorldLook.ForestLake;
        for (int i = 0; i < map.Lakes.Count; i++)
        {
            HavenWorldMap.Lake lake = map.Lakes[i];
            WorldLand land = map.Land(lake.Land);
            var feature = New<LakeFeature>(root, $"{(lake.Spring ? "Spring" : "Lake")} {i + 1}", map.Seed + 400 + i);
            feature.Configure(land != null && land.stillWater != null ? land.stillWater : WorldAssets.StillWater(true),
                              map.Recipe.riverBed, map.BankOf(lake), Local(look.Palette(lake.Spring ? "Riverbank" : "River Stones")));
            float mean = lake.Shore.Average(point => Vector2.Distance(point, lake.Centre));
            Set(feature, ("depth", lake.Depth), ("shoreSlope", Mathf.Clamp(mean * 0.3f, 1.5f, 9f)), ("bankWidth", lake.Spring ? 2.5f : 5f), ("shorePer10m", lake.Spring ? 4f : 2.5f),
                ("level", lake.Level));
            var data = new SerializedObject(feature);
            data.FindProperty("fixedLevel").boolValue = true;
            data.ApplyModifiedPropertiesWithoutUndo();
            Spline spline = SplineOf(feature);
            int every = Mathf.Max(1, Mathf.CeilToInt(3f / Mathf.Max(0.1f, mean * 2f * Mathf.PI / lake.Shore.Count)));
            for (int k = 0; k < lake.Shore.Count; k += every)
            {
                spline.Add(new BezierKnot(new float3(lake.Shore[k].x, lake.Level, lake.Shore[k].y)), TangentMode.AutoSmooth);
            }

            spline.Closed = true;
        }

        WorldAssets.RiverWater(); // its material fades by the mesh, where a river joins a lake
        for (int r = 0; r < map.Rivers.Count; r++)
        {
            HavenWorldMap.River river = map.Rivers[r];
            var feature = New<RiverFeature>(root, $"{river.Name} {r + 1}", map.Seed + 500 + r);
            feature.Configure(WorldAssets.RiverWater(), map.Recipe.riverBed, map.Recipe.riverBank, Local(look.Palette("River Stones")), Local(look.Palette("Riverbank")));
            bool stream = river.Stream;
            Set(feature, ("depth", river.Depth), ("bankWidth", stream ? 1.6f : 3f), ("bankPaint", stream ? 1.2f : 2f),
                ("stonesPer10m", stream ? 1f : 2f), ("bankScatterPer10m", stream ? 1.5f : 3f));
            List<float> levels = LevelsOnGround(map, river, haven);
            if (river.IntoHaven && map.RemakesHaven)
            {
                RunInto(river, levels, haven.gameObject.scene);
            }

            ShapeRiver(feature, river, levels);
        }

        return $"water: {map.Lakes.Count(lake => !lake.Spring)} lakes, {map.Lakes.Count(lake => lake.Spring)} springs, " +
               $"{map.Rivers.Count(river => !river.Stream)} stretches of river and {map.Rivers.Count(river => river.Stream)} streams " +
               $"({map.Rivers.Sum(river => river.Length) / 1000f:F1} km), {map.Falls.Count} falls";
    }

    // A new upper course ends in the first knot of the Haven's river it runs into, then goes on a little way under that river's own water, so
    // no bed shows between the two.
    private static void RunInto(HavenWorldMap.River river, List<float> levels, Scene scene)
    {
        const float under = 2.5f;
        int last = river.Line.Count - 1;
        foreach (RiverFeature own in Object.FindObjectsByType<RiverFeature>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (own.gameObject.scene != scene || own.transform.parent.name == WaterName || own.Spline == null || own.Spline.Count < 2)
            {
                continue;
            }

            Vector3 first = own.transform.TransformPoint(own.Spline[0].Position);
            if (Vector2.Distance(Flat(first), river.Line[last]) > 3f)
            {
                continue;
            }

            Vector3 on = own.transform.TransformPoint(own.Spline.EvaluatePosition(Mathf.Clamp01(under / Mathf.Max(under, own.Spline.GetLength()))));
            river.Line[last] = Flat(first);
            levels[last] = first.y;
            river.Line.Add(Flat(on));
            levels.Add(Mathf.Min(first.y, on.y) - 0.04f);
            river.Widths.Add(river.Widths[last]);
            river.Depths.Add(river.Depths[last]);
            return;
        }
    }

    /// <summary>A river's line on a feature at some levels, then its width and depth at each knot: in that order, for the World Builder
    /// moves a feature's knot values along with every knot put into its line.</summary>
    internal static void ShapeRiver(RiverFeature feature, HavenWorldMap.River river, IReadOnlyList<float> levels)
    {
        Spline spline = SplineOf(feature);
        for (int k = 0; k < river.Line.Count; k++)
        {
            spline.Add(new BezierKnot(new float3(river.Line[k].x, levels[k], river.Line[k].y)), TangentMode.AutoSmooth);
        }

        float width = river.Widths.Average();
        var data = new SerializedObject(feature);
        data.FindProperty("surface").intValue = (int)RiverFeature.SurfaceMode.SplineHeight;
        data.FindProperty("width").floatValue = width;
        SerializedProperty widths = data.FindProperty("widthAtKnots.values"), depths = data.FindProperty("depthAtKnots.values");
        widths.arraySize = depths.arraySize = river.Line.Count;
        for (int k = 0; k < river.Line.Count; k++)
        {
            widths.GetArrayElementAtIndex(k).floatValue = river.Widths[k] / width;
            depths.GetArrayElementAtIndex(k).floatValue = river.Depths[k];
        }

        data.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// A river's levels on the ground as it is made: the plan's, brought down wherever the ground lies lower (by the Haven's edge, which
    /// the benches ease into, and over the Haven's own ground, which the plan only knows roughly), on either bank. Never uphill, never
    /// under the Haven's lake where it runs into it; the plan's where no terrain lies yet.
    /// </summary>
    internal static List<float> LevelsOnGround(HavenWorldMap map, HavenWorldMap.River river, Terrain haven)
    {
        var levels = new List<float>();
        float water = float.MaxValue;
        for (int k = 0; k < river.Line.Count; k++)
        {
            Vector2 at = river.Line[k];
            bool own = HavenLandTile.Area(haven).Contains(at) && (!map.RemakesHaven || map.KeepWeight(at) > 0f);
            if (!HavenLandTile.TryGround(at, out float ground))
            {
                water = Mathf.Min(water, river.Levels[k]);
                levels.Add(water);
                continue;
            }

            // To the lower bank, or the water stands over the land behind a wall of its own. At most a metre: a cliff alongside drains
            // nothing. Not at a fall, whose lip may lie askew.
            if (!map.Falls.Exists(fall => (fall - at).sqrMagnitude < 100f))
            {
                Vector2 along = (river.Line[Mathf.Min(river.Line.Count - 1, k + 1)] - river.Line[Mathf.Max(0, k - 1)]).normalized;
                Vector2 side = Vector2.Perpendicular(along) * (river.Widths[k] * 0.5f + 3f);
                float middle = ground;
                foreach (Vector2 bank in new[] { at + side, at - side })
                {
                    if (HavenLandTile.TryGround(bank, out float beside))
                    {
                        ground = Mathf.Min(ground, Mathf.Max(beside, middle - 1f));
                    }
                }
            }

            // The benches roll a little: off the Haven's tile only ground that would leave the water standing over it brings it down.
            water = Mathf.Min(water, own ? ground - HavenWorldMap.WaterBelow : Mathf.Min(river.Levels[k], ground - 0.1f));
            levels.Add(river.IntoHaven ? Mathf.Max(water, river.MouthLevel) : water);
        }

        return levels;
    }

    // The bridges, once the ground is built: each deck walked onto flush from the ground at its landings.
    private static string LayBridges(HavenWorldMap map, Terrain haven)
    {
        RaidValleyRule rule = map.BridgeRule;
        List<HavenWorldMap.WaterCrossing> crossings = map.WaterCrossings.Where(crossing => crossing.Kind == HavenWorldMap.CrossingKind.Bridge).ToList();
        if (rule == null || crossings.Count == 0)
        {
            return "no bridges";
        }

        var root = new GameObject(BridgesName).transform;
        root.SetParent(haven.transform.parent, false);
        for (int i = 0; i < crossings.Count; i++)
        {
            HavenWorldMap.WaterCrossing crossing = crossings[i];
            float scale = RaidBridgeFit.Scale(rule, crossing.Width * 0.5f);
            float landing = RaidBridgeFit.Landing(rule, scale), past = landing + (RaidBridgeFit.HalfLength(rule, scale) - landing) * 0.5f;
            float deck = (HavenLandTile.Ground(crossing.At - crossing.Over * past) + HavenLandTile.Ground(crossing.At + crossing.Over * past)) * 0.5f;
            var bridge = (GameObject)PrefabUtility.InstantiatePrefab(rule.bridgePrefab, root);
            bridge.name = $"Bridge {i + 1}";
            bridge.transform.SetPositionAndRotation(new Vector3(crossing.At.x, deck - RaidBridgeFit.LandingAbovePivot(rule, scale), crossing.At.y),
                                                    Quaternion.LookRotation(new Vector3(crossing.Over.x, 0f, crossing.Over.y), Vector3.up));
            bridge.transform.localScale = Vector3.one * scale;
        }

        return $"{crossings.Count} bridges";
    }

    private static T New<T>(Transform parent, string name, int seed) where T : WorldFeature
    {
        var go = new GameObject(name, typeof(SplineContainer));
        go.transform.SetParent(parent, false);
        go.GetComponent<SplineContainer>().Spline.Clear();
        var feature = go.AddComponent<T>();
        var data = new SerializedObject(feature);
        data.FindProperty("seed").intValue = seed;
        data.ApplyModifiedPropertiesWithoutUndo();
        return feature;
    }

    private static Spline SplineOf(Component feature) => feature.GetComponent<SplineContainer>().Spline;

    private static void Set(Object target, params (string name, float value)[] fields)
    {
        var data = new SerializedObject(target);
        foreach ((string name, float value) in fields)
        {
            data.FindProperty(name).floatValue = value;
        }

        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
