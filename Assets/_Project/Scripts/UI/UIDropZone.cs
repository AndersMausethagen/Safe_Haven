using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// An area that takes a drop anywhere on it, not only on a slot (PeopleKitWindow: a piece dragged out of a hand back to the right side
/// lands even where no offer stands). Needs a raycast target on the same object (a clear Image).
/// </summary>
public sealed class UIDropZone : MonoBehaviour, IDropHandler
{
    /// <summary>Called when something is dropped here.</summary>
    public Action Dropped { get; set; }

    public void OnDrop(PointerEventData eventData) => Dropped?.Invoke();
}
