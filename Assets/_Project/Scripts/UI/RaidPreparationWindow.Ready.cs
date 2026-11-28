using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The planner's third page in the left column, "Ready" (the user, 2026-11-28: "the player should easily prepare for a raid in the raid
/// window and easily see if they lack, say, buffs"): what is worth knowing before going (RaidReadiness: not fed, gear score, backpack,
/// a bag full of other things, a breach waiting for the homecoming, the kit's own problems), what is at work on the player now
/// (ActiveEffects, as the C sheet shows them), the meals and tonics at home to eat or drink here, and the draughts and food the Haven's
/// stations can make for the road from what home holds, queued from here and taken from here when ready. Enter Raid asks "go anyway?"
/// once when something serious is on the list. Nothing here has rules of its own: eating goes through ItemInventory.Use, queueing through
/// StationCrafting, bringing from the stash through PackForRaid.Bring.
/// </summary>
public sealed partial class RaidPreparationWindow
{
    private const int ReadyNotesShown = 5;
    private const int ReadyCardsShown = 8;
    private const float ReadyCard = 60f;
    private const float ReadyNoteHeight = 28f;
    // While the page is shown, its times (effects left, crafts under way) are drawn again this often.
    private const float ReadyRedrawSeconds = 1f;

    private sealed class NoteRow
    {
        public GameObject Root;
        public Image Icon;
        public TMP_Text Text;
    }

    private GameObject readyPage;
    private readonly List<NoteRow> noteRows = new List<NoteRow>();
    private readonly List<ReadinessNote> readyNotes = new List<ReadinessNote>();
    private TMP_Text allWell;
    private readonly List<KitPictureCard> effectCards = new List<KitPictureCard>();
    private readonly List<KitPictureCard> mealCards = new List<KitPictureCard>();
    private readonly List<KitPictureCard> makeCards = new List<KitPictureCard>();
    private TMP_Text effectsNone;
    private TMP_Text mealsNone;
    private TMP_Text makesNone;
    private TMP_Text stationsLine;
    private Button takeButton;
    private readonly List<ActiveEffect> shownEffects = new List<ActiveEffect>();
    private readonly List<ItemDefinition> shownMeals = new List<ItemDefinition>();
    private readonly List<(RecipeDefinition recipe, StationQueue queue, string at, int can)> shownMakes = new List<(RecipeDefinition, StationQueue, string, int)>();
    private float nextReadyDraw;
    // "Go anyway?": asked once at Enter Raid when the list holds something serious.
    private GameObject askPanel;
    private TMP_Text askText;

    private void BuildReady(UIStyle style)
    {
        RectTransform page = At("Ready", panel, Margin, LeftTop, ColumnWidth, BodyBottom - LeftTop);
        readyPage = page.gameObject;
        float y = 0f;
        Heading("Before you go", page, 0f, y, ColumnWidth - 340f, style);
        y += HeadingHeight + 4f;
        for (int i = 0; i < ReadyNotesShown; i++)
        {
            int index = i;
            RectTransform rect = At("Note " + i, page, 0f, y + i * ReadyNoteHeight, ColumnWidth, ReadyNoteHeight);
            rect.gameObject.AddComponent<Image>().color = Color.clear;
            var row = new NoteRow { Root = rect.gameObject, Icon = HearthKit.Icon(rect, "Info", 0f, 2f, 24f) };
            row.Text = Label("Text", rect, 34f, 0f, ColumnWidth - 34f, ReadyNoteHeight, 16f, style.Text);
            row.Text.alignment = TextAlignmentOptions.MidlineLeft;
            row.Text.enableAutoSizing = true;
            row.Text.fontSizeMin = 12f;
            row.Text.fontSizeMax = 16f;
            UIHover hover = rect.gameObject.AddComponent<UIHover>();
            hover.Entered = () => NoteTip(index);
            hover.Exited = HideTip;
            noteRows.Add(row);
        }

        allWell = Label("All well", page, 34f, y, ColumnWidth - 34f, ReadyNoteHeight, 16f, style.Good);
        allWell.alignment = TextAlignmentOptions.MidlineLeft;
        allWell.text = "Fed, kitted out and nothing waiting at home. Go well.";
        y += ReadyNotesShown * ReadyNoteHeight + 8f;

        y = CardSection(page, "At work on you", effectCards, y, EffectTip, null, out effectsNone, style);
        y = CardSection(page, "Eat or drink from home", mealCards, y, MealTip, Eat, out mealsNone, style);
        y = CardSection(page, "Make for the road", makeCards, y, MakeTip, Make, out makesNone, style);
        stationsLine = Label("Stations", page, 0f, y + 4f, ColumnWidth - 200f, 40f, 15f, style.Muted);
        stationsLine.enableAutoSizing = true;
        stationsLine.fontSizeMin = 11f;
        stationsLine.fontSizeMax = 15f;
        AddButton("Take", page, ColumnWidth - 190f, y, 190f, UIRole.Kind.Button, TakeReady, out takeButton).text = "Take what is ready";
        BuildAsk(style);
        readyPage.SetActive(false);
    }

