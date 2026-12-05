using UnityEngine;

/// <summary>
/// The one-eyed raven waiting by a body (Docs/TamingResearch_2026-12-05.md §5.1): E leaves it a share, the least filling food in the bag
/// (as the offering stone takes), and it flies off with it. A share on each of BeastSettings › Gifts To Tame outings and it stays: the
/// player's raven from then on (RavenRules, the record on their CharacterProgress). Only usable while it waits on the ground.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable), typeof(RavenFlight))]
[InAFriendsHaven(HavenUse.Anyone, "the raven courted is the visitor's own")]
public sealed class RavenVisitor : MonoBehaviour, IInteractionVerb
{
    private Interactable interactable;
    private RavenFlight flight;

    /// <summary>True for a raven that came down to be courted (not one flying for the player).</summary>
    public bool Waiting { get; set; }

    public string Verb => "Leave it a share";

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        flight = GetComponent<RavenFlight>();
        interactable.Configure(InteractionAnimation.GatherLow, 0f, 2.5f, false, InteractionKind.Use);
        interactable.enabled = false;
    }

    private void OnEnable() => interactable.Completed.AddListener(OnUsed);

    private void OnDisable() => interactable.Completed.RemoveListener(OnUsed);

    private void Update() => interactable.enabled = Waiting && flight.Current == RavenFlight.Phase.Perched;

    private void OnUsed()
    {
        GameObject user = interactable.Interactor;
        ItemInventory bag = user != null ? user.GetComponentInParent<ItemInventory>() : null;
        ItemDefinition food = bag != null ? OfferingStone.LeastFood(bag.Container) : null;
        if (food == null)
        {
            BeastSay.Post("Cross", "It wants food.", MessageKind.Warning);
            return;
        }

        RavenRecord raven = GameSession.Progress.Beasts.raven;
        BeastSettings settings = BeastSettings.Current;
        string outing = PlayerRaven.Outing();
        if (!RavenRules.TakesAShare(raven, outing))
        {
            BeastSay.Post("Hourglass", "It has had its share.");
            return;
        }

        bag.Container.Remove(food, 1);
        Waiting = false;
        flight.Caw();
        bool tamed = RavenRules.Give(raven, outing, settings);
        PlaytestLogger.Note(PlaytestLog.RavenShare, raven.name, raven.gifts, tamed ? "tamed" : "");
        if (tamed)
        {
            PlayerHorsemanship.PractiseWith(settings.ExperiencePerTamed);
            HorseNameWindow.Offer(BeastNames.Raven());
            BeastSay.Post("Heart", $"The raven stays: it is yours.", MessageKind.Gain);
            BeastSay.Post("Eye", $"[{GameInput.KeyLabel(GameInput.Raven)}] send it where you point.");
        }
        else
        {
            BeastSay.Post("Eye", $"The raven takes it ({raven.gifts}/{settings.GiftsToTame}).");
        }

        flight.FlyOff();
    }
}
