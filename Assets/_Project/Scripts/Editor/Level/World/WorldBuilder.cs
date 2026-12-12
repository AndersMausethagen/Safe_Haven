using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using Unity.AI.Navigation.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the world from its <see cref="WorldFeature"/>s (see Docs/LevelDesign.md, "World Builder"). It watches the
/// features and the terrains: when a spline or a setting changes, a feature is deleted, or the ground under one is
/// sculpted by hand, it rebuilds the terrains concerned shortly after (not while the mouse is held).
///
/// A build is non-destructive: every terrain cell a feature touches keeps its ground from before any feature in the
/// terrain's <see cref="WorldTerrainStash"/>, so each build starts again from that ground (hand edits made since the last
/// build are taken into it), applies the features in order (heights, then paint, grass and trees), puts back the
/// ground where no feature reaches any more, then regenerates the features' objects. A build joins the undo step of
/// the edit that caused it, so one undo takes back both (and the builder then has nothing to rebuild).
/// </summary>
[InitializeOnLoad]
public static class WorldBuilder
{
    private const float HeightTolerance = 2.5e-5f; // normalised: under one step of the heightmap
    // Unity keeps a terrain's heights as whole steps of 1/32766 (not 1/65535): compared in finer steps, a height worked out again
    // and the same height read back differed by a step, and every cell of the Haven looked changed.
    private const float HeightSteps = 32766f;
    private const float PaintTolerance = 2.5f / 255f;
    private const double Delay = 0.35;
    private const double HandEditDelay = 0.8;

    private static double dueAt = -1;
    private static int triggerGroup = -1; // the undo group of the edit that scheduled the build
    private static double ignoreTerrainUntil;
    private static readonly HashSet<Terrain> handEdited = new HashSet<Terrain>();
    private static readonly List<(UnityEngine.SceneManagement.Scene scene, Rect area)> handEditedAreas = new List<(UnityEngine.SceneManagement.Scene, Rect)>();

    public static bool Building { get; private set; }

    /// <summary>A build waits to run (scheduled, not yet started).</summary>
    public static bool BuildDue => dueAt >= 0;

    private const string PausedKey = "SafeHaven.WorldBuilder.Paused";

    /// <summary>Automatic builds wait while this is on (kept through script reloads, not between Editor sessions): for a
    /// change that would otherwise rebuild a world the moment the scripts reload. Build Now still builds.</summary>
    public static bool Paused
    {
        get => SessionState.GetBool(PausedKey, false);
        set => SessionState.SetBool(PausedKey, value);
    }

    /// <summary>What the last build did, for the World Terrain Inspector.</summary>
    public static string LastReport { get; private set; } = "";

    // When the user last changed something the world is built from (a feature, a spline, a terrain stroke): a build that
    // finds many features changed long after any such edit is a fingerprint drift, not work (the review's A3).
    private static double lastGestureAt = -100;
    private const double GestureWindow = 8.0;
    private const int StormFeatures = 8;

    /// <summary>Why the last build check paused: the features that looked changed with nobody editing, and what differed.</summary>
    public static string StormReport { get; private set; } = "";

    // The first seconds after a script reload or a scene opening are no one's edits, whatever fires: the Splines package
    // works its auto-smooth knots out again then and tells of every spline as changed. Taken for gestures, they let a drift
    // of every cliff's fingerprint (12-09, a cliff setting's new default) rebuild 76 cliffs twice past the storm guard.
    private const double LoadSettle = 5.0;
    private static double settlingUntil = EditorApplication.timeSinceStartup + LoadSettle;

    private static void NoteGesture(bool asked = false)
    {
        double now = EditorApplication.timeSinceStartup;
        if (asked || now >= settlingUntil)
        {
            lastGestureAt = now;
        }
    }

    static WorldBuilder()
    {
        // A feature's OnValidate runs on edits but also as a scene opens, after a reload and when the hashing pass makes its
        // hidden defaults holder: none of those is the user editing, so it only schedules a build (a real edit is noted by
        // its Inspector change, spline change or stroke). Otherwise a reload that changed every fingerprint looked like work
        // just done, and the storm guard let the whole Haven rebuild (World Tools review 2026-12-09, 1).
        WorldFeature.Edited += feature =>
        {
            if (feature != null && (feature.hideFlags & HideFlags.DontSave) == 0)
            {
                Schedule(Delay);
            }
        };
        Spline.Changed += OnSplineChanged;
        TerrainCallbacks.heightmapChanged += OnHeightmapChanged;
        // Only changes to the world's features schedule a build: any hierarchy change anywhere used to, so a scene
        // load, a test or a dragged-in prop set off a build (and left the scene asking to be saved).
        EditorApplication.hierarchyChanged += OnHierarchyChanged;
        ObjectChangeEvents.changesPublished += OnChangesPublished;
        EditorApplication.update += Tick;
        UnityEditor.SceneManagement.EditorSceneManager.sceneSaving += SaveTerrainsWithScene;
        UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += NoteUnsavedTerrains;
        UnityEditor.SceneManagement.EditorSceneManager.sceneClosed += ForgetUnsavedTerrains;
        Undo.undoRedoPerformed += OnUndoRedo;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (_, _) => settlingUntil = EditorApplication.timeSinceStartup + LoadSettle;
    }

    // A world's heights, paint and ground stash are assets beside its scene: written as the scene is saved, so the two are
    // always saved together, and a scene left unsaved (or reverted) leaves its terrain as it was too (the review's A4: they
    // were written on every build, tens of MB, and a scene left unsaved then disagreed with its terrain).
    private static void SaveTerrainsWithScene(UnityEngine.SceneManagement.Scene scene, string path)
    {
        savingWithScene = true;
        try
        {
            foreach ((UnityEngine.SceneManagement.Scene of, Object asset) in TerrainAssets())
            {
                if (of == scene)
                {
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
            }
        }
        finally
        {
            savingWithScene = false;
        }
    }

    /// <summary>The terrain assets kept with their scene, and the scene of each: every world's TerrainData and ground stash, and
    /// every overpass deck's own TerrainData (a tile of its own, with no WorldTerrain: the 12-11 review's 1).</summary>
    internal static IEnumerable<(UnityEngine.SceneManagement.Scene scene, Object asset)> TerrainAssets()
    {
        foreach (WorldTerrain world in Object.FindObjectsByType<WorldTerrain>(FindObjectsInactive.Include))
        {
            if (world == null)
            {
                continue;
            }

            if (world.TryGetComponent(out Terrain terrain) && terrain.terrainData != null)
            {
                yield return (world.gameObject.scene, terrain.terrainData);
            }

            if (world.Stash != null)
            {
                yield return (world.gameObject.scene, world.Stash);
            }
        }

        foreach (OverpassDeck deck in Object.FindObjectsByType<OverpassDeck>(FindObjectsInactive.Include))
        {
            if (deck != null && deck.TryGetComponent(out Terrain terrain) && terrain.terrainData != null)
            {
                yield return (deck.gameObject.scene, terrain.terrainData);
            }
        }
    }

    private static bool savingWithScene;
    private static readonly List<Object> closingUnsaved = new List<Object>();

    // A scene closed without saving (Don't Save, or another opened over it) leaves its terrain and stash changed in memory
    // with no scene left to hold them back: the next save wrote them, ahead of the scene again. They are read again from
    // disk once it is closed (the review of 12-09's fixes, 5).
    internal static void NoteUnsavedTerrains(UnityEngine.SceneManagement.Scene scene, bool removing)
    {
        if (!scene.isDirty || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        foreach ((UnityEngine.SceneManagement.Scene of, Object asset) in TerrainAssets())
        {
            if (of == scene)
            {
                closingUnsaved.Add(asset);
            }
        }
    }

    internal static void ForgetUnsavedTerrains(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (Object asset in closingUnsaved)
        {
            if (asset != null && AssetDatabase.Contains(asset) && EditorUtility.IsDirty(asset))
            {
                Resources.UnloadAsset(asset); // its next use loads it from disk, as saved with the scene
            }
        }

        closingUnsaved.Clear();
    }

    /// <summary>The paths of a save that may be written now: a world's terrain and stash wait for their scene while that
    /// scene has unsaved changes (any other tool's SaveAssets, or File > Save Project, wrote them ahead of it, and reverting
    /// or not saving the scene then left the terrain disagreeing with it: the 12-09 review's 6). A scene without unsaved
    /// changes lets them through, so nothing is left unsaved at quit.</summary>
    internal static string[] HoldBackTerrains(string[] paths)
    {
        if (savingWithScene || paths == null || paths.Length == 0)
        {
            return paths;
        }

        HashSet<string> held = null;
        foreach ((UnityEngine.SceneManagement.Scene scene, Object asset) in TerrainAssets())
        {
            if (!scene.IsValid() || !scene.isDirty || System.Array.IndexOf(paths, scene.path) >= 0)
            {
                continue;
            }

            held ??= new HashSet<string>();
            held.Add(AssetDatabase.GetAssetPath(asset));
        }

        return held == null ? paths : paths.Where(p => !held.Contains(p)).ToArray();
    }

    /// <summary>Builds <paramref name="feature"/> again at the next build, though its fingerprint is as built (its hand
    /// edits were cleared: they are not part of it).</summary>
    /// <summary>Goes up whenever the build records change (a build, Take as built, Rebuild): World Tools asks again then
    /// which features wait for a build.</summary>
    public static int RecordsVersion { get; private set; }

    public static void Rebuild(WorldFeature feature, bool schedule = true)
    {
        RecordsVersion++;
        foreach (WorldTerrain world in Object.FindObjectsByType<WorldTerrain>(FindObjectsInactive.Exclude))
        {
            List<WorldTerrain.Built> records = world.BuiltFeatures;
            for (int r = 0; r < records.Count; r++)
            {
                if (records[r].feature != feature)
                {
                    continue;
                }

                Undo.RecordObject(world, "Rebuild " + feature.name);
                WorldTerrain.Built built = records[r];
                built.hash = "";
                records[r] = built;
                EditorUtility.SetDirty(world);
            }
        }

        if (schedule)
        {
            Schedule(0.05);
        }
    }

    // An undo or redo is the user's: noted as an edit. The ground's own undo can be gone while the features' is not (ending
    // a sculpt session clears the terrain's undo): undoing a knot move then put the feature and its build record back but not
    // the heights, and nothing rebuilt. So after one, a terrain whose heights are not those it was last built with is
    // rebuilt (World Tools review 2026-12-09, 2).
    private static void OnUndoRedo()
    {
        // No NoteGesture here: an undo of a feature is noted by its published change; any other undo (a renamed lamp) let
        // the storm guard through for 8 s.
        ignoreTerrainUntil = EditorApplication.timeSinceStartup + 1.0;
        EditorApplication.delayCall -= CheckGroundAfterUndo;
        EditorApplication.delayCall += CheckGroundAfterUndo;
    }

    private static void CheckGroundAfterUndo()
    {
        // An undo inside a sculpt session is the user's own stroke taken back, not the builder's output: Keep handles it.
        if (Building || EditorApplication.isPlayingOrWillChangePlaymode || StampDragPreview.Active || SculptSession.Active != null)
        {
            return;
        }

        foreach (WorldTerrain world in Object.FindObjectsByType<WorldTerrain>(FindObjectsInactive.Exclude))
        {
            if (world.TryGetComponent(out Terrain terrain) && terrain.terrainData != null && !string.IsNullOrEmpty(world.BuiltHeights)
                && world.BuiltHeights != HeightsFingerprint(terrain))
            {
                // Not a hand edit: the builder's own output the undo couldn't take back. Built again from its kept base,
                // never absorbed (the difference to the restored record would be baked into the ground for good).
                handEdited.Add(terrain);
                staleOutput.Add(terrain);
                Schedule(Delay);
            }
        }
    }

    private static readonly HashSet<Terrain> staleOutput = new HashSet<Terrain>();

    /// <summary>Ends what is still open before a new action starts (a feature being drawn, a build waiting for it), so each
    /// action is an undo step of its own. A cliff drawn right after a river left the river's build waiting, the two came out
    /// as one step, and one Ctrl+Z took the river back with the cliff (the user's report, 12-09).</summary>
    public static void FinishPending()
    {
        HandEdits.FinishAll(); // a stroke just made is its own step too
        WorldFeatureEditor.FinishDrawing();
        if (dueAt >= 0 && !Paused && !Building && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling)
        {
            dueAt = -1;
            StampDragPreview.Restore();
            BuildChanged(false);
        }

        Undo.IncrementCurrentGroup();
    }

    public static void Schedule(double delay)
    {
        if (Building || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        double at = EditorApplication.timeSinceStartup + delay;
        if (dueAt < 0)
        {
            triggerGroup = Undo.GetCurrentGroup();
        }
        // Another edit made while the build waits joins the first edit's step: one Ctrl+Z takes both back with the build.
        // A step of its own for the build (tried 12-09) let a Ctrl+Z undo only the build, leaving both edits unbuilt.

        dueAt = dueAt < 0 ? at : Math.Max(dueAt, at);
    }

    private static void Tick()
    {
        // A stamp held by a handle shows its ground as it moves; the full build waits for the release.
        bool held = GUIUtility.hotControl != 0;
        if (!Building && !EditorApplication.isCompiling && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            StampDragPreview.Update(held);
        }

        if (dueAt < 0 || EditorApplication.timeSinceStartup < dueAt)
        {
            if (dueAt < 0 && !held && StampDragPreview.Active)
            {
                StampDragPreview.Restore(); // previewed, but nothing to build: the ground goes back
            }

            return;
        }

        if (held || EditorApplication.isCompiling || WorldFeatureEditor.IsDrawing || Paused)
        {
            // Still dragging, still drawing a feature (it builds when finished), or paused: wait.
            dueAt = EditorApplication.timeSinceStartup + 0.2;
            return;
        }

        dueAt = -1;
        StampDragPreview.Restore(); // the build reads the ground as it was before the drag
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        BuildChanged(false);
    }

    // ------------------------------------------------------------------ watching

    private static void OnSplineChanged(Spline spline, int knot, SplineModification modification)
    {
        if (Building)
        {
            return;
        }

        NoteGesture();

        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>())
        {
            if (feature.Spline != spline)
            {
                continue;
            }

            // Per-knot values stay with their knots.
            Undo.RecordObject(feature, "Edit Spline");
            if (feature.WantsKnotIds && feature.KnotIds.Count == 0)
            {
                // Ids for the knots as they were before this edit (in order: the spans keep their numbers as names).
                int before = modification == SplineModification.KnotInserted ? spline.Count - 1
                           : modification == SplineModification.KnotRemoved ? spline.Count + 1 : spline.Count;
                for (int k = 0; k < before; k++) feature.KnotIds[k] = k + 2;
            }

            foreach (KnotValues values in feature.AllPerKnot)
            {
                if (modification == SplineModification.KnotInserted)
                {
                    values.Insert(knot, spline.Count, feature.NewKnotValue(values));
                }
                else if (modification == SplineModification.KnotRemoved)
                {
                    values.Remove(knot, spline.Count);
                }
                else
                {
                    values.Resize(spline.Count);
                }
            }

            Schedule(Delay);
        }
    }

    private static int featureSignature;

    // A feature added, removed, switched on or off, or moved in the hierarchy schedules a build; nothing else does.
    private static void OnHierarchyChanged()
    {
        int signature = 17;
        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>())
        {
            signature = signature * 31 + feature.GetEntityId().GetHashCode();
            signature = signature * 31 + feature.transform.localToWorldMatrix.GetHashCode();
        }

        if (signature != featureSignature)
        {
            featureSignature = signature;
            Schedule(Delay);
        }
    }

    // A world feature's settings or transform changed (in the Inspector, by a gizmo, by undo).
    private static void OnChangesPublished(ref ObjectChangeEventStream stream)
    {
        for (int i = 0; i < stream.length; i++)
        {
            if (stream.GetEventType(i) == ObjectChangeKind.ChangeAssetObjectProperties)
            {
                // A biome preset or wall kit edited in its Inspector: what is made of it builds again (their hash includes it).
                stream.GetChangeAssetObjectPropertiesEvent(i, out ChangeAssetObjectPropertiesEventArgs asset);
                if (EditorUtility.EntityIdToObject(asset.entityId) is BiomePreset or WallKit or SculptData or ScatterPalette)
                {
                    NoteGesture();
                    Schedule(Delay);
                    return;
                }

                continue;
            }

            if (stream.GetEventType(i) != ObjectChangeKind.ChangeGameObjectOrComponentProperties)
            {
                continue;
            }

            stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out ChangeGameObjectOrComponentPropertiesEventArgs change);
            Object changed = EditorUtility.EntityIdToObject(change.entityId);
            GameObject owner = changed is Component component ? component.gameObject : changed as GameObject;
            if (owner != null && owner.GetComponent<WorldFeature>() != null)
            {
                NoteGesture();
                Schedule(Delay);
                return;
            }
        }
    }

