using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The player's animals at a glance (Docs/TamingResearch_2026-12-05.md), small as the horse's HUD is: a picture chip each, left of the
/// minimap, no words. The raven's darkens with a sweep while it rests and breathes while it is out; the hound's carries a thin health bar
/// and turns red when it is down. HUD density (HudRules): Full shows them whenever there is an animal; Contextual shows the raven while it
/// is out or resting (and a moment once ready) and the hound while it is hurt; Minimal only a downed hound. Hidden behind windows and the
/// world map. Built in code, made by itself.
/// </summary>
public sealed class BeastHud : MonoBehaviour
{
    private const float Chip = 46f;
    private const float Spacing = 8f;
    private const float Gap = 14f;
    private const float MinimapMargin = 26f;
    private const float ReadyLingers = 3f;

    private static BeastHud current;
    private CanvasGroup group;
    private RectTransform row;
    private Card raven;
    private Card hound;
    private float readySince = -99f;
    private bool wasResting;

    private sealed class Card
    {
        public RectTransform Root;
        public Image Picture;
        public Image Sweep;
        public Image Rim;
        public RectTransform Bar;
        public Image BarFill;
        public CanvasGroup Fade;
        public TMP_Text Key;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        current = null;
        solid = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Make()
    {
        if (current != null)
        {
            return;
        }

        var root = new GameObject("Beast HUD");
        DontDestroyOnLoad(root);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 71;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        current = root.AddComponent<BeastHud>();
        current.group = root.AddComponent<CanvasGroup>();
        current.group.blocksRaycasts = false;
        current.group.interactable = false;
        current.Build(root.transform);
    }

    // A filled image needs a sprite to fill: one plain white one, made here and destroyed with the HUD.
    private static Sprite solid;

    private static Sprite Solid()
    {
        if (solid == null)
        {
            solid = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f, 100f);
            solid.name = "Beast HUD Solid";
        }

        return solid;
    }

    private void OnDestroy()
    {
        if (solid != null)
        {
            Destroy(solid);
            solid = null;
        }

        if (current == this)
        {
            current = null;
        }
    }

    private void Build(Transform root)
    {
        row = CodeUI.Box("Chips", root, new Vector2(1f, 0f), new Vector2(Chip * 2f + Spacing, Chip), Vector2.zero);
        row.pivot = new Vector2(1f, 0f);
        hound = MakeCard(row, "Hound", 0f, true);
        raven = MakeCard(row, "Raven", -(Chip + Spacing), false);
    }

    private static Card MakeCard(RectTransform parent, string name, float x, bool bar)
    {
        UIStyle style = UIStyle.Current;
        var card = new Card { Root = CodeUI.Box(name, parent, new Vector2(1f, 0f), Vector2.one * Chip, Vector2.zero) };
        card.Root.pivot = new Vector2(1f, 0f);
        card.Root.anchoredPosition = new Vector2(x, 0f);
        card.Fade = card.Root.gameObject.AddComponent<CanvasGroup>();
        card.Rim = card.Root.gameObject.AddComponent<Image>();
        card.Rim.sprite = style.CardRim;
        card.Rim.type = Image.Type.Sliced;
        card.Rim.color = style.Accent;
        card.Rim.raycastTarget = false;

        RectTransform inner = CodeUI.Stretch("Picture", card.Root);
        inner.offsetMin = Vector2.one * 3f;
        inner.offsetMax = -Vector2.one * 3f;
        inner.gameObject.AddComponent<RectMask2D>();
        card.Picture = inner.gameObject.AddComponent<Image>();
        card.Picture.preserveAspect = false;
        card.Picture.raycastTarget = false;

        RectTransform sweep = CodeUI.Stretch("Sweep", inner);
        sweep.offsetMin = sweep.offsetMax = Vector2.zero;
        card.Sweep = sweep.gameObject.AddComponent<Image>();
        card.Sweep.sprite = Solid();
        // Opaque: this canvas blends dark see-through colours very faintly (Linear), so the rest still to come is a solid wedge, the
        // classic cooldown pie.
        card.Sweep.color = new Color(0.07f, 0.05f, 0.035f, 1f);
        card.Sweep.type = Image.Type.Filled;
        card.Sweep.fillMethod = Image.FillMethod.Radial360;
        card.Sweep.fillOrigin = (int)Image.Origin360.Top;
        card.Sweep.fillClockwise = false;
        card.Sweep.fillAmount = 0f;
        card.Sweep.raycastTarget = false;

        if (bar)
        {
            card.Bar = CodeUI.At("Health", card.Root, 6f, Chip - 9f, Chip - 12f, 4f);
            card.Bar.gameObject.AddComponent<Image>().color = style.Track;
            RectTransform fill = CodeUI.Stretch("Fill", card.Bar);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            card.BarFill = fill.gameObject.AddComponent<Image>();
            card.BarFill.raycastTarget = false;
        }

        // Its key, small in the top-left corner on a dark plate (the design review of 2026-12-05: the keys were taught once, in the feed).
        RectTransform plate = CodeUI.At("Key", card.Root, -4f, -4f, 22f, 16f);
        Image plateImage = HearthKit.Sliced(plate.gameObject.AddComponent<Image>(), style.Card, 2f);
        plateImage.color = style.Panel;
        plateImage.raycastTarget = false;
        card.Key = CodeUI.Label("Label", plate, 0f, 0f, 22f, 16f, 12f, style.AccentBright, TMPro.TextAlignmentOptions.Center);
        card.Key.fontStyle = FontStyles.Bold;
        card.Key.overflowMode = TextOverflowModes.Overflow;
        return card;
    }

