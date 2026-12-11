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
/// only from creatures not yet hunting that stand outside it and out of reach, and never inside an open way home's circle, lit or not;
/// creatures not yet hunting pick where to go outside its reach; and a kit a friend's game sends can be made here.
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
    public void ACamp_HidesWhoeverIsInItsCircle_OnlyFromCreaturesNotYetHuntingOutsideItAndOutOfReach_AndNeverInAnOpenWayHome()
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

            Vector3 centre = new Vector3(40f, 0f, 40f);
            campObject.transform.position = centre;
            monster.transform.position = centre + Vector3.left * 30f;
            prey.transform.position = centre + Vector3.right * 2f;
            Assert.IsTrue(Notices(), "no camp: seen");

            camp = campObject.AddComponent<FieldCamp>();
            Invoke(camp, "OnEnable");
            Assert.IsFalse(Notices(), "inside a camp's circle: hidden from one not yet hunting, far outside it");
            Assert.IsTrue(targeting.IsKeptOutByCamp(prey.transform.position), "and what it hears there it looks at from where it stands");

            hunting = true;
            Assert.IsTrue(Notices(), "one already hunting follows its prey in");
            hunting = false;

            prey.transform.position = centre + Vector3.right * (camp.Radius + 0.5f);
            Assert.IsTrue(Notices(), "outside the camp's own circle (in its light or not): seen");

            // One that stands in the circle (set down beside it, or walked in) sees whoever is there, however far across it.
            prey.transform.position = centre + Vector3.right * (camp.Radius - 0.5f);
            monster.transform.position = centre + Vector3.left * (camp.Radius - 0.5f);
            Assert.Greater(Vector3.Distance(prey.transform.position, monster.transform.position), camp.SeenWithin,
                "across the circle is out of the reach it sees within anyway, so only standing in the circle can make it see");
            Assert.IsTrue(Notices(), "a creature in the circle sees whoever is in it");
            Assert.IsFalse(targeting.IsKeptOutByCamp(prey.transform.position), "and goes to look at what it hears there");

            // Outside the circle but close enough to strike: no ambush on a creature in plain view.
            monster.transform.position = centre + Vector3.right * (camp.Radius + 1f);
            Assert.IsTrue(Notices(), "a creature just outside the edge, within reach of the one inside, sees them");
            monster.transform.position = centre + Vector3.right * (camp.Radius - 0.5f + camp.SeenWithin + 1f);
            Assert.IsFalse(Notices(), "one farther out than that doesn't");

            prey.transform.position = centre + Vector3.right * 2f;
            monster.transform.position = centre + Vector3.left * 30f;
            exit = exitObject.GetComponent<ExtractionPoint>();
            exitObject.transform.position = prey.transform.position;
            Invoke(exit, "Awake");
            Invoke(exit, "OnEnable");
            exitEnabled = true;
            Assert.IsFalse(exit.IsLit);
            Assert.IsTrue(Notices(), "a way home's circle is never hidden, lit or not (lit is each game's own: a friend's beacon is unlit in the host's)");

            var hold = (ExtractionHold)typeof(ExtractionPoint).GetField("hold", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(exit);
            hold.Light(30f);
            Assert.IsTrue(exit.IsLit);
            Assert.IsTrue(Notices(), "lit: its call is meant to bring the forest");

            exit.Close();
            Assert.AreEqual(ExtractionStatus.Closed, exit.Status);
            Assert.IsFalse(Notices(), "a way that has closed for good can't be held: the camp shelters there as anywhere");
            Assert.AreEqual(10, looks, "every look was made");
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
    public void CreaturesNotYetHunting_PickWhereToGoOutsideACampsReach_OnTheSideTheyComeFrom_AndACampThatDoesntKeepTheNightAwayChangesNothing()
    {
        var campObject = new GameObject("Forward Camp");
        FieldCamp camp = null;
        try
        {
            Vector3 centre = new Vector3(-60f, 2f, 25f);
            campObject.transform.position = centre;
            Vector3 inCircle = centre + new Vector3(1.5f, 0f, -2f);
            Assert.IsFalse(FieldCamp.KeepsAway(inCircle), "no camp: anywhere");
            Assert.AreEqual(inCircle, FieldCamp.KeptAwayFrom(inCircle, centre + Vector3.forward * 40f), "no camp: the point itself");

            camp = campObject.AddComponent<FieldCamp>();
            Invoke(camp, "OnEnable");
            float reach = camp.Radius + camp.SeenWithin;
            Vector3 nearEdge = centre + Vector3.back * (camp.Radius + camp.SeenWithin * 0.5f);
            Vector3 beyond = centre + Vector3.back * (reach + 0.5f);
            Assert.IsTrue(FieldCamp.KeepsAway(inCircle), "a wander spot, a round's stop or a roam's end in the circle is passed over");
            Assert.IsTrue(FieldCamp.KeepsAway(nearEdge), "and one within reach of the circle, where it would see whoever is inside");
            Assert.IsFalse(FieldCamp.KeepsAway(beyond), "beyond its reach: anywhere");
            Assert.AreEqual(beyond, FieldCamp.KeptAwayFrom(beyond, centre), "beyond its reach: the point itself");

            int sides = 0;
            foreach (Vector3 side in new[] { Vector3.forward, Vector3.right, Vector3.back, new Vector3(-1f, 0f, 1f).normalized })
            {
                Vector3 from = centre + side * 40f;
                Vector3 outside = FieldCamp.KeptAwayFrom(inCircle, from);
                Assert.IsFalse(FieldCamp.KeepsAway(outside), $"sent into the circle from {side}: it waits outside the reach");
                Vector3 offset = outside - centre;
                offset.y = 0f;
                Assert.Greater(offset.magnitude, reach, "beyond the reach, not on it");
                Assert.Greater(Vector3.Dot(offset.normalized, side), 0.99f, $"on the side it comes from ({side}), not across the camp");
                Assert.AreEqual(inCircle.y, outside.y, 1e-4f, "at the point's height, for the caller to find the ground");
                sides++;
            }

            Assert.Greater(sides, 0, "sides were checked");

            var data = new SerializedObject(camp);
            data.FindProperty("keepsTheNightAway").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
            Assert.IsFalse(FieldCamp.KeepsAway(inCircle), "Keeps The Night Away off: the camp only heals and lights, as before");
            Assert.IsFalse(FieldCamp.Shelters(inCircle), "and hides no one");
            Assert.IsFalse(FieldCamp.HidesFrom(inCircle, centre + Vector3.forward * 40f), "from anyone");
        }
        finally
        {
            if (camp != null)
            {
                Invoke(camp, "OnDisable");
            }

            Object.DestroyImmediate(campObject);
        }
    }

    [Test]
    public void ACampNeverHidesSomeoneFromACreatureTheirSwingCouldReach()
    {
        // A swing reaches its Range past a step of its Lunge; casts (a staff's bolt), weapon arts' dashes and throws, and bows are
        // openers from afar, as from any cover, and are left out.
        float longestSwing = 0f;
        int swings = 0;
        foreach (WeaponDefinition weapon in All<WeaponDefinition>("t:WeaponDefinition"))
        {
            if (weapon.IsBow || weapon.IsFishingRod)
            {
                continue;
            }

            var attacks = new List<AttackDefinition>(weapon.Combo)
            {
                weapon.BasicAttack, weapon.HeavyAttack, weapon.CounterAttack, weapon.RushAttack, weapon.BackstepAttack,
                weapon.OwnGuardCounter, weapon.HeavyFollowUp, weapon.ChargedAttack,
            };
            foreach (AttackDefinition attack in attacks)
            {
                if (attack != null && attack.CastProjectile == null)
                {
                    longestSwing = Mathf.Max(longestSwing, attack.Range + attack.Lunge);
                    swings++;
                }
            }
        }

        int camps = 0;
        foreach (ItemDefinition kit in Kits())
        {
            FieldCamp camp = kit.PlacesInRaid.GetComponentInChildren<FieldCamp>(true);
            if (camp != null)
            {
                Assert.Greater(camp.SeenWithin, longestSwing,
                    $"{kit.name}: a creature a swing from inside the camp can reach sees whoever is there, so a camp is no ambush in plain view");
                camps++;
            }
        }

        Assert.Greater(swings, 0, "the weapons' swings were read");
        Assert.Greater(camps, 0, "a camp kit was checked");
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
