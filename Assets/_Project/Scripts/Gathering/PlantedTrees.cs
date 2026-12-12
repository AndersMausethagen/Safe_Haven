using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Saplings planted at home, on the Haven's terrain: each grows over a few in-game days from a hand's height into a tree,
/// and comes down like any other. A planted tree is one of the terrain's own painted trees (added to its runtime copy,
/// after the trees it was made with), so the terrain draws it, and TerrainTreeFelling's stand-ins near the player make it
/// workable: broken down by hand while it is small, felled with an axe once grown. Nothing runs per tree: every few
/// seconds the sizes are worked out from the in-game day (SettlementState.DaysPassed and the hour) and the few that have
/// grown are set, with no distance checks. Saved with the Haven (ISaveable): where each stands, what it becomes, when it
/// was planted. One that comes down is gone (plant another). On the terrain beside its SaveableEntity and TerrainTreeMemory.
/// In a world of several lands each terrain keeps its own: CanPlantAt and TryPlantAt find the one under a spot.
/// <para>Planted mid-play (by the player, a resident replanting a ring, or a friend's game), a sapling first stands as an object of its
/// own (the prototype's look and trunk, nothing else), and joins the terrain behind the loading screen the next time the place
/// loads: a tree added to the terrain in play rebuilt all its trees in every camera (Add).</para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Terrain))]
public sealed class PlantedTrees : MonoBehaviour, ISaveable
{
    private const float TickSeconds = 4f;

    [Serializable]
    private sealed class Planted
    {
        public Vector3 position;
        public float rotation;
        public string prototype;
        public float plantedDay;
        public float growDays;
        public float startScale;
        public float fullScale;
        [NonSerialized] public int index = -1;
        // Planted mid-play: drawn by an object of its own until the place next loads (see Add), worked through a proxy near the
        // player as the terrain's trees are (broken down by hand while small, felled once grown).
        [NonSerialized] public GameObject standIn;
        [NonSerialized] public GameObject source;
        [NonSerialized] public GameObject proxy;
        [NonSerialized] public bool proxySmall;
    }

    [Serializable]
    private sealed class State
    {
        public List<Planted> trees = new List<Planted>();
    }

    private readonly List<Planted> planted = new List<Planted>();
    private Terrain terrain;
    private TerrainTreeFelling felling;
    private int baseCount = -1;
    private float nextTick;

    private static readonly List<PlantedTrees> loaded = new List<PlantedTrees>();

    /// <summary>Whether a sapling takes root anywhere in the loaded place: at home, and nowhere else.</summary>
    public static bool Anywhere => loaded.Count > 0;

    /// <summary>The planted trees of the land under <paramref name="at"/>, or null off the land and away from home.</summary>
    public static PlantedTrees At(Vector3 at)
    {
        foreach (PlantedTrees each in loaded)
        {
            if (each != null && each.Near(at, 0f))
            {
                return each;
            }
        }

        return null;
    }

    /// <summary>Whether a sapling would take root at <paramref name="at"/>, with why not (<see cref="CanPlant(Vector3, SaplingDefinition, out string)"/>).</summary>
    public static bool CanPlantAt(Vector3 at, SaplingDefinition sapling, out string problem)
    {
        PlantedTrees land = At(at);
        problem = OffTheLand;
        return land != null && land.CanPlant(at, sapling, out problem);
    }

    /// <summary>Plants a sapling on the land under <paramref name="at"/>; false, with why, where it can't.</summary>
    public static bool TryPlantAt(Vector3 at, SaplingDefinition sapling, out string problem)
    {
        PlantedTrees land = At(at);
        problem = OffTheLand;
        return land != null && land.TryPlant(at, sapling, out problem);
    }

    private const string OffTheLand = "It won't take root there.";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => loaded.Clear();

    // On this terrain, or within `margin` metres of its edge.
    private bool Near(Vector3 at, float margin)
    {
        Awake();
        if (terrain.terrainData == null)
        {
            return false;
        }

        Vector3 local = at - terrain.GetPosition(), size = terrain.terrainData.size;
        return local.x >= -margin && local.z >= -margin && local.x <= size.x + margin && local.z <= size.z + margin;
    }

