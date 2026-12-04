#error Retired 2026-12-04 after one run: the callings, signatures and styles it made are the source of truth now (AgentScripts/RETIRED.md). Edit the assets.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Raid callings (Docs/RaidCompanionsResearch_2026-12-04.md, the user's "as recommended" of 2026-12-04): the five styles (Shield, Blade,
/// Heavy, Support; Bow is the Archer), the eleven signatures and three stands, the eleven callings, and each person's style and calling.
/// One run, then retired: the assets are the source of truth afterwards.
/// </summary>
public static class BuildCompanionCallings
{
    private const string Companions = "Assets/_Project/Data/Companions/";
    private const string Signatures = Companions + "Signatures/";
    private const string Callings = Companions + "Callings/";

    private static readonly List<string> Made = new List<string>();

    public static string Run()
    {
        Made.Clear();
        Folder(Companions, "Signatures");
        Folder(Companions, "Callings");
        Settings();
        CompanionDefinition shield = Style("Shield", 7f, 1.8f, 3f, false, false, 0.3f, 0.7f, null, null);
        CompanionDefinition blade = Style("Blade", 7f, 1.15f, 0f, true, false, 0f, 0.7f, null, null);
        CompanionDefinition heavy = Style("Heavy", 14f, 2.3f, 0f, false, false, 0.15f, 0.55f, Item("Weapons/IronWarhammer"), HeavyStrike());
        CompanionDefinition support = Style("Support", 6f, 1.8f, 0f, false, true, -0.1f, 0.7f, Item("Weapons/FangDagger"), null);
        CompanionDefinition bow = AssetDatabase.LoadAssetAtPath<CompanionDefinition>(Companions + "Archer.asset");

        Person("Ingrid", support, Ingrid());
        Person("Bjarne", shield, Bjarne());
        Person("Eirik", shield, Eirik());
        Person("Tor", blade, Tor());
        Person("Yrsa", blade, Yrsa());
        Person("Gunnar", heavy, Gunnar());
        Person("Hild", heavy, Hild());
        Person("Liv", support, Liv());
        Person("Asa", bow, Asa());
        Person("Runa", bow, Runa());
        Person("Sigrid", blade, Sigrid());
        AssetDatabase.SaveAssets();
        return string.Join("; ", Made);
    }

    // ----- Styles -----

