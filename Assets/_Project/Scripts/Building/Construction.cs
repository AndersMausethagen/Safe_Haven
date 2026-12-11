using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A building's level and the work on it. A building placed from the build menu starts as a construction site: a
/// scaffold stands around it and the model rises out of the ground with every hammer blow while the player holds E
/// (its BuildingDefinition's Build Work in seconds; kinds with no work stand at once). Upgrading (the build menu's
/// "Upgrade or repair", or a station's Upgrade button) pays the next level's cost and puts the scaffold up again; the
/// finished level adds visible dressing (level 2: a stone plinth and lanterns, level 3: banners and a flower box) and
/// its bonuses (a faster, bigger station, more storage, renown). A ruin placed in the scene (Starts Ruined) waits dark
/// and sunken until the player pays and repairs it.
/// <para>
/// While the first construction or a repair runs, the building's own use (station, chest) is switched off. Work done
/// is kept when the player stops, and saved. Finishing pops the building, raises dust and, for a new building, the
/// Built game event (quests). How it looks (rising, scaffold, dressing, dust): <see cref="ConstructionLook"/>, with looks and
/// sounds in ConstructionSettings. Lives on every building prefab.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BuildingObject))]
[InAFriendsHaven(HavenUse.AsksTheHost, "hammering and upgrading wait for the host's yes (HavenVisit.BuildingNeedsAsking)")]
public sealed class Construction : MonoBehaviour, ISaveable, ISharedState, IStationMenuExtension
{
    [Tooltip("A ruin waiting to be repaired: dark, sunken and tilted until the player pays its cost and hammers it up.")]
    [SerializeField] private bool startsRuined;

    private BuildingObject building;
    private ConstructionLook look;
    private Damageable health;
    private bool shownBroken;
    private Interactable siteInteractable;
    private bool built;
    private float nextBlow;
    // Modules fitted from the Upgrade page (BuildingModules), in the order fitted; saved with the level.
    private readonly List<BuildingModuleDefinition> fitted = new List<BuildingModuleDefinition>();

    /// <summary>The modules fitted to this building (BuildingModules fits and removes them).</summary>
    public IReadOnlyList<BuildingModuleDefinition> Fitted => fitted;

    /// <summary>Raised when a module is fitted to or removed from any building.</summary>
    public static event Action<Construction> ModulesChanged;

    /// <summary>Fits <paramref name="module"/> (BuildingModules pays and checks). False when it is fitted already.</summary>
    internal bool AddModule(BuildingModuleDefinition module)
    {
        if (module == null || fitted.Contains(module))
        {
            return false;
        }

        fitted.Add(module);
        StationExtensions.Forget();
        Refresh();
        ModulesChanged?.Invoke(this);
        return true;
    }

    /// <summary>Puts the scaffold up to fit <paramref name="module"/> (BuildingModules pays and checks). False with a job under way already.</summary>
    internal bool BeginFitting(BuildingModuleDefinition module)
    {
        if (module == null || IsBuilding || IsFitting || fitted.Contains(module))
        {
            return false;
        }

        fitting = module;
        Work = 0f;
        Refresh();
        ModulesChanged?.Invoke(this);
        return true;
    }

    // The hammering is done: the module is fitted and counts from now (a Fit Module objective counts it here).
    private void FinishFitting(GameObject by)
    {
        BuildingModuleDefinition module = fitting;
        fitting = null;
        Work = 0f;
        AddModule(module);
        if (!Application.isPlaying)
        {
            return;
        }

        look.Celebrate();
        GameMessages.Post($"The {module.DisplayName} is fitted to the {Definition.DisplayName}: {module.Effect()}.", MessageKind.Gain);
        GameObject builder = by != null ? by : Player.Current != null ? Player.Current.gameObject : null;
        GameEvents.Raise(new GameEvent(GameEventKind.ModuleFitted, module, 1, builder, detail: Definition));
    }

    /// <summary>Takes <paramref name="module"/> off. False when it wasn't fitted.</summary>
    internal bool RemoveModule(BuildingModuleDefinition module)
    {
        if (!fitted.Remove(module))
        {
            return false;
        }

        StationExtensions.Forget();
        Refresh();
        ModulesChanged?.Invoke(this);
        return true;
    }

    /// <summary>Raised when work on a building is finished: built, repaired or upgraded.</summary>
    public static event Action<Construction> Finished;

    public BuildingDefinition Definition => building != null ? building.Definition : GetComponent<BuildingObject>().Definition;

    /// <summary>0 while it is first being built (or is a ruin), then 1 and up.</summary>
    public int Level { get; private set; } = 1;

    /// <summary>The level being worked towards; equal to Level when nothing is being built.</summary>
    public int Target { get; private set; } = 1;

    public float Work { get; private set; }
    public bool Paid { get; private set; } = true;
    public bool StartsRuined => startsRuined;
    public bool IsBuilding => Target > Level;

    /// <summary>The scaffold's own interaction (hammering it, or mending it once a repair is ordered), for hands that start it by script
    /// (the player's in the Keeper's view: PlayerKeeperWork). Null before the site is made.</summary>
    public Interactable Site => siteInteractable;

    /// <summary>True while it waits for hammering already paid for: a scaffold raised from the chests, or an ordered repair.</summary>
    public bool WantsHands => (IsBuilding || IsFitting) && Paid && !IsPlan || IsRepairing;
    public bool IsStanding => Level >= 1;

    /// <summary>
    /// The module being fitted (paid for or taken from store, its scaffold up), or null. Fitting is hammered like a tier (the research's
    /// decision 2): the module counts once the hammering is done; the station keeps working meanwhile. One job at a time: a tier or a module.
    /// </summary>
    public BuildingModuleDefinition Fitting => fitting;
    public bool IsFitting => fitting != null;
    private BuildingModuleDefinition fitting;

