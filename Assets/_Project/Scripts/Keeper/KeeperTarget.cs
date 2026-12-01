using UnityEngine;

/// <summary>
/// What the pointer is on in the Keeper's view, or what is selected (Docs/KeepersViewUX_2026-11-30.md, step 2: "everything is a
/// target"): a thing with a component (a resident, a building, the portal, a horse), a tree or rock found from the ground point
/// (RingWork.NearestTarget: painted, a grove's or placed), or a ring or mark the point lies in. Plain data; KeeperView finds it and
/// KeeperActions says what can be done with it.
/// </summary>
public readonly struct KeeperTarget
{
    private KeeperTarget(Component thing, RingTarget node, RingKind nodeKind, RingOrder ring, Vector3 at, int post = -1)
    {
        Thing = thing;
        Node = node;
        NodeKind = nodeKind;
        Ring = ring;
        At = at;
        postPlusOne = post + 1;
    }

    // The guard post's index plus one, so a default target (0) is none.
    private readonly int postPlusOne;

    public static KeeperTarget None => default;

    public static KeeperTarget OfThing(Component thing) =>
        new KeeperTarget(thing, default, RingKind.Fell, null, thing != null ? thing.transform.position : default);

    /// <summary>A tree or rock (<paramref name="ring"/>: the ring or mark it stands in, or null).</summary>
    public static KeeperTarget OfNode(RingTarget node, RingKind kind, RingOrder ring) => new KeeperTarget(null, node, kind, ring, node.Foot);

    public static KeeperTarget OfRing(RingOrder ring) => new KeeperTarget(null, default, RingKind.Fell, ring, ring != null ? ring.Centre : default);

    /// <summary>The guard post at <paramref name="index"/> of the Haven's posts (SettlementState.Posts), standing at <paramref name="at"/>.</summary>
    public static KeeperTarget OfPost(int index, Vector3 at) => new KeeperTarget(null, default, RingKind.Fell, null, at, index);

    /// <summary>A resident, building, portal, horse, cart, wild plant, body to loot or boundary stone (KeeperPicker.Owner); null otherwise.</summary>
    public Component Thing { get; }

    /// <summary>The tree or rock, when it is one (<see cref="IsNode"/>).</summary>
    public RingTarget Node { get; }

    public RingKind NodeKind { get; }

    /// <summary>The ring or mark: the target itself (<see cref="IsRing"/>), or the one a tree or rock stands in.</summary>
    public RingOrder Ring { get; }

    /// <summary>Where it is on the ground.</summary>
    public Vector3 At { get; }

    /// <summary>The guard post's index in the Haven's posts, or -1.</summary>
    public int PostIndex => postPlusOne - 1;

    public bool IsThing => Thing != null;
    public bool IsNode => Thing == null && Node.IsSet;
    public bool IsRing => Thing == null && !Node.IsSet && Ring != null;
    public bool IsPost => Thing == null && !Node.IsSet && Ring == null && postPlusOne > 0;
    public bool IsSet => IsThing || IsNode || IsRing || IsPost;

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

        if (IsPost || other.IsPost)
        {
            return IsPost && other.IsPost && PostIndex == other.PostIndex;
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

            if (IsPost)
            {
                return $"Guard post {PostIndex + 1}";
            }

            if (IsRing)
            {
                return Ring.IsMark ? (Ring.Kind == RingKind.Quarry ? "Marked rock" : "Marked tree")
                    : Ring.Kind == RingKind.Quarry ? (Ring.IsBox ? "Quarry field" : "Quarry ring") : Ring.IsBox ? "Felling field" : "Felling ring";
            }

            return "";
        }
    }

    /// <summary>The picture of a target with no component of its own: the axe, the pick, the marking pencil.</summary>
    public string Icon => IsPost ? "Flag" : IsRing && !Ring.IsMark ? (Ring.Kind == RingKind.Quarry ? "Pickaxe" : "Axe")
        : (IsNode ? NodeKind : Ring != null ? Ring.Kind : RingKind.Fell) == RingKind.Quarry ? "Pickaxe" : "Axe";
}
