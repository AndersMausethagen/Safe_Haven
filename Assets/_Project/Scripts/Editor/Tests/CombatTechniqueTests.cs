using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Edit Mode tests for skill-based combat: the combo chain's timing, guard and parry, poise, and that the
/// project's weapons, animations, effects and sounds are wired up.</summary>
public sealed class CombatTechniqueTests
{
    private CombatTechniqueSettings rules;

    [SetUp]
    public void SetUp() => rules = ScriptableObject.CreateInstance<CombatTechniqueSettings>();

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(rules);

    [Test]
    public void Chain_PressesAreJudgedAgainstTheSwingBefore()
    {
        // A swing that lands at 0.25 s and can chain at 0.45 s.
        Assert.AreEqual(ChainPress.Early, ComboRules.Judge(0.1f, 0.25f, 0.45f, rules), "before it lands: mashing");
        Assert.AreEqual(ChainPress.InTime, ComboRules.Judge(0.26f, 0.25f, 0.45f, rules), "landed, well before recovery");
        Assert.AreEqual(ChainPress.Rhythm, ComboRules.Judge(0.42f, 0.25f, 0.45f, rules), "right as it recovers");
        Assert.AreEqual(ChainPress.Rhythm, ComboRules.Judge(0.45f + rules.RhythmLate * 0.5f, 0.25f, 0.45f, rules));
        Assert.AreEqual(ChainPress.InTime, ComboRules.Judge(0.45f + rules.ChainGrace * 0.9f, 0.25f, 0.45f, rules), "a little late still chains");
        Assert.AreEqual(ChainPress.Late, ComboRules.Judge(0.45f + rules.ChainGrace + 0.05f, 0.25f, 0.45f, rules));
        Assert.AreEqual(ChainPress.Late, ComboRules.Judge(float.PositiveInfinity, 0.25f, 0.45f, rules), "no swing before");
    }

    [Test]
    public void Chain_WalksForward_AndStartsOverAfterTheFinisherAFumbleOrALatePress()
    {
        Assert.AreEqual(0, ComboRules.NextStep(-1, 3, ChainPress.InTime, false), "first swing");
        Assert.AreEqual(1, ComboRules.NextStep(0, 3, ChainPress.InTime, false));
        Assert.AreEqual(2, ComboRules.NextStep(1, 3, ChainPress.Rhythm, false), "to the finisher");
        Assert.AreEqual(0, ComboRules.NextStep(2, 3, ChainPress.InTime, false), "after the finisher");
        Assert.AreEqual(0, ComboRules.NextStep(1, 3, ChainPress.InTime, true), "a fumbled chain starts over");
        Assert.AreEqual(0, ComboRules.NextStep(1, 3, ChainPress.Late, false));
        Assert.AreEqual(0, ComboRules.NextStep(0, 1, ChainPress.InTime, false), "a one-swing weapon");
    }

    [Test]
    public void Mashing_OnlyEverRepeatsTheFirstSwing_WhileTimedPressesReachTheFinisher()
    {
        // Mashing: every swing gets an early press (fumble) before the in-time one that starts it.
        int step = -1;
        for (int i = 0; i < 6; i++)
        {
            step = ComboRules.NextStep(step, 3, ChainPress.InTime, fumbled: i > 0);
            Assert.AreEqual(0, step);
        }

        // Timing: on the rhythm every time.
        step = -1;
        int rhythm = 0;
        for (int i = 0; i < 3; i++)
        {
            step = ComboRules.NextStep(step, 3, ChainPress.Rhythm, false);
            rhythm = step > 0 ? ComboRules.NextRhythm(rhythm, ChainPress.Rhythm, rules) : 0;
        }

        Assert.AreEqual(2, step, "reaches the finisher");
        Assert.AreEqual(2, rhythm);
        Assert.Greater(ComboRules.DamageMultiplier(rhythm, rules), 1f);
        Assert.AreEqual(1f, ComboRules.SpeedMultiplier(rhythm, rules), 1e-5f, "deliberate by default: timing never speeds swings up");
        Assert.AreEqual(0, ComboRules.NextRhythm(rhythm, ChainPress.InTime, rules), "off the rhythm clears it");
        Assert.AreEqual(rules.MaxRhythm, ComboRules.NextRhythm(rules.MaxRhythm, ChainPress.Rhythm, rules), "capped");
    }

