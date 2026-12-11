using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

/// <summary>
/// Feature presets (World Tools research item 4, after the PCG Editor Mode's preset buttons): a river, path, cliff, ravine
/// or area with its settings ready ("Creek", "Wide Ford", "Low Crag"...) shown as one-click tiles in World Tools › Build.
/// Click one, draw in the Scene view, Enter. Any feature in the scene can be saved as a new preset.
/// <para>A preset is a small prefab in Data/World/Feature Presets holding the feature's component with no shape: its
/// settings (sizes, ground layers, palettes, kits) are pasted onto the new feature the way the Inspector's Paste Component
/// Values does, then its per-knot values are cleared (they belonged to the old shape) and it gets a seed of its own. The
/// look it belongs to and a line about it are kept in the prefab's import settings (userData: "look|description").</para>
/// </summary>
public static class FeaturePresets
{
    public const string Folder = "Assets/_Project/Data/World/Feature Presets";

    public sealed class Preset
    {
        public GameObject Prefab;
        public WorldFeature Feature;
        public string Name;
        public string Look;
        public string Description;
        public string Kind;
    }

    private static List<Preset> cache;

    /// <summary>The presets for a look (and those for any look), by kind then name.</summary>
    public static List<Preset> For(WorldLook look)
    {
        cache ??= Load();
        cache.RemoveAll(p => p.Prefab == null);
        return cache.Where(p => string.IsNullOrEmpty(p.Look) || look == null || p.Look == look.Name).ToList();
    }

    public static void Forget() => cache = null;

    private static List<Preset> Load()
    {
        var found = new List<Preset>();
        if (!AssetDatabase.IsValidFolder(Folder))
        {
            return found;
        }

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            WorldFeature feature = prefab != null ? prefab.GetComponent<WorldFeature>() : null;
            if (feature == null)
            {
                continue;
            }

            (string look, string description) = ReadInfo(path);
            found.Add(new Preset
            {
                Prefab = prefab, Feature = feature, Name = prefab.name, Look = look, Description = description,
                Kind = KindName(feature.GetType()),
            });
        }

