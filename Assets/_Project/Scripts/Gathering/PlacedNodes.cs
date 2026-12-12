using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The placed trees and rocks of a remembered place that keep no save of their own: no SaveableEntity (the World Builder's generated
/// ones, and the trees NodeStreaming draws as bare meshes, which it can only take while they have none). Of 727 trees round the Haven
/// 718 were such, and 187 of its 198 boulders (2026-11-29): one felled or quarried stood again after a reload, and in co-op only the
/// player who took it saw it gone (the user: "chopping trees aren't synced in multiplayer"). They are remembered here by kind and
/// place, with the woods (TerrainTreeMemory, which co-op shares like any saved thing): each one gathered, as its own node saves it.
/// Plain C#.
/// </summary>
public static class PlacedNodes
{
    private const float Grid = 10f; // keys to a tenth of a metre

    // A placed node's key, made once (they don't move); null for one that isn't placed. A friend's change is applied to the woods
    // whenever any of it changes, and the mark is looked at twice a second: strings made each time added up.
    private static ConditionalWeakTable<ResourceNode, string> keys = new ConditionalWeakTable<ResourceNode, string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => keys = new ConditionalWeakTable<ResourceNode, string>();

    /// <summary>The key of a placed node: its kind and where it stands.</summary>
    public static string KeyOf(GatheringNodeDefinition kind, Vector3 at) =>
        $"{kind.name}@{Mathf.RoundToInt(at.x * Grid)},{Mathf.RoundToInt(at.y * Grid)},{Mathf.RoundToInt(at.z * Grid)}";

    /// <summary>A key without its height: the ground under a tree or a rock may have been shaped anew since it was saved (the Haven's outer
    /// ring, the world map's step 5), and no two of a kind stand on one spot.</summary>
    public static string WithoutHeight(string key)
    {
        int first = key.LastIndexOf('@') is int at && at >= 0 ? key.IndexOf(',', at) : -1, last = key.LastIndexOf(',');
        return first >= 0 && last > first ? key.Remove(first, last - first) : key;
    }

    /// <summary>True for a node in <paramref name="scene"/> that keeps no save of its own and is no terrain's stand-in.</summary>
    public static bool IsPlaced(ResourceNode node, Scene scene) => node != null && node.gameObject.scene == scene && KeyOf(node) != null;

    // Its key, or null when it isn't a placed node (it saves itself, or stands in for a painted one on a terrain).
    private static string KeyOf(ResourceNode node)
    {
        if (keys.TryGetValue(node, out string known))
        {
            return known;
        }

        string key = node.Definition != null && !node.TryGetComponent(out SaveableEntity _) && node.GetComponentInParent<Terrain>() == null
            ? KeyOf(node.Definition, node.transform.position)
            : null;
        keys.Add(node, key);
        return key;
    }

    /// <summary>The placed nodes gathered in <paramref name="scene"/> now, by key, each with its own saved state: those that stand where
    /// <paramref name="kept"/> says (each land of a world keeps its own: TerrainTreeMemory.Keeps).</summary>
    public static void Gathered(Scene scene, List<string> into, List<string> states, Predicate<Vector3> kept)
    {
        into.Clear();
        states.Clear();
        foreach (ResourceNode node in ResourceNode.Active)
        {
            if (node != null && node.IsDepleted && IsPlaced(node, scene) && kept(node.transform.position))
            {
                into.Add(KeyOf(node));
                states.Add(node.CaptureState());
            }
        }
    }

    /// <summary>A number that changes when a placed node is gathered or grows back in <paramref name="scene"/> where
    /// <paramref name="kept"/> says (co-op compares it).</summary>
    public static int Mark(Scene scene, Predicate<Vector3> kept)
    {
        unchecked
        {
            int mark = 0;
            foreach (ResourceNode node in ResourceNode.Active)
            {
                if (node != null && node.IsDepleted && IsPlaced(node, scene) && kept(node.transform.position))
                {
                    mark += KeyOf(node).GetHashCode() * 31 + 7;
                }
            }

            return mark;
        }
    }

    /// <summary>
    /// Lays down the placed nodes <paramref name="wanted"/> names (key to saved state) as they were saved, or in a friend's game, and
    /// takes each found out of it; what is left wasn't found yet (its scene still coming up). Never stands one up: each game grows its
    /// own back on its timers, as the painted woods do.
    /// </summary>
    public static void Restore(Scene scene, Dictionary<string, string> wanted, bool seen = false)
    {
        LayDown(scene, wanted, key => wanted.ContainsKey(key) ? key : null, seen);
        if (wanted.Count == 0)
        {
            return;
        }

        var byPlace = new Dictionary<string, string>();
        foreach (string key in wanted.Keys)
        {
            byPlace[WithoutHeight(key)] = key;
        }

        LayDown(scene, wanted, key => byPlace.TryGetValue(WithoutHeight(key), out string saved) && wanted.ContainsKey(saved) ? saved : null, seen);
    }

    // savedKey: the saved key a node's own key answers to, or null.
    private static void LayDown(Scene scene, Dictionary<string, string> wanted, Func<string, string> savedKey, bool seen)
    {
        if (wanted.Count == 0)
        {
            return;
        }

        var found = new List<(ResourceNode node, string key)>();
        foreach (ResourceNode node in ResourceNode.Active)
        {
            string own = node != null && node.gameObject.scene == scene ? KeyOf(node) : null;
            string key = own != null ? savedKey(own) : null;
            if (key != null)
            {
                found.Add((node, key));
            }
        }

        foreach ((ResourceNode node, string key) in found)
        {
            if (wanted.TryGetValue(key, out string state))
            {
                LayDown(node, state, seen);
                wanted.Remove(key);
            }
        }

        // Trees drawn as bare meshes: woken to be laid down (each keeps its live copy while it is down).
        if (wanted.Count > 0)
        {
            foreach ((ResourceNode node, string key) in NodeStreaming.WakeAll(scene, savedKey))
            {
                if (wanted.TryGetValue(key, out string state))
                {
                    LayDown(node, state, seen);
                    wanted.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// In a friend's Haven (co-op): the placed nodes gathered here that the host's game has standing again (not among
    /// <paramref name="stillGone"/>) grow back, as theirs did. Only those gone longer than <paramref name="settled"/> seconds: one this
    /// player gathered a moment ago may not have reached the host's list yet. Only where <paramref name="kept"/> says: the list is one
    /// land's, and the others' nodes are not on it.
    /// </summary>
    public static void GrowBackAllBut(Scene scene, ICollection<string> stillGone, float settled, Predicate<Vector3> kept)
    {
        var standing = new List<ResourceNode>();
        foreach (ResourceNode node in ResourceNode.Active)
        {
            if (node != null && node.IsDepleted && Time.time - node.DepletedAt >= settled && node.gameObject.scene == scene
                && kept(node.transform.position))
            {
                string key = KeyOf(node);
                if (key != null && !stillGone.Contains(key))
                {
                    standing.Add(node);
                }
            }
        }

        foreach (ResourceNode node in standing)
        {
            node.GrowBackNow();
        }
    }

    // seen: a friend took it just now (co-op): a tree near the player comes down to be seen first (ChoppableTree.FallSeen).
    private static void LayDown(ResourceNode node, string state, bool seen)
    {
        if (node == null || node.IsDepleted)
        {
            return;
        }

        if (seen && node.TryGetComponent(out ChoppableTree tree) && tree.IsStanding && Player.Current != null
            && (node.transform.position - Player.Current.transform.position).sqrMagnitude <= SeenReach * SeenReach)
        {
            tree.FallSeen();
        }

        node.RestoreState(state);
    }

    private const float SeenReach = 120f;
}