    [Test]
    public void Guard_ParriesJustAfterRaising_BlocksLater_AndBreaksWithoutStamina()
    {
        Vector3 facing = Vector3.forward;
        Vector3 fromFront = Vector3.back; // the hit travels toward the player's face
        float window = rules.ParryWindow;
        Assert.AreEqual(GuardOutcome.None, GuardRules.Resolve(false, 1f, facing, fromFront, rules.BlockArc, window, 100f, 10f));
        Assert.AreEqual(GuardOutcome.Parried, GuardRules.Resolve(true, window * 0.5f, facing, fromFront, rules.BlockArc, window, 100f, 10f));
        Assert.AreEqual(GuardOutcome.Blocked, GuardRules.Resolve(true, window + 0.1f, facing, fromFront, rules.BlockArc, window, 100f, 10f));
        Assert.AreEqual(GuardOutcome.GuardBroken, GuardRules.Resolve(true, window + 0.1f, facing, fromFront, rules.BlockArc, window, 5f, 10f));
        Assert.AreEqual(GuardOutcome.None, GuardRules.Resolve(true, window * 0.5f, facing, Vector3.forward, rules.BlockArc, window, 100f, 10f),
            "a hit from behind isn't covered, not even by a fresh guard");
        Assert.AreEqual(GuardOutcome.None, GuardRules.Resolve(true, window * 0.5f, facing, Vector3.down, rules.BlockArc, window, 100f, 10f),
            "a fall (a blow from no side) is never parried");
        Assert.AreEqual(GuardOutcome.None, GuardRules.ResolveShield(120f, facing, Vector3.up, HitTechnique.None),
            "nor does a creature's shield take a trap's spikes from below");
    }

    [Test]
    public void FocusAndRegain_ComeFromFighting_NotFromCratesOrParriedBlows()
    {
        var player = new GameObject("player").AddComponent<Combatant>();
        var foe = new GameObject("foe").AddComponent<Combatant>();
        var crate = new GameObject("crate").AddComponent<Combatant>();
        try
        {
            player.SetFaction(Faction.Player);
            foe.SetFaction(Faction.Enemy);
            crate.SetFaction(Faction.Neutral);
            var foeBody = foe.gameObject.AddComponent<Damageable>();
            var crateBody = crate.gameObject.AddComponent<Damageable>();
            var swing = new DamageInfo(player, null, 10f, DamageType.Physical, false, Vector3.zero, Vector3.forward, 0f, HitTechnique.Melee);
            var landed = new DamageResult(10f, 10f, 10f, false, false, DamageType.Physical);
            Assert.IsTrue(FightBlows.Counts(player, foeBody, swing, landed));
            Assert.IsFalse(FightBlows.Counts(player, crateBody, swing, landed), "a crate is no fight");
            Assert.IsFalse(FightBlows.Counts(player, foeBody, swing, new DamageResult(10f, 10f, 10f, false, false, DamageType.Physical, GuardOutcome.Parried)),
                "nor a parried blow");
            Assert.IsFalse(FightBlows.Counts(player, foeBody, swing, new DamageResult(10f, 10f, 0f, false, false, DamageType.Physical)),
                "nor one a floor held off");
            Assert.Greater(PlayerFocus.ForBlow(HitTechnique.Melee, rules), 0f);
            Assert.AreEqual(0f, PlayerFocus.ForBlow(HitTechnique.Melee | HitTechnique.Ability, rules), "an ability's blow pays nothing");
            Assert.AreEqual(PlayerFocus.ForSwing(new SwingInfo(SwingKind.Heavy, null, 0, 1, 0, 1f, HitTechnique.Heavy, Vector3.forward), 1, rules),
                PlayerFocus.ForBlow(HitTechnique.Melee | HitTechnique.Heavy, rules), 1e-4f, "a blow is worth what a swing pays a target");
        }
        finally
        {
            Object.DestroyImmediate(player.gameObject);
            Object.DestroyImmediate(foe.gameObject);
            Object.DestroyImmediate(crate.gameObject);
        }
    }

