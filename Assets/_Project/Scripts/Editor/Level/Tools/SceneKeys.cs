using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Keys for the World tools (the placer, the Scatter and Biome brushes) while one of them is working. The Scene view is
/// drawn in a UI Toolkit panel: its IMGUI (duringSceneGui) gets keys only while its drawing surface has the keyboard
/// focus, and Esc and Tab go to UI Toolkit's navigation first. So a tool listens here instead: a KeyDown listener on the
/// window panels' top elements (the Scene views', and the World Tools window's, which keeps the focus right after a tile
/// is clicked), trickling down, gets every key first and stops the ones a tool used.
/// <para>Only while a Scene view or the World Tools window is the focused window (not while typing in its search), never
/// while the right mouse flies the camera (WASD/QE), and never with Ctrl or Alt (the Editor's).</para>
/// </summary>
public static class SceneKeys
{
    /// <summary>A key for a tool: true when it used it.</summary>
    public delegate bool Handler(KeyCode key, bool shift);

    private static readonly List<Handler> handlers = new List<Handler>();
    private static readonly HashSet<VisualElement> hooked = new HashSet<VisualElement>();
    private static bool windowsChanged = true;

    /// <summary>The tool's keys go to <paramref name="handler"/> until <see cref="Release"/> (the newest first).</summary>
    public static void Listen(Handler handler)
    {
        if (!handlers.Contains(handler))
        {
            handlers.Add(handler);
        }

        Hook();
    }

    public static void Release(Handler handler)
    {
        handlers.Remove(handler);
        if (handlers.Count == 0)
        {
            Unhook();
        }
    }

    /// <summary>A World Tools window opened: listen on it too (from its OnEnable).</summary>
    public static void WindowOpened() => windowsChanged = true;

    /// <summary>Listens on every Scene view and World Tools window open now. A tool calls it as it draws, for a window
    /// opened while it works, or a Scene view maximized or docked elsewhere (which moves it into a new panel): cheap then,
    /// it only checks each Scene view's panel; the World Tools windows are looked for again only when one opened.</summary>
    public static void Hook()
    {
        if (handlers.Count == 0)
        {
            return;
        }

        foreach (SceneView view in SceneView.sceneViews)
        {
            Add(view);
        }

        if (windowsChanged)
        {
            windowsChanged = false;
            hooked.RemoveWhere(top => top == null || top.panel == null); // closed windows
            foreach (WorldToolsWindow window in Resources.FindObjectsOfTypeAll<WorldToolsWindow>())
            {
                Add(window);
            }
        }
    }

    private static void Add(EditorWindow window)
    {
        VisualElement top = window != null ? window.rootVisualElement.panel?.visualTree : null;
        if (top != null && hooked.Add(top))
        {
            top.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
        }
    }

    private static void Unhook()
    {
        foreach (VisualElement top in hooked)
        {
            top?.UnregisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
        }

        hooked.Clear();
        windowsChanged = true;
    }

    /// <summary>Hands a key to the listening tools (newest first); true when one used it.</summary>
    public static bool Dispatch(KeyCode key, bool shift, bool control, bool alt)
    {
        if (control || alt || Tools.viewTool == ViewTool.FPS)
        {
            return false;
        }

        for (int i = handlers.Count - 1; i >= 0; i--)
        {
            if (handlers[i](key, shift))
            {
                SceneView.RepaintAll();
                return true;
            }
        }

        return false;
    }

    private static void OnKeyDown(KeyDownEvent k)
    {
        // Not while typing: in the World Tools search, or in a number field of a panel in the Scene view (the World
        // tool panel's sliders), where Esc cancels the edit and Tab goes to the next field.
        EditorWindow focused = EditorWindow.focusedWindow;
        bool ours = (focused is SceneView || focused is WorldToolsWindow) && !EditorGUIUtility.editingTextField && !IsTextInput(k.target as VisualElement);
        if (ours && Dispatch(k.keyCode, k.shiftKey, k.ctrlKey || k.commandKey, k.altKey))
        {
            k.StopImmediatePropagation();
        }
    }

    /// <summary>A UI Toolkit text or number field (or something inside one) has the keys.</summary>
    internal static bool IsTextInput(VisualElement element)
    {
        for (VisualElement e = element; e != null; e = e.parent)
        {
            if (e.ClassListContains("unity-base-text-field__input") || e.ClassListContains("unity-text-input") || e is TextField)
            {
                return true;
            }
        }

        return false;
    }
}
