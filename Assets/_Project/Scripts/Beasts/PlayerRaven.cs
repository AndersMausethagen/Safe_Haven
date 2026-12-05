using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The player's raven at work (Docs/TamingResearch_2026-12-05.md §5.1).
/// <list type="bullet">
/// <item><b>Courting.</b> After Kills Before Visit kills by the player in an outing, the one-eyed raven comes down to the last body
/// (RavenFlight.Visit, RavenVisitor) until it is theirs.</item>
/// <item><b>Sending (Raven key; the pad's command wheel).</b> It flies to circle where the player points (within Raven Reach): the map is
/// uncovered there, the creatures it sees show on the minimap, and with a Keen Eye the caches glint. With Dive, pointed at a creature near
/// the player it stuns it for a backstab instead. Back, it rests for Cooldown.</item>
/// <item><b>Watch.</b> While it isn't flying, it calls when a creature hunting the player comes from behind them.</item>
/// </list>
/// Lives for the whole game, made by itself; what it knows is on the player's CharacterProgress (RavenRecord).
/// </summary>
public sealed class PlayerRaven : MonoBehaviour
{
    private const float WatchEvery = 0.5f;
    private const float WatchForget = 60f;
    private const float SweepEvery = 1f;

    private static PlayerRaven current;
    private RavenFlight flying;
    // The flight under way saw something, dived, or flew on a raid: only such a flight grows its bond (the design review of 2026-12-05:
    // flights over an empty Haven every rest were a bond farm).
    private bool flightCounts;
    private RavenFlight visitor;
    private float readyAt;
    private string sentAs = "point";
    private bool countedBand;
    private int bandSize;
    private float bandSteadySince;
    private const float BandSettles = 3f;
    private string countingOuting = "";
    private int kills;
    private string visitedOuting = "";
    private float nextWatch;
    private float nextSweep;
    private readonly Dictionary<MonsterAI, float> warned = new Dictionary<MonsterAI, float>();
    private readonly List<MonsterAI> forget = new List<MonsterAI>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Make()
    {
        if (current != null)
        {
            return;
        }

        var holder = new GameObject("Player Raven");
        DontDestroyOnLoad(holder);
        current = holder.AddComponent<PlayerRaven>();
    }

    /// <summary>The player's raven while it is out flying (the minimap marks it), or null.</summary>
    public static RavenFlight Flight => current != null ? current.flying : null;

    /// <summary>True while the player's raven is out flying (BeastHud).</summary>
    public static bool IsOut => current != null && current.flying != null;

    /// <summary>Seconds it still rests after a flight; 0 when ready (BeastHud).</summary>
    public static float RestingSeconds => current != null ? Mathf.Max(0f, current.readyAt - Time.time) : 0f;

    /// <summary>It can fly at once (the cheat menu).</summary>
    public static void RestNow()
    {
        if (current != null)
        {
            current.readyAt = 0f;
        }
    }

    /// <summary>The raid is over (RaidDirector): a flight still out counts as flown when the player got out with it; on a fall it doesn't.</summary>
    public static void LeaveRaid(bool extracted)
    {
        if (current != null && current.flying != null && extracted)
        {
            current.flying.Recall();
        }
    }

    /// <summary>Another game begins (GameSession.Reset): this one's courting count and flight are let go.</summary>
    public static void ForgetGame()
    {
        if (current == null)
        {
            return;
        }

        current.flying = null;
        current.flightCounts = false;
        current.readyAt = 0f;
        current.kills = 0;
        current.countingOuting = "";
        current.visitedOuting = "";
        current.countedBand = false;
        current.bandSize = 0;
        current.warned.Clear();
    }

    /// <summary>The outing a share counts for now (RavenRules.OutingKey).</summary>
    public static string Outing() => RavenRules.OutingKey(Place.OnRaid, GameSession.Progress.Journal.RaidsEver, PlantedTrees.Today);

    private static RavenRecord Record => GameSession.Progress.Beasts.raven;

    private void OnEnable() => Damageable.AnyDied += OnAnyDied;

