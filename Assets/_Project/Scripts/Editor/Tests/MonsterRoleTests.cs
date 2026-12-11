using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The actions a monster keeps for when it is hurt (Monster Attack › Below Health), each monster's own stats, and who does what: the Tusse
/// the one thief, the Troll Runt a thrower (answer 20, 2026-12-10) whose clod spares the first raid and whose dirt can't keep a player
/// slowed, and lobs that land where they warn.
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

    // The Runt roams the Misty Woods too (MistyWoods_Roamers, which Guardians Hollow shares): the first raid. Its clod waits for tier II,
    // where Troll Valley starts, so the first raid doesn't get groups of lobbers (the user's "fewer ranged at tier I", enemies-6): a
    // first-raid runt throws only dirt, one to a roaming group, and every Valley runt lobs.
    [Test]
    public void TheRunts_Clod_SparesTheFirstRaid()
    {
        var runt = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Project/Data/Monsters/TrollRunt.asset");
        var roamers = UnityEditor.AssetDatabase.LoadAssetAtPath<SpawnTable>("Assets/_Project/Data/Raids/SpawnTables/MistyWoods_Roamers.asset");
        var woods = UnityEditor.AssetDatabase.LoadAssetAtPath<RaidDefinition>("Assets/_Project/Data/Raids/MistyWoods.asset");
        var valley = UnityEditor.AssetDatabase.LoadAssetAtPath<RaidDefinition>("Assets/_Project/Data/Raids/TrollValley.asset");
        Assert.IsNotNull(runt, "Data/Monsters/TrollRunt");
        Assert.IsNotNull(roamers, "Data/Raids/SpawnTables/MistyWoods_Roamers");
        Assert.IsNotNull(woods, "Data/Raids/MistyWoods");
        Assert.IsNotNull(valley, "Data/Raids/TrollValley");
        Assert.IsNotNull(woods.LowestDifficulty, "the Misty Woods' first tier");
        Assert.IsNotNull(valley.LowestDifficulty, "Troll Valley's first tier");
        int firstTier = woods.LowestDifficulty.tier;
        int valleyTier = valley.LowestDifficulty.tier;

        int roaming = 0;
        foreach (SpawnTable.Entry entry in roamers.Entries)
        {
            if (entry.prefab != null && entry.prefab.TryGetComponent(out MonsterAI ai) && ai.Definition == runt && entry.AppearsAt(firstTier))
            {
                Assert.AreEqual(1, entry.maxPerGroup, "a first-raid runt comes one to a roaming group (Max Per Group 1; 0 is no limit)");
                roaming++;
            }
        }

        int lobs = 0;
        foreach (MonsterAttack action in runt.Attacks)
        {
            if (action != null && action.kind == MonsterAttackKind.Lob)
            {
                Assert.IsFalse(action.KnownAt(firstTier), $"no clods in the first raid (tier {firstTier}): From Tier {action.fromTier}");
                Assert.IsTrue(action.KnownAt(valleyTier), $"every Troll Valley runt lobs (tier {valleyTier}): From Tier {action.fromTier}");
                lobs++;
            }
        }

        Assert.Greater(roaming, 0, "the runt roams the first raid");
        Assert.Greater(lobs, 0, "lobs looked at");
    }

    // Dirt leaves Grit, a slow. Runts throw it on every cooldown and come three to a Valley group: while Grit restarted on each hit and
    // could take hold again the moment it ended, a group kept a player slowed all the time, and "keep moving" (the clod's counter) got
    // harder the more runts there were. However many throw, a slow from the runt holds a player at most half the time, and a lone
    // runt's every hit still takes hold (Status Effect › Refreshes, Rest Seconds).
    [Test]
    public void AGroupOfRunts_CantKeepYouGritted()
    {
        var runt = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterDefinition>("Assets/_Project/Data/Monsters/TrollRunt.asset");
        Assert.IsNotNull(runt, "Data/Monsters/TrollRunt");
        int slows = 0;
        foreach (MonsterAttack action in runt.Attacks)
        {
            StatusEffectDefinition status = action != null && action.attack != null ? action.attack.AppliesStatus : null;
            if (status == null || status.MoveSpeed >= 1f || !MonsterAttacks.IsRanged(action.kind))
            {
                continue;
            }

            slows++;
            string what = $"{status.name} from the runt's {action.attack.name}";
            Assert.Greater(action.cooldown, 0f, $"{what}: a cooldown");
            SlowedShare(status, action.cooldown, 1, out int refused);
            Assert.AreEqual(0, refused, $"{what}: a lone runt's every hit takes hold (Rest Seconds {status.RestSeconds} no more than its " +
                                        $"cooldown {action.cooldown} less Grit's {status.Seconds} s)");
            for (int throwers = 2; throwers <= 6; throwers++)
            {
                float share = SlowedShare(status, action.cooldown, throwers, out _);
                Assert.LessOrEqual(share, 0.5f, $"{what}: {throwers} runts keep a player slowed {share:P0} of the time");
            }
        }

        Assert.Greater(slows, 0, "slows the runt throws");
    }

    // The share of the time a slow holds a player that <paramref name="throwers"/> creatures hit, each once every <paramref name="cooldown"/>
    // seconds, spread evenly over it, with every hit landing (the worst case), by StatusTiming's rules as StatusEffects carries them out.
    // Refused: hits that found it resting and didn't take hold.
    private static float SlowedShare(StatusEffectDefinition status, float cooldown, int throwers, out int refused)
    {
        const int Rounds = 20;
        float span = cooldown * Rounds;
        var hits = new System.Collections.Generic.List<float>(throwers * Rounds);
        for (int thrower = 0; thrower < throwers; thrower++)
        {
            for (int round = 0; round < Rounds; round++)
            {
                hits.Add(cooldown * round + cooldown * thrower / throwers);
            }
        }

        hits.Sort();
        refused = 0;
        bool atWork = false;
        float startedAt = 0f;
        float endsAt = 0f;
        float restUntil = float.NegativeInfinity;
        float held = 0f;
        foreach (float now in hits)
        {
            if (atWork && now >= endsAt)
            {
                held += endsAt - startedAt;
                restUntil = StatusTiming.RestUntil(status, endsAt);
                atWork = false;
            }

            if (atWork)
            {
                endsAt = StatusTiming.EndsAt(status, true, endsAt, now);
            }
            else if (StatusTiming.MayTakeHold(now, restUntil))
            {
                atWork = true;
                startedAt = now;
                endsAt = StatusTiming.EndsAt(status, false, 0f, now);
            }
            else
            {
                refused++;
            }
        }

        if (atWork)
        {
            held += Mathf.Min(endsAt, span) - startedAt;
        }

        return held / span;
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
