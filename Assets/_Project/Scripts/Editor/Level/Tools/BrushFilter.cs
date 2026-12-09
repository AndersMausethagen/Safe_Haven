using UnityEditor;
using UnityEngine;

/// <summary>
/// Where the Scatter Brush paints and the World: Select brush selects (after Unreal's Foliage type filters): only on
/// slopes in a range, between two heights, off the water or only near it, and only on a ground layer. Off by default; one
/// set of filters shared by both brushes, kept per user (EditorPrefs), set in the World tool panel.
/// </summary>
public static class BrushFilter
{
    public enum Water { Anywhere, OffWater, NearWater }

    private const string Prefix = "SafeHaven.BrushFilter.";

    // Accepts runs for every candidate point of a dab: the settings are kept in memory, EditorPrefs (the registry on
    // Windows) read once and written on change.
    private static readonly System.Collections.Generic.Dictionary<string, float> cache = new System.Collections.Generic.Dictionary<string, float>();

    private static float Read(string key, float fallback)
    {
        if (!cache.TryGetValue(key, out float value))
        {
            cache[key] = value = EditorPrefs.GetFloat(Prefix + key, fallback);
        }

        return value;
    }

    private static void Write(string key, float value)
    {
        if (!cache.TryGetValue(key, out float known) || !Mathf.Approximately(known, value))
        {
            cache[key] = value;
            EditorPrefs.SetFloat(Prefix + key, value);
        }
    }

    public static bool On
    {
        get => Read("On", 0f) > 0.5f;
        set => Write("On", value ? 1f : 0f);
    }

    /// <summary>Steepness in degrees the brush keeps to (0 flat, 90 a wall).</summary>
    public static Vector2 Slope
    {
        get => new Vector2(Read("SlopeMin", 0f), Read("SlopeMax", 90f));
        set
        {
            Write("SlopeMin", Mathf.Clamp(Mathf.Min(value.x, value.y), 0f, 90f));
            Write("SlopeMax", Mathf.Clamp(Mathf.Max(value.x, value.y), 0f, 90f));
        }
    }

    public static bool UseHeight
    {
        get => Read("UseHeight", 0f) > 0.5f;
        set => Write("UseHeight", value ? 1f : 0f);
    }

    /// <summary>World heights (metres) the brush keeps between, when Use Height is on.</summary>
    public static Vector2 Height
    {
        get => new Vector2(Read("HeightMin", 0f), Read("HeightMax", 100f));
        set
        {
            Write("HeightMin", Mathf.Min(value.x, value.y));
            Write("HeightMax", Mathf.Max(value.x, value.y));
        }
    }

    public static Water WaterRule
    {
        get => (Water)Mathf.RoundToInt(Read("WaterRule", 0f));
        set => Write("WaterRule", (int)value);
    }

    /// <summary>Metres from the water's edge that still count as near it.</summary>
    public static float NearWaterReach
    {
        get => Read("NearWater", 6f);
        set => Write("NearWater", Mathf.Max(0.5f, value));
    }

    /// <summary>Only where this ground layer is painted (at least half), when set. Not kept between sessions.</summary>
    public static TerrainLayer Layer;

    /// <summary>Changes whenever a setting does (the scatter brush's preview is worked out again then).</summary>
    public static int Signature
    {
        get
        {
            unchecked
            {
                int key = On ? 1 : 0;
                key = key * 31 + Slope.GetHashCode();
                key = key * 31 + (UseHeight ? Height.GetHashCode() : 0);
                key = key * 31 + (int)WaterRule;
                key = key * 31 + NearWaterReach.GetHashCode();
                return key * 31 + (Layer != null ? Layer.GetHashCode() : 0);
            }
        }
    }

    /// <summary>True when the brush may act at this point (always while the filters are off).</summary>
    public static bool Accepts(Vector3 world) => !On || Passes(world, Slope, UseHeight ? Height : (Vector2?)null, WaterRule, NearWaterReach, Layer);

    /// <summary>True when a palette's own ground rules let its objects stand at this point (always when they are off).</summary>
    public static bool Accepts(ScatterPalette palette, Vector3 world)
    {
        ScatterPalette.GroundRules rules = palette != null ? palette.rules : null;
        return rules == null || !rules.on ||
               Passes(world, rules.slope, rules.useHeight ? rules.height : (Vector2?)null, (Water)(int)rules.water, rules.nearWater, rules.layer);
    }

    /// <summary>The filter test itself (the settings passed in; also used by tests).</summary>
    public static bool Passes(Vector3 world, Vector2 slope, Vector2? height, Water water, float reach, TerrainLayer layer)
    {
        if (height.HasValue && (world.y < height.Value.x || world.y > height.Value.y))
        {
            return false;
        }

        Terrain terrain = WorldGround.TerrainAt(new Vector2(world.x, world.z));
        if (terrain != null)
        {
            TerrainData data = terrain.terrainData;
            Vector3 local = world - terrain.transform.position;
            float u = Mathf.Clamp01(local.x / data.size.x), v = Mathf.Clamp01(local.z / data.size.z);
            float steep = data.GetSteepness(u, v);
            if (steep < slope.x || steep > slope.y)
            {
                return false;
            }

            if (layer != null && LayerWeight(data, layer, u, v) < 0.5f)
            {
                return false;
            }
        }
        else if (layer != null || slope.x > 0f)
        {
            return false; // no terrain to read the layer or slope from
        }

        switch (water)
        {
            case Water.OffWater:
                return !NearWater(world, 0f);
            case Water.NearWater:
                return NearWater(world, reach) && !NearWater(world, 0f);
            default:
                return true;
        }
    }

