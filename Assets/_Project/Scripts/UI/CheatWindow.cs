using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The cheat menu (F1), for playtesting: tabs for the player, items, raids, creatures, animals, the world and the people, over the calls in
/// Cheats (and PeopleCheats, BeastCheats). It pauses the game while open, so a raid's clock stands still while something is looked up.
/// <para>
/// Hearthline, as the other windows (the UX pass of 2026-12-05: "no big buttons of text and walls of text"): every action is a small tile,
/// a kit icon and a word or two, with what it does on hover; a switch is a tile with a light that is lit while it is on; creatures and raids
/// are picture cards; long lists show they scroll (KitScrollHint). What was done is said in the strip at the foot.
/// </para>
/// Built in code the first time it is asked for in a scene, and gone with the scene. It only draws and sends requests.
/// </summary>
public sealed class CheatWindow : MonoBehaviour
{
    private const float Width = 1180f;
    private const float Height = 840f;
    private const float Margin = 36f;
    private const float TabHeight = 56f;
    private const float PageTop = 72f;
    private const float PageHeight = Height - PageTop - 92f;
    private const float Gap = 10f;
    private const float TileHeight = 46f;
    private const float RowStep = TileHeight + Gap;
    private const float HeadStep = 30f;
    private const int Columns = 4;
    private const float ReadSeconds = 0.5f;
    private const float ScreenMargin = 24f;
    private const float RaidMinutes = 300f;
    private const float EndClockSeconds = 10f;
    private const float SpawnDistance = 7f;
    private const float IconSize = 24f;
    private const float LightSize = 16f;

    private static readonly (string Name, string Icon)[] TabNames =
        { ("Player", "Heart"), ("Items", "Bags"), ("Raid", "Flag"), ("Spawn", "Skull"), ("Animals", "HorseHead"), ("World", "Sun"), ("People", "House") };
    private static readonly int[] Amounts = { 1, 10, 50, 99 };
    private static readonly int[] Counts = { 1, 3, 5 };
    private static readonly (string Name, float Hour)[] Hours = { ("Dawn", 6f), ("Noon", 12f), ("Dusk", 19.2f), ("Night", 23f) };
    private static int lastTab;
    private static int amount = 10;
    private static int spawnCount = 1;
    private static bool toStash;
    // What the next raid started here is like: a mood by name (null: rolled), a shape (null: rolled), a size (null: the mood's own).
    private static string raidMood;
    private static RaidLayoutShape? raidShape;
    private static bool? raidLarge;
    private static readonly string[] ShapeNames = { "Hub", "Ring", "Spine", "Thicket" };

    private sealed class Flip
    {
        public Image Rim;
        public Image Light;
        public TMP_Text Label;
        public Func<bool> IsOn;
    }

    private sealed class ItemRow
    {
        public GameObject Root;
        public string Name;
        public int Group;
    }

    private readonly List<GameObject> pages = new List<GameObject>();
    private readonly List<(TMP_Text Label, Image Underline)> tabs = new List<(TMP_Text, Image)>();
    private readonly List<Flip> flips = new List<Flip>();
    private readonly List<ItemRow> itemRows = new List<ItemRow>();
    private readonly List<TMP_Text> groupLabels = new List<TMP_Text>();
    private UIWindow window;
    private RectTransform panel;
    private TMP_Text status;
    private TMP_Text raidState;
    private TMP_InputField search;
    private RectTransform itemContent;
    private int itemGroup = -1;
    private float nextRead;

