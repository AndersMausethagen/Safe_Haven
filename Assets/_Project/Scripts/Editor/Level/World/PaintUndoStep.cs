using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A build's paint change for Ctrl+Z, kept as the rectangle that changed (its weights before and after) instead of whole
/// paint textures: one path moved in the Haven changed a few dozen cells but recorded three 1024² textures, some 35 MB of
/// undo history a build. Undo flips <see cref="applied"/> back (it is the one recorded value); the handler then writes
/// "before" into the terrain, and Redo writes "after". The World Builder's stash is recorded on its own, so after either the
/// paint and what the stash says the builder last wrote agree. A Biome Brush stroke keeps its plants' rectangle here too
/// (the detail layers it painted), in place of the whole terrain it recorded before (World Tools review round 3).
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
    [SerializeField] private RectInt detailRect;   // the plants' part, if any: these detail layers in this rectangle
    [SerializeField] private int[] detailLayers = new int[0];
    [SerializeField] private GameObject[] detailPlants = new GameObject[0]; // each layer's plant: found again by it, not by slot
    [SerializeField] private int[] detailBefore = new int[0];
    [SerializeField] private int[] detailAfter = new int[0];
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

    private long Bytes => Cost(rect, layers) + (long)(detailBefore?.Length ?? 0) * sizeof(int) * 2;

    /// <summary>Keeps a paint change for undo: call before the new weights are written (as with Undo.RecordObject).</summary>
    public static void Record(TerrainData data, RectInt rect, float[,,] before, float[,,] after, string name) =>
        Record(data, rect, before, after, default, null, null, null, name);

    /// <summary>The same with the plants changed too: <paramref name="detailBefore"/>[i] and <paramref name="detailAfter"/>[i]
    /// are detail layer <paramref name="detailIndices"/>[i] over <paramref name="detailArea"/>. The paint part may be null.
    /// Called once the change is made is fine as well: nothing is written until an undo or redo.</summary>
    public static void Record(TerrainData data, RectInt rect, float[,,] before, float[,,] after, RectInt detailArea, int[] detailIndices,
                              int[][,] detailBefore, int[][,] detailAfter, string name)
    {
        // Recording anything throws the redo away: a step that was undone can never come back.
        foreach (PaintUndoStep undone in Kept.Where(s => !s.applied).ToList()) DropLater(undone);

        var step = CreateInstance<PaintUndoStep>();
        step.hideFlags = HideFlags.HideAndDontSave;
        step.data = data;
        step.rect = rect;
        step.layers = before != null ? before.GetLength(2) : 0;
        step.before = before != null ? Flatten(before) : new float[0];
        step.after = after != null ? Flatten(after) : new float[0];
        if (detailIndices != null && detailIndices.Length > 0)
        {
            step.detailRect = detailArea;
            step.detailLayers = (int[])detailIndices.Clone();
            DetailPrototype[] prototypes = data.detailPrototypes;
            step.detailPlants = System.Array.ConvertAll(detailIndices, i => i >= 0 && i < prototypes.Length ? prototypes[i].prototype : null);
            step.detailBefore = Flatten(detailBefore);
            step.detailAfter = Flatten(detailAfter);
        }

        step.order = Kept.Count > 0 ? Kept[Kept.Count - 1].order + 1 : 1;
        step.shown = true; // set before recording: only "applied" is a change Undo knows of
        Undo.RecordObject(step, name);
        step.applied = true;
        Kept.Add(step);

        long total = Kept.Sum(s => s.Bytes);
        while (total > MostKept && Kept.Count > 1)
        {
            total -= Kept[0].Bytes;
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
        if (data == null)
        {
            return; // the terrain is gone
        }

        ShowDetails(built);
        EditorUtility.SetDirty(data); // what is undone is saved undone
        if (layers == 0 || rect.xMax > data.alphamapWidth || rect.yMax > data.alphamapHeight)
        {
            return; // no paint in this step, or the terrain was re-made since: nothing to write into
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
            // Layers were added or taken off since (a build that added one, undone or redone; layers go on the end, or a full
            // terrain's new ground takes an unpainted slot whose channel held nothing: TerrainLayerSlots): the first ones are
            // this step's, and one it didn't have held nothing (a later step writes over it).
            int shared = Mathf.Min(now, layers);
            for (int cell = 0; cell < rect.width * rect.height; cell++)
            {
                for (int l = 0; l < shared; l++) weights[cell / rect.width, cell % rect.width, l] = source[cell * layers + l];
            }
        }

        data.SetAlphamaps(rect.x, rect.y, weights);
    }

    private void ShowDetails(bool built)
    {
        int cells = detailRect.width * detailRect.height;
        if (detailLayers == null || detailLayers.Length == 0 || detailRect.xMax > data.detailWidth || detailRect.yMax > data.detailHeight)
        {
            return;
        }

        int[] source = built ? detailAfter : detailBefore;
        DetailPrototype[] prototypes = data.detailPrototypes;
        for (int i = 0; i < detailLayers.Length; i++)
        {
            // The plant's layer now: a plant taken off the terrain since moves the later ones down a slot.
            GameObject plant = detailPlants != null && i < detailPlants.Length ? detailPlants[i] : null;
            int index = plant != null ? System.Array.FindIndex(prototypes, p => p.prototype == plant) : detailLayers[i];
            if (index < 0 || index >= prototypes.Length) continue; // that plant is gone from the terrain
            var layer = new int[detailRect.height, detailRect.width];
            System.Buffer.BlockCopy(source, i * cells * sizeof(int), layer, 0, cells * sizeof(int));
            data.SetDetailLayer(detailRect.x, detailRect.y, index, layer);
        }
    }

    private static int[] Flatten(int[][,] layers)
    {
        int cells = layers.Length > 0 ? layers[0].Length : 0;
        var flat = new int[cells * layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            System.Buffer.BlockCopy(layers[i], 0, flat, i * cells * sizeof(int), cells * sizeof(int));
        }

        return flat;
    }

    private static float[] Flatten(float[,,] weights)
    {
        var flat = new float[weights.Length];
        System.Buffer.BlockCopy(weights, 0, flat, 0, weights.Length * sizeof(float));
        return flat;
    }
}
