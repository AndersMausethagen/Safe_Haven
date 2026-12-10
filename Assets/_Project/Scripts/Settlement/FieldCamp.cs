using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A forward camp, set down from a kit made at the Workshop (FieldKits): a small hearth that holds a circle of the woods for a while, so
/// a player who has gone far from the way home can catch their breath. Inside it they heal, and the night keeps away (the user, 2026-12-10,
/// answer 24): a creature not yet hunting, standing outside the circle and farther than <see cref="SeenWithin"/> from someone in it,
/// neither notices them nor goes in to look at what it heard there (<see cref="HidesFrom"/>, read by MonsterTargeting); and when it
/// wanders, walks a round or roams it keeps out of that reach (<see cref="KeepsAway"/>, <see cref="KeptAwayFrom"/>), as night prowlers
/// keep out of light. One already after the player's side follows them in, one that stands in the circle or near enough to strike sees
/// them, and a way home's circle is never hidden, lit or not, as its call is meant to bring the forest. Only the camp's own circle, not
/// its light, so torches and lanterns don't change a raid's stealth. It burns out; its lifetime is its own and it is not saved. In co-op
/// every friend in the same place gets the same camp in their own game (CoopKits), and the host's copy is what keeps the host's
/// creatures out.
/// </summary>
[DisallowMultipleComponent]
public sealed class FieldCamp : MonoBehaviour
{
    private static readonly List<FieldCamp> active = new List<FieldCamp>();

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => active.Clear();

    [SerializeField, Min(1f)] private float radius = 5f;
    [SerializeField, Min(1f)] private float seconds = 120f;
    [Tooltip("Share of maximum health restored each second to whoever is inside.")]
    [SerializeField, Range(0f, 1f)] private float healPerSecond = 0.02f;
    [Tooltip("Creatures not yet hunting, outside the circle and farther than Seen Within, neither notice anyone inside it nor go in to look " +
             "at what they heard there, and keep out of its reach when they wander, walk a round or roam; one already hunting follows " +
             "them in. Off: the camp only heals and lights, as before 2026-12-10.")]
    [SerializeField] private bool keepsTheNightAway = true;
    [Tooltip("Metres from someone in the circle within which a creature sees them anyway: close enough for a blow and a step, it knows " +
             "they are there. Creatures not yet hunting also keep this far beyond the circle when they wander, walk a round or roam.")]
    [SerializeField, Min(0f)] private float seenWithin = 7f;

    private float endsAt;
    // Seconds it burnt before it was made in this game (a friend's camp reaching a game that arrived later: CoopKits).
    private float burnt;

    /// <summary>Metres of its circle: where it heals and keeps the night away.</summary>
    public float Radius => radius;

    /// <summary>Metres from someone in its circle within which a creature sees them anyway; also how far beyond the circle creatures not
    /// yet hunting keep when they pick where to go.</summary>
    public float SeenWithin => seenWithin;

    /// <summary>Seconds it burns from being set down.</summary>
    public float Seconds => seconds;

    /// <summary>Starts it <paramref name="age"/> seconds into its burning (before its first frame): a friend's camp made here late.</summary>
    public void BurntFor(float age) => burnt = Mathf.Clamp(age, 0f, seconds);

    /// <summary>True when <paramref name="position"/> is inside its circle (measured on the ground plane).</summary>
    public bool Inside(Vector3 position)
    {
        Vector3 offset = position - transform.position;
        offset.y = 0f;
        return offset.sqrMagnitude <= radius * radius;
    }

    /// <summary>
    /// True when <paramref name="position"/> is inside a camp's circle that keeps the night away, and not inside a way home's
    /// (ExtractionPoint), lit or not: its call brings the forest on purpose, and a camp beside a beacon would make its hold safe. Lit state
    /// is each game's own (a friend's beacon is unlit in the host's game, where the creatures are), so it isn't asked; a way that has
    /// closed for good can't be held, and is ground like any other.
    /// </summary>
    public static bool Shelters(Vector3 position) => ShelteredBy(position) != null;

