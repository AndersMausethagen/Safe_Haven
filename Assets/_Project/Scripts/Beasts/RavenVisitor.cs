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
            GameMessages.Post("The raven eyes your empty hands. It wants something to eat.", MessageKind.Warning);
            return;
        }

        RavenRecord raven = GameSession.Progress.Beasts.raven;
        BeastSettings settings = BeastSettings.Current;
        string outing = PlayerRaven.Outing();
        if (!RavenRules.TakesAShare(raven, outing))
        {
            GameMessages.Post("The raven has had its share today.", MessageKind.Info);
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
            HorseNameWindow.Offer(new NameAsk
            {
                Kicker = "A RAVEN OF YOUR OWN",
                Picture = settings.RavenPicture,
                Current = raven.name,
                Names = settings.RavenNames,
                Apply = name =>
                {
                    string clean = CharacterAppearance.CleanName(name);
                    raven.name = string.IsNullOrWhiteSpace(clean) ? settings.RavenName : clean;
                    GameMessages.Post($"You call it {raven.name}. It cocks its head, as if it knew already.", MessageKind.Gain);
                },
            });
            GameMessages.Post($"The raven takes the {food.DisplayName.ToLowerInvariant()} and doesn't fly. It hops to your shoulder. It is yours now: {raven.name}.", MessageKind.Gain);
            GameMessages.Post($"{GameInput.KeyLabel(GameInput.Raven)}: send {raven.name} to circle where you point. It uncovers the land and shows what moves there.", MessageKind.Info);
        }
        else
        {
            GameMessages.Post($"The raven takes the {food.DisplayName.ToLowerInvariant()} and flies off with it. It looks back once. ({raven.gifts}/{settings.GiftsToTame})", MessageKind.Info);
        }

        flight.FlyOff();
    }
}