    /// <summary>
    /// Whether a defence (a trap, a ward totem, a watch post) does its work: it stands (not a scaffold or a ruin) and isn't broken
    /// down; being upgraded it goes on. The one rule for all three (review 2026-11-16: each had its own, and a broken trap still bit).
    /// </summary>
    public static bool DefenceWorks(Construction construction, Damageable health) =>
        (construction == null || construction.IsStanding) && (health == null || !health.IsBroken);
    public bool CanUpgrade => IsStanding && !IsBuilding && !IsFitting && Level < Definition.MaxLevel;
    public float WorkNeeded => !IsBuilding && IsFitting ? fitting.Work
        : Target <= 1 ? (Definition.BuildWork > 0f ? Definition.BuildWork : ConstructionSettings.Current.RepairWork)
        : Definition.UpgradeTo(Target)?.work ?? 0f;
    public float Share => WorkNeeded > 0f ? Mathf.Clamp01(Work / WorkNeeded) : 1f;

    public string SaveKey => "construction";

    bool ISharedState.IsShared => true;

    int ISharedState.SharedMark => unchecked((((((Level * 31 + Target) * 31 + Mathf.FloorToInt(Work)) * 2 + (Paid ? 1 : 0)) * 37 + ModuleMark()) * 41
        + (fitting != null ? fitting.Id.GetHashCode() : 0)) * 2 + (RepairOrdered ? 1 : 0));

    private int ModuleMark()
    {
        int mark = fitted.Count;
        foreach (BuildingModuleDefinition module in fitted)
        {
            mark = unchecked(mark * 31 + (module != null ? module.Id.GetHashCode() : 0));
        }

        return mark;
    }

    /// <summary>Adds the modules counting now to <paramref name="into"/>: fitted, standing, a Staffed one only while someone works here.</summary>
    public void AddCounting(List<BuildingModuleDefinition> into)
    {
        if (fitted.Count == 0 || !IsStanding)
        {
            return;
        }

        bool staffed = IsStaffed;
        foreach (BuildingModuleDefinition module in fitted)
        {
            if (module != null && (!module.Staffed || staffed))
            {
                into.Add(module);
            }
        }
    }