    public static CheatWindow Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Current = null;
        amount = 10;
        lastTab = default;
        raidLarge = null;
        raidMood = null;
        raidShape = null;
        spawnCount = 1;
        toStash = false;
    }

    /// <summary>Opens the menu, or closes it. Does nothing where there is no player, or while the Escape menu has the game paused.</summary>
    public static void Toggle()
    {
        if (Current != null && Current.window.IsOpen)
        {
            Current.window.Close();
            return;
        }

        if (Player.Current == null || UIStateManager.Current == null || GamePause.IsPaused)
        {
            return;
        }

        (Current != null ? Current : Create()).window.Open();
    }

    private static CheatWindow Create()
    {
        var root = new GameObject("Cheat Window");
        root.SetActive(false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        root.AddComponent<GraphicRaycaster>();
        var view = root.AddComponent<CheatWindow>();
        view.Build(root.transform);
        root.SetActive(true);
        return view;
    }

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        GamePause.Release(this);
        if (Current == this)
        {
            Current = null;
        }
    }

    private void Update()
    {
        if (window.IsOpen && Time.unscaledTime >= nextRead)
        {
            Read();
        }
    }

    private void OnOpenChanged(bool open)
    {
        if (open)
        {
            GamePause.Request(this);
            Show(lastTab);
        }
        else
        {
            GamePause.Release(this);
        }
    }

    private void Show(int tab)
    {
        lastTab = tab;
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i].SetActive(i == tab);
            tabs[i].Label.color = i == tab ? UIStyle.Current.Accent : UIStyle.Current.Text;
            tabs[i].Underline.enabled = i == tab;
        }

        Read();
    }

    private void Read()
    {
        nextRead = Time.unscaledTime + ReadSeconds;
        Rect screen = ((RectTransform)transform).rect;
        panel.localScale = Vector3.one * Mathf.Min(1f, (screen.width - ScreenMargin) / Width, (screen.height - ScreenMargin) / Height);
        UIStyle style = UIStyle.Current;
        foreach (Flip flip in flips)
        {
            // On: a bright rim, a bright word and a lit lamp, on the same dark tile (a gold fill drowned the word and the lamp).
            bool on = flip.IsOn();
            flip.Rim.enabled = on;
            flip.Label.color = on ? style.AccentBright : style.Text;
            flip.Light.color = on ? style.Good : HearthKit.Faded(style.Muted, 0.5f);
        }

        RaidDirector director = RaidDirector.Current;
        raidState.text = director != null && director.IsRunning
            ? $"{HearthKit.InlineIcon("Hourglass")} {director.Session.Definition.DisplayName}{RunKind(director.Session)} · {RaidStats.FormatTime(director.Session.TimeRemaining)} left"
            : $"{HearthKit.InlineIcon("Info")} No raid is running";
    }

    private void Say(string words)
    {
        status.text = string.IsNullOrEmpty(words) ? "" : HearthKit.InlineIcon("Info") + " " + words;
        Read();
    }

    private void Close() => window.Close();

    // ----- Building it -----

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        RectTransform content = Stretch("Content", root);
        content.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.5f);
        panel = Box("Panel", content, new Vector2(0.5f, 0.5f), new Vector2(Width, Height), Vector2.zero);
        panel.gameObject.AddComponent<Image>();
        panel.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
        panel.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Window);

        float tabWidth = (Width - Margin * 2f - 6f * (TabNames.Length - 1)) / TabNames.Length;
        for (int i = 0; i < TabNames.Length; i++)
        {
            int tab = i;
            Button button = AddTab(TabNames[i].Name, panel, Margin + i * (tabWidth + 6f), 8f, tabWidth, 44f, style, out TMP_Text label, out Image underline);
            label.text = HearthKit.InlineIcon(TabNames[i].Icon) + " " + TabNames[i].Name;
            button.onClick.AddListener(() => Show(tab));
            tabs.Add((label, underline));
            pages.Add(At(TabNames[i].Name + " Page", panel, 0f, PageTop, Width, PageHeight).gameObject);
        }

        Hairline(panel, Margin, TabHeight, Width - Margin * 2f, 1f, style);
        BuildPlayer(pages[0].transform, style);
        BuildItems(pages[1].transform, style);
        BuildRaid(pages[2].transform, style);
        BuildSpawn(pages[3].transform, style);
        BuildAnimals(pages[4].transform, style);
        BuildWorld(pages[5].transform, style);
        BuildPeople(pages[6].transform, style);

        Hairline(panel, Margin, Height - 80f, Width - Margin * 2f, 1f, style);
        status = Label("Status", panel, Margin, Height - 66f, Width - Margin * 2f - 150f, 46f, 18f, style.Text);
        status.text = $"{HearthKit.InlineIcon("Info")} F1 closes this · the game is paused while it is open · point at a tile to see what it does";
        AddButton("Close", panel, Width - Margin - 130f, Height - 66f, 130f, UIRole.Kind.Button, Close, out _).text = HearthKit.InlineIcon("Cross") + " Close";

        window = root.gameObject.AddComponent<UIWindow>();
        window.Configure(UIWindowId.Cheats, content.gameObject);
        window.OpenChanged += OnOpenChanged;
    }

    private static TMP_Text Title(string text, Transform page, float y, UIStyle style) => Heading(text, page, Margin, y, Width - Margin * 2f, style);

    // Where tile <paramref name="index"/> of a row of <paramref name="columns"/> sits, and how wide each is.
    private static float TileWidth(int columns) => (Width - Margin * 2f - Gap * (columns - 1)) / columns;

    private static float TileX(int index, int columns) => Margin + index % columns * (TileWidth(columns) + Gap);

    // A tile: a kit icon and a word or two; what it does on hover. Returns its button (a switch lights it).
    private static Button Tile(Transform page, string icon, string label, string tip, float x, float y, float width, Action pressed)
    {
        UIStyle style = UIStyle.Current;
        RectTransform rect = At(label, page, x, y, width, TileHeight);
        var image = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => pressed());
        rect.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Button);
        float left = 12f;
        if (!string.IsNullOrEmpty(icon) && style.Icon(icon) != null)
        {
            Image glyph = At("Icon", rect, 12f, (TileHeight - IconSize) * 0.5f, IconSize, IconSize).gameObject.AddComponent<Image>();
            glyph.sprite = style.Icon(icon);
            glyph.color = HearthKit.IconColour(icon);
            glyph.preserveAspect = true;
            glyph.raycastTarget = false;
            left = 12f + IconSize + 10f;
        }

        TMP_Text words = Label("Label", rect, left, 0f, width - left - 24f, TileHeight, 17f, style.Text);
        words.text = label;
        words.textWrappingMode = TextWrappingModes.NoWrap;
        words.overflowMode = TextOverflowModes.Overflow;
        if (!string.IsNullOrEmpty(tip))
        {
            HoverTips.Add(rect.gameObject, () => new HoverTips.Tip(label, tip, style.Icon(icon)));
        }

        return button;
    }

    private void Action(Transform page, string icon, string label, string tip, float x, float y, float width, Func<string> run, bool closes = false)
    {
        Tile(page, icon, label, tip, x, y, width, () =>
        {
            Say(run());
            if (closes)
            {
                Close();
            }
        });
    }

    // Lays actions out in rows of Columns; returns the y under the last row.
    private float Actions(Transform page, float y, params (string icon, string label, string tip, Func<string> run)[] actions)
    {
        for (int i = 0; i < actions.Length; i++)
        {
            Action(page, actions[i].icon, actions[i].label, actions[i].tip, TileX(i, Columns), y + i / Columns * RowStep, TileWidth(Columns), actions[i].run);
        }

        return y + Mathf.CeilToInt(actions.Length / (float)Columns) * RowStep;
    }

    // A switch: a tile with a light at its right, lit while it is on.
    private void Switch(Transform page, string icon, string label, string tip, float x, float y, float width, Func<bool> isOn, Action<bool> set)
    {
        Button button = Tile(page, icon, label, tip, x, y, width, () =>
        {
            set(!isOn());
            Say($"{label}: {(isOn() ? "on" : "off")}");
        });
        Image light = At("Light", button.transform, width - 12f - LightSize, (TileHeight - LightSize) * 0.5f, LightSize, LightSize).gameObject.AddComponent<Image>();
        // The kit's soft glow, small: a lamp, lit or dark.
        light.sprite = UIStyle.Current.Glow;
        light.raycastTarget = false;
        Image rim = HearthKit.Rim((RectTransform)button.transform, 1f);
        rim.color = UIStyle.Current.AccentBright;
        rim.enabled = false;
        flips.Add(new Flip { Rim = rim, Light = light, Label = button.transform.Find("Label").GetComponent<TMP_Text>(), IsOn = isOn });
    }

    // A choice among several (an amount, a shape): a tile lit while it is the one chosen.
    private void Choice(Transform page, string label, string tip, float x, float y, float width, Func<bool> isOn, Action choose) =>
        Switch(page, null, label, tip, x, y, width, isOn, _ => choose());

    private void BuildPlayer(Transform page, UIStyle style)
    {
        Title("Switches", page, 8f, style);
        float y = 8f + HeadStep;
        (string icon, string label, string tip, Func<bool> on, Action<bool> set)[] switches =
        {
            ("Heart", "Invincible", "Nothing can hurt you.", () => Cheats.Invincible, Cheats.SetInvincible),
            ("Sword", "One-hit kills", "Every blow of yours kills.", () => Cheats.OneHitKills, Cheats.SetOneHitKills),
            ("Bolt", "Endless stamina", "Stamina never runs out.", () => Cheats.EndlessStamina, Cheats.SetEndlessStamina),
            ("Spark", "Endless Focus", "Focus never runs out.", () => Cheats.EndlessFocus, Cheats.SetEndlessFocus),
            ("Pot", "No needs", "No hunger or thirst.", () => Cheats.NoNeeds, Cheats.SetNoNeeds),
            ("Path", "Move fast", "Run much faster.", () => Cheats.Fast, Cheats.SetFast),
            ("Hammer", "Free building", "Building and crafting cost nothing.", () => Cheats.FreeCosts, Cheats.SetFreeCosts),
            ("Lock", "No requirements", "No building or tier requirements.", () => Cheats.NoRequirements, Cheats.SetNoRequirements),
        };
        for (int i = 0; i < switches.Length; i++)
        {
            var s = switches[i];
            Switch(page, s.icon, s.label, s.tip, TileX(i, Columns), y + i / Columns * RowStep, TileWidth(Columns), s.on, s.set);
        }

        y += 2 * RowStep + 8f;
        Title("Now", page, y, style);
        y = Actions(page, y + HeadStep,
            ("Heart", "Heal all", "Heal and fill everything.", Cheats.Heal),
            ("Book", "Learn recipes", "Learn every recipe and building.", Cheats.UnlockEverything),
            ("Book", "Learn skills", "Learn every skill.", Cheats.LearnAllSkills),
            ("Star", "500 Insight", "500 Insight to spend.", () => Cheats.GrantExperience(500)),
            ("Spark", "Essences ×50", "50 of every essence.", () => Cheats.GiveEssences(50))) + 8f;

        Title("Materials to the stash", page, y, style);
        y += HeadStep;
        for (int tier = 1; tier <= Tiers.Max; tier++)
        {
            int chosen = tier;
            Action(page, "Weight", $"Tier {Tiers.ToRoman(tier)} ×99", $"99 of every tier {Tiers.ToRoman(tier)} material, to the stash.",
                TileX(tier - 1, Tiers.Max), y, TileWidth(Tiers.Max), () => Cheats.GiveMaterials(chosen, 99));
        }
    }

    private void BuildItems(Transform page, UIStyle style)
    {
        RectTransform field = At("Search", page, Margin, 4f, 330f, TileHeight);
        field.gameObject.AddComponent<Image>();
        field.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Slot);
        RectTransform area = Stretch("Text Area", field);
        area.offsetMin = new Vector2(14f, 4f);
        area.offsetMax = new Vector2(-14f, -4f);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = Label("Text", area, 0f, 0f, 300f, 38f, 20f, style.Text);
        ((RectTransform)text.transform).anchorMin = Vector2.zero;
        ((RectTransform)text.transform).anchorMax = Vector2.one;
        ((RectTransform)text.transform).offsetMin = ((RectTransform)text.transform).offsetMax = Vector2.zero;
        TMP_Text hint = Label("Hint", area, 0f, 0f, 300f, 38f, 20f, style.Muted);
        hint.text = "Search...";
        search = field.gameObject.AddComponent<TMP_InputField>();
        search.textViewport = area;
        search.textComponent = text;
        search.placeholder = hint;
        search.lineType = TMP_InputField.LineType.SingleLine;
        search.onValueChanged.AddListener(_ => LayOutItems());
        KitSearchGuard.On(search);

        float x = Margin + 344f;
        foreach (int value in Amounts)
        {
            int chosen = value;
            Choice(page, $"×{value}", $"Give {value} at a time.", x, 4f, 86f, () => amount == chosen, () => amount = chosen);
            x += 92f;
        }

        Switch(page, "Bags", "To the stash", "Give to the stash, not the bag.", x + 8f, 4f, 220f, () => toStash, on => toStash = on);

        string[] groups = { "All", "Materials", "Supplies", "Gear", "Tools", "Valuables", "Keepsakes", "Essences" };
        const float groupWidth = 130f;
        for (int i = 0; i < groups.Length; i++)
        {
            int group = i - 1;
            Button button = AddTab(groups[i], page, Margin + i * (groupWidth + 8f), 56f, groupWidth, 36f, style, out TMP_Text label, out Image underline);
            label.text = groups[i];
            label.fontSize = 17f;
            underline.enabled = false;
            groupLabels.Add(label);
            button.onClick.AddListener(() =>
            {
                itemGroup = group;
                LayOutItems();
            });
        }

        itemContent = ScrollList(page, "List", 100f, PageHeight - 106f);
        var content = ContentDatabase.Current;
        var items = new List<ItemDefinition>(content.Items);
        items.RemoveAll(item => item == null);
        items.Sort((a, b) => a.Tier != b.Tier ? a.Tier.CompareTo(b.Tier) : string.CompareOrdinal(a.DisplayName, b.DisplayName));
        foreach (ItemDefinition item in items)
        {
            ItemDefinition chosen = item;
            AddItemRow(item.DisplayName, item.Icon, GroupOf(item.Category), item.Tier > 0 ? Tiers.ToRoman(item.Tier) : "", () => Say(Cheats.Give(chosen, amount, toStash)), style);
        }

        foreach (ResourceDefinition resource in CheatSettings.Current.Essences)
        {
            if (resource != null)
            {
                ResourceDefinition chosen = resource;
                AddItemRow(resource.DisplayName, resource.Icon, 6, resource.Tier > 0 ? Tiers.ToRoman(resource.Tier) : "", () => Say(Cheats.Give(chosen, amount, toStash)), style);
            }
        }

        LayOutItems();
    }

    // A scrolling list in a page, with its scroll shown (KitScrollHint): its content, for rows to go in.
    private static RectTransform ScrollList(Transform page, string name, float top, float height)
    {
        RectTransform list = At(name, page, Margin, top, Width - Margin * 2f, height);
        var scroll = list.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        list.gameObject.AddComponent<RectMask2D>();
        list.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
        RectTransform rows = At("Rows", list, 0f, 0f, Width - Margin * 2f - 16f, 0f);
        scroll.content = rows;
        scroll.viewport = list;
        KitScrollHint.On(scroll);
        return rows;
    }

    private static int GroupOf(ItemCategory category)
    {
        switch (category)
        {
            case ItemCategory.Material:
                return 0;
            case ItemCategory.Consumable:
                return 1;
            case ItemCategory.Equipment:
                return 2;
            case ItemCategory.Tool:
                return 3;
            case ItemCategory.Valuable:
                return 4;
            default:
                return 5;
        }
    }

    private void AddItemRow(string name, Sprite icon, int group, string tier, UnityEngine.Events.UnityAction give, UIStyle style)
    {
        RectTransform rect = At(name, itemContent, 0f, 0f, ItemWidth, ItemHeight);
        var frame = rect.gameObject.AddComponent<Image>();
        rect.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
        rect.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Slot);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = frame;
        button.onClick.AddListener(give);
        if (icon != null)
        {
            var image = At("Icon", rect, 6f, 6f, 36f, 36f).gameObject.AddComponent<Image>();
            image.sprite = icon;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        Label("Name", rect, 50f, 0f, ItemWidth - 96f, ItemHeight, 17f, style.Text).text = name;
        Label("Tier", rect, ItemWidth - 44f, 0f, 36f, ItemHeight, 16f, style.Muted, TextAlignmentOptions.Right).text = tier;
        itemRows.Add(new ItemRow { Root = rect.gameObject, Name = name, Group = group });
    }

    private const float ItemWidth = 358f;
    private const float ItemHeight = 48f;
    private const int ItemColumns = 3;

    private void LayOutItems()
    {
        for (int i = 0; i < groupLabels.Count; i++)
        {
            groupLabels[i].color = i - 1 == itemGroup ? UIStyle.Current.Accent : UIStyle.Current.Text;
        }

        string wanted = search != null ? search.text.Trim() : "";
        int shown = 0;
        foreach (ItemRow row in itemRows)
        {
            bool show = (itemGroup < 0 || row.Group == itemGroup)
                && (wanted.Length == 0 || row.Name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0);
            row.Root.SetActive(show);
            if (show)
            {
                ((RectTransform)row.Root.transform).anchoredPosition = new Vector2(shown % ItemColumns * (ItemWidth + 8f), -(shown / ItemColumns) * (ItemHeight + 6f));
                shown++;
            }
        }

        itemContent.sizeDelta = new Vector2(itemContent.sizeDelta.x, Mathf.CeilToInt(shown / (float)ItemColumns) * (ItemHeight + 6f));
    }

    private void BuildRaid(Transform page, UIStyle style)
    {
        raidState = Label("State", page, Margin, 8f, Width - Margin * 2f, 30f, 20f, style.Text);
        Title("Next run", page, 44f, style);
        float y = 44f + HeadStep;

        // The kind of run: every mood the raids' layout rules know, by name, and the shapes and sizes.
        var moods = new List<string> { null };
        foreach (RaidDefinition raid in CheatSettings.Current.Raids)
        {
            if (raid == null || raid.LayoutRules == null)
            {
                continue;
            }

            foreach (RaidMapMood mood in raid.LayoutRules.Moods)
            {
                if (mood != null && !moods.Contains(mood.name))
                {
                    moods.Add(mood.name);
                }
            }
        }

        if (moods.Count > 1)
        {
            const int perRow = 7;
            for (int i = 0; i < moods.Count; i++)
            {
                string name = moods[i];
                Choice(page, name ?? "Any type", name == null ? "The run rolls its own type." : $"The next run is {name}.",
                    TileX(i, perRow), y + i / perRow * RowStep, TileWidth(perRow), () => raidMood == name, () => raidMood = name);
            }

            y += Mathf.CeilToInt(moods.Count / (float)perRow) * RowStep;
            const int choices = 8;
            Choice(page, "Any shape", "The run rolls its own shape.", TileX(0, choices), y, TileWidth(choices), () => raidShape == null, () => raidShape = null);
            for (int i = 0; i < ShapeNames.Length; i++)
            {
                var shape = (RaidLayoutShape)i;
                Choice(page, ShapeNames[i], $"The next run's map is a {ShapeNames[i]}.", TileX(i + 1, choices), y, TileWidth(choices), () => raidShape == shape, () => raidShape = shape);
            }

            Choice(page, "Type's size", "As large as its type makes it.", TileX(5, choices), y, TileWidth(choices), () => raidLarge == null, () => raidLarge = null);
            Choice(page, "Normal", "A normal-sized map.", TileX(6, choices), y, TileWidth(choices), () => raidLarge == false, () => raidLarge = false);
            Choice(page, "Large", "A large map.", TileX(7, choices), y, TileWidth(choices), () => raidLarge == true, () => raidLarge = true);
            y += RowStep;
        }

        // The raids as their paintings: point at one to see it, press to go.
        var raids = new List<RaidDefinition>();
        foreach (RaidDefinition raid in CheatSettings.Current.Raids)
        {
            // Those without a scene are planned, not yet there to go to.
            if (raid != null && !string.IsNullOrEmpty(raid.SceneName))
            {
                raids.Add(raid);
            }
        }

        const float cardWidth = 170f;
        const float pictureHeight = 96f;
        for (int i = 0; i < raids.Count; i++)
        {
            RaidDefinition chosen = raids[i];
            var card = new KitPictureCard(page, chosen.name, cardWidth, pictureHeight, 1, 16f, null, null);
            card.Root.anchoredPosition = new Vector2(Margin + i * (cardWidth + Gap), -(y + 6f));
            card.ShowPainting(chosen.PlaceArtwork);
            card.SetName(chosen.DisplayName);
            AddPress(card.Root.gameObject, () => StartRaid(chosen));
            HoverTips.Add(card.Root.gameObject, () => new HoverTips.Tip(chosen.DisplayName, "Start this raid now, as the run chosen above."));
        }

        y += pictureHeight + 40f;
        Title("In a raid", page, y, style);
        y += HeadStep;
        (string icon, string label, string tip, Func<string> run, bool closes)[] inRaid =
        {
            ("Return", "Extract", "Extract now.", Cheats.ExtractFromRaid, true),
            ("Skull", "Fail it", "End the raid as a loss, as dying does.", Cheats.FailRaid, true),
            ("Hourglass", "+5 minutes", "Five more minutes on the clock.", () => Cheats.AddRaidTime(RaidMinutes), false),
            ("Hourglass", "10 s left", "Ten seconds left on the clock.", () => Cheats.EndRaidClock(EndClockSeconds), true),
            ("Eye", "Reveal map", "Uncover the whole map.", Cheats.RevealMap, false),
            ("Path", "Nearest exit", "Go to the nearest exit.", GoToExit, true),
        };
        for (int i = 0; i < inRaid.Length; i++)
        {
            var a = inRaid[i];
            Action(page, a.icon, a.label, a.tip, TileX(i, Columns), y + i / Columns * RowStep, TileWidth(Columns), a.run, a.closes);
        }
    }

    private static void AddPress(GameObject target, Action pressed)
    {
        var button = target.AddComponent<Button>();
        button.targetGraphic = target.GetComponent<Graphic>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => pressed());
    }

    // The mood, shape, size and seed of the run under way, for a report of what was tested.
    private static string RunKind(RaidSession session)
    {
        RaidLayoutRules rules = session.Definition.LayoutRules;
        if (rules == null)
        {
            return "";
        }

        (RaidShapeRule shape, RaidMapMood mood) = RaidLayoutPlanner.Choose(rules, session.Seed);
        return $" ({mood.name}, {shape.shape}, {(session.IsLarge ? "large" : "normal")}, seed {session.Seed})";
    }

    private void StartRaid(RaidDefinition raid)
    {
        // Closed first: a raid loads a new scene, and this window goes with the old one.
        window.Close();
        if (!Cheats.StartRaid(raid, out string result, raidMood, raidShape, raidLarge))
        {
            GameMessages.Post(result, MessageKind.Warning);
        }
    }

    private static string GoToExit()
    {
        ExtractionPoint nearest = null;
        Vector3 from = Player.Current != null ? Player.Current.transform.position : Vector3.zero;
        foreach (ExtractionPoint exit in ExtractionPoint.Active)
        {
            if (nearest == null || (exit.transform.position - from).sqrMagnitude < (nearest.transform.position - from).sqrMagnitude)
            {
                nearest = exit;
            }
        }

        return nearest != null ? Cheats.GoTo(nearest.transform.position, nearest.DisplayName) : "There is no exit here.";
    }

    private void BuildSpawn(Transform page, UIStyle style)
    {
        float x = Margin;
        foreach (int value in Counts)
        {
            int chosen = value;
            Choice(page, $"×{value}", $"{value} at a time.", x, 4f, 110f, () => spawnCount == chosen, () => spawnCount = chosen);
            x += 118f;
        }

        Action(page, "Skull", "Kill nearby", "Kill everything nearby.", Width - Margin - 220f, 4f, 220f, Cheats.KillNearby);
        Title("Point at one to see it · they appear in front of you when you close this", page, 62f, style);

        // The creatures as their portraits, in a list that shows it scrolls.
        RectTransform grid = ScrollList(page, "Creatures", 96f, PageHeight - 100f);
        const int columns = 7;
        // Square: the portraits are.
        const float cardWidth = 148f;
        const float pictureHeight = 148f;
        int index = 0;
        float cardHeight = 0f;
        foreach (MonsterDefinition creature in CheatSettings.Current.Creatures)
        {
            if (creature == null || creature.Prefab == null)
            {
                continue;
            }

            MonsterDefinition chosen = creature;
            var card = new KitPictureCard(grid, creature.name, cardWidth, pictureHeight, 2, 15f, null, null);
            cardHeight = card.Height;
            card.Root.anchoredPosition = new Vector2(index % columns * (cardWidth + 8f), -(index / columns) * (card.Height + 10f));
            card.ShowPicture(creature.Portrait, "Skull");
            card.SetName(creature.DisplayName);
            AddPress(card.Root.gameObject, () =>
            {
                int made = Cheats.Spawn(chosen.Prefab, spawnCount, SpawnDistance).Count;
                Say(made > 0 ? $"{made} {chosen.DisplayName}" : "There is no player here.");
            });
            HoverTips.Add(card.Root.gameObject, () => new HoverTips.Tip(chosen.DisplayName, $"Spawn {spawnCount} in front of you.", chosen.Portrait));
            index++;
        }

        grid.sizeDelta = new Vector2(grid.sizeDelta.x, Mathf.CeilToInt(index / (float)columns) * (cardHeight + 10f));
    }

    // The player's animals (BeastCheats): reach each one's states quickly.
    private void BuildAnimals(Transform page, UIStyle style)
    {
        BeastSettings beasts = BeastSettings.Current;
        Title("Horses", page, 8f, style);
        float y = Actions(page, 8f + HeadStep,
            ("HorseHead", "Wild horse", "A wild horse a little way ahead.", Cheats.WildHorse),
            ("HorseHead", "Wild herd", "A wild herd round its lead stallion, ahead.", BeastCheats.WildHerd),
            ("Skull", "Toxic horse", "The bog's toxic horse a little way ahead, whatever the hour.", Cheats.ToxicHorse),
            ("Saddle", "Horse kit", "A lasso, 8 barley and a hide saddle.", Cheats.HorseKit),
            ("Bond", "Horses' bond", "Your horses nearby at full bond.", Cheats.BondHorses),
            ("Cross", "Lose a horse", "Your nearest horse goes on the lost list: a raid's rumour may find it.", BeastCheats.LoseHorse)) + 8f;

        Title("Raven", page, y, style);
        y = Actions(page, y + HeadStep,
            ("Eye", "Court it", "The one-eyed raven, not yet yours, waits in front of you for a share (have food).", BeastCheats.RavenVisit),
            ("Eye", "Tamed", "Your raven, just tamed: flights only.", () => BeastCheats.Raven(beasts.BondWhenTamed)),
            ("Coin", "Keen Eye", $"Your raven at bond {beasts.KeenEyeBond:0}: caches glint.", () => BeastCheats.Raven(beasts.KeenEyeBond)),
            ("Eye", "Watch", $"Your raven at bond {beasts.WatchBond:0}: it calls what's behind you.", () => BeastCheats.Raven(beasts.WatchBond)),
            ("Sword", "Dive", $"Your raven at bond {beasts.DiveBond:0}: everything, the dive too.", () => BeastCheats.Raven(beasts.DiveBond)),
            ("Hourglass", "Rested", "Your raven can fly at once.", BeastCheats.RavenRested)) + 8f;

        Title("Hound", page, y, style);
        y = Actions(page, y + HeadStep,
            ("Heart", "A pup", "A wolf pup of the Haven's (it grows up over raids).", BeastCheats.Pup),
            ("Bags", "Fetch", $"A grown hound at bond {beasts.FetchBond:0}: fetch.", () => BeastCheats.Hound(beasts.FetchBond)),
            ("Path", "Track", $"A grown hound at bond {beasts.TrackBond:0}: fetch and track.", () => BeastCheats.Hound(beasts.TrackBond)),
            ("Sword", "Hold", $"A grown hound at bond {beasts.HoldBond:0}: fetch, track and hold.", () => BeastCheats.Hound(beasts.HoldBond)),
            ("Heart", "Faithful", $"A grown hound at bond {beasts.HoundFaithfulBond:0}: faithful too.", () => BeastCheats.Hound(beasts.HoundFaithfulBond)),
            ("Cross", "Hound down", "Your hound lies hurt where it stands.", BeastCheats.HoundDown),
            ("Cross", "Lose hound", "Your hound goes on the lost list: a raid's rumour may find it.", BeastCheats.LoseHound)) + 8f;

        Title("All", page, y, style);
        Actions(page, y + HeadStep, ("Bond", "Full bond", "Every animal of yours at full bond.", BeastCheats.FullBond));
    }

    // The people's states a playtest must reach quickly (PeopleCheats).
    private void BuildPeople(Transform page, UIStyle style)
    {
        Title("Your people", page, 8f, style);
        Actions(page, 8f + HeadStep,
            ("Star", "Inspire all", "Everyone inspired now.", PeopleCheats.InspireEveryone),
            ("Sun", "Morning now", "A people's morning now.", PeopleCheats.MorningNow),
            ("Stats", "+10 job levels", "+10 levels in each one's job skill.", () => PeopleCheats.JobLevels(10)),
            ("Heart", "A passion each", "A passion to grow for each.", PeopleCheats.PickEach),
            ("Bond", "Bond +3", "Bond +3 for each: to Trusted.", () => PeopleCheats.BondEach(3f)),
            ("Bond", "Bond +8", "Bond +8 for each: to Sworn, both calling picks.", () => PeopleCheats.BondEach(8f)),
            ("Star", "Oathbound", "Each one's stand opens.", PeopleCheats.OathEach),
            ("Bond", "Rank lines again", "Each says the lines of the ranks they hold again.", PeopleCheats.RankLinesAgain),
            ("Book", "A small scene", "A small scene as soon as may be.", PeopleCheats.SceneSoon),
            ("Bond", "Friends & rivals", "Friends become Friends, frictions Rivals.", PeopleCheats.Extremes),
            ("Heart", "Heal marks", "Heal every hard mark.", PeopleCheats.HealEveryMark),
            ("Cross", "Old Wound", "Everyone: Old Wound.", () => PeopleCheats.MarkEach("old_wound")),
            ("Skull", "Troll-wary", "Everyone: Troll-wary.", () => PeopleCheats.MarkEach("troll_wary")),
            ("Book", "Lore +10", "+10 kills of every creature (lore).", () => PeopleCheats.LoreEach(10)),
            ("Spark", "Signature ready", "The companion's signature ready now.", PeopleCheats.SignatureReady));
    }

    private void BuildWorld(Transform page, UIStyle style)
    {
        Title("Time of day", page, 8f, style);
        float y = 8f + HeadStep;
        for (int i = 0; i < Hours.Length; i++)
        {
            float hour = Hours[i].Hour;
            Action(page, i == 3 ? "Lantern" : "Sun", Hours[i].Name, $"Set the hour to {Hours[i].Name.ToLowerInvariant()}.", TileX(i, Hours.Length), y, TileWidth(Hours.Length), () => Cheats.SetHour(hour));
        }

        y += RowStep + 8f;
        Title("Weather", page, y, style);
        y += HeadStep;
        IReadOnlyList<WeatherDefinition> weathers = CheatSettings.Current.Weathers;
        int shown = 0;
        for (int i = 0; i < weathers.Count; i++)
        {
            WeatherDefinition weather = weathers[i];
            if (weather == null)
            {
                continue;
            }

            string icon = weather.name.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) >= 0 ? "Snowflake"
                : weather.name.IndexOf("Rain", StringComparison.OrdinalIgnoreCase) >= 0 || weather.name.IndexOf("Storm", StringComparison.OrdinalIgnoreCase) >= 0 ? "Drop" : "Sun";
            Action(page, icon, weather.name, $"Set the weather: {weather.name}.", TileX(shown, Columns), y + shown / Columns * RowStep, TileWidth(Columns), () => Cheats.SetWeather(weather));
            shown++;
        }

        y += Mathf.CeilToInt(shown / (float)Columns) * RowStep + 8f;
        Title("Safe Haven and the story", page, y, style);
        y += HeadStep;
        (string icon, string label, string tip, Func<string> run, bool closes)[] story =
        {
            ("Hammer", "Finish building", "Finish all construction.", Cheats.FinishBuildings, false),
            ("Hammer", "Finish crafting", "Finish all crafting.", Cheats.FinishCrafts, false),
            ("House", "Everyone home", "Bring everyone of the expedition home.", BringEveryoneHome, false),
            ("Star", "Finish quests", "Complete the quests under way.", Cheats.CompleteActiveQuests, false),
            ("Flag", "Ward breach", "Start a ward breach.", Cheats.BeginBreach, true),
            ("Skull", "Corruption", "Corruption creeps in.", Cheats.BeginCorruption, true),
        };
        for (int i = 0; i < story.Length; i++)
        {
            var a = story[i];
            Action(page, a.icon, a.label, a.tip, TileX(i, Columns), y + i / Columns * RowStep, TileWidth(Columns), a.run, a.closes);
        }
    }

    private static string BringEveryoneHome()
    {
        int home = 0;
        foreach (ResidentDefinition person in HavenSettings.Current.Expedition)
        {
            if (person != null && !GameSession.Here.HasResident(person))
            {
                Cheats.BringHome(person);
                home++;
            }
        }

        return home > 0 ? $"{home} came home." : "Everyone is already home.";
    }
}
