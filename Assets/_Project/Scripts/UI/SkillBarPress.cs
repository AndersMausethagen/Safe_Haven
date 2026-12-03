using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// A skill bar slot pressed with the mouse (the user, 2026-12-02: "Clicking it should use that skill or item"): the press is the slot's
/// key going down, letting go is the key coming up, so a channel lasts while the button is held, as with its key. Only the left button;
/// SkillBarView says when the bar is in play (not while the bag or skill book arranges it).
/// </summary>
[DisallowMultipleComponent]
public sealed class SkillBarPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    /// <summary>The slot went down (true) or came up (false), from the left mouse button.</summary>
    public Action<bool> Pressed;

    private bool down;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }

        down = true;
        Pressed?.Invoke(true);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !down)
        {
            return;
        }

        down = false;
        Pressed?.Invoke(false);
    }

    // Hidden or faded while held: the key comes up, so a channel doesn't run on.
    private void OnDisable()
    {
        if (down)
        {
            down = false;
            Pressed?.Invoke(false);
        }
    }
}
