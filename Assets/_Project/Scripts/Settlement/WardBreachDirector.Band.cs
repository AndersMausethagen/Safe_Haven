using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// How a breach that threatens the home is fought (the user, 2026-12-02: the breaches were "mostly annoying now. They either stand spread
/// outside the walls, attacking the walls... or they run up to the closest building and attack it, making me have to run around"; "Look at
/// how other games do this"). As Conan Exiles' purges, Valheim's raids and They Are Billions' waves do, each wave is one war band from one
/// side: it comes out of one lane (said where), gathers there until all of it is out and a breath more (Gather Seconds), then comes on
/// together for the portal. Where the walls shut the way, the whole band breaks one place: the wall piece or gate where its way to the
/// portal stops (the breach point, marked and named), never every piece at once and never the nearest house for its own sake. Through it,
/// they go for the ward; the few the ward has no room for turn on whoever is near. Anyone hurt by someone close turns on them. And the
/// portal fights back: a ward bolt at the attacker nearest it every few seconds, stronger with the ward's level, so holding the walls has
/// help. The defenders' blows and arrows reach over their own walls (HitDetector, ArrowProjectile). Part of WardBreachDirector.
/// </summary>
public sealed partial class WardBreachDirector
{
    // The lane this wave comes down (-1: as before, round the lanes), and until when it gathers there.
    private int waveLane = -1;
    private float gatheredUntil = -1f;
    // Where the band breaks in, worked out afresh this often, or when it falls.
    private const float BreachPointSeconds = 5f;
    private Damageable breachPoint;
    // How many buildings stood when it was chosen.
    private int breachPointBuildings;
    private float breachPointUntil;
    // Made when first wanted: a NavMeshPath can't be made in a MonoBehaviour's constructor (a field initializer), and throwing there left
    // the director's other fields unset.
    private NavMeshPath bandRoad;
    // The portal's ward bolts.
    private float nextBolt;
    private LineRenderer bolt;
    private float boltUntil;
    private const float BoltShownSeconds = 0.18f;

    /// <summary>The wall piece or gate the band is breaking, or null (the way is open, or no band).</summary>
    public Damageable BreachPoint => IsActive && breachPoint != null && breachPoint.IsAlive && !breachPoint.IsBroken ? breachPoint : null;

    /// <summary>True while this wave waits at its gathering place.</summary>
    public bool IsGathering => IsActive && running != null && running.ThreatensHome && Time.time < gatheredUntil;

    /// <summary>Where this wave comes from, in a word or two ("the north-west"), or null.</summary>
    public string Front => waveLane >= 0 && waveLane < lanes.Count && HomePortal.Current != null ? BreachLanes.Compass(HomePortal.Current.transform.position, lanes[waveLane].Start) : null;

    // A new wave: one lane for all of it, gathering until it is all out.
    private void BeginWave(int wave)
    {
        waveLane = running.ThreatensHome && lanes.Count > 0 ? (wave + Random.Range(0, lanes.Count)) % lanes.Count : -1;
        gatheredUntil = running.ThreatensHome ? float.PositiveInfinity : -1f;
        breachPoint = null;
        breachPointUntil = 0f;
        heldGap = null;
        if (Front != null)
        {
            GameMessages.Post($"They gather to the {Front}.", MessageKind.Warning);
        }

        // While they gather, the hurt walls are mended (WardBreachDirector.Guards).
        OrderWallRepairs();
    }

    // All of the wave is out: a breath more, then it comes on.
    private void WaveOut()
    {
        if (running.ThreatensHome)
        {
            gatheredUntil = Time.time + WardBreachSettings.Current.GatherSeconds;
        }
    }

    private void CheckBand()
    {
        if (gatheredUntil > 0f && !float.IsPositiveInfinity(gatheredUntil) && Time.time >= gatheredUntil)
        {
            gatheredUntil = -1f;
            GameMessages.Post(Front != null ? $"They come on from the {Front}!" : "They come on!", MessageKind.Warning);
            AudioManager.Play(AudioManager.Sounds?.BreachBegins, transform.position);
            DirectAttackers();
        }
    }

