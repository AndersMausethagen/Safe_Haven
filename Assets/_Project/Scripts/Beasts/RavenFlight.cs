using System;
using UnityEngine;

/// <summary>
/// One raven in the air or on the ground (Docs/TamingResearch_2026-12-05.md §5.1), drawn as the flocks are (Birds: one particle and its
/// shadow from the bird sheet, seen from the high camera) but bigger and black. It comes down to a body to be courted (Visit), flies out
/// to circle a spot for the player (Send) or dives at a creature (Dive), then comes back and is gone. Its own GameObject moves with it, so
/// an Interactable on it (RavenVisitor) is where the bird is. Made from BeastSettings › Raven Prefab; nothing about it is saved.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ParticleSystem))]
public sealed class RavenFlight : MonoBehaviour
{
    private const float PerchHeight = 0.15f;
    private const float ArriveFrom = 30f;
    private const float ArriveHeight = 14f;
    private const float LeaveDistance = 45f;
    private const float FlapFramesPerSecond = 9f;
    private const float ShadowShare = 0.8f;
    private static readonly int[] Flap = { 2, 3, 4, 5, 4, 3 };
    private static readonly Color32 ShadowColour = new Color32(0, 0, 0, 56);

    public enum Phase { Arriving, Perched, Leaving, Outward, Circling, Homeward, Diving }

    [Tooltip("A model shown while it stands on the ground (a body it waits by); in the air it is the drawn bird. Optional.")]
    [SerializeField] private Transform perchedModel;
    [Tooltip("Seconds between pecks while it waits, fewest and most.")]
    [SerializeField] private Vector2 peckEvery = new Vector2(1.5f, 4f);

    private ParticleSystem system;
    private float nextPeck;
    private float peckUntil;
    private readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[2];
    private BeastSettings settings;
    private Vector3 position;
    private Vector3 heading = Vector3.forward;
    private Vector3 goal;
    private Vector3 centre;
    private float angle;
    private float until;
    private float flapTime;
    private Transform home;
    private MonsterAI diveAt;
    private Action<RavenFlight> arrived;
    private Action<RavenFlight> back;

    public Phase Current { get; private set; }
    /// <summary>Where it circles (Send) or the body it waits by (Visit).</summary>
    public Vector3 Centre => centre;
    /// <summary>The creature it dives at, while it does.</summary>
    public MonsterAI DiveTarget => diveAt;

    private void Awake()
    {
        system = GetComponent<ParticleSystem>();
        Birds.Prepare(system, particles.Length);
        settings = BeastSettings.Current;
    }

    /// <summary>The one-eyed raven comes down beside a body, to wait there for a share (RavenVisitor) until Visit Seconds pass.</summary>
    public static RavenFlight Visit(Vector3 body)
    {
        BeastSettings settings = BeastSettings.Current;
        if (settings.RavenPrefab == null)
        {
            return null;
        }

        Vector2 side = UnityEngine.Random.insideUnitCircle.normalized;
        Vector3 perch = Ground(body + new Vector3(side.x, 0f, side.y) * 1.2f) + Vector3.up * PerchHeight;
        Vector3 from = perch + new Vector3(side.x, 0f, side.y) * ArriveFrom + Vector3.up * ArriveHeight;
        RavenFlight raven = Instantiate(settings.RavenPrefab, from, Quaternion.identity);
        raven.name = "One-eyed Raven";
        raven.position = from;
        raven.centre = perch;
        raven.goal = perch;
        raven.until = Time.time + settings.VisitSeconds;
        raven.Current = Phase.Arriving;
        raven.Call(settings.Wings);
        return raven;
    }

    /// <summary>The player's raven flies from <paramref name="from"/> to circle <paramref name="spot"/>; <paramref name="onArrive"/> when it
    /// gets there, <paramref name="onBack"/> once it is back with <paramref name="player"/> and gone.</summary>
    public static RavenFlight Send(Transform player, Vector3 spot, Action<RavenFlight> onArrive, Action<RavenFlight> onBack)
    {
        RavenFlight raven = Launch(player, onArrive, onBack);
        if (raven != null)
        {
            raven.centre = Ground(spot);
            raven.goal = raven.centre + Vector3.up * raven.settings.CircleHeight;
            raven.Current = Phase.Outward;
        }

        return raven;
    }