    public string SaveKey => "plantedTrees";

    /// <summary>How many trees the terrain was made with: planted ones come after these.</summary>
    public int BaseCount
    {
        get
        {
            Awake();
            return baseCount;
        }
    }

    public int Count => planted.Count;

    /// <summary>
    /// Whether the tree at <paramref name="index"/> on <paramref name="on"/>'s terrain is a sapling still growing (RingWork leaves those:
    /// a ring is cleared of its grown trees, not of the saplings its woodcutter just planted).
    /// </summary>
    public bool IsGrowing(TerrainTreeFelling on, int index)
    {
        if (on == null || on != felling)
        {
            return false;
        }

        float today = Today;
        foreach (Planted tree in planted)
        {
            if (tree.index == index)
            {
                return today - tree.plantedDay < tree.growDays;
            }
        }

        return false;
    }

    /// <summary>The in-game day now, counting from the first dawn, with the hour as its fraction (days start at dawn).</summary>
    public static float Today => (GameSession.Here != null ? GameSession.Here.DaysPassed : 0) + Mathf.Repeat(AtmosphereConditions.Hour - 6f, 24f) / 24f;

    private void Awake()
    {
        if (terrain != null)
        {
            return;
        }

        terrain = GetComponent<Terrain>();
        baseCount = terrain.terrainData != null ? terrain.terrainData.treeInstanceCount : 0;
    }

    private void OnEnable()
    {
        loaded.Add(this);
        felling = TerrainTreeFelling.On(terrain);
        felling.TreeDown += OnTreeDown;
    }

    private void OnDisable()
    {
        if (felling != null)
        {
            felling.TreeDown -= OnTreeDown;
        }

        loaded.Remove(this);
    }

    /// <summary>
    /// Plants a sapling at <paramref name="at"/> (on this terrain): it grows into one of its trees. False, with why, where
    /// it can't: in water, too steep, in the way of something, or too near another tree.
    /// </summary>
    public bool TryPlant(Vector3 at, SaplingDefinition sapling, out string problem)
    {
        if (!CanPlant(ref at, sapling, out problem))
        {
            return false;
        }

        TerrainData data = terrain.terrainData;
        int prototype = PrototypeFor(sapling);
        var tree = new Planted
        {
            position = at,
            rotation = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
            prototype = data.treePrototypes[prototype].prefab.name,
            plantedDay = Today,
            growDays = sapling.GrowDays,
            startScale = sapling.StartScale,
            fullScale = UnityEngine.Random.Range(sapling.FullScale.x, sapling.FullScale.y),
        };
        planted.Add(tree);
        Add(tree, prototype);
        problem = null;
        return true;
    }

    /// <summary>Whether a sapling would take root at <paramref name="at"/> (set to the ground there), with why not: what TryPlant asks,
    /// without planting (the Keeper's planting orders are laid only where one would grow).</summary>
    public bool CanPlant(Vector3 at, SaplingDefinition sapling, out string problem) => CanPlant(ref at, sapling, out problem);

    private bool CanPlant(ref Vector3 at, SaplingDefinition sapling, out string problem)
    {
        TerrainData data = terrain.terrainData;
        int prototype = PrototypeFor(sapling);
        if (prototype < 0)
        {
            problem = "Nothing like it grows here.";
            return false;
        }

        Vector3 local = at - terrain.GetPosition();
        var normalised = new Vector3(local.x / data.size.x, 0f, local.z / data.size.z);
        if (normalised.x < 0f || normalised.x > 1f || normalised.z < 0f || normalised.z > 1f)
        {
            problem = OffTheLand;
            return false;
        }

        at.y = terrain.SampleHeight(at) + terrain.GetPosition().y;
        if (WaterSurface.OpenAt(at + Vector3.up * 0.2f, 1f, out _) != null)
        {
            problem = "It would drown there.";
            return false;
        }

        if (data.GetInterpolatedNormal(normalised.x, normalised.z).y < 0.8f)
        {
            problem = "The ground is too steep there.";
            return false;
        }

        if (InTheWay(at))
        {
            problem = "Something is in the way.";
            return false;
        }

        if (OnSomethingBuilt(at))
        {
            problem = "Something is built there.";
            return false;
        }

        if (AnyTreeNear(at, sapling.Spacing))
        {
            problem = "Too close to another tree. It needs room to grow.";
            return false;
        }

        problem = null;
        return true;
    }

