# Combat animation analysis (2026-12-03)

The user asked: "Analyse combat and look for animation bugs and how we can make combat look and feel better".

This is a read-only analysis: no code, data or scenes were changed. It follows `Docs/CombatFeelAnalysis_2026-11-26.md` (numbers,
the wolf) and the 11-20 animation audit, and doesn't repeat them. Paths are relative to `Assets/_Project/` unless they start with `Docs/`.

## How it was measured

- **The user's own play since 11-27** (`Playtests/20261127-202056.csv`, Hakon's journey, the fullscreen sessions only, the cheat
  session left out): about 5,800 swings.
- **A live player probe** (Play Haven, isolated saves): 11 weapon setups (sword, sword and shield, hand axe, dagger, greatsword,
  warhammer, spear, greataxe, club, runic staff, fists) driven through the real input path (`PlayerStateMachine`). Each one went through
  a light chain, a single light, a heavy, a charged blow, a heavy chain, a dodge out of the wind-up and out of the recovery, guard → counter,
  a guard cut, swings while walking and strafing, and walking out of a swing; then hits while standing, mid wind-up, in a heavy, big
  and knockdown. Every frame's final pose (after foot lock, grip and torso aim) and the four swing layers' states: 16,700 frames.
- **A live enemy probe**: 13 creatures each fought a still, invulnerable player, took a light chain, a heavy and a charged blow, and
  died: 7,650 frames of every bone.
- **Side-view films** of the suspect swings at the blow, frame by frame.
- **The profiler**, with a marker on each blow.

The Editor ran at about 40 fps, so one frame is about 25 ms. A pop here means one frame whose bone speed is at least 2.2x its
neighbours', counted only on normal-length frames (see finding 8 for why).

---

## 0. Verdict

The swing system holds up well. Chains flow, presses show on the body within 0-50 ms (0-2 frames), most one-handed blows land on the
hand's fastest frame, and the enemies' strikes, flinches, staggers and knockdowns play with almost no pops. The bugs left are
specific and fixable:

