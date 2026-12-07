using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The ready-made <see cref="WallKit"/>s (Data/World/Wall Kits) from the fence and wall pieces the project
/// has: stick, wattle and charred fences, dry-stone and fieldstone walls, skigard and hedge. Made when missing; a kit
/// that exists (by name) is never changed, so hand-tuned kits stay as they are.</summary>
public static class WallKits
{
    public const string Folder = "Assets/_Project/Data/World/Wall Kits";
    private const string Ruins = "Assets/_Project/Art/World/Ruins/Prefabs/";

    public readonly struct Default
    {
        public readonly string Name, Description;
        public readonly string[] Sections;
        public readonly string Gate;
        public readonly float FollowSlope, Gap;
        public readonly bool Flip;

        public Default(string name, string description, string[] sections, string gate, float followSlope, bool flip, float gap = 0f)
        {
            Gap = gap;
            Name = name;
            Description = description;
            Sections = sections;
            Gate = gate;
            FollowSlope = followSlope;
            Flip = flip;
        }
    }

    public static readonly Default[] Defaults =
    {
        new Default("Stick Fence", "A light stick fence along the slope, a gate wherever a knot asks for one",
            new[] { Ruins + "Stick Fence.prefab" }, Ruins + "Stick Fence Gate.prefab", 1f, true, -0.59f),
        new Default("Wattle Fence", "Woven wattle panels: garden and pen fences",
            new[] { Ruins + "Wattle Fence.prefab" }, Ruins + "Stick Fence Gate.prefab", 1f, true),
        new Default("Charred Stick Fence", "A burnt fence for raided farms",
            new[] { Ruins + "Charred Stick Fence.prefab" }, null, 1f, true, -0.59f),
        new Default("Dry Stone Wall", "Stacked field stones, mostly level, stepping down a slope",
            new[] { Ruins + "Dry Stone Wall A.prefab", Ruins + "Dry Stone Wall B.prefab", Ruins + "Dry Stone Wall C.prefab" }, null, 0.35f, true),
        new Default("Fieldstone Wall", "A low wall of rounded field stones",
            new[] { Ruins + "Fieldstone Wall.prefab" }, null, 0.5f, true),
        new Default("Skigard", "The slanted-pole fence of Norwegian farms",
            new[] { "Assets/_Project/Prefabs/Raids/Compounds/Wall - Skigard.prefab" }, null, 1f, false),
        new Default("Hedge", "A clipped hedge (no collider: decoration)",
            new[] { "Assets/_Project/Art/Haven/Structures/Hedge/Hedge.prefab" }, null, 0.6f, true),
    };

    /// <summary>Makes the default kits that are missing. Returns how many were made.</summary>
    public static int EnsureDefaults()
    {
        int made = 0;
        foreach (Default d in Defaults)
        {
            string path = $"{Folder}/{d.Name}.asset";
            if (AssetDatabase.LoadAssetAtPath<WallKit>(path) != null)
            {
                continue;
            }

            List<GameObject> sections = d.Sections.Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(p => p != null).ToList();
            if (sections.Count == 0)
            {
                Debug.LogWarning($"Wall kit {d.Name}: none of its pieces is in the project; not made.");
                continue;
            }

            Directory.CreateDirectory(Folder);
            var kit = ScriptableObject.CreateInstance<WallKit>();
            kit.Configure(sections, null, d.Gate != null ? AssetDatabase.LoadAssetAtPath<GameObject>(d.Gate) : null, d.FollowSlope, d.Flip, d.Gap);
            AssetDatabase.CreateAsset(kit, path);
            made++;
        }

        if (made > 0)
        {
            AssetDatabase.SaveAssets();
        }

        return made;
    }

    /// <summary>A default kit by name (made first when missing); null when it cannot be made.</summary>
    public static WallKit Named(string name)
    {
        EnsureDefaults();
        return AssetDatabase.LoadAssetAtPath<WallKit>($"{Folder}/{name}.asset");
    }
}