    [Test]
    public void Poise_BreaksAtZero_Refills_AndRecoversAfterADelay()
    {
        var poise = new PoiseMeter(30f, 2f, 15f);
        Assert.IsFalse(poise.Hit(10f, 0f));
        Assert.IsFalse(poise.Hit(10f, 0.5f));
        Assert.AreEqual(10f, poise.Current, 1e-4f);
        poise.Tick(1f, 1f);
        Assert.AreEqual(10f, poise.Current, 1e-4f, "no recovery right after a hit");
        poise.Tick(3f, 1f);
        Assert.AreEqual(25f, poise.Current, 1e-4f);
        Assert.IsTrue(poise.Hit(40f, 3.1f), "a heavy hit breaks it");
        Assert.AreEqual(30f, poise.Current, 1e-4f, "and it refills");
        Assert.IsFalse(poise.Hit(0f, 4f));
    }

    [Test]
    public void MonsterPose_CoilsThroughTheWindUp_LungesAtTheHit_AndSettles()
    {
        Assert.AreEqual(0f, AttackPose.Attack(0f, 0.6f).Lean, 1e-4f, "starts at rest");
        Assert.Greater(AttackPose.Attack(0.55f, 0.6f).Lean, AttackPose.Attack(0.3f, 0.6f).Lean * 2f, "the coil speeds up near the end");
        Assert.Less(AttackPose.Attack(0.55f, 0.6f).Shift, 0f, "draws back before the hit");
        Assert.Greater(AttackPose.Attack(0.6f + AttackPose.StrikeSeconds * 0.9f, 0.6f).Shift, 0.2f, "lunges at the hit");
        AttackPose.Pose settled = AttackPose.Attack(0.6f + AttackPose.StrikeSeconds + AttackPose.SettleSeconds, 0.6f);
        Assert.AreEqual(0f, settled.Lean, 1e-3f);
        Assert.AreEqual(1f, settled.Height, 1e-3f);
        Assert.AreNotEqual(0f, AttackPose.Stagger(0.1f, 1f).Sway, "staggered monsters sway");
        Assert.AreEqual(0f, AttackPose.Stagger(1f, 1f).Lean, 1e-4f, "and stop when it ends");
    }

    [Test]
    public void MonsterPose_AChargesCoil_LetsGoOverTheStrike_NotInOneFrame()
    {
        AttackPose.Pose coiled = AttackPose.Attack(0.6f, 0.6f);
        AttackPose.Pose released = AttackPose.ChargeRelease(0f);
        Assert.AreEqual(coiled.Lean, released.Lean, 1e-3f, "it starts from the coil it reached");
        Assert.AreEqual(coiled.Shift, released.Shift, 1e-3f);
        Assert.AreEqual(coiled.Height, released.Height, 1e-3f);
        float frame = 1f / 60f;
        Assert.Less(coiled.Lean - AttackPose.ChargeRelease(frame).Lean, coiled.Lean * 0.3f, "a frame lets go of under a third of the lean");
        AttackPose.Pose rest = AttackPose.ChargeRelease(AttackPose.StrikeSeconds);
        Assert.AreEqual(0f, rest.Lean, 1e-4f, "and it is at rest by the strike's end");
        Assert.AreEqual(0f, rest.Shift, 1e-4f);
        Assert.AreEqual(1f, rest.Height, 1e-4f);
        Assert.Greater(AttackPose.ChargeRelease(AttackPose.StrikeSeconds * 0.5f).Lean, 0f, "never past rest");
    }