    /// <summary>
    /// True while someone works here: a station's worker, or for a building that isn't a station (the Purification Altar) a resident
    /// whose job's workplace is this kind of building. A Staffed module counts only then.
    /// </summary>
    public bool IsStaffed
    {
        get
        {
            if (TryGetComponent(out CraftingStation station))
            {
                return station.HasWorker;
            }

            // At work now (ResidentsOut.AtWork): paused alone was asked here, so a module counted as staffed with its worker on a foray.
            IHavenView here = GameSession.Here;
            ResidentDefinition along = ResidentsOut.Along;
            foreach (ResidentRecord record in here.Residents)
            {
                if (record.Job != null && record.Job.Workplace == Definition && ResidentsOut.AtWork(here, record, along))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The name with its level's title: "Sturdy Sawbench".</summary>
    public string Title => Level >= 2 && Definition.UpgradeTo(Level) != null ? $"{Definition.UpgradeTo(Level).title} {Definition.DisplayName}" : Definition.DisplayName;

    /// <summary>A bonus added up over every level reached (2 up to Level) and every module fitted (a Staffed one only while someone
    /// works here). A scaffold or a ruin gets nothing from its modules.</summary>
    public float Sum(Func<BuildingBonus, float> bonus)
    {
        float total = 0f;
        for (int level = 2; level <= Level; level++)
        {
            BuildingLevel upgrade = Definition.UpgradeTo(level);
            if (upgrade != null)
            {
                total += bonus(upgrade);
            }
        }

        if (fitted.Count > 0 && IsStanding)
        {
            bool staffed = IsStaffed;
            foreach (BuildingModuleDefinition module in fitted)
            {
                if (module != null && (!module.Staffed || staffed))
                {
                    total += bonus(module.Bonus);
                }
            }
        }

        return total;
    }

    // ----- Starting work -----

    /// <summary>A building just placed from the build menu (already paid for): a scaffold to hammer up.</summary>
    public void BeginBuilding()
    {
        Level = 0;
        Target = 1;
        Work = 0f;
        Paid = true;
        IsPlan = false;
        Refresh();
    }

    /// <summary>Plays its laying down: a knock and dust over its footprint (ConstructionLook.Laid). Only in Play; nothing changes.</summary>
    public void Laid()
    {
        if (Application.isPlaying && look != null)
        {
            look.Laid();
        }
    }

    /// <summary>
    /// A plan (the Keeper's view, Docs/ColonyModeResearch_2026-11-21.md §4.5): the scaffold laid out before its materials are home. It
    /// costs nothing yet; its materials are wanted at home (WantedAtHome), it is paid from the chests the moment they hold it all
    /// (BuildPlans), or when the player starts hammering it with what they carry, and then built like any scaffold.
    /// </summary>
    public void BeginPlan()
    {
        Level = 0;
        Target = 1;
        Work = 0f;
        Paid = false;
        IsPlan = true;
        Refresh();
        BuildPlans.NoteNow();
    }

    /// <summary>True for a plan whose materials aren't paid yet (BeginPlan).</summary>
    public bool IsPlan { get; private set; }

    /// <summary>Whether <paramref name="building"/> is only a plan (nothing of it stands: not attacked, mended or counted as built).</summary>
    public static bool IsPlanned(BuildingObject building) => building != null && building.TryGetComponent(out Construction construction) && construction.IsPlan;

    /// <summary>Pays a plan from <paramref name="pool"/> when it holds the whole cost; true when it is paid now.</summary>
    public bool TryPayPlan(MaterialPool pool)
    {
        if (!IsPlan || Paid || pool == null)
        {
            return false;
        }

        Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
        if (!pool.TrySpend(resources, items))
        {
            return false;
        }

        Paid = true;
        IsPlan = false;
        WholeAgain();
        Refresh();
        BuildPlans.NoteNow();
        return true;
    }

    // A plan paid for starts whole, whatever brushed it while it was only a mark on the ground.
    private void WholeAgain()
    {
        if (health != null && health.IsAlive && health.HealthFraction < 1f)
        {
            health.SetHealthFraction(1f);
        }
    }

    // ----- Repair (the user, 2026-11-30: "walking up to it, interacting with it and choose Repair ... not an instant action, but takes
    // time based on how damaged it is"; ordered from its menu, the Haven window or the Keeper's view, worked by the player or builders) -----

    /// <summary>A repair paid for and waiting for hands (saved): its scaffold stands, builders and the player hammer it whole.</summary>
    public bool RepairOrdered { get; private set; }

    // The share of its health the order paid for and not yet mended (saved with the order): harm taken after the order isn't mended for
    // free (the review of 2026-11-30: ordered at 99% before a breach, builders rebuilt it broken for a handful of wood).
    private float repairLeft;

    private bool Hurt => health != null && health.IsAlive && health.HealthFraction < 0.999f;

    /// <summary>True while an ordered repair still has work: hammering it mends it.</summary>
    public bool IsRepairing => RepairOrdered && IsStanding && !IsBuilding && !IsFitting && !IsPlan && Hurt && repairLeft > 0.0005f;

    /// <summary>True when it could be repaired: standing, damaged, nothing else under way and no repair ordered yet.</summary>
    public bool CanOrderRepair => !RepairOrdered && IsStanding && !IsBuilding && !IsFitting && !IsPlan && Hurt;

    // Broken with nothing ordered: its colliders are down, so its scaffold's box is what the player reaches to repair it (paid as the
    // hammering starts, as a ruin is).
    private bool OffersRepair => CanOrderRepair && health.IsBroken;

    private float FullRepairWork => ConstructionSettings.Current.FullRepairWork(Definition);

    /// <summary>The hammering a repair ordered now would need (its WorkLeft once ordered); 0 when none could be ordered. The walls mended at
    /// dawn count it ahead, for the builders left at home while the player is away (WallMending).</summary>
    public float RepairWorkIfOrdered => CanOrderRepair ? (1f - health.HealthFraction) * FullRepairWork : 0f;

    /// <summary>What repairing it costs now (BuildingRepairs: a share of its building cost, by how much is missing).</summary>
    public void RepairCost(out List<ResourceAmount> resources, out List<ItemAmount> items) =>
        BuildingRepairs.Cost(new[] { health }, BuildingRepairs.CurrentShare, out resources, out items);

    // Ordered by a standing rule (the walls mended at dawn: WallMending), whose one morning line said it: mended to the last without a
    // line of its own (saved with the order, ",r<share>q").
    private bool mendsQuietly;

    /// <summary>
    /// Pays for the repair from <paramref name="payer"/>'s materials and puts its scaffold up for the player and the builders. False (with a
    /// message) when it can't. Nothing is mended at once: the hammering mends it.
    /// </summary>
    public bool TryOrderRepair(GameObject payer, bool quiet = false) => OrderRepair(payer, null, quiet);

    /// <summary>
    /// Orders the repair paid from <paramref name="pool"/> alone (the dawn's rule pays from the chests, not the player's bag: WallMending),
    /// without a word, and mended to the last without its own "is mended" line. False when it needs none or the pool can't pay all of it.
    /// </summary>
    public bool TryOrderRepairFrom(MaterialPool pool) => pool != null && OrderRepair(null, pool, true);

    // One way an order is paid and put up, from the payer's materials or a pool given (then it ends quietly too).
    private bool OrderRepair(GameObject payer, MaterialPool from, bool quiet)
    {
        if (HavenVisit.BuildingNeedsAsking())
        {
            return false;
        }

        if (!CanOrderRepair)
        {
            if (!quiet)
            {
                GameMessages.Post(RepairOrdered ? $"The {Definition.DisplayName}'s repair is already ordered." : $"The {Definition.DisplayName} needs no repair now.", MessageKind.Warning);
            }

            return false;
        }

        RepairCost(out List<ResourceAmount> resources, out List<ItemAmount> items);
        MaterialPool pool = from ?? MaterialPool.For(payer);
        if (!pool.TrySpend(resources, items))
        {
            if (!quiet)
            {
                pool.CanAfford(resources, items, out string missing);
                GameMessages.Post($"Not enough to repair the {Definition.DisplayName}: {missing}", MessageKind.Warning);
            }

            return false;
        }

        RepairOrdered = true;
        repairLeft = 1f - health.HealthFraction;
        mendsQuietly = from != null;
        // Patch Up made it cheaper (BuildingRepairs.CurrentShare): counted as used.
        if (Techniques.Has(PerkTechnique.PatchUp))
        {
            Techniques.Used(PerkTechnique.PatchUp);
        }

        Refresh();
        if (!quiet)
        {
            GameMessages.Post($"Repair ordered: builders will mend the {Definition.DisplayName}, or hold {{key:Hammer}} at it yourself.");
        }

        return true;
    }

    /// <summary>The choice to repair it, for a menu (its own, the Haven window's, the Keeper's view); null when it needs none.</summary>
    public MenuAction RepairAction(GameObject user)
    {
        if (!CanOrderRepair || user == null)
        {
            return null;
        }

        RepairCost(out List<ResourceAmount> resources, out List<ItemAmount> items);
        bool affordable = MaterialPool.For(user).CanAfford(resources, items, out string missing);
        string costs = AmountText.Describe(resources) + (resources.Count > 0 && items.Count > 0 ? ", " : "") + AmountText.Describe(items);
        string state = health.IsBroken ? "Broken" : $"{Mathf.RoundToInt(health.HealthFraction * 100f)}%";
        string lacking = affordable ? "" : $"   <color={UIStyle.Hex(UIStyle.Current.Danger)}>{missing}</color>";
        return new MenuAction($"Repair the {Definition.DisplayName}", (costs.Length > 0 ? costs : "Free") + lacking, affordable && !HavenVisit.IsVisiting,
            () => TryOrderRepair(user))
        {
            Icon = "Hammer",
            Status = state,
        };
    }

    // Hammering that mends: <paramref name="seconds"/> of work heal its share of the whole repair; whole again, the repair is done, unless
    // the player is hammering it (their bar runs out the next frame and finishes it: OnSiteCompleted, as a scaffold's last blow is theirs).
    private float Mend(float seconds)
    {
        float left = RepairShareLeft * FullRepairWork;
        float used = Mathf.Min(seconds, left);
        if (used > 0f)
        {
            float share = used / FullRepairWork;
            repairLeft = Mathf.Max(0f, repairLeft - share);
            health.Heal(share * health.MaxHealth);
        }

        if (left - used <= 0.01f)
        {
            // The player hammering it ends it with their own last blow (OnSiteCompleted), at once.
            bool playerHammers = siteInteractable != null && siteInteractable.IsInUse && Player.IsPlayer(siteInteractable.Interactor);
            if (playerHammers)
            {
                siteInteractable.Complete();
            }
            else
            {
                FinishRepair();
            }
        }

        return used;
    }

    // What is still to mend of what was paid for: the order's share left, no more than is missing.
    private float RepairShareLeft => health != null ? Mathf.Min(repairLeft, 1f - health.HealthFraction) : 0f;

    private void FinishRepair()
    {
        // What was paid for, mended to the last: what it took after the order stays to be ordered again.
        if (health != null && health.IsAlive && repairLeft > 0f)
        {
            health.Heal(RepairShareLeft * health.MaxHealth);
        }

        bool quietly = mendsQuietly;
        RepairOrdered = false;
        repairLeft = 0f;
        mendsQuietly = false;
        Refresh();
        if (!Application.isPlaying)
        {
            return;
        }

        look.Celebrate();
        // A dawn's repairs were said once, in the morning's line (WallMending): seen and heard mended, not told of one by one.
        if (!quietly)
        {
            GameMessages.Post($"The {Definition.DisplayName} is mended.", MessageKind.Gain);
        }

        AudioSettingsDefinition sounds = AudioManager.Sounds;
        if (sounds != null)
        {
            AudioManager.Play(sounds.Repaired, transform.position);
        }
    }

    /// <summary>The cost of the work waiting to be paid: the next level's, or the building's own for a ruin.</summary>
    public void Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items)
    {
        int next = IsBuilding ? Target : Level + 1;
        if (next <= 1)
        {
            resources = Definition.ConstructionCost;
            items = Definition.ConstructionItems;
            return;
        }

        BuildingLevel level = Definition.UpgradeTo(next);
        resources = level != null ? level.essence : (IReadOnlyList<ResourceAmount>)Array.Empty<ResourceAmount>();
        items = level != null ? level.cost : new List<ItemAmount>();
    }

    /// <summary>A station's window is where the player sees what a higher tier would make, so the way up starts there too.</summary>
    public void AddActions(MenuPage page, GameObject user)
    {
        // Hurt: a repair ordered here, then hammered whole by the player or the builders.
        MenuAction repair = RepairAction(user);
        if (repair != null)
        {
            page.Add(repair);
        }

        bool modules = IsStanding && !IsBuilding && BuildingModules.TakesModules(Definition);
        if ((CanUpgrade || modules) && user != null && user.TryGetComponent(out BuildPlacer builder) && builder.AllowsChanges)
        {
            string label = CanUpgrade ? $"Upgrade to Tier {Tiers.ToRoman(Level + 1)}…" : "Upgrade: modules…";
            string detail = CanUpgrade ? (modules ? "The next tier, and the modules it can take" : "What the next tier costs and brings") : "Fit or remove modules";
            page.Add(new MenuAction(label, detail, true, () => ConstructionUpgradeOffer.Show(GetComponent<BuildingObject>(), user)));
        }
    }

    /// <summary>Pays for the next level and puts the scaffold up. False (with a message) when it can't.</summary>
    public bool TryOrderUpgrade(GameObject payer)
    {
        // A friend's Haven: their buildings go up a level with their yes.
        if (HavenVisit.BuildingNeedsAsking())
        {
            return false;
        }

        if (!CanUpgrade)
        {
            GameMessages.Post(IsBuilding ? "It is already being worked on."
                : IsFitting ? $"Finish fitting the {fitting.DisplayName} first: hold {{key:Hammer}} at the {Definition.DisplayName}."
                : $"The {Title} can't be improved further.", MessageKind.Warning);
            return false;
        }

        BuildingLevel wanted = Definition.UpgradeTo(Level + 1);
        if (!BuildingUnlocks.IsOpen(wanted))
        {
            GameMessages.Post(BuildingUnlocks.Missing(wanted), MessageKind.Warning);
            return false;
        }

        Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
        if (!MaterialPool.For(payer).TrySpend(resources, items))
        {
            MaterialPool.For(payer).CanAfford(resources, items, out string missing);
            GameMessages.Post($"Not enough for the upgrade: {missing}", MessageKind.Warning);
            return false;
        }

        Target = Level + 1;
        Work = 0f;
        Paid = true;
        Refresh();
        GameMessages.Post($"The scaffold is up. Hold {{key:Hammer}} at the {Definition.DisplayName} to build.");
        return true;
    }

    /// <summary>Whether the player can work now; a ruin not paid for yet needs its cost at hand.</summary>
    public bool CanWork(GameObject user, out string reason)
    {
        reason = null;
        if (!IsBuilding && !IsFitting && !IsRepairing && !OffersRepair)
        {
            reason = "Nothing to build here.";
            return false;
        }

        // A friend's scaffold is theirs to raise unless they said yes to building (as placing, moving and upgrading are): a guest
        // finished it unasked, and the host's game never heard it was done (homes, yards and Build objectives stayed behind).
        if (Player.IsPlayer(user) && HavenVisit.IsVisiting && !HavenVisit.MayBuild)
        {
            reason = HavenVisit.Refusal;
            return false;
        }

        // A friend's repairs are theirs to order and mend, in their game: hammered here, nothing came of it.
        if ((IsRepairing || OffersRepair) && HavenVisit.IsVisiting)
        {
            reason = "Repairs in a friend's Haven are theirs to see to.";
            return false;
        }

        // Broken with nothing ordered: the repair is paid as the hammering starts (OnSiteStarted).
        if (OffersRepair)
        {
            RepairCost(out List<ResourceAmount> owedResources, out List<ItemAmount> owedItems);
            if (!MaterialPool.For(user).CanAfford(owedResources, owedItems, out string lacking))
            {
                reason = $"Repairing it takes {AmountText.Describe(owedItems)}{(owedResources.Count > 0 ? ", " + AmountText.Describe(owedResources) : "")}. Missing {lacking}";
                return false;
            }

            return true;
        }

        if (Paid)
        {
            return true;
        }

        // A friend's plan is paid from their chests, in their game (BuildPlans): paying it from a guest's bag raced that payment.
        if (IsPlan && HavenVisit.IsVisiting)
        {
            reason = "Your friend's plan is paid from their chests: it can be built once it is paid.";
            return false;
        }

        Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
        if (!MaterialPool.For(user).CanAfford(resources, items, out string missing))
        {
            reason = $"{(IsPlan ? "Building" : "Repairing")} it takes {AmountText.Describe(items)}{(resources.Count > 0 ? ", " + AmountText.Describe(resources) : "")}. Missing {missing}";
            return false;
        }

        return true;
    }

    // ----- Unity -----

    private void Awake()
    {
        building = GetComponent<BuildingObject>();
        health = GetComponent<Damageable>();
        if (health != null)
        {
            health.HealthChanged += OnHealthChanged;
            health.Damaged += OnDamaged;
        }

        look = new ConstructionLook(this, building);

        if (startsRuined)
        {
            Level = 0;
            Target = 1;
            Paid = false;
        }

        CreateSite();
        look.BuildSite();
    }

    // How fast whoever is hammering works: 1 is the building's Build Work in seconds (OnSiteStarted).
    private float workSpeed = 1f;

    private void Start()
    {
        built = true;
        Refresh();
    }

    // Work added by builders this frame, shown in Update (ShowRise moves every part and tints every renderer).
    private bool riseDirty;

    private void Update()
    {
        look.Tick();
        if (riseDirty)
        {
            riseDirty = false;
            ShowRise();
        }

        if (siteInteractable == null || !siteInteractable.IsInUse)
        {
            return;
        }

        // Mending: the hammering heals it (Mend), and its bar is how whole it is.
        if (IsRepairing)
        {
            if (!HavenVisit.IsVisiting)
            {
                Mend(Time.deltaTime * workSpeed);
            }

            siteInteractable.Duration = siteInteractable.Elapsed + Mathf.Max(0f, WorkLeft) / workSpeed;
            if (Time.time >= nextBlow)
            {
                nextBlow = Time.time + ConstructionSettings.Current.BlowInterval;
                look.HammerBlow();
            }

            return;
        }

        if (!IsBuilding && !IsFitting)
        {
            return;
        }

        Work = Mathf.Min(WorkNeeded, Work + Time.deltaTime * workSpeed);
        // Builders hammering beside the player (ResidentLife: the Carpenter and Mason at home) add their own work (AddWork): the
        // player's bar is what is left at their own pace, so it shortens as the others help, as work adds up in Palworld.
        siteInteractable.Duration = siteInteractable.Elapsed + Mathf.Max(0f, WorkNeeded - Work) / workSpeed;
        ShowRise();
        if (Time.time >= nextBlow)
        {
            nextBlow = Time.time + ConstructionSettings.Current.BlowInterval;
            look.HammerBlow();
        }
    }

    // ----- Work -----

    private void OnSiteStarted()
    {
        // Broken with nothing ordered: walking up and holding the key orders the repair, paid now.
        if (OffersRepair && !TryOrderRepair(siteInteractable.Interactor, quiet: true))
        {
            siteInteractable.Complete();
            return;
        }

        if (IsRepairing)
        {
            workSpeed = siteInteractable.Interactor != null && siteInteractable.Interactor.TryGetComponent(out Combatant mender)
                ? Mathf.Max(0.25f, 1f + mender.Stats.Get(StatType.BuildSpeed))
                : 1f;
            siteInteractable.Duration = Mathf.Max(0.1f, WorkLeft / workSpeed);
            siteInteractable.ShownProgress = () => health != null ? health.HealthFraction : 1f;
            nextBlow = Time.time + 0.15f;
            return;
        }

        if (!Paid)
        {
            Cost(out IReadOnlyList<ResourceAmount> resources, out IReadOnlyList<ItemAmount> items);
            if (!MaterialPool.For(siteInteractable.Interactor).TrySpend(resources, items))
            {
                siteInteractable.Complete();
                return;
            }

            Paid = true;
            GameMessages.Post(IsPlan ? $"Building the {Definition.DisplayName}." : $"Repairing the {Definition.DisplayName}.");
            if (IsPlan)
            {
                IsPlan = false;
                WholeAgain();
                BuildPlans.NoteNow();
            }
        }

        // The Construction skill: a beginner hammers slower, a master faster.
        workSpeed = siteInteractable.Interactor != null && siteInteractable.Interactor.TryGetComponent(out Combatant builder)
            ? Mathf.Max(0.25f, 1f + builder.Stats.Get(StatType.BuildSpeed))
            : 1f;
        if (Player.IsPlayer(siteInteractable.Interactor) && Techniques.Has(PerkTechnique.RaiseInADay))
        {
            workSpeed *= TechniqueSettings.Current.RaiseSpeed;
            Techniques.Used(PerkTechnique.RaiseInADay);
        }
        siteInteractable.Duration = Mathf.Max(0.1f, (WorkNeeded - Work) / workSpeed);
        // Work is kept when the player stops (Work is never reset on Cancelled): the bar shows the building's share done, so
        // starting again carries on where it was left instead of filling from empty over the time that is left.
        siteInteractable.ShownProgress = () => Share;
        nextBlow = Time.time + 0.15f;
    }

    // Completed (not cancelled) and paid for means the hammering ran its time, which was set to the work left (OnSiteStarted);
    // the only early Complete is an unpaid start. Work counted in this Update can lag the interaction's own clock by a frame (no
    // set order between them), and Progress reads 0 here (End resets it first), so checking Work let a fast builder's last
    // frame end the hammering with nothing standing.
    private void OnSiteCompleted()
    {
        // A repair ends when it is whole (Mend); a bar run out a frame early finishes what little is left.
        if (RepairOrdered && !IsBuilding && !IsFitting)
        {
            if (!HavenVisit.IsVisiting)
            {
                FinishRepair();
            }

            return;
        }

        if (!Paid || (!IsBuilding && !IsFitting))
        {
            return;
        }

        Finish(siteInteractable.Interactor);
    }

    /// <summary>
    /// Work done on it by someone else (the Carpenter and Mason while the player raids: ResidentBuilders): adds seconds of
    /// hammering, finishing it when it is done. Returns the seconds it used. Nothing for a ruin not yet paid for.
    /// </summary>
    public float AddWork(float seconds)
    {
        // An ordered repair: their hammering mends it.
        if (IsRepairing && seconds > 0f)
        {
            float mended = Mend(seconds);
            if (Application.isPlaying && Time.time >= nextBlow)
            {
                nextBlow = Time.time + ConstructionSettings.Current.BlowInterval;
                look.HammerBlow();
            }

            return mended;
        }

        if ((!IsBuilding && !IsFitting) || !Paid || seconds <= 0f)
        {
            return 0f;
        }

        // The player hammering it finishes it themselves (their Construction practice, their last blow): helpers bring the work to its
        // end, never past it, and the player's shortened bar (Update) completes it the next frame.
        bool playerHammers = siteInteractable != null && siteInteractable.IsInUse && Player.IsPlayer(siteInteractable.Interactor);
        float used = Mathf.Min(seconds, WorkNeeded - Work);
        Work += used;
        if (!playerHammers && Work + 0.01f >= WorkNeeded)
        {
            FinishedByOthers = true;
            try
            {
                Finish();
            }
            finally
            {
                FinishedByOthers = false;
            }
        }
        else
        {
            // Shown once a frame however many hands are at it (Update), not once a builder.
            riseDirty = true;
            // A builder's blows are heard and seen too, not only the player's.
            if (Application.isPlaying && Time.time >= nextBlow)
            {
                nextBlow = Time.time + ConstructionSettings.Current.BlowInterval;
                look.HammerBlow();
            }
        }

        return used;
    }

    /// <summary>Seconds of hammering still needed to finish what is under way (0 when nothing is).</summary>
    public float WorkLeft => IsBuilding || IsFitting ? Mathf.Max(0f, WorkNeeded - Work)
        : IsRepairing ? Mathf.Max(0f, RepairShareLeft * FullRepairWork) : 0f;

    /// <summary>True while Finished is raised for work others did (ResidentBuilders): it trains nobody's Construction, as
    /// workers' orders train nobody's crafts. The player got full Construction practice for buildings finished while away.</summary>
    public bool FinishedByOthers { get; private set; }

    /// <summary>Ends the work at once (tests, editor tools, and when the hammering is done).</summary>
    public void Finish(GameObject by = null)
    {
        if (!IsBuilding)
        {
            if (IsFitting)
            {
                FinishFitting(by);
            }

            return;
        }

        bool first = Level == 0;
        Level = Target;
        Work = 0f;
        Refresh();
        if (!Application.isPlaying)
        {
            Finished?.Invoke(this);
            return;
        }

        // The keeper's priority was for this scaffold (WorkRules): a later upgrade starts Normal, not silently High.
        if (!HavenVisit.IsVisiting && building != null && GameSession.Home.ScaffoldPriority(building.Id) != WorkPriority.Normal)
        {
            GameSession.Home.SetScaffoldPriority(building.Id, WorkPriority.Normal);
        }

        look.Celebrate();
        GameMessages.Post(first ? $"The {Definition.DisplayName} stands!" : $"The {Title} is finished!", MessageKind.Gain);
        if (Place.AtHome)
        {
            HavenLog.Note(first ? $"The {Definition.DisplayName} was raised." : $"The {Title} was finished.", "Hammer", transform.position);
        }
        Teach(by, first ? Definition.TeachesRecipes : Definition.UpgradeTo(Level)?.teachesRecipes);
        if (!first)
        {
            // Before the Haven notes this tier (HavenProgress), so a module known already (another of the kind at this tier, a spare,
            // a quest) isn't announced again.
            BuildingModules.AnnounceLearned(Definition.UpgradeTo(Level)?.unlocksModules, null);
        }
        GameObject builder = by != null ? by : Player.Current != null ? Player.Current.gameObject : null;
        GameEvents.Raise(first ? new GameEvent(GameEventKind.Built, Definition, 1, builder) : new GameEvent(GameEventKind.Upgraded, Definition, Level, builder));
        MarkMilestone(first);

        Finished?.Invoke(this);
    }

    // A building raised or upgraded is a small milestone (HavenMilestones): the card of what it opened, the chronicle, a word from the people.
    // Only firsts: the first of a kind raised, the first of a kind to reach a tier (keyed in the chronicle, so a second house, a plan laid
    // beside it or a kind pulled down and raised again marks nothing). A save from before the keys: one already standing as far counts.
    private void MarkMilestone(bool first)
    {
        if (Definition == null || OtherStandsAt(first ? 1 : Level))
        {
            return;
        }

        string title = first ? $"The {Definition.DisplayName} stands" : $"The {Definition.DisplayName} at Tier {Tiers.ToRoman(Level)}";
        string said = first ? $"A {Definition.DisplayName} of our own" : $"The {Definition.DisplayName} made better";
        string key = first ? "raised:" + Definition.name : $"tier:{Definition.name}:{Level}";
        // Logged: the home log has its "was raised" line already (Finish).
        HavenMilestones.Mark(MilestoneSize.Minor, null, title, Definition.Description, said, HavenMilestones.BuildingPicture(Definition), key: key,
            logged: true);
    }

    // Another of this kind, finished (not a scaffold or a plan), standing at this level or above.
    private bool OtherStandsAt(int level)
    {
        foreach (BuildingObject other in BuildingObject.Active)
        {
            if (other != building && other.Definition == Definition && other.TryGetComponent(out Construction built) && built.IsStanding
                && built.Level >= level)
            {
                return true;
            }
        }

        return false;
    }

    private static void Teach(GameObject by, IEnumerable<RecipeDefinition> recipes)
    {
        GameObject learner = by != null ? by : Player.Current != null ? Player.Current.gameObject : null;
        if (recipes != null && learner != null && learner.TryGetComponent(out PlayerCrafting crafting))
        {
            crafting.Unlock(recipes);
        }
    }

    // ----- Looks -----

    private void OnDestroy()
    {
        if (health != null)
        {
            health.HealthChanged -= OnHealthChanged;
            health.Damaged -= OnDamaged;
        }
    }

    private static bool turningBack;

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTurningBack() => turningBack = false;

    // Hag's Knot (turnBackShare): a share of the harm comes back on whoever struck, never on the player's side. A blow turned back is
    // never turned again.
    private void OnDamaged(DamageInfo hit, DamageResult result)
    {
        if (turningBack || hit.Source == null || result.HealthLost <= 0f || !IsStanding)
        {
            return;
        }

        float share = Sum(bonus => bonus.turnBackShare);
        if (share <= 0f || !hit.Source.TryGetComponent(out Damageable striker) || !striker.IsAlive
            || FactionRelations.SideOf(hit.Source.gameObject)?.IsPlayerSide() == true)
        {
            return;
        }

        Vector3 at = striker.transform.position + Vector3.up;
        float back = result.HealthLost * share;
        try
        {
            turningBack = true;
            striker.ApplyDamage(new DamageInfo(GetComponent<Combatant>(), null, back, DamageType.Physical, false, at, at - transform.position, 0f, HitTechnique.None));
            ModuleCues.Fire(this, "A blow turned back on the striker", "Skull");
        }
        finally
        {
            turningBack = false;
        }
    }

    private float appliedHealthShare;

    /// <summary>Puts its health bonuses right again after something Haven-wide changed them (the walls braced: WallBracing).</summary>
    public void RefreshHealthBonus() => ApplyHealthShare();

    // Iron Bands (healthShare): more health while standing, kept as a share as it changes (Damageable keeps health's share of the most).
    // Changed only when the share does: taking it off and putting it back on every Refresh moved health each time.
    private void ApplyHealthShare()
    {
        // Hardwood bracing and mortared stone (WallBracing): the Haven's wooden or stone walls, every piece, once it is bought.
        float share = Sum(bonus => bonus.healthShare) + (IsStanding ? WallBracing.ShareFor(Definition, GameSession.Here) : 0f);
        if (Mathf.Approximately(share, appliedHealthShare) || health == null || !TryGetComponent(out Combatant fighter) || fighter.Stats == null)
        {
            return;
        }

        appliedHealthShare = share;
        fighter.Stats.RemoveModifiersFrom(this);
        if (share > 0f)
        {
            fighter.Stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierOp.Percent, share, this));
        }
    }