    // A heading and a row of picture cards under it, with a word in their place when there are none. Returns the height below it.
    private float CardSection(Transform page, string heading, List<KitPictureCard> cards, float y, System.Action<int> tip, System.Action<int> click,
        out TMP_Text none, UIStyle style)
    {
        Heading(heading, page, 0f, y, ColumnWidth, style);
        y += HeadingHeight + 4f;
        float step = (ColumnWidth - ReadyCard) / (ReadyCardsShown - 1);
        for (int i = 0; i < ReadyCardsShown; i++)
        {
            int index = i;
            var card = new KitPictureCard(page, heading + " " + i, ReadyCard, ReadyCard - 4f, 0, 12f, () => tip(index), HideTip);
            card.Place(i * step, y);
            if (click != null)
            {
                Clickable(card, () => click(index));
            }

            cards.Add(card);
        }

        none = Label("None", page, 0f, y + 12f, ColumnWidth, 30f, 15f, style.Muted);
        return y + cards[0].Height + 10f;
    }

    private void BuildAsk(UIStyle style)
    {
        // Over the foot of the window, beside Enter Raid, where the eye is when it is pressed.
        const float width = 560f;
        const float height = 188f;
        RectTransform rect = HearthKit.Card(panel, "Go Anyway", Width - Margin - width, FooterTop - height - 10f, width, height, 0.98f, style.Panel, 1.6f);
        askPanel = rect.gameObject;
        TMP_Text title = Label("Title", rect, 20f, 14f, width - 40f, 30f, 20f, style.AccentBright);
        style.Title(title);
        title.text = "Go anyway?";
        askText = Label("Text", rect, 20f, 48f, width - 40f, 80f, 15f, style.Text);
        askText.alignment = TextAlignmentOptions.TopLeft;
        askText.enableAutoSizing = true;
        askText.fontSizeMin = 11f;
        askText.fontSizeMax = 15f;
        askText.richText = true;
        AddButton("Ready", rect, 20f, height - 58f, 240f, UIRole.Kind.Button, () =>
        {
            askPanel.SetActive(false);
            ShowLeft((int)LeftPage.Ready);
        }, out _).text = "Get ready first";
        AddButton("Go", rect, width - 260f, height - 58f, 240f, UIRole.Kind.PrimaryButton, () =>
        {
            askPanel.SetActive(false);
            Launch();
        }, out _).text = "Go anyway";
        askPanel.SetActive(false);
    }

    // ----- Drawing -----

    private void UpdateReady()
    {
        if (leftPage == LeftPage.Ready && readyPage != null && readyPage.activeSelf && Time.unscaledTime >= nextReadyDraw)
        {
            DrawReady(false);
        }
    }

    // The list, made each Refresh: the Ready tab's badge counts its serious lines.
    private void CheckReadiness(List<string> kitProblems)
    {
        readyNotes.Clear();
        readyNotes.AddRange(RaidReadiness.Check(plan.Player, plan.Destination != null && !plan.Destination.IsEncounter ? plan.Difficulty : null,
            GameSession.Here, kitProblems));
        int serious = 0;
        foreach (ReadinessNote note in readyNotes)
        {
            serious += note.Serious ? 1 : 0;
        }

        leftTabs.SetBadge((int)LeftPage.Ready, serious);
    }

