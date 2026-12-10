using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A development build for measuring (`unity command script run --file AgentScripts/BuildBenchmark.cs --entry BuildBenchmark.Build
/// --timeout 7200`): the release build's scenes and full-size textures, as a development player with frame timing stats on (for
/// the CPU and GPU split), into Build/WindowsDev, so the release build in Build/Windows is left alone. One build runs on both
/// APIs (DirectX 11 first in the list; `-force-d3d12` for 12). Run it with `-sh-benchmark` (FrameBenchmark); the results land in
/// benchmark-[mode]-[api]-[camera].txt in the persistent data folder.
/// For the build only (put back after, saved): Surface Cache GI active on PC_Renderer with Default Mesh Buffer Target Raw, or URP
/// strips its shader variants, Meta passes and ray-tracing resources and the player can never switch it on (GraphicsOptions only
/// turns it on with `-sh-scgi on`, on DirectX 12 with hardware ray tracing: on DirectX 11 it would run on compute at +46 ms), and
/// Log Shader Compilation on, so Player.log names every shader variant compiled in play.
/// `BuildDirectStorage` makes the same build with DirectStorage on into Build/WindowsDev-DS (the build writes the setting into
/// boot.config as enable-directstorage=True; it is read as the player starts).
/// </summary>
public static class BuildBenchmark
{
    private const string RendererPath = "Assets/_Project/Settings/Rendering/PC_Renderer.asset";

    /// <summary>The same build, also counting what it compiles (ShaderVariantReport → Logs/ShaderVariants.txt).</summary>
    public static string BuildWithReport()
    {
        ShaderVariantReport.Begin();
        return Build();
    }

    public static string Build() => BuildInto("WindowsDev", false);

    public static string BuildDirectStorage() => BuildInto("WindowsDev-DS", true);

