using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hardwood bracing and mortared stone (Docs/WoodEconomy_2026-11-30.md, Docs/StoneEconomy_2026-12-02.md, the user's "no heavy
/// micromanagement"): each is bought once at the portal, and every wall and gate of its kind in the Haven (WardBreachSettings › Braced
/// Walls / Mortared Walls), standing now or built later, has more health. One choice for the whole Haven, never an upgrade for each piece
/// of a line. Kept in the settlement (SettlementState.WallsBraced / WallsMortared) and saved with it.
/// </summary>
public static class WallBracing
{
    // The two Haven-wide treatments: what each strengthens, what it costs and whether the Haven has it.
    private enum Kind
    {
        Hardwood,
        Mortar,
    }

    private static IReadOnlyList<BuildingDefinition> Walls(Kind kind, WardBreachSettings settings) =>
        kind == Kind.Hardwood ? settings.BracedWalls : settings.MortaredWalls;

    private static IReadOnlyList<ItemAmount> Cost(Kind kind, WardBreachSettings settings) =>
        kind == Kind.Hardwood ? settings.BracingCost : settings.MortarCost;

    private static float Share(Kind kind, WardBreachSettings settings) =>
        kind == Kind.Hardwood ? settings.BracedHealthShare : settings.MortaredHealthShare;

    private static bool Done(Kind kind, IHavenView haven) => haven != null && (kind == Kind.Hardwood ? haven.WallsBraced : haven.WallsMortared);

    /// <summary>How much more health a piece of <paramref name="building"/> has in <paramref name="haven"/>: the braced share for a
    /// wooden wall once the walls are braced, the mortared share for a stone wall once they are mortared, else 0. Pure over its inputs.</summary>
    public static float ShareFor(BuildingDefinition building, IHavenView haven, WardBreachSettings settings = null)
    {
        if (settings == null)
        {
            settings = WardBreachSettings.Current;
        }

        if (building == null || haven == null || settings == null)
        {
            return 0f;
        }

        float share = 0f;
        foreach (Kind kind in Kinds)
        {
            if (Done(kind, haven) && Contains(Walls(kind, settings), building))
            {
                share += Share(kind, settings);
            }
        }

        return share;
    }

    private static readonly Kind[] Kinds = { Kind.Hardwood, Kind.Mortar };

    /// <summary>The choice to brace the wooden walls, for the portal's menu; null once braced, in a friend's Haven, or while no wooden
    /// wall stands to brace.</summary>
    public static MenuAction BraceAction(GameObject user) => ActionFor(Kind.Hardwood, user);

    /// <summary>The choice to mortar the stone walls, for the portal's menu; null once mortared, in a friend's Haven, or while no stone
    /// wall stands to mortar.</summary>
    public static MenuAction MortarAction(GameObject user) => ActionFor(Kind.Mortar, user);

    private static MenuAction ActionFor(Kind kind, GameObject user)
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (settings == null || Cost(kind, settings).Count == 0 || HavenVisit.IsVisiting || Done(kind, GameSession.Home))
        {
            return null;
        }

        if (Standing(kind, settings).Count == 0)
        {
            return null;
        }

        bool affordable = MaterialPool.For(user).CanAfford(System.Array.Empty<ResourceAmount>(), Cost(kind, settings), out string missing);
        string lacking = affordable ? "" : $"   <color={UIStyle.Hex(UIStyle.Current.Danger)}>{missing}</color>";
        string walls = kind == Kind.Hardwood ? "wooden" : "stone";
        string detail = $"+{Mathf.RoundToInt(Share(kind, settings) * 100f)}% health for every {walls} wall, now and later: "
                        + AmountText.Describe(Cost(kind, settings)) + lacking;
        string title = kind == Kind.Hardwood ? "Brace the wooden walls" : "Mortar the stone walls";
        return new MenuAction(title, detail, affordable, () => Strengthen(kind, user)) { Icon = "Hammer" };
    }

    private static void Strengthen(Kind kind, GameObject user)
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (settings == null || HavenVisit.IsVisiting || Done(kind, GameSession.Home)
            || !MaterialPool.For(user).TrySpend(System.Array.Empty<ResourceAmount>(), Cost(kind, settings)))
        {
            return;
        }

        if (kind == Kind.Hardwood)
        {
            GameSession.Home.BraceWalls();
        }
        else
        {
            GameSession.Home.MortarWalls();
        }

        List<Construction> walls = Standing(kind, settings);
        foreach (Construction wall in walls)
        {
            wall.RefreshHealthBonus();
        }

        Shown(kind) = true;
        string pieces = $"{walls.Count} piece{(walls.Count == 1 ? "" : "s")} stronger, and every one built from now on.";
        string done = kind == Kind.Hardwood ? "The wooden walls are braced with Hardwood" : "The stone walls are mortared with Granite";
        GameMessages.Post($"{done}: {pieces}", MessageKind.Gain);
        Vector3 at = user != null ? user.transform.position : Vector3.zero;
        HavenLog.Note(kind == Kind.Hardwood ? "The wooden walls were braced with Hardwood." : "The stone walls were mortared with Granite.",
            "Hammer", at);
        AudioSettingsDefinition sounds = AudioManager.Sounds;
        if (sounds != null)
        {
            AudioManager.Play(sounds.Repaired, at);
        }
    }

    // Whether the walls standing in the loaded scene were last put right for braced / mortared walls (Refresh).
    private static bool shownBraced;
    private static bool shownMortared;

    private static ref bool Shown(Kind kind)
    {
        if (kind == Kind.Hardwood)
        {
            return ref shownBraced;
        }

        return ref shownMortared;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => ForgetGame();

    /// <summary>Another game, or another Haven, begins (GameSession.Reset): what the last one's walls showed isn't this one's (bug hunt
    /// 2026-12-03: a game quit to the menu left them set, and a friend's mortared Haven visited next was taken as shown already).</summary>
    public static void ForgetGame()
    {
        shownBraced = false;
        shownMortared = false;
    }

    /// <summary>Puts the standing walls' health right when the Haven they stand in was braced or mortared since they were last (a friend's
    /// copy of the host's Haven, HavenSync). Walls built or loaded afterwards read it themselves (Construction).</summary>
    public static void Refresh()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (settings == null)
        {
            return;
        }

        foreach (Kind kind in Kinds)
        {
            bool done = Done(kind, GameSession.Here);
            if (done == Shown(kind))
            {
                continue;
            }

            Shown(kind) = done;
            foreach (Construction wall in Standing(kind, settings))
            {
                wall.RefreshHealthBonus();
            }
        }
    }

    // The walls and gates of <paramref name="kind"/> standing in the loaded scene.
    private static List<Construction> Standing(Kind kind, WardBreachSettings settings)
    {
        var walls = new List<Construction>();
        IReadOnlyList<BuildingDefinition> list = Walls(kind, settings);
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building != null && Contains(list, building.Definition) && building.TryGetComponent(out Construction construction)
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
