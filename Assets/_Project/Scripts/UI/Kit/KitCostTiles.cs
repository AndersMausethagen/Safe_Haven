using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What something costs as picture tiles (redesign R3, the UI review of 2026-12-07; WoW's and Diablo IV's reagent tiles), the same in
/// the recipe browser and the Haven's pages: each material's picture with had/needed on a strip along its foot, green when enough is
/// had and amber while short, its name under it (two short lines, smaller rather than cut) and its whole tooltip on hover. One row; a
/// little smaller when there are more than four. Made in code under any rect, placed from a top-left point.
/// </summary>
public sealed class KitCostTiles
{
    /// <summary>The height a row takes, tiles and names: what to leave free for it.</summary>
    public const float RowHeight = TileSize + 4f + NameHigh + 4f;

    private const float TileSize = 52f;
    private const float Gap = 10f;
    // Two short lines: "Crude Stone Arrow" fits whole under a tile.
    private const float NameHigh = 30f;

    /// <summary>One cost: the material (for its tooltip), its picture and name, what is had and what it takes.</summary>
    public readonly struct Cost
    {
        public Cost(Object material, Sprite icon, string name, int have, int need)
        {
            Material = material;
            Icon = icon;
            Name = name;
            Have = have;
            Need = need;
        }

        public Object Material { get; }
        public Sprite Icon { get; }
        public string Name { get; }
        public int Have { get; }
        public int Need { get; }
    }

    private sealed class Tile
    {
        public RectTransform Rect;
        public Image Picture;
        public Image Rim;
        public TMP_Text Count;
        public TMP_Text Name;
        public Object Material;
        public int Have = -1;
        public int Need = -1;
        public HoverTip Tip;
    }

    private readonly RectTransform parent;
    private readonly List<Tile> tiles = new List<Tile>();

    public KitCostTiles(RectTransform parent)
    {
        this.parent = parent;
    }

    /// <summary>Shows <paramref name="costs"/> in a row <paramref name="width"/> wide from <paramref name="topLeft"/> (y down).</summary>
    public void Show(IReadOnlyList<Cost> costs, float width, Vector2 topLeft)
    {
        float gap = costs.Count <= 4 ? Gap : 8f;
        float size = costs.Count <= 4 ? TileSize : Mathf.Min(TileSize, Mathf.Floor((width - (costs.Count - 1) * gap) / costs.Count));
        UIStyle style = UIStyle.Current;
        for (int i = 0; i < costs.Count; i++)
        {
            Tile tile = TileAt(i);
            Cost cost = costs[i];
            bool enough = cost.Have >= cost.Need;
            // A tip up over this tile says what it shows now (another recipe chosen by key or pad, the bag changed).
            bool changed = tile.Material != cost.Material || tile.Have != cost.Have || tile.Need != cost.Need;
            tile.Material = cost.Material;
            tile.Have = cost.Have;
            tile.Need = cost.Need;
            float x = topLeft.x + i * (size + gap);
            tile.Rect.gameObject.SetActive(true);
            tile.Rect.anchoredPosition = new Vector2(x, -topLeft.y);
            tile.Rect.sizeDelta = new Vector2(size, size);
            tile.Picture.sprite = cost.Icon;
            tile.Picture.enabled = cost.Icon != null;
            tile.Rim.color = HearthKit.Faded(enough ? style.Good : style.Warning, enough ? 0.75f : 0.9f);
            tile.Count.text = $"{Mathf.Min(cost.Have, 999)}/{cost.Need}";
            tile.Count.color = enough ? style.Good : style.Warning;
            tile.Name.text = cost.Name;
            RectTransform nameRect = tile.Name.rectTransform;
            nameRect.anchoredPosition = new Vector2(x - gap * 0.5f, -(topLeft.y + size + 2f));
            nameRect.sizeDelta = new Vector2(size + gap, NameHigh);
            tile.Name.gameObject.SetActive(true);
            if (changed && tile.Tip != null)
            {
                tile.Tip.Refresh();
            }
        }

        for (int i = costs.Count; i < tiles.Count; i++)
        {
            tiles[i].Rect.gameObject.SetActive(false);
            tiles[i].Name.gameObject.SetActive(false);
        }
    }

    public void Hide()
    {
        foreach (Tile tile in tiles)
        {
            tile.Rect.gameObject.SetActive(false);
            tile.Name.gameObject.SetActive(false);
        }
    }

    private Tile TileAt(int index)
    {
        while (tiles.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            RectTransform card = HearthKit.Card(parent, $"Cost Tile {tiles.Count}", 0f, 0f, TileSize, TileSize, 0.8f);
            // The card's face catches the pointer, for the tooltip; a layout group over the parent leaves it where it is put.
            card.GetComponent<Image>().raycastTarget = true;
            card.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var tile = new Tile { Rect = card };
            tile.Picture = CodeUI.Stretch("Picture", card).gameObject.AddComponent<Image>();
            ((RectTransform)tile.Picture.transform).offsetMin = new Vector2(5f, 13f);
            ((RectTransform)tile.Picture.transform).offsetMax = new Vector2(-5f, -3f);
            tile.Picture.preserveAspect = true;
            tile.Picture.raycastTarget = false;
            tile.Rim = card.Find("Rim").GetComponent<Image>();

            // Had of needed on a dark strip along the foot.
            RectTransform strip = CodeUI.Stretch("Strip", card);
            strip.anchorMin = new Vector2(0f, 0f);
            strip.anchorMax = new Vector2(1f, 0f);
            strip.pivot = new Vector2(0.5f, 0f);
            strip.offsetMin = new Vector2(3f, 3f);
            strip.offsetMax = new Vector2(-3f, 17f);
            Image shade = strip.gameObject.AddComponent<Image>();
            shade.color = new Color(0f, 0f, 0f, 0.6f);
            shade.raycastTarget = false;
            tile.Count = CodeUI.Label("Count", strip, 0f, 0f, 10f, 14f, 13f, style.Text, TextAlignmentOptions.Center);
            RectTransform count = tile.Count.rectTransform;
            count.anchorMin = Vector2.zero;
            count.anchorMax = Vector2.one;
            count.offsetMin = count.offsetMax = Vector2.zero;
            tile.Count.raycastTarget = false;
            tile.Count.textWrappingMode = TextWrappingModes.NoWrap;
            tile.Count.enableAutoSizing = true;
            tile.Count.fontSizeMin = 10f;
            tile.Count.fontSizeMax = 13f;
            tile.Rim.transform.SetAsLastSibling();

            tile.Name = CodeUI.Label($"Cost Name {tiles.Count}", parent, 0f, 0f, 60f, NameHigh, 12f, style.Muted, TextAlignmentOptions.Top);
            tile.Name.textWrappingMode = TextWrappingModes.Normal;
            // The fonts have no ellipsis glyph.
            tile.Name.overflowMode = TextOverflowModes.Truncate;
            tile.Name.lineSpacing = -18f;
            // A long name a little smaller rather than cut.
            tile.Name.enableAutoSizing = true;
            tile.Name.fontSizeMin = 10f;
            tile.Name.fontSizeMax = 12f;
            tile.Name.raycastTarget = false;
            tile.Name.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            tile.Tip = HoverTips.AddThing(card.gameObject, () => tile.Material,
                () => $"<color={(tile.Have >= tile.Need ? UIStyle.Current.GoodHex : UIStyle.Current.WarningHex)}>{tile.Have} had, {tile.Need} needed</color>");
            tiles.Add(tile);
        }

        return tiles[index];
    }
}
