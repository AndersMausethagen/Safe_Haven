using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Field kits (the user, 2026-12-10, answer 24; Docs/GameplaySystemsAnalysis_2026-12-10.md gap3-1, gap3-2, gap3-3): a kit that opens a
/// way home is refused on every boss's ground while a camp is welcome there; a camp keeps the night away only inside its own circle,
/// only from creatures not yet hunting, and never inside a lit way home's circle; and a kit a friend's game sends can be made here.
/// </summary>
public sealed class FieldKitTests
{
    private static IEnumerable<T> All<T>(string filter) where T : Object =>
        AssetDatabase.FindAssets(filter, new[] { "Assets/_Project/Data" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid))).Where(asset => asset != null);

    private static List<ItemDefinition> Kits() => All<ItemDefinition>("t:ItemDefinition").Where(item => item.PlacesInRaid != null).ToList();

    private static void Invoke(object target, string method) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(target, null);

    [Test]
    public void AWayHome_IsRefusedOnEveryBossGround_AndACampIsWelcomeThere()
    {
        List<RaidDefinition> raids = All<RaidDefinition>("t:RaidDefinition").ToList();
        int waysHomeRefused = 0;
        int campsOnBossGround = 0;
        int onExpeditions = 0;
        foreach (ItemDefinition kit in Kits())
        {
            Assert.IsNotNull(FieldKits.Refusal(kit, false, false), $"{kit.name} is refused at home");
            foreach (RaidDefinition raid in raids)
            {
                string refusal = FieldKits.Refusal(kit, true, raid.IsEncounter);
                if (raid.IsEncounter && FieldKits.OpensAWayHome(kit))
                {
                    Assert.IsNotNull(refusal, $"{kit.name} opens a way home: refused in {raid.name}, a boss's ground");
                    waysHomeRefused++;
                }
                else
                {
                    Assert.IsNull(refusal, $"{kit.name} may be set down in {raid.name}");
                    if (raid.IsEncounter)
                    {
                        campsOnBossGround++;
                    }
                    else
                    {
                        onExpeditions++;
                    }
                }
            }
        }

        Assert.Greater(waysHomeRefused, 0, "a kit that opens a way home was checked on a boss's ground");
        Assert.Greater(campsOnBossGround, 0, "a kit that doesn't (a camp) was checked on a boss's ground");
        Assert.Greater(onExpeditions, 0, "kits were checked on expeditions");
    }

    [Test]
    public void ACamp_HidesWhoeverIsInItsCircle_OnlyFromCreaturesNotYetHunting_AndNeverInALitWayHome()
    {
        var monster = new GameObject("Wolf");
        var prey = new GameObject("Player side", typeof(CapsuleCollider));
        var campObject = new GameObject("Forward Camp");
        var exitObject = new GameObject("Way Home", typeof(Interactable), typeof(ExtractionPoint));
        var definition = ScriptableObject.CreateInstance<MonsterDefinition>();
        FieldCamp camp = null;
        ExtractionPoint exit = null;
        bool exitEnabled = false;
        try
        {
            var sideData = new SerializedObject(monster.AddComponent<Combatant>());
            sideData.FindProperty("faction").enumValueIndex = (int)Faction.Enemy;
            sideData.ApplyModifiedPropertiesWithoutUndo();
            var preyData = new SerializedObject(prey.AddComponent<Combatant>());
            preyData.FindProperty("faction").enumValueIndex = (int)Faction.Player;
            preyData.ApplyModifiedPropertiesWithoutUndo();
            Damageable health = prey.AddComponent<Damageable>();
            Collider body = prey.GetComponent<Collider>();

            var targeting = new MonsterTargeting();
            targeting.Bind(monster.transform, definition, monster.GetComponent<Combatant>(), null, null, default);
            bool hunting = false;
            targeting.HuntsAlready = () => hunting;
            int looks = 0;
            bool Notices()
            {
                looks++;
                return targeting.IsSenseCandidate(health, body, prey.transform.position, false);
            }

            campObject.transform.position = new Vector3(40f, 0f, 40f);
            prey.transform.position = campObject.transform.position + Vector3.right * 2f;
            Assert.IsTrue(Notices(), "no camp: seen");

            camp = campObject.AddComponent<FieldCamp>();
            Invoke(camp, "OnEnable");
            Assert.IsFalse(Notices(), "inside a camp's circle: hidden from one not yet hunting");
            Assert.IsTrue(targeting.IsKeptOutByCamp(prey.transform.position), "and what it hears there it looks at from where it stands");

            hunting = true;
            Assert.IsTrue(Notices(), "one already hunting follows its prey in");
            hunting = false;

            prey.transform.position = campObject.transform.position + Vector3.right * (camp.Radius + 0.5f);
            Assert.IsTrue(Notices(), "outside the camp's own circle (in its light or not): seen");

            prey.transform.position = campObject.transform.position + Vector3.right * 2f;
            exit = exitObject.GetComponent<ExtractionPoint>();
            exitObject.transform.position = prey.transform.position;
            Invoke(exit, "Awake");
            Invoke(exit, "OnEnable");
            exitEnabled = true;
            Assert.IsFalse(Notices(), "a way home not lit changes nothing");

            var hold = (ExtractionHold)typeof(ExtractionPoint).GetField("hold", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(exit);
            hold.Light(30f);
            Assert.IsTrue(exit.IsLit);
            Assert.IsTrue(Notices(), "a lit way home's circle is never hidden: its call is meant to bring the forest");
            Assert.AreEqual(6, looks, "every look was made");
        }
        finally
        {
            if (exitEnabled)
            {
                Invoke(exit, "OnDisable");
            }

            if (camp != null)
            {
                Invoke(camp, "OnDisable");
            }

            Object.DestroyImmediate(monster);
            Object.DestroyImmediate(prey);
            Object.DestroyImmediate(campObject);
            Object.DestroyImmediate(exitObject);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void AFriendsKit_CanBeMadeHereByItsId_AndACampArrivingLateHasBurntThatLong()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        Assert.IsNotNull(content);
        int camps = 0;
        int others = 0;
        foreach (ItemDefinition kit in Kits())
        {
            Assert.AreSame(kit, content.FindItem(kit.Id), $"{kit.name} is found by its id, so a friend's game can make it (CoopKits)");
            FieldCamp camp = kit.PlacesInRaid.GetComponentInChildren<FieldCamp>(true);
            if (camp != null)
            {
                Assert.IsTrue(FieldKits.StillStands(kit, camp.Seconds - 1f), $"{kit.name}: a camp told of late still burns");
                Assert.IsFalse(FieldKits.StillStands(kit, camp.Seconds), $"{kit.name}: one burnt out by then is not made");
                camps++;
            }
            else
            {
                Assert.IsTrue(FieldKits.StillStands(kit, 3600f), $"{kit.name}: a way home lasts the raid");
                others++;
            }
        }

        Assert.Greater(camps, 0, "a camp kit was checked");
        Assert.Greater(others, 0, "a kit that isn't a camp was checked");
    }
}
