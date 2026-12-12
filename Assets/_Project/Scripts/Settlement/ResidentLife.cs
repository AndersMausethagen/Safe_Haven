using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A resident's day (GDD §15): they walk to their work and get on with it, eat, sit at the fire of an evening, sleep in their
/// house (walking in at night, its window lit while they are in; out of the door at dawn) or at their own spot by the portal
/// when no house is theirs (HavenHomes), and run for the portal when the haven is attacked. They stop to talk when spoken to and carry on after; asleep inside, a knock at the house's door
/// (HouseDoor) brings them out to talk, and they go back in after. What they do when is
/// ResidentRoutine and Settlement Settings › Daily Life; the gesture for a job is on its JobDefinition. Added by ResidentNpc. Where
/// the ground has no NavMesh they go straight to their place, as there is no way to walk there.
/// <para>The builders (HomeLifeSettings › Builders: the Carpenter and Mason) hammer the paid-for scaffolds at home in their working hours
/// (the Keeper's view, Docs/ColonyModeResearch_2026-11-21.md: walls and buildings rise while the player is home too, not only while
/// away), the nearest with room for one more, at <see cref="BuildRate"/>; work is added only in the game that keeps the Haven. They keep
/// out of deep water (DeepWater), and one who is stuck finds a fresh way before being put where they were going, and isn't put there in
/// plain sight of the Keeper's view (<see cref="Warps"/> counts those that were).</para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ResidentNpc))]
public sealed class ResidentLife : MonoBehaviour, IHauler
{
    private const float ThinkSeconds = 0.5f;
    private const float ArriveDistance = 0.7f;
    private const float StuckSeconds = 4f;
    private const float TalkTurnSpeed = 240f;
    private const float RingRadius = 2.4f;
    private const float WorkmateGap = 1.2f;
    private const float GuardRadius = 6f;
    // How many builders hammer at one scaffold at once; the next goes to another.
    private const int BuildersPerSite = 3;
    private const float BuildSpotGap = 0.8f;
    // Woken by a knock: how long they stand at the door for the player, and how long they linger after a talk.
    private const float AwakeSeconds = 12f;
    private const float AfterTalkSeconds = 2.5f;
    // A trip longer than this (metres left) is covered out of sight to Short Of metres from its end (a worked place far out in the land).
    private const float LongWay = 120f;
    private const float ShortOf = 30f;
    private static readonly int SpeedHash = Animator.StringToHash("Speed");

    private ResidentNpc npc;
    private Talkable talkable;
    private NavMeshAgent agent;
    private Animator animator;
    private CharacterEmotes emotes;
    private DayNightCycle clock;
    private Vector3 home;
    private Quaternion homeFacing;
    private Vector3 place;
    private Quaternion facing;
    private ResidentActivity activity;
    private bool started;
    private bool arrived;
    private float nextThinkAt;
    private float stuckSince = -1f;
    private float nextGestureAt;
    private float ringAngle;
    // A habit of theirs at work now (PeopleHabits): where it takes them.
    private bool inHabit;
    private int habitKey = -1;
    private bool habitFound;
    private bool habitMoved;
    // The angle round the fire they last sat at (SeatAngle): where a friend sits beside them.
    private float seatAngle = float.NaN;
    private HabitPlace habitPlace;
    // The place they work out in the land, as last found for the habit (PlaceWorkers): its yield comes home with them (TakeWorkedYield);
    // the place it came from, named as it goes in the chests, its spans' keys, marked taken then (PlaceFind.Brought), and the yield's
    // part of their load (let go with its keys if it can't go in: LetYieldGo, PutAway).
    private PlaceWorkers.Spot workedSpot;
    private string broughtFrom;
    private readonly List<string> broughtKeys = new List<string>();
    private readonly List<ItemAmount> broughtLoad = new List<ItemAmount>();
    private Vector3 habitAt;
    private Quaternion habitFacing;
    private float workShift;
    private GameObject tool;
    private ItemDefinition toolItem;
    private float workSoundAt = float.PositiveInfinity;
    private ResidentDefender defender;
    // The house they are asleep in (hidden inside, its window lit), and what was switched off to hide them.
    private BuildingObject insideOf;
    // The scaffold a builder is hammering at home, or null.
    private Construction building;
    private bool repathed;
    private float nextShortcut;
    private Renderer body;

    // A trip to a chest and back for their work (WorkerProduction): where they are on it, what they carry, a cart taken along.
    private enum Trip
    {
        None,
        /// <summary>To a free cart near the workplace first, to take its shafts beside it (as the player does).</summary>
        ToCart,
        ToChest,
        ToStation,
        /// <summary>A Farmer to the nearest water (Fields), then back to the plots with it.</summary>
        ToWater,
        /// <summary>In free time, to a station nobody works whose finished work waits (Haul), then on to the chests with it.</summary>
        ToOutput,
        OutputToChest,
        /// <summary>Logs or stone they still carry from a ring when their plan changed, to the nearest chest before anything else.</summary>
        LoadToChest,
        /// <summary>Up for the day, to the nearest chest for their breakfast (ResidentMeals.EatOne).</summary>
        ToBreakfast,
        /// <summary>Eating it there, the food in hand, until Eating Until.</summary>
        Eating,
        /// <summary>To the nearest chest for a sapling the Keeper asked to have planted (PlantingOrders), then on with it in hand.</summary>
        ToSaplingChest,
        /// <summary>Carrying the sapling to its spot, where it leaves the stores as it goes into the ground.</summary>
        ToPlant,
    }

    // The planting spot taken (PlantingOrders), while on the way for its sapling or with it.
    private PlantingOrders.Order planting;

    /// <summary>The planting spot they have taken, or null.</summary>
    public PlantingOrders.Order Planting => trip == Trip.ToSaplingChest || trip == Trip.ToPlant ? planting : null;

    // How far a chest may be for a sapling.
    private const float SaplingChestReach = 250f;

    private float eatingUntil;
    private float nextBreakfastLook;
    private const float EatingSeconds = 8f;

    // The station whose output is being carried to the chests in free time (Trip.ToOutput, OutputToChest), and when to look again.
    private StationQueue hauling;
    private CraftingStation haulingFrom;
    private float nextHaulLook;
    private const float HaulLookSeconds = 12f;
    private const float HaulReach = 70f;

    private const float TripLookSeconds = 1.5f;
    private const float CarriedScale = 0.8f;
    private Trip trip;
    private StashChest tripChest;
    private bool carryingBack;
    private readonly List<ItemAmount> carrying = new List<ItemAmount>();
    private Haulable cart;
    private Haulable cartWanted;
    private Collider[] ownColliders;
    private float nextTripLook;
    private Vector3 workPlace;
    private Quaternion workFacingThere = Quaternion.identity;

    // Working a ring (RingWork): the ring, the tree or rock they are at (claimed), the work left on it, the weight of the logs or stone on
    // their way to the chests, and when their bench was last looked at.
    private const float BenchLookSeconds = 2f;
    private RingOrder fellingRing;
    private RingTarget ringAt;
    // In a small scene with a friend (SmallScenes): where they stand and what they face.
    private bool inScene;
    private Vector3 sceneAt;
    private Vector3 sceneLook;
    private float chopLeft;
    // The whole of the work on the tree or rock in hand, and when a quarrier's next blow shows on the rock (NPCs work like the player:
    // a placed rock loses pieces to their blows as to the player's, ResourceNodeFeedback).
    private float chopTotal;
    private float nextChipAt;
    private const float ChipSeconds = 1.1f;
    // Seconds of building work not yet counted toward their Construction (counted a second's worth at a time).
    private float hammeredSince;
    private bool logsToChest;
    private float carriedWeight;
    // A tree they felled, lying there to be cut up as the player cuts one (FelledLog: its limbs, then each section), and the logs it still
    // owes them, a share with each step (RingWork.ShareOf). Not saved: what is still owed goes to the chests if the work is given up.
    private bool isBucking;
    private FelledLog buckingLog;
    private Vector3 buckWalkedTo = new Vector3(float.NaN, 0f, 0f);
    private readonly List<ItemAmount> buckOwed = new List<ItemAmount>();
    private float buckLeft;
    // When a guard with no post free may look again (KeepsGuard).
    private float nextGuardLook;
    // A Farmer on the way back from the water (Fields), and when they may look for water again after finding none in reach.
    private bool carryingWater;
    private float nextWaterLook;
    private float benchLookAt;
    private bool benchBusy;
    private BuildingObject sleepsIn;
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    private readonly List<Collider> hiddenColliders = new List<Collider>();
    private readonly List<Behaviour> hiddenParts = new List<Behaviour>();
    // Woken by a knock: at the door until then, facing the player.
    private float awakeUntil = -1f;

    /// <summary>What they are about right now.</summary>
    public ResidentActivity Activity => activity;

    /// <summary>True once they are at the place for it and getting on with it.</summary>
    public bool HasArrived => arrived;

    /// <summary>Asleep inside their house: not seen, its window lit. Spoken to only by knocking at its door (HouseDoor).</summary>
    public bool IsIndoors => insideOf != null;

    /// <summary>The house they are asleep in, or null.</summary>
    public BuildingObject Inside => insideOf;

    /// <summary>In bed, in a house or at their spot by the portal: no lantern then.</summary>
    public bool IsResting => activity == ResidentActivity.Sleep && arrived;

    private void OnEnable()
    {
        Living.Add(this);
        HavenHomes.Changed += Refresh;
        HavenHomes.NoteIndoors(insideOf, true);
    }

    // Switched off (the scene going) while asleep inside: the house no longer counts them, and they stay as they are.
    private void OnDisable()
    {
        Living.Remove(this);
        if (npc != null && npc.Resident != null && ByWho.TryGetValue(npc.Resident, out ResidentLife known) && known == this)
        {
            ByWho.Remove(npc.Resident);
        }

        building = null;
        // Going with the scene: the trip ends where it stands, no walk back and no tool made while the scene closes.
        ClearTrip();
        // A worked place's yield still in hand goes back to its place unmarked, as the last save holds it: by now GameSession may hold
        // another game (a load or a visit swaps it before this scene closes), whose stores and marks it isn't. Setting out for a raid,
        // visiting or loading empties their hands first (SaveGameService.EmptyHandsAtHome), into the game being left.
        LetYieldGo(load, broughtLoad, broughtKeys);
        broughtFrom = null;
        StopFelling(true);
        fellingRing = null;
        HavenHomes.Changed -= Refresh;
        HavenHomes.NoteIndoors(insideOf, false);
    }

    private void Awake()
    {
        WalkerFootprints.AddTo(gameObject);
        ColdBreath.AddTo(gameObject);
        npc = GetComponent<ResidentNpc>();
        talkable = GetComponent<Talkable>();
    }

    /// <summary>Their own spot, where they sleep, and which side of the fire is theirs.</summary>
    public void Settle(Vector3 homePosition, Quaternion homeRotation, int seat)
    {
        home = homePosition;
        homeFacing = homeRotation;
        // The golden angle, so any number of them sit apart.
        ringAngle = seat * 137.5f;
        // Those who share a workplace stand side by side along it.
        workShift = (seat % 3 - 1) * WorkmateGap;
    }