    // Whole on a Refresh (a click, the bag changed); each second only what runs down (effects' time, the stations' crafts): what the
    // stations can make reads every known recipe against bag and stash, too much to do every second (review 2026-11-29).
    private void DrawReady(bool whole = true)
    {
        nextReadyDraw = Time.unscaledTime + ReadyRedrawSeconds;
        UIStyle style = UIStyle.Current;
        GameObject player = plan.Player;
        for (int i = 0; i < noteRows.Count; i++)
        {
            bool used = i < readyNotes.Count;
            noteRows[i].Root.SetActive(used);
            if (!used)
            {
                continue;
            }

            ReadinessNote note = readyNotes[i];
            noteRows[i].Icon.sprite = style.Icon(note.Icon);
            noteRows[i].Icon.color = note.Serious ? style.Warning : style.Muted;
            noteRows[i].Text.text = note.Line;
            noteRows[i].Text.color = note.Serious ? style.Text : style.Muted;
        }

        allWell.gameObject.SetActive(readyNotes.Count == 0);

        // At work on you.
        shownEffects.Clear();
        shownEffects.AddRange(ActiveEffects.On(player != null ? player.GetComponent<Player>() : null));
        for (int i = 0; i < effectCards.Count; i++)
        {
            KitPictureCard card = effectCards[i];
            bool used = i < shownEffects.Count;
            card.SetActive(used);
            if (used)
            {
                ActiveEffect effect = shownEffects[i];
                card.ShowPicture(effect.Picture, effect.Icon ?? "Star");
                card.SetLook(false, effect.Harmful ? style.Danger : style.Good);
                card.SetBadge(effect.SecondsLeft >= 0f ? RaidStats.FormatTime(effect.SecondsLeft) : "");
            }
        }

        effectsNone.gameObject.SetActive(shownEffects.Count == 0);
        effectsNone.text = "Nothing: no meal, tonic or blessing is at work on you.";

        if (whole)
        {
            DrawMeals(style);
            DrawMakes(style);
        }

        DrawStations(style);
    }

    private void DrawMeals(UIStyle style)
    {
        shownMeals.Clear();
        ItemContainer bag = inventory != null ? inventory.Container : null;
        ItemContainer stash = Place.StashUsable && GameSession.Stash != null ? GameSession.Stash.Items : null;
        var counts = new Dictionary<ItemDefinition, int>();
        foreach (ItemContainer from in new[] { bag, stash })
        {
            for (int i = 0; from != null && i < from.SlotCount; i++)
            {
                ItemStack stack = from.GetSlot(i);
                // What gives a boon: meals and tonics (a weapon's coating is put on in a fight, not before).
                if (stack.IsEmpty || !stack.Item.HasBoon || stack.Item.IsCoating)
                {
                    continue;
                }

                if (!counts.ContainsKey(stack.Item))
                {
                    counts[stack.Item] = 0;
                    shownMeals.Add(stack.Item);
                }

                counts[stack.Item] += stack.Count;
            }
        }

        // The strongest first: what lasts longest and gives most, meals before tonics.
        shownMeals.Sort((a, b) => a.IsTonic != b.IsTonic ? a.IsTonic.CompareTo(b.IsTonic)
            : b.BoonBonuses.Count != a.BoonBonuses.Count ? b.BoonBonuses.Count.CompareTo(a.BoonBonuses.Count) : b.BoonSeconds.CompareTo(a.BoonSeconds));
        for (int i = 0; i < mealCards.Count; i++)
        {
            KitPictureCard card = mealCards[i];
            bool used = i < shownMeals.Count;
            card.SetActive(used);
            if (used)
            {
                ItemDefinition item = shownMeals[i];
                card.ShowPicture(item.Icon, "Wheat");
                card.SetLook(false, item.IsTonic ? style.Accent : style.Good);
                card.SetBadge(counts[item].ToString());
            }
        }

        mealsNone.gameObject.SetActive(shownMeals.Count == 0);
        mealsNone.text = "No meals or tonics at home. The Kitchen and the Cauldron make them.";
    }

