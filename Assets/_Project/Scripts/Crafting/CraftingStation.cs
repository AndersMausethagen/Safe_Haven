using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where a recipe is made. Values are serialized as numbers, so add new stations at the end and never renumber. The
/// identifiers are kept from earlier builds; the names players and designers see come from InspectorName and DisplayName
/// (GDD §14.2: Construction Table, Furnace, Forge, Cauldron...).
/// </summary>
public enum CraftingStationType
{
    /// <summary>Crafted anywhere, by hand.</summary>
    [InspectorName("By Hand")] None = 0,
    /// <summary>Basic gear, utilities and stone work; repairs gear.</summary>
    [InspectorName("Workshop")] Workbench = 1,
    /// <summary>The old Furnace. Nothing is made here now: ingots are smelted at the Smithy.</summary>
    [InspectorName("Furnace (old)")] Smelter = 2,
    /// <summary>Smelts ore into ingots and works metal into tools, weapons and armor.</summary>
    [InspectorName("Smithy")] Anvil = 3,
    /// <summary>Potions and brews (GDD Kitchen / Cauldron).</summary>
    [InspectorName("Cauldron")] AlchemyTable = 4,
    /// <summary>The Tailor's Shop: cloth, leather goods and packs. The identifier is kept from the old loom.</summary>
    [InspectorName("Tailor's Shop")] Loom = 5,
    /// <summary>Simple cooking: berries and water into meals (GDD Campfire).</summary>
    [InspectorName("Campfire")] Campfire = 6,
    /// <summary>Wood into planks, shields and bows.</summary>
    [InspectorName("Woodcutter's Lodge")] Sawbench = 7,
    /// <summary>The repaired portal: Portal Sparks from Life Orbs.</summary>
    [InspectorName("Portal")] Portal = 8,
    /// <summary>Proper cooking: meals with lasting bonuses (GDD Kitchen / Cauldron).</summary>
    [InspectorName("Kitchen")] Kitchen = 9,
    /// <summary>The Hunter's Lodge: hides into leather, bows and arrows. The identifier is kept from the old tanning rack.</summary>
    [InspectorName("Hunter's Lodge")] Tannery = 10,
    /// <summary>Crops: a seed crop goes in, grows while watered (slower dry, never dead: Fields), even during raids, and waits to be harvested (GDD Farm Plot).</summary>
    [InspectorName("Farm Plot")] Farm = 11,
    /// <summary>Bees turn flowers and berries into honey.</summary>
    [InspectorName("Beehive")] Beehive = 12,
    [InspectorName("Wainwright's Yard")] Wainwright = 13,
    /// <summary>Nets, lines and traps set from a pier: fish brought in while you are about other things (the Fisher's workplace).</summary>
    [InspectorName("Dock")] Dock = 14,
}

public static class CraftingStationTypes
{
    public static string DisplayName(this CraftingStationType type)
    {
        switch (type)
        {
            case CraftingStationType.None:
                return "By hand";
            case CraftingStationType.Workbench:
                return "Workshop";
            case CraftingStationType.Smelter:
                return "Smithy";
            case CraftingStationType.Anvil:
                return "Smithy";
            case CraftingStationType.AlchemyTable:
                return "Cauldron";
            case CraftingStationType.Tannery:
                return "Hunter's Lodge";
            case CraftingStationType.Loom:
                return "Tailor's Shop";
            case CraftingStationType.Sawbench:
                return "Woodcutter's Lodge";
            case CraftingStationType.Farm:
                return "Farm Plot";
            case CraftingStationType.Wainwright:
                return "Wainwright's Yard";
            case CraftingStationType.Dock:
                return "Dock";
            default:
                return type.ToString();
        }
    }

    /// <summary>The name with "a" or "an" in front, e.g. "an Anvil", for sentences shown to the player.</summary>
    public static string WithArticle(this CraftingStationType type)
    {
        string name = type.DisplayName();
        return ("AEIOU".IndexOf(char.ToUpperInvariant(name[0])) >= 0 ? "an " : "a ") + name;
    }
}

/// <summary>
/// Adds actions to a crafting station's menu, above its recipes: the Construction Table's "Repair gear", the portal's
/// "Plan a raid". Put the component on the same object as the CraftingStation.
/// </summary>
public interface IStationMenuExtension
{
    void AddActions(MenuPage page, GameObject user);
}

