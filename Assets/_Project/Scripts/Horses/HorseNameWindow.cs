using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One naming asked of the player: what is named, the dice's names, where its picture is, and what a name does (NameAsk). The horse's,
/// the raven's and the hound's (Docs/TamingResearch_2026-12-05.md: name them yourself).
/// </summary>
public sealed class NameAsk
{
    public string Kicker = "A HORSE OF YOUR OWN";
    public string Question = "What will you call it?";
    public string Current = "";
    public string Hint = "Its name...";
    public string[] Names;
    /// <summary>Shown live beside the question; null shows <see cref="Picture"/>, or only the painting.</summary>
    public Transform Portrait;
    /// <summary>A still picture beside the question when there is no live one (the raven).</summary>
    public Sprite Picture;
    public System.Action<string> Apply;
    /// <summary>What it names: gone (destroyed), the ask is dropped.</summary>
    public Object Owner;
    /// <summary>One ask waits per key ("raven", "hound"): offered again meanwhile, it isn't queued twice.</summary>
    public string Key;

    public bool IsGone => !ReferenceEquals(Owner, null) && Owner == null;
}

/// <summary>
/// Naming a horse: asked once it is tamed, and again from its menu. A name typed, or one from the dice (old northern
/// horse names); left empty it keeps "Horse". Built in code the first time it is asked for. Hearthline 3: the horse itself
/// beside the question, live before the painted meadow, as in its own window. The raven and the hound are named in it too (NameAsk).
/// </summary>
public sealed class HorseNameWindow : MonoBehaviour
{
    private const float Width = 880f;
    private const float Height = 290f;
    private const float Margin = 40f;
    private const float PictureWidth = 250f;
    // The words start right of the picture.
    private const float Left = Margin + PictureWidth + 28f;
    private const float Column = Width - Left - Margin;

    private static readonly string[] Names =
    {
        "Frost", "Ember", "Ash", "Bracken", "Rune", "Sleet", "Thistle", "Hearth", "Gale", "Birch", "Moss", "Cinder",
        "Hilde", "Skadi", "Grani", "Hrimfaxi", "Svala", "Toki", "Dagny", "Brisa", "Ulf", "Sigur", "Vidar", "Rinda",
    };

    private static HorseNameWindow current;

    private UIWindow window;
    private TMP_InputField field;
    private TMP_Text question;
    private KitPortrait picture;
    private TMP_Text kicker;
    private TMP_Text hintText;
    private Image still;
    private NameAsk asking;

