using System.Collections.Generic;
using UnityEngine;

/// <summary>The overlays the Keeper's view walks through (V): none, the light, the homes.</summary>
public enum KeeperOverlayMode
{
    Off,
    /// <summary>The lit ground night creatures keep out of: each light's reach, dark torches in red.</summary>
    Light,
    /// <summary>Each home's level and quality over it (the chips: KeeperHud.MarkFor).</summary>
    Homes,
    /// <summary>How far each workplace's worker walks to a chest: green with one in reach, red with none (benches stall for it); each
    /// Farmer's tending reach (the feature research of 2026-11-30: Banished's, Timberborn's ranges).</summary>
    Reach,
    /// <summary>A chip over each person with something to see: idle or stalled at work, in low spirits, inspired (Timberborn's status
    /// icons; Docs/KeepersViewUX_2026-11-30.md step 15).</summary>
    People,
}

/// <summary>
/// The Keeper's view's overlays (Docs/KeepersViewResearch_2026-11-30.md Step 5, the light version; Frostpunk's heat view): one key walks
/// them, nothing to set. Light draws every light's reach on the ground (`VisibilitySource.Active`: fires, the ward, the torches burning)
/// in gold, and each torch that will stand dark or stands dark tonight in red, so the charcoal clock and a corruption night's side read at
/// a glance. Homes puts each house's level and quality in its chip. The lands already have their chips. A plain helper KeeperView owns.
/// </summary>
public sealed class KeeperOverlay
{
    private readonly KeeperRings lines;
    private readonly List<(Vector3 centre, float radius, Color colour)> circles = new List<(Vector3, float, Color)>();
    private float drawnAt = float.NegativeInfinity;

    public KeeperOverlay(Transform owner) => lines = new KeeperRings(owner, null, "Keeper's View Overlay");

    /// <summary>The overlay shown now.</summary>
    public static KeeperOverlayMode Mode { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Mode = KeeperOverlayMode.Off;

    /// <summary>The next overlay round Off, Light, Homes; said in a line.</summary>
    public static void Next()
    {
        Mode = Mode == KeeperOverlayMode.Off ? KeeperOverlayMode.Light : Mode == KeeperOverlayMode.Light ? KeeperOverlayMode.Homes
            : Mode == KeeperOverlayMode.Homes ? KeeperOverlayMode.Reach : Mode == KeeperOverlayMode.Reach ? KeeperOverlayMode.People : KeeperOverlayMode.Off;
        GameMessages.Post(Mode == KeeperOverlayMode.Light ? "Light: the gold is lit ground, red a torch with nothing to burn."
            : Mode == KeeperOverlayMode.Homes ? "Homes: each house's level and quality."
            : Mode == KeeperOverlayMode.Reach ? "Reach: each workplace's walk to its nearest chest: green short, amber long, red very long or none; blue, a Farmer's fields."
            : Mode == KeeperOverlayMode.People ? "People: a mark over anyone idle or stalled at work, in low spirits, or inspired."
            : "Overlays off.", MessageKind.Info);
    }

    public static string NameOf(KeeperOverlayMode mode) => mode == KeeperOverlayMode.Light ? "Light" : mode == KeeperOverlayMode.Homes ? "Homes"
        : mode == KeeperOverlayMode.Reach ? "Reach" : mode == KeeperOverlayMode.People ? "People" : "Off";

    /// <summary>Draws the light overlay (twice a second is enough), or hides it.</summary>
    public void Draw(bool hidden)
    {
        if (hidden || (Mode != KeeperOverlayMode.Light && Mode != KeeperOverlayMode.Reach))
        {
            lines.Hide();
            drawnAt = float.NegativeInfinity;
            return;
        }

        if (Time.unscaledTime - drawnAt < 0.5f)
        {
            return;
        }

        drawnAt = Time.unscaledTime;
        circles.Clear();
        UIStyle style = UIStyle.Current;
        if (Mode == KeeperOverlayMode.Reach)
        {
            DrawReach(style);
            lines.ShowCircles(circles, links);
            return;
        }

        foreach (VisibilitySource light in VisibilitySource.Active)
        {
            if (light != null && light.isActiveAndEnabled && light.Radius > 0.5f)
            {
                circles.Add((light.transform.position, light.Radius, style.AccentBright));
            }
        }

        // Torches out: by day faded (they light at dusk), and red once it is dark enough for them and they still stand unlit. Torches on
        // a scaffold or a ruin never light and aren't drawn.
        foreach (TorchFuel torch in TorchFuel.All)
        {
            if (torch == null || torch.IsLit || !torch.CanBurn || torch.LightRadius <= 0.5f)
            {
                continue;
            }

            Color colour = torch.WantsLight ? style.Danger : HearthKit.Faded(style.Accent, 0.4f);
            circles.Add((torch.transform.position, torch.LightRadius, colour));
        }

        lines.ShowCircles(circles);
    }

    public void Hide() => lines.Hide();

    private readonly List<(Vector3 from, Vector3 to, Color colour)> links = new List<(Vector3, Vector3, Color)>();
    private const float ShortWalk = 25f;
    private const float LongWalk = 60f;

    // Each workplace's walk to its nearest chest, a line over the ground (chests are reached at any distance, but a long walk slows the
    // work): green a short walk, amber a long one, red a very long one, a red ring for none at all; each Farmer's tending reach.
    private void DrawReach(UIStyle style)
    {
        links.Clear();
        foreach (CraftingStation station in CraftingStation.Active)
        {
            if (station == null || station.Type == CraftingStationType.Farm || station.Type == CraftingStationType.None
                || station.GetComponent<HomePortal>() != null || station.GetComponent<ColdHearth>() != null)
            {
                continue;
            }

            Vector3 at = station.transform.position;
            StashChest chest = StashChest.Nearest(at, 1000f);
            if (chest == null)
            {
                circles.Add((at, 3f, style.Danger));
                continue;
            }

            float metres = Vector3.Distance(at, chest.transform.position);
            Color colour = metres <= ShortWalk ? HearthKit.Faded(style.Good, 0.9f) : metres <= LongWalk ? style.Warning : style.Danger;
            circles.Add((at, 1.6f, colour));
            links.Add((at, chest.transform.position, colour));
        }

        float tend = FarmSettings.Current.TendReach;
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            ResidentLife life = record != null && record.Resident != null && Fields.Farms(record) ? ResidentLife.Of(record.Resident) : null;
            BuildingObject plot = life != null && life.TryGetComponent(out ResidentNpc npc) ? npc.Workplace : null;
            if (plot != null)
            {
                circles.Add((plot.transform.position, tend, HearthKit.Faded(style.Info, 0.85f)));
            }
        }
    }

    /// <summary>A house's chip while Homes is shown: its level and quality ("Warm · 12"); null for anything else.</summary>
    public static string HomeWords(BuildingObject building)
    {
        if (Mode != KeeperOverlayMode.Homes || building == null)
        {
            return null;
        }

        HomeQuality.Report report = HomeLife.Of(building);
        return report == null ? null : $"{(report.Level != null ? report.Level.name : "Plain")} · {report.Quality}";
    }
}
