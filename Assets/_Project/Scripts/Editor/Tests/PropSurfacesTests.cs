using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A generated rock can be put down in another surface without a copy of its model (the user, 2026-12-07: "variation of the
/// same model, but with just the two different materials ... so we easily can choose which version we want in world builder"):
/// the placed instance overrides only its renderers' material, and As made takes the override away again.
/// </summary>
public sealed class PropSurfacesTests
{
    private const string Prefab = PropMapImport.PropsRoot + "Crag Chunk/Crag Chunk C.prefab";

    [Test]
    public void EveryGeneratedRock_HasItsOtherSurface_OnItsOwnMaps()
    {
        var reference = AssetDatabase.LoadAssetAtPath<Material>(PropSurfaces.StoneReference);
        int rocks = 0;
        foreach (string folder in System.IO.Directory.GetDirectories(PropMapImport.PropsRoot).Select(d => d.Replace('\\', '/')))
        {
            string name = System.IO.Path.GetFileName(folder);
            Material[] materials = PropMapImport.Materials(folder).ToArray();
            Material own = materials.FirstOrDefault(m => m.name == name);
            if (own == null || PrefabCatalog.CategoryOf($"{folder}/{name}.prefab", name) != PrefabCatalog.Categories[0]
                || own.GetTexture("_EmissionMap") != null
                || !PropSurfaces.WearsStone(own, reference) && (own.GetFloat("_L2Amount") > 0f || !PropSurfaces.StoneSets.Contains(PropSurfaces.SetOf(name))))
            {
                continue;
            }

            rocks++;
            string wanted = PropSurfaces.WearsStone(own, reference) ? PropSurfaces.OriginalSurface : PropSurfaces.StoneSurface;
            Material other = materials.FirstOrDefault(m => m.name == $"{name} ({wanted})");
            Assert.IsNotNull(other, $"{name}: its {wanted} surface");
            Assert.AreEqual(own.GetTexture("_BaseMap"), other.GetTexture("_BaseMap"), $"{name} ({wanted}): the prop's own colour map");
            Assert.AreEqual(own.GetTexture("_BumpMap"), other.GetTexture("_BumpMap"), $"{name} ({wanted}): the prop's own normal map");
            Assert.AreEqual(wanted == PropSurfaces.StoneSurface, PropSurfaces.WearsStone(other, reference), $"{name} ({wanted}): the stone layer");
            // The realistic stones (2026-12-09): the same rock under the realistic stone's maps, its own colour and normal kept.
            foreach (var (surfaceName, colorFile) in new[] { (PropSurfaces.RealisticSurface, "Realistic Stone_Color.png"),
                (PropSurfaces.RealisticBrownSurface, "Realistic Stone Brown_Color.png") })
            {
                Material realistic = materials.FirstOrDefault(m => m.name == $"{name} ({surfaceName})");
                Assert.IsNotNull(realistic, $"{name}: its {surfaceName} surface");
                Assert.AreEqual(own.GetTexture("_BaseMap"), realistic.GetTexture("_BaseMap"), $"{realistic.name}: the prop's own colour map");
                Assert.AreEqual(own.GetTexture("_BumpMap"), realistic.GetTexture("_BumpMap"), $"{realistic.name}: the prop's own normal map");
                Assert.AreEqual(PropSurfaces.RealisticFolder + colorFile, AssetDatabase.GetAssetPath(realistic.GetTexture("_L1Color")),
                    $"{realistic.name}: its stone's colour");
                Assert.AreEqual(PropSurfaces.RealisticFolder + "Realistic Stone_Mask.png", AssetDatabase.GetAssetPath(realistic.GetTexture("_L1MetallicGloss")),
                    $"{realistic.name}: the realistic stone's mask");
                Assert.Greater(realistic.GetFloat("_L1Amount"), 0f, $"{realistic.name}: the stone layer on");
            }
            // The creases darkened on the rock and every surface of it (Darken Rock Creases, run with the surfaces after an ingest).
            foreach (Material surface in materials.Where(m => m == own || m.name.StartsWith(name + " (") && m.GetTexture("_BaseMap") == own.GetTexture("_BaseMap")))
            {
                Assert.Greater(surface.GetFloat("_CavityDarken") + surface.GetFloat("_OcclusionDarken"), 0f, $"{surface.name}: its creases darkened");
            }
        }

        Assert.Greater(rocks, 10, "generated rocks found");
    }

    [Test]
    public void APlacedRock_ChangesSurface_AndGoesBackToItsPrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        Assert.IsNotNull(prefab, Prefab);
        CollectionAssert.Contains(PropSurfaces.Choices(new[] { prefab }), PropSurfaces.OriginalSurface);

        Scene scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Material own = placed.GetComponentInChildren<MeshRenderer>().sharedMaterial;

            Assert.Greater(PropSurfaces.Apply(placed, PropSurfaces.OriginalSurface), 0, "renderers changed");
            Assert.AreEqual(PropSurfaces.OriginalSurface, PropSurfaces.Current(placed));
            foreach (MeshRenderer renderer in placed.GetComponentsInChildren<MeshRenderer>(true))
            {
                Assert.AreEqual("Crag Chunk (Original)", renderer.sharedMaterial.name, renderer.name);
                Assert.AreEqual(prefab.GetComponentsInChildren<MeshFilter>(true).First(f => f.name == renderer.name).sharedMesh,
                    renderer.GetComponent<MeshFilter>().sharedMesh, $"{renderer.name}: the prefab's own mesh");
            }

            PropSurfaces.Apply(placed, PropSurfaces.AsMade);
            Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.Current(placed));
            Assert.AreEqual(own, placed.GetComponentInChildren<MeshRenderer>().sharedMaterial);
            Assert.IsFalse(PrefabUtility.GetPropertyModifications(placed)?.Any(m => m.propertyPath.StartsWith("m_Materials")) ?? false,
                "As made leaves no material override");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
