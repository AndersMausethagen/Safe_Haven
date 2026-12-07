using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// The note on a map pin (UI gap F5, the UI review of 2026-12-07; Valheim names its pins): a field under a pin just put down, or one
/// left-clicked, already being typed in. Enter keeps the words, Escape leaves the pin as it was, a click elsewhere keeps them; at most
/// MapPin.MostNote letters. While it is typed in, the map's own key and Escape are the field's: WorldMapHud asks <see cref="Holds"/>.
/// The map's canvas takes no presses, so the field is focused from code (KitSearch's guard keeps the other keys off meanwhile).
/// </summary>
public sealed class WorldMapPinNote
{
    private const float Wide = 260f;
    private const float High = 36f;

    private readonly RectTransform box;
    private readonly KitSearch search;
    private int pin = -1;
    private int endedFrame = -1;
    private string before = "";

    public WorldMapPinNote(RectTransform parent)
    {
        box = CodeUI.At("Pin Note", parent, 0f, 0f, Wide, High);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.pivot = new Vector2(0.5f, 1f);
        // Over everything on the map (its names and the player's mark are drawn later in their own layers).
        Canvas map = parent.GetComponentInParent<Canvas>();
        Canvas own = box.gameObject.AddComponent<Canvas>();
        own.overrideSorting = true;
        own.sortingOrder = (map != null ? map.sortingOrder : 0) + 5;
        search = new KitSearch(box, "A note for this pin (Enter)", "Pencil");
        search.Field.characterLimit = MapPin.MostNote;
        search.Field.richText = false;
        search.Field.textComponent.richText = false;
        // Solid, so the map's names don't read through it: the kit's card face is see-through in its middle, so a plain one goes under.
        if (box.TryGetComponent(out UnityEngine.UI.Image face))
        {
            RectTransform under = CodeUI.Stretch("Solid", box);
            under.offsetMin = new Vector2(3f, 3f);
            under.offsetMax = new Vector2(-3f, -3f);
            under.SetSiblingIndex(0);
            var backing = under.gameObject.AddComponent<UnityEngine.UI.Image>();
            Color solid = face.color;
            solid.a = 1f;
            backing.color = solid;
            backing.raycastTarget = false;
        }

        // Enter, Escape (TMP puts the words back as they were) or a click elsewhere all end it here.
        search.Field.onEndEdit.AddListener(Keep);
        box.gameObject.SetActive(false);
    }

    /// <summary>True while the note is typed in, and on the frame it ended (the Escape that ended it mustn't close the map too).</summary>
    public bool Holds => pin >= 0 || endedFrame == Time.frameCount;

    /// <summary>Whether a note can be typed now: a keyboard in hand (a pad has nothing to type with) and an event system to focus
    /// the field (without one it would never take the keys, and M and Escape would wait on it).</summary>
    public bool CanType => !GameInput.UsingGamepad && EventSystem.current != null;

    /// <summary>Opens the field under the pin at <paramref name="index"/> of MapPins.Here, at <paramref name="at"/> on the map.</summary>
    public void Begin(int index, Vector2 at, string current)
    {
        pin = index;
        before = current ?? "";
        box.anchoredPosition = at + new Vector2(0f, -18f);
        box.gameObject.SetActive(true);
        box.SetAsLastSibling();
        search.Field.text = current ?? "";
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(search.Field.gameObject);
        }

        search.Field.ActivateInputField();
        search.Field.MoveTextEnd(false);
    }

    /// <summary>Ends the typing with the note as it was (Escape, a pad's B).</summary>
    public void Cancel()
    {
        if (pin >= 0)
        {
            search.Field.text = before;
            search.Field.DeactivateInputField();
            Keep(before);
        }
    }

    /// <summary>Ends the typing, keeping what is written (a click on the map).</summary>
    public void Finish()
    {
        if (pin >= 0)
        {
            search.Field.DeactivateInputField();
            Keep(search.Field.text);
        }
    }

    private void Keep(string words)
    {
        if (pin < 0)
        {
            return;
        }

        MapPins.SetNote(pin, words);
        pin = -1;
        endedFrame = Time.frameCount;
        box.gameObject.SetActive(false);
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == search.Field.gameObject)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }
}
