using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The stone surface a place's biome gives its rocks (<see cref="BiomePreset.stoneSurface"/>): what "From biome" means for a
/// feature's Prop Surface and for World Tools › Place. The biome is that of the Biome Area loops the point lies in; where
/// several overlap, the one painted last (the highest Order) wins, as its ground does. Nowhere in such an area: as made.
/// </summary>
public static class BiomeSurfaces
{
    /// <summary>A Biome Area whose biome gives a stone, sampled once.</summary>
    public readonly struct Area
    {
        public readonly BiomeArea Feature;
        public readonly string Surface;
        public readonly SplineLine Line;
        public readonly Rect Bounds;

        public Area(BiomeArea feature, string surface, SplineLine line, Rect bounds)
        {
            Feature = feature;
            Surface = surface;
            Line = line;
            Bounds = bounds;
        }
    }

    /// <summary>The scene's Biome Areas that give a stone, in painting order (later ones over earlier).</summary>
    public static List<Area> Areas(Scene scene)
    {
        var areas = new List<Area>();
        foreach (WorldFeature feature in WorldBuilder.LiveFeatures())
        {
            if (feature is not BiomeArea area || area.gameObject.scene != scene || area.Biome == null
                || string.IsNullOrEmpty(area.Biome.stoneSurface) || !area.Spline.Closed)
            {
                continue;
            }

            SplineLine line = SplineLine.Sample(area.Container, 2f);
            areas.Add(new Area(area, area.Biome.stoneSurface, line, WorldBuilder.FlatRect(area.WorldBounds())));
        }

        return areas;
    }

    /// <summary>The stone at a point (world space), or <see cref="PropSurfaces.AsMade"/> outside every such area.</summary>
    public static string At(IReadOnlyList<Area> areas, Vector3 position)
    {
        var xz = new Vector2(position.x, position.z);
        for (int i = areas.Count - 1; i >= 0; i--)
        {
            if (areas[i].Bounds.Contains(xz) && areas[i].Line.Inside(xz))
            {
                return areas[i].Surface;
            }
        }

        return PropSurfaces.AsMade;
    }

    private static List<Area> cached;
    private static Scene cachedScene;
    private static double cachedAt = -1;

    /// <summary><see cref="At(IReadOnlyList{Area}, Vector3)"/> with the areas kept for a second (Place asks on every mouse
    /// move).</summary>
    public static string At(Scene scene, Vector3 position)
    {
        double now = EditorApplication.timeSinceStartup;
        if (cached == null || cachedScene != scene || now > cachedAt + 1.0)
        {
            cached = Areas(scene);
            cachedScene = scene;
            cachedAt = now;
        }

        return At(cached, position);
    }

    /// <summary>What a "From biome" feature's fingerprint adds: each stone-giving area over it, its stone and its loop, so
    /// moving such an area, or changing its biome's stone, builds the feature again.</summary>
    public static string FingerprintText(WorldFeature feature)
    {
        // The areas' knots as their own fingerprints read them (sampled points rounded on a boundary could flip after a
        // restart), and only the few stone-giving areas sorted: this runs for each From-biome feature on every check.
        Rect over = WorldBuilder.FlatRect(feature.WorldBounds());
        Scene scene = feature.gameObject.scene;
        IEnumerable<BiomeArea> areas = Object.FindObjectsByType<BiomeArea>(FindObjectsInactive.Exclude)
            .Where(a => a.isActiveAndEnabled && a.gameObject.scene == scene && !EditorUtility.IsPersistent(a)
                        && a.Biome != null && !string.IsNullOrEmpty(a.Biome.stoneSurface)
                        && a.Spline != null && a.Spline.Count >= 2 && a.Spline.Closed
                        && WorldBuilder.FlatRect(a.WorldBounds()).Overlaps(over))
            .OrderBy(a => a.Order).ThenBy(WorldBuilder.PathOf, System.StringComparer.Ordinal);
        var text = new System.Text.StringBuilder();
        foreach (BiomeArea area in areas)
        {
            text.Append("|biome:").Append(area.Biome.stoneSurface).Append(':').Append(area.Order).Append(':')
                .Append(WorldBuilder.SplineText(area.Container)).Append(area.transform.localToWorldMatrix);
        }

        return text.ToString();
    }
}
