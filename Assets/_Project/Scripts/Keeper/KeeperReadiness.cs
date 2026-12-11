using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Ready for the next raid" in the Keeper's view (Docs/KeepersViewResearch_2026-11-30.md Step 3; the user's rule that base features are
/// judged by what they do for raids): what the Haven gives the next raid, read live from HavenReadiness and the Haven's clocks, beside the
/// alerts. A row each, a picture, a name and a short value; the sentence on hover: time out there (the ward and the people), Well Rested
/// (comfort), word from the woods (rumours, events foretold), who is spoiling for a fight, food and charcoal while away, and what the first
/// plan still lacks (a raid's shopping list). Opened from the bar's Ready; a plain helper KeeperHud owns.
/// </summary>
public sealed class KeeperReadiness
{
    private const float Width = 430f;
    private const float RowHeight = 46f;
    private const float Pad = 14f;
    private const float HeadHeight = 40f;
    private const float Left = 500f;
    private const float Top = 88f;

    private sealed class Row
    {
        public RectTransform Rect;
        public Image Icon;
        public TMP_Text Name;
        public TMP_Text Value;
        public string TipTitle;
        public string TipWords;
    }

    private readonly RectTransform root;
    private readonly KeeperTip tip;
    private readonly List<Row> rows = new List<Row>();
    private Row pointed;