    // A stroke by hand is final and needs no build (HandEdits: what stands there follows the ground, Unreal's way). It built
    // the whole terrain before (2-6 s a stroke in the Haven, a progress bar of a dozen phases): the user's 12-09 verdict.
    private static void OnHeightmapChanged(Terrain terrain, RectInt region, bool synched)
    {
        if (EditorApplication.isPlaying || terrain.GetComponent<WorldTerrain>() == null)
        {
            return;
        }

        if (Building || StampDragPreview.Writing || SculptSession.Writing || Undo.isProcessing)
        {
            HandEdits.Rewritten(terrain); // not a stroke: the heights seen before the next one are taken again
            return;
        }

        // An undo's heights can be told of a moment after it (the quiet time); a stroke holds the mouse.
        if (EditorApplication.timeSinceStartup < ignoreTerrainUntil && GUIUtility.hotControl == 0 && !HandEdits.Stroking(terrain))
        {
            HandEdits.Rewritten(terrain);
            return;
        }

        // Everything else is the user's: a brush (its GPU strokes tell of the change, then the whole terrain once synced on
        // mouse-up), a wizard writing the whole terrain (Gentle Relief, Flatten All, an import), a script. It joins the stroke,
        // whose end moves what stands there and takes the new ground as built, so a later undo never rebuilds it away. A
        // terrain loading tells of itself whole too: its fingerprint is as built, so its stroke changes nothing.
        HandEdits.Note(terrain, region, synched);
    }

    // ------------------------------------------------------------------ deciding what to build

    /// <summary>Builds what changed since the last build (or everything, when <paramref name="everything"/>). Returns
    /// how many terrains were rebuilt.</summary>
    /// <summary>The features of <paramref name="scene"/> waiting to be built: changed since their terrain's record, or never
    /// built (for World Tools' list). A fingerprint each, so the window asks now and then, not every frame.</summary>
    public static HashSet<WorldFeature> Pending(UnityEngine.SceneManagement.Scene scene)
    {
        var pending = new HashSet<WorldFeature>();
        var recorded = new Dictionary<WorldFeature, string>();
        foreach (WorldTerrain world in Object.FindObjectsByType<WorldTerrain>(FindObjectsInactive.Exclude))
        {
            if (world.gameObject.scene != scene)
            {
                continue;
            }

            foreach (WorldTerrain.Built built in world.BuiltFeatures)
            {
                if (built.feature != null)
                {
                    recorded[built.feature] = built.hash;
                }
            }
        }

        foreach (WorldFeature feature in LiveFeatures().Where(f => f.gameObject.scene == scene))
        {
            if (!recorded.TryGetValue(feature, out string hash) || (hash != Hash(feature) && hash != HashV1(feature)))
            {
                pending.Add(feature);
            }
        }

        return pending;
    }

    /// <summary>Takes a paused drift as built (Settle on the active scene) and lets the builder run again.</summary>
    public static int SettleAndResume()
    {
        int settled = Settle(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        StormReport = "";
        Paused = false;
        return settled;
    }

    /// <summary>Builds a paused drift (what changed) and lets the builder run again.</summary>
    public static int BuildAndResume()
    {
        StormReport = "";
        Paused = false;
        return BuildNow();
    }

    /// <summary>Build Now: what changed, asked for by the user (so never taken for a drift), paused or not.</summary>
    public static int BuildNow()
    {
        NoteGesture(asked: true);
        return BuildChanged(false);
    }

    /// <summary>Rebuilds every terrain, feature and area of the active scene from scratch, after asking (a full build of the
    /// Haven takes many seconds): only that scene, not every scene open beside it (the review's A8).</summary>
    public static int RebuildActiveScene(bool ask)
    {
        UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        string took = LastBuildMilliseconds > 0 ? $" The last build took {LastBuildMilliseconds / 1000f:0.0} s; a full one takes longer." : "";
        if (ask && !EditorUtility.DisplayDialog("Rebuild everything?",
                $"Every terrain, feature and area of {scene.name} is built again from scratch.{took}", "Rebuild", "Cancel"))
        {
            return 0;
        }

        StampDragPreview.Restore();
        SculptSession.KeepIfActive();
        ForgetPass();
        NoteGesture(asked: true);
        int built = BuildChangedIn(scene, true);
        handEdited.Clear();
        staleOutput.Clear();
        handEditedAreas.Clear();
        ForgetPass();
        return built;
    }

    public static int BuildChanged(bool everything)
    {
        StampDragPreview.Restore(); // never build on (or record) a stamp drag's preview heights
        SculptSession.KeepIfActive(); // nor on strokes being sculpted into a layer: they go into it first
        ForgetPass();
        if (everything)
        {
            NoteGesture(asked: true); // Build Now / Rebuild: asked for
        }

        // Scene by scene: scenes can lie on the same coordinates (the Haven and the prologue do), and one scene's
        // features must never shape, paint or regrow another scene's terrains and forests.
        int built = 0;
        var scenes = new List<UnityEngine.SceneManagement.Scene>();
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (scene.isLoaded) scenes.Add(scene);
        }

        foreach (UnityEngine.SceneManagement.Scene scene in scenes)
        {
            built += BuildChangedIn(scene, everything);
        }

        handEdited.Clear();
        staleOutput.Clear();
        handEditedAreas.Clear();
        ForgetPass();
        return built;
    }

    private static int BuildChangedIn(UnityEngine.SceneManagement.Scene scene, bool everything)
    {
        List<WorldFeature> features = LiveFeatures().Where(f => f.gameObject.scene == scene).ToList();
        var changedFeatures = new HashSet<WorldFeature>();
        var drifted = new HashSet<WorldFeature>(); // built before and looking changed now
        var terrainsToBuild = new List<Terrain>();
        var changedAreas = handEditedAreas.Where(e => e.scene == scene).Select(e => e.area).ToList();
        var areasToBuild = new HashSet<BiomeArea>();
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain.gameObject.scene != scene)
            {
                continue;
            }

            if (terrain.terrainData == null || NotGround(terrain))
            {
                continue; // an overpass's deck (its feature builds it, OverpassBuilder) or a land's skirt: not ground to shape
            }

            Rect terrainRect = FlatRect(terrain);
            List<WorldFeature> here = features.Where(f => FlatRect(f.WorldBounds()).Overlaps(terrainRect)).ToList();
            var world = terrain.GetComponent<WorldTerrain>();
            if (world == null)
            {
                if (here.Count == 0)
                {
                    continue;
                }

                world = Undo.AddComponent<WorldTerrain>(terrain.gameObject);
            }

            // Unity tells of a heightmap change as a terrain loads too: that rebuilt the world on every Editor start, and left the
            // scene asking to be saved. A "hand edit" that leaves the heights as they were built is not one.
            if (handEdited.Contains(terrain) && !everything && !string.IsNullOrEmpty(world.BuiltHeights) && world.BuiltHeights == HeightsFingerprint(terrain))
            {
                handEdited.Remove(terrain);
                Rect untouched = FlatRect(terrain);
                changedAreas.RemoveAll(area => area.Overlaps(untouched));
            }

            if (!everything && !world.BuildAutomatically && !handEdited.Contains(terrain))
            {
                continue;
            }

            bool shape = everything || (handEdited.Contains(terrain) && here.Any(f => f.ShapesTerrain));
            List<WorldTerrain.Built> records = world.BuiltFeatures;
            for (int r = 0; r < records.Count; r++)
            {
                WorldTerrain.Built built = records[r];
                bool gone = built.feature == null || !here.Contains(built.feature);
                bool changed = !gone && built.hash != CachedHash(built.feature);
                if (changed && built.hash == HashV1(built.feature))
                {
                    // Built with the old fingerprint and unchanged since: moved over to the new one, nothing to build.
                    built.hash = CachedHash(built.feature);
                    records[r] = built;
                    EditorUtility.SetDirty(world);
                    changed = false;
                }

                if (!gone && !changed)
                {
                    continue;
                }

                changedFeatures.Add(built.feature);
                changedAreas.Add(FlatRect(built.bounds));
                if (!gone)
                {
                    changedAreas.Add(FlatRect(built.feature.WorldBounds())); // where it is now, as well as where it was
                    drifted.Add(built.feature);
                }
                if (built.feature is BiomeArea area && !gone)
                {
                    areasToBuild.Add(area);
                    // A painting area reshapes the terrain; so does one that stopped painting (its ground comes back).
                    shape |= area.ShapesTerrain || built.paints;
                }
                else if (gone ? built.bounds.size != Vector3.zero : built.feature.ShapesTerrain)
                {
                    shape = true;
                }
            }

            foreach (WorldFeature feature in here)
            {
                if (world.BuiltFeatures.Any(b => b.feature == feature))
                {
                    continue;
                }

                changedAreas.Add(FlatRect(feature.WorldBounds()));
                changedFeatures.Add(feature);
                if (feature is BiomeArea area)
                {
                    areasToBuild.Add(area);
                    shape |= area.ShapesTerrain;
                }
                else
                {
                    shape = true;
                }
            }