    private static CompanionDefinition Style(string name, float damage, float interval, float draws, bool flanks, bool staysBack, float health,
        float reads, ItemDefinition weapon, AttackDefinition attack)
    {
        string path = Companions + name + ".asset";
        var style = AssetDatabase.LoadAssetAtPath<CompanionDefinition>(path);
        if (style == null)
        {
            AssetDatabase.CopyAsset(Companions + "Fighter.asset", path);
            style = AssetDatabase.LoadAssetAtPath<CompanionDefinition>(path);
        }

        var so = new SerializedObject(style);
        so.FindProperty("weaponDamage").floatValue = damage;
        so.FindProperty("attackInterval").floatValue = interval;
        so.FindProperty("drawsAttention").floatValue = draws;
        so.FindProperty("flanks").boolValue = flanks;
        so.FindProperty("staysBack").boolValue = staysBack;
        so.FindProperty("healthShare").floatValue = health;
        so.FindProperty("readsAttacks").floatValue = reads;
        if (weapon != null)
        {
            so.FindProperty("weapon").objectReferenceValue = weapon;
        }

        if (attack != null)
        {
            so.FindProperty("attack").objectReferenceValue = attack;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        Made.Add("style " + name);
        return style;
    }

    // The heavy's blow: the companion strike, slower to land and far harder on poise (it sets up the player's finishing blows).
    private static AttackDefinition HeavyStrike()
    {
        const string path = "Assets/_Project/Data/Combat/Attacks/CompanionHeavyStrike.asset";
        var attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
        if (attack == null)
        {
            AssetDatabase.CopyAsset("Assets/_Project/Data/Combat/Attacks/MonsterStrike.asset", path);
            attack = AssetDatabase.LoadAssetAtPath<AttackDefinition>(path);
        }

        var so = new SerializedObject(attack);
        so.FindProperty("displayName").stringValue = "Heavy Strike";
        so.FindProperty("poiseDamage").floatValue = so.FindProperty("poiseDamage").floatValue * 2.5f;
        so.FindProperty("impact").floatValue = 1.4f;
        so.FindProperty("range").floatValue = so.FindProperty("range").floatValue + 0.3f;
        so.FindProperty("strike").intValue = (int)StrikeKind.Blunt;
        so.ApplyModifiedPropertiesWithoutUndo();
        return attack;
    }

    // ----- People -----

    private static void Person(string name, CompanionDefinition style, CompanionCalling calling)
    {
        string[] found = AssetDatabase.FindAssets(name + " t:ResidentDefinition", new[] { "Assets/_Project/Data" });
        foreach (string guid in found)
        {
            var resident = AssetDatabase.LoadAssetAtPath<ResidentDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (resident == null || resident.DisplayName != name)
            {
                continue;
            }

            var so = new SerializedObject(resident);
            so.FindProperty("raidCompanion").objectReferenceValue = style;
            so.FindProperty("raidCalling").objectReferenceValue = calling;
            so.ApplyModifiedPropertiesWithoutUndo();
            Made.Add($"{name}: {style.name}, {calling.name}");
            return;
        }

        Made.Add($"NO RESIDENT {name}");
    }

    private static CompanionCalling Ingrid() => Calling("Ingrid", "Support", "Drop",
        "Keeps back with her satchel and works through her tonics; she fights only what comes at you or at her.",
        Knack("Field Dressing", "Heart", "She sees to every scratch as you go: out of a fight you heal 1% every five seconds.",
            Buff(StatType.HealthRegen, 0.01f)),
        Signature("Tonic", "Tonic", "Drop", "A healing draught thrown to you: back a third of your health.", SignatureAction.Heal, 45f,
            heal: 0.3f, trigger: SignatureTrigger.LeaderLow, value: 0.3f, look: Skill("HuldrasBlessing"),
            lines: new[] { "Drink. Now.", "Here, catch!", "Don't you fall on me!" }),
        Pick("Purging Draught", "Drop", "The tonic also clears poison, rot, bleeding and fire.",
            Fx(CompanionPickKind.SignatureCures, 1f, Status("Poison")), Fx(CompanionPickKind.SignatureCures, 1f, Status("Heartrot")),
            Fx(CompanionPickKind.SignatureCures, 1f, Status("Rend")), Fx(CompanionPickKind.SignatureCures, 1f, Status("Burning"))),
        Pick("Splash", "Heart", "The tonic splashes: it heals her and anyone beside her too.", Fx(CompanionPickKind.SignatureAlsoSelf, 1f)),
        Pick("Steady Hands", "Hourglass", "Her tonic is ready again 30% sooner.", Fx(CompanionPickKind.SignatureCooldown, 0.3f)),
        Pick("Bitter Root", "Wheat", "Her tonic heals half again as much.", Fx(CompanionPickKind.SignaturePower, 0.5f)),
        Signature("Stand_BreathOfLife", "Breath of Life", "Heart", "Once a raid: everything she has left, poured into you. All your health back.",
            SignatureAction.Heal, 999f, heal: 1f, lines: new[] { "Not today. Not while I'm here." }));

    private static CompanionCalling Bjarne() => Calling("Bjarne", "Shield", "Stay",
        "Slow, heavy blows; whatever he strikes turns on him instead of you.",
        Knack("Smith's Eye", "Hammer", "He minds your edge between fights: your weapon wears half as fast while he is with you.", null,
            KnackKind.WeaponCare, 0.5f),
        Signature("Brace", "Brace", "Stay", "He steps in beside you: you take a third less for six seconds, and what is at you turns on him.",
            SignatureAction.Guard, 30f, radius: 4f, seconds: 6f, buffs: Buffs(Buff(StatType.PhysicalResistance, 0.35f)),
            trigger: SignatureTrigger.HeavyAtLeader, value: 25f, lines: new[] { "Behind me!", "I've got it!", "Let it hit me." }),
        Pick("Long Brace", "Hourglass", "Brace holds 60% longer.", Fx(CompanionPickKind.SignatureSeconds, 0.6f)),
        Pick("Shield Wall", "Stay", "While Brace holds he takes 30% less himself.", Fx(CompanionPickKind.SignatureSelfGuard, 0.3f)),
        Pick("Unbroken", "Heart", "Once a raid, knocked down, he gets back up by himself.", Fx(CompanionPickKind.GetsUpOnce, 1f)),
        Pick("Find the Seam", "Hammer", "A smith knows where armour gives: a third of his blows leave it cracked (Sundered).",
            Fx(CompanionPickKind.HitsLayStatus, 0.33f, Status("Sundered"))),
        null);

    private static CompanionCalling Eirik() => Calling("Eirik", "Shield", "Stay",
        "The Warden holds a place and draws the fight to it: whatever he strikes turns on him.",
        Knack("Watchful", "Eye", "With him at your side your guard costs a fifth less stamina.", Buff(StatType.BlockStaminaCost, -0.2f)),
        Signature("HoldTheLine", "Hold the Line", "Stay", "Everything within eight metres turns on him for six seconds.", SignatureAction.Taunt, 40f,
            radius: 8f, seconds: 6f, trigger: SignatureTrigger.LeaderPressed, value: 2f, look: Skill("WarCry"),
            lines: new[] { "To me! Here!", "Face me, you!", "This line holds!" }),
        Pick("Stand Fast", "Hourglass", "Hold the Line lasts 60% longer.", Fx(CompanionPickKind.SignatureSeconds, 0.6f)),
        Pick("Bulwark", "Stay", "While the line holds he takes 40% less.", Fx(CompanionPickKind.SignatureSelfGuard, 0.4f)),
        Pick("Unbroken", "Heart", "Once a raid, knocked down, he gets back up by himself.", Fx(CompanionPickKind.GetsUpOnce, 1f)),
        Pick("Wide Line", "Eye", "Hold the Line reaches half again as far.", Fx(CompanionPickKind.SignatureRadius, 0.5f)),
        Signature("Stand_WardensOath", "The Warden's Oath", "Stay", "Once a raid: everything within fourteen metres turns on him for twelve seconds, and loses heart.",
            SignatureAction.Taunt, 999f, radius: 14f, seconds: 12f, statuses: new[] { Status("Cowed") }, look: Skill("WarCry"),
            lines: new[] { "I swore it once. I swear it again. Come!" }));

    private static CompanionCalling Tor() => Calling("Tor", "Blade", "Sword",
        "Quick, light blows; he goes round whatever is on you and cuts at it from behind.",
        Knack("Cartwright", "Hammer", "He keeps the wheels true: a cart or barrow's load slows you half as much.", null, KnackKind.CartLoad, 0.5f),
        Signature("LowCut", "Low Cut", "Sword", "A sweeping cut at the legs of what he fights and all beside it: slowed and bleeding.", SignatureAction.Curse, 30f,
            radius: 3f, statuses: new[] { Status("Hamstrung"), Status("Rend") }, trigger: SignatureTrigger.Crowded, value: 3f, look: Skill("CrossingCut"),
            lines: new[] { "Legs!", "Down you go.", "Mind your feet!" }),
        Pick("Deep Cut", "Sword", "The cut also cracks their armour (Sundered).", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Sundered"))),
        Pick("Wide Sweep", "Eye", "The cut reaches 60% further round.", Fx(CompanionPickKind.SignatureRadius, 0.6f)),
        Pick("Quick Hands", "Hourglass", "He strikes a fifth quicker.", Fx(CompanionPickKind.AttackSpeed, 0.2f)),
        Pick("Carpenter's Eye", "Eye", "He sees blows coming: a tenth more often out of their way.", Fx(CompanionPickKind.Dodge, 0.1f)),
        null);

    private static CompanionCalling Yrsa() => Calling("Yrsa", "Blade", "Sword",
        "A cook's knife, quick and low; she goes round whatever is on you and cuts at it from behind.",
        Knack("Provisioner", "Pot", "She packs and stretches the food: meals you eat on the raid last half again as long.", Buff(StatType.MealDuration, 0.5f)),
        Signature("HotBroth", "Hot Broth", "Pot", "A flask of broth: most of your stamina back, more of it, and warmth against the frost for half a minute.",
            SignatureAction.Rally, 60f, seconds: 30f, stamina: 0.6f, buffs: Buffs(Buff(StatType.MaxStamina, 20f), Buff(StatType.FrostResistance, 0.3f)),
            trigger: SignatureTrigger.LeaderTired, value: 0.2f, lines: new[] { "Drink, it's still warm.", "Breathe. Here.", "Get this in you." }),
        Pick("Hearty", "Heart", "The broth also heals you by 15%.", Fx(CompanionPickKind.SignatureHeal, 0.15f)),
        Pick("Shared Pot", "Pot", "She drinks too: the broth's warmth and strength are hers as well.", Fx(CompanionPickKind.SignatureAlsoSelf, 1f)),
        Pick("Quick Knife", "Hourglass", "She strikes a fifth quicker.", Fx(CompanionPickKind.AttackSpeed, 0.2f)),
        Pick("Gutting Strike", "Sword", "A third of her cuts leave them bleeding (Rend).", Fx(CompanionPickKind.HitsLayStatus, 0.35f, Status("Rend"))),
        null);

    private static CompanionCalling Gunnar() => Calling("Gunnar", "Heavy", "Hammer",
        "Slow, crushing blows that break a creature's footing: a staggered foe is yours to finish.",
        Knack("Skinner", "Sword", "He dresses what you bring down: a beast's hides, meat, fangs and tusks often come one more.", null, KnackKind.Skinning, 0.6f,
            Item("Materials/RoughHide"), Item("Materials/ThickHide"), Item("Materials/BoarMeat"), Item("Materials/Venison"), Item("Materials/WolfFang"),
            Item("Materials/BoarTusk")),
        Signature("Snare", "Snare", "Lead", "A weighted snare thrown at a beast's legs: held fast where it stands.", SignatureAction.Shot, 25f,
            attack: SkillAttack("HuntersSnare"), share: 0.5f, trigger: SignatureTrigger.ChargeAtLeader, lines: new[] { "Got its legs!", "Hold still, you.", "Snared!" }),
        Pick("Heavy Snare", "Lead", "The snare also lames it after (Hamstrung).", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Hamstrung"))),
        Pick("Twin Snares", "Lead", "He throws two at once.", Fx(CompanionPickKind.SignatureTargets, 1f)),
        Pick("Beast Lore", "Book", "He comes to know a creature in half the kills.", Fx(CompanionPickKind.LoreFaster, 0.5f)),
        Pick("Old Hunter", "Eye", "15% more damage against every creature he knows.", Fx(CompanionPickKind.DamageAgainstKnown, 0.15f)),
        null);

    private static CompanionCalling Hild() => Calling("Hild", "Heavy", "Hammer",
        "A mason's maul: slow blows that break a creature's footing, so a staggered foe is yours to finish.",
        Knack("Quarrywoman", "Pickaxe", "She reads the stone: a fifth more chance of extra ore and stone from each rock you mine.", Buff(StatType.MineYield, 0.2f)),
        Signature("GroundStrike", "Ground Strike", "Hammer", "The maul comes down and the ground heaves: everything round her is struck and lamed.",
            SignatureAction.Blow, 30f, attack: SkillAttack("Earthbreaker"), share: 1.2f, radius: 4f, statuses: new[] { Status("Hamstrung") },
            trigger: SignatureTrigger.Crowded, value: 3f, look: Skill("Earthbreaker"), lines: new[] { "Off your feet!", "Ha!", "Stand on that." }),
        Pick("Aftershock", "Hammer", "The ground strike also cracks their armour (Sundered).", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Sundered"))),
        Pick("Wide Strike", "Eye", "The laming reaches 40% further round her.", Fx(CompanionPickKind.SignatureRadius, 0.4f)),
        Pick("Unbroken", "Heart", "Once a raid, knocked down, she gets back up by herself.", Fx(CompanionPickKind.GetsUpOnce, 1f)),
        Pick("Bone-Breaker", "Hammer", "A third of her blows lame what they strike (Hamstrung).", Fx(CompanionPickKind.HitsLayStatus, 0.3f, Status("Hamstrung"))),
        null);

    private static CompanionCalling Liv() => Calling("Liv", "Support", "Spark",
        "Keeps back and carves; she fights only what comes at you or at her.",
        Knack("Rune-Reader", "Spark", "She reads what the mist leaves in the dead: a fifth more essence from kills.", Buff(StatType.EssenceFind, 0.2f)),
        Signature("FrostRune", "Frost Rune", "Spark", "Isa carved over what she fights: everything within five metres is slowed by frost.", SignatureAction.Curse, 35f,
            radius: 5f, statuses: new[] { Status("Frostbite"), Status("Chill") }, trigger: SignatureTrigger.ToughFoe, look: Skill("FrostRune"),
            lines: new[] { "Isa.", "Stand still a while.", "Cold, now." }),
        Pick("Deep Cold", "Spark", "The rune freezes them where they stand for a moment.", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Frozen"))),
        Pick("Wide Rune", "Eye", "The rune reaches half again as far.", Fx(CompanionPickKind.SignatureRadius, 0.5f)),
        Pick("Quick Carving", "Hourglass", "Her rune is ready again 30% sooner.", Fx(CompanionPickKind.SignatureCooldown, 0.3f)),
        Pick("Rune of Breaking", "Spark", "The rune also cracks their armour (Sundered).", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Sundered"))),
        null);

    private static CompanionCalling Asa() => Calling("Asa", "Bow", "Bolt",
        "Keeps her distance and shoots, stepping back from what comes close.",
        Knack("Gentle Hands", "Wheat", "Beasts settle near her: you are 15% harder to see and hear while sneaking.",
            Buff(StatType.SneakVisibility, -0.15f), Buff(StatType.SneakNoise, -0.15f)),
        Signature("PinningShot", "Pinning Shot", "Bolt", "A weighted arrow at the legs: held fast where it stands.", SignatureAction.Shot, 25f,
            attack: SkillAttack("HuntersSnare"), share: 1f, trigger: SignatureTrigger.ChargeAtLeader, lines: new[] { "Pinned!", "Stay there.", "Got it!" }),
        Pick("Hamstring Shot", "Bolt", "The shot also lames it after (Hamstrung).", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Hamstrung"))),
        Pick("Double Nock", "Bolt", "Two arrows at once, at two foes.", Fx(CompanionPickKind.SignatureTargets, 1f)),
        Pick("Eagle Eye", "Eye", "She shoots from 30% further.", Fx(CompanionPickKind.Reach, 0.3f)),
        Pick("Quick Draw", "Hourglass", "She shoots a fifth quicker.", Fx(CompanionPickKind.AttackSpeed, 0.2f)),
        null);

    private static CompanionCalling Runa() => Calling("Runa", "Bow", "Bolt",
        "Keeps her distance and shoots, stepping back from what comes close.",
        Knack("Tracker", "Eye", "She reads the ground: creatures show on your minimap twenty metres further off.", null, KnackKind.Tracks, 20f),
        Signature("RavensMark", "Raven's Mark", "Eye", "Her ravens go up: every creature within forty metres shows on your map for twelve seconds.",
            SignatureAction.Reveal, 50f, radius: 15f, seconds: 12f, reveal: 40f, trigger: SignatureTrigger.FightBegins, look: Skill("RavensMark"),
            lines: new[] { "Go, look.", "Huginn! Show me.", "There. And there." }),
        Pick("Long Sight", "Eye", "The ravens see half again as far.", Fx(CompanionPickKind.SignatureRadius, 0.5f)),
        Pick("Marked for Death", "Eye", "Everything within fifteen metres of her is marked: its armour cracks (Sundered).",
            Fx(CompanionPickKind.SignatureStatus, 1f, Status("Sundered"))),
        Pick("Through the Branches", "Bolt", "Her arrows find the gaps: only the ground stops a shot.", Fx(CompanionPickKind.ClearShot, 1f)),
        Pick("Quick Draw", "Hourglass", "She shoots a fifth quicker.", Fx(CompanionPickKind.AttackSpeed, 0.2f)),
        Signature("Stand_HuntersMoon", "Hunter's Moon", "Eye", "Once a raid: every creature within eighty metres shows for half a minute, and those near her lose heart and armour.",
            SignatureAction.Reveal, 999f, radius: 20f, seconds: 30f, reveal: 80f, statuses: new[] { Status("Sundered"), Status("Cowed") },
            look: Skill("RavensMark"), lines: new[] { "All of you. Out where I can see you." }));

    private static CompanionCalling Sigrid() => Calling("Sigrid", "Blade", "Sword",
        "Quick, sure blows; she goes round whatever is on you and cuts at it from behind.",
        Knack("Leader", "Flag", "She keeps a cool head at an exit: holding a lit one fills a third quicker.", null, KnackKind.HoldExit, 0.3f),
        Signature("Rally", "Rally", "Flag", "A word at the right moment: half your stamina back and a fifth more damage for ten seconds, for her too.",
            SignatureAction.Rally, 60f, seconds: 10f, stamina: 0.5f, buffs: Buffs(Buff(StatType.DamageBonus, 0.2f)), alsoSelf: true, radius: 8f,
            trigger: SignatureTrigger.LeaderPressed, value: 3f, look: Skill("BearHide"), lines: new[] { "With me! Now!", "We've seen worse!", "Together. Go!" }),
        Pick("War Cry", "Flag", "The rally also shakes the foes within eight metres (Cowed).", Fx(CompanionPickKind.SignatureStatus, 1f, Status("Cowed"))),
        Pick("Second Wind", "Heart", "The rally also heals you both by 15%.", Fx(CompanionPickKind.SignatureHeal, 0.15f)),
        Pick("Unbroken", "Heart", "Once a raid, knocked down, she gets back up by herself.", Fx(CompanionPickKind.GetsUpOnce, 1f)),
        Pick("Duelist", "Sword", "She reads blows: 15% more often out of their way.", Fx(CompanionPickKind.Dodge, 0.15f)),
        null);

    // ----- Builders -----

    private static CompanionCalling Calling(string name, string style, string styleIcon, string styleText, (string, string, string, SkillStatBuff[], KnackKind, float, ItemDefinition[]) knack,
        CompanionSignature signature, CompanionPick trustedA, CompanionPick trustedB, CompanionPick swornA, CompanionPick swornB, CompanionSignature stand)
    {
        string path = Callings + name + ".asset";
        var calling = AssetDatabase.LoadAssetAtPath<CompanionCalling>(path);
        if (calling == null)
        {
            calling = ScriptableObject.CreateInstance<CompanionCalling>();
            AssetDatabase.CreateAsset(calling, path);
        }

        var so = new SerializedObject(calling);
        so.FindProperty("style").stringValue = style;
        so.FindProperty("styleIcon").stringValue = styleIcon;
        so.FindProperty("styleText").stringValue = styleText;
        SerializedProperty k = so.FindProperty("knack");
        k.FindPropertyRelative("name").stringValue = knack.Item1;
        k.FindPropertyRelative("icon").stringValue = knack.Item2;
        k.FindPropertyRelative("text").stringValue = knack.Item3;
        SerializedProperty buffs = k.FindPropertyRelative("leaderBuffs");
        buffs.arraySize = knack.Item4 != null ? knack.Item4.Length : 0;
        for (int i = 0; i < buffs.arraySize; i++)
        {
            SetBuff(buffs.GetArrayElementAtIndex(i), knack.Item4[i]);
        }

        k.FindPropertyRelative("special").intValue = (int)knack.Item5;
        k.FindPropertyRelative("amount").floatValue = knack.Item6;
        SerializedProperty items = k.FindPropertyRelative("items");
        items.arraySize = knack.Item7 != null ? knack.Item7.Length : 0;
        for (int i = 0; i < items.arraySize; i++)
        {
            items.GetArrayElementAtIndex(i).objectReferenceValue = knack.Item7[i];
        }

        so.FindProperty("signature").objectReferenceValue = signature;
        SetPick(so.FindProperty("trustedA"), trustedA);
        SetPick(so.FindProperty("trustedB"), trustedB);
        SetPick(so.FindProperty("swornA"), swornA);
        SetPick(so.FindProperty("swornB"), swornB);
        so.FindProperty("stand").objectReferenceValue = stand;
        so.ApplyModifiedPropertiesWithoutUndo();
        return calling;
    }

    private static (string, string, string, SkillStatBuff[], KnackKind, float, ItemDefinition[]) Knack(string name, string icon, string text,
        params SkillStatBuff[] buffs) => (name, icon, text, buffs, KnackKind.None, 0f, null);

    private static (string, string, string, SkillStatBuff[], KnackKind, float, ItemDefinition[]) Knack(string name, string icon, string text,
        SkillStatBuff[] buffs, KnackKind special, float amount, params ItemDefinition[] items) => (name, icon, text, buffs, special, amount, items);

    private static SkillStatBuff Buff(StatType stat, float value) => new SkillStatBuff { stat = stat, op = StatModifierOp.Flat, value = value };

    private static SkillStatBuff[] Buffs(params SkillStatBuff[] buffs) => buffs;

    private static void SetBuff(SerializedProperty property, SkillStatBuff buff)
    {
        property.FindPropertyRelative("stat").intValue = (int)buff.stat;
        property.FindPropertyRelative("op").intValue = (int)buff.op;
        property.FindPropertyRelative("value").floatValue = buff.value;
    }

    private static CompanionPick Pick(string name, string icon, string text, params CompanionPickEffect[] effects) =>
        new CompanionPick { name = name, icon = icon, text = text, effects = new List<CompanionPickEffect>(effects) };

    private static CompanionPickEffect Fx(CompanionPickKind kind, float amount, StatusEffectDefinition status = null) =>
        new CompanionPickEffect(kind, amount, status);

    private static void SetPick(SerializedProperty property, CompanionPick pick)
    {
        property.FindPropertyRelative("name").stringValue = pick.name;
        property.FindPropertyRelative("icon").stringValue = pick.icon;
        property.FindPropertyRelative("text").stringValue = pick.text;
        SerializedProperty effects = property.FindPropertyRelative("effects");
        effects.arraySize = pick.effects.Count;
        for (int i = 0; i < pick.effects.Count; i++)
        {
            SerializedProperty effect = effects.GetArrayElementAtIndex(i);
            effect.FindPropertyRelative("kind").intValue = (int)pick.effects[i].kind;
            effect.FindPropertyRelative("amount").floatValue = pick.effects[i].amount;
            effect.FindPropertyRelative("status").objectReferenceValue = pick.effects[i].status;
        }
    }

    private static CompanionSignature Signature(string file, string name, string icon, string text, SignatureAction action, float cooldown,
        AttackDefinition attack = null, float share = 1f, StatusEffectDefinition[] statuses = null, float radius = 6f, float seconds = 8f,
        float heal = 0f, float stamina = 0f, SkillStatBuff[] buffs = null, bool alsoSelf = false, int targets = 1, float reveal = 40f,
        SignatureTrigger trigger = SignatureTrigger.Never, float value = 0f, SkillDefinition look = null, string[] lines = null)
    {
        string path = Signatures + file + ".asset";
        var signature = AssetDatabase.LoadAssetAtPath<CompanionSignature>(path);
        if (signature == null)
        {
            signature = ScriptableObject.CreateInstance<CompanionSignature>();
            AssetDatabase.CreateAsset(signature, path);
        }

        var so = new SerializedObject(signature);
        so.FindProperty("displayName").stringValue = name;
        so.FindProperty("description").stringValue = text;
        so.FindProperty("icon").stringValue = icon;
        so.FindProperty("action").intValue = (int)action;
        so.FindProperty("cooldown").floatValue = cooldown;
        so.FindProperty("attack").objectReferenceValue = attack;
        so.FindProperty("damageShare").floatValue = share;
        SerializedProperty list = so.FindProperty("statuses");
        list.arraySize = statuses != null ? statuses.Length : 0;
        for (int i = 0; i < list.arraySize; i++)
        {
            list.GetArrayElementAtIndex(i).objectReferenceValue = statuses[i];
        }

        so.FindProperty("radius").floatValue = radius;
        so.FindProperty("seconds").floatValue = seconds;
        so.FindProperty("heal").floatValue = heal;
        so.FindProperty("stamina").floatValue = stamina;
        SerializedProperty given = so.FindProperty("buffs");
        given.arraySize = buffs != null ? buffs.Length : 0;
        for (int i = 0; i < given.arraySize; i++)
        {
            SetBuff(given.GetArrayElementAtIndex(i), buffs[i]);
        }

        so.FindProperty("alsoSelf").boolValue = alsoSelf;
        so.FindProperty("targets").intValue = targets;
        so.FindProperty("revealRange").floatValue = reveal;
        so.FindProperty("trigger").intValue = (int)trigger;
        so.FindProperty("triggerValue").floatValue = value;
        so.FindProperty("look").objectReferenceValue = look;
        SerializedProperty says = so.FindProperty("lines");
        says.arraySize = lines != null ? lines.Length : 0;
        for (int i = 0; i < says.arraySize; i++)
        {
            says.GetArrayElementAtIndex(i).stringValue = lines[i];
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        return signature;
    }

    private static void Settings()
    {
        const string path = "Assets/_Project/Resources/CompanionCallingSettings.asset";
        if (AssetDatabase.LoadAssetAtPath<CompanionCallingSettings>(path) == null)
        {
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<CompanionCallingSettings>(), path);
            Made.Add("settings");
        }
    }

    private static StatusEffectDefinition Status(string name) =>
        Need(AssetDatabase.LoadAssetAtPath<StatusEffectDefinition>($"Assets/_Project/Data/Combat/Status/{name}.asset"), name);

    private static SkillDefinition Skill(string name) =>
        Need(AssetDatabase.LoadAssetAtPath<SkillDefinition>($"Assets/_Project/Data/Skills/{name}.asset"), name);

    private static AttackDefinition SkillAttack(string name) => Skill(name).Attack;

    private static ItemDefinition Item(string path) =>
        Need(AssetDatabase.LoadAssetAtPath<ItemDefinition>($"Assets/_Project/Data/Items/{path}.asset"), path);

    private static T Need<T>(T found, string name) where T : Object
    {
        if (found == null)
        {
            throw new System.InvalidOperationException("Missing asset: " + name);
        }

        return found;
    }

    private static void Folder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + name))
        {
            AssetDatabase.CreateFolder(parent.TrimEnd('/'), name);
        }
    }
}
