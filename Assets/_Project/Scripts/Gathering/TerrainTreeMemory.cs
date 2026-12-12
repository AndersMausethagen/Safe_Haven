using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Remembers which painted terrain trees are felled (TerrainTreeFelling) in the game's save, so a cleared stretch of the Haven's woods
/// stays cleared after a raid or a reload. With Keep Felled (the Haven) a tree that comes down never grows back by itself:
/// saplings planted there (PlantedTrees, which keeps its own trees) are how the woods return. On the terrain beside a
/// SaveableEntity; the Haven world generator adds both. Felled trees are kept by their index among the trees the terrain was
/// made with, so regenerating the woods starts them all standing again. The painted rocks gathered or quarried
/// (TerrainNodeHarvesting) are kept the same way, with their time to grow back; saves from before keep none.
/// In a world of several lands each terrain has its own, which keeps its own trees and the placed nodes that stand on it (Keeps).
/// </summary>
[RequireComponent(typeof(Terrain))]
public sealed class TerrainTreeMemory : MonoBehaviour, ISaveable, ISharedState
{
    [Serializable]
    private sealed class State
    {
        public int treeCount;
        public List<int> indices = new List<int>();
        public List<float> secondsLeft = new List<float>();
        /// <summary>Painted rocks gone (TerrainNodeHarvesting), by index, and the seconds until each grows back (-1: never).</summary>
        public List<int> rocks = new List<int>();
        public List<float> rockSecondsLeft = new List<float>();
        /// <summary>The home day and raid count each waits for (Regrowth.HomeDue), 0 when none; saves from before have neither.</summary>
        public List<int> rockDays = new List<int>();
        public List<int> rockRaids = new List<int>();
        /// <summary>Placed trees and rocks gathered that keep no save of their own (PlacedNodes), by key, each with its node's own state.</summary>
        public List<string> placed = new List<string>();
        public List<string> placedStates = new List<string>();
    }

    // Placed nodes saved gathered that weren't found yet (their scene still coming up), and until when they are looked for.
    private readonly Dictionary<string, string> pending = new Dictionary<string, string>();
    private float lookUntil;
    private readonly List<string> placedKeys = new List<string>();
    private readonly List<string> placedStates = new List<string>();

    private const float Forever = -1f;

    [Tooltip("A tree that comes down stays down (the Haven): only planted saplings grow back.")]
    [SerializeField] private bool keepFelled = true;

    public bool KeepsFelled => keepFelled;

    // The trees the terrain was made with; planted ones come after them and are PlantedTrees' to keep.
    private int MadeWith(Terrain terrain) =>
        TryGetComponent(out PlantedTrees planted) ? planted.BaseCount : terrain.terrainData.treeInstanceCount;

    public string SaveKey => "felledTrees";

    private static readonly List<TerrainTreeMemory> loaded = new List<TerrainTreeMemory>();

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => loaded.Clear();

    private Predicate<Vector3> keeps;

    private void OnEnable()
    {
        keeps = Keeps;
        loaded.Add(this);
    }

    private void OnDisable() => loaded.Remove(this);

    /// <summary>
    /// Whether a placed tree or rock at <paramref name="at"/> is this terrain's to keep: one that stands on it, and for the first of the
    /// scene's terrains (by where they lie, so a friend's game says the same) those that stand on no terrain with a memory. Alone in
    /// its scene it keeps them all.
    /// </summary>
    public bool Keeps(Vector3 at)
    {
        TerrainTreeMemory first = this;
        foreach (TerrainTreeMemory each in loaded)
        {
            if (each == null || each == this || each.gameObject.scene != gameObject.scene)
            {
                continue;
            }

            if (each.Holds(at))
            {
                return false;
            }

            Vector3 mine = first.transform.position, other = each.transform.position;
            if (other.x < mine.x || (Mathf.Approximately(other.x, mine.x) && other.z < mine.z))
            {
                first = each;
            }
        }

        return first == this || Holds(at);
    }

    // On this terrain: its west and south edges are its own, its east and north ones the next terrain's.
    private bool Holds(Vector3 at)
    {
        Vector3 corner = transform.position, size = GetComponent<Terrain>().terrainData.size;
        return at.x >= corner.x && at.z >= corner.z && at.x < corner.x + size.x && at.z < corner.z + size.z;
    }

    bool ISharedState.IsShared => true;

