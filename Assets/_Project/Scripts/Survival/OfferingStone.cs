using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An old stone by the path where something was left for the forest, as the pact once asked. Leaving a bite of food (the
/// least filling in the bag) earns the forest's favour for a while; it can be given once a Haven day, at any one of the stones (the
/// user's answer 25: Docs/GameplaySystemsAnalysis_2026-12-10.md gap4-8). The day is kept with the player's own Haven
/// (SettlementState.OfferingDay) and saved, so a homecoming doesn't make it fresh again, and in co-op each player has their own. Folklore
/// with a small use, not a chore: nothing goes wrong if it is passed by.
/// <para>Where it belongs: on a waystone or shrine prefab, beside an Interactable that doesn't deactivate.</para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "the offering and its favour are the visitor's own")]
public sealed class OfferingStone : MonoBehaviour, IInteractionVerb
{
    [SerializeField] private string favourName = "The Forest's Favour";
    [SerializeField] private string verb = "Leave an offering";
    [SerializeField] private List<StatBonus> bonuses = new List<StatBonus>
    {
        new StatBonus(StatType.GatherYield, 0.1f, StatModifierOp.Percent),
        new StatBonus(StatType.MoveSpeed, 0.05f, StatModifierOp.Percent),
    };
    [SerializeField, Min(1f)] private float seconds = 480f;
    [Tooltip("On: one offering a Haven day across every stone, saved with the player's own Haven. Off: the old rule, each stone resting " +
             "Rest Seconds of play on its own, forgotten on every load of the Haven.")]
    [SerializeField] private bool oncePerHavenDay = true;
    [Tooltip("Off Once Per Haven Day only: seconds of play before this stone takes another offering.")]
    [SerializeField, Min(1f)] private float restSeconds = 1200f;
    [SerializeField] private SoundDefinition accepted;
    [TextArea] [SerializeField] private string[] acceptedLines =
    {
        "The wind turns in the trees, and the path seems easier.",
        "Something small takes it while you aren't looking.",
        "The moss on the stone is warm under your hand.",
    };
    [SerializeField] private string emptyHanded = "The stone wants something to eat. You have nothing to leave.";
    [SerializeField] private string alreadyGiven = "Your last offering still lies on the stone.";
    [Tooltip("Said at any stone once the day's offering is given (Once Per Haven Day).")]
    [SerializeField] private string givenToday = "The forest has had its share today. Come back tomorrow.";

    private Interactable interactable;
    private float restsUntil = -1f;

    public string Verb => verb;

    public void Configure(SoundDefinition sound) => accepted = sound;

    private void Awake() => interactable = GetComponent<Interactable>();

    private void OnEnable() => interactable.Completed.AddListener(OnUsed);

    private void OnDisable() => interactable.Completed.RemoveListener(OnUsed);

    private void OnUsed()
    {
        GameObject user = interactable.Interactor;
        if (user == null)
        {
            return;
        }

        // Today is the day of the Haven stood in (a friend's on a visit, whose days are theirs); the memory of it is the player's own.
        SettlementState home = GameSession.Home;
        int today = GameSession.Here.DaysPassed;
        if (oncePerHavenDay ? home.HasOfferedOn(today) : restsUntil > Time.time)
        {
            GameMessages.Post(oncePerHavenDay ? givenToday : alreadyGiven);
            return;
        }

        ItemInventory bag = user.GetComponentInParent<ItemInventory>();
        PlayerBoons boons = user.GetComponentInParent<PlayerBoons>();
        ItemDefinition food = bag != null ? LeastFood(bag.Container) : null;
        if (food == null || boons == null)
        {
            GameMessages.Post(emptyHanded, MessageKind.Warning);
            return;
        }

        bag.Container.Remove(food, 1);
        restsUntil = Time.time + restSeconds;
        // The player's own Haven keeps the day, also in a friend's (as the Huldra's memory and the Nøkk's air are).
        home.NoteOffering(today);
        boons.Add("offering", favourName, bonuses, seconds, false);
        if (accepted != null)
        {
            AudioManager.Play(accepted, transform.position + Vector3.up);
        }

        GameMessages.Post(acceptedLines.Length > 0 ? acceptedLines[Random.Range(0, acceptedLines.Length)] : favourName);
        GameMessages.Post($"{favourName}: {ItemTooltipView.DescribeBonuses(bonuses)} for {RaidStats.FormatTime(seconds)}", MessageKind.Gain);
    }

    // The smallest bite in the bag: a berry before a smoked boar.
    public static ItemDefinition LeastFood(ItemContainer bag)
    {
        ItemDefinition best = null;
        for (int i = 0; i < bag.SlotCount; i++)
        {
            ItemStack stack = bag.GetSlot(i);
            if (stack.Item != null && stack.Count > 0 && stack.Item.HungerRestore > 0f && (best == null || stack.Item.HungerRestore < best.HungerRestore))
            {
                best = stack.Item;
            }
        }

        return best;
    }
}
