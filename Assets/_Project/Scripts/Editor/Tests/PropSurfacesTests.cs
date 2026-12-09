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
            // The stone variants (2026-12-09): the same rock, its own colour and normal kept, under each variant's stone.
            foreach (PropStoneVariants.Variant variant in PropStoneVariants.Variants)
            {
                Material surface = materials.FirstOrDefault(m => m.name == $"{name} ({variant.Surface})");
                Assert.IsNotNull(surface, $"{name}: its {variant.Surface} surface");
                Assert.AreEqual(own.GetTexture("_BaseMap"), surface.GetTexture("_BaseMap"), $"{surface.name}: the prop's own colour map");
                Assert.AreEqual(own.GetTexture("_BumpMap"), surface.GetTexture("_BumpMap"), $"{surface.name}: the prop's own normal map");
                if (!variant.OnOwnLook)
                {
                    Assert.AreEqual(variant.Color, AssetDatabase.GetAssetPath(surface.GetTexture("_L1Color")), $"{surface.name}: its stone's colour");
                    Assert.AreEqual(variant.Mask, AssetDatabase.GetAssetPath(surface.GetTexture("_L1MetallicGloss")), $"{surface.name}: its stone's mask");
                    Assert.Greater(surface.GetFloat("_L1Amount"), 0f, $"{surface.name}: the stone layer on");
                    Assert.Greater(surface.GetFloat("_L1AntiTiling"), 0f, $"{surface.name}: the stone's repetition hidden");
                }

                Assert.AreEqual(1f, surface.GetFloat("_LayerShiftPerCopy"), $"{surface.name}: copies side by side differ");
            }

            // Heavy Moss grows more moss than the rock's own look; Shore's algae keep to a band at the rock's foot.
            Material heavy = materials.First(m => m.name == $"{name} ({PropStoneVariants.HeavyMossSurface})");
            Assert.Greater(MossAmount(heavy), MossAmount(own), $"{heavy.name}: more moss than {name}");
            Material shore = materials.First(m => m.name == $"{name} ({PropStoneVariants.ShoreSurface})");
            PropStoneVariants.StoneContext model = PropStoneVariants.Context(folder, name);
            float below = shore.GetFloat("_L2Below");
            Assert.Greater(shore.GetFloat("_L2BelowFade"), 0f, $"{shore.name}: the algae band on (a fade of 0 grows them everywhere)");
            Assert.AreEqual(PropStoneVariants.MossColor, AssetDatabase.GetAssetPath(shore.GetTexture("_L2Color")), $"{shore.name}: the algae");
            Assert.That(below, Is.GreaterThan(model.ModelBottom).And.LessThan(model.ModelBottom + model.ModelHeight * 0.5f),
                $"{shore.name}: the algae band within the rock's lower half");
            // The creases darkened on the rock and every surface of it (Darken Rock Creases, run with the surfaces after an ingest).
            foreach (Material surface in materials.Where(m => m == own || m.name.StartsWith(name + " (") && m.GetTexture("_BaseMap") == own.GetTexture("_BaseMap")))
            {
                Assert.Greater(surface.GetFloat("_CavityDarken") + surface.GetFloat("_OcclusionDarken"), 0f, $"{surface.name}: its creases darkened");
            }
        }

        Assert.Greater(rocks, 10, "generated rocks found");
    }

    private static float MossAmount(Material material) =>
        new[] { "_L1", "_L2" }.Where(l => AssetDatabase.GetAssetPath(material.GetTexture(l + "Color")) == PropStoneVariants.MossColor)
            .Select(l => material.GetFloat(l + "Amount")).DefaultIfEmpty(0f).Max();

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

    [Test]
    public void Mixed_DrawsOnlyFromTheTickedSurfaces_AndAsMadeWhenNoneOfThemFit()
    {
        string[] choices = { PropSurfaces.AsMade, "Realistic", "Frost", "Scorched", "Shore" };
        var mix = new System.Collections.Generic.HashSet<string> { "Realistic", "Frost" };
        var drawn = new System.Collections.Generic.HashSet<string>();
        Random.InitState(9);
        for (int i = 0; i < 200; i++)
        {
            drawn.Add(PropSurfaces.Pick(PropSurfaces.Mixed, choices, mix));
        }

        CollectionAssert.AreEquivalent(mix, drawn, "both ticked ones come up, and nothing else");
        Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.Pick(PropSurfaces.Mixed, choices, new[] { "Marsh" }), "none of the ticked fit this prop");
        CollectionAssert.DoesNotContain(PropSurfaces.DefaultMix, "Scorched", "the story looks are not mixed in until ticked");
    }

    [Test]
    public void TheInspectorsSurfaceList_HasEveryStoneVariant()
    {
        CollectionAssert.IsSubsetOf(PropStoneVariants.Variants.Select(v => v.Surface).ToArray(), PropSurfaces.Known);
        Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.Known[0], "As made (empty) first");
    }

    // The UX review: As made, Original and Grey Stone read as three looks, while As made is one of the other two.
    [Test]
    public void AsMade_SaysWhichSurfaceThatIs()
    {
        var rock = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        string label = PropSurfaces.AsMadeLabel(new[] { rock });
        string[] others = PropSurfaces.Choices(new[] { rock });
        Assert.That(label, Is.EqualTo($"{PropSurfaces.AsMade} ({PropSurfaces.StoneSurface})").Or.EqualTo($"{PropSurfaces.AsMade} ({PropSurfaces.OriginalSurface})"));
        string named = label.Substring(PropSurfaces.AsMade.Length + 2).TrimEnd(')');
        CollectionAssert.DoesNotContain(others, named, "what it wears as made is not offered again as another surface");
        CollectionAssert.Contains(others, named == PropSurfaces.StoneSurface ? PropSurfaces.OriginalSurface : PropSurfaces.StoneSurface);

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.AsMadeLabel(new[] { cube }), "nothing to say for a prop without surfaces");
        }
        finally
        {
            Object.DestroyImmediate(cube);
        }
    }

    // The names review: a label checking only the first props said "As made (Grey Stone)" over a selection whose 60th prop
    // wears Original as made, and Apply then switched that one too.
    [Test]
    public void AsMade_IsPlainWhenTheProps_Disagree_HoweverFarDownTheOtherIs()
    {
        GameObject stone = null, original = null;
        foreach (string folder in System.IO.Directory.GetDirectories(PropMapImport.PropsRoot).Select(d => d.Replace('\\', '/')))
        {
            string name = System.IO.Path.GetFileName(folder);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{name}.prefab")
                         ?? AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault();
            if (prefab == null) continue;
            string label = PropSurfaces.AsMadeLabel(new[] { prefab });
            if (stone == null && label == $"{PropSurfaces.AsMade} ({PropSurfaces.StoneSurface})") stone = prefab;
            if (original == null && label == $"{PropSurfaces.AsMade} ({PropSurfaces.OriginalSurface})") original = prefab;
            if (stone != null && original != null) break;
        }

        Assume.That(stone != null && original != null, "a prop of each kind as made");
        Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.AsMadeLabel(new[] { stone, original }));
        Assert.AreEqual(PropSurfaces.AsMade, PropSurfaces.AsMadeLabel(Enumerable.Repeat(stone, 60).Append(original)),
                        "the one that differs is the 61st");
        Assert.AreEqual($"{PropSurfaces.AsMade} ({PropSurfaces.StoneSurface})", PropSurfaces.AsMadeLabel(Enumerable.Repeat(stone, 61)));
    }
}
