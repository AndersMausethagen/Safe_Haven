using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The actions a monster keeps for when it is hurt (Monster Attack › Below Health), each monster's own stats, and who does what: the Tusse
/// the one thief, the Troll Runt a thrower (answer 20, 2026-12-10), and lobs that land where they warn.
/// </summary>
public sealed class MonsterRoleTests
{
    [Test]
    public void BelowHealth_OnlyOnceHurtEnough()
    {
        var attack = ScriptableObject.CreateInstance<AttackDefinition>();
        var hardens = new MonsterAttack { attack = attack, kind = MonsterAttackKind.Howl, maximumRange = 30f, belowHealth = 0.5f };
        Assert.IsFalse(hardens.IsAvailable(2f, 10f, 0f, false, 0, 0, 0.8f), "Not while it is still mostly whole.");
        Assert.IsTrue(hardens.IsAvailable(2f, 10f, 0f, false, 0, 0, 0.4f), "Once it is down to half.");
        Object.DestroyImmediate(attack);
    }

    [Test]
    public void BelowHealth_SavedBeforeItExisted_IsAlways()
    {
        Assert.IsTrue(new MonsterAttack { belowHealth = 0f }.WhenHurt(1f), "An entry saved before the field reads 0: always.");
        Assert.IsTrue(new MonsterAttack { belowHealth = 1f }.WhenHurt(1f));
    }

    [Test]
    public void SelectAttack_SkipsAHurtOnlyActionWhileWhole()
    {
        var attack = ScriptableObject.CreateInstance<AttackDefinition>();
        var actions = new[]
        {
            new MonsterAttack { attack = attack, kind = MonsterAttackKind.Melee, maximumRange = 3f, priority = 1 },
            new MonsterAttack { attack = attack, kind = MonsterAttackKind.Howl, maximumRange = 30f, priority = 30, belowHealth = 0.5f },
        };
        var cooldowns = new float[2];
        Assert.AreEqual(0, MonsterAttacks.SelectAttack(actions, cooldowns, 2f, 1f, false, 0, 0, 0.9f));
        Assert.AreEqual(1, MonsterAttacks.SelectAttack(actions, cooldowns, 2f, 1f, false, 0, 0, 0.3f));
        Object.DestroyImmediate(attack);
    }

    // Review 2026-11-16: the Fossegrim and the Trollkjerring fought with the Moss Shaman's stats and the Berg-jutul with the Old
    // Moss Troll's, so their own assets (and the journal, which shows them) changed nothing in play.
    [Test]
    public void EveryMonster_FightsWithItsOwnStats()
    {
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:MonsterDefinition"))
        {
            var monster = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (monster.Prefab == null || monster.CombatStats == null || !monster.Prefab.TryGetComponent(out Combatant combatant))
            {
                continue;
            }

            Object used = new UnityEditor.SerializedObject(combatant).FindProperty("baseStats").objectReferenceValue;
            Assert.AreSame(monster.CombatStats, used, $"{monster.name}'s prefab fights with {(used != null ? used.name : "nothing")}");
        }
    }

    [Test]
    public void NoTwoMonsters_ShareAStatsAsset()
    {
        // Review 2026-11-17 (R9): the Tusse fought with the Small Moss Troll's stats, so a retune of one changed the other.
        var owners = new System.Collections.Generic.Dictionary<Object, string>();
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:MonsterDefinition"))
        {
            var monster = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (monster.CombatStats == null)
            {
                continue;
            }

            Assert.IsFalse(owners.TryGetValue(monster.CombatStats, out string other), $"{monster.name} and {other} share {monster.CombatStats.name}");
            owners[monster.CombatStats] = monster.name;
        }
    }

    // Answer 20 (2026-12-10, enemies-8): the Tusse and the Troll Runt stole the same way, and in Troll Valley about one roamer in four
    // was a thief. Theft is the hidden folk's: the Tusse is the one thief.
    [Test]
    public void OnlyTheTusse_Steals()
    {
        var thieves = new System.Collections.Generic.List<string>();
        int looked = 0;
        foreach (MonsterDefinition monster in AllMonsters())
        {
            looked++;
            if (monster.Thief)
            {
                thieves.Add(monster.name);
            }
        }

        Assert.Greater(looked, 1, "creatures looked at");
        CollectionAssert.AreEqual(new[] { "Tusse" }, thieves, "the thieves");
    }