    private void Update()
    {
        WorkStandIns();
        if (Time.time < nextTick || planted.Count == 0)
        {
            return;
        }

        nextTick = Time.time + TickSeconds;
        TerrainData data = terrain.terrainData;
        float today = Today;
        foreach (Planted tree in planted)
        {
            if (tree.standIn != null)
            {
                tree.standIn.transform.localScale = Vector3.one * SaplingDefinition.ScaleAt(today - tree.plantedDay, tree.growDays, tree.startScale, tree.fullScale);
                continue;
            }

            if (tree.index < 0 || tree.index >= data.treeInstanceCount)
            {
                continue;
            }

            TreeInstance instance = data.GetTreeInstance(tree.index);
            float scale = SaplingDefinition.ScaleAt(today - tree.plantedDay, tree.growDays, tree.startScale, tree.fullScale);
            // Hidden (scale 0) is a tree being knocked or brought down: the felling has it.
            if (instance.heightScale <= 0f || Mathf.Abs(instance.heightScale - scale) < 0.005f)
            {
                continue;
            }

            instance.heightScale = scale;
            instance.widthScale = scale;
            data.SetTreeInstance(tree.index, instance);
            // Its trunk grows with it (PaintedColliders).
            PaintedColliders.Ensure(terrain)?.Refit(tree.index);
        }
    }

    private void Add(Planted tree, int prototype)
    {
        // A tree added to the terrain mid-play made its tree renderer rebuild all 130,000 trees in every camera that draws them
        // (75-185 ms each in the main, sky-occlusion and reflection cameras, one after another: Docs/PerformanceResearch_2026-11-30.md).
        // A sapling planted in play stands as an object of its own, drawn and colliding as the terrain's would, worked as the
        // terrain's are (a proxy near the player: WorkStandIns), and joins the terrain behind the loading screen the next time the
        // place loads. Not yet for a falling tree's knocks (TreeImpacts) or the mist's wake round trunks: only the terrain's.
        if (Application.isPlaying && !SceneTransition.IsBusy)
        {
            tree.standIn = MakeStandIn(tree, prototype);
            return;
        }

        TerrainData data = felling.OwnedData();
        Vector3 local = tree.position - terrain.GetPosition();
        float scale = SaplingDefinition.ScaleAt(Today - tree.plantedDay, tree.growDays, tree.startScale, tree.fullScale);
        terrain.AddTreeInstance(new TreeInstance
        {
            position = new Vector3(local.x / data.size.x, local.y / data.size.y, local.z / data.size.z),
            prototypeIndex = prototype,
            heightScale = scale,
            widthScale = scale,
            rotation = tree.rotation,
            color = Color.white,
            lightmapColor = Color.white,
        });
        tree.index = terrain.terrainData.treeInstanceCount - 1;
    }

    private Transform standInHolder;

    // The prototype's look and trunk only: made under an inactive holder so none of its gameplay parts wakes (the terrain draws a
    // painted tree without running them), and those parts removed before it shows.
    private GameObject MakeStandIn(Planted tree, int prototype)
    {
        if (standInHolder == null)
        {
            var holder = new GameObject("Planted Saplings");
            holder.transform.SetParent(transform, false);
            standInHolder = holder.transform;
        }

        var making = new GameObject("Making");
        making.SetActive(false);
        GameObject prefab = PaintedColliders.Source(terrain.terrainData.treePrototypes[prototype].prefab);
        GameObject standIn = Instantiate(prefab, tree.position, Quaternion.Euler(0f, tree.rotation * Mathf.Rad2Deg, 0f), making.transform);
        standIn.name = prefab.name + " (planted)";
        tree.source = prefab;
        // A part goes once nothing left needs it (RequireComponent), so the ones that need others go first.
        for (int pass = 0; pass < 8; pass++)
        {
            bool removed = false;
            foreach (Component part in standIn.GetComponentsInChildren<Component>(true))
            {
                if (part != null && !Kept(part) && !NeededByAnother(part))
                {
                    DestroyImmediate(part);
                    removed = true;
                }
            }

            if (!removed)
            {
                break;
            }
        }

        standIn.transform.SetParent(standInHolder, true);
        standIn.transform.localScale = Vector3.one * SaplingDefinition.ScaleAt(Today - tree.plantedDay, tree.growDays, tree.startScale, tree.fullScale);
        Destroy(making);
        return standIn;
    }