    public KeeperReadiness(RectTransform canvas, KeeperTip tip)
    {
        UIStyle style = UIStyle.Current;
        this.tip = tip;
        root = HearthKit.Card(canvas, "Keeper Readiness", 0f, 0f, Width, HeadHeight + Pad, 0.6f, KeeperHud.Ground);
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0f, 1f);
        root.anchoredPosition = new Vector2(Left, -Top);
        HearthKit.Corners(root, 30f);
        HearthKit.Section(root, "Ready for the next raid", "Sword", Pad, 10f);
        root.gameObject.SetActive(false);
    }

    /// <summary>The card itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    /// <summary>Shows or hides the card.</summary>
    public void Toggle()
    {
        root.gameObject.SetActive(!root.gameObject.activeSelf);
        if (IsShown)
        {
            Refresh();
        }
        else if (pointed != null)
        {
            pointed = null;
            tip.Hide();
        }
    }

    public void Hide()
    {
        root.gameObject.SetActive(false);
        pointed = null;
    }

    /// <summary>The rows read again (a couple of times a second while shown).</summary>
    public void Refresh()
    {
        if (!IsShown)
        {
            return;
        }

        int used = 0;
        HavenSettings haven = HavenSettings.Current;

        float seconds = HavenReadiness.RaidSeconds + GameSession.Here.JobBonus(job => job.RaidSeconds);
        Set(used++, "Hourglass", "Time out there", seconds > 0f ? $"+{RaidStats.FormatTime(seconds)} every raid" : "No extra time yet",
            "Time in the woods", "The ward and the buildings hold the way home open longer; people with the right work add to it. " +
            "Strengthen the ward at the portal for more.");

        int comfort = HavenReadiness.Comfort;
        int share = Mathf.RoundToInt(HavenReadiness.RestedShare * 100f);
        Set(used++, "Bed", HavenReadiness.RestedName, comfort > 0 ? $"{share}% (comfort {comfort} of {haven.RestedFullComfort})" : "No comfort yet",
            HavenReadiness.RestedName, $"{ItemTooltipView.DescribeBonuses(haven.RestedBonuses)} for the whole raid at {haven.RestedFullComfort} comfort, less " +
            "below it. Each kind of comfortable building counts once; beds, the best home and yards add to it.");

        int rumours = HavenReadiness.ExtraRumours + GameSession.Here.JobBonus(job => job.ExtraRumours) + (HavenVisit.IsVisiting ? 0 : GameSession.Home.TidingRumours);
        int foretold = HavenReadiness.ForetoldEvents;
        Set(used++, "Eye", "Word from the woods", rumours > 0 || foretold > 0
                ? $"+{rumours} rumour{(rumours == 1 ? "" : "s")}{(foretold > 0 ? $" · {foretold} event{(foretold == 1 ? "" : "s")} foretold" : "")}" : "You go in blind",
            "Word from the woods", "A Watch Post hears what moves out there: more rumours in the briefing, and at higher levels the raid's events named beforehand.");

        // Who can go along (chosen at the portal, raid by raid) and what each carries: their own kit, given at their page.
        var along = new List<string>();
        var kits = new List<string>();
        var fighters = new List<string>();
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record?.Resident == null)
            {
                continue;
            }

            if (record.Inspiration == Inspiration.FightingHeart)
            {
                fighters.Add(record.Resident.DisplayName);
            }

            if (RaidLauncher.CanGoAlong(record.Resident))
            {
                along.Add(record.Resident.DisplayName);
                string weapon = record.KitWeapon.IsEmpty ? "their own weapon" : record.KitWeapon.Item.DisplayName;
                string body = record.KitBody.IsEmpty ? "" : $" and {record.KitBody.Item.DisplayName}";
                kits.Add($"{record.Resident.DisplayName}: {weapon}{body}");
            }
        }

        if (along.Count > 0)
        {
            Set(used++, "Lead", "Can go along", KeeperReadouts.Names(along), "Who can go along",
                string.Join("\n", kits) + "\nOne goes with you, chosen at the portal. Give them better kit on their page.");
        }

        if (fighters.Count > 0)
        {
            Set(used++, "Sword", "Spoiling for a fight", KeeperReadouts.Names(fighters), "Take them along",
                "Inspired for a fight: along on your next raid, they hit harder.");
        }

        int food = KeeperReadouts.FoodDays();
        if (food >= 0)
        {
            Set(used++, "Pot", "Food at home", food >= 99 ? "Plenty" : $"For {food} day{(food == 1 ? "" : "s")}", "Food while you are away",
                "Days pass at home while you raid, and everyone eats at each dawn. Short of food they go hungry and work slower; nobody starves.");
        }

        int nights = TorchFuel.NightsLeft(out int burning, out ItemDefinition fuel);
        if (fuel != null && burning > 0)
        {
            Set(used++, "Flame", fuel.DisplayName, nights > 99 ? "Plenty" : $"For {nights} night{(nights == 1 ? "" : "s")}", "Light while you are away",
                $"The torches take {burning} a night. A dark torch lets the night closer.");
        }

        // The Haven's customs (HavenCustoms): what they give and cost is felt at home and in the raid's Well Rested.
        List<HavenCustomDefinition> kept = HavenCustoms.Chosen(GameSession.Here, haven);
        int owed = HavenCustoms.Owed(GameSession.Here, haven);
        if (kept.Count > 0 || owed > 0)
        {
            var names = kept.ConvertAll(c => c.DisplayName);
            var effects = kept.ConvertAll(c => $"{c.DisplayName}: {c.Gives}; {c.Costs}.");
            // No promise of a next one while ranks offer none (Offer Customs At Rank Up off: the oath is the rank's one pick).
            string next = owed > 0 ? (HavenVisit.IsVisiting ? "A custom waits for this Haven's keeper to choose." : "A custom waits to be chosen: its alert opens the choice.")
                : haven.OfferCustomsAtRankUp ? "Another is settled at the next rank." : "";
            Set(used++, "Flag", "Customs", owed > 0 ? (names.Count > 0 ? $"{KeeperReadouts.Names(names)}, one to choose" : "One to choose") : KeeperReadouts.Names(names),
                "The Haven's customs", string.Join("\n", effects) + (effects.Count > 0 && next.Length > 0 ? "\n" : "") + next);
        }

        if (PlanShort(out string plan, out string lacks))
        {
            Set(used++, "Hammer", $"Plan: {plan}", lacks, "Bring it home",
                "The builders raise a plan once the chests hold its materials: what a raid finds counts toward it.");
        }

        for (int i = used; i < rows.Count; i++)
        {
            rows[i].Rect.gameObject.SetActive(false);
        }

        root.sizeDelta = new Vector2(Width, HeadHeight + used * RowHeight + Pad);
        if (pointed != null && pointed.Rect.gameObject.activeSelf)
        {
            tip.Show(pointed.TipTitle, pointed.TipWords, pointed.Rect, beside: 1);
        }
    }

    // The first plan waiting for its materials, and what the chests still lack of it ("12 Planks, 4 Stone").
    private static bool PlanShort(out string plan, out string lacks)
    {
        plan = lacks = null;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building == null || building.Definition == null || !building.TryGetComponent(out Construction construction) || !construction.IsPlan)
            {
                continue;
            }

            construction.Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
            var parts = new List<string>();
            foreach (ItemAmount cost in items)
            {
                int have = cost.Item != null && GameSession.Stash != null ? GameSession.Stash.Items.Count(cost.Item) : 0;
                if (cost.Item != null && have < cost.Amount)
                {
                    parts.Add($"{cost.Amount - have} {cost.Item.DisplayName}");
                }
            }

            foreach (ResourceAmount cost in resources)
            {
                int have = cost.Resource != null && GameSession.Stash != null ? GameSession.Stash.Resources.GetAmount(cost.Resource) : 0;
                if (cost.Resource != null && have < cost.Amount)
                {
                    parts.Add($"{cost.Amount - have} {cost.Resource.DisplayName}");
                }
            }

            plan = building.Definition.DisplayName;
            lacks = parts.Count == 0 ? "all in the chests" : parts.Count <= 2 ? string.Join(", ", parts) : $"{parts[0]}, {parts[1]} and {parts.Count - 2} more";
            return true;
        }

        return false;
    }

    private void Set(int index, string icon, string name, string value, string tipTitle, string tipWords)
    {
        while (rows.Count <= index)
        {
            rows.Add(Make(rows.Count));
        }

        Row row = rows[index];
        row.Rect.gameObject.SetActive(true);
        row.Icon.sprite = UIStyle.Current.Icon(icon);
        row.Icon.enabled = row.Icon.sprite != null;
        row.Icon.color = HearthKit.IconColour(icon);
        row.Name.text = name;
        row.Value.text = HearthKit.ToneNumbers(value);
        row.TipTitle = tipTitle;
        row.TipWords = tipWords;
    }

    private Row Make(int index)
    {
        UIStyle style = UIStyle.Current;
        var row = new Row();
        row.Rect = CodeUI.At("Ready Row", root, Pad, HeadHeight + index * RowHeight, Width - Pad * 2f, RowHeight - 4f);
        // Something for the pointer to land on.
        row.Rect.gameObject.AddComponent<Image>().color = Color.clear;
        row.Icon = HearthKit.Icon(row.Rect, "Star", 4f, (RowHeight - 4f - 28f) * 0.5f, 28f);
        // Sized down to fit rather than cut short (never "…": the UI rule).
        row.Name = CodeUI.Label("Name", row.Rect, 42f, 0f, 170f, RowHeight - 4f, 16f, style.Accent, TextAlignmentOptions.MidlineLeft);
        row.Name.enableAutoSizing = true;
        row.Name.fontSizeMin = 11f;
        row.Name.fontSizeMax = 16f;
        row.Value = CodeUI.Label("Value", row.Rect, 216f, 0f, Width - Pad * 2f - 220f, RowHeight - 4f, 16f, style.Text, TextAlignmentOptions.MidlineLeft);
        row.Value.enableAutoSizing = true;
        row.Value.fontSizeMin = 11f;
        row.Value.fontSizeMax = 16f;
        var hover = row.Rect.gameObject.AddComponent<UIHover>();
        hover.Entered = () =>
        {
            pointed = row;
            tip.Show(row.TipTitle, row.TipWords, row.Rect, beside: 1);
        };
        hover.Exited = () =>
        {
            if (pointed == row)
            {
                pointed = null;
                tip.Hide();
            }
        };
        return row;
    }
}