    [Test]
    public void MonsterPose_ANewBlowTakesOverFromTheLungeShowing_NotFromRest()
    {
        // The last blow landed 0.2 s ago: still lunged forward and leaning in.
        AttackPose.Pose lunging = AttackPose.Attack(0.6f + 0.2f, 0.6f);
        Assert.Greater(lunging.Shift, 0.1f);
        AttackPose.Pose next = AttackPose.Attack(0f, 0.6f);
        AttackPose.Pose atOnce = AttackPose.WithCarry(next, lunging, 0f);
        Assert.AreEqual(lunging.Shift, atOnce.Shift, 1e-4f, "the frame the next blow starts shows the lunge it had");
        Assert.AreEqual(lunging.Lean, atOnce.Lean, 1e-4f);
        Assert.AreEqual(lunging.Height, atOnce.Height, 1e-4f);
        AttackPose.Pose aFrame = AttackPose.WithCarry(AttackPose.Attack(1f / 60f, 0.6f), lunging, 1f / 60f);
        Assert.Less(Mathf.Abs(aFrame.Shift - lunging.Shift), 0.1f, "and lets go of it over frames, not in one");
        AttackPose.Pose later = AttackPose.WithCarry(next, lunging, AttackPose.CarrySeconds);
        Assert.AreEqual(next.Shift, later.Shift, 1e-5f, "gone after Carry Seconds");
        Assert.AreEqual(next.Lean, later.Lean, 1e-5f);
    }

    [Test]
    public void Focus_IsEarnedByLandingHits_MoreForFinishersHeavySwingsAndCounters()
    {
        var light = new SwingInfo(SwingKind.Light, null, 0, 3, 0, 1f, HitTechnique.None, Vector3.forward);
        var finisher = new SwingInfo(SwingKind.Light, null, 2, 3, 0, 1f, HitTechnique.Finisher, Vector3.forward);
        var heavy = new SwingInfo(SwingKind.Heavy, null, 0, 3, 0, 1f, HitTechnique.Heavy, Vector3.forward);
        var counter = new SwingInfo(SwingKind.Light, null, 0, 3, 0, 1f, HitTechnique.Counter, Vector3.forward);
        Assert.AreEqual(0f, PlayerFocus.ForSwing(light, 0, rules), "a whiff earns nothing");
        float one = PlayerFocus.ForSwing(light, 1, rules);
        Assert.Greater(one, 0f);
        int most = rules.FocusTargetsCounted;
        Assert.Greater(most, 2, "cutting through a pack pays for more than two (2026-11-25)");
        Assert.AreEqual(one * 2f, PlayerFocus.ForSwing(light, 2, rules), 1e-4f, "each target counts");
        Assert.AreEqual(one * most, PlayerFocus.ForSwing(light, most + 3, rules), 1e-4f, "up to Focus Targets Counted");
        Assert.AreEqual(one * 2f, PlayerFocus.ForSwing(finisher, 1, rules), 1e-4f);
        Assert.AreEqual(one * 1.5f, PlayerFocus.ForSwing(heavy, 1, rules), 1e-4f);
        Assert.AreEqual(one * 1.5f, PlayerFocus.ForSwing(counter, 1, rules), 1e-4f);
        Assert.Greater(rules.FocusOnParry, one * 3f, "a parry is worth more than trading hits");
    }

    // The user, 2026-11-25: "the player should get focus from being hit" and "the more enemies that are engaging ... should increase
    // the rate". Blows earn by the share of health they take; every gain is worth more in a crowd, never less alone, and capped.
    [Test]
    public void Focus_ComesFromBlowsTaken_ByTheShareOfHealth_AndFasterInACrowd()
    {
        Assert.AreEqual(0f, PlayerFocus.ForHurt(0f, 200f, rules), "nothing taken, nothing earned");
        float tenth = PlayerFocus.ForHurt(20f, 200f, rules);
        Assert.Greater(tenth, 0f);
        Assert.AreEqual(tenth * 2f, PlayerFocus.ForHurt(40f, 200f, rules), 1e-4f, "twice the share, twice the Focus");
        Assert.AreEqual(tenth, PlayerFocus.ForHurt(40f, 400f, rules), 1e-4f, "by share of health, not the raw number");
        Assert.AreEqual(rules.FocusWhenHurt, PlayerFocus.ForHurt(900f, 200f, rules), 1e-4f, "a blow past the whole bar counts as the bar");

        Assert.AreEqual(1f, PlayerFocus.CrowdScale(0, rules), 1e-4f, "no crowd: as it was");
        Assert.AreEqual(1f, PlayerFocus.CrowdScale(1, rules), 1e-4f, "one foe: as it was");
        Assert.Greater(PlayerFocus.CrowdScale(3, rules), PlayerFocus.CrowdScale(2, rules), "more foes, more Focus");
        Assert.Greater(PlayerFocus.CrowdScale(2, rules), 1f);
        Assert.AreEqual(rules.FocusCrowdMost, PlayerFocus.CrowdScale(50, rules), 1e-4f, "capped");
    }

