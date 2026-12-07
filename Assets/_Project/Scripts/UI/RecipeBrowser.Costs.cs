using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What a recipe needs as picture tiles (redesign R3, the UI review of 2026-12-07; WoW's and Diablo IV's reagent tiles): each
/// material's picture with had/needed along its foot, green when enough is had and amber while short, its name under it and its
/// whole tooltip on hover. They replace the rows of "icon, name, 29 / 2" in the Needs list. A recipe needs five at most, so they sit
/// in one row (smaller when there are five). Part of RecipeBrowser, in its own file.
/// </summary>
public sealed partial class RecipeBrowser
{
    private const float TileGap = 10f;
    // Two short lines: "Crude Stone Arrow" fits whole under a tile.
    private const float NameHigh = 30f;

    private sealed class CostTile
    {
        public RectTransform Rect;
        public Image Picture;
        public Image Rim;
        public TMP_Text Count;
        public TMP_Text Name;
        public Object Material;
        public int Have;
        public int Need;
        public HoverTip Tip;
    }

    private readonly List<CostTile> costTiles = new List<CostTile>();

    private void ShowCostTiles(List<(Object Material, Sprite Icon, string Name, int Have, int Need)> costs)
    {
        if (costList == null)
        {
            return;
        }

        // The scene's rows stay made but hidden: the tiles say it all.
        foreach (RecipeCostRow row in costRows)
        {
            row.gameObject.SetActive(false);
        }

        float width = costList.rect.width > 1f ? costList.rect.width : 252f;
        float size = costs.Count <= 4 ? 52f : Mathf.Min(52f, Mathf.Floor((width - (costs.Count - 1) * 8f) / costs.Count));
        float gap = costs.Count <= 4 ? TileGap : 8f;
        UIStyle style = UIStyle.Current;
        for (int i = 0; i < costs.Count; i++)
        {
            CostTile tile = Tile(i);
            var (material, sprite, name, have, need) = costs[i];
            bool enough = have >= need;
            // A tip up over this tile says what it shows now (another recipe chosen by key or pad, the bag changed).
            bool changed = tile.Material != material || tile.Have != have || tile.Need != need;
            tile.Material = material;
            tile.Have = have;
            tile.Need = need;
            tile.Rect.gameObject.SetActive(true);
            tile.Rect.anchoredPosition = new Vector2(i * (size + gap), -4f);
            tile.Rect.sizeDelta = new Vector2(size, size);
            tile.Picture.sprite = sprite;
            tile.Picture.enabled = sprite != null;
            tile.Rim.color = HearthKit.Faded(enough ? style.Good : style.Warning, enough ? 0.75f : 0.9f);
            tile.Count.text = $"{Mathf.Min(have, 999)}/{need}";
            tile.Count.color = enough ? style.Good : style.Warning;
            tile.Name.text = name;
            var nameRect = tile.Name.rectTransform;
            nameRect.anchoredPosition = new Vector2(i * (size + gap) - gap * 0.5f, -4f - size - 2f);
            nameRect.sizeDelta = new Vector2(size + gap, NameHigh);
            tile.Name.gameObject.SetActive(true);
            if (changed && tile.Tip != null)
            {
                tile.Tip.Refresh();
            }
        }

        for (int i = costs.Count; i < costTiles.Count; i++)
        {
            costTiles[i].Rect.gameObject.SetActive(false);
            costTiles[i].Name.gameObject.SetActive(false);
        }
    }

    private CostTile Tile(int index)
    {
        while (costTiles.Count <= index)
        {
            UIStyle style = UIStyle.Current;
            RectTransform card = HearthKit.Card(costList, $"Cost Tile {costTiles.Count}", 0f, 0f, 52f, 52f, 0.8f);
            // The card's face catches the pointer, for the tooltip; the list's layout group leaves it where it is put.
            card.GetComponent<Image>().raycastTarget = true;
            card.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var tile = new CostTile { Rect = card };
            tile.Picture = CodeUI.Stretch("Picture", card).gameObject.AddComponent<Image>();
            ((RectTransform)tile.Picture.transform).offsetMin = new Vector2(5f, 13f);
            ((RectTransform)tile.Picture.transform).offsetMax = new Vector2(-5f, -3f);
            tile.Picture.preserveAspect = true;
            tile.Picture.raycastTarget = false;
            tile.Rim = card.Find("Rim").GetComponent<Image>();
            tile.Rim.transform.SetAsLastSibling();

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

            tile.Name = CodeUI.Label($"Cost Name {costTiles.Count}", costList, 0f, 0f, 60f, NameHigh, 12f, style.Muted, TextAlignmentOptions.Center);
            tile.Name.textWrappingMode = TextWrappingModes.Normal;
            tile.Name.overflowMode = TextOverflowModes.Truncate;
            tile.Name.lineSpacing = -18f;
            tile.Name.alignment = TextAlignmentOptions.Top;
            // A long name ("Crude Stone Arrow") a little smaller rather than cut.
            tile.Name.enableAutoSizing = true;
            tile.Name.fontSizeMin = 10f;
            tile.Name.fontSizeMax = 12f;
            tile.Name.raycastTarget = false;
            tile.Name.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            tile.Tip = HoverTips.AddThing(card.gameObject, () => tile.Material,
                () => $"<color={(tile.Have >= tile.Need ? UIStyle.Current.GoodHex : UIStyle.Current.WarningHex)}>{tile.Have} had, {tile.Need} needed</color>");
            costTiles.Add(tile);
        }

        return costTiles[index];
    }
}
