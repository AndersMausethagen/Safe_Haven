using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Shows the whole painted and explored world map, with where the player's quests are and who has quests for them, each
/// in the colour of its quest's rank. Where the scene has a WorldAtlas (the Haven) its regions are drawn with their borders and
/// names, and the named places the player has found (PlaceDiscovery) with theirs. The wheel looks closer (WorldMapView). M opens and closes
/// it; Escape also returns to play.</summary>
public sealed class WorldMapHud : MonoBehaviour
{
    private static readonly int ExploredId = Shader.PropertyToID("_Explored");
    private static readonly int PaperId = Shader.PropertyToID("_Paper");
    private static readonly int GrainId = Shader.PropertyToID("_Grain");
    private static readonly int BordersId = Shader.PropertyToID("_Borders");
    private static readonly int BordersRectId = Shader.PropertyToID("_BordersRect");
    private static readonly int AspectId = Shader.PropertyToID("_Aspect");
    private static readonly int ViewId = Shader.PropertyToID("_View");
    private const float LabelCrowd = 60f;
    private const float LabelWide = 300f;

    private const string UsedOnARaidKey = "WorldMap.UsedOnARaid";

    private Rect area;
    // The part of it shown: the wheel (a pad's right stick) looks closer where the pointer is, the middle button drags it.
    private WorldMapView view;
    private RectMask2D mask;
    private Vector2? draggedFrom;
    private RectTransform canvasRect;
    private RectTransform mapRect;
    private readonly System.Collections.Generic.List<Image> areas = new System.Collections.Generic.List<Image>();
    private static Sprite softDisc;
    private RawImage mapImage;
    private Material material;
    private Texture2D map;
    private bool ownsMap;
    private TMP_Text playerMarker;
    private TMP_Text titleLabel;
    private TMP_Text help;
    private RectTransform titleMark;
    private bool suspendedGameplay;
    private int writtenSeconds = -1;

    private sealed class QuestMark
    {
        public RectTransform Root;
        public Image Icon;
        public TMP_Text Label;
    }

    private readonly System.Collections.Generic.List<QuestMark> questMarks = new System.Collections.Generic.List<QuestMark>();
    // The atlas's regions and places, when the scene has one.
    private WorldAtlas atlas;
    private Texture2D borders;
    private readonly System.Collections.Generic.List<TMP_Text> regionLabels = new System.Collections.Generic.List<TMP_Text>();
    private readonly System.Collections.Generic.List<(WorldAtlas.Place place, RectTransform root)> placeMarks =
        new System.Collections.Generic.List<(WorldAtlas.Place, RectTransform)>();
    // The map is a parchment sheet now (World Map shader): names and marks are written on it in charcoal and ink.
    private static readonly Color BorderColour = new Color(1f, 1f, 1f, 1f);
    private static readonly Color RegionColour = new Color(0.19f, 0.15f, 0.115f, 0.82f);
    private static readonly Color PlaceColour = new Color(0.30f, 0.17f, 0.09f, 1f);
    // Seen from a lookout, not yet walked to: the same ink, faded (Docs/HavenExplorationReview_2026-11-19.md §1).
    private static readonly Color SeenColour = new Color(0.30f, 0.26f, 0.22f, 0.55f);
    private static readonly Color PlayerColour = new Color(0.62f, 0.14f, 0.09f, 1f);
    private const float PlaceLabelWide = 150f;
    private const float PlaceLabelHigh = 17f;
    private readonly System.Collections.Generic.List<Vector2> placed = new System.Collections.Generic.List<Vector2>();
    private readonly System.Collections.Generic.List<(string region, RectTransform root)> stoneMarks =
        new System.Collections.Generic.List<(string, RectTransform)>();
    private readonly System.Collections.Generic.List<Vector3> marked = new System.Collections.Generic.List<Vector3>();

    // Each kind of mark on a layer of its own, which the legend turns off and on (redesign R7); the player's pins on theirs (F5).
    private RectTransform marksLayer;
    private RectTransform placesLayer;
    private RectTransform stonesLayer;
    private RectTransform regionsLayer;
    private RectTransform pinsLayer;
    private WorldMapLegend legend;
    private readonly System.Collections.Generic.List<Image> pinMarks = new System.Collections.Generic.List<Image>();
    private int writtenPins = -1;

    public static WorldMapHud Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;
    public static bool IsOpen => Current != null;

    /// <summary>The player has opened the map on a raid, so the HUD needn't tell them what is on it. Remembered between sessions.</summary>
    public static bool UsedOnARaid => PlayerPrefs.GetInt(UsedOnARaidKey, 0) == 1;

    /// <summary>Closes the map now, a note being typed kept as it stands (a cinematic, which can't wait for the typing).</summary>
    public static void CloseNow()
    {
        if (Current == null)
        {
            return;
        }

        if (Current.pinNote != null)
        {
            Current.pinNote.Finish();
        }

        Current.Close();
    }

    public static void Toggle()
    {
        if (Current != null)
        {
            if (Current.pinNote == null || !Current.pinNote.Holds)
            {
                Current.Close();
            }

            return;
        }

        if (GamePause.IsPaused || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen))
        {
            return;
        }

        if (!MinimapMap.TryGetArea(out Rect area))
        {
            GameMessages.Post("There is no world map in this area.", MessageKind.Warning);
            return;
        }

        MinimapSettings settings = MinimapSettings.Current;
        if (settings == null)
        {
            Debug.LogError("WorldMapHud requires MinimapSettings.");
            return;
        }

