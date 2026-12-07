using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a recipe needs as picture tiles (redesign R3, the UI review of 2026-12-07; KitCostTiles, the same as the Haven's pages use):
/// they replace the rows of "icon, name, 29 / 2" in the Needs list. A recipe needs five at most, so they sit in one row. Part of
/// RecipeBrowser, in its own file.
/// </summary>
public sealed partial class RecipeBrowser
{
    private KitCostTiles costTiles;

    private void ShowCostTiles(IReadOnlyList<KitCostTiles.Cost> costs)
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

        costTiles ??= new KitCostTiles(costList);
        costTiles.Show(costs, costList.rect.width > 1f ? costList.rect.width : 252f, new Vector2(0f, 4f));
    }
}
