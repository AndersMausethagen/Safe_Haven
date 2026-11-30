using UnityEngine;

/// <summary>
/// What is left of a boss, standing near the portal once it has been beaten (GDD §15.6). Raised by ResidentSpawner from
/// SettlementState.DefeatedBosses, so it needs no saving of its own. Press E to read what it says of it.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "looking at a trophy changes nothing")]
public sealed class BossTrophy : MonoBehaviour, IInteractionName, IInteractionVerb
{
    [Tooltip("Written on the screen when the player looks at it.")]
    [SerializeField, TextArea] private string text;

    private Interactable interactable;
    private BossDefinition boss;

    public string InteractionName => boss != null ? $"What is left of {boss.DisplayName}" : "A trophy";
    public string Verb => "Look";

    public void Bind(BossDefinition beaten)
    {
        boss = beaten;
        name = InteractionName;
        StepAside();
    }

    private void Awake() => interactable = GetComponent<Interactable>();

    private void OnEnable() => interactable.Completed.AddListener(OnLooked);

    private void OnDisable() => interactable.Completed.RemoveListener(OnLooked);

    // The trophy the player built for it (BossDefinition › Trophy Building) stands in its place: this one is hidden while it does
    // (the user, 2026-11-29: a proper trophy, placed and moved like any building). Looked at every couple of seconds.
    private float lookAgainAt;

    private void Update()
    {
        if (Time.time >= lookAgainAt)
        {
            StepAside();
        }
    }

    // Only what was on to begin with comes back on.
    private System.Collections.Generic.List<Renderer> shownParts;
    private System.Collections.Generic.List<Collider> solidParts;
    private bool hidden;

    private void StepAside()
    {
        lookAgainAt = Time.time + 2f;
        bool built = boss != null && boss.TrophyBuilding != null && BuildingObject.CountStanding(boss.TrophyBuilding) > 0;
        if (built == hidden)
        {
            return;
        }

        if (shownParts == null)
        {
            shownParts = new System.Collections.Generic.List<Renderer>();
            solidParts = new System.Collections.Generic.List<Collider>();
            foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
            {
                if (part.enabled) shownParts.Add(part);
            }

            foreach (Collider part in GetComponentsInChildren<Collider>(true))
            {
                if (part.enabled) solidParts.Add(part);
            }
        }

        hidden = built;
        foreach (Renderer part in shownParts)
        {
            if (part != null) part.enabled = !built;
        }

        foreach (Collider part in solidParts)
        {
            if (part != null) part.enabled = !built;
        }

        interactable.enabled = !built;
    }

    private void OnLooked()
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            GameMessages.Post(text);
        }
    }
}
