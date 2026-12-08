using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The World tools' own keys, each changeable (World Tools › Keys; kept in EditorPrefs): the placer's next look, raise and
/// sink, reset and re-roll, and every brush's size. The review's B3: they were hard-coded. They still arrive through
/// SceneKeys (the Scene view's UI Toolkit panel takes keys before Unity's shortcut contexts would see them), so they are
/// listed here rather than in Edit › Shortcuts; a key two of them share, or that the Scene view's own tools use, is shown
/// as a clash. Esc, Enter and Backspace stay fixed (stop, finish, take back a point).
/// </summary>
public static class WorldKeys
{
    public enum Action
    {
        NextLook,
        Raise,
        Lower,
        ResetChanges,
        Reroll,
        BrushLarger,
        BrushSmaller,
    }

    private static readonly Dictionary<Action, (KeyCode Key, string Does)> Defaults = new Dictionary<Action, (KeyCode, string)>
    {
        { Action.NextLook, (KeyCode.Tab, "next look (Shift: previous)") },
        { Action.Raise, (KeyCode.PageUp, "raise 0.1 m (Shift: 0.5 m)") },
        { Action.Lower, (KeyCode.PageDown, "sink 0.1 m (Shift: 0.5 m)") },
        { Action.ResetChanges, (KeyCode.Home, "undo your size, turn and height changes") },
        { Action.Reroll, (KeyCode.B, "new random turn and size") },
        { Action.BrushLarger, (KeyCode.RightBracket, "brush larger") },
        { Action.BrushSmaller, (KeyCode.LeftBracket, "brush smaller") },
    };

    // The Scene view's own single keys (move, rotate, scale, rect, transform, view tool, frame, snap...): taking one hides it.
    private static readonly HashSet<KeyCode> SceneViewKeys = new HashSet<KeyCode>
    {
        KeyCode.Q, KeyCode.W, KeyCode.E, KeyCode.R, KeyCode.T, KeyCode.Y, KeyCode.F, KeyCode.V, KeyCode.Delete,
    };

    private static string PrefKey(Action action) => "SafeHaven.WorldKeys." + action;

    public static KeyCode Get(Action action) => (KeyCode)EditorPrefs.GetInt(PrefKey(action), (int)Defaults[action].Key);

    public static void Set(Action action, KeyCode key)
    {
        if (key == Defaults[action].Key)
        {
            EditorPrefs.DeleteKey(PrefKey(action));
        }
        else
        {
            EditorPrefs.SetInt(PrefKey(action), (int)key);
        }
    }

    public static bool Is(KeyCode pressed, Action action) => pressed != KeyCode.None && pressed == Get(action);

    public static string Does(Action action) => Defaults[action].Does;

    /// <summary>The key's name as the player reads it ("Page Up", "]").</summary>
    public static string Name(KeyCode key) => key switch
    {
        KeyCode.LeftBracket => "[",
        KeyCode.RightBracket => "]",
        KeyCode.PageUp => "Page Up",
        KeyCode.PageDown => "Page Down",
        _ => ObjectNames.NicifyVariableName(key.ToString()),
    };

    public static string Name(Action action) => Name(Get(action));

    /// <summary>The clashes as lines: two actions on one key, or a key the Scene view's own tools use.</summary>
    public static List<string> Clashes()
    {
        var lines = new List<string>();
        foreach (IGrouping<KeyCode, Action> shared in Enum.GetValues(typeof(Action)).Cast<Action>().GroupBy(Get).Where(g => g.Count() > 1))
        {
            lines.Add($"{Name(shared.Key)} is on {string.Join(" and ", shared.Select(a => ObjectNames.NicifyVariableName(a.ToString())))}");
        }

        foreach (Action action in Enum.GetValues(typeof(Action)))
        {
            if (SceneViewKeys.Contains(Get(action)))
            {
                lines.Add($"{Name(action)} ({ObjectNames.NicifyVariableName(action.ToString())}) is also a Scene view tool key");
            }
        }

        return lines;
    }

    private static Action? listening;

    /// <summary>The rebinding list: each action with its key; click a key, then press the new one (Esc keeps the old).</summary>
    public static void DrawRebinding()
    {
        Event e = Event.current;
        if (listening.HasValue && e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
        {
            if (e.keyCode != KeyCode.Escape)
            {
                Set(listening.Value, e.keyCode);
            }

            listening = null;
            e.Use();
        }

        foreach (Action action in Enum.GetValues(typeof(Action)))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool waiting = listening == action;
                if (GUILayout.Button(waiting ? "press a key…" : Name(action), EditorStyles.miniButton, GUILayout.Width(96f)))
                {
                    listening = waiting ? (Action?)null : action;
                }

                EditorGUILayout.LabelField(Does(action), EditorStyles.miniLabel);
                if (Get(action) != Defaults[action].Key && GUILayout.Button(new GUIContent("↺", "Back to " + Name(Defaults[action].Key)), EditorStyles.miniButton, GUILayout.Width(22f)))
                {
                    Set(action, Defaults[action].Key);
                }
            }
        }

        foreach (string clash in Clashes())
        {
            EditorGUILayout.HelpBox(clash, MessageType.Warning);
        }
    }
}
