using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// A piece of the world drawn as a spline (river, path, cliff, forest area): the World Builder (Editor/Level/World)
/// shapes the terrain, paints it and places objects from it, and builds again whenever the spline or a setting changes.
/// The component is only data; nothing runs in the game. What it builds lives under its "Generated" child and in the
/// terrain, so deleting the feature (and building) gives the ground back as it was.
/// </summary>
[RequireComponent(typeof(SplineContainer))]
[DisallowMultipleComponent]
public abstract class WorldFeature : MonoBehaviour
{
    public const string GeneratedName = "Generated";

    [Tooltip("Features build in this order, lowest first (defaults: cliffs 0, paths 10, rivers 20, areas 30), so a " +
             "river cuts through a path and a forest grows around both.")]
    [SerializeField] private int order = -1;
    [Tooltip("Random variation (rocks, bank plants, frayed edges). Change it for another version of the same shape.")]
    [SerializeField] private int seed = 1;
    [Tooltip("Keep the generated objects (rocks, water, plants) as they are, so you can move single pieces by hand. " +
             "The terrain still follows the spline; turn this off to generate them again.")]
    [SerializeField] private bool freezeObjects;
    [Tooltip("Each spot of its objects decided on its own (by its place along the line or its cell on the ground), so " +
             "moving one knot or the outline changes only the objects near the change, and hand edits (World: Select, " +
             "or moving one with the Move tool) are kept through rebuilds. Turning it on lays the objects out anew once.")]
    [SerializeField] private bool stableSpots;
    [Tooltip("The surface its generated rocks and cliff pieces wear (\"Original\", \"Grey Stone\", \"Realistic\"...: a prop's " +
             "other materials beside its own); From biome: the stone of the Biome Area each one stands in. Empty: as made. A " +
             "surface chosen by hand on one of them (World: Select) wins.")]
    [SerializeField, SurfaceName(fromBiome: true)] private string propSurface; // not "surface": the River's is its water's (two fields of one name can't be serialized)

    [Tooltip("Each knot's own id (kept with its knot through moves, inserts, removals and reversing): what Stable Spots " +
             "and a wall's pieces are known by, so a knot inserted elsewhere leaves them where they are.")]
    [SerializeField, HideInInspector] private KnotValues knotIds = new KnotValues();

    private SplineContainer container;

    /// <summary>Editor only: a setting changed in the Inspector (the World Builder rebuilds).</summary>
    public static event Action<WorldFeature> Edited;

    public int Order => order >= 0 ? order : DefaultOrder;
    public int Seed => seed;
    public bool FreezeObjects => freezeObjects;
    public bool StableSpots => stableSpots;
    public string Surface => propSurface;

    public SplineContainer Container => container != null ? container : container = GetComponent<SplineContainer>();

    public Spline Spline => Container != null ? Container.Spline : null;

    /// <summary>How far from the line the feature reaches, in metres (its footprint).</summary>
    public abstract float Reach { get; }

    /// <summary>Per-knot values that must follow the knots when knots are added or removed.</summary>
    public virtual IEnumerable<KnotValues> PerKnot
    {
        get { yield break; }
    }

    /// <summary>Whether the feature changes the terrain (heights, paint, plants) or only places objects.</summary>
    public virtual bool ShapesTerrain => true;

    /// <summary>False for a feature built with the terrain (its paint, grass, trees and objects) that never changes the
    /// heights (a wall): the height passes and the stamp-drag preview skip it.</summary>
    public virtual bool AffectsHeights => true;

    /// <summary>The value a knot inserted into <paramref name="values"/> takes (null: its neighbours' average; a new id
    /// for the knot ids).</summary>
    public virtual float? NewKnotValue(KnotValues values) => values == knotIds ? NextId() : (float?)null;

    public KnotValues KnotIds => knotIds;

    /// <summary>The knot values to keep in step with the spline: the feature's own (PerKnot) and the knot ids.</summary>
    public IEnumerable<KnotValues> AllPerKnot
    {
        get
        {
            foreach (KnotValues values in PerKnot) yield return values;
            yield return knotIds;
        }
    }

    /// <summary>True when its knots need ids of their own (Stable Spots; a wall always). Given at the first edit of its
    /// spline (WorldBuilder.OnSplineChanged), never on load: giving them on load marked every such scene changed.</summary>
    public virtual bool WantsKnotIds => stableSpots;

    /// <summary>A knot's own id; -1 where it has none (yet) or shares one.</summary>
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

    /// <summary>Gives every knot without an id of its own one. True when any changed.</summary>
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

    /// <summary>The name of the span from a knot to the next by their ids (either way round), or by the knot's number
    /// while either has none.</summary>
    public string SpanName(int span, int next)
    {
        int a = KnotId(span), b = KnotId(next);
        if (a < 0 || b < 0)
        {
            return span.ToString();
        }

        // Ids are first given in order (2, 3, 4...): a span between two ids in a row keeps the number it had before, so
        // giving ids lays nothing anew (its spots, seeds, hand edits and save ids stay); spans made since are by their ids.
        // (Only a forward span: a closed loop's closing span is by its ids, so a loop of two knots has two names.)
        return next == span + 1 && Mathf.Abs(a - b) == 1 ? (Mathf.Min(a, b) - 2).ToString() : (a < b ? a + "-" + b : b + "-" + a);
    }

    /// <summary>A closed loop that covers what is inside it (a forest, a painted ground), rather than a line.</summary>
    public virtual bool IsArea => false;

    protected abstract int DefaultOrder { get; }

    /// <summary>The child that holds what this feature generated (created when <paramref name="create"/>).</summary>
    public Transform GeneratedRoot(bool create)
    {
        Transform root = transform.Find(GeneratedName);
        if (root == null && create)
        {
            root = new GameObject(GeneratedName).transform;
            root.SetParent(transform, false);
        }

        return root;
    }

    /// <summary>World-space box around the feature's footprint (empty when the spline has no knots).</summary>
    public Bounds WorldBounds()
    {
        Spline spline = Spline;
        if (spline == null || spline.Count == 0)
        {
            return new Bounds(transform.position, Vector3.zero);
        }

        Bounds bounds = spline.GetBounds(transform.localToWorldMatrix);
        bounds.Expand(new Vector3(Reach * 2f + 2f, 0f, Reach * 2f + 2f));
        return bounds;
    }

    protected virtual void Reset()
    {
        order = DefaultOrder;
        seed = UnityEngine.Random.Range(1, 100000);
    }

    protected virtual void OnValidate()
    {
        Edited?.Invoke(this);
    }
}
