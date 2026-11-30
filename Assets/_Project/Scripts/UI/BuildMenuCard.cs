using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>One tile in the build menu: tells the menu when the pointer (or keyboard focus) is on it, and when it leaves.</summary>
public sealed class BuildMenuCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    public event Action<BuildMenuCard> Focused;
    public event Action<BuildMenuCard> Left;

    public int Index { get; set; }

    public void OnPointerEnter(PointerEventData eventData) => Focused?.Invoke(this);

    public void OnPointerExit(PointerEventData eventData) => Left?.Invoke(this);

    public void OnSelect(BaseEventData eventData) => Focused?.Invoke(this);

    public void OnDeselect(BaseEventData eventData) => Left?.Invoke(this);
}