    private void DrawMakes(UIStyle style)
    {
        shownMakes.Clear();
        GameObject player = plan.Player;
        QuickItems quick = inventory != null ? inventory.Quick : null;
        foreach ((StationQueue queue, string at) in HavenStations())
        {
            foreach (RecipeDefinition recipe in StationCrafting.KnownRecipesFor(player, queue.Type, queue))
            {
                if (recipe.Output != null && recipe.Output.IsConsumable && !recipe.Output.IsEquippable && !recipe.Output.IsRaidModifier)
                {
                    shownMakes.Add((recipe, queue, at, StationCrafting.QueueableCount(player, queue, recipe)));
                }
            }
        }

        // What can be made first; of those, what is on the bar, then the rest by name.
        shownMakes.Sort((a, b) =>
        {
            if ((a.can > 0) != (b.can > 0))
            {
                return (b.can > 0).CompareTo(a.can > 0);
            }

            bool aBar = quick != null && quick.Contains(a.recipe.Output);
            bool bBar = quick != null && quick.Contains(b.recipe.Output);
            return aBar != bBar ? bBar.CompareTo(aBar) : string.CompareOrdinal(a.recipe.DisplayName, b.recipe.DisplayName);
        });

        for (int i = 0; i < makeCards.Count; i++)
        {
            KitPictureCard card = makeCards[i];
            bool used = i < shownMakes.Count;
            card.SetActive(used);
            if (used)
            {
                (RecipeDefinition recipe, _, _, int can) = shownMakes[i];
                card.ShowPicture(recipe.OutputIcon, "Pot");
                card.SetLook(can <= 0, can > 0 ? style.Accent : (Color?)null);
                card.SetBadge(can > 0 ? $"×{can}" : "");
            }
        }

        makesNone.gameObject.SetActive(shownMakes.Count == 0);
        makesNone.text = Place.AtHome ? "Nothing known to make for the road yet: the Cauldron brews draughts, the Kitchen cooks." : "Your stations are at home.";
    }

    // What is ready and under way at every station at home (a second Cauldron's draughts too, review 2026-11-29).
    private void DrawStations(UIStyle style)
    {
        var ready = new List<string>();
        string underWay = null;
        foreach ((StationQueue queue, string at) in HavenStations(every: true))
        {
            if (ReadyThere(queue) is ItemDefinition made)
            {
                ready.Add($"{made.DisplayName} ×{queue.OutputAmount}");
            }

            if (underWay == null && queue.Current != null && queue.Current.Output != null && queue.Current.Output.IsConsumable)
            {
                underWay = $"{queue.Current.DisplayName} at the {at}, {RaidStats.FormatTime(queue.CurrentRemaining)}";
            }
        }

        var said = new List<string>();
        if (ready.Count > 0)
        {
            said.Add("<color=" + UIStyle.Hex(style.Good) + ">Ready:</color> " + string.Join(", ", ready));
        }

        if (underWay != null)
        {
            said.Add("Making: " + underWay);
        }

        stationsLine.text = string.Join("\n", said);
        takeButton.gameObject.SetActive(ready.Count > 0);
    }

    // Something to use up waiting in a station's output, or null.
    private static ItemDefinition ReadyThere(StationQueue queue) =>
        queue.Output is ItemDefinition made && made.IsConsumable && !made.IsEquippable && queue.OutputAmount > 0 ? made : null;

    // Each kind of station standing at home, the one with the most room in its queue: where the road's things are made from here; with
    // <paramref name="every"/>, all of them (what is ready is read from each).
    private static List<(StationQueue queue, string at)> HavenStations(bool every = false)
    {
        var best = new Dictionary<CraftingStationType, CraftingStation>();
        var all = new List<(StationQueue, string)>();
        if (Place.AtHome)
        {
            foreach (CraftingStation station in CraftingStation.Active)
            {
                if (station == null || !station.Usable || station.Queue == null)
                {
                    continue;
                }

                if (every)
                {
                    all.Add((station.Queue, station.Type.DisplayName()));
                }
                else if (!best.TryGetValue(station.Type, out CraftingStation had) || station.Queue.FreeQueueSlots > had.Queue.FreeQueueSlots)
                {
                    best[station.Type] = station;
                }
            }
        }

        if (every)
        {
            return all;
        }

        var list = new List<(StationQueue, string)>();
        foreach (CraftingStation station in best.Values)
        {
            list.Add((station.Queue, station.Type.DisplayName()));
        }

        return list;
    }

