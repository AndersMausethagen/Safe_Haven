# Combat and animation review, 2026-12-03

Asked for by the user: "send a technical animator agent to look at how animations are coded and set up ... send a combat designer to
look at combat ... implement suggested solutions". Two read-only reviews ran in parallel; their findings are condensed here, with what
was built marked. [V] = verified in code, data or logs by the reviewer; [I] = inferred.

## A. Animation blending (technical animator)

Ranked by visible gain against effort.

| # | Finding | Change | Status |
|---|---|---|---|
| A1 | Only the player has dead blending (PoseInertializer). Every monster hand-over is a plain crossfade: strike 0.1 s, flinches 0.06 s, strike tail 0.25 s, stumble 0.25 s [V] | Give humanoid monsters a PoseInertializer and blend combo follow-ups, flinches over a strike, the strike tail, the run-up and the stumble through it | built (31729c9d1): Huldra pops 10 → 1, the Lost's 3 → 1 |
| A2 | The player's Blend only dead-blends when the caller says the old pose is moving [V] | Count a layer that is already in a transition as moving (Unity freezes an interrupted transition's source) | built |
| A3 | Every monster strike stacks MonsterPose's procedural lunge (28° lean swing, 0.5 m shift) on top of its own clip's; the snap starts at its top speed against the coil's backward motion [V] | Strength 0.35 on bodies that play their own strike clip; a snap that starts at the coil's speed; StrikeSeconds 0.12 → 0.15 | built |
| A4 | Legs step on the spot when a swing stops the walk | See section C; swing legs swap only while moving; play no slower than 0.55x at a crawl | built: walking-into-things slide 3320 → 978 cm |
| A5 | The two leg sets under Combat Locomotion (Stylized strafes, Kevin Iglesias swing legs) may put their feet down at different phases [I] | Measure each clip's foot-down phase and set cycle offsets to agree; a test keeps them agreeing | not yet |
| A6 | Monster flinch fade 0.06 s | 0.10 s through dead blending | built |
| A7 | SwingTorsoAim's weight and HitJolt's carry ramp linearly (a velocity step at both ends) [V] | Smoothstep both; HitJolt carry 0.08 → 0.12 s | built |
| A8 | Dead blending is whole-body only | A legs-only mask (M) | later |

