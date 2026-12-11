using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A guarded place in a land beside the Haven (map-plan step 1.5, the loop test; Docs/WorldAndRaidsResearch_2026-12-11.md §4.1): a few of
/// the land's creatures keep to it, one of them an elite, and their kills can leave the land's Trace (TraceDrop: the elite's with the pity
/// counter). They stand when the player first comes near. Once all have fallen the camp stays empty for Refill Minutes of play, then stands
/// again while the player is away. The land's elite pays no raid prize (EliteCreature.PaysRaidPrize): the lands give Traces, and the tier's
/// materials stay the raids'. What is killed here carries no Cursed Essence (only raids give it, GDD §13.5). When it was cleared is kept
/// across scene loads (a raid's return reloads home) but only for this session, for the test: quitting the game stands it again.
/// </summary>
[DisallowMultipleComponent]
public sealed class LandCamp : MonoBehaviour
{
    private const float CheckInterval = 1f;
    private const int SpawnAttempts = 10;

    [Tooltip("Its name in the playtest log and in messages: \"the Old Den\".")]
    [SerializeField] private string campName = "the camp";
    [Tooltip("The creatures that keep to it (Prefabs/Enemies). One is picked at random for each place.")]
    [SerializeField] private List<GameObject> guards = new List<GameObject>();
    [Tooltip("How many stand, least and most.")]
    [SerializeField] private Vector2Int count = new Vector2Int(3, 4);
    [Tooltip("How many of them are elites.")]
    [SerializeField, Min(0)] private int elites = 1;
    [Tooltip("The raid whose elite affixes and tier the elites take (its Elite Affixes, its tier's affix count and strength).")]
    [SerializeField] private RaidDefinition eliteRaid;
    [SerializeField, Range(1, Tiers.Max)] private int eliteTier = 1;
    [Tooltip("Metres round the camp they stand in.")]
    [SerializeField, Min(1f)] private float radius = 9f;
    [Tooltip("They stand when the player comes this near.")]
    [SerializeField, Min(10f)] private float wakeDistance = 80f;
    [Tooltip("A cleared camp stands again only while the player is further than this.")]
    [SerializeField, Min(10f)] private float refillAwayDistance = 120f;
    [Tooltip("Minutes of play a cleared camp stays empty.")]
    [SerializeField, Min(0f)] private float refillMinutes = 15f;

    [Header("Traces")]
    [Tooltip("The land's Trace its creatures can leave.")]
    [SerializeField] private ItemDefinition trace;
    [Tooltip("The chance an elite's kill leaves it (the pity counter makes it sure in the end).")]
    [SerializeField, Range(0f, 1f)] private float eliteChance = 0.5f;
    [Tooltip("The chance a plain creature's kill leaves it (no pity).")]
    [SerializeField, Range(0f, 1f)] private float guardChance = 0.08f;

    // When each cleared camp fell (Time.time, which runs on through scene loads), by scene and name: coming home from a raid reloads the
    // home scene, and a camp cleared before it must not stand full again at once.
    private static readonly Dictionary<string, float> Cleared = new Dictionary<string, float>();

    private readonly List<MonsterAI> alive = new List<MonsterAI>();
    private bool stood;
    private float clearedAt = -1f;
    private float nextCheck;

    public string CampName => campName;
    public IReadOnlyList<MonsterAI> Alive => alive;

    private string Key => gameObject.scene.path + "|" + name;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCleared() => Cleared.Clear();

    private void Start()
    {
        if (Cleared.TryGetValue(Key, out float at))
        {
            stood = true;
            clearedAt = at;
        }
    }

    private void Update()
    {
        if (Time.time < nextCheck)
        {
            return;
        }

        nextCheck = Time.time + CheckInterval;
        // A friend's game shows the host's creatures; it stands none of its own.
        if (HavenVisit.IsVisiting || Player.Current == null)
        {
            return;
        }

        alive.RemoveAll(ai => ai == null || ai.CurrentState == MonsterAI.State.Dead);
        float distance = Vector3.Distance(Player.Current.transform.position, transform.position);
        if (stood && alive.Count == 0 && clearedAt < 0f)
        {
            clearedAt = Time.time;
            Cleared[Key] = clearedAt;
            PlaytestLogger.Note(PlaytestLog.LandCampCleared, campName, 0, name);
        }

        if (!ShouldStand(stood, alive.Count, clearedAt, Time.time, refillMinutes, distance, wakeDistance, refillAwayDistance))
        {
            return;
        }

        Stand();
    }

