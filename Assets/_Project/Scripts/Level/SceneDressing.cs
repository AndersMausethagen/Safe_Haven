using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Scenery added to a scene as it loads, from data instead of the scene file (Resources/Scene Dressing.asset): props, a footbridge,
/// stepping stones, butterflies over a meadow. For dressing a scene whose file is better left alone (the Haven's carries the
/// player's world and is edited rarely), and for scenery that is only looked at: nothing placed here is saved, gathered or baked
/// into a NavMesh, so give it nothing to pick up. Placed by <see cref="Step"/>, one of the scene's setup steps (SceneTransition),
/// under a "Scene Dressing" root in that scene, before the scene's own light and ground are worked out.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/World/Scene Dressing")]
public sealed class SceneDressing : ScriptableObject
{
    public const string ResourcePath = "Scene Dressing";
    public const string RootName = "Scene Dressing";

    [Serializable]
    public sealed class Placement
    {
        public GameObject prefab;
        public Vector3 position;
        public Vector3 rotation;
        public Vector3 scale = Vector3.one;
    }

    [Serializable]
    public sealed class ForScene
    {
        [Tooltip("The scene's name (not its path).")]
        public string scene;
        public List<Placement> placements = new List<Placement>();
    }

    [SerializeField] private List<ForScene> scenes = new List<ForScene>();

    public List<ForScene> Scenes => scenes;

    /// <summary>What is placed in the scene of this name (empty when nothing).</summary>
    public IReadOnlyList<Placement> For(string sceneName)
    {
        foreach (ForScene entry in scenes)
        {
            if (entry != null && entry.scene == sceneName)
            {
                return entry.placements;
            }
        }

        return Array.Empty<Placement>();
    }

    /// <summary>The setup step that dresses <paramref name="scene"/>, or null when the data has nothing for it.</summary>
    public static ISceneSetup StepFor(Scene scene)
    {
        var dressing = Resources.Load<SceneDressing>(ResourcePath);
        if (dressing == null || dressing.For(scene.name).Count == 0)
        {
            return null;
        }

        return new Step(dressing, scene);
    }

    /// <summary>Places the scene's dressing under a root of its own in that scene (once: a root already there is left as it is).</summary>
    public sealed class Step : ISceneSetup
    {
        private readonly SceneDressing dressing;
        private readonly Scene scene;

        public Step(SceneDressing dressing, Scene scene)
        {
            this.dressing = dressing;
            this.scene = scene;
        }

        /// <summary>Before the scene's ground light (SceneGroundLight, 50), so the props are in place when it is worked out.</summary>
        public int SetupOrder => 5;

        public IEnumerator Setup()
        {
            Place(dressing, scene);
            yield break;
        }
    }

    /// <summary>Places what the data has for the scene; returns the root (null when nothing, or it was placed already).</summary>
    public static GameObject Place(SceneDressing dressing, Scene scene)
    {
        if (dressing == null || !scene.IsValid() || !scene.isLoaded)
        {
            return null;
        }

        foreach (GameObject existing in scene.GetRootGameObjects())
        {
            if (existing.name == RootName)
            {
                return null;
            }
        }

        IReadOnlyList<Placement> placements = dressing.For(scene.name);
        if (placements.Count == 0)
        {
            return null;
        }

        var root = new GameObject(RootName);
        SceneManager.MoveGameObjectToScene(root, scene);
        foreach (Placement placement in placements)
        {
            if (placement == null || placement.prefab == null)
            {
                continue;
            }

            GameObject made = Instantiate(placement.prefab, placement.position, Quaternion.Euler(placement.rotation), root.transform);
            made.name = placement.prefab.name;
            made.transform.localScale = placement.scale;
        }

        return root;
    }
}
