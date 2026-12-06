using System;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// World mode: placing (World Tools › Place), the Scatter Brush, the Biome Brush and World: Select are Unity tools, like Move and Rotate
/// (the way Unreal's modes and Polybrush work). Only one works at a time; picking another tool (W, E, R, the Tools
/// overlay) ends the one working cleanly, Esc goes back to the tool used before, and while one works the Move handles
/// are gone, so a click in the Scene view never drags something by mistake.
/// <para>The tools only hold the tool slot: the placer and the brushes do the work, as before, and start and stop the
/// tool themselves (<see cref="Enter{T}"/>, <see cref="Leave{T}"/>). The "World tool" panel in the Scene view shows the
/// working tool's settings.</para>
/// </summary>
[InitializeOnLoad]
public static class WorldMode
{
    private static Tool returnTool = Tool.Move;
    private static Type returnType;
    private static int deactivating;
    private static bool leaveQueued;
    private static bool reloading = true;

    /// <summary>Just after a script reload, while Unity puts back the tool that was active: no windows popping open.
    /// Over once the Editor has run its first frames after the reload (not a timer, so a quick pick still works).</summary>
    internal static bool JustReloaded => reloading;

    static WorldMode()
    {
        EditorApplication.delayCall += () => EditorApplication.delayCall += () => reloading = false;

        // The world tools are for editing: entering Play mode stops them (Biome paint writes the terrain asset itself,
        // which would outlive Play mode).
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                PrefabPlacer.Stop();
                ScatterBrush.StopPainting();
                BiomeBrush.StopPainting();
                Leave<SelectTool>(); // Delete, Replace and Thin on play-mode objects would be lost on exit
                WorldFeatureEditor.FinishDrawing();
            }
        };

        // The tool to go back to: the last one before a world tool took over. Only its type is read here: Tools.current
        // during a switch can make Unity pick a tool again inside the switch, which it refuses.
        ToolManager.activeToolChanging += () =>
        {
            Type type = ToolManager.activeToolType;
            if (type != null && !IsWorldTool(type))
            {
                returnType = type;
                returnTool = BuiltIn(type);
            }
        };
    }

    /// <summary>Unity's own tool for its tool type (MoveTool is Move...); Custom for any other.</summary>
    internal static Tool BuiltIn(Type type) => type?.Name switch
    {
        "MoveTool" => Tool.Move,
        "RotateTool" => Tool.Rotate,
        "ScaleTool" => Tool.Scale,
        "RectTool" => Tool.Rect,
        "TransformTool" => Tool.Transform,
        "ViewModeTool" => Tool.View,
        _ => Tool.Custom,
    };

    public static bool IsWorldTool(Type type) =>
        type == typeof(PlaceTool) || type == typeof(ScatterTool) || type == typeof(BiomeTool) || type == typeof(SelectTool)
        || type == typeof(DrawTool);

    public static bool IsActive<T>() where T : EditorTool => ToolManager.activeToolType == typeof(T);

    /// <summary>The world tool T takes the tool slot (the one working before stops).</summary>
    public static void Enter<T>() where T : EditorTool
    {
        if (!IsActive<T>())
        {
            ToolManager.SetActiveTool<T>();
        }
    }

    /// <summary>T stopped working: back to the tool used before it (not while Unity is switching away from it).</summary>
    public static void Leave<T>() where T : EditorTool
    {
        if (deactivating > 0 || !IsActive<T>())
        {
            return;
        }

        if (returnTool == Tool.Custom && returnType != null && !IsWorldTool(returnType))
        {
            // Another custom tool, maybe a component's (Splines, ProBuilder) whose object is no longer selected: Move
            // when it cannot come back.
            try
            {
                ToolManager.SetActiveTool(returnType);
            }
            catch (Exception)
            {
                // falls through to Move below
            }

            if (ToolManager.activeToolType != returnType)
            {
                Tools.current = Tool.Move;
            }
        }
        else
        {
            Tools.current = returnTool == Tool.None || returnTool == Tool.Custom ? Tool.Move : returnTool;
        }
    }

    /// <summary>Unity is switching away from a world tool: stop its work without switching again.</summary>
    internal static void Deactivated(Action stop)
    {
        deactivating++;
        try
        {
            stop();
        }
        finally
        {
            deactivating--;
        }
    }

    /// <summary>A world tool holding the slot with nothing working (after a script reload, or a brush window closed):
    /// hand the slot back.</summary>
    internal static void LeaveIfIdle<T>(bool working) where T : EditorTool
    {
        if (working && !EditorApplication.isPlaying || leaveQueued)
        {
            return;
        }

        leaveQueued = true; // once, not on every redraw until it runs
        EditorApplication.delayCall += () =>
        {
            leaveQueued = false;
            Leave<T>();
        };
    }
}

[EditorTool("World: Place")]
public sealed class PlaceTool : EditorTool
{
    public override GUIContent toolbarIcon => EditorGUIUtility.TrIconContent("Prefab Icon", "World: Place (pick a tile in World Tools › Place)");

    public override void OnActivated()
    {
        // Picked from the Tools overlay with nothing chosen: show the pictures to choose from (not when Unity only puts
        // the tool back after a script reload).
        if (PrefabPlacer.Active == null && !WorldMode.JustReloaded && !EditorApplication.isPlaying)
        {
            EditorApplication.delayCall += () => WorldToolsWindow.Open(WorldToolsWindow.Tab.Place);
        }

        WorldMode.LeaveIfIdle<PlaceTool>(PrefabPlacer.Active != null);
    }

