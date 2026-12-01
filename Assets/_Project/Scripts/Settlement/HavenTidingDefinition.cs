using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Whether a tiding is good news, bad news, or both at once (its alert's colour, its toast's kind).</summary>
public enum HavenTidingTone
{
    Good = 0,
    Bad = 1,
    Mixed = 2,
}

/// <summary>What brings a tiding: the day's own draw, or a corruption night's end.</summary>
public enum HavenTidingTrigger
{
    /// <summary>Drawn among the day's possible tidings (HavenTidingSettings › Day Chance).</summary>
    Rolled = 0,
    /// <summary>At dawn after a corruption night the Haven didn't beat back (CorruptionNights).</summary>
    NightLetThrough = 1,
    /// <summary>As a corruption night is beaten back (CorruptionNights).</summary>
    NightBeaten = 2,
}

/// <summary>When in the day a drawn tiding may come.</summary>
public enum HavenTidingHours
{
    Any = 0,
    /// <summary>From dawn to dusk (HavenTidingSettings › Day Hours).</summary>
    Day = 1,
    /// <summary>After dusk, before dawn.</summary>
    Night = 2,
}

/// <summary>One thing a tiding does (HavenTidings.Apply). Small and bounded: the user (2026-12-01), "keep it light now in the beginning".</summary>
public enum HavenTidingEffectKind
{
    /// <summary>Amount of Item into the chests (negative: taken from them, never more than they hold).</summary>
    Items = 0,
    /// <summary>The night carries goods off: Amount kinds, Share of each (at most Most Each); kept for the next raid's rumour.</summary>
    TakenByNight = 1,
    /// <summary>Everyone at home: Steps (+1 lifts, -1 lowers) for Days.</summary>
    Spirits = 2,
    /// <summary>One person at home ({name} in the words): Steps for Days.</summary>
    OneSpirits = 3,
    /// <summary>Everyone works Share faster (negative: slower) for Days.</summary>
    WorkSpeed = 4,
    /// <summary>The blight round home moves by Share (negative: it eases).</summary>
    Blight = 5,
    /// <summary>A building standing (never the portal or a scaffold) loses Share of its health, never below a third.</summary>
    HarmBuilding = 6,
    /// <summary>Amount more rumours on the next raid's briefing.</summary>
    Rumour = 7,
    /// <summary>Every field with a crop is watered.</summary>
    WaterFields = 8,
    /// <summary>Every field dries (it grows slower until watered: never dead).</summary>
    DryFields = 9,
}

/// <summary>One effect of a tiding or of one of its choices.</summary>
[Serializable]
public sealed class HavenTidingEffect
{
    public HavenTidingEffectKind kind;
    [Tooltip("Items: the item (Amount positive: given; negative: taken).")]
    public ItemDefinition item;
    [Tooltip("Items: how many. Taken by Night: how many kinds. Rumour: how many.")]
    public int amount;
    [Tooltip("Work Speed: the share (0.1 = 10% faster). Blight: the change. Harm Building: health lost. Taken by Night: share of each kind.")]
    public float share;
    [Tooltip("Spirits: +1 lifts, -1 lowers.")]
    [Range(-1, 1)] public int steps;
    [Tooltip("Spirits and Work Speed: how many days it lasts (1: today).")]
    [Min(1)] public int days = 1;
    [Tooltip("Taken by Night: the most taken of one kind.")]
    [Min(1)] public int mostEach = 20;
}

/// <summary>One answer to a tiding that asks (a nisse at the porridge pot, a troll at the bridge).</summary>
[Serializable]
public sealed class HavenTidingChoice
{
    public string label;
    [Tooltip("What choosing it means, in a few words (its row's second line).")]
    public string detail;
    [Tooltip("Paid from the chests when chosen; the choice greys while they don't hold it.")]
    public List<ItemAmount> cost = new List<ItemAmount>();
    public List<HavenTidingEffect> effects = new List<HavenTidingEffect>();
    [Tooltip("Said as it is chosen.")]
    [TextArea(1, 3)] public string result;
    [Tooltip("A side quest this answer starts (the troll's kin to be taught manners), or none.")]
    public QuestDefinition startsQuest;
}

/// <summary>
/// A tiding: something that happens at home now and then (Docs/HavenTidings_2026-12-01.md; the user, 2026-12-01: "an event system,
/// based on norwegian fairy tales ... they can pop up as an event kinda like Rimworld ... small negative or positive effects. Taken by
/// night can be one such event"). A short told line, a picture, and a few small effects; some ask, with two answers. Drawn by
/// HavenTidings from HavenTidingSettings › Tidings.
/// </summary>
[CreateAssetMenu(fileName = "NewTiding", menuName = "Safe Haven/Settlement/Haven Tiding")]
public sealed class HavenTidingDefinition : ScriptableObject
{
    [Tooltip("Stable unique identifier, used for saves.")]
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [Tooltip("Kit icon (Resources/UIStyle icons).")]
    [SerializeField] private string icon = "Spark";
    [SerializeField] private HavenTidingTone tone;
    [Tooltip("What happened, in the tale's voice: one or two sentences. {name} is the one person it touches (One Spirits).")]
    [SerializeField, TextArea(2, 4)] private string told;

