using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// The Haven's hound with the player (Docs/TamingResearch_2026-12-05.md §5.2).
/// <list type="bullet">
/// <item><b>Where it is.</b> At home it follows the player about; a grown hound goes along on raids, beside the companion and the horse
/// (the user, 2026-12-05). In co-op it stays home for now (it isn't shared with friends' games).</item>
/// <item><b>The Hound key</b> (O; the pad's command wheel): tapped, it pins a creature near where the player points (Hold), or fetches what
/// lies on a body there (Fetch); held, it picks up the trail to the nearest place a quest or a rumour asks for (Track). Each opens with
/// its bond (HoundRules).</item>
/// <item><b>A pup.</b> A wolf den found on a raid (rumour Wolf Den, while the Haven has no hound) holds a pup: taken and brought to an exit,
/// it is the Haven's, and grows up over Raids To Grow raids at home.</item>
/// <item><b>The raid's end.</b> Up and near at an extraction (faithful: always) it comes home, fonder; otherwise it is lost to the ledger
/// (FoundBeasts) until a rumour finds it.</item>
/// </list>
/// Lives for the whole game, made by itself; the hound's record is the Haven's (SettlementState.Hound).
/// </summary>
public sealed class PlayerHound : MonoBehaviour
{
    private const float HoldToTrack = 0.5f;
    private const float EnsureEvery = 1f;

    private static PlayerHound current;
    private Hound body;
    private Hound pup;
    private float pressedAt = -1f;
    private bool tracked;
    private float nextEnsure;
    private float holdReadyAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Make()
    {
        if (current != null)
        {
            return;
        }

        var holder = new GameObject("Player Hound");
        DontDestroyOnLoad(holder);
        current = holder.AddComponent<PlayerHound>();
    }

    /// <summary>The Haven's hound beside the player now, or null.</summary>
    public static Hound Body => current != null ? current.body : null;

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    /// <summary>True where the Haven's hound may be with the player: their own Haven, or a raid of theirs (not a friend's, not in co-op).</summary>
    public static bool MayBeHere(HoundRecord hound)
    {
        bool coop = CoopSession.Current != null && CoopSession.Current.IsActive;
        if (hound == null || !hound.owned || coop || HavenVisit.IsVisiting)
        {
            return false;
        }

        return Place.InOwnHaven || (Place.InRaidScene && HoundRules.GoesAlong(hound));
    }

    private void Update()
    {
        Player player = Player.Current;
        if (player == null)
        {
            return;
        }

        if (Time.time >= nextEnsure)
        {
            nextEnsure = Time.time + EnsureEvery;
            Ensure(player);
        }

        Keys(player);
    }

    // The hound is where the player is, when it may be: made beside them as they arrive (a scene's load took the last body with it).
    private void Ensure(Player player)
    {
        HoundRecord hound = GameSession.Here.Hound;
        if (body != null || !MayBeHere(hound) || BeastSettings.Current.HoundPrefab == null)
        {
            return;
        }

        Vector3 at = player.transform.position - player.transform.forward * 2f + player.transform.right;
        if (!NavMesh.SamplePosition(at, out NavMeshHit hit, 6f, NavMesh.AllAreas))
        {
            return;
        }

        body = Instantiate(BeastSettings.Current.HoundPrefab, hit.position, player.transform.rotation);
        body.name = hound.name;
        body.Become(hound, player.transform);
        AskItsName(hound, body);
    }

    // The first time it is home with the player, they name it (once: asked, it is never asked again by itself).
    private static void AskItsName(HoundRecord hound, Hound body)
    {
        if (hound.named || !Place.InOwnHaven)
        {
            return;
        }

        hound.named = true;
        BeastSettings settings = BeastSettings.Current;
        HorseNameWindow.Offer(new NameAsk
        {
            Kicker = hound.IsGrown ? "A HOUND OF YOUR OWN" : "A PUP OF YOUR OWN",
            Current = hound.name,
            Names = settings.HoundNames,
            Portrait = body.transform,
            Owner = body,
            Apply = name =>
            {
                string clean = CharacterAppearance.CleanName(name);
                hound.name = string.IsNullOrWhiteSpace(clean) ? settings.HoundName : clean;
                if (body != null)
                {
                    body.name = hound.name;
                }

                GameMessages.Post($"You call it {hound.name}. Its tail goes.", MessageKind.Gain);
            },
        });
    }

    // ----- The Hound key -----

    /// <summary>The Hound key's orders from a wheel (a pad can't hold a key there): fetch or pin where pointed, or track.</summary>
    public static void Order(bool track)
    {
        Player player = Player.Current;
        if (current == null || player == null)
        {
            return;
        }

        if (track)
        {
            current.Track(player);
        }
        else
        {
            current.Tapped(player);
        }
    }

    private void Keys(Player player)
    {
        InputAction key = GameInput.Hound;
        if (key == null || GamePause.IsPaused || DialogueBox.IsOpen || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen))
        {
            pressedAt = -1f;
            return;
        }

