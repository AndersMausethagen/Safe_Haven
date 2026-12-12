using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// What the Keeper's view shows on screen (Docs/ColonyModeResearch_2026-11-21.md §4.4; laid out the way Gord, Manor Lords, Frostpunk
/// and Against the Storm keep a settlement in hand, the user's ask of 2026-11-22): the stores, the day and the Haven's standing along
/// the top left (KeeperStores), what needs attention under them (KeeperAlerts), the Haven's people down the right (KeeperPeople), the
/// orders in a slim bar along the bottom (KeeperCommandBar), and over the ground a card beside the pointer naming what is under it,
/// chips over the buildings with work ready, a field gone dry or a plan waiting, and the mark of a small scene. The view's name shows a
/// moment as it opens and fades; the keys sit small over the bar. Pictures and a word, the sentences on hover (KeeperTip). The
/// player's own HUD gives way meanwhile (HudGivesWay). Under the game's windows, so a station or a person's page opened from here
/// covers it. Built in code; one per scene.
/// </summary>
public sealed class KeeperHud : MonoBehaviour
{
    private const float TitleSeconds = 3.2f;
    private const float TagWidth = 360f;
    private const float TagHeight = 66f;

    private CanvasGroup group;
    private RectTransform canvasRect;
    // The chips over the ground (buildings' marks, a scene's), under every panel of the HUD.
    private RectTransform worldLayer;
    private KeeperTip tip;
    private KeeperCommandBar bar;
    private KeeperPeople people;
    private KeeperStores stores;
    private KeeperAlerts alerts;
    private KeeperReadiness readiness;
    private KeeperLogCard log;
    private KeeperCustomsCard customs;
    private KeeperTidingCard tiding;
    private TMP_Text title;
    private float openedAt = -100f;
    private RectTransform tagBox;
    private Image tagPicture;
    private TMP_Text tagInitial;
    private TMP_Text tagName;
    private TMP_Text tagFact;
    private TMP_Text tagHint;
    private KeeperSelectionCard selection;
    private TMP_Text keys;
    private RectTransform reticle;
    private RectTransform sceneChip;
    private TMP_Text sceneLabel;
    private float shown;
    private Component tagged;
    private float nextTagRead;
    private float nextBarRead;
    private float nextSideRead;
    private bool wanted;
    private int keysChanges = -1;

    /// <summary>The parts of the HUD that take clicks, for the overlap audit and probes.</summary>
    public IEnumerable<RectTransform> Parts
    {
        get
        {
            yield return bar.Root;
            yield return people.Root;
            yield return stores.Root;
            yield return alerts.Root;
            yield return readiness.Root;
            yield return log.Root;
            yield return customs.Root;
            yield return tiding.Root;
        }
    }

    /// <summary>The waiting tiding's card shown or hidden (KeeperTidingCard); the other cards make way.</summary>
    public void ToggleTiding()
    {
        if (!tiding.IsShown)
        {
            readiness.Hide();
            log.Hide();
            customs.Hide();
        }

        tiding.Toggle();
    }

    /// <summary>True while the tiding's card is shown.</summary>
    public bool TidingShown => tiding != null && tiding.IsShown;

    /// <summary>The waiting tiding's card (its alert): shown, or switched to from a story being read.</summary>
    public void ShowWaitingTiding()
    {
        if (!tiding.IsShown || tiding.IsReading)
        {
            readiness.Hide();
            log.Hide();
            customs.Hide();
            tiding.ShowWaiting();
        }
    }

    /// <summary>A tiding to read again (its pin clicked): its card with its painting and tale, the other cards making way.</summary>
    public void ShowTidingStory(HavenTidingDefinition story, int day)
    {
        readiness.Hide();
        log.Hide();
        customs.Hide();
        tiding.ShowStory(story, day);
    }

    /// <summary>The customs card shown or hidden (KeeperCustomsCard); the other cards make way.</summary>
    public void ToggleCustoms()
    {
        if (!customs.IsShown)
        {
            readiness.Hide();
            log.Hide();
            tiding.Hide();
        }

        customs.Toggle();
    }

    /// <summary>True while the customs card is shown.</summary>
    public bool CustomsShown => customs != null && customs.IsShown;

    /// <summary>The keeper's log shown or hidden (KeeperLogCard); the other cards make way.</summary>
    public void ToggleLog()
    {
        if (!log.IsShown)
        {
            readiness.Hide();
            customs.Hide();
            tiding.Hide();
        }

        log.Toggle();
    }

    /// <summary>True while the keeper's log is shown.</summary>
    public bool LogShown => log != null && log.IsShown;

    /// <summary>The "Ready for the next raid" card shown or hidden (KeeperReadiness); the other cards make way.</summary>
    public void ToggleReadiness()
    {
        if (!readiness.IsShown)
        {
            log.Hide();
            customs.Hide();
            tiding.Hide();
        }

        readiness.Toggle();
    }

    /// <summary>True while the "Ready for the next raid" card is shown.</summary>
    public bool ReadinessShown => readiness != null && readiness.IsShown;

    public static KeeperHud Create(Transform owner)
    {
        var root = new GameObject("Keeper's View HUD");
        root.transform.SetParent(owner, false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        root.AddComponent<GraphicRaycaster>();
        var hud = root.AddComponent<KeeperHud>();
        hud.Build(root.transform);
        return hud;
    }

    /// <summary>Fades the HUD in or out; the view's name shows a moment as it opens.</summary>
    public void Show(bool show)
    {
        if (show && !wanted)
        {
            openedAt = Time.unscaledTime;
        }

        wanted = show;
        if (show)
        {
            gameObject.SetActive(true);
        }
        else
        {
            tip.Hide();
        }
    }

    // ----- A controller's way through the HUD (KeeperView reads the d-pad and bumpers) -----

    /// <summary>True while an order is lit on the bar with the d-pad: A gives it instead of picking.</summary>
    public bool HasFocus => bar != null && bar.HasFocus;

    /// <summary>Lights the next (or previous) order on the bar.</summary>
    public void StepCommand(int direction) => bar.Step(direction);

    /// <summary>Gives the lit order.</summary>
    public void RunFocused() => bar.RunFocused();

    /// <summary>Lets go of the lit order (Back). False when none was lit.</summary>
    public bool ClearFocus() => bar != null && bar.ClearFocus();

    /// <summary>Follows the next (or previous) person.</summary>
    public void StepPerson(int direction)
    {
        bar.ClearFocus();
        people.Step(direction);
    }

    /// <summary>Flies to the next (or previous) alert.</summary>
    public void StepAlert(int direction)
    {
        bar.ClearFocus();
        alerts.Step(direction);
    }

    /// <summary>The tag at the pointer: <paramref name="thing"/>'s picture, name and one fact, at <paramref name="screen"/>; none for null.</summary>
    public void Point(Component thing, Vector2 screen, bool reticleShown) => Point(KeeperTarget.OfThing(thing), screen, reticleShown);

    /// <summary>The tag at the pointer for any target (a thing, a tree or rock, a ring or mark): its picture, name, one fact and what a
    /// right-click does (Docs/KeepersViewUX_2026-11-30.md, step 1: "Hovering over an object should display a small window that says what
    /// it is").</summary>
    public void Point(KeeperTarget target, Vector2 screen, bool reticleShown)
    {
        reticle.gameObject.SetActive(reticleShown);
        if (!target.IsSet)
        {
            tagBox.gameObject.SetActive(false);
            tagTarget = KeeperTarget.None;
            return;
        }

        tagBox.gameObject.SetActive(true);
        // Its words a few times a second, not every frame.
        if (!target.Same(tagTarget) || Time.unscaledTime >= nextTagRead)
        {
            tagTarget = target;
            tagged = target.Thing;
            nextTagRead = Time.unscaledTime + 0.25f;
            FillTag(target);
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local))
        {
            // Beside the pointer, kept on the screen.
            Vector2 size = canvasRect.rect.size;
            Vector2 at = local + new Vector2(24f, -12f);
            at.x = Mathf.Clamp(at.x, -size.x * 0.5f, size.x * 0.5f - tagBox.sizeDelta.x);
            at.y = Mathf.Clamp(at.y, -size.y * 0.5f + tagBox.sizeDelta.y, size.y * 0.5f);
            tagBox.anchoredPosition = at;
        }
    }

    private KeeperTarget tagTarget;

    // The tag's picture (a portrait, a building's icon, else the target's icon or an initial), name, fact and what a right-click does;
    // as wide as its words.
    private void FillTag(KeeperTarget target)
    {
        Sprite picture = PictureOf(target, out string icon);
        UIStyle style = UIStyle.Current;
        Sprite shown = picture != null ? picture : style.Icon(icon);
        tagPicture.sprite = shown;
        tagPicture.enabled = shown != null;
        tagPicture.color = picture != null || shown == null ? Color.white : HearthKit.IconColour(icon);
        string name = NameOf(target);
        tagInitial.text = shown == null && name.Length > 0 ? name.Substring(0, 1) : "";
        tagName.text = name;
        tagFact.text = FactOf(target);
        tagHint.text = HintFor(target);
        float words = Mathf.Max(tagName.GetPreferredValues(tagName.text).x, Mathf.Max(tagFact.GetPreferredValues(tagFact.text).x,
            tagHint.GetPreferredValues(tagHint.text).x));
        // Wide enough for a repair's materials (RepairNeeds) on one line.
        float width = Mathf.Clamp(76f + Mathf.Ceil(words) + 16f, 220f, 720f);
        float height = tagHint.text.Length > 0 ? TagHeight + 22f : TagHeight;
        tagBox.sizeDelta = new Vector2(width, height);
        tagName.rectTransform.sizeDelta = new Vector2(width - 88f, 26f);
        tagFact.rectTransform.sizeDelta = new Vector2(width - 88f, 22f);
        tagHint.rectTransform.sizeDelta = new Vector2(width - 88f, 20f);
    }

    // A portrait or a building's icon; else the icon's name for a target with none (a tree, a rock, a ring).
    private static Sprite PictureOf(KeeperTarget target, out string icon)
    {
        icon = target.IsThing ? target.Thing switch
        {
            PlayerKeeperWork _ => "Hammer",
            HomePortal _ => "Spark",
            Horse _ => "HorseHead",
            Haulable _ => "Wheel",
            ResourceNode _ => "Wheat",
            BoundaryStone _ => "Flag",
            ILootSource _ => "Bags",
            _ => "Info",
        } : target.Icon;
        return target.Thing is ResidentNpc person && person.Resident != null ? person.Resident.Portrait
            : target.Thing is BuildingObject building && building.Definition != null ? building.Definition.Icon : null;
    }

    /// <summary>Any target's name: a thing's (with a wish), a tree's or rock's, a ring's.</summary>
    public static string NameOf(KeeperTarget target) => target.IsThing ? TitleOf(target.Thing) : target.Name;