    // Focus is kept in circles (the user, 2026-11-24): full ones count, the one filling is a share, and there are at most three.
    [Test]
    public void Focus_IsKeptInCircles()
    {
        Assert.AreEqual(0, PlayerFocus.CirclesIn(99f, 100f, 3), "not full yet");
        Assert.AreEqual(0.99f, PlayerFocus.FillingOf(99f, 100f, 3), 1e-4f);
        Assert.AreEqual(1, PlayerFocus.CirclesIn(100f, 100f, 3));
        Assert.AreEqual(0f, PlayerFocus.FillingOf(100f, 100f, 3), 1e-4f, "the next starts empty");
        Assert.AreEqual(2, PlayerFocus.CirclesIn(240f, 100f, 3));
        Assert.AreEqual(0.4f, PlayerFocus.FillingOf(240f, 100f, 3), 1e-4f, "spending one keeps what the next had filled");
        Assert.AreEqual(3, PlayerFocus.CirclesIn(300f, 100f, 3));
        Assert.AreEqual(1f, PlayerFocus.FillingOf(300f, 100f, 3), 1e-4f, "all full");
        Assert.AreEqual(3, PlayerFocus.CirclesIn(450f, 100f, 3), "never more than there are");
        Assert.AreEqual(1, PlayerFocus.CirclesIn(99.9995f, 100f, 3), "float dust doesn't cost a circle");

        var defaults = ScriptableObject.CreateInstance<CombatTechniqueSettings>();
        Assert.AreEqual(3, defaults.FocusCircles);
        Assert.AreEqual(defaults.FocusPerCircle * 3f, defaults.FocusMax, 1e-3f);
        Object.DestroyImmediate(defaults);
    }

    // Priced by kind since 2026-11-27 (SkillPriceTests): a technique none, a power one or two circles, an ultimate the full bar; a weapon
    // art's own skill takes none, as the art pays (PlayerCombat).
    [Test]
    public void EverySkill_TakesTheFocusOfItsKind()
    {
        int skills = 0;
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:SkillDefinition"))
        {
            var skill = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            int least = skill.Kind == SkillKind.Power ? 1 : skill.Kind == SkillKind.Ultimate ? 3 : 0;
            int most = skill.Kind == SkillKind.Power ? 2 : least;
            Assert.That(skill.FocusCircles, Is.InRange(least, most), skill.name);
            skills++;
        }

        Assert.Greater(skills, 5);
    }

    [Test]
    public void GearWeight_DecidesTheDodge()
    {
        var settings = ScriptableObject.CreateInstance<PlayerMovementSettings>();
        try
        {
            Assert.AreEqual(DodgeStyle.Quickstep, settings.StyleFor(0f));
            Assert.AreEqual(DodgeStyle.Roll, settings.StyleFor((settings.LightLoad + settings.HeavyLoad) * 0.5f));
            Assert.AreEqual(DodgeStyle.HeavyRoll, settings.StyleFor(settings.HeavyLoad + 1f));
            DodgeShape quick = settings.ShapeOf(DodgeStyle.Quickstep), heavy = settings.ShapeOf(DodgeStyle.HeavyRoll);
            Assert.Less(quick.distance * quick.stamina, heavy.distance * heavy.stamina, "light gear dodges cheaper");
            Assert.Greater(heavy.duration, quick.duration, "heavy gear dodges slower");
        }
        finally
        {
            Object.DestroyImmediate(settings);
        }
    }