        return found.OrderBy(p => p.Kind).ThenBy(p => p.Name).ToList();
    }

    public static string KindName(Type type) =>
        type == typeof(RiverFeature) ? "River" : type == typeof(PathFeature) ? "Path" : type == typeof(CliffFeature) ? "Cliff"
        : type == typeof(RavineFeature) ? "Ravine" : type == typeof(BiomeArea) ? "Biome area" : type == typeof(GroundPaintArea) ? "Ground Paint"
        : type == typeof(StampFeature) ? "Stamp"
        : type == typeof(WallFeature) ? "Wall"
        : type == typeof(LakeFeature) ? "Lake"
        : type == typeof(IslandFeature) ? "Island"
        : type == typeof(SetPieceFeature) ? "Set Piece"
        : type == typeof(SculptLayerFeature) ? "Sculpt Layer"
        : type == typeof(ErosionFeature) ? "Erosion"
        : type == typeof(OverpassFeature) ? "Overpass"
        : type.Name;

    private static (string Look, string Description) ReadInfo(string path)
    {
        string data = AssetImporter.GetAtPath(path)?.userData ?? "";
        int bar = data.IndexOf('|');
        return bar < 0 ? ("", data) : (data.Substring(0, bar), data.Substring(bar + 1));
    }

    private static void WriteInfo(string path, string look, string description)
    {
        AssetImporter importer = AssetImporter.GetAtPath(path);
        if (importer != null)
        {
            importer.userData = (look ?? "") + "|" + (description ?? "").Replace('|', '/');
            importer.SaveAndReimport();
        }
    }

    // ------------------------------------------------------------------ use one

    /// <summary>A new feature with the preset's settings, ready to draw (Enter finishes). Returns it.</summary>
    public static WorldFeature Use(Preset preset)
    {
        WorldBuilder.FinishPending(); // before this step starts: the last feature and its build stay a step of their own
        int group = Undo.GetCurrentGroup();
        WorldFeature feature = WorldMenus.Create(preset.Feature.GetType(), preset.Name);
        CopySettings(preset.Feature, feature);
        var serialized = new SerializedObject(feature);
        ClearKnotValues(serialized);
        ClearPerFeature(serialized);
        SerializedProperty seed = serialized.FindProperty("seed");
        if (seed != null)
        {
            seed.intValue = UnityEngine.Random.Range(1, 100000); // two creeks from one preset are not alike
        }

        serialized.ApplyModifiedProperties();
        if (feature is StampFeature stamp)
        {
            stamp.KeepOutline(); // its outline is its footprint, not drawn
            Selection.activeGameObject = stamp.gameObject;
            WorldBuilder.Schedule(0.05);
        }

        Undo.CollapseUndoOperations(group);
        Undo.SetCurrentGroupName("Draw " + preset.Name);
        return feature;
    }

    /// <summary>What belongs to one feature, not to its kind: Freeze Objects (a preset saved from a frozen feature would
    /// grow nothing) and a hand-set build order.</summary>
    internal static void ClearPerFeature(SerializedObject serialized)
    {
        SerializedProperty freeze = serialized.FindProperty("freezeObjects");
        if (freeze != null) freeze.boolValue = false;
        SerializedProperty order = serialized.FindProperty("order");
        if (order != null) order.intValue = -1;
    }

    /// <summary>The settings of one feature onto another of the same kind (as Paste Component Values: the object it is on,
    /// its shape and its place in the scene stay).</summary>
    public static void CopySettings(WorldFeature from, WorldFeature to)
    {
        if (from.GetType() != to.GetType())
        {
            throw new ArgumentException($"A {KindName(from.GetType())} preset cannot set up a {KindName(to.GetType())}.");
        }

        // Property by property (not the Inspector's component clipboard, which the user may be holding something in).
        var source = new SerializedObject(from);
        var target = new SerializedObject(to);
        SerializedProperty it = source.GetIterator();
        bool enter = true;
        while (it.NextVisible(enter))
        {
            enter = false;
            if (it.propertyPath != "m_Script")
            {
                target.CopyFromSerializedProperty(it);
            }
        }

        target.ApplyModifiedProperties();
    }

    /// <summary>Widths, depths and heights set per knot belonged to the old shape: the new one starts from the feature's
    /// own values.</summary>
    internal static void ClearKnotValues(SerializedObject serialized)
    {
        SerializedProperty it = serialized.GetIterator();
        var lists = new List<string>();
        while (it.Next(true))
        {
            if (it.propertyType == SerializedPropertyType.Generic && it.type == nameof(KnotValues))
            {
                lists.Add(it.propertyPath + ".values");
            }
        }

        foreach (string path in lists)
        {
            SerializedProperty values = serialized.FindProperty(path);
            if (values != null && values.isArray)
            {
                values.arraySize = 0;
            }
        }
    }

    // ------------------------------------------------------------------ make one

    /// <summary>Saves a feature's settings as a preset (named after it, for its terrain's look). Returns the preset.</summary>
    public static Preset Save(WorldFeature feature, string name, string description = null)
    {
        WorldLook look = WorldLook.Of(WorldGround.TerrainAt(new Vector2(feature.transform.position.x, feature.transform.position.z)));
        return Write(feature.GetType(), name, look?.Name, description ?? $"Saved from {feature.name}", made => CopySettings(feature, made));
    }

    private static Preset Write(Type type, string name, string look, string description, Action<WorldFeature> setUp)
    {
        Directory.CreateDirectory(Folder);
        // Built inactive and hidden, so it never joins the world while it is being made.
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        go.SetActive(false);
        try
        {
            go.AddComponent<SplineContainer>().Spline.Clear();
            var feature = (WorldFeature)go.AddComponent(type);
            setUp(feature);
            var serialized = new SerializedObject(feature);
            ClearKnotValues(serialized);
            ClearPerFeature(serialized);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            go.hideFlags = HideFlags.None;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{Safe(name)}.prefab");
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            WriteInfo(path, look, description);
            Forget();
            return For(null).FirstOrDefault(p => p.Prefab == prefab);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    private static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();

    // ------------------------------------------------------------------ the ready-made ones

    [MenuItem("Safe Haven/Setup/World/Create Default Feature Presets", false, 201)]
    private static void CreateDefaultsMenu() => Debug.Log($"World: {EnsureDefaults()} feature preset(s) created in {Folder}.");

    /// <summary>Creeks, fords, trails, crags for both looks, from the features' own defaults with a few numbers changed.
    /// Existing presets (by name) are kept. Returns how many were made.</summary>
    public static int EnsureDefaults()
    {
        var have = new HashSet<string>(For(null).Select(p => p.Name));
        int made = 0;
        foreach (WorldLook look in new[] { WorldLook.MossyForest, WorldLook.ForestLake })
        {
            bool haven = look == WorldLook.ForestLake;
            string of = haven ? "Haven " : "";
            made += Default<RiverFeature>(have, of + "Creek", look, "A narrow, shallow stream with plenty of stones",
                r => r.Configure(WorldAssets.RiverWater(), look.RiverBed, look.RiverBank, look.Palette("River Stones"), look.Palette("Riverbank")),
                ("width", 2f), ("depth", 0.6f), ("bankWidth", 1.8f), ("stonesPer10m", 4f));
            made += Default<RiverFeature>(have, of + "Wide Ford", look, "A broad, shallow river you can wade across",
                r => r.Configure(WorldAssets.RiverWater(), look.RiverBed, look.RiverBank, look.Palette("River Stones"), look.Palette("Riverbank")),
                ("width", 9f), ("depth", 0.5f), ("bankWidth", 4f), ("stonesPer10m", 3f));
            made += Default<RiverFeature>(have, of + "Deep River", look, "A wide, deep river: a barrier, crossed by bridge or ford",
                r => r.Configure(WorldAssets.RiverWater(), look.RiverBed, look.RiverBank, look.Palette("River Stones"), look.Palette("Riverbank")),
                ("width", 7f), ("depth", 2.5f), ("bankWidth", 3.5f), ("stonesPer10m", 1f));
            made += Default<PathFeature>(have, of + (haven ? "Trail" : "Deer Track"), look, "A narrow, wandering footpath with ragged edges",
                p => p.Configure(look.PathGround, null), ("width", 1.3f), ("widthWander", 0.5f), ("patchiness", 0.5f));
            made += Default<PathFeature>(have, of + "Cart Track", look, "A wide, even track for carts",
                p => p.Configure(look.PathGround, null), ("width", 3.2f), ("widthWander", 0.15f), ("patchiness", 0.2f));
            TerrainLayer rock = TerrainRock.CliffRock != null ? TerrainRock.CliffRock : look.RiverBed;
            made += Default<CliffFeature>(have, of + "Low Crag", look, "A rock step you can see over: 3-4 m, little rubble",
                c => c.Configure(null, look.Palette("Rubble"), rock), ("height", 3.5f), ("ledges", 0), ("rubblePer10m", 1f));
            made += Default<LakeFeature>(have, of + "Pond", look, "A small, shallow pond with a muddy shore",
                l => l.Configure(WorldAssets.StillWater(haven), look.RiverBed, look.RiverBank, look.Palette("Riverbank")),
                ("depth", 1.2f), ("shoreSlope", 3f), ("bankWidth", 3f), ("shorePer10m", 4f));
            made += Default<LakeFeature>(have, of + "Lake", look, "A deep lake with a wide, gentle shore",
                l => l.Configure(WorldAssets.StillWater(haven), look.RiverBed, look.RiverBank, look.Palette("River Stones")),
                ("depth", 4f), ("shoreSlope", 10f), ("bankWidth", 7f), ("shorePer10m", 2f));
            made += Default<CliffFeature>(have, of + "Tall Cliff", look, "A sheer wall with ledges and a little overhang, rubble at its foot",
                c => c.Configure(null, look.Palette("Rubble"), rock), ("height", 14f), ("ledges", 3), ("overhangs", 0.3f), ("raggedness", 0.7f), ("rubblePer10m", 3f));
        }

        // Fences and walls: one preset per default kit, for every look.
        WallKits.EnsureDefaults();
        foreach (WallKits.Default wall in WallKits.Defaults)
        {
            WallKit kit = AssetDatabase.LoadAssetAtPath<WallKit>($"{WallKits.Folder}/{wall.Name}.asset");
            if (kit == null || have.Contains(wall.Name))
            {
                continue;
            }

            Write(typeof(WallFeature), wall.Name, "", wall.Description, feature => ((WallFeature)feature).Configure(kit));
            have.Add(wall.Name);
            made++;
        }

        if (made > 0)
        {
            AssetDatabase.SaveAssets();
        }

        return made;
    }

    private static int Default<T>(HashSet<string> have, string name, WorldLook look, string description, Action<T> configure,
                                  params (string Field, float Value)[] values) where T : WorldFeature
    {
        if (have.Contains(name))
        {
            return 0;
        }

        Write(typeof(T), name, look.Name, description, feature =>
        {
            configure((T)feature);
            var serialized = new SerializedObject(feature);
            foreach ((string field, float value) in values)
            {
                SerializedProperty property = serialized.FindProperty(field);
                if (property == null)
                {
                    Debug.LogWarning($"Feature preset {name}: {typeof(T).Name} has no setting '{field}'.");
                }
                else if (property.propertyType == SerializedPropertyType.Integer)
                {
                    property.intValue = Mathf.RoundToInt(value);
                }
                else
                {
                    property.floatValue = value;
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        });
        have.Add(name);
        return 1;
    }
}
