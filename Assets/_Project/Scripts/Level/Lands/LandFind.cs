using UnityEngine;

/// <summary>
/// A thing left at a place in a land beside the Haven, taken once by each character (map-plan step 1.5): the first Trace of a land is
/// certain, found at a place the portal points to (Docs/WorldAndRaidsResearch_2026-12-11.md §4.1), as the Haven's own place finds are
/// (PlaceFind, kept by CharacterProgress' used stones). It glitters while it is there and opens the loot window when taken.
/// </summary>
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "the visitor's own find, once, as a place's find")]
public sealed class LandFind : MonoBehaviour, IInteractionName, IInteractionVerb, IInteractionCondition
{
    [Tooltip("Its key among the character's finds taken: stable, unique.")]
    [SerializeField] private string id = "land.find";
    [Tooltip("What it is called at the prompt and in the loot window: \"Moss on the barrow\".")]
    [SerializeField] private string title = "Something left here";
    [SerializeField] private string verb = "Take";
    [Tooltip("What is taken.")]
    [SerializeField] private ItemDefinition item;
    [SerializeField, Min(1)] private int amount = 1;
    [Tooltip("What the player says on taking it (a bark), or empty.")]
    [SerializeField, TextArea] private string takenLine;

    private Interactable interactable;
    private ParticleSystem glints;
    private float nextLook;

    public string InteractionName => title;
    public string Verb => verb;
    public ItemDefinition Item => item;

    /// <summary>The key its taking is kept by (CharacterProgress' used stones).</summary>
    public string Key => $"SafeHaven:land:{id}";

    /// <summary>Whether this character has taken it.</summary>
    public bool IsTaken => GameSession.Progress != null && GameSession.Progress.HasUsedStone(Key);

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
    }

    private void Start()
    {
        if (IsTaken || item == null)
        {
            gameObject.SetActive(false);
            return;
        }

        interactable.Configure(InteractionAnimation.GatherLow, 1.2f, 2.5f, true);
        interactable.Completed.AddListener(OnTaken);
        glints = LootableRemains.Sparkles(transform, BodyLootSettings.Current);
        if (glints != null)
        {
            glints.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        }
    }

    // The save can be read after Start (a load from the menu): a find taken in it goes then.
    private void Update()
    {
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 2f;
            if (IsTaken)
            {
                gameObject.SetActive(false);
            }
        }
    }

    public bool CanInteract(GameObject user, out string reason)
    {
        reason = null;
        return item != null && Player.Current != null && user == Player.Current.gameObject && !IsTaken;
    }

    private void OnTaken()
    {
        Player player = Player.Current;
        if (player == null || item == null || GameSession.Progress == null || !GameSession.Progress.MarkStoneUsed(Key))
        {
            return;
        }

        if (glints != null)
        {
            Destroy(glints.gameObject);
            glints = null;
        }

        // The loot window: what the bag can't hold goes to the stash or the ground as it closes (LootPile), so no room is needed.
        LootPile.Show(title, player.gameObject, new[] { new ItemAmount(item, amount) }, null);
        if (item.IsRaidTrace)
        {
            PlaytestLogger.Note(PlaytestLog.TraceFound, item.Id, item.RaidTrace.Tier, "find " + id);
        }

        if (!string.IsNullOrEmpty(takenLine) && DialogueBox.Current != null && !DialogueBox.IsSpeaking)
        {
            DialogueBox.Current.Bark(DialogueSpeaker.Player(), $"<i>{takenLine}</i>", null);
        }
    }
}
