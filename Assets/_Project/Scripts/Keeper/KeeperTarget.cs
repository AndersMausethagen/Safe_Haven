using UnityEngine;

/// <summary>
/// What the pointer is on in the Keeper's view, or what is selected (Docs/KeepersViewUX_2026-11-30.md, step 2: "everything is a
/// target"): a thing with a component (a resident, a building, the portal, a horse), a tree or rock found from the ground point
/// (RingWork.NearestTarget: painted, a grove's or placed), or a ring or mark the point lies in. Plain data; KeeperView finds it and
/// KeeperActions says what can be done with it.
/// </summary>
public readonly struct KeeperTarget
{
    private KeeperTarget(Component thing, RingTarget node, RingKind nodeKind, RingOrder ring, Vector3 at)
    {
        Thing = thing;
        Node = node;
        NodeKind = nodeKind;
        Ring = ring;
        At = at;
    }

    public static KeeperTarget None => default;

    public static KeeperTarget OfThing(Component thing) =>
        new KeeperTarget(thing, default, RingKind.Fell, null, thing != null ? thing.transform.position : default);

    /// <summary>A tree or rock (<paramref name="ring"/>: the ring or mark it stands in, or null).</summary>
    public static KeeperTarget OfNode(RingTarget node, RingKind kind, RingOrder ring) => new KeeperTarget(null, node, kind, ring, node.Foot);

    public static KeeperTarget OfRing(RingOrder ring) => new KeeperTarget(null, default, RingKind.Fell, ring, ring != null ? ring.Centre : default);

    /// <summary>A resident, building, portal or horse; null otherwise.</summary>
    public Component Thing { get; }

    /// <summary>The tree or rock, when it is one (<see cref="IsNode"/>).</summary>
    public RingTarget Node { get; }

    public RingKind NodeKind { get; }

    /// <summary>The ring or mark: the target itself (<see cref="IsRing"/>), or the one a tree or rock stands in.</summary>
    public RingOrder Ring { get; }

    /// <summary>Where it is on the ground.</summary>
    public Vector3 At { get; }

    public bool IsThing => Thing != null;
    public bool IsNode => Thing == null && Node.IsSet;
    public bool IsRing => Thing == null && !Node.IsSet && Ring != null;
    public bool IsSet => IsThing || IsNode || IsRing;

    /// <summary>The same target: the same thing, the same tree or rock, the same ring.</summary>
    public bool Same(KeeperTarget other)
    {
        if (IsThing || other.IsThing)
        {
            return Thing == other.Thing;
        }

        if (IsNode || other.IsNode)
        {
            return IsNode && other.IsNode && (Node.Foot - other.Node.Foot).sqrMagnitude < 0.01f;
        }

        return Ring == other.Ring;
    }

    /// <summary>"Tree", "Rock", "Marked tree", "Felling ring": the name of a target with no component of its own.</summary>
    public string Name
    {
        get
        {
            if (IsNode)
            {
                string what = NodeKind == RingKind.Quarry ? "rock" : "tree";
                return Ring != null && Ring.IsMark ? "Marked " + what : Ring != null ? $"A {what} in a ring" : char.ToUpperInvariant(what[0]) + what.Substring(1);
            }

            if (IsRing)
            {
                return Ring.IsMark ? (Ring.Kind == RingKind.Quarry ? "Marked rock" : "Marked tree")
                    : Ring.Kind == RingKind.Quarry ? "Quarry ring" : "Felling ring";
            }

            return "";
        }
    }

    /// <summary>The picture of a target with no component of its own: the axe, the pick, the marking pencil.</summary>
    public string Icon => IsRing && !Ring.IsMark ? (Ring.Kind == RingKind.Quarry ? "Pickaxe" : "Axe")
        : (IsNode ? NodeKind : Ring != null ? Ring.Kind : RingKind.Fell) == RingKind.Quarry ? "Pickaxe" : "Axe";
}