    private void OnDisable() => Damageable.AnyDied -= OnAnyDied;

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    private void Update()
    {
        Player player = Player.Current;
        if (player == null)
        {
            return;
        }

        if (GameInput.Raven != null && GameInput.WasPressed(GameInput.Raven) && !GamePause.IsPaused && !DialogueBox.IsOpen
            && (UIStateManager.Current == null || !UIStateManager.Current.IsAnyWindowOpen))
        {
            (string icon, string problem) = Send(player);
            if (problem != null)
            {
                BeastSay.Post(icon, problem);
            }
        }

        Sweep();
        Watch(player);
        CountTheBand();
    }


    // At home, as a breach begins, the raven goes up and counts what comes: how many, and of what (Docs/TamingResearch_2026-12-05.md
    // §5.1 "at home"); they show on the minimap meanwhile.
    private void CountTheBand()
    {
        WardBreachDirector breach = WardBreachDirector.Current;
        bool active = breach != null && breach.IsActive && Place.InOwnHaven && Record.tamed;
        int coming = active ? Living(breach) : 0;
        if (coming == 0)
        {
            // Between waves (or none): the next band that comes is counted anew.
            countedBand = false;
            bandSize = 0;
            return;
        }

        // The band comes one by one: counted once no more have come for a moment.
        if (coming != bandSize)
        {
            bandSize = coming;
            bandSteadySince = Time.time;
            return;
        }

        if (countedBand || Time.time - bandSteadySince < BandSettles)
        {
            return;
        }

        countedBand = true;
        var kinds = new Dictionary<string, int>();
        foreach (Damageable attacker in breach.Attackers)
        {
            if (attacker == null || !attacker.TryGetComponent(out MonsterAI creature))
            {
                continue;
            }

            MinimapSightings.Show(creature, BeastSettings.Current.MarkSeconds);
            string kind = creature.Definition != null ? creature.Definition.DisplayName : "creature";
            kinds[kind] = kinds.TryGetValue(kind, out int n) ? n + 1 : 1;
        }

        var said = new List<string>();
        foreach (KeyValuePair<string, int> kind in kinds)
        {
            said.Add(kind.Value == 1 ? $"a {kind.Key.ToLowerInvariant()}" : $"{kind.Value} {kind.Key.ToLowerInvariant()}s");
        }

        // The way the wave comes, as the breach itself names it (from the portal).
        string way = string.IsNullOrEmpty(breach.Front) ? "" : " from the " + breach.Front;
        BeastSay.Post("Eye", $"{Record.name}: {string.Join(", ", said)}{way}.", MessageKind.Warning);
    }

    private static int Living(WardBreachDirector breach)
    {
        int living = 0;
        foreach (Damageable attacker in breach.Attackers)
        {
            if (attacker != null && attacker.IsAlive)
            {
                living++;
            }
        }

        return living;
    }

    // ----- Courting -----

    private void OnAnyDied(Damageable victim, DamageInfo blow)
    {
        Player player = Player.Current;
        RavenRecord raven = Record;
        if (player == null || victim == null || raven.tamed || Place.InFriendsHaven || !victim.TryGetComponent(out MonsterAI _)
            || victim.KillerOf(blow) != player.Combatant)
        {
            return;
        }

        string outing = Outing();
        if (outing != countingOuting)
        {
            countingOuting = outing;
            kills = 0;
        }

        kills++;
        BeastSettings settings = BeastSettings.Current;
        if (kills < settings.KillsBeforeVisit || visitor != null || visitedOuting == outing || !RavenRules.TakesAShare(raven, outing))
        {
            return;
        }

        visitor = RavenFlight.Visit(victim.transform.position);
        if (visitor == null)
        {
            return;
        }

        visitedOuting = outing;
        visitor.GetComponent<RavenVisitor>().Waiting = true;
        // Its page opens with the first visit (a tutorial card: how it is courted, what it does).
        JournalNotices.TriedTechnique("raven");
        BeastSay.Post("Eye", "A one-eyed raven waits on the body.");
    }

    // ----- Sending -----

    /// <summary>Sends the player's raven to circle <paramref name="spot"/>, picked on the world map (within Map Reach of them). Null when it
    /// went; otherwise why not, in a few words, for the map to show.</summary>
    public static (string icon, string problem) SendTo(Vector3 spot)
    {
        Player player = Player.Current;
        return current != null && player != null ? current.Send(player, spot) : ("Cross", "No raven here.");
    }