    // One name per entry: the Pipeline's `script run` refuses an overloaded entry point.
    private static string BuildInto(string folderName, bool directStorage)
    {
        string[] scenes = Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes, scene => scene.enabled), scene => scene.path);
        string folder = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Build", folderName));
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, Application.productName + ".exe");
        // A dirty scene (the World Builder dirties the Haven after every Editor start) makes the build ask to save in a native
        // dialog no command can answer, and it waits there for good: save first, as the test runner does. A test run leaves its
        // own unsaved "Untitled" scene open, and saving that asks where in the same dialog: the build's first scene is opened in its
        // place, dropping the scratch scene unsaved (as SafeHavenBuild does).
        bool scratchOpen = false;
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            scratchOpen |= string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).path);
        }

        if (scratchOpen)
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenes[0], UnityEditor.SceneManagement.OpenSceneMode.Single);
        }

        UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
        var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
        ScriptableRendererFeature surfaceCache = null;
        if (renderer != null)
        {
            foreach (ScriptableRendererFeature feature in renderer.rendererFeatures)
            {
                // Its class is URP's; found by name as GraphicsOptions does.
                if (feature != null && feature.GetType().Name == "SurfaceCacheGIRendererFeature")
                {
                    surfaceCache = feature;
                }
            }
        }

        bool timingWas = PlayerSettings.enableFrameTimingStats;
        bool directStorageWas = PlayerSettings.enableDirectStorage;
        bool shaderLogWas = GraphicsSettings.logWhenShaderIsCompiled;
        DefaultMeshBufferTarget bufferWas = EditorGraphicsSettings.defaultMeshBufferTarget;
        bool surfaceCacheWas = surfaceCache != null && surfaceCache.isActive;
        // URP writes what it found at build start into its pipeline assets (keyword prefiltering: with Surface Cache GI active,
        // m_PrefilterScreenSpaceIrradiance 0) and saves them; nothing writes it back when the feature is off again.
        List<(UnityEngine.Object asset, Dictionary<string, int> values)> prefilters = PrefilterValues();
        var clock = Stopwatch.StartNew();
        try
        {
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.enableDirectStorage = directStorage;
            GraphicsSettings.logWhenShaderIsCompiled = true;
            EditorGraphicsSettings.defaultMeshBufferTarget = DefaultMeshBufferTarget.Raw;
            if (surfaceCache != null)
            {
                surfaceCache.SetActive(true);
                EditorUtility.SetDirty(renderer);
                AssetDatabase.SaveAssetIfDirty(renderer);
            }

            // SRP core reuses a CoreBuildData made outside a build (CorePreprocessBuild takes CoreBuildData.instance as it finds
            // it). On 2026-12-10 one left from a Play session still listed a runtime URP copy destroyed since, and the build's asset
            // list and stripping read it. Disposing it gives this build a fresh one.
            UnityEditor.Rendering.CoreBuildData.instance.Dispose();

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = exe,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            };
            BuildReport report = EditorTextureCap.WithFullTextures(() => BuildPipeline.BuildPlayer(options));
            return $"{report.summary.result} in {clock.Elapsed.TotalMinutes:0.0} min (report {report.summary.totalTime.TotalMinutes:0.0}), " +
                   $"{report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors, {report.summary.totalWarnings} warnings; " +
                   $"Surface Cache GI {(surfaceCache != null ? "built in" : "NOT FOUND on PC_Renderer")}, DirectStorage {(directStorage ? "on" : "off")}: {exe}";
        }
        finally
        {
            PlayerSettings.enableFrameTimingStats = timingWas;
            PlayerSettings.enableDirectStorage = directStorageWas;
            GraphicsSettings.logWhenShaderIsCompiled = shaderLogWas;
            EditorGraphicsSettings.defaultMeshBufferTarget = bufferWas;
            if (surfaceCache != null)
            {
                surfaceCache.SetActive(surfaceCacheWas);
                EditorUtility.SetDirty(renderer);
                AssetDatabase.SaveAssetIfDirty(renderer);
            }

            RestorePrefilters(prefilters);
            AssetDatabase.SaveAssets(); // the build saved the project settings with the build's values: write the restore too
        }
    }

    // Every prefilter field of each URP asset the build may use (the default and every quality level's), as saved now: the
    // m_Prefilter* fields and m_Light2DPrefilteringMode (missed by a StartsWith match on 2026-12-10: the build left it at 1).
    private static List<(UnityEngine.Object asset, Dictionary<string, int> values)> PrefilterValues()
    {
        var assets = new HashSet<UnityEngine.Object>();
        if (GraphicsSettings.defaultRenderPipeline != null)
        {
            assets.Add(GraphicsSettings.defaultRenderPipeline);
        }

        for (int level = 0; level < QualitySettings.names.Length; level++)
        {
            RenderPipelineAsset pipeline = QualitySettings.GetRenderPipelineAssetAt(level);
            if (pipeline != null)
            {
                assets.Add(pipeline);
            }
        }

        var found = new List<(UnityEngine.Object, Dictionary<string, int>)>();
        foreach (UnityEngine.Object asset in assets)
        {
            var values = new Dictionary<string, int>();
            SerializedProperty property = new SerializedObject(asset).GetIterator();
            while (property.Next(true))
            {
                if (property.name.IndexOf("Prefilter", StringComparison.Ordinal) >= 0
                    && (property.propertyType == SerializedPropertyType.Boolean || property.propertyType == SerializedPropertyType.Integer
                        || property.propertyType == SerializedPropertyType.Enum))
                {
                    values[property.propertyPath] = property.propertyType == SerializedPropertyType.Boolean ? (property.boolValue ? 1 : 0) : property.intValue;
                }
            }

            found.Add((asset, values));
        }

        return found;
    }

    private static void RestorePrefilters(List<(UnityEngine.Object asset, Dictionary<string, int> values)> prefilters)
    {
        foreach ((UnityEngine.Object asset, Dictionary<string, int> values) in prefilters)
        {
            if (asset == null)
            {
                continue;
            }

            var serialized = new SerializedObject(asset);
            foreach (KeyValuePair<string, int> value in values)
            {
                SerializedProperty property = serialized.FindProperty(value.Key);
                if (property == null)
                {
                    continue;
                }

                if (property.propertyType == SerializedPropertyType.Boolean)
                {
                    property.boolValue = value.Value != 0;
                }
                else
                {
                    property.intValue = value.Value;
                }
            }

            if (serialized.ApplyModifiedPropertiesWithoutUndo())
            {
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
        }
    }
}