    /// <summary>The player's raven dives at <paramref name="creature"/>; <paramref name="onArrive"/> as it strikes.</summary>
    public static RavenFlight Dive(Transform player, MonsterAI creature, Action<RavenFlight> onArrive, Action<RavenFlight> onBack)
    {
        RavenFlight raven = Launch(player, onArrive, onBack);
        if (raven != null)
        {
            raven.diveAt = creature;
            raven.centre = creature.transform.position;
            raven.Current = Phase.Diving;
        }

        return raven;
    }

    private static RavenFlight Launch(Transform player, Action<RavenFlight> onArrive, Action<RavenFlight> onBack)
    {
        BeastSettings settings = BeastSettings.Current;
        if (settings.RavenPrefab == null || player == null)
        {
            return null;
        }

        Vector3 from = player.position + Vector3.up * 1.8f;
        RavenFlight raven = Instantiate(settings.RavenPrefab, from, Quaternion.identity);
        raven.name = settings.RavenName;
        raven.position = from;
        raven.home = player;
        raven.arrived = onArrive;
        raven.back = onBack;
        raven.Call(settings.Wings);
        raven.Call(settings.Caw);
        return raven;
    }

    /// <summary>It flies off and is gone (a share taken, its waiting done).</summary>
    public void FlyOff()
    {
        Vector2 away = UnityEngine.Random.insideUnitCircle.normalized;
        goal = position + new Vector3(away.x, 0f, away.y) * LeaveDistance + Vector3.up * ArriveHeight;
        Current = Phase.Leaving;
        Call(settings.Wings);
    }

    // Back with the player: the flight counts, once. One still out when its raid is extracted from counts too (PlayerRaven.LeaveRaid,
    // through Recall); one torn down any other way (a fall, the menu) doesn't.
    private bool reported;

    private void Report()
    {
        if (!reported)
        {
            reported = true;
            back?.Invoke(this);
        }
    }

    /// <summary>Its raid is over with the player out of it: it counts as back, and has nothing more to report (an arrival after this
    /// would uncover the map and post under the results).</summary>
    public void Recall()
    {
        Report();
        arrived = null;
    }

    /// <summary>Calls once, where it is.</summary>
    public void Caw() => Call(settings.Caw);

    private void Update()
    {
        float step = Time.deltaTime * settings.FlightSpeed;
        switch (Current)
        {
            case Phase.Arriving:
                if (MoveTo(goal, step))
                {
                    Current = Phase.Perched;
                }

                break;
            case Phase.Perched:
                // A hop now and then; it waits until it is given a share or its time is up.
                if (UnityEngine.Random.value < Time.deltaTime * 0.4f)
                {
                    heading = Quaternion.Euler(0f, UnityEngine.Random.Range(-90f, 90f), 0f) * heading;
                }

                if (Time.time > until)
                {
                    FlyOff();
                }

                break;
            case Phase.Leaving:
                if (MoveTo(goal, step))
                {
                    Destroy(gameObject);
                }

                break;
            case Phase.Outward:
                if (MoveTo(goal, step))
                {
                    Current = Phase.Circling;
                    until = Time.time + settings.CircleSeconds;
                    angle = Mathf.Atan2(position.z - centre.z, position.x - centre.x);
                    Caw();
                    arrived?.Invoke(this);
                }

                break;
            case Phase.Circling:
                angle += Time.deltaTime * settings.FlightSpeed * 0.5f / Mathf.Max(1f, settings.CircleRadius);
                Vector3 ring = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * settings.CircleRadius + Vector3.up * settings.CircleHeight;
                heading = (ring - position).sqrMagnitude > 0.0001f ? (ring - position).normalized : heading;
                position = ring;
                if (Time.time > until)
                {
                    Current = Phase.Homeward;
                }

                break;
            case Phase.Diving:
                if (diveAt == null || diveAt.CurrentState == MonsterAI.State.Dead)
                {
                    Current = Phase.Homeward;
                    break;
                }

                if (MoveTo(diveAt.transform.position + Vector3.up * 1.5f, step * 1.6f))
                {
                    Caw();
                    arrived?.Invoke(this);
                    diveAt = null;
                    Current = Phase.Homeward;
                }

                break;
            case Phase.Homeward:
                if (home == null || MoveTo(home.position + Vector3.up * 1.8f, step * 1.2f))
                {
                    Report();
                    Destroy(gameObject);
                }

                break;
        }

        transform.position = position;
    }

