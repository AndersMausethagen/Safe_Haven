using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// The Haven's oaths (Docs/HavenOaths_2026-12-08.md): the eight oaths, two a rank from Homestead to Haven, their buildings (stand-in models
/// put together from the Haven's own pieces until LocalSpawn makes theirs), the Barrow Horn and Briar Seed, the briar statuses, the Norns'
/// fates, the Mead Hall's sagas, the First Keeper, Resources/OathSettings, and the ranks' oaths and the appraiser in HavenSettings.
/// Safe to run again: everything is found by path and set anew.
/// unity command script run --file AgentScripts/BuildHavenOaths.cs --entry BuildHavenOaths.All
/// </summary>
public static class BuildHavenOaths
{
    private const string Folder = "Assets/_Project/Data/Settlement/Oaths/";
    private const string BuildingFolder = "Assets/_Project/Data/Buildings/";
    private const string Models = "Assets/_Project/Art/Haven/Models/";
    private const string Icons = "Assets/_Project/Art/Haven/Icons/";
    private const string Structures = "Assets/_Project/Art/Haven/Structures/";
    private const string Effects = "Assets/_Project/Art/Effects/Skills/Prefabs/";
    private const string Sounds = "Assets/_Project/Audio/Sounds/Library/";

    public static string All()
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
        {
            return "The open scene has unsaved changes. Nothing done.";
        }

        EnsureFolder(Folder.TrimEnd('/'));
        EnsureFolder(Folder + "Fates");
        EnsureFolder(Folder + "Sagas");
        var log = new List<string>();

        StatusEffectDefinition snare = Status("BriarSnare", "briar_snare", "Briar Snare", "Thorns hold it fast, and it bleeds.", 2.5f, 4f);
        StatusEffectDefinition thornbind = Status("Thornbind", "thornbind", "Thornbind", "A ring of thorns holds it, and it bleeds.", 5f, 3f);
        ItemDefinition horn = Item("BarrowHorn", "barrow_horn", "Barrow Horn",
            "Blown out in the woods, it calls an ancestor from the Barrow to fight beside you a while. The Barrow puts one in your bag as each raid begins.",
            "Data/Items/Trophies/MossTrollTusk.asset", 0.5f, 1);
        ItemDefinition seed = Item("BriarSeed", "briar_seed", "Briar Seed",
            "Thrown down, it bursts into a ring of thorns round you that holds everything in it. The briar grove grows them while you are away.",
            "Data/Items/PouchOfWildSeed.asset", 0.2f, 10);
        log.Add("statuses and items");

        List<RaidModifierDefinition> fates = Fates();
        List<SagaDefinition> sagas = Sagas();
        ResidentDefinition keeper = FirstKeeper();
        log.Add($"{fates.Count} fates, {sagas.Count} sagas");

