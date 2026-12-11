using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Makes the briefing's rumours true: when the raid begins it stands each one's event at a place the map set aside for it
/// (RaidMap.RumourSpots), or on a painted map somewhere far from the player; the rumours of the lost stand together, at a place the
/// run's own rumours leave or beside one of theirs (RaidRumours.WhereTheyStand). They wait on the HUD for the whole raid and don't
/// count against the raid's random events. Installed by RaidRumoursSystem. A late rumour (RaidRumourDefinition › Appears At Stage)
/// keeps its spot from the start but appears only as its stage begins, called out with where it is.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RaidEventDirector))]
public sealed class RaidRumourDirector : MonoBehaviour
{
    private const float FarFrom = 60f;
    private const float FarTo = 130f;

    /// <summary>Metres within which a rumour's beacon shows and its site counts as found; a standing site's too (RaidEventDirector.Stand).</summary>
    public const float BeaconShowsWithin = 40f;

    private RaidDirector director;
    private RaidEventDirector events;
    private bool placed;
    // Late rumours and the spots kept for them, until their stage begins.
    private readonly List<(RaidRumourDefinition rumour, Vector3 spot)> later = new List<(RaidRumourDefinition, Vector3)>();

    private void Awake()
    {
        director = GetComponent<RaidDirector>();
        events = GetComponent<RaidEventDirector>();
    }

    private void OnEnable() => director.StageChanged += OnStageChanged;

    private void OnDisable() => director.StageChanged -= OnStageChanged;

    // index: the stages begun (1 the first, RaidStages.Get).
    private void OnStageChanged(int index, RaidStage stage) => StandDue(index, true);

    private void StandDue(int begun, bool tell)
    {
        int last = director.Session.Definition.Stages.Count;
        for (int i = 0; i < later.Count; i++)
        {
            if (Mathf.Min(later[i].rumour.AppearsAtStage, last) > begun)
            {
                continue;
            }

            (RaidRumourDefinition rumour, Vector3 spot) = later[i];
            later.RemoveAt(i--);
            Stand(rumour, spot);
            if (tell && director.Player != null)
            {
                Vector3 from = director.Player.transform.position;
                string way = HavenPlaceVerbs.Compass(new Vector2(from.x, from.z), new Vector2(spot.x, spot.z));
                string what = rumour.Seeks != null ? $"A cry for help, to the {way}" : $"{(rumour.Site != null ? rumour.Site.DisplayName : "Something")} stirs, to the {way}";
                GameMessages.Post($"{what}. It is marked on your map.", MessageKind.Info);
            }
        }
    }

    private void Update()
    {
        if (placed || !director.IsRunning || director.Player == null)
        {
            return;
        }

        placed = true;
        PlayerCrafting crafting = director.Player.GetComponent<PlayerCrafting>();
        List<RaidRumourDefinition> rumours = RaidRumours.For(director.Session.Definition, director.Session.Seed, GameSession.Here, crafting,
            director.Session.WidthScale, director.Session.ExtraRumours, director.Session.QuestsUnderWay, director.Session.Tales);
        RaidMap map = FindAnyObjectByType<RaidMap>();
        IReadOnlyList<Vector3> spots = map != null ? map.RumourSpots : null;
        var random = new System.Random(RaidLayout.SeedFor(director.Session.Seed, "Rumour Spots"));
        var path = new NavMeshPath();
        Vector3 arrival = director.Player.transform.position;
        var pieces = new List<RaidSetPieceDefinition>();
        if (spots != null)
        {
            foreach (Vector3 at in spots)
            {
                pieces.Add(PieceAt(at));
            }
        }

        // Those who ask for a place choose first. The rumours of the lost (on top of the run's count) take none of the run's own spots:
        // they stand together at a spot the run's own leave, else beside the run's own farthest from the player, so a lost horse never
        // pushes a rescue off the map's spots and is never found near where the player arrives (RaidRumours.WhereTheyStand).
        RaidRumoursSystem system = director.Session.Definition.GetSystem<RaidRumoursSystem>();
        bool onTop = system != null && !system.RecoveryTakesSlots;
        rumours = RaidRumours.PlacingOrder(rumours, onTop);
        List<RumourPlace> places = RaidRumours.WhereTheyStand(rumours, spots, pieces, arrival, onTop);
        // Every site's spot so far, so those standing beside a place keep clear of the rest.
        var standing = new List<Vector3>();
        foreach (RumourPlace place in places)
        {
            if (place.Kind == RumourPlaceKind.AtSpot)
            {
                standing.Add(spots[place.Spot]);
            }
        }

        Vector3? lostAt = null;
        for (int i = 0; i < rumours.Count; i++)
        {
            RumourPlace place = places[i];
            Vector3 spot;
            if (place.Kind == RumourPlaceKind.AtSpot)
            {
                spot = spots[place.Spot];
            }
            else if (place.Kind == RumourPlaceKind.BesideSpot || (place.Kind == RumourPlaceKind.BesideTheLost && lostAt.HasValue))
            {
                spot = Beside(place.Kind == RumourPlaceKind.BesideSpot ? spots[place.Spot] : lostAt.Value, standing, arrival, random, path);
                standing.Add(spot);
            }
            else if (RaidSpots.TryFindSpot(arrival, FarFrom, FarTo, random, path, out spot))
            {
                standing.Add(spot);
            }
            else
            {
                continue;
            }

            if (onTop && rumours[i].Recovers && !lostAt.HasValue)
            {
                lostAt = spot;
            }

            if (rumours[i].AppearsAtStage > 0 && director.Session.Definition.Stages.Count > 0)
            {
                later.Add((rumours[i], spot));
                continue;
            }

            Stand(rumours[i], spot);
        }

        // Joined inside a stage (a friend's run followed late, a short test raid): what is due already stands.
        StandDue(director.StageIndex, false);
    }