1. **Three shared two-handed clips land their blow 100-200 ms before the weapon comes down** (greataxe chain, greatsword's middle swing,
   hammer's first swing). Seen on film: the greataxe deals its damage with the axe still over its head.
2. **Dodging out of a swing snaps the pose** on most weapons.
3. **The feet skate**: when the player stops, when an enemy lunges, and in the walk of the small or heavy humanoids.

For feel, the biggest gaps are **hit reactions**: they have no direction for the player or the humanoid enemies, and a hit that
doesn't flinch shows nothing at all.

---

## 1. What the user's play shows (11-27 to 12-03)

| | Count | Share |
|---|---|---|
| Swings: light / rush / heavy / art / bash | 4,640 / 406 / 388 / 312 / 25 | heavy **6.7%** |
| Charged blows (`Move.Charged`) | 150 | 2.6% |
| Whiffs | 1,328 | 23% |
| … no focus target / out of reach / **in reach** | 753 / 426 / **149** | |
| Flinches / swings lost to them | 424 / 133 | |
| Parries / perfect dodges / dodges | 90 / 27 / 611 | |
| Skill damage from Whirling Steel | 6,213 of 6,629 | **94%** |

- Heavies are still rare after the 11-26 buff (+40% for one-handers): 6.7% of swings, against 5-9% before it. The numbers alone didn't
  change the habit. See F3.
- 149 whiffs had the focused enemy within reach. I checked `HitDetector` and found nothing wrong: these are circling targets
  outside the arc, not missed geometry.
- Whirling Steel does nearly all skill damage. That's a balance question for the skills pass, not animation, but worth knowing.

---

## 2. Bugs, ranked

Effort: **S** under half a day, **M** one to two days.

### B1. Two-handed blows land before the weapon comes down (S-M) — seen on film

The Stylized clips **`2H Wide`**, **`2H Wide Back`** and **`2H Cleave`** have their contact at about 0.47-0.48 s, while the
weapon is still raised. Damage, hit stop, sound and sparks all fire then, and the axe comes down 150-200 ms later.

| Attack (clip) | Blow vs the hand's fastest moment | Hand speed at the blow vs its peak |
|---|---|---|
| Axe Sweep (`2H Wide`) | **-132 to -147 ms** | 7.6 of 12.6 m/s |
| Axe Backhand (`2H Wide Back`) | -113 ms | 7.4 of 13.0 |
| Axe Finisher (`2H Cleave`) | -131 ms | 5.1 of 15.1 |
| Greatsword Mid (`2H Wide`) | -98 ms | 7.9 of 10.1 |
| Hammer A (`2H Cleave`) | **-82 to -186 ms** | ~5 of 13-15 |

For comparison, Chop A, Sword Slash A, Greatsword A and the fists land within one frame of their peak. The side film of Axe Sweep, taken
twice, shows the blow frame with the axe overhead and behind the head; it is still overhead four frames later.

This is the trap in the combat-animation notes: on Stylized overhead clips the hand's top speed is often the weapon going *up*. Those
clips were given `DrivenContact` + `BladeLag`, but these three never were.

**Fix:** refit the three clips' contact (`CombatClipKit.FitAttack` with driven contact), check the blade at contact in Play from the
side, then run `CombatSwingTimingTests` and `AttackFlowTests`. The hit delay moves later by about 0.1-0.15 s, which slows those
chains a little. By the user's rule (feel first, numbers after), retune the damage afterwards if needed.

### B2. Dodging out of a swing snaps the pose (S)

On the frame the dodge starts, a hand or foot jumps **18-46 m/s** against 4-20 m/s in the frames around it. This happened for the sword, the sword and
shield, the hand axe, the dagger, the greatsword and the fists. Two causes stack up:
- `OnDodgeStarted` crossfades into the dodge over **0.04 s** (`IntoFullBody(hash, 0.04f, 0f)`), from a pose that is moving fast.
- `PlayerFootLock` lets go of both feet **at once** when a dodge starts (`letGoAtOnce`: weight 0 in one frame).

**Fix:** enter the dodge through `PoseInertializer` when a swing is showing (`Blend(0.1f, fromMotion: true)`). The state still switches at once,
so the dodge stays as responsive as now, but the pose eases over 0.1 s. That is the moving-into-moving case it was built for. Let the
feet go over about 0.05 s instead of in one frame. The dodge's i-frames and movement don't change.

### B3. A hit in a heavy's recovery snaps the torso for one frame (S to find the cause)

A blow landing just after a planted heavy struck made the head jump 24 m/s and the hands 40 m/s for one frame, with no animator state
change. In the same frame the swing went into its held last pose (`ActionSpeed` 0.04), but at normalized time 0.38, mid-clip, not at
its end. The feet barely moved, so it is something applied to the torso. The candidates are `SwingTorsoAim` or `PoseInertializer` reacting
to the hold, or the hold starting too early. Not yet diagnosed: it needs one targeted probe that logs those components' state that frame.

### B4. The planted heavy's legs snap in at the strike (S)

A heavy winds up on the upper body with the legs planted; the whole body takes over `PlantedStrikeLead` (0.12 s) before the blow,
over `PlantedStrikeFade` (0.12 s). Where the clip has already stepped or spun by then, the feet travel to it in a couple of frames:
**28-29 m/s** on the spear's spin (heavy chain) and a hand at 19 m/s on the hammer's heavy chain.

**Fix:** start the hand-over earlier for clips whose legs are far from the planted pose at the strike (lead about 0.2 s), or
hand over through the inertializer. Measure the legs' distance at the hand-over in `AttackFlow`, as it already does for the arms.

### B5. The feet slide into the stance at every stop (M)

When the player stops, Base stays on Combat Locomotion for about **0.55 s** while it blends down to the idle at the tree's centre.
The walk's narrow track (feet ±0.10 m) blends into the wide combat stance (±0.30 m, staggered ±0.4 m), so both feet **slide 20-30 cm**
over about a quarter second with the body standing still. That happens after every walk in combat, and more after a walking swing.
`PlayerFootLock` doesn't catch it: it holds a foot where it lands, but this slide *is* where the clip puts the foot.

**Fix:** a short stop step: when the body stops and a foot is more than about 15 cm from its stance spot, the foot lock lifts and places
it (an arc over 0.15 s) instead of letting it slide. Or play the Kevin Iglesias stop clips, if the pack has them (check the unused list).

### B6. Enemy lunges and strike steps skate (M)

While an enemy strikes, its body is moved but the feet stay locked to it:

| Creature | State | Body speed | Planted foot / body speed (0 = feet hold, 1 = glide) |
|---|---|---|---|
| Draug, Shieldbearer, Lost (Mail) | Strike Lunge / Sword Counter | 8.0 m/s | 1.0 |
| Draug, Shieldbearer | Strike Chop / Wide | ~3 m/s | 1.5-1.7 |
| Lost (Mail) | Sword A | 7.4 m/s | 1.7 |
| Stone Troll | Strike Wide | 2.9 m/s | 2.1 |

A body moved 8 m/s with its feet still reads as being pulled on a string.

**Fix:** move the body only during the strike clip's own stepping frames (measure them as `MonsterStrikeFit` already measures phases),
or let a lunge play the clip's root motion. A shorter shove at contact is the simple version.

### B7. Some humanoids glide when they walk (M, known open)

For comparison, the Huldra's planted foot moves at 0.31 of body speed, which is a real gait. These are much higher:
**Troll Runt 1.0** (pure glide), Shieldbearer 0.91, Stone Troll 0.77, Rootling 0.76, Moss Shaman 0.72-0.78, Small Moss Troll
0.81 (strafing). The Rootling and the small fast ones (Tusse, Runt, capped at 2.2x stride rate) were already open from 11-20.

**Fix:** a humanoid version of `Fit Beast Strides`. Fit each body's locomotion rate to its measured feet, raise the cap where the clip
allows, or slow the chase where it doesn't.

### B8. Editor only: every blow costs a 20-27 ms Editor frame

Every blow, hit or miss, adds an 18-27 ms **EditorLoop** spike in that frame and the next, while the game loop stays at ~14 ms
(profiled with a marker on each blow). It is the Editor reacting to what the blow creates (most likely objects spawned by the ground
impact and effects, which repaint the Hierarchy). A build has no EditorLoop, so the game probably doesn't stutter. Two things follow:
- Playtests **in the Editor** stutter on every blow; judge feel in a build.
- Pooling what a blow spawns would remove it, and save allocations in the build too. Low priority; check `FrameBenchmark` in a build first.

### Smaller notes

- **Undead Knights** (generic rig) have only Move and their strike (`Hit 1`): no flinch, stagger or knockdown state, so blows show only
  `MonsterPose`'s recoil.
- The **Black Widow** has no skinned bones (procedural legs), so this probe can't see it. Its IK legs need their own check.
- The dagger's `1H Thrust` kicks its left foot at 4-5 m/s on one frame at 0.14 of the clip, on every press. That is the clip itself,
  and minor.

---

## 3. Making it look and feel better, ranked

### F1. Hit reactions with a direction (M)

The player has one flinch per stance (`Hit 1H/2H/Polearm/Unarmed`) whatever side the blow came from. Humanoid enemies flinch
only from the front; from behind only `MonsterPose` tips them. Unused clips already in the project cover all directions:
`H_Get Hit_Front_Left`, `_Front_Right`, `_Back_Left`, `_Back_Right`, `_Left` and `_Right` (Kevin Iglesias, with masks), plus UAL `Hit_Chest` and
`Hit_Head` (`Docs/UnusedAnimations_2026-11-25.md`). Pick by the blow's direction relative to facing, as the wolf's Hit Left/Right already
does. Being hit from behind would then *look* like it, which also teaches the player to watch their back in crowds (the 11-26 deaths
were crowds of 5-7).

### F2. Show the hits that don't flinch (S-M)

`ResolveHitReaction` deliberately shows nothing on a body that is swinging, dodging or pushing through, so a swing isn't cut. The result is
that a hit taken mid-swing doesn't show at all. Add a light, additive jolt on the upper body (UAL `Hit_Chest`, 0.33 s, about 35% weight)
that plays over the swing without cancelling it. That is how armoured trades read in Elden Ring and No Rest for the Wicked, and the 133
swings lost to flinches would sit beside visible hits that *didn't* cost the swing.

### F3. Make heavies read bigger, not just hit harder (S-M)

Damage didn't move the habit (still 6.7% of swings). What players choose is what they *see* pay off:
- Extend the exaggeration (`SwingExaggeration`, now only the sword's heavy and finisher and the axe's heavy and charged) to the
  greatsword, hammer, greataxe and spear heavies, and try a strength of 0.5 (the 11-26 doc called 0.35 moderate).
- Fix B1 and B4 first: a heavy whose blow lands early, or whose legs snap in, reads as weak however hard it hits.
- A held contact frame on heavies only: 2 frames of the attacker's own pose on top of hit stop. The 11-26 round left it out; it is
  the cheapest "weight" there is. Try it on one weapon.

### F4. A contact test that looks at the blade (S-M)

B1 got through because the checks measure the hand. Add a test over every player attack: at the contact frame, the weapon's tip must
be moving toward the swing direction and must not be above the head. It samples the clip on a bare rig, as `AttackFlow` does. This
automates the "look at the blade at contact" rule from the 11-15 notes, so a refit or a new clip can't land early again.

### F5. Enemy strikes that step (with B6)

Fixing the skate is also the feel gain: a Draug's lunge that plants a foot reads as a lunge, and gives the player the step
as a cue to dodge.

---

## 4. What I'd leave alone

- **Chains and the press-to-motion time.** Presses show within 0-2 frames, and chains move between swings with very few pops.
  The 11-20 hand-over rules work.
- **Enemy strikes, flinches, staggers and knockdowns.** Almost no pops on any of the 13 creatures, apart from finger bones.
  The wolf's pounce and flinch from 11-26 play cleanly.
- **Hit detection.** The in-reach whiffs are circling targets, not missing geometry.

---

## 5. Decisions for the user

1. **Bugs B1-B4 and B8's pooling:** fix now? They need no design call; B1 makes the greataxe, greatsword and hammer chains a little slower
   until damage is retuned.
2. **F1 and F2 (hit reactions):** directions for the player only, or for humanoid enemies too (recommended: both)?
3. **F3:** exaggeration strength 0.5 on all heavies, and try a held contact frame on one weapon?
4. **B5-B7 (skating):** worth a round now, or after the next playtest?

Probes: `AgentScripts/CombatAnimationProbe/` (`PlayerMoves`, `Enemies` and `FilmBlows` evals, and the two analysis scripts). Run them again
after each fix to compare against the numbers above.

## 6. Fixes built (2026-12-03, "do fix 1-5"): B1-B7, not yet played

Measured with the same probes in isolated Play, before → after.

| Fix | What changed | Measured |
|---|---|---|
| B1 two-handed contact | Two-handed attacks are timed by the weapon head, 0.8 m along the grip, not the wrist. 7 combo moves re-timed: hit 0.48 → 0.62 s (Axe Sweep/Backhand, Greatsword Mid/Backhand) and 0.47 → 0.58 s (Axe Finisher, Hammer A, Hammer Rush) | CombatSwingTimingTests pass on the head timing. **Two-handed weapons now swing a little slower.** |
| B2 dodge out of a swing | A dodge from an action blends over 0.1 s, and the foot lock carries the feet with the body while dodging or dashing | Worst-bone speed at the dodge: median 20.8 → 13.0 m/s, max 46 → 32 |
| B3 torso snap | Cause: a guard-point block reaction replaced the planted wind-up. While attacking without guarding, the reaction is skipped | No more Guard Shield Hit in a heavy. The strike whip now plays at the blow (+0.09 s), not 0.25 s before it |
| B4 planted heavy legs | Hand-over 0.12 → 0.2 s, and the strike clip starts where its blow meets the hit | Planted hand-over: median 10.4 → 7.5 m/s, max 50 → 18 |
| B5 stop slide | A foot far from its spot when standing steps back in (0.2 s, a small lift) instead of sliding | Walk-to-swing slide 30 → 15 m. The total slide over all moves fell from 130 m to 105 m |
| B6 enemy lunge skate | A charge's wind-up rises to the top of the backswing, the legs run while the body covers the ground, and the strike plays from the top so its blow lands as the run ends. The wind-up's coil lets go over 0.12 s; it used to drop in one frame | Lunge glide: Draug 1.01 → 0.48, Shieldbearer 0.91 → 0.59. Pop when the charge starts: 50-58 cm → none |
| B7 humanoid walk glide | New tool *Safe Haven › Tools › Fit Humanoid Strides*: each humanoid's walk and run speeds are measured on its own body. 22 enemy prefabs were updated (the Draug's walk was set to 0.66; it measures 1.00) | Troll Runt walk glide 1.00 → 0.22. HumanoidStrideTests checks all of them |

