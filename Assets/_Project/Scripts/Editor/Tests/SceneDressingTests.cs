using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Scenery from data (SceneDressing): placed in its scene as it loads, once, where the data says; and the Haven has some.</summary>
public sealed class SceneDressingTests
{
    [Test]
    public void ASceneIsDressed_FromItsData_Once()
    {
        var stone = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Vegetation/Safe Haven/Rocks/Lake Stone A.prefab");
        Assume.That(stone != null);
        var dressing = ScriptableObject.CreateInstance<SceneDressing>();
        // The test runner's own (untitled) scene: a new one can't be opened beside it.
        Scene scene = SceneManager.GetActiveScene();
        GameObject root = null;
        try
        {
            var entry = new SceneDressing.ForScene { scene = scene.name };
            entry.placements.Add(new SceneDressing.Placement { prefab = stone, position = new Vector3(3f, 1f, -2f), rotation = new Vector3(0f, 90f, 0f), scale = Vector3.one * 2f });
            dressing.Scenes.Add(entry);

            root = SceneDressing.Place(dressing, scene);
            Assert.IsNotNull(root, "dressed");
            Assert.AreEqual(scene, root.scene, "in its own scene");
            Assert.AreEqual(1, root.transform.childCount);
            Transform placed = root.transform.GetChild(0);
            Assert.AreEqual(new Vector3(3f, 1f, -2f), placed.position);
            Assert.AreEqual(2f, placed.localScale.x, 1e-4f);
            Assert.IsNull(SceneDressing.Place(dressing, scene), "not twice");
            Assert.AreEqual(0, dressing.For("Some Other Scene").Count, "nothing for a scene it doesn't name");
        }
        finally
        {
            if (root != null) Object.DestroyImmediate(root);
            Object.DestroyImmediate(dressing);
        }
    }

    [Test]
    public void TheHaven_HasItsFootbridge_StonesAndButterflies()
    {
        var data = Resources.Load<SceneDressing>(SceneDressing.ResourcePath);
        Assert.IsNotNull(data, "Resources/Scene Dressing.asset");
        var haven = data.For("SafeHaven");
        Assert.Greater(haven.Count, 2);
        bool bridge = false, flies = false;
        foreach (SceneDressing.Placement p in haven)
        {
            Assert.IsNotNull(p.prefab, "every placement has its prefab");
            bridge |= p.prefab.name == "Haven Footbridge";
            flies |= p.prefab.GetComponent<MeadowFluff>() != null;
            Assert.IsNull(p.prefab.GetComponentInChildren<ResourceNode>(), p.prefab.name + ": scenery only, nothing to gather (it isn't saved)");
        }

        Assert.IsTrue(bridge && flies);
    }
}