    [Header("When")]
    [SerializeField] private HavenTidingTrigger trigger;
    [Tooltip("Relative chance among the tidings that could come today.")]
    [SerializeField, Min(0f)] private float weight = 1f;
    [SerializeField] private HavenTidingHours hours;
    [Tooltip("Not before this many days at home have passed.")]
    [SerializeField, Min(0)] private int earliestDay;
    [Tooltip("Days before it may come again.")]
    [SerializeField, Min(0)] private int cooldownDays = 8;
    [Tooltip("Only ever once a game.")]
    [SerializeField] private bool once;
    [Tooltip("Only once this building stands (its name is said: a mill's gnome needs a mill).")]
    [SerializeField] private BuildingDefinition needsBuilding;
    [Tooltip("Only while the chests hold some of this (a tiding that takes it).")]
    [SerializeField] private ItemDefinition needsItem;
    [Tooltip("Only while a field has a crop in it.")]
    [SerializeField] private bool needsCrops;
    [Tooltip("Only once this many people live at home.")]
    [SerializeField, Min(0)] private int needsPeople;
    [Tooltip("Only once this quest has started.")]
    [SerializeField] private QuestDefinition afterQuest;
    [Tooltip("Never again once this quest is done: the tale's own remedy (hot tar for the kvernknurren, a charm against the mara).")]
    [SerializeField] private QuestDefinition untilQuest;
    [Tooltip("A side quest it starts as it comes (most often the remedy that keeps it away, Until Quest), or none.")]
    [SerializeField] private QuestDefinition startsQuest;

    [Header("What it does")]
    [SerializeField] private List<HavenTidingEffect> effects = new List<HavenTidingEffect>();
    [Tooltip("Answers, when it asks (none: it simply happens). The first is the quiet one, given by itself if the keeper never answers.")]
    [SerializeField] private List<HavenTidingChoice> choices = new List<HavenTidingChoice>();

    public string Id => string.IsNullOrWhiteSpace(id) ? name : id;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public string Icon => icon;
    public HavenTidingTone Tone => tone;
    public string Told => told;
    public HavenTidingTrigger Trigger => trigger;
    public float Weight => weight;
    public HavenTidingHours Hours => hours;
    public int EarliestDay => earliestDay;
    public int CooldownDays => cooldownDays;
    public bool Once => once;
    public BuildingDefinition NeedsBuilding => needsBuilding;
    public ItemDefinition NeedsItem => needsItem;
    public bool NeedsCrops => needsCrops;
    public int NeedsPeople => needsPeople;
    public QuestDefinition AfterQuest => afterQuest;
    public QuestDefinition UntilQuest => untilQuest;
    public QuestDefinition StartsQuest => startsQuest;
    public IReadOnlyList<HavenTidingEffect> Effects => effects;
    public IReadOnlyList<HavenTidingChoice> Choices => choices;
    public bool Asks => choices.Count > 0;

    // The spirits feelings' keys, made once ("tiding:id", "tiding:id#n"): spirits are counted every couple of seconds for everyone.
    [System.NonSerialized] private string[] feelingKeys;

    /// <summary>The feeling its spirits effect leaves: its own (-1), or its answer <paramref name="choice"/>'s (HavenTidings.FeelingOf).</summary>
    public string FeelingKey(int choice)
    {
        if (feelingKeys == null || feelingKeys.Length != choices.Count + 1)
        {
            feelingKeys = new string[choices.Count + 1];
            feelingKeys[0] = HavenTidings.FeelingPrefix + Id;
            for (int i = 0; i < choices.Count; i++)
            {
                feelingKeys[i + 1] = $"{HavenTidings.FeelingPrefix}{Id}#{i}";
            }
        }

        return feelingKeys[Mathf.Clamp(choice + 1, 0, feelingKeys.Length - 1)];
    }

    /// <summary>The steps its spirits effect moves (its own, or a choice's), for the reason it gives on a person's card; 0 for none.</summary>
    public int SpiritStepsOf(int choice)
    {
        IReadOnlyList<HavenTidingEffect> list = choice >= 0 && choice < choices.Count ? choices[choice].effects : effects;
        foreach (HavenTidingEffect effect in list)
        {
            if (effect != null && (effect.kind == HavenTidingEffectKind.Spirits || effect.kind == HavenTidingEffectKind.OneSpirits))
            {
                return effect.steps;
            }
        }

        return 0;
    }
}