    private void Stand(RaidRumourDefinition rumour, Vector3 spot)
    {
        events.BeginAt(rumour.Site, spot);
        RaidEventSite site = events.PinnedSites.Count > 0 ? events.PinnedSites[events.PinnedSites.Count - 1] : null;
        if (site != null)
        {
            site.PlaceName = PieceAt(spot)?.DisplayName ?? "";
            site.HideBeaconBeyond(BeaconShowsWithin);
            PointTheWay(site, rumour.Seeks);
        }
    }

    /// <summary>
    /// A rumour that seeks someone whose rescue is under way points the way on screen as Ingrid's own traveler does: the quest's
    /// waypoint, at the middle of the map's search area until the site is found, then on the site (the user, 2026-11-19: every
    /// rescue quest should say roughly where to look; Bjarne's only stood at his forge once found).
    /// </summary>
    private void PointTheWay(RaidEventSite site, ResidentDefinition person)
    {
        QuestLog log = QuestManager.Current != null ? QuestManager.Current.Log : GameSession.Quests;
        if (person == null || log == null)
        {
            return;
        }

        foreach (QuestLog.Entry entry in log.Entries)
        {
            if (entry.Status != QuestStatus.Active || entry.Quest == null)
            {
                continue;
            }

            IReadOnlyList<QuestObjective> objectives = entry.Quest.Objectives;
            for (int o = 0; o < objectives.Count; o++)
            {
                if (objectives[o].Type != ObjectiveType.RescuePerson || objectives[o].Person != person)
                {
                    continue;
                }

                var mark = new GameObject("Rescue Waypoint - " + person.DisplayName);
                mark.SetActive(false);
                mark.transform.SetParent(site.transform, false);
                var waypoint = mark.AddComponent<QuestWaypoint>();
                waypoint.Configure(entry.Quest, o + 1, person.DisplayName + ", somewhere near");
                mark.AddComponent<RescueWaypointFollower>().Bind(site, waypoint, person.DisplayName);
                mark.SetActive(true);
                return;
            }
        }
    }

    // A spot beside the place the lost share (RaidSpots.TryFindBeside). With none there (water all round it), anywhere far off as any
    // rumour; with none at all, the place itself: a rumour of the lost always stands, as the briefing promised.
    private static Vector3 Beside(Vector3 place, List<Vector3> standing, Vector3 arrival, System.Random random, NavMeshPath path)
    {
        if (RaidSpots.TryFindBeside(place, standing, random, path, out Vector3 spot)
            || RaidSpots.TryFindSpot(arrival, FarFrom, FarTo, random, path, out spot))
        {
            return spot;
        }

        return place;
    }

    private static RaidSetPieceDefinition PieceAt(Vector3 spot)
    {
        foreach (RaidSetPieceSite site in FindObjectsByType<RaidSetPieceSite>(FindObjectsInactive.Exclude))
        {
            Vector3 between = site.transform.position - spot;
            between.y = 0f;
            if (between.sqrMagnitude < 4f)
            {
                return site.Definition;
            }
        }

        return null;
    }
}