            if (shape)
            {
                terrainsToBuild.Add(terrain);
            }
        }

        // Forests regrow where the ground was sculpted by hand (the build adds those where its own diff changed the ground:
        // a feature's bounds were taken for that, and a long trail's box covers most of the Haven).
        List<Rect> handAreas = handEditedAreas.Where(e => e.scene == scene).Select(e => e.area).ToList();
        foreach (BiomeArea area in features.OfType<BiomeArea>())
        {
            Rect rect = FlatRect(area.WorldBounds());
            if (everything || handAreas.Any(r => r.Overlaps(rect)))
            {
                areasToBuild.Add(area);
            }
        }

        if (terrainsToBuild.Count == 0 && areasToBuild.Count == 0)
        {
            triggerGroup = -1;
            return 0;
        }

        // Many features changed with nobody editing: a fingerprint drift (a load, a script change, a package), not work. It
        // waits for the user (World Tools: Build, Settle, or why) instead of rebuilding and dirtying the scene unasked (A3).
        if (!everything && drifted.Count >= StormFeatures && EditorApplication.timeSinceStartup - lastGestureAt > GestureWindow)
        {
            Paused = true;
            triggerGroup = -1;
            StormReport = Why(drifted);
            string line = $"World Builder paused: {drifted.Count} features in {scene.name} look changed though nothing was edited. " +
                          "World Tools: Build Now to build them, Settle to take them as built, or read why.";
            Debug.LogWarning(line + "\n" + StormReport);
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.ShowNotification(new GUIContent("World Builder paused: features look changed with no edit (see World Tools)"), 6.0);
            }

            return 0;
        }

        Build(terrainsToBuild, areasToBuild.ToList(), features, everything ? null : changedFeatures, everything ? null : handAreas,
              everything ? null : changedAreas);
        return terrainsToBuild.Count;
    }

    // ------------------------------------------------------------------ why a feature looks changed

    private const string HashTextsKey = "SafeHaven.WorldBuilder.HashTexts";
    private static Dictionary<string, string> hashTexts;

    [System.Serializable]
    private sealed class HashTextList
    {
        public List<string> keys = new List<string>();
        public List<string> texts = new List<string>();
    }

    private static Dictionary<string, string> HashTexts()
    {
        if (hashTexts == null)
        {
            hashTexts = new Dictionary<string, string>();
            var kept = JsonUtility.FromJson<HashTextList>(SessionState.GetString(HashTextsKey, "{}")) ?? new HashTextList();
            for (int i = 0; i < kept.keys.Count && i < kept.texts.Count; i++)
            {
                hashTexts[kept.keys[i]] = kept.texts[i];
            }
        }

        return hashTexts;
    }

    // Kept through script reloads (SessionState), not between Editor sessions: enough to say why after a reload.
    private static void KeepHashTexts(IEnumerable<WorldFeature> features)
    {
        Dictionary<string, string> texts = HashTexts();
        foreach (WorldFeature feature in features)
        {
            if (feature != null)
            {
                texts[GlobalObjectId.GetGlobalObjectIdSlow(feature).ToString()] = CachedText(feature);
            }
        }

        var list = new HashTextList();
        foreach (KeyValuePair<string, string> pair in texts)
        {
            list.keys.Add(pair.Key);
            list.texts.Add(pair.Value);
        }

        SessionState.SetString(HashTextsKey, JsonUtility.ToJson(list));
    }

    /// <summary>For each feature, where its fingerprint's text first differs from the one kept at its last build ("no record"
    /// when this Editor session has none).</summary>
    public static string Why(IEnumerable<WorldFeature> features)
    {
        Dictionary<string, string> texts = HashTexts();
        var lines = new List<string>();
        foreach (WorldFeature feature in features.Where(f => f != null).Take(30))
        {
            string now = HashText(feature);
            if (!texts.TryGetValue(GlobalObjectId.GetGlobalObjectIdSlow(feature).ToString(), out string then))
            {
                lines.Add($"{feature.name}: no record of its last build in this Editor session");
                continue;
            }

            int at = 0;
            while (at < now.Length && at < then.Length && now[at] == then[at])
            {
                at++;
            }

            int from = Mathf.Max(0, at - 30);
            string Part(string s) => s.Length > from ? s.Substring(from, Mathf.Min(90, s.Length - from)) : "";
            lines.Add($"{feature.name}: was \"…{Part(then)}…\" now \"…{Part(now)}…\"");
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// Takes the scene's terrains as they stand now as built: their heights and every feature on them as recorded, without
    /// building. For a builder that changes a terrain after its build (BuildPrologueMeadow.Land digs the lake and stitches the
    /// seam): otherwise the next "heightmap changed" Unity sends as a terrain loads looked like a hand edit, and a stale record
    /// rebuilt the whole world (2026-11-13, after an Editor restart: 212k scene lines and new terrain data). Returns how many
    /// records changed.
    /// </summary>
    public static int Settle(UnityEngine.SceneManagement.Scene scene)
    {
        RecordsVersion++;
        StampDragPreview.Restore(); // never build on (or record) a stamp drag's preview heights
        SculptSession.KeepIfActive(); // nor on strokes being sculpted into a layer: they go into it first
        int changed = 0;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            var world = terrain != null && terrain.gameObject.scene == scene ? terrain.GetComponent<WorldTerrain>() : null;
            if (world == null || terrain.terrainData == null)
            {
                continue;
            }

            string heights = HeightsFingerprint(terrain);
            if (world.BuiltHeights != heights)
            {
                world.BuiltHeights = heights;
                changed++;
            }

            List<WorldTerrain.Built> built = world.BuiltFeatures;
            for (int i = 0; i < built.Count; i++)
            {
                WorldTerrain.Built entry = built[i];
                string hash = entry.feature != null ? Hash(entry.feature) : entry.hash;
                if (entry.hash != hash)
                {
                    entry.hash = hash;
                    built[i] = entry;
                    changed++;
                }
            }

            handEdited.Remove(terrain);
            EditorUtility.SetDirty(world);
        }

        handEditedAreas.RemoveAll(edit => edit.scene == scene);
        return changed;
    }

    /// <summary>A fingerprint of a terrain's heights: the same heights, the same text.</summary>
    public static string HeightsFingerprint(Terrain terrain)
    {
        TerrainData data = terrain != null ? terrain.terrainData : null;
        if (data == null)
        {
            return "";
        }

        int size = data.heightmapResolution;
        float[,] heights = data.GetHeights(0, 0, size, size);
        unchecked
        {
            long hash = 1469598103934665603L;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // In the heightmap's own 16-bit steps: heights just written and the same heights loaded again can differ in
                    // the last float bits, and that read as a hand edit on the next load.
                    hash = (hash ^ Mathf.RoundToInt(heights[y, x] * HeightSteps)) * 1099511628211L;
                }
            }

            return size + ":" + hash.ToString("x16");
        }
    }

    /// <summary>
    /// A terrain the World Builder never shapes, paints or reads as the world's ground: an overpass's deck (its feature builds it) or
    /// a land's skirt (the horizon past a forest wall, made with its tile).
    /// </summary>
    public static bool NotGround(Terrain terrain) => OverpassDeck.Is(terrain) || TerrainSkirt.Is(terrain);

    /// <summary>Rebuilds one terrain with all its features and the areas on it (after Auto-Paint, for instance).</summary>
    public static void RebuildTerrain(Terrain terrain)
    {
        if (OverpassDeck.Is(terrain))
        {
            Debug.LogWarning($"{terrain.name} is an overpass's deck: rebuild its Overpass feature instead.", terrain);
            return;
        }

        if (TerrainSkirt.Is(terrain))
        {
            Debug.LogWarning($"{terrain.name} is a land's skirt, the horizon past a forest wall: it is made with its land tile.", terrain);
            return;
        }

        StampDragPreview.Restore(); // never build on (or record) a stamp drag's preview heights
        SculptSession.KeepIfActive(); // nor on strokes being sculpted into a layer: they go into it first
        List<WorldFeature> features = LiveFeatures().Where(f => f.gameObject.scene == terrain.gameObject.scene).ToList();
        Rect rect = FlatRect(terrain);
        List<BiomeArea> areas = features.OfType<BiomeArea>().Where(a => FlatRect(a.WorldBounds()).Overlaps(rect)).ToList();
        if (terrain.GetComponent<WorldTerrain>() == null)
        {
            Undo.AddComponent<WorldTerrain>(terrain.gameObject);
        }

        ForgetPass(); // a pass of its own: fingerprints from an earlier one would go into the record
        Build(new List<Terrain> { terrain }, areas, features);
        ForgetPass();
    }

    /// <summary>Enabled features in the open scenes with at least two knots.</summary>
    public static List<WorldFeature> LiveFeatures() =>
        Object.FindObjectsByType<WorldFeature>()
              .Where(f => f.isActiveAndEnabled && f.Spline != null && f.Spline.Count >= 2 && !EditorUtility.IsPersistent(f))
              .OrderBy(f => f.Order).ThenBy(PathOf, StringComparer.Ordinal).ToList();

    /// <summary>Changes whenever anything the build reads from the feature changes: its settings, spline and place.</summary>
    /// <summary>
    /// The feature's fingerprint: the settings that differ from its type's defaults, its spline and its placement. Only
    /// what differs from the defaults counts, so giving a feature type a new setting later doesn't change every such
    /// feature's fingerprint (which made the next automatic build rebuild all of them).
    /// </summary>
    /// <summary>
    /// A feature's build fingerprint: the same settings, spline and place, the same text. Version 2 (2026-12-08, the World
    /// Tools review A3): asset references by GUID (a palette or kit renamed or moved no longer rebuilds what uses it), the
    /// seed always (a defaults instance's random seed could equal it and drop it), per-knot values without trailing 1s (a
    /// list filled with 1s by a handle means the same as an empty one: selecting a generated path rebuilt the Haven), and
    /// the splines by their knots (a Splines package that writes one more field no longer rebuilds every world). Records made
    /// with version 1 are moved over without a build when they still match it (<see cref="HashV1"/>).
    /// </summary>
    public static string Hash(WorldFeature feature) => Hash(feature, 2);

    /// <summary>The fingerprint as it was made before 2026-12-08, only to recognise records made with it.</summary>
    public static string HashV1(WorldFeature feature) => Hash(feature, 1);

    // One fingerprint per feature per build check (a SerializedObject walk, JSON and a regex each): the check and the record
    // asked for each twice (the review's A9).
    private static readonly Dictionary<WorldFeature, string> passHashes = new Dictionary<WorldFeature, string>();

    // The fingerprints' texts too: the record keeps them (KeepHashTexts) to say why a feature reads as changed, and working
    // them out again cost every build some 40 ms in the Haven (179 features).
    private static readonly Dictionary<WorldFeature, string> passTexts = new Dictionary<WorldFeature, string>();

    private static void ForgetPass()
    {
        passHashes.Clear();
        passTexts.Clear();
    }

    private static string CachedText(WorldFeature feature)
    {
        if (!passTexts.TryGetValue(feature, out string text))
        {
            text = HashText(feature);
            passTexts[feature] = text;
        }

        return text;
    }

    private static string CachedHash(WorldFeature feature)
    {
        if (feature == null)
        {
            return "";
        }

        if (!passHashes.TryGetValue(feature, out string hash))
        {
            hash = Hash128.Compute(CachedText(feature)).ToString(); // = Hash(feature)
            passHashes[feature] = hash;
        }

        return hash;
    }

    private static string Hash(WorldFeature feature, int version) => feature == null ? "" : Hash128.Compute(HashText(feature, version)).ToString();

    /// <summary>What a feature's fingerprint is made from, as text: compared with the text kept at its last build, it says
    /// why the World Builder sees it as changed.</summary>
    public static string HashText(WorldFeature feature, int version = 2)
    {
        if (feature == null)
        {
            return "";
        }

        var text = new System.Text.StringBuilder();
        var serialized = new SerializedObject(feature);
        SerializedObject defaults = DefaultsOf(feature.GetType());
        SerializedProperty property = serialized.GetIterator();
        bool enter = true;
        while (property.NextVisible(enter))
        {
            enter = false;
            if (property.propertyPath == "m_Script")
            {
                continue;
            }

            if (version >= 2 && property.type == nameof(KnotValues))
            {
                string knots = KnotText(property);
                if (knots.Length > 0)
                {
                    text.Append(property.propertyPath).Append('=').Append(knots).Append(';');
                }

                continue;
            }

            SerializedProperty standard = defaults?.FindProperty(property.propertyPath);
            bool always = version >= 2 && property.propertyPath == "seed";
            if (!always && standard != null && SerializedProperty.DataEquals(property, standard))
            {
                continue;
            }

            text.Append(property.propertyPath).Append('=');
            AppendValue(text, property, version);
            text.Append(';');
        }

        text.Append(version >= 2 ? SplineText(feature.Container) : Rounded(EditorJsonUtility.ToJson(feature.Container)))
            .Append(feature.transform.localToWorldMatrix);
        if (feature is StampFeature stamp && stamp.HeightMap != null)
        {
            text.Append(stamp.HeightMap.imageContentsHash); // a height map painted again or re-imported rebuilds it
        }
        if (feature is BiomeArea area && area.Biome != null)
        {
            // Editing the preset regrows the areas painted with it, but not its stone (2026-12-09): nothing an area grows reads
            // it (only From-biome rocks, which have it in their own fingerprint), and every area painted with it would grow again.
            text.Append(Rounded(StoneSurfaceField.Replace(EditorJsonUtility.ToJson(area.Biome), "")));
            foreach (BiomePreset.Props props in area.Biome.props)
            {
                AppendPaletteRules(text, props?.palette);
            }
        }
        if (feature is SculptLayerFeature sculpt && sculpt.Data != null)
        {
            text.Append(sculpt.Data.ContentHash); // kept sculpting changed
        }
        if (feature is SetPieceFeature piece && piece.Prefab != null)
        {
            text.Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(piece.Prefab))); // the prefab edited
        }
        if (feature is WallFeature wall && wall.Kit != null)
        {
            text.Append(KitText(wall.Kit)); // editing the kit lays the walls made of it again
        }
        if (version >= 2 && feature.Surface == PropSurfaces.FromBiome)
        {
            text.Append(BiomeSurfaces.FingerprintText(feature)); // a stone-giving area moved over it, or its stone changed
        }

        return text.ToString();
    }

    private static readonly System.Text.RegularExpressions.Regex Number =
        new System.Text.RegularExpressions.Regex(@"-?\d+\.\d+(?:[eE][-+]?\d+)?", System.Text.RegularExpressions.RegexOptions.Compiled);

    // Every decimal number to three places. The Splines package works out an auto-smooth knot's tangents and rotation again
    // as a scene loads, and the last digits come out differently from one Editor session to the next (a rotation of
    // 0.0000474...): written as they were, every feature's fingerprint changed after a restart and the whole world was
    // rebuilt (2026-11-13: 212k scene lines in the prologue, 23k in the Haven).
    public static string Rounded(string json) => Number.Replace(json, match =>
    {
        double value = double.Parse(match.Value, System.Globalization.CultureInfo.InvariantCulture);
        double rounded = System.Math.Round(value, 3);
        return (rounded == 0d ? 0d : rounded).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    });

    private static readonly Dictionary<System.Type, SerializedObject> Defaults = new Dictionary<System.Type, SerializedObject>();
    private const string DefaultsHolderName = "World Feature Defaults";

    // A fresh, hidden instance of the feature type, read for its default settings.
    private static bool defaultsSwept;

    private static SerializedObject DefaultsOf(System.Type type)
    {
        if (Defaults.TryGetValue(type, out SerializedObject known) && known.targetObject != null)
        {
            return known;
        }

        // The holders of the last script domain outlive it (hidden, not saved) while the cache that knew them doesn't: each
        // reload left a dozen behind (the review's A3).
        if (!defaultsSwept)
        {
            defaultsSwept = true;
            foreach (GameObject stale in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (stale != null && stale.name == DefaultsHolderName && stale.hideFlags == HideFlags.HideAndDontSave)
                {
                    Object.DestroyImmediate(stale);
                }
            }
        }

        var holder = new GameObject(DefaultsHolderName) { hideFlags = HideFlags.HideAndDontSave };
        holder.SetActive(false);
        Component instance = holder.AddComponent(type);
        var serialized = new SerializedObject(instance);
        Defaults[type] = serialized;
        return serialized;
    }

    // A palette's own ground rules when they are on (off, nothing: no fingerprint changes until someone uses them), so
    // turning them on or changing them builds again what grows from it.
    private static readonly System.Text.RegularExpressions.Regex StoneSurfaceField =
        new System.Text.RegularExpressions.Regex(@",""stoneSurface"":""(?:[^""\\]|\\.)*""");

    private static void AppendPaletteRules(System.Text.StringBuilder text, ScatterPalette palette)
    {
        if (palette != null && palette.rules != null && palette.rules.on)
        {
            text.Append("|rules:").Append(Rounded(JsonUtility.ToJson(palette.rules)));
        }
    }

    // A wall kit as its walls' fingerprint reads it: its JSON, without the settings that came later while they are as they
    // came (the corners 2026-12-08, bending 2026-12-09; written always, every wall's fingerprint would have changed and every
    // wall been laid again).
    private static readonly System.Text.RegularExpressions.Regex DefaultCorners = new System.Text.RegularExpressions.Regex(
        @",""corners"":\[\]|,""cornerAngle"":35(?:\.0+)?(?=[,}])|,""bend"":1(?:\.0+)?(?=[,}])|,""followGround"":0(?:\.0+)?(?=[,}])");

    public static string KitText(WallKit kit) => kit == null ? "" : Rounded(DefaultCorners.Replace(EditorJsonUtility.ToJson(kit), ""));

    // A feature's per-knot values without their trailing 1s (missing values count as 1): "" when they are all 1.
    private static string KnotText(SerializedProperty knotValues)
    {
        SerializedProperty list = knotValues.FindPropertyRelative("values");
        int last = list != null ? list.arraySize - 1 : -1;
        while (last >= 0 && Mathf.Approximately(list.GetArrayElementAtIndex(last).floatValue, 1f))
        {
            last--;
        }

        var text = new System.Text.StringBuilder();
        for (int i = 0; i <= last; i++)
        {
            text.Append(list.GetArrayElementAtIndex(i).floatValue.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
        }

        return text.ToString();
    }

    // The splines by what shapes them: whether each is closed, and each knot's place, tangents, turn and mode, to three places.
    internal static string SplineText(SplineContainer container)
    {
        var text = new System.Text.StringBuilder();
        if (container == null)
        {
            return "";
        }

        System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.InvariantCulture;
        void Number(float value) => text.Append(System.Math.Round(value, 3) == 0d ? "0" : System.Math.Round(value, 3).ToString("0.###", culture)).Append(',');
        foreach (Spline spline in container.Splines)
        {
            text.Append(spline.Closed ? "closed:" : "open:");
            for (int i = 0; i < spline.Count; i++)
            {
                BezierKnot knot = spline[i];
                Number(knot.Position.x); Number(knot.Position.y); Number(knot.Position.z);
                Number(knot.TangentIn.x); Number(knot.TangentIn.y); Number(knot.TangentIn.z);
                Number(knot.TangentOut.x); Number(knot.TangentOut.y); Number(knot.TangentOut.z);
                Number(knot.Rotation.value.x); Number(knot.Rotation.value.y); Number(knot.Rotation.value.z); Number(knot.Rotation.value.w);
                text.Append((int)spline.GetTangentMode(i)).Append('|');
            }

            text.Append(';');
        }

        return text.ToString();
    }

    // Every leaf value under a property, in order, as text.
    private static void AppendValue(System.Text.StringBuilder text, SerializedProperty property, int version = 1)
    {
        SerializedProperty walk = property.Copy();
        SerializedProperty end = property.GetEndProperty();
        bool first = true;
        bool enter = true;
        // Never into a reference's own children (m_FileID, m_PathID): those hold its in-memory instance id, new every Editor
        // session, so after each restart every feature with a rock kit or a layer looked changed and the world was rebuilt
        // (2026-11-13). Its asset path and name say which it is.
        while (first || (walk.Next(enter) && !SerializedProperty.EqualContents(walk, end)))
        {
            first = false;
            enter = walk.propertyType != SerializedPropertyType.ObjectReference;
            switch (walk.propertyType)
            {
                case SerializedPropertyType.ObjectReference:
                    if (version >= 2 && walk.objectReferenceValue != null
                        && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(walk.objectReferenceValue, out string guid, out long local))
                    {
                        text.Append(guid).Append(':').Append(local);
                    }
                    else
                    {
                        text.Append(walk.objectReferenceValue != null
                            ? AssetDatabase.GetAssetPath(walk.objectReferenceValue) + "#" + walk.objectReferenceValue.name : "null");
                    }

                    AppendPaletteRules(text, walk.objectReferenceValue as ScatterPalette);
                    break;
                case SerializedPropertyType.Generic:
                case SerializedPropertyType.ManagedReference:
                    continue;
                default:
                    object value = walk.boxedValue;
                    text.Append(value is float f ? f.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : value?.ToString());
                    break;
            }

            text.Append(',');
        }
    }

    // ------------------------------------------------------------------ building

    // The terrains whose heights, paint, grass or trees this build has put in the undo step so far: each is recorded just
    // before its first real change, and only the parts that change (the review's A5: every build recorded all of every
    // terrain's data, tens of MB a step on the Haven, whether anything changed or not).
    private static readonly HashSet<Object> recorded = new HashSet<Object>();

    // A terrain's data is recorded by what changes in it (the ground, grass and trees a build touched): recorded whole, every
    // build kept some 30 MB of undo history in the Haven. But Unity puts such a record back ever slower as it grows (measured
    // on Ctrl+Z: 2 000 heights 0.2 s, 20 000 3.7 s, 100 000 84 s; 8 000 trees moved up one place 2.5 s, and one build in
    // the Haven that moved 121 000 hung the Editor for over an hour), so past this many changed heights and trees a build
    // records the data whole instead: more memory, and Ctrl+Z at once. Grass is kept apart by Unity and costs nothing here.
    internal static int MostChangesByDiff = 4000; // tests lower it

    // The terrains' data recorded by their changes so far this build, and how many.
    private static readonly Dictionary<Object, int> changesByDiff = new Dictionary<Object, int>();

    // Builds run inside WithoutUndo record nothing of the terrains for undo.
    private static int withoutUndo;

    /// <summary>True unless a build runs inside <see cref="WithoutUndo"/>.</summary>
    internal static bool RecordsUndo => withoutUndo == 0;

    /// <summary>
    /// Builds inside the returned scope record no terrain and no generated object for undo: for a generator that makes a whole world and clears the undo
    /// history after anyway (HavenWorldTiles), where the records of every terrain at once overflowed Unity's undo stack ("Action
    /// caused undo stack overflow", 2026-12-12: 94 paths over six 1 km terrains of 130 000-200 000 trees each).
    /// </summary>
    public static IDisposable WithoutUndo()
    {
        withoutUndo++;
        return new UndoScope();
    }

    private sealed class UndoScope : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (!done)
            {
                done = true;
                withoutUndo--;
            }
        }
    }

    /// <summary>Records <paramref name="part"/> for undo before this build changes it (once a build), with
    /// <paramref name="changes"/> heights or trees about to change in it (a TerrainData; anything else is recorded whole).</summary>
    private static void RecordBeforeChange(Object part, int changes = 0)
    {
        if (part == null || !EditorUtility.IsPersistent(part) || withoutUndo > 0)
        {
            if (part != null) recorded.Add(part);
            return;
        }

        if (!(part is TerrainData))
        {
            if (recorded.Add(part)) Undo.RegisterCompleteObjectUndo(part, "Build World");
            return;
        }

        bool byDiff = changesByDiff.TryGetValue(part, out int sofar);
        if (recorded.Contains(part) && !byDiff)
        {
            return; // recorded whole already: that covers every later change
        }

        long total = (long)sofar + changes;
        if (total > MostChangesByDiff)
        {
            if (byDiff)
            {
                // The record by changes ends here and the rest is recorded whole (Ctrl+Z takes back the whole first, then the
                // changes before it). Ending it ends every pending one: the other terrains' records start again.
                Undo.FlushUndoRecordObjects();
                changesByDiff.Remove(part);
                foreach (Object other in changesByDiff.Keys) Undo.RecordObject(other, "Build World");
            }

            recorded.Add(part);
            Undo.RegisterCompleteObjectUndo(part, "Build World");
            return;
        }

        if (!byDiff)
        {
            recorded.Add(part);
            Undo.RecordObject(part, "Build World");
        }

        changesByDiff[part] = (int)total;
    }

    // Where this build changed the ground (heights or paint), world x-z, by terrain: the features whose objects stand there
    // are laid again, and only they and the ones that changed themselves (the review's A1).
    private static readonly List<Rect> changedGround = new List<Rect>();

    private static void NoteChanged(TerrainGrid grid, RectInt cells)
    {
        if (cells.width <= 0 || cells.height <= 0)
        {
            return;
        }

        Vector2 a = grid.World(cells.xMin, cells.yMin), b = grid.World(cells.xMax, cells.yMax);
        changedGround.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
    }

    // Whether ground changed in `changed` lies under a feature: its box, and for a line (a path, a river, a wall) near the line
    // itself (a long trail's box covers most of the Haven; its objects stand within a few tens of metres of it).
    private const float LineReach = 25f;

    private static bool Touches(FeatureBuilder builder, Rect bounds, Rect changed)
    {
        if (!bounds.Overlaps(changed))
        {
            return false;
        }

        SplineLine line = builder.Line;
        if (line == null || line.Count < 2 || builder.Feature.IsArea)
        {
            return true;
        }

        // How far its objects lie from its line: its own reach (a path's half width and banks, a cliff's face), and a few metres.
        float reach = changed.size.magnitude * 0.5f + Mathf.Min(LineReach, builder.Feature.Reach + 6f);
        return line.Nearest(changed.center, out _, out _) <= reach;
    }

    // The ground's changes are noted in blocks of this many cells a side: a box round all of them was as big as the terrain
    // whenever two far places changed, and then every feature was laid again.
    private const int ChangeBlock = 32;
    private const float ObjectsMoveAt = 0.03f;

    private static int heightBlocks, paintBlocksNoted;

    private static void NoteBlocks(TerrainGrid grid, RectInt rect, HashSet<int> blocks, bool paint = false)
    {
        if (paint) paintBlocksNoted += blocks.Count; else heightBlocks += blocks.Count;
        foreach (int block in blocks)
        {
            int bx = block % 100000, by = block / 100000;
            NoteChanged(grid, new RectInt(rect.x + bx * ChangeBlock, rect.y + by * ChangeBlock, ChangeBlock, ChangeBlock));
        }
    }

    /// <summary>How long the last automatic build took (for World Tools; a slow one shows its progress).</summary>
    public static long LastBuildMilliseconds { get; private set; }

    private static void Build(List<Terrain> terrains, List<BiomeArea> areas, List<WorldFeature> all,
                              HashSet<WorldFeature> changedFeatures = null, List<Rect> changedAreas = null, List<Rect> treeFocus = null)
    {
        if (HandEdits.FinishAll())
        {
            triggerGroup = -1; // the stroke is a step of its own: this build is not folded into the gesture before it
        }

        recorded.Clear();
        changesByDiff.Clear();
        changedGround.Clear();
        heightBlocks = paintBlocksNoted = 0;
        bool showProgress = LastBuildMilliseconds > 1500 || changedFeatures == null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        LastObjects.Clear();
        WorldGround.Scope = terrains.Count > 0 ? terrains[0].gameObject.scene : areas.Count > 0 ? areas[0].gameObject.scene : default;
        UnityEngine.SceneManagement.Scene builtScene = WorldGround.Scope;
        // What quests know by name in the scene: a rebuild that loses one says so (QuestTargetGuard).
        Dictionary<Object, string> questTargets;
        try
        {
            questTargets = QuestTargetGuard.Snapshot(builtScene);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            questTargets = new Dictionary<Object, string>();
        }

        int group = triggerGroup;
        triggerGroup = -1;
        if (group < 0)
        {
            Undo.IncrementCurrentGroup();
            group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Build World");
        }
        var report = new List<string>();
        var phases = new List<string>();
        var lap = System.Diagnostics.Stopwatch.StartNew();
        int lapCount = 0;
        void Lap(string phase)
        {
            if (lap.ElapsedMilliseconds >= 50) phases.Add($"{phase} {lap.ElapsedMilliseconds} ms");
            lap.Restart();
            // A long build says how far it is (it can't be stopped halfway: the ground would be half built).
            if (showProgress)
            {
                EditorUtility.DisplayProgressBar("World Builder", $"{phase} ({watch.ElapsedMilliseconds / 1000f:0.0} s)", Mathf.Min(0.95f, ++lapCount / 12f));
            }
        }

        Building = true; // set here, next to its try: nothing before it may leave the builder locked
        try
        {
            terrains = WithSeamNeighbours(terrains, all);
            List<WorldFeature> shaping = all.Where(f => f.ShapesTerrain &&
                                                        terrains.Any(t => FlatRect(f.WorldBounds()).Overlaps(FlatRect(t)))).ToList();
            List<FeatureBuilder> builders = shaping.Select(FeatureBuilder.For).Where(b => b != null).ToList();
            WallBuilder.ForgetMeasures(); // a re-exported wall piece is measured afresh
            LakeBuilder.ThisBuild.Clear(); // the lakes this build prepares, for its rivers
            BrushFilter.ForgetGround(); // ground rules read this build's paint
            IslandBuilder.ThisBuild.Clear();
            var glue = new GroundGlue(terrains, all);

            // Heights.
            var layers = new List<HeightLayer>();
            foreach (Terrain terrain in terrains)
            {
                WorldTerrain world = terrain.GetComponent<WorldTerrain>();
                EnsureStash(world);
                Record(terrain, world, "Build World"); // the record, the stash and the transform; the terrain's data as it changes
                AddMissingLayers(terrain, builders);
                AddMissingDetails(terrain, builders);
                world.Stash.Prepare(terrain.terrainData.heightmapResolution, terrain.terrainData.alphamapResolution,
                                    terrain.terrainData.alphamapLayers, terrain.terrainData.detailResolution);
                layers.Add(ReadHeights(terrain, world.Stash, shaping, staleOutput.Remove(terrain)));
            }
            Lap("record undo + read heights");

            var sampler = new WorldSampler(layers);
            foreach (FeatureBuilder builder in builders)
            {
                builder.Prepare(sampler);
                if (!builder.Feature.AffectsHeights)
                {
                    continue; // a wall: prepared for its paint and objects, no heights
                }

                foreach (HeightLayer layer in layers)
                {
                    builder.Heights(layer);
                }
            }
            Lap("feature heights");

            foreach (HeightLayer layer in layers)
            {
                MakeRoom(layer, layer.Terrain.GetComponent<WorldTerrain>().Stash);
            }

            ShareEdges(layers);
            foreach (HeightLayer layer in layers)
            {
                glue.Record(layer);
                WriteHeights(layer, layer.Terrain.GetComponent<WorldTerrain>().Stash);
            }
            Lap("write heights");

            // Paint, grass and trees: only round what changed, unless water did. Bank biomes paint by the water there is, which
            // is laid only after the paint, so a moved river or lake repaints everything now and once more at the next build
            // (as every build did before: the second pass paints by the new water).
            bool waterChanged = changedFeatures != null && changedFeatures.Any(f => f == null || f is RiverFeature || f is LakeFeature);
            List<Rect> focus = waterChanged || repaintAllNext ? null : Focus(changedAreas);
            repaintAllNext = waterChanged;
            foreach (Terrain terrain in terrains)
            {
                WorldTerrainStash stash = terrain.GetComponent<WorldTerrain>().Stash;
                PaintTimings.Clear();
                Paint(terrain, stash, shaping, builders, focus);
                Lap("paint");
                phases.AddRange(PaintTimings);
                PaintTimings.Clear();
                ClearDetails(terrain, stash, shaping, builders, focus);
                Lap("grass");
                phases.AddRange(PaintTimings);
                ClearTrees(terrain, stash, builders, treeFocus);
                Lap("trees");
                terrain.Flush();
                Lap("flush");
            }

            glue.Apply(terrains);
            Lap("ground glue");

            // Objects: the shaping features on the rebuilt terrains, then the areas.
            var context = new BuildContext();
            context.Builders.AddRange(builders);
            // Only the features that changed, and those standing where the ground changed under them, lay their objects again:
            // the rest are as they were (everything when asked, or on a first build).
            List<Rect> moved = new List<Rect>(changedGround);
            if (changedAreas != null)
            {
                moved.AddRange(changedAreas);
            }

            int laid = 0;
            foreach (FeatureBuilder builder in builders)
            {
                if (builder.Feature is BiomeArea)
                {
                    continue; // areas (painting ones too) grow theirs below, after every feature
                }

                Rect bounds = FlatRect(builder.Feature.WorldBounds());
                if (changedFeatures == null || changedFeatures.Contains(builder.Feature) || moved.Any(r => Touches(builder, bounds, r))
                    || builder.Feature.GeneratedRoot(false) == null)
                {
                    RegenerateObjects(builder, context);
                    laid++;
                }
            }
            Lap("feature objects");

            // Forests regrow where this build changed the ground under them (found by the build's own diff, not guessed).
            foreach (BiomeArea area in all.OfType<BiomeArea>())
            {
                if (!areas.Contains(area) && changedGround.Any(r => r.Overlaps(FlatRect(area.WorldBounds()))))
                {
                    areas.Add(area);
                }
            }

            foreach (WorldFeature feature in all.Where(f => f.ShapesTerrain && !shaping.Contains(f)))
            {
                FeatureBuilder other = FeatureBuilder.For(feature);
                other.Prepare(sampler);
                context.Builders.Add(other); // keep-away distances for the forests
            }

            int placedSaveables = 0;
            foreach (BiomeArea area in areas.OrderBy(a => a.Order))
            {
                FeatureBuilder builder = FeatureBuilder.For(area);
                builder.Prepare(sampler);
                RegenerateObjects(builder, context);
                placedSaveables += area.GetComponentsInChildren<SaveableEntity>(true).Length;
                Lap(area.name);
            }

            if (placedSaveables > 0)
            {
                foreach (UnityEngine.SceneManagement.Scene scene in areas.Select(a => a.gameObject.scene).Distinct())
                {
                    SaveableEntityTools.AssignSceneIds(scene);
                }
            }

            RecordBuilt(all, terrains, areas);
            // The heights, paint and ground stash live in assets beside the scene: they are written as the scene is saved
            // (SaveTerrainsWithScene), not on every build, so a scene left unsaved and its terrain stay in step (A4).
            Lap("saveable ids + record");
            foreach (Terrain terrain in terrains)
            {
                // The grass takes the new ground's colour from a quick in-memory preview; the full bake (seconds on a
                // big terrain, every build) waits for the scene to be saved.
                GrassSetup.GroundRepainted(terrain);

                EditorUtility.SetDirty(terrain.terrainData);
                EditorUtility.SetDirty(terrain.GetComponent<WorldTerrain>().Stash);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
            }

            foreach (BiomeArea area in areas)
            {
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(area.gameObject.scene);
            }

            Lap("mark dirty");
            report.Add($"{terrains.Count} terrain(s), {builders.Count} feature(s) ({laid} laid again), {areas.Count} area(s), ground changed in " +
                       $"{heightBlocks} height and {paintBlocksNoted} paint block(s), in {watch.ElapsedMilliseconds} ms" +
                       (phases.Count > 0 ? " (" + string.Join(", ", phases) + ")" : ""));
            if (terrains.Any(t => t.GetComponent<WorldTerrain>().RebakeNavMeshAfterBuild))
            {
                report.Add(RebakeNavMesh());
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            report.Add("failed: " + exception.Message);
        }
        finally
        {
            WorldGround.Scope = default;
            Building = false;
            Undo.CollapseUndoOperations(group);
            ignoreTerrainUntil = EditorApplication.timeSinceStartup + 0.5;
            recorded.Clear();
            changesByDiff.Clear();
            if (showProgress)
            {
                EditorUtility.ClearProgressBar();
            }
        }

        LastBuildMilliseconds = watch.ElapsedMilliseconds;
        if (SceneView.lastActiveSceneView != null && watch.ElapsedMilliseconds > 300)
        {
            SceneView.lastActiveSceneView.ShowNotification(new GUIContent($"World built in {watch.ElapsedMilliseconds / 1000f:0.0} s"), 1.5);
        }

        List<string> lost = QuestTargetGuard.Report(questTargets, builtScene, "The World Builder");
        if (lost.Count > 0)
        {
            report.Add("REMOVED QUEST TARGETS: " + string.Join(", ", lost));
        }

        LastReport = string.Join("; ", report);
        Debug.Log("World Builder: " + LastReport);
    }

    private static void Record(Terrain terrain, WorldTerrain world, string name)
    {
        if (withoutUndo > 0)
        {
            return;
        }

        // The stash whole (some 5 MB a build): its lists close up where cells go, which by changes could cost Ctrl+Z as
        // much as the trees did (MostChangesByDiff). The record and transform are small.
        var objects = new List<Object> { world, world.Stash, terrain.transform };
        // Only saved assets and objects of the terrain's own scene: Unity puts the undo record of a loose in-memory object
        // (a new terrain's paint textures before they are saved) on the first open scene, which then asks to be saved.
        Undo.RegisterCompleteObjectUndo(objects.Where(o => o != null && (EditorUtility.IsPersistent(o) ||
            (o is Component part && part.gameObject.scene == terrain.gameObject.scene))).ToArray(), name);
    }

    /// <summary>Records what each terrain was built from: everything on the rebuilt terrains, and the rebuilt areas on
    /// the others (a terrain left for a manual build keeps its record, so its changes are still seen as pending).</summary>
    private static void RecordBuilt(List<WorldFeature> all, List<Terrain> terrains, List<BiomeArea> areas)
    {
        RecordsVersion++;
        KeepHashTexts(all);
        // Only the scene being built: another scene's terrain on the same coordinates is none of its business.
        UnityEngine.SceneManagement.Scene scene = terrains.Count > 0 ? terrains[0].gameObject.scene
            : areas.Count > 0 ? areas[0].gameObject.scene : default;
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain.gameObject.scene != scene)
            {
                continue;
            }

            var world = terrain.GetComponent<WorldTerrain>();
            if (world == null)
            {
                continue;
            }

            Rect rect = FlatRect(terrain);
            bool rebuilt = terrains.Contains(terrain);
            // Only terrains whose record changes are touched: recording the others for undo marked their scenes changed
            // (a build in one scene left another asking to be saved).
            if (!rebuilt && !areas.Any(area => FlatRect(area.WorldBounds()).Overlaps(rect)))
            {
                continue;
            }

            Undo.RecordObject(world, "Build World");
            if (rebuilt)
            {
                world.BuiltFeatures.Clear();
            }

            // The heights as built, so a load that only says they changed doesn't rebuild (BuildChangedIn).
            world.BuiltHeights = HeightsFingerprint(terrain);

            foreach (WorldFeature feature in all.Where(f => FlatRect(f.WorldBounds()).Overlaps(rect)))
            {
                if (!rebuilt && !(feature is BiomeArea area && areas.Contains(area)))
                {
                    continue;
                }

                world.BuiltFeatures.RemoveAll(b => b.feature == feature);
                world.BuiltFeatures.Add(new WorldTerrain.Built { feature = feature, hash = CachedHash(feature), bounds = feature.WorldBounds(), paints = feature.ShapesTerrain });
            }
        }
    }

    private static void RegenerateObjects(FeatureBuilder builder, BuildContext context)
    {
        Transform old = builder.Feature.GeneratedRoot(false);
        if (builder.Feature.FreezeObjects && old != null)
        {
            return; // hand-adjusted: keep them
        }

        if (old == null)
        {
            Transform root = builder.Feature.GeneratedRoot(true);
            GeneratedObjects.Created(root.gameObject);
            FeatureEdits.BeginBuild(builder.Feature); // hand edits (cleared, replaced, moved spots) applied as it places
            try
            {
                builder.Objects(root, context);
            }
            catch
            {
                FeatureEdits.AbortBuild(); // its partial spots are not what stands
                GeneratedObjects.Destroy(root.gameObject); // nothing half made left behind
                throw;
            }

            FeatureEdits.EndBuild();

            FeatureEdits.ApplyFeatureSurface(builder.Feature, root); // the feature's surface on its rocks (B5)
            return;
        }

        // Made afresh beside the old objects (switched off, so they don't stand in the way of the new ones, as when they
        // were deleted first), then the old are kept wherever the fresh came out the same (GeneratedObjects): unchanged
        // objects keep their file ids, so the scene's diff is the real change, and their save ids.
        string name = old.name;
        bool wasActive = old.gameObject.activeSelf;
        if (RecordsUndo)
        {
            Undo.RecordObject(old.gameObject, "Build World");
        }

        old.name = name + " (previous)";
        old.gameObject.SetActive(false);
        Transform fresh = builder.Feature.GeneratedRoot(true);
        GeneratedObjects.Created(fresh.gameObject);
        FeatureEdits.BeginBuild(builder.Feature); // hand edits (cleared, replaced, moved spots) applied as it places
        try
        {
            builder.Objects(fresh, context);
        }
        catch
        {
            // The half-made objects gone and the old ones back as they were: left "(previous)" and switched off beside a
            // half-made "Generated", they were never found again (looked up by name) and their save ids came twice.
            FeatureEdits.AbortBuild();
            GeneratedObjects.Destroy(fresh.gameObject);
            old.name = name;
            old.gameObject.SetActive(wasActive);
            throw;
        }

        FeatureEdits.EndBuild();

        FeatureEdits.ApplyFeatureSurface(builder.Feature, fresh); // the feature's surface on its rocks (B5)
        if (!GeneratedObjects.CanReconcile(old, fresh))
        {
            GeneratedObjects.Destroy(old.gameObject);
            return;
        }

        GeneratedObjects.Result result = GeneratedObjects.Reconcile(old, fresh);
        old.name = name;
        old.gameObject.SetActive(wasActive);
        LastObjects.Add($"{builder.Feature.name}: {result}");
    }

    /// <summary>For each feature whose objects the last build made again: how many were kept, new and gone.</summary>
    public static readonly List<string> LastObjects = new List<string>();

    // ------------------------------------------------------------------ heights

    private static HeightLayer ReadHeights(Terrain terrain, WorldTerrainStash stash, List<WorldFeature> shaping, bool stale = false)
    {
        TerrainData data = terrain.terrainData;
        TerrainGrid grid = TerrainGrid.Heights(terrain);
        RectInt rect = WorkRect(grid, terrain, shaping.Where(f => f.AffectsHeights).ToList(), stash.HeightCells, data.heightmapResolution);
        var layer = new HeightLayer(terrain, rect);
        if (rect.width == 0 || rect.height == 0)
        {
            return layer;
        }

        float[,] heights = data.GetHeights(rect.x, rect.y, rect.width, rect.height);
        float scale = data.size.y, offset = terrain.transform.position.y;
        int resolution = data.heightmapResolution;
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                int i = y * rect.width + x;
                float current = heights[y, x];
                float ground = current;
                if (stash.TryGetHeight((rect.y + y) * resolution + rect.x + x, out float baseHeight, out float last))
                {
                    ground = stale ? baseHeight : AbsorbHeight(baseHeight, last, current);
                }

                layer.Original[i] = current * scale + offset;
                layer.Base[i] = ground * scale + offset;
                layer.Values[i] = layer.Base[i];
            }
        }

        return layer;
    }

    /// <summary>The ground under a feature: its kept base, moved by any hand edit made since the last build (the
    /// difference between what is there now and what the builder last wrote).</summary>
    public static float AbsorbHeight(float baseHeight, float last, float current) =>
        Mathf.Abs(current - last) > HeightTolerance ? baseHeight + (current - last) : baseHeight;

    /// <summary>Gives the terrain more room above or below when a feature needs it (a deep river bed, a tall cliff):
    /// moves and stretches it so the ground stays exactly where it was.</summary>
    private static void MakeRoom(HeightLayer layer, WorldTerrainStash stash)
    {
        Terrain terrain = layer.Terrain;
        TerrainData data = terrain.terrainData;
        float bottom = terrain.transform.position.y, top = bottom + data.size.y;
        float low = float.MaxValue, high = float.MinValue;
        for (int i = 0; i < layer.Values.Length; i++)
        {
            if (layer.Touched[i])
            {
                low = Mathf.Min(low, layer.Values[i]);
                high = Mathf.Max(high, layer.Values[i]);
            }
        }

        if (low == float.MaxValue || (low >= bottom + 0.05f && high <= top - 0.05f))
        {
            return;
        }

        // Whole: every height changes, and the size with them.
        RecordBeforeChange(data, int.MaxValue);
        float newBottom = Mathf.Min(bottom, Mathf.Floor(low - 2f));
        float newTop = Mathf.Max(top, Mathf.Ceil(high + 2f));
        float newHeight = newTop - newBottom;
        int resolution = data.heightmapResolution;
        float[,] all = data.GetHeights(0, 0, resolution, resolution);
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                all[y, x] = (all[y, x] * data.size.y + bottom - newBottom) / newHeight;
            }
        }

        stash.RemapHeights(data.size.y / newHeight, (bottom - newBottom) / newHeight);
        data.size = new Vector3(data.size.x, newHeight, data.size.z);
        terrain.transform.position = new Vector3(terrain.transform.position.x, newBottom, terrain.transform.position.z);
        data.SetHeights(0, 0, all);
        Debug.Log($"World Builder: {terrain.name} now reaches {newBottom:0.#} to {newTop:0.#} m (was {bottom:0.#} to {top:0.#}) to fit the features; the ground did not move.");
    }

    /// <summary>Where two terrains being built touch, the cells on their shared edge take one height: each samples a feature on
    /// its own grid, so a road or river crossing the edge would otherwise leave a small step there. In the working values, so
    /// the stash remembers it as the builder's own work and the next build doesn't take it for a hand edit.</summary>
    private static void ShareEdges(List<HeightLayer> layers)
    {
        foreach (HeightLayer a in layers)
        {
            foreach (HeightLayer b in layers)
            {
                if (a == b || a.Rect.width == 0 || b.Rect.width == 0)
                {
                    continue;
                }

                int last = a.Terrain.terrainData.heightmapResolution - 1;
                Vector2 east = a.Grid.World(last, last), west = b.Grid.World(0, last);
                if (Mathf.Abs(east.x - west.x) < 0.01f && Mathf.Abs(east.y - west.y) < 0.01f && a.Rect.xMax > last && b.Rect.xMin == 0)
                {
                    for (int y = Mathf.Max(a.Rect.yMin, b.Rect.yMin); y < Mathf.Min(a.Rect.yMax, b.Rect.yMax); y++)
                    {
                        ShareCell(a, last, y, b, 0, y);
                    }
                }

                Vector2 north = a.Grid.World(last, last), south = b.Grid.World(last, 0);
                if (Mathf.Abs(north.x - south.x) < 0.01f && Mathf.Abs(north.y - south.y) < 0.01f && a.Rect.yMax > last && b.Rect.yMin == 0)
                {
                    for (int x = Mathf.Max(a.Rect.xMin, b.Rect.xMin); x < Mathf.Min(a.Rect.xMax, b.Rect.xMax); x++)
                    {
                        ShareCell(a, x, last, b, x, 0);
                    }
                }
            }
        }
    }

    // What a feature shaped wins over bare ground; where both were shaped they meet halfway.
    private static void ShareCell(HeightLayer a, int ax, int ay, HeightLayer b, int bx, int by)
    {
        bool shapedA = a.Touched[a.IndexOf(ax, ay)], shapedB = b.Touched[b.IndexOf(bx, by)];
        if (!shapedA && !shapedB)
        {
            return;
        }

        float height = shapedA && shapedB ? (a.Get(ax, ay) + b.Get(bx, by)) * 0.5f : shapedA ? a.Get(ax, ay) : b.Get(bx, by);
        a.Set(ax, ay, height);
        b.Set(bx, by, height);
    }

    private static void WriteHeights(HeightLayer layer, WorldTerrainStash stash)
    {
        RectInt rect = layer.Rect;
        if (rect.width == 0 || rect.height == 0)
        {
            return;
        }

        Terrain terrain = layer.Terrain;
        TerrainData data = terrain.terrainData;
        float scale = data.size.y, offset = terrain.transform.position.y;
        int resolution = data.heightmapResolution;
        var heights = new float[rect.height, rect.width];
        var released = new HashSet<int>();
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                int i = y * rect.width + x;
                int cell = (rect.y + y) * resolution + rect.x + x;
                float baseHeight = Mathf.Clamp01((layer.Base[i] - offset) / scale);
                if (layer.Touched[i])
                {
                    float value = Mathf.Clamp01((layer.Values[i] - offset) / scale);
                    heights[y, x] = value;
                    stash.SetHeight(cell, baseHeight, value);
                }
                else
                {
                    heights[y, x] = baseHeight; // no feature here (any more): the ground as it was
                    if (stash.TryGetHeight(cell, out _, out _))
                    {
                        released.Add(cell);
                    }
                }
            }
        }

        stash.RemoveHeights(released);
        // Only the cells that come out different are written (and recorded for undo): a feature moved a little changes a
        // little of the ground, though every feature was worked out over all of it (A1).
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, changedCells = 0;
        var blocks = new HashSet<int>();
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                // In the heightmap's 16-bit steps: a float worked out again lands within half a step of what is stored, and
                // compared finer every cell read as changed (the whole terrain written and every feature laid again).
                float was = Mathf.Clamp01((layer.Original[y * rect.width + x] - offset) / scale);
                if (Mathf.RoundToInt(heights[y, x] * HeightSteps) != Mathf.RoundToInt(was * HeightSteps))
                {
                    changedCells++;
                    x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y);
                    // Written however little it moved; counted for objects (laid again on it) only past a few centimetres: a
                    // path's whole length moves a step (a millimetre) when one knot moves, as its line is sampled again.
                    if (Mathf.Abs(heights[y, x] - was) * scale > ObjectsMoveAt)
                    {
                        blocks.Add((y / ChangeBlock) * 100000 + x / ChangeBlock);
                    }
                }
            }
        }

        if (x1 < 0)
        {
            return;
        }

        var changed = new float[y1 - y0 + 1, x1 - x0 + 1];
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                changed[y - y0, x - x0] = heights[y, x];
            }
        }

        RecordBeforeChange(data, changedCells);
        data.SetHeightsDelayLOD(rect.x + x0, rect.y + y0, changed);
        data.SyncHeightmap();
        NoteBlocks(TerrainGrid.Heights(terrain), rect, blocks);
    }

    // ------------------------------------------------------------------ paint

    private static void AddMissingDetails(Terrain terrain, List<FeatureBuilder> builders)
    {
        foreach (GameObject plant in builders.SelectMany(b => b.DetailPrefabs).Where(p => p != null).Distinct())
        {
            if (!terrain.terrainData.detailPrototypes.Any(d => d.prototype == plant))
            {
                RecordBeforeChange(terrain.terrainData);
            }

            BiomeBrush.EnsureDetail(terrain.terrainData, plant);
        }
    }

    private static void AddMissingLayers(Terrain terrain, List<FeatureBuilder> builders)
    {
        TerrainData data = terrain.terrainData;
        int before = data.terrainLayers.Length;
        // Only the grounds of features over this terrain: a seam neighbour's grounds would take its slots for nothing.
        Rect here = FlatRect(terrain);
        var needed = new HashSet<TerrainLayer>(builders.Where(b => FlatRect(b.Feature.WorldBounds()).Overlaps(here))
                                                       .SelectMany(b => b.PaintLayers).Where(l => l != null));
        bool recorded = false;
        foreach (TerrainLayer layer in needed)
        {
            if (data.terrainLayers.Contains(layer))
            {
                continue;
            }

            if (!recorded)
            {
                RecordBeforeChange(data);
                recorded = true;
            }

            // At most 16 ground layers (TerrainLayerSlots): on a full terrain a new ground takes an unpainted one's slot, and a
            // ground that finds none is left out, so the features' paint of it is skipped (PaintLayer.Paint ignores -1).
            if (TerrainLayerSlots.Ensure(data, layer, needed) < 0)
            {
                Debug.LogWarning($"World Builder: {terrain.name} already paints {TerrainLayerSlots.Max} ground layers, the most a terrain " +
                                 $"holds; {layer.name} was not added and its paint is skipped. Paint a ground it already has instead.", terrain);
            }
        }

        if (data.terrainLayers.Length > 4 && before <= 4)
        {
            Debug.LogWarning($"World Builder: {terrain.name} now has {data.terrainLayers.Length} ground layers; the terrain draws in two passes above 4.");
        }
    }

    private static readonly List<string> PaintTimings = new List<string>();

    // Where paint and grass can come out different this build: what changed (features' old and new places, hand edits) and
    // where the heights moved (a river follows the ground it crosses, beyond the edited feature). Null: everywhere (a full
    // build). Outside it the paint is as the last build left it, so the build need not read, restore and repaint it: that was
    // about a second and a half of every build in the Haven, an edit of one feature included (the user's "mouse-up loading
    // screen", 12-09).
    private static bool repaintAllNext;

    private static List<Rect> Focus(List<Rect> changedAreas) => changedAreas == null ? null : changedAreas.Concat(changedGround).ToList();

    private const float FocusPad = 4f; // soft edges and ground rules that read a cell's neighbours

    // The work rectangle cut down to the focus (empty when nothing in it changed).
    private static RectInt Focused(TerrainGrid grid, RectInt rect, List<Rect> focus)
    {
        if (focus == null)
        {
            return rect;
        }

        int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
        foreach (Rect area in focus)
        {
            RectInt cells = grid.Cells(new Rect(area.x - FocusPad, area.y - FocusPad, area.width + 2f * FocusPad, area.height + 2f * FocusPad));
            if (cells.width <= 0 || cells.height <= 0)
            {
                continue;
            }

            xMin = Mathf.Min(xMin, cells.xMin); yMin = Mathf.Min(yMin, cells.yMin);
            xMax = Mathf.Max(xMax, cells.xMax); yMax = Mathf.Max(yMax, cells.yMax);
        }

        if (xMax <= xMin || yMax <= yMin)
        {
            return new RectInt(rect.x, rect.y, 0, 0);
        }

        int x0 = Mathf.Max(rect.xMin, xMin), y0 = Mathf.Max(rect.yMin, yMin);
        int x1 = Mathf.Min(rect.xMax, xMax), y1 = Mathf.Min(rect.yMax, yMax);
        return x1 > x0 && y1 > y0 ? new RectInt(x0, y0, x1 - x0, y1 - y0) : new RectInt(rect.x, rect.y, 0, 0);
    }

    private static void Paint(Terrain terrain, WorldTerrainStash stash, List<WorldFeature> shaping, List<FeatureBuilder> builders, List<Rect> focus = null)
    {
        TerrainData data = terrain.terrainData;
        TerrainGrid grid = TerrainGrid.Alphas(terrain);
        RectInt rect = Focused(grid, WorkRect(grid, terrain, shaping, stash.AlphaCells, data.alphamapResolution), focus);
        if (rect.width == 0 || rect.height == 0 || data.alphamapLayers == 0)
        {
            return;
        }

        var step = System.Diagnostics.Stopwatch.StartNew();
        var layer = new PaintLayer(terrain, rect);
        int layers = layer.Layers;
        float[,,] maps = data.GetAlphamaps(rect.x, rect.y, rect.width, rect.height);
        Step(step, "paint: read");
        int resolution = data.alphamapResolution;
        var baseWeights = new float[layers];
        var lastWeights = new float[layers];
        var bases = new float[layer.Values.Length];
        // Which cells the stash holds, marked from its own list: most of the rectangle holds nothing, and asking the stash
        // about each cell (a million of them in the Haven) was most of the paint's time. Those marked are asked as before.
        bool[] inStash = CellsIn(stash.AlphaCells, rect, resolution);
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                int offset = (y * rect.width + x) * layers;
                bool kept = inStash[y * rect.width + x] && stash.TryGetAlpha((rect.y + y) * resolution + rect.x + x, baseWeights, lastWeights);
                bool handPainted = false;
                for (int l = 0; l < layers && kept; l++)
                {
                    handPainted |= Mathf.Abs(maps[y, x, l] - lastWeights[l]) > PaintTolerance;
                }

                // Painted by hand over a feature's paint: the hand paint stays, now and in every later build.
                if (handPainted)
                {
                    stash.MarkHandPainted((rect.y + y) * resolution + rect.x + x);
                }

                for (int l = 0; l < layers; l++)
                {
                    // Hand painting since the last build becomes the new ground under the feature.
                    float ground = kept && !handPainted ? baseWeights[l] : maps[y, x, l];
                    bases[offset + l] = ground;
                    layer.Values[offset + l] = ground;
                }
            }
        }

        Step(step, "paint: from the stash");
        foreach (FeatureBuilder builder in builders)
        {
            var one = System.Diagnostics.Stopwatch.StartNew();
            builder.Paint(layer);
            if (one.ElapsedMilliseconds >= 50) PaintTimings.Add($"{builder.Feature.name} paint {one.ElapsedMilliseconds} ms");
        }

        step.Restart();

        var released = new HashSet<int>();
        bool[] handMarked = stash.HandPaintedCount > 0 ? CellsIn(stash.HandPaintedCells, rect, resolution) : null; // after this build's own marks
        int px0 = int.MaxValue, py0 = int.MaxValue, px1 = -1, py1 = -1;
        var paintedLayers = new bool[layers];
        var paintBlocks = new HashSet<int>();
        for (int y = 0; y < rect.height; y++)
        {
            for (int x = 0; x < rect.width; x++)
            {
                int index = y * rect.width + x;
                int offset = index * layers;
                int cell = (rect.y + y) * resolution + rect.x + x;
                bool hand = handMarked != null && handMarked[index] && stash.IsHandPainted(cell);
                bool touched = layer.Touched[index] && !hand;
                for (int l = 0; l < layers; l++)
                {
                    if (hand)
                    {
                        // Exactly as painted: not the ground kept from before the feature, nor the feature's paint.
                        baseWeights[l] = lastWeights[l] = maps[y, x, l];
                        continue;
                    }

                    baseWeights[l] = bases[offset + l];
                    lastWeights[l] = touched ? layer.Values[offset + l] : bases[offset + l];
                    float shift = Mathf.Abs(maps[y, x, l] - lastWeights[l]);
                    if (shift > PaintTolerance * 0.25f)
                    {
                        px0 = Mathf.Min(px0, x); py0 = Mathf.Min(py0, y); px1 = Mathf.Max(px1, x); py1 = Mathf.Max(py1, y);
                        paintedLayers[l] = true;
                        if (shift > 0.1f)
                        {
                            paintBlocks.Add((y / ChangeBlock) * 100000 + x / ChangeBlock); // enough to change a ground rule's answer
                        }
                    }

                    maps[y, x, l] = lastWeights[l];
                }

                if (touched)
                {
                    stash.SetAlpha(cell, baseWeights, lastWeights);
                }
                else if (inStash[index] && stash.TryGetAlpha(cell, baseWeights, lastWeights))
                {
                    released.Add(cell);
                }
            }
        }

        Step(step, "paint: into the stash");
        stash.RemoveAlphas(released);
        Step(step, "paint: stash released");
        if (px1 < 0)
        {
            return; // the paint came out as it was
        }

        // Only what came out different is written, and only the paint textures holding a changed layer are recorded for undo.
        var changed = new float[py1 - py0 + 1, px1 - px0 + 1, layers];
        for (int y = py0; y <= py1; y++)
        {
            for (int x = px0; x <= px1; x++)
            {
                for (int l = 0; l < layers; l++)
                {
                    changed[y - py0, x - px0, l] = maps[y, x, l];
                }
            }
        }

        // For undo: the rectangle that changed, before and after (PaintUndoStep), or the paint textures holding a changed
        // layer whole where the rectangle would cost more (a change across most of the terrain).
        Texture2D[] textures = data.alphamapTextures;
        var touchedTextures = new HashSet<int>();
        for (int l = 0; l < layers; l++)
        {
            if (paintedLayers[l] && l / 4 < textures.Length) touchedTextures.Add(l / 4);
        }

        var changedRect = new RectInt(rect.x + px0, rect.y + py0, px1 - px0 + 1, py1 - py0 + 1);
        long texturesCost = touchedTextures.Count * (long)data.alphamapWidth * data.alphamapHeight * 4;
        if (withoutUndo == 0 && EditorUtility.IsPersistent(data) && PaintUndoStep.Cost(changedRect, layers) < texturesCost)
        {
            PaintUndoStep.Record(data, changedRect, data.GetAlphamaps(changedRect.x, changedRect.y, changedRect.width, changedRect.height),
                                 changed, "Build World");
        }
        else
        {
            foreach (int texture in touchedTextures) RecordBeforeChange(textures[texture]);
        }

        RecordBeforeChange(data);
        data.SetAlphamaps(rect.x + px0, rect.y + py0, changed);
        NoteBlocks(grid, rect, paintBlocks, true);
        Step(step, "paint: write");
    }

    // The cells of a rectangle (grid cells x + y × resolution) that a stash list holds, as flags by the rectangle's own index.
    private static bool[] CellsIn(IEnumerable<int> cells, RectInt rect, int resolution)
    {
        var marked = new bool[rect.width * rect.height];
        foreach (int cell in cells)
        {
            int x = cell % resolution, y = cell / resolution;
            if (x >= rect.xMin && x < rect.xMax && y >= rect.yMin && y < rect.yMax)
            {
                marked[(y - rect.y) * rect.width + x - rect.x] = true;
            }
        }

        return marked;
    }

    // A step of a build's paint or grass that took long enough to mention: listed after that stage's total in the build's
    // report, as a part of it (with the features' own).
    private static void Step(System.Diagnostics.Stopwatch step, string what)
    {
        if (step.ElapsedMilliseconds >= 50) PaintTimings.Add($"{what} {step.ElapsedMilliseconds} ms");
        step.Restart();
    }

    // ------------------------------------------------------------------ grass and trees

    private static void ClearDetails(Terrain terrain, WorldTerrainStash stash, List<WorldFeature> shaping, List<FeatureBuilder> builders, List<Rect> focus = null)
    {
        TerrainData data = terrain.terrainData;
        int resolution = data.detailResolution;
        int prototypes = data.detailPrototypes.Length;
        if (resolution == 0 || prototypes == 0)
        {
            return;
        }

        TerrainGrid grid = TerrainGrid.Details(terrain);
        int square = resolution * resolution;
        RectInt rect = Focused(grid, WorkRect(grid, terrain, shaping, stash.DetailCells.Select(key => key % square), resolution), focus);
        if (rect.width == 0 || rect.height == 0)
        {
            return;
        }

        var step = System.Diagnostics.Stopwatch.StartNew();
        var clear = new ClearLayer(terrain, rect);
        foreach (FeatureBuilder builder in builders)
        {
            builder.ClearDetails(clear);
        }

        Step(step, "grass: the features");
        var released = new HashSet<int>();
        // Which plants the stash holds in each cell, marked from its own list (a bit per plant), as for the paint: asking it
        // about every cell for every plant was 21 million questions in the Haven. Those marked are asked as before.
        int[] keptPlants = prototypes <= 32 ? new int[rect.width * rect.height] : null;
        if (keptPlants != null)
        {
            foreach (int key in stash.DetailCells)
            {
                int plant = key / square, at = key % square, cx = at % resolution, cy = at / resolution;
                if (plant < 32 && cx >= rect.xMin && cx < rect.xMax && cy >= rect.yMin && cy < rect.yMax)
                {
                    keptPlants[(cy - rect.y) * rect.width + cx - rect.x] |= 1 << plant;
                }
            }
        }

        for (int prototype = 0; prototype < prototypes; prototype++)
        {
            int[,] cells = data.GetDetailLayer(rect.x, rect.y, rect.width, rect.height, prototype);
            bool changed = false;
            for (int y = 0; y < rect.height; y++)
            {
                for (int x = 0; x < rect.width; x++)
                {
                    int key = prototype * square + (rect.y + y) * resolution + rect.x + x;
                    int cell = y * rect.width + x;
                    int baseValue = 0, last = 0;
                    bool kept = (keptPlants == null || ((keptPlants[cell] >> prototype) & 1) != 0) && stash.TryGetDetail(key, out baseValue, out last);
                    bool clearHere = clear.Clear[cell];
                    int wanted = clear.Wanted(cell, prototype);
                    if (!kept && !clearHere && wanted < 0)
                    {
                        continue; // no feature here and nothing kept: the common case, untouched
                    }

                    int current = cells[y, x];
                    int value = ClearLayer.Decide(kept, baseValue, last, current, clearHere, wanted,
                                                  out int keepBase, out int keepLast, out bool release);
                    if (value != current)
                    {
                        cells[y, x] = value;
                        changed = true;
                    }

                    if (release)
                    {
                        released.Add(key);
                    }
                    else if (kept || value != keepBase)
                    {
                        stash.SetDetail(key, keepBase, keepLast);
                    }
                }
            }

            if (changed)
            {
                RecordBeforeChange(data);
                data.SetDetailLayer(rect.x, rect.y, prototype, cells);
            }
        }

        Step(step, $"grass: {prototypes} plant(s) read, kept and written");
        stash.RemoveDetails(released);
        Step(step, "grass: stash released");
    }

    private const float TreeClearMargin = 6f;
    private const float TreeCell = 32f;

    // focus: where the features changed (where they were and are now, and hand edits); null: everywhere. Which trees a
    // feature clears depends on where it lies, not on the ground: outside these places every tree stays as it is, standing or
    // kept, and only the trees inside are asked again (150 000 in the Haven were, on every build: 4 s).
    private static void ClearTrees(Terrain terrain, WorldTerrainStash stash, List<FeatureBuilder> builders, List<Rect> focus = null)
    {
        TerrainData data = terrain.terrainData;
        if (data.treeInstanceCount == 0 && stash.Trees.Count == 0)
        {
            return;
        }

        Vector3 origin = terrain.transform.position;
        Vector3 size = data.size;
        Vector2 World(Vector3 normalised) => new Vector2(origin.x + normalised.x * size.x, origin.z + normalised.z * size.z);

        // Every tree (standing, and kept in the stash) goes into a grid of cells; each feature then asks only the trees in the cells its
        // footprint covers. Asking every feature about every tree took minutes on a large terrain (150 000 trees, 46 features: 177 s).
        TreeInstance[] standing = data.treeInstances;
        List<WorldTerrainStash.StashedTree> kept = stash.Trees;
        int total = standing.Length + kept.Count;
        var points = new Vector2[total];
        for (int i = 0; i < standing.Length; i++)
        {
            points[i] = World(standing[i].position);
        }

        for (int i = 0; i < kept.Count; i++)
        {
            points[standing.Length + i] = World(kept[i].position);
        }

        int cells = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(size.x, size.z) / TreeCell));
        var grid = new List<int>[cells * cells];
        int CellOf(float value, float from, float extent) => Mathf.Clamp((int)((value - from) / Mathf.Max(0.001f, extent) * cells), 0, cells - 1);
        for (int i = 0; i < total; i++)
        {
            int key = CellOf(points[i].y, origin.z, size.z) * cells + CellOf(points[i].x, origin.x, size.x);
            (grid[key] ??= new List<int>()).Add(i);
        }

        var cleared = new bool[total];
        var asked = new bool[total];
        List<Rect> near = focus?.Select(r => new Rect(r.x - TreeClearMargin, r.y - TreeClearMargin, r.width + TreeClearMargin * 2f, r.height + TreeClearMargin * 2f)).ToList();
        for (int i = 0; i < total; i++)
        {
            asked[i] = near == null || near.Any(r => r.Contains(points[i]));
            if (!asked[i] && i >= standing.Length)
            {
                cleared[i] = true; // kept away from somewhere nothing changed: it stays kept
            }
        }

        var visit = new HashSet<int>();
        foreach (FeatureBuilder builder in builders)
        {
            // An open line (path, river, ravine, cliff line) only near its own samples: a long, curving one has a bounding box covering much
            // of the map. A loop (outcrop, area) by its box, as what lies inside it may count too.
            visit.Clear();
            float margin = builder.Feature.Reach + TreeClearMargin;
            SplineLine line = builder.Line;
            if (line != null && !line.Closed && line.Count > 1)
            {
                foreach (Vector3 sample in line.Points)
                {
                    int x0 = CellOf(sample.x - margin, origin.x, size.x), x1 = CellOf(sample.x + margin, origin.x, size.x);
                    int y0 = CellOf(sample.z - margin, origin.z, size.z), y1 = CellOf(sample.z + margin, origin.z, size.z);
                    for (int y = y0; y <= y1; y++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            visit.Add(y * cells + x);
                        }
                    }
                }
            }
            else
            {
                Rect area = FlatRect(builder.Feature.WorldBounds());
                int x0 = CellOf(area.xMin - margin, origin.x, size.x), x1 = CellOf(area.xMax + margin, origin.x, size.x);
                int y0 = CellOf(area.yMin - margin, origin.z, size.z), y1 = CellOf(area.yMax + margin, origin.z, size.z);
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        visit.Add(y * cells + x);
                    }
                }
            }

            foreach (int key in visit)
            {
                List<int> here = grid[key];
                if (here == null)
                {
                    continue;
                }

                foreach (int tree in here)
                {
                    if (asked[tree] && !cleared[tree] && builder.ClearsTree(points[tree]))
                    {
                        cleared[tree] = true;
                    }
                }
            }
        }

        // Changed in place: a cleared tree's slot takes a tree given back, or else the last tree, instead of every later tree
        // moving up one. Ctrl+Z puts the list back by what changed in it, and a tree cleared near the front of the Haven's
        // 131 000 changed them all (see MostChangesByDiff); felled trees are kept by index too, so fewer move for them as well.
        // The stash's trees likewise: those still kept stay where they were, new ones go on the end.
        var holes = new List<int>();
        var stashed = new List<WorldTerrainStash.StashedTree>();
        var givenBack = new List<TreeInstance>();
        for (int i = 0; i < kept.Count; i++)
        {
            if (cleared[standing.Length + i])
            {
                stashed.Add(kept[i]);
            }
            else if (kept[i].prototypeIndex < data.treePrototypes.Length)
            {
                givenBack.Add(kept[i].ToTree()); // the feature moved away: the tree comes back
            }
        }

        for (int i = 0; i < standing.Length; i++)
        {
            if (cleared[i])
            {
                stashed.Add(new WorldTerrainStash.StashedTree(standing[i]));
                holes.Add(i);
            }
        }

        int moved = holes.Count + givenBack.Count; // trees newly cleared, or given back
        stash.Trees.Clear();
        stash.Trees.AddRange(stashed);
        if (moved == 0)
        {
            return; // the same trees stand: writing all of them again (150 000 in the Haven) changed nothing
        }

        var standingKept = new List<TreeInstance>(standing);
        int filled = 0;
        foreach (TreeInstance tree in givenBack)
        {
            if (filled < holes.Count) standingKept[holes[filled++]] = tree;
            else standingKept.Add(tree);
        }

        // The holes left (lowest first, highest last): the last tree moves into the lowest, or is dropped where it is a hole.
        for (int low = filled, high = holes.Count - 1; low <= high;)
        {
            int last = standingKept.Count - 1;
            if (holes[high] == last)
            {
                high--;
            }
            else
            {
                standingKept[holes[low++]] = standingKept[last];
            }

            standingKept.RemoveAt(last);
        }

        RecordBeforeChange(data, holes.Count + givenBack.Count);
        data.SetTreeInstances(standingKept.ToArray(), true);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The grid rectangle a build works on: every shaping feature's footprint on this terrain plus every cell
    /// kept in the stash (so cells a feature left get their ground back).</summary>
    private static RectInt WorkRect(TerrainGrid grid, Terrain terrain, List<WorldFeature> shaping, IEnumerable<int> kept, int resolution)
    {
        int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
        Rect terrainRect = FlatRect(terrain);
        foreach (WorldFeature feature in shaping)
        {
            Rect rect = FlatRect(feature.WorldBounds());
            if (!rect.Overlaps(terrainRect))
            {
                continue;
            }

            RectInt cells = grid.Cells(rect);
            if (cells.width == 0 || cells.height == 0)
            {
                continue;
            }

            xMin = Mathf.Min(xMin, cells.xMin);
            yMin = Mathf.Min(yMin, cells.yMin);
            xMax = Mathf.Max(xMax, cells.xMax);
            yMax = Mathf.Max(yMax, cells.yMax);
        }

        foreach (int cell in kept)
        {
            int x = cell % resolution, y = cell / resolution;
            xMin = Mathf.Min(xMin, x);
            yMin = Mathf.Min(yMin, y);
            xMax = Mathf.Max(xMax, x + 1);
            yMax = Mathf.Max(yMax, y + 1);
        }

        if (xMin == int.MaxValue)
        {
            return new RectInt(0, 0, 0, 0);
        }

        xMin = Mathf.Clamp(xMin, 0, resolution);
        yMin = Mathf.Clamp(yMin, 0, resolution);
        xMax = Mathf.Clamp(xMax, 0, resolution);
        yMax = Mathf.Clamp(yMax, 0, resolution);
        return new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    private static void EnsureStash(WorldTerrain world)
    {
        if (world.Stash != null)
        {
            return;
        }

        TerrainData data = world.GetComponent<Terrain>().terrainData;
        string dataPath = AssetDatabase.GetAssetPath(data);
        string folder = string.IsNullOrEmpty(dataPath) ? "Assets/_Project/Data/World" : Path.GetDirectoryName(dataPath).Replace('\\', '/');
        Directory.CreateDirectory(folder);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{data.name} World.asset");
        var stash = ScriptableObject.CreateInstance<WorldTerrainStash>();
        AssetDatabase.CreateAsset(stash, path);
        Undo.RecordObject(world, "Build World");
        world.Stash = stash;
    }

    public static Rect FlatRect(Terrain terrain)
    {
        Vector3 p = terrain.transform.position, s = terrain.terrainData.size;
        return new Rect(p.x, p.z, s.x, s.z);
    }

    public static Rect FlatRect(Bounds bounds) => Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);

    /// <summary>
    /// The terrains to build, with every neighbour that shares an edge a shaping feature crosses (a river from the meadow
    /// into the forest). Both sides of such an edge take one height (<see cref="ShareEdges"/>) only when both are built:
    /// building one alone samples the feature on its own grid again and leaves a step at the seam. A neighbour brought in
    /// may bring its own neighbours the same way.
    /// </summary>
    public static List<Terrain> WithSeamNeighbours(List<Terrain> terrains, List<WorldFeature> all)
    {
        var result = new List<Terrain>(terrains);
        for (int i = 0; i < result.Count; i++)
        {
            Terrain built = result[i];
            Rect here = FlatRect(built);
            foreach (Terrain other in Terrain.activeTerrains)
            {
                if (result.Contains(other) || other.terrainData == null || other.gameObject.scene != built.gameObject.scene
                    || other.GetComponent<WorldTerrain>() == null)
                {
                    continue;
                }

                Rect there = FlatRect(other);
                if (SharesEdge(here, there) && all.Any(f => f != null && f.ShapesTerrain
                        && FlatRect(f.WorldBounds()).Overlaps(here) && FlatRect(f.WorldBounds()).Overlaps(there)))
                {
                    result.Add(other);
                }
            }
        }

        return result;
    }

    /// <summary>Whether two terrain rectangles meet along an edge (not just at a corner).</summary>
    public static bool SharesEdge(Rect a, Rect b)
    {
        const float Touch = 0.01f;
        bool sideBySide = (Mathf.Abs(a.xMax - b.xMin) < Touch || Mathf.Abs(b.xMax - a.xMin) < Touch)
                          && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > Touch;
        bool endToEnd = (Mathf.Abs(a.yMax - b.yMin) < Touch || Mathf.Abs(b.yMax - a.yMin) < Touch)
                        && Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > Touch;
        return sideBySide || endToEnd;
    }

    internal static string PathOf(WorldFeature feature)
    {
        string path = feature.name;
        for (Transform t = feature.transform.parent; t != null; t = t.parent)
        {
            path = t.name + "/" + path;
        }

        return path;
    }

    /// <summary>Rebakes every NavMesh Surface in the open scenes (monsters and residents walk the new ground).</summary>
    public static string RebakeNavMesh()
    {
        // It bakes every surface in every open scene, and a rebake deletes the NavMesh a surface held: with a Haven prototype open
        // beside the Haven, the Haven's own would go too (HavenPrototypeScene).
        if (HavenPrototypeScene.HavenOpenBesideAPrototype())
        {
            return "no NavMesh rebaked: the Haven is open beside a Haven prototype; close one of them first";
        }

        NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>();
        int marks = 0;
        if (surfaces.Length > 0)
        {
            // Deep water marked first, so the bake keeps creatures that don't swim out of it (DeepWater).
            marks = DeepWaterMarks.Rebuild();
            NavMeshAssetManager.instance.StartBakingSurfaces(surfaces);
        }

        return $"rebaking {surfaces.Length} NavMesh surface(s), {marks} deep water marks";
    }

    // ------------------------------------------------------------------ objects on reshaped ground

    /// <summary>Moves objects standing on the ground (props, nodes, buildings) up or down with it when a build reshapes
    /// the ground under them. Objects the features generate, and objects not resting on the ground, are left alone.</summary>
    private sealed class GroundGlue
    {
        private readonly List<(Transform transform, Vector2 xz, float bottom)> candidates = new List<(Transform, Vector2, float)>();
        private readonly Dictionary<Transform, float> moves = new Dictionary<Transform, float>();

        public GroundGlue(List<Terrain> terrains, List<WorldFeature> features)
        {
            var scenes = terrains.Where(t => t.GetComponent<WorldTerrain>().KeepObjectsOnGround).Select(t => t.gameObject.scene).Distinct();
            var owners = new HashSet<Transform>(features.Select(f => f.transform));
            foreach (UnityEngine.SceneManagement.Scene scene in scenes)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    Collect(root.transform, owners);
                }
            }
        }

        private void Collect(Transform t, HashSet<Transform> owners)
        {
            if (owners.Contains(t) || t.GetComponent<Terrain>() != null || !t.gameObject.activeInHierarchy)
            {
                return;
            }

            bool grounded = PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject) || t.GetComponent<SaveableEntity>() != null;
            Renderer[] renderers = grounded ? t.GetComponentsInChildren<Renderer>() : null;
            if (grounded && renderers.Length > 0 && t.GetComponentInChildren<WorldFeature>(true) == null &&
                t.GetComponentInChildren<Terrain>(true) == null)
            {
                Bounds bounds = renderers[0].bounds;
                foreach (Renderer renderer in renderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                }

                // A whole map or village packed into one prefab does not stand on one spot: look inside it instead.
                if (bounds.size.x < 40f && bounds.size.z < 40f)
                {
                    candidates.Add((t, SplineLine.Flat(t.position), bounds.min.y));
                    return; // an object and its children move together
                }
            }

            foreach (Transform child in t)
            {
                Collect(child, owners);
            }
        }

        /// <summary>Notes the height change under each object resting on this layer's ground (within 0.8 m).</summary>
        public void Record(HeightLayer layer)
        {
            foreach (var (transform, xz, bottom) in candidates)
            {
                Vector2 g = layer.Grid.GridPosition(xz);
                int x = Mathf.RoundToInt(g.x), y = Mathf.RoundToInt(g.y);
                if (x < layer.Rect.xMin || y < layer.Rect.yMin || x >= layer.Rect.xMax || y >= layer.Rect.yMax)
                {
                    continue;
                }

                int i = layer.IndexOf(x, y);
                float before = layer.Original[i];
                float after = layer.Touched[i] ? layer.Values[i] : layer.Base[i];
                if (Mathf.Abs(after - before) > 0.01f && Mathf.Abs(bottom - before) < 0.8f)
                {
                    moves[transform] = after - before;
                }
            }
        }

        public void Apply(List<Terrain> terrains)
        {
            foreach (KeyValuePair<Transform, float> move in moves)
            {
                Undo.RecordObject(move.Key, "Build World");
                move.Key.position += Vector3.up * move.Value;
            }
        }
    }
}

/// <summary>Holds a world's terrain and stash back from a save that is not its scene's (WorldBuilder.HoldBackTerrains).</summary>
public sealed class WorldTerrainSaveGuard : AssetModificationProcessor
{
    private static string[] OnWillSaveAssets(string[] paths) => WorldBuilder.HoldBackTerrains(paths);
}
