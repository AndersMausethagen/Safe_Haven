using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What needs the keeper's eye, down the left of the Keeper's view under the stores (Against the Storm's and RimWorld's alerts): a
/// breach or a corruption night coming, the horn holding, a field gone dry, work ready at a station, a plan waiting for its materials,
/// two friends in a small scene, a wish for a home. Most urgent first, a few at most; each an icon and a few words, more on hover, and
/// clicked the view flies there. A plain helper; KeeperHud owns it and refreshes it twice a second.
/// </summary>
public sealed class KeeperAlerts
{
    // One quiet card with the notes as rows in it, thin lines between them (the user, 2026-11-30: separate boxes "scream way too much";
    // wanted "a coherent, background tab with some discreet information"). A small icon, a line of words, a faint chevron.
    private const int MostShown = 5;
    private const float RowHeight = 34f;
    private const float Pad = 8f;
    private const float Top = 84f;
    private const float Width = 300f;
    private const float WordsLeft = 30f;
    private const float ChevronWidth = 14f;
    private const float DismissWidth = 18f;

    private enum Tone
    {
        Danger,
        Warning,
        Plain,
    }

    private sealed class Alert
    {
        public string Icon;
        public string Words;
        public Tone Tone;
        public Vector3 At;
        public string TipTitle;
        public string TipWords;
        public Action Then;
        // Then opens a window: only on a click, never as the bumpers step through (the window would hold the view's input).
        public bool OpensWindow;
    }

    private sealed class Row
    {
        public RectTransform Rect;
        public Image Line;
        public Image Icon;
        public TMP_Text Words;
        public Alert Alert;
        public string Shown = "-";
    }

    private readonly RectTransform root;
    private readonly RectTransform panel;
    private int shownCount = -1;
    private readonly KeeperTip tip;
    private readonly List<Row> rows = new List<Row>();
    private readonly List<Alert> alerts = new List<Alert>();
    private Row pointed;

    public KeeperAlerts(RectTransform canvas, KeeperTip tip)
    {
        this.tip = tip;
        root = CodeUI.Box("Keeper Alerts", canvas, new Vector2(0f, 1f), new Vector2(Width, 10f), new Vector2(20f, -Top));
        root.pivot = new Vector2(0f, 1f);
        panel = HearthKit.Card(root, "Notes", 0f, 0f, Width, Pad * 2f + RowHeight, 0.4f, KeeperHud.Ground);
        panel.gameObject.SetActive(false);
        for (int i = 0; i < MostShown; i++)
        {
            rows.Add(MakeRow(i));
        }
    }

