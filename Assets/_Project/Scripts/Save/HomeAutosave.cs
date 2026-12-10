using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Saves the game on its own at home, and when the game's window is closed (review 2026-12-10, coop-1 and coop-v2; GDD §20.6
/// "Autosave in Safe Haven after major actions"). Home is most of the play and nothing saved it between raids: a crash, a GPU freeze or a
/// power cut lost every building, craft and planting since the last raid, and closing the window there quit without a save.
/// <list type="bullet">
/// <item>In one's own Haven: at dawn, soon after a building is placed, moved or finished, and every twelve minutes spent there
/// (<see cref="HomeAutosaveRule"/>). Never on a raid, in a friend's Haven or as a co-op guest (the host keeps the Haven and saves it; a
/// guest's own journey is saved on the way home and on the way out), in a conversation or a cinematic, behind a loading screen, with a
/// window open, while a building is being placed, or in a fight: a save due then waits until it can be made. It writes the journey's own
/// save as F5 does, with no picture (its frame hides the HUD) and one quiet "Saved." line in the feed.</item>
/// <item>The window closed (its X, Alt+F4, Steam's quit) where the pause menu would offer Save and Quit (SaveGameService.CanSaveOnTheWayOut,
/// a friend's Haven included: the guest's own character goes into their own journey, as SaveGameService.TrySave does there): saved first,
/// in a build only (stopping Play in the Editor must never write a save), through SaveGameService.SaveOnTheWayOut as the menu's Save and
/// Quit is, so in one's own Haven what its people carry goes into the stores first and is in the save. A quit is never held up: a save
/// that fails or throws is logged and the game goes. A raid's own quit is RaidDirector.LeaveRaidOnQuit (the raid ends as a fall): both are registered for every scene, and
/// never both act, as this one acts only where the player's save is allowed, which is never on a raid (Place.OnRaid holds until the raid's
/// scene is gone). A way out chosen in the pause menu, saved or not, is <see cref="QuitDecided"/>: "without saving" stays without.</item>
/// </list>
/// Every save goes through SaveGameService, so into its Storage (a benchmark's or a test's own folder), and only where it autosaves
/// (SaveGameService.ShouldAutosave: in the Editor only with a journey loaded, as the raid's saves). Measured and test runs
/// (<see cref="MeasuredRun"/>) never save on their own here.
/// <para>Where it belongs: made by GameSystems, on its object that outlives scenes.</para>
/// </summary>
public sealed class HomeAutosave : MonoBehaviour, IGameSystem
{
    private readonly HomeAutosaveRule rule = new HomeAutosaveRule();
    private int writesSeen;

    // The pause menu chose the way out (saved, or "without saving"): the window's quit that follows leaves the save alone.
    private static bool quitDecided;
    // Read once a run: the command line doesn't change, and FrameBenchmark's check copies it each time it is asked.
    private static bool? measuredRun;

    /// <summary>The running one, or null before GameSystems has made it.</summary>
    public static HomeAutosave Current { get; private set; }