    /// <summary>One thing worth knowing at a glance about any target.</summary>
    public static string FactOf(KeeperTarget target, bool card = false)
    {
        if (target.IsThing)
        {
            return FactOf(target.Thing, card);
        }

        if (target.IsNode)
        {
            string size = target.NodeKind == RingKind.Quarry ? "Stone for the masons" : $"About {Mathf.Max(1f, target.Node.Height):0} m tall: logs for the woodcutters";
            return target.Ring == null ? size : target.Ring.IsMark ? $"{size} · marked, taken first" : $"{size} · in a ring, {WorkRules.NameOf(target.Ring.Priority)} priority";
        }

        if (target.IsRing)
        {
            RingOrder ring = target.Ring;
            if (ring.IsMark)
            {
                return ring.Kind == RingKind.Quarry ? "A mason takes it, or anyone free" : "A woodcutter takes it, or anyone free";
            }

            int left = RingWork.Standing(ring);
            return $"{left} {(ring.Kind == RingKind.Quarry ? (left == 1 ? "rock" : "rocks") : (left == 1 ? "tree" : "trees"))} left · {WorkRules.NameOf(ring.Priority)} priority";
        }

        if (target.IsPost)
        {
            string guard = GuardPosts.GuardFor(GameSession.Here, target.PostIndex);
            return guard != null ? $"{guard} stands here when called out" : "A guard stands here when called out, once there are enough";
        }

        return "";
    }

