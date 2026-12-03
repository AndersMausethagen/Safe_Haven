using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A small menu of choices at the pointer (a right-click on a bag slot: use, break down, drop), over every window. Each choice is a
/// MenuAction shown as a kit row button (its detail under its name, greyed when it can't be chosen). It closes when a choice is made, on a
/// click anywhere else, on Escape, or when what it was opened from goes away (its owner hidden).
/// </summary>
public sealed class ChoiceMenu : MonoBehaviour
{
    private const int SortingOrder = 29000;
    private const float Width = 340f;
    private const float RowHeight = 64f;
    private const float Gap = 6f;
    private const float Pad = 12f;
    private const float HeadingHeight = 30f;

    private static ChoiceMenu current;

    private RectTransform area;
    private RectTransform panel;
    private TMP_Text heading;
    private readonly List<KitButton> buttons = new List<KitButton>();
    private GameObject owner;
    private int openedFrame;

    /// <summary>True while a menu is up.</summary>
    public static bool IsOpen => current != null && current.panel.gameObject.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    /// <summary>Opens <paramref name="choices"/> under <paramref name="title"/> at the pointer; it closes when <paramref name="from"/> is
    /// hidden (the window it was opened from), or null.</summary>
    public static void Show(string title, IReadOnlyList<MenuAction> choices, GameObject from)
    {
        if (choices == null || choices.Count == 0)
        {
            return;
        }

        if (current == null)
        {
            current = Build();
        }

        current.Open(title, choices, from);
    }

    public static void Close()
    {
        if (current != null)
        {
            current.panel.gameObject.SetActive(false);
            current.owner = null;
        }
    }

    private static ChoiceMenu Build()
    {
        var root = new GameObject("Choice Menu");
        DontDestroyOnLoad(root);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
        root.AddComponent<GraphicRaycaster>();
        var menu = root.AddComponent<ChoiceMenu>();
        menu.area = (RectTransform)root.transform;
        UIStyle style = UIStyle.Current;
        menu.panel = HearthKit.Card(root.transform, "Menu", 0f, 0f, Width, 100f, 0.8f, style.Panel);
        menu.panel.anchorMin = menu.panel.anchorMax = new Vector2(0.5f, 0.5f);
        menu.panel.pivot = new Vector2(0f, 1f);
        menu.heading = CodeUI.Label("Title", menu.panel, Pad, 8f, Width - Pad * 2f, HeadingHeight - 4f, 19f, style.Text);
        style.Title(menu.heading);
        menu.panel.gameObject.SetActive(false);
        return menu;
    }

    private void Open(string title, IReadOnlyList<MenuAction> choices, GameObject from)
    {
        owner = from;
        openedFrame = Time.frameCount;
        // Shown first: a kit button measures its words as it is bound, and hidden text can't be measured.
        panel.gameObject.SetActive(true);
        heading.text = title;
        while (buttons.Count < choices.Count)
        {
            buttons.Add(new KitButton(panel, Pad, HeadingHeight + 8f + buttons.Count * (RowHeight + Gap), Width - Pad * 2f, RowHeight, Choose, KitButtonShape.Row));
        }

        for (int i = 0; i < buttons.Count; i++)
        {
            buttons[i].Bind(i < choices.Count ? choices[i] : null);
        }

        float height = HeadingHeight + 8f + choices.Count * (RowHeight + Gap) + Pad - Gap;
        panel.sizeDelta = new Vector2(Width, height);
        panel.gameObject.SetActive(true);
        panel.SetAsLastSibling();

        // At the pointer, kept on the screen.
        RectTransformUtility.ScreenPointToLocalPointInRectangle(area, GameInput.PointerPosition, null, out Vector2 at);
        Rect bounds = area.rect;
        at.x = Mathf.Clamp(at.x + 4f, bounds.xMin + 4f, bounds.xMax - Width - 4f);
        at.y = Mathf.Clamp(at.y - 4f, bounds.yMin + height + 4f, bounds.yMax - 4f);
        panel.anchoredPosition = at;
    }

    private void Choose(MenuAction action)
    {
        Close();
        if (action != null && action.Enabled)
        {
            action.Chosen?.Invoke();
        }
    }

    private void Update()
    {
        if (!panel.gameObject.activeSelf || Time.frameCount == openedFrame)
        {
            return;
        }

        if (owner != null && !owner.activeInHierarchy)
        {
            Close();
            return;
        }

        // A click anywhere else, or Escape, lets it go.
        Mouse mouse = Mouse.current;
        bool clicked = mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame);
        if ((clicked && !RectTransformUtility.RectangleContainsScreenPoint(panel, GameInput.PointerPosition, null))
            || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame))
        {
            Close();
        }
    }
}