Still left: the Lost's Sword A → Sword B chain moves the hand about 40 cm in one frame at the blow. This was there before (123 cm in the baseline) and is not part of these fixes.

## 7. Round two (2026-12-03, "do recommended + 1 and 2"), not yet played

| Item | What changed | Measured |
|---|---|---|
| Enemy skate when hit | It wasn't the strikes: it was **knockback**, which moved the body at one speed for 0.1-0.15 s and stopped dead. Now it is a skid: fast at the blow, slowing to a stop, over half as long again (the same distance) | Glide while shoved: Draug Hit Heavy 0.90 → 0.60, Lost 0.89 → 0.66, Shieldbearer Strike Wide 2.66 → 1.49, Stone Troll 2.34 → 1.81 (above 1 is the strike clip's own steps on top) |
| A dodged charge | Past where it should have met its target, a charge slows to 0.3 of its speed over its overrun. A humanoid whose charge missed stumbles (its Stagger clip) during the time it stands exposed. A slowed charge stops testing for hits below half its speed, so the window a dodge must beat is as long as before. Leaping charges (wolves) keep their pace | Staged dodge, Draug, 3 of 3: legs run at 8 m/s, strike, the body slows to about 2 m/s, then a 0.7 s stumble, then Locomotion |
| F1 hits with a direction, F2 hits that don't flinch | **The "unused directional hit clips" in §3 are the Malbers horse's** (`H_Get Hit_*`); no person in the project has directional hit clips. Instead the spine, chest and head bend away from every blow the way it travelled (HitJolt, 16° for a flinch, 60% of that for a hit that doesn't flinch), on top of whatever plays: from behind the body pitches forward, from a side it bends over. The player gets it for every hit, including mid-swing, mid-dodge and a guard point during a planted heavy. Humanoid monsters get it with every whole-body recoil they already had. A harder blow takes over from the bend already showing, without snapping back to straight | HitJoltTests (on the player's rig) |
| Foot slide check (item 7) | The rises after round one were noise between runs: walkswing measured 3001, 1483 and 3320 cm in three runs. One real snap: Combat Idle → Combat Turn blended in 0.1 s from the wide stance to the turn clip's narrow one (both feet 8-11 cm in a frame). The idle ↔ turn blends are now 0.25 s | - |

Still open:
- **Legs stepping on the spot when a swing stops the walk.** For a few frames, combat locomotion keeps stepping while the body has almost stopped (below 0.3 m/s). This is most of "walkswing". It was there in the first measurement, and the legs' Speed is damped by only 0.08 s, so the cause is likely in how the combat strafe tree plays at near-zero speed.
- **The Huldra's Strike Claw restarting into itself in a combo.** Its finger and head bones jump 36-43 cm on each restart.
- **The Lost's Sword A → Sword B hand jump** (see §6).
