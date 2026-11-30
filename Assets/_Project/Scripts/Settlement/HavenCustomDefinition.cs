using UnityEngine;

/// <summary>
/// A custom the Haven settles at a rank (Docs/KeepersViewResearch_2026-11-30.md Step 7, the user's answer 2: a trade between two goods
/// with a small cost, one pick a rank; Frostpunk's laws and Against the Storm's cornerstones, kept light: chosen once, nothing to tend).
/// Each field is a share of something the Haven already has; most customs set two, one up and one down. Read by HavenCustoms, listed in
/// HavenSettings › Customs.
/// </summary>
[CreateAssetMenu(fileName = "NewCustom", menuName = "Safe Haven/Settlement/Haven Custom")]
public sealed class HavenCustomDefinition : ScriptableObject
{
    [Tooltip("Stable unique identifier, used for saves.")]
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [Tooltip("Kit icon (Resources/UIStyle icons).")]
    [SerializeField] private string icon = "Flag";
    [Tooltip("What it gives, in a few words.")]
    [SerializeField] private string gives;
    [Tooltip("What it costs, in a few words.")]
    [SerializeField] private string costs;
    [Tooltip("Said when it is settled, as the Haven's people take it up.")]
    [SerializeField, TextArea(1, 3)] private string settledLine;

    [Header("What it does")]
    [Tooltip("Hours the working day runs longer (negative: ends sooner), for everyone (ResidentRoutine.HoursOf).")]
    [SerializeField, Range(-3f, 3f)] private float workHours;
    [Tooltip("Steps everyone's spirits move (ResidentSpirits): +1 lifts, -1 lowers.")]
    [SerializeField, Range(-1, 1)] private int spiritSteps;
    [Tooltip("Share more food eaten at each breakfast (negative: less) (ResidentMeals).")]
    [SerializeField, Range(-0.5f, 0.5f)] private float hungerShare;
    [Tooltip("Comfort added at home, toward Well Rested (HavenReadiness).")]
    [SerializeField, Range(-10, 10)] private int comfort;
    [Tooltip("Share faster everyone works (negative: slower) (HomeLife.WorkBonus).")]
    [SerializeField, Range(-0.3f, 0.3f)] private float workSpeed;

    public string Id => string.IsNullOrWhiteSpace(id) ? name : id;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public string Icon => icon;
    public string Gives => gives;
    public string Costs => costs;
    public string SettledLine => settledLine;
    public float WorkHours => workHours;
    public int SpiritSteps => spiritSteps;
    public float HungerShare => hungerShare;
    public int Comfort => comfort;
    public float WorkSpeed => workSpeed;
}
