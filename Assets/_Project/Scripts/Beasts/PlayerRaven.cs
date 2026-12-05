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
    private RavenFlight visitor;
    private float readyAt;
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
            Send(player);
        }

        Sweep();
        Watch(player);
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
        GameMessages.Post(raven.gifts == 0
            ? "A one-eyed raven drops onto the body and watches you, head on one side. It is waiting for something."
            : "The one-eyed raven is back, on the body, watching you.", MessageKind.Info);
    }

    // ----- Sending -----

    private void Send(Player player)
    {
        RavenRecord raven = Record;
        BeastSettings settings = BeastSettings.Current;
        if (!raven.tamed)
        {
            GameMessages.Post("No raven answers. A one-eyed raven sometimes comes to the bodies you leave; it might take a share.", MessageKind.Info);
            return;
        }

        if (flying != null)
        {
            GameMessages.Post($"{raven.name} is still out.", MessageKind.Info);
            return;
        }

        if (Time.time < readyAt)
        {
            GameMessages.Post($"{raven.name} is resting ({Mathf.CeilToInt(readyAt - Time.time)} s).", MessageKind.Info);
            return;
        }

        Vector3 from = player.transform.position;
        Vector3 pointed = Pointed(player, settings.RavenReach);
        MonsterAI prey = RavenRules.Dives(raven.bond, settings) ? Prey(from, pointed, settings) : null;
        flying = prey != null
            ? RavenFlight.Dive(player.transform, prey, Struck, CameBack)
            : RavenFlight.Send(player.transform, RavenRules.Target(from, pointed, settings.RavenReach), Arrived, CameBack);
        if (flying == null)
        {
            GameMessages.Post($"{raven.name} won't fly here.", MessageKind.Info);
        }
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
            map.RevealAround(raven.Centre, settings.RevealRadius);
        }

        int seen = Spot(raven.Centre, settings);
        int found = RavenRules.HasKeenEye(Record.bond, settings) ? Glint(raven.Centre, settings) : 0;
        Player player = Player.Current;
        string way = player != null ? RumourWay.CompassPoint(raven.Centre - player.transform.position) : "far";
        string creatures = seen == 0 ? "nothing moving" : seen == 1 ? "one creature" : $"{seen} creatures";
        string caches = found == 0 ? "" : found == 1 ? ", and something glints" : $", and {found} things glint";
        GameMessages.Post($"{Record.name} circles to the {way}: {creatures}{caches}.", MessageKind.Info);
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

    private static int Spot(Vector3 centre, BeastSettings settings)
    {
        int seen = 0;
        float reach = settings.RevealRadius * settings.RevealRadius;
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
        float reach = settings.RevealRadius * settings.RevealRadius;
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
        GameMessages.Post($"{Record.name} strikes at its eyes: it reels. Now, from behind!", MessageKind.Gain);
    }

    private void CameBack(RavenFlight raven)
    {
        if (flying == raven)
        {
            flying = null;
        }

        RavenRules.Flown(Record, BeastSettings.Current);
        PlayerHorsemanship.PractiseWith(BeastSettings.Current.ExperiencePerFlight);
        readyAt = Time.time + BeastSettings.Current.Cooldown;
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

            GameMessages.Post($"{raven.name} cries out: something comes at you from the {RumourWay.CompassPoint(offset)}!", MessageKind.Warning);
            return;
        }
    }
}
