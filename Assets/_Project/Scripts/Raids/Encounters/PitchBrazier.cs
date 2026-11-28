using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A brazier of burning pitch on a boss arena's rim (Docs/HeartrootPlaytest_2026-11-23.md P4, the user 2026-11-28: "as recommended"):
/// the tool in the arena. Tipped over (Interact), it spills burning pitch toward the arena's middle for a while (Spill Prefab, a fire
/// GroundHazard laid by the player); a creature that topples (a boss) standing in it catches fire, burning at its fire weakness, and while
/// it burns its poise wears twice as fast (MonsterAI). It is a lure, as Diablos's pillar is: stand by one and tip it as the boss comes. It
/// lights itself again after Relight Seconds, and its flame lights the dark of the last stage. Placed by EncounterArena from the encounter's
/// definition (Arena Brazier), so the arena's scene needs no change. Each game's player tips their own: personal, as the rest of the fight.
/// </summary>
[RequireComponent(typeof(Interactable))]
[OnAFriendsCopy(CopyRule.Same, "each game places and tips its own; the fire its player lays hurts the copy it sees")]
[InAFriendsHaven(HavenUse.NotInAHaven, "a boss arena's tool, never in a Haven")]
public sealed class PitchBrazier : MonoBehaviour, IInteractionVerb, IInteractionName, IInteractionCondition
{
    private static readonly Collider[] Near = new Collider[24];

    [Tooltip("Laid where it spills: a fire GroundHazard (its Radius and Seconds are the spill's).")]
    [SerializeField] private GameObject spillPrefab;
    [Tooltip("Metres from the brazier to the middle of the spill, toward the arena's centre (its forward).")]
    [SerializeField, Min(0f)] private float spillReach = 2.6f;
    [Tooltip("Seconds until it burns again after a tip.")]
    [SerializeField, Min(1f)] private float relightSeconds = 45f;
    [Tooltip("Fire damage each second to a toppling creature (a boss) standing in the spill, through its fire weakness.")]
    [SerializeField, Min(0f)] private float burnPerSecond = 12f;
    [Tooltip("Seconds a boss keeps burning after it steps out of the spill.")]
    [SerializeField, Min(0.5f)] private float burnAfter = 2f;
    [Tooltip("How much faster a boss's poise wears while it burns in the pitch (Burning › Poise Wear).")]
    [SerializeField, Min(1f)] private float poiseWear = 2f;
    [Tooltip("Shown while it burns: the flame and its light. Hidden while it is tipped.")]
    [SerializeField] private GameObject flame;
    [SerializeField] private SoundDefinition tipSound;
    [SerializeField] private SoundDefinition relightSound;

    private Interactable interactable;
    private GroundHazard spill;
    private Combatant tipper;
    private float relightAt = float.NegativeInfinity;
    private float nextBurn;

    public bool IsLit => Time.time >= relightAt;
    private float PoiseWear => poiseWear;
    public string Verb => "Tip the brazier";
    public string InteractionName => "Pitch brazier";

    public bool CanInteract(GameObject user, out string reason)
    {
        reason = IsLit ? null : "Burnt out. It lights again soon.";
        return reason == null;
    }

    /// <summary>
    /// Places <paramref name="count"/> braziers from <paramref name="prefab"/> evenly round <paramref name="centre"/> at
    /// <paramref name="radius"/> metres, each on the ground and facing the middle. Returns those placed.
    /// </summary>
    public static List<PitchBrazier> PlaceRing(PitchBrazier prefab, Vector3 centre, float radius, int count, float turn = 45f)
    {
        var placed = new List<PitchBrazier>();
        if (prefab == null || count <= 0)
        {
            return placed;
        }

        for (int i = 0; i < count; i++)
        {
            float angle = (turn + i * 360f / count) * Mathf.Deg2Rad;
            Vector3 at = centre + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out UnityEngine.AI.NavMeshHit ground, 4f, UnityEngine.AI.NavMesh.AllAreas))
            {
                at = ground.position;
            }

            Vector3 inward = centre - at;
            inward.y = 0f;
            placed.Add(Instantiate(prefab, at, inward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(inward) : Quaternion.identity));
        }

        return placed;
    }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
    }

    private void OnEnable() => interactable.Completed.AddListener(OnTipped);

    private void OnDisable() => interactable.Completed.RemoveListener(OnTipped);

    private void OnTipped()
    {
        GameObject user = interactable.Interactor;
        Combatant by = user != null ? user.GetComponentInParent<Combatant>() : null;
        if (!IsLit || by == null)
        {
            return;
        }

        tipper = by;
        relightAt = Time.time + relightSeconds;
        spill = GroundHazard.Spawn(spillPrefab, transform.position + transform.forward * spillReach, by);
        nextBurn = Time.time;
        AudioManager.Play(tipSound, transform.position);
        CameraShake.Add(0.25f);
        ShowFlame(false);
    }

    private void Update()
    {
        if (IsLit && !interactable.enabled)
        {
            ShowFlame(true);
            AudioManager.Play(relightSound, transform.position);
        }

        if (spill == null || Time.time < nextBurn)
        {
            return;
        }

        // A boss standing in the burning pitch catches fire (Burning, its fire weakness), and its poise wears double while it burns.
        nextBurn = Time.time + 0.5f;
        int found = Physics.OverlapSphereNonAlloc(spill.transform.position, spill.Radius, Near, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < found; i++)
        {
            MonsterAI creature = Near[i] != null ? Near[i].GetComponentInParent<MonsterAI>() : null;
            if (creature != null && creature.Topples && creature.TryGetComponent(out Damageable body))
            {
                Burning.Apply(body, tipper, burnPerSecond, burnAfter, PoiseWear);
            }
        }
    }

    private void ShowFlame(bool on)
    {
        if (flame != null)
        {
            flame.SetActive(on);
        }

        interactable.enabled = on;
    }
}
