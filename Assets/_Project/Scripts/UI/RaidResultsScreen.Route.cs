using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Where you went" (redesign R6, the UI review of 2026-12-07; Hunt's and Tarkov's match summaries): under the haul, the raid's map
/// with the path walked, a skull where each creature fell to the player, a flag where it began and the doorway or the fall where it
/// ended (RaidRoute). Nothing to press: a look back before going home.
/// </summary>
public sealed partial class RaidResultsScreen
{
    private const float RouteWide = 330f;
    private const int MostDots = 140;
    private RectTransform route;

    private void ShowRoute()
    {
        if (route != null || haulPanel == null || !RaidRoute.HasRoute || RaidRoute.Area.width <= 0f || RaidRoute.Area.height <= 0f)
        {
            return;
        }

        UIStyle style = UIStyle.Current;
        Rect area = RaidRoute.Area;
        float high = Mathf.Clamp(RouteWide * area.height / area.width, 160f, RouteWide);
        // Under the haul's panel, fading in with it.
        route = CodeUI.At("Where You Went", haulPanel, PanelInset, 0f, RouteWide + 16f, high + 50f);
        route.anchorMin = route.anchorMax = new Vector2(0f, 0f);
        route.pivot = new Vector2(0f, 1f);
        route.anchoredPosition = new Vector2(PanelInset, -10f);

        int kills = 0;
        foreach (RaidRoute.Mark mark in RaidRoute.Marks)
        {
            kills += mark.Kind == RaidRoute.MarkKind.Kill ? 1 : 0;
        }

        TMP_Text heading = CodeUI.Label("Heading", route, 0f, 0f, RouteWide + 16f, 26f, 15f, style.Accent);
        heading.characterSpacing = 6f;
        heading.richText = true;
        heading.text = "WHERE YOU WENT" + (kills > 0 ? $"  <color={style.MutedHex}>{kills} brought down</color>" : "");
        RectTransform frame = HearthKit.Card(route, "Map Card", 0f, 32f, RouteWide + 16f, high + 16f, 0.5f);
        RectTransform map = CodeUI.At("Map", frame, 8f, 8f, RouteWide, high);
        RawImage paper = map.gameObject.AddComponent<RawImage>();
        paper.texture = RaidRoute.Map;
        paper.color = RaidRoute.Map != null ? Color.white : new Color(0.55f, 0.48f, 0.36f, 1f);
        paper.raycastTarget = false;

        // The path as a trail of dots, thinned to a readable few; then what happened along it, on top.
        var path = RaidRoute.Path;
        int step = Mathf.Max(1, Mathf.CeilToInt(path.Count / (float)MostDots));
        for (int i = 0; i < path.Count; i += step)
        {
            Dot(map, path[i], area, high, 5f, new Color(0.98f, 0.86f, 0.5f, 0.9f), null);
        }

        Dot(map, path[0], area, high, 18f, style.Text, style.Icon("Flag"));
        foreach (RaidRoute.Mark mark in RaidRoute.Marks)
        {
            switch (mark.Kind)
            {
                case RaidRoute.MarkKind.Kill:
                    Dot(map, mark.At, area, high, 14f, style.Danger, style.Icon("Skull"));
                    break;
                case RaidRoute.MarkKind.Extracted:
                    Dot(map, mark.At, area, high, 24f, style.Good, style.ExitMark);
                    break;
                default:
                    Dot(map, mark.At, area, high, 24f, style.Danger, style.Icon("Cross"));
                    break;
            }
        }
    }

    private static void Dot(RectTransform map, Vector2 at, Rect area, float high, float size, Color colour, Sprite sprite)
    {
        float x = Mathf.Clamp01((at.x - area.xMin) / area.width) * RouteWide;
        float y = Mathf.Clamp01((at.y - area.yMin) / area.height) * high;
        RectTransform dot = CodeUI.At("Dot", map, 0f, 0f, size, size);
        dot.anchorMin = dot.anchorMax = Vector2.zero;
        dot.pivot = new Vector2(0.5f, 0.5f);
        dot.anchoredPosition = new Vector2(x, y);
        Image image = dot.gameObject.AddComponent<Image>();
        image.sprite = sprite != null ? sprite : UISprites.Disc;
        image.color = colour;
        image.preserveAspect = true;
        image.raycastTarget = false;
        if (sprite != null)
        {
            Outline shade = dot.gameObject.AddComponent<Outline>();
            shade.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shade.effectDistance = new Vector2(1f, -1f);
        }
    }
}
