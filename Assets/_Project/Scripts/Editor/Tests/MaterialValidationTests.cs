using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Unity 6.7 validates a material as it is imported: its property drawers (a Toggle's float decides its keyword) and its inspector's
/// ValidateMaterial (URP 17.7 keeps <c>_EMISSION</c> only with the RealtimeDirectEmission flag). A material whose saved keywords
/// disagree loses them in memory, and the next save writes that: 12 glowing see-through materials and the Kitchen's snow went that
/// way on 2026-12-10. What the material should be is read from its file, since the copy in memory may already be validated; the
/// validation runs on a copy, so nothing is changed.
/// </summary>
public sealed class MaterialValidationTests
{
    [Test]
    public void EveryProjectMaterial_KeepsItsKeywordsThroughValidation()
    {
        // Unity takes the project's own inspector first when names repeat, and tries the name with "UnityEditor." in front too.
        Dictionary<string, Type> guiTypes = TypeCache.GetTypesDerivedFrom<ShaderGUI>().Where(t => !t.IsAbstract)
            .GroupBy(t => t.FullName)
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.Assembly.GetName().Name.StartsWith("Unity") ? 1 : 0).First());
        var guis = new Dictionary<Shader, ShaderGUI>();
        var offenders = new List<string>();
        int checkedCount = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Project" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!path.EndsWith(".mat") || material == null || material.shader == null)
            {
                continue;
            }

            if (!guis.TryGetValue(material.shader, out ShaderGUI gui))
            {
                string name = ShaderUtil.GetCurrentCustomEditor(material.shader) ?? "";
                gui = guiTypes.TryGetValue(name, out Type type) || guiTypes.TryGetValue("UnityEditor." + name, out type)
                    ? (ShaderGUI)Activator.CreateInstance(type)
                    : null;
                guis[material.shader] = gui;
            }

            HashSet<string> saved = SavedKeywords(path, out int savedQueue);
            string change = ChangeOnValidation(material, gui, saved, savedQueue >= 0 ? savedQueue : material.shader.renderQueue);
            if (change != null)
            {
                offenders.Add(path + ": " + change);
            }

            checkedCount++;
        }

        Assert.Greater(checkedCount, 100, "the project's materials were found");
        Assert.IsEmpty(offenders, "keywords a validation would change: set what decides them (the Toggle's float, or the emission flag "
                                  + "via MaterialEmission.Flags) so the look survives the next import");
    }

    [Test]
    public void TheCheck_CatchesTheTwoWaysMaterialsLostTheirLook()
    {
        var shader = Shader.Find("Safe Haven/Lit (See-Through)");
        Assert.IsNotNull(shader);
        var gui = (ShaderGUI)Activator.CreateInstance(TypeCache.GetTypesDerivedFrom<ShaderGUI>()
            .First(t => t.FullName == ShaderUtil.GetCurrentCustomEditor(shader)));
        var material = new Material(shader);
        try
        {
            material.SetColor("_EmissionColor", Color.white);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmission;
            Assert.IsNotNull(ChangeOnValidation(material, gui, Keywords(material), material.renderQueue), "Baked Emission alone: URP 17.7 drops the glow");

            material.globalIlluminationFlags = MaterialEmission.Flags(true);
            Assert.IsNull(ChangeOnValidation(material, gui, Keywords(material), material.renderQueue), "with the generators' flags the glow stays");

            material.SetFloat("_SeasonSnow", 0f);
            material.EnableKeyword("_SEASON_SNOW");
            Assert.IsNotNull(ChangeOnValidation(material, gui, Keywords(material), material.renderQueue), "a snow keyword its Toggle's float says is off");
        }
        finally
        {
            Object.DestroyImmediate(material);
        }
    }

    [Test]
    public void SavedKeywords_AreReadFromTheFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "SafeHaven MaterialValidationTests.mat");
        try
        {
            File.WriteAllText(path, "Material:\n  m_ValidKeywords:\n  - _EMISSION\n  - _SEASON_SNOW\n  m_InvalidKeywords: []\n"
                                    + "  m_CustomRenderQueue: 2450\n  m_SavedProperties:\n    m_Floats:\n    - _Cutoff: 0.5\n");
            CollectionAssert.AreEquivalent(new[] { "_EMISSION", "_SEASON_SNOW" }, SavedKeywords(path, out int queue));
            Assert.AreEqual(2450, queue);

            File.WriteAllText(path, "Material:\n  m_ShaderKeywords: _ALPHATEST_ON _NORMALMAP\n  m_CustomRenderQueue: -1\n");
            CollectionAssert.AreEquivalent(new[] { "_ALPHATEST_ON", "_NORMALMAP" }, SavedKeywords(path, out queue), "the older single-line form");
            Assert.AreEqual(-1, queue);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The keywords and custom render queue (-1: the shader's) the material file holds: the m_ValidKeywords and m_InvalidKeywords
    // lists, or the older m_ShaderKeywords line.
    private static HashSet<string> SavedKeywords(string path, out int customQueue)
    {
        var keywords = new HashSet<string>();
        customQueue = -1;
        bool inList = false;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.TrimEnd();
            if (inList && line.StartsWith("  - "))
            {
                keywords.Add(line.Substring(4).Trim());
                continue;
            }

            inList = line == "  m_ValidKeywords:" || line == "  m_InvalidKeywords:";
            if (line.StartsWith("  m_ShaderKeywords:"))
            {
                foreach (string keyword in line.Substring("  m_ShaderKeywords:".Length).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    keywords.Add(keyword);
                }
            }
            else if (line.StartsWith("  m_CustomRenderQueue:"))
            {
                int.TryParse(line.Substring("  m_CustomRenderQueue:".Length).Trim(), out customQueue);
            }
        }

        return keywords;
    }

    private static HashSet<string> Keywords(Material material) => new HashSet<string>(material.shaderKeywords);

    // What validating this material would change against the keywords and render queue it should have, or null when nothing.
    private static string ChangeOnValidation(Material material, ShaderGUI gui, HashSet<string> before, int queueBefore)
    {
        var copy = new Material(material);
        try
        {
            MaterialEditor.ApplyMaterialPropertyDrawers(copy);
            if (gui != null)
            {
                gui.ValidateMaterial(copy);
            }

            var after = new HashSet<string>(copy.shaderKeywords);
            bool Declared(string keyword) => material.shader.keywordSpace.FindKeyword(keyword).isValid;
            string[] lost = before.Where(k => !after.Contains(k) && Declared(k)).ToArray();
            string[] gained = after.Where(k => !before.Contains(k) && Declared(k)).ToArray();
            bool queue = copy.renderQueue != queueBefore;
            if (lost.Length == 0 && gained.Length == 0 && !queue)
            {
                return null;
            }

            return $"loses [{string.Join(", ", lost)}] gains [{string.Join(", ", gained)}]"
                   + (queue ? $" queue {queueBefore}->{copy.renderQueue}" : "");
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }
}
