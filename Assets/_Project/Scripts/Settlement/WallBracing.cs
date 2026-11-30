using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hardwood bracing (Docs/WoodEconomy_2026-11-30.md, the user's "no heavy micromanagement"): bought once at the portal, every wooden
/// wall and gate in the Haven (WardBreachSettings › Braced Walls), standing now or built later, has more health. One choice for the whole
/// Haven, never an upgrade for each piece of a line. Kept in the settlement (SettlementState.WallsBraced) and saved with it.
/// </summary>
public static class WallBracing
{
    /// <summary>How much more health a piece of <paramref name="building"/> has in <paramref name="haven"/>: the braced share for a
    /// wooden wall once the walls are braced, else 0. Pure over its inputs.</summary>
    public static float ShareFor(BuildingDefinition building, IHavenView haven, WardBreachSettings settings = null)
    {
        if (settings == null)
        {
            settings = WardBreachSettings.Current;
        }

        return building != null && haven != null && haven.WallsBraced && settings != null && Contains(settings.BracedWalls, building)
            ? settings.BracedHealthShare
            : 0f;
    }

    /// <summary>The choice to brace the wooden walls, for the portal's menu; null once braced, in a friend's Haven, or while no wooden
    /// wall stands to brace.</summary>
    public static MenuAction BraceAction(GameObject user)
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (settings == null || settings.BracingCost.Count == 0 || HavenVisit.IsVisiting || GameSession.Home.WallsBraced)
        {
            return null;
        }

        int pieces = Standing(settings).Count;
        if (pieces == 0)
        {
            return null;
        }

        bool affordable = MaterialPool.For(user).CanAfford(System.Array.Empty<ResourceAmount>(), settings.BracingCost, out string missing);
        string lacking = affordable ? "" : $"   <color={UIStyle.Hex(UIStyle.Current.Danger)}>{missing}</color>";
        string detail = $"+{Mathf.RoundToInt(settings.BracedHealthShare * 100f)}% health for every wooden wall, now and later: "
                        + AmountText.Describe(settings.BracingCost) + lacking;
        return new MenuAction("Brace the wooden walls", detail, affordable, () => Brace(user)) { Icon = "Hammer" };
    }

    private static void Brace(GameObject user)
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (settings == null || HavenVisit.IsVisiting || GameSession.Home.WallsBraced
            || !MaterialPool.For(user).TrySpend(System.Array.Empty<ResourceAmount>(), settings.BracingCost))
        {
            return;
        }

        GameSession.Home.BraceWalls();
        List<Construction> walls = Standing(settings);
        foreach (Construction wall in walls)
        {
            wall.RefreshHealthBonus();
        }

        shownBraced = true;
        GameMessages.Post($"The wooden walls are braced with Hardwood: {walls.Count} piece{(walls.Count == 1 ? "" : "s")} stronger, and every one built from now on.", MessageKind.Gain);
        Vector3 at = user != null ? user.transform.position : Vector3.zero;
        HavenLog.Note("The wooden walls were braced with Hardwood.", "Hammer", at);
        AudioSettingsDefinition sounds = AudioManager.Sounds;
        if (sounds != null)
        {
            AudioManager.Play(sounds.Repaired, at);
        }
    }

    // Whether the walls standing in the loaded scene were last put right for braced walls (Refresh).
    private static bool shownBraced;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => shownBraced = false;

    /// <summary>Puts the standing walls' health right when the Haven they stand in was braced since they were last (a friend's copy of the
    /// host's Haven, HavenSync). Walls built or loaded afterwards read it themselves (Construction).</summary>
    public static void Refresh()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        bool braced = GameSession.Here.WallsBraced;
        if (settings == null || braced == shownBraced)
        {
            return;
        }

        shownBraced = braced;
        foreach (Construction wall in Standing(settings))
        {
            wall.RefreshHealthBonus();
        }
    }

    // The wooden walls and gates standing in the loaded scene.
    private static List<Construction> Standing(WardBreachSettings settings)
    {
        var walls = new List<Construction>();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building != null && Contains(settings.BracedWalls, building.Definition) && building.TryGetComponent(out Construction construction)
                && construction.IsStanding)
            {
                walls.Add(construction);
            }
        }

        return walls;
    }

    private static bool Contains(IReadOnlyList<BuildingDefinition> list, BuildingDefinition building)
    {
        foreach (BuildingDefinition one in list)
        {
            if (one == building)
            {
                return true;
            }
        }

        return false;
    }
}
