using System.Linq;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What a ring drawn in the Keeper's view is for.</summary>
public enum RingKind
{
    /// <summary>Trees to fell (the woodcutters), saplings planted behind.</summary>
    Fell = 0,
    /// <summary>Rocks to break (the masons): the boulders cleared for good, a stone outcrop broken each time it grows back.</summary>
    Quarry = 1,
}

/// <summary>
/// A ring drawn in the Keeper's view (Docs/ColonyModeResearch_2026-11-21.md Â§4.6-4.7, round two). A felling ring: the woodcutter fells
/// the grown trees inside it one by one, carries the logs to the chests and plants a sapling where each stood (the forester's loop: the
/// woods grow back and stay green); it is done when no grown tree is left. A quarry ring: the mason breaks the rocks inside it that a
/// pickaxe of their tier can, and carries the stone to the chests; it is done when nothing is left in it to break and nothing grows
/// back. Saved on the settlement.
/// </summary>
public sealed class RingOrder
{
    public RingOrder(Vector3 centre, float radius, RingKind kind = RingKind.Fell)
    {
        Centre = centre;
        Radius = Mathf.Max(1f, radius);
        Kind = kind;
    }

    public Vector3 Centre { get; }
    public float Radius { get; }
    public RingKind Kind { get; }

    /// <summary>
    /// A ring this small marks one tree or rock (the Keeper's view's Mark, or an order given someone: the user, 2026-11-29, "mark a
    /// single resource node for harvesting"). Saved as any ring; done once that one is taken, whether it grows back or not.
    /// </summary>
    public const float MarkRadius = 1f;

    /// <summary>True for a mark (one tree or rock), not a ring drawn round many.</summary>
    public bool IsMark => !IsBox && Radius <= MarkRadius + 0.001f;

    /// <summary>Trees felled (or rocks broken) while the player was away, still to be laid down at home when the Haven is next the scene.</summary>
    public int PendingFells { get; set; }

    /// <summary>Grown trees (or rocks to break) in it when last seen at home (caps the work while away); -1 before it has been looked at.</summary>
    public int StandingSeen { get; set; } = -1;

    /// <summary>The keeper's priority for it (WorkRules): a High ring is worked before a woodcutter's bench, a Low one after scaffolds. Saved.</summary>
    public WorkPriority Priority { get; set; }

    /// <summary>Where a sapling didn't take (a tree still too near it): tried again when the ring is done. Not saved.</summary>
    public List<Vector3> Unplanted { get; } = new List<Vector3>();

    /// <summary>
    /// A box drawn by dragging in the Keeper's view (Docs/KeepersViewUX_2026-11-30.md step 5: Banished's and Farthest Frontier's
    /// rectangles): <paramref name="halfWidth"/> along its own right, <paramref name="halfDepth"/> along its own forward, turned
    /// <paramref name="yaw"/> degrees about the up axis. Its <see cref="Radius"/> is the circle round it (where to look for trees), and
    /// <see cref="Contains"/> the box itself. Worked, saved and drawn as any ring; never a mark.
    /// </summary>
    public static RingOrder Box(Vector3 centre, float halfWidth, float halfDepth, float yaw, RingKind kind = RingKind.Fell)
    {
        halfWidth = Mathf.Max(MarkRadius + 0.5f, halfWidth);
        halfDepth = Mathf.Max(MarkRadius + 0.5f, halfDepth);
        return new RingOrder(centre, Mathf.Sqrt(halfWidth * halfWidth + halfDepth * halfDepth), kind)
        {
            HalfWidth = halfWidth,
            HalfDepth = halfDepth,
            Yaw = yaw,
        };
    }

    /// <summary>Half the box's width along its own right (0 for a round ring).</summary>
    public float HalfWidth { get; private set; }

    /// <summary>Half the box's depth along its own forward (0 for a round ring).</summary>
    public float HalfDepth { get; private set; }

    /// <summary>The box's turn about the up axis, in degrees.</summary>
    public float Yaw { get; private set; }

    /// <summary>True for a box drawn by dragging; false for a round ring or a mark.</summary>
    public bool IsBox => HalfWidth > 0f && HalfDepth > 0f;

    public bool Contains(Vector3 point)
    {
        Vector3 apart = point - Centre;
        apart.y = 0f;
        if (IsBox)
        {
            Vector3 local = Quaternion.Euler(0f, -Yaw, 0f) * apart;
            return Mathf.Abs(local.x) <= HalfWidth && Mathf.Abs(local.z) <= HalfDepth;
        }

        return apart.sqrMagnitude <= Radius * Radius;
    }

    /// <summary>The box's four corners on the ground, round its edge in turn (a round ring has none: an empty array).</summary>
    public Vector3[] Corners()
    {
        if (!IsBox)
        {
            return System.Array.Empty<Vector3>();
        }

        Quaternion turn = Quaternion.Euler(0f, Yaw, 0f);
        Vector3 right = turn * Vector3.right * HalfWidth;
        Vector3 forward = turn * Vector3.forward * HalfDepth;
        return new[] { Centre - right - forward, Centre + right - forward, Centre + right + forward, Centre - right + forward };
    }

