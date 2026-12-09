using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

/// <summary>
/// Saves scenes with bent wall sections' own meshes (<see cref="BendAlongLine"/>): their bends are taken off while a scene is
/// saved and put back after, so no bent copy (made each time a piece is enabled, never an asset) is written into the scene or
/// left as a prefab override.
/// </summary>
[InitializeOnLoad]
public static class BendAlongLineSaving
{
    private static readonly List<BendAlongLine> off = new List<BendAlongLine>();

    static BendAlongLineSaving()
    {
        EditorSceneManager.sceneSaving += Saving;
        EditorSceneManager.sceneSaved += Saved;
    }

    private static void Saving(Scene scene, string path)
    {
        foreach (BendAlongLine bend in BendAlongLine.Live.Where(b => b != null && b.gameObject.scene == scene).ToList())
        {
            bend.Unbend();
            off.Add(bend);
        }
    }

    private static void Saved(Scene scene)
    {
        for (int i = off.Count - 1; i >= 0; i--)
        {
            if (off[i] == null)
            {
                off.RemoveAt(i);
            }
            else if (off[i].gameObject.scene == scene)
            {
                off[i].Bend();
                off.RemoveAt(i);
            }
        }
    }
}