/// <summary>
/// Makes a building a crafting station of one kind. Using it opens the StationWindow (or, in a scene without one, the
/// text menu StationMenu): the recipes known for this
/// station, its queue and its output slot. Crafts are queued and worked on over time, even while the player is away or in
/// a raid (StationQueue, kept in SettlementState). A station can be switched off (Usable = false), as the portal is
/// until it is repaired.
/// <para>
/// Where it belongs: on a station building prefab next to an Interactable that doesn't deactivate (BuildingPrefabBuilder
/// adds both). Its queue is found by the SaveableEntity id, or by Station Id when set (the portal has no SaveableEntity).
/// Output size and queue length come from the BuildingDefinition.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[InAFriendsHaven(HavenUse.ItsChoicesDecide, "a visitor browses; starting, cancelling and collecting the host's jobs are the host's (StationCrafting)")]
public sealed class CraftingStation : MonoBehaviour
{
    public const int DefaultOutputCapacity = 10;
    public const int DefaultQueueLength = 5;

    private static readonly List<CraftingStation> active = new List<CraftingStation>();

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => active.Clear();

    [SerializeField] private CraftingStationType type = CraftingStationType.Workbench;
    [Tooltip("Fixed id for the station's queue in saves. Leave empty to use the SaveableEntity id.")]
    [SerializeField] private string stationId;
    [Tooltip("The menu closes when the player walks further than this from the station, in meters.")]
    [SerializeField, Min(1f)] private float menuRange = 6f;
    [Tooltip("Using it opens its window. Off when something beside it owns the interaction and calls Open Menu itself (the portal at home).")]
    [SerializeField] private bool opensWhenUsed = true;

    private Collider[] colliders;
    private Interactable interactable;
    private BuildingObject building;
    private SaveableEntity saveable;
    private Damageable health;
    private bool usable = true;

    public static IReadOnlyList<CraftingStation> Active => active;
    public CraftingStationType Type => type;

    /// <summary>False while the station can't be used yet, such as an unrepaired portal.</summary>
    public bool Usable
    {
        get => usable && !IsBroken;
        set => usable = value;
    }

    private bool IsBroken => health != null && health.IsBroken;

