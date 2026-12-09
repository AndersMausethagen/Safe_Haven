using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

/// <summary>
/// Unity's terrain brushes switched on from World Tools, the way Unreal's Landscape mode picks a tool: one click selects
/// the terrain in view and turns the brush on, ready to drag (its size and strength in the brush overlay in the Scene
/// view). Terrain Tools' brushes when the package is there, Unity's built-in ones otherwise.
/// </summary>
public static class TerrainBrushes
{
    public sealed class Brush
    {
        public readonly string Name;
        public readonly string Tip;
        private readonly string overlay;
        private readonly string builtIn;
        private Type type;
        private bool looked;

        public Brush(string name, string tip, string overlay, string builtIn = null)
        {
            Name = name;
            Tip = tip;
            this.overlay = overlay;
            this.builtIn = builtIn;
        }

        /// <summary>The tool type (null: neither the package's nor a built-in one is there).</summary>
        public Type Type
        {
            get
            {
                if (!looked)
                {
                    looked = true;
                    type = Find(overlay) ?? Find(builtIn);
                }

                return type;
            }
        }

        public bool IsOn => Type != null && ToolManager.activeToolType == Type && SelectedTerrain() != null;
    }

    /// <summary>Unreal's Sculpt tools, in its order: Sculpt, Smooth, Flatten, Ramp, Erosion, Noise...</summary>
    public static readonly Brush[] Sculpt =
    {
        new Brush("Sculpt", "Raise the ground where you drag; hold Shift to lower it", "PaintHeightToolOvl", "PaintHeightTool"),
        new Brush("Smooth", "Smooth bumps and sharp edges away", "SmoothHeightToolOvl", "SmoothHeightTool"),
        new Brush("Flatten", "Bring the ground to one height (Shift + click takes the height under the mouse)", "SetHeightToolOvl", "SetHeightTool"),
        new Brush("Ramp", "A ramp between two points: Ctrl + click the start, then drag to the end", "BridgeToolOvl"),
        new Brush("Erosion", "Rain wears gullies into the slopes where you drag", "HydroErosionToolOvl"),
        new Brush("Noise", "Rough the ground up with noise", "NoiseHeightToolOvl"),
        new Brush("Terrace", "Steps across a slope", "TerraceErosionOvl"),
        new Brush("Stamp", "Stamp a shape (a brush mask) into the ground", "StampToolOvl", "StampTool"),
        new Brush("Copy", "Copy ground from one place to another: Ctrl + click the source, then drag", "CloneBrushToolOvl"),
        new Brush("Holes", "Cut holes in the terrain (cave mouths)", "PaintHolesToolOvl", "PaintHolesTool"),
    };

    /// <summary>The rest of Terrain Tools' height brushes.</summary>
    public static readonly Brush[] More =
    {
        new Brush("Slope Flatten", "Flatten along the slope, keeping its fall", "SlopeFlattenToolOvl"),
        new Brush("Smudge", "Push the ground along the drag", "SmudgeHeightToolOvl"),
        new Brush("Pinch", "Pull the ground in to a ridge or out to a bowl", "PinchHeightToolOvl"),
        new Brush("Twist", "Twist the ground around the brush", "TwistHeightToolOvl"),
        new Brush("Contrast", "Sharpen or soften the differences in height", "ContrastToolOvl"),
        new Brush("Sharpen Peaks", "Sharpen ridges and peaks", "SharpenPeaksToolOvl"),
        new Brush("Thermal Erosion", "Loose ground slides down until it rests (talus)", "ThermalErosionToolOvl"),
        new Brush("Wind Erosion", "Wind carries the ground along", "WindErosionToolOvl"),
    };

    public static readonly Brush PaintGround = new Brush("Paint", "Paint a ground layer", "PaintTextureToolOvl", "PaintTextureTool");
    public static readonly Brush PaintPlants = new Brush("Grass", "Paint grass and small plants (the terrain's details)", "PaintDetailsTool", "PaintDetailsTool");

    private static Type Find(string name) =>
        string.IsNullOrEmpty(name) ? null : TypeCache.GetTypesDerivedFrom<EditorTool>().FirstOrDefault(t => t.Name == name && !t.IsAbstract);

    // TryGetComponent: GetComponent gives a "missing" object that only compares equal to null, so ?? would never fall through.
    private static Terrain SelectedTerrain() =>
        Selection.activeGameObject != null && Selection.activeGameObject.TryGetComponent(out Terrain terrain) ? terrain : null;

    /// <summary>Selects the terrain (the one in view when none is given) and turns the brush on. False when there is no
    /// terrain or no such brush.</summary>
    public static bool Use(Brush brush, Terrain terrain = null, Action then = null)
    {
        terrain = terrain != null ? terrain : SelectedTerrain() ?? WorldToolsWindow.FocusTerrain();
        if (terrain == null || brush.Type == null)
        {
            SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(terrain == null ? "No terrain in view" : $"No {brush.Name} brush here"), 2.0);
            return false;
        }

        void TurnOn()
        {
            ToolManager.SetActiveTool(brush.Type);
            then?.Invoke();
            SceneView.lastActiveSceneView?.Focus();
            SceneView.RepaintAll();
        }

        if (Selection.activeGameObject == terrain.gameObject)
        {
            TurnOn();
        }
        else
        {
            Selection.activeGameObject = terrain.gameObject;
            EditorApplication.delayCall += TurnOn; // the terrain's tools are offered once the selection has gone through
        }

        return true;
    }

    /// <summary>Paints with this ground layer: it joins the terrain if missing (GroundLayerPainter), then the Paint brush is
    /// on with the layer chosen (<paramref name="notChosen"/> runs when the brush would not take it).</summary>
    public static bool Paint(Terrain terrain, TerrainLayer layer, Action notChosen = null) =>
        Use(PaintGround, terrain, () => { if (!Choose(layer)) notChosen?.Invoke(); });

    /// <summary>The layer the Paint brush lays (true when it took).</summary>
    public static bool Choose(TerrainLayer layer)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
        bool took = false;
        PropertyInfo instance = PaintGround.Type?.GetProperty("instance", any);
        object single = instance != null && instance.GetMethod != null && instance.GetMethod.IsStatic ? instance.GetValue(null) : null;
        foreach (object tool in new[] { ActiveTool(), single })
        {
            if (tool == null || tool.GetType() != PaintGround.Type)
            {
                continue;
            }

            MethodInfo set = tool.GetType().GetMethod("SetSelectedTerrainLayer", any, null, new[] { typeof(TerrainLayer) }, null);
            if (set != null)
            {
                set.Invoke(tool, new object[] { layer });
            }
            else
            {
                tool.GetType().GetField("m_SelectedTerrainLayer", any)?.SetValue(tool, layer);
            }

            // The layer list in the brush's panel shows it picked too.
            Terrain terrain = SelectedTerrain();
            object list = tool.GetType().GetField("m_LayerList", any)?.GetValue(tool);
            PropertyInfo index = list?.GetType().GetProperty("index");
            if (index != null && terrain != null)
            {
                index.SetValue(list, Array.IndexOf(terrain.terrainData.terrainLayers, layer));
            }

            took |= Equals(tool.GetType().GetField("m_SelectedTerrainLayer", any)?.GetValue(tool), layer);
        }

        return took;
    }

    /// <summary>The tool object Unity has on now (null when it can't be read).</summary>
    internal static object ActiveTool()
    {
        Type manager = typeof(EditorTool).Assembly.GetType("UnityEditor.EditorTools.EditorToolManager");
        return manager?.GetProperty("activeTool", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
    }
}
