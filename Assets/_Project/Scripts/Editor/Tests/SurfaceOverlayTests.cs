using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>World Tools › Overlays › Prop surfaces: it marks the rocks near the view that can wear other surfaces, each in
/// the surface it wears now, and nothing else; every surface there is reads in a colour of its own. In the test runner's
/// own scene, far from anything.</summary>
public sealed class SurfaceOverlayTests
{
    private const string Prefab = PropMapImport.PropsRoot + "Crag Chunk/Crag Chunk C.prefab";
    private static readonly Vector3 Centre = new Vector3(9500f, 0f, 9500f);
    private readonly List<Object> made = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        // Only what a test made itself: never a real scene's scatter folder.
        TestCleanup.Destroy(made);
        made.Clear();
    }

    private GameObject Rock(Transform folder, Vector3 at)
    {
        var rock = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
        rock.transform.SetParent(folder, false);
        rock.transform.position = at;
        return rock;
    }

    [Test]
    public void TheRocksNearTheView_AreMarkedInTheSurfaceTheyWear()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        Assume.That(GameObject.Find(ScatterBrush.RootName), Is.Null);
        var palette = ScriptableObject.CreateInstance<ScatterPalette>();
        palette.name = "Surface Overlay Test";
        made.Add(palette);
        Transform folder = ScatterBrush.Folder(palette, true);
        made.Add(folder.parent.gameObject); // the scatter root, made here: the Assume above found none
        string other = PropSurfaces.Choices(new[] { AssetDatabase.LoadAssetAtPath<GameObject>(Prefab) }).First(c => c != PropSurfaces.AsMade);

        Rock(folder, Centre);
        Rock(folder, Centre + new Vector3(10f, 0f, 0f));
        GameObject switched = Rock(folder, Centre + new Vector3(0f, 0f, 20f));
        Assert.Greater(PropSurfaces.Apply(switched, other), 0, "worn in " + other);
        Rock(folder, Centre + new Vector3(300f, 0f, 0f)); // far from the view
        GameObject plain = GameObject.CreatePrimitive(PrimitiveType.Cube); // a prop with no other surface
        plain.transform.SetParent(folder, false);
        plain.transform.position = Centre + new Vector3(5f, 0f, 5f);

        SurfaceOverlay.Gather(SceneManager.GetActiveScene(), Centre, 120f);
        Assert.AreEqual(3, SurfaceOverlay.Marks.Count, "the three rocks near the view");
        Assert.AreEqual(2, SurfaceOverlay.Counts[PropSurfaces.AsMade]);
        Assert.AreEqual(1, SurfaceOverlay.Counts[other]);
        Assert.AreEqual(switched, SurfaceOverlay.Marks.Single(m => m.Surface == other).Prop);
    }

    [Test]
    public void EverySurface_ReadsInAColourOfItsOwn()
    {
        var names = new List<string> { PropSurfaces.OriginalSurface, PropSurfaces.StoneSurface };
        names.AddRange(PropStoneVariants.Variants.Select(v => v.Surface));
        Assert.AreEqual(new Color(0.75f, 0.75f, 0.75f), SurfaceOverlay.ColourOf(PropSurfaces.AsMade), "As made in grey");
        foreach (string name in names)
        {
            Color.RGBToHSV(SurfaceOverlay.ColourOf(name), out float hue, out _, out _);
            foreach (string next in names.Where(n => n != name))
            {
                Color.RGBToHSV(SurfaceOverlay.ColourOf(next), out float otherHue, out _, out _);
                float apart = Mathf.Abs(hue - otherHue);
                Assert.Greater(Mathf.Min(apart, 1f - apart) * 360f, 12f, $"{name} and {next} told apart");
            }
        }
    }
}
