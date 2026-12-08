using UnityEngine;

/// <summary>
/// Marks a World Builder feature a world generator made (the Haven World Generator's paths, rivers, cliffs...): the next
/// generation replaces it, while a feature drawn by hand beside it stays (the World Tools review's A7: Generate Haven World
/// threw every feature away, hand-drawn ones, sculpt layers and set pieces with their hand edits too). Data only.
/// </summary>
[DisallowMultipleComponent, AddComponentMenu("")]
public sealed class RecipeMade : MonoBehaviour
{
}