    /// <summary>Whether the camp stands its creatures now: the first time the player comes within <paramref name="wake"/>; after it was
    /// cleared, once <paramref name="refillMinutes"/> of play have passed and the player is further than <paramref name="away"/>.</summary>
    public static bool ShouldStand(bool stoodBefore, int aliveCount, float clearedAt, float now, float refillMinutes, float distance, float wake,
        float away)
    {
        if (!stoodBefore)
        {
            return distance <= wake;
        }

        return aliveCount == 0 && clearedAt >= 0f && now - clearedAt >= refillMinutes * 60f && distance > away;
    }

    /// <summary>Stands the camp's creatures now (the loop test's probes call it). Returns how many stood. The camp counts as stood only
    /// when one did (no NavMesh, every spot lit or no prefab: it tries again, and never logs a clearing that wasn't).</summary>
    public int Stand()
    {
        if (guards.Count == 0)
        {
            return 0;
        }

        int wanted = Random.Range(Mathf.Max(1, count.x), Mathf.Max(count.x, count.y) + 1);
        RaidDifficulty tier = TierOf(eliteRaid, eliteTier);
        var random = new System.Random(Random.Range(0, int.MaxValue));
        int elitesLeft = eliteRaid != null && tier != null && eliteRaid.EliteAffixes.Count > 0 ? elites : 0;
        for (int i = 0; i < wanted; i++)
        {
            GameObject prefab = guards[Random.Range(0, guards.Count)];
            if (prefab == null || !TryPlace(out Vector3 at))
            {
                continue;
            }

            GameObject creature = Instantiate(prefab, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            foreach (LootOnDeath loot in creature.GetComponentsInChildren<LootOnDeath>(true))
            {
                loot.WithholdsEssence = true;
            }

            if (!creature.TryGetComponent(out MonsterAI ai))
            {
                Destroy(creature);
                continue;
            }

            // Out of the Haven's light, as home's game keeps (HomeHunting): the land's creatures don't follow anyone inside the ward.
            ai.AvoidArea = position => VisibilitySource.IsLit(position);
            bool elite = elitesLeft > 0 && RaidElites.CanPromote(ai);
            if (elite)
            {
                elitesLeft--;
                EliteCreature made = EliteCreature.Make(ai, RaidElites.PickAffixes(eliteRaid.EliteAffixes, tier.tier, tier.eliteAffixes, random), tier,
                    tier.enemyHealth, tier.enemyPower);
                made.PaysRaidPrize = false;
            }

            if (trace != null)
            {
                creature.AddComponent<TraceDrop>().Set(trace, elite ? eliteChance : guardChance, elite, elite ? "elite " + campName : campName);
            }

            alive.Add(ai);
        }

        if (alive.Count > 0)
        {
            stood = true;
            clearedAt = -1f;
            Cleared.Remove(Key);
        }

        return alive.Count;
    }

    private static RaidDifficulty TierOf(RaidDefinition raid, int tier)
    {
        if (raid == null)
        {
            return null;
        }

        foreach (RaidDifficulty difficulty in raid.Difficulties)
        {
            if (difficulty != null && difficulty.tier == tier)
            {
                return difficulty;
            }
        }

        return null;
    }

    private bool TryPlace(out Vector3 at)
    {
        for (int attempt = 0; attempt < SpawnAttempts; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            Vector3 wanted = transform.position + new Vector3(offset.x, 0f, offset.y);
            if (NavMesh.SamplePosition(wanted, out NavMeshHit hit, 4f, NavMesh.AllAreas) && !VisibilitySource.IsLit(hit.position))
            {
                at = hit.position;
                return true;
            }
        }

        at = transform.position;
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.9f, 0.4f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.color = new Color(0.9f, 0.8f, 0.2f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, wakeDistance);
    }
}
