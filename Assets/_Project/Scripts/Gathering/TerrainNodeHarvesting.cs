using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Lets the player gather terrain-painted resources that are not trees (a raid map's mineable rocks), which are not objects
/// of their own. A painted kind is gatherable when its prototype prefab carries a ResourceNode and no ChoppableTree. Near the
/// player each one gets a live copy of its prefab in the same pose, undrawn while the terrain draws the original. Once
/// struck the copy is drawn instead (so it shakes and breaks like any node); when it is gathered the painted one stays
/// hidden until the node grows back by its own respawn time. Works on a runtime copy of the terrain data, like
/// TerrainTreeFelling, so the scene's terrain asset never changes.
/// <para>
/// A rock gathered and walked away from, or broken with no stand-in at all (a mason's quarry ring: <see cref="BreakByHand"/>),
/// is kept as gone with its time to grow back, so it stays hidden; where the woods are remembered (TerrainTreeMemory, the Haven)
/// that is saved with them, so a cleared stretch stays cleared after a raid or a reload.
/// </para>
/// <para>Added by itself to every terrain with tree prototypes when a scene loads; nothing to set up.</para>
/// </summary>
[DisallowMultipleComponent]
public sealed class TerrainNodeHarvesting : MonoBehaviour
{
    private const float ProxyRadius = 9f;
    private const float ReleaseRadius = 13f;
    private const float RefreshSeconds = 0.25f;

    private sealed class Stand
    {
        public ResourceNode Node;
        public Interactable Use;
        public Renderer[] Renderers;
        public TreeInstance Original;
        public bool Drawn;
        // Not let go before its break has played.
        public float SettledAt;
    }

    private readonly Dictionary<int, Stand> stands = new Dictionary<int, Stand>();
    // Painted rocks down with no stand-in (broken out of sight, walked away from, restored from a save): as they stood, and when
    // they grow back (infinity: never).
    private readonly Dictionary<int, (TreeInstance original, float regrowAt)> gone = new Dictionary<int, (TreeInstance, float)>();
    private readonly List<int> regrown = new List<int>();
    private float nextRegrowAt = float.PositiveInfinity;
    // Painted rocks gone at home that come back by days or raids (Regrowth.HomeDue): the home day and raid count each waits for.
    private readonly Dictionary<int, (int day, int raid)> homeDue = new Dictionary<int, (int, int)>();
    private float nextHomeLook;
    private const float HomeLookSeconds = 2f;
    private static readonly List<TerrainNodeHarvesting> active = new List<TerrainNodeHarvesting>();

    /// <summary>Every terrain with painted resources to gather.</summary>
    public static IReadOnlyList<TerrainNodeHarvesting> Active => active;

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => active.Clear();

    /// <summary>This terrain's harvesting, added if it isn't there yet.</summary>
    public static TerrainNodeHarvesting On(Terrain terrain)
    {
        if (!terrain.TryGetComponent(out TerrainNodeHarvesting harvesting))
        {
            harvesting = terrain.gameObject.AddComponent<TerrainNodeHarvesting>();
        }

        // Added in the Editor (a test) its OnEnable doesn't run.
        if (!active.Contains(harvesting))
        {
            active.Add(harvesting);
        }

        return harvesting;
    }

    private void OnEnable()
    {
        if (!active.Contains(this))
        {
            active.Add(this);
        }
    }

    private void OnDisable() => active.Remove(this);
    private readonly List<Vector3> positions = new List<Vector3>();
    // The indices of the painted resources alone (a few thousand among a hundred thousand trees), for looks round a point.
    private readonly List<int> gatherableIndices = new List<int>();
    private readonly List<int> scratch = new List<int>();
    private Terrain terrain;
    private TerrainData cachedFor;
    private int cachedCount = -1;
    private bool[] gatherable = new bool[0];
    private bool any;
    private float nextRefresh;

    /// <summary>Painted resources gathered and not yet grown back.</summary>
    public int TakenCount
    {
        get
        {
            int taken = gone.Count;
            foreach (Stand stand in stands.Values)
            {
                if (stand.Node != null && stand.Node.IsDepleted) taken++;
            }

            return taken;
        }
    }

    /// <summary>The painted rocks down now, by index on the terrain, with the seconds until each grows back (infinity: never).</summary>
    public List<(int index, float secondsLeft)> GoneNow()
    {
        var list = new List<(int, float)>(gone.Count);
        foreach (var pair in gone)
        {
            list.Add((pair.Key, float.IsPositiveInfinity(pair.Value.regrowAt) ? float.PositiveInfinity : Mathf.Max(0f, pair.Value.regrowAt - Time.time)));
        }

        foreach (var pair in stands)
        {
            ResourceNode node = pair.Value.Node;
            if (node != null && node.IsDepleted)
            {
                bool regrows = node.Definition != null && node.Definition.RegrowsAfter > 0f;
                list.Add((pair.Key, regrows ? node.RespawnRemaining : float.PositiveInfinity));
            }
        }

        return list;
    }

    /// <summary>A number that changes when a painted rock is taken or grows back (co-op compares it, not the countdowns).</summary>
    public int GoneMark
    {
        get
        {
            unchecked
            {
                int mark = 0;
                foreach ((int index, float _) in GoneNow())
                {
                    mark += (index + 1) * -1640531535;
                }

                return mark;
            }
        }
    }

    /// <summary>Takes a painted rock away again as it was saved (nothing breaks): it stays gone for the seconds left, or at home until
    /// home day <paramref name="day"/> or raid count <paramref name="raid"/> (a save from before those were kept starts counting now).</summary>
    public void RestoreGone(int index, float secondsLeft, int day = 0, int raid = 0)
    {
        Cache();
        if (index < 0 || index >= positions.Count || !gatherable[index] || gone.ContainsKey(index) || stands.ContainsKey(index))
        {
            return;
        }

        Take(index, float.IsPositiveInfinity(secondsLeft) ? float.PositiveInfinity : Time.time + Mathf.Max(0f, secondsLeft));
        if (Place.AtHome)
        {
            GatheringNodeDefinition kind = KindOf(index);
            int days = Regrowth.HomeDays(kind), raids = Regrowth.HomeRaids(kind);
            WaitAtHome(index, day > 0 ? day : ResourceNode.RegrowDay(days, GameSession.Home.DaysPassed, true),
                raid > 0 ? raid : ResourceNode.RegrowDay(raids, Regrowth.RaidsRun, true));
        }
    }

    /// <summary>
    /// Takes a painted gatherable away for good where it stands, nothing breaking (a piece the woods gained that stands on a saved
    /// building, TerrainTreeMemory): a stand-in made for it near the player goes without drawing the painted one back. False when it isn't
    /// a gatherable kind or is gone already.
    /// </summary>
    public bool ClearForGood(int index)
    {
        Cache();
        if (index < 0 || index >= positions.Count || !gatherable[index] || gone.ContainsKey(index))
        {
            return false;
        }

        if (stands.TryGetValue(index, out Stand stand))
        {
            // As it was painted (a drawn copy hid the original), so it is kept as it stood.
            OwnTheData();
            terrain.terrainData.SetTreeInstance(index, stand.Original);
            if (stand.Node != null) Destroy(stand.Node.gameObject);
            stands.Remove(index);
        }

        Take(index, float.PositiveInfinity);
        return true;
    }

    /// <summary>The home day and raid count a painted rock gone now waits for (0, 0: none), for the save.</summary>
    public (int day, int raid) HomeDueOf(int index)
    {
        if (homeDue.TryGetValue(index, out (int day, int raid) due))
        {
            return due;
        }

        return stands.TryGetValue(index, out Stand stand) && stand.Node != null && stand.Node.IsDepleted
            ? (stand.Node.RegrowOnDay, stand.Node.RegrowOnRaid) : (0, 0);
    }

    private GatheringNodeDefinition KindOf(int index)
    {
        ResourceNode node = PrefabNodeOf(index);
        return node != null ? node.Definition : null;
    }

    private void WaitAtHome(int index, int day, int raid)
    {
        if (day > 0 || raid > 0)
        {
            homeDue[index] = (day, raid);
        }
    }

    /// <summary>Whether the painted rock <paramref name="index"/> stands to be gathered (not gone, not a gathered stand-in).</summary>
    public bool IsPresent(int index)
    {
        Cache();
        if (index < 0 || index >= positions.Count || !gatherable[index] || gone.ContainsKey(index))
        {
            return false;
        }

        if (stands.TryGetValue(index, out Stand stand) && stand.Node != null)
        {
            return !stand.Node.IsDepleted;
        }

        return terrain.terrainData.GetTreeInstance(index).heightScale > 0f;
    }

    /// <summary>Where the painted rock <paramref name="index"/> stands.</summary>
    public Vector3 PositionOf(int index)
    {
        Cache();
        return index >= 0 && index < positions.Count ? positions[index] : transform.position;
    }

    /// <summary>The node its prefab carries (its definition and yield), for the painted rock <paramref name="index"/>.</summary>
    public ResourceNode PrefabNodeOf(int index)
    {
        Cache();
        if (index < 0 || index >= positions.Count || !gatherable[index])
        {
            return null;
        }

        TerrainData data = terrain.terrainData;
        GameObject prefab = PaintedColliders.Source(data.treePrototypes[data.GetTreeInstance(index).prototypeIndex].prefab);
        return prefab != null ? prefab.GetComponent<ResourceNode>() : null;
    }

    // The painted rock's own colliders follow whether it is drawn (PaintedColliders).
    private void Solid(int index, bool solid) => PaintedColliders.Ensure(terrain)?.SetSolid(index, solid);

    /// <summary>The painted rocks standing within <paramref name="radius"/> of <paramref name="centre"/> (flat), by index.</summary>
    public void PresentNear(Vector3 centre, float radius, List<int> into)
    {
        into.Clear();
        Cache();
        float reach = radius * radius;
        foreach (int i in gatherableIndices)
        {
            Vector3 apart = positions[i] - centre;
            apart.y = 0f;
            if (apart.sqrMagnitude <= reach && IsPresent(i))
            {
                into.Add(i);
            }
        }
    }

    /// <summary>
    /// Breaks a painted rock with no player at it (a mason's quarry ring, RingWork): its stand-in, if the player is near and one stands,
    /// breaks as any node does; else it is taken away where it stands. <paramref name="quietly"/>: no sound or burst (broken while the
    /// player was away, laid down on coming home). False when it was already gone.
    /// </summary>
    public bool BreakByHand(int index, bool quietly = false)
    {
        if (!IsPresent(index))
        {
            return false;
        }

        if (stands.TryGetValue(index, out Stand stand) && stand.Node != null)
        {
            return stand.Node.BreakDown(quietly);
        }

        ResourceNode node = PrefabNodeOf(index);
        float respawn = node != null && node.Definition != null ? node.Definition.RegrowsAfter : 0f;
        Take(index, respawn > 0f ? Time.time + respawn : float.PositiveInfinity);
        if (Place.AtHome)
        {
            GatheringNodeDefinition kind = KindOf(index);
            WaitAtHome(index, ResourceNode.RegrowDay(Regrowth.HomeDays(kind), GameSession.Home.DaysPassed, true),
                ResourceNode.RegrowDay(Regrowth.HomeRaids(kind), Regrowth.RaidsRun, true));
        }

        return true;
    }

    // Hides a painted rock until regrowAt, with no stand-in.
    private void Take(int index, float regrowAt)
    {
        OwnTheData();
        TreeInstance original = terrain.terrainData.GetTreeInstance(index);
        gone[index] = (original, regrowAt);
        goneAt[index] = Time.time;
        nextRegrowAt = Mathf.Min(nextRegrowAt, regrowAt);
        TreeInstance hidden = original;
        hidden.heightScale = 0f;
        hidden.widthScale = 0f;
        terrain.terrainData.SetTreeInstance(index, hidden);
        Solid(index, false);
        NodeChanged?.Invoke(positions[index]);
    }

    // Painted rocks gone with no stand-in whose time is up stand again; at home, those whose day or raid has come (looked at now and then).
    // When each rock gone with no stand-in went (Time.time), for a friend's Haven's growing back (GrowBackAllBut).
    private readonly Dictionary<int, float> goneAt = new Dictionary<int, float>();

    /// <summary>
    /// In a friend's Haven (co-op): the painted rocks gone here that the host's game has standing again (not among <paramref name="stillGone"/>)
    /// grow back, as theirs did; only those gone longer than <paramref name="settled"/> seconds (one just gathered here may not have reached
    /// the host's list yet).
    /// </summary>
    public void GrowBackAllBut(ICollection<int> stillGone, float settled)
    {
        regrown.Clear();
        foreach (var pair in gone)
        {
            if (!stillGone.Contains(pair.Key) && Time.time - (goneAt.TryGetValue(pair.Key, out float at) ? at : float.NegativeInfinity) >= settled)
            {
                regrown.Add(pair.Key);
            }
        }

        foreach (int index in regrown)
        {
            OwnTheData();
            terrain.terrainData.SetTreeInstance(index, gone[index].original);
            gone.Remove(index);
            goneAt.Remove(index);
            homeDue.Remove(index);
            Solid(index, true);
            NodeChanged?.Invoke(positions[index]);
        }

        foreach (var pair in stands)
        {
            ResourceNode node = pair.Value.Node;
            if (node != null && node.IsDepleted && !stillGone.Contains(pair.Key) && Time.time - node.DepletedAt >= settled)
            {
                node.GrowBackNow();
            }
        }
    }

    private void GrowBack()
    {
        // In a friend's Haven the host's game says when they grow back (GrowBackAllBut).
        if (HavenVisit.InHostsHaven)
        {
            return;
        }

        if (homeDue.Count > 0 && Time.time >= nextHomeLook)
        {
            nextHomeLook = Time.time + HomeLookSeconds;
            GrowBackAtHome();
        }

        if (Time.time < nextRegrowAt || gone.Count == 0)
        {
            return;
        }

        regrown.Clear();
        nextRegrowAt = float.PositiveInfinity;
        foreach (var pair in gone)
        {
            if (Time.time >= pair.Value.regrowAt)
            {
                regrown.Add(pair.Key);
            }
            else
            {
                nextRegrowAt = Mathf.Min(nextRegrowAt, pair.Value.regrowAt);
            }
        }

        foreach (int index in regrown)
        {
            OwnTheData();
            terrain.terrainData.SetTreeInstance(index, gone[index].original);
            gone.Remove(index);
            Solid(index, true);
            NodeChanged?.Invoke(positions[index]);
        }
    }

    private void GrowBackAtHome()
    {
        int today = GameSession.Home.DaysPassed, raids = Regrowth.RaidsRun;
        regrown.Clear();
        foreach (var pair in homeDue)
        {
            if (Regrowth.HomeDue(pair.Value.day, pair.Value.raid, today, raids))
            {
                regrown.Add(pair.Key);
            }
        }

        foreach (int index in regrown)
        {
            homeDue.Remove(index);
            // Only one gone with no stand-in is stood up here (a stand-in's own node grows back by itself); none where a house now stands.
            if (!gone.TryGetValue(index, out (TreeInstance original, float regrowAt) was) || Regrowth.BuiltOver(positions[index]))
            {
                continue;
            }

            OwnTheData();
            terrain.terrainData.SetTreeInstance(index, was.original);
            gone.Remove(index);
            Solid(index, true);
            NodeChanged?.Invoke(positions[index]);
        }
    }

    /// <summary>
    /// Raised with where a painted resource stands when it is gathered (gone until it grows back) and when it grows back: what
    /// stands there has changed (GroundLightMap draws the cover there again).
    /// </summary>
    public event System.Action<Vector3> NodeChanged;

    /// <summary>True when painting this prefab makes something to gather: a resource node that isn't a tree.</summary>
    public static bool IsGatherable(GameObject prefab) =>
        prefab != null && prefab.GetComponent<ResourceNode>() != null && prefab.GetComponent<ChoppableTree>() == null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachToTerrains();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachToTerrains();

    // Every terrain that paints anything: a raid map swaps in its generated forest after loading, so the kinds are read later.
    private static void AttachToTerrains()
    {
        foreach (Terrain terrain in Terrain.activeTerrains)
        {
            if (terrain != null && terrain.terrainData != null && terrain.terrainData.treePrototypes.Length > 0
                && !terrain.TryGetComponent(out TerrainNodeHarvesting _))
            {
                terrain.gameObject.AddComponent<TerrainNodeHarvesting>();
            }
        }
    }

    private void Awake()
    {
        terrain = GetComponent<Terrain>();
        // Out of step with the tree felling on the same terrain, which refreshes as often.
        nextRefresh = Time.time + Random.value * RefreshSeconds;
    }

    private void Update()
    {
        if (Time.time < nextRefresh || Player.Current == null || terrain.terrainData == null)
        {
            return;
        }

        nextRefresh = Time.time + RefreshSeconds;
        // Made once a raid map has laid itself out (it waits while one does), and kept in step with the data (cheap when it is).
        PaintedColliders.Ensure(terrain);
        Cache();
        if (!any)
        {
            return;
        }

        GrowBack();

        Vector3 player = Player.Current.transform.position;
        scratch.Clear();
        foreach (var pair in stands)
        {
            Stand stand = pair.Value;
            if (stand.Node == null)
            {
                scratch.Add(pair.Key);
                continue;
            }

            bool inUse = stand.Use != null && stand.Use.IsInUse;
            if (!stand.Drawn && inUse)
            {
                Draw(pair.Key, stand, true);
            }

            bool far = (positions[pair.Key] - player).sqrMagnitude > ReleaseRadius * ReleaseRadius;
            if (far && !stand.Node.IsDepleted && !inUse)
            {
                scratch.Add(pair.Key);
            }
            else if (far && stand.Node.IsDepleted && !inUse && Time.time >= stand.SettledAt)
            {
                // Gathered and walked away from: kept as gone (hidden, counting down) and its stand-in let go.
                bool regrows = stand.Node.Definition != null && stand.Node.Definition.RegrowsAfter > 0f;
                gone[pair.Key] = (stand.Original, regrows ? Time.time + stand.Node.RespawnRemaining : float.PositiveInfinity);
                goneAt[pair.Key] = stand.Node.DepletedAt;
                nextRegrowAt = Mathf.Min(nextRegrowAt, gone[pair.Key].regrowAt);
                // Its wait at home goes on without it.
                WaitAtHome(pair.Key, stand.Node.RegrowOnDay, stand.Node.RegrowOnRaid);
                scratch.Add(pair.Key);
            }
        }

        foreach (int index in scratch)
        {
            Release(index);
        }

        for (int i = 0; i < positions.Count; i++)
        {
            // The distance before the lookup: nearly every painted tree is far.
            if (gatherable[i] && (positions[i] - player).sqrMagnitude <= ProxyRadius * ProxyRadius && !stands.ContainsKey(i))
            {
                Spawn(i);
            }
        }
    }

    private void Spawn(int index)
    {
        if (gone.ContainsKey(index))
        {
            return;
        }

        TerrainData data = terrain.terrainData;
        TreeInstance painted = data.GetTreeInstance(index);
        if (painted.heightScale <= 0f)
        {
            return;
        }

        // The prefab itself, with its colliders: the terrain draws a copy without them (PaintedColliders).
        GameObject prefab = PaintedColliders.Source(data.treePrototypes[painted.prototypeIndex].prefab);
        GameObject copy = Instantiate(prefab, positions[index], Quaternion.Euler(0f, painted.rotation * Mathf.Rad2Deg, 0f), transform);
        copy.name = prefab.name + " " + index;
        copy.transform.localScale = new Vector3(painted.widthScale, painted.heightScale, painted.widthScale);
        var stand = new Stand { Node = copy.GetComponent<ResourceNode>(), Use = copy.GetComponent<Interactable>(), Renderers = copy.GetComponentsInChildren<Renderer>(true), Original = painted };
        SetDrawn(stand, false);
        Vector3 at = positions[index];
        stand.Node.Swung += (_, __) => Draw(index, stand, true);
        stand.Node.Harvested += () =>
        {
            Draw(index, stand, true);
            stand.SettledAt = Time.time + 3f;
            NodeChanged?.Invoke(at);
        };
        stand.Node.Regrown += () =>
        {
            Draw(index, stand, false);
            NodeChanged?.Invoke(at);
        };
        stands[index] = stand;
    }

    // Exactly one of the two is drawn: the painted rock, or the live copy (struck, breaking, or gone until it grows back).
    private void Draw(int index, Stand stand, bool copy)
    {
        if (stand.Drawn == copy)
        {
            return;
        }

        OwnTheData();
        stand.Drawn = copy;
        TreeInstance shown = stand.Original;
        if (copy)
        {
            shown.heightScale = 0f;
            shown.widthScale = 0f;
        }

        terrain.terrainData.SetTreeInstance(index, shown);
        // The copy drawn has its own colliders (off once it is gathered); the painted one's go with it.
        Solid(index, !copy);
        SetDrawn(stand, copy);
    }

    private static void SetDrawn(Stand stand, bool drawn)
    {
        foreach (Renderer part in stand.Renderers)
        {
            if (part != null) part.enabled = drawn && !(stand.Node != null && stand.Node.IsDepleted);
        }
    }

    private void Release(int index)
    {
        if (stands.TryGetValue(index, out Stand stand))
        {
            if (stand.Drawn && stand.Node != null && !stand.Node.IsDepleted && !gone.ContainsKey(index))
            {
                Draw(index, stand, false);
            }

            if (stand.Node != null) Destroy(stand.Node.gameObject);
        }

        stands.Remove(index);
    }

    // Positions of the painted kinds and which can be gathered; again when the data is swapped (a raid map turns its terrain).
    private void Cache()
    {
        // Added in the Editor (a test) its Awake doesn't run.
        if (terrain == null)
        {
            terrain = GetComponent<Terrain>();
        }

        TerrainData data = terrain.terrainData;
        if (data == cachedFor && data.treeInstanceCount == cachedCount)
        {
            return;
        }

        // The rocks collide through colliders of their own, switched as they go and come back (a terrain's own never let go of a
        // gathered one). It may put the terrain on its runtime copy first.
        PaintedColliders.Ensure(terrain);
        data = terrain.terrainData;

        // Trees are only ever added to the same data (a sapling planted): the instances already counted are the same ones, and a
        // gathered rock waiting to grow back stays so. Treated as a new map, it was put back hidden for the rest of the visit.
        bool sameInstances = data == cachedFor ? data.treeInstanceCount >= cachedCount : data.treeInstanceCount == cachedCount;
        foreach (int index in new List<int>(stands.Keys))
        {
            // A gathered rock keeps counting down to growing back, unless the map itself changed under it.
            if (!sameInstances || !stands[index].Node.IsDepleted) Release(index);
        }

        if (!sameInstances)
        {
            gone.Clear();
            homeDue.Clear();
            nextRegrowAt = float.PositiveInfinity;
        }

        cachedFor = data;
        cachedCount = data.treeInstanceCount;
        TreePrototype[] prototypes = data.treePrototypes;
        var kinds = new bool[prototypes.Length];
        any = false;
        for (int p = 0; p < prototypes.Length; p++)
        {
            kinds[p] = IsGatherable(PaintedColliders.Source(prototypes[p].prefab));
            any |= kinds[p];
        }

        TreeInstance[] trees = data.treeInstances;
        positions.Clear();
        gatherableIndices.Clear();
        gatherable = new bool[trees.Length];
        Vector3 size = data.size;
        Vector3 origin = terrain.GetPosition();
        for (int i = 0; i < trees.Length; i++)
        {
            positions.Add(origin + Vector3.Scale(trees[i].position, size));
            gatherable[i] = trees[i].prototypeIndex < kinds.Length && kinds[trees[i].prototypeIndex];
            if (gatherable[i])
            {
                gatherableIndices.Add(i);
            }
        }
    }

    // The scene's terrain data is an asset: change a copy (one TerrainTreeFelling made, or a raid map's generated one, will do).
    private void OwnTheData()
    {
        TerrainData copy = RuntimeTerrain.Own(terrain);
        if (copy != null)
        {
            cachedFor = copy;
        }
    }
}