    int ISharedState.SharedMark =>
        (TryGetComponent(out TerrainTreeFelling felling) ? felling.FelledMark : 0) + (TryGetComponent(out TerrainNodeHarvesting rocks) ? rocks.GoneMark : 0)
        + PlacedNodes.Mark(gameObject.scene, keeps ?? Keeps);

    // Placed nodes saved gathered and not found as the save was put back: looked for once a second while the place comes up.
    private float nextLook;

    // Up and running: a felled tree restored now is a friend's felling just made (co-op), not a save laid down, and comes down to be seen.
    private bool live;

    private void Start() => live = true;

    private void Update()
    {
        // Looked for a while; one still not found stays saved as it was (CaptureState), so a later load lays it down.
        if (pending.Count == 0 || Time.time < nextLook || Time.time > lookUntil)
        {
            return;
        }

        nextLook = Time.time + 1f;
        PlacedNodes.Restore(gameObject.scene, pending);
    }

    public string CaptureState()
    {
        Terrain terrain = GetComponent<Terrain>();
        bool trees = terrain.TryGetComponent(out TerrainTreeFelling felling) && felling.FelledCount > 0;
        bool rocks = terrain.TryGetComponent(out TerrainNodeHarvesting harvesting) && harvesting.TakenCount > 0;
        PlacedNodes.Gathered(gameObject.scene, placedKeys, placedStates, keeps ?? Keeps);
        // Still looked for (their scene not up yet when this is saved again): kept as they were.
        foreach (KeyValuePair<string, string> waiting in pending)
        {
            placedKeys.Add(waiting.Key);
            placedStates.Add(waiting.Value);
        }

        // Nothing gone is said too in co-op (an empty list): left unsaid, a friend never heard the last rock grow back (each grows back
        // only as the host's game says, GrowBackAllBut).
        if (!trees && !rocks && placedKeys.Count == 0 && (CoopSession.Current == null || !CoopSession.Current.IsActive))
        {
            return null;
        }

        var state = new State { treeCount = MadeWith(terrain) };
        state.placed.AddRange(placedKeys);
        state.placedStates.AddRange(placedStates);
        if (trees)
        {
            foreach ((int index, float secondsLeft) in felling.FelledNow())
            {
                if (index >= state.treeCount)
                {
                    continue;
                }

                state.indices.Add(index);
                state.secondsLeft.Add(float.IsPositiveInfinity(secondsLeft) ? Forever : secondsLeft);
            }
        }

        if (rocks)
        {
            foreach ((int index, float secondsLeft) in harvesting.GoneNow())
            {
                if (index < state.treeCount)
                {
                    state.rocks.Add(index);
                    state.rockSecondsLeft.Add(float.IsPositiveInfinity(secondsLeft) ? Forever : secondsLeft);
                    (int day, int raid) due = harvesting.HomeDueOf(index);
                    state.rockDays.Add(due.day);
                    state.rockRaids.Add(due.raid);
                }
            }
        }

        return JsonUtility.ToJson(state);
    }

    public void RestoreState(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return;
        }

        State state = JsonUtility.FromJson<State>(json);
        Terrain terrain = GetComponent<Terrain>();
        // The placed trees and rocks are kept by where they stand, not by the woods' count: theirs apply whatever the terrain holds.
        if (state != null && state.placed != null)
        {
            for (int i = 0; i < state.placed.Count && i < state.placedStates.Count; i++)
            {
                pending[state.placed[i]] = state.placedStates[i];
            }

            // All at once (a friend's change brings the whole list again), and what isn't found yet looked for as the place comes up.
            PlacedNodes.Restore(gameObject.scene, pending, live && !SceneTransition.IsBusy);
            lookUntil = Time.time + 30f;
        }

        // Saved against other woods: nothing of it applies, unless the woods were edited since and a remap says where each saved
        // tree stands now (TerrainTreeRemaps).
        if (state == null)
        {
            return;
        }

        int madeWith = MadeWith(terrain);
        int[] remap = null;
        if (state.treeCount != madeWith)
        {
            remap = TerrainTreeRemaps.Find(terrain.terrainData, state.treeCount, madeWith);
            if (remap == null)
            {
                return;
            }
        }

        int Now(int saved) => remap == null ? saved : saved >= 0 && saved < remap.Length ? remap[saved] : -1;
        TerrainTreeFelling felling = TerrainTreeFelling.On(terrain);
        // Restored again in a friend's Haven (co-op), felled trees add up: each game grows its own back on its timers, so a
        // friend's list without a tree felled here a moment ago never stands that tree back up.
        for (int i = 0; i < state.indices.Count && i < state.secondsLeft.Count; i++)
        {
            int index = Now(state.indices[i]);
            if (index >= 0)
            {
                felling.RestoreFelled(index, state.secondsLeft[i] < 0f ? float.PositiveInfinity : state.secondsLeft[i], live && !SceneTransition.IsBusy);
            }
        }