        var root = new GameObject("World Map", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;
        UIRoot.ConfigureScaler(root.GetComponent<CanvasScaler>());
        WorldMapHud hud = root.AddComponent<WorldMapHud>();
        hud.Build(area, settings);
        hud.Open();
    }

    private void OnEnable()
    {
        Current = this;
        GameInput.Cancel.performed += OnCancel;
        GameInput.KeysChanged += WriteHelp;
    }

    private void OnDisable()
    {
        GameInput.Cancel.performed -= OnCancel;
        GameInput.KeysChanged -= WriteHelp;
    }

    // The line along the bottom names the keys that close the map, so it follows the device in use.
    private void WriteHelp()
    {
        if (help == null)
        {
            return;
        }

        string mapKey = GameInput.KeyLabel(GameInput.WorldMap);
        // What each mark is, the legend down the right side says in pictures (it was this line's first half); the keys stay here.
        help.text = (GameSession.Progress.Beasts.raven.tamed ? "Click: send your raven there  •  " : "") + "Right-click: pin  •  Wheel: look closer  •  "
            + (string.IsNullOrEmpty(mapKey) ? "" : mapKey + " or ") + GameInput.Keys("{key:Back} to return");
    }

    private void OnDestroy()
    {
        if (suspendedGameplay)
        {
            GameInput.ResumeGameplay(this);
            suspendedGameplay = false;
        }

        if (map != null && ownsMap)
        {
            Destroy(map);
        }

        if (borders != null)
        {
            Destroy(borders);
        }

        if (material != null)
        {
            Destroy(material);
        }

        if (Current == this)
        {
            Current = null;
        }
    }