    // As TerrainTreeFelling's stand-ins for the terrain's trees: a proxy within reach of the player, let go farther off.
    private const float ProxyRadius = 10f;
    private const float ReleaseRadius = 14f;

    private void WorkStandIns()
    {
        if (standInHolder == null || Player.Current == null)
        {
            return;
        }

        Vector3 player = Player.Current.transform.position;
        TreeChoppingSettings settings = TreeChoppingSettings.Current;
        for (int i = planted.Count - 1; i >= 0; i--)
        {
            Planted tree = planted[i];
            if (tree.standIn == null)
            {
                continue;
            }

            float distance = (tree.position - player).sqrMagnitude;
            bool inUse = tree.proxy != null && tree.proxy.TryGetComponent(out Interactable work) && work.IsInUse;
            bool small = settings != null && settings.SmallTreeProxy != null && StandingHeight(tree) < settings.SmallTreeHeight;
            // Let go when out of reach, or when it has grown past breaking down by hand (unless someone is at work on it).
            if (tree.proxy != null && !inUse && (distance > ReleaseRadius * ReleaseRadius || small != tree.proxySmall))
            {
                Destroy(tree.proxy);
                tree.proxy = null;
            }

            if (tree.proxy == null && distance <= ProxyRadius * ProxyRadius && settings != null)
            {
                MakeProxy(tree, settings, small);
            }
        }
    }

    // How tall it stands now, from what it draws.
    private static float StandingHeight(Planted tree)
    {
        bool any = false;
        var bounds = new Bounds();
        foreach (Renderer part in tree.standIn.GetComponentsInChildren<Renderer>())
        {
            if (!any)
            {
                bounds = part.bounds;
                any = true;
            }
            else
            {
                bounds.Encapsulate(part.bounds);
            }
        }

        return any ? bounds.size.y : 0f;
    }

    private void MakeProxy(Planted tree, TreeChoppingSettings settings, bool small)
    {
        float scale = tree.standIn.transform.localScale.x;
        float height = StandingHeight(tree);
        float radius = tree.standIn.TryGetComponent(out CapsuleCollider own) ? own.radius * scale : 0.2f;
        GameObject proxy = Instantiate(small ? settings.SmallTreeProxy : settings.TerrainTreeProxy, tree.position, Quaternion.identity, standInHolder);
        proxy.name = (small ? "Small Tree " : "Tree ") + tree.standIn.name;
        if (proxy.TryGetComponent(out CapsuleCollider trunk))
        {
            trunk.radius = small ? Mathf.Max(0.25f, radius) : radius;
            trunk.height = small ? Mathf.Max(trunk.radius * 2f, height * 0.5f) : Mathf.Max(trunk.radius * 2f, 3f * Mathf.Max(0.1f, scale));
            trunk.center = Vector3.up * trunk.height * 0.5f;
        }

        Quaternion turned = Quaternion.Euler(0f, tree.rotation * Mathf.Rad2Deg, 0f);
        if (small)
        {
            proxy.GetComponent<ResourceNode>().Harvested += () => BreakStandIn(tree, turned, scale);
        }
        else
        {
            var choppable = proxy.GetComponent<ChoppableTree>();
            choppable.SetSize(settings.SizeOf(height));
            // A planted tree that comes down is gone (plant another), as on the terrain.
            choppable.SetStandIn(() =>
            {
                TreeParts parts = TreeParts.Of(tree.source, tree.position, turned, Vector3.one * scale);
                parts.RegrowSeconds = -1f;
                return parts;
            });
            proxy.GetComponent<ResourceNode>().Harvested += () => RemoveStandIn(tree);
        }

        tree.proxy = proxy;
        tree.proxySmall = small;
    }