    /// <summary>
    /// True when a camp hides whoever stands at <paramref name="target"/> from a creature at <paramref name="watcher"/> (one not yet
    /// hunting: that is the creature's to ask, MonsterTargeting.IsKeptOutByCamp): the target is sheltered (<see cref="Shelters"/>), the
    /// watcher stands outside every camp's circle, and farther from the target than the sheltering camp's <see cref="SeenWithin"/>.
    /// One standing in the circle, or close enough to strike, sees them: no ambush on a creature in plain view.
    /// </summary>
    public static bool HidesFrom(Vector3 target, Vector3 watcher)
    {
        if (active.Count == 0)
        {
            return false;
        }

        foreach (FieldCamp camp in active)
        {
            if (camp.keepsTheNightAway && camp.Inside(watcher))
            {
                return false;
            }
        }

        FieldCamp shelter = ShelteredBy(target);
        return shelter != null && FlatSqr(target - watcher) > shelter.seenWithin * shelter.seenWithin;
    }

    /// <summary>True when a creature not yet hunting doesn't go to <paramref name="point"/> (a wander spot, a round's stop, where a roam
    /// ends): within a camp's circle or its <see cref="SeenWithin"/> beyond it.</summary>
    public static bool KeepsAway(Vector3 point) => KeepingAway(point) != null;

    /// <summary>
    /// Where a creature not yet hunting, coming from <paramref name="from"/>, goes instead of <paramref name="point"/>: the point itself
    /// when no camp keeps it away (<see cref="KeepsAway"/>), otherwise just beyond that camp's reach on the side of
    /// <paramref name="from"/> (pass the point itself to go straight out from the camp). At the point's height; the caller finds the ground.
    /// </summary>
    public static Vector3 KeptAwayFrom(Vector3 point, Vector3 from)
    {
        Vector3 result = point;
        // Camps side by side: out of one may be into another, so it goes round once per camp at most.
        for (int pass = 0; pass < active.Count; pass++)
        {
            FieldCamp camp = KeepingAway(result);
            if (camp == null)
            {
                break;
            }

            Vector3 centre = camp.transform.position;
            Vector3 side = Flat(from - centre);
            if (side.sqrMagnitude < 0.01f)
            {
                side = Flat(result - centre);
            }

            if (side.sqrMagnitude < 0.01f)
            {
                side = Vector3.forward;
            }

            Vector3 edge = centre + side.normalized * (camp.radius + camp.seenWithin + KeepAwayMargin);
            result = new Vector3(edge.x, point.y, edge.z);
        }

        return result;
    }

    // Metres past a camp's reach that a creature kept away stops at, so a step or the ground's snap doesn't carry it back in.
    private const float KeepAwayMargin = 1f;

    private static FieldCamp ShelteredBy(Vector3 position)
    {
        FieldCamp shelter = null;
        foreach (FieldCamp camp in active)
        {
            if (camp.keepsTheNightAway && camp.Inside(position))
            {
                shelter = camp;
                break;
            }
        }

        if (shelter == null)
        {
            return null;
        }

        foreach (ExtractionPoint exit in ExtractionPoint.Active)
        {
            if (exit.Status != ExtractionStatus.Closed && exit.Inside(position))
            {
                return null;
            }
        }

        return shelter;
    }

    private static FieldCamp KeepingAway(Vector3 point)
    {
        foreach (FieldCamp camp in active)
        {
            float reach = camp.radius + camp.seenWithin;
            if (camp.keepsTheNightAway && FlatSqr(point - camp.transform.position) <= reach * reach)
            {
                return camp;
            }
        }

        return null;
    }

    private static Vector3 Flat(Vector3 offset)
    {
        offset.y = 0f;
        return offset;
    }

    private static float FlatSqr(Vector3 offset) => Flat(offset).sqrMagnitude;

    private void OnEnable()
    {
        active.Add(this);
    }

    private void OnDisable()
    {
        active.Remove(this);
    }

    private void Start()
    {
        endsAt = Time.time + seconds - burnt;
    }

    private void Update()
    {
        if (Time.time >= endsAt)
        {
            Destroy(gameObject);
            return;
        }

        Player player = Player.Current;
        if (player == null || !player.Health.IsAlive || (player.transform.position - transform.position).sqrMagnitude > radius * radius)
        {
            return;
        }

        player.Health.Heal(player.Health.MaxHealth * healPerSecond * Time.deltaTime);
    }
}
