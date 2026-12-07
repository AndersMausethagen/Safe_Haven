using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The world map's legend, down its right side (redesign R7, the UI review of 2026-12-07; WoW's and Valheim's map filters): each kind of
/// mark as its picture and name, which also turns that layer off and on (remembered), and the six pictures a pin can have, the chosen
/// one ringed. It replaced a line of words along the foot ("Stars: places you have found • Hearths: boundary stones • ..."). The map's
/// canvas takes no button presses, so clicks are found by where the pointer is (<see cref="Click"/>), as the raven's are.
/// </summary>
public sealed class WorldMapLegend
{
    public enum Layer
    {
        Marks,
        Places,
        Stones,
        Regions,
        Pins,
    }

    private const float Wide = 300f;
    private const float RowHigh = 34f;
    private const float Cell = 40f;
    private const string HiddenKey = "WorldMap.Hide.";
    private const string PinKey = "WorldMap.PinIcon";

    private readonly RectTransform root;
    private readonly List<(Layer Layer, RectTransform Row, Image Icon, TMP_Text Label)> rows = new List<(Layer, RectTransform, Image, TMP_Text)>();
    private readonly List<(string Icon, RectTransform Cell, Image Ring, Image Picture)> choices = new List<(string, RectTransform, Image, Image)>();
    private readonly TMP_Text pinCount;
    private readonly bool[] hidden = new bool[5];
    // A raid's marks (exits, events) are remembered apart from the Haven's (quests): hiding quests at home hid the way out.
    private readonly string hiddenKey;

    /// <summary>The picture the next pin gets.</summary>
    public string PinIcon { get; private set; }

    /// <param name="onRaid">A raid's map: its exits and events, and pins; no regions, places or stones.</param>
    public WorldMapLegend(Transform parent, bool onRaid)
    {
        UIStyle style = UIStyle.Current;
        root = new GameObject("Legend", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(parent, false);
        root.anchorMin = root.anchorMax = new Vector2(1f, 0.5f);
        root.pivot = new Vector2(1f, 0.5f);
        root.sizeDelta = new Vector2(Wide, 520f);
        root.anchoredPosition = new Vector2(-40f, 0f);
        hiddenKey = onRaid ? HiddenKey + "Raid." : HiddenKey;

        float y = 0f;
        Heading("On the map", ref y, style);
        if (onRaid)
        {
            Row(Layer.Marks, style.ExitMark, "Exits, events, rumours", ref y, style);
        }
        else
        {
            Row(Layer.Marks, style.QuestMark, "Quests, by their rank", ref y, style);
            Row(Layer.Places, style.Icon("Star"), "Places you have found", ref y, style);
            Row(Layer.Stones, style.Hearthmark, "Boundary stones", ref y, style);
            Row(Layer.Regions, style.Icon("Path"), "Region names", ref y, style);
        }

        Row(Layer.Pins, style.Icon("Flag"), "Your pins", ref y, style);
        TMP_Text colour = Words("Colour", "In colour: where you have been.", 0f, y + 4f, Wide, 22f, 15f, style.Muted);
        colour.fontStyle = FontStyles.Italic;
        y += 40f;

        Heading("Pin with", ref y, style);
        for (int i = 0; i < MapPins.Icons.Length; i++)
        {
            string icon = MapPins.Icons[i];
            RectTransform cell = Box("Pin " + icon, i * (Cell + 8f), y, Cell, Cell);
            Image ring = cell.gameObject.AddComponent<Image>();
            ring.sprite = UISprites.Disc;
            ring.raycastTarget = false;
            Image picture = HearthKit.Icon(cell, icon, 6f, 6f, Cell - 12f);
            picture.raycastTarget = false;
            choices.Add((icon, cell, ring, picture));
        }

        y += Cell + 10f;
        Words("How", "Right-click: put a pin down, or lift one.\nShift-click a pin: write a note on it.", 0f, y, Wide, 44f, 15f, style.Muted);
        y += 48f;
        pinCount = Words("Count", "", 0f, y, Wide, 22f, 15f, style.Muted);
        root.sizeDelta = new Vector2(Wide, y + 26f);

        for (int i = 0; i < hidden.Length; i++)
        {
            hidden[i] = PlayerPrefs.GetInt(hiddenKey + (Layer)i, 0) == 1;
        }

        string chosen = PlayerPrefs.GetString(PinKey, MapPins.Icons[0]);
        PinIcon = System.Array.IndexOf(MapPins.Icons, chosen) >= 0 ? chosen : MapPins.Icons[0];
        Draw();
    }

    /// <summary>Whether a layer's marks are shown.</summary>
    public bool Shows(Layer layer) => !hidden[(int)layer];

    /// <summary>Pins put down, of how many may be: written under the pictures.</summary>
    public void ShowCount(int pins) => pinCount.text = $"{pins} of {JournalRecord.MostPins} pins";

    /// <summary>Handles a left click at a screen point: a layer turned off or on, or a pin picture chosen. True when it was the legend's.</summary>
    public bool Click(Vector2 screen)
    {
        foreach ((Layer layer, RectTransform row, Image _, TMP_Text _) in rows)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(row, screen, null))
            {
                hidden[(int)layer] = !hidden[(int)layer];
                Remember(() => PlayerPrefs.SetInt(hiddenKey + layer, hidden[(int)layer] ? 1 : 0));
                Draw();
                return true;
            }
        }

