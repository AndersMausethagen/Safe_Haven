using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A good's card, opened by clicking it on the stores strip (the feature research of 2026-11-30: RimWorld's "do until you have X",
/// Banished's production limits, Haven-wide): how many the chests hold and what a day adds, who makes it, and one "keep" for the whole
/// Haven: every workplace that makes it works up to that many (WorkRules' stock target at each, through HavenDecisions "stores.keep").
/// Untouched, each job's own numbers still apply. A plain helper; KeeperStores owns it.
/// </summary>
public sealed class KeeperGoodsCard
{
    private const float Width = 300f;
    private const float Height = 132f;
    private const float Pad = 12f;

    private readonly RectTransform root;
    private readonly Image picture;
    private readonly TMP_Text title;
    private readonly TMP_Text stock;
    private readonly TMP_Text makers;
    private readonly TMP_Text keep;
    private readonly Button less;
    private readonly Button more;
    private ItemDefinition item;
    private string shown = "-";

    public KeeperGoodsCard(RectTransform canvas)
    {
        UIStyle style = UIStyle.Current;
        root = HearthKit.Card(canvas, "Keeper Goods", 0f, 0f, Width, Height, 0.6f, KeeperHud.Ground);
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0f, 1f);
        root.GetComponent<Image>().raycastTarget = true;
        picture = CodeUI.At("Picture", root, Pad, Pad, 40f, 40f).gameObject.AddComponent<Image>();
        picture.preserveAspect = true;
        picture.raycastTarget = false;
        title = CodeUI.Label("Title", root, Pad + 50f, Pad - 2f, Width - Pad * 2f - 50f, 24f, 17f, style.Text);
        title.overflowMode = TextOverflowModes.Overflow;
        stock = CodeUI.Label("Stock", root, Pad + 50f, Pad + 22f, Width - Pad * 2f - 50f, 20f, 13f, style.Muted);
        stock.overflowMode = TextOverflowModes.Overflow;
        stock.richText = true;
        makers = CodeUI.Label("Makers", root, Pad, Pad + 50f, Width - Pad * 2f, 20f, 13f, style.Muted);
        makers.enableAutoSizing = true;
        makers.fontSizeMin = 11f;
        makers.fontSizeMax = 13f;
        makers.overflowMode = TextOverflowModes.Overflow;

        // Keep: − N +
        less = MakeStep(root, "−", Pad, Pad + 78f, () => Change(-WorkRules.Step));
        keep = CodeUI.Label("Keep", root, Pad + 44f, Pad + 78f, Width - Pad * 2f - 88f, 34f, 15f, style.Text, TextAlignmentOptions.Center);
        keep.overflowMode = TextOverflowModes.Overflow;
        more = MakeStep(root, "+", Width - Pad - 36f, Pad + 78f, () => Change(WorkRules.Step));
        root.gameObject.SetActive(false);
    }

    /// <summary>The card itself (for the overlap audit).</summary>
    public RectTransform Root => root;

    public bool IsShown => root.gameObject.activeSelf;

    public ItemDefinition Item => item;

    private static Button MakeStep(Transform parent, string word, float x, float y, System.Action press)
    {
        UIStyle style = UIStyle.Current;
        RectTransform rect = HearthKit.Card(parent, "Step " + word, x, y, 36f, 34f, 0.6f, style.Control, 1.4f);
        Image face = rect.GetComponent<Image>();
        face.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        HearthKit.Tint(button);
        UIHighlight.On(rect.gameObject);
        button.onClick.AddListener(() => press());
        TMP_Text label = CodeUI.Label("Word", rect, 0f, 0f, 36f, 34f, 20f, style.AccentBright, TextAlignmentOptions.Center);
        label.text = word;
        label.raycastTarget = false;
        return button;
    }

    /// <summary>Opens on <paramref name="good"/> under <paramref name="chip"/>; the same good again closes it.</summary>
    public void Toggle(ItemDefinition good, RectTransform chip, RectTransform canvas)
    {
        if (IsShown && item == good)
        {
            Hide();
            return;
        }

        item = good;
        shown = "-";
        root.gameObject.SetActive(true);
        // Under the chip, inside the screen.
        Vector3[] corners = new Vector3[4];
        chip.GetWorldCorners(corners);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, RectTransformUtility.WorldToScreenPoint(null, corners[0]), null, out Vector2 local))
        {
            Vector2 size = canvas.rect.size;
            float x = Mathf.Clamp(local.x + size.x * 0.5f, 10f, size.x - Width - 10f);
            root.anchoredPosition = new Vector2(x, local.y - size.y * 0.5f - 6f);
        }

        Refresh();
    }

    public void Hide()
    {
        root.gameObject.SetActive(false);
        item = null;
    }

    /// <summary>Its numbers, a few times a second while shown.</summary>
    public void Refresh()
    {
        if (!IsShown || item == null)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        int count = GameSession.Stash.Items.Count(item);
        int net = StoreFlows.Day(item, out int made, out int used) ? made - used : 0;
        List<(ResidentRecord record, WorkOrder order, StationQueue queue)> making = Makers(item);
        int target = making.Count > 0 ? making[0].queue.Rules.TargetOf(making[0].order) : -1;
        string state = $"{count}|{net}|{making.Count}|{target}";
        if (state == shown)
        {
            return;
        }

        shown = state;
        picture.sprite = item.Icon;
        picture.enabled = item.Icon != null;
        title.text = item.DisplayName;
        string flow = net > 0 ? $"<color={style.GoodHex}>+{net} a day</color>" : net < 0 ? $"<color={style.WarningHex}>{net} a day</color>" : "steady";
        stock.text = $"{count} in the chests · {flow}";
        if (making.Count == 0)
        {
            makers.text = "Nobody here makes it: gathered, found or traded.";
            keep.text = "";
        }
        else
        {
            var names = new List<string>();
            foreach ((ResidentRecord record, WorkOrder _, StationQueue _) in making)
            {
                names.Add(record.Resident.DisplayName);
            }

            makers.text = $"Made by {string.Join(", ", names)}";
            keep.text = $"Keep {target} in the chests";
        }

        // A guest reads the card; the keeper of the Haven sets the keep.
        bool sets = making.Count > 0 && !HavenVisit.IsVisiting;
        less.gameObject.SetActive(sets);
        more.gameObject.SetActive(sets);
    }

    private void Change(int by)
    {
        if (item != null)
        {
            HavenDecisions.Do("stores.keep", KeepArgs(item, by));
            shown = "-";
            Refresh();
        }
    }

    /// <summary>The decision's words: "item id|by".</summary>
    public static string KeepArgs(ItemDefinition good, int by) => $"{good.Id}|{by}";

    /// <summary>Who makes <paramref name="good"/> at home now: each worker with an order whose recipe makes it, and their workplace's queue.</summary>
    public static List<(ResidentRecord record, WorkOrder order, StationQueue queue)> Makers(ItemDefinition good)
    {
        var found = new List<(ResidentRecord, WorkOrder, StationQueue)>();
        if (good == null)
        {
            return found;
        }

        // The Haven one is in (a guest sees the host's makers, as the host's "stores.keep" changes them).
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            StationQueue queue = record?.Job != null ? WorkerProduction.QueueOf(GameSession.Here, record) : null;
            if (queue == null)
            {
                continue;
            }

            foreach (WorkOrder order in record.Job.WorkOrders)
            {
                if (order?.recipe != null && order.recipe.Output == good)
                {
                    found.Add((record, order, queue));
                    break;
                }
            }
        }

        return found;
    }
}