    private void Build(Rect worldArea, MinimapSettings settings)
    {
        area = worldArea;
        view = new WorldMapView(area, Player.Current != null ? Flat(Player.Current.transform.position) : area.center);
        canvasRect = (RectTransform)transform;
        CanvasGroup group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = true;
        group.interactable = false;

        RectTransform backdrop = Rect("Backdrop", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image backing = backdrop.gameObject.AddComponent<Image>();
        backing.color = new Color(0.025f, 0.022f, 0.02f, 1f);
        backing.raycastTarget = true;

        RectTransform titleRect = Rect("Title", transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(420f, 48f), new Vector2(0f, -42f));
        TMP_Text title = titleRect.gameObject.AddComponent<TextMeshProUGUI>();
        title.text = "World Map";
        title.fontSize = 32f;
        title.alignment = TextAlignmentOptions.Center;
        UIStyle.Current.Title(title);
        title.color = UIStyle.Current.AccentFor(RaidDirector.Current != null);
        title.raycastTarget = false;
        titleLabel = title;
        Image hearthmark = HearthlineArt.AddIcon(transform, "Hearthmark", UIStyle.Current.Hearthmark, new Vector2(0.5f, 1f),
            Vector2.one * 34f, new Vector2(-115f, -42f), title.color);
        if (hearthmark != null)
        {
            titleMark = hearthmark.rectTransform;
        }

        RectTransform helpRect = Rect("Help", transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(1100f, 34f), new Vector2(0f, 34f));
        help = helpRect.gameObject.AddComponent<TextMeshProUGUI>();
        WriteHelp();
        help.fontSize = 18f;
        help.alignment = TextAlignmentOptions.Center;
        help.color = UIStyle.Current.Muted;
        help.raycastTarget = false;

        mapRect = Rect("Map", transform, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
        mapImage = mapRect.gameObject.AddComponent<RawImage>();
        mapImage.color = Color.white;
        mapImage.raycastTarget = false;
        // What lies outside a closer look is cut off at the sheet's edge; the whole world's marks may reach over it, as they always did.
        mask = mapRect.gameObject.AddComponent<RectMask2D>();
        mask.enabled = false;
        regionsLayer = Rect("Regions", mapRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        stonesLayer = Rect("Stones", mapRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        placesLayer = Rect("Places", mapRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        marksLayer = Rect("Marks", mapRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        pinsLayer = Rect("Pins", mapRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        legend = new WorldMapLegend(transform, RaidDirector.Current != null);
        pinNote = new WorldMapPinNote(mapRect);

        Shader shader = settings.WorldMapShader;
        if (shader == null)
        {
            Debug.LogError("MinimapSettings has no World Map shader: assign Safe Haven/UI/World Map.", this);
            Destroy(gameObject);
            return;
        }

        material = new Material(shader);
        material.SetTexture(PaperId, settings.WorldMapPaper != null ? settings.WorldMapPaper : Texture2D.whiteTexture);
        material.SetTexture(GrainId, settings.WorldMapGrain != null ? settings.WorldMapGrain : Texture2D.grayTexture);
        material.SetTexture(BordersId, Texture2D.blackTexture);
        mapImage.material = material;

        BuildAtlas();

        RectTransform marker = Rect("Player", mapRect, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(28f, 28f), Vector2.zero);
        playerMarker = marker.gameObject.AddComponent<TextMeshProUGUI>();
        playerMarker.text = "▲";
        playerMarker.fontSize = 26f;
        playerMarker.alignment = TextAlignmentOptions.Center;
        // Red ink: it is the one mark that moves, and amber is lost on the parchment.
        playerMarker.color = PlayerColour;
        playerMarker.raycastTarget = false;

        // The minimap has already painted this scene's ground: showing it is instant. Painting again only without one.
        Texture2D painted = MinimapHud.Current != null ? MinimapHud.Current.PaintedMapFor(area) : null;
        if (painted != null)
        {
            map = painted;
            mapImage.texture = map;
        }
        else
        {
            StartCoroutine(Paint(area, settings));
        }
    }

    private void Open()
    {
        gameObject.SetActive(true);
        WriteHelp();
        if (RaidDirector.Current != null)
        {
            try
            {
                PlayerPrefs.SetInt(UsedOnARaidKey, 1);
            }
            catch (PlayerPrefsException exception)
            {
                Debug.LogWarning(exception.Message);
            }
        }

        // M stays live while the rest of play waits, so the key that opened the map also closes it: kept by the suspension itself.
        GameInput.SuspendGameplay(this, keep: GameInput.WorldMap);
        suspendedGameplay = true;
    }

    private void Close()
    {
        Destroy(gameObject);
    }

    private IEnumerator Paint(Rect worldArea, MinimapSettings settings)
    {
        yield return MinimapMap.Paint(worldArea, settings, finished =>
        {
            map = finished;
            ownsMap = true;
            mapImage.texture = map;
        });
    }

    private void LateUpdate()
    {
        if (canvasRect == null || mapRect == null || material == null)
        {
            return;
        }

        // Centred, clear of the legend on the right: moved left of the middle only on a narrow screen.
        Vector2 canvasSize = canvasRect.rect.size;
        Vector2 available = new Vector2(Mathf.Min(canvasSize.x * 0.78f, canvasSize.x - LegendRoom - 40f), canvasSize.y * 0.78f);
        float aspect = area.width / Mathf.Max(0.01f, area.height);
        float width = available.x;
        float height = width / aspect;
        if (height > available.y)
        {
            height = available.y;
            width = height * aspect;
        }

        mapRect.sizeDelta = new Vector2(width, height);
        mapRect.anchoredPosition = new Vector2(Mathf.Min(0f, canvasSize.x * 0.5f - LegendRoom - width * 0.5f), 0f);
        material.SetFloat(AspectId, width / Mathf.Max(1f, height));
        LookCloser();
        if (pinNote != null && pinNote.Holds)
        {
            if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame))
            {
                pinNote.Finish();
            }
        }
        else
        {
            if (!ClickLegend() && !EditPinOnClick(width, height))
            {
                SendRavenOnClick();
            }

            PinOnRightClick(width, height);
        }
        // The raid doesn't stop for the map, and the map covers the clock.
        if (RaidDirector.Current != null)
        {
            // Written again once a second, as the clock turns.
            int seconds = Mathf.CeilToInt(RaidDirector.Current.Session.TimeRemaining);
            if (seconds != writtenSeconds)
            {
                writtenSeconds = seconds;
                titleLabel.text = $"World Map  ·  {RaidStats.FormatTime(RaidDirector.Current.Session.TimeRemaining)}";
            }
        }

        if (titleMark != null)
        {
            Vector2 position = titleMark.anchoredPosition;
            position.x = -(titleLabel.preferredWidth + titleMark.rect.width) * 0.5f - 18f;
            titleMark.anchoredPosition = position;
        }

        ExplorationMap exploration = ExplorationMap.Current;
        material.SetTexture(ExploredId, exploration != null ? exploration.Texture : Texture2D.whiteTexture);
        PlaceAtlas(width, height);
        PlaceQuestMarks(width, height);
        PlaceRaven(width, height);
        PlacePins(width, height);
        ShowLayers();

        Player player = Player.Current;
        if (player == null)
        {
            playerMarker.gameObject.SetActive(false);
            return;
        }

        playerMarker.rectTransform.anchoredPosition = OnSheet(Flat(player.transform.position), width, height);
        playerMarker.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -player.transform.eulerAngles.y);
        playerMarker.gameObject.SetActive(true);
    }

    // Where the quests want the player, then who else has a quest for them, unless a waypoint already marks them.
    private void PlaceQuestMarks(float width, float height)
    {
        QuestLog log = QuestManager.Current != null ? QuestManager.Current.Log : GameSession.Quests;
        QuestMarkerSettings settings = QuestMarkerSettings.Current;
        int used = PlaceRaidMarks(width, height);
        // Home and how far it is, at the Haven's heart.
        if (Place.InAHaven && Player.Current != null)
        {
            Vector3 home = HomePortal.Current.transform.position;
            Vector3 flat = home - Player.Current.transform.position;
            flat.y = 0f;
            string name = Place.InFriendsHaven ? "Their portal" : "Home";
            ShowMark(used++, home, UIStyle.Current.AccentBright, UIStyle.Current.Icon("House"), $"{name}  {Mathf.RoundToInt(flat.magnitude / 10f) * 10} m", width, height);
        }

        // The player's own horses, by name.
        foreach (Horse horse in Horse.All)
        {
            if (horse != null && horse.IsTamed && horse.IsAlive && horse.Rider == null)
            {
                ShowMark(used++, horse.transform.position, UIStyle.Current.Accent, null, horse.HorseName, width, height);
            }
            else if (horse != null && horse.IsWild && horse.IsAlive && horse.Sighted)
            {
                ShowMark(used++, horse.transform.position, UIStyle.Current.Info, null, "A wild horse", width, height);
            }
        }

        marked.Clear();
        foreach (QuestWaypoint waypoint in QuestWaypoint.Active)
        {
            if (waypoint != null && waypoint.Quest != null && waypoint.IsWanted(log) && !waypoint.RepeatsAnEarlier(log))
            {
                marked.Add(waypoint.transform.position);
                ShowMark(used++, waypoint.transform.position, settings.RankColor(waypoint.Quest.Rank), UIStyle.Current.QuestMark,
                    QuestLabel(waypoint.Label, waypoint.Quest.Rank), width, height);
            }
        }

        foreach (QuestGiver giver in QuestGiver.Active)
        {
            if (giver == null || giver.ShownQuest == null || marked.Exists(p => (p - giver.transform.position).sqrMagnitude < 9f)
                || (giver.ShownState != QuestGiverState.Available && giver.ShownState != QuestGiverState.ReadyToTurnIn))
            {
                continue;
            }

            ShowMark(used++, giver.transform.position, settings.RankColor(giver.ShownQuest.Rank), UIStyle.Current.QuestMark,
                QuestLabel(giver.DisplayName, giver.ShownQuest.Rank), width, height);
        }

        for (int i = used; i < questMarks.Count; i++)
        {
            questMarks[i].Root.gameObject.SetActive(false);
        }
    }

    // Everything the HUD no longer lists: every exit and how it stands, what rumours point to (roughly) and open events.
    private int PlaceRaidMarks(float width, float height)
    {
        RaidDirector director = RaidDirector.Current;
        Player player = Player.Current;
        if (director == null || player == null)
        {
            return 0;
        }

        UIStyle style = UIStyle.Current;
        int used = 0;
        foreach (ExtractionPoint exit in ExtractionPoint.Active)
        {
            ExtractionStatus status = exit.Status;
            Color colour = status == ExtractionStatus.Open ? style.Good : status == ExtractionStatus.Closed ? style.Danger : style.Muted;
            ShowMark(used++, exit.transform.position, colour, style.ExitMark,
                RaidHudText.MapLabel(exit.DisplayName, status, exit.SecondsUntilChange, exit.CostText), width, height);
        }

        if (!director.TryGetComponent(out RaidEventDirector events))
        {
            return used;
        }

        Vector3 from = player.transform.position;
        int areaCount = 0;
        foreach (RaidEventSite site in events.PinnedSites)
        {
            if (site != null && !site.IsResolved)
            {
                ShowMark(used++, site.MarkFrom(from), style.Accent, style.RumourMark,
                    RaidHudText.RumourLabel(site.DisplayName, site.PlaceName), width, height);
                // Until it is found, the rumour's whole square is shaded: somewhere in here, not a spot to walk to (the user,
                // 2026-11-15: "a rescue raid should show the vicinity or area where the NPC is").
                if (!site.IsFoundFrom(from))
                {
                    ShowArea(areaCount++, RumourWay.RoughSpot(site.transform.position), RumourWay.RoughRadius, style.Accent, width, height);
                }
            }
        }

        for (int i = areaCount; i < areas.Count; i++)
        {
            areas[i].gameObject.SetActive(false);
        }

        foreach (RaidEventSite site in events.OpenSites)
        {
            if (site != null && !site.IsResolved)
            {
                ShowMark(used++, site.transform.position, style.Text, style.EventMark, site.DisplayName, width, height);
            }
        }

        // A standing site (a bridge's toll) is part of the place, not a rumour: marked once the player has come upon it.
        foreach (RaidEventSite site in events.StandingSites)
        {
            if (site != null && !site.IsResolved && site.IsFoundFrom(from))
            {
                ShowMark(used++, site.transform.position, style.Text, style.EventMark, site.DisplayName, width, height);
            }
        }

        return used;
    }

    public static string QuestLabel(string label, QuestRank rank) => $"{label} ({QuestMarkerSettings.RankName(rank)})";

    // A soft disc on the map, <paramref name="radius"/> metres round <paramref name="centre"/>, under the marks.
    private void ShowArea(int index, Vector3 centre, float radius, Color colour, float width, float height)
    {
        if (index == areas.Count)
        {
            RectTransform rect = Rect("Search Area", marksLayer, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = SoftDisc();
            image.raycastTarget = false;
            areas.Add(image);
        }

        Image area = areas[index];
        area.gameObject.SetActive(true);
        area.transform.SetSiblingIndex(0);
        var rectTransform = (RectTransform)area.transform;
        rectTransform.anchoredPosition = OnMap(Flat(centre), width, height);
        rectTransform.sizeDelta = new Vector2(2f * radius / view.Shown.width * width, 2f * radius / view.Shown.height * height);
        area.color = new Color(colour.r, colour.g, colour.b, 0.6f);
    }

    // A disc with a firm rim fading to a light middle, made once.
    private static Sprite SoftDisc()
    {
        if (softDisc != null)
        {
            return softDisc;
        }

        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Search Area", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                float rim = Mathf.Clamp01(1f - Mathf.Abs(r - 0.94f) / 0.05f);
                float fill = r < 0.97f ? 0.35f : 0f;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Max(rim, fill) * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        softDisc = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f);
        softDisc.hideFlags = HideFlags.DontSave;
        return softDisc;
    }

    private void ShowMark(int index, Vector3 position, Color colour, Sprite sprite, string label, float width, float height)
    {
        if (index == questMarks.Count)
        {
            RectTransform root = Rect("Map Mark", marksLayer, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
            RectTransform shape = Rect("Icon", root, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(22f, 22f), Vector2.zero);
            var image = shape.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            var outline = shape.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1f, -1f);
            RectTransform words = Rect("Label", root, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(300f, 28f), new Vector2(0f, -24f));
            var text = words.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyle.Current.OnWorld(text);
            text.fontSize = 18f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            questMarks.Add(new QuestMark { Root = root, Icon = image, Label = text });
            playerMarker.transform.SetAsLastSibling();
        }

        QuestMark mark = questMarks[index];
        mark.Root.gameObject.SetActive(true);
        mark.Root.anchoredPosition = OnSheet(Flat(position), width, height);
        mark.Icon.sprite = sprite;
        mark.Icon.color = colour;
        mark.Label.color = colour;
        mark.Label.text = label;
        // Held at the sheet's edge for a place that lies past it: only the picture, its name would be cut.
        mark.Label.enabled = !view.IsClose || OnView(Flat(position));
        // Names that would print over each other stack instead: they are wide and low.
        int under = 0;
        for (int i = 0; i < index; i++)
        {
            Vector2 apart = questMarks[i].Root.anchoredPosition - mark.Root.anchoredPosition;
            if (questMarks[i].Label.enabled && Mathf.Abs(apart.x) < LabelWide && Mathf.Abs(apart.y) < LabelCrowd)
            {
                under++;
            }
        }

        mark.Label.rectTransform.anchoredPosition = new Vector2(0f, -24f - under * 20f);
    }

    // The regions' borders as one picture over the map (a line wherever a cell's region differs from the one east or north of it),
    // a name for each region, and a mark for every place: hidden until it is found.
    private void BuildAtlas()
    {
        atlas = WorldAtlas.For(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        if (atlas == null || atlas.GridSize <= 0)
        {
            atlas = null;
            return;
        }

        int size = atlas.GridSize;
        borders = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Region Borders" };
        var pixels = new Color32[size * size];
        Color32 line = BorderColour;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                byte here = atlas.RegionAtCell(x, y);
                bool edge = (x + 1 < size && atlas.RegionAtCell(x + 1, y) != here) || (y + 1 < size && atlas.RegionAtCell(x, y + 1) != here);
                pixels[y * size + x] = edge ? line : new Color32(0, 0, 0, 0);
            }
        }

        borders.SetPixels32(pixels);
        borders.Apply();
        // Drawn by the map's shader, in charcoal. The map shows the scene's area; the atlas covers its own (the same
        // terrain): the part of it under the map.
        Rect covered = atlas.Area;
        material.SetTexture(BordersId, borders);
        material.SetVector(BordersRectId, new Vector4((area.xMin - covered.xMin) / covered.width, (area.yMin - covered.yMin) / covered.height,
            area.width / covered.width, area.height / covered.height));

        foreach (WorldAtlas.Region region in atlas.Regions)
        {
            RectTransform words = Rect("Region " + region.name, regionsLayer, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(360f, 40f), Vector2.zero);
            var text = words.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyle.Current.OnWorld(text, true);
            // Charcoal on paper: the font's own material, without the light-on-dark shadow labels in the world have.
            text.fontSharedMaterial = text.font.material;
            text.text = region.name.ToUpperInvariant();
            // Small regions get smaller names, so the tarn's name doesn't drown the woods around it.
            text.fontSize = Mathf.Lerp(13f, 21f, Mathf.InverseLerp(0.01f, 0.2f, region.share));
            text.characterSpacing = 8f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = RegionColour;
            text.raycastTarget = false;
            regionLabels.Add(text);
        }

        // Each region's boundary stone (Territory), once the region is known.
        foreach (WorldAtlas.Region region in atlas.Regions)
        {
            if (region.stoneAt == Vector2.zero)
            {
                continue;
            }

            RectTransform root = Rect("Stone " + region.name, stonesLayer, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(18f, 18f), Vector2.zero);
            var mark = root.gameObject.AddComponent<Image>();
            mark.sprite = UIStyle.Current.Hearthmark;
            mark.raycastTarget = false;
            var shade = root.gameObject.AddComponent<Outline>();
            shade.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shade.effectDistance = new Vector2(1f, -1f);
            stoneMarks.Add((region.name, root));
        }

        foreach (WorldAtlas.Place place in atlas.Places)
        {
            RectTransform root = Rect("Place " + place.name, placesLayer, Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
            RectTransform shape = Rect("Icon", root, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(16f, 16f), Vector2.zero);
            var icon = shape.gameObject.AddComponent<Image>();
            icon.sprite = UIStyle.Current.EventMark;
            icon.color = PlaceColour;
            icon.raycastTarget = false;
            RectTransform words = Rect("Label", root, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(260f, 24f), new Vector2(0f, -18f));
            var text = words.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyle.Current.OnWorld(text);
            text.fontSharedMaterial = text.font.material;
            text.text = place.name;
            text.fontSize = 15f;
            text.fontStyle = FontStyles.Italic;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = PlaceColour;
            text.raycastTarget = false;
            placeMarks.Add((place, root));
        }
    }

    private void PlaceAtlas(float width, float height)
    {
        if (atlas == null)
        {
            return;
        }

        TerritoryState lands = GameSession.Here.Territory;
        UIStyle style = UIStyle.Current;
        for (int i = 0; i < regionLabels.Count && i < atlas.Regions.Count; i++)
        {
            string name = atlas.Regions[i].name;
            regionLabels[i].rectTransform.anchoredPosition = OnMap(atlas.Regions[i].label, width, height);
            // Held lands in the accent, the one the forest pushes on in warning, the wild as the map's own ink.
            bool pushed = lands.Incursion != null && lands.Incursion.Region == name;
            regionLabels[i].color = pushed ? style.Warning : lands.IsClaimed(name) ? style.Accent : RegionColour;
            // What is left to find there, once one of its places is (§6): the map keeps a ledger.
            int all = Territory.PlacesIn(name).Count, found = all > 0 ? Territory.PlacesFound(name) : 0;
            string ledger = found > 0 ? $"  {found}/{all}" : "";
            regionLabels[i].text = (pushed ? name.ToUpperInvariant() + "  !" : name.ToUpperInvariant()) + ledger;
        }

        foreach ((string region, RectTransform root) in stoneMarks)
        {
            bool known = lands.IsClaimed(region) || Territory.PlacesFound(region) > 0;
            root.gameObject.SetActive(known);
            if (known)
            {
                WorldAtlas.Region at = null;
                foreach (WorldAtlas.Region candidate in atlas.Regions)
                {
                    if (candidate.name == region)
                    {
                        at = candidate;
                    }
                }

                root.anchoredPosition = OnMap(at.stoneAt, width, height);
                root.GetComponent<Image>().color = lands.Incursion != null && lands.Incursion.Region == region ? style.Warning
                    : lands.IsClaimed(region) ? style.Accent : RegionColour;
            }
        }

        JournalRecord record = GameSession.Progress.Journal;
        placed.Clear();
        // The regions' names take their room first: a place's name keeps clear of them too.
        foreach (TMP_Text region in regionLabels)
        {
            placed.Add(region.rectTransform.anchoredPosition);
        }

        foreach ((WorldAtlas.Place place, RectTransform root) in placeMarks)
        {
            bool found = record.HasDiscovered(place.id);
            bool seen = !found && record.HasSeen(place.id);
            if (root.gameObject.activeSelf != (found || seen))
            {
                root.gameObject.SetActive(found || seen);
            }

            if (!found && !seen)
            {
                continue;
            }

            root.GetChild(0).GetComponent<Image>().color = found ? PlaceColour : SeenColour;
            root.GetChild(1).GetComponent<TMP_Text>().color = found ? PlaceColour : SeenColour;

            root.anchoredPosition = OnMap(place.at, width, height);
            // A name that would print over one already placed goes above its star instead, then further out.
            var words = (RectTransform)root.GetChild(1);
            float[] tries = { -18f, 18f, -36f, 36f };
            Vector2 label = root.anchoredPosition + new Vector2(0f, tries[0]);
            foreach (float offset in tries)
            {
                label = root.anchoredPosition + new Vector2(0f, offset);
                if (!placed.Exists(other => Mathf.Abs(other.x - label.x) < PlaceLabelWide && Mathf.Abs(other.y - label.y) < PlaceLabelHigh))
                {
                    break;
                }
            }

            words.anchoredPosition = label - root.anchoredPosition;
            placed.Add(label);
        }
    }

    /// <summary>The ground under a screen point on the map (its x and z; y is the terrain's there), or false off the map.</summary>
    public bool TryGetWorldPoint(Vector2 screen, out Vector3 world)
    {
        world = default;
        if (mapRect == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(mapRect, screen, null, out Vector2 local))
        {
            return false;
        }

        Vector2 size = mapRect.rect.size;
        var at = new Vector2(local.x / Mathf.Max(1f, size.x) + 0.5f, local.y / Mathf.Max(1f, size.y) + 0.5f);
        if (at.x < 0f || at.x > 1f || at.y < 0f || at.y > 1f)
        {
            return false;
        }

        Vector2 ground = view.Under(at);
        float x = ground.x, z = ground.y;
        world = RavenFlight.Ground(new Vector3(x, Terrains.GroundSeenFromAbove(x, z, 0f), z)); // the top surface: a deck, not the valley under it
        return true;
    }

    // A click on the map sends the player's raven there (PlayerRaven.SendTo), when they have one.
    private void SendRavenOnClick()
    {
        if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame || !GameSession.Progress.Beasts.raven.tamed
            || !TryGetWorldPoint(Mouse.current.position.ReadValue(), out Vector3 spot))
        {
            return;
        }

        (string icon, string problem) = PlayerRaven.SendTo(spot);
        ShowRavenNote(problem != null ? HearthKit.InlineIcon(icon) + " " + problem
            : HearthKit.InlineIcon("Eye") + " " + GameSession.Progress.Beasts.raven.name + " flies there");
    }

    // The raven drawn where it flies (a gold eye), and a few words under the title when a click couldn't send it.
    private Image ravenMark;
    private TMP_Text ravenNote;
    private float ravenNoteUntil;

    private void ShowRavenNote(string words)
    {
        if (string.IsNullOrEmpty(words))
        {
            return;
        }

        if (ravenNote == null)
        {
            RectTransform rect = Rect("Raven Note", transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(700f, 30f), new Vector2(0f, -86f));
            ravenNote = rect.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyle.Current.OnWorld(ravenNote);
            ravenNote.fontSize = 19f;
            ravenNote.alignment = TextAlignmentOptions.Center;
            ravenNote.raycastTarget = false;
        }

        ravenNote.text = words;
        ravenNoteUntil = Time.unscaledTime + 2.5f;
        ravenNote.gameObject.SetActive(true);
    }

    private void PlaceRaven(float width, float height)
    {
        if (ravenNote != null && ravenNote.gameObject.activeSelf && Time.unscaledTime > ravenNoteUntil)
        {
            ravenNote.gameObject.SetActive(false);
        }

        RavenFlight raven = PlayerRaven.Flight;
        if (raven == null)
        {
            if (ravenMark != null)
            {
                ravenMark.gameObject.SetActive(false);
            }

            return;
        }

        if (ravenMark == null)
        {
            RectTransform rect = Rect("Raven", mapRect, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(24f, 24f), Vector2.zero);
            ravenMark = rect.gameObject.AddComponent<Image>();
            ravenMark.sprite = UIStyle.Current.Icon("Eye");
            ravenMark.color = UIStyle.Current.Accent;
            ravenMark.raycastTarget = false;
        }

        Vector3 at = raven.transform.position;
        ravenMark.rectTransform.anchoredPosition = OnSheet(Flat(at), width, height);
        ravenMark.gameObject.SetActive(true);
    }

    private const float LegendRoom = 360f;
    // A pin is lifted by a right-click this near it (map units).
    private const float PinReach = 16f;
    private readonly System.Collections.Generic.List<(RectTransform Slip, TMP_Text Words, string Written)> pinNotes =
        new System.Collections.Generic.List<(RectTransform, TMP_Text, string)>();
    private WorldMapPinNote pinNote;
    private static readonly Color PinInk = new Color(0.36f, 0.08f, 0.05f, 1f);
    private static readonly Color PinPaper = new Color(0.96f, 0.9f, 0.74f, 0.9f);

    private bool ClickLegend() =>
        legend != null && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && legend.Click(Mouse.current.position.ReadValue());

    // A right-click on the map puts a pin down with the legend's chosen picture, or lifts the one under the pointer.
    private void PinOnRightClick(float width, float height)
    {
        if (Mouse.current == null || !Mouse.current.rightButton.wasPressedThisFrame || legend == null)
        {
            return;
        }

        Vector2 screen = Mouse.current.position.ReadValue();
        if (!TryGetWorldPoint(screen, out Vector3 spot)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(mapRect, screen, null, out Vector2 local))
        {
            return;
        }

        System.Collections.Generic.IReadOnlyList<MapPin> pins = MapPins.Here;
        for (int i = pins.Count - 1; i >= 0; i--)
        {
            if (legend.Shows(WorldMapLegend.Layer.Pins) && (OnMap(new Vector2(pins[i].x, pins[i].z), width, height) - local).sqrMagnitude < PinReach * PinReach)
            {
                MapPins.RemoveAt(i);
                return;
            }
        }

        if (!MapPins.Add(spot, legend.PinIcon, out string problem))
        {
            ShowRavenNote(HearthKit.InlineIcon("Cross") + " " + problem);
        }
        else if (!legend.Shows(WorldMapLegend.Layer.Pins))
        {
            ShowRavenNote("Pinned. Your pins are hidden: turn them on in the legend.");
        }
        else if (pinNote.CanType)
        {
            // A few words for it, if wanted: Enter keeps them, Escape or Enter on nothing leaves it bare.
            pinNote.Begin(MapPins.Here.Count - 1, local, "");
        }
    }

    // A Shift-click on a pin opens its note to write or change (a plain click sends the raven there, as anywhere). True when it was on a pin.
    private bool EditPinOnClick(float width, float height)
    {
        bool shift = Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
        if (!shift || Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame || legend == null || pinNote == null
            || !pinNote.CanType || !legend.Shows(WorldMapLegend.Layer.Pins) || !TryGetWorldPoint(Mouse.current.position.ReadValue(), out _)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(mapRect, Mouse.current.position.ReadValue(), null, out Vector2 local))
        {
            return false;
        }

        System.Collections.Generic.IReadOnlyList<MapPin> pins = MapPins.Here;
        for (int i = pins.Count - 1; i >= 0; i--)
        {
            Vector2 at = OnMap(new Vector2(pins[i].x, pins[i].z), width, height);
            if ((at - local).sqrMagnitude < PinReach * PinReach)
            {
                pinNote.Begin(i, at, pins[i].note);
                return true;
            }
        }

        return false;
    }

    // The pins in ink on a little round of paper, so they read over the coloured ground too.
    private void PlacePins(float width, float height)
    {
        System.Collections.Generic.IReadOnlyList<MapPin> pins = MapPins.Here;
        UIStyle style = UIStyle.Current;
        for (int i = 0; i < pins.Count; i++)
        {
            if (i == pinMarks.Count)
            {
                RectTransform back = Rect("Pin", pinsLayer, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(26f, 26f), Vector2.zero);
                Image paper = back.gameObject.AddComponent<Image>();
                paper.sprite = UISprites.Disc;
                paper.color = PinPaper;
                paper.raycastTarget = false;
                RectTransform shape = Rect("Icon", back, Vector2.one * 0.5f, Vector2.one * 0.5f, new Vector2(18f, 18f), Vector2.zero);
                Image icon = shape.gameObject.AddComponent<Image>();
                icon.color = PinInk;
                icon.raycastTarget = false;
                pinMarks.Add(icon);
                RectTransform slip = Rect("Note", back, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(40f, 20f), new Vector2(0f, -14f));
                Image slipFace = HearthKit.Sliced(slip.gameObject.AddComponent<Image>(), style.Card, 1.6f);
                slipFace.color = new Color(0.07f, 0.055f, 0.04f, 0.86f);
                slipFace.raycastTarget = false;
                TMP_Text words = CodeUI.Label("Words", slip, 0f, 0f, 40f, 20f, 14f, style.Text, TextAlignmentOptions.Center);
                RectTransform wordsRect = words.rectTransform;
                wordsRect.anchorMin = Vector2.zero;
                wordsRect.anchorMax = Vector2.one;
                wordsRect.offsetMin = wordsRect.offsetMax = Vector2.zero;
                words.textWrappingMode = TextWrappingModes.NoWrap;
                words.richText = false;
                words.raycastTarget = false;
                pinNotes.Add((slip, words, null));
            }

            // Written again only when the note changed: its width is measured once.
            string note = pins[i].note ?? "";
            if (pinNotes[i].Written != note)
            {
                (RectTransform slip, TMP_Text words, string _) = pinNotes[i];
                words.text = note;
                slip.sizeDelta = new Vector2(words.preferredWidth + 14f, 20f);
                slip.gameObject.SetActive(note.Length > 0);
                pinNotes[i] = (slip, words, note);
            }

            Image mark = pinMarks[i];
            mark.sprite = style.Icon(pins[i].icon);
            var root = (RectTransform)mark.transform.parent;
            root.anchoredPosition = OnMap(new Vector2(pins[i].x, pins[i].z), width, height);
            if (!root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
            }
        }

        for (int i = pins.Count; i < pinMarks.Count; i++)
        {
            GameObject root = pinMarks[i].transform.parent.gameObject;
            if (root.activeSelf)
            {
                root.SetActive(false);
            }
        }

        if (pins.Count != writtenPins && legend != null)
        {
            writtenPins = pins.Count;
            legend.ShowCount(pins.Count);
        }
    }

    private void ShowLayers()
    {
        if (legend == null)
        {
            return;
        }

        Show(marksLayer, WorldMapLegend.Layer.Marks);
        Show(placesLayer, WorldMapLegend.Layer.Places);
        Show(stonesLayer, WorldMapLegend.Layer.Stones);
        Show(regionsLayer, WorldMapLegend.Layer.Regions);
        Show(pinsLayer, WorldMapLegend.Layer.Pins);
    }

    private void Show(RectTransform layer, WorldMapLegend.Layer kind)
    {
        bool on = legend.Shows(kind);
        if (layer != null && layer.gameObject.activeSelf != on)
        {
            layer.gameObject.SetActive(on);
        }
    }

    private static Vector2 Flat(Vector3 position) => new Vector2(position.x, position.z);

    // Where a place of the world lies: kept to the world's edge, and off the sheet (cut off there) outside a closer look.
    private Vector2 OnMap(Vector2 world, float width, float height)
    {
        Vector2 at = view.On(new Vector2(Mathf.Clamp(world.x, area.xMin, area.xMax), Mathf.Clamp(world.y, area.yMin, area.yMax)));
        return new Vector2((at.x - 0.5f) * width, (at.y - 0.5f) * height);
    }

    private bool OnView(Vector2 world)
    {
        Vector2 at = view.On(world);
        return at.x >= 0f && at.x <= 1f && at.y >= 0f && at.y <= 1f;
    }

    // Who and what is followed (the player, the raven, a quest's goal): kept on the sheet, at its edge towards where it is.
    private const float EdgeRoom = 18f;
    private const float EdgeRoomBelow = 42f;

    private Vector2 OnSheet(Vector2 world, float width, float height)
    {
        Vector2 at = view.On(world);
        var place = new Vector2((Mathf.Clamp01(at.x) - 0.5f) * width, (Mathf.Clamp01(at.y) - 0.5f) * height);
        if (!view.IsClose)
        {
            return place;
        }

        // Closer, the sheet's edge cuts what lies over it: the mark and the words under it stay whole.
        return new Vector2(Mathf.Clamp(place.x, EdgeRoom - width * 0.5f, width * 0.5f - EdgeRoom),
                           Mathf.Clamp(place.y, EdgeRoomBelow - height * 0.5f, height * 0.5f - EdgeRoom));
    }

    // The wheel, a notch at a time, towards the pointer; the middle button drags. Not while a note is typed at its pin.
    private void LookCloser()
    {
        Mouse mouse = Mouse.current;
        Vector2 size = mapRect.rect.size;
        if (mouse != null && (pinNote == null || !pinNote.Holds) && size.x > 1f && size.y > 1f
            && RectTransformUtility.ScreenPointToLocalPointInRectangle(mapRect, mouse.position.ReadValue(), null, out Vector2 local))
        {
            var at = new Vector2(local.x / size.x + 0.5f, local.y / size.y + 0.5f);
            bool over = at.x >= 0f && at.x <= 1f && at.y >= 0f && at.y <= 1f;
            float wheel = mouse.scroll.ReadValue().y;
            if (over && Mathf.Abs(wheel) > 0.01f)
            {
                // A pad's stick writes parts of a notch of 120 every frame (PadCursor); a mouse gives whole notches, as 120 or as 1.
                bool parts = PadCursor.IsActive || Mathf.Abs(wheel) > 5f;
                view.Zoom(Mathf.Clamp(parts ? wheel / 120f : wheel, -2f, 2f), at);
            }

            bool held = mouse.middleButton.isPressed;
            if (held && draggedFrom.HasValue)
            {
                view.Drag(at - draggedFrom.Value);
            }

            draggedFrom = held && (over || draggedFrom.HasValue) ? at : null;
        }
        else
        {
            draggedFrom = null;
        }

        // Held still while a note is typed at its pin.
        if (pinNote == null || !pinNote.Holds)
        {
            view.Tick(Time.unscaledDeltaTime);
        }

        material.SetVector(ViewId, view.Share);
        if (mask.enabled != view.IsClose)
        {
            mask.enabled = view.IsClose;
        }
    }

    // Escape (a pad's B) ends a note being typed, its words as they were, not the map.
    private void OnCancel(InputAction.CallbackContext context)
    {
        if (pinNote == null || !pinNote.Holds)
        {
            Close();
            return;
        }

        pinNote.Cancel();
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = Vector2.one * 0.5f;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }
}