Built of the rules: the execution-order test (HitJoltTests). Dead blending is added to every humanoid creature by its driver, so
it needs no prefab audit. Rules and tests suggested: fades below 0.08 s only on an allowlist of reactions (source scan); every humanoid monster gets dead
blending; a combo whose follow-up repeats its state must blend through it; the procedural execution order is pinned by a test
(SwingTorsoAim -210, PoseInertializer -200, drivers and HitJolt 0, FootGrounding 50, PlayerFootLock 90); probes report m/s, not cm per
frame (the Editor's 20-27 ms frame at each blow inflates per-frame steps).

Not worth it from this camera: Animation Rigging (the custom two-bone solvers cover feet and grip), stride/orientation warping,
distance-matched stops, root motion (NavMesh and the CharacterController own movement; co-op asserts no root motion), Playables for
one-shots (would fork AnimatorMirror's co-op sync).

## B. Combat (combat designer)

Evidence: 7 long runs (11-19 to 11-29, 30+ min, cheat sessions dropped): 550 Hurt rows, ~1,000 kills, 11 deaths.

### Diagnosis
- **Attack turns cap how many strike at once, not how much damage arrives.** AttackTurns (2 at once, 0.35 s apart) only counts
  creatures still closing in; a turn frees the moment its blow lands. Howls, summons, every creature with Open While Striking 0 (Root
  Guardian, trolls, Huldra, Heartroot) and all elites skip it [V]. A crowd's damage is the sum of every creature's own pace [I].
- **Alone, a creature's own cooldowns are the only pacing, and they are slow**: a wolf bites about every 3-4 s; the player kills it in a
  median 4.4 s. Most tier I creatures have no combo or hold; flinch grace, the big-blow half damage, the 0.3 s invulnerability and the
  green opening ring all stack [V].
- **Over-geared for the tier played**: 36 of 45 raids were Misty Woods tier I at gear 14-21 against a recommended 10 [V].
- **Crowds push kiting**: waiters circle at 3.5 m, outside a sword's 2.2 m; wolves break away after every bite; the Small Moss Troll
  shoots from 14 m with a 0.35 s wind-up (98 of 550 Hurt rows); trading in place loses swings to flinches (133) [V].
- Deaths came in crowds of 6-7 or from heavyweights that skip the turns. 69% of hits came from the front: volume, not unreadability.
- The pressure budget proposed on 11-26 was never built [V].

### Balance outliers
| What | Now | Change |
|---|---|---|
| Small Moss Troll Stone Burst | wind-up 0.35 s, 18.2 m/s, cooldown 2 s | 0.6 s, 13 m/s, 3 s |
| Root Guardian Guardian Slam | 45.6 dmg, wind-up 0.6 s, cooldown 1.6 s, not heavy | 36 dmg, 0.85 s, heavy |
| Bergjutul Troll Sweep | 101.6 dmg, cooldown 1.2 s, not heavy | heavy, cooldown 2.2 s |
| Whirling Steel | 94% of skill damage: 2.1x, 360°, 6 targets, 8 s, 10 poise | 1.6x, 45 poise and a 2 m push: makes room instead of deleting the crowd |
| The Heartroot | 2,600 health, beaten in 3 min (target ~10); backstabs, heart strikes and fire 55-75% of damage | structure, not health (B8) |
| Huldra | Open While Striking 0: skips turns without being a heavyweight | 1 |

### Recommendations (gain ÷ effort)
1. **Pressure budget** (S-M): per target, a rolling 3 s window of the damage of strikes started (blow damage ÷ the target's max
   health); a strike that would exceed it stands ready. Heavyweights, elites and lobs count. Tier I 30%, II 35%, III+ 40%. Keep a
   heavyweight's turn through its recovery. (Doom 2016 tokens, Amalur attack capacity, God of War 2018 aggression tokens.)
2. **A ring you can hit** (S): circle distance 3.5 → 2.8 m; in a crowd of 3+, a wolf stays in its opening after a bite.
3. **Solo pressing** (S): with 2 or fewer engaged, cooldowns x0.6, combo chance +0.25, holds 20%.
4. **One combo or feint per tier I creature** (S, data): wolf double bite 30% and holds 20%; boar gore into a short charge; Rootling
   grasp then two bites; the Lost's weapon guard from tier I.
5. **Tier I elites that do something** (S, data): Watchful/Relentless allowed at tier I, 1-2 elites.
6. **Mixed groups** (M): each group of 2-4 gets one support or ranged creature among pressure creatures.
7. **Opt-in Omens** (M): modifiers chosen before a raid for more essence (Hades' Pact of Punishment).
8. **The Heartroot** (S-M): from the second topple on, backstabs on the downed boss at 50% and topple poise x1.5; a new move with its own
   answer each stage (stage 2: a Marsh Light shooter plus Thornwave; stage 3: a root wall during Take Root); the enrage tied to the
   timer shown; aim for 6-8 minutes.
9. **Co-op** (S): bosses turn to whoever hurts them most every 8-10 s; add a creature per friend instead of only health.
10. **Whirling Steel as a space-maker** (see the table).
11. **Momentum for killing** (S): a kill in a crowd of 3+ gives back 25% stamina, 4% health and 1 s of flinch resistance.
12. **A cleaving finisher** (S): a chain's last blow deals 60% of its poise damage to everything in its arc.
13. **Heavy swing armour on one-handers** (S): swords, axes, daggers 0.2.

### What was built (2026-12-03, unplayed)
- **B1 pressure budget**: PressureBudget, checked first in MonsterAI.HoldsBack for every creature at the player (a boss is counted,
  never held); while the budget is on its way the next strike waits ready. 30/35/40% by tier over 3 s. The first rule (hold a strike
  that would go past it) let six wolves bite less often than one; now "under budget, a strike may start". Probe (six wolves, 100
  health): 53 bites a minute against one wolf's 24, never more than 47% booked in any 3 s, at most 2 closing in at once.
- **B2**: circle distance 2.8 m (waiting wolves at 1.7-2.3 m); no break-away with 3 or more on the player.
- **B3 pressing**: 2 or fewer on the player: cooldowns x0.6, combo +0.25, holds at least 20%.
- **B4** (wolf only): its bite has itself as a follow-up at 30% and holds 20%; the Lost guard from tier I.
- **B5**: Watchful and Relentless from tier I; Misty Woods tier I 1-2 elites.
- **Balance table**: all six, except Whirling Steel keeps its 2.1x (the skill rule: an ability's blow is at least 2.5 light swings
  per foe, SkillPayoffTests) and goes from 6 targets to 4 with poise 45 and a bigger push.
- **B8** (part): the Heartroot's topple poise grows 50% per topple; from a boss's second topple, what it takes lying there is halved.
- **B11 momentum**, **B12 cleaving finisher**, **B13** one-handed heavy armour 0.2.
- **Second batch (the user: "add the not build yet items")**: B6 mixed packs (CreatureRoles: a list's pack of biters brings one
  of its shooters or summoners); B7 Omens (Hunt: +1 elite; Teeth: every creature presses; Swarm: +15% pressure; each +20-30% cache
  loot; free on the portal's Raid Modifiers, sent to friends by id); B8 the Heartroot calls a Marsh Light in stage 2 (summon limits
  now count per call) — the enrage already ran off the arena's shown timer; B9 in co-op a boss turns to whoever hurt it 1.25x more
  over 10 s, every 9 s (a friend's blows reach it through CreatureHost); A5 Fit Leg Phases (corrections were small, 0.02-0.10); A8
  legs-only dead blending (not the hips) for a leg-set swap and a stop under a swing.
- Still open: the Heartroot's stage 3 root wall; the Lost's one-off 103 cm toe jump (not the clip's end, not FootGrounding, which
  only shifts the body up and down; no foot IK on creatures).

How to tell it worked: Hurt rows at crowd 4+ never above 45% of health in any 5 s; deaths at crowd 5+ fall; whiffs with no target
drop; heavies' share rises above 6.7%; in 1-2 creature fights Hurt rows per kill rise 30-50% at about the same kill time; boss tries
6-10 minutes with no damage kind above 35%.

## C. The three animation issues left from section 7 of the analysis
- **Legs stepping on the spot**: most of it was the body not moving at all (0.00 m/s) while the legs walked at full pace: the legs were
  fed the velocity the player meant, not the one the CharacterController managed (into a wall, a rock, a body). Fixed: the legs,
  footsteps, swim strokes and arms-only swings read PlayerMovement.MovedVelocity. The reviewer's further points (MotionSpeed never below
  1x at a crawl; SwingLegs switching while the body stops) are A4.
- **Huldra's claw restart and the Lost's Sword A → B**: MonsterPose restarted each blow's procedural pose from rest while the last
  blow's lunge (up to 0.3 m, -12°) hadn't settled; fixed with AttackPose.WithCarry. Dead blending (A1) and the softer snap (A3) cover
  what the Animator's own hand-over adds.