    // Broken down by hand: its own leaves from its crown, as TerrainTreeFelling breaks a small terrain tree.
    private void BreakStandIn(Planted tree, Quaternion turned, float scale)
    {
        TreeParts parts = TreeParts.Of(tree.source, tree.position, turned, Vector3.one * scale);
        GameObject burst = parts.LeafFall != null ? parts.LeafFall : TreeChoppingSettings.Current.SmallTreeBreak;
        if (parts.HasFoliage)
        {
            TreeEffects.Play(burst, parts.Base + parts.Crown.center, Quaternion.identity, parts.Crown.size, parts.LeafTint,
                Mathf.RoundToInt(Mathf.Clamp(parts.Height * 8f, 15f, 60f)));
        }
        else if (burst != null)
        {
            TreeEffects.Play(burst, tree.position + Vector3.up, Quaternion.identity, Vector3.one * 1.5f, parts.LeafTint, 25);
        }

        RemoveStandIn(tree);
    }

    private void RemoveStandIn(Planted tree)
    {
        if (tree.standIn != null)
        {
            Destroy(tree.standIn);
        }

        if (tree.proxy != null)
        {
            Destroy(tree.proxy);
        }

        planted.Remove(tree);
    }

    private static bool Kept(Component part) => part is Transform || part is LODGroup || part is MeshFilter || part is MeshRenderer || part is CapsuleCollider;