    // Sends it; the problem (with its kit icon) when it can't go, null when it went.
    private (string icon, string problem) Send(Player player, Vector3? picked = null)
    {
        RavenRecord raven = Record;
        BeastSettings settings = BeastSettings.Current;
        if (!raven.tamed)
        {
            return ("Lock", "No raven yet: one comes to your kills.");
        }

        if (flying != null)
        {
            return ("Eye", $"{raven.name} is still out.");
        }

        if (Time.time < readyAt)
        {
            return ("Hourglass", $"{raven.name} rests {Mathf.CeilToInt(readyAt - Time.time)}s.");
        }

        Vector3 from = player.transform.position;
        Vector3 pointed = picked ?? Pointed(player, settings.RavenReach);
        MonsterAI prey = !picked.HasValue && RavenRules.Dives(raven.bond, settings) ? Prey(from, pointed, settings) : null;
        Vector3 spot = picked.HasValue
            ? RavenRules.Target(from, pointed, settings.MapReach)
            : RavenRules.Target(from, RavenRules.FlyOn(from, pointed, settings.NearPoint, settings.RavenReach), settings.RavenReach);
        flightCounts = false;
        flying = prey != null
            ? RavenFlight.Dive(player.transform, prey, Struck, CameBack)
            : RavenFlight.Send(player.transform, spot, Arrived, CameBack);
        sentAs = prey != null ? "dive" : picked.HasValue ? "map" : "point";
        if (prey != null && flying != null)
        {
            PlaytestLogger.Note(PlaytestLog.RavenFlight, sentAs, 1, $"{raven.bond:0}");
        }
        return flying == null ? ("Cross", $"{raven.name} can't fly there.") : (null, null);
    }

