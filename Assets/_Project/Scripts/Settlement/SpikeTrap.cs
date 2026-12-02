using UnityEngine;

/// <summary>
/// A pit of sharpened stakes (GDD §14.2 Watch Post / Trap): an enemy creature that walks onto it takes a hit, and the trap
/// needs a moment before it can bite again. It only hurts enemies, so the player and their people walk over it safely.
/// Creatures never see it (the user, 2026-12-02: they stopped to break traps instead of walking onto them): no creature targets it,
/// a breach's attackers pass it by (HomeAssault), and its bite doesn't turn them on it (MonsterTargeting.CanTarget). Each bite wears
/// it instead: after <see cref="uses"/> bites it is broken, as a building worn to its floor, and bites no more until it is repaired.
/// Where it belongs: on a building prefab with a trigger collider and no NavMeshObstacle, so creatures do walk onto it.
/// </summary>
[DisallowMultipleComponent]
public sealed class SpikeTrap : MonoBehaviour
{
    private const float CheckSeconds = 0.2f;

    [SerializeField, Min(0f)] private float damage = 30f;
    [SerializeField, Min(0.1f)] private float radius = 1.3f;
    [Tooltip("Seconds before it can bite again.")]
    [SerializeField, Min(0.1f)] private float rearmSeconds = 4f;
    [Tooltip("Bites before it is worn out: broken until repaired, as any building.")]
    [SerializeField, Min(1)] private int uses = 5;

    private Combatant owner;
    private Construction construction;
    private float nextCheck;
    private Damageable health;

    /// <summary>Bites a fresh trap has in it.</summary>
    public int Uses => uses;

    /// <summary>True for a trap: hidden from creatures, so none targets it or goes to break it.</summary>
    public static bool HiddenFromCreatures(Component thing) => thing != null && thing.TryGetComponent(out SpikeTrap _);

    private void Awake()
    {
        owner = GetComponent<Combatant>();
        construction = GetComponent<Construction>();
        health = GetComponent<Damageable>();
    }

    private void Update()
    {
        if (Time.time < nextCheck || !Construction.DefenceWorks(construction, health))
        {
            return;
        }

        nextCheck = Time.time + CheckSeconds;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster.CurrentState == MonsterAI.State.Dead || (monster.transform.position - transform.position).sqrMagnitude > radius * radius
                || !monster.TryGetComponent(out Damageable victim) || !victim.Faction.WillAttack(Faction.Player))
            {
                continue;
            }

            nextCheck = Time.time + rearmSeconds;
            victim.ApplyDamage(new DamageInfo(owner, null, damage, DamageType.Physical, false, monster.transform.position + Vector3.up, Vector3.up, damage, HitTechnique.None));
            Wear();
            return;
        }
    }

    /// <summary>One bite's wear: a share of its health down to the broken floor (BuildingObject's), reached on the last use.</summary>
    public void Wear()
    {
        if (health == null || !health.IsAlive || health.IsBroken)
        {
            return;
        }

        float max = health.MaxHealth;
        float floor = Mathf.Max(0f, health.HealthFloor);
        float left = health.CurrentHealth - (max - floor) / uses;
        // The last use (or near enough, for rounding) leaves it at its floor: broken. (0 sets the least health, 1, exactly the
        // floor BuildingObject gives a building; floor / max could round above it and leave the trap whole.)
        health.SetHealthFraction(left <= floor + 0.01f ? 0f : left / max);
    }
}
