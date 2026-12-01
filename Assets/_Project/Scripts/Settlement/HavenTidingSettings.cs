using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How often tidings come and which there are (HavenTidings; Docs/HavenTidings_2026-12-01.md). Light by design: at most one a day, on
/// some days, never two days running unless a corruption night brings one. Resources/HavenTidingSettings.
/// </summary>
[CreateAssetMenu(fileName = "HavenTidingSettings", menuName = "Safe Haven/Settlement/Haven Tiding Settings")]
public sealed class HavenTidingSettings : GameSettings<HavenTidingSettings>
{
    [Tooltip("They begin once this quest has started (empty: the Keeper's view's own, KeeperViewSettings › Unlocked By): the Haven has " +
             "people and a view to read them from.")]
    [SerializeField] private QuestDefinition startsAfter;
    [Tooltip("The share of days at home that bring a drawn tiding.")]
    [SerializeField, Range(0f, 1f)] private float dayChance = 0.45f;
    [Tooltip("Days after one before the next may be drawn (a corruption night's own may come sooner).")]
    [SerializeField, Min(0)] private int gapDays = 1;
    [Tooltip("The hours a day tiding is drawn in (from, to).")]
    [SerializeField] private Vector2 dayHours = new Vector2(9f, 19f);
    [Tooltip("The hours a night tiding is drawn in (from, to; past midnight counts on).")]
    [SerializeField] private Vector2 nightHours = new Vector2(22f, 27f);
    [Tooltip("Hours a tiding that asks waits for its answer; then its first (quiet) answer is given by itself.")]
    [SerializeField, Min(1f)] private float answerHours = 30f;
    [Tooltip("What the night may carry off (Taken by the Night): common goods only, never gear, runes or anything rare.")]
    [SerializeField] private List<ItemDefinition> nightTakes = new List<ItemDefinition>();
    [SerializeField] private List<HavenTidingDefinition> tidings = new List<HavenTidingDefinition>();

    public QuestDefinition StartsAfter => startsAfter;
    public IReadOnlyList<ItemDefinition> NightTakes => nightTakes;
    public float DayChance => dayChance;
    public int GapDays => gapDays;
    public Vector2 DayHours => dayHours;
    public Vector2 NightHours => nightHours;
    public float AnswerHours => answerHours;
    public IReadOnlyList<HavenTidingDefinition> Tidings => tidings;

    /// <summary>The tiding with <paramref name="id"/>, or null.</summary>
    public HavenTidingDefinition Find(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        for (int i = 0; i < tidings.Count; i++)
        {
            if (tidings[i] != null && tidings[i].Id == id)
            {
                return tidings[i];
            }
        }

        return null;
    }
}