    // The spot under the cursor (the crosshair, or the pad's spot), or straight ahead at the raven's reach when nothing is pointed at.
    private static Vector3 Pointed(Player player, float reach)
    {
        Camera view = Camera.main;
        if (view != null && CameraPointer.TryGetRay(view, out Ray ray)
            && Physics.Raycast(ray, out RaycastHit hit, 600f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        Vector3 ahead = view != null ? view.transform.forward : player.transform.forward;
        ahead.y = 0f;
        return player.transform.position + (ahead.sqrMagnitude > 0.001f ? ahead.normalized : player.transform.forward) * reach;
    }

    // A creature near the player and near the pointed spot: a dive's mark. Never an elite (only a stagger of its own opens those).
    private static MonsterAI Prey(Vector3 from, Vector3 pointed, BeastSettings settings)
    {
        MonsterAI best = null;
        float bestDistance = settings.DiveAim * settings.DiveAim;
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || creature.CurrentState == MonsterAI.State.Dead || creature.IsElite
                || (creature.transform.position - from).sqrMagnitude > settings.DiveReach * settings.DiveReach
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

    private void Arrived(RavenFlight raven)
    {
        BeastSettings settings = BeastSettings.Current;
        ExplorationMap map = ExplorationMap.Current;
        if (map != null)
        {
            map.RevealAround(raven.Centre, Radius(settings));
        }

        int seen = Spot(raven.Centre, settings);
        PlaytestLogger.Note(PlaytestLog.RavenFlight, sentAs, seen, $"{Record.bond:0}");
        int found = RavenRules.HasKeenEye(Record.bond, settings) ? Glint(raven.Centre, settings) : 0;
        flightCounts |= seen > 0 || found > 0 || Place.OnRaid;
        Player player = Player.Current;
        string way = player != null ? RumourWay.CompassPoint(raven.Centre - player.transform.position) : "far";
        string creatures = seen == 0 ? "nothing moving" : seen == 1 ? "1 creature" : $"{seen} creatures";
        string caches = found == 0 ? "" : found == 1 ? ", 1 glint" : $", {found} glints";
        BeastSay.Post("Eye", $"{Record.name}, {way}: {creatures}{caches}.");
    }

    // While it circles, what moves under it shows too (once a second).
    private void Sweep()
    {
        if (flying == null || flying.Current != RavenFlight.Phase.Circling || Time.time < nextSweep)
        {
            return;
        }

        nextSweep = Time.time + SweepEvery;
        Spot(flying.Centre, BeastSettings.Current);
    }

    // The circle it sees: wider while the player wears the Raven-eye Ring.
    private static float Radius(BeastSettings settings) => RavenRules.RevealRadius(settings, RavenRules.Wears(Player.Current, settings.RavenEyeRing));

    private static int Spot(Vector3 centre, BeastSettings settings)
    {
        int seen = 0;
        float reach = Radius(settings) * Radius(settings);
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || creature.CurrentState == MonsterAI.State.Dead || !creature.TryGetComponent(out Combatant side) || side.Faction != Faction.Enemy)
            {
                continue;
            }

            Vector3 offset = creature.transform.position - centre;
            offset.y = 0f;
            if (offset.sqrMagnitude <= reach)
            {
                MinimapSightings.Show(creature, settings.MarkSeconds);
                seen++;
            }
        }

        return seen;
    }

    // Keen Eye: the caches with something in them under its circle (one search a flight).
    private static int Glint(Vector3 centre, BeastSettings settings)
    {
        int found = 0;
        float reach = Radius(settings) * Radius(settings);
        foreach (LootCache cache in FindObjectsByType<LootCache>(FindObjectsSortMode.None))
        {
            Vector3 offset = cache.transform.position - centre;
            offset.y = 0f;
            if (offset.sqrMagnitude <= reach && !cache.IsEmpty)
            {
                MinimapSightings.ShowCache(cache);
                found++;
            }
        }

        return found;
    }

    private void Struck(RavenFlight raven)
    {
        MonsterAI prey = raven.DiveTarget;
        if (prey == null)
        {
            return;
        }

        prey.Stagger(BeastSettings.Current.DiveStagger);
        flightCounts = true;
        BeastSay.Post("Sword", $"{Record.name} blinds it: strike from behind!", MessageKind.Gain);
    }

    private void CameBack(RavenFlight raven)
    {
        if (flying == raven)
        {
            flying = null;
        }

        BeastSettings settings = BeastSettings.Current;
        if (flightCounts)
        {
            RavenRules.Flown(Record, settings);
            PlayerHorsemanship.PractiseWith(settings.ExperiencePerFlight);
        }

        flightCounts = false;
        readyAt = Time.time + RavenRules.Cooldown(settings, RavenRules.Wears(Player.Current, settings.RavenEyeRing));
    }

    // ----- Watch -----

    private void Watch(Player player)
    {
        RavenRecord raven = Record;
        BeastSettings settings = BeastSettings.Current;
        if (Time.time < nextWatch || !raven.tamed || flying != null || !RavenRules.Watches(raven.bond, settings))
        {
            return;
        }

        nextWatch = Time.time + WatchEvery;
        forget.Clear();
        foreach (KeyValuePair<MonsterAI, float> once in warned)
        {
            if (once.Key == null || Time.time - once.Value > WatchForget)
            {
                forget.Add(once.Key);
            }
        }

        foreach (MonsterAI gone in forget)
        {
            warned.Remove(gone);
        }

        Camera view = Camera.main;
        Damageable body = player.GetComponent<Damageable>();
        if (view == null || body == null)
        {
            return;
        }

        foreach (MonsterAI creature in MonsterAI.Active)
        {
            if (creature == null || creature.CurrentState != MonsterAI.State.Chasing || !ReferenceEquals(creature.Target, body) || warned.ContainsKey(creature))
            {
                continue;
            }

            Vector3 offset = creature.transform.position - player.transform.position;
            if (offset.sqrMagnitude > settings.WatchReach * settings.WatchReach || !RavenRules.IsBehind(offset, view.transform.forward, settings.WatchAngle))
            {
                continue;
            }

            warned[creature] = Time.time;
            MinimapSightings.Show(creature, 8f);
            if (settings.Caw != null)
            {
                AudioManager.Play(settings.Caw, player.transform.position + Vector3.up * 3f);
            }

            BeastSay.Post("Eye", $"{raven.name}: behind you, {RumourWay.CompassPoint(offset)}!", MessageKind.Warning);
            return;
        }
    }
}