        if (GameInput.WasPressed(key))
        {
            pressedAt = Time.time;
            tracked = false;
        }

        if (pressedAt < 0f)
        {
            return;
        }

        if (!tracked && key.IsPressed() && Time.time - pressedAt >= HoldToTrack)
        {
            tracked = true;
            Track(player);
        }

        if (!key.IsPressed())
        {
            if (!tracked)
            {
                Tapped(player);
            }

            pressedAt = -1f;
        }
    }

    private bool Ready(out HoundRecord hound)
    {
        hound = GameSession.Here.Hound;
        if (body == null || !hound.owned)
        {
            GameMessages.Post("You have no hound here.", MessageKind.Info);
            return false;
        }

        if (body.IsPup)
        {
            GameMessages.Post($"{body.Name} is only a pup: it tumbles after you and listens to nothing yet.", MessageKind.Info);
            return false;
        }

        if (body.IsDown)
        {
            GameMessages.Post($"{body.Name} is down. Help it up first.", MessageKind.Warning);
            return false;
        }

        return true;
    }

    private void Tapped(Player player)
    {
        if (!Ready(out HoundRecord hound))
        {
            return;
        }

        BeastSettings settings = BeastSettings.Current;
        Vector3 pointed = Pointed(player);
        if (HoundRules.Holds(hound.bond, settings) && Time.time >= holdReadyAt)
        {
            MonsterAI prey = Prey(player.transform.position, pointed, settings);
            if (prey != null && body.Hold(prey))
            {
                holdReadyAt = Time.time + settings.HoldCooldown;
                GameMessages.Post($"{body.Name} goes for it, low and fast.", MessageKind.Info);
                return;
            }
        }

        if (!HoundRules.Fetches(hound.bond, settings))
        {
            GameMessages.Post($"{body.Name} wags at you, not yet sure what you want (Fetch at a bond of {settings.FetchBond:0}).", MessageKind.Info);
            return;
        }

        ILootSource found = BodyNear(player.transform.position, pointed, settings);
        if (found == null)
        {
            GameMessages.Post($"{body.Name} looks where you point, and finds nothing there to bring.", MessageKind.Info);
            return;
        }

        body.Fetch(found);
        GameMessages.Post($"{body.Name} runs to fetch it.", MessageKind.Info);
    }

    private void Track(Player player)
    {
        if (!Ready(out HoundRecord hound))
        {
            return;
        }

        BeastSettings settings = BeastSettings.Current;
        if (!HoundRules.Tracks(hound.bond, settings))
        {
            GameMessages.Post($"{body.Name} sniffs about, and loses interest (Track at a bond of {settings.TrackBond:0}).", MessageKind.Info);
            return;
        }

        if (!TrailFrom(player.transform.position, out Vector3 to, out string what))
        {
            GameMessages.Post($"{body.Name} casts about, and finds no trail worth following.", MessageKind.Info);
            return;
        }

        body.Track(to, what);
        PlaytestLogger.Note(PlaytestLog.HoundOrder, "track", 0, $"{hound.bond:0}");
        GameMessages.Post($"{body.Name} has the scent: it leads toward {what}.", MessageKind.Info);
    }

    // The spot under the cursor (or the crosshair), or a little ahead of the player.
    private static Vector3 Pointed(Player player)
    {
        Camera view = Camera.main;
        if (view != null && CameraPointer.TryGetRay(view, out Ray ray) && Physics.Raycast(ray, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return player.transform.position + player.transform.forward * 6f;
    }

    private static MonsterAI Prey(Vector3 from, Vector3 pointed, BeastSettings settings)
    {
        MonsterAI best = null;
        float bestDistance = 3f * 3f;
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || creature.CurrentState == MonsterAI.State.Dead || creature.IsElite
                || (creature.transform.position - from).sqrMagnitude > settings.HoldReach * settings.HoldReach
                || !creature.TryGetComponent(out Combatant side) || side.Faction != Faction.Enemy)
            {
                continue;
            }

            Vector3 offset = creature.transform.position - pointed;
            offset.y = 0f;
            if (offset.sqrMagnitude < bestDistance)
            {
                bestDistance = offset.sqrMagnitude;
                best = creature;
            }
        }

        return best;
    }

    // A body with something on it near the pointed spot, within Fetch Reach of the player.
    private static ILootSource BodyNear(Vector3 from, Vector3 pointed, BeastSettings settings)
    {
        ILootSource best = null;
        float bestDistance = settings.FetchAim * settings.FetchAim;
        foreach (LootableRemains remains in LootableRemains.All)
        {
            ILootSource source = remains;
            if (remains == null || source.IsGone || (source.Items.CountItems() == 0 && source.Resources.Count == 0)
                || (source.Position - from).sqrMagnitude > settings.FetchReach * settings.FetchReach)
            {
                continue;
            }

            Vector3 offset = source.Position - pointed;
            offset.y = 0f;
            if (offset.sqrMagnitude < bestDistance)
            {
                bestDistance = offset.sqrMagnitude;
                best = source;
            }
        }

        return best;
    }

    // The nearest place a quest under way asks for (its waypoint), else the nearest raid site not yet answered; never one the player
    // already stands at.
    private static bool TrailFrom(Vector3 from, out Vector3 to, out string what)
    {
        to = default;
        what = null;
        float best = float.MaxValue;
        float tooNear = (Hound.TrackArrived * 2f) * (Hound.TrackArrived * 2f);
        QuestLog log = QuestManager.Current != null ? QuestManager.Current.Log : null;
        foreach (QuestWaypoint waypoint in QuestWaypoint.Active)
        {
            if (waypoint == null || !waypoint.CanGoThere || (log != null && !waypoint.IsWanted(log)))
            {
                continue;
            }

            float distance = (waypoint.transform.position - from).sqrMagnitude;
            if (distance > tooNear && distance < best)
            {
                best = distance;
                to = waypoint.transform.position;
                what = waypoint.Label;
            }
        }

        if (what != null)
        {
            return true;
        }

        foreach (RaidEventSite site in FindObjectsByType<RaidEventSite>(FindObjectsSortMode.None))
        {
            float distance = (site.transform.position - from).sqrMagnitude;
            if (site.isActiveAndEnabled && !site.IsResolved && distance > tooNear && distance < best)
            {
                best = distance;
                to = site.transform.position;
                what = site.DisplayName;
            }
        }

        return what != null;
    }

    // ----- A pup from a wolf den -----

    /// <summary>A pup waits here, at a wolf den (StandPupOutcome).</summary>
    public static void StandPup(Vector3 position)
    {
        BeastSettings settings = BeastSettings.Current;
        // A friend's game on the host's raid stands no pup: the Haven's hound is the host's (and it isn't shared yet).
        if (current == null || current.pup != null || settings.HoundPrefab == null || Place.FollowingAHost
            || !NavMesh.SamplePosition(position, out NavMeshHit hit, 6f, NavMesh.AllAreas))
        {
            return;
        }

        current.pup = Instantiate(settings.HoundPrefab, hit.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        current.pup.name = "Wolf Pup";
        current.pup.Become(HoundRules.NewPup(settings), null);
    }

    /// <summary>The den's pup follows the player now (LeadPupOutcome).</summary>
    public static void LeadPup()
    {
        if (current != null && current.pup != null && Player.Current != null && !Place.FollowingAHost)
        {
            current.pup.Follow(Player.Current.transform);
        }
    }

    // ----- The raid's end -----

    /// <summary>
    /// The raid is over (RaidDirector): the hound along comes home or is lost; a pup taken from a den and brought out is the Haven's; a pup at
    /// home grows. Said in the report.
    /// </summary>
    public static void LeaveRaid(RaidReport report, bool extracted)
    {
        if (current == null || Place.FollowingAHost)
        {
            return;
        }

        BeastSettings settings = BeastSettings.Current;
        Player player = Player.Current;
        float reach = TransportSettings.Current.ExtractionRange;
        HoundRecord hound = GameSession.Here.Hound;
        Hound along = current.body;
        current.body = null;
        if (along != null && hound.owned)
        {
            bool near = player != null && along.IsNear(player.transform.position, reach);
            if (HoundRules.ComesHome(extracted, !along.IsDown, near, hound.bond, settings))
            {
                HoundRules.AfterRaid(hound, true, settings);
                Say(report, HoundRules.Brought(extracted, !along.IsDown, near) ? $"{hound.name} came home with you." : $"{hound.name} found its own way home.");
            }
            else
            {
                PlaytestLogger.Note(PlaytestLog.BeastLost, "hound", 0, hound.name);
                FoundBeasts.LoseHound(hound);
                Say(report, $"{hound.name} stayed behind in the forest. Word of it may come on a later raid.");
            }
        }
        else if (hound.owned)
        {
            bool wasPup = !hound.IsGrown;
            HoundRules.AfterRaid(hound, false, settings);
            if (wasPup && hound.IsGrown)
            {
                PlaytestLogger.Note(PlaytestLog.HoundGrows, "grown", 0, hound.name);
                Say(report, $"{hound.name} is grown: it will go with you on raids now.");
            }
        }

        Hound denPup = current.pup;
        current.pup = null;
        if (denPup != null && !hound.owned && !GameSession.Here.HasHound)
        {
            bool near = player != null && denPup.IsNear(player.transform.position, reach);
            if (extracted && near && !denPup.IsDown && denPup.Current != Hound.Mode.Waiting)
            {
                GameSession.Home.SetHound(HoundRules.NewPup(settings));
                JournalNotices.TriedTechnique("hound");
                PlaytestLogger.Note(PlaytestLog.HoundGrows, "pup", 0, settings.HoundName);
                PlayerHorsemanship.PractiseWith(settings.ExperiencePerTamed);
                Say(report, $"The wolf pup came home with you. It needs a name, and it has one: {settings.HoundName}.");
            }
        }
    }

    private static void Say(RaidReport report, string line) => report?.AddTransportLine(line);
}
