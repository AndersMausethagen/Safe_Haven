using System.Collections.Generic;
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
    public enum Knot { None = 0, Post = 1, Gate = 2 }

    [Tooltip("The pieces: sections, posts and gates.")]
    [SerializeField] private WallKit kit;
    [Tooltip("What stands at each knot: nothing, a post (the default) or a gate. Stays with its knot when knots are added " +
             "or removed.")]
    [SerializeField] private KnotValues knotKinds = new KnotValues();
    [Tooltip("Clear the terrain grass along the wall.")]
    [SerializeField] private bool clearGrass = true;
    [Tooltip("Remove terrain trees standing in the wall's way.")]
    [SerializeField] private bool removeTrees = true;

    public WallKit Kit => kit;
    public KnotValues KnotKinds => knotKinds;
    public bool ClearGrass => clearGrass;
    public bool RemoveTrees => removeTrees;

    /// <summary>What stands at a knot (missing values: a post). A knot inserted between two takes their average
    /// (KnotValues): 0.5, 1 and 1.5 all read as a post, so a new knot never becomes a gate or a gap by itself.</summary>
    public Knot KindAt(int knot)
    {
        float value = knotKinds[knot];
        return value > 1.75f ? Knot.Gate : value < 0.25f ? Knot.None : Knot.Post;
    }

    public override float Reach => 1f;

    public override IEnumerable<KnotValues> PerKnot
    {
        get { yield return knotKinds; }
    }

    /// <summary>After paths, rivers and areas: it shapes no ground, it stands on the finished ground.</summary>
    protected override int DefaultOrder => 40;

    public void Configure(WallKit wallKit)
    {
        kit = wallKit;
    }
}