    /// <summary>Whether the two rings share ground (a tree in both would be counted twice away). Boxes against circles by the nearest
    /// point of the box; boxes against boxes by their edges (the separating axis test).</summary>
    public bool Overlaps(RingOrder other)
    {
        if (!IsBox && !other.IsBox)
        {
            Vector3 apart = other.Centre - Centre;
            apart.y = 0f;
            return apart.magnitude < Radius + other.Radius;
        }

        if (IsBox && !other.IsBox)
        {
            return BoxMeetsCircle(this, other.Centre, other.Radius);
        }

        if (!IsBox)
        {
            return BoxMeetsCircle(other, Centre, Radius);
        }

        return BoxesMeet(this, other);
    }

    private static bool BoxMeetsCircle(RingOrder box, Vector3 centre, float radius)
    {
        Vector3 local = Quaternion.Euler(0f, -box.Yaw, 0f) * (centre - box.Centre);
        float x = Mathf.Clamp(local.x, -box.HalfWidth, box.HalfWidth);
        float z = Mathf.Clamp(local.z, -box.HalfDepth, box.HalfDepth);
        float dx = local.x - x;
        float dz = local.z - z;
        return dx * dx + dz * dz < radius * radius;
    }

    // Two boxes on the ground share ground unless some edge's direction separates them (four axes to try).
    private static bool BoxesMeet(RingOrder a, RingOrder b)
    {
        Vector3[] ca = a.Corners();
        Vector3[] cb = b.Corners();
        foreach (Vector3[] corners in new[] { ca, cb })
        {
            for (int i = 0; i < 2; i++)
            {
                Vector3 edge = corners[i + 1] - corners[i];
                var axis = new Vector2(-edge.z, edge.x);
                Project(ca, axis, out float aMin, out float aMax);
                Project(cb, axis, out float bMin, out float bMax);
                if (aMax <= bMin || bMax <= aMin)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Project(Vector3[] corners, Vector2 axis, out float min, out float max)
    {
        min = float.MaxValue;
        max = float.MinValue;
        foreach (Vector3 corner in corners)
        {
            float along = corner.x * axis.x + corner.z * axis.y;
            min = Mathf.Min(min, along);
            max = Mathf.Max(max, along);
        }
    }
}

/// <summary>What a ring worker is at: a painted tree (its terrain and index), a placed tree (a grove's, drawn by NodeStreaming), a rock
/// placed in the scene (a node), or a painted rock (its terrain and index).</summary>
public readonly struct RingTarget
{
    public RingTarget(TerrainTreeFelling felling, TerrainTreeFelling.Standing tree)
    {
        Felling = felling;
        Index = tree.Index;
        Rock = null;
        Painted = null;
        Grove = null;
        Foot = tree.Foot;
        Height = tree.Height;
    }

    public RingTarget(NodeStreaming.Entry grove)
    {
        Felling = null;
        Index = -1;
        Rock = null;
        Painted = null;
        Grove = grove;
        Foot = grove != null ? grove.Foot : default;
        Height = grove != null ? grove.Height : 0f;
    }

    public RingTarget(ResourceNode rock)
    {
        Felling = null;
        Index = -1;
        Rock = rock;
        Painted = null;
        Grove = null;
        Foot = rock != null ? rock.transform.position : default;
        Height = 0f;
    }

    public RingTarget(TerrainNodeHarvesting painted, int index)
    {
        Felling = null;
        Index = index;
        Rock = null;
        Painted = painted;
        Grove = null;
        Foot = painted != null ? painted.PositionOf(index) : default;
        Height = 0f;
    }

    public TerrainTreeFelling Felling { get; }
    public int Index { get; }
    public ResourceNode Rock { get; }
    public TerrainNodeHarvesting Painted { get; }
    /// <summary>A placed tree (a grove's round the Haven), or null.</summary>
    public NodeStreaming.Entry Grove { get; }
    public Vector3 Foot { get; }
    public float Height { get; }

    public bool IsSet => Felling != null || Grove != null || Rock != null || Painted != null;

    /// <summary>True for a rock, placed or painted (a quarry ring's).</summary>
    public bool IsRock => Rock != null || Painted != null;

    /// <summary>What a rock's yield is read from: the placed node, or the painted one's prefab.</summary>
    public ResourceNode RockNode => Rock != null ? Rock : Painted != null ? Painted.PrefabNodeOf(Index) : null;

    /// <summary>Whether it is still there to work (nobody felled or broke it meanwhile).</summary>
    public bool Stands => Rock != null ? !Rock.IsDepleted && Rock.isActiveAndEnabled
        : Painted != null ? Painted.IsPresent(Index)
        : Grove != null ? NodeStreaming.Stands(Grove)
        : Felling != null && Felling.IsStanding(Index);

    /// <summary>Breaks the rock (placed or painted); <paramref name="quietly"/>, with no sound or burst. False when it was already down.</summary>
    public bool Break(bool quietly) => Rock != null ? Rock.BreakDown(quietly) : Painted != null && Painted.BreakByHand(Index, quietly);

    /// <summary>Fells the tree (painted or placed); <paramref name="quietly"/>, with no fall to be seen. False when it was already down.</summary>
    public bool Fell(bool quietly) => Grove != null ? NodeStreaming.FellByHand(Grove, quietly) : Felling != null && Felling.FellByHand(Index);

    /// <summary>
    /// Fells the tree for <paramref name="feller"/> to cut up, as the player's falls (the user, 2026-11-30: "after the tree fell down, it
    /// just disappeared ... The NPC and the player should then need to chop up the tree"): <paramref name="fallen"/> is the tree lying there,
    /// or null when none can be shown (it is down all the same). False when it was already down.
    /// </summary>
    public bool FellToWork(GameObject feller, out FelledTree fallen)
    {
        fallen = null;
        return Grove != null ? NodeStreaming.FellToWork(Grove, feller, out fallen) : Felling != null && Felling.FellToWork(Index, feller, out fallen);
    }
}

/// <summary>
/// The work of rings (WorkerSettings â€º Felling rings, Quarry rings): who works each kind (the Fellers' and Quarriers' jobs), the next tree
/// or rock in a ring, what it gives, the sapling planted after a tree, and the work done while the player is away, laid down on coming
/// home. Plain rules where they can be (RingWorkTests); the scene's terrains through TerrainTreeFelling, its rocks through ResourceNode. A
/// ring worker's own bench comes first, at home and away: they work a ring while it has nothing to work on, so what they bring feeds it.
/// </summary>
public static class RingWork
{
    // Away: seconds towards the next tree or rock, by ring (not saved: one under way when the game is saved starts over).
    private static readonly Dictionary<RingOrder, float> AwayClock = new Dictionary<RingOrder, float>();

    // Trees and rocks a ring worker is at now (walking to it or working it): nobody else takes them, and coming home doesn't lay them down.
    private static readonly HashSet<(TerrainTreeFelling, int)> Claimed = new HashSet<(TerrainTreeFelling, int)>();
    private static readonly HashSet<ResourceNode> ClaimedRocks = new HashSet<ResourceNode>();
    private static readonly HashSet<(TerrainNodeHarvesting, int)> ClaimedPainted = new HashSet<(TerrainNodeHarvesting, int)>();
    private static readonly HashSet<NodeStreaming.Entry> ClaimedGroves = new HashSet<NodeStreaming.Entry>();
    // Painted rocks and placed trees near a ring, gathered for each look (not kept).
    private static readonly List<int> Near = new List<int>();
    private static readonly List<NodeStreaming.Entry> NearGroves = new List<NodeStreaming.Entry>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => ForgetGame();

    /// <summary>Forgets ring work under way (a new game, a load).</summary>
    public static void ForgetGame()
    {
        AwayClock.Clear();
        Claimed.Clear();
        ClaimedRocks.Clear();
        ClaimedPainted.Clear();
        ClaimedGroves.Clear();
        Near.Clear();
        NearGroves.Clear();
        awayWorkers = null;
        awayHelped = null;
    }

    /// <summary>A woodcutter takes this tree (until <see cref="Release"/>).</summary>
    public static void Claim(TerrainTreeFelling felling, int index)
    {
        if (felling != null && index >= 0)
        {
            Claimed.Add((felling, index));
        }
    }

    /// <summary>Lets go of a tree taken with <see cref="Claim"/>.</summary>
    public static void Release(TerrainTreeFelling felling, int index)
    {
        if (felling != null && index >= 0)
        {
            Claimed.Remove((felling, index));
        }
    }

    /// <summary>A ring worker takes this tree or rock (until <see cref="Release(RingTarget)"/>).</summary>
    public static void Claim(RingTarget target)
    {
        if (target.Painted != null)
        {
            ClaimedPainted.Add((target.Painted, target.Index));
        }
        else if (target.Grove != null)
        {
            ClaimedGroves.Add(target.Grove);
        }
        else if (target.Rock != null)
        {
            ClaimedRocks.Add(target.Rock);
        }
        else
        {
            Claim(target.Felling, target.Index);
        }
    }

    /// <summary>Lets go of what <see cref="Claim(RingTarget)"/> took (a rock destroyed meanwhile too: by reference, not Unity's null).</summary>
    public static void Release(RingTarget target)
    {
        if ((object)target.Painted != null)
        {
            ClaimedPainted.Remove((target.Painted, target.Index));
        }
        else if (target.Grove != null)
        {
            ClaimedGroves.Remove(target.Grove);
        }
        else if ((object)target.Rock != null)
        {
            ClaimedRocks.Remove(target.Rock);
        }
        else
        {
            Release(target.Felling, target.Index);
        }
    }

    /// <summary>Whether <paramref name="record"/>'s job fells rings (WorkerSettings â€º Fellers), at work and not paused.</summary>
    public static bool Fells(ResidentRecord record, WorkerSettings settings) => Works(record, RingKind.Fell, settings);

    /// <summary>Whether <paramref name="record"/>'s job works rings of <paramref name="kind"/> (Fellers, Quarriers), at work and not paused.</summary>
    public static bool Works(ResidentRecord record, RingKind kind, WorkerSettings settings)
    {
        IReadOnlyList<JobDefinition> jobs = kind == RingKind.Quarry ? settings.Quarriers : settings.Fellers;
        if (record == null || record.Job == null || record.WorkPaused || jobs == null)
        {
            return false;
        }

        foreach (JobDefinition job in jobs)
        {
            if (job == record.Job)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The kind of ring <paramref name="record"/> works, if any (a job does one kind).</summary>
    public static bool KindFor(ResidentRecord record, WorkerSettings settings, out RingKind kind)
    {
        kind = RingKind.Fell;
        if (Works(record, RingKind.Fell, settings))
        {
            return true;
        }

        kind = RingKind.Quarry;
        return Works(record, RingKind.Quarry, settings);
    }

    /// <summary>Seconds a feller spends on one tree: the chopping (shared by their work speed) and the walk with the logs.</summary>
    public static float SecondsPerTree(float workSpeed, WorkerSettings settings) =>
        settings.ChopSeconds / Mathf.Max(0.1f, workSpeed) + settings.FellWalkSeconds;

    /// <summary>Seconds a quarrier spends on one rock: the breaking (shared by their work speed) and the walk with the stone.</summary>
    public static float SecondsPerRock(float workSpeed, WorkerSettings settings) =>
        settings.QuarrySeconds / Mathf.Max(0.1f, workSpeed) + settings.FellWalkSeconds;

    /// <summary>Seconds of work on one target of a ring of <paramref name="kind"/> at work speed 1, at its tree or rock.</summary>
    public static float WorkSeconds(RingKind kind, WorkerSettings settings) => kind == RingKind.Quarry ? settings.QuarrySeconds : settings.ChopSeconds;

    /// <summary>
    /// The logs a tree of <paramref name="height"/> metres gives a feller: as many as the player's tree worked to the end (felled, every
    /// section cut: TreeChoppingSettings.AllLogs), of the woods the ring's axe tier rolls.
    /// </summary>
    public static List<ItemAmount> Logs(float height, WorkerSettings settings, System.Func<float> random)
    {
        var logs = new List<ItemAmount>();
        TreeChoppingSettings rules = TreeChoppingSettings.Current;
        float size = rules.SizeOf(Mathf.Max(0.5f, height));
        // The Haven's trees: never a raid wood, though the player is on a raid while the ring is felled.
        ChoppableTree.Roll(rules.AllLogs(settings.FellerAxeTier, size), settings.FellerAxeTier, size, random, logs, rules.HomeMaxWoodTier);
        return logs;
    }

    /// <summary>
    /// What one step of cutting up a felled tree hands the resident at it (its limbing, a section: FelledLog.WorkStep): an even share of
    /// the logs still owed over the <paramref name="stepsLeft"/> steps left, the last step all the rest, taken out of <paramref name="left"/>.
    /// The tree gives what Logs said, spread over the work, however many steps the player took meanwhile. Pure.
    /// </summary>
    public static List<ItemAmount> ShareOf(List<ItemAmount> left, int stepsLeft)
    {
        var share = new List<ItemAmount>();
        int total = 0;
        foreach (ItemAmount one in left)
        {
            total += Mathf.Max(0, one.Amount);
        }

        int take = stepsLeft <= 1 ? total : Mathf.CeilToInt(total / (float)stepsLeft);
        for (int i = 0; i < left.Count && take > 0; i++)
        {
            int given = Mathf.Min(take, left[i].Amount);
            if (given <= 0)
            {
                continue;
            }

            share.Add(new ItemAmount(left[i].Item, given));
            left[i] = new ItemAmount(left[i].Item, left[i].Amount - given);
            take -= given;
        }

        left.RemoveAll(one => one.Amount <= 0);
        return share;
    }

    /// <summary>
    /// Whether a quarrier breaks <paramref name="rock"/>: a node a pickaxe gathers, within their pick's tier, gone once gathered, placed in
    /// the scene (not a painted rock's stand-in, which only stands near the player and isn't saved when gathered).
    /// </summary>
    public static bool Quarries(ResourceNode rock, WorkerSettings settings)
    {
        GatheringNodeDefinition definition = rock != null ? rock.Definition : null;
        return Quarries(definition, settings) && (rock.transform.parent == null || !rock.transform.parent.TryGetComponent(out TerrainNodeHarvesting _));
    }

    /// <summary>Whether a quarrier breaks rocks of <paramref name="definition"/> (placed or painted).</summary>
    public static bool Quarries(GatheringNodeDefinition definition, WorkerSettings settings) =>
        definition != null && definition.GatherTool == ToolType.Pickaxe && definition.DepleteOnGather
        && definition.RequiredToolTier <= settings.QuarryPickTier && settings.MayQuarry(definition);

    // A painted rock of a kind a quarrier breaks.
    private static bool QuarriesPainted(TerrainNodeHarvesting painted, int index, WorkerSettings settings)
    {
        ResourceNode node = painted.PrefabNodeOf(index);
        return node != null && Quarries(node.Definition, settings);
    }

    /// <summary>What a rock gives a quarrier: its yield and its burst, rolled as for the player outside a raid (items only).</summary>
    public static List<ItemAmount> Stone(ResourceNode rock)
    {
        var stone = new List<ItemAmount>();
        if (rock == null)
        {
            return stone;
        }

        if (rock.TryGetComponent(out ResourceSource source))
        {
            source.Drops.Roll(0, 1f, stone);
        }

        if (rock.Definition != null && rock.Definition.BurstYields != null)
        {
            rock.Definition.BurstYields.Roll(0, 1f, stone);
        }

        AddQuarryFind(stone, WorkerSettings.Current, Random.value, QuarryFindOpen(WorkerSettings.Current));
        stone.RemoveAll(amount => amount.Item == null || amount.Amount <= 0);
        return stone;
    }

    /// <summary>A rock broken while the player is away: the average one (Away Rock Yield), and a Quarry Find when <paramref name="roll"/>
    /// (0-1) falls under its chance and the quarry is open.</summary>
    public static List<ItemAmount> AwayStone(WorkerSettings settings, float roll)
    {
        var stone = new List<ItemAmount>(settings.AwayRockYield);
        AddQuarryFind(stone, settings, roll, QuarryFindOpen(settings));
        return stone;
    }

    /// <summary>Whether quarriers find <see cref="WorkerSettings.QuarryFind"/> yet: once its quest is done (the Old Quarry remembered).</summary>
    public static bool QuarryFindOpen(WorkerSettings settings) =>
        settings != null && settings.QuarryFind != null
        && (settings.QuarryFindAfter == null || GameSession.Quests.StatusOf(settings.QuarryFindAfter) == QuestStatus.Completed);

    /// <summary>Adds one Quarry Find to <paramref name="into"/> when <paramref name="open"/> and <paramref name="roll"/> (0-1) falls under its
    /// chance (Docs/StoneEconomy_2026-12-02.md: a slow Granite trickle at home). Pure over its inputs.</summary>
    public static void AddQuarryFind(List<ItemAmount> into, WorkerSettings settings, float roll, bool open)
    {
        if (open && into != null && settings != null && settings.QuarryFind != null && roll < settings.QuarryFindChance)
        {
            into.Add(new ItemAmount(settings.QuarryFind, 1));
        }
    }

    /// <summary>The next tree or rock in <paramref name="ring"/>, nearest its centre, that nobody else is at; false when none is left.</summary>
    public static bool NextTarget(RingOrder ring, out RingTarget target)
    {
        target = default;
        if (ring == null)
        {
            return false;
        }

        if (ring.Kind == RingKind.Quarry)
        {
            return NextRock(ring, WorkerSettings.Current, out target);
        }

        float best = float.MaxValue;
        if (NextTree(ring, out TerrainTreeFelling felling, out TerrainTreeFelling.Standing tree))
        {
            target = new RingTarget(felling, tree);
            best = Flat(tree.Foot - ring.Centre);
        }

        // The placed trees too (the groves round the Haven), whichever is nearer the centre.
        NodeStreaming.StandingNear(ring.Centre, ring.Radius, NearGroves);
        foreach (NodeStreaming.Entry grove in NearGroves)
        {
            float apart = Flat(grove.Foot - ring.Centre);
            // A box ring looks within the circle round it, then keeps what the box holds (a round ring holds all of its circle).
            if (apart < best && !ClaimedGroves.Contains(grove) && Fells(grove) && ring.Contains(grove.Foot))
            {
                best = apart;
                target = new RingTarget(grove);
            }
        }

        return target.IsSet;
    }

    // A placed tree an axe fells (as the painted woods, any of the Haven's: the logs follow the ring's axe tier, RingWork.Logs).
    private static bool Fells(NodeStreaming.Entry grove)
    {
        GatheringNodeDefinition kind = NodeStreaming.KindOf(grove);
        return kind != null && kind.GatherTool == ToolType.Axe;
    }

    private static float Flat(Vector3 apart)
    {
        apart.y = 0f;
        return apart.sqrMagnitude;
    }

    /// <summary>The grown tree nearest the ring's centre that nobody else is at, on any terrain under it, or false.</summary>
    public static bool NextTree(RingOrder ring, out TerrainTreeFelling felling, out TerrainTreeFelling.Standing tree)
    {
        felling = null;
        tree = default;
        float best = float.MaxValue;
        foreach (TerrainTreeFelling candidate in TerrainTreeFelling.Active)
        {
            if (candidate == null)
            {
                continue;
            }

            foreach (TerrainTreeFelling.Standing standing in candidate.StandingNear(ring.Centre, ring.Radius, 0f))
            {
                if (Growing(candidate, standing.Index) || Claimed.Contains((candidate, standing.Index)) || !ring.Contains(standing.Foot))
                {
                    continue;
                }

                Vector3 apart = standing.Foot - ring.Centre;
                apart.y = 0f;
                if (apart.sqrMagnitude < best)
                {
                    best = apart.sqrMagnitude;
                    felling = candidate;
                    tree = standing;
                }
            }
        }

        return felling != null;
    }

    /// <summary>The rock (placed or painted) nearest the ring's centre that a quarrier breaks and nobody else is at, or false.</summary>
    public static bool NextRock(RingOrder ring, WorkerSettings settings, out RingTarget rock)
    {
        rock = default;
        float best = float.MaxValue;
        foreach (ResourceNode candidate in ResourceNode.Active)
        {
            if (candidate == null || candidate.IsDepleted || ClaimedRocks.Contains(candidate) || !ring.Contains(candidate.transform.position)
                || !Quarries(candidate, settings))
            {
                continue;
            }

            Vector3 apart = candidate.transform.position - ring.Centre;
            apart.y = 0f;
            if (apart.sqrMagnitude < best)
            {
                best = apart.sqrMagnitude;
                rock = new RingTarget(candidate);
            }
        }

        foreach (TerrainNodeHarvesting painted in TerrainNodeHarvesting.Active)
        {
            if (painted == null)
            {
                continue;
            }

            painted.PresentNear(ring.Centre, ring.Radius, Near);
            foreach (int index in Near)
            {
                if (ClaimedPainted.Contains((painted, index)) || !QuarriesPainted(painted, index, settings) || !ring.Contains(painted.PositionOf(index)))
                {
                    continue;
                }

                Vector3 apart = painted.PositionOf(index) - ring.Centre;
                apart.y = 0f;
                if (apart.sqrMagnitude < best)
                {
                    best = apart.sqrMagnitude;
                    rock = new RingTarget(painted, index);
                }
            }
        }

        return rock.IsSet;
    }

    /// <summary>How many trees (grown, those being chopped too; saplings still growing don't count) or rocks to break stand in the ring
    /// now (at home).</summary>
    public static int Standing(RingOrder ring)
    {
        int count = 0;
        if (ring.Kind == RingKind.Quarry)
        {
            WorkerSettings settings = WorkerSettings.Current;
            foreach (ResourceNode rock in ResourceNode.Active)
            {
                count += rock != null && !rock.IsDepleted && ring.Contains(rock.transform.position) && Quarries(rock, settings) ? 1 : 0;
            }

            foreach (TerrainNodeHarvesting painted in TerrainNodeHarvesting.Active)
            {
                if (painted == null)
                {
                    continue;
                }

                painted.PresentNear(ring.Centre, ring.Radius, Near);
                foreach (int index in Near)
                {
                    count += QuarriesPainted(painted, index, settings) && ring.Contains(painted.PositionOf(index)) ? 1 : 0;
                }
            }

            return count;
        }

        foreach (TerrainTreeFelling candidate in TerrainTreeFelling.Active)
        {
            if (candidate == null)
            {
                continue;
            }

            foreach (TerrainTreeFelling.Standing standing in candidate.StandingNear(ring.Centre, ring.Radius, 0f))
            {
                count += Growing(candidate, standing.Index) || !ring.Contains(standing.Foot) ? 0 : 1;
            }
        }

        NodeStreaming.StandingNear(ring.Centre, ring.Radius, NearGroves);
        foreach (NodeStreaming.Entry grove in NearGroves)
        {
            count += Fells(grove) && ring.Contains(grove.Foot) ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// The tree or rock nearest <paramref name="point"/> within <paramref name="reach"/> that a woodcutter or mason can take and nobody is
    /// at (a mark or an order clicked on the ground: painted trees far from the player have nothing to click). False when none.
    /// </summary>
    public static bool NearestTarget(Vector3 point, float reach, out RingTarget target, out RingKind kind) =>
        NearestTarget(point, reach, null, out target, out kind);

    /// <summary>The same, of <paramref name="only"/> one kind when given (the Keeper's view's mark filter: trees, or rocks).</summary>
    public static bool NearestTarget(Vector3 point, float reach, RingKind? only, out RingTarget target, out RingKind kind)
    {
        kind = RingKind.Fell;
        RingTarget felled = default;
        RingTarget broken = default;
        bool tree = only != RingKind.Quarry && NextTarget(new RingOrder(point, reach, RingKind.Fell), out felled);
        bool rock = only != RingKind.Fell && NextTarget(new RingOrder(point, reach, RingKind.Quarry), out broken);
        target = tree ? felled : broken;
        if (rock && (!tree || Flat(broken.Foot - point) < Flat(felled.Foot - point)))
        {
            target = broken;
            kind = RingKind.Quarry;
        }

        return tree || rock;
    }

    /// <summary>The mark for <paramref name="target"/>: a ring of <see cref="RingOrder.MarkRadius"/> on its foot, seen standing once
    /// (the nearest its middle is taken first: the one marked).</summary>
    public static RingOrder MarkFor(RingTarget target, RingKind kind) =>
        new RingOrder(target.Foot, RingOrder.MarkRadius, kind) { StandingSeen = 1 };

    /// <summary>Takes away the marks with nothing left in them (the player took the tree or rock first, or it was laid down at home).</summary>
    public static void ClearSpentMarks(SettlementState home)
    {
        if (home == null || TerrainTreeFelling.Active.Count == 0)
        {
            return;
        }

        List<RingOrder> spent = null;
        foreach (RingOrder ring in home.Rings)
        {
            if (ring.IsMark && ring.PendingFells == 0 && Standing(ring) == 0)
            {
                (spent ??= new List<RingOrder>()).Add(ring);
            }
        }

        if (spent != null)
        {
            foreach (RingOrder ring in spent)
            {
                home.RemoveRing(ring);
            }
        }
    }

    /// <summary>Whether something in a quarry ring grows back once broken (a stone outcrop): the ring stays, a quarry for good. Never a
    /// mark: one rock, taken once.</summary>
    public static bool Regrows(RingOrder ring)
    {
        if (ring.Kind != RingKind.Quarry || ring.IsMark)
        {
            return false;
        }

        WorkerSettings settings = WorkerSettings.Current;
        foreach (ResourceNode rock in ResourceNode.Active)
        {
            if (rock != null && rock.Definition != null && rock.Definition.RegrowsAfter > 0f && ring.Contains(rock.transform.position)
                && Quarries(rock, settings))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a ring with <paramref name="standing"/> left is done: nothing to work, and (a quarry) nothing that grows back.</summary>
    public static bool IsDone(int standing, bool regrows) => standing == 0 && !regrows;

    // A sapling still growing (planted by the forester, or by hand) is left standing.
    private static bool Growing(TerrainTreeFelling felling, int index) => PlantedTrees.Current != null && PlantedTrees.Current.IsGrowing(felling, index);

    /// <summary>A sapling where a tree came down (the forester), if the Haven plants and the ground takes one. False when it didn't.</summary>
    public static bool Replant(Vector3 foot, WorkerSettings settings) =>
        settings.Sapling != null && PlantedTrees.Current != null && PlantedTrees.Current.TryPlant(foot, settings.Sapling, out _);

    /// <summary>The ring done: saplings where they didn't take before, now that the trees round them are down.</summary>
    public static void ReplantLeft(RingOrder ring, WorkerSettings settings)
    {
        foreach (Vector3 foot in ring.Unplanted)
        {
            Replant(foot, settings);
        }

        ring.Unplanted.Clear();
    }

    /// <summary>
    /// The player away (SettlementSystem): <paramref name="seconds"/> more of each kind's ring workers' work: those at home (not the one
    /// along) whose bench has nothing to work on and who have no scaffold to raise, each for their kind's share of the time (working
    /// hours). Each tree or rock done gives what an average one does to the chests (what they can't take waits for the portal:
    /// ItemDelivery.ToStores) and is laid down at home later (PendingFells), up to what was last seen standing. The first ring of each kind
    /// with something left takes that kind's work.
    /// </summary>
    public static void WorkAway(SettlementState home, StashStorage stash, float seconds, ResidentDefinition along, WorkerSettings settings)
    {
        if (home.Rings.Count == 0 || seconds <= 0f)
        {
            return;
        }

        awayHelped?.Clear();
        WorkAway(home, stash, seconds, along, settings, RingKind.Fell);
        WorkAway(home, stash, seconds, along, settings, RingKind.Quarry);
    }

    // Helpers of other trades already working a kind this pass (one kind each).
    private static HashSet<ResidentRecord> awayHelped;

    // A ring of <paramref name="kind"/> at home with something left in it (what the away work counts by).
    private static bool HasWorkAway(SettlementState home, RingKind kind)
    {
        foreach (RingOrder ring in home.Rings)
        {
            if (ring.Kind == kind && ring.StandingSeen >= 0 && ring.StandingSeen - ring.PendingFells > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void WorkAway(SettlementState home, StashStorage stash, float seconds, ResidentDefinition along, WorkerSettings settings, RingKind kind)
    {
        // Nothing of this kind to work: nobody is taken for it (helpers stay free for the other kind: the review of 2026-12-01).
        if (!HasWorkAway(home, kind))
        {
            return;
        }

        // The rings in the order they are worked, as at home (ResidentLife.RingToWork): a marked tree or rock first, then the keeper's
        // priority, then as they were set (bug hunt 2026-12-01: away, the first ring in the list took all the work, past marks and a High
        // ring).
        List<RingOrder> order = AwayOrder(home, kind);
        float speed = 0f;
        foreach (ResidentRecord record in home.Residents)
        {
            if (record.Resident == along || !Works(record, kind, settings) || ResidentsOut.Now(home, record, along))
            {
                continue;
            }

            // Their own bench first, and a scaffold waiting. Away a busy bench goes on making (WorkerProduction) whatever the rings do, so
            // its worker is never counted at a ring too (the review of 2026-12-01: both at once).
            StationQueue bench = WorkerProduction.QueueOf(home, record);
            if (BenchBusy(bench) || (home.ScaffoldsWantHands && ResidentBuilders.Builds(record, along)))
            {
                continue;
            }

            // A practised feller or quarrier counts for more, and how they are that day as at home (ResidentLife.WorkPace).
            float share = kind == RingKind.Quarry ? settings.AwayQuarryShare : settings.AwayFellingShare;
            speed += share * ResidentLife.WorkPace(record, SkillOf(kind));
            (awayWorkers ??= new List<ResidentRecord>()).Add(record);
        }

        // Nobody of the trade free: free hands of other trades work it, as at home (WorkPriorities_2026-11-30; the review found away
        // marks and rings froze with no woodcutter or mason). One helper helps one kind a pass.
        if (speed <= 0f)
        {
            foreach (ResidentRecord record in home.Residents)
            {
                // A mason with stone of their own to break (or a woodcutter with trees) works that, as at home.
                if (record.Resident == along || record.WorkPaused || Works(record, kind, settings) || ResidentsOut.Now(home, record, along)
                    || (awayHelped != null && awayHelped.Contains(record))
                    || (KindFor(record, settings, out RingKind own) && own != kind && HasWorkAway(home, own)))
                {
                    continue;
                }

                StationQueue bench = WorkerProduction.QueueOf(home, record);
                if (BenchBusy(bench) || (home.ScaffoldsWantHands && (ResidentBuilders.Builds(record, along)
                    || ResidentBuilders.Helps(record, along))))
                {
                    continue;
                }

                float share = kind == RingKind.Quarry ? settings.AwayQuarryShare : settings.AwayFellingShare;
                speed += share * ResidentLife.WorkPace(record, SkillOf(kind));
                (awayWorkers ??= new List<ResidentRecord>()).Add(record);
                (awayHelped ??= new HashSet<ResidentRecord>()).Add(record);
            }
        }

        if (speed <= 0f)
        {
            awayWorkers?.Clear();
            return;
        }

        // The first ring in that order takes the work; one never looked at waits to be seen (AwayOrder leaves it out).
        foreach (RingOrder ring in order)
        {
            AwayClock.TryGetValue(ring, out float clock);
            // Faster on the Haven's remembered lands, as at home (Territory.WorkPaceAt).
            clock += seconds * speed * Territory.WorkPaceAt(ring.Centre);
            float each = kind == RingKind.Quarry ? SecondsPerRock(1f, settings) : SecondsPerTree(1f, settings);
            while (clock >= each && ring.StandingSeen - ring.PendingFells > 0)
            {
                clock -= each;
                ring.PendingFells++;
                // Each who worked it learns a share of the tree or rock (ResidentTalents).
                foreach (ResidentRecord worker in awayWorkers)
                {
                    ResidentTalents.Practise(worker, SkillOf(kind), 1,
                        LevelingSettings.Current.TierExperience(1) * PeopleSettings.Current.RingPractice / awayWorkers.Count);
                }

                IEnumerable<ItemAmount> gives = kind == RingKind.Quarry ? AwayStone(settings, Random.value) : Logs(settings.AverageTreeHeight, settings, () => Random.value);
                foreach (ItemAmount given in gives)
                {
                    if (given.Item != null && given.Amount > 0)
                    {
                        // What the full chests can't take waits for the portal, told once as it is set down there (people-v1: it was
                        // dropped unsaid). All of it came home, so the log counts it all, as a foray's does.
                        ItemDelivery.ToStores(given.Item, given.Amount, stash.Items, home, unsaid: true);
                        PlaytestLogger.Note(PlaytestLog.CameHome, kind == RingKind.Quarry ? "QuarryAway" : "FellAway", given.Amount, given.Item.Id);
                    }
                }
            }

            AwayClock[ring] = clock;
            awayWorkers.Clear();
            return;
        }

        awayWorkers?.Clear();
    }

    // The rings of a kind with work left, in the order they are worked away: marks, then priority, then as set (a stable sort).
    private static List<RingOrder> AwayOrder(SettlementState home, RingKind kind) => home.Rings
        .Where(ring => ring.Kind == kind && ring.StandingSeen >= 0 && ring.StandingSeen - ring.PendingFells > 0)
        .OrderByDescending(ring => ring.IsMark ? 1 : 0).ThenByDescending(ring => (int)ring.Priority).ToList();

    private static bool BenchBusy(StationQueue bench) => bench != null && !bench.IsIdle && !bench.Blocked;

    // Who worked the rings this stretch away, for their practice; cleared after each.
    private static List<ResidentRecord> awayWorkers;

    private static ProficiencyDefinition SkillOf(RingKind kind) =>
        kind == RingKind.Quarry ? PeopleSettings.Current.QuarrySkill : PeopleSettings.Current.FellingSkill;

    /// <summary>
    /// At home again: the trees felled and rocks broken while away are laid down (nearest the centre first, none a ring worker is already
    /// at), trees with their saplings; each ring's standing work noted, and rings done are removed. Only in the game that keeps the
    /// Haven, and only once a terrain is up to lay them on.
    /// </summary>
    public static void SettleAtHome(SettlementState home, WorkerSettings settings)
    {
        if (TerrainTreeFelling.Active.Count == 0)
        {
            return;
        }

        var done = new List<RingOrder>();
        foreach (RingOrder ring in home.Rings)
        {
            for (; ring.PendingFells > 0; ring.PendingFells--)
            {
                if (!NextTarget(ring, out RingTarget target))
                {
                    ring.PendingFells = 0;
                    break;
                }

                if (target.IsRock)
                {
                    // Its stone went to the chests while away; quietly, as it fell long ago.
                    target.Break(true);
                }
                // A grove's placed tree grows back by itself: no sapling on its spot.
                else if (target.Fell(true) && target.Grove == null && !Replant(target.Foot, settings))
                {
                    ring.Unplanted.Add(target.Foot);
                }
            }

            ring.StandingSeen = Standing(ring);
            if (IsDone(ring.StandingSeen, Regrows(ring)))
            {
                ReplantLeft(ring, settings);
                done.Add(ring);
            }
        }

        foreach (RingOrder ring in done)
        {
            home.RemoveRing(ring);
        }
    }
}
