using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Plays the Haven world prototype for the loop test (map-plan step 1.5) on throwaway saves, as ProloguePreview plays the Haven: the
/// player's real save is never written. A raid can only be launched from, and come home to, a scene in the build's list, so for the
/// Play session the prototype is added to that list in memory. What the editor had before is kept in a file under Library (it outlives a
/// quit or a crash, which the session's own store does not): it is put back when Play stops, when the editor quits, when Play didn't start
/// after all, and otherwise the next time the editor loads. The build also leaves prototypes out (SafeHavenBuild), whatever the list says.
/// </summary>
[InitializeOnLoad]
public static class HavenPrototypePlay
{
    private const string SavesFolder = "HavenLoopTest";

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

    /// <summary>The throwaway saves' folder: delete it for a fresh start.</summary>
    public static string Saves => Path.Combine(Application.temporaryCachePath, SavesFolder);

    [MenuItem("Safe Haven/World/Haven Prototype/Play Loop Test (Isolated Saves)")]
    public static void Play()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play mode before playing the loop test.");
            return;
        }

        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(HavenPrototypeScene.ScenePath);
        if (scene == null)
        {
            EditorUtility.DisplayDialog("Play Loop Test", "There is no Haven world prototype yet: Safe Haven › World › Haven Prototype › " +
                "Make Prototype Scene.", "OK");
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
            File.WriteAllText(BackupPath, JsonUtility.ToJson(before));
        }

        EditorBuildSettings.scenes = WithScene(EditorBuildSettings.scenes, HavenPrototypeScene.ScenePath);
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

        SaveGameService.Storage = new SaveStorage(Saves);
        Application.runInBackground = true;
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
        Backup before = null;
        try
        {
            before = JsonUtility.FromJson<Backup>(File.ReadAllText(BackupPath));
        }
        catch (Exception problem)
        {
            Debug.LogWarning($"The loop test's backup could not be read ({problem.Message}); the build's list keeps the prototype off anyway.");
        }

        SaveGameService.Storage = new SaveStorage();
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

    /// <summary>The editor before the loop test: the build's list (EditorBuildSettingsScene isn't serializable), the scene Play started
    /// with, and Run In Background.</summary>
    [Serializable]
    private sealed class Backup
    {
        public List<string> paths = new List<string>();
        public List<bool> enabled = new List<bool>();
        public string startScene;
        public bool runInBackground;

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