    /// <summary>The column itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    private Row MakeRow(int index)
    {
        UIStyle style = UIStyle.Current;
        var row = new Row();
        float rowWidth = Width - Pad * 2f;
        row.Rect = CodeUI.At("Alert", panel, Pad, Pad + index * RowHeight, rowWidth, RowHeight);
        // Clear: the card behind is its ground; the hover light shows it is a button.
        Image hit = row.Rect.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        hit.raycastTarget = true;
        var button = row.Rect.gameObject.AddComponent<Button>();
        button.targetGraphic = hit;
        HearthKit.Tint(button);
        UIHighlight.On(row.Rect.gameObject);
        button.onClick.AddListener(() =>
        {
            if (row.Alert != null && KeeperView.Current != null)
            {
                KeeperView.Current.LookAt(row.Alert.At);
                row.Alert.Then?.Invoke();
            }
        });
        var hover = row.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () =>
        {
            pointed = row;
            ShowTip(row);
        };
        hover.Exited = () =>
        {
            if (pointed == row)
            {
                pointed = null;
                tip.Hide();
            }
        };

        row.Icon = HearthKit.Icon(row.Rect, "Alert", 4f, (RowHeight - 20f) * 0.5f, 20f);
        float wordsWidth = rowWidth - WordsLeft - ChevronWidth - DismissWidth - 6f;
        // A small x before the chevron: put the note away while it stays as it is (the user, 2026-12-01: "allow us to remove
        // notifications ... which are no longer relevant"). It comes back once its matter has passed and comes up again.
        RectTransform away = CodeUI.At("Dismiss", row.Rect, rowWidth - ChevronWidth - DismissWidth, (RowHeight - DismissWidth) * 0.5f,
            DismissWidth, DismissWidth);
        Image awayHit = away.gameObject.AddComponent<Image>();
        awayHit.color = Color.clear;
        var awayButton = away.gameObject.AddComponent<Button>();
        awayButton.targetGraphic = awayHit;
        HearthKit.Tint(awayButton);
        UIHighlight.On(away.gameObject);
        TMP_Text cross = CodeUI.Label("Cross", away, 0f, 0f, DismissWidth, DismissWidth, 15f, HearthKit.Faded(style.Text, 0.55f),
            TextAlignmentOptions.Center);
        cross.text = "×";
        cross.raycastTarget = false;
        awayButton.onClick.AddListener(() =>
        {
            if (row.Alert != null)
            {
                PutAway(row.Alert);
            }
        });
        row.Words = CodeUI.Label("Words", row.Rect, WordsLeft, 1f, wordsWidth, RowHeight - 2f, 14f, style.Text, TextAlignmentOptions.MidlineLeft);
        row.Words.textWrappingMode = TextWrappingModes.Normal;
        row.Words.enableAutoSizing = true;
        row.Words.fontSizeMin = 11f;
        row.Words.fontSizeMax = 14f;
        row.Words.lineSpacing = -10f;
        row.Words.overflowMode = TextOverflowModes.Overflow;
        TMP_Text chevron = CodeUI.Label("Chevron", row.Rect, rowWidth - ChevronWidth, 0f, ChevronWidth, RowHeight, 14f,
            HearthKit.Faded(style.Accent, 0.6f), TextAlignmentOptions.Center);
        chevron.text = ">";
        chevron.raycastTarget = false;
        // A thin line under it, the last row shown has none.
        row.Line = CodeUI.At("Line", row.Rect, 0f, RowHeight - 1f, rowWidth, 1f).gameObject.AddComponent<Image>();
        row.Line.color = HearthKit.Faded(style.Accent, 0.18f);
        row.Line.raycastTarget = false;
        row.Rect.gameObject.SetActive(false);
        return row;
    }

    /// <summary>Reads what needs attention now and shows the most urgent.</summary>
    public void Refresh()
    {
        raised.Clear();
        Gather();
        ForgetPassed();
        UIStyle style = UIStyle.Current;
        int count = Mathf.Min(alerts.Count, rows.Count);
        if (count != shownCount)
        {
            shownCount = count;
            panel.gameObject.SetActive(count > 0);
            panel.sizeDelta = new Vector2(Width, Pad * 2f + count * RowHeight);
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Line.enabled = i < count - 1;
            }
        }

        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            Alert alert = i < alerts.Count ? alerts[i] : null;
            row.Alert = alert;
            bool used = alert != null;
            if (row.Rect.gameObject.activeSelf != used)
            {
                row.Rect.gameObject.SetActive(used);
            }

            if (!used || row.Shown == alert.Icon + alert.Words + alert.Tone)
            {
                continue;
            }