    // What a band's fighter goes for: whoever close has hurt it; the ward through an open way (the first few), or whoever is near it; else
    // the one breach point; else, with no wall in the way and no ward, the nearest building, then the player.
    private IDamageable BandObjective(MonsterAI ai)
    {
        Vector3 from = ai.transform.position;
        float chase = WardBreachSettings.Current.ChaseLimit;
        if (ai.HurtLately(out IDamageable struck) && struck is Component hurter && hurter != null
            && (hurter.transform.position - from).sqrMagnitude <= chase * chase)
        {
            return struck;
        }

        // A shooter goes for whoever defends within its reach, behind the walls or not: it throws over them (WardBreachDirector.Guards).
        if (ai.Shoots && NearestDefender(from, WardBreachSettings.Current.ShooterReach) is IDamageable defender)
        {
            return defender;
        }

        if (ward != null && WayOpen(from))
        {
            if (ReferenceEquals(ai.Target, ward) || AtTheWard(hunters.Count) < WardBreachSettings.Current.MostAtTheWard)
            {
                return ward;
            }

            // No room at the ward: whoever stands near it, else what stands nearest it.
            if (playerHealth != null && playerHealth.IsAlive && (playerHealth.transform.position - from).sqrMagnitude <= chase * chase)
            {
                return playerHealth;
            }

            Damageable beside = HomeAssault.NearestBuilding(ward.transform.position);
            return beside != null ? beside : ward;
        }

        Damageable point = FindBreachPoint();
        if (point != null)
        {
            return point;
        }

        Damageable building = HomeAssault.NearestBuilding(from);
        if (building != null)
        {
            return building;
        }

        return playerHealth != null && playerHealth.IsAlive ? playerHealth : null;
    }

    // The wall piece or gate where the band's way to the portal stops: the navmesh's path from the band's middle to the ward, its last
    // reachable corner, and the standing wall nearest it. Kept a few seconds, and while it stands.
    private Damageable FindBreachPoint()
    {
        if (ward == null)
        {
            return null;
        }

        // Kept until it falls: worked out again every few seconds from the band's middle, it flipped while the band milled about as it
        // gathered, and the guards walked back and forth with it (2026-12-03).
        // Again when something was built or taken down meanwhile (a wall raised, a gate opened up by the player).
        if (breachPoint != null && breachPoint.IsAlive && !breachPoint.IsBroken && BuildingObject.Active.Count == breachPointBuildings)
        {
            return breachPoint;
        }

        // None yet (the way was open): looked for again now and then, not every ask.
        if (Time.time < breachPointUntil)
        {
            return null;
        }

        breachPointUntil = Time.time + BreachPointSeconds;
        breachPointBuildings = BuildingObject.Active.Count;
        Vector3 middle = BandMiddle();
        breachPoint = null;
        bandRoad ??= new NavMeshPath();
        if (!NavMesh.SamplePosition(middle, out NavMeshHit start, 6f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(ward.transform.position, out NavMeshHit end, 5f, NavMesh.AllAreas)
            || !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, bandRoad)
            || bandRoad.status == NavMeshPathStatus.PathComplete || bandRoad.corners.Length == 0)
        {
            return null;
        }

        Vector3 stopped = bandRoad.corners[bandRoad.corners.Length - 1];
        if (NearTheWard(stopped))
        {
            return null;
        }

        float reach = WardBreachSettings.Current.BreachPointReach;
        float best = reach * reach;
        Damageable wall = null;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (building == null || !HavenWalls.IsWall(building)
                || !building.TryGetComponent(out Damageable health) || !health.IsAlive || health.IsBroken)
            {
                continue;
            }

            Vector3 apart = building.transform.position - stopped;
            apart.y = 0f;
            if (apart.sqrMagnitude < best)
            {
                best = apart.sqrMagnitude;
                wall = health;
            }
        }

