using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// A fence, wall or hedge drawn as a line (World Tools research: Unreal's spline meshes and PCG spline sampler): the
/// sections of its <see cref="WallKit"/> laid end to end along it, each span between two knots filled exactly, posts at the
/// knots, a gate at any knot marked as one. Each piece follows the ground; the grass and trees under the line are cleared.
/// With Stable Spots on, each piece is its own spot (span and place in it), so moving a knot relays only its two spans and
/// a piece moved or deleted by hand stays so.
/// </summary>
public sealed class WallFeature : WorldFeature
{
    public enum Knot { None = 0, Post = 1, Gate = 2, Opening = 3 }

    [Tooltip("The pieces: sections, posts and gates.")]
    [SerializeField] private WallKit kit;
    [Tooltip("What stands at each knot: nothing, a post (the default), a gate or an opening. Stays with its knot when " +
             "knots are added or removed; a new knot gets a post.")]
    [SerializeField] private KnotValues knotKinds = new KnotValues();
    [SerializeField, HideInInspector] private KnotValues knotIds = new KnotValues();
    [Tooltip("Metres left open at an Opening knot (and at a Gate knot when the kit has no gate).")]
    [SerializeField, Min(0.5f)] private float openingWidth = 1.6f;
    [Tooltip("Clear the terrain grass along the wall.")]
    [SerializeField] private bool clearGrass = true;
    [Tooltip("Remove terrain trees standing in the wall's way.")]
    [SerializeField] private bool removeTrees = true;

    public WallKit Kit => kit;
    public KnotValues KnotKinds => knotKinds;
    public bool ClearGrass => clearGrass;
    public bool RemoveTrees => removeTrees;
    public float OpeningWidth => openingWidth;

    /// <summary>A wall stands on the ground: it clears grass and trees but never changes the heights.</summary>
    public override bool AffectsHeights => false;

    /// <summary>What stands at a knot (missing values, and new knots: a post).</summary>
    public Knot KindAt(int knot)
    {
        float value = knotKinds[knot];
        return value > 2.5f ? Knot.Opening : value > 1.5f ? Knot.Gate : value < 0.5f ? Knot.None : Knot.Post;
    }

    public override float Reach => 1f;

    /// <summary>A new knot (inserted or added at an end) gets a post, never a copy of a gate beside it, and an id of
    /// its own.</summary>
    public override float? NewKnotValue(KnotValues values) =>
        values == knotKinds ? (float)Knot.Post : values == knotIds ? NextId() : (float?)null;

    /// <summary>Each knot's own id: it travels with its knot through moves, inserts, removals and reversing, so the
    /// pieces between two knots (their picks and hand edits) stay theirs. -1 where a knot has none yet.</summary>
    public int KnotId(int knot)
    {
        if (knot < 0 || knot >= knotIds.Count) return -1;
        int id = Mathf.RoundToInt(knotIds[knot]);
        for (int k = 0; k < knotIds.Count; k++)
        {
            if (k != knot && Mathf.RoundToInt(knotIds[k]) == id) return -1; // shared: not its own
        }

        return id >= 2 ? id : -1;
    }

    private float NextId()
    {
        float most = 1f;
        for (int k = 0; k < knotIds.Count; k++) most = Mathf.Max(most, knotIds[k]);
        return most + 1f;
    }

    /// <summary>Gives every knot without an id of its own one (a wall drawn before ids, or made by a script).</summary>
    public bool EnsureKnotIds()
    {
        int knots = Spline != null ? Spline.Count : 0;
        bool changed = knotIds.Count != knots;
        knotIds.Resize(knots);
        for (int k = 0; k < knots; k++)
        {
            if (KnotId(k) < 0)
            {
                knotIds[k] = NextId();
                changed = true;
            }
        }

        return changed;
    }

    protected override void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && Spline != null && (knotIds.Count != Spline.Count || Enumerable.Range(0, Spline.Count).Any(k => KnotId(k) < 0)))
            {
                UnityEditor.Undo.RecordObject(this, "Wall Knot Ids");
                EnsureKnotIds();
            }
        };
#endif
        base.OnValidate();
    }

    public override IEnumerable<KnotValues> PerKnot
    {
        get
        {
            yield return knotKinds;
            yield return knotIds;
        }
    }

    /// <summary>After paths, rivers and areas: it shapes no ground, it stands on the finished ground.</summary>
    protected override int DefaultOrder => 40;

    public void Configure(WallKit wallKit)
    {
        kit = wallKit;
    }
}
