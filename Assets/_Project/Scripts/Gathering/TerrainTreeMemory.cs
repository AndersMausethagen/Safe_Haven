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

    bool ISharedState.IsShared => true;

    int ISharedState.SharedMark =>
        (TryGetComponent(out TerrainTreeFelling felling) ? felling.FelledMark : 0) + (TryGetComponent(out TerrainNodeHarvesting rocks) ? rocks.GoneMark : 0)
        + PlacedNodes.Mark(gameObject.scene);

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
        PlacedNodes.Gathered(gameObject.scene, placedKeys, placedStates);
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

        // Saved against other woods (the world was generated again): nothing of it applies.
        if (state == null || state.treeCount != MadeWith(terrain))
        {
            return;
        }

        TerrainTreeFelling felling = TerrainTreeFelling.On(terrain);
        // Restored again in a friend's Haven (co-op), felled trees add up: each game grows its own back on its timers, so a
        // friend's list without a tree felled here a moment ago never stands that tree back up.
        for (int i = 0; i < state.indices.Count && i < state.secondsLeft.Count; i++)
        {
            felling.RestoreFelled(state.indices[i], state.secondsLeft[i] < 0f ? float.PositiveInfinity : state.secondsLeft[i], live && !SceneTransition.IsBusy);
        }

        if (state.rocks != null && state.rocks.Count > 0)
        {
            TerrainNodeHarvesting harvesting = TerrainNodeHarvesting.On(terrain);
            for (int i = 0; i < state.rocks.Count && i < state.rockSecondsLeft.Count; i++)
            {
                harvesting.RestoreGone(state.rocks[i], state.rockSecondsLeft[i] < 0f ? float.PositiveInfinity : state.rockSecondsLeft[i],
                    state.rockDays != null && i < state.rockDays.Count ? state.rockDays[i] : 0,
                    state.rockRaids != null && i < state.rockRaids.Count ? state.rockRaids[i] : 0);
            }
        }

        // A guest's copy of the host's Haven: what the host's game has standing again stands again here, as only it counts the time.
        if (live && HavenVisit.InHostsHaven)
        {
            TerrainNodeHarvesting.On(terrain).GrowBackAllBut(new HashSet<int>(state.rocks ?? new List<int>()), SettledSeconds);
            PlacedNodes.GrowBackAllBut(gameObject.scene, new HashSet<string>(state.placed ?? new List<string>()), SettledSeconds);
        }
    }

    // Gone at least this long before the host's word can stand it again: one just gathered here may not be on the host's list yet.
    private const float SettledSeconds = 5f;
}
