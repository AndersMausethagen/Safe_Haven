using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>The part of the UI a <see cref="HoverTips"/> tip belongs to: shows it while the pointer is on it.</summary>
[DisallowMultipleComponent]
public sealed class HoverTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    /// <summary>What it says, asked each time the pointer comes onto the part.</summary>
    public System.Func<HoverTips.Tip> Describe;

    /// <summary>True while its tip is shown.</summary>
    public bool IsPointed => HoverTips.Showing == this;

    public void OnPointerEnter(PointerEventData eventData) => HoverTips.Show(this);

    public void OnPointerExit(PointerEventData eventData) => HoverTips.Hide(this);

    /// <summary>Says it again now (what it shows changed while the pointer is on it).</summary>
    public void Refresh()
    {
        if (IsPointed)
        {
            HoverTips.Show(this);
        }
    }

    private void Update()
    {
        if (IsPointed)
        {
            HoverTips.Follow();
        }
    }

    // Hidden under the pointer, it gets no exit event.
    private void OnDisable() => HoverTips.Hide(this);
}