    /// <summary>The key of the station's queue in WorkshopState.</summary>
    public string Id
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(stationId))
            {
                return stationId;
            }

            return saveable != null && !string.IsNullOrEmpty(saveable.Id) ? saveable.Id : type + "@" + gameObject.name;
        }
    }

    public int OutputCapacity => (building != null && building.Definition != null ? building.Definition.OutputCapacity : DefaultOutputCapacity)
        + Mathf.RoundToInt(Upgrades(level => level.extraOutput)) + Mathf.RoundToInt(Extensions(extension => extension.extraOutput));
    public int QueueLength => (building != null && building.Definition != null ? building.Definition.QueueLength : DefaultQueueLength)
        + RestockAhead;

    /// <summary>Crafts' worth its worker restocks ahead (StationQueue.RestockAhead): its upgrades', modules' and extensions' extra queue.</summary>
    public int RestockAhead => Mathf.RoundToInt(Upgrades(level => level.extraQueue)) + Mathf.RoundToInt(Extensions(extension => extension.extraQueue));

    // What the extensions standing by it add (a tool rack's queue, a log rack's output).
    private float Extensions(System.Func<ExtensionBonus, float> bonus) => building != null ? StationExtensions.Bonus(building, bonus) : 0f;

    /// <summary>How fast it works with its worker at it: <see cref="OwnSpeed"/> and <see cref="WorkerAdds"/>.</summary>
    public float Speed => (OwnSpeed + WorkerAdds) * (type == CraftingStationType.Farm ? Fields.GrowthFactor(GameSession.Here.Workshops.Find(Id)) : 1f);

    /// <summary>How fast it works on its own (Palworld's work speed, Docs/ColonyModeResearch_2026-11-21.md): WorkerSettings › Unattended
    /// Speed, plus its upgrades, a horse at work beside it (HorseJobs), its yard's role (Yards) and its extensions (StationExtensions).</summary>
    public float OwnSpeed => OwnSpeedWith(HorseJobs.SpeedBonusFor(this));

    private float OwnSpeedWith(float horse) =>
        WorkerSettings.Current.UnattendedFor(type) + Upgrades(level => level.craftSpeed) + horse
        + (building != null ? Yards.StationSpeed(building) + StationExtensions.Bonus(building, extension => extension.craftSpeed) : 0f);

    /// <summary>What its worker adds while they stand at it: WorkerSettings › Worker Speed, a bed of their own (BedSpeedBonus), a good
    /// home (HomeLife), their worker gear, all times their rank (SettlementState.WorkerSpeed). 0 with no worker.</summary>
    public float WorkerAdds => WorkerAddsFor(Worker) + WorkerCheerFor(Worker);

    // A small scene's cheer (SmallScenes), a share of a worker's own speed, times their rank as the rest is; kept apart so it isn't
    // carried through a raid.
    private float WorkerCheerFor(ResidentRecord worker) =>
        worker == null ? 0f : SmallScenes.CheerOf(worker.Resident) * WorkerSettings.Current.WorkerSpeed * GameSession.Here.WorkerSpeed(Id, type);

    private float WorkerAddsFor(ResidentRecord worker)
    {
        if (worker == null)
        {
            return 0f;
        }

        float own = WorkerSettings.Current.WorkerSpeed + (GameSession.Here.HasBed(worker) ? BedSpeedBonus : 0f) + HomeLife.WorkBonus(worker)
            + (worker.WorkGear != null ? worker.WorkGear.WorkerSpeed : 0f);
        return own * GameSession.Here.WorkerSpeed(Id, type);
    }

    /// <summary>Whether its worker is at it: at work at this building at home (not fetching, building or away from it). True where
    /// their body isn't in the scene (a friend's copy, a load still settling): the work isn't held up for want of a body.</summary>
    public bool WorkerIsHere => WorkerIsHereFor(Worker);

    private bool WorkerIsHereFor(ResidentRecord worker)
    {
        if (worker == null)
        {
            return false;
        }

        ResidentLife life = ResidentLife.Of(worker.Resident);
        return life == null || life.WorksAt(building);
    }

    // The player standing at it, in the game that keeps the Haven (Palworld's player working the bench): their work adds too.
    private bool PlayerIsHere
    {
        get
        {
            Player player = Player.Current;
            if (player == null || !Place.AtHome)
            {
                return false;
            }

            // Not the prologue's camp, where no portal stands: its stations are ticked as the Haven away (StationQueue.Tick).
            if (HomePortal.Current == null)
            {
                return false;
            }

            Vector3 apart = player.transform.position - transform.position;
            apart.y = 0f;
            return apart.sqrMagnitude <= WorkerSettings.Current.PlayerReach * WorkerSettings.Current.PlayerReach;
        }
    }


    /// <summary>And this much more when they have a bed of their own. They work without one.</summary>
    public const float BedSpeedBonus = 0.25f;

    /// <summary>True when a resident's job has this building as its workplace.</summary>
    public bool HasWorker => Worker != null;

    /// <summary>
    /// The resident who works here: whose job has this kind of building as its workplace and who works at this one (the one
    /// nearest their home, HavenHomes), or anywhere of its kind before that is known. Null when nobody does: a second Smithy
    /// with no smith of its own runs at the plain speed.
    /// </summary>
    public ResidentRecord Worker
    {
        get
        {
            if (building == null || building.Definition == null)
            {
                return null;
            }

            // The one rule (SettlementState.WorkerAt by station): its speed and its worker's learning ask the same.
            return GameSession.Here.WorkerAt(Id, type);
        }
    }

    /// <summary>The station's queue and output slot, created on first use.</summary>
    public StationQueue Queue
    {
        get
        {
            // What this game sees standing: the queue of the station here, made on first look (so the settlement itself, not the view).
            StationQueue queue = GameSession.HereItself.Workshops.GetOrCreate(Id, type, OutputCapacity, QueueLength);
            if (queue != null)
            {
                // The building's own speed, and what its worker adds while at it (their rank in it, their bed, home and gear).
                ResidentRecord worker = Worker;
                float horse = HorseJobs.SpeedBonusFor(this);
                queue.SpeedMultiplier = OwnSpeedWith(horse);
                queue.WorkerSpeed = WorkerAddsFor(worker);
                queue.WorkerCheer = WorkerCheerFor(worker);
                queue.WorkerHere = WorkerIsHereFor(worker);
                queue.HorseHelps = horse > 0f;
                queue.RestockAhead = RestockAhead;
                queue.PlayerSpeed = WorkerSettings.Current.PlayerSpeedFor(type);
                queue.PlayerHere = PlayerIsHere;
                queue.Tier = Tier;
                queue.Modules = TryGetComponent(out Construction fittedTo) ? fittedTo.Fitted : System.Array.Empty<BuildingModuleDefinition>();
                // Kept on the queue so its worker's luck holds during raids, when no station is loaded. Modules add to the extensions'
                // luck, the two together at most BuildingModules.MostLuck (never less than the extensions alone gave).
                float placed = Extensions(extension => extension.extraChance);
                queue.ExtraChance = Mathf.Max(placed, Mathf.Min(BuildingModules.MostLuck, placed + Upgrades(level => level.extraChance)));
                queue.OutputSlots = 1 + Mathf.RoundToInt(Upgrades(level => level.extraOutputSlots));
                queue.FineChance = Mathf.Min(BuildingModules.MostLuck, Upgrades(level => level.fineChance));
            }

            return queue;
        }
    }

    /// <summary>What it can make: its building's level, or no limit for a station that isn't one.</summary>
    public int Tier => TryGetComponent(out Construction construction) ? Mathf.Max(1, construction.Level) : Tiers.Max;

    private float Upgrades(System.Func<BuildingBonus, float> bonus) =>
        TryGetComponent(out Construction construction) ? construction.Sum(bonus) : 0f;

    private void Awake()
    {
        // A field shows its crop growing and its soil watered (Fields).
        if (type == CraftingStationType.Farm && !TryGetComponent(out FarmPlotLook _))
        {
            gameObject.AddComponent<FarmPlotLook>();
        }

        colliders = GetComponentsInChildren<Collider>();
        interactable = GetComponent<Interactable>();
        building = GetComponent<BuildingObject>();
        saveable = GetComponent<SaveableEntity>();
        health = GetComponent<Damageable>();
    }

    private void OnEnable()
    {
        active.Add(this);
        if (interactable != null && opensWhenUsed)
        {
            interactable.Completed.AddListener(OnUsed);
        }
    }

    private void OnDisable()
    {
        active.Remove(this);
        if (interactable != null)
        {
            interactable.Completed.RemoveListener(OnUsed);
        }
    }

    private void OnUsed()
    {
        if (IsBroken)
        {
            GameMessages.Post("It's broken. Mend it at the portal (Mend one by one, or the whole clearing).", MessageKind.Warning);
        }
        else if (Usable)
        {
            WaterByHand(interactable.Interactor);
            OpenMenu(interactable.Interactor);
        }
    }

    // When a dry field may say so again (WaterByHand).
    private float nextDryHint;

    // A field used in person with water in the bag is watered (Fields): the tending is the visit, no extra button.
    private void WaterByHand(GameObject user)
    {
        if (type != CraftingStationType.Farm || !Player.IsPlayer(user) || !Place.AtHome || !user.TryGetComponent(out ItemInventory bag))
        {
            return;
        }

        if (Fields.TryWaterFrom(bag.Container, Queue, FarmSettings.Current, out string why))
        {
            GameMessages.Post($"You water the {(building != null && building.Definition != null ? building.Definition.DisplayName : "plot")}.", MessageKind.Gain);
        }
        else if (why != null && Time.time >= nextDryHint)
        {
            nextDryHint = Time.time + 120f;
            GameMessages.Post(why);
        }
    }

    public void OpenMenu(GameObject user)
    {
        if (user == null)
        {
            return;
        }

        // Cooking at a fire is done sitting by it; walking away stands them up.
        if (type == CraftingStationType.Campfire)
        {
            CharacterGestures.Play(user.transform, CharacterCatalog.Current.SitAtFire);
        }

        StationWindow stationWindow = UIStateManager.Current != null ? UIStateManager.Current.Find<StationWindow>(UIWindowId.Station) : null;
        if (stationWindow != null)
        {
            // Pages such as the repair list come back here with "Back to the ..."; the station window replaces them.
            if (ActionMenuWindow.Current != null && ActionMenuWindow.Current.IsOpen)
            {
                ActionMenuWindow.Current.Close();
            }

            stationWindow.Open(this, user, menuRange);
        }
        else if (ActionMenuWindow.Current != null)
        {
            ActionMenuWindow.Current.Open(() => StationMenu.Build(this, user), user, transform, menuRange);
        }
    }

    /// <summary>
    /// The station's window from the Keeper's view: no walking over, no sitting down at a fire, no distance to close it; queue and
    /// watch only (StationWindow's from-afar mode). False where the game has no station window (the text menu needs the player there).
    /// </summary>
    public bool OpenFromAfar(GameObject user)
    {
        StationWindow stationWindow = UIStateManager.Current != null ? UIStateManager.Current.Find<StationWindow>(UIWindowId.Station) : null;
        if (user == null || stationWindow == null)
        {
            return false;
        }

        if (ActionMenuWindow.Current != null && ActionMenuWindow.Current.IsOpen)
        {
            ActionMenuWindow.Current.Close();
        }

        stationWindow.Open(this, user, float.PositiveInfinity, afar: true);
        return true;
    }

    /// <summary>True when a station of the kind is within range of the position. Hand crafting is possible anywhere.</summary>
    public static bool IsNear(Vector3 position, CraftingStationType type, float range)
    {
        if (type == CraftingStationType.None)
        {
            return true;
        }

        foreach (CraftingStation station in active)
        {
            if (station.type == type && station.Usable && station.HorizontalDistance(position) <= range)
            {
                return true;
            }
        }

        return false;
    }

    // Measured to the station's nearest edge, so a wide station is reachable from any side.
    private float HorizontalDistance(Vector3 position)
    {
        Vector3 nearest = transform.position;
        float best = float.MaxValue;
        foreach (Collider candidate in colliders)
        {
            if (candidate == null || !candidate.enabled)
            {
                continue;
            }

            Vector3 point = HitDetector.NearestPoint(candidate, position);
            float distance = (point - position).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                nearest = point;
            }
        }

        Vector3 offset = nearest - position;
        offset.y = 0f;
        return offset.magnitude;
    }
}