        if (state.rocks != null && state.rocks.Count > 0)
        {
            TerrainNodeHarvesting harvesting = TerrainNodeHarvesting.On(terrain);
            for (int i = 0; i < state.rocks.Count && i < state.rockSecondsLeft.Count; i++)
            {
                int rock = Now(state.rocks[i]);
                if (rock < 0)
                {
                    continue;
                }

                harvesting.RestoreGone(rock, state.rockSecondsLeft[i] < 0f ? float.PositiveInfinity : state.rockSecondsLeft[i],
                    state.rockDays != null && i < state.rockDays.Count ? state.rockDays[i] : 0,
                    state.rockRaids != null && i < state.rockRaids.Count ? state.rockRaids[i] : 0);
            }
        }

        // Trees the edit added that stand where this save already has a building: felled for good once it is up.
        if (remap != null)
        {
            ClearNewTreesUnderBuildings(remap, felling);
        }

        // A guest's copy of the host's Haven: what the host's game has standing again stands again here, as only it counts the time.
        if (live && HavenVisit.InHostsHaven)
        {
            TerrainNodeHarvesting.On(terrain).GrowBackAllBut(new HashSet<int>(state.rocks ?? new List<int>()), SettledSeconds);
            PlacedNodes.GrowBackAllBut(gameObject.scene, new HashSet<string>(state.placed ?? new List<string>()), SettledSeconds, keeps ?? Keeps);
        }
    }

    private void ClearNewTreesUnderBuildings(int[] remap, TerrainTreeFelling felling)
    {
        var known = new HashSet<int>();
        foreach (int index in remap)
        {
            if (index >= 0) known.Add(index);
        }

        StartCoroutine(ClearWhenBuilt(known, felling));
    }

    // The save's buildings come up with the scene: look once they stand (a few frames on), and fell any new tree inside one.
    private System.Collections.IEnumerator ClearWhenBuilt(HashSet<int> known, TerrainTreeFelling felling)
    {
        yield return new WaitForSeconds(1f);
        while (SceneTransition.IsBusy)
        {
            yield return null;
        }

        Terrain terrain = GetComponent<Terrain>();
        TerrainData data = terrain.terrainData;
        int made = MadeWith(terrain);
        var footprints = new List<Bounds>();
        foreach (BuildingObject building in FindObjectsByType<BuildingObject>(FindObjectsInactive.Exclude))
        {
            if (building.gameObject.scene != gameObject.scene) continue;
            foreach (Collider c in building.GetComponentsInChildren<Collider>())
            {
                if (!c.isTrigger) footprints.Add(c.bounds);
            }
        }

        if (footprints.Count == 0)
        {
            yield break;
        }

        TreeInstance[] trees = data.treeInstances;
        Vector3 origin = terrain.transform.position, size = data.size;
        TerrainNodeHarvesting rocks = TerrainNodeHarvesting.On(terrain);
        for (int i = 0; i < made && i < trees.Length; i++)
        {
            if (known.Contains(i)) continue;
            var at = new Vector3(origin.x + trees[i].position.x * size.x, 0f, origin.z + trees[i].position.z * size.z);
            foreach (Bounds b in footprints)
            {
                if (at.x > b.min.x - 1f && at.x < b.max.x + 1f && at.z > b.min.z - 1f && at.z < b.max.z + 1f)
                {
                    // Only a tree is seen coming down. A new wall, fence or rock under a building just isn't there: a gatherable one is
                    // taken as a gathered rock for good (its stand-in, if one was made near the player, goes too, so it can't come back).
                    GameObject prefab = PaintedColliders.Source(data.treePrototypes[trees[i].prototypeIndex].prefab);
                    bool tree = prefab != null && prefab.GetComponent<ChoppableTree>() != null;
                    if (!tree && rocks != null && rocks.ClearForGood(i))
                    {
                        break;
                    }

                    felling.RestoreFelled(i, float.PositiveInfinity, tree);
                    break;
                }
            }
        }
    }

    // Gone at least this long before the host's word can stand it again: one just gathered here may not be on the host's list yet.
    private const float SettledSeconds = 5f;
}