    [Test]
    public void PlayerPrefab_HasAHumanBody_TheNewSystems_AndItsAnimations()
    {
        var player = AssetDatabase.LoadAssetAtPath<GameObject>(CombatAnimationSetup.PlayerPrefabPath);
        var animator = player.GetComponent<Animator>();
        Assert.IsTrue(animator.avatar.isHuman);
        Assert.AreEqual("SK_Hu_M_FullBodyAvatar", animator.avatar.name);
        Assert.IsNotNull(player.GetComponent<PlayerFocus>());
        Assert.IsNotNull(player.GetComponent<PlayerEating>());
        Assert.IsNotNull(player.GetComponent<PlayerGuard>());
        var controller = (UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController;
        var fullBody = controller.layers.First(l => l.name == CombatAnimationSetup.FullBodyLayer).stateMachine.states.Select(s => s.state.name).ToList();
        CollectionAssert.IsSubsetOf(new[] { "Sword A", "Sword Heavy", "Quickstep", "Roll", "Heavy Roll" }, fullBody);
        var upper = controller.layers.First(l => l.name == "Upper Body").stateMachine.states.Select(s => s.state.name).ToList();
        CollectionAssert.Contains(upper, "Consume");
    }

    [Test]
    public void QuaterniusLibraries_UseTheirOwnSetup_SoBodiesStayUpright()
    {
        foreach (string path in new[] { CombatAnimationSetup.LibraryPath, CombatAnimationSetup.Library1Path })
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            Assert.IsTrue(importer.bakeAxisConversion, path);
            Assert.AreEqual("Armature/root", importer.motionNodeName, path);
            SkeletonBone armature = importer.humanDescription.skeleton.First(b => b.name == "Armature");
            Assert.Less(Quaternion.Angle(armature.rotation, Quaternion.identity), 1f, "the avatar's stored pose matches the converted axes");
        }
    }

    // 2026-11-01 planted every swing to stop foot glide; 2026-11-15 (the user: "locks the player in place") the player walks
    // through and out of swings again, by weapon, with the swing on the arms over the walking legs so nothing skates.
    [Test]
    public void ASwing_LetsThePlayerWalk_OnTheArmsOverTheLegs()
    {
        CombatTechniqueSettings rules = Resources.Load<CombatTechniqueSettings>(CombatTechniqueSettings.ResourceName);
        Assert.Greater(rules.SwingMoveSpeed, 0f, "the player walks out of the follow-through");
        Assert.Greater(rules.HeavyMoveSpeed, 0f);
        Assert.Less(rules.HeavyMoveSpeed, rules.SwingMoveSpeed, "a heavy swing lets go of the feet less");

        // Walking hands the swing from the whole body to the arms, so every swing has to be on both.
        var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(CombatAnimationSetup.PlayerControllerPath);
        var full = controller.layers.First(l => l.name == CombatAnimationSetup.FullBodyLayer).stateMachine.states.Select(s => s.state.name);
        var arms = controller.layers.First(l => l.name == "Attack Arms").stateMachine.states.Select(s => s.state.name).ToList();
        CollectionAssert.IsSubsetOf(full.Where(state => state != "Quickstep" && state != "Quickstep Get Up" && state != "Roll" && state != "Heavy Roll" && state != "Knockdown"), arms, "every swing can go on the arms");
    }

    [Test]
    public void Footsteps_AreSoft_AndGrassHasItsOwn()
    {
        var sounds = Resources.Load<AudioSettingsDefinition>(AudioSettingsDefinition.ResourceName);
        Assert.IsNotNull(sounds.FootstepGrass);
        foreach (SoundDefinition step in new[] { sounds.FootstepGrass, sounds.Footstep, sounds.FootstepOn("Forest Soil") })
        {
            Assert.IsTrue(step.HasClips, step.name);
            Assert.LessOrEqual(step.Volume, 0.35f, $"{step.name} is meant to be barely heard");
        }
    }