        // The buildings: what each costs and how it looks, before its oath points at it.
        BuildingDefinition dovecote = Building("Dovecote", "Dovecote", "A tower of homing doves. On a raid, a dove takes a find home for you.", 31, 8f, 10,
            Cost(("OakPlank", 10), ("StoneBlock", 4), ("Sticks", 10), ("NettleCord", 4)),
            Level("Second Loft", "Two doves a raid.", 8f, Cost(("HardwoodPlank", 8), ("CopperIngot", 2))),
            t => { Piece(t, "Watch Post/Watch Post", Vector3.zero, 0f, 0.8f); Piece(t, "Hay Bales/Hay Bales", new Vector3(1.4f, 0f, 0.6f), 30f, 0.6f); });
        BuildingDefinition seekers = Building("SeekersLodge", "Seekers' Lodge", "Where the seekers wait. When you fall out there, they go looking and bring part of it home.", 32, 8f, 10,
            Cost(("OakPlank", 12), ("RoughHide", 4), ("NettleCord", 4)),
            Level("Hardier Seekers", "They find half of what a fall took.", 8f, Cost(("HardwoodPlank", 8), ("CuredLeather", 4))),
            t => { Piece(t, "Hut/Hut", Vector3.zero, 0f, 0.9f); Piece(t, "Signpost/Signpost", new Vector3(1.8f, 0f, 1.2f), 20f, 1f); Piece(t, "Lantern Post/Lantern Post", new Vector3(-1.8f, 0f, 1.2f), 0f, 1f); });
        BuildingDefinition ring = Building("SparringRing", "Sparring Ring", "A straw warrior and a rack of practice arms. Your people drill here at dawn; strike the warrior to try your kit.", 33, 8f, 10,
            Cost(("OakPlank", 10), ("RoughHide", 4), ("NettleCord", 6)),
            Level("Hard Drills", "Twice the drill at every dawn.", 8f, Cost(("HardwoodPlank", 8), ("CopperIngot", 4))),
            t => { Piece(t, "Tool Rack/Tool Rack", new Vector3(-1.6f, 0f, 0.8f), 20f, 1f); Piece(t, "Log Bench/Log Bench", new Vector3(1.6f, 0f, 1f), -15f, 1f); });
        BuildingDefinition grove = Building("BriarGrove", "Briar Grove", "The thornwarden's grove. The ward's edge grows briars that catch what crosses it, and the grove grows Briar Seeds.", 34, 8f, 10,
            Cost(("OakWood", 10), ("Sticks", 20), ("HealingHerb", 4), ("StoneBlock", 4)),
            Level("Deep Roots", "Four Briar Seeds kept ready.", 8f, Cost(("Elderwood", 2), ("GraniteBlock", 4))),
            t =>
            {
                for (int i = 0; i < 3; i++)
                {
                    float angle = i * 120f;
                    Piece(t, "Hedge/Hedge", Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, 1.6f), angle, 0.9f);
                }

                Piece(t, "Herb Garden/Herb Garden", Vector3.zero, 0f, 0.7f);
            });
        BuildingDefinition well = Building("NornsWell", "Norns' Well", "Where the Norns are listened for. Before each raid it shows three fates; take one, or none.", 35, 10f, 12,
            Cost(("GraniteBlock", 8), ("RunestoneFragment", 1), ("HardwoodPlank", 6)), null,
            t =>
            {
                Piece(t, "Well/Well", Vector3.zero, 0f, 1f);
                for (int i = 0; i < 3; i++)
                {
                    float angle = 60f + i * 120f;
                    Piece(t, "Rune Stone/Rune Stone", Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, 0f, 2f), angle, 0.7f);
                }
            });
        BuildingDefinition hall = Building("MeadHall", "Mead Hall", "Where your deeds are sung. Every saga sung goes with you on each raid.", 36, 12f, 14,
            Cost(("HardwoodPlank", 16), ("GraniteBlock", 8), ("Linen", 6), ("Honey", 4)), null,
            t => { Piece(t, "Cottage/Cottage", Vector3.zero, 0f, 1.1f); Piece(t, "Haven Banner/Haven Banner", new Vector3(2.2f, 0f, 1.8f), 0f, 1f); Piece(t, "Haven Banner/Haven Banner", new Vector3(-2.2f, 0f, 1.8f), 0f, 1f); });
        BuildingDefinition tree = Building("HearthTree", "Hearth-Tree", "The Haven's light, grown into a tree. Once a raid, the blow that would fell you pulls you home instead.", 37, 14f, 16,
            Cost(("Elderwood", 4), ("MoonsilverIngot", 2), ("GraniteBlock", 10), ("WispEmber", 3)), null,
            t => { Piece(t, null, Vector3.zero, 0f, 1.35f, "Assets/_Project/Art/Vegetation/Birch/Birch A.prefab"); Piece(t, "Lantern Post/Lantern Post", new Vector3(1.4f, 0f, 1.4f), 0f, 1f); Piece(t, "Lantern Post/Lantern Post", new Vector3(-1.4f, 0f, -1.4f), 0f, 1f); });
        BuildingDefinition barrow = Building("Barrow", "Barrow", "Where the fallen are honoured. Once a raid, its horn calls an ancestor to fight beside you.", 38, 14f, 16,
            Cost(("GraniteBlock", 14), ("Deepstone", 4), ("RunestoneFragment", 2)), null,
            t =>
            {
                GameObject mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(mound.GetComponent<Collider>());
                mound.name = "Mound";
                mound.transform.SetParent(t, false);
                mound.transform.localPosition = new Vector3(0f, -0.9f, 0f);
                mound.transform.localScale = new Vector3(4.2f, 2.6f, 4.2f);
                mound.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Structures + "Rune Stone/Rune Stone.mat")
                    ?? FirstMaterial(Structures + "Rune Stone/Rune Stone.prefab");
                Piece(t, "Rune Stone/Rune Stone", new Vector3(0f, 0f, 2.2f), 0f, 1.1f);
                Piece(t, "Carved Post/Carved Post", new Vector3(1.4f, 0f, 2f), 0f, 0.9f);
                Piece(t, "Carved Post/Carved Post", new Vector3(-1.4f, 0f, 2f), 0f, 0.9f);
            });
        log.Add("eight buildings");

        // The oaths, two a rank, each pointing at its building and its building at it.
        HavenOathDefinition[] homestead =
        {
            Oath(OathSettings.Dovecote, "Dovecote", "Bags", "A tower of homing doves: on a raid, a dove takes your best find home, whatever happens after.",
                new[] { "Bags|Send a find home from a raid", "Lock|Safe even if you fall", "Star|Two doves at its second loft" },
                "The doves are ours now. Whatever you find out there, they'll bring home.", dovecote),
            Oath(OathSettings.SeekersLodge, "Seekers' Lodge", "Return", "Seekers who go after you when you fall, and bring part of what was lost home.",
                new[] { "Return|After a fall, a share of the bag comes home", "Skull|What the Lost carry off is theirs to win back", "Star|Half the bag at its second tier" },
                "No one we send out is left out there alone again. The seekers will go.", seekers),
        };
        HavenOathDefinition[] hamlet =
        {
            Oath(OathSettings.SparringRing, "Sparring Ring", "Sword", "The people drill at dawn and grow into fighters; a straw warrior tries your kit.",
                new[] { "Bond|Everyone who fights drills at dawn", "Sword|Strike the straw warrior: damage a second", "Star|Twice the drill at its second tier" },
                "Spears at dawn, then. They'll grumble, and then they'll be ready.", ring),
            Oath(OathSettings.BriarWard, "Briar Ward", "Graze", "The ward's edge grows briars that catch whatever crosses it, and the grove grows Briar Seeds.",
                new[] { "Fence|What crosses the ward in a breach is caught", "Graze|Briar Seeds: a ring of thorns, in a raid", "Star|More seeds kept at its second tier" },
                "Let the forest that hunts us keep our door.", grove),
        };
        HavenOathDefinition[] village =
        {
            Oath(OathSettings.NornsWell, "Norns' Well", "Eye", "Before each raid the Well shows three fates, each a twist with two sides; take one, or none.",
                new[] { "Eye|Three fates drawn at each homecoming", "Hourglass|Each a gift and a cost", "Info|Take one on the raid's preparation" },
                "The Norns will speak to us now. Listen well: what they give, they also take.", well),
            Oath(OathSettings.MeadHall, "Mead Hall", "Book", "Your deeds become sagas sung at the Hall, and every saga sung goes with you on each raid.",
                new[] { "Book|Deeds done become sagas", "Sword|A saga's bane: its foes take more from you", "Star|Every saga goes with you, every raid" },
                "Raise the hall and fill the horns. Your deeds deserve a song.", hall),
        };
        HavenOathDefinition[] haven =
        {
            Oath(OathSettings.HearthTree, "Hearth-Tree", "Flame", "Once a raid, the blow that would fell you pulls you home through a column of light, bag and all.",
                new[] { "Flame|Once a raid, a killing blow sends you home", "Bags|Bag and all", "Heart|The Haven keeps its promise" },
                "It's what we are. A safe haven. It will bring you home.", tree),
            Oath(OathSettings.Barrow, "Barrow", "Horn", "Once a raid, its horn calls an ancestor to fight beside you, in the likeness of the Lost laid to rest.",
                new[] { "Horn|Two Barrow Horns a raid", "Skull|Each calls an ancestor to fight beside you", "Star|The Lost laid to rest answer, stronger by rank" },
                "We honour the fallen, and they won't let us walk alone.", barrow),
        };
        log.Add("eight oaths");

        int painted = Paintings(homestead, hamlet, village, haven);
        log.Add($"{painted} paintings");
        Settings(snare, thornbind, horn, seed, keeper, fates, sagas);
        Ranks(homestead, hamlet, village, haven);
        Refresh();
        AssetDatabase.SaveAssets();
        return string.Join("; ", log) + "; settings and ranks set.";
    }

    // ----- Statuses and items -----

    private static StatusEffectDefinition Status(string file, string id, string label, string text, float seconds, float bleed)
    {
        string path = Folder + file + ".asset";
        var status = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(path);
        if (status == null)
        {
            AssetDatabase.CopyAsset("Assets/_Project/Data/Combat/Status/Roots.asset", path);
            status = AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>(path);
        }

        Edit(status, so =>
        {
            so.FindProperty("id").stringValue = id;
            so.FindProperty("displayName").stringValue = label;
            so.FindProperty("description").stringValue = text;
            so.FindProperty("seconds").floatValue = seconds;
            so.FindProperty("damagePerSecond").floatValue = bleed;
            so.FindProperty("moveSpeed").floatValue = 0f;
            so.FindProperty("look").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "Root Thorns.prefab");
        });
        return status;
    }

    private static ItemDefinition Item(string file, string id, string label, string text, string iconFrom, float weight, int stack)
    {
        string path = Folder + file + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<ItemDefinition>();
            AssetDatabase.CreateAsset(item, path);
        }

        var source = AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Project/" + iconFrom);
        Edit(item, so =>
        {
            so.FindProperty("id").stringValue = id;
            so.FindProperty("displayName").stringValue = label;
            so.FindProperty("description").stringValue = text;
            so.FindProperty("category").intValue = (int)ItemCategory.Consumable;
            so.FindProperty("tier").intValue = 1;
            so.FindProperty("value").intValue = 0;
            so.FindProperty("stackable").boolValue = stack > 1;
            so.FindProperty("maximumStack").intValue = stack;
            so.FindProperty("weight").floatValue = weight;
            so.FindProperty("oathItem").boolValue = true;
            so.FindProperty("icon").objectReferenceValue = source != null ? source.Icon : null;
        });
        return item;
    }

    // ----- The Norns' fates: each a gift and a cost -----

    private static List<RaidModifierDefinition> Fates()
    {
        var made = new List<RaidModifierDefinition>
        {
            Fate("TheLongDusk", "fate_long_dusk", "The Long Dusk", "The light lingers, and so do they.",
                (RaidStat.Duration, StatModifierOp.Flat, 240f), (RaidStat.EnemyHealth, StatModifierOp.Percent, 0.15f)),
            Fate("TheGildedHoard", "fate_gilded_hoard", "The Gilded Hoard", "Rich caches, and the strong that guard them.",
                (RaidStat.LootQuantity, StatModifierOp.Percent, 0.6f), (RaidStat.ExtraElites, StatModifierOp.Flat, 1f)),
            Fate("TheQuietRoad", "fate_quiet_road", "The Quiet Road", "Fewer come at you at once; the caches are poorer.",
                (RaidStat.PressureShare, StatModifierOp.Percent, -0.4f), (RaidStat.LootQuantity, StatModifierOp.Percent, -0.1f)),
            Fate("SwiftPaths", "fate_swift_paths", "Swift Paths", "The ways out open fast, and the mist closes early.",
                (RaidStat.ExtractionTime, StatModifierOp.Percent, -0.6f), (RaidStat.Duration, StatModifierOp.Flat, -90f)),
            Fate("WolfsHunger", "fate_wolfs_hunger", "Wolf's Hunger", "Everything bites harder, and leaves more behind.",
                (RaidStat.EnemyPower, StatModifierOp.Percent, 0.2f), (RaidStat.LootQuantity, StatModifierOp.Percent, 0.5f)),
            Fate("TheKindMist", "fate_kind_mist", "The Kind Mist", "The woods are gentler, but the mist won't wait.",
                (RaidStat.EnemyPower, StatModifierOp.Percent, -0.25f), (RaidStat.Duration, StatModifierOp.Flat, -120f)),
        };
        return made;
    }

    private static RaidModifierDefinition Fate(string file, string id, string label, string text, params (RaidStat stat, StatModifierOp op, float value)[] effects)
    {
        string path = Folder + "Fates/" + file + ".asset";
        var fate = AssetDatabase.LoadAssetAtPath<RaidModifierDefinition>(path);
        if (fate == null)
        {
            fate = ScriptableObject.CreateInstance<RaidModifierDefinition>();
            AssetDatabase.CreateAsset(fate, path);
        }

        var icon = AssetDatabase.LoadAssetAtPath<RaidModifierDefinition>("Assets/_Project/Data/Raids/Omens/OmenOfTheHunt.asset");
        Edit(fate, so =>
        {
            so.FindProperty("id").stringValue = id;
            so.FindProperty("displayName").stringValue = label;
            so.FindProperty("description").stringValue = text;
            so.FindProperty("icon").objectReferenceValue = icon != null ? icon.Icon : null;
            SerializedProperty list = so.FindProperty("effects");
            list.arraySize = effects.Length;
            for (int i = 0; i < effects.Length; i++)
            {
                list.GetArrayElementAtIndex(i).FindPropertyRelative("stat").intValue = (int)effects[i].stat;
                list.GetArrayElementAtIndex(i).FindPropertyRelative("op").intValue = (int)effects[i].op;
                list.GetArrayElementAtIndex(i).FindPropertyRelative("value").floatValue = effects[i].value;
            }
        });
        return fate;
    }

    // ----- The Mead Hall's sagas -----

    private static List<SagaDefinition> Sagas()
    {
        return new List<SagaDefinition>
        {
            Saga("WolfBane", "saga_wolf_bane", "The Wolf-bane's Saga", "Sword", "Wolves felled", SagaDeed.Slay, 40, Monsters("ForestBittenWolf", "OldGrey"), 0.15f),
            Saga("TrollFeller", "saga_troll_feller", "The Troll-feller's Saga", "Sword", "Trolls felled", SagaDeed.Slay, 8,
                Monsters("SmallMossTroll", "OldMossTroll", "StoneTroll", "BogTroll", "TrollRunt", "Trollkjerring", "Bergjutul"), 0.15f),
            Saga("WidowBurner", "saga_widow_burner", "The Widow-burner's Saga", "Sword", "Widows slain", SagaDeed.Slay, 15, Monsters("BlackWidow", "GiantBlackWidow"), 0.15f),
            Saga("BarrowBreaker", "saga_barrow_breaker", "The Barrow-breaker's Saga", "Skull", "Draugar laid down", SagaDeed.Slay, 25,
                Monsters("Draug", "BarrowShieldbearer", "UndeadKnightFire", "UndeadKnightIce", "UndeadKnightToxic"), 0.15f),
            Saga("GiantSlayer", "saga_giant_slayer", "The Giant-slayer's Saga", "Crit", "Great foes beaten", SagaDeed.Bosses, 2, null, 0f,
                (StatType.PhysicalCritDamage, 0.15f)),
            Saga("LongRoad", "saga_long_road", "The Saga of the Long Road", "Path", "Raids come home from", SagaDeed.CameHome, 20, null, 0f,
                (StatType.MaxStamina, 10f)),
            Saga("SwiftReturn", "saga_swift_return", "The Saga of the Swift Return", "Hourglass", "Home within four minutes", SagaDeed.QuickReturns, 5, null, 0f,
                (StatType.MoveSpeed, 0.04f)),
            Saga("UnbrokenWard", "saga_unbroken_ward", "The Saga of the Unbroken Ward", "Fence", "Breaches won", SagaDeed.BreachesWon, 3, null, 0f,
                (StatType.PhysicalResistance, 0.05f)),
            Saga("Gathered", "saga_gathered", "The Saga of the Gathered", "Bond", "People living in the Haven", SagaDeed.PeopleHome, 10, null, 0f,
                (StatType.MaxHealth, 15f)),
        };
    }

    private static List<MonsterDefinition> Monsters(params string[] files)
    {
        var found = new List<MonsterDefinition>();
        foreach (string file in files)
        {
            var monster = AssetDatabase.LoadAssetAtPath<MonsterDefinition>($"Assets/_Project/Data/Monsters/{file}.asset");
            if (monster != null)
            {
                found.Add(monster);
            }
        }

        return found;
    }

    private static SagaDefinition Saga(string file, string id, string label, string icon, string deedText, SagaDeed deed, int count, List<MonsterDefinition> creatures,
        float bane, params (StatType stat, float value)[] bonuses)
    {
        string path = Folder + "Sagas/" + file + ".asset";
        var saga = AssetDatabase.LoadAssetAtPath<SagaDefinition>(path);
        if (saga == null)
        {
            saga = ScriptableObject.CreateInstance<SagaDefinition>();
            AssetDatabase.CreateAsset(saga, path);
        }

        var given = new List<StatBonus>();
        foreach ((StatType stat, float value) in bonuses)
        {
            given.Add(new StatBonus(stat, value));
        }

        saga.Author(id, label, icon, deedText, deed, count, creatures ?? new List<MonsterDefinition>(), 240, bane, given);
        EditorUtility.SetDirty(saga);
        return saga;
    }

    // ----- The First Keeper: who answers from the Barrow before any of the Lost are laid to rest -----

    private static ResidentDefinition FirstKeeper()
    {
        string path = Folder + "FirstKeeper.asset";
        var keeper = AssetDatabase.LoadAssetAtPath<ResidentDefinition>(path);
        if (keeper == null)
        {
            keeper = ScriptableObject.CreateInstance<ResidentDefinition>();
            AssetDatabase.CreateAsset(keeper, path);
        }

        var body = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Bjarne.asset");
        var fighter = AssetDatabase.LoadAssetAtPath<CompanionDefinition>("Assets/_Project/Data/Companions/Fighter.asset");
        Edit(keeper, so =>
        {
            so.FindProperty("id").stringValue = "oath.first-keeper";
            so.FindProperty("displayName").stringValue = "The First Keeper";
            so.FindProperty("description").stringValue = "Who kept the hearth before any of us. The Barrow's first answer.";
            so.FindProperty("model").objectReferenceValue = body != null ? body.Model : null;
            so.FindProperty("raidCompanion").objectReferenceValue = fighter;
        });
        return keeper;
    }

    // ----- Buildings -----

    private static (string item, int amount)[] Cost(params (string item, int amount)[] cost) => cost;

    private static BuildingLevel Level(string title, string description, float work, (string item, int amount)[] cost)
    {
        var level = new BuildingLevel { title = title, description = description, work = work, renown = 6 };
        foreach ((string item, int amount) in cost)
        {
            level.cost.Add(new ItemAmount(Find(item), amount));
        }

        return level;
    }

    private static BuildingDefinition Building(string file, string label, string text, int order, float work, int renown, (string item, int amount)[] cost,
        BuildingLevel second, Action<Transform> shape)
    {
        string path = BuildingFolder + file + ".asset";
        var building = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
        if (building == null)
        {
            building = ScriptableObject.CreateInstance<BuildingDefinition>();
            AssetDatabase.CreateAsset(building, path);
        }

        var well = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(BuildingFolder + "Well.asset");
        Edit(building, so =>
        {
            so.FindProperty("id").stringValue = file.ToLowerInvariant();
            so.FindProperty("displayName").stringValue = label;
            so.FindProperty("description").stringValue = text;
            so.FindProperty("knownFromStart").boolValue = true;
            so.FindProperty("showInBuildMenu").boolValue = true;
            so.FindProperty("sortOrder").intValue = order;
            so.FindProperty("yardDepth").floatValue = 1.5f;
            so.FindProperty("combatStats").objectReferenceValue = well != null ? well.CombatStats : null;
            so.FindProperty("constructionCost").ClearArray();
            SerializedProperty items = so.FindProperty("constructionItems");
            items.arraySize = cost.Length;
            for (int i = 0; i < cost.Length; i++)
            {
                items.GetArrayElementAtIndex(i).FindPropertyRelative("item").objectReferenceValue = Find(cost[i].item);
                items.GetArrayElementAtIndex(i).FindPropertyRelative("amount").intValue = cost[i].amount;
            }

            SerializedProperty limit = so.FindProperty("limitByRank");
            limit.arraySize = 1;
            limit.GetArrayElementAtIndex(0).intValue = 1;
        });
        var levels = new List<BuildingLevel>();
        if (second != null)
        {
            levels.Add(second);
        }

        building.ConfigureBuildingUp(work, renown, levels);
        EditorUtility.SetDirty(building);

        GameObject model = SaveModel(label.Replace("'", "") + " Model", shape);
        if (building.Prefab == null)
        {
            GameObject prefab = BuildingPrefabBuilder.Create(building, model);
            Edit(building, so => so.FindProperty("prefab").objectReferenceValue = prefab);
        }
        else
        {
            SwapModel(building, model);
        }

        EditPrefab(building, root =>
        {
            if (root.GetComponent<Construction>() == null)
            {
                root.AddComponent<Construction>();
            }

            if (root.GetComponent<Interactable>() == null)
            {
                root.AddComponent<Interactable>().Configure(InteractionAnimation.None, 0.3f, 2.5f, false);
            }

            if (root.GetComponent<OathBuilding>() == null)
            {
                root.AddComponent<OathBuilding>();
            }

            if (file == "SparringRing")
            {
                StrawWarrior(root.transform);
            }
        });
        BuildingPrefabBuilder.Update(building.Prefab, building);
        // The Ring's straw warrior is on the prefab, not the model: its picture is of the whole.
        // Drawn over the last one (the renderer makes "Name 1.png" beside a file that is there).
        string iconPath = Icons + label.Replace("'", "") + ".png";
        Edit(building, so => so.FindProperty("icon").objectReferenceValue = null);
        AssetDatabase.DeleteAsset(iconPath);
        Sprite icon = IconRenderer.RenderToSprite(file == "SparringRing" ? building.Prefab : model, iconPath);
        Edit(building, so => so.FindProperty("icon").objectReferenceValue = icon);
        return building;
    }

    // The Sparring Ring's straw warrior: the training dummy, unpacked, never falling, keeping a tally over its head.
    private static void StrawWarrior(Transform root)
    {
        Transform old = root.Find("Straw Warrior");
        if (old != null)
        {
            Object.DestroyImmediate(old.gameObject);
        }

        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/TrainingDummy.prefab");
        var dummy = (GameObject)PrefabUtility.InstantiatePrefab(source, root);
        PrefabUtility.UnpackPrefabInstance(dummy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        dummy.name = "Straw Warrior";
        dummy.transform.localPosition = new Vector3(0f, 0f, 0.4f);
        dummy.transform.localRotation = Quaternion.identity;
        foreach (SaveableEntity saved in dummy.GetComponentsInChildren<SaveableEntity>(true))
        {
            Object.DestroyImmediate(saved);
        }

        var words = new GameObject("Tally");
        words.transform.SetParent(dummy.transform, false);
        words.transform.localPosition = new Vector3(0f, 2.3f, 0f);
        var text = words.AddComponent<TextMeshPro>();
        text.fontSize = 3.2f;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(6f, 1f);
        text.text = "";
        words.AddComponent<FaceCamera>();
        SparringDummy tally = dummy.GetComponent<SparringDummy>() ?? dummy.AddComponent<SparringDummy>();
        Edit(tally, so => so.FindProperty("tally").objectReferenceValue = text);
    }

    // A piece of the Haven's own art for a stand-in model, with only what draws it kept (no tree to chop, no stone to mine).
    private static void Piece(Transform parent, string structure, Vector3 at, float yaw, float scale, string path = null)
    {
        path ??= Structures + structure + ".prefab";
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (source == null)
        {
            Debug.LogWarning($"BuildHavenOaths: no {path}");
            return;
        }

        GameObject piece = Object.Instantiate(source, parent, false);
        piece.name = source.name;
        piece.transform.localPosition = at;
        piece.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        piece.transform.localScale = Vector3.one * scale;
        foreach (Component part in piece.GetComponentsInChildren<Component>(true))
        {
            if (!(part is Transform || part is MeshFilter || part is MeshRenderer || part is LODGroup))
            {
                Object.DestroyImmediate(part);
            }
        }
    }

    private static Material FirstMaterial(string prefabPath)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        MeshRenderer renderer = prefab != null ? prefab.GetComponentInChildren<MeshRenderer>() : null;
        return renderer != null ? renderer.sharedMaterial : null;
    }

    private static GameObject SaveModel(string modelName, Action<Transform> shape)
    {
        var made = new GameObject(modelName);
        try
        {
            shape(made.transform);
            return PrefabUtility.SaveAsPrefabAsset(made, Models + modelName + ".prefab");
        }
        finally
        {
            Object.DestroyImmediate(made);
        }
    }

    // A building made before: its old model out, the new one in (its save id and the rest kept).
    private static void SwapModel(BuildingDefinition building, GameObject model)
    {
        EditPrefab(building, root =>
        {
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = root.transform.GetChild(i);
                bool overlay = child.GetComponentInChildren<Canvas>(true) != null || child.GetComponentInChildren<WorldHealthBar>(true) != null
                    || child.GetComponentInChildren<DamageNumberSpawner>(true) != null || child.name == "Straw Warrior";
                if (!overlay && child.GetComponentInChildren<Renderer>(true) != null)
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            PrefabUtility.InstantiatePrefab(model, root.transform);
        });
    }

    private static HavenOathDefinition Oath(string id, string label, string icon, string pitch, string[] does, string sworn, BuildingDefinition building)
    {
        string path = Folder + label.Replace("'", "").Replace("-", "").Replace(" ", "") + ".asset";
        var oath = AssetDatabase.LoadAssetAtPath<HavenOathDefinition>(path);
        if (oath == null)
        {
            oath = ScriptableObject.CreateInstance<HavenOathDefinition>();
            AssetDatabase.CreateAsset(oath, path);
        }

        oath.Author(id, label, icon, pitch, does, sworn, building);
        EditorUtility.SetDirty(oath);
        Edit(building, so => so.FindProperty("requiredOath").objectReferenceValue = oath);
        EditPrefab(building, root =>
        {
            OathBuilding stands = root.GetComponent<OathBuilding>();
            if (stands != null)
            {
                stands.Author(oath);
                EditorUtility.SetDirty(stands);
            }
        });
        return oath;
    }

    // ----- Paintings: Tools/LocalSpawn/generate_ui_art.py oaths, one for each oath, on its card -----

    private static int Paintings(params HavenOathDefinition[][] byRank)
    {
        const string from = "Tools/LocalSpawn/OathArt/";
        const string to = "Assets/_Project/Art/UI/Oaths/";
        int painted = 0;
        foreach (HavenOathDefinition[] pair in byRank)
        {
            foreach (HavenOathDefinition oath in pair)
            {
                string source = from + oath.Id + ".png";
                if (!System.IO.File.Exists(source))
                {
                    continue;
                }

                string path = to + oath.Id + ".png";
                System.IO.Directory.CreateDirectory(to);
                System.IO.File.Copy(source, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
                oath.SetPicture(AssetDatabase.LoadAssetAtPath<Sprite>(path));
                EditorUtility.SetDirty(oath);
                painted++;
            }
        }

        return painted;
    }

    // ----- Settings -----

    private static void Settings(StatusEffectDefinition snare, StatusEffectDefinition thornbind, ItemDefinition horn, ItemDefinition seed, ResidentDefinition keeper,
        List<RaidModifierDefinition> fates, List<SagaDefinition> sagas)
    {
        const string path = "Assets/_Project/Resources/OathSettings.asset";
        var settings = AssetDatabase.LoadAssetAtPath<OathSettings>(path);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<OathSettings>();
            AssetDatabase.CreateAsset(settings, path);
        }

        Edit(settings, so =>
        {
            so.FindProperty("doveSound").objectReferenceValue = Sound("Small Bird Wings");
            so.FindProperty("doveEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "Raven Feathers.prefab");
            so.FindProperty("hearthEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game VFX Mega Pack(URP)/FX - Beam/Prefabs/FX_Beam_GoldPillar.prefab");
            so.FindProperty("hearthSound").objectReferenceValue = Sound("Ward Mended");
            so.FindProperty("ancestorHorn").objectReferenceValue = horn;
            so.FindProperty("firstKeeper").objectReferenceValue = keeper;
            so.FindProperty("ancestorFights").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CompanionDefinition>("Assets/_Project/Data/Companions/Fighter.asset");
            so.FindProperty("ancestorMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Malbers Animations/Horse AnimSet Pro/Undead Horse/Materials & Textures/PolyArt/Undead Ghost.mat");
            so.FindProperty("ancestorEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "Pack/Pack Vanish Smoke.prefab");
            so.FindProperty("ancestorSound").objectReferenceValue = Sound("War Horn");
            so.FindProperty("briarSnare").objectReferenceValue = snare;
            so.FindProperty("briarSeed").objectReferenceValue = seed;
            so.FindProperty("seedSnare").objectReferenceValue = thornbind;
            so.FindProperty("briarEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "Root Thorns.prefab");
            so.FindProperty("briarSound").objectReferenceValue = Sound("Branch Snap");
            SetList(so.FindProperty("fates"), fates);
            SetList(so.FindProperty("sagas"), sagas);
        });
    }

    private static void Ranks(params HavenOathDefinition[][] byRank)
    {
        var settings = AssetDatabase.LoadAssetAtPath<HavenSettings>("Assets/_Project/Resources/HavenSettings.asset");
        string[] questions = { "What comes home?", "Who stands at the wall?", "How do we meet the unknown?", "What does the Haven become?" };
        Edit(settings, so =>
        {
            so.FindProperty("appraiser").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ResidentDefinition>("Assets/_Project/Data/Prologue/Residents/Sigrid.asset");
            SerializedProperty ranks = so.FindProperty("ranks");
            for (int i = 0; i < byRank.Length && i + 1 < ranks.arraySize; i++)
            {
                SerializedProperty rank = ranks.GetArrayElementAtIndex(i + 1);
                rank.FindPropertyRelative("oathQuestion").stringValue = questions[i];
                SetList(rank.FindPropertyRelative("oaths"), byRank[i]);
            }
        });
    }

    // ----- Helpers -----

    private static SoundDefinition Sound(string name) => AssetDatabase.LoadAssetAtPath<SoundDefinition>(Sounds + name + ".asset");

    private static ItemDefinition Find(string file)
    {
        foreach (string guid in AssetDatabase.FindAssets(file + " t:ItemDefinition"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == file)
            {
                return AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            }
        }

        throw new InvalidOperationException("No item " + file);
    }

    private static void SetList<T>(SerializedProperty list, IReadOnlyList<T> values) where T : Object
    {
        list.arraySize = values.Count;
        for (int i = 0; i < values.Count; i++)
        {
            list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }

    private static void EditPrefab(BuildingDefinition building, Action<GameObject> change)
    {
        string path = AssetDatabase.GetAssetPath(building.Prefab);
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            change(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void Edit(Object target, Action<SerializedObject> change)
    {
        var so = new SerializedObject(target);
        change(so);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    private static void Refresh()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:ContentDatabase"))
        {
            var database = AssetDatabase.LoadAssetAtPath<ContentDatabase>(AssetDatabase.GUIDToAssetPath(guid));
            database.CollectAll();
            EditorUtility.SetDirty(database);
        }
    }
}