    // Names waiting to be asked once the player is free (Offer).
    private static readonly System.Collections.Generic.List<NameAsk> waiting = new System.Collections.Generic.List<NameAsk>();
    private static HorseNameAsker asker;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        current = null;
        waiting.Clear();
        asker = null;
    }

    /// <summary>True while it asks for this horse's name.</summary>
    public static bool IsNaming(Horse horse) => current != null && horse != null && current.asking != null && ReferenceEquals(current.asking.Owner, horse)
        && current.window != null && current.window.IsOpen;

    /// <summary>What naming a horse asks.</summary>
    public static NameAsk For(Horse horse) => new NameAsk
    {
        Question = horse.HasName ? $"A new name for {horse.HorseName}?" : "What will you call it?",
        Current = horse.HasName ? horse.HorseName : "",
        Names = Names,
        Portrait = horse.transform,
        Owner = horse,
        Apply = name =>
        {
            horse.Rename(name);
            GameMessages.Post(horse.HasName ? $"You call it {horse.HorseName}." : "It stays nameless for now.", MessageKind.Gain);
        },
    };

    /// <summary>
    /// Asks for a new horse's name when the player is free: at once if they are, else once no fight, window, talk or cinematic
    /// holds them, one horse after another (a foal and a bought horse together each get theirs). The question took every key at
    /// once, mid-breach or mid-talk, and a second ask replaced the first horse in it.
    /// </summary>
    public static void Offer(Horse horse)
    {
        if (horse == null || waiting.Exists(ask => ReferenceEquals(ask.Owner, horse)))
        {
            return;
        }

        Offer(For(horse));
    }

    /// <summary>Asks this naming once the player is free, after any already waiting (one per key).</summary>
    public static void Offer(NameAsk ask)
    {
        if (ask == null || (!string.IsNullOrEmpty(ask.Key) && waiting.Exists(queued => queued.Key == ask.Key)))
        {
            return;
        }

        waiting.Add(ask);
        if (asker == null)
        {
            asker = new GameObject("Horse Name Asker").AddComponent<HorseNameAsker>();
            // A naming asked on a raid waits through the way home (the raven tamed on a raid, the player busy until the exit).
            DontDestroyOnLoad(asker.gameObject);
        }
    }

    /// <summary>Another game begins (GameSession.Reset): names asked for this one aren't asked there, and an open question closes.</summary>
    public static void ForgetGame()
    {
        waiting.Clear();
        if (current != null)
        {
            current.asking = null;
            if (current.window != null && current.window.IsOpen)
            {
                current.window.Close();
            }
        }
    }

    /// <summary>The player is free to answer: nothing fights them, no window, talk or cinematic is up.</summary>
    public static bool PlayerIsFree()
    {
        Player player = Player.Current;
        return player != null && (player.Stealth == null || !player.Stealth.IsFighting)
               && (UIStateManager.Current == null || !UIStateManager.Current.IsAnyWindowOpen)
               && !DialogueBox.IsOpen && !CinematicScreen.IsPlaying && !InGameCinematic.IsPlaying
               // The world map is no UIWindow, and anything else typing or choosing a key holds the keys too.
               && !WorldMapHud.IsOpen && !GameInput.IsGameplaySuspended;
    }

    // Asks the next waiting horse's name when the player is free; gone once none waits.
    private sealed class HorseNameAsker : MonoBehaviour
    {
        private float nextLook;

        private void Update()
        {
            if (Time.unscaledTime < nextLook)
            {
                return;
            }

            nextLook = Time.unscaledTime + 0.5f;
            waiting.RemoveAll(ask => ask.IsGone);
            if (waiting.Count == 0)
            {
                asker = null;
                Destroy(gameObject);
                return;
            }

            if ((current == null || current.window == null || !current.window.IsOpen) && PlayerIsFree())
            {
                NameAsk next = waiting[0];
                waiting.RemoveAt(0);
                Ask(next);
            }
        }
    }

    /// <summary>Asks for this horse's name now (the player chose to, from its menu).</summary>
    public static void Ask(Horse horse)
    {
        if (horse != null)
        {
            // Asked now, a waiting ask for the same horse would only ask again after.
            waiting.RemoveAll(ask => ReferenceEquals(ask.Owner, horse));
            Ask(For(horse));
        }
    }

    /// <summary>Asks this naming now. A horse's is read afresh as it opens: named meanwhile (its menu), it says so.</summary>
    public static void Ask(NameAsk ask)
    {
        if (ask == null || ask.IsGone)
        {
            return;
        }

        if (ask.Owner is Horse horse)
        {
            ask = For(horse);
        }

        if (current == null)
        {
            var root = new GameObject("Horse Name Window");
            root.SetActive(false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 210;
            UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
            root.AddComponent<GraphicRaycaster>();
            current = root.AddComponent<HorseNameWindow>();
            current.Build(root.transform);
            root.SetActive(true);
        }

        current.asking = ask;
        current.kicker.text = ask.Kicker;
        current.question.text = ask.Question;
        current.hintText.text = ask.Hint;
        current.field.text = ask.Current ?? "";
        if (ask.Portrait != null)
        {
            current.picture.Show(ask.Portrait, HorsePanelWindow.Shot);
        }
        else
        {
            current.picture.Hide();
        }

        current.still.sprite = ask.Picture;
        current.still.gameObject.SetActive(ask.Portrait == null && ask.Picture != null);

        current.window.Open();
        current.field.ActivateInputField();
    }

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        RectTransform content = CodeUI.Stretch("Content", root);
        content.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
        RectTransform panel = CodeUI.Box("Panel", content, new Vector2(0.5f, 0.5f), new Vector2(Width, Height), Vector2.zero);
        panel.gameObject.AddComponent<Image>();
        panel.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Window);
        picture = KitPortrait.Make(panel, "Picture", Margin - 6f, Margin - 6f, PictureWidth, Height - (Margin - 6f) * 2f, "HorseBackdrop");
        // A still picture in the same place, for what has no body to show live (the raven).
        RectTransform stillRect = CodeUI.At("Still", panel, Margin, Margin, PictureWidth - 12f, Height - Margin * 2f);
        still = stillRect.gameObject.AddComponent<Image>();
        still.preserveAspect = true;
        still.raycastTarget = false;
        stillRect.gameObject.SetActive(false);
        kicker = CodeUI.Label("Kicker", panel, Left, 30f, 400f, 24f, 17f, style.Accent);
        kicker.text = "A HORSE OF YOUR OWN";
        kicker.characterSpacing = 12f;
        question = CodeUI.Label("Question", panel, Left, 56f, Column, 46f, 32f, style.Text);
        style.Title(question);

        RectTransform box = CodeUI.At("Name", panel, Left, 120f, Column - 150f, 52f);
        box.gameObject.AddComponent<Image>();
        box.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Slot);
        RectTransform area = CodeUI.Stretch("Text Area", box);
        area.offsetMin = new Vector2(16f, 6f);
        area.offsetMax = new Vector2(-16f, -6f);
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = CodeUI.Label("Text", area, 0f, 0f, 300f, 40f, 24f, style.Text);
        Fill((RectTransform)text.transform);
        TMP_Text hint = CodeUI.Label("Hint", area, 0f, 0f, 300f, 40f, 24f, style.Muted);
        Fill((RectTransform)hint.transform);
        hint.text = "Its name...";
        hintText = hint;
        field = box.gameObject.AddComponent<TMP_InputField>();
        field.textViewport = area;
        field.textComponent = text;
        field.placeholder = hint;
        field.lineType = TMP_InputField.LineType.SingleLine;
        // The kit's gold, not the default blue, under a selected name and in the caret.
        field.selectionColor = HearthKit.Faded(style.Accent, 0.45f);
        field.customCaretColor = true;
        field.caretColor = style.AccentBright;
        field.characterLimit = CharacterAppearance.MaximumNameLength;
        field.onSubmit.AddListener(_ => Done());

        CodeUI.AddButton("Dice", panel, Width - Margin - 136f, 123f, 136f, UIRole.Kind.Button, () =>
        {
            string[] names = asking != null && asking.Names != null && asking.Names.Length > 0 ? asking.Names : Names;
            field.text = names[Random.Range(0, names.Length)];
        }, out _).text = "Roll one";
        CodeUI.AddButton("Done", panel, Width - Margin - 200f, Height - 82f, 200f, UIRole.Kind.PrimaryButton, Done, out _).text = "Name it";

        window = root.gameObject.AddComponent<UIWindow>();
        window.Configure(UIWindowId.HorseName, content.gameObject);
        // While a name is typed its letters are letters: no key opens a window, sneaks or whistles behind it.
        window.OpenChanged += open =>
        {
            if (open)
            {
                GameInput.SuspendGameplay(this);
            }
            else
            {
                GameInput.ResumeGameplay(this);
                picture.Hide();
            }
        };
    }

    private void OnDestroy()
    {
        if (window != null && window.IsOpen)
        {
            GameInput.ResumeGameplay(this);
        }
    }

    private static void Fill(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void Done()
    {
        NameAsk ask = asking;
        asking = null;
        if (ask != null && !ask.IsGone)
        {
            ask.Apply?.Invoke(field.text);
        }

        window.Close();
    }
}
