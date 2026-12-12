using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The player's own character while the Keeper's view is open (the user, 2026-12-02: "When entering Keepers view, the player character
/// should not stop doing what it's doing. Instead it should continue and act like an NPC, walking around helping around the base, or be
/// commanded from the player via the view"). What it was at goes on (an interaction runs by itself once begun). Then, as a hand about the
/// Haven, it does what the builders do, the player's way: walks (the navmesh's path, its own legs) to a scaffold paid for or an ordered
/// repair and hammers it through the scaffold's own interaction (the same work, animation and Construction practice as with the key), and
/// plants the saplings the Keeper asked for (PlantingOrders) from the bag or the stores, as the player's hands may at home. Commands from
/// the view (KeeperActions on the player, a scaffold's "Who…"): help out, stay put, go there, raise or mend this. Added and run by
/// KeeperView, only while it is open; the controls stay held by the view, so nothing here fights the keys.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerKeeperWork : MonoBehaviour
{
    public enum Mode
    {
        /// <summary>Finds work of its own: scaffolds, repairs, saplings.</summary>
        Help,
        /// <summary>Stands where it is (and finishes what it was at).</summary>
        Stay,
        /// <summary>Walks to a spot, then stays there.</summary>
        Go,
    }

    // Close enough to a corner of the path to head for the next; to a planting spot to plant.
    private const float CornerReach = 0.6f;
    private const float PlantReach = 1.4f;
    // A path is worked out again this often (a scaffold's site can move as it rises; something may have stepped in the way).
    private const float RepathSeconds = 2f;
    // No nearer than this after this long: the way is blocked, the work is left for a while.
    private const float StuckSeconds = 4f;
    private const float SkipSeconds = 30f;
    private const float LookAgainSeconds = 1.5f;
    private const float KneelSeconds = 1.2f;

    private PlayerMovement movement;
    private PlayerInteractor interactor;
    private Damageable health;
    private PlayerRiding riding;
    private ItemInventory bag;
    // The path's corners, kept when it is worked out (NavMeshPath.corners makes a new array each time it is read).
    private Vector3[] corners = System.Array.Empty<Vector3>();
    // What the card's words were last written for, so they are built only when that changes.
    private object wordsFor;
    private NavMeshPath path;
    private int corner;
    private float repathAt;
    private Vector3 pathTo;
    private float bestDistance;
    private float progressAt;
    private float lookAgainAt;
    private float kneelUntil = -1f;

    private Construction site;
    private Construction ordered;
    private Construction skipped;
    private float skippedUntil;
    private PlantingOrders.Order planting;
    private Vector3 goTo;

    /// <summary>What it does now, of its own accord or as told.</summary>
    public Mode Doing { get; private set; } = Mode.Help;

    /// <summary>The planting spot it has taken, or null.</summary>
    public PlantingOrders.Order Planting => enabled ? planting : null;

    /// <summary>What it is about, in a few words (the Keeper's card).</summary>
    public string Words { get; private set; } = "Helping about the Haven";

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        interactor = GetComponent<PlayerInteractor>();
        health = GetComponent<Damageable>();
        riding = GetComponent<PlayerRiding>();
        bag = GetComponent<ItemInventory>();
        path = new NavMeshPath();
        enabled = false;
    }

    /// <summary>The view opened: it carries on with what it was at, then helps out, or stays where it is when it stands far from home
    /// (<paramref name="stay"/>).</summary>
    public void Begin(bool stay = false)
    {
        Doing = stay ? Mode.Stay : Mode.Help;
        ordered = null;
        enabled = true;
    }

    /// <summary>The view closed: the player has their feet back (what it was hammering goes on until they move).</summary>
    public void End()
    {
        LetGoOfPlanting();
        site = null;
        ordered = null;
        Stop();
        enabled = false;
    }

    /// <summary>Back to finding work of its own.</summary>
    public void HelpOut()
    {
        Doing = Mode.Help;
        ordered = null;
        Say(null, "Helping about the Haven");
    }

    /// <summary>Stands where it is (what it is at is finished).</summary>
    public void Stay()
    {
        Doing = Mode.Stay;
        ordered = null;
        site = null;
        LetGoOfPlanting();
        Stop();
        Say(null, "Waiting here");
    }

    /// <summary>Walks to <paramref name="at"/> and waits there.</summary>
    public void GoTo(Vector3 at)
    {
        LetGoOfPlanting();
        site = null;
        ordered = null;
        goTo = at;
        Doing = Mode.Go;
        CancelWork();
        // Its progress counted from now (Stuck), not from an earlier walk.
        Stop();
        Say(null, "Walking there");
    }

    /// <summary>Raises or mends <paramref name="construction"/> now, then goes back to helping out.</summary>
    public void Build(Construction construction)
    {
        LetGoOfPlanting();
        CancelWork();
        ordered = construction;
        site = construction;
        Doing = Mode.Help;
        skipped = null;
    }

    private void Update()
    {
        if (movement == null || interactor == null)
        {
            return;
        }

        // Fallen, downed (co-op) or in the saddle: its legs aren't its own to steer; nothing is asked of them.
        if ((health != null && !health.IsAlive) || CoopDowned.IsDown || (riding != null && riding.IsRiding))
        {
            Say(this, "Not able to help now");
            return;
        }

        // At work (what it was at when the view opened, or a scaffold): the work runs by itself.
        if (interactor.Current != null)
        {
            Stop();
            Interactable at = interactor.Current;
            if (!ReferenceEquals(wordsFor, at))
            {
                Construction working = at != null ? at.GetComponentInParent<Construction>() : null;
                Say(at, working != null ? (working.IsRepairing ? $"Mending the {working.Definition.DisplayName}" : $"Raising the {working.Definition.DisplayName}")
                    : $"At the {(at != null && at.TryGetComponent(out IInteractionName named) ? named.InteractionName : "work")}");
            }

            return;
        }

        if (Time.time < kneelUntil)
        {
            Stop();
            return;
        }

        if (planting != null && kneelUntil >= 0f)
        {
            kneelUntil = -1f;
            Plant();
        }

        switch (Doing)
        {
            case Mode.Stay:
                Stop();
                return;
            case Mode.Go:
                if (WalkTo(goTo, CornerReach * 2f))
                {
                    Stop();
                    Doing = Mode.Stay;
                    Say(null, "Waiting here");
                }
                else if (Stuck())
                {
                    // No way there (across water, behind a closed ring of walls): it stops where it got to, rather than walking into
                    // the wall until told otherwise, as scaffolds and saplings out of reach are already given up on.
                    Stop();
                    Doing = Mode.Stay;
                    Say(null, "Couldn't get there: waiting here");
                }

                return;
        }

        if (planting != null)
        {
            WorkPlanting();
            return;
        }

        if (site == null || !Workable(site) || site.Site == null)
        {
            if (ordered != null && ordered == site)
            {
                ordered = null;
            }

            site = ordered != null && Workable(ordered) ? ordered : null;
            if (site == null && Time.time >= lookAgainAt)
            {
                lookAgainAt = Time.time + LookAgainSeconds;
                site = NextSite();
                if (site == null)
                {
                    planting = PlantingOrders.Take(transform.position, this, bag != null ? bag.Container : null);
                    if (planting != null)
                    {
                        return;
                    }
                }
            }
        }

        if (site == null)
        {
            Stop();
            Say(null, "Nothing to lend a hand with");
            return;
        }

        Interactable hammer = site.Site;
        if (!ReferenceEquals(wordsFor, site))
        {
            Say(site, site.IsRepairing ? $"Off to mend the {site.Definition.DisplayName}" : $"Off to raise the {site.Definition.DisplayName}");
        }

        if (hammer.DistanceFrom(transform.position) <= hammer.Range * 0.85f)
        {
            Stop();
            // A window open (the Keeper's own, a station's from afar): it waits by the work until it is closed.
            if (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen)
            {
                return;
            }

            if (!interactor.BeginWith(hammer, out string why) && why != PlayerInteractor.TooFar && why != "Busy.")
            {
                // Refused for itself (its materials short, someone else's): left for a while.
                Skip(site);
            }

            return;
        }

        if (!WalkTo(hammer.transform.position, 0f) && Stuck())
        {
            Skip(site);
        }
    }

    /// <summary>Whether its hands can take <paramref name="construction"/>: paid-for work waiting, or (sent to it) a scaffold not yet paid that
    /// the player can pay for, as the key would on the first blow.</summary>
    public bool Workable(Construction construction) =>
        construction != null && (construction.WantsHands || (construction == ordered && construction.IsBuilding && construction.CanWork(gameObject, out _)));

    // The nearest paid scaffold or ordered repair, the Keeper's priorities first (WorkRules), skipping the one just given up on.
    private Construction NextSite()
    {
        Construction best = null;
        float bestScore = float.MaxValue;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building == null || !building.TryGetComponent(out Construction construction) || !construction.WantsHands || construction.Site == null
                || (construction == skipped && Time.time < skippedUntil))
            {
                continue;
            }

            WorkPriority priority = GameSession.Here.ScaffoldPriority(building.Id);
            float score = (building.transform.position - transform.position).sqrMagnitude / (1f + Mathf.Max(0, (int)priority + 1) * 3f);
            if (priority != WorkPriority.Low && score < bestScore)
            {
                bestScore = score;
                best = construction;
            }
        }

        return best;
    }

    private void Skip(Construction construction)
    {
        skipped = construction;
        skippedUntil = Time.time + SkipSeconds;
        if (ordered == construction)
        {
            ordered = null;
        }

        site = null;
        Stop();
    }

    // To the spot, then kneel and plant it.
    private void WorkPlanting()
    {
        // Taken away on the way (Don't plant here, Clear Area): not planted after all.
        if (!PlantingOrders.IsLaid(planting))
        {
            planting = null;
            Stop();
            return;
        }

        if (!ReferenceEquals(wordsFor, planting))
        {
            Say(planting, $"Off to plant a {planting.Sapling.DisplayName.ToLowerInvariant()}");
        }

        Vector3 apart = planting.Spot - transform.position;
        apart.y = 0f;
        if (apart.magnitude <= PlantReach)
        {
            Stop();
            movement.TurnToward(apart);
            kneelUntil = Time.time + KneelSeconds;
            Say(this, $"Planting a {planting.Sapling.DisplayName.ToLowerInvariant()}");
            return;
        }

        if (!WalkTo(planting.Spot, PlantReach * 0.8f) && Stuck())
        {
            LetGoOfPlanting();
        }
    }

    // From the bag first, else the Haven's stores (at home the player's hands reach them: MaterialPool).
    private void Plant()
    {
        PlantingOrders.Order order = planting;
        planting = null;
        if (!PlantingOrders.IsLaid(order))
        {
            return;
        }

        if (order.Sapling == null || !PlantedTrees.CanPlantAt(order.Spot, order.Sapling.Sapling, out _))
        {
            PlantingOrders.Done(order);
            return;
        }

        bool fromBag = bag != null && bag.Container.Remove(order.Sapling, 1) >= 1;
        if (!fromBag && (!Place.AtHome || GameSession.Stash.Items.Remove(order.Sapling, 1) < 1))
        {
            PlantingOrders.Release(order);
            return;
        }

        if (!PlantedTrees.TryPlantAt(order.Spot, order.Sapling.Sapling, out _))
        {
            if (fromBag)
            {
                bag.Container.Add(order.Sapling, 1);
            }
            else
            {
                GameSession.Stash.Items.Add(order.Sapling, 1);
            }

            PlantingOrders.Done(order);
            return;
        }

        PlantingOrders.Done(order);
        GameEvents.Raise(new GameEvent(GameEventKind.Consumed, order.Sapling, 1, gameObject));
    }

    private void LetGoOfPlanting()
    {
        if (planting != null)
        {
            PlantingOrders.Release(planting);
            planting = null;
        }

        kneelUntil = -1f;
    }

    private void CancelWork()
    {
        if (interactor != null && interactor.Current != null)
        {
            interactor.CancelInteraction();
        }
    }

    // Along the navmesh's path to the point, on the player's own legs. True once within reach of it.
    private bool WalkTo(Vector3 point, float reach)
    {
        Vector3 here = transform.position;
        Vector3 flat = point - here;
        flat.y = 0f;
        if (flat.magnitude <= Mathf.Max(reach, CornerReach))
        {
            return true;
        }

        if (Time.time >= repathAt || (pathTo - point).sqrMagnitude > 1f)
        {
            repathAt = Time.time + RepathSeconds;
            if ((pathTo - point).sqrMagnitude > 1f)
            {
                bestDistance = float.MaxValue;
                progressAt = Time.time;
            }

            pathTo = point;
            corner = 1;
            bool found = NavMesh.SamplePosition(here, out NavMeshHit from, 2f, NavMesh.AllAreas)
                         && NavMesh.SamplePosition(point, out NavMeshHit to, 3f, NavMesh.AllAreas)
                         && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path)
                         && path.status != NavMeshPathStatus.PathInvalid;
            corners = found ? path.corners : System.Array.Empty<Vector3>();
        }

        // Toward the next corner; straight at the point when there is no path (close by, or off the navmesh).
        Vector3 next = point;
        while (corners.Length > 1 && corner < corners.Length)
        {
            Vector3 toCorner = corners[corner] - here;
            toCorner.y = 0f;
            if (toCorner.magnitude > CornerReach || corner == corners.Length - 1)
            {
                next = corners[corner];
                break;
            }

            corner++;
        }

        Vector3 step = next - here;
        step.y = 0f;
        movement.SetMovementInput(step.sqrMagnitude > 0.0001f ? step.normalized : Vector3.zero);

        float distance = flat.magnitude;
        if (distance < bestDistance - 0.25f)
        {
            bestDistance = distance;
            progressAt = Time.time;
        }

        return false;
    }

    // The card's words, written when what they are about changes.
    private void Say(object about, string words)
    {
        wordsFor = about;
        Words = words;
    }

    // No nearer for a while.
    private bool Stuck() => Time.time - progressAt > StuckSeconds;

    private void Stop()
    {
        if (movement != null)
        {
            movement.SetMovementInput(Vector3.zero);
        }

        bestDistance = float.MaxValue;
        progressAt = Time.time;
    }

    private void OnDisable()
    {
        if (movement != null)
        {
            movement.SetMovementInput(Vector3.zero);
        }
    }
}