    private void OnHealthChanged(float current, float maximum)
    {
        bool broken = health.IsBroken;
        if (broken != shownBroken)
        {
            shownBroken = broken;
            // Broken while playing (not laid down so by a save): it comes down with a crash and a cloud of dust, and lies in ruins until
            // it is mended (the user, 2026-11-29: "it should break, make a sound and disappear").
            if (broken && built)
            {
                look.Collapse();
                AudioManager.Play(AudioManager.Sounds != null ? AudioManager.Sounds.DefaultDeathSound(TargetCategory.Structure) : null, transform.position);
            }

            Refresh();
        }

        // Made whole some other way (a plan paid, a cheat): the order is spent, or a later hurt would be mended unpaid. The player's own
        // hammering ends it with their last blow (OnSiteCompleted).
        // Never while it is being hammered: switched off under the player's hammer, the hammering was cancelled and the order never ended
        // (the review of 2026-11-30); their last blow ends it (Mend, OnSiteCompleted).
        bool inUse = siteInteractable != null && siteInteractable.IsInUse;
        if (RepairOrdered && health.HealthFraction >= 0.999f && !inUse)
        {
            RepairOrdered = false;
            repairLeft = 0f;
            mendsQuietly = false;
            Refresh();
        }
        // Its scaffold's box comes and goes with the work there is (a repair's health put back by a load after its order, a break).
        else if (!inUse && siteInteractable != null && siteInteractable.gameObject.activeSelf != (IsBuilding || IsFitting || IsRepairing || OffersRepair))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        if (building == null)
        {
            return;
        }

        bool rising = IsBuilding && Level == 0;
        // An ordered repair stands in scaffolding too, so it is seen from afar as work waiting.
        look.ShowScaffold(IsBuilding || IsFitting || IsRepairing);

        if (siteInteractable != null)
        {
            siteInteractable.gameObject.SetActive(IsBuilding || IsFitting || IsRepairing || OffersRepair);
        }

        foreach (Interactable own in GetComponents<Interactable>())
        {
            own.enabled = !IsBuilding;
        }

        if (TryGetComponent(out CraftingStation station))
        {
            station.Usable = IsStanding;
        }

        foreach (VisibilitySource light in GetComponentsInChildren<VisibilitySource>(true))
        {
            light.ExtraRadius = Sum(level => level.extraLight);
        }

        ApplyHealthShare();
        ModuleDressing.Show(this);

        ShowRise();
        look.Shade(rising ? Mathf.Lerp(ConstructionSettings.Current.RuinShade, 1f, Share) : shownBroken ? ConstructionSettings.Current.RuinShade : 1f);
        ShowSolid(!(shownBroken && !IsBuilding));
        // A broken wall stops no one: the way through it opens.
        if (Definition.PlaceInLines && TryGetComponent(out UnityEngine.AI.NavMeshObstacle wall))
        {
            wall.enabled = !shownBroken;
        }

        look.ShowLevels(Level, Definition.MaxLevel, built);
    }

