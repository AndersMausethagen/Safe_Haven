using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hand edits to the objects a World Builder feature made (its trees, rubble, bank stones), kept through rebuilds: a spot
/// cleared, made as another prefab, or its object moved, turned or resized by hand. Only for a feature with Stable Spots
/// on: each object then has a spot of its own (its key, at the end of its name), which the builder decides the same way
/// on every rebuild, and these edits are applied as the builder makes each spot (Editor: FeatureEdits, after Unreal's PCG
/// manual editing). Where the shape is redrawn so a spot is no longer made, its edit no longer applies; the feature's
/// Inspector says how many and can clear them.
/// <para>Data only, written by the Editor tools (World: Select, and the Move, Rotate and Scale tools).</para>
/// </summary>
[DisallowMultipleComponent, AddComponentMenu("")]
public sealed class GeneratedEdits : MonoBehaviour
{
    [Serializable]
    public sealed class Edit
    {
        [Tooltip("The spot: which part of the feature made it (a layer and cell, or a stage, knot span and step).")]
        public string key;

        [Tooltip("Cleared by hand: nothing is made there (and nothing else fills it).")]
        public bool excluded;

        [Tooltip("Made as this prefab instead.")]
        public GameObject replacement;

        [Tooltip("Moved, turned or resized by hand: the change below, from where the builder puts it.")]
        public bool moved;

        [Tooltip("Worn in this surface (World: Select's Surface: Original, Grey Stone...): empty for as made.")]
        public string surface;

        // The hand change, in the frame of the pose the builder gives the spot (so it follows the spot when the line moves).
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 scale = Vector3.one;

        // The pose the builder gave the spot in the last build (world), to work out the next hand change from.
        public Vector3 builtPosition;
        public Quaternion builtRotation = Quaternion.identity;
        public Vector3 builtScale = Vector3.one;
        public bool built;
    }

    [SerializeField] private List<Edit> edits = new List<Edit>();

    public List<Edit> Edits => edits;

    /// <summary>The spots the last build made (or kept clear); edits for any other spot no longer apply.</summary>
    [NonSerialized] public HashSet<string> LastSeen;
}
