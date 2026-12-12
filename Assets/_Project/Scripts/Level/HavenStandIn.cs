using UnityEngine;

/// <summary>
/// What stands in for the Haven while a prototype of it is played in the editor (HavenPrototypePlay): the scene that counts as home, with
/// the atlas and the tree remaps its changed ground needs. Nothing is set in a build, where home is the Haven's own scene.
/// </summary>
public static class HavenStandIn
{
    public static string Scene { get; private set; }
    public static WorldAtlas Atlas { get; private set; }
    public static TerrainTreeRemaps Trees { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Clear();

    public static void Set(string scene, WorldAtlas atlas, TerrainTreeRemaps trees)
    {
        Scene = scene;
        Atlas = atlas;
        Trees = trees;
    }

    public static void Clear() => Set(null, null, null);

    /// <summary>True for the scene the Haven is: its own, or the one that stands in for it.</summary>
    public static bool IsHome(string sceneName) => sceneName == Territory.HomeScene || (Scene != null && sceneName == Scene);
}