        foreach ((string icon, RectTransform cell, Image _, Image _) in choices)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(cell, screen, null))
            {
                PinIcon = icon;
                Remember(() => PlayerPrefs.SetString(PinKey, icon));
                Draw();
                return true;
            }
        }

        return false;
    }

    // A preference that can't be written is only not remembered.
    private static void Remember(System.Action write)
    {
        try
        {
            write();
        }
        catch (PlayerPrefsException)
        {
        }
    }

    private void Draw()
    {
        UIStyle style = UIStyle.Current;
        foreach ((Layer layer, RectTransform _, Image icon, TMP_Text label) in rows)
        {
            bool on = Shows(layer);
            icon.color = on ? style.AccentBright : HearthKit.Faded(style.Muted, 0.45f);
            label.color = on ? style.Text : style.Muted;
            label.fontStyle = on ? FontStyles.Normal : FontStyles.Strikethrough;
        }

        foreach ((string icon, RectTransform _, Image ring, Image picture) in choices)
        {
            bool chosen = icon == PinIcon;
            ring.color = chosen ? style.Accent : new Color(0.08f, 0.065f, 0.05f, 0.9f);
            picture.color = chosen ? new Color(0.12f, 0.06f, 0.03f, 1f) : style.Text;
        }
    }

    private void Heading(string words, ref float y, UIStyle style)
    {
        TMP_Text heading = Words("Heading " + words, words.ToUpperInvariant(), 0f, y, Wide, 24f, 15f, style.Accent);
        heading.characterSpacing = 6f;
        y += 30f;
    }

    private void Row(Layer layer, Sprite sprite, string words, ref float y, UIStyle style)
    {
        RectTransform row = Box("Row " + layer, 0f, y, Wide, RowHigh);
        Image icon = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
        icon.rectTransform.SetParent(row, false);
        icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 1f);
        icon.rectTransform.pivot = new Vector2(0f, 1f);
        icon.rectTransform.anchoredPosition = new Vector2(2f, -5f);
        icon.rectTransform.sizeDelta = new Vector2(24f, 24f);
        icon.sprite = sprite;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        TMP_Text label = CodeUI.Label("Label", row, 36f, 4f, Wide - 36f, 26f, 18f, style.Text);
        label.text = words;
        label.raycastTarget = false;
        rows.Add((layer, row, icon, label));
        y += RowHigh;
    }

    private TMP_Text Words(string name, string words, float x, float y, float wide, float high, float size, Color colour)
    {
        TMP_Text text = CodeUI.Label(name, root, x, y, wide, high, size, colour);
        text.text = words;
        text.raycastTarget = false;
        return text;
    }

    private RectTransform Box(string name, float x, float y, float wide, float high) => CodeUI.At(name, root, x, y, wide, high);
}