    // ...and the Runt is the Valley's thrower instead: it stands off and lobs clods at where you stand, so a group of trolls has one to
    // pick off first.
    [Test]
    public void TheTrollRunt_PeltsFromAfar()
    {
        var runt = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Project/Data/Monsters/TrollRunt.asset");
        Assert.IsNotNull(runt, "Data/Monsters/TrollRunt");
        Assert.IsFalse(runt.Thief, "it throws now; the Tusse steals");
        Assert.IsTrue(CreatureRoles.IsSupport(runt), "a group's thrower");
        int lobs = 0;
        foreach (MonsterAttack action in runt.Attacks)
        {
            if (action != null && action.kind == MonsterAttackKind.Lob)
            {
                Assert.IsNotNull(action.attack, "the lob's blow");
                Assert.IsNotNull(action.projectilePrefab, "something seen in flight");
                lobs++;
            }
        }

        Assert.Greater(lobs, 0, "a lob");
    }

    // A lob strikes what stands in its ring when it lands, and its attack's Range is that ring's radius (LobStrike). A straight throw's
    // attack reused as a lob (the Dirt throw reaches 14 m, in an 8° cone) would hit outside the ring it shows, or fill a ring no dodge
    // leaves. Every lob strikes all round its ring, and one dodge from the ring's middle clears it.
    [Test]
    public void EveryLob_StrikesItsWholeRing_AndADodgeLeavesIt()
    {
        var movement = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerMovementSettings>("Assets/_Project/Data/Player/PlayerMovementSettings.asset");
        Assert.IsNotNull(movement, "Data/Player/PlayerMovementSettings");
        int lobs = 0;
        foreach (MonsterDefinition monster in AllMonsters())
        {
            foreach (MonsterAttack action in monster.Attacks)
            {
                if (action == null || action.kind != MonsterAttackKind.Lob)
                {
                    continue;
                }

                lobs++;
                Assert.IsNotNull(action.attack, $"{monster.name}: a lob with no blow");
                string what = $"{monster.name}'s {action.attack.name}";
                Assert.GreaterOrEqual(action.attack.Arc, 300f, $"{what} strikes all round its ring");
                Assert.Greater(action.attack.Range, 0f, $"{what} has a ring");
                Assert.Less(action.attack.Range, movement.DodgeDistance, $"{what}: its ring ({action.attack.Range} m) is one a dodge ({movement.DodgeDistance} m) leaves");
            }
        }

        Assert.Greater(lobs, 0, "lobs looked at");
    }

    // A lob leaves its thrower's raised hand: a small body's from just over its head, not out of the air a metre above it; a troll's
    // from no higher than it always did.
    [Test]
    public void ALob_LeavesTheThrowersOwnHand()
    {
        int heights = 0;
        for (float height = 0.6f; height <= 5f; height += 0.2f)
        {
            float hand = MonsterAttacks.LobHand(height);
            Assert.Greater(hand, Mathf.Min(height, MonsterAttacks.LobHandHeight - MonsterAttacks.LobOverHead), $"a {height:0.0} m body's hand, raised");
            Assert.LessOrEqual(hand, height + MonsterAttacks.LobOverHead + 1e-4f, $"not in the air over a {height:0.0} m body");
            Assert.LessOrEqual(hand, MonsterAttacks.LobHandHeight + 1e-4f, "never higher than a troll's");
            heights++;
        }

        Assert.AreEqual(MonsterAttacks.LobHandHeight, MonsterAttacks.LobHand(3.2f), 1e-4f, "a stone troll throws from where it always did");
        Assert.Greater(heights, 10, "heights tried");
    }

    private static System.Collections.Generic.IEnumerable<MonsterDefinition> AllMonsters()
    {
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:MonsterDefinition"))
        {
            var monster = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (monster != null)
            {
                yield return monster;
            }
        }
    }
}
