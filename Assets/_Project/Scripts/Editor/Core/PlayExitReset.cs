using System;
using System.Reflection;
using UnityEditor;

/// <summary>
/// Clears the loading and scene-change flags when Play is left. They are reset when Play starts (their own SubsystemRegistration
/// hooks), but a Play session stopped in the middle of a load (an agent's probe, a stop pressed during a scene change) left them set
/// for the edit-mode tests run next: SaveTests failed with "The game is already loading." until the Editor reloaded (2026-11-28).
/// </summary>
[InitializeOnLoad]
internal static class PlayExitReset
{
    static PlayExitReset()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Reset(typeof(SaveGameService));
                Reset(typeof(SceneTransition));
                // A cheat switched on in Play (the F1 menu, an agent's probe: No requirements) held on into the edit-mode tests run next
                // (BaseProgressionTests, CampaignBudgetTests failed, 2026-11-30).
                Reset(typeof(Cheats));
            }
        };
    }

    // The same reset a new Play session runs.
    private static void Reset(Type type)
    {
        MethodInfo reset = type.GetMethod("ResetForNewPlaySession", BindingFlags.NonPublic | BindingFlags.Static);
        reset?.Invoke(null, null);
    }
}
