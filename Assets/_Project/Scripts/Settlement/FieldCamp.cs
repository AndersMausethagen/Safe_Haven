using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A forward camp, set down from a kit made at the Workshop (FieldKits): a small hearth that holds a circle of the woods for a while, so
/// a player who has gone far from the way home can catch their breath. Inside it they heal, and the night keeps away: a creature not yet
/// hunting neither notices anyone in its circle nor goes in to look at what it heard there (<see cref="Shelters"/>, read by
/// MonsterTargeting). One already after the player's side follows them in, and a lit way home's circle is never hidden, as its call is
/// meant to bring the forest (the user, 2026-12-10, answer 24). Only the camp's own circle, not its light, so torches and lanterns don't
/// change a raid's stealth. It burns out; its lifetime is its own and it is not saved. In co-op every friend in the same place gets the
/// same camp in their own game (CoopKits), and the host's copy is what keeps the host's creatures out.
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
    [Tooltip("Creatures not yet hunting neither notice anyone inside the circle nor go in to look at what they heard there; one already " +
             "hunting follows them in. Off: the camp only heals and lights, as before 2026-12-10.")]
    [SerializeField] private bool keepsTheNightAway = true;

    private float endsAt;
    // Seconds it burnt before it was made in this game (a friend's camp reaching a game that arrived later: CoopKits).
    private float burnt;

    /// <summary>Metres of its circle: where it heals and keeps the night away.</summary>
    public float Radius => radius;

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
    /// True when a forward camp keeps the night away from <paramref name="position"/>: inside a camp's circle, and not inside a lit way
    /// home's (ExtractionPoint), whose call brings the forest on purpose; a camp beside a beacon would make its hold safe. Whom it hides
    /// from (creatures not yet hunting) is the creature's to decide: MonsterTargeting.IsKeptOutByCamp.
    /// </summary>
    public static bool Shelters(Vector3 position)
    {
        if (active.Count == 0)
        {
            return false;
        }

        bool inside = false;
        foreach (FieldCamp camp in active)
        {
            if (camp.keepsTheNightAway && camp.Inside(position))
            {
                inside = true;
                break;
            }
        }

        if (!inside)
        {
            return false;
        }

        foreach (ExtractionPoint exit in ExtractionPoint.Active)
        {
            if (exit.IsLit && exit.Inside(position))
            {
                return false;
            }
        }

        return true;
    }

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
