using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A build's paint change for Ctrl+Z, kept as the rectangle that changed (its weights before and after) instead of whole
/// paint textures: one path moved in the Haven changed a few dozen cells but recorded three 1024² textures, some 35 MB of
/// undo history a build. Undo flips <see cref="applied"/> back (it is the one recorded value); the handler then writes
/// "before" into the terrain, and Redo writes "after". The World Builder's stash is recorded on its own, so after either the
/// paint and what the stash says the builder last wrote agree.
/// </summary>
public sealed class PaintUndoStep : ScriptableObject
{
    // All the steps kept, at most this many bytes of weights: past it the oldest go (as Unity forgets its oldest undo).
    private const long MostKept = 512L * 1024 * 1024;

    [SerializeField] private TerrainData data;
    [SerializeField] private RectInt rect;
    [SerializeField] private int layers;
    [SerializeField] private float[] before;
    [SerializeField] private float[] after;
    [SerializeField] private long order;   // when it was made: overlapping steps are written in turn
    [SerializeField] private bool applied; // what Undo and Redo set
    [SerializeField] private bool shown;   // what the terrain holds now (never recorded)

    private static List<PaintUndoStep> kept; // oldest first; found again after a domain reload (the steps outlive it)

    private static List<PaintUndoStep> Kept
    {
        get
        {
            kept ??= Resources.FindObjectsOfTypeAll<PaintUndoStep>().OrderBy(s => s.order).ToList();
            kept.RemoveAll(s => s == null);
            return kept;
        }
    }

    /// <summary>How many steps are kept (for tests).</summary>
    internal static int KeptCount => Kept.Count;

    /// <summary>The bytes this step keeps for a change of that size (to weigh against recording whole textures).</summary>
    public static long Cost(RectInt rect, int layers) => (long)rect.width * rect.height * layers * sizeof(float) * 2;

    /// <summary>Keeps a paint change for undo: call before the new weights are written (as with Undo.RecordObject).</summary>
    public static void Record(TerrainData data, RectInt rect, float[,,] before, float[,,] after, string name)
    {
        // Recording anything throws the redo away: a step that was undone can never come back.
        foreach (PaintUndoStep undone in Kept.Where(s => !s.applied).ToList()) DropLater(undone);

        var step = CreateInstance<PaintUndoStep>();
        step.hideFlags = HideFlags.HideAndDontSave;
        step.data = data;
        step.rect = rect;
        step.layers = before.GetLength(2);
        step.before = Flatten(before);
        step.after = Flatten(after);
        step.order = Kept.Count > 0 ? Kept[Kept.Count - 1].order + 1 : 1;
        step.shown = true; // set before recording: only "applied" is a change Undo knows of
        Undo.RecordObject(step, name);
        step.applied = true;
        Kept.Add(step);

        long total = Kept.Sum(s => Cost(s.rect, s.layers));
        while (total > MostKept && Kept.Count > 1)
        {
            total -= Cost(Kept[0].rect, Kept[0].layers);
            DropLater(Kept[0]);
        }
    }

    // Out of the list now, destroyed once the build is over: Undo.ClearUndo on anything ends the builder's pending
    // records by changes, and what it changed after (a build's trees, after an undo) was never recorded.
    private static readonly List<PaintUndoStep> dropping = new List<PaintUndoStep>();

    private static void DropLater(PaintUndoStep step)
    {
        Kept.Remove(step);
        if (dropping.Count == 0) EditorApplication.delayCall += DropNow;
        dropping.Add(step);
    }

    private static void DropNow()
    {
        foreach (PaintUndoStep step in dropping.ToList()) if (step != null) Drop(step);
        dropping.Clear();
    }

    /// <summary>Forgets the steps of one terrain (its ground was rebuilt from elsewhere: old paint must not come back on it).</summary>
    public static void Forget(TerrainData data)
    {
        foreach (PaintUndoStep step in Kept.Where(s => s.data == data).ToList()) Drop(step);
    }

    [InitializeOnLoadMethod]
    private static void Hook()
    {
        Undo.undoRedoEvent -= OnUndoRedo;
        Undo.undoRedoEvent += OnUndoRedo;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened -= OnSceneOpened;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += OnSceneOpened;
        UnityEditor.SceneManagement.EditorSceneManager.newSceneCreated -= OnNewScene;
        UnityEditor.SceneManagement.EditorSceneManager.newSceneCreated += OnNewScene;
    }

    // A scene opened on its own clears the undo history: no step can be undone any more, so none is kept.
    private static void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode)
    {
        if (mode == UnityEditor.SceneManagement.OpenSceneMode.Single) ForgetAll();
    }

    private static void OnNewScene(UnityEngine.SceneManagement.Scene scene, UnityEditor.SceneManagement.NewSceneSetup setup,
                                   UnityEditor.SceneManagement.NewSceneMode mode)
    {
        if (mode == UnityEditor.SceneManagement.NewSceneMode.Single) ForgetAll();
    }

    private static void ForgetAll()
    {
        foreach (PaintUndoStep step in Kept.ToList()) Drop(step);
    }

    private static void Drop(PaintUndoStep step)
    {
        Kept.Remove(step);
        Undo.ClearUndo(step);
        DestroyImmediate(step);
    }

    private static void OnUndoRedo(in UndoRedoInfo info)
    {
        // Several steps can turn at once (one group, or a jump in the Undo History): an undo writes the newest first, so
        // where two overlap the older one's "before" is what stays; a redo the oldest first.
        IEnumerable<PaintUndoStep> turned = Kept.Where(s => s.applied != s.shown);
        foreach (PaintUndoStep step in (info.isRedo ? turned : turned.Reverse()).ToList())
        {
            step.Show(step.applied);
        }
    }

    private void Show(bool built)
    {
        shown = built;
        if (data == null || rect.xMax > data.alphamapWidth || rect.yMax > data.alphamapHeight)
        {
            return; // the terrain is gone or was re-made since: nothing to write into
        }

        float[] source = built ? after : before;
        int now = data.alphamapLayers;
        var weights = new float[rect.height, rect.width, now];
        if (now == layers)
        {
            System.Buffer.BlockCopy(source, 0, weights, 0, source.Length * sizeof(float));
        }
        else
        {
            // Layers were added or taken off since (a build that added one, undone or redone; layers only ever go on the
            // end): the first ones are this step's, and one it didn't have held nothing (a later step writes over it).
            int shared = Mathf.Min(now, layers);
            for (int cell = 0; cell < rect.width * rect.height; cell++)
            {
                for (int l = 0; l < shared; l++) weights[cell / rect.width, cell % rect.width, l] = source[cell * layers + l];
            }
        }

        data.SetAlphamaps(rect.x, rect.y, weights);
    }

    private static float[] Flatten(float[,,] weights)
    {
        var flat = new float[weights.Length];
        System.Buffer.BlockCopy(weights, 0, flat, 0, weights.Length * sizeof(float));
        return flat;
    }
}
