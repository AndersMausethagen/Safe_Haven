using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Safe Haven › World › Haven Prototype: a copy of the Haven scene to try the bigger world in (Docs/HavenWorldMapPlan_2026-12-11.md,
/// step 1), where no build, bake or generation can write the real Haven's files. A plain copy of SafeHaven.unity would share them:
/// its terrain data, World Builder stash, displacement material and masks, grass colour and mist maps, surface profile, the Haven
/// Lake palettes and paint rules, the overpass decks and the NavMesh (a NavMesh rebake deletes the asset its surface held). So every
/// asset the scene uses from the Haven's own folders is copied beside the prototype (and any shared asset that holds one of them),
/// and the scene and the copies are pointed at the copies by GUID. A NavMesh is never copied: it is binary, so it could not be pointed
/// at the copies (the Haven's holds its terrain's data), and the prototype bakes its own. A leak check then lists anything in the
/// prototype still reaching a file in those folders; a prototype with one is deleted, never kept.
/// </summary>
public static class HavenPrototypeScene
{
    public const string HavenScenePath = "Assets/_Project/Scenes/SafeHaven.unity";
    public const string PrototypesRoot = "Assets/_Project/Prototypes/";
    public const string Folder = "Assets/_Project/Prototypes/Haven World";
    public const string SceneName = "HavenWorldPrototype";
    public static string ScenePath => $"{Folder}/{SceneName}.unity";

    /// <summary>
    /// The Haven's own folders and where their copies go. What the Haven scene uses from these is the Haven's alone, and builds
    /// write some of it. The scene's folder goes to the prototype's scene-named folder, where a NavMesh bake puts its asset.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> HavenFolders => FoldersFor(Folder, SceneName);

    /// <summary>The Haven's own folders and where their copies go for a prototype in <paramref name="folder"/> (the world
    /// prototype, HavenWorldTiles, is another).</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> FoldersFor(string folder, string sceneName) => new[]
    {
        new KeyValuePair<string, string>("Assets/_Project/Art/Terrain/SafeHaven", $"{folder}/Terrain"),
        new KeyValuePair<string, string>("Assets/_Project/Data/World/Safe Haven", $"{folder}/World Data"),
        new KeyValuePair<string, string>("Assets/_Project/Scenes/SafeHaven", $"{folder}/{sceneName}"),
    };

    public sealed class Result
    {
        public string Scene;
        public readonly Dictionary<string, string> Copies = new Dictionary<string, string>();
        public readonly List<string> Repointed = new List<string>();
        public readonly List<string> Cleared = new List<string>();
        public List<string> Leaks = new List<string>();
        public string LeakHolders;
        public bool Kept => Leaks.Count == 0;
    }

    [MenuItem("Safe Haven/World/Haven Prototype/Make Prototype Scene")]
    private static void MakeMenu()
    {
        if (File.Exists(ScenePath))
        {
            EditorUtility.DisplayDialog("Haven Prototype", $"{ScenePath} is there already; it is never overwritten. Delete its folder first to make a new one.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog("Haven Prototype",
                $"Copy the saved Haven scene to {ScenePath}, with its own copies of the Haven's terrain, maps and palettes (about 180 MB)? " +
                "It gets no NavMesh: bake one there. The Haven itself is only read; unsaved changes in it are not in the copy.", "Copy", "Cancel"))
        {
            return;
        }

        Debug.Log(MakeHaven());
    }

    [MenuItem("Safe Haven/World/Haven Prototype/Check Prototype For Haven Files")]
    private static void CheckMenu()
    {
        List<string> leaks = Leaks(ScenePath, HavenFolders.Select(f => f.Key));
        List<string> back = HavenReachesPrototypes();
        if (leaks.Count == 0 && back.Count == 0)
        {
            Debug.Log($"Haven Prototype: {ScenePath} reaches no file of the Haven's own, and the Haven reaches nothing of a prototype's.");
            return;
        }

        if (leaks.Count > 0)
        {
            Debug.LogError($"Haven Prototype: {ScenePath} reaches {leaks.Count} of the Haven's own files; a build there would write them:\n" + Explain(ScenePath, leaks));
        }

        if (back.Count > 0)
        {
            Debug.LogError($"Haven Prototype: the Haven reaches {back.Count} of a prototype's files (they are not in git; pick the Haven's own):\n" + Explain(HavenScenePath, back));
        }
    }

    /// <summary>Every prototype file the Haven reaches: a copy picked by mistake while working in the Haven.</summary>
    public static List<string> HavenReachesPrototypes() => Leaks(HavenScenePath, new[] { PrototypesRoot });

    /// <summary>
    /// Whether a picker should offer an asset: a prototype's copies only while a prototype scene is open, so work in the Haven never
    /// picks one (they lie in a folder git ignores).
    /// </summary>
    public static bool Offered(string path) =>
        !path.StartsWith(PrototypesRoot, StringComparison.Ordinal) || EditorSceneManager.GetActiveScene().path.StartsWith(PrototypesRoot, StringComparison.Ordinal);

    /// <summary>
    /// True when the Haven and a prototype are open together: tools that act on every open scene (a NavMesh rebake, which deletes the
    /// NavMesh each surface held) would reach the Haven's own files from the prototype.
    /// </summary>
    public static bool HavenOpenBesideAPrototype()
    {
        bool haven = false, prototype = false;
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (scene.isLoaded)
            {
                haven |= scene.path == HavenScenePath;
                prototype |= scene.path.StartsWith(PrototypesRoot, StringComparison.Ordinal);
            }
        }

        return haven && prototype;
    }

    /// <summary>True when the active scene is a prototype (the land tile tools work only there).</summary>
    public static bool InPrototype() => EditorSceneManager.GetActiveScene().path.StartsWith(PrototypesRoot, StringComparison.Ordinal);

    /// <summary>Each file, with the files in the scene's reach that hold it (what to change to let it go).</summary>
    public static string Explain(string scene, IEnumerable<string> files)
    {
        string[] reach = AssetDatabase.GetDependencies(scene, true);
        return string.Join("\n", files.Select(file =>
            file + "  held by: " + string.Join(", ", reach.Where(path => path != file && AssetDatabase.GetDependencies(path, false).Contains(file)))));
    }

    /// <summary>Makes the Haven prototype (the command-line way in); a report.</summary>
    public static string MakeHaven() => Describe(Make(HavenScenePath, ScenePath, HavenFolders));

    /// <summary>A prototype's making, told: what was copied and pointed at the copies, or why it was not kept.</summary>
    public static string Describe(Result result)
    {
        return result.Kept
            ? $"Haven Prototype: {result.Scene} made, {result.Copies.Count} of the Haven's files copied beside it, {result.Repointed.Count} files pointed at the copies, no file of the Haven's reached." +
              (result.Cleared.Count > 0 ? $" Not copied (bake them in the prototype): {string.Join(", ", result.Cleared.Select(Path.GetFileName))}." : "")
            : $"Haven Prototype: NOT made, {result.Leaks.Count} of the Haven's files were still reached (copies deleted):\n" + string.Join("\n", result.Leaks) +
              (result.LeakHolders != null ? "\n" + result.LeakHolders : "");
    }

    /// <summary>
    /// Copies <paramref name="sourceScene"/> to <paramref name="targetScene"/> with its own copy of everything it uses (at any depth)
    /// from the given folders (each copied to its pair's folder, the same relative path), and of every other asset it uses that holds
    /// one of those (to "Also Copied" beside the scene, by its own path: a shared biome preset naming the Haven's palettes, say), and
    /// points the scene and the copies at the copies. NavMesh data is never copied and references to it are cleared. Nothing is made
    /// when any target is taken; the scene is written last, already pointed at the copies, so a run stopped part-way never leaves one
    /// that reaches the originals; and everything made is deleted again when the run fails or the copy still reaches those folders.
    /// </summary>
    public static Result Make(string sourceScene, string targetScene, IReadOnlyList<KeyValuePair<string, string>> folders)
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(sourceScene) == null)
        {
            throw new ArgumentException($"No scene at {sourceScene}.");
        }

        var result = new Result { Scene = targetScene };
        string[] used = AssetDatabase.GetDependencies(sourceScene, true).Where(path => path != sourceScene).ToArray();
        // A NavMesh is binary (no reference in it can be pointed at a copy; the Haven's holds its terrain's data), and a rebake deletes
        // the one its surface held: wherever it lies, the prototype holds none and bakes its own.
        result.Cleared.AddRange(used.Where(path => AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(NavMeshData)));
        foreach (string original in used.Except(result.Cleared))
        {
            string copy = CopyPath(original, folders);
            if (copy != null)
            {
                result.Copies.Add(original, copy);
            }
        }

        // Whatever else holds a copied file is copied too, until nothing more does, so no shared asset leads back to the originals.
        string alsoCopied = Path.GetDirectoryName(targetScene).Replace('\\', '/') + "/Also Copied/";
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (string path in used.Where(path => !result.Copies.ContainsKey(path) && !result.Cleared.Contains(path)))
            {
                if (AssetDatabase.GetDependencies(path, false).Any(result.Copies.ContainsKey))
                {
                    result.Copies.Add(path, alsoCopied + (path.StartsWith("Assets/", StringComparison.Ordinal) ? path.Substring("Assets/".Length) : path));
                    grew = true;
                }
            }
        }

        string[] taken = new[] { targetScene }.Concat(result.Copies.Values).Where(File.Exists).ToArray();
        if (taken.Length > 0)
        {
            throw new InvalidOperationException($"Never overwritten, so nothing was made: {string.Join(", ", taken)} is there already.");
        }

        var made = new List<string>();
        var written = new List<string>();
        try
        {
            foreach (KeyValuePair<string, string> pair in result.Copies)
            {
                EnsureFolder(Path.GetDirectoryName(pair.Value), made);
                Require(AssetDatabase.CopyAsset(pair.Key, pair.Value), pair.Key);
                written.Add(pair.Value);
            }

            var guids = result.Copies.ToDictionary(pair => AssetDatabase.AssetPathToGUID(pair.Key), pair => AssetDatabase.AssetPathToGUID(pair.Value));
            string[] cleared = result.Cleared.Select(AssetDatabase.AssetPathToGUID).ToArray();
            foreach (string path in result.Copies.Values)
            {
                string text = IsYaml(path) ? Repointed(File.ReadAllText(path), guids, cleared) : null;
                if (text != null)
                {
                    File.WriteAllText(path, text, new UTF8Encoding(false));
                    result.Repointed.Add(path);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }

            EnsureFolder(Path.GetDirectoryName(targetScene), made);
            string scene = Repointed(File.ReadAllText(sourceScene), guids, cleared);
            File.WriteAllText(targetScene, scene != null ? scene : File.ReadAllText(sourceScene), new UTF8Encoding(false));
            written.Add(targetScene);
            result.Repointed.Add(targetScene);
            AssetDatabase.ImportAsset(targetScene, ImportAssetOptions.ForceUpdate);
            result.Leaks = Leaks(targetScene, folders.Select(f => f.Key));
            if (!result.Kept)
            {
                result.LeakHolders = Explain(targetScene, result.Leaks);
            }
        }
        catch
        {
            Remove(written, made);
            throw;
        }

        if (!result.Kept)
        {
            Remove(written, made);
        }

        return result;
    }

    private static void Remove(List<string> written, List<string> made)
    {
        foreach (string path in written)
        {
            AssetDatabase.DeleteAsset(path);
        }

        for (int i = made.Count - 1; i >= 0; i--)
        {
            if (AssetDatabase.IsValidFolder(made[i]) && !Directory.EnumerateFileSystemEntries(made[i]).Any())
            {
                AssetDatabase.DeleteAsset(made[i]);
            }
        }
    }

    /// <summary>Every file in the given folders that the scene reaches, at any depth: what a build in it could write.</summary>
    public static List<string> Leaks(string scene, IEnumerable<string> folders)
    {
        if (!File.Exists(scene))
        {
            return new List<string> { $"(no scene at {scene})" };
        }

        string[] roots = folders.Select(Root).ToArray();
        return AssetDatabase.GetDependencies(scene, true).Where(path => roots.Any(root => path.StartsWith(root, StringComparison.Ordinal))).OrderBy(path => path).ToList();
    }

    /// <summary>Where a file in one of the folders is copied to (the same path under its pair), or null for a file in none.</summary>
    public static string CopyPath(string path, IReadOnlyList<KeyValuePair<string, string>> folders)
    {
        foreach (KeyValuePair<string, string> folder in folders)
        {
            string root = Root(folder.Key);
            if (path.StartsWith(root, StringComparison.Ordinal))
            {
                return Root(folder.Value) + path.Substring(root.Length);
            }
        }

        return null;
    }

    /// <summary>
    /// A text-serialized scene or asset pointed at the copies: each reference ("guid: ") to an original becomes one to its copy, and
    /// each to a cleared file becomes none; null when it holds none (so a big file with no references is never copied in memory). The
    /// line endings and everything else stay as they are.
    /// </summary>
    private static string Repointed(string text, IReadOnlyDictionary<string, string> guids, IReadOnlyList<string> cleared)
    {
        bool changed = false;
        foreach (string guid in cleared)
        {
            if (text.IndexOf("guid: " + guid, StringComparison.Ordinal) >= 0)
            {
                text = Regex.Replace(text, @"\{fileID: -?\d+, guid: " + guid + @", type: \d+\}", "{fileID: 0}");
                changed = true;
            }
        }

        List<KeyValuePair<string, string>> held = guids.Where(pair => text.IndexOf("guid: " + pair.Key, StringComparison.Ordinal) >= 0).ToList();
        if (held.Count > 0)
        {
            var copy = new StringBuilder(text);
            foreach (KeyValuePair<string, string> pair in held)
            {
                copy.Replace("guid: " + pair.Key, "guid: " + pair.Value);
            }

            text = copy.ToString();
            changed = true;
        }

        return changed ? text : null;
    }

    private static bool IsYaml(string path)
    {
        var head = new byte[5];
        using (FileStream stream = File.OpenRead(path))
        {
            return stream.Read(head, 0, head.Length) == head.Length && Encoding.ASCII.GetString(head) == "%YAML";
        }
    }

    private static string Root(string folder) => folder.Replace('\\', '/').TrimEnd('/') + "/";

    private static void Require(bool copied, string path)
    {
        if (!copied)
        {
            throw new IOException($"Haven Prototype: could not copy {path}.");
        }
    }

    private static void EnsureFolder(string folder, List<string> made)
    {
        folder = folder.Replace('\\', '/');
        if (AssetDatabase.IsValidFolder(folder))
        {
            return;
        }

        EnsureFolder(Path.GetDirectoryName(folder), made);
        AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
        made.Add(folder);
    }
}