    [Test]
    public void SlashArc_IsAFlatSectorOfTheAttacksReach_AndShared()
    {
        Mesh mesh = SlashEffect.MeshFor(120f, 2f, false);
        Assert.AreEqual(2f, mesh.bounds.max.z, 0.01f);
        Assert.AreEqual(Mathf.Sin(60f * Mathf.Deg2Rad) * 2f, mesh.bounds.max.x, 0.01f);
        Assert.AreEqual(0f, mesh.bounds.size.y, 1e-4f);
        Assert.AreSame(mesh, SlashEffect.MeshFor(120f, 2f, false));
        Assert.AreNotSame(mesh, SlashEffect.MeshFor(120f, 2f, true), "the reverse sweep has its own uvs");
        Assert.AreEqual(0f, mesh.uv.Min(u => u.x), 1e-4f);
        Assert.AreEqual(1f, mesh.uv.Max(u => u.x), 1e-4f);
    }

    [Test]
    public void ProjectWeapons_HaveTimedChains_WhoseAnimationsExist()
    {
        var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(CombatAnimationSetup.PlayerControllerPath);
        var states = controller.layers.First(l => l.name == "Upper Body").stateMachine.states.Select(s => s.state.name).ToList();
        foreach (string name in new[] { "IronSword", "Fists", "StoneAxe", "Greataxe", "Spear" })
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{CombatAnimationSetup.WeaponFolder}/{name}.asset");
            Assert.IsNotNull(weapon, name);
            Assert.GreaterOrEqual(weapon.ComboLength, 2, $"{name} has a chain");
            foreach (AttackDefinition attack in weapon.Combo.Append(weapon.HeavyAttack).Append(weapon.CounterAttack).Where(a => a != null))
            {
                Assert.IsNotEmpty(attack.AnimationState, attack.name);
                CollectionAssert.Contains(states, attack.AnimationState, $"{attack.name} plays a state the controller has");
                Assert.Less(attack.HitDelay, attack.RecoveryTime, $"{attack.name} lands before it recovers");
                Assert.Greater(attack.PoiseDamage, 0f, attack.name);
            }
        }

        var sword = AssetDatabase.LoadAssetAtPath<WeaponDefinition>($"{CombatAnimationSetup.WeaponFolder}/IronSword.asset");
        Assert.Greater(sword.HeavyAttack.PoiseDamage, sword.ComboStep(0).PoiseDamage, "the heavy swing breaks poise faster");
        Assert.Greater(sword.ComboStep(2).WeaponDamageRatio, sword.ComboStep(0).WeaponDamageRatio, "the finisher hits harder");
        CollectionAssert.IsSubsetOf(new[] { "Guard", "Guard Shield", "Parry", "Guard Break", "Knockback" }, states);
    }

    [Test]
    public void ProjectFeel_HasEffectsAndSounds_ForEveryTechnique()
    {
        CombatFeelSettings feel = CombatFeelSettings.Current;
        foreach (GameObject effect in new[] { feel.HitEffect, feel.CriticalHitEffect, feel.BlockEffect, feel.ParryEffect, feel.StaggerEffect, feel.PerfectDodgeEffect })
        {
            Assert.IsNotNull(effect);
            Assert.IsNotNull(effect.GetComponent<PooledEffect>(), $"{effect.name} returns itself to the pool");
        }

        Assert.IsNotNull(feel.SlashMaterial);
        var sounds = Resources.Load<AudioSettingsDefinition>(AudioSettingsDefinition.ResourceName);
        foreach (SoundDefinition sound in new[] { sounds.Swing, sounds.Hit, sounds.Block, sounds.Parry, sounds.GuardBreak, sounds.Stagger, sounds.Footstep, sounds.RainLoop })
        {
            Assert.IsNotNull(sound);
            Assert.IsTrue(sound.HasClips, sound.name);
        }

        Assert.AreNotSame(sounds.Footstep, sounds.FootstepOn("Forest Grass"), "grass layers get their own steps");
        Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<CombatTechniqueSettings>(CombatAnimationSetup.SettingsPath));
    }
}