    // Broken, it lies sunk and leaning like a ruin, nearly gone; mended, it stands again.
    private void ShowRise()
    {
        bool fallen = shownBroken && !IsBuilding;
        // Sunk deep (a ruin's lean sinks it less), so little of it shows.
        look.ShowRise(IsBuilding && Level == 0 || fallen, fallen ? ConstructionSettings.Current.FallenShare : Share, startsRuined && !fallen);
    }

    // The colliders it stood with, switched off while it lies broken: a ruin sunk into the ground no longer blocks as the whole building did
    // (as a felled tree's or a gathered rock's no longer does). Its scaffold's and triggers are left be.
    private readonly List<Collider> standingColliders = new List<Collider>();
    private bool collidersDown;

    private void ShowSolid(bool solid)
    {
        if (solid == !collidersDown)
        {
            return;
        }

        if (!solid)
        {
            standingColliders.Clear();
            foreach (Collider part in GetComponentsInChildren<Collider>())
            {
                if (part.enabled && !part.isTrigger && (siteInteractable == null || !part.transform.IsChildOf(siteInteractable.transform)))
                {
                    standingColliders.Add(part);
                    part.enabled = false;
                }
            }
        }
        else
        {
            foreach (Collider part in standingColliders)
            {
                if (part != null)
                {
                    part.enabled = true;
                }
            }

            standingColliders.Clear();
        }

        collidersDown = !solid;
    }

