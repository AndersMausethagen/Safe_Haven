using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hand edits to the objects a World Builder feature made (its trees, rubble, bank stones), kept through rebuilds: an
/// object removed, swapped for another prefab, or moved, turned or resized by hand. The World Builder makes the objects
/// again on every rebuild and then applies these (Editor: FeatureEdits), the way Unreal's PCG keeps manual edits on its
/// generated points. Each edit is found again by where the builder put the object (its container, prefab and spot): where
/// the shape is redrawn and the builder puts things elsewhere, the edits there no longer match, and the feature's
/// Inspector says how many.
/// <para>Data only, written by the Editor tools (World: Select, and the Move tool on a generated object).</para>
/// </summary>
[DisallowMultipleComponent, AddComponentMenu("")]
public sealed class GeneratedEdits : MonoBehaviour
{
    [Serializable]
    public sealed class Edit
    {
        [Tooltip("Where the builder put it: its container, prefab and spot.")]
        public string key;

        [Tooltip("Removed by hand: not made again.")]
        public bool excluded;

        [Tooltip("Made as this prefab instead.")]
        public GameObject replacement;

        [Tooltip("Moved, turned or resized by hand: put at the pose below.")]
        public bool moved;

        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 scale = Vector3.one;
    }

    [SerializeField] private List<Edit> edits = new List<Edit>();

    public List<Edit> Edits => edits;

    /// <summary>Edits the last build found no object for (the shape changed there).</summary>
    [NonSerialized] public int Unmatched;
}
