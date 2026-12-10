using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Records the shader variants play uses, for ShaderWarmup. `Begin` (before entering Play) forgets what the Editor has
/// tracked so far; play through the moments that matter (day, dusk, night, rain, storm, fog, fires, a raid by day and by
/// night, the windows); `Save` writes Settings/Rendering/Warmup.shadervariants and puts it on RenderingSettings.
/// `unity command script run --file AgentScripts/RecordShaderWarmup.cs --entry RecordShaderWarmup.Begin` (then `.Save`).
/// </summary>
public static class RecordShaderWarmup
{
    private const string Path = "Assets/_Project/Settings/Rendering/Warmup.shadervariants";
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

    public static string Begin()
    {
        typeof(ShaderUtil).GetMethod("ClearCurrentShaderVariantCollection", Hidden).Invoke(null, null);
        return "tracking from now: " + Count();
    }

    private static int AddFromMaterials(ShaderVariantCollection collection)
    {
        var so = new SerializedObject(collection);
        SerializedProperty shaders = so.FindProperty("m_Shaders");
        var recorded = new HashSet<Shader>();
        for (int i = 0; i < shaders.arraySize; i++)
        {
            if (shaders.GetArrayElementAtIndex(i).FindPropertyRelative("first").objectReferenceValue is Shader shader)
            {
                recorded.Add(shader);
            }
        }

        int added = 0;
        var seen = new HashSet<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project" }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            Shader shader = material != null ? material.shader : null;
            if (shader == null || recorded.Contains(shader) || !AssetDatabase.GetAssetPath(shader).StartsWith("Assets/_Project")
                || ShaderUtil.ShaderHasError(shader))
            {
                continue;
            }

            string[] keywords = material.shaderKeywords;
            foreach (string[] set in new[] { keywords, keywords.Concat(new[] { "FOG_EXP" }).ToArray() })
            {
                string key = shader.name + "|" + string.Join(" ", set.OrderBy(k => k));
                if (!seen.Add(key))
                {
                    continue;
                }

                foreach (UnityEngine.Rendering.PassType pass in new[] { UnityEngine.Rendering.PassType.ScriptableRenderPipeline,
                             UnityEngine.Rendering.PassType.ScriptableRenderPipelineDefaultUnlit })
                {
                    try
                    {
                        if (collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, set)))
                        {
                            added++;
                        }
                    }
                    catch (System.ArgumentException)
                    {
                        // No such pass or keyword in this shader.
                    }
                }
            }
        }

        return added;
    }

    public static string Count()
    {
        object shaders = typeof(ShaderUtil).GetMethod("GetCurrentShaderVariantCollectionShaderCount", Hidden).Invoke(null, null);
        object variants = typeof(ShaderUtil).GetMethod("GetCurrentShaderVariantCollectionVariantCount", Hidden).Invoke(null, null);
        return $"{shaders} shaders, {variants} variants";
    }

    /// <summary>Adds the material-based variants to the saved collection without recording again.</summary>
    public static string AddMaterials()
    {
        var collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(Path);
        int added = AddFromMaterials(collection);
        EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssetIfDirty(collection);
        return $"added {added}; {collection.shaderCount} shaders, {collection.variantCount} variants";
    }

    /// <summary>Adds what was recorded since Begin to the saved collection, keeping what it held (a new shader or keyword
    /// set added later needs only a short tour of its own).</summary>
    public static string Merge()
    {
        string count = Count();
        if (count.StartsWith("0 shaders"))
        {
            return "nothing recorded since Begin";
        }

        const string temporary = "Assets/_Project/Settings/Rendering/Warmup (new).shadervariants";
        typeof(ShaderUtil).GetMethod("SaveCurrentShaderVariantCollection", Hidden).Invoke(null, new object[] { temporary });
        AssetDatabase.ImportAsset(temporary);
        var recorded = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(temporary);
        var collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(Path);
        int before = collection.variantCount;
        SerializedProperty shaders = new SerializedObject(recorded).FindProperty("m_Shaders");
        for (int i = 0; i < shaders.arraySize; i++)
        {
            SerializedProperty entry = shaders.GetArrayElementAtIndex(i);
            if (!(entry.FindPropertyRelative("first").objectReferenceValue is Shader shader))
            {
                continue;
            }

            SerializedProperty variants = entry.FindPropertyRelative("second.variants");
            for (int v = 0; v < variants.arraySize; v++)
            {
                SerializedProperty variant = variants.GetArrayElementAtIndex(v);
                string[] keywords = variant.FindPropertyRelative("keywords").stringValue
                    .Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                var pass = (UnityEngine.Rendering.PassType)variant.FindPropertyRelative("passType").intValue;
                try
                {
                    collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords));
                }
                catch (System.ArgumentException)
                {
                    // A keyword the shader no longer has.
                }
            }
        }

        EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssetIfDirty(collection);
        AssetDatabase.DeleteAsset(temporary);
        return $"merged {count}: {before} -> {collection.variantCount} variants, {collection.shaderCount} shaders";
    }

    /// <summary>
    /// Adds the variants a development player compiled in play to the saved collection, read from its Player.log (built with
    /// GraphicsSettings › Log Shader Compilation on: "Uploaded shader variant to the GPU driver: shader, pass, stage, keywords").
    /// The Editor only tracks variants it makes for the first time in its own session, so a long-running Editor misses most; the
    /// player's log names every one (2026-11-30: 183 variants compiled mid-play past a 196-variant warm-up). Passes with a LightMode
    /// are the pipeline's; unnamed ones its default unlit. `script run --file AgentScripts/RecordShaderWarmup.cs --entry
    /// RecordShaderWarmup.MergeFromPlayerLogs --args '["a.log;b.log"]'`.
    /// </summary>
    public static string MergeFromPlayerLogs(string paths)
    {
        var line = new System.Text.RegularExpressions.Regex(
            // "stage:" or "stages:" (the player prints both forms; the plural lines were skipped before 2026-12-10).
            @"Uploaded shader variant to the GPU driver: (.+?) \(instance [^)]*\), pass: (.+?), stages?: .+?, keywords (.+?), time:");
        var collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(Path);
        int before = collection.variantCount, read = 0, unknown = 0;
        var seen = new HashSet<string>();
        foreach (string path in paths.Split(';'))
        {
            foreach (string text in System.IO.File.ReadLines(path.Trim()))
            {
                System.Text.RegularExpressions.Match match = line.Match(text);
                if (!match.Success || !seen.Add(match.Groups[1].Value + "|" + match.Groups[2].Value + "|" + match.Groups[3].Value))
                {
                    continue;
                }

                read++;
                Shader shader = Shader.Find(match.Groups[1].Value);
                if (shader == null)
                {
                    unknown++;
                    continue;
                }

                string[] keywords = match.Groups[3].Value == "<no keywords>"
                    ? new string[0]
                    : match.Groups[3].Value.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                var pass = match.Groups[2].Value.StartsWith("<Unnamed Pass")
                    ? UnityEngine.Rendering.PassType.ScriptableRenderPipelineDefaultUnlit
                    : UnityEngine.Rendering.PassType.ScriptableRenderPipeline;
                try
                {
                    collection.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords));
                }
                catch (System.ArgumentException)
                {
                    // Not a variant of that pass type (a built-in's own pass): the player made it, the collection can't hold it.
                }
            }
        }

        EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssetIfDirty(collection);
        return $"read {read} variants ({unknown} shaders not found): {before} -> {collection.variantCount} variants, {collection.shaderCount} shaders";
    }

    public static string Save()
    {
        string count = Count();
        if (count.StartsWith("0 shaders"))
        {
            return "nothing recorded (saving clears the tracking): not overwriting " + Path;
        }

        typeof(ShaderUtil).GetMethod("SaveCurrentShaderVariantCollection", Hidden).Invoke(null, new object[] { Path });
        AssetDatabase.ImportAsset(Path);
        var collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(Path);
        int added = AddFromMaterials(collection);
        EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssetIfDirty(collection);
        var settings = AssetDatabase.LoadAssetAtPath<RenderingSettings>("Assets/_Project/Resources/RenderingSettings.asset");
        var so = new SerializedObject(settings);
        so.FindProperty("warmupVariants").objectReferenceValue = collection;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssetIfDirty(settings);
        return $"recorded {count}, added {added} from materials; {Path} holds {collection.shaderCount} shaders, {collection.variantCount} variants";
    }
}
