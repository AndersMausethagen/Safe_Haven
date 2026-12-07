using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// The HUD review of 2026-11-18 (the user: "right now its cluttered"): what the screen shows when nothing is happening (HudRules). The
/// rest of it is seen in Play, where the HUD lives: these are the rules that can be checked outside it.
/// </summary>
public sealed class HudTests
{
    [Test]
    public void TheHud_IsContextualUnlessChosenOtherwise()
    {
        Assert.AreEqual(HudRules.Density.Contextual, (HudRules.Density)Mathf.RoundToInt(GameOptions.Hud.Default),
            "a new player gets the HUD that shows what matters");
    }

    [Test]
    public void TheDaysTimeline_ShowsBeforeNightfallAndDawn_AndNotAtMidday()
    {
        const float sunrise = 6f, sunset = 20f;
        Assert.IsFalse(EnvironmentHudView.TimeMatters(12f, sunrise, sunset), "midday: nothing to plan by");
        Assert.IsTrue(EnvironmentHudView.TimeMatters(19f, sunrise, sunset), "an hour before nightfall");
        Assert.IsFalse(EnvironmentHudView.TimeMatters(20.5f, sunrise, sunset), "night has fallen: the clock says so");
        Assert.IsTrue(EnvironmentHudView.TimeMatters(5f, sunrise, sunset), "an hour before dawn");
        Assert.IsFalse(EnvironmentHudView.TimeMatters(2f, sunrise, sunset), "the dead of night");
    }