    public override void OnWillBeDeactivated() => WorldMode.Deactivated(PrefabPlacer.Stop);

    public override void OnToolGUI(EditorWindow window)
    {
        if (Event.current.type == EventType.Layout)
        {
            WorldMode.LeaveIfIdle<PlaceTool>(PrefabPlacer.Active != null);
        }
    }
}

[EditorTool("World: Scatter Brush")]
public sealed class ScatterTool : EditorTool
{
    public override GUIContent toolbarIcon => EditorGUIUtility.TrIconContent("TerrainInspector.TerrainToolPlantTrees", "World: Scatter Brush");

    public override void OnActivated() => WorldMode.LeaveIfIdle<ScatterTool>(ScatterBrush.IsPainting || ScatterBrush.StartPainting(!WorldMode.JustReloaded));

    public override void OnWillBeDeactivated() => WorldMode.Deactivated(ScatterBrush.StopPainting);

    public override void OnToolGUI(EditorWindow window)
    {
        if (Event.current.type == EventType.Layout)
        {
            WorldMode.LeaveIfIdle<ScatterTool>(ScatterBrush.IsPainting);
        }
    }
}

[EditorTool("World: Biome Brush")]
public sealed class BiomeTool : EditorTool
{
    public override GUIContent toolbarIcon => EditorGUIUtility.TrIconContent("TerrainInspector.TerrainToolSplat", "World: Biome Brush");

    public override void OnActivated() => WorldMode.LeaveIfIdle<BiomeTool>(BiomeBrush.IsPainting || BiomeBrush.StartPainting(!WorldMode.JustReloaded));

    public override void OnWillBeDeactivated() => WorldMode.Deactivated(BiomeBrush.StopPainting);

    public override void OnToolGUI(EditorWindow window)
    {
        if (Event.current.type == EventType.Layout)
        {
            WorldMode.LeaveIfIdle<BiomeTool>(BiomeBrush.IsPainting);
        }
    }
}

/// <summary>Drawing a World Builder feature (a river, path, cliff, area; from World Tools › Build or a preset) holds the
/// tool slot like the other World tools: no Move handle where the first point goes, and a World tool working stops.</summary>
[EditorTool("World: Draw Feature")]
public sealed class DrawTool : EditorTool
{
    public override GUIContent toolbarIcon => EditorGUIUtility.TrIconContent("EditCollider", "World: Draw Feature (pick a feature or preset in World Tools › Build)");

    public override void OnActivated() => WorldMode.LeaveIfIdle<DrawTool>(WorldFeatureEditor.IsDrawing);

    public override void OnWillBeDeactivated() => WorldMode.Deactivated(WorldFeatureEditor.FinishDrawing);

    public override void OnToolGUI(EditorWindow window)
    {
        if (Event.current.type == EventType.Layout)
        {
            WorldMode.LeaveIfIdle<DrawTool>(WorldFeatureEditor.IsDrawing);
        }
    }
}

/// <summary>The working world tool's settings in the Scene view: shown only while one works (Place, Scatter, Biome),
/// like the panels Unity's own tools bring up.</summary>
[Overlay(typeof(SceneView), Id, "World tool", true)]
public sealed class WorldToolSettingsOverlay : Overlay, ITransientOverlay
{
    private const string Id = "safe-haven-world-tool-settings";

    public bool visible => WorldMode.IsWorldTool(ToolManager.activeToolType);

    public override VisualElement CreatePanelContent()
    {
        var root = new VisualElement { style = { width = 290f } };
        root.Add(new IMGUIContainer(OnGUI));
        return root;
    }

    private static void OnGUI()
    {
        EditorGUIUtility.labelWidth = 90f;
        if (WorldMode.IsActive<PlaceTool>() && PrefabPlacer.Active != null)
        {
            (int look, int count) = PrefabPlacer.Showing;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(count > 1 ? $"{PrefabPlacer.Active.name}  ·  look {look + 1}/{count}" : PrefabPlacer.Active.name, EditorStyles.boldLabel);
                if (GUILayout.Button(new GUIContent("Stop", "Esc"), GUILayout.Width(44f)))
                {
                    PrefabPlacer.Stop();
                }
            }

            WorldToolsWindow.DrawPlacementSettings(true);
        }
        else if (WorldMode.IsActive<ScatterTool>())
        {
            ScatterBrush.DrawQuickSettings();
        }
        else if (WorldMode.IsActive<BiomeTool>())
        {
            BiomeBrush.DrawQuickSettings();
        }
        else if (WorldMode.IsActive<SelectTool>())
        {
            WorldSelect.DrawQuickSettings();
        }
        else if (WorldMode.IsActive<DrawTool>() && WorldFeatureEditor.Drawing != null)
        {
            WorldFeature feature = WorldFeatureEditor.Drawing;
            int points = feature.Spline != null ? feature.Spline.Count : 0;
            GUILayout.Label($"Drawing {feature.name}  ·  {points} point(s)", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Finish", "Enter: build it")))
                {
                    WorldFeatureEditor.FinishDrawing();
                }

                if (GUILayout.Button(new GUIContent("Cancel", "Esc: removed when it has no shape yet, else finished as it is")))
                {
                    WorldFeatureEditor.CancelDrawing();
                }
            }

            EditorGUILayout.LabelField("Click: add a point · Backspace: take the last away", EditorStyles.miniLabel);
        }
    }
}