    private void CreateSite()
    {
        Bounds bounds = building.LocalBounds;
        var site = new GameObject(Definition != null ? Definition.DisplayName : "Construction Site");
        site.transform.SetParent(transform, false);
        var trigger = site.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = bounds.center;
        trigger.size = bounds.size + new Vector3(0.6f, 0f, 0.6f);
        site.AddComponent<ConstructionSite>().Owner = this;
        siteInteractable = site.AddComponent<Interactable>();
        // Reach from the edge of the site's box (ConstructionSite is its interaction shape).
        siteInteractable.Configure(InteractionAnimation.Hammer, 1f, 2.2f, false);
        siteInteractable.Started.AddListener(OnSiteStarted);
        siteInteractable.Completed.AddListener(OnSiteCompleted);
        site.SetActive(false);
    }

    // ----- Saving -----

    // "Level,Target,Work,Paid" and, with modules fitted, ",<their ids joined by |>", and with one being fitted, ",<its id>" after that (the
    // fitted part may be empty), and with a repair ordered, ",r" after that (both parts before it may be empty), ending in "q" when a
    // standing rule ordered it to be mended quietly: a building without modules or a repair saves as it always did.
    public string CaptureState()
    {
        // Paid: 1, a plan waiting for its materials: 2 (older saves read either as before).
        string state = string.Join(",", Level, Target, Work.ToString(System.Globalization.CultureInfo.InvariantCulture), Paid ? 1 : IsPlan ? 2 : 0);
        string ids = string.Join("|", fitted.ConvertAll(module => module != null ? module.Id : ""));
        if (RepairOrdered)
        {
            return state + "," + ids + "," + (fitting != null ? fitting.Id : "") + ",r" + repairLeft.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)
                + (mendsQuietly ? "q" : "");
        }