    private static bool NeededByAnother(Component part)
    {
        foreach (Component other in part.GetComponents<Component>())
        {
            if (other == null || other == part)
            {
                continue;
            }

            foreach (RequireComponent needs in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
            {
                foreach (Type type in new[] { needs.m_Type0, needs.m_Type1, needs.m_Type2 })
                {
                    if (type != null && type.IsInstanceOfType(part))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private void OnTreeDown(int index)
    {
        if (index < BaseCount)
        {
            return;
        }

        planted.RemoveAll(tree => tree.index == index);
    }

    private int PrototypeFor(SaplingDefinition sapling)
    {
        TreePrototype[] prototypes = terrain.terrainData.treePrototypes;
        var candidates = new List<int>();
        for (int i = 0; i < prototypes.Length; i++)
        {
            foreach (GameObject tree in sapling.GrowsInto)
            {
                if (tree != null && PaintedColliders.Source(prototypes[i].prefab) == tree)
                {
                    candidates.Add(i);
                }
            }
        }

        return candidates.Count > 0 ? candidates[UnityEngine.Random.Range(0, candidates.Count)] : -1;
    }

    private int PrototypeNamed(string prefabName)
    {
        TreePrototype[] prototypes = terrain.terrainData.treePrototypes;
        for (int i = 0; i < prototypes.Length; i++)
        {
            if (prototypes[i].prefab != null && prototypes[i].prefab.name == prefabName)
            {
                return i;
            }
        }

        return -1;
    }

    // Buildings, fences and anything else solid where it would stand (not the ground, not people).
    // On a building's ground: a field, a path, a yard's floor. Those lie flat, under the height InTheWay looks at, and a Keeper's box of
    // saplings laid one in a tilled field (found 2026-12-03 in a mid-game save).
    private const float BuiltMargin = 0.6f;

    private static bool OnSomethingBuilt(Vector3 at)
    {
        var point = new Vector2(at.x, at.z);
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building == null)
            {
                continue;
            }

            FootprintRect rect = building.Footprint;
            Vector2 local = point - rect.Center;
            if (Mathf.Abs(Vector2.Dot(local, rect.AxisX)) <= rect.HalfSize.x + BuiltMargin
                && Mathf.Abs(Vector2.Dot(local, rect.AxisZ)) <= rect.HalfSize.y + BuiltMargin)
            {
                return true;
            }
        }

        return false;
    }

    private static bool InTheWay(Vector3 at)
    {
        foreach (Collider hit in Physics.OverlapSphere(at + Vector3.up * 1f, 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit is TerrainCollider || hit.GetComponentInParent<Damageable>() is Damageable body && body.Category == TargetCategory.Creature)
            {
                continue;
            }

            if (Player.Current != null && hit.transform.IsChildOf(Player.Current.transform))
            {
                continue;
            }

            // Anyone walking (a resident kneeling to plant it, a horse passing) moves on: they were "in the way" of their own sapling,
            // and every spot the Keeper laid was given up unplanted (found 2026-12-03).
            if (hit.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null)
            {
                continue;
            }

            // A sapling standing as an object of its own: TreeNear says it is too close, as for any tree.
            if (loaded.Exists(each => each != null && each.standInHolder != null && hit.transform.IsChildOf(each.standInHolder)))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    // Any standing tree within the distance, on the next land too where the spot is by its edge.
    private bool AnyTreeNear(Vector3 at, float distance)
    {
        if (TreeNear(at, distance))
        {
            return true;
        }

        foreach (PlantedTrees each in loaded)
        {
            if (each != null && each != this && each.Near(at, distance) && each.TreeNear(at, distance))
            {
                return true;
            }
        }

        return false;
    }

    // Any standing tree of this terrain (painted or planted) within the distance: from the felling's cache (copying every tree's
    // instance for each sapling was 5 MB on the Haven).
    private bool TreeNear(Vector3 at, float distance)
    {
        if (felling != null && felling.AnyTreeWithin(at, distance))
        {
            return true;
        }

        // Saplings standing as objects of their own are not on the terrain yet.
        foreach (Planted tree in planted)
        {
            if (tree.standIn != null && new Vector2(tree.position.x - at.x, tree.position.z - at.z).sqrMagnitude < distance * distance)
            {
                return true;
            }
        }

        return false;
    }

    public string CaptureState() => planted.Count > 0 ? JsonUtility.ToJson(new State { trees = planted }) : null;

    // Two planted trees closer than this are the same one (positions come back from JSON to the last digit, or near it).
    private const float SameSpot = 0.05f;

    public void RestoreState(string json)
    {
        State state = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<State>(json);
        if (state == null || state.trees == null)
        {
            return;
        }

        // Loading puts every tree in. A later restore is a friend's game keeping this copy in step (HavenSync shares the whole state
        // each time it changes): a tree not standing here yet goes in, none twice. Restored only once, every sapling the other game
        // planted after the first never showed here.
        foreach (Planted tree in state.trees)
        {
            int prototype = Standing(tree.position) ? -1 : PrototypeNamed(tree.prototype);
            if (prototype >= 0)
            {
                planted.Add(tree);
                Add(tree, prototype);
            }
        }

        // A guest's copy of the host's Haven (only its owner plants there, ItemInventory.Plant): a tree the host no longer has came
        // down there, so it comes down here too.
        if (!Place.InFriendsHaven || terrain == null)
        {
            return;
        }

        TerrainData data = terrain.terrainData;
        for (int i = planted.Count - 1; i >= 0; i--)
        {
            Planted mine = planted[i];
            if (state.trees.Exists(tree => (tree.position - mine.position).sqrMagnitude < SameSpot * SameSpot))
            {
                continue;
            }

            if (mine.standIn != null)
            {
                Destroy(mine.standIn);
            }
            else if (mine.index >= 0 && mine.index < data.treeInstanceCount)
            {
                TreeInstance instance = data.GetTreeInstance(mine.index);
                instance.heightScale = 0f;
                instance.widthScale = 0f;
                data.SetTreeInstance(mine.index, instance);
                PaintedColliders.Ensure(terrain)?.SetSolid(mine.index, false);
            }

            planted.RemoveAt(i);
        }
    }

    private bool Standing(Vector3 position) => planted.Exists(tree => (tree.position - position).sqrMagnitude < SameSpot * SameSpot);
}