    // What a right-click does here, and that a click shows the rest; with someone selected, the order it gives them.
    private static string HintFor(KeeperTarget target)
    {
        KeeperView view = KeeperView.Current;
        if (view == null || (view.IsLookOnly && KeeperActions.For(target, view).Count == 0))
        {
            return "";
        }

        bool pad = InputDevices.UsingGamepad;
        string click = pad ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)}: commands" : "Click: commands";
        // A pad's RT gives what a right-click gives; held, all of the commands as a radial.
        string tap = pad ? GameInput.KeyLabel(GameInput.KeeperContext) : "Right-click";
        string more = pad ? $" · hold {GameInput.KeyLabel(GameInput.KeeperContext)}: all" : "";
        ResidentNpc person = view.PickedPerson;
        if (person != null && person.Resident != null && !(target.Thing is ResidentNpc) && view.WhyNoOrder() == null)
        {
            return $"{tap}: send {person.Resident.DisplayName}{more} · {click}";
        }

        KeeperAction action = KeeperActions.Default(target, view);
        return action != null ? $"{tap}: {action.Word}{more} · {click}" : click;
    }

    private KeeperTarget shownSelection;
    private float nextSelectionRead;

    /// <summary>The selection card: what is selected and its commands (KeeperActions), refreshed a few times a second; hidden with none.</summary>
    public void ShowSelection(KeeperTarget target, Camera camera, bool show)
    {
        if (!show || !target.IsSet || KeeperView.Current == null)
        {
            selection.Hide();
            shownSelection = KeeperTarget.None;
            return;
        }

        if (target.Same(shownSelection) && selection.IsShown && Time.unscaledTime < nextSelectionRead)
        {
            return;
        }

        shownSelection = target;
        nextSelectionRead = Time.unscaledTime + 0.25f;
        Sprite picture = PictureOf(target, out string icon);
        selection.Show(picture, icon, NameOf(target), FactOf(target, card: true), KeeperActions.For(target, KeeperView.Current));
    }

    // ----- Chips over the buildings: work ready at a station, a field gone dry, a plan waiting for its materials (§4.4) -----

    private const int MostMarks = 12;
    private const float MarkLift = 4.5f;

    private sealed class Mark
    {
        public RectTransform Rect;
        public Image Rim;
        public Image Icon;
        public TMP_Text Words;
        public string Shown = "-";
    }

    private readonly List<Mark> marks = new List<Mark>();
    // The buildings the marks stand over, in order (refreshed with the text).
    private readonly List<BuildingObject> marked = new List<BuildingObject>();
    private float nextMarks;

    /// <summary>Puts a small chip over each station with work ready, each dry field and each plan in view (a few times a second).</summary>
    public void ShowMarks(Camera camera, bool show)
    {
        ShowScene(camera, show);
        ShowLands(camera, show);
        ShowPeople(camera, show);
        ShowMap(camera, show);
        if (!show || camera == null)
        {
            foreach (Mark mark in marks)
            {
                mark.Rect.gameObject.SetActive(false);
            }

            marked.Clear();
            return;
        }

        if (Time.unscaledTime >= nextMarks)
        {
            nextMarks = Time.unscaledTime + 0.25f;
            marked.Clear();
            foreach (BuildingObject building in BuildingObject.Active)
            {
                if (marked.Count >= MostMarks)
                {
                    break;
                }

                if (building != null && OnScreen(camera, building, out _) && MarkFor(building, out string icon, out string words, out bool warn))
                {
                    SetMark(MarkAt(marked.Count), icon, words, warn);
                    marked.Add(building);
                }
            }

            for (int i = marked.Count; i < marks.Count; i++)
            {
                marks[i].Rect.gameObject.SetActive(false);
            }
        }

        // Every frame, so a chip keeps over its building as the view pans and zooms.
        for (int i = 0; i < marked.Count; i++)
        {
            bool shownHere = false;
            if (marked[i] != null && OnScreen(camera, marked[i], out Vector3 viewport)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(viewport), null, out Vector2 local) && !UnderPanel(local))
            {
                marks[i].Rect.anchoredPosition = local;
                shownHere = true;
            }

            marks[i].Rect.gameObject.SetActive(shownHere);
        }
    }

    // ----- The lands (Territory): a chip over each boundary stone, its name and standing; hovered, what it gives and asks -----
    // (the user, 2026-11-29: claiming land was vague, "the keepers view should come in handy").

    private const float LandLift = 5f;
    private readonly List<Mark> landMarks = new List<Mark>();
    private readonly List<string> landNames = new List<string>();
    private readonly List<Vector3> landAt = new List<Vector3>();
    private float nextLands;

    private void ShowLands(Camera camera, bool show)
    {
        if (!show || camera == null || !Territory.Unlocked)
        {
            foreach (Mark mark in landMarks)
            {
                mark.Rect.gameObject.SetActive(false);
            }

            return;
        }

        if (Time.unscaledTime >= nextLands)
        {
            nextLands = Time.unscaledTime + 1f;
            landNames.Clear();
            landAt.Clear();
            TerritoryState.Push push = GameSession.Here.Territory.Incursion;
            foreach (WorldAtlas.Region region in Territory.Claimable)
            {
                RegionStanding standing = Territory.StandingOf(region.name);
                bool warn = (push != null && push.Region == region.name) || standing == RegionStanding.Slipping;
                SetMark(LandMarkAt(landNames.Count), standing == RegionStanding.Wild ? "Lock" : "Flag", $"{region.name} · {Territory.Describe(region.name)}", warn);
                landNames.Add(region.name);
                // On the top surface, where TerritorySpawner stands the stone (a deck over a valley, not the valley); off every terrain
                // the main terrain's height at its edge, as before.
                Vector3 stone = KeeperView.Ground(new Vector3(region.stoneAt.x, 0f, region.stoneAt.y));
                landAt.Add(new Vector3(stone.x, Terrains.GroundSeenFromAbove(stone.x, stone.z, stone.y), stone.z) + Vector3.up * LandLift);
            }

            for (int i = landNames.Count; i < landMarks.Count; i++)
            {
                landMarks[i].Rect.gameObject.SetActive(false);
            }
        }

        for (int i = 0; i < landNames.Count && i < landMarks.Count; i++)
        {
            Vector3 viewport = camera.WorldToViewportPoint(landAt[i]);
            bool shownHere = false;
            if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(viewport), null, out Vector2 local) && !UnderPanel(local))
            {
                landMarks[i].Rect.anchoredPosition = local;
                shownHere = true;
            }

            if (landMarks[i].Rect.gameObject.activeSelf != shownHere)
            {
                landMarks[i].Rect.gameObject.SetActive(shownHere);
            }
        }
    }

    // ----- The strategic step (the map, KeeperLook): buildings as icons, every chip a size bigger -----

    private const int MostIcons = 60;
    private const float IconChip = 34f;
    private readonly List<RectTransform> iconChips = new List<RectTransform>();
    private readonly List<Image> iconPictures = new List<Image>();
    private readonly List<TMP_Text> iconCounts = new List<TMP_Text>();
    private readonly List<BuildingObject> iconed = new List<BuildingObject>();
    private readonly List<Vector2> iconAt = new List<Vector2>();
    private readonly List<int> iconMany = new List<int>();
    private float nextIcons;
    private float chipScale = 1f;

    private void ShowMap(Camera camera, bool show)
    {
        KeeperView view = KeeperView.Current;
        bool map = show && camera != null && view != null && view.IsStrategic;
        float scale = map ? KeeperViewSettings.Current.StrategicChipScale : 1f;
        if (!Mathf.Approximately(scale, chipScale))
        {
            chipScale = scale;
            // Every chip over the ground a size bigger on the map (the user, 2026-12-01: "chips grow").
            foreach (Transform chip in worldLayer)
            {
                chip.localScale = Vector3.one * scale;
            }
        }

        ShowPins(camera, map);
        if (!map)
        {
            foreach (RectTransform chip in iconChips)
            {
                chip.gameObject.SetActive(false);
            }

            iconed.Clear();
            return;
        }

        if (Time.unscaledTime >= nextIcons)
        {
            nextIcons = Time.unscaledTime + 0.5f;
            // Chips made since (a new status, a person newly idle) take the map's size too.
            foreach (Transform chip in worldLayer)
            {
                chip.localScale = Vector3.one * chipScale;
            }

            iconed.Clear();
            iconAt.Clear();
            iconMany.Clear();
            // In screen pixels, as the points compared are (the canvas scales its units to the screen).
            Canvas canvas = canvasRect.GetComponent<Canvas>();
            float near = IconChip * chipScale * (canvas != null ? canvas.scaleFactor : 1f);
            foreach (BuildingObject building in BuildingObject.Active)
            {
                if (iconed.Count >= MostIcons)
                {
                    break;
                }

                if (!MapIcon(building) || !OnScreen(camera, building, out Vector3 viewport))
                {
                    continue;
                }

                // Neighbours of one kind (a row of chests) are one icon with a count; another kind's icon it would cover is left out:
                // the map stays readable where the camp is packed.
                Vector2 screen = camera.ViewportToScreenPoint(viewport);
                int same = -1;
                bool covered = false;
                for (int i = 0; i < iconed.Count; i++)
                {
                    float apart = (iconAt[i] - screen).magnitude;
                    if (apart < near * 1.6f && iconed[i].Definition == building.Definition)
                    {
                        same = i;
                        break;
                    }

                    covered |= apart < near * 0.9f;
                }

                if (same >= 0)
                {
                    iconMany[same]++;
                    continue;
                }

                if (covered)
                {
                    continue;
                }

                RectTransform chip = IconChipAt(iconed.Count);
                iconPictures[iconed.Count].sprite = building.Definition.Icon;
                chip.localScale = Vector3.one * chipScale;
                iconed.Add(building);
                iconAt.Add(screen);
                iconMany.Add(1);
            }

            for (int i = 0; i < iconed.Count; i++)
            {
                iconCounts[i].text = iconMany[i] > 1 ? $"×{iconMany[i]}" : "";
            }

            for (int i = iconed.Count; i < iconChips.Count; i++)
            {
                iconChips[i].gameObject.SetActive(false);
            }
        }

        for (int i = 0; i < iconed.Count; i++)
        {
            bool shownHere = false;
            if (iconed[i] != null && OnScreen(camera, iconed[i], out Vector3 viewport)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(viewport), null, out Vector2 local) && !UnderPanel(local))
            {
                // Under the building's own status chip (which sits over it), so the two never cover each other.
                iconChips[i].anchoredPosition = local + new Vector2(0f, -IconChip * chipScale - 4f);
                shownHere = true;
            }

            if (iconChips[i].gameObject.activeSelf != shownHere)
            {
                iconChips[i].gameObject.SetActive(shownHere);
            }
        }
    }

    // ----- Tidings' pins on the map: where something happened of late (the user's pick of 2026-12-01) -----

    private const int PinDays = 8;
    private RectTransform pinLayer;
    private readonly List<Mark> pinMarks = new List<Mark>();
    // What each pin last said (its tiding and how many days ago), so its words are only made again when they change.
    private readonly List<(HavenTidingDefinition tiding, int ago)> pinSaid = new List<(HavenTidingDefinition, int)>();
    private readonly List<(HavenTidingDefinition tiding, Vector3 at, int day)> pins = new List<(HavenTidingDefinition, Vector3, int)>();

    private void ShowPins(Camera camera, bool map)
    {
        pins.Clear();
        if (map && !HavenVisit.IsVisiting)
        {
            int today = GameSession.Home.DaysPassed;
            foreach ((string id, Vector3 at, int day) pin in GameSession.Home.TidingPins)
            {
                HavenTidingDefinition tiding = HavenTidingSettings.Current.Find(pin.id);
                if (tiding != null && today - pin.day <= PinDays)
                {
                    pins.Add((tiding, pin.at, pin.day));
                }
            }
        }

        for (int i = 0; i < Mathf.Max(pins.Count, pinMarks.Count); i++)
        {
            Mark mark = i < pins.Count ? PinAt(i) : pinMarks[i];
            bool shownHere = false;
            if (i < pins.Count)
            {
                (HavenTidingDefinition tiding, Vector3 at, int day) = pins[i];
                int ago = GameSession.Home.DaysPassed - day;
                while (pinSaid.Count <= i)
                {
                    pinSaid.Add((null, -1));
                }

                if (pinSaid[i].tiding != tiding || pinSaid[i].ago != ago)
                {
                    pinSaid[i] = (tiding, ago);
                    SetMark(mark, tiding.Icon, ago == 0 ? tiding.DisplayName : $"{tiding.DisplayName} · {ago}d", tiding.Tone == HavenTidingTone.Bad);
                    mark.Rect.localScale = Vector3.one * chipScale;
                }
                Vector3 viewport = camera.WorldToViewportPoint(KeeperView.Ground(at) + Vector3.up * 3f);
                if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f
                    && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(viewport), null, out Vector2 local) && !UnderPanel(local))
                {
                    mark.Rect.anchoredPosition = local;
                    shownHere = true;
                }
            }

            if (mark.Rect.gameObject.activeSelf != shownHere)
            {
                mark.Rect.gameObject.SetActive(shownHere);
            }
        }
    }

    private Mark PinAt(int index)
    {
        while (pinMarks.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            int mine = pinMarks.Count;
            var mark = new Mark();
            mark.Rect = HearthKit.Card(pinLayer, "Tiding Pin", 0f, 0f, 160f, 30f, 0.6f, style.Panel, 2f);
            mark.Rect.anchorMin = mark.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            mark.Rect.pivot = new Vector2(0.5f, 0f);
            mark.Rim = mark.Rect.Find("Rim").GetComponent<Image>();
            mark.Icon = HearthKit.Icon(mark.Rect, "Spark", 8f, 5f, 20f);
            mark.Words = Label("Words", mark.Rect, 32f, 0f, 120f, 30f, 15f, style.Text, TextAlignmentOptions.MidlineLeft);
            mark.Words.overflowMode = TextOverflowModes.Overflow;
            Image face = mark.Rect.GetComponent<Image>();
            face.raycastTarget = true;
            // Clicked: its card, with its painting, to read again.
            var press = mark.Rect.gameObject.AddComponent<Button>();
            press.targetGraphic = face;
            HearthKit.Tint(press);
            press.onClick.AddListener(() =>
            {
                if (mine < pins.Count)
                {
                    ShowTidingStory(pins[mine].tiding, pins[mine].day);
                }
            });
            var hover = mark.Rect.gameObject.AddComponent<UIHover>();
            RectTransform rect = mark.Rect;
            // Hovered: what happened there, in the tale's voice.
            hover.Entered = () =>
            {
                if (mine < pins.Count)
                {
                    tip.Show(pins[mine].tiding.DisplayName, HavenTidings.Words(pins[mine].tiding.Told, null) + "\nClick to see it.", rect);
                }
            };
            hover.Exited = () => tip.HideFor(rect);
            pinMarks.Add(mark);
        }

        return pinMarks[index];
    }

    /// <summary>Whether a building shows as an icon on the map: a place people go (workplaces, homes, chests, the portal's own buildings),
    /// not a wall piece, gate, path or decoration.</summary>
    public static bool MapIcon(BuildingObject building)
    {
        BuildingDefinition definition = building != null ? building.Definition : null;
        return definition != null && definition.Icon != null && !definition.Decoration && !definition.IsPath && !definition.IsGate
               && definition.GateVersion == null && !Construction.IsPlanned(building);
    }

    private RectTransform IconChipAt(int index)
    {
        while (iconChips.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            int mine = iconChips.Count;
            RectTransform chip = HearthKit.Card(worldLayer, "Map Icon", 0f, 0f, IconChip, IconChip, 0.7f, style.Panel, 2f);
            chip.anchorMin = chip.anchorMax = new Vector2(0.5f, 0.5f);
            chip.pivot = new Vector2(0.5f, 0f);
            Image picture = At("Picture", chip, 3f, 3f, IconChip - 6f, IconChip - 6f).gameObject.AddComponent<Image>();
            picture.preserveAspect = true;
            picture.raycastTarget = false;
            chip.Find("Rim").SetAsLastSibling();
            // How many of a kind stand together under one icon (a row of chests: ×4).
            TMP_Text count = Label("Count", chip, IconChip - 22f, IconChip - 14f, 24f, 16f, 12f, style.AccentBright, TextAlignmentOptions.Right);
            count.fontStyle = FontStyles.Bold;
            count.overflowMode = TextOverflowModes.Overflow;
            iconCounts.Add(count);
            // Hovered: its name and what it is doing (the words on hover, the map kept to pictures).
            Image face = chip.GetComponent<Image>();
            face.raycastTarget = true;
            var hover = chip.gameObject.AddComponent<UIHover>();
            hover.Entered = () =>
            {
                if (mine < iconed.Count && iconed[mine] != null)
                {
                    string many = mine < iconMany.Count && iconMany[mine] > 1 ? $" ({iconMany[mine]} together)" : "";
                    tip.Show(NameOf(iconed[mine]) + many, FactOf(iconed[mine]), chip);
                }
            };
            hover.Exited = () => tip.HideFor(chip);
            iconChips.Add(chip);
            iconPictures.Add(picture);
        }

        iconChips[index].gameObject.SetActive(true);
        return iconChips[index];
    }

    // ----- The People overlay: a chip over each person with something to see (idle, stalled, low, inspired) -----

    private const float PersonLift = 2.6f;
    private readonly List<Mark> personMarks = new List<Mark>();
    private readonly List<Transform> personAt = new List<Transform>();
    private readonly List<(string title, string words)> personTips = new List<(string, string)>();
    private float nextPeople;

    private void ShowPeople(Camera camera, bool show)
    {
        if (!show || camera == null || KeeperOverlay.Mode != KeeperOverlayMode.People)
        {
            foreach (Mark mark in personMarks)
            {
                mark.Rect.gameObject.SetActive(false);
            }

            personAt.Clear();
            return;
        }

        if (Time.unscaledTime >= nextPeople)
        {
            nextPeople = Time.unscaledTime + 0.5f;
            personAt.Clear();
            personTips.Clear();
            foreach (ResidentLife life in ResidentLife.All)
            {
                if (life == null || !life.isActiveAndEnabled || !life.TryGetComponent(out ResidentNpc npc) || npc.Resident == null)
                {
                    continue;
                }

                ResidentRecord record = GameSession.Here.Find(npc.Resident);
                if (record == null || !PersonMark(record, life, out string icon, out string word, out string why, out bool warn))
                {
                    continue;
                }

                SetMark(PersonMarkAt(personAt.Count), icon, $"{npc.Resident.DisplayName} · {word}", warn);
                personAt.Add(life.transform);
                personTips.Add((npc.Resident.DisplayName, why));
            }

            for (int i = personAt.Count; i < personMarks.Count; i++)
            {
                personMarks[i].Rect.gameObject.SetActive(false);
            }
        }

        // Every frame, so a chip keeps over its person as they walk and the view pans.
        for (int i = 0; i < personAt.Count && i < personMarks.Count; i++)
        {
            bool shownHere = false;
            if (personAt[i] != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(personAt[i].position + Vector3.up * PersonLift);
                if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f
                    && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(viewport), null, out Vector2 local) && !UnderPanel(local))
                {
                    personMarks[i].Rect.anchoredPosition = local;
                    shownHere = true;
                }
            }

            if (personMarks[i].Rect.gameObject.activeSelf != shownHere)
            {
                personMarks[i].Rect.gameObject.SetActive(shownHere);
            }
        }
    }

    /// <summary>What a person's chip says in the People overlay: idle or stalled at work (and why), in low spirits (the top reason), or
    /// inspired; false when there is nothing to see.</summary>
    public static bool PersonMark(ResidentRecord record, ResidentLife life, out string icon, out string word, out string why, out bool warn)
    {
        icon = word = why = null;
        warn = false;
        string work = KeeperReadouts.PersonWhy(record, life, out BenchStall stall);
        if (work != null && KeeperReadouts.IsStalled(stall))
        {
            (icon, word, why, warn) = ("Cross", "Stalled", work, true);
            return true;
        }

        if (work != null && KeeperReadouts.IsIdle(stall))
        {
            (icon, word, why, warn) = ("Hourglass", "Idle", work, false);
            return true;
        }

        Spirits spirits = ResidentSpirits.Cached(record);
        if (spirits == Spirits.Low)
        {
            List<SpiritReason> reasons = ResidentSpirits.ReasonsOf(record);
            SpiritReason low = reasons.Count > 0 ? reasons[reasons.Count - 1] : default;
            (icon, word, why, warn) = ("Drop", "Low spirits", low.Steps < 0 ? low.Words : "In low spirits", true);
            return true;
        }

        if (record.Inspiration != Inspiration.None)
        {
            (icon, word, why, warn) = ("Spark", "Inspired", "An inspired day: their work goes better.", false);
            return true;
        }

        return false;
    }

    private Mark PersonMarkAt(int index)
    {
        while (personMarks.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            int mine = personMarks.Count;
            var mark = new Mark();
            mark.Rect = HearthKit.Card(worldLayer, "Person", 0f, 0f, 160f, 30f, 0.6f, style.Panel, 2f);
            mark.Rect.anchorMin = mark.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            mark.Rect.pivot = new Vector2(0.5f, 0f);
            mark.Rim = mark.Rect.Find("Rim").GetComponent<Image>();
            mark.Icon = HearthKit.Icon(mark.Rect, "Hourglass", 8f, 5f, 20f);
            mark.Words = Label("Words", mark.Rect, 32f, 0f, 120f, 30f, 15f, style.Text, TextAlignmentOptions.MidlineLeft);
            mark.Words.overflowMode = TextOverflowModes.Overflow;
            // Hovered: why (the words on hover, the chip itself kept short).
            Image face = mark.Rect.GetComponent<Image>();
            face.raycastTarget = true;
            var hover = mark.Rect.gameObject.AddComponent<UIHover>();
            RectTransform rect = mark.Rect;
            hover.Entered = () =>
            {
                if (mine < personTips.Count && !string.IsNullOrEmpty(personTips[mine].words))
                {
                    tip.Show(personTips[mine].title, personTips[mine].words, rect);
                }
            };
            hover.Exited = () => tip.HideFor(rect);
            personMarks.Add(mark);
        }

        personMarks[index].Rect.gameObject.SetActive(true);
        return personMarks[index];
    }

    private Mark LandMarkAt(int index)
    {
        while (landMarks.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            int mine = landMarks.Count;
            var mark = new Mark();
            mark.Rect = HearthKit.Card(worldLayer, "Land", 0f, 0f, 160f, 30f, 0.6f, style.Panel, 2f);
            mark.Rect.anchorMin = mark.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            mark.Rect.pivot = new Vector2(0.5f, 0f);
            mark.Rim = mark.Rect.Find("Rim").GetComponent<Image>();
            mark.Icon = HearthKit.Icon(mark.Rect, "Flag", 8f, 5f, 20f);
            mark.Words = Label("Words", mark.Rect, 32f, 0f, 120f, 30f, 15f, style.Text, TextAlignmentOptions.MidlineLeft);
            mark.Words.overflowMode = TextOverflowModes.Overflow;
            // Hovered: what the land gives and what it asks (words on hover, the chip itself kept short).
            Image face = mark.Rect.GetComponent<Image>();
            face.raycastTarget = true;
            var hover = mark.Rect.gameObject.AddComponent<UIHover>();
            RectTransform rect = mark.Rect;
            hover.Entered = () =>
            {
                if (mine < landNames.Count)
                {
                    tip.Show(landNames[mine], LandWords(landNames[mine]), rect);
                }
            };
            hover.Exited = () => tip.HideFor(rect);
            landMarks.Add(mark);
        }

        landMarks[index].Rect.gameObject.SetActive(true);
        return landMarks[index];
    }

    /// <summary>What a land's chip says when hovered: what it gives, how it works for the Haven, and how to remember it.</summary>
    public static string LandWords(string region)
    {
        TerritorySettings settings = TerritorySettings.Current;
        TerritorySettings.RegionInfo info = settings.Info(region);
        RegionStanding standing = Territory.StandingOf(region);
        var lines = new List<string>();
        if (info != null && !string.IsNullOrEmpty(info.gives))
        {
            lines.Add($"Gives: {info.gives}.");
        }

        if (info != null && info.tithe.Count > 0)
        {
            string tithe = string.Join(", ", info.tithe.Where(t => t.Item != null).GroupBy(t => t.Item).Select(kind => $"{kind.Sum(t => t.Amount)} {kind.Key.DisplayName}"));
            lines.Add(standing == RegionStanding.Secure ? $"Each dawn it sends {tithe}."
                : standing == RegionStanding.Wild && !GameSession.Here.Territory.Of(region).EverClaimed ? $"Remembered, it sends {tithe} at once, and each dawn once secure."
                : $"Each dawn, once secure: {tithe}.");
        }

        lines.Add($"Rings and marks on it are worked {Mathf.RoundToInt(settings.HeldWork * 100f)}% faster once remembered, " +
                  $"{Mathf.RoundToInt(settings.SecureWork * 100f)}% once secure.");
        if (standing == RegionStanding.Wild)
        {
            int needed = Mathf.Min(settings.PlacesToClaim, Territory.PlacesIn(region).Count);
            lines.Add(!HavenRings.CanRemember(region) ? HavenRegionSettings.Current.NotYet(HavenRegionSettings.Current.RingOf(region))
                : $"To remember it: find {needed} of its places ({Territory.PlacesFound(region)} found), then light its boundary stone" +
                  (GameSession.Here.Territory.ClaimNeedsRune(settings) ? " with a Pact Rune." : " (the first is free)."));
        }

        return string.Join("\n", lines);
    }

    // The small scene's chip (SmallScenes) over the two friends, every frame so it keeps over them as the view moves; clicked, it is heard.
    private void ShowScene(Camera camera, bool show)
    {
        bool shownHere = false;
        if (show && camera != null && SmallScenes.Running(out Vector3 at, out string doing))
        {
            Vector3 viewport = camera.WorldToViewportPoint(at + Vector3.up * 2.6f);
            if (viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(viewport), null, out Vector2 local) && !UnderPanel(local))
            {
                sceneChip.anchoredPosition = local;
                if (sceneLabel.text != doing)
                {
                    sceneLabel.text = doing;
                    float width = 44f + Mathf.Ceil(sceneLabel.GetPreferredValues(doing).x) + 14f;
                    sceneChip.sizeDelta = new Vector2(width, sceneChip.sizeDelta.y);
                    sceneLabel.rectTransform.sizeDelta = new Vector2(width - 50f, sceneChip.sizeDelta.y);
                }

                shownHere = true;
            }
        }

        if (sceneChip.gameObject.activeSelf != shownHere)
        {
            sceneChip.gameObject.SetActive(shownHere);
        }
    }

    // A chip whose point falls under one of the view's own panels (the alerts, the people, the stores, a card) isn't drawn: the panels
    // are see-through by design (Keeper View Settings › Panel Alpha), and a "Stalled" chip read through the alerts' words (the UI review
    // of 2026-12-07; Manor Lords hides world icons under its panels). The panels' rects are read once a frame.
    private const float CoverMargin = 18f;
    private readonly List<Rect> covers = new List<Rect>();
    private readonly Vector3[] coverCorners = new Vector3[4];
    private int coversFrame = -1;

    private bool UnderPanel(Vector2 local)
    {
        if (coversFrame != Time.frameCount)
        {
            coversFrame = Time.frameCount;
            covers.Clear();
            for (int i = 0; i < canvasRect.childCount; i++)
            {
                var child = (RectTransform)canvasRect.GetChild(i);
                if (child == worldLayer || child == pinLayer || !child.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (child.TryGetComponent(out Image _))
                {
                    AddCover(child);
                    continue;
                }

                // A holder round its panel: its own cards.
                for (int j = 0; j < child.childCount; j++)
                {
                    var inner = (RectTransform)child.GetChild(j);
                    if (inner.gameObject.activeInHierarchy && inner.TryGetComponent(out Image _))
                    {
                        AddCover(inner);
                    }
                }
            }
        }

        foreach (Rect cover in covers)
        {
            if (cover.Contains(local))
            {
                return true;
            }
        }

        return false;
    }

    private void AddCover(RectTransform panel)
    {
        // A card faded out (the HUD's group, a hidden card's own) covers nothing.
        if (panel.TryGetComponent(out CanvasGroup group) && group.alpha <= 0.01f)
        {
            return;
        }

        panel.GetWorldCorners(coverCorners);
        Vector2 low = canvasRect.InverseTransformPoint(coverCorners[0]);
        Vector2 high = canvasRect.InverseTransformPoint(coverCorners[2]);
        covers.Add(Rect.MinMaxRect(low.x - CoverMargin, low.y - CoverMargin, high.x + CoverMargin, high.y + CoverMargin));
    }

    private static bool OnScreen(Camera camera, BuildingObject building, out Vector3 viewport)
    {
        viewport = camera.WorldToViewportPoint(building.transform.position + Vector3.up * MarkLift);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
    }

    // What a building's chip says, if anything: a plan, work ready, a dry field.
    private static bool MarkFor(BuildingObject building, out string icon, out string words, out bool warn)
    {
        icon = words = null;
        warn = false;
        if (building == null || !building.TryGetComponent(out Construction construction))
        {
            return false;
        }

        // The Homes overlay (KeeperOverlay): each house's level and quality, before anything else it would say.
        string home = KeeperOverlay.HomeWords(building);
        if (home != null)
        {
            icon = "House";
            words = home;
            return true;
        }

        if (construction.IsPlan)
        {
            icon = "Hammer";
            words = "Plan";
            return true;
        }

        // Found, never made by looking (StationQueue's getter creates one).
        StationQueue queue = !construction.IsBuilding && building.TryGetComponent(out CraftingStation station) ? GameSession.Here.Workshops.Find(station.Id) : null;
        // Stopped full of what only the player can collect (KeeperReadouts): before "N ready", which it also is.
        BenchStall stall = BenchStall.None;
        string why = queue != null ? KeeperReadouts.StationWhy(building, out stall) : null;
        if (why != null && stall == BenchStall.Full)
        {
            icon = "Cross";
            words = "Full";
            warn = true;
            return true;
        }

        if (queue != null && queue.OutputAmount > 0)
        {
            icon = "Star";
            words = $"{queue.OutputAmount} ready";
            return true;
        }

        // A field whose soil has dried (Fields): its crop slows until someone waters it.
        if (Fields.Grows(queue) && !queue.IsIdle && queue.Water <= 0f)
        {
            icon = "Drop";
            words = "Dry";
            warn = true;
            return true;
        }

        // Its worker is there and it can't go on: short of an input.
        if (why != null && stall == BenchStall.Short)
        {
            icon = "Cross";
            words = "Stalled";
            warn = true;
            return true;
        }

        // The keeper's priority (WorkRules), when it isn't Normal.
        WorkPriority priority = queue != null ? queue.Rules.Priority
            : construction.IsBuilding || !construction.IsStanding ? GameSession.Here.ScaffoldPriority(building.Id) : WorkPriority.Normal;
        if (priority != WorkPriority.Normal)
        {
            icon = PriorityIcon(priority);
            words = WorkRules.NameOf(priority);
            return true;
        }

        return false;
    }

    /// <summary>The picture for a priority: a bolt for High, an hourglass (later) for Low.</summary>
    public static string PriorityIcon(WorkPriority priority) => priority == WorkPriority.Now ? "Horn" : priority == WorkPriority.High ? "Bolt" : priority == WorkPriority.Low ? "Hourglass" : "Gear";

    /// <summary>The chip's words over <paramref name="building"/> ("3 ready", "Dry", "Plan"), or null.</summary>
    public static string MarkFor(BuildingObject building) => MarkFor(building, out _, out string words, out _) ? words : null;

    private Mark MarkAt(int index)
    {
        while (marks.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            var mark = new Mark();
            mark.Rect = HearthKit.Card(worldLayer, "Mark", 0f, 0f, 120f, 30f, 0.6f, style.Panel, 2f);
            mark.Rect.anchorMin = mark.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            mark.Rect.pivot = new Vector2(0.5f, 0f);
            mark.Rim = mark.Rect.Find("Rim").GetComponent<Image>();
            mark.Icon = HearthKit.Icon(mark.Rect, "Mark", 8f, 5f, 20f);
            mark.Words = Label("Words", mark.Rect, 32f, 0f, 80f, 30f, 15f, style.Text, TextAlignmentOptions.MidlineLeft);
            mark.Words.overflowMode = TextOverflowModes.Overflow;
            marks.Add(mark);
        }

        marks[index].Rect.gameObject.SetActive(true);
        return marks[index];
    }

    private static void SetMark(Mark mark, string icon, string words, bool warn)
    {
        string state = icon + words + warn;
        if (state == mark.Shown)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        mark.Shown = state;
        mark.Icon.sprite = style.Icon(icon);
        mark.Icon.enabled = mark.Icon.sprite != null;
        mark.Icon.color = warn ? Color.Lerp(style.Warning, style.Accent, 0.2f) : HearthKit.IconColour(icon);
        mark.Words.text = words;
        mark.Words.color = warn ? Color.Lerp(style.Warning, style.Text, 0.3f) : style.Text;
        mark.Rim.color = HearthKit.Faded(warn ? style.Warning : style.Accent, warn ? 0.85f : 0.6f);
        float width = 32f + Mathf.Ceil(mark.Words.GetPreferredValues(words).x) + 12f;
        mark.Rect.sizeDelta = new Vector2(width, 30f);
        mark.Words.rectTransform.sizeDelta = new Vector2(width - 36f, 30f);
    }

    // ----- What a pick is -----

    /// <summary>The tag's first line: the name, and a wish for a home still waiting (HomeWishes).</summary>
    public static string TitleOf(Component thing)
    {
        string wish = thing is ResidentNpc person && person.Resident != null ? HomeWishes.WishOf(GameSession.Here.Find(person.Resident)) : null;
        return wish != null ? $"{NameOf(thing)} · wishes: {wish}" : NameOf(thing);
    }

    /// <summary>Who or what a pick is called.</summary>
    public static string NameOf(Component thing) => thing switch
    {
        ResidentNpc person when person.Resident != null => person.Resident.DisplayName,
        PlayerKeeperWork _ => "You",
        BuildingObject building when building.Definition != null => building.Definition.DisplayName,
        HomePortal _ => "The Portal",
        Horse horse => horse.HorseName,
        Haulable cart => cart.TryGetComponent(out IInteractionName named) && !string.IsNullOrEmpty(named.InteractionName) ? named.InteractionName : "A cart",
        ResourceNode node when node.Definition != null => node.Definition.DisplayName,
        BoundaryStone stone => $"Stone of {stone.Region}",
        ILootSource loot => loot.Title,
        _ => thing != null ? thing.name : "",
    };

    /// <summary>A horse at a glance: tamed or wild, its bond, what it is doing.</summary>
    public static string HorseFact(Horse horse)
    {
        if (!horse.IsTamed)
        {
            return horse.State == Horse.Mode.Wild ? "A wild horse: tamed in person, with a rope and patience" : "Being tamed";
        }

        string doing = horse.Rider != null ? "ridden" : horse.IsStabled ? "in the stable" : horse.Order switch
        {
            Horse.Orders.Follow => "following its rider",
            Horse.Orders.Stay => "waiting where it was left",
            Horse.Orders.Work => "at work",
            _ => "grazing",
        };
        string owner = !horse.IsMine && !string.IsNullOrEmpty(horse.OwnerName) ? $"{horse.OwnerName}'s · " : "";
        return $"{owner}Bond {Mathf.RoundToInt(horse.CurrentBond())} of 100 · {doing}";
    }

    /// <summary>A cart at a glance: who has its shafts, or that it stands free.</summary>
    public static string CartFact(Haulable cart)
    {
        if (!cart.InUse)
        {
            return "Standing free: a worker near it takes it to carry more";
        }

        return cart.Hauler is Component holder && holder.TryGetComponent(out ResidentNpc person) && person.Resident != null
            ? $"{person.Resident.DisplayName} has it" : cart.Hauler is Component someone && someone.TryGetComponent(out Player _) ? "In a player's hands" : "In use";
    }

    /// <summary>A chest at a glance: its slots used of its room and the three things it holds most of; whether the Store key skips it.</summary>
    public static string ChestFact(StashChest chest)
    {
        ItemContainer items = GameSession.Stash.Items;
        int first = chest.FirstSlot;
        int room = chest.StashSlots;
        int used = 0;
        var held = new Dictionary<ItemDefinition, int>();
        for (int i = 0; i < room && first + i < items.SlotCount; i++)
        {
            ItemStack stack = items.GetSlot(first + i);
            if (!stack.IsEmpty)
            {
                used++;
                held.TryGetValue(stack.Item, out int count);
                held[stack.Item] = count + stack.Count;
            }
        }

        if (used == 0)
        {
            return $"Empty · room for {room}" + (chest.SkipsStore ? " · Store skips it" : "");
        }

        var most = new List<KeyValuePair<ItemDefinition, int>>(held);
        most.Sort((a, b) => b.Value.CompareTo(a.Value));
        var names = new List<string>();
        for (int i = 0; i < most.Count && i < 3; i++)
        {
            names.Add($"{most[i].Key.DisplayName} {most[i].Value}");
        }

        return $"{used} of {room} slots · {string.Join(", ", names)}" + (chest.SkipsStore ? " · Store skips it" : "");
    }

    /// <summary>The notice board at a glance: the asks posted now, each the thing wanted and how many ("Asks: Flour 6, Rough Hide 4").</summary>
    public static string BoardFact(HavenRequestSettings settings)
    {
        var asks = new List<string>();
        foreach (string id in GameSession.Here.Requests)
        {
            HavenRequestDefinition request = settings.Find(id);
            if (request != null && request.Wanted != null)
            {
                asks.Add($"{request.Wanted.DisplayName} {request.Count}");
            }
        }

        return asks.Count == 0 ? "No asks posted now: new ones come with a homecoming" : $"Asks: {string.Join(", ", asks)} · handed in in person";
    }

    /// <summary>What repairing <paramref name="construction"/> costs, each material as held/needed, green when there is enough and red
    /// when short (held in the chests and the player's bag: MaterialPool); "free" when it costs nothing.</summary>
    public static string RepairNeeds(Construction construction)
    {
        construction.RepairCost(out List<ResourceAmount> resources, out List<ItemAmount> items);
        if (resources.Count == 0 && items.Count == 0)
        {
            return "free";
        }

        Player player = KeeperView.Current != null ? KeeperView.Current.Player : null;
        if (player == null)
        {
            return AmountText.Describe(resources) + (resources.Count > 0 && items.Count > 0 ? ", " : "") + AmountText.Describe(items);
        }

        MaterialPool pool = MaterialPool.For(player.gameObject);
        UIStyle style = UIStyle.Current;
        return AmountText.HaveOfNeed(resources, items, pool.Have, pool.Have, style.Good, style.Danger);
    }

    /// <summary>One thing worth knowing at a glance: what a person is about, how far a scaffold has come, what a station is making.</summary>
    // card: for the selection card, where a damaged workplace keeps its own state (the repair's cost is on its Repair button).
    public static string FactOf(Component thing, bool card = false)
    {
        if (thing is ResidentNpc person)
        {
            // Their rank in their work, as a badge before the job (their job skill's level: ResidentTalents).
            ResidentRecord record = person.Resident != null ? GameSession.Here.Find(person.Resident) : null;
            string rank = record != null && person.Job != null ? ResidentTalents.RankName(record) : "";
            string job = person.Job != null ? (string.IsNullOrEmpty(rank) ? person.Job.DisplayName : $"{rank} {person.Job.DisplayName}") : "No work yet";
            return person.TryGetComponent(out ResidentLife life) ? $"{job} · {KeeperReadouts.PersonWhy(record, life, out _) ?? Doing(life)}" : job;
        }

        if (thing is BuildingObject building)
        {
            if (building.TryGetComponent(out Construction construction))
            {
                if (construction.IsPlan)
                {
                    return "Plan · waiting for its materials";
                }

                if (construction.IsBuilding)
                {
                    WorkPriority priority = GameSession.Here.ScaffoldPriority(building.Id);
                    return $"Scaffold · {Mathf.RoundToInt(construction.Share * 100f)}% built"
                           + (priority != WorkPriority.Normal ? $" · {WorkRules.NameOf(priority)} priority" : "");
                }

                // Hurt: what mending it takes against what the chests hold (the user, 2026-11-30); being mended, that.
                // On the card a damaged workplace says what its work is doing (why it stalled), the cost on its Repair button (the
                // review of 2026-11-30: the "Stalled" chip had no reason anywhere).
                string damaged = "";
                if (construction.CanOrderRepair)
                {
                    if (!card || !building.TryGetComponent(out CraftingStation _))
                    {
                        return $"Damaged · repair: {RepairNeeds(construction)}";
                    }

                    damaged = "Damaged · ";
                }

                if (construction.IsRepairing)
                {
                    return "Being mended by the builders";
                }

                // A house: who lives there.
                List<ResidentRecord> living = HavenHomes.LivingIn(building);
                if (living.Count > 0 && !building.TryGetComponent(out CraftingStation _))
                {
                    var names = new List<string>();
                    foreach (ResidentRecord one in living)
                    {
                        names.Add(one.Resident.DisplayName);
                    }

                    string who = names.Count <= 2 ? string.Join(" and ", names) : $"{names[0]}, {names[1]} and {names.Count - 2} more";
                    return $"Tier {Tiers.ToRoman(construction.Level)} · home of {who}";
                }

                // A chest: how full it is and what it holds most of (the feature research of 2026-11-30: chests as targets).
                if (building.TryGetComponent(out StashChest chest) && chest.IsStanding)
                {
                    return ChestFact(chest);
                }

                // The notice board: what the Haven's people ask for now (HavenRequestSettings; handed in in person).
                HavenRequestSettings requests = HavenRequestSettings.Current;
                if (requests.PostedAt != null && building.Definition == requests.PostedAt)
                {
                    return BoardFact(requests);
                }

                // Kept for someone lost on a raid (EmptyHouses): dark until a rumour leads to them.
                if (EmptyHouses.StandsEmpty(building))
                {
                    return EmptyHouses.Tell(EmptyHouses.WaitingFor(GameSession.Here, building.Id));
                }

                if (building.TryGetComponent(out CraftingStation station) && station.Queue != null)
                {
                    StationQueue queue = station.Queue;
                    // Why it stands still while its worker is at it (KeeperReadouts), before what it holds.
                    string why = KeeperReadouts.StationWhy(building, out _);
                    string making = why ?? (queue.OutputAmount > 0 ? $"{queue.OutputAmount} ready" : queue.QueuedCount > 0 ? $"{queue.QueuedCount} queued"
                        : KeeperReadouts.WorkerAt(queue) == null && WorksHere(station) ? "nobody works here" : "Idle");
                    WorkPriority priority = queue.Rules.Priority;
                    return $"{damaged}Tier {Tiers.ToRoman(construction.Level)} · {making}" + (priority != WorkPriority.Normal ? $" · {WorkRules.NameOf(priority)} priority" : "");
                }

                // A wall or gate: what it can take (the user, 2026-12-02).
                string toughness = BuildingToughness.IsDefence(building) ? BuildingToughness.Describe(building) : null;
                return $"{damaged}Tier {Tiers.ToRoman(construction.Level)}" + (toughness != null ? $" · {toughness}" : "");
            }

            return "Click to look closer";
        }

        if (thing is HomePortal)
        {
            return "Raids, the ward and the portal's tier";
        }

        if (thing is PlayerKeeperWork self)
        {
            return self.Words;
        }

        if (thing is Horse horse)
        {
            return HorseFact(horse);
        }

        if (thing is Haulable cart)
        {
            return CartFact(cart);
        }

        if (thing is ResourceNode node)
        {
            GatheringNodeDefinition kind = node.Definition;
            string by = kind == null ? "" : kind.GatherTool == ToolType.Sickle ? "cut with a sickle" : kind.GatherTool == ToolType.Pickaxe
                ? "your pick's work, too hard for the masons" : "gathered by hand";
            return $"Wild · {by}";
        }

        if (thing is BoundaryStone stone)
        {
            return LandWords(stone.Region);
        }

        if (thing is ILootSource loot)
        {
            int stacks = 0;
            ItemContainer items = loot.Items;
            for (int i = 0; items != null && i < items.SlotCount; i++)
            {
                stacks += items.GetSlot(i).IsEmpty ? 0 : 1;
            }

            int kinds = stacks + (loot.Resources != null ? loot.Resources.Count : 0);
            return kinds > 0 ? $"{kinds} {(kinds == 1 ? "thing" : "things")} to take, in person" : "Nothing left to take";
        }

        return "";
    }

    // A station some known trade keeps working on its own (its job has work orders): one with nobody at it is worth saying.
    private static bool WorksHere(CraftingStation station)
    {
        foreach (JobDefinition job in GameSession.Here.KnownJobs())
        {
            if (job != null && job.Workplace != null && job.Workplace.Station == station.Type && job.WorkOrders.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string Doing(ResidentLife life) => life.Activity switch
    {
        ResidentActivity.Work when life.OrderWords != null => life.OrderWords,
        ResidentActivity.Work when life.IsOnMark => life.IsQuarrying ? "breaking a marked rock" : "felling a marked tree",
        ResidentActivity.Work => life.IsBuilding ? "building" : life.IsQuarrying ? "quarrying stone" : life.IsFelling ? "felling the ring" : life.IsTakingWorkBack ? "taking work to the chests" : life.IsFetchingWater ? "fetching water" : life.IsHauling ? "fetching for work" : "at work",
        ResidentActivity.Meal => "eating",
        ResidentActivity.Fire => life.IsInScene ? "with a friend" : "by the fire",
        ResidentActivity.Sleep => life.IsIndoors ? "asleep at home" : "going to bed",
        ResidentActivity.Shelter => "sheltering",
        ResidentActivity.Outing => "out for a walk",
        _ => "",
    };

    // ----- The marking box (KeeperView: drag to mark, Shift-drag to clear) -----

    private RectTransform box;
    private Image boxFill;
    private Image boxRim;

    /// <summary>The box being dragged from <paramref name="from"/> to <paramref name="to"/> (screen points), warm for marking and red
    /// for clearing; hidden when not <paramref name="shown"/>.</summary>
    public void ShowBox(Vector2 from, Vector2 to, bool shown, bool clearing)
    {
        if (!shown)
        {
            if (box != null)
            {
                box.gameObject.SetActive(false);
            }

            return;
        }

        UIStyle style = UIStyle.Current;
        if (box == null)
        {
            box = CodeUI.At("Mark Box", canvasRect, 0f, 0f, 10f, 10f);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
            box.pivot = Vector2.zero;
            boxFill = box.gameObject.AddComponent<Image>();
            boxFill.raycastTarget = false;
            boxRim = HearthKit.Rim(box, 1f, 2f);
        }

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, Vector2.Min(from, to), null, out Vector2 low)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, Vector2.Max(from, to), null, out Vector2 high))
        {
            return;
        }

        Color tone = clearing ? style.Danger : style.AccentBright;
        boxFill.color = HearthKit.Faded(tone, 0.12f);
        boxRim.color = HearthKit.Faded(tone, 0.9f);
        box.anchoredPosition = low;
        box.sizeDelta = high - low;
        box.gameObject.SetActive(true);
    }

    /// <summary>Puts a pick's portraits over the selection card away; false when none were shown.</summary>
    public bool CloseChoices()
    {
        if (selection == null || !selection.IsChoosing)
        {
            return false;
        }

        selection.CloseChoices();
        return true;
    }

    // ----- A box being dragged for a ring: how many it takes, beside the pointer -----

    private RectTransform boxCount;
    private TMP_Text boxCountLabel;

    /// <summary>The count beside a ring's box being drawn ("14 trees"), at <paramref name="screen"/>; hidden for null.</summary>
    public void ShowBoxCount(Vector2? screen, string words)
    {
        if (!screen.HasValue || string.IsNullOrEmpty(words))
        {
            if (boxCount != null)
            {
                boxCount.gameObject.SetActive(false);
            }

            return;
        }

        if (boxCount == null)
        {
            boxCount = HearthKit.Card(canvasRect, "Box Count", 0f, 0f, 120f, 30f, 0.6f, Ground);
            boxCount.anchorMin = boxCount.anchorMax = new Vector2(0.5f, 0.5f);
            boxCount.pivot = new Vector2(0f, 1f);
            boxCountLabel = Label("Count", boxCount, 10f, 4f, 100f, 22f, 15f, UIStyle.Current.AccentBright);
            boxCountLabel.overflowMode = TextOverflowModes.Overflow;
            boxCount.GetComponent<Image>().raycastTarget = false;
        }

        boxCountLabel.text = words;
        boxCount.sizeDelta = new Vector2(Mathf.Ceil(boxCountLabel.GetPreferredValues(words).x) + 20f, 30f);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen.Value, null, out Vector2 local))
        {
            boxCount.anchoredPosition = local + new Vector2(16f, -16f);
        }

        boxCount.gameObject.SetActive(true);
    }

    // ----- The Mark tool's filter: trees and rocks, only trees, only rocks (a mouse's; a pad picks it from the RT radial) -----

    private RectTransform filterCard;
    private readonly List<(KeeperView.MarkFilter filter, Image fill, Image rim, Image icon)> filterButtons =
        new List<(KeeperView.MarkFilter, Image, Image, Image)>();

    private void BuildFilter()
    {
        UIStyle style = UIStyle.Current;
        const float size = 34f;
        const float gap = 4f;
        filterCard = HearthKit.Card(canvasRect, "Mark Filter", 0f, 0f, 8f * 2f + 3f * size + 2f * gap, size + 12f, 0.6f, Ground);
        filterCard.anchorMin = filterCard.anchorMax = new Vector2(0.5f, 0f);
        filterCard.pivot = new Vector2(1f, 0f);
        RectTransform barRect = bar.Root;
        float right = barRect.anchoredPosition.x + barRect.sizeDelta.x * (1f - barRect.pivot.x);
        filterCard.anchoredPosition = new Vector2(right, barRect.anchoredPosition.y + barRect.sizeDelta.y + 6f);
        (KeeperView.MarkFilter filter, string icon)[] kinds =
        {
            (KeeperView.MarkFilter.Both, "Pencil"), (KeeperView.MarkFilter.Trees, "Axe"), (KeeperView.MarkFilter.Rocks, "Pickaxe"),
        };
        for (int i = 0; i < kinds.Length; i++)
        {
            KeeperView.MarkFilter filter = kinds[i].filter;
            RectTransform rect = At(kinds[i].icon, filterCard, 8f + i * (size + gap), 6f, size, size);
            Image fill = HearthKit.Sliced(rect.gameObject.AddComponent<Image>(), style.Card, 1.6f);
            Image rim = HearthKit.Rim(rect, 0.5f, 1.6f);
            var press = rect.gameObject.AddComponent<Button>();
            press.targetGraphic = fill;
            HearthKit.Tint(press);
            UIHighlight.On(rect.gameObject);
            press.onClick.AddListener(() => { if (KeeperView.Current != null) { KeeperView.Current.SetMarkFilter(filter); } });
            var hover = rect.gameObject.AddComponent<UIHover>();
            hover.Entered = () => tip.Show(KeeperView.FilterWords(filter), "What a click or a box marks.", rect);
            hover.Exited = tip.Hide;
            Image icon = HearthKit.Icon(rect, kinds[i].icon, 5f, 5f, size - 10f);
            filterButtons.Add((filter, fill, rim, icon));
        }

        filterCard.gameObject.SetActive(false);
    }

    private void RefreshFilter()
    {
        KeeperView view = KeeperView.Current;
        bool shown = view != null && view.IsMarking && !InputDevices.UsingGamepad;
        if (filterCard.gameObject.activeSelf != shown)
        {
            filterCard.gameObject.SetActive(shown);
        }

        if (!shown)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        foreach ((KeeperView.MarkFilter filter, Image fill, Image rim, Image icon) in filterButtons)
        {
            bool lit = view.Filter == filter;
            fill.color = lit ? style.ControlOn : style.Control;
            rim.color = HearthKit.Faded(lit ? style.AccentBright : style.Accent, lit ? 0.95f : 0.5f);
        }
    }

    // ----- Building it -----

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        canvasRect = (RectTransform)root;
        group = root.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        worldLayer = Stretch("World Marks", root);
        // The tidings' pins over every other chip (made once, its own layer: re-ordering chips each frame re-batched the canvas).
        pinLayer = Stretch("Tiding Pins", root);
        tip = new KeeperTip(canvasRect);

        // The view's name, carved over the ground for a moment as it opens (the display face, as a window's title).
        title = Label("Title", root, 0f, 0f, 760f, 64f, 40f, style.Text, TextAlignmentOptions.Center);
        title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        // Below the strips along the top, where an area's name comes up.
        title.rectTransform.anchoredPosition = new Vector2(0f, -150f);
        title.overflowMode = TextOverflowModes.Overflow;
        title.text = "The Keeper's View";
        style.Display(title);

        stores = new KeeperStores(canvasRect, tip);
        alerts = new KeeperAlerts(canvasRect, tip);
        readiness = new KeeperReadiness(canvasRect, tip);
        log = new KeeperLogCard(canvasRect, tip);
        people = new KeeperPeople(canvasRect, tip);
        customs = new KeeperCustomsCard(canvasRect);
        tiding = new KeeperTidingCard(canvasRect);
        bar = new KeeperCommandBar(canvasRect, tip, Commands());

        // The keys, small, over the bar.
        // Small and quiet: a reminder, not a line of the HUD (the world is the main thing).
        keys = Label("Keys", root, 0f, 0f, 1100f, 20f, 13f, HearthKit.Faded(style.Text, 0.7f), TextAlignmentOptions.Center);
        keys.rectTransform.anchorMin = keys.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        keys.rectTransform.pivot = new Vector2(0.5f, 0f);
        keys.rectTransform.anchoredPosition = new Vector2(0f, bar.Root.anchoredPosition.y + bar.Root.sizeDelta.y + 8f);
        keys.overflowMode = TextOverflowModes.Overflow;
        style.OnWorld(keys);

        // The card beside the pointer: a picture, the name and one fact.
        tagBox = HearthKit.Card(root, "Tag", 0f, 0f, TagWidth, TagHeight, 0.55f, Ground);
        tagBox.anchorMin = tagBox.anchorMax = new Vector2(0.5f, 0.5f);
        RectTransform frame = HearthKit.Card(tagBox, "Frame", 8f, 8f, 50f, 50f, 0.6f, style.Inset);
        tagPicture = At("Picture", frame, 2f, 2f, 46f, 46f).gameObject.AddComponent<Image>();
        tagPicture.preserveAspect = true;
        tagPicture.raycastTarget = false;
        frame.Find("Rim").SetAsLastSibling();
        tagInitial = Label("Initial", frame, 0f, 0f, 50f, 50f, 26f, style.Accent, TextAlignmentOptions.Center);
        tagInitial.overflowMode = TextOverflowModes.Overflow;
        if (style.TitleFont != null)
        {
            tagInitial.font = style.TitleFont;
        }

        tagName = Label("Name", tagBox, 70f, 8f, TagWidth - 88f, 26f, 19f, style.Text);
        tagName.overflowMode = TextOverflowModes.Overflow;
        tagFact = Label("Fact", tagBox, 70f, 36f, TagWidth - 88f, 22f, 15f, style.Muted);
        tagFact.overflowMode = TextOverflowModes.Overflow;
        // What a right-click does, and that a click shows the commands (step 1's hint line).
        tagHint = Label("Hint", tagBox, 70f, 60f, TagWidth - 88f, 20f, 14f, style.Accent);
        tagHint.overflowMode = TextOverflowModes.Overflow;
        tagBox.gameObject.SetActive(false);

        // The selection card: what is picked and its commands, over the bar's left end.
        selection = new KeeperSelectionCard(canvasRect, tip);
        selection.DockAbove(bar.Root);
        BuildFilter();

        // A small scene's chip over the two, clicked to hear them (SmallScenes).
        sceneChip = HearthKit.Card(worldLayer, "Scene Mark", 0f, 0f, 160f, 34f, 0.8f, style.ControlOn, 2f);
        sceneChip.anchorMin = sceneChip.anchorMax = new Vector2(0.5f, 0.5f);
        sceneChip.pivot = new Vector2(0.5f, 0f);
        Image sceneHit = sceneChip.GetComponent<Image>();
        sceneHit.raycastTarget = true;
        var sceneButton = sceneChip.gameObject.AddComponent<Button>();
        sceneButton.targetGraphic = sceneHit;
        HearthKit.Tint(sceneButton);
        UIHighlight.On(sceneChip.gameObject);
        sceneButton.onClick.AddListener(() =>
        {
            if (SmallScenes.Current != null)
            {
                SmallScenes.Current.Tell();
            }
        });
        var sceneHover = sceneChip.gameObject.AddComponent<UIHover>();
        sceneHover.Entered = () => tip.Show("A small scene", "Two friends in their free time. Click to hear them; those near are cheered when it ends.", sceneChip);
        sceneHover.Exited = tip.Hide;
        HearthKit.Icon(sceneChip, "Spark", 12f, 6f, 22f);
        sceneLabel = Label("Doing", sceneChip, 42f, 0f, 110f, 34f, 16f, style.AccentBright, TextAlignmentOptions.MidlineLeft);
        sceneLabel.overflowMode = TextOverflowModes.Overflow;
        sceneChip.gameObject.SetActive(false);

        // The controller's reticle: what is in the middle of the screen is what A picks.
        reticle = Box("Reticle", root, new Vector2(0.5f, 0.5f), new Vector2(22f, 22f), Vector2.zero);
        var dot = reticle.gameObject.AddComponent<Image>();
        dot.color = new Color(style.Accent.r, style.Accent.g, style.Accent.b, 0.85f);
        dot.raycastTarget = false;
        reticle.gameObject.SetActive(false);
    }

    // The picked building, when it could be repaired (Construction.CanOrderRepair); else null.
    private static Construction RepairPick()
    {
        BuildingObject picked = KeeperView.Current != null ? KeeperView.Current.PickedBuilding : null;
        return picked != null && picked.TryGetComponent(out Construction construction) && construction.CanOrderRepair ? construction : null;
    }

    /// <summary>Orders a repair (the bar's button and its key): the picked damaged building, or with none, every damaged one.</summary>
    public static void OrderRepair()
    {
        if (HavenVisit.IsVisiting)
        {
            GameMessages.Post("Repairs are your own Haven's, not a friend's.", MessageKind.Warning);
            return;
        }

        GameObject player = Player.Current != null ? Player.Current.gameObject : null;
        Construction picked = RepairPick();
        if (picked != null)
        {
            picked.TryOrderRepair(player);
        }
        else if (BuildingRepairs.NeedingRepair().Count == 0)
        {
            GameMessages.Post("Nothing needs repair.", MessageKind.Info);
        }
        else
        {
            BuildingRepairs.OrderAll(player);
        }
    }

    // The orders, in their groups: the Haven's work, its defence, and the Haven itself.
    private static List<(string, KeeperCommandBar.Command[])> Commands()
    {
        KeeperView View() => KeeperView.Current;
        string Visiting(string what) => HavenVisit.IsVisiting ? $"{what} your own Haven's, not a friend's." : null;
        return new List<(string, KeeperCommandBar.Command[])>
        {
            ("Work", new[]
            {
                new KeeperCommandBar.Command
                {
                    Icon = "Axe", Caption = "Fell", Title = () => "Fell a ring of trees",
                    Why = () => KeeperView.WhyNoRing(RingKind.Fell), Lit = () => View() != null && View().IsDrawing(RingKind.Fell),
                    Count = () => KeeperView.RingsOf(RingKind.Fell),
                    Words = () => "Draw a ring on the ground: the woodcutters fell its grown trees when their bench has nothing to do, take the " +
                                  "logs to the chests and plant saplings behind.",
                    Run = () => View()?.ToggleRing(RingKind.Fell),
                    Key = () => GameInput.KeeperFell,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Pickaxe", Caption = "Quarry", Title = () => "Quarry a ring of stone",
                    Why = () => KeeperView.WhyNoRing(RingKind.Quarry), Lit = () => View() != null && View().IsDrawing(RingKind.Quarry),
                    Count = () => KeeperView.RingsOf(RingKind.Quarry),
                    Words = () => "Draw a ring round boulders or an outcrop: the masons break what a Tier I pickaxe can and carry the stone to the " +
                                  "chests. Stone that grows back keeps the quarry open.",
                    Run = () => View()?.ToggleRing(RingKind.Quarry),
                    Key = () => GameInput.KeeperQuarry,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Pencil", Caption = "Mark", Title = () => "Mark one tree or rock",
                    Why = KeeperView.WhyNoMark, Lit = () => View() != null && View().IsMarking,
                    Count = () => KeeperView.MarksOf(RingKind.Fell) + KeeperView.MarksOf(RingKind.Quarry),
                    Words = () => "Click single trees and rocks, or drag a box over many (Shift-drag clears marks): a woodcutter or mason takes " +
                                  "each when their bench has nothing to do, and the logs or stone go to the chests. The three buttons over the bar " +
                                  "mark trees and rocks, only trees or only rocks.",
                    Run = () => View()?.ToggleMark(),
                    Key = () => GameInput.KeeperMark,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Wheat", Caption = "Plant", Title = () => "Plant saplings",
                    Why = PlantingOrders.WhyNot, Lit = () => View() != null && View().IsPlanting,
                    Count = () => PlantingOrders.All.Count,
                    Words = () =>
                    {
                        PlantingOrders.SaplingInStores(out int free);
                        return $"Click where a sapling should go, or drag a box to plant them evenly ({free} in the stores). Whoever is free " +
                               "fetches one from a chest and plants it, and so do your own hands while you look over the Haven. A right-click on " +
                               "bare ground offers one too.";
                    },
                    Run = () => View()?.TogglePlanting(),
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Cross", Caption = "Area", Title = () => "Clear an area",
                    Why = KeeperView.WhyNoClear, Lit = () => View() != null && View().IsClearing,
                    Words = () => "Drag a box: the rings, marks and guard posts in it go. A click takes away the one under it.",
                    Run = () => View()?.ToggleClearArea(),
                    Key = () => GameInput.KeeperClearArea,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Cross", Caption = "Clear", Title = () => "Clear the rings",
                    Why = () => Visiting("Rings are") ?? (GameSession.Here.Rings.Count == 0 ? "No rings are drawn." : null),
                    Count = () => GameSession.Here.Rings.Count,
                    Words = () => "Every ring and mark goes; the woodcutters and masons go back to their own work.",
                    Run = () => View()?.ClearRings(),
                    Key = () => GameInput.KeeperClearRings,
                },
            }),
            ("People", new[]
            {
                new KeeperCommandBar.Command
                {
                    Icon = "Lead", Caption = "Order", Title = () => View()?.PickedPerson?.Resident != null ? $"Send {View().PickedPerson.Resident.DisplayName}" : "Give an order",
                    Why = () => View()?.WhyNoOrder(), Lit = () => View() != null && View().IsOrdering,
                    Words = () => "Pick someone, then click what they should do now: a tree or rock to take, a scaffold to raise, or a workplace " +
                                  "whose work becomes theirs. They see to it before their own work, at any hour but danger's.",
                    Run = () => View()?.BeginOrder(),
                    Key = () => GameInput.KeeperOrder,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Bolt", Caption = "Priority", Title = () => "Put work first, or last",
                    Why = KeeperView.WhyNoPriority, Lit = () => View() != null && View().IsSettingPriority,
                    Words = () => "Click a workplace, a scaffold or a ring: each click walks it Normal, High, Now, Low. High work is done before the " +
                                  "usual order (a bench before helping build, a ring before the bench), Low after it. Stock targets are set on a " +
                                  "worker's page.",
                    Run = () => View()?.TogglePriority(),
                    Key = () => GameInput.KeeperPriority,
                },
            }),
            ("Defence", new[]
            {
                new KeeperCommandBar.Command
                {
                    Icon = "Flag", Caption = "Post", Title = () => "Set a guard post",
                    Why = KeeperView.WhyNoPost, Lit = () => View() != null && View().IsSettingPost, Count = () => GameSession.Here.Posts.Count,
                    Words = () => $"Where a guard stands when called out: a breach, a corruption night or the horn. Up to {GuardPosts.Cap(DefenceSettings.Current)} " +
                                  "while the defences built hold that many.",
                    Run = () => View()?.TogglePost(),
                    Key = () => GameInput.KeeperPost,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Horn", Caption = "Horn", Title = () => HavenHorn.IsSounding ? "Stand them down" : "Sound the horn",
                    Why = () => HavenHorn.IsSounding ? null : HavenHorn.WhyNot(), Lit = () => HavenHorn.IsSounding,
                    Words = () => HavenHorn.IsSounding
                        ? "Sound it again, twice, and everyone goes back to their day."
                        : $"For {Mathf.RoundToInt(DefenceSettings.Current.HornSeconds)} seconds the guards go to their posts and everyone else to the portal.",
                    Run = () => View()?.SoundHorn(),
                    Key = () => GameInput.KeeperHorn,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Cross", Caption = "Clear", Title = () => "Clear the posts",
                    Why = () => Visiting("Posts are") ?? (GameSession.Here.Posts.Count == 0 ? "No posts are set." : null),
                    Count = () => GameSession.Here.Posts.Count,
                    Words = () => "Every post goes; called out, the guards stand where they did before posts.",
                    Run = () => View()?.ClearPosts(),
                    Key = () => GameInput.KeeperClearPosts,
                },
            }),
            // What to look at (Docs/KeepersViewResearch_2026-11-30.md Steps 3, 5 and 8): read only, nothing to manage.
            ("Views", new[]
            {
                new KeeperCommandBar.Command
                {
                    Icon = "Sword", Caption = "Ready", Title = () => "Ready for the next raid",
                    Lit = () => View() != null && View().ReadinessShown,
                    Words = () => "What the Haven gives your next raid: time out there, Well Rested, rumours, who can go along and who is spoiling " +
                                  "for a fight, food and charcoal while you are away, and what the next plan still lacks.",
                    Run = () => View()?.ToggleReadiness(),
                    Key = () => GameInput.KeeperReady,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Eye", Caption = "Overlay", Title = () => $"Overlay: {KeeperOverlay.NameOf(KeeperOverlay.Mode)}",
                    Lit = () => KeeperOverlay.Mode != KeeperOverlayMode.Off,
                    Words = () => "Each press shows the next: the light (lit ground in gold, torches with nothing to burn in red), the homes " +
                                  "(each house's level and quality), the reach (each workplace's walk to a chest), the people (a mark over anyone idle, " +
                                  "stalled, low or inspired), then none.",
                    Run = KeeperOverlay.Next,
                    Key = () => GameInput.KeeperOverlay,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Path", Caption = "Map", Title = () => View() != null && View().IsAtMap ? "Back down to the Haven" : "Up to the map",
                    Lit = () => View() != null && View().IsAtMap,
                    Words = () => "The view rises into a map of the Haven: buildings as pictures, the lands in their colours, where tidings " +
                                  "happened. Pressed again, it comes back down. The wheel goes there too.",
                    Run = () => View()?.ToggleMap(),
                    Key = () => GameInput.KeeperMap,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Book", Caption = "Log", Title = () => "The keeper's log",
                    Lit = () => View() != null && View().LogShown,
                    Words = () => "What happened at home, newest first: buildings raised, people inspired or hungry, wishes met, torches dark. " +
                                  "Click a line to look there.",
                    Run = () => View()?.ToggleLog(),
                    Key = () => GameInput.KeeperLog,
                },
            }),
            ("Haven", new[]
            {
                new KeeperCommandBar.Command
                {
                    Icon = "Hammer", Caption = "Build", Title = () => "Build",
                    Why = () => Visiting("Building is"),
                    Words = () => "The build menu: place a building here, or lay out a plan the builders raise once the chests hold its materials.",
                    Run = () => View()?.OpenBuildMenu(),
                    Key = () => GameInput.Build,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Heart", Caption = "Repair",
                    Title = () => RepairPick() != null ? $"Repair the {RepairPick().Definition.DisplayName}" : "Repair the damaged",
                    Why = () => Visiting("Repairs are") ?? (RepairPick() == null && BuildingRepairs.NeedingRepair().Count == 0 ? "Nothing needs repair." : null),
                    Count = () => BuildingRepairs.NeedingRepair().Count,
                    Words = () => "Order a repair, paid now from the chests: the builders mend it over time, longer the more it is hurt. With " +
                                  "a damaged building picked, that one; with none, every one, broken first, as far as the materials go.",
                    Run = OrderRepair,
                    Key = () => GameInput.KeeperRepair,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Wheel", Caption = "Move",
                    Title = () => View()?.PickedBuilding?.Definition != null ? $"Move the {View().PickedBuilding.Definition.DisplayName}" : "Move a building",
                    Why = KeeperView.WhyNoBuildingChange,
                    Words = () => "Lift the picked building and set it down somewhere else; with none picked, click the one to move.",
                    Run = () => View()?.MoveBuilding(),
                    Key = () => GameInput.KeeperMove,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Return", Caption = "Take down",
                    Title = () => View()?.PickedBuilding?.Definition != null ? $"Take down the {View().PickedBuilding.Definition.DisplayName}" : "Take a building down",
                    Why = KeeperView.WhyNoBuildingChange,
                    Words = () => "Take the picked building down (you are asked first): everything it cost comes back. With none picked, click the one.",
                    Run = () => View()?.TakeDownBuilding(),
                    Key = () => GameInput.KeeperTakeDown,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "House", Caption = "Haven", Title = () => "The Haven",
                    Words = () => "Its people, buildings, lands and stores.",
                    Run = () =>
                    {
                        if (HavenWindow.Current != null)
                        {
                            HavenWindow.Current.Open();
                        }
                    },
                    Key = () => GameInput.Haven,
                },
                new KeeperCommandBar.Command
                {
                    Icon = "Return", Caption = "Back", Title = () => "Back to your feet",
                    Words = () => $"The camera comes back down to your character ({GameInput.KeyLabel(InputDevices.UsingGamepad ? GameInput.Back : GameInput.KeeperView)}).",
                    Run = () => View()?.Close(null),
                    Key = () => GameInput.KeeperView,
                },
            }),
        };
    }

    /// <summary>The orders' looks written again now (an order given by its key, not its button).</summary>
    public void RefreshCommands() => bar?.Refresh(true);

    private void Update()
    {
        shown = Mathf.MoveTowards(shown, wanted ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        group.alpha = shown;
        group.blocksRaycasts = shown > 0.5f;
        if (!wanted && shown <= 0f)
        {
            gameObject.SetActive(false);
            return;
        }

        // The view's name, a moment as it opens, then away.
        float since = Time.unscaledTime - openedAt;
        title.alpha = Mathf.Clamp01(1f - (since - TitleSeconds) / 0.8f);

        if (Time.unscaledTime >= nextBarRead)
        {
            nextBarRead = Time.unscaledTime + 0.25f;
            // Nobody to order about yet (the opening): the bar stays away (KeeperViewSettings › Early › Look Only).
            bool orders = KeeperView.Current == null || !KeeperView.Current.IsLookOnly;
            if (bar.Root.gameObject.activeSelf != orders)
            {
                bar.Root.gameObject.SetActive(orders);
                keysChanges = -1;
            }

            bar.Refresh();
            RefreshFilter();
        }

        if (Time.unscaledTime >= nextSideRead)
        {
            nextSideRead = Time.unscaledTime + 0.5f;
            stores.Refresh();
            alerts.Refresh();
            people.Refresh();
            readiness.Refresh();
            log.Refresh();
            customs.Refresh();
            tiding.Refresh();
        }

        // Key names follow a rebind and the device in hand.
        int changes = InputRebinds.Changes * 2 + (InputDevices.UsingGamepad ? 1 : 0);
        if (changes != keysChanges)
        {
            keysChanges = changes;
            // New words are shown again for a while (a rebind, a pad picked up).
            keysShownAt = Time.unscaledTime;
            keys.text = !bar.Root.gameObject.activeSelf
                ? (InputDevices.UsingGamepad
                    ? $"{Key(GameInput.KeeperPan)} pan   ·   {Key(GameInput.CameraLookStick)} turn and zoom   ·   {Key(GameInput.Back)} back"
                    : $"{Key(GameInput.KeeperPan)} pan   ·   {Key(GameInput.KeeperTurn)} turn   ·   wheel zoom   ·   " +
                      $"{Key(GameInput.KeeperView)} back down")
                : InputDevices.UsingGamepad
                ? $"{Key(GameInput.KeeperPan)} pan   ·   {Key(GameInput.CameraLookStick)} turn and zoom   ·   {Key(GameInput.KeeperSelect)} pick   ·   " +
                  $"{Pair(GameInput.KeeperCommand)} orders   ·   {Pair(GameInput.KeeperPerson)} people   ·   {Pair(GameInput.KeeperAlert)} alerts   ·   " +
                  $"{Key(GameInput.KeeperFindMe)} your character   ·   {Key(GameInput.Back)} back"
                : $"{Key(GameInput.KeeperPan)} pan   ·   {Key(GameInput.KeeperTurn)} turn   ·   wheel zoom   ·   {Key(GameInput.KeeperSelect)} pick   ·   " +
                  $"{Key(GameInput.KeeperFollow)} follow   ·   {Key(GameInput.KeeperPerson)} people   ·   {Key(GameInput.KeeperAlert)} alerts   ·   " +
                  $"{Key(GameInput.KeeperFindMe)} your character";
        }

        // The key line a reminder as the view opens, then gone (the review of 2026-11-30: the world is the main thing).
        // On a pad the line stays: it is the only place its orders, people and alerts buttons are named.
        float shownFor = Time.unscaledTime - Mathf.Max(openedAt, keysShownAt);
        keys.alpha = InputDevices.UsingGamepad ? 1f : Mathf.Clamp01(1f - (shownFor - KeysSeconds) / 1.5f);
    }

    private const float KeysSeconds = 10f;

    /// <summary>The ground of the view's panels: the kit's walnut, the Haven showing through (KeeperViewSettings.PanelAlpha).</summary>
    public static Color Ground => HearthKit.Faded(UIStyle.Current.Panel, KeeperViewSettings.Current.PanelAlpha);
    private float keysShownAt = -100f;

    // Both ends of a pad axis (the d-pad's left and right, the bumpers), as their glyphs.
    private static string Pair(UnityEngine.InputSystem.InputAction action)
    {
        if (action == null)
        {
            return "";
        }

        string pair = "";
        for (int i = 0; i < action.bindings.Count; i++)
        {
            if (action.bindings[i].isPartOfComposite)
            {
                pair += GameInput.PadLabel(action, i);
            }
        }

        return pair;
    }

    private static string Key(UnityEngine.InputSystem.InputAction action)
    {
        if (action == null)
        {
            return "";
        }

        string single = GameInput.KeyLabel(action);
        return single.Length > 0 || InputDevices.UsingGamepad ? single : CompositeLabel(action);
    }

    // Keys in a composite (WASD, Q/E), as the keyboard shows them and after any rebind: GameInput.KeyLabel names single keys only.
    private static string CompositeLabel(UnityEngine.InputSystem.InputAction action)
    {
        var parts = new List<string>();
        UnityEngine.InputSystem.InputBinding group = UnityEngine.InputSystem.InputBinding.MaskByGroup("Keyboard&Mouse");
        bool inFirst = false;
        for (int i = 0; i < action.bindings.Count; i++)
        {
            UnityEngine.InputSystem.InputBinding binding = action.bindings[i];
            if (binding.isComposite)
            {
                if (inFirst)
                {
                    break;
                }

                continue;
            }

            if (binding.isPartOfComposite && group.Matches(binding))
            {
                inFirst = true;
                parts.Add(GameInput.Readable(action.GetBindingDisplayString(i, UnityEngine.InputSystem.InputBinding.DisplayStringOptions.DontIncludeInteractions),
                    binding.effectivePath));
            }
        }

        // Up, down, left, right read as W S A D: in the order players know (W A S D).
        if (parts.Count == 4)
        {
            parts = new List<string> { parts[0], parts[2], parts[1], parts[3] };
        }

        bool letters = parts.TrueForAll(part => part.Length == 1);
        return string.Join(letters && parts.Count == 4 ? "" : "/", parts);
    }
}