    // The key's label on a chip's plate; the plate hides when the key does nothing yet (or has no binding).
    private static void ShowKey(Card card, UnityEngine.InputSystem.InputAction action, bool works)
    {
        string label = works && action != null ? GameInput.KeyLabel(action) : null;
        bool shown = !string.IsNullOrEmpty(label);
        card.Key.transform.parent.gameObject.SetActive(shown);
        if (shown && card.Key.text != label)
        {
            card.Key.text = label;
            var plate = (RectTransform)card.Key.transform.parent;
            plate.sizeDelta = new Vector2(Mathf.Max(22f, card.Key.preferredWidth + 8f), plate.sizeDelta.y);
            card.Key.rectTransform.sizeDelta = plate.sizeDelta;
        }
    }

    private void Update()
    {
        bool hidden = Player.Current == null || GamePause.HidesHud || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen)
                      || WorldMapHud.IsOpen;
        bool ravenShown = !hidden && Raven();
        bool houndShown = !hidden && Hound();
        raven.Root.gameObject.SetActive(ravenShown);
        hound.Root.gameObject.SetActive(houndShown);
        // The raven's chip stands where the hound's is when the hound's isn't shown.
        raven.Root.anchoredPosition = new Vector2(houndShown ? -(Chip + Spacing) : 0f, 0f);
        float size = MinimapSettings.Current != null ? MinimapSettings.Current.Size : 190f;
        row.anchoredPosition = new Vector2(-(MinimapMargin + size * HudRules.MinimapScale + Gap), MinimapMargin);
        group.alpha = ravenShown || houndShown ? 1f : 0f;
    }

    // The raven: dark sweep while resting, a slow breath while out, bright once ready.
    private bool Raven()
    {
        RavenRecord record = GameSession.Progress.Beasts.raven;
        if (!record.tamed || !(Place.OnRaid || Place.InAHaven))
        {
            return false;
        }

        BeastSettings settings = BeastSettings.Current;
        float resting = PlayerRaven.RestingSeconds;
        bool isOut = PlayerRaven.IsOut;
        if (wasResting && resting <= 0f)
        {
            readySince = Time.time;
        }

        wasResting = resting > 0f;
        raven.Picture.sprite = settings.RavenPicture;
        raven.Sweep.fillAmount = isOut ? 0f : Mathf.Clamp01(resting / Mathf.Max(1f, settings.Cooldown));
        float breath = isOut ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 2.2f)) : 1f;
        // Resting, the whole picture dims under the wedge, so the wedge reads as the rest still to come.
        float shade = resting > 0f ? 0.45f : 1f;
        raven.Picture.color = new Color(shade, shade, shade, breath);
        ShowKey(raven, GameInput.Raven, true);
        raven.Rim.color = isOut || resting > 0f ? UIStyle.Current.Muted : UIStyle.Current.Accent;
        bool justReady = Time.time - readySince < ReadyLingers;
        return HudRules.ShowsEverything || (!HudRules.IsMinimal && (isOut || resting > 0f || justReady));
    }

    // The hound: its health while it is hurt, red when it is down.
    private bool Hound()
    {
        Hound body = PlayerHound.Body;
        if (body == null || body.IsPup)
        {
            return false;
        }

        UIStyle style = UIStyle.Current;
        BeastSettings settings = BeastSettings.Current;
        float share = body.Health.HealthFraction;
        bool down = body.IsDown;
        hound.Picture.sprite = settings.HoundPicture;
        hound.Picture.color = down ? new Color(1f, 0.45f, 0.4f, 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 4f))) : Color.white;
        hound.Sweep.fillAmount = 0f;
        hound.Rim.color = down ? style.Danger : style.Accent;
        hound.BarFill.color = down || share < 0.35f ? style.Danger : share < 0.7f ? style.Warning : style.Good;
        hound.BarFill.rectTransform.anchorMax = new Vector2(down ? 0f : share, 1f);
        ShowKey(hound, GameInput.Hound, body.Record != null && body.Record.bond >= settings.FetchBond);
        bool hurt = down || share < 0.999f;
        return down || HudRules.ShowsEverything || (!HudRules.IsMinimal && hurt);
    }
}
