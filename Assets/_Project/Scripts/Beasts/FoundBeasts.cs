using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Animals of the player's lost on raids, and found again (the user, 2026-12-05: "lets try having the ability be able to get animals
/// back"; Docs/TamingResearch_2026-12-05.md §3.5). One left behind or run off wounded goes on the Haven's ledger (SettlementState.LostBeasts).
/// A rumour on a later raid stands the one lost longest at its site (StandLostBeastOutcome); brought to an exit (ridden, or near the
/// player as a cart must be) it is marked Coming Home, keeping HorseSettings › Found Bond of its bond, and the next time the Haven loads it
/// is at the portal. A faithful horse goes straight onto the ledger as Coming Home. Plain C#; the raid's end and the Haven call it.
/// </summary>
public static class FoundBeasts
{
    private const float NearPortal = 6f;

    // The lost animal standing in this raid, with its ledger entry.
    private static Horse foundHorse;
    private static LostBeast foundEntry;
    private static readonly List<string> lines = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        foundHorse = null;
        foundEntry = null;
        lines.Clear();
    }

    /// <summary>The lost horse standing in this raid, while it does; null otherwise.</summary>
    public static Horse Standing => foundHorse;

    /// <summary>A horse of the player's is lost on a raid (or, faithful, finds its own way home). What it carried stays out there.</summary>
    public static void Lose(Horse horse, bool comingHome)
    {
        if (horse == null || !horse.TryGetComponent(out SaveableEntity entity) || string.IsNullOrEmpty(entity.PrefabId) || Place.FollowingAHost)
        {
            return;
        }

        horse.Cargo?.Clear();
        GameSession.Home.AddLostBeast(new LostBeast
        {
            kind = BeastKind.Horse,
            prefabId = entity.PrefabId,
            state = horse.CaptureState(),
            name = horse.HorseName,
            health = Mathf.Max(0.05f, horse.Health.HealthFraction),
            lostAt = GameSession.Here.SuccessfulExtractions,
            comingHome = comingHome,
        });
        if (comingHome)
        {
            lines.Add($"{horse.HorseName} broke away wounded, and found its own way home.");
        }
    }

    /// <summary>The found horse ran off again before it was brought out: it is still lost, as it was.</summary>
    public static void RanOff(Horse horse)
    {
        if (horse != null && horse == foundHorse)
        {
            foundHorse = null;
            foundEntry = null;
        }
    }

    /// <summary>The animal lost longest stands here, as a rumour said (StandLostBeastOutcome).</summary>
    public static void StandAt(Vector3 position)
    {
        LostBeast lost = GameSession.Here.LostBeastToFind;
        if (lost == null || foundHorse != null || Place.FollowingAHost || lost.kind != BeastKind.Horse)
        {
            return;
        }

        SaveableEntity prefab = ContentDatabase.Current != null ? ContentDatabase.Current.FindPrefab(lost.prefabId) : null;
        if (prefab == null || !NavMesh.SamplePosition(position + Vector3.right * 3f, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            Debug.LogWarning($"Nowhere for {lost.name} to stand; it wasn't found this raid.");
            return;
        }

        SaveableEntity spawned = SaveableEntity.Spawn(prefab, hit.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        Horse horse = spawned.GetComponent<Horse>();
        horse.RestoreState(lost.state);
        if (horse.IsStabled)
        {
            horse.SetStabled("");
        }

        horse.Health.SetHealthFraction(Mathf.Max(lost.health, HorseSettings.Current.FoundHealth));
        horse.HoldOnRaid();
        horse.Command(Horse.Orders.Stay);
        foundHorse = horse;
        foundEntry = lost;
    }

    /// <summary>
    /// The raid is over: a found horse brought out (ridden, or near the player at an extraction) is on its way home, with a share of its bond;
    /// otherwise it stays lost. What else happened to the player's animals this raid joins the report.
    /// </summary>
    public static void LeaveRaid(RaidReport report, bool extracted)
    {
        Horse horse = foundHorse;
        LostBeast entry = foundEntry;
        foundHorse = null;
        foundEntry = null;
        if (horse != null && entry != null && horse.IsAlive && !horse.RanOff)
        {
            Player player = Player.Current;
            bool ridden = horse.Rider != null;
            bool near = player != null && Vector3.Distance(player.transform.position, horse.transform.position) <= TransportSettings.Current.ExtractionRange;
            if (extracted && (ridden || near))
            {
                if (ridden)
                {
                    horse.Rider.Dismount(thrown: true);
                }

                horse.FoundAgain(HorseSettings.Current.FoundBond);
                entry.state = horse.CaptureState();
                entry.health = horse.Health.HealthFraction;
                entry.comingHome = true;
                lines.Add($"{entry.name} came home with you. It knows you, a little less than it did.");
            }
            else
            {
                lines.Add($"You found {entry.name}, and left it out there.");
            }
        }

        if (report != null)
        {
            foreach (string line in lines)
            {
                report.TransportLine = string.IsNullOrEmpty(report.TransportLine) ? line : report.TransportLine + " " + line;
            }
        }

        lines.Clear();
    }

    /// <summary>At home: every animal on its way home is at the portal now, off the ledger. Called by the Haven (HorseHerd) a few times a
    /// minute; does nothing when none is coming, away from home, or before the portal stands.</summary>
    public static void ArriveHome()
    {
        IHavenView here = GameSession.Here;
        HomePortal portal = HomePortal.Current;
        if (!Place.InOwnHaven || portal == null || here == null || Player.Current == null)
        {
            return;
        }

        foreach (LostBeast beast in new List<LostBeast>(here.LostBeasts))
        {
            if (!beast.comingHome)
            {
                continue;
            }

            SaveableEntity prefab = ContentDatabase.Current != null ? ContentDatabase.Current.FindPrefab(beast.prefabId) : null;
            if (prefab == null)
            {
                Debug.LogWarning($"{beast.name} can't come home: no prefab {beast.prefabId}.");
                GameSession.Home.RemoveLostBeast(beast);
                continue;
            }

            Vector3 at = portal.transform.position + portal.transform.forward * NearPortal;
            if (NavMesh.SamplePosition(at, out NavMeshHit hit, 10f, NavMesh.AllAreas))
            {
                at = hit.position;
            }

            SaveableEntity spawned = SaveableEntity.Spawn(prefab, at, portal.transform.rotation);
            if (spawned.TryGetComponent(out Horse horse))
            {
                horse.RestoreState(beast.state);
                horse.Health.SetHealthFraction(beast.health);
                horse.Command(Horse.Orders.Graze);
            }

            GameSession.Home.RemoveLostBeast(beast);
            GameMessages.Post($"{beast.name} is home, waiting by the portal.", MessageKind.Gain);
        }
    }
}
