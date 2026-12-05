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

    private const string HoundPrefabId = "hound";

    // The lost animal standing in this raid (a horse or a hound), with its ledger entry.
    private static Horse foundHorse;
    private static Hound foundHound;
    private static LostBeast foundEntry;
    private static readonly List<string> lines = new List<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        foundHorse = null;
        foundHound = null;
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

    /// <summary>The Haven's hound is lost on a raid: on the ledger with its record as its state, and the Haven has none at home.</summary>
    public static void LoseHound(HoundRecord hound)
    {
        if (hound == null || !hound.owned || Place.FollowingAHost)
        {
            return;
        }

        GameSession.Home.AddLostBeast(new LostBeast
        {
            kind = BeastKind.Hound,
            prefabId = HoundPrefabId,
            state = JsonUtility.ToJson(hound),
            name = hound.name,
            lostAt = GameSession.Here.SuccessfulExtractions,
        });
        GameSession.Home.SetHound(null);
    }

    /// <summary>The lost hound standing in this raid follows the player now (CallLostBeastOutcome; E on it does the same).</summary>
    public static void CallFound()
    {
        if (foundHound != null && Player.Current != null)
        {
            foundHound.Follow(Player.Current.transform);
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

    /// <summary>The animal of <paramref name="kind"/> lost longest stands here, as a rumour said (StandLostBeastOutcome).</summary>
    public static void StandAt(Vector3 position, BeastKind kind = BeastKind.Horse)
    {
        LostBeast lost = GameSession.Here.LostBeastOf(kind);
        if (lost == null || foundHorse != null || foundHound != null || Place.FollowingAHost)
        {
            return;
        }

        if (lost.kind == BeastKind.Hound)
        {
            StandHound(lost, position);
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

    // A lost hound waits here, for the player to call it (Hound: E), then follows them.
    private static void StandHound(LostBeast lost, Vector3 position)
    {
        Hound prefab = BeastSettings.Current.HoundPrefab;
        if (prefab == null || !NavMesh.SamplePosition(position + Vector3.right * 2f, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            return;
        }

        var record = JsonUtility.FromJson<HoundRecord>(lost.state) ?? new HoundRecord { name = lost.name };
        record.owned = true;
        foundHound = Object.Instantiate(prefab, hit.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        foundHound.name = lost.name;
        foundHound.Become(record, null);
        foundEntry = lost;
    }

    /// <summary>
    /// The raid is over: a found horse brought out (ridden, or near the player at an extraction) is on its way home, with a share of its bond;
    /// otherwise it stays lost. What else happened to the player's animals this raid joins the report.
    /// </summary>
    public static void LeaveRaid(RaidReport report, bool extracted)
    {
        Horse horse = foundHorse;
        Hound hound = foundHound;
        LostBeast entry = foundEntry;
        foundHorse = null;
        foundHound = null;
        foundEntry = null;
        if (hound != null && entry != null)
        {
            Player near = Player.Current;
            bool brought = extracted && near != null && !hound.IsDown && hound.Current != Hound.Mode.Waiting
                && hound.IsNear(near.transform.position, TransportSettings.Current.ExtractionRange);
            if (brought)
            {
                HoundRecord record = hound.Record;
                record.bond *= HorseSettings.Current.FoundBond;
                entry.state = JsonUtility.ToJson(record);
                entry.comingHome = true;
                lines.Add($"{entry.name} came home with you, close at your heel.");
            }
            else
            {
                lines.Add($"You found {entry.name}, and left it out there.");
            }
        }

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

            if (beast.kind == BeastKind.Hound)
            {
                var hound = JsonUtility.FromJson<HoundRecord>(beast.state) ?? new HoundRecord { name = beast.name };
                hound.owned = true;
                GameSession.Home.RemoveLostBeast(beast);
                if (!GameSession.Here.Hound.owned)
                {
                    GameSession.Home.SetHound(hound);
                    GameMessages.Post($"{beast.name} is home, and won't leave your side.", MessageKind.Gain);
                }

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