        return fitting != null ? state + "," + ids + "," + fitting.Id : fitted.Count == 0 ? state : state + "," + ids;
    }

    public void RestoreState(string state)
    {
        string[] parts = string.IsNullOrEmpty(state) ? Array.Empty<string>() : state.Split(',');
        if (parts.Length < 4)
        {
            return;
        }

        Level = int.Parse(parts[0]);
        Target = Mathf.Max(Level, int.Parse(parts[1]));
        Work = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
        Paid = parts[3] == "1";
        IsPlan = parts[3] == "2";
        // ",r<share paid and not yet mended>" (a bare ",r": all of it), and "q" after it for one a standing rule ordered (WallMending).
        RepairOrdered = parts.Length >= 7 && parts[6].StartsWith("r");
        mendsQuietly = RepairOrdered && parts[6].EndsWith("q");
        string paidShare = !RepairOrdered ? "" : parts[6].Substring(1, parts[6].Length - (mendsQuietly ? 2 : 1));
        repairLeft = !RepairOrdered ? 0f
            : paidShare.Length > 0 && float.TryParse(paidShare, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float left)
                ? Mathf.Clamp01(left) : 1f;
        fitted.Clear();
        fitting = parts.Length >= 6 && !string.IsNullOrEmpty(parts[5]) && ContentDatabase.Current != null ? ContentDatabase.Current.FindModule(parts[5]) : null;
        if (parts.Length >= 5 && !string.IsNullOrEmpty(parts[4]))
        {
            ContentDatabase content = ContentDatabase.Current;
            foreach (string id in parts[4].Split('|'))
            {
                BuildingModuleDefinition module = content != null ? content.FindModule(id) : null;
                if (module != null && !fitted.Contains(module))
                {
                    fitted.Add(module);
                }
            }

            StationExtensions.Forget();
        }

        Refresh();
    }
}