    // A terrain's paint and layers, read once and kept a moment (a biome area tests tens of thousands of spots; each
    // asking the terrain made two arrays and a native copy): forgotten at every build and after a second otherwise.
    private static readonly System.Collections.Generic.Dictionary<TerrainData, (float[,,] Maps, TerrainLayer[] Layers, double At)> ground =
        new System.Collections.Generic.Dictionary<TerrainData, (float[,,], TerrainLayer[], double)>();

    /// <summary>Forgets the terrains' paint read for ground rules (the World Builder, before each build).</summary>
    public static void ForgetGround() => ground.Clear();

    private static float LayerWeight(TerrainData data, TerrainLayer layer, float u, float v)
    {
        // Straight from the layer's own paint texture (four layers a texture, readable in the Editor): no copy of the whole
        // paint (9.4 million floats on the Haven) made again every second of a stroke or a build (the review's A9).
        int layerIndex = System.Array.IndexOf(data.terrainLayers, layer);
        if (layerIndex < 0)
        {
            return 0f;
        }

        Texture2D[] textures = data.alphamapTextures;
        if (layerIndex / 4 < textures.Length && textures[layerIndex / 4] != null && textures[layerIndex / 4].isReadable)
        {
            Texture2D texture = textures[layerIndex / 4];
            int tx = Mathf.Clamp(Mathf.RoundToInt(u * (texture.width - 1)), 0, texture.width - 1);
            int ty = Mathf.Clamp(Mathf.RoundToInt(v * (texture.height - 1)), 0, texture.height - 1);
            return texture.GetPixel(tx, ty)[layerIndex % 4];
        }

        double now = EditorApplication.timeSinceStartup;
        if (!ground.TryGetValue(data, out var paint) || now - paint.At > 1.0)
        {
            paint = (data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight), data.terrainLayers, now);
            ground[data] = paint;
        }

        int index = System.Array.IndexOf(paint.Layers, layer);
        if (index < 0)
        {
            return 0f;
        }

        int x = Mathf.Clamp(Mathf.RoundToInt(u * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt(v * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
        return paint.Maps[y, x, index];
    }

    private static bool NearWater(Vector3 world, float reach)
    {
        foreach (WaterSurface surface in WaterSurface.Surfaces)
        {
            if (surface != null && (reach <= 0f ? surface.Contains(world, 0f, out _) : surface.EdgeDistance(world, reach) <= reach))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The filters in the World tool panel (a foldout, shared by the Scatter and Select brushes).</summary>
    public static void Draw()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            On = EditorGUILayout.ToggleLeft(new GUIContent("Filters", "Only paint or select where the ground fits: slope, height, water, ground layer"), On, EditorStyles.boldLabel, GUILayout.Width(70f));
            if (On)
            {
                GUILayout.Label(Summary(), EditorStyles.miniLabel);
            }
        }

        if (!On)
        {
            return;
        }

        using (new EditorGUI.IndentLevelScope())
        {
            Vector2 slope = Slope;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("Slope", "Steepness in degrees (0 flat, 90 a wall)"), GUILayout.Width(70f));
                EditorGUILayout.MinMaxSlider(ref slope.x, ref slope.y, 0f, 90f);
                GUILayout.Label($"{slope.x:0}–{slope.y:0}°", GUILayout.Width(52f));
            }

            Slope = slope;
            using (new EditorGUILayout.HorizontalScope())
            {
                UseHeight = EditorGUILayout.ToggleLeft(new GUIContent("Height", "Only between these world heights (metres)"), UseHeight, GUILayout.Width(70f));
                using (new EditorGUI.DisabledScope(!UseHeight))
                {
                    Vector2 height = Height;
                    height.x = EditorGUILayout.FloatField(height.x, GUILayout.Width(50f));
                    GUILayout.Label("to", GUILayout.Width(16f));
                    height.y = EditorGUILayout.FloatField(height.y, GUILayout.Width(50f));
                    Height = height;
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                WaterRule = (Water)EditorGUILayout.EnumPopup(new GUIContent("Water", "Anywhere, never in the water, or only within reach of it (banks)"), WaterRule);
                if (WaterRule == Water.NearWater)
                {
                    NearWaterReach = EditorGUILayout.FloatField(NearWaterReach, GUILayout.Width(40f));
                    GUILayout.Label("m", GUILayout.Width(14f));
                }
            }

            Layer = (TerrainLayer)EditorGUILayout.ObjectField(new GUIContent("Ground", "Only where this ground layer is painted (empty: any)"), Layer, typeof(TerrainLayer), false);
        }
    }

    private static string Summary()
    {
        Vector2 s = Slope;
        string text = s.x > 0f || s.y < 90f ? $"{s.x:0}–{s.y:0}°" : "";
        if (UseHeight) text += $" · {Height.x:0}–{Height.y:0} m";
        if (WaterRule != Water.Anywhere) text += WaterRule == Water.OffWater ? " · off water" : $" · ≤{NearWaterReach:0} m from water";
        if (Layer != null) text += " · " + Layer.name;
        return text.TrimStart(' ', '·');
    }
}