    // ----- Acting -----

    private void Eat(int index)
    {
        if (index >= shownMeals.Count || inventory == null)
        {
            return;
        }

        // From the bag first, then from home.
        ItemDefinition item = shownMeals[index];
        ItemContainer stash = Place.StashUsable && GameSession.Stash != null ? GameSession.Stash.Items : null;
        foreach (ItemContainer from in new[] { inventory.Container, stash })
        {
            for (int i = 0; from != null && i < from.SlotCount; i++)
            {
                if (!from.GetSlot(i).IsEmpty && from.GetSlot(i).Item == item)
                {
                    inventory.Use(from, i);
                    HideTip();
                    Refresh();
                    return;
                }
            }
        }
    }

    private void Make(int index)
    {
        if (index >= shownMakes.Count)
        {
            return;
        }

        (RecipeDefinition recipe, StationQueue queue, string at, _) = shownMakes[index];
        if (StationCrafting.TryQueue(plan.Player, queue, recipe))
        {
            GameMessages.Post($"{recipe.DisplayName}: on its way at the {at}.", MessageKind.Info);
            UIMotion.Sound(AudioManager.Sounds != null ? AudioManager.Sounds.Click : null);
        }

        Refresh();
    }

    private void TakeReady()
    {
        int taken = 0;
        bool anyReady = false;
        foreach ((StationQueue queue, _) in HavenStations(every: true))
        {
            if (ReadyThere(queue) != null)
            {
                anyReady = true;
                taken += StationCrafting.Collect(plan.Player, queue);
            }
        }

        GameMessages.Post(taken > 0 ? $"{taken} taken from the stations into your bag." : anyReady ? "No room in your bag." : "Nothing is ready yet.",
            taken > 0 ? MessageKind.Info : MessageKind.Warning);
        Refresh();
    }

    // Enter Raid: asked once about what is serious, then on.
    private void AskOrLaunch()
    {
        CheckReadiness(KitProblems());
        if (askPanel != null && !askPanel.activeSelf && RaidReadiness.AnySerious(readyNotes))
        {
            var lines = new List<string>();
            foreach (ReadinessNote note in readyNotes)
            {
                if (note.Serious)
                {
                    lines.Add("• " + note.Line);
                }
            }

            askText.text = string.Join("\n", lines);
            askPanel.SetActive(true);
            return;
        }

        if (askPanel != null)
        {
            askPanel.SetActive(false);
        }

        Launch();
    }

    // ----- Words on hover -----

    private void NoteTip(int index)
    {
        if (index < readyNotes.Count)
        {
            ReadinessNote note = readyNotes[index];
            tooltip.Show(note.Line, note.Serious ? UIStyle.Current.Warning : UIStyle.Current.Muted, note.Detail, UIStyle.Current.Icon(note.Icon));
        }
    }

    private void EffectTip(int index)
    {
        if (index < shownEffects.Count)
        {
            ActiveEffect effect = shownEffects[index];
            string left = effect.SecondsLeft >= 0f ? $"\n\n<size=85%>{RaidStats.FormatTime(effect.SecondsLeft)} left</size>" : "";
            tooltip.Show(effect.Name, effect.Harmful ? UIStyle.Current.Danger : UIStyle.Current.Good, $"{effect.Does}\n\n<size=85%>{effect.Source}</size>{left}", effect.Picture);
        }
    }

    private void MealTip(int index)
    {
        if (index < shownMeals.Count)
        {
            tooltip.ShowDefinition(shownMeals[index]);
        }
    }

    private void MakeTip(int index)
    {
        if (index >= shownMakes.Count)
        {
            return;
        }

        (RecipeDefinition recipe, StationQueue queue, string at, int can) = shownMakes[index];
        string why = can > 0 ? $"Click to make one at the {at}, from your bag and home ({RaidStats.FormatTime(recipe.CraftSeconds)}). {can} can be made now."
            : StationCrafting.Check(plan.Player, queue, recipe) ?? "Not enough at home.";
        tooltip.Show(recipe.DisplayName, can > 0 ? UIStyle.Current.Accent : UIStyle.Current.Muted, why, recipe.OutputIcon);
    }
}