    [Test]
    public void TheSameMessage_WhileItIsUp_IsOneLineCounted()
    {
        var root = new GameObject("Feed");
        try
        {
            var template = new GameObject("Line", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            template.transform.SetParent(root.transform, false);
            template.gameObject.SetActive(false);
            var feed = root.AddComponent<MessageFeedView>();
            typeof(MessageFeedView).GetField("lineTemplate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(feed, template);

            feed.Show("A wolf howls!", MessageKind.Warning);
            feed.Show("A wolf howls!", MessageKind.Warning);
            feed.Show("Something else.", MessageKind.Info);

            var shown = new System.Collections.Generic.List<string>();
            foreach (TMP_Text line in root.GetComponentsInChildren<TMP_Text>(false))
            {
                shown.Add(line.text);
            }

            CollectionAssert.AreEquivalent(new[] { "A wolf howls!  ×2", "Something else." }, shown);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void MoreOfTheSamePickup_AddsToItsLine_WithItsPicture()
    {
        var root = new GameObject("Feed");
        var wood = new object();
        Texture2D texture = new Texture2D(4, 4);
        try
        {
            var template = new GameObject("Line", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            template.transform.SetParent(root.transform, false);
            template.gameObject.SetActive(false);
            var feed = root.AddComponent<MessageFeedView>();
            typeof(MessageFeedView).GetField("lineTemplate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(feed, template);
            Sprite picture = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);

            feed.ShowPickup(wood, "Oak Wood", 2, picture);
            feed.ShowPickup(new object(), "Flint", 1, null);
            feed.ShowPickup(wood, "Oak Wood", 3, picture);

            var shown = new System.Collections.Generic.List<string>();
            TMP_Text woodLine = null;
            foreach (TMP_Text line in root.GetComponentsInChildren<TMP_Text>(false))
            {
                shown.Add(line.text);
                woodLine = line.text.Contains("Oak") ? line : woodLine;
            }

            CollectionAssert.AreEquivalent(new[] { "+5 Oak Wood", "+1 Flint" }, shown, "one line for the wood, its count summed");
            Assert.AreEqual(woodLine.transform.parent.childCount - 1, woodLine.transform.GetSiblingIndex(), "the newest pickup at the bottom");
            UnityEngine.UI.Image icon = woodLine.GetComponentInChildren<UnityEngine.UI.Image>(true);
            Assert.IsNotNull(icon, "the wood line has its picture");
            Assert.AreSame(picture, icon.sprite);
            Assert.Greater(woodLine.margin.x, 0f, "the words leave the picture room");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void AFight_HoldsAMomentAfterTheLastEngagement()
    {
        float until = float.NegativeInfinity;
        until = HudRules.Holds(true, 10f, until, 2.5f);
        Assert.AreEqual(12.5f, until, 1e-4f, "engaged: held 2.5 s on");
        until = HudRules.Holds(false, 11f, until, 2.5f);
        Assert.AreEqual(12.5f, until, 1e-4f, "a wolf circling off for a second: still a fight");
        Assert.IsTrue(11.9f < until && !(13f < until), "over once the hold runs out");
        until = HudRules.Holds(true, 12f, until, 2.5f);
        Assert.AreEqual(14.5f, until, 1e-4f, "engaged again: pushed on, never back");
    }

    [Test]
    public void HealthReadsInWholePoints_NeverPastItsMaximum()
    {
        Assert.AreEqual("187 / 187", PlayerVitalsView.Whole(187.6f, 187.4f), "rounded up past the maximum shown: 188 / 187");
        Assert.AreEqual("1 / 100", PlayerVitalsView.Whole(0.2f, 100f), "a sliver left reads 1, not 0");
        Assert.AreEqual("50 / 100", PlayerVitalsView.Whole(50f, 100f));
    }

    [Test]
    public void KeysReadInTheGamesWords_WhateverTheKeyboardsLanguage()
    {
        Assert.AreEqual("Space", GameInput.Readable("Mellomrom", "<Keyboard>/space"), "a named key keeps its English name");
        Assert.AreEqual("Shift", GameInput.Readable("Skift", "<Keyboard>/leftShift"));
        Assert.AreEqual("¨", GameInput.Readable("Tødler", "<Keyboard>/rightBracket"), "a dead key shows its mark");
        Assert.AreEqual("Å", GameInput.Readable("Å", "<Keyboard>/leftBracket"), "a letter shows what is printed on it");
        Assert.AreEqual("E", GameInput.Readable("E", "<Keyboard>/e"));
    }

    [Test]
    public void TheHoldBar_ShowsTheHoldThePushAndWhereItIsSecure()
    {
        string calm = HavenLands.HoldBar(40f, 70f, 0f, -1);
        StringAssert.Contains("40 of 70 to be secure", calm);
        StringAssert.DoesNotContain(UIStyle.Current.DangerHex, calm, "no push: nothing in red");

        string pushed = HavenLands.HoldBar(40f, 70f, 30f, 2);
        StringAssert.Contains("30 in 2 turns", pushed);
        int red = System.Text.RegularExpressions.Regex.Matches(pushed, System.Text.RegularExpressions.Regex.Escape(UIStyle.Current.DangerHex)).Count;
        Assert.Greater(red, 1, "the part the push would take is drawn in red");
    }

    [Test]
    public void TheMessageHistory_KeepsTheLastSixty_OnePickupALine()
    {
        typeof(MessageHistory).GetMethod("ResetForNewPlaySession", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
        var wood = new object();
        MessageHistory.Note("+2 Oak Wood", MessageKind.Gain, null, wood);
        MessageHistory.Note("+5 Oak Wood", MessageKind.Gain, null, wood);
        Assert.AreEqual(1, MessageHistory.Entries.Count, "a pickup adding to its line is one entry");
        Assert.AreEqual("+5 Oak Wood", MessageHistory.Entries[0].Text, "brought up to date");
        MessageHistory.Note("A wolf howls", MessageKind.Info);
        MessageHistory.Note("+7 Oak Wood", MessageKind.Gain, null, wood);
        Assert.AreEqual(2, MessageHistory.Entries.Count, "a message between doesn't make the growing pickup a second entry");
        Assert.AreEqual("+7 Oak Wood", MessageHistory.Entries[0].Text);
        int id = MessageHistory.Entries[1].Id;
        for (int i = 0; i < MessageHistory.Most + 5; i++)
        {
            MessageHistory.Note("Line " + i, MessageKind.Info);
        }

        Assert.AreEqual(MessageHistory.Most, MessageHistory.Entries.Count, "the oldest give way");
        Assert.AreNotEqual(id, MessageHistory.Entries[0].Id, "ids aren't positions: the first now is a later message");
        Assert.AreEqual(MessageHistory.Entries[0].Id + MessageHistory.Most - 1, MessageHistory.Entries[MessageHistory.Most - 1].Id);
        Assert.AreEqual("Line " + (MessageHistory.Most + 4), MessageHistory.Entries[MessageHistory.Entries.Count - 1].Text);
        Assert.AreEqual("just now", MessageHistory.Ago(10f));
        Assert.AreEqual("3 min ago", MessageHistory.Ago(180f));
        Assert.AreEqual("2 h ago", MessageHistory.Ago(7200f));
    }

    [Test]
    public void TheRaidRoute_KeepsStepsNotEveryFrame_AndEndsWhereTheRaidDid()
    {
        RaidRoute.Begin(null, new Rect(-100f, -100f, 200f, 200f));
        Assert.IsFalse(RaidRoute.HasRoute, "nothing to show while the raid runs");
        RaidRoute.Note(Vector3.zero);
        RaidRoute.Note(new Vector3(1f, 0f, 1f));
        Assert.AreEqual(1, RaidRoute.Path.Count, "a step of a metre or so isn't kept");
        for (int i = 1; i <= 2000; i++)
        {
            RaidRoute.Note(new Vector3(0f, 0f, i * 10f));
        }

        Assert.LessOrEqual(RaidRoute.Path.Count, 601, "a long raid is thinned, not cut off");
        Assert.AreEqual(Vector2.zero, RaidRoute.Path[0], "the start is kept when it thins");
        RaidRoute.End(new Vector3(5f, 0f, 20005f), true, null);
        Assert.IsTrue(RaidRoute.HasRoute);
        Assert.AreEqual(RaidRoute.MarkKind.Extracted, RaidRoute.Marks[RaidRoute.Marks.Count - 1].Kind);
        Assert.AreEqual(new Vector2(5f, 20005f), RaidRoute.Path[RaidRoute.Path.Count - 1], "it ends where the raid did");
        int kept = RaidRoute.Path.Count;
        RaidRoute.Note(new Vector3(500f, 0f, 500f));
        Assert.AreEqual(kept, RaidRoute.Path.Count, "nothing is added once it has ended");
    }

    [Test]
    public void TheKitDock_GivesUpHalfASheet_AndBringsItAllBack()
    {
        var sheet = new GameObject("Sheet", typeof(RectTransform));
        try
        {
            var panel = (RectTransform)sheet.transform;
            panel.sizeDelta = new Vector2(1120f, 800f);
            panel.anchoredPosition = new Vector2(0f, 20f);
            panel.localScale = Vector3.one * 0.9f;
            GameObject stats = new GameObject("Attributes", typeof(RectTransform));
            stats.transform.SetParent(panel, false);
            var effects = (RectTransform)new GameObject("Active Effects", typeof(RectTransform)).transform;
            effects.SetParent(panel, false);
            effects.sizeDelta = new Vector2(1072f, 150f);
            effects.anchoredPosition = new Vector2(24f, -614f);
            var dock = new KitDock(panel, true);
            string[] hide = { "Attributes" };
            var reshape = new[] { ("Active Effects", new Vector2(552f, 150f), new Vector2(24f, -614f)) };

            dock.Place(true, hide, reshape);
            Assert.IsTrue(dock.Docked);
            Assert.IsFalse(stats.activeSelf, "the stats half is put away");
            Assert.AreEqual(KitDock.CharacterWide, panel.sizeDelta.x, "narrowed to its gear half");
            Assert.AreEqual(552f, effects.sizeDelta.x, "the full-width row narrowed with it");
            Assert.Less(panel.anchoredPosition.x, 0f, "the sheet on the left of the pair");
            Assert.LessOrEqual(panel.localScale.x, 0.9f + 0.0001f, "never larger than its own fit");

            dock.Place(false, hide, reshape);
            Assert.IsFalse(dock.Docked);
            Assert.IsTrue(stats.activeSelf);
            Assert.AreEqual(new Vector2(1120f, 800f), panel.sizeDelta);
            Assert.AreEqual(new Vector2(1072f, 150f), effects.sizeDelta);
            Assert.AreEqual(new Vector2(0f, 20f), panel.anchoredPosition);
            Assert.AreEqual(0.9f, panel.localScale.x, 0.0001f, "back to its own fit, not to 1");
        }
        finally
        {
            Object.DestroyImmediate(sheet);
        }
    }
}