        // No wall there (a house in the way, a fence of something else): what stands nearest where they stopped.
        breachPoint = wall != null ? wall : HomeAssault.NearestBuilding(stopped);
        return breachPoint;
    }

    // The portal stands on a hole in the navmesh: a way that ends this close to the ward has reached it.
    private const float WardReached = 8f;

    private bool NearTheWard(Vector3 point)
    {
        Vector3 apart = point - ward.transform.position;
        apart.y = 0f;
        return apart.sqrMagnitude <= WardReached * WardReached;
    }

    // Whether the way from here to the ward is open: the navmesh's path reaches it, or ends beside it.
    private bool WayOpen(Vector3 from)
    {
        bandRoad ??= new NavMeshPath();
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, 4f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(ward.transform.position, out NavMeshHit end, 5f, NavMesh.AllAreas)
            || !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, bandRoad) || bandRoad.corners.Length == 0)
        {
            return false;
        }

        return bandRoad.status == NavMeshPathStatus.PathComplete || NearTheWard(bandRoad.corners[bandRoad.corners.Length - 1]);
    }

    private Vector3 BandMiddle()
    {
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (MonsterAI ai in hunters)
        {
            if (ai != null && ai.CurrentState != MonsterAI.State.Dead)
            {
                sum += ai.transform.position;
                count++;
            }
        }

        return count > 0 ? sum / count : waveLane >= 0 && waveLane < lanes.Count ? lanes[waveLane].Start : transform.position;
    }

    // ----- The portal fights back -----

    private void WardBolts()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (bolt != null && boltUntil > 0f && Time.time >= boltUntil)
        {
            bolt.enabled = false;
            boltUntil = -1f;
        }

        if (!IsActive || running == null || !running.ThreatensHome || ward == null || settings.WardBoltSeconds <= 0f || Time.time < nextBolt
            || HomePortal.Current == null)
        {
            return;
        }

        Vector3 portal = HomePortal.Current.transform.position;
        Damageable target = null;
        float best = settings.WardBoltRange * settings.WardBoltRange;
        foreach (Damageable attacker in attackers)
        {
            if (attacker == null || !attacker.IsAlive)
            {
                continue;
            }

            float distance = (attacker.transform.position - portal).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                target = attacker;
            }
        }

        if (target == null)
        {
            return;
        }

        nextBolt = Time.time + settings.WardBoltSeconds;
        Vector3 from = portal + Vector3.up * 4f;
        Vector3 to = target.transform.position + Vector3.up * 1.1f;
        float damage = settings.WardBoltDamage(GameSession.Here.WardLevel);
        target.ApplyDamage(new DamageInfo(ward.GetComponent<Combatant>(), null, damage, DamageType.Holy, false, to, (to - from).normalized, damage * 0.5f, HitTechnique.None));
        ShowBolt(from, to);
        AudioManager.Play(AudioManager.Sounds?.Thunder, to);
    }

    private void ShowBolt(Vector3 from, Vector3 to)
    {
        if (bolt == null)
        {
            var line = new GameObject("Ward Bolt");
            line.transform.SetParent(transform, false);
            bolt = line.AddComponent<LineRenderer>();
            bolt.positionCount = 6;
            bolt.widthMultiplier = 0.18f;
            bolt.numCapVertices = 2;
            bolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bolt.receiveShadows = false;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            bolt.material = new Material(shader) { color = new Color(0.75f, 0.95f, 1f, 1f) };
            bolt.startColor = bolt.endColor = new Color(0.8f, 0.95f, 1f, 1f);
        }

        // A jagged line, as a spark's.
        for (int i = 0; i < bolt.positionCount; i++)
        {
            float t = i / (bolt.positionCount - 1f);
            Vector3 point = Vector3.Lerp(from, to, t);
            if (i > 0 && i < bolt.positionCount - 1)
            {
                point += Random.insideUnitSphere * 0.6f;
            }

            bolt.SetPosition(i, point);
        }

        bolt.enabled = true;
        boltUntil = Time.time + BoltShownSeconds;
    }

    // The bolt's line has a material of its own, made here: it goes with the director (OnDestroy).
    private void ForgetBolt()
    {
        if (bolt != null && bolt.sharedMaterial != null)
        {
            Destroy(bolt.sharedMaterial);
        }
    }
}
