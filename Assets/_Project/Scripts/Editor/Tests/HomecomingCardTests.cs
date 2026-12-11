using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The "While you were away" card's time (coop-v1, Docs/GameplaySystemsAnalysis_2026-12-10.md): it runs only while the card can be
/// seen, so a window opened over it or a pause never uses its hold up unseen (going straight to the chests lost the card), and another
/// scene ends it rather than showing old news later. The game's own window manager and pause decide what covers it.
/// </summary>
public sealed class HomecomingCardTests
{
    private const float Frame = 0.02f;
    private const int Lines = 3;
    // Longer than any card's hold.
    private const float LongWhile = 60f;

    private readonly List<Object> made = new List<Object>();
    private readonly object pauser = new object();
    private UIStateManager manager;
    private UIWindow window;
    private Scene here;

    private static void Invoke(object target, string method)
    {
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }

    // Unsaved and hidden: nothing is put into the scene that is open.
    private GameObject Make(string name, System.Type component)
    {
        GameObject thing = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave, component);
        made.Add(thing);
        return thing;
    }

    [SetUp]
    public void SetUp()
    {
        here = SceneManager.GetActiveScene();
        manager = Make("UI State (test)", typeof(UIStateManager)).GetComponent<UIStateManager>();
        Invoke(manager, "Awake");
        window = Make("Stash Window (test)", typeof(UIWindow)).GetComponent<UIWindow>();
        Assert.AreSame(manager, UIStateManager.Current, "the test's window manager is the one the card asks");
        Assert.IsFalse(HomecomingCard.Covered, "nothing covers the screen as the test starts (a pause or a load left over from Play mode?)");
    }

    [TearDown]
    public void TearDown()
    {
        GamePause.Release(pauser);
        if (manager != null)
        {
            manager.SetWindowOpen(window, false);
            Invoke(manager, "OnDestroy");
        }

        foreach (Object thing in made)
        {
            if (thing != null)
            {
                Object.DestroyImmediate(thing);
            }
        }

        made.Clear();
    }

    private HomecomingCard Card(Scene scene)
    {
        var card = Make("Homecoming Card (test)", typeof(HomecomingCard)).GetComponent<HomecomingCard>();
        card.Begin(Lines, scene);
        return card;
    }

    // Frames for this long, as the card's Update runs them, covered as the game says now; returns the seconds it was fully up.
    private static float Run(HomecomingCard card, float seconds, Scene scene)
    {
        float up = 0f;
        for (float t = 0f; t < seconds; t += Frame)
        {
            card.Step(Frame, HomecomingCard.Covered, scene);
            up += card.Alpha >= 0.999f ? Frame : 0f;
        }

        return up;
    }

    private static float RunToEnd(HomecomingCard card, Scene scene)
    {
        float up = Run(card, LongWhile, scene);
        Assert.IsTrue(card.IsOver, "the card ends by itself once seen");
        return up;
    }

    // Covered for a long while: hidden all along, its time standing still. Returns the frames checked.
    private static int RunCovered(HomecomingCard card, Scene scene)
    {
        int frames = 0;
        for (float t = 0f; t < LongWhile; t += Frame)
        {
            card.Step(Frame, HomecomingCard.Covered, scene);
            Assert.AreEqual(0f, card.Alpha, "hidden while covered");
            Assert.IsFalse(card.IsOver, "its time stands still while covered");
            frames++;
        }

        return frames;
    }

    [Test]
    public void AWindowOpenedOverTheCard_LeavesItsWholeHoldForWhenItCloses()
    {
        float uncovered = RunToEnd(Card(here), here);
        Assert.Greater(uncovered, 1f, "a card nothing covers is up to be read");

        HomecomingCard card = Card(here);
        float up = Run(card, 3f, here);
        Assert.AreEqual(1f, card.Alpha, "up and being read when the window opens");
        manager.SetWindowOpen(window, true);
        Assert.IsTrue(HomecomingCard.Covered, "an open window covers the card");
        int checkedFrames = RunCovered(card, here);
        manager.SetWindowOpen(window, false);
        Assert.IsFalse(HomecomingCard.Covered, "the window closed");
        up += RunToEnd(card, here);

        Assert.Greater(checkedFrames, 0);
        // As long on screen as a card nothing covered, less the moment it fades back in.
        Assert.That(up, Is.EqualTo(uncovered).Within(0.5f), "the window took none of the card's hold");
    }

    [Test]
    public void APause_HidesTheCard_AndItComesBackWithItsTime()
    {
        HomecomingCard card = Card(here);
        Run(card, 3f, here);
        Assert.AreEqual(1f, card.Alpha, "up before the pause");
        GamePause.Request(pauser);
        Assert.IsTrue(HomecomingCard.Covered, "the pause covers the card");
        int checkedFrames = RunCovered(card, here);
        GamePause.Release(pauser);
        Run(card, 0.5f, here);

        Assert.Greater(checkedFrames, 0);
        Assert.AreEqual(1f, card.Alpha, "back up after the pause, its hold not spent");
    }

    [Test]
    public void AnotherScene_EndsTheCard_SoItsNewsIsNeverShownLate()
    {
        // A scene that isn't the open one (the card compares them, nothing is loaded).
        Scene elsewhere = default;
        Assert.IsTrue(here != elsewhere, "the open scene is a scene");
        HomecomingCard card = Card(here);
        // Not yet seen (under a window from the start), then the player leaves: a raid's scene, the menu, another journey.
        manager.SetWindowOpen(window, true);
        Run(card, 3f, here);
        manager.SetWindowOpen(window, false);
        Assert.IsFalse(card.IsOver, "unseen, its time is all there");
        card.Step(Frame, HomecomingCard.Covered, elsewhere);
        Assert.IsTrue(card.IsOver, "another scene ends it");

        int checkedFrames = 0;
        for (float t = 0f; t < LongWhile; t += Frame)
        {
            card.Step(Frame, HomecomingCard.Covered, here);
            Assert.AreEqual(0f, card.Alpha, "an ended card stays gone, home again or not");
            checkedFrames++;
        }

        // The next homecoming fills it again and it shows.
        card.Begin(Lines, elsewhere);
        Run(card, 3f, elsewhere);
        Assert.Greater(checkedFrames, 0);
        Assert.AreEqual(1f, card.Alpha, "the next homecoming's card shows");
    }
}
