using UnityEngine;

/// <summary>
/// One of the two oaths a Haven rank offers (Docs/HavenOaths_2026-12-08.md; the user, 2026-12-08: "make the choices in each Haven Rank
/// really interesting. Not just a simple numbers upgrade. Maybe choose between two buildings which adds something new"). Sworn for good;
/// the other of the pair is gone. An oath opens its building (BuildingDefinition › Required Oath), and the building or the game's own
/// systems ask HavenOaths.IsSworn for what it does. Authored data: HavenSettings › Ranks › Oaths holds two per rank.
/// </summary>
[CreateAssetMenu(fileName = "HavenOath", menuName = "Safe Haven/Haven Oath")]
public sealed class HavenOathDefinition : ScriptableObject
{
    [Tooltip("Stable unique identifier, used for saves and by the code that asks whether it was sworn.")]
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [Tooltip("Kit icon (Resources/UIStyle icons).")]
    [SerializeField] private string icon = "Flag";
    [Tooltip("The oath's painting on its card (falls back to its building's icon).")]
    [SerializeField] private Sprite picture;
    [Tooltip("One line: what it is.")]
    [SerializeField, TextArea(1, 2)] private string pitch;
    [Tooltip("What it lets the player do, a few short rows (each with the kit icon before a '|': \"Bag|Send one find home a raid\").")]
    [SerializeField] private string[] does = new string[0];
    [Tooltip("Said as it is sworn.")]
    [SerializeField, TextArea(1, 3)] private string swornLine;
    [Tooltip("The building it opens (its Required Oath is this). Optional.")]
    [SerializeField] private BuildingDefinition building;

    public string Id => string.IsNullOrWhiteSpace(id) ? name : id;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
    public string Icon => icon;
    public Sprite Picture => picture != null ? picture : building != null ? building.Icon : null;
    /// <summary>True when it has a painting of its own (not only its building's icon).</summary>
    public bool HasPainting => picture != null;
    public string Pitch => pitch;
    public string[] Does => does;
    public string SwornLine => swornLine;
    public BuildingDefinition Building => building;

#if UNITY_EDITOR
    /// <summary>For the content script that makes the oaths (AgentScripts/BuildHavenOaths.cs).</summary>
    public void Author(string id, string displayName, string icon, string pitch, string[] does, string swornLine, BuildingDefinition building)
    {
        this.id = id;
        this.displayName = displayName;
        this.icon = icon;
        this.pitch = pitch;
        this.does = does;
        this.swornLine = swornLine;
        this.building = building;
    }

    public void SetPicture(Sprite sprite) => picture = sprite;
#endif
}
