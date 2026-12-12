using UnityEngine;

/// <summary>
/// A thing left at a place in a land beside the Haven, taken once by each character (map-plan step 1.5): the first Trace of a land is
/// certain, found at a place the portal points to (Docs/WorldAndRaidsResearch_2026-12-11.md §4.1), as the Haven's own place finds are
/// (PlaceFind, kept by CharacterProgress' used stones). It glitters while it is there and opens the loot window when taken.
/// With Renews it is a way's known source instead (the progression plan, 2026-12-12): there whenever the character holds no plain Trace
/// like it, so a tier found once can always be found again, without a fight, a wait or luck.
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
    [Tooltip("On: a Trace's known source. It is there whenever the character holds no plain Trace for its raid and tier (bag and chests), and " +
             "gone while they do. Off: taken once by each character.")]
    [SerializeField] private bool renews;
    [Tooltip("What the player says on taking it (a bark), or empty.")]
    [SerializeField, TextArea] private string takenLine;

    private Interactable interactable;
    private ParticleSystem glints;
    private float nextLook;
    private bool shown = true;

    public string InteractionName => title;
    public string Verb => verb;
    public ItemDefinition Item => item;

    /// <summary>The key its taking is kept by (CharacterProgress' used stones).</summary>
    public string Key => $"SafeHaven:land:{id}";

    /// <summary>Seconds a source stays empty after it was taken from, so a Trace laid on the ground (which nobody holds) is not a tap.</summary>
    private const float RenewSeconds = 600f;
    private float takenAt = float.NegativeInfinity;

    /// <summary>Whether this character has taken it; a source that renews: whether they still hold what it gives, or took it just now.</summary>
    public bool IsTaken => Renews
        ? Time.time < takenAt + RenewSeconds || Player.Current != null && RaidTraces.HoldsPlain(RaidTraces.StoresOf(Player.Current.gameObject), item.RaidTrace.Raid, item.RaidTrace.Tier)
        : GameSession.Progress != null && GameSession.Progress.HasUsedStone(Key);

    /// <summary>A Trace's known source: only a plain Trace renews (a tale is worth seeking again where it was found).</summary>
    public bool Renews => renews && item != null && item.IsRaidTrace && item.RaidTrace.IsPlain;

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
    }

    private void Start()
    {
        if (item == null || (IsTaken && !Renews))
        {
            gameObject.SetActive(false);
            return;
        }

        interactable.Configure(InteractionAnimation.GatherLow, 1.2f, 2.5f, true);
        interactable.Completed.AddListener(OnTaken);
        Glint();
        Look();
    }

    private void Glint()
    {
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
            Look();
        }
    }

    // There or not, as it is taken now. One that renews only hides (it has to look again); the other is done with.
    private void Look()
    {
        bool there = !IsTaken;
        if (there == shown)
        {
            return;
        }

        shown = there;
        if (!Renews)
        {
            gameObject.SetActive(false);
            return;
        }

        foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
        {
            part.enabled = there;
        }

        foreach (Collider part in GetComponentsInChildren<Collider>(true))
        {
            part.enabled = there;
        }

        if (there && glints == null)
        {
            Glint();
        }
        else if (!there && glints != null)
        {
            Destroy(glints.gameObject);
            glints = null;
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
        if (player == null || item == null || GameSession.Progress == null || IsTaken || (!GameSession.Progress.MarkStoneUsed(Key) && !Renews))
        {
            return;
        }

        takenAt = Time.time;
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