    /// <summary>When the next save at home is due, for tests and probes.</summary>
    public HomeAutosaveRule Rule => rule;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Current = null;
        quitDecided = false;
        measuredRun = null;
        Application.wantsToQuit -= SaveOnQuit;
        Application.wantsToQuit += SaveOnQuit;
    }

    public void Initialise()
    {
        Current = this;
        writesSeen = SaveGameService.Writes;
        Construction.Finished -= OnFinished;
        Construction.Finished += OnFinished;
    }

    public void OnSceneEntered(Scene scene)
    {
    }

    private void OnDestroy()
    {
        Construction.Finished -= OnFinished;
        if (Current == this)
        {
            Current = null;
        }
    }

    /// <summary>A building was placed or moved at home (BuildPlacer): saved soon, once placing is over.</summary>
    public static void AfterBuilding()
    {
        if (Current != null && Place.InOwnHaven)
        {
            Current.rule.Ask();
        }
    }

    // Built, upgraded or mended, by the player or the Haven's builders: in one's own Haven only (AfterBuilding), not a friend's.
    private void OnFinished(Construction construction) => AfterBuilding();

    /// <summary>Another game begins (GameSession.Reset): a save asked for by the last one doesn't write this one.</summary>
    public static void ForgetGame()
    {
        if (Current != null)
        {
            Current.rule.Forget();
            Current.writesSeen = SaveGameService.Writes;
        }
    }

    /// <summary>The pause menu has chosen the way out to the desktop, saved first or not: the window's quit doesn't save on its own.</summary>
    public static void QuitDecided() => quitDecided = true;

    /// <summary>A run that measures or tests the game (FrameBenchmark, StationLagProbe, CoopSmokeTest): a save in the middle would be in
    /// its numbers.</summary>
    public static bool MeasuredRun => measuredRun ??= FrameBenchmark.IsRunning || StationLagProbe.IsRunning || CoopSmokeTest.IsRunning;

    /// <summary>
    /// Why the game can't save on its own at home now, in words for the log, or null when it can: the player's own save rule
    /// (SaveGameService.CheckPlayerSave: loading, a raid, the prologue's fights, talk, cinematics), and one's own Haven, not as a co-op guest,
    /// no window open, no building being placed, no fight.
    /// </summary>
    public static string Refusal()
    {
        if (!SaveGameService.ShouldAutosave || MeasuredRun)
        {
            return "Saves aren't made on their own here.";
        }

        if (!Place.InOwnHaven)
        {
            return "Not at home.";
        }

        CoopSession coop = CoopSession.Current;
        if (coop != null && coop.IsActive && !coop.IsHost)
        {
            return "A guest's game: the host keeps the Haven.";
        }

        string problem = SaveGameService.CheckPlayerSave();
        if (problem != null)
        {
            return problem;
        }

        if (BuildPlacer.IsBusy)
        {
            return "A building is being placed.";
        }

        if (GamePause.IsPaused || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen)
            || (LootWindow.Current != null && LootWindow.Current.Shown != null))
        {
            return "A window is open.";
        }

        if (HudRules.InAFight || GameStateManager.InCombat || GuardPosts.InBreach)
        {
            return "A fight is on.";
        }

        return Player.Current.Health != null && !Player.Current.Health.IsAlive ? "The player is down." : null;
    }

    private void Update()
    {
        bool home = Place.InOwnHaven;
        if (home)
        {
            rule.SeeDay(GameSession.Home, GameSession.Home.DaysPassed);
        }

        // Any save of the journey since the last frame (F5, the menu, coming home) has what was asked for in it, and starts the count again.
        if (SaveGameService.Writes != writesSeen)
        {
            writesSeen = SaveGameService.Writes;
            rule.Saved();
        }

        // Time in the pause menu (single-player: the world stands still) isn't time at home.
        rule.Tick(Time.unscaledDeltaTime, home && !GamePause.IsTimeFrozen);
        if (rule.Due && Refusal() == null)
        {
            SaveNow();
        }
    }

    // Mid-play: TrySave, never SaveOnTheWayOut, whose settle would have the Haven's people drop their loads into the chests from wherever
    // they stand. What they carry at this save is not in it (the save model holds no resident's load): a crash before the next save loses
    // those loads (before this autosave, a crash lost everything since the last raid).
    private void SaveNow()
    {
        try
        {
            if (SaveGameService.TrySave(false, out string problem))
            {
                writesSeen = SaveGameService.Writes;
                rule.Saved();
                GameMessages.Post("Saved.");
                return;
            }

            Debug.LogWarning("Couldn't save at home: " + problem);
        }
        catch (Exception exception)
        {
            // A saveable that throws must not throw here every frame after.
            Debug.LogException(exception);
        }

        rule.Failed();
    }

    // The window closed: saved first where the pause menu would offer Save and Quit, then the game goes, whatever the save did. As the
    // menu's does, through SaveOnTheWayOut: at home the Haven's people put their loads in the stores first, as the Haven closes after it.
    private static bool SaveOnQuit()
    {
        try
        {
            if (!Application.isEditor && !quitDecided && !MeasuredRun && SaveGameService.CanSaveOnTheWayOut
                && !SaveGameService.SaveOnTheWayOut(false, out string problem))
            {
                Debug.LogWarning("Couldn't save on quitting: " + problem);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        return true;
    }
}
