using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays the Haven world prototypes on throwaway saves, as ProloguePreview plays the Haven: step 1's one land tile (the loop test, 1.5),
/// and step 3's whole world. The player's real save is never written, and each prototype has its own saves. A raid can only be launched from, and come home to, a scene in the build's list, so for the
/// Play session the prototype is added to that list in memory. What the editor had before is kept in a file under Library (it outlives a
/// quit or a crash, which the session's own store does not): it is put back when Play stops, when the editor quits, when Play didn't start
/// after all, and otherwise the next time the editor loads. The build also leaves prototypes out (SafeHavenBuild), whatever the list says.
/// </summary>
[InitializeOnLoad]
public static class HavenPrototypePlay
{
    private const string LoopTestSaves = "HavenLoopTest";
    private const string WorldSaves = "HavenWorldTest";

    static HavenPrototypePlay()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.quitting += () =>
        {
            if (IsArmed)
            {
                Restore();
            }
        };

        // Scripts reloaded during the loop test's Play (a recompile): the statics are new, and the saves would go to the real folder.
        if (EditorApplication.isPlaying && IsArmed)
        {
            IsolateSaves();
        }

        // Loaded in edit mode with the list still widened (the editor quit or crashed mid-Play): put it back.
        EditorApplication.delayCall += RestoreUnlessPlaying;
    }

    // Kept beside the project, not in Assets: the editor's state before the loop test, until it is put back.
    private static string BackupPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "HavenPrototypePlay.json"));

    private static bool IsArmed => File.Exists(BackupPath);

    [MenuItem("Safe Haven/World/Haven Prototype/Play Loop Test (Isolated Saves)")]
    public static void Play() => Play(HavenPrototypeScene.ScenePath, LoopTestSaves, "Make Prototype Scene");

    [MenuItem("Safe Haven/World/Haven Prototype/Play World (Isolated Saves)")]
    public static void PlayWorld() => Play(HavenWorldTiles.ScenePath, WorldSaves, "Make World Prototype Scene");

    /// <param name="saves">The folder of throwaway saves, in the temporary cache: delete it for a fresh start.</param>
    /// <param name="make">The menu item that makes the scene, named when there is none.</param>
    private static void Play(string path, string saves, string make)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play mode before playing a prototype.");
            return;
        }

        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
        if (scene == null)
        {
            EditorUtility.DisplayDialog("Play Prototype", $"There is no {Path.GetFileNameWithoutExtension(path)} yet: Safe Haven › World › " +
                $"Haven Prototype › {make}.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        if (!IsArmed)
        {
            Backup before = Backup.Of(EditorBuildSettings.scenes);
            before.startScene = AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene);
            before.runInBackground = PlayerSettings.runInBackground;
            before.saves = saves;
            File.WriteAllText(BackupPath, JsonUtility.ToJson(before));
        }

        EditorBuildSettings.scenes = WithScene(EditorBuildSettings.scenes, path);
        EditorSceneManager.playModeStartScene = scene;
        EditorApplication.isPlaying = true;
        // Play refused (compile errors): put everything back, or the next ordinary Play would start the prototype.
        EditorApplication.delayCall += RestoreUnlessPlaying;
    }

    /// <summary>The build's list with <paramref name="path"/> on it, on: the list as it is when it is already there and on.</summary>
    public static EditorBuildSettingsScene[] WithScene(EditorBuildSettingsScene[] scenes, string path)
    {
        var list = new List<EditorBuildSettingsScene>(scenes ?? Array.Empty<EditorBuildSettingsScene>());
        int at = list.FindIndex(entry => entry.path == path);
        if (at >= 0 && list[at].enabled)
        {
            return list.ToArray();
        }

        if (at >= 0)
        {
            list.RemoveAt(at);
        }

        list.Add(new EditorBuildSettingsScene(path, true));
        return list.ToArray();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void IsolateSaves()
    {
        if (!IsArmed)
        {
            return;
        }

        Backup armed = Read();
        string saves = string.IsNullOrEmpty(armed?.saves) ? LoopTestSaves : armed.saves;
        SaveGameService.Storage = new SaveStorage(Path.Combine(Application.temporaryCachePath, saves));
        Application.runInBackground = true;
        if (saves == WorldSaves)
        {
            // The world prototype is home while it is played: its regions, stones, places and horses are the Haven's.
            HavenStandIn.Set(HavenWorldTiles.SceneName, AssetDatabase.LoadAssetAtPath<WorldAtlas>(HavenWorldTiles.AtlasPath),
                             AssetDatabase.LoadAssetAtPath<TerrainTreeRemaps>(HavenWorldTiles.TreeRemapPath));
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode && IsArmed)
        {
            Restore();
        }
    }

    private static void RestoreUnlessPlaying()
    {
        if (!EditorApplication.isPlayingOrWillChangePlaymode && IsArmed)
        {
            Restore();
        }
    }

    private static void Restore()
    {
        Backup before = Read();
        SaveGameService.Storage = new SaveStorage();
        HavenStandIn.Clear();
        if (before != null)
        {
            PlayerSettings.runInBackground = before.runInBackground;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(before.startScene ?? "");
            EditorBuildSettings.scenes = before.ToScenes();
        }
        else
        {
            EditorSceneManager.playModeStartScene = null;
        }

        File.Delete(BackupPath);
    }

    private static Backup Read()
    {
        try
        {
            return JsonUtility.FromJson<Backup>(File.ReadAllText(BackupPath));
        }
        catch (Exception problem)
        {
            Debug.LogWarning($"The prototype Play's backup could not be read ({problem.Message}); the build leaves prototypes out anyway.");
            return null;
        }
    }

    /// <summary>The editor before the prototype was played: the build's list (EditorBuildSettingsScene isn't serializable), the scene Play
    /// started with, and Run In Background; and the folder this Play saves in.</summary>
    [Serializable]
    private sealed class Backup
    {
        public List<string> paths = new List<string>();
        public List<bool> enabled = new List<bool>();
        public string startScene;
        public bool runInBackground;
        public string saves;

        public static Backup Of(EditorBuildSettingsScene[] scenes)
        {
            var list = new Backup();
            foreach (EditorBuildSettingsScene scene in scenes)
            {
                list.paths.Add(scene.path);
                list.enabled.Add(scene.enabled);
            }

            return list;
        }

        public EditorBuildSettingsScene[] ToScenes()
        {
            var scenes = new EditorBuildSettingsScene[paths.Count];
            for (int i = 0; i < paths.Count; i++)
            {
                scenes[i] = new EditorBuildSettingsScene(paths[i], i < enabled.Count && enabled[i]);
            }

            return scenes;
        }
    }
}