    // Toward a point at this many metres this frame; true once there.
    private bool MoveTo(Vector3 point, float step)
    {
        Vector3 offset = point - position;
        if (offset.magnitude <= step)
        {
            position = point;
            return true;
        }

        Vector3 flat = new Vector3(offset.x, 0f, offset.z);
        if (flat.sqrMagnitude > 0.0001f)
        {
            heading = flat.normalized;
        }

        position += offset.normalized * step;
        return false;
    }

    private void LateUpdate()
    {
        Camera view = Camera.main;
        if (view == null)
        {
            return;
        }

        Vector3 right = view.transform.right;
        Vector3 up = view.transform.up;
        float turn = Mathf.Atan2(Vector3.Dot(heading, right), Vector3.Dot(heading, up)) * Mathf.Rad2Deg;
        bool flying = Current != Phase.Perched;
        flapTime += Time.deltaTime;
        int picture = flying ? Flap[Mathf.FloorToInt(flapTime * FlapFramesPerSecond) % Flap.Length] : 0;
        // On the ground, the model stands in for the drawn bird: facing its way, pecking now and then.
        bool modelled = !flying && perchedModel != null;
        if (perchedModel != null)
        {
            perchedModel.gameObject.SetActive(modelled);
            if (modelled)
            {
                Peck();
            }
        }

        int count = 0;
        if (!modelled)
        {
            particles[count++] = Particle(position, settings.RavenSize, settings.RavenColour, turn, picture);
        }

        if (flying)
        {
            particles[count++] = Particle(Ground(position) + Vector3.up * 0.05f, settings.RavenSize * ShadowShare, ShadowColour, turn, picture);
        }

        system.SetParticles(particles, count);
    }

    // A dip of the head and body toward the ground, a moment long, every few seconds; the way it faces turns with its hops.
    private void Peck()
    {
        if (Time.time >= nextPeck)
        {
            nextPeck = Time.time + UnityEngine.Random.Range(peckEvery.x, peckEvery.y);
            peckUntil = Time.time + 0.35f;
        }

        float dip = Time.time < peckUntil ? Mathf.Sin((peckUntil - Time.time) / 0.35f * Mathf.PI) * 35f : 0f;
        Vector3 facing = heading.sqrMagnitude > 0.001f ? heading : Vector3.forward;
        perchedModel.rotation = Quaternion.Slerp(perchedModel.rotation, Quaternion.LookRotation(facing) * Quaternion.Euler(dip, 0f, 0f), 12f * Time.deltaTime);
    }

    private static ParticleSystem.Particle Particle(Vector3 at, float size, Color32 colour, float turn, int picture) => new ParticleSystem.Particle
    {
        position = at,
        startSize = size,
        startColor = colour,
        rotation = turn,
        startLifetime = 1f,
        remainingLifetime = Birds.LifeForPicture(picture),
    };

    /// <summary>The ground under a point: the terrain's height, or what a ray down finds.</summary>
    public static Vector3 Ground(Vector3 point)
    {
        Terrain terrain = Terrains.Under(point);
        if (terrain != null)
        {
            point.y = terrain.transform.position.y + terrain.SampleHeight(point);
            return point;
        }

        if (Physics.Raycast(point + Vector3.up * 60f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
        {
            point.y = hit.point.y;
        }

        return point;
    }

    private void Call(SoundDefinition sound)
    {
        if (sound != null)
        {
            AudioManager.Play(sound, position);
        }
    }
}