            row.Shown = alert.Icon + alert.Words + alert.Tone;
            Color tone = alert.Tone == Tone.Danger ? style.Danger : alert.Tone == Tone.Warning ? style.Warning : style.Accent;
            row.Icon.sprite = style.Icon(alert.Icon);
            row.Icon.enabled = row.Icon.sprite != null;
            row.Icon.color = alert.Tone == Tone.Plain ? HearthKit.IconColour(alert.Icon) : Color.Lerp(tone, style.Accent, 0.25f);
            row.Words.text = alert.Words;
            // The icon carries the tone; the words stay quiet, a danger only warmed toward red.
            row.Words.color = alert.Tone == Tone.Danger ? Color.Lerp(tone, style.Text, 0.4f) : style.Text;
        }

        if (pointed != null && pointed.Alert != null)
        {
            ShowTip(pointed);
        }
    }

    private int stepped = -1;

    /// <summary>A controller's bumpers: the view flies to the next (or previous) alert, whose words show beside it.</summary>
    public void Step(int direction)
    {
        if (alerts.Count == 0 || direction == 0)
        {
            return;
        }

        stepped = stepped < 0 ? (direction > 0 ? 0 : alerts.Count - 1) : (stepped + direction + alerts.Count) % alerts.Count;
        Row row = rows[Mathf.Min(stepped, rows.Count - 1)];
        if (row.Alert != null && KeeperView.Current != null)
        {
            KeeperView.Current.LookAt(row.Alert.At);
            if (!row.Alert.OpensWindow)
            {
                row.Alert.Then?.Invoke();
            }

            ShowTip(row);
        }
    }

    private void ShowTip(Row row)
    {
        if (row.Alert != null)
        {
            tip.Show(row.Alert.TipTitle ?? row.Alert.Words, row.Alert.TipWords, row.Rect, beside: 1);
        }
    }

    // Most urgent first: the Haven threatened, the horn, then the work and the people.
    private void Gather()
    {
        alerts.Clear();
        Vector3 portal = HomePortal.Current != null ? HomePortal.Current.transform.position : Vector3.zero;
        WardBreachDirector breach = WardBreachDirector.Current;
        if (breach != null && (breach.IsActive || breach.IsPending))
        {
            Vector3 from = breach.Lanes.Count > 0 ? breach.Lanes[0].Start : portal;
            Add("Skull", breach.IsActive ? "The ward is breached" : "A breach is coming", breach.IsActive ? Tone.Danger : Tone.Warning, from,
                breach.IsActive ? "A ward breach" : "A breach is coming", breach.Hint);
        }

        CorruptionNights nights = CorruptionNights.Current;
        if (nights != null && nights.IsActive)
        {
            Vector3 side = portal + CorruptionNights.DirectionOf(nights.Bearing) * 25f;
            Add("Skull", $"Corruption from the {BreachLanes.Compass(portal, side)}", Tone.Danger, side, "A corruption night",
                "Its band comes from that side. The guards stand toward it; the Watch Post's archer shoots.");
        }
        else if (CorruptionNights.IsForetold)
        {
            // The night as a moment to get ready for (Step 6, light): how many posts face its side, and whether the torches will burn.
            Vector3 toward = CorruptionNights.DirectionOf(CorruptionNights.ForetoldBearing);
            Vector3 side = portal + toward * 25f;
            int facing = PostsToward(portal, toward);
            int postCap = GuardPosts.Cap(DefenceSettings.Current);
            bool noCharcoal = TorchFuel.NightsLeft(out int tonight, out _) == 0 && tonight > 0;
            Add("Skull", $"Tonight, from the {BreachLanes.Compass(portal, side)} · {facing} post{(facing == 1 ? "" : "s")} that side", Tone.Warning, side,
                "A corruption night is coming",
                $"At nightfall it comes from that side. {facing} of your posts face it{(postCap > 0 ? $" ({postCap} can be set)" : "")}: set posts toward it, " +
                "and sound the horn when it is close." + (noCharcoal ? " The torches have nothing to burn tonight: dark ground lets it closer." : ""));
        }

        if (HavenHorn.IsSounding)
        {
            Add("Horn", "The horn holds", Tone.Warning, portal, "The horn", "The guards are at their posts, everyone else at the portal. Sound it again to stand them down.");
        }

        // The Haven's clocks (Docs/KeepersViewResearch_2026-11-30.md Step 1): food for breakfasts, charcoal for the torches, the torches dark.
        int foodDays = KeeperReadouts.FoodDays();
        if (foodDays >= 0 && foodDays <= 2)
        {
            Add("Pot", foodDays == 0 ? "No food for tomorrow" : $"Food for {foodDays} day{(foodDays == 1 ? "" : "s")}", foodDays == 0 ? Tone.Danger : Tone.Warning,
                Kitchen(portal), "Food for the Haven's breakfasts",
                "Everyone at home eats from the chests at dawn; short of it they go hungry and work slower. Cooked food goes furthest: bread from " +
                "the Kitchen, a stew, grilled fish. Raise the Cook's stock targets, or bring food home from a raid.");
        }

        int charcoal = TorchFuel.NightsLeft(out int burning, out ItemDefinition fuel);
        if (fuel != null && burning > 0 && charcoal <= 2)
        {
            // Out of it is a danger, as no food is: a note put away while it ran low shows again when it runs out.
            Add("Flame", charcoal == 0 ? $"No {fuel.DisplayName} for tonight" : $"{fuel.DisplayName} for {charcoal} night{(charcoal == 1 ? "" : "s")}",
                charcoal == 0 ? Tone.Danger : Tone.Warning, portal,
                $"{fuel.DisplayName} for the torches", $"The torches take {burning} a night at dusk. A dark torch lets the night closer. Leave oak in the campfire, or " +
                $"raise the stock target where {fuel.DisplayName} is made.");
        }

        int dark = TorchFuel.DarkTonight;
        if (dark > 0 && NightSettings.Darkness > 0.3f)
        {
            Add("Lantern", $"{dark} torch{(dark == 1 ? "" : "es")} dark", Tone.Warning, portal, "Dark torches",
                "They found nothing to burn at dusk. Night creatures keep out of lit ground only.");
        }

        AddBuildingsHurt();
        AddPeopleAtWork();
        AddKitWorn();

        // A tiding that asks (HavenTidings): clicked, its answers open; left, its quiet answer comes by itself.
        HavenTidingDefinition asking = HavenVisit.IsVisiting ? null : HavenTidingSettings.Current.Find(GameSession.Home.TidingWaiting);
        if (asking != null)
        {
            // The answers and what each costs, in the hover already (the user's pick of 2026-12-01): one click less to decide.
            var answers = new System.Text.StringBuilder();
            foreach (HavenTidingChoice choice in asking.Choices)
            {
                string cost = choice.cost.Count > 0 ? $" ({AmountText.Describe(choice.cost)})" : "";
                answers.Append("\n· ").Append(choice.label).Append(cost);
            }

            Add(asking.Icon, asking.DisplayName, asking.Tone == HavenTidingTone.Bad ? Tone.Warning : Tone.Plain, portal, asking.DisplayName,
                $"{HavenTidings.Words(asking.Told, null)}{answers}\nClick to answer.", () =>
                {
                    // Its answers, also over a pin's story being read (the review of 2026-12-01: the alert did nothing then).
                    if (KeeperView.Current != null)
                    {
                        KeeperView.Current.ShowWaitingTiding();
                    }
                });
        }

        // A custom owed at this rank (HavenCustoms): clicked, the choice opens. Never pressing: it waits as long as the keeper likes.
        if (!HavenVisit.IsVisiting && HavenCustoms.Owed(GameSession.Here, HavenSettings.Current) > 0)
        {
            Add("Flag", "A custom to settle", Tone.Plain, portal, "A custom for the Haven",
                "The Haven has grown, and its people would settle how they live: a trade, kept for good. Click to choose.", () =>
                {
                    if (KeeperView.Current != null && !KeeperView.Current.CustomsShown)
                    {
                        KeeperView.Current.ToggleCustoms();
                    }
                });
        }

        int dry = 0, ready = 0, plans = 0;
        var later = new List<Alert>();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            // Every note is raised even past the five shown (Add keeps the count): one never raised is forgotten as put away.
            if (building == null || !building.TryGetComponent(out Construction construction))
            {
                continue;
            }

            string name = KeeperHud.NameOf(building);
            if (construction.IsPlan)
            {
                if (plans++ < 1)
                {
                    // Clicked, the Ready card opens beside it too: what the plan still lacks is a raid's shopping list.
                    later.Add(new Alert { Icon = "Hammer", Words = $"Plan: {name}", Tone = Tone.Plain, At = building.transform.position, TipTitle = $"The planned {name}",
                        TipWords = "The builders start once the chests hold its materials; a raid's finds count toward it. Click for what it still lacks.",
                        Then = ShowReady });
                }

                continue;
            }

            StationQueue queue = !construction.IsBuilding && building.TryGetComponent(out CraftingStation station) ? GameSession.Here.Workshops.Find(station.Id) : null;
            if (queue == null)
            {
                continue;
            }

            if (Fields.Grows(queue) && !queue.IsIdle && queue.Water <= 0f && dry++ < 2)
            {
                Add("Drop", $"Dry: {name}", Tone.Warning, building.transform.position, $"The {name} is dry",
                    "Its crop grows at half its pace until it is watered: by rain, a Waterskin used on it, or a Farmer's trip to the water.");
            }
            else if (queue.OutputAmount > 0 && ready++ < 2)
            {
                later.Add(new Alert { Icon = "Star", Words = $"{queue.OutputAmount} ready: {name}", Tone = Tone.Plain, At = building.transform.position,
                    TipTitle = $"Ready at the {name}", TipWords = "Its worker takes it to the chests on their next trip, or collect it there yourself." });
            }
        }

        if (KeeperReadouts.ChestsFull() >= 0.9f)
        {
            StashChest chest = StashChest.Nearest(portal, 1000f);
            Add("Bags", "Chests nearly full", Tone.Warning, chest != null ? chest.transform.position : portal, "The chests are nearly full",
                "Finished work stays at the stations and rings stop when nothing more fits. Build another chest, or sell or use what piles up.");
        }

        foreach (Alert alert in later)
        {
            Add(alert.Icon, alert.Words, alert.Tone, alert.At, alert.TipTitle, alert.TipWords, alert.Then);
        }

        AddPeopleMoods();

        if (SmallScenes.Running(out Vector3 at, out string doing))
        {
            Add("Spark", doing, Tone.Plain, at, "A small scene", "Two friends in their free time. Click to go and hear them; those near are cheered.",
                () =>
                {
                    if (SmallScenes.Current != null)
                    {
                        SmallScenes.Current.Tell();
                    }
                });
        }

        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            string wish = HomeWishes.WishOf(record);
            ResidentLife life = wish != null ? ResidentLife.Of(record.Resident) : null;
            if (life != null)
            {
                Add("Heart", $"{record.Resident.DisplayName} wishes: {wish}", Tone.Plain, life.transform.position, $"{record.Resident.DisplayName}'s wish",
                    $"A home with \"{wish}\". Met, they thank you and leave a gift in the chests.");
                break;
            }
        }
    }

    private const string MendTip = "A broken building does nothing until it is mended. Click: its card, with Repair. Repair all is on the portal's " +
                                   "card and the bar (the Carpenter makes it cheaper).";

    // With the keeper's rule on (KeeperRules.MendWalls, WallMending), the walls see to themselves each dawn.
    private const string MendTipAtDawn = MendTip + " Walls, gates and traps are mended at dawn, a few at a time, from what the chests can " +
                                         "spare (Mend on a wall's card).";

    // Buildings broken by a breach or a night (a floor of health left), else badly hurt: one named, more counted.
    private void AddBuildingsHurt()
    {

        int broken = 0, hurt = 0;
        BuildingObject first = null;
        bool firstBroken = false;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building == null || !building.TryGetComponent(out Damageable health) || Construction.IsPlanned(building)
                || building.Definition == null || building.Definition.Faction != Faction.Player)
            {
                continue;
            }

            bool isBroken = health.IsBroken;
            if (!isBroken && (!health.IsAlive || health.HealthFraction >= 0.75f))
            {
                continue;
            }

            broken += isBroken ? 1 : 0;
            hurt += isBroken ? 0 : 1;
            if (first == null || (isBroken && !firstBroken))
            {
                first = building;
                firstBroken = isBroken;
            }
        }

        if (first == null)
        {
            return;
        }

        string words = broken == 1 && hurt == 0 ? $"{KeeperHud.NameOf(first)} broken" : broken > 0 ? $"{broken} broken, {hurt} hurt" : hurt == 1
            ? $"{KeeperHud.NameOf(first)} hurt" : $"{hurt} buildings hurt";
        BuildingObject worst = first;
        Add("Hammer", words, broken > 0 ? Tone.Danger : Tone.Warning, first.transform.position, "Buildings to mend",
            KeeperRules.IsOn(GameSession.Here, KeeperRules.MendWalls) ? MendTipAtDawn : MendTip, () => { if (KeeperView.Current != null) { KeeperView.Current.Select(KeeperTarget.OfThing(worst)); } });
    }

    // Who stands still at their work (KeeperReadouts): stalled benches first (short of an input, output full), then the idle.
    private void AddPeopleAtWork()
    {

        var stalled = new List<string>();
        var stalledWhy = new List<string>();
        var idle = new List<string>();
        var idleWhy = new List<string>();
        Vector3 stalledAt = Vector3.zero, idleAt = Vector3.zero;
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            ResidentLife life = record != null && record.Resident != null ? ResidentLife.Of(record.Resident) : null;
            string why = KeeperReadouts.PersonWhy(record, life, out BenchStall stall);
            if (why == null)
            {
                continue;
            }

            string name = record.Resident.DisplayName;
            if (KeeperReadouts.IsStalled(stall))
            {
                ResidentNpc npc = life.GetComponent<ResidentNpc>();
                stalledAt = stalled.Count > 0 ? stalledAt : npc != null && npc.Workplace != null ? npc.Workplace.transform.position : life.transform.position;
                stalled.Add(name);
                stalledWhy.Add($"{name}: {why}");
            }
            else if (KeeperReadouts.IsIdle(stall))
            {
                idleAt = idle.Count == 0 ? life.transform.position : idleAt;
                idle.Add(name);
                idleWhy.Add($"{name}: {why}");
            }
        }

        if (stalled.Count > 0)
        {
            Add("Cross", stalled.Count == 1 ? $"{stalled[0]} stalled" : $"{stalled.Count} stalled", Tone.Warning, stalledAt, "Work that can't go on",
                string.Join("\n", stalledWhy) + "\nBring what they lack, lower what they keep back on their page, or put the work that makes it first.");
        }

        if (idle.Count > 0)
        {
            Add("Hourglass", idle.Count == 1 ? $"{idle[0]} idle" : $"{idle.Count} idle", Tone.Plain, idleAt, "Nothing to do",
                string.Join("\n", idleWhy) + "\nRaise a stock target on their page, give them other work, or send them to a mark or a scaffold.");
        }
    }

    // Kit broken or nearly worn through on those who fight beside the player (CompanionKit.Warning): broken first; clicked, their kit opens.
    private void AddKitWorn()
    {
        if (HavenVisit.IsVisiting)
        {
            return;
        }

        ResidentRecord first = null;
        bool firstBroken = false;
        var lines = new List<string>();
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record?.Resident == null || !PeopleKitWindow.Fights(record.Resident))
            {
                continue;
            }

            string kit = CompanionKit.Warning(record, out bool broken);
            if (kit == null)
            {
                continue;
            }

            lines.Add($"{record.Resident.DisplayName}: {kit}");
            if (first == null || (broken && !firstBroken))
            {
                first = record;
                firstBroken = broken;
            }
        }

        if (first == null)
        {
            return;
        }

        ResidentLife life = ResidentLife.Of(first.Resident);
        ResidentDefinition who = first.Resident;
        Vector3 portal = HomePortal.Current != null ? HomePortal.Current.transform.position : Vector3.zero;
        string words = lines.Count == 1 ? lines[0] : $"{lines.Count} with worn kit";
        // Broken as broken buildings are (it gives nothing), nearly worn through a warning.
        // Only a note shown is marked to open its window (the review of 2026-12-01: past five, or put away, the last one shown was).
        if (Add("Sword", words, firstBroken ? Tone.Danger : Tone.Warning, life != null ? life.transform.position : portal, "Kit to mend",
            string.Join("\n", lines) + "\nA broken piece gives nothing until it is mended. Click to open their kit: take it back to mend, or give the best.",
            () => PeopleKitWindow.Show(who)))
        {
            alerts[alerts.Count - 1].OpensWindow = true;
        }
    }

    // Someone inspired today, then someone in low spirits and why (ResidentSpirits): the people's state, quietest last.
    private void AddPeopleMoods()
    {
        ResidentRecord inspired = null, low = null;
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record == null || record.Resident == null || ResidentLife.Of(record.Resident) == null)
            {
                continue;
            }

            if (inspired == null && record.Inspiration != Inspiration.None)
            {
                inspired = record;
            }

            if (low == null && ResidentSpirits.Cached(record) == Spirits.Low)
            {
                low = record;
            }
        }

        if (inspired != null)
        {
            // Spoiling for a fight is for the next raid: clicked, the Ready card opens.
            bool forTheRaid = inspired.Inspiration == Inspiration.FightingHeart;
            Add("Spark", $"{inspired.Resident.DisplayName} inspired", Tone.Plain, ResidentLife.Of(inspired.Resident).transform.position,
                $"{inspired.Resident.DisplayName}: {Inspirations.NameOf(inspired.Inspiration)}", Inspirations.News(inspired) ?? "", forTheRaid ? ShowReady : null);
        }

        if (low != null)
        {
            // The reason in the row itself ("Hild low: a rival next door"), not only on hover.
            string spirits = KeeperReadouts.SpiritsWhy(low);
            int colon = spirits.IndexOf(": ", StringComparison.Ordinal);
            string reason = colon > 0 ? spirits.Substring(colon + 2) : "";
            Add("Drop", reason.Length > 0 ? $"{low.Resident.DisplayName} low: {reason}" : $"{low.Resident.DisplayName} in low spirits", Tone.Plain, ResidentLife.Of(low.Resident).transform.position,
                $"{low.Resident.DisplayName}'s spirits", $"{KeeperReadouts.SpiritsWhy(low)}. Low spirits cost a little work and no inspired days; " +
                "a good meal, a better home, a met wish or a friend's company lifts them.");
        }
    }

    // Guard posts on the side a night comes from: within 45° either way of its direction, seen from the portal.
    private static int PostsToward(Vector3 portal, Vector3 toward)
    {
        int count = 0;
        foreach (Vector3 post in GameSession.Here.Posts)
        {
            Vector3 out_ = post - portal;
            out_.y = 0f;
            count += out_.sqrMagnitude > 0.01f && Vector3.Dot(out_.normalized, toward) > 0.7071f ? 1 : 0;
        }

        return count;
    }

    // Opens the "Ready for the next raid" card (left open when it already is).
    private static void ShowReady()
    {
        if (KeeperView.Current != null && !KeeperView.Current.ReadinessShown)
        {
            KeeperView.Current.ToggleReadiness();
        }
    }

    // The Kitchen (where meals come from), else the portal.
    private static Vector3 Kitchen(Vector3 portal)
    {
        BuildingDefinition kitchen = HomeLifeSettings.Current.MealsFrom;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building != null && kitchen != null && building.Definition == kitchen)
            {
                return building.transform.position;
            }
        }

        return portal;
    }

    // ----- Put away (the x on a note) -----

    // Notes put away, by their matter: icon, tone and tip title (the title names the matter without its count: "Dark torches", not
    // "2 torches dark"), numbers left out: a countdown or a count moving on keeps it away, a new matter shows (bug hunt 2026-12-01:
    // keyed by the words, "Food for 2 days" and "Food for 1 day" were two matters, and the note came back as the days ran down). Kept while the note keeps coming up; forgotten as soon as it doesn't, so the same trouble shows again
    // when it next comes.
    private readonly HashSet<string> putAway = new HashSet<string>();
    private readonly HashSet<string> raised = new HashSet<string>();
    private readonly List<string> passed = new List<string>();

    /// <summary>How a note is known when put away: its icon, tone and words without their numbers.</summary>
    public static string AwayKey(string icon, string words, int tone)
    {
        var key = new System.Text.StringBuilder(icon).Append('|').Append(tone).Append('|');
        foreach (char c in words ?? "")
        {
            if (!char.IsDigit(c))
            {
                key.Append(c);
            }
        }

        return key.ToString();
    }

    private static string MatterOf(string tipTitle, string words) => string.IsNullOrEmpty(tipTitle) ? words : tipTitle;

    private void PutAway(Alert alert)
    {
        putAway.Add(AwayKey(alert.Icon, MatterOf(alert.TipTitle, alert.Words), (int)alert.Tone));
        pointed = null;
        tip.Hide();
        shownCount = -1;
        Refresh();
    }

    private void ForgetPassed()
    {
        if (putAway.Count == 0)
        {
            return;
        }

        passed.Clear();
        foreach (string key in putAway)
        {
            if (!raised.Contains(key))
            {
                passed.Add(key);
            }
        }

        foreach (string key in passed)
        {
            putAway.Remove(key);
        }
    }

    // True when the note was shown (not put away, and one of the first five).
    private bool Add(string icon, string words, Tone tone, Vector3 at, string tipTitle, string tipWords, Action then = null)
    {
        string key = AwayKey(icon, MatterOf(tipTitle, words), (int)tone);
        raised.Add(key);
        if (putAway.Contains(key) || alerts.Count >= MostShown)
        {
            return false;
        }

        alerts.Add(new Alert { Icon = icon, Words = words, Tone = tone, At = at, TipTitle = tipTitle, TipWords = tipWords, Then = then });
        return true;
    }
}
