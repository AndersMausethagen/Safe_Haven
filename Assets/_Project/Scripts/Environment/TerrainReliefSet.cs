using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The height maps of every ground a world of several terrains paints, each kept once (Docs/HavenWorldMapPlan_2026-12-11.md, step 3.4).
/// A terrain by itself bakes its layers' heights into an array of its own; six tiles that share most of their grounds would keep the same
/// maps six times. A terrain whose <see cref="TerrainSurface"/> names a set reads its layers from the set's slices instead: which slice
/// is baked into its Displacement Layers texture (TerrainDisplacementEditor), so the set itself is only needed in the editor.
/// Kept as a binary asset: the project's text assets would double the array's size on disk.
/// </summary>
[PreferBinarySerialization]
public sealed class TerrainReliefSet : ScriptableObject
{
    /// <summary>What a slice's heights were read from: two grounds alike in all of it share the slice.</summary>
    [Serializable]
    public struct Source : IEquatable<Source>
    {
        public Texture2D map;
        [Tooltip("The map's channel that holds the height (0 red to 3 alpha).")]
        public int channel;
        public float contrast;
        [Tooltip("The map is a layer's mask, whose height is read from its file: the game's copy is compressed.")]
        public bool mask;

        public bool Equals(Source other) =>
            map == other.map && channel == other.channel && mask == other.mask && Mathf.Approximately(contrast, other.contrast);
        public override bool Equals(object other) => other is Source source && Equals(source);
        public override int GetHashCode() => (map, channel).GetHashCode();
    }

    [Serializable]
    public sealed class Slice
    {
        public Source source;
        [Tooltip("The map's file as it was when the slice was baked: baked again when it has changed.")]
        public string version;
    }

    [SerializeField] private TerrainSurfaceProfile.HeightResolution resolution = TerrainSurfaceProfile.HeightResolution.High;
    [SerializeField] private Texture2DArray masks;
    [SerializeField] private List<Slice> slices = new List<Slice>();

    public int Resolution => (int)resolution;
    public Texture2DArray Masks { get => masks; set => masks = value; }
    public List<Slice> Slices => slices;
}
