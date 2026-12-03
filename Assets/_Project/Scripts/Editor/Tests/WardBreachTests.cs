using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Ward breaches after the first: their pacing, their cost and what they can never take away.</summary>
public sealed class WardBreachTests
{
    [Test]
    public void TheBreaches_ComeInOrder_AndTheLastComesBackStronger()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        Assert.GreaterOrEqual(settings.Breaches.Count, 2);
        int last = settings.Breaches.Count - 1;
        Assert.AreEqual(settings.Breaches[0], settings.For(0));
        Assert.IsFalse(settings.For(0).ThreatensHome, "the first stays scripted and forgiving (GDD §6.6)");
        Assert.AreEqual(settings.Breaches[last], settings.For(last + 5));
        Assert.AreEqual(1f, settings.Strength(last), 0.001f);
        Assert.Greater(settings.Strength(last + 1), settings.Strength(last));
    }

    [Test]
    public void EveryLaterBreach_HasWavesLanesAndAWayToLose()
    {
        Assert.IsNotNull(WardBreachSettings.Current.WardAnchor);
        var health = new SerializedObject(WardBreachSettings.Current.WardAnchor);
        Assert.IsFalse(health.FindProperty("destroyOnDeath").boolValue);
        foreach (WardBreachDefinition breach in WardBreachSettings.Current.Breaches.Skip(1))
        {
            Assert.IsTrue(breach.ThreatensHome, breach.name);
            Assert.Greater(breach.LaneCount, 1, breach.name);
            Assert.Greater(breach.WaveCount, 1, breach.name);
            Assert.Greater(breach.Reward.Count + breach.RewardItems.Count, 0, $"{breach.name} gives something (essence or things)");
            for (int wave = 0; wave < breach.WaveCount; wave++)
            {
                Assert.IsNotEmpty(breach.Roster(wave), $"{breach.name} wave {wave}");
                Assert.IsTrue(breach.Roster(wave).All(enemy => enemy != null && enemy.GetComponent<MonsterAI>() != null), $"{breach.name} wave {wave}");
            }
        }
    }

    [Test]
    public void AGentleBreach_HasOneWaveOfItsOneEnemy()
    {
        WardBreachDefinition first = WardBreachSettings.Current.For(0);
        Assert.AreEqual(1, first.WaveCount);
        Assert.AreEqual(first.EnemyCount, first.Roster(0).Count);
        Assert.IsTrue(first.Roster(0).All(enemy => enemy == first.EnemyPrefab));
    }

    [Test]
    public void WinningABreach_SetsTheNextOneRaidsAway()
    {
        var settlement = new SettlementState();
        settlement.RecordExtraction();
        settlement.WarnOfBreach();
        Assert.AreEqual(1, settlement.BreachPendingSince);
        settlement.WinBreach(3);
        Assert.AreEqual(BreachStatus.Won, settlement.Breach);
        Assert.AreEqual(1, settlement.BreachesWon);
        Assert.AreEqual(4, settlement.NextBreachAt);
    }

    [Test]
    public void LosingABreach_StrainsTheWardForAWhile_AndLeavesItToTryAgain()
    {
        var settlement = new SettlementState();
        settlement.WarnOfBreach();
        settlement.LoseBreach(2);
        Assert.AreEqual(BreachStatus.Pending, settlement.Breach);
        Assert.AreEqual(0, settlement.BreachesWon);
        Assert.AreEqual(2, settlement.WardStrain);
        settlement.RecordExtraction();
        Assert.AreEqual(1, settlement.WardStrain);
        settlement.RecordExtraction();
        settlement.RecordExtraction();
        Assert.AreEqual(0, settlement.WardStrain, "no downward spiral: it mends by itself (GDD §6.9)");
    }

    [Test]
    public void ASaveFromBeforeThereWereSeveral_CountsTheFirstBreachAsWon()
    {
        var settlement = new SettlementState();
        settlement.Restore(true, 0, 5, BreachStatus.Won, 0, 0f);
        settlement.RestoreBreaches(0, 8, 0, 0);
        Assert.AreEqual(1, settlement.BreachesWon);
        Assert.AreEqual(8, settlement.NextBreachAt);
    }

    [Test]
    public void Repairs_CostAShareOfTheDamage_AndNeverNothing()
    {
        Assert.AreEqual(6, BuildingRepairs.Share(20, 1f, 0.3f));
        Assert.AreEqual(3, BuildingRepairs.Share(20, 0.5f, 0.3f));
        Assert.AreEqual(1, BuildingRepairs.Share(20, 0.01f, 0.3f), "any damage costs something");
        Assert.AreEqual(0, BuildingRepairs.Share(0, 1f, 0.3f));
        Assert.AreEqual(0, BuildingRepairs.Share(20, 0f, 0.3f));
    }

    [TestCase(0f, 10f, "north")]
    [TestCase(10f, 0f, "east")]
    [TestCase(0f, -10f, "south")]
    [TestCase(-10f, 0f, "west")]
    [TestCase(10f, 10f, "north-east")]
    [TestCase(-10f, -10f, "south-west")]
    public void Lanes_AreNamedByTheCompass(float x, float z, string expected)
    {
        Assert.AreEqual(expected, BreachLanes.Compass(Vector3.zero, new Vector3(x, 0f, z)));
    }

    [Test]
    public void Lanes_ReadAsOnePhrase_WithoutRepeating()
    {
        BreachLane Lane(string direction) => new BreachLane(Vector3.zero, new Vector3[0], direction);
        Assert.AreEqual("", BreachLanes.Describe(new BreachLane[0]));
        Assert.AreEqual("the north", BreachLanes.Describe(new[] { Lane("north") }));
        Assert.AreEqual("the north and the east", BreachLanes.Describe(new[] { Lane("north"), Lane("east"), Lane("north") }));
        Assert.AreEqual("the north, the east and the south", BreachLanes.Describe(new[] { Lane("north"), Lane("east"), Lane("south") }));
    }

    [Test]
    public void ABuilding_BreaksButIsNeverLost()
    {
        var palisade = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Structures/Palisade.prefab");
        GameObject wall = Object.Instantiate(palisade);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        BuildingObject building = wall.GetComponent<BuildingObject>();
        Assert.IsNotNull(building, "the palisade is a building");
        try
        {
            var health = wall.GetComponent<Damageable>();
            typeof(Damageable).GetMethod("Awake", flags)?.Invoke(health, null);
            health.Heal(health.MaxHealth);
            // The floor comes from the building itself as it is enabled in a scene (BuildingObject), as in play: not set here.
            typeof(BuildingObject).GetMethod("OnEnable", flags).Invoke(building, null);
            health.ApplyDamage(new DamageInfo(null, null, 1000000f, DamageType.Physical, false, Vector3.zero, Vector3.up));
            Assert.IsTrue(health.IsAlive);
            Assert.IsTrue(health.IsBroken);
            Assert.AreEqual(1f, health.CurrentHealth, 0.001f);
            health.ApplyDamage(new DamageInfo(null, null, 1000000f, DamageType.Physical, false, Vector3.zero, Vector3.up));
            Assert.IsTrue(health.IsAlive, "a second hit changes nothing");
            health.Heal(health.MaxHealth);
            Assert.IsFalse(health.IsBroken);
        }
        finally
        {
            typeof(BuildingObject).GetMethod("OnDisable", flags).Invoke(building, null);
            Object.DestroyImmediate(wall);
        }
    }

    [Test]
    public void ABrokenBuilding_IsNoLongerSomethingToStrike()
    {
        // Worn to its floor a building is broken (nothing the player built is destroyed): creatures kept hitting it at 0 health (the
        // user, 2026-11-29). Whole, it is a target as before; broken, none.
        var wall = new GameObject("Broken Wall");
        try
        {
            Damageable health = wall.AddComponent<Damageable>();
            // Its health as a building's stands and falls (no stats here, so set as they would leave it).
            var current = typeof(Damageable).GetField("currentHealth", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            health.HealthFloor = 1f;
            current.SetValue(health, 40f);
            Assert.IsFalse(health.IsBroken);
            current.SetValue(health, 1f);
            Assert.IsTrue(health.IsBroken, "worn to its floor");
            Assert.IsFalse(new MonsterTargeting().CanTarget(health), "a broken building is let go");
        }
        finally
        {
            Object.DestroyImmediate(wall);
        }
    }

    // The user, 2026-12-02: breach attackers at the walls, "and I have no way to damage them from inside the walls". The Haven's own wall
    // pieces don't stop a defender's blow (struck between the stakes); they still stop the attackers'.
    [Test]
    public void ADefendersBlow_ReachesOverTheHavensOwnWall_ButAnAttackersDoesNot()
    {
        var palisade = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Project/Data/Buildings/Palisade.asset");
        Assert.IsTrue(palisade.PlaceInLines, "the canary: a wall piece");
        var wall = (GameObject)PrefabUtility.InstantiatePrefab(palisade.Prefab);
        var attack = ScriptableObject.CreateInstance<AttackDefinition>();
        GameObject defender = null, attacker = null;
        try
        {
            wall.transform.position = new Vector3(500f, 0f, 500f);
            Physics.SyncTransforms();
            Bounds bounds = wall.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).Select(c => c.bounds)
                .Aggregate((a, b) => { a.Encapsulate(b); return a; });
            // Across its thin side, one either side of it, at body height's feet.
            Vector3 across = bounds.size.x < bounds.size.z ? Vector3.right : Vector3.forward;
            float half = Vector3.Dot(bounds.extents, across) + 0.7f;
            Vector3 inside = bounds.center - across * half, outside = bounds.center + across * half;
            inside.y = outside.y = bounds.min.y;
            defender = Body("Defender", Faction.Player, inside);
            attacker = Body("Attacker", Faction.Enemy, outside);
            var shape = new SerializedObject(attack);
            shape.FindProperty("range").floatValue = half * 2f + 0.6f;
            shape.FindProperty("arc").floatValue = 60f;
            shape.ApplyModifiedPropertiesWithoutUndo();
            Physics.SyncTransforms();

            var hits = new System.Collections.Generic.List<HitDetector.Hit>();
            HitDetector.FindTargets(inside, across, attack, Faction.Player, Physics.DefaultRaycastLayers, hits);
            Assert.IsTrue(hits.Any(h => ReferenceEquals(h.Target, attacker.GetComponent<Damageable>())), "the defender reaches over their own wall");
            HitDetector.FindTargets(outside, -across, attack, Faction.Enemy, Physics.DefaultRaycastLayers, hits);
            Assert.IsFalse(hits.Any(h => ReferenceEquals(h.Target, defender.GetComponent<Damageable>())), "the wall stops the attacker's blow");
        }
        finally
        {
            Object.DestroyImmediate(wall);
            Object.DestroyImmediate(attack);
            if (defender != null) Object.DestroyImmediate(defender);
            if (attacker != null) Object.DestroyImmediate(attacker);
        }
    }

    // 2026-12-03: behind the walls was safe from everything. Every wave of a breach that threatens the home brings a shooter, and a shot
    // that a wall would stop is thrown over it (MonsterAttacks.ThrowsOverWall), only when the wall stands on the line.
    [Test]
    public void EveryWaveThatThreatensTheHome_BringsAShooter()
    {
        foreach (WardBreachDefinition breach in WardBreachSettings.Current.Breaches.Where(b => b != null && b.ThreatensHome))
        {
            for (int wave = 0; wave < breach.WaveCount; wave++)
            {
                Assert.IsTrue(breach.Roster(wave, 0).Any(prefab => prefab != null && prefab.TryGetComponent(out MonsterAI ai) && ai.Shoots),
                    $"{breach.name} wave {wave + 1} has someone to throw over the walls");
            }
        }
    }

    // 2026-12-03: paths are laid in lines as walls are, and a band's breach point could be a stone path.
    [Test]
    public void APath_IsNoWall_ButAPalisadeAndAFenceAre()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var paths = content.Buildings.Where(b => b != null && b.IsPath).ToList();
        Assert.IsNotEmpty(paths, "the canary: the Haven has paths");
        foreach (BuildingDefinition path in paths)
        {
            Assert.IsFalse(HavenWalls.IsWall(path), $"{path.name} is a path, not a wall");
        }

        Assert.IsTrue(HavenWalls.IsWall(AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Project/Data/Buildings/Palisade.asset")));
        Assert.IsTrue(content.Buildings.Any(b => b != null && b.IsGate && HavenWalls.IsWall(b)), "a gate is part of the walls");
    }

    [Test]
    public void AWallOnTheLine_IsSeen_AndOnlyThen()
    {
        var palisade = AssetDatabase.LoadAssetAtPath<BuildingDefinition>("Assets/_Project/Data/Buildings/Palisade.asset");
        var wall = (GameObject)PrefabUtility.InstantiatePrefab(palisade.Prefab);
        try
        {
            wall.transform.position = new Vector3(500f, 0f, 500f);
            Physics.SyncTransforms();
            Bounds bounds = wall.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).Select(c => c.bounds)
                .Aggregate((a, b) => { a.Encapsulate(b); return a; });
            Vector3 across = bounds.size.x < bounds.size.z ? Vector3.right : Vector3.forward;
            Vector3 along = Vector3.Cross(Vector3.up, across);
            float half = Vector3.Dot(bounds.extents, across) + 3f;
            Vector3 middle = new Vector3(bounds.center.x, bounds.min.y + 1f, bounds.center.z);
            Assert.IsTrue(HavenWalls.IsWall(wall.GetComponentInChildren<Collider>()), "a palisade piece is one of the Haven's walls");
            Assert.IsTrue(HavenWalls.StandsBetween(middle - across * half, middle + across * half), "across it: the wall is on the line");
            Vector3 beside = middle + along * (Vector3.Dot(bounds.extents, along) + 4f);
            Assert.IsFalse(HavenWalls.StandsBetween(beside - across * half, beside + across * half), "past its end: nothing in the way");
        }
        finally
        {
            Object.DestroyImmediate(wall);
        }
    }

    private static GameObject Body(string name, Faction faction, Vector3 at)
    {
        var body = new GameObject(name);
        body.transform.position = at;
        var capsule = body.AddComponent<CapsuleCollider>();
        capsule.center = Vector3.up;
        capsule.height = 1.8f;
        capsule.radius = 0.3f;
        var side = new SerializedObject(body.AddComponent<Combatant>());
        side.FindProperty("faction").enumValueIndex = (int)faction;
        side.ApplyModifiedPropertiesWithoutUndo();
        body.AddComponent<Damageable>();
        return body;
    }

    // The portal fights back harder as the ward is raised (WardBreachSettings › The portal fights back).
    [Test]
    public void TheWardsBolts_StrikeHarderWithTheWardsLevel()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        Assert.Greater(settings.WardBoltSeconds, 0f, "the portal fights back");
        Assert.Greater(settings.WardBoltDamage(0), 0f);
        Assert.Greater(settings.WardBoltDamage(3), settings.WardBoltDamage(0), "a raised ward strikes harder");
        Assert.Greater(settings.GatherSeconds, 0f, "a band gathers before it comes on");
    }
}
