using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where the player went on the last raid, for the results screen's "Where you went" (redesign R6, the UI review of 2026-12-07;
/// Hunt: Showdown's and Tarkov's match summaries draw the route with what happened along it): the path walked, sampled every few
/// metres, the creatures the player brought down, and where the raid ended, on a copy of the raid's painted map. RaidDirector starts it
/// when the clock does, feeds it the player's place each frame and ends it before the raid scene goes; the results screen, in its own
/// scene, reads what is left. Only for this session: nothing here is saved.
/// </summary>
public static class RaidRoute
{
    public enum MarkKind
    {
        Kill,
        Extracted,
        Fell,
    }

    public readonly struct Mark
    {
        public Mark(Vector2 at, MarkKind kind)
        {
            At = at;
            Kind = kind;
        }

        public Vector2 At { get; }
        public MarkKind Kind { get; }
    }

    private const float StepMetres = 6f;
    private const int MostPoints = 600;
    private const int MostMarks = 120;

    private static readonly List<Vector2> path = new List<Vector2>();
    private static readonly List<Mark> marks = new List<Mark>();
    private static GameObject walker;

    /// <summary>The raid's ground (x and z), as its map shows it.</summary>
    public static Rect Area { get; private set; }

    /// <summary>The path walked, on the ground's x and z, oldest first.</summary>
    public static IReadOnlyList<Vector2> Path => path;

    public static IReadOnlyList<Mark> Marks => marks;

    /// <summary>A copy of the raid's painted map, kept past the raid scene; null when it had none.</summary>
    public static Texture Map { get; private set; }

    /// <summary>True once a raid has ended with a route to show.</summary>
    public static bool HasRoute => !recording && path.Count > 1;

    private static bool recording;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        path.Clear();
        marks.Clear();
        walker = null;
        recording = false;
        Damageable.AnyDied -= OnDied;
        Map = null;
        Area = default;
    }

    /// <summary>A raid's clock has started: a new route.</summary>
    public static void Begin(GameObject player, Rect area)
    {
        path.Clear();
        marks.Clear();
        walker = player;
        Area = area;
        recording = true;
        Damageable.AnyDied -= OnDied;
        Damageable.AnyDied += OnDied;
    }

    /// <summary>The player is here now: kept when it is a step on from the last point.</summary>
    public static void Note(Vector3 position)
    {
        if (!recording)
        {
            return;
        }

        var at = new Vector2(position.x, position.z);
        if (path.Count > 0 && (path[path.Count - 1] - at).sqrMagnitude < StepMetres * StepMetres)
        {
            return;
        }

        // A long raid keeps its whole shape in fewer points: every other one goes.
        if (path.Count >= MostPoints)
        {
            for (int i = path.Count - 2; i > 0; i -= 2)
            {
                path.RemoveAt(i);
            }
        }

        path.Add(at);
    }

    /// <summary>The raid is over: where it ended, and how; the painted map copied so it outlives the scene.</summary>
    public static void End(Vector3 position, bool extracted, Texture2D painted)
    {
        if (!recording)
        {
            // Ended before it began (left during the raid's first cinematic): no route, rather than the last raid's.
            path.Clear();
            marks.Clear();
            Map = Copy(null);
            return;
        }

        Note(position);
        marks.Add(new Mark(new Vector2(position.x, position.z), extracted ? MarkKind.Extracted : MarkKind.Fell));
        recording = false;
        walker = null;
        Damageable.AnyDied -= OnDied;
        Map = Copy(painted);
    }

    private static void OnDied(Damageable victim, DamageInfo hit)
    {
        if (!recording || victim == null || walker == null || marks.Count >= MostMarks || hit.Source == null
            || !hit.Source.transform.IsChildOf(walker.transform) || !victim.TryGetComponent(out MonsterAI _))
        {
            return;
        }

        Vector3 at = victim.transform.position;
        marks.Add(new Mark(new Vector2(at.x, at.z), MarkKind.Kill));
    }

    // On the graphics card, so a map that can't be read on the CPU copies too; the last raid's copy is let go.
    private static Texture Copy(Texture2D painted)
    {
        if (Map != null)
        {
            Object.Destroy(Map);
        }

        if (painted == null)
        {
            return null;
        }

        // The same format and mips as the painted map, which CopyTexture needs (and its colour space with them).
        var flags = painted.mipmapCount > 1 ? UnityEngine.Experimental.Rendering.TextureCreationFlags.MipChain : UnityEngine.Experimental.Rendering.TextureCreationFlags.None;
        var copy = new Texture2D(painted.width, painted.height, painted.graphicsFormat, painted.mipmapCount, flags)
        {
            name = "Raid Route Map",
            wrapMode = TextureWrapMode.Clamp,
        };

        Graphics.CopyTexture(painted, copy);
        return copy;
    }
}