    private void Start()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator != null && !animator.TryGetComponent(out emotes))
        {
            emotes = animator.gameObject.AddComponent<CharacterEmotes>();
        }

        clock = FindAnyObjectByType<DayNightCycle>();
        SettlementSettings settings = SettlementSettings.Current;
        body = GetComponentInChildren<SkinnedMeshRenderer>();
        // People don't swim: deep water is left out of their way (DeepWater, as for creatures since the 2026-11-21 playtest).
        int walkable = DeepWater.MaskFor(NavMesh.AllAreas, false);
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 4f, walkable))
        {
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.areaMask = walkable;
            agent.radius = 0.35f;
            agent.height = 1.8f;
            agent.speed = settings.ResidentWalkSpeed;
            agent.angularSpeed = 300f;
            agent.acceleration = 6f;
            agent.stoppingDistance = 0.1f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            agent.Warp(hit.position);
        }

        started = true;
        // On arriving in the scene everyone is already where the hour has them: a whole haven doesn't set off at once on every load.
        Decide(true);
    }

    /// <summary>Thinks again now (a workplace was built, or a job given).</summary>
    public void Refresh()
    {
        if (started)
        {
            Decide(false, true);
        }
    }

    private void Update()
    {
        if (!started)
        {
            return;
        }

        if (KeepsGuard())
        {
            return;
        }

        if (insideOf != null)
        {
            // Asleep in the house: only the hour (or danger) brings them out.
            if (Time.time >= nextThinkAt)
            {
                nextThinkAt = Time.time + ThinkSeconds;
                Decide(false);
            }

            return;
        }

        if (talkable != null && talkable.IsTalking)
        {
            if (awakeUntil >= 0f)
            {
                awakeUntil = Time.time + AfterTalkSeconds;
            }

            Listen();
            return;
        }

        // Woken by a knock: at the door for the player a little while, then back to bed (or on to the day, if it came).
        if (awakeUntil >= 0f)
        {
            if (Time.time < awakeUntil)
            {
                arrived = true;
                Listen();
                return;
            }

            awakeUntil = -1f;
            Decide(false, true);
        }

        if (agent != null && agent.isStopped)
        {
            agent.isStopped = false;
            arrived = false;
        }

        if (Time.time >= nextThinkAt)
        {
            nextThinkAt = Time.time + ThinkSeconds;
            Decide(false);
            // On a drawn path they walk faster, as the player does (HavenPaths).
            if (agent != null && agent.enabled && !arrived)
            {
                SettlementSettings pace = SettlementSettings.Current;
                agent.speed = (activity == ResidentActivity.Shelter ? pace.ResidentRunSpeed : pace.ResidentWalkSpeed) * HavenPaths.SpeedAt(transform.position);
            }
        }

        if (arrived)
        {
            GetOnWithIt();
        }
        else
        {
            GetThere();
        }

        if (animator != null)
        {
            animator.SetFloat(SpeedHash, agent != null && agent.isOnNavMesh ? agent.velocity.magnitude : 0f, 0.15f, Time.deltaTime);
        }
    }

    // A breach is on and their job defends the Haven: they are on guard until it is over, and the guard is who the player sees.
    private bool KeepsGuard()
    {
        // Called out: a ward breach, or a corruption night (GuardPosts); as many guards as the defences allow, in order.
        bool called = GuardPosts.CalledOut(out bool night);
        bool breach = GuardPosts.InBreach;
        CompanionDefinition how = called ? GuardPosts.FightsAs(npc.Record, breach, DefenceSettings.Current) : null;
        defender ??= new ResidentDefender(transform, animator, agent);
        if (how != null && !defender.IsOnGuard)
        {
            // Talking with the player, they finish first; with no post free, they look again now and then.
            if (Time.time < nextGuardLook || (talkable != null && talkable.IsTalking))
            {
                return false;
            }

            int rank = GuardPosts.Rank(GameSession.Here, npc.Record);
            bool posted = rank >= 0 && rank < GuardPosts.Cap(DefenceSettings.Current);
            // In a breach, who stands is the one rule the waves and the marks also ask (GuardPosts.FightsBreach); on a night or at the horn,
            // those with a post.
            bool stands = breach ? GuardPosts.FightsBreach(GameSession.Here, npc.Record, DefenceSettings.Current) : posted;
            if (!stands)
            {
                // No post for them (more guards than the defences hold): they shelter with the rest.
                nextGuardLook = Time.time + 2f;
                return false;
            }

            // In a breach everyone without a post fights round the portal (GuardPost's ring).
            rank = posted ? rank : -1;

            ComeOut();
            if (emotes != null && emotes.IsPlaying)
            {
                emotes.Stop();
            }

            defender.Stand(npc.Resident, how, GuardPost(rank, night), breach);
            if (!defender.IsOnGuard)
            {
                // Nowhere to stand (off the navmesh): not again every frame.
                nextGuardLook = Time.time + 2f;
            }
        }
        else if (how == null && defender.IsOnGuard)
        {
            defender.StandDown();
            Decide(false, true);
        }

        return defender.IsOnGuard;
    }

    // A post set in the Keeper's view (in order); else up on the Watch Post if that is where their job is; else, on a corruption
    // night, between the portal and the side it comes from; otherwise a ring out from the portal, between it and what comes.
    private Vector3 GuardPost(int rank, bool night)
    {
        guardOnRing = false;
        // On a corruption night only the posts on its side count (those set for a breach's lanes may face elsewhere).
        bool nightSide = night && CorruptionNights.Current != null && HomePortal.Current != null;
        Vector3 portal = HomePortal.Current != null ? HomePortal.Current.transform.position : home;
        System.Collections.Generic.List<Vector3> posts = GuardPosts.PostsFor(GameSession.Here.Posts, portal, nightSide,
            nightSide ? CorruptionNights.Current.Bearing : 0f, DefenceSettings.Current);
        if (rank >= 0 && rank < posts.Count)
        {
            return posts[rank];
        }

        if (nightSide)
        {
            return GuardPosts.Walkable(GuardPosts.TowardTheNight(portal, CorruptionNights.Current.Bearing, rank, DefenceSettings.Current));
        }

        BuildingObject post = npc.Workplace;
        if (post != null && post.GetComponent<WatchPostArcher>() != null && npc.TryGetWorkplace(out Vector3 spot, out _))
        {
            return spot;
        }

        Vector3 round = Quaternion.Euler(0f, ringAngle, 0f) * Vector3.forward;
        guardOnRing = true;
        return (HomePortal.Current != null ? HomePortal.Current.transform.position : home) + round * GuardRadius;
    }

    // Standing on the ring round the portal: no post of the player's and no Watch Post of their own.
    private bool guardOnRing;

    /// <summary>The guard they have become in a breach, or null.</summary>
    public Companion Guard => defender?.Guard;

    /// <summary>True while they stand guard with no post of the player's (nor a Watch Post of their own): free to be sent where the band
    /// breaks in, and to mend the walls while it gathers (WardBreachDirector.Guards).</summary>
    public bool GuardsFreely => defender != null && defender.IsOnGuard && guardOnRing;

    private void Listen()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
        }

        if (emotes != null && emotes.IsPlaying)
        {
            emotes.Stop();
        }

        if (animator != null)
        {
            animator.SetFloat(SpeedHash, 0f, 0.15f, Time.deltaTime);
        }

        Player player = Player.Current;
        if (player != null)
        {
            Vector3 toPlayer = player.transform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toPlayer), TalkTurnSpeed * Time.deltaTime);
            }
        }
    }

    private void Decide(bool atOnce, bool again = false)
    {
        // Saved orders found again; one gone meanwhile (its mark taken by another, its scaffold taken down) gives way to the next.
        RestoreOrders();
        if (!HasOrder && ((object)ordered != null || (object)orderedBuild != null || orders.Count > 0))
        {
            NextOrder();
        }

        SettlementSettings settings = SettlementSettings.Current;
        bool hasWorkplace = npc.TryGetWorkplace(out Vector3 workSpot, out Quaternion workFacing);
        float hour = clock != null ? clock.Hour : 12f;
        bool danger = InDanger(settings);
        // Asleep in their house, a creature prowling past is no reason to run out into the dark: only a breach brings them out.
        if (danger && insideOf != null && (WardBreachDirector.Current == null || !WardBreachDirector.Current.IsActive))
        {
            danger = false;
        }
        // Their own day: an early riser up and at work sooner, a Night Eyes or a tireless one working later (their traits).
        ResidentHours hours = ResidentRoutine.HoursOf(npc.Record, settings.ResidentHours, HavenCustoms.WorkHours(GameSession.Here));
        ResidentActivity next = ResidentRoutine.InTheCold(ResidentRoutine.Decide(hour, hours, hasWorkplace, danger), hour, PlayerWarmth.ColdNow());
        // A builder with a scaffold waiting builds in working hours rather than standing at their workplace, going out or, with no
        // workplace built yet, sitting at the fire.
        bool workTime = ResidentRoutine.InTheCold(ResidentRoutine.Decide(hour, hours, true, danger), hour, PlayerWarmth.ColdNow())
            == ResidentActivity.Work;
        inWorkHours = workTime;
        // An order from the Keeper's view is seen to at once, at any hour but danger's or a festival's.
        bool orderedNow = !danger && !Gathered && HasOrder;
        Construction scaffold = (workTime || orderedNow) && ordered == null && !Gathered ? ScaffoldToBuild() : null;
        if (scaffold != null)
        {
            next = ResidentActivity.Work;
        }

        // A woodcutter or mason with a ring drawn works it in working hours, after any scaffold (RingWork); anyone ordered to a mark, now.
        RingOrder ring = (workTime || orderedNow) && scaffold == null && !Gathered ? RingToWork() : null;
        if (ring != null)
        {
            next = ResidentActivity.Work;
            scaffold = null;
        }

        // The order lapsed as it was looked at (its tree taken by another, its scaffold out of reach): out of working hours their
        // own ring or any scaffold doesn't keep them up.
        if (orderedNow && !workTime && !HasOrder && (ring != null || scaffold != null))
        {
            ring = null;
            scaffold = null;
            next = ResidentRoutine.InTheCold(ResidentRoutine.Decide(hour, hours, hasWorkplace, danger), hour, PlayerWarmth.ColdNow());
        }

        // An outing only from an idle bench (it used to take them off work waiting at it), and not while a plot dries untended.
        bool freeToGo = scaffold == null && ring == null && !BenchHasWork() && UntendedDryPlot(FarmSettings.Current) == null
                        && (next == ResidentActivity.Work || (next == ResidentActivity.Fire && !hasWorkplace && hour >= settings.ResidentHours.WorkFrom));
        if (freeToGo && GoingOut(hour, out Vector3 outTo, out Quaternion outFacing))
        {
            next = ResidentActivity.Outing;
            workSpot = outTo;
            workFacing = outFacing;
        }

        if (Gathered && !danger)
        {
            next = ResidentActivity.Fire; // everyone to the festival's bonfire, or to the portal for a milestone
        }
        if (next != ResidentActivity.Work)
        {
            scaffold = null;
            ring = null;
        }

        // Two friends meeting (SmallScenes): their free time at the spot the scene chose, facing each other.
        bool scene = next == ResidentActivity.Fire && !danger && !Gathered && npc.Resident != null
            && SmallScenes.SpotFor(npc.Resident, out sceneAt, out sceneLook);
        // A habit of one of their traits (PeopleHabits): free time, or a meal, spent where it says, not at the fire.
        TraitHabit doing = default;
        bool habit = !scene && !danger && !Gathered && PeopleHabits.Now(npc.Record, hour, next, out doing);
        if (habit)
        {
            // Found once for a habit (the lanes once a half hour), not every think: places are looked up in the scene.
            int day = GameSession.Here != null ? GameSession.Here.DaysPassed : 0;
            int key = ((day % 1000) * 8 + (int)doing.place) * 100 + (doing.place == HabitPlace.Lanes ? Mathf.FloorToInt(hour * 2f) : 0);
            if (key != habitKey)
            {
                habitKey = key;
                habitFound = HabitSpot(doing.place, hour, out habitAt, out habitFacing);
                // Already in the habit and the spot moved on (the lanes' next door): they go there.
                habitMoved = inHabit && habitFound;
            }

            habit = habitFound;
        }
        HabitPlace place0 = habit ? doing.place : habitPlace;
        bool moved = habitMoved;
        habitMoved = false;
        if (next == activity && scaffold == building && ring == fellingRing && scene == inScene && habit == inHabit && place0 == habitPlace && !moved
            && started && !atOnce && !again)
        {
            return;
        }

        // Off from the place they work out in the land, having been at it (not driven off by danger, which they come back from): what it
        // yielded that the player didn't take comes home with them, in hand, to the chests (Docs/GameplaySystemsAnalysis_2026-12-10.md
        // gap1-6, the user's answer 25; NPCs work like the player). Taken here, before the new plan, so the load is theirs as they set off.
        bool leavingWorked = inHabit && habitPlace == HabitPlace.Worked && arrived && !danger && !(habit && place0 == HabitPlace.Worked);
        bool bringsYield = leavingWorked && TakeWorkedYield();

        inScene = scene;
        inHabit = habit;
        habitPlace = place0;

        building = scaffold;
        if (ring != fellingRing || ring == null)
        {
            StopFelling(false);
            fellingRing = ring;
        }
        repathed = false;
        // A new plan ends any trip: what they carried never left the chest or the station.
        ResetTrip();

        // Their house, if one is theirs: they sleep inside it, going in at its door.
        bool housed = npc.TryGetHome(out Vector3 door, out Quaternion outward, out BuildingObject house);
        if (insideOf != null && (next != ResidentActivity.Sleep || insideOf != house))
        {
            ComeOut();
        }

        activity = next;
        sleepsIn = next == ResidentActivity.Sleep && housed ? house : null;
        switch (next)
        {
            case ResidentActivity.Work when building != null:
                place = BuildSpot(building, out facing);
                break;
            // On the way to a chest with a ring's logs or stone: still there, load in hand (thought again on the same ring, they once
            // walked to its middle and put the load away there: the review of 2026-11-30).
            case ResidentActivity.Work when fellingRing != null && logsToChest && logsChest != null:
                place = SpotBeside(logsChest.transform, out facing);
                ShowTool(load.Count > 0 ? load[0].Item : null, CarriedScale);
                break;
            case ResidentActivity.Work when fellingRing != null:
                place = ringAt.IsSet ? TreeSpot(out facing) : fellingRing.Centre;
                facing = ringAt.IsSet ? facing : transform.rotation;
                break;
            case ResidentActivity.Work:
                place = workSpot + workFacing * Vector3.right * workShift;
                facing = workFacing;
                workPlace = place;
                workFacingThere = facing;
                break;
            case ResidentActivity.Sleep:
                place = housed ? door : home;
                facing = housed ? outward * Quaternion.Euler(0f, 180f, 0f) : homeFacing;
                if (insideOf != null)
                {
                    // Already in bed in this house: nothing to walk to.
                    return;
                }

                break;
            case ResidentActivity.Outing:
                place = workSpot;
                facing = workFacing;
                break;
            case ResidentActivity.Fire when inHabit:
            case ResidentActivity.Meal when inHabit:
                place = habitAt;
                facing = habitFacing;
                break;
            case ResidentActivity.Fire when inScene:
                place = sceneAt;
                Vector3 toFriend = sceneLook - sceneAt;
                toFriend.y = 0f;
                facing = toFriend.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toFriend) : transform.rotation;
                break;
            default:
                Vector3 centre = Gathering(next, settings);
                seatAngle = SeatAngle();
                Vector3 round = Quaternion.Euler(0f, seatAngle, 0f) * Vector3.forward;
                place = centre + round * RingRadius;
                facing = Quaternion.LookRotation(-round);
                break;
        }

        if (agent != null)
        {
            agent.speed = next == ResidentActivity.Shelter ? settings.ResidentRunSpeed : settings.ResidentWalkSpeed;
        }

        if (emotes != null && emotes.IsPlaying)
        {
            emotes.Stop();
        }

        arrived = false;
        stuckSince = -1f;
        workSoundAt = float.PositiveInfinity;
        ShowTool(null, 1f);
        if (atOnce || agent == null || !agent.isOnNavMesh)
        {
            PutThere();
        }
        else if (NavMesh.SamplePosition(place, out NavMeshHit hit, 3f, agent.areaMask)
                 // A spot inside a building's footprint or a thicket: the nearest walkable ground a little further out (the systems review
                 // of 2026-11-30: with no path set they counted as arrived where they stood, and stood there staring).
                 || NavMesh.SamplePosition(place, out hit, 8f, agent.areaMask))
        {
            agent.SetDestination(hit.position);
        }
        else
        {
            // Nowhere near walkable ground: the old path is dropped rather than walked to a place they no longer mean to go.
            agent.ResetPath();
        }

        // A worked place's yield in hand: straight to the chests with it (Trip.LoadToChest), then on with the plan. At bedtime it waits
        // for the morning (GetOnWithIt), as a ring's load does.
        if (bringsYield && next != ResidentActivity.Sleep && next != ResidentActivity.Shelter && fellingRing == null && trip == Trip.None)
        {
            StartLoadTrip();
        }
    }

    // Takes what their worked place yielded that the player didn't (PlaceFind.TakeYieldsFor) into their load; false when nothing waited, or
    // when the Haven's place verbs say the yield waits for the player (HavenPlaceVerbs › Workers Bring Yields Home off). Never while a scene
    // change is under way: the game may already be the next one (a visit's), and this scene is closing.
    private bool TakeWorkedYield()
    {
        HavenPlaceVerbs verbs = HavenPlaceVerbs.Current;
        if (HavenVisit.IsVisiting || SceneTransition.IsBusy || verbs == null || !verbs.WorkersBringYieldsHome || workedSpot.Place == null)
        {
            return false;
        }

        List<ItemAmount> yield = PlaceFind.TakeYieldsFor(workedSpot.Place, workedSpot.Region, broughtKeys);
        if (yield.Count == 0)
        {
            return false;
        }

        // A load still in hand (a ring's, left for the morning) keeps its weight: this goes on top.
        if (load.Count == 0)
        {
            carriedWeight = 0f;
        }

        HandOver(yield);
        broughtLoad.AddRange(yield);
        broughtFrom = workedSpot.Place.name;
        return true;
    }

    // Where they gather: the fire nearest their home if there is one, else the portal. In danger, always the portal: it is the
    // heart of the place.
    // Their place round the fire: beside a friend sitting there (Friendly or better), across from a rival; else their own seat.
    private float SeatAngle()
    {
        ResidentRecord record = npc.Record;
        if (record == null || HavenVisit.IsVisiting)
        {
            return ringAngle;
        }

        float rival = float.NaN;
        foreach (ResidentLife other in Living)
        {
            if (other == this || other.npc == null || other.npc.Record == null || other.inHabit || other.inScene
                || (other.activity != ResidentActivity.Fire && other.activity != ResidentActivity.Meal))
            {
                continue;
            }

            float theirs = float.IsNaN(other.seatAngle) ? other.ringAngle : other.seatAngle;
            int level = PeopleStandings.LevelOf(GameSession.Here, record, other.npc.Record);
            if (level >= 1)
            {
                // Either side of them, then a seat further: the first nobody else sits at.
                foreach (float step in SeatSteps)
                {
                    if (SeatFree(theirs + step))
                    {
                        return theirs + step;
                    }
                }
            }

            if (level <= -1 && float.IsNaN(rival))
            {
                rival = theirs + 180f;
            }
        }

        return float.IsNaN(rival) ? ringAngle : rival;
    }

    private static readonly float[] SeatSteps = { 24f, -24f, 48f, -48f };

    // Nobody else at the fire sits within half a seat of this angle.
    private bool SeatFree(float angle)
    {
        foreach (ResidentLife other in Living)
        {
            if (other != this && !float.IsNaN(other.seatAngle) && (other.activity == ResidentActivity.Fire || other.activity == ResidentActivity.Meal)
                && !other.inHabit && !other.inScene && Mathf.Abs(Mathf.DeltaAngle(other.seatAngle, angle)) < 12f)
            {
                return false;
            }
        }

        return true;
    }

    // Where a habit takes them now (PeopleHabits), from their home and the Haven's places. False where there is no such place.
    private bool HabitSpot(HabitPlace kind, float hour, out Vector3 at, out Quaternion facingThere)
    {
        at = default;
        facingThere = transform.rotation;
        Vector3 portal = HomePortal.Current != null ? HomePortal.Current.transform.position : home;
        Vector3 from = npc.TryGetHome(out Vector3 door, out _, out _) ? door : home;
        Vector3 look = portal;
        switch (kind)
        {
            case HabitPlace.Edge:
            {
                Vector3 out0 = from - portal;
                out0.y = 0f;
                out0 = out0.sqrMagnitude > 1f ? out0.normalized : Quaternion.Euler(0f, ringAngle, 0f) * Vector3.forward;
                at = portal + out0 * ((from - portal).magnitude + 18f);
                look = at + out0;
                break;
            }
            case HabitPlace.Stones:
            {
                OfferingStone nearest = null;
                float best = 190f * 190f;
                foreach (OfferingStone stone in FindObjectsByType<OfferingStone>())
                {
                    float distance = (stone.transform.position - from).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        nearest = stone;
                    }
                }

                if (nearest == null)
                {
                    return false;
                }

                look = nearest.transform.position;
                Vector3 back = from - look;
                back.y = 0f;
                at = look + (back.sqrMagnitude > 0.01f ? back.normalized : Vector3.forward) * 2.5f;
                break;
            }
            case HabitPlace.Water:
                if (!SmallScenes.Shore(from, out at))
                {
                    return false;
                }

                look = at + (at - from);
                break;
            case HabitPlace.Lanes:
            {
                // Door to door as the hours pass: the house for this half hour.
                var houses = new List<BuildingObject>();
                foreach (BuildingObject building in BuildingObject.Active)
                {
                    if (building != null && building.Beds > 0)
                    {
                        houses.Add(building);
                    }
                }

                if (houses.Count == 0)
                {
                    return false;
                }

                BuildingObject passing = houses[Mathf.Abs(Mathf.FloorToInt(hour * 2f) + Living.IndexOf(this)) % houses.Count];
                Vector3 doorOut = passing.Door(out Quaternion outward) ;
                Vector3 away = outward * Vector3.forward;
                at = doorOut + away * 3f;
                look = at + away;
                break;
            }
            case HabitPlace.Worked:
                // Their place out in the land (PlaceWorkers): the quarry, the field, the rest.
                if (!PlaceWorkers.TryGet(npc.Resident, hour, out PlaceWorkers.Spot worked))
                {
                    return false;
                }

                at = worked.At;
                look = worked.Look;
                workedSpot = worked;
                break;
            case HabitPlace.Watch:
            {
                IReadOnlyList<Vector3> posts = GameSession.Here.Posts;
                if (posts.Count == 0)
                {
                    return HabitSpot(HabitPlace.Edge, hour, out at, out facingThere);
                }

                at = posts[0];
                foreach (Vector3 post in posts)
                {
                    if ((post - from).sqrMagnitude < (at - from).sqrMagnitude)
                    {
                        at = post;
                    }
                }

                Vector3 outward = at - portal;
                outward.y = 0f;
                look = at + (outward.sqrMagnitude > 0.01f ? outward.normalized : Vector3.forward);
                break;
            }
        }

        if (!NavMesh.SamplePosition(at, out NavMeshHit hit, 6f, NavMesh.AllAreas))
        {
            return false;
        }

        at = hit.position;
        Vector3 toward = look - at;
        toward.y = 0f;
        facingThere = toward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toward) : transform.rotation;
        return true;
    }

    // A placed rock being quarried shows each blow as the player's do: how far the work is, then the swing (pieces loosen, sound, dust).
    private void ChipRock()
    {
        ResourceNode rock = ringAt.Rock;
        if (rock == null || rock.IsDepleted || rock.Definition == null || rock.Definition.BurstPieces <= 0 || chopTotal <= 0f
            || Time.time < nextChipAt)
        {
            return;
        }

        nextChipAt = Time.time + ChipSeconds;
        rock.NoteWorked(1f - chopLeft / chopTotal);
        rock.NotifySwing(SwingResult.Normal, transform.position);
    }

    // Everyone gathers: a festival at its bonfire, or a milestone at the portal (HavenCelebration). Work, habits and small scenes wait.
    // Only those the celebration took in when it began (HavenCelebration.Joins: awake, outdoors, near enough): nobody is got out of bed.
    private bool Gathered => Festivals.Now != null || HavenCelebration.Joins(this);

    private Vector3 Gathering(ResidentActivity next, SettlementSettings settings)
    {
        // A milestone's gathering at the portal (HavenCelebration) is short and comes first; a festival's at its bonfire.
        if (HavenCelebration.Joins(this) && next != ResidentActivity.Shelter)
        {
            return HavenCelebration.Place;
        }

        if (Festivals.Now != null && next != ResidentActivity.Shelter)
        {
            return Festivals.Place;
        }

        // A Feast Green's fire first (Yards), else the fire nearest home.
        Vector3 from = npc.TryGetHome(out Vector3 door, out _, out _) ? door : home;
        BuildingObject fire = next != ResidentActivity.Shelter && settings.ResidentGatheringPlace != null
            ? Yards.GatheringFire(from, settings.ResidentGatheringPlace) ?? BuildingObject.Nearest(settings.ResidentGatheringPlace, from)
              ?? BuildingObject.Find(settings.ResidentGatheringPlace) : null;
        if (fire != null)
        {
            return fire.transform.position;
        }

        return HomePortal.Current != null ? HomePortal.Current.transform.position : home;
    }

    // Places someone may walk out to on a day off work: the waystones and the lakeshore, near enough home and away
    // from where creatures gather. Found once per scene.
    private static readonly List<(Vector3 at, Vector3 lookAt)> OutingSpots = new List<(Vector3, Vector3)>();

    // Everyone living their day here, to share out the scaffolds; and by who they are (Of, asked by every station each look).
    private static readonly List<ResidentLife> Living = new List<ResidentLife>();

    /// <summary>Everyone living in the scene now (the Keeper's view draws their orders).</summary>
    public static IReadOnlyList<ResidentLife> All => Living;
    private static readonly Dictionary<ResidentDefinition, ResidentLife> ByWho = new Dictionary<ResidentDefinition, ResidentLife>();

    /// <summary>How many times someone stuck was put where they were going, this session (probes: few is good).</summary>
    public static int Warps { get; private set; }

    /// <summary>True while hammering (or walking to) a scaffold at home.</summary>
    public bool IsBuilding => building != null && activity == ResidentActivity.Work;


    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        OutingSpots.Clear();
        outingSpotsScene = default;
        Living.Clear();
        ByWho.Clear();
        Warps = 0;
        highestScaffold = WorkPriority.Normal;
        highestScaffoldAt = float.NegativeInfinity;
    }
    private static UnityEngine.SceneManagement.Scene outingSpotsScene;

    private bool GoingOut(float hour, out Vector3 to, out Quaternion facingThere)
    {
        to = default;
        facingThere = Quaternion.identity;
        string who = npc.Resident != null ? npc.Resident.DisplayName : name;
        int day = GameSession.Here.DaysPassed;
        if (!ResidentRoutine.Outing(who, day, out float start, out float hours) || hour < start || hour >= start + hours)
        {
            return false;
        }

        FindOutingSpots();
        if (OutingSpots.Count == 0)
        {
            return false;
        }

        (Vector3 at, Vector3 lookAt) = OutingSpots[Mathf.Abs((who.GetHashCode() + day) % OutingSpots.Count)];
        to = at;
        Vector3 look = lookAt - at;
        look.y = 0f;
        facingThere = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
        return true;
    }

    private static void FindOutingSpots()
    {
        UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (outingSpotsScene == scene)
        {
            return;
        }

        outingSpotsScene = scene;
        OutingSpots.Clear();
        Vector3 home = HomePortal.Current != null ? HomePortal.Current.transform.position : Vector3.zero;
        MobSpawnZone[] lairs = FindObjectsByType<MobSpawnZone>();
        void Add(Vector3 near, Vector3 lookAt)
        {
            if ((near - home).sqrMagnitude > 190f * 190f || !NavMesh.SamplePosition(near, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                return;
            }

            foreach (MobSpawnZone lair in lairs)
            {
                if (lair != null && (lair.transform.position - hit.position).sqrMagnitude < 45f * 45f)
                {
                    return;
                }
            }

            OutingSpots.Add((hit.position, lookAt));
        }

        foreach (OfferingStone stone in FindObjectsByType<OfferingStone>())
        {
            Vector3 stoneAt = stone.transform.position;
            Vector3 fromHome = (home - stoneAt).normalized;
            Add(stoneAt + fromHome * 2.2f, stoneAt);
        }

        foreach (WaterSurface water in WaterSurface.Surfaces)
        {
            if (water != null && water.IsStill)
            {
                Vector3 shore = water.NearestPoint(home);
                Add(shore + (home - shore).normalized * 2.5f, shore);
            }
        }
    }

    private bool InDanger(SettlementSettings settings)
    {
        // A breach, or the horn: everyone who doesn't keep guard to the portal.
        if ((WardBreachDirector.Current != null && WardBreachDirector.Current.IsActive) || HavenHorn.IsSounding)
        {
            return true;
        }

        float reach = settings.ResidentDangerRadius * settings.ResidentDangerRadius;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster != null && monster.CurrentState != MonsterAI.State.Dead && monster.IsHuntingPlayerSide
                && (monster.transform.position - transform.position).sqrMagnitude <= reach)
            {
                return true;
            }
        }

        return false;
    }

    private void GetThere()
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            PutThere();
            return;
        }

        if (agent.pathPending)
        {
            return;
        }

        if (!agent.hasPath || agent.remainingDistance <= ArriveDistance)
        {
            Reached();
            return;
        }

        // A long way out to a place in the land (a worked place: PlaceWorkers) or back from it: the Haven's day is too short for a 400 m
        // walk each way (they arrived after dark, or never). Unseen, they cover all but the last of it at once and walk the rest.
        if (agent.remainingDistance > LongWay && Time.time >= nextShortcut && (body == null || !body.isVisible))
        {
            nextShortcut = Time.time + 2f;
            Vector3 toward = place - transform.position;
            toward.y = 0f;
            if (toward.sqrMagnitude > LongWay * LongWay * 0.25f
                && NavMesh.SamplePosition(place - toward.normalized * ShortOf, out NavMeshHit near, 8f, agent.areaMask)
                && NavMesh.SamplePosition(place, out NavMeshHit there, 6f, agent.areaMask))
            {
                agent.Warp(near.position);
                agent.SetDestination(there.position);
                return;
            }
        }

        // Boxed in by something built since, or no way through: they find their own way there rather than stand against a wall all day.
        bool getting = agent.velocity.sqrMagnitude > 0.04f && agent.pathStatus == NavMeshPathStatus.PathComplete;
        if (getting)
        {
            stuckSince = -1f;
            return;
        }

        if (stuckSince < 0f)
        {
            stuckSince = Time.time;
        }
        else if (Time.time - stuckSince >= StuckSeconds)
        {
            // First a fresh way there (something may have been built across the old one); only then put there, and not in plain
            // sight of the Keeper's view, where someone blinking across the Haven shows (Docs/ColonyModeResearch_2026-11-21.md 3.2).
            if (!repathed && agent.isOnNavMesh && NavMesh.SamplePosition(place, out NavMeshHit nearer, 6f, agent.areaMask))
            {
                repathed = true;
                stuckSince = Time.time;
                agent.SetDestination(nearer.position);
                return;
            }

            if (KeeperView.IsOpen && body != null && body.isVisible && Time.time - stuckSince < StuckSeconds * 4f)
            {
                return;
            }

            Warps++;
            LetGoOfCart();
            PutThere();
        }
    }

    private void PutThere()
    {
        if (agent != null && agent.isOnNavMesh && NavMesh.SamplePosition(place, out NavMeshHit hit, 3f, agent.areaMask))
        {
            agent.Warp(hit.position);
        }
        else if (agent == null)
        {
            transform.position = place;
        }

        Reached();
    }

    private void Reached()
    {
        arrived = true;
        if (agent != null && agent.isOnNavMesh && agent.hasPath)
        {
            agent.ResetPath();
        }

        if (trip != Trip.None)
        {
            ArrivedOnTrip();
            return;
        }

        if (activity == ResidentActivity.Sleep && sleepsIn != null)
        {
            GoIn(sleepsIn);
            return;
        }

        nextGestureAt = 0f;
        JobDefinition job = WorkJob;
        if (job != null)
        {
            ShowTool(job.WorkTool, job.WorkToolScale);
        }
    }

    // Comes out when they get to work and goes away when they stop.
    private void ShowTool(ItemDefinition item, float scale)
    {
        if (item == toolItem)
        {
            return;
        }

        if (tool != null)
        {
            Destroy(tool);
        }

        toolItem = item;
        tool = null;
        Transform hand = item != null && animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (hand == null)
        {
            return;
        }

        tool = HeldItemView.CreateModel(item, hand);
        if (tool != null)
        {
            Pose grip = SettlementSettings.Current.ResidentToolGrip;
            tool.transform.SetLocalPositionAndRotation(grip.position + grip.rotation * item.HeldPose.position, grip.rotation * item.HeldPose.rotation);
            tool.transform.localScale *= scale;
        }
    }

    // At a tree or rock (a ring, a mark, an order) anyone swings an axe or a pick, whatever their job (the user, 2026-11-30: "Sending an
    // NPC to cut down a tree, makes the npc just do the hammer animation"): the felling job is the Carpenter's, whose own is the hammer.
    private EmoteDefinition WorkGestureNow(JobDefinition job)
    {
        if (building == null && fellingRing != null && (ringAt.IsSet || isBucking))
        {
            WorkerSettings settings = WorkerSettings.Current;
            EmoteDefinition swing = fellingRing.Kind == RingKind.Quarry ? settings.QuarryGesture : settings.FellingGesture;
            if (swing != null)
            {
                return swing;
            }
        }

        // At their own station with nothing to make: they stand by it, not miming the work all day (the review of 2026-11-30).
        if (building == null && fellingRing == null && trip == Trip.None && BenchIdle())
        {
            return null;
        }

        return job != null ? job.WorkGesture : null;
    }

    // Their workplace is a station and it has nothing under way (looked up once a second).
    private bool BenchIdle()
    {
        if (Time.time >= benchIdleAt)
        {
            benchIdleAt = Time.time + 1f;
            StationQueue queue = npc != null && npc.Record != null && npc.Workplace != null ? WorkerProduction.QueueOf(GameSession.Here, npc.Record) : null;
            benchIdleNow = queue != null && queue.IsIdle;
        }

        return benchIdleNow;
    }

    private bool benchIdleNow;
    private float benchIdleAt;

    // The axe's or pick's sound while at a tree or rock, or null (their job's own then).
    private SoundDefinition RingSound()
    {
        if (building != null || fellingRing == null || (!ringAt.IsSet && !isBucking))
        {
            return null;
        }

        WorkerSettings settings = WorkerSettings.Current;
        return fellingRing.Kind == RingKind.Quarry ? settings.QuarrySound : settings.FellingSound;
    }

    private void MakeWorkSound(JobDefinition job)
    {
        if (Time.time < workSoundAt)
        {
            return;
        }

        bool repeats = job.WorkGesture != null && job.WorkGesture.IsHeld;
        workSoundAt = repeats ? Time.time + Random.Range(job.WorkSoundEvery.x, job.WorkSoundEvery.y) : float.PositiveInfinity;
        AudioManager.Play(job.WorkSound, transform.position + Vector3.up);
    }

    private void GetOnWithIt()
    {
        transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, TalkTurnSpeed * Time.deltaTime);
        // Breakfast in hand at the chest: eaten, then on with the day.
        if (trip == Trip.Eating)
        {
            if (Time.time >= eatingUntil)
            {
                EndTrip();
                Rethink();
            }

            return;
        }

        // Up and about with no breakfast yet today: to a chest for it first (ResidentMeals; the user, 2026-11-30: "no items should teleport").
        if (trip == Trip.None && Time.time >= nextBreakfastLook && activity != ResidentActivity.Sleep && activity != ResidentActivity.Shelter
            && !HavenVisit.IsVisiting && npc != null && npc.Record != null)
        {
            nextBreakfastLook = Time.time + 2f;
            if (ResidentMeals.BreakfastDue(GameSession.Home, npc.Record, HomeLifeSettings.Current) && StartBreakfast())
            {
                return;
            }
        }

        // Still carrying logs or stone from a ring their plan took them off: to a chest with it first (in the morning, if it was bedtime).
        if (load.Count > 0 && fellingRing == null && trip == Trip.None && activity != ResidentActivity.Sleep && activity != ResidentActivity.Shelter
            && StartLoadTrip())
        {
            return;
        }

        if (IsBuilding && !Hammer())
        {
            return;
        }

        if (activity == ResidentActivity.Work && building == null && fellingRing != null)
        {
            if (!FellStep())
            {
                return;
            }
        }
        else if (activity == ResidentActivity.Work && building == null && Time.time >= nextTripLook && MaybeStartTrip())
        {
            return;
        }
        // Hauling in free time; and at work with nothing of their own (an idle bench, no bench), hauling or a dry plot nobody tends
        // rather than standing at it (the user, 2026-11-30: "NPCs stand around doing nothing").
        else if (Time.time >= nextHaulLook && ((activity == ResidentActivity.Fire && !inScene)
                 || (activity == ResidentActivity.Work && building == null && fellingRing == null && FreeForSharedWork()))
                 && (MaybeHaul() || MaybeHelpWater()))
        {
            return;
        }

        JobDefinition job = WorkJob;
        SoundDefinition blow = RingSound();
        if (blow != null)
        {
            // The axe or pick in time with its swing, not the job's own sound (a carpenter's hammering).
            if (Time.time >= workSoundAt || float.IsPositiveInfinity(workSoundAt))
            {
                workSoundAt = Time.time + WorkerSettings.Current.BlowSeconds;
                AudioManager.Play(blow, transform.position + Vector3.up);
            }
        }
        // No work sounds at an idle bench.
        else if (job != null && job.WorkSound != null && !(activity == ResidentActivity.Work && building == null && fellingRing == null && BenchIdle()))
        {
            MakeWorkSound(job);
        }

        if (emotes == null || Time.time < nextGestureAt)
        {
            return;
        }

        SettlementSettings settings = SettlementSettings.Current;
        EmoteDefinition gesture = activity switch
        {
            ResidentActivity.Work => WorkGestureNow(job),
            ResidentActivity.Meal => settings.ResidentMealGesture,
            ResidentActivity.Sleep => settings.ResidentSleepGesture,
            ResidentActivity.Fire => Pick(settings.ResidentFireGestures),
            ResidentActivity.Outing => Pick(settings.ResidentFireGestures),
            _ => null,
        };

        if (gesture == null)
        {
            // Standing by an idle bench: looked at again soon, so the work's gesture comes back with the work.
            nextGestureAt = activity == ResidentActivity.Work && BenchIdle() ? Time.time + 2f : float.PositiveInfinity;
            return;
        }

        // A pose lasts until something changes; a gesture comes round again.
        if (gesture.IsHeld)
        {
            if (emotes.Current != gesture)
            {
                emotes.Play(gesture);
                if (job != null && float.IsPositiveInfinity(workSoundAt))
                {
                    workSoundAt = Time.time + Random.Range(0.3f, job.WorkSoundEvery.y);
                }
            }

            nextGestureAt = activity == ResidentActivity.Fire ? Time.time + (inScene ? Random.Range(3f, 7f) : Random.Range(18f, 40f)) : Time.time + 5f;
        }
        else if (!emotes.IsPlaying)
        {
            // Work keeps a rhythm, with a breath now and then; at the fire a gesture is only now and then.
            emotes.Play(gesture);
            if (job != null)
            {
                workSoundAt = Time.time + job.WorkSoundDelay;
            }

            nextGestureAt = activity != ResidentActivity.Work ? Time.time + (inScene ? Random.Range(3f, 7f) : Random.Range(18f, 40f))
                : Random.value < 0.2f ? Time.time + Random.Range(2f, 4f) : Time.time + Random.Range(0.1f, 0.5f);
        }
    }

    // ----- Fetching for their work (WorkerProduction; the user, 2026-11-21: "They have to get resources from storage") -----

    /// <summary>The living body of <paramref name="who"/> in this scene, or null.</summary>
    public static ResidentLife Of(ResidentDefinition who)
    {
        if (who == null)
        {
            return null;
        }

        if (ByWho.TryGetValue(who, out ResidentLife known) && known != null && known.npc != null && known.npc.Resident == who)
        {
            return known;
        }

        foreach (ResidentLife life in Living)
        {
            if (life != null && life.npc != null && life.npc.Resident == who)
            {
                ByWho[who] = life;
                return life;
            }
        }

        return null;
    }

    /// <summary>True while on a trip to a chest and back for their work.</summary>
    public bool IsHauling => trip != Trip.None;

    /// <summary>True while a Farmer goes for water or brings it back (Fields).</summary>
    public bool IsFetchingWater => trip == Trip.ToWater || (trip == Trip.ToStation && carryingWater);

    /// <summary>True while taking finished work to the chests (the first half of a trip that has it).</summary>
    public bool IsTakingWorkBack => trip == Trip.ToChest && carryingBack;

    /// <summary>
    /// Whether they fetch their work's materials on foot here (WorkerProduction.Hauling.OnFoot): in the game that keeps the Haven, on the
    /// NavMesh, with a workplace and a chest standing within WorkerSettings › Chest Reach of it. Otherwise it goes straight from the stash.
    /// </summary>
    public bool FetchesOnFoot
    {
        get
        {
            // Not whether they are on the NavMesh now: asleep indoors (agent off) they still fetch in the morning, and the work they
            // were fetched for mustn't switch to the stash meanwhile (that let crafts start short).
            if (!started || HavenVisit.IsVisiting || agent == null || npc == null || npc.Workplace == null)
            {
                return false;
            }

            return ChestFor(npc.Workplace.transform.position) != null;
        }
    }

    // The chest a worker carries to and from: the nearest within Chest Reach, else the nearest anywhere (the user, 2026-11-30: "no items
    // should teleport"; past Chest Reach their work went straight into the stores). Null only with no chest at all.
    private static StashChest ChestFor(Vector3 near)
    {
        StashChest chest = StashChest.Nearest(near, WorkerSettings.Current.ChestReach);
        return chest != null ? chest : StashChest.Nearest(near, 10000f);
    }

    /// <summary>True while at work at <paramref name="workplace"/>: there, not fetching, building or elsewhere (CraftingStation.WorkerIsHere).</summary>
    public bool WorksAt(BuildingObject workplace) =>
        workplace != null && activity == ResidentActivity.Work && building == null && fellingRing == null && trip == Trip.None && arrived
        && npc.Workplace == workplace;

    /// <summary>True while felling a ring (walking to a tree, chopping, or taking its logs to the chests).</summary>
    public bool IsFelling => fellingRing != null && activity == ResidentActivity.Work && building == null;

    /// <summary>True while working a quarry ring (walking to a rock, breaking it, or taking its stone to the chests).</summary>
    public bool IsQuarrying => IsFelling && fellingRing.Kind == RingKind.Quarry;

    /// <summary>True in their free time at the fire, out and about, not on guard, indoors or talking with the player: a small scene may
    /// take them (SmallScenes).</summary>
    public bool IsFreeForAScene => started && activity == ResidentActivity.Fire && insideOf == null && !Gathered
        && (defender == null || !defender.IsOnGuard) && (talkable == null || !talkable.IsTalking);

    /// <summary>True while in a small scene with a friend (SmallScenes).</summary>
    public bool IsInScene => inScene && activity == ResidentActivity.Fire;

    /// <summary>Thinks again at once what to do (a small scene starting or ending).</summary>
    public void Rethink() => Decide(false, true);

    // What they can carry now: their hands, a cart they took, a horse at their station.
    private CarryLimits Limits(StationQueue queue)
    {
        WorkerSettings settings = WorkerSettings.Current;
        float cartCapacity = cart != null && cart.TryGetComponent(out Transport carried) && carried.Definition != null ? carried.Definition.Capacity : 0f;
        return WorkerCarry.WithHelp(WorkerCarry.ByHand(npc.Record, settings), cartCapacity, queue != null && queue.HorseHelps, settings);
    }

    // At their station with nothing else to do: a trip when finished work waits to go back (the station full or done), or the next order
    // is short of what was fetched. True when they set off.
    private bool MaybeStartTrip()
    {
        nextTripLook = Time.time + TripLookSeconds;
        ResidentRecord record = npc.Record;
        if (HavenVisit.IsVisiting || record == null || record.WorkPaused || npc.Workplace == null)
        {
            return false;
        }

        // A Farmer's plots first: water fetched for every plot round theirs once one runs low (no chest needed).
        if (MaybeFetchWater(record))
        {
            return true;
        }

        if (!FetchesOnFoot)
        {
            return false;
        }

        StationQueue queue = WorkerProduction.QueueOf(GameSession.Here, record);
        StashChest chest = queue != null ? ChestFor(npc.Workplace.transform.position) : null;
        if (chest == null)
        {
            return false;
        }

        bool back = WorkerProduction.HasWorkToTakeBack(queue) && CanTakeBack(queue)
                    && WorkerProduction.WorthATrip(queue.HavensOutput, FullLoad(queue), queue.IsIdle, queue.Blocked);
        // Restocking ahead (StationQueue.RestockAhead): they set off while the bench still works, so it never stands empty for the trip.
        bool fetch = (queue.IsIdle || queue.RestockAhead > 0) && WorkerProduction.PlanFetch(record.Job, queue, GameSession.Stash, Limits(queue)).Count > 0;
        if (!back && !fetch)
        {
            return false;
        }

        queue.TripMetres = Vector3.Distance(npc.Workplace.transform.position, chest.transform.position);
        tripChest = chest;
        carryingBack = back;
        carrying.Clear();
        // A free cart near the workplace goes along (WorkerSettings › Cart Reach): fetched first, its shafts taken beside it.
        cartWanted = cart == null ? Haulable.NearestFree(npc.Workplace.transform.position, WorkerSettings.Current.CartReach) : null;
        if (cartWanted != null)
        {
            trip = Trip.ToCart;
            GoTo(SpotBeside(cartWanted.transform, out facing));
            return true;
        }

        trip = Trip.ToChest;
        ShowTool(back && queue.Output is ItemDefinition made ? made : null, CarriedScale);
        GoTo(SpotBeside(chest.transform, out facing));
        return true;
    }


    private void LetGoOfCart()
    {
        Haulable held = cart;
        cart = null;
        if (held != null && held.IsHeldBy(gameObject))
        {
            held.LetGo();
        }
    }

    // At the chest: finished work goes into it, and what the next orders want is picked out (it leaves the stash only on arriving at the
    // station, so nothing is lost to a save or a change of plan on the way). At the station: what was picked out is put by it.
    private void ArrivedOnTrip()
    {
        if (trip == Trip.ToSaplingChest || trip == Trip.ToPlant)
        {
            ArrivedOnPlanting();
            return;
        }

        if (trip == Trip.ToBreakfast)
        {
            // At the chest: their breakfast taken out now, eaten there with it in hand (the meal gesture), then on with the day.
            ItemDefinition food = npc != null && npc.Record != null && ResidentMeals.BreakfastDue(GameSession.Home, npc.Record, HomeLifeSettings.Current)
                ? EatBreakfast() : null;
            if (food == null)
            {
                EndTrip();
                Rethink();
                return;
            }

            trip = Trip.Eating;
            eatingUntil = Time.time + EatingSeconds;
            ShowTool(food, CarriedScale);
            if (emotes != null && SettlementSettings.Current.ResidentMealGesture != null)
            {
                emotes.Play(SettlementSettings.Current.ResidentMealGesture);
            }

            return;
        }

        if (trip == Trip.LoadToChest)
        {
            // At the chest with what they carried from the ring (or a worked place's yield): in it goes now (PutLoadAway), then on with their
            // plan. A yield brought home is told (only the yield: a ring's load under it is the ring's), as a ring cleared is.
            string from = broughtFrom;
            string brought = from != null ? Listed(broughtLoad) : null;
            bool yieldIn = PutLoadAway();
            if (yieldIn && !string.IsNullOrEmpty(brought) && npc.Resident != null)
            {
                string told = $"{npc.Resident.DisplayName} brought {brought} home from {from}: it is in the chests.";
                GameMessages.Post(told, MessageKind.Gain);
                // Also in the home log: whoever was out when it came can still read why the place stands empty.
                HavenLog.Note(told, Homecoming.LogIcon, ownHaven: true);
            }

            if (npc.Record != null && carriedWeight > 0f)
            {
                npc.Record.HaulDone += carriedWeight;
            }

            carriedWeight = 0f;
            EndTrip();
            Rethink();
            return;
        }

        if (trip == Trip.ToOutput || trip == Trip.OutputToChest)
        {
            ArrivedOnHaul();
            return;
        }

        ResidentRecord record = npc.Record;
        StationQueue queue = record != null ? WorkerProduction.QueueOf(GameSession.Here, record) : null;
        // Water carried for a plot needs no bench of their own (a helper with no workplace: the review of 2026-11-30 found them stuck
        // at the water's edge, the trip ended there).
        bool water = trip == Trip.ToWater || (trip == Trip.ToStation && carryingWater);
        if ((queue == null && !water) || HavenVisit.IsVisiting)
        {
            EndTrip();
            return;
        }

        if (trip == Trip.ToCart)
        {
            // Its shafts taken beside it, if nobody took it meanwhile: its capacity is theirs for the trip (WorkerSettings › Cart Slots).
            if (cartWanted != null && !cartWanted.InUse)
            {
                cart = cartWanted;
                cart.Take(this);
            }

            cartWanted = null;
            trip = Trip.ToChest;
            GoTo(tripChest != null ? SpotBeside(tripChest.transform, out facing) : workPlace);
            return;
        }

        if (trip == Trip.ToWater)
        {
            // Water drawn: to the plot it is for.
            carryingWater = true;
            trip = Trip.ToStation;
            ShowTool(FarmSettings.Current.WaterCarried, CarriedScale);
            if (waterPlot != null)
            {
                GoTo(SpotBeside(waterPlot.transform, out facing));
            }
            else
            {
                GoTo(workPlace);
                facing = workFacingThere;
            }

            return;
        }

        if (trip == Trip.ToStation && carryingWater)
        {
            // Poured on that one plot (Fields.Fill), seen to be poured.
            carryingWater = false;
            StationQueue plot = waterPlot != null ? GameSession.Here.Workshops.Find(waterPlot.Id) : null;
            if (plot != null)
            {
                Fields.Fill(plot, FarmSettings.Current);
            }
            else
            {
                WaterPlots(npc.Workplace != null ? npc.Workplace.transform.position : workPlace, FarmSettings.Current);
            }

            // A Farmer's own tending; a helper only pours (another trade's gesture would be the wrong work).
            if (emotes != null && npc.WorkGesture != null && npc.Record != null && Fields.Farms(npc.Record))
            {
                emotes.Play(npc.WorkGesture);
            }

            waterPlot = null;
            ShowTool(null, 1f);
            EndTrip();
            // Out of their work (an errand from the fire, a meal): back to what the hour asks, not left standing at the plot.
            if (activity != ResidentActivity.Work)
            {
                Rethink();
            }

            return;
        }

        if (trip == Trip.ToChest)
        {
            CarryLimits limits = Limits(queue);
            if (carryingBack)
            {
                WorkerProduction.TakeBack(record, queue, GameSession.Stash, limits);
            }

            carrying.Clear();
            carrying.AddRange(WorkerProduction.PlanFetch(record.Job, queue, GameSession.Stash, limits));
            carryingBack = false;
            trip = Trip.ToStation;
            ShowTool(cart == null && carrying.Count > 0 ? carrying[0].Item : null, CarriedScale);
            GoTo(workPlace);
            facing = workFacingThere;
            return;
        }

        float moved = WorkerProduction.Deliver(record, queue, GameSession.Stash, carrying);
        // A trip that brought nothing (the player took it meanwhile): a while before the next.
        if (moved <= 0f)
        {
            nextTripLook = Time.time + 20f;
        }

        EndTrip();
    }

    // Free time at home: a station nobody works whose finished work waits, near enough, with a chest beside it that has room, is emptied
    // into the chests (the user, 2026-11-23). True when they set off.
    private bool MaybeHaul()
    {
        nextHaulLook = Time.time + HaulLookSeconds * Random.Range(0.8f, 1.3f);
        if (!started || agent == null || HavenVisit.IsVisiting || npc == null || npc.Record == null || Gathered
            || (talkable != null && talkable.IsTalking))
        {
            return false;
        }

        CraftingStation best = null;
        StationQueue bestQueue = null;
        float bestDistance = HaulReach * HaulReach;
        foreach (CraftingStation station in CraftingStation.Active)
        {
            StationQueue queue = station != null ? GameSession.Here.Workshops.Find(station.Id) : null;
            float distance = station != null ? (station.transform.position - transform.position).sqrMagnitude : float.MaxValue;
            // As a worker's own trip asks (CanTakeBack), by hand: they must be able to lift some of it, or they'd walk there and back
            // every look with nothing.
            if (queue == null || distance > bestDistance || Staffed(queue) || HauledByAnother(queue)
                || StashChest.Nearest(station.transform.position, WorkerSettings.Current.ChestReach) == null)
            {
                continue;
            }

            // Finished work they can lift and the chests have room for, or supplies left there with nobody to work them.
            bool output = WorkerProduction.HasWorkToTakeBack(queue) && queue.Output is ItemDefinition item && GameSession.Stash.Items.SpaceFor(item) > 0
                          && WorkerCarry.CanTake(item, queue.HavensOutput, WorkerCarry.ByHand(npc.Record, WorkerSettings.Current)) > 0;
            if (!output && !WorkerProduction.HasSuppliesToTakeBack(queue))
            {
                continue;
            }

            best = station;
            bestQueue = queue;
            bestDistance = distance;
        }

        if (best == null)
        {
            return false;
        }

        hauling = bestQueue;
        haulingFrom = best;
        trip = Trip.ToOutput;
        GoTo(SpotBeside(best.transform, out facing));
        return true;
    }

    // Someone works this station: its finished work is theirs to take back (MaybeStartTrip). Asked as their own trips ask it
    // (WorkerProduction.QueueOf), so a worker whose station is found by their job's kind (no Work Queue of their own) counts too.
    private static bool Staffed(StationQueue queue)
    {
        foreach (ResidentLife life in Living)
        {
            if (life != null && life.npc != null && life.npc.Record != null && WorkerProduction.QueueOf(GameSession.Here, life.npc.Record) == queue)
            {
                return true;
            }
        }

        return false;
    }

    private bool HauledByAnother(StationQueue queue)
    {
        foreach (ResidentLife life in Living)
        {
            if (life != null && life != this && life.hauling == queue)
            {
                return true;
            }
        }

        return false;
    }

    // At the station: the work is picked up (it leaves the station only at the chest, so nothing is lost to a change of plan); at the chest:
    // into the stash, as much as they carry.
    private void ArrivedOnHaul()
    {
        if (hauling == null || haulingFrom == null || HavenVisit.IsVisiting)
        {
            EndHaul();
            return;
        }

        bool supplies = WorkerProduction.HasSuppliesToTakeBack(hauling);
        if (trip == Trip.ToOutput)
        {
            StashChest chest = WorkerProduction.HasWorkToTakeBack(hauling) || supplies
                ? StashChest.Nearest(haulingFrom.transform.position, WorkerSettings.Current.ChestReach) : null;
            if (chest == null)
            {
                EndHaul();
                return;
            }

            tripChest = chest;
            trip = Trip.OutputToChest;
            ItemDefinition shown = hauling.Output as ItemDefinition;
            if (shown == null && supplies)
            {
                foreach (var supply in hauling.Supplies)
                {
                    shown = supply.Key;
                    break;
                }
            }

            ShowTool(shown, CarriedScale);
            GoTo(SpotBeside(chest.transform, out facing));
            return;
        }

        WorkerProduction.TakeBack(npc.Record, hauling, GameSession.Stash, WorkerCarry.ByHand(npc.Record, WorkerSettings.Current));
        // Supplies nobody works with now go in with it (they left the station only now, at the chest).
        if (supplies)
        {
            WorkerProduction.GiveBack(hauling, GameSession.Stash);
        }

        EndHaul();
    }

    private void EndHaul()
    {
        hauling = null;
        haulingFrom = null;
        EndTrip();
        Rethink();
    }

    // A Farmer with a growing plot running low round theirs walks to the nearest water (FarmSettings › Water Reach) and back with it.
    private bool MaybeFetchWater(ResidentRecord record)
    {
        FarmSettings farm = FarmSettings.Current;
        if (!Fields.Farms(record) || agent == null || Time.time < nextWaterLook || !PlotsWantWater(npc.Workplace.transform.position, farm))
        {
            return false;
        }

        if (!WaterSource.Nearest(npc.Workplace.transform.position, out Vector3 water)
            || (water - npc.Workplace.transform.position).sqrMagnitude > farm.WaterReach * farm.WaterReach)
        {
            nextWaterLook = Time.time + 20f;
            return false;
        }

        // One plot a load, as the player's bucket waters one (the review of 2026-11-30): the driest round theirs.
        waterPlot = DriestPlot(npc.Workplace.transform.position, farm);
        trip = Trip.ToWater;
        carryingWater = false;
        GoTo(water);
        return true;
    }

    // Whether a plot with a crop round <paramref name="near"/> (Tend Reach) is running low.
    private static bool PlotsWantWater(Vector3 near, FarmSettings farm)
    {
        foreach (CraftingStation plot in CraftingStation.Active)
        {
            if (plot != null && plot.Type == CraftingStationType.Farm && (plot.transform.position - near).sqrMagnitude <= farm.TendReach * farm.TendReach
                && Fields.WantsWater(GameSession.Here.Workshops.Find(plot.Id), farm))
            {
                return true;
            }
        }

        return false;
    }

    // The plot a load of water goes to: the one round theirs with the least water that wants some.
    private CraftingStation waterPlot;
    // Their working hours now (Decide), whatever they are doing: shared work is offered only in them.
    private bool inWorkHours;

    private static CraftingStation DriestPlot(Vector3 near, FarmSettings farm)
    {
        CraftingStation driest = null;
        float least = float.MaxValue;
        foreach (CraftingStation plot in CraftingStation.Active)
        {
            StationQueue queue = plot != null && plot.Type == CraftingStationType.Farm
                && (plot.transform.position - near).sqrMagnitude <= farm.TendReach * farm.TendReach ? GameSession.Here.Workshops.Find(plot.Id) : null;
            if (queue != null && Fields.WantsWater(queue, farm) && queue.Water < least)
            {
                least = queue.Water;
                driest = plot;
            }
        }

        return driest;
    }

    // Back with the water: every plot with a crop round their own is watered (Fields.Fill). Kept for a load with no plot of its own.
    private static int WaterPlots(Vector3 near, FarmSettings farm)
    {
        int watered = 0;
        foreach (CraftingStation plot in CraftingStation.Active)
        {
            StationQueue queue = plot != null && plot.Type == CraftingStationType.Farm
                && (plot.transform.position - near).sqrMagnitude <= farm.TendReach * farm.TendReach ? GameSession.Here.Workshops.Find(plot.Id) : null;
            if (queue != null && !queue.IsIdle && queue.Water < farm.WateredSeconds)
            {
                Fields.Fill(queue, farm);
                watered++;
            }
        }

        return watered;
    }

    // What one trip carries of the station's finished work: a full load of it.
    private int FullLoad(StationQueue queue) => queue.Output is ItemDefinition item ? WorkerCarry.CanTake(item, 9999, Limits(queue)) : 0;

    // Whether any of the finished work can go back: they can lift one, and the chests have room (else they'd pace there and back).
    private bool CanTakeBack(StationQueue queue)
    {
        if (!(queue.Output is ItemDefinition item))
        {
            return false;
        }

        if (WorkerCarry.CanTake(item, queue.HavensOutput, Limits(queue)) <= 0)
        {
            return false;
        }

        if (GameSession.Stash.Items.SpaceFor(item) <= 0)
        {
            // It waits where it was made: said, not left to be found (ChestsFull).
            BuildingObject bench = npc.Workplace;
            ChestsFull.Tell(item, bench != null && bench.Definition != null ? bench.Definition.DisplayName : null);
            return false;
        }

        return true;
    }

    // The trip's state cleared, the cart let go, nothing else (the scene going).
    private void ClearTrip() => ResetTrip();

    // Every piece of a trip's state, in one place: a trip ended by a new plan or the scene going once kept its haul claim (the
    // station stayed "being hauled" until their next trip, a whole day for someone without a job).
    private void ResetTrip()
    {
        trip = Trip.None;
        tripChest = null;
        cartWanted = null;
        carrying.Clear();
        carryingBack = false;
        carryingWater = false;
        waterPlot = null;
        hauling = null;
        haulingFrom = null;
        LetGoOfCart();
    }

    // Done, or the day moved on (a meal, the night, danger): nothing carried is lost, as nothing left its place before arriving.
    private void EndTrip()
    {
        // A planting spot not planted waits for someone else (the sapling never left the stores).
        if (planting != null)
        {
            if (planting.Taker == (object)this)
            {
                PlantingOrders.Release(planting);
            }

            planting = null;
        }

        bool was = trip != Trip.None;
        ResetTrip();
        if (was)
        {
            ShowTool(null, 1f);
            if (activity == ResidentActivity.Work && building == null)
            {
                GoTo(workPlace);
                facing = workFacingThere;
            }
        }
    }

    private void GoTo(Vector3 point)
    {
        place = point;
        arrived = false;
        stuckSince = -1f;
        repathed = false;
        if (agent != null && agent.isOnNavMesh && NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, agent.areaMask))
        {
            agent.SetDestination(hit.position);
        }
        else
        {
            PutThere();
        }
    }

    // Beside something on the side nearest them (out of its collider), and the way to face it.
    private Vector3 SpotBeside(Transform thing, out Quaternion facingIt)
    {
        Vector3 centre = thing.position;
        Collider box = thing.GetComponentInChildren<Collider>();
        Vector3 edge = box != null && box.enabled && !box.isTrigger ? box.ClosestPoint(transform.position) : centre;
        Vector3 outward = edge - centre;
        outward.y = 0f;
        if (outward.sqrMagnitude < 0.01f)
        {
            outward = transform.position - centre;
            outward.y = 0f;
        }

        outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.forward;
        facingIt = Quaternion.LookRotation(-outward);
        return edge + outward * BuildSpotGap;
    }

    // ----- Pulling a cart (Haulable): a resident takes the shafts as the player does -----

    Vector3 IHauler.Velocity => agent != null ? agent.velocity : Vector3.zero;

    float IHauler.PullScale => 1f;

    float IHauler.ExtraReach => 0.2f;

    IEnumerable<Collider> IHauler.HaulerColliders => ownColliders ??= GetComponentsInChildren<Collider>(true);

    void IHauler.Began(Transport transport)
    {
    }

    void IHauler.Ended()
    {
        cart = null;
    }

    // ----- Working a ring (RingWork; Docs/ColonyModeResearch_2026-11-21.md §4.7) -----

    // The ring to work now, for a woodcutter (felling rings) or a mason (quarry rings): the one under way while its logs or stone are in
    // their hands; else, while their own bench has nothing to work on, the first ring of their kind with a tree or rock nobody else is at.
    // Never in a friend's Haven (theirs work it).
    private RingOrder RingToWork()
    {
        // An order to take a marked tree or rock (the Keeper's view): theirs whatever their trade, before their bench, until it is taken;
        // then the next order waiting.
        while (ordered != null)
        {
            if (!HavenVisit.IsVisiting && Contains(GameSession.Here.Rings, ordered)
                && ((fellingRing == ordered && (logsToChest || ringAt.IsSet)) || RingWork.NextTarget(ordered, out _)))
            {
                return ordered;
            }

            NextOrder();
        }

        // A scaffold is the order now: ScaffoldToBuild takes them to it at the next think.
        if (orderedBuild != null && NeedsHands(orderedBuild))
        {
            return null;
        }

        if (HavenVisit.IsVisiting)
        {
            return null;
        }

        // Not a woodcutter's or a mason's trade: a hand with it only when free and the trade can't keep up (HelpAtRings).
        if (!RingWork.KindFor(npc.Record, WorkerSettings.Current, out RingKind kind))
        {
            return HelpAtRings();
        }

        IReadOnlyList<RingOrder> rings = GameSession.Here.Rings;
        if (fellingRing != null && logsToChest && Contains(rings, fellingRing))
        {
            return fellingRing;
        }

        // A tree or rock the Keeper marked comes before their bench and their rings (picked by hand: the user, 2026-11-30). One under
        // way in a ring is finished first; GoToNextTree then turns them to the mark.
        bool midTree = fellingRing != null && ringAt.IsSet && Contains(rings, fellingRing);
        if (midTree && fellingRing.IsMark)
        {
            return fellingRing;
        }

        // A mark they already set off for stays theirs on the way (no turning to another every think).
        if (!midTree && fellingRing != null && fellingRing.IsMark && fellingRing.Kind == kind && Contains(rings, fellingRing))
        {
            return fellingRing;
        }

        RingOrder mark = midTree ? null : MarkWaiting(rings, kind, this);
        if (mark != null)
        {
            return mark;
        }

        // The keeper's priorities (WorkRules): their bench first unless a ring stands higher than it; among rings the highest, oldest
        // first. The highest a ring of theirs stands is read before any tree is looked for (that scan is the costly part, every think),
        // and the ring under way counts at its own (a High ring's last tree isn't dropped for the bench because a Normal ring is drawn).
        bool anyRing = midTree;
        WorkPriority top = midTree ? fellingRing.Priority : WorkPriority.Low;
        foreach (RingOrder ring in rings)
        {
            if (ring.Kind == kind && !ring.IsMark)
            {
                anyRing = true;
                top = ring.Priority > top ? ring.Priority : top;
            }
        }

        // Nothing of their own trade drawn: a hand with the other one (a woodcutter beside a mason's marks) when free (HelpAtRings).
        if (!anyRing)
        {
            return HelpAtRings();
        }

        if (WorkRules.BenchBeforeRing(BenchPriority(), top) && BenchHasWork())
        {
            return null;
        }

        RingOrder best = BestRing(rings, kind);
        return midTree && (best == null || fellingRing.Priority >= best.Priority) ? fellingRing : best;
    }

    // ----- Shared work (the user, 2026-11-30: "as long as an NPC has a job covered, other NPCs should not do that job. But there are a
    // lot of jobs that all can do ... so tasks aren't left undone and NPCs stand around doing nothing"; Banished's professions then
    // laborers, Dwarf Fortress's specialised work, Docs/WorkPriorities_2026-11-30.md) -----

    /// <summary>Free for shared work: their own trade has nothing for them now (no bench work, or no bench), and the keeper hasn't
    /// paused them. A trade's holder always comes back to it once it has work (GoToNextTree, BenchHasWork).</summary>
    public bool FreeForSharedWork()
    {
        ResidentRecord record = npc != null ? npc.Record : null;
        return started && record != null && !record.WorkPaused && !HavenVisit.IsVisiting && !BenchHasWork();
    }

    // ----- Errands from the Keeper's view (the feature research of 2026-11-30: a card's Water now, Bring it in): someone walks to do
    // it as they would of their own accord, nothing teleported -----

    /// <summary>The one to send on an errand near <paramref name="at"/>: the nearest free for shared work and between tasks; else the
    /// nearest awake and at home who isn't mid-task. Null when everyone is busy, asleep or away.</summary>
    public static ResidentLife ForAnErrand(Vector3 at)
    {
        ResidentLife best = null;
        float bestScore = float.MaxValue;
        foreach (ResidentLife life in Living)
        {
            // Not one mid-task: at a tree, cutting up a log or carrying its logs (they would be put away where they stood: the review of
            // 2026-12-01), carrying anything, on guard, in a talk.
            if (life == null || !life.isActiveAndEnabled || !life.started || life.agent == null || life.trip != Trip.None
                || life.activity == ResidentActivity.Sleep || life.activity == ResidentActivity.Shelter || life.building != null
                || life.fellingRing != null || life.isBucking || life.logsToChest || life.load.Count > 0 || life.Guard != null
                || (life.talkable != null && life.talkable.IsTalking) || HavenVisit.IsVisiting)
            {
                continue;
            }

            // The free first: a busy one only counts as if three times as far.
            float score = (life.transform.position - at).sqrMagnitude * (life.FreeForSharedWork() ? 1f : 9f);
            if (score < bestScore)
            {
                bestScore = score;
                best = life;
            }
        }

        return best;
    }

    /// <summary>Sends them for water for <paramref name="plot"/> now (its nearest water within reach). False when there is none.</summary>
    public bool WaterNow(CraftingStation plot)
    {
        FarmSettings farm = FarmSettings.Current;
        if (plot == null || agent == null || !WaterSource.Nearest(plot.transform.position, out Vector3 water)
            || (water - plot.transform.position).sqrMagnitude > farm.WaterReach * farm.WaterReach)
        {
            return false;
        }

        waterPlot = plot;
        trip = Trip.ToWater;
        carryingWater = false;
        GoTo(water);
        return true;
    }

    /// <summary>Sends them to carry <paramref name="station"/>'s finished work (or supplies nobody works with) to the chests now.</summary>
    public bool BringIn(CraftingStation station)
    {
        StationQueue queue = station != null ? GameSession.Here.Workshops.Find(station.Id) : null;
        if (queue == null || agent == null || HauledByAnother(queue) || StashChest.Nearest(station.transform.position, WorkerSettings.Current.ChestReach) == null)
        {
            return false;
        }

        // As MaybeHaul asks: finished work they can lift and the chests have room for, or supplies left with nobody to work them (no
        // walk there and back empty-handed: the review of 2026-12-01).
        bool output = WorkerProduction.HasWorkToTakeBack(queue) && queue.Output is ItemDefinition item && GameSession.Stash.Items.SpaceFor(item) > 0
                      && WorkerCarry.CanTake(item, queue.HavensOutput, WorkerCarry.ByHand(npc.Record, WorkerSettings.Current)) > 0;
        if (!output && !WorkerProduction.HasSuppliesToTakeBack(queue))
        {
            return false;
        }

        hauling = queue;
        haulingFrom = station;
        trip = Trip.ToOutput;
        GoTo(SpotBeside(station.transform, out facing));
        return true;
    }

    /// <summary>
    /// Sends them to plant <paramref name="order"/>'s sapling (the Keeper's planting, PlantingOrders): to the nearest chest for it, then to
    /// the spot with it in hand, where it leaves the stores as it goes in (nothing teleported: the user, 2026-11-30). False when no chest is
    /// near or the stores have none.
    /// </summary>
    public bool PlantSapling(PlantingOrders.Order order)
    {
        if (order == null || agent == null || order.Sapling == null || GameSession.Stash.Items.Count(order.Sapling) <= 0)
        {
            return false;
        }

        StashChest chest = StashChest.Nearest(transform.position, SaplingChestReach);
        if (chest == null)
        {
            return false;
        }

        planting = order;
        order.Taker = this;
        order.TakenAt = Time.time;
        tripChest = chest;
        trip = Trip.ToSaplingChest;
        GoTo(SpotBeside(chest.transform, out facing));
        return true;
    }

    // At the chest: a sapling picked out (in hand, still the stores' until planted), on to the spot. At the spot: kneel, set it in.
    private void ArrivedOnPlanting()
    {
        PlantingOrders.Order order = planting;
        // Taken away on the way (Don't plant here, Clear Area): not planted after all.
        if (order == null || HavenVisit.IsVisiting || !PlantedTrees.Anywhere || !PlantingOrders.IsLaid(order))
        {
            EndTrip();
            Rethink();
            return;
        }

        if (trip == Trip.ToSaplingChest)
        {
            if (GameSession.Stash.Items.Count(order.Sapling) <= 0)
            {
                EndTrip();
                Rethink();
                return;
            }

            trip = Trip.ToPlant;
            ShowTool(order.Sapling, CarriedScale);
            GoTo(order.Spot);
            return;
        }

        // At the spot: it leaves the stores as it goes into the ground; where the ground won't take it now, the spot is given up. The
        // stores emptied on the way (another planter took the last): the spot waits for more (EndTrip lets it go).
        if (GameSession.Stash.Items.Count(order.Sapling) <= 0)
        {
            EndTrip();
            Rethink();
            return;
        }

        bool planted = false;
        if (PlantedTrees.CanPlantAt(order.Spot, order.Sapling.Sapling, out _) && GameSession.Stash.Items.Remove(order.Sapling, 1) >= 1)
        {
            planted = PlantedTrees.TryPlantAt(order.Spot, order.Sapling.Sapling, out _);
            if (!planted)
            {
                GameSession.Stash.Items.Add(order.Sapling, 1);
            }
        }

        if (planted && emotes != null && WorkerSettings.Current.PlantGesture != null)
        {
            emotes.Play(WorkerSettings.Current.PlantGesture);
        }

        PlantingOrders.Done(order);
        planting = null;
        EndTrip();
        if (activity != ResidentActivity.Work)
        {
            Rethink();
        }
    }

    // A woodcutter's or mason's work for someone of another trade with nothing of their own: a marked tree or rock while more wait than
    // the trade's free hands (a covered job stays its holders'), or a ring nobody of the trade is free to work.
    private RingOrder HelpAtRings()
    {
        IReadOnlyList<RingOrder> rings = GameSession.Here.Rings;
        if (rings.Count == 0)
        {
            return null;
        }

        // A tree or rock under way, or its logs or stone on the way to the chests, is finished first.
        bool onIt = fellingRing != null && Contains(rings, fellingRing);
        if (onIt && (logsToChest || ringAt.IsSet))
        {
            return fellingRing;
        }

        // A ring put at Now draws every hand, even from their own trade's bench (WorkPriority.Now; the review of 2026-12-01).
        if (onIt && !fellingRing.IsMark && fellingRing.Priority == WorkPriority.Now)
        {
            return fellingRing;
        }

        if (!FreeForSharedWork())
        {
            return NowRing(rings);
        }

        // A mark they set off for stays theirs on the way: counted afresh it would look taken (by them), and they'd turn back every think
        // (the review of 2026-11-30).
        if (onIt && fellingRing.IsMark)
        {
            return fellingRing;
        }

        RingOrder now = NowRing(rings);
        if (now != null)
        {
            return now;
        }

        for (int k = 0; k < 2; k++)
        {
            RingKind kind = k == 0 ? RingKind.Fell : RingKind.Quarry;
            if (!AnyOfKind(rings, kind))
            {
                continue;
            }

            CountFreeHolders(kind, out int freeForMarks, out int freeForRings);
            int waiting = 0;
            RingOrder first = null;
            foreach (RingOrder ring in rings)
            {
                if (ring.IsMark && ring.Kind == kind && !IsSomeonesOrder(ring) && !BeingWorked(ring, this) && RingWork.NextTarget(ring, out _))
                {
                    waiting++;
                    first = first ?? ring;
                    // Enough known: more wait than the trade's free hands.
                    if (WorkRules.HelperTakesMark(waiting, freeForMarks))
                    {
                        return first;
                    }
                }
            }

            // A ring only while nobody of the trade is free; handed back once one is (GoToNextTree, HandsRingBack).
            if (WorkRules.HelperWorksRing(freeForRings))
            {
                if (onIt && fellingRing.Kind == kind)
                {
                    return fellingRing;
                }

                RingOrder best = BestRing(rings, kind);
                if (best != null)
                {
                    return best;
                }
            }
        }

        return null;
    }

    // The first ring (not a mark) put at Now with a tree or rock left to take, or null.
    private static RingOrder NowRing(IReadOnlyList<RingOrder> rings)
    {
        foreach (RingOrder ring in rings)
        {
            if (!ring.IsMark && ring.Priority == WorkPriority.Now && RingWork.NextTarget(ring, out _))
            {
                return ring;
            }
        }

        return null;
    }

    private static bool AnyOfKind(IReadOnlyList<RingOrder> rings, RingKind kind)
    {
        foreach (RingOrder ring in rings)
        {
            if (ring.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    // Someone of another trade on a ring whose woodcutter or mason is free again: the ring goes back to them (a covered job is its
    // holder's: the review of 2026-11-30).
    private bool HandsRingBack()
    {
        if (fellingRing == null || fellingRing.IsMark || fellingRing == ordered || npc == null || fellingRing.Priority == WorkPriority.Now
            || RingWork.KindFor(npc.Record, WorkerSettings.Current, out RingKind own) && own == fellingRing.Kind)
        {
            return false;
        }

        CountFreeHolders(fellingRing.Kind, out _, out int freeForRings);
        return !WorkRules.HelperWorksRing(freeForRings);
    }

    // The trade's holders (woodcutters or masons) who could take its work now: for a mark (taken before their bench), any at work not
    // already at a tree, rock or scaffold; for a ring, those whose bench has nothing for them too.
    private void CountFreeHolders(RingKind kind, out int forMarks, out int forRings)
    {
        forMarks = 0;
        forRings = 0;
        WorkerSettings settings = WorkerSettings.Current;
        foreach (ResidentLife life in Living)
        {
            if (life == null)
            {
                continue;
            }

            // At work (or by the fire in working hours for want of a workplace), not at a scaffold or a tree: a holder at a meal, an
            // outing or asleep isn't free hands now (the review of 2026-11-30).
            bool atWork = life.activity == ResidentActivity.Work
                          || (life.activity == ResidentActivity.Fire && life.inWorkHours && life.npc != null && life.npc.Workplace == null);
            if (life == null || life == this || !life.isActiveAndEnabled || life.npc == null || life.npc.Record == null
                || !RingWork.Works(life.npc.Record, kind, settings) || !atWork || life.building != null || life.fellingRing != null)
            {
                continue;
            }

            forMarks++;
            if (!life.BenchHasWork())
            {
                forRings++;
            }
        }
    }

    // Someone other than <paramref name="except"/> set off for it or is at it.
    private static bool BeingWorked(RingOrder ring, ResidentLife except)
    {
        foreach (ResidentLife life in Living)
        {
            if (life != null && life != except && life.fellingRing == ring)
            {
                return true;
            }
        }

        return false;
    }

    // Free at work with no trade's watering of their own: a growing plot running dry that no Farmer tends (out of every Farmer's reach,
    // or no Farmer free), water fetched for it as the Farmer would. True when they set off.
    private bool MaybeHelpWater()
    {
        // In working hours: at work with nothing of their own, or by the fire for want of a workplace.
        bool free = activity == ResidentActivity.Work || (activity == ResidentActivity.Fire && npc.Workplace == null && !inScene);
        if (!inWorkHours || !free || agent == null || Time.time < nextWaterLook || HavenVisit.IsVisiting
            || (npc.Record != null && Fields.Farms(npc.Record)))
        {
            return false;
        }

        nextWaterLook = Time.time + 6f;
        FarmSettings farm = FarmSettings.Current;
        CraftingStation plot = UntendedDryPlot(farm);
        if (plot == null || !WaterSource.Nearest(plot.transform.position, out Vector3 water)
            || (water - plot.transform.position).sqrMagnitude > farm.WaterReach * farm.WaterReach)
        {
            return false;
        }

        waterPlot = plot;
        trip = Trip.ToWater;
        carryingWater = false;
        GoTo(water);
        return true;
    }

    // The driest plot wanting water that no free Farmer covers (within their Tend Reach) and nobody is fetching for already.
    private static CraftingStation UntendedDryPlot(FarmSettings farm)
    {
        CraftingStation driest = null;
        float least = float.MaxValue;
        float reach = farm.TendReach * farm.TendReach;
        foreach (CraftingStation plot in CraftingStation.Active)
        {
            StationQueue queue = plot != null && plot.Type == CraftingStationType.Farm ? GameSession.Here.Workshops.Find(plot.Id) : null;
            if (queue == null || !Fields.WantsWater(queue, farm) || queue.Water >= least)
            {
                continue;
            }

            bool covered = false;
            foreach (ResidentLife life in Living)
            {
                if (life == null || life.npc == null || life.npc.Record == null)
                {
                    continue;
                }

                // A Farmer covers it only at their work (not at a scaffold, a tree, a meal or an outing: the review of 2026-11-30).
                if (life.waterPlot == plot || (Fields.Farms(life.npc.Record) && !life.npc.Record.WorkPaused && life.npc.Workplace != null
                    && life.activity == ResidentActivity.Work && life.building == null && life.fellingRing == null
                    && (life.npc.Workplace.transform.position - plot.transform.position).sqrMagnitude <= reach))
                {
                    covered = true;
                    break;
                }
            }

            if (!covered)
            {
                driest = plot;
                least = queue.Water;
            }
        }

        return driest;
    }

    // The ring of their kind with a tree or rock to take, the keeper's highest first and the oldest among equals. Marks are taken through
    // MarkWaiting only, so one kept for someone's order isn't taken here.
    private static RingOrder BestRing(IReadOnlyList<RingOrder> rings, RingKind kind)
    {
        RingOrder best = null;
        foreach (RingOrder ring in rings)
        {
            if (ring.Kind == kind && !ring.IsMark && (best == null || ring.Priority > best.Priority) && RingWork.NextTarget(ring, out _))
            {
                best = ring;
            }
        }

        return best;
    }

    // The keeper's priority for their own bench (StationQueue.Rules), Normal without one.
    private WorkPriority BenchPriority()
    {
        ResidentRecord record = npc.Record;
        StationQueue queue = record != null && npc.Workplace != null ? WorkerProduction.QueueOf(GameSession.Here, record) : null;
        return queue != null ? queue.Rules.Priority : WorkPriority.Normal;
    }

    // The keeper's priority for a scaffold (SettlementState.ScaffoldPriorities).
    private static WorkPriority PriorityOf(Construction site) =>
        site != null && site.TryGetComponent(out BuildingObject building) ? GameSession.Here.ScaffoldPriority(building.Id) : WorkPriority.Normal;

    // ----- Orders from the Keeper's view (the user, 2026-11-29: "give orders to NPC's directly from Keepers view") -----

    // The mark (or ring) they were sent to take from, or the scaffold they were sent to raise: the order under way. The ones given after
    // it with Shift wait in `orders`, in turn (the user, 2026-11-30). All of them are written to their record (ResidentRecord.Orders) as
    // they change, so a save keeps them; read back once the scene's rings and buildings are in (RestoreOrders).
    private RingOrder ordered;
    private Construction orderedBuild;
    private readonly List<(RingOrder take, Construction build)> orders = new List<(RingOrder, Construction)>();
    private bool ordersRestored;
    private float ordersRestoreUntil = -1f;
    private bool orderTreeTaken;

    /// <summary>How many orders can wait behind the one under way.</summary>
    public const int MostOrders = 8;

    /// <summary>True while an order of the Keeper's still stands for them (its mark not yet taken, its scaffold not yet raised).</summary>
    public bool HasOrder => (ordered != null && GameSession.Here != null && Contains(GameSession.Here.Rings, ordered))
        || (orderedBuild != null && NeedsHands(orderedBuild));

    /// <summary>Orders waiting behind the one under way.</summary>
    public int OrdersWaiting => OrdersStillWaiting();

    /// <summary>Sends them to take the tree or rock <paramref name="mark"/> marks, whatever their trade, before their own work; with
    /// <paramref name="after"/>, once the orders they have already are seen to. False when no more can wait.</summary>
    public bool OrderToTake(RingOrder mark, bool after = false) => Order(mark, null, after);

    /// <summary>Sends them to raise <paramref name="site"/>, before their own work, until it stands; with <paramref name="after"/>, once
    /// the orders they have already are seen to. False when no more can wait.</summary>
    public bool OrderToBuild(Construction site, bool after = false) => Order(null, site, after);

    private bool Order(RingOrder take, Construction build, bool after)
    {
        RestoreOrders(true);
        if (after && HasOrder)
        {
            orders.RemoveAll(entry => !Waits(entry.take, entry.build));
            if (orders.Count >= MostOrders)
            {
                return false;
            }

            orders.Add((take, build));
            SaveOrders();
            return true;
        }

        orders.Clear();
        ordered = take;
        orderedBuild = build;
        SaveOrders();
        Refresh();
        return true;
    }

    // The order under way is done or can't be done (its tree taken, its scaffold standing or out of reach): on to the next one that
    // still stands.
    private void NextOrder()
    {
        ordered = null;
        orderedBuild = null;
        while (orders.Count > 0)
        {
            (RingOrder take, Construction build) = orders[0];
            orders.RemoveAt(0);
            if (take != null ? GameSession.Here != null && Contains(GameSession.Here.Rings, take) : build != null && NeedsHands(build))
            {
                ordered = take;
                orderedBuild = build;
                break;
            }
        }

        SaveOrders();
    }

    /// <summary>The way their orders lead, for the Keeper's view: from where they stand to the order under way and on through the ones
    /// waiting. Empty with no order.</summary>
    public void OrderPath(List<Vector3> into)
    {
        into.Clear();
        if (!HasOrder)
        {
            return;
        }

        into.Add(transform.position);
        into.Add(ordered != null && fellingRing == ordered && ringAt.IsSet ? ringAt.Foot : OrderPoint(ordered, orderedBuild));
        foreach ((RingOrder take, Construction build) in orders)
        {
            // A queued scaffold taken down meanwhile (Unity's null) is passed over; NextOrder lets it go in turn.
            if (Waits(take, build))
            {
                into.Add(OrderPoint(take, build));
            }
        }
    }

    private static bool Waits(RingOrder take, Construction build) => take != null || build != null;

    private int OrdersStillWaiting()
    {
        int count = 0;
        foreach ((RingOrder take, Construction build) in orders)
        {
            count += Waits(take, build) ? 1 : 0;
        }

        return count;
    }

    private static Vector3 OrderPoint(RingOrder take, Construction build) => build != null ? build.transform.position : take.Centre;

    /// <summary>The order under way in a few words ("sent to fell a tree, 2 more after"), or null with none.</summary>
    public string OrderWords
    {
        get
        {
            if (!HasOrder)
            {
                return null;
            }

            string now = orderedBuild != null
                ? $"sent to raise the {(orderedBuild.TryGetComponent(out BuildingObject site) && site.Definition != null ? site.Definition.DisplayName : "scaffold")}"
                : ordered.Kind == RingKind.Quarry ? "sent to break a rock" : "sent to fell a tree";
            int waiting = OrdersStillWaiting();
            return waiting == 0 ? now : $"{now}, {waiting} more after";
        }
    }

    /// <summary>True while working a tree or rock the Keeper marked (not a whole ring).</summary>
    public bool IsOnMark => IsFelling && fellingRing.IsMark;

    // Their orders into their record, as the save keeps them. Never in a friend's Haven (the record is the host's).
    private void SaveOrders()
    {
        if (HavenVisit.IsVisiting || npc == null || npc.Record == null || !ordersRestored)
        {
            return;
        }

        var saved = new List<string>();
        AddSaved(saved, ordered, orderedBuild);
        foreach ((RingOrder take, Construction build) in orders)
        {
            AddSaved(saved, take, build);
        }

        npc.Record.SetOrders(saved);
    }

    private static void AddSaved(List<string> into, RingOrder take, Construction build)
    {
        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        if (build != null && build.TryGetComponent(out BuildingObject site) && !string.IsNullOrEmpty(site.Id))
        {
            into.Add("build|" + site.Id);
        }
        else if (take != null)
        {
            into.Add(string.Format(invariant, "take|{0}|{1:R}|{2:R}|{3:R}", (int)take.Kind, take.Centre.x, take.Centre.y, take.Centre.z));
        }
    }

    // The orders a save kept, found again among the Haven's rings and buildings. Tried for a few seconds after arriving (the buildings
    // come in from the save beside the people); what isn't found by then is let go. `now` stops trying at once (a new order is given).
    private void RestoreOrders(bool now = false)
    {
        if (ordersRestored)
        {
            return;
        }

        if (HavenVisit.IsVisiting || npc == null || npc.Record == null || GameSession.Here == null)
        {
            return;
        }

        if (ordersRestoreUntil < 0f)
        {
            ordersRestoreUntil = Time.time + 5f;
        }

        var found = new List<(RingOrder, Construction)>();
        bool missing = false;
        foreach (string saved in npc.Record.Orders)
        {
            if (FindSaved(saved, out RingOrder take, out Construction build))
            {
                found.Add((take, build));
            }
            else
            {
                missing = true;
            }
        }

        if (missing && !now && Time.time < ordersRestoreUntil)
        {
            return;
        }

        ordersRestored = true;
        orders.Clear();
        ordered = null;
        orderedBuild = null;
        if (found.Count > 0)
        {
            (ordered, orderedBuild) = found[0];
            found.RemoveAt(0);
            orders.AddRange(found);
        }

        SaveOrders();
    }

    /// <summary>Finds a saved order ("take|kind|x|y|z", "build|id") among the Haven's rings and buildings. Public for the tests.</summary>
    public static bool FindSaved(string saved, out RingOrder take, out Construction build)
    {
        take = null;
        build = null;
        string[] parts = saved != null ? saved.Split('|') : System.Array.Empty<string>();
        if (parts.Length == 2 && parts[0] == "build")
        {
            foreach (BuildingObject standing in BuildingObject.Active)
            {
                if (standing != null && standing.Id == parts[1] && standing.TryGetComponent(out Construction site))
                {
                    build = site;
                    return NeedsHands(site);
                }
            }

            return false;
        }

        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        if (parts.Length != 5 || parts[0] != "take" || !int.TryParse(parts[1], out int kind) || GameSession.Here == null
            || !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, invariant, out float x)
            || !float.TryParse(parts[3], System.Globalization.NumberStyles.Float, invariant, out float y)
            || !float.TryParse(parts[4], System.Globalization.NumberStyles.Float, invariant, out float z))
        {
            return false;
        }

        var at = new Vector3(x, y, z);
        foreach (RingOrder ring in GameSession.Here.Rings)
        {
            if ((int)ring.Kind == kind && (ring.Centre - at).sqrMagnitude < 0.01f)
            {
                take = ring;
                return true;
            }
        }

        return false;
    }

    /// <summary>A saved order's words for a tree or rock order (ResidentRecord.Orders). Public for the tests.</summary>
    public static string SavedTake(RingOrder take)
    {
        var into = new List<string>();
        AddSaved(into, take, null);
        return into.Count > 0 ? into[0] : null;
    }

    // The first tree or rock marked by the Keeper (RingOrder.IsMark) of their kind with nobody at it: before their bench and their
    // rings, as it was picked by hand (the user, 2026-11-30).
    // Not one another has set off for (a helper, another woodcutter: two walking to one tree, the review of 2026-11-30).
    private static RingOrder MarkWaiting(IReadOnlyList<RingOrder> rings, RingKind kind, ResidentLife asking)
    {
        foreach (RingOrder ring in rings)
        {
            if (ring.IsMark && ring.Kind == kind && !IsSomeonesOrder(ring) && !BeingWorked(ring, asking) && RingWork.NextTarget(ring, out _))
            {
                return ring;
            }
        }

        return null;
    }

    // A mark someone was sent to (now or after their other orders) is kept for them: the woodcutters leave it be.
    private static bool IsSomeonesOrder(RingOrder ring)
    {
        foreach (ResidentLife life in Living)
        {
            if (life == null)
            {
                continue;
            }

            if (life.ordered == ring)
            {
                return true;
            }

            foreach ((RingOrder take, Construction _) in life.orders)
            {
                if (take == ring)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Contains(IReadOnlyList<RingOrder> rings, RingOrder ring)
    {
        foreach (RingOrder one in rings)
        {
            if (one == ring)
            {
                return true;
            }
        }

        return false;
    }

    // Whether their own bench has work for them: a craft under way, or something to fetch or take back. Looked at every couple of
    // seconds (it plans a fetch), not every think.
    private bool BenchHasWork()
    {
        if (Time.time < benchLookAt)
        {
            return benchBusy;
        }

        benchLookAt = Time.time + BenchLookSeconds;
        ResidentRecord record = npc.Record;
        StationQueue queue = record != null && npc.Workplace != null ? WorkerProduction.QueueOf(GameSession.Here, record) : null;
        if (queue == null)
        {
            benchBusy = false;
        }
        else if (!queue.IsIdle)
        {
            benchBusy = !queue.Blocked || (WorkerProduction.HasWorkToTakeBack(queue) && CanTakeBack(queue));
        }
        else
        {
            benchBusy = FetchesOnFoot && ((WorkerProduction.HasWorkToTakeBack(queue) && CanTakeBack(queue))
                || WorkerProduction.PlanFetch(record.Job, queue, GameSession.Stash, Limits(queue)).Count > 0);
        }

        return benchBusy;
    }

    // One frame of ring work: walking (false: nothing more this frame) or chopping or breaking (true: the work gesture plays).
    private bool FellStep()
    {
        if (logsToChest)
        {
            // At the chests: what they carried goes in now, not before (the user, 2026-11-30: "No items should teleport"); what won't
            // fit is left at their feet. Its weight counts to the worker's Strength.
            PutLoadAway();
            if (npc.Record != null && carriedWeight > 0f)
            {
                npc.Record.HaulDone += carriedWeight;
            }

            carriedWeight = 0f;
            logsToChest = false;
            ShowTool(null, 1f);
            return GoToNextTree();
        }

        // A tree of theirs lying there: cut up before the next.
        if (isBucking)
        {
            return BuckStep();
        }

        // Gone meanwhile (the player felled or broke it, or coming home laid it down): on to the next.
        if (!ringAt.IsSet || !ringAt.Stands)
        {
            return GoToNextTree();
        }

        PeopleSettings people = PeopleSettings.Current;
        ProficiencyDefinition ringSkill = ringAt.IsRock ? people.QuarrySkill : people.FellingSkill;
        // Faster on the Haven's remembered lands (Territory.WorkPaceAt).
        chopLeft -= Time.deltaTime * WorkRate(npc.Record, ringSkill) * 2f * Territory.WorkPaceAt(ringAt.Foot);
        if (chopLeft > 0f)
        {
            ChipRock();
            return true;
        }

        // Down it comes: what it gives into the chests (what won't fit at their feet), and a sapling where a tree stood. The feller's
        // Woodcutting (or the quarrier's Mining) grows with it.
        ResidentTalents.Practise(npc.Record, ringSkill, 1, LevelingSettings.Current.TierExperience(1) * people.RingPractice);
        // Sent into a whole ring (a tree clicked that stood in one), the order was for that one tree: the rest is the ring workers'
        // in working hours, not theirs through the night.
        if (ordered != null && fellingRing == ordered && !ordered.IsMark)
        {
            NextOrder();
            orderTreeTaken = true;
            GameMessages.Post($"{npc.Resident.DisplayName} has {(ringAt.IsRock ? "broken the rock" : "felled the tree")} you sent them to"
                + (HasOrder ? ", and goes on to the next order." : "."), MessageKind.Gain);
        }

        RingTarget target = ringAt;
        ReleaseTree();
        WorkerSettings settings = WorkerSettings.Current;
        List<ItemAmount> gives;
        if (target.IsRock)
        {
            gives = RingWork.Stone(target.RockNode);
            if (!target.Break(false))
            {
                return GoToNextTree();
            }
        }
        else
        {
            // It comes down as the player's does and lies there to be cut up (the user, 2026-11-30): their logs come with that work.
            if (!target.FellToWork(gameObject, out FelledTree fallen))
            {
                return GoToNextTree();
            }

            gives = RingWork.Logs(target.Height, settings, () => Random.value);
            // A grove's placed tree grows back by itself: no sapling on its spot (two trees in one).
            if (target.Grove == null && !RingWork.Replant(target.Foot, settings) && fellingRing != null)
            {
                fellingRing.Unplanted.Add(target.Foot);
            }

            if (fallen != null && fallen.TryGetComponent(out FelledLog log))
            {
                BeginBucking(log, gives);
                return false;
            }
        }

        // A load still in hand (a plan's change left it) keeps its weight: what this adds goes on top.
        if (load.Count == 0)
        {
            carriedWeight = 0f;
        }

        ItemDefinition shown = HandOver(gives);
        return CarryToChest(shown);
    }

    // To the nearest chest with what they carry (the walk paces the work); it goes in when they get there (PutLoadAway). With no chest
    // anywhere, it is put away where they stand.
    private bool CarryToChest(ItemDefinition shown)
    {
        WorkerSettings settings = WorkerSettings.Current;
        StashChest chest = StashChest.Nearest(transform.position, settings.ChestReach);
        if (chest == null)
        {
            chest = StashChest.Nearest(transform.position, 10000f);
        }

        if (chest != null && shown != null)
        {
            logsToChest = true;
            logsChest = chest;
            ShowTool(shown, CarriedScale);
            GoTo(SpotBeside(chest.transform, out facing));
            return false;
        }

        PutLoadAway();
        carriedWeight = 0f;
        return GoToNextTree();
    }

    // What they carry from a tree or rock (HandOver), put in the chests when they reach them, and the chest they are taking it to.
    private readonly List<ItemAmount> load = new List<ItemAmount>();
    private StashChest logsChest;

    // To the nearest chest for breakfast (Trip.ToBreakfast); with no chest anywhere they eat from the stores where they stand. False then.
    private bool StartBreakfast()
    {
        StashChest chest = StashChest.Nearest(transform.position, 10000f);
        if (chest == null || agent == null)
        {
            EatBreakfast();
            return false;
        }

        trip = Trip.ToBreakfast;
        tripChest = chest;
        GoTo(SpotBeside(chest.transform, out facing));
        return true;
    }

    // Breakfast taken from the chests now (ResidentMeals.EatOne): what they ate is the first thing in hand; hungry is told.
    private ItemDefinition EatBreakfast()
    {
        List<ItemAmount> ate = ResidentMeals.EatOne(GameSession.Home, npc.Record, GameSession.Stash != null ? GameSession.Stash.Items : null,
            HomeLifeSettings.Current, out bool treated);
        if (npc.Record.Meal == ResidentMeal.Hungry)
        {
            GameMessages.Post($"{npc.Resident.DisplayName} found too little to eat in the chests: hungry today. Cooked food goes furthest.", MessageKind.Warning);
        }
        else if (treated)
        {
            GameMessages.Post($"{npc.Resident.DisplayName} had their favourite for breakfast.", MessageKind.Info);
        }

        return ate.Count > 0 ? ate[0].Item : null;
    }

    // To the nearest chest with the load left over from a ring (Trip.LoadToChest). False with no chest anywhere: it is put away where they
    // stand, as nothing else could take it.
    private bool StartLoadTrip()
    {
        StashChest chest = StashChest.Nearest(transform.position, 10000f);
        if (chest == null || HavenVisit.IsVisiting || agent == null)
        {
            PutLoadAway();
            carriedWeight = 0f;
            return false;
        }

        trip = Trip.LoadToChest;
        tripChest = chest;
        ShowTool(load[0].Item, CarriedScale);
        GoTo(SpotBeside(chest.transform, out facing));
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void HookLeavingHome()
    {
        SaveGameService.LeavingHome -= PutEveryLoadAway;
        SaveGameService.LeavingHome += PutEveryLoadAway;
    }

    // Setting out for a raid: the save is made now, the scene closes after it; loads carried (and logs a half-cut tree still owes, and a
    // worked place's yield with its mark) go into the stores first, unseen as the Haven closes, so the save holds them (the review of
    // 2026-11-30). The same before a visit takes the player's own game and as a load or a new game swaps it in, so nothing in hand goes into
    // the next game's stores (SaveGameService.EmptyHandsAtHome).
    private static void PutEveryLoadAway()
    {
        foreach (ResidentLife life in Living)
        {
            if (life == null)
            {
                continue;
            }

            if (life.isBucking)
            {
                life.HandOver(RingWork.ShareOf(life.buckOwed, 1));
                life.ForgetBucking();
            }

            life.PutLoadAway();
            life.carriedWeight = 0f;
        }
    }

    // Their load into the stores (PutAway); false when a worked place's yield in it had to be let go (taken in a game since left).
    private bool PutLoadAway()
    {
        broughtFrom = null;
        return PutAway(load, broughtLoad, broughtKeys, transform);
    }

    /// <summary>
    /// A load into the stores (GameSession.Stash), what falls short of room set down at <paramref name="dropAt"/>. A worked place's yield in
    /// it (<paramref name="yieldPart"/>, its spans' <paramref name="keys"/>) goes in with its spans marked taken for good
    /// (PlaceFind.Brought), the mark and the items together; taken in a game left since, it is let go instead and stays out of these
    /// chests, which are the next game's. False then. Every list is emptied.
    /// </summary>
    internal static bool PutAway(List<ItemAmount> load, List<ItemAmount> yieldPart, List<string> keys, Transform dropAt)
    {
        bool yieldIn = PlaceFind.Brought(keys);
        if (!yieldIn)
        {
            TakeOut(load, yieldPart);
        }

        yieldPart.Clear();
        foreach (ItemAmount one in load)
        {
            ItemDelivery.Give((ItemContainer)null, new ItemStack(one.Item, one.Amount), GameSession.Stash.Items, dropAt);
            StoreFlows.Made(one.Item, one.Amount);
        }

        load.Clear();
        return yieldIn;
    }

    /// <summary>A worked place's yield taken back out of a load (<paramref name="yieldPart"/>) and its spans let go unmarked
    /// (PlaceFind.Release): it waits at its place again, as the last save holds it. What else the load holds stays. The scene closing
    /// with it in hand (OnDisable).</summary>
    internal static void LetYieldGo(List<ItemAmount> load, List<ItemAmount> yieldPart, List<string> keys)
    {
        TakeOut(load, yieldPart);
        yieldPart.Clear();
        PlaceFind.Release(keys);
    }

    // Takes so much of each item out of a load (HandOver adds each part as its own entry; nothing merges them).
    private static void TakeOut(List<ItemAmount> load, List<ItemAmount> part)
    {
        foreach (ItemAmount one in part)
        {
            int left = one.Amount;
            for (int i = load.Count - 1; i >= 0 && left > 0; i--)
            {
                if (load[i].Item != one.Item)
                {
                    continue;
                }

                int taken = Mathf.Min(left, load[i].Amount);
                left -= taken;
                if (taken >= load[i].Amount)
                {
                    load.RemoveAt(i);
                }
                else
                {
                    load[i] = new ItemAmount(load[i].Item, load[i].Amount - taken);
                }
            }
        }
    }

    // "5 Charcoal and 2 Seed Grain": what a load holds, for the message as it goes in the chests.
    private static string Listed(List<ItemAmount> held)
    {
        var parts = new List<string>(held.Count);
        foreach (ItemAmount one in held)
        {
            if (one.Item != null && one.Amount > 0)
            {
                parts.Add($"{one.Amount} {one.Item.DisplayName}");
            }
        }

        return parts.Count <= 1 ? string.Join("", parts) : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
    }

    // The next tree or rock in the ring; or back to the bench when it has work; or the ring is done.
    private bool GoToNextTree()
    {
        ReleaseTree();
        RingTarget next = default;
        // An order comes before their bench (they were sent to it), and so does a marked tree or rock: one waiting turns them from
        // a ring to it. Sent for one tree of a ring, that tree taken, they are done with the ring.
        // FellStep has already moved their orders on; the same ring queued again goes on in it (the review of 2026-11-30).
        bool treeOrderDone = orderTreeTaken;
        bool orderOver = treeOrderDone && fellingRing != ordered;
        orderTreeTaken = false;
        bool own = fellingRing != null && fellingRing != ordered && !fellingRing.IsMark;
        // Off the ring for their bench, a mark of their own trade, or (another trade's helper) its woodcutter or mason free again.
        // A ring at Now keeps them at it until it is done, whatever waits at their bench.
        bool bench = !orderOver && own && fellingRing.Priority != WorkPriority.Now && (BenchHasWork() || (RingWork.KindFor(npc.Record, WorkerSettings.Current, out RingKind kind)
            && MarkWaiting(GameSession.Here.Rings, kind, this) != null) || HandsRingBack());
        if (fellingRing == null || bench || orderOver || !RingWork.NextTarget(fellingRing, out next))
        {
            // Done when nothing to work stands in it (another worker may still be at its last one) and, a quarry, nothing grows back.
            if (!bench && fellingRing != null && !HavenVisit.IsVisiting && Contains(GameSession.Home.Rings, fellingRing)
                && RingWork.IsDone(RingWork.Standing(fellingRing), RingWork.Regrows(fellingRing)))
            {
                GameMessages.Post(fellingRing.IsMark
                    ? $"{npc.Resident.DisplayName} has taken the marked {(fellingRing.Kind == RingKind.Quarry ? "rock: its stone is" : "tree: its logs are")} in the chests."
                    : fellingRing.Kind == RingKind.Quarry
                    ? $"{npc.Resident.DisplayName} has cleared the quarry ring: its stone is in the chests."
                    : $"{npc.Resident.DisplayName} has felled the ring: its saplings are in.", MessageKind.Gain);
                RingWork.ReplantLeft(fellingRing, WorkerSettings.Current);
                GameSession.Home.RemoveRing(fellingRing);
            }

            if (ordered != null && fellingRing == ordered && !treeOrderDone)
            {
                NextOrder();
            }

            StopFelling(false);
            fellingRing = null;
            Decide(false, true);
            return false;
        }

        ringAt = next;
        RingWork.Claim(next);
        WorkerSettings settings = WorkerSettings.Current;
        chopLeft = RingWork.WorkSeconds(fellingRing.Kind, settings);
        chopTotal = chopLeft;
        nextChipAt = Time.time + ChipSeconds;
        ShowTool(next.IsRock ? settings.QuarryTool : settings.FellingTool, 1f);
        GoTo(TreeSpot(out facing));
        return false;
    }

    // Beside the tree or rock, facing it: a rock's own size away from its middle.
    // ----- Cutting up a felled tree (the user, 2026-11-30: "The NPC and the player should then need to chop up the tree. just the same
    // way the player does") -----

    private const float BuckReach = 2.2f;

    private void BeginBucking(FelledLog log, List<ItemAmount> owed)
    {
        isBucking = true;
        buckingLog = log;
        buckOwed.Clear();
        buckOwed.AddRange(owed);
        buckLeft = WorkerSettings.Current.SectionSeconds;
        buckWalkedTo = new Vector3(float.NaN, 0f, 0f);
    }

    // One frame at the felled tree: watching it come down, walking to its next cut (false), or chopping (true: the axe swings).
    private bool BuckStep()
    {
        // Gone: the player cut the last of it, or it cleared itself away.
        if (buckingLog == null || (buckingLog.IsLimbed && buckingLog.SectionsLeft == 0))
        {
            return EndBucking();
        }

        // Still coming down or settling: they stand and watch.
        if (!buckingLog.IsReady)
        {
            return false;
        }

        Vector3 cut = buckingLog.HitPoint(transform.position);
        Vector3 toCut = cut - transform.position;
        toCut.y = 0f;
        // To the next cut, once for each cut (where the ground lets them no nearer, they work from there).
        bool walkedHere = !float.IsNaN(buckWalkedTo.x) && (buckWalkedTo - cut).sqrMagnitude < 0.25f;
        if (toCut.sqrMagnitude > BuckReach * BuckReach && !walkedHere)
        {
            buckWalkedTo = cut;
            GoTo(CutSpot(cut, out facing));
            return false;
        }

        if (toCut.sqrMagnitude > 0.01f)
        {
            facing = Quaternion.LookRotation(toCut.normalized);
        }

        buckLeft -= Time.deltaTime * WorkRate(npc.Record, PeopleSettings.Current.FellingSkill) * 2f * Territory.WorkPaceAt(cut);
        if (buckLeft > 0f)
        {
            return true;
        }

        buckLeft = WorkerSettings.Current.SectionSeconds;
        int steps = buckingLog.StepsLeft;
        if (buckingLog.WorkStep())
        {
            HandOver(RingWork.ShareOf(buckOwed, steps));
        }

        return buckingLog.IsLimbed && buckingLog.SectionsLeft == 0 ? EndBucking() : true;
    }

    // Beside the log at its next cut, on the side they are on, facing it.
    private Vector3 CutSpot(Vector3 cut, out Quaternion facingIt)
    {
        Vector3 along = buckingLog != null ? buckingLog.transform.up : Vector3.forward;
        Vector3 side = Vector3.Cross(along, Vector3.up);
        side.y = 0f;
        side = side.sqrMagnitude > 0.0001f ? side.normalized : Vector3.right;
        if (Vector3.Dot(transform.position - cut, side) < 0f)
        {
            side = -side;
        }

        facingIt = Quaternion.LookRotation(-side);
        return cut + side * 1.1f;
    }

    // Done with it (cut up, or gone): what it still owes them into the chests, and to the nearest chest with the load, as after a felling.
    private bool EndBucking()
    {
        ItemDefinition shown = HandOver(RingWork.ShareOf(buckOwed, 1));
        shown = shown != null ? shown : lastHandedOver;
        ForgetBucking();
        return CarryToChest(shown);
    }

    private void ForgetBucking()
    {
        isBucking = false;
        buckingLog = null;
        buckOwed.Clear();
        lastHandedOver = null;
    }

    private ItemDefinition lastHandedOver;

    // Logs cut or stone broken: into their load (carried to the chests: PutLoadAway), its weight with it.
    private ItemDefinition HandOver(List<ItemAmount> given)
    {
        ItemDefinition first = null;
        foreach (ItemAmount one in given)
        {
            if (one.Item == null || one.Amount <= 0)
            {
                continue;
            }

            load.Add(one);
            carriedWeight += one.Amount * Mathf.Max(0f, one.Item.Weight);
            first = first != null ? first : one.Item;
        }

        if (first != null)
        {
            lastHandedOver = first;
        }

        return first;
    }

    private Vector3 TreeSpot(out Quaternion facingIt)
    {
        Vector3 foot = ringAt.Foot;
        Vector3 away = transform.position - foot;
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.back;
        facingIt = Quaternion.LookRotation(-away);
        float reach = ringAt.Painted != null ? 2f : 1.3f;
        if (ringAt.Rock != null)
        {
            foreach (Collider part in ringAt.Rock.GetComponentsInChildren<Collider>())
            {
                reach = Mathf.Max(reach, Mathf.Max(part.bounds.extents.x, part.bounds.extents.z) + 0.7f);
            }
        }

        return foot + away * reach;
    }

    private void ReleaseTree()
    {
        // By reference: a rock destroyed meanwhile still lets go of its claim.
        if (ringAt.Felling != null || ringAt.Grove != null || (object)ringAt.Rock != null || (object)ringAt.Painted != null)
        {
            RingWork.Release(ringAt);
        }

        ringAt = default;
    }

    // Ring work given up (another plan, the ring gone): the tree or rock let go and the tool or load put away; quietly while the scene
    // closes.
    private void StopFelling(bool quietly)
    {
        bool held = ringAt.IsSet || logsToChest || isBucking;
        ReleaseTree();
        // A tree of theirs left half cut up: what it still owed them joins their load. Off to other work, they carry the load to a chest
        // before it (GetOnWithIt: Trip.LoadToChest); only as the scene closes does it go in where they stand, as nobody is there to see.
        if (isBucking)
        {
            HandOver(RingWork.ShareOf(buckOwed, 1));
            ForgetBucking();
        }

        if (quietly || load.Count == 0)
        {
            PutLoadAway();
            carriedWeight = 0f;
        }

        logsToChest = false;
        // A tree order done on a ring now given up mustn't end the next ring's first tree (the review of 2026-11-30).
        orderTreeTaken = false;
        if (held && !quietly)
        {
            ShowTool(null, 1f);
        }
    }

    // ----- Building at home -----

    // The scaffold this builder should work on: the one they are on while it needs work, else the nearest paid-for one with room.
    private Construction ScaffoldToBuild()
    {
        // A friend's copy walks them to the scaffold too, to be seen at it; only the Haven's own game adds the work (Hammer).
        // Anyone else lends a hand (ResidentBuilders.Helps) once their own work has nothing for them: a craft at their bench or a
        // ring of theirs comes first.
        // Sent to raise this one (the Keeper's view): theirs while it needs hands and they can reach it, whoever they are.
        while (orderedBuild != null)
        {
            if (NeedsHands(orderedBuild) && !(orderedBuild == unreachable && Time.time < unreachableUntil))
            {
                return orderedBuild;
            }

            // Raised (or out of reach): the next order waiting, a tree or rock among them for RingToWork.
            bool raised = !NeedsHands(orderedBuild);
            string place = orderedBuild.TryGetComponent(out BuildingObject site) && site.Definition != null ? site.Definition.DisplayName : "scaffold";
            NextOrder();
            if (raised && HasOrder)
            {
                GameMessages.Post($"{npc.Resident.DisplayName} has seen to the {place}, and goes on to the next order.", MessageKind.Info);
            }
            else if (!raised)
            {
                // Never dropped without a word (the systems review of 2026-11-30): the keeper sees why the order stopped.
                GameMessages.Post($"{npc.Resident.DisplayName} can't find a way to the {place}, so leaves that order.", MessageKind.Warning);
            }
        }

        if (ordered != null)
        {
            return null;
        }

        ResidentRecord record = npc.Record;
        bool builder = ResidentBuilders.Builds(record);
        if (!builder && !ResidentBuilders.Helps(record))
        {
            return null;
        }

        // A helper's own work comes first (a craft at their bench, a ring of theirs), unless the keeper put a scaffold higher than it
        // (WorkRules): `busy` is the priority of what they have, and only a scaffold above it is worth leaving it for.
        int busy = int.MinValue;
        if (!builder)
        {
            if (BenchHasWork())
            {
                busy = (int)BenchPriority();
            }

            RingOrder ring = RingToWork();
            if (ring != null)
            {
                busy = Mathf.Max(busy, (int)ring.Priority);
                // A tree or rock under way, or its logs on the way to the chests, is finished whatever the scaffold.
                if (ring == fellingRing && (logsToChest || ringAt.IsSet))
                {
                    busy = Mathf.Max(busy, (int)WorkPriority.Now);
                }
            }

            WorkPriority? own = busy == int.MinValue ? (WorkPriority?)null : (WorkPriority)Mathf.Clamp(busy, (int)WorkPriority.Low, (int)WorkPriority.Now);
            if (!WorkRules.HelperBuilds(own, HighestScaffoldPriority()))
            {
                return null;
            }
        }

        Construction best = null;
        WorkPriority bestPriority = WorkPriority.Low;
        float bestDistance = float.MaxValue;
        // The one they are on, while it needs work and nothing is put above it: no need to look round every think.
        bool keepOn = building != null && NeedsHands(building) && (int)PriorityOf(building) > busy && PriorityOf(building) >= HighestScaffoldPriority();
        // A builder counts only builders against a scaffold's places, so a helper there first never keeps the Carpenter away (the review
        // of 2026-11-22); a helper counts everyone. The keeper's highest first, then the nearest.
        foreach (BuildingObject standing in keepOn ? System.Array.Empty<BuildingObject>() : (IEnumerable<BuildingObject>)BuildingObject.Active)
        {
            if (standing == null || !standing.TryGetComponent(out Construction site) || !NeedsHands(site)
                || BuildersOn(site, builder) >= BuildersFor(site.WorkLeft) || (site == unreachable && Time.time < unreachableUntil))
            {
                continue;
            }

            WorkPriority priority = GameSession.Here.ScaffoldPriority(standing.Id);
            if ((int)priority <= busy)
            {
                continue;
            }

            float distance = (standing.transform.position - transform.position).sqrMagnitude;
            if (best == null || priority > bestPriority || (priority == bestPriority && distance < bestDistance))
            {
                bestDistance = distance;
                bestPriority = priority;
                best = site;
            }
        }

        // The one they are on, while it needs work, unless the keeper put another above it.
        if (building != null && NeedsHands(building) && (int)PriorityOf(building) > busy && (best == null || PriorityOf(building) >= bestPriority))
        {
            best = building;
            bestPriority = PriorityOf(building);
        }

        // A builder's own bench comes first only when the keeper put it above the scaffold.
        if (builder && best != null && WorkRules.BuilderBenchFirst(BenchPriority(), bestPriority) && BenchHasWork())
        {
            return null;
        }

        return best;
    }

    // The highest priority a scaffold still needing hands has (Normal unless one was put High): a busy helper looks no further when
    // nothing is above them. Read from the scaffolds standing, not the saved list alone (a High one taken down left its id behind), and
    // at most once a second for everyone.
    private static WorkPriority highestScaffold = WorkPriority.Normal;
    private static float highestScaffoldAt = float.NegativeInfinity;

    private static WorkPriority HighestScaffoldPriority()
    {
        IReadOnlyDictionary<string, WorkPriority> set = GameSession.Here.ScaffoldPriorities;
        if (set.Count == 0)
        {
            return WorkPriority.Normal;
        }

        if (Time.time - highestScaffoldAt < 1f && highestScaffoldAt <= Time.time)
        {
            return highestScaffold;
        }

        highestScaffoldAt = Time.time;
        highestScaffold = WorkPriority.Normal;
        foreach (BuildingObject standing in BuildingObject.Active)
        {
            if (standing != null && standing.Id != null && set.TryGetValue(standing.Id, out WorkPriority priority) && priority > highestScaffold
                && standing.TryGetComponent(out Construction site) && NeedsHands(site))
            {
                highestScaffold = priority;
                if (priority == WorkPriority.Now)
                {
                    break;
                }
            }
        }

        return highestScaffold;
    }

    private static bool NeedsHands(Construction site) => site != null && site.Paid && site.WorkLeft > 0f;

    /// <summary>
    /// The work they are seen doing now (its gesture, tool and sound): at a scaffold, anyone not a builder works as the first builder does,
    /// hammer in hand (the user, 2026-11-27: "NPC's are supposed to help set up buildings, but at most they just watch": a helper played
    /// their own job's work, a cook's stirring or nothing at all, beside the scaffold); else their own job's; null when not at work.
    /// </summary>
    private JobDefinition WorkJob
    {
        get
        {
            if (activity != ResidentActivity.Work)
            {
                return null;
            }

            IReadOnlyList<JobDefinition> builders = HomeLifeSettings.Current.Builders;
            return building != null && builders.Count > 0 && !ResidentBuilders.Builds(npc.Record) ? builders[0] : npc.Job;
        }
    }

    /// <summary>How many builders go to a scaffold with <paramref name="workLeft"/> seconds of hammering left: one to a flower bed, up to
    /// BuildersPerSite on a hall (three sent across the Haven to a few seconds' work only got in each other's way).</summary>
    public static int BuildersFor(float workLeft) => workLeft < 15f ? 1 : workLeft < 40f ? 2 : BuildersPerSite;

    // A scaffold they couldn't get to (no ground beside it), left alone a while.
    private Construction unreachable;
    private float unreachableUntil;
    private const float NearSiteMetres = 3f;

    private static int BuildersOn(Construction site, bool buildersOnly = false)
    {
        int count = 0;
        foreach (ResidentLife life in Living)
        {
            count += life.building == site && (!buildersOnly || ResidentBuilders.Builds(life.npc.Record)) ? 1 : 0;
        }

        return count;
    }

    // Beside the scaffold on the side nearest them, facing it.
    private Vector3 BuildSpot(Construction site, out Quaternion facingIt)
    {
        Vector3 centre = site.transform.position;
        Vector3 edge = site.TryGetComponent(out Collider box) && box.enabled ? box.ClosestPoint(transform.position) : centre;
        Vector3 outward = edge - centre;
        outward.y = 0f;
        if (outward.sqrMagnitude < 0.01f)
        {
            outward = transform.position - centre;
            outward.y = 0f;
        }

        outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.forward;
        facingIt = Quaternion.LookRotation(-outward);
        // Builders coming from one side stand along it, apart (by their seat), not all on one spot.
        Vector3 along = Vector3.Cross(Vector3.up, outward);
        return edge + outward * BuildSpotGap + along * workShift;
    }

    // One frame of hammering: false (and a new plan) once the scaffold stands or the work was taken from them.
    private bool Hammer()
    {
        if (!NeedsHands(building))
        {
            building = null;
            Decide(false, true);
            return false;
        }

        // Put beside it where there was no way there (no ground by a dock, a ledge): not hammering it from across the Haven.
        Vector3 edge = building.TryGetComponent(out Collider box) && box.enabled ? box.ClosestPoint(transform.position) : building.transform.position;
        Vector3 apart = edge - transform.position;
        apart.y = 0f;
        if (apart.sqrMagnitude > NearSiteMetres * NearSiteMetres)
        {
            unreachable = building;
            unreachableUntil = Time.time + 60f;
            building = null;
            Decide(false, true);
            return false;
        }

        // Only the game that keeps the Haven counts the work (co-op: a friend's copy shows them hammering).
        if (!HavenVisit.IsVisiting)
        {
            float hammered = Time.deltaTime * BuildRate(npc.Record) * ResidentBuilders.ShareOf(npc.Record);
            building.AddWork(hammered);
            // Their Construction grows with the work (ResidentTalents), counted a second's worth at a time: tiny sums each frame were lost
            // to a float holding thousands of experience.
            hammeredSince += hammered / Mathf.Max(0.01f, HomeLifeSettings.Current.BuilderWorkPerSecond);
            if (hammeredSince >= 1f)
            {
                ResidentTalents.Practise(npc.Record, PeopleSettings.Current.BuildingSkill, 1, hammeredSince * PeopleSettings.Current.BuildPracticePerSecond);
                hammeredSince = 0f;
            }
        }

        return true;
    }

    /// <summary>Seconds of hammering a builder puts in each second at home: HomeLifeSettings › Builder Work Per Second, their home's
    /// work bonus (HomeLife), so a good home makes a quicker builder, and their Construction (ResidentTalents).</summary>
    public static float BuildRate(ResidentRecord record) => WorkRate(record, PeopleSettings.Current.BuildingSkill);

    /// <summary>The same for work done with <paramref name="skill"/>: Woodcutting in a felling ring, Mining in a quarry.</summary>
    public static float WorkRate(ResidentRecord record, ProficiencyDefinition skill) =>
        HomeLifeSettings.Current.BuilderWorkPerSecond * WorkPace(record, skill);

    /// <summary>
    /// How quick their hands are at work with <paramref name="skill"/>, 1 being plain: what they are like that day (HomeLife.WorkBonus:
    /// home, meals, bruises, traits, marks, spirits), a cheering word, and their practice (ResidentTalents). The one rule for building
    /// and felling at home and away (bug hunt, 2026-11-25: away they went by practice alone, so a hungry or bruised Haven worked at full
    /// pace whenever the player was on a raid). Away, the home's own part reads 0: no house is loaded to look at (HomeLife.HomeBonus).
    /// </summary>
    public static float WorkPace(ResidentRecord record, ProficiencyDefinition skill) =>
        record == null ? 1f
            : Mathf.Max(0f, 1f + HomeLife.WorkBonus(record, skill) + SmallScenes.CheerOf(record.Resident)) * ResidentTalents.SpeedAt(record, skill);

    /// <summary>
    /// A knock at the door of the house they are asleep in (HouseDoor): they come out to the door and stand there a while for
    /// <paramref name="by"/>, talking to them at once when <paramref name="talk"/>; then they go back in. False when they
    /// aren't inside.
    /// </summary>
    public bool Wake(GameObject by, bool talk)
    {
        if (insideOf == null)
        {
            return false;
        }

        ComeOut();
        awakeUntil = Time.time + AwakeSeconds;
        arrived = true;
        if (talk && by != null && isActiveAndEnabled)
        {
            StartCoroutine(TalkTo(by));
        }

        return true;
    }

    // The next frame, once they stand at the door again: as if the player had spoken to them there.
    private System.Collections.IEnumerator TalkTo(GameObject by)
    {
        yield return null;
        Interactable speak = GetComponent<Interactable>();
        if (speak != null && insideOf == null && by != null && speak.TryBegin(by))
        {
            speak.End(InteractionResult.Completed);
        }
    }

    // In at the door: hidden and quiet until morning, the house's window lit (HearthSmoke reads HavenHomes.Indoors). The
    // quest marker over them stays, at the door: that is where to knock (HouseDoor).
    private void GoIn(BuildingObject house)
    {
        if (insideOf == house || house == null)
        {
            return;
        }

        ComeOut();
        insideOf = house;
        awakeUntil = -1f;
        HavenHomes.NoteIndoors(house, true);
        HouseDoor.For(house);
        ShowTool(null, 1f);
        if (emotes != null && emotes.IsPlaying)
        {
            emotes.Stop();
        }

        foreach (Renderer part in GetComponentsInChildren<Renderer>())
        {
            if (part.enabled && part.GetComponentInParent<QuestMarker>() == null)
            {
                part.enabled = false;
                hiddenRenderers.Add(part);
            }
        }

        foreach (Collider part in GetComponentsInChildren<Collider>())
        {
            if (part.enabled)
            {
                part.enabled = false;
                hiddenColliders.Add(part);
            }
        }

        foreach (Interactable part in GetComponents<Interactable>())
        {
            if (part.enabled)
            {
                part.enabled = false;
                hiddenParts.Add(part);
            }
        }

        if (animator != null && animator.enabled)
        {
            animator.enabled = false;
            hiddenParts.Add(animator);
        }

        if (agent != null && agent.enabled)
        {
            agent.enabled = false;
            hiddenParts.Add(agent);
        }
    }

    // Out of the door again: seen, spoken to, walking.
    private void ComeOut()
    {
        if (insideOf == null)
        {
            return;
        }

        BuildingObject house = insideOf;
        insideOf = null;
        HavenHomes.NoteIndoors(house, false);
        Vector3 door = house != null ? house.Door(out _) : transform.position;
        foreach (Renderer part in hiddenRenderers)
        {
            if (part != null)
            {
                part.enabled = true;
            }
        }

        foreach (Collider part in hiddenColliders)
        {
            if (part != null)
            {
                part.enabled = true;
            }
        }

        foreach (Behaviour part in hiddenParts)
        {
            if (part != null)
            {
                part.enabled = true;
            }
        }

        hiddenRenderers.Clear();
        hiddenColliders.Clear();
        hiddenParts.Clear();
        if (agent != null && agent.enabled && NavMesh.SamplePosition(door, out NavMeshHit hit, 3f, agent.areaMask))
        {
            agent.Warp(hit.position);
        }
        else if (agent == null)
        {
            transform.position = door;
        }

        arrived = false;
    }

    private static EmoteDefinition Pick(EmoteDefinition[] gestures) =>
        gestures != null && gestures.Length > 0 ? gestures[Random.Range(0, gestures.Length)] : null;
}
