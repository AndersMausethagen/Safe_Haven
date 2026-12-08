# What makes each system fun, against the games that do it best (2026-12-08)

The user's request: look at Safe Haven's mechanics, systems and skills, compare them with similar games that handle them well
(fun, engagement, polish), start with what players touch most and work down, build what is found, and have another agent review it.

Most of these systems have had their own deep pass already: combat (CombatResearch, CombatFeelReview 11-19, CombatFeelAnalysis 11-26,
CombatAndAnimationReview 12-03), the UI (UIGapPlan 12-07), raids (RaidLoopResearch, RaidEventsPlan), the Haven (KeepersViewResearch,
HavenWorldStory), skills (SkillChoiceResearch, SkillRewardsResearch). So this pass looks across them for the gaps those passes didn't
cover. The claims below about Safe Haven were checked in the code, and the "built" items in Play; the review agent still caught a wrong
one (running against wolves, corrected below) and two built items that weren't right yet (fixed the same day).

## Ranked by how much of a session each takes

| # | System | Share of play | Best in class | Safe Haven now | Verdict |
|---|---|---|---|---|---|
| 1 | Moving about | every second | Valheim, Enshrouded, Elden Ring, Tarkov | One pace (5 m/s) and a dodge. **No run** | **Gap: built (running)** |
| 2 | Melee combat | most of a raid | V Rising, Elden Ring, Hades | Chains, heavy/charged, guard/parry, poise, rush, finishers, backstabs, hitstop, last-kill slow, gore, ground impacts | On par in features; needs hands-on feel testing (TODO's combat list) |
| 3 | Gathering | most of home time | Valheim, Dragonwilds, Deep Rock Galactic | Timing swings with a glint, combo-widening crit, hitstop; trees fall as bodies, crush what is under them, knock neighbours; logs worked where they lie; rocks burst into pieces | Ahead on trees; **rocks show no progress between blows** (proposed) |
| 4 | Loot and the bag | every fight, every trip | Diablo IV, Path of Exile 2, Enshrouded | Glowing bodies that glitter for finer things, loot window beside the body, Quick Loot option, sort, quick stack, docked bag + sheet, tooltips with deltas | On par (UI gap plan 12-07) |
| 5 | Crafting | every homecoming | Valheim, V Rising, Enshrouded | Craft from the chests and carts near you, station queues that run during raids, tracked recipes, cost tiles, quality | On par |
| 6 | Building | every homecoming | Valheim, Enshrouded, Manor Lords | Snapping, lines, plans paid from the chests, scaffolds hammered up with dust, a finish pop | **Laying a scaffold down was silent**: built |
| 7 | Skills by doing | always in the background | RuneScape, Dragonwilds, Valheim | 13 skills, milestone perks with a given skill at 10, level banner and sound | On par |
| 8 | Raid tension | every raid | Tarkov, Dark and Darker, Hunt | Clock, danger stages, held exits, events, rumours, noise and senses | A "desperate run for the exit" had no run (GameDesignResearch quotes it): now it has |
| 9 | The Haven as a colony | between raids | Manor Lords, Gord, RimWorld (lighter) | Keeper's view, people with talents, tidings, breaches | Reviewed 11-21 to 12-03; kept light on purpose (no RimWorld micromanagement) |
| 10 | Riding, taming, fishing | now and then | Red Dead, Valheim | Deep (taming research 12-05) | On par |

## 1. Moving about: running (built)

**What the best do.** Valheim, Enshrouded, Dragonwilds, Tarkov and every Souls game let you trade stamina for speed. The good ones
make it a choice, not a default:
- **Stamina:** the run eats the same bar as the dodge and the swing. Arriving at a fight out of breath is the cost (Elden Ring, Valheim).
- **Noise:** in Tarkov and Hunt a run is heard. In a game with senses and sneaking this is the natural second price.
- **Empty is a state, not a flicker:** Tarkov's breath, Breath of the Wild's red wheel: run dry and you wait. Without that, an empty
  bar stutters between running and jogging every frame.
- **The body commits:** a sprint turns the body the way it runs, even out of a lock-on (Elden Ring), and turns wider.
- **A real gait:** a sprint clip with a lean and long strides, not a jog played fast.
- **It feeds the fight:** an attack out of a run is a running attack (Souls, Valheim's sprint-swing).

**Safe Haven before:** one pace of 5 m/s. Raids are 12 minutes of walking between sites, home is a big valley, and extraction tension
had no way to spend effort on speed. The sprint clips in both animation packs were unused.

**Built (`PlayerRunning`, `RunningGait`):**
- Hold **Shift** (the key that gallops a horse: one "go faster" key, mounted or not). On a pad, **click the move stick with it pushed
  far** (Valheim's and Enshrouded's pads; a lighter push still sneaks). On both, **hold Dodge** on from a dodge. The dodge still goes on
  the press, so it is never late (the 12-03 lesson: instant actions stay instant).
- **1.35x speed** (6.75 m/s; 7.1 with the starting speed bonus). **This outpaces every chaser** in the game's data: wolves chase at
  5.5-5.8, the undead knights at 6.5. A full bar (about ten seconds at **12 stamina a second**, 10 after the cost dial) gains 12-15 m on
  wolves, and winded the player jogs at 5.25 while they close at about 0.25 m/s. So running escapes a pack where Valheim's wolves can't
  be outrun. **Decided by the user (2026-12-08): kept.** A run can't be held long, as it drains stamina, so chasers get no burst.
- **Winded:** run dry and there is no running until the bar is back to 30%. The stamina bar pulses the exhausted colour meanwhile and
  the out-of-stamina sound plays as the run gives out, and again for a run asked for while winded (no new icon: HUD less is more).
- **Louder footsteps (x1.6)**: creatures hear a run further (PlayerNoise). Running stands you up out of a sneak.
- The body **faces the way it runs**, even with a weapon drawn. (A slower run turn made the feet slide sideways, since the velocity
  follows the keys at once, so it turns at full speed.)
- The **Stylized pack's Sprint_Forward** at the run's speed in all ten locomotion trees, played at the speed moved over the clip's own
  5.7 m/s (1.24x at a run), so the legs don't spin.
- The view **leads 1.6 m ahead** while running, as it does at a gallop.
- An attack out of a run is already a **rush** (CombatTechniqueSettings › Rush on the run), so this needed nothing new.
- Swimming, the saddle, a swing, a guard, an aimed bow and a channelled skill all stop a run. So does anything else that holds the player
  to 65% of their speed or less (a flinch or a knockdown, a stun, a skill held still, eating, fishing, a carried burden). A run held against
  a wall costs nothing and isn't heard. Build mode and open windows don't read the run key (it is also the fine turn and the stack split).
- In the journal: a **Running** page under Getting about, open from the start, and a line on the Dodging page; Controls lists the key
  under Movement.

Measured in Play (isolated Haven): jog 5.25 m/s, run 7.09 m/s, stamina 10.2/s, empty after about 10 s, winded at 0, running again at
30%; animator Speed 6.76 and MotionSpeed 1.24 at a run. The sprint pose was seen in the game view (lean, long stride, arms driving).

## 2. Melee combat

Five passes since 11-15 have built what the genre leaders have. Nothing new is proposed here before a hands-on playtest; the open
questions are in Docs/TODO.md's "Combat rework" list. One note from this pass: running makes the existing **rush** attack reachable from
open ground. Before, it came only out of a dodge or at full jog. Watch whether rushes now crowd out the opening light swing.

## 3. Gathering

**Ahead of the field on trees.** A tree falls as a body, crushes what is under it (feller credited, allies step clear), knocks its
neighbours and is worked where it lies. Valheim is the model, and the timing glint adds Dragonwilds' skill layer.

**Gap (proposed, not built): rocks and ore don't show progress on the model between blows** (only as text: the use bar's "3/8"). Valheim's copper deposits lose a chunk with every hit, and
Deep Rock Galactic's minerals flake away. Here a rock rocks on its hinge and bursts only at the last blow. The pieces already exist
(`NodeFracture`, cracked ahead of time for the burst), so each sound or critical blow could knock one piece loose (the one nearest the hit)
as a `RockChunk`, with the last blow taking the rest. It needs a careful visual pass (seams between pieces, the terrain-painted
stand-ins, regrowth putting them back), so it is left for a batch of its own.

## 4-7. Loot, bag, crafting, building, skills

Brought to par by the 12-07 UI gap plan and the earlier reviews (see the table). One gap found and built:

**Laying a building down** (a scaffold, a plan, a building moved) **was silent.** Only the menu's click answered it. In Valheim and
Enshrouded a piece thuds down with a puff of dust. Now `Construction.Laid` plays a knock (Construction settings › Place Sound, else the
hammer's), a small nudge of the camera and dust thrown up over the footprint. The dust reuses the felled tree's landing dust, fitted to
the footprint, at a lighter tint (Place Dust Tint), because the work dust was too fine to see from the top-down view. A line of walls knocks
once. Seen in Play beside the ruined shed.

## 8. Raid tension

GameDesignResearch_2026-11-17 quoted extraction design's aim, "the heart-pounding tension of a desperate sprint", and the game had no
sprint. Now the run for an exit costs stamina you'd want for a dodge, and noise that wakes what sleeps beside the path.

## Next job, mapped: rocks lose pieces as they are worked

**What exists.** Ten mined node kinds have cracked pieces (`GatheringNodeDefinition` › Break Apart + `NodeFracture`): ore 6 pieces on
its finest LOD (12 across both LODs), Grey Stone and boulders 7-8, the Great Boulder 10. `ResourceNodeFeedback` shakes the model on
each `ResourceNode.Swung` and calls `RockChunk.Burst` with all of them on `Harvested`. The pieces line up exactly with the model.

**What the numbers say.** Ore and stone take **2 swings**, boulders 3, the Great Boulder 5 (`GatheringNodeDefinition.Swings`). So this
isn't Valheim's long chip-away: it is making the first blow visibly bite, then the last one finish it.

**The plan.**
1. `ResourceNodeFeedback.OnSwung`: a sound blow knocks loose 1-2 of the not-yet-loosened pieces, a critical 2-3, a glancing one none
   (dust only). The piece nearest the hit point goes first, so the rock is eaten from the side the player works. Never more than about
   half before the last blow, which bursts the rest as now.
2. Showing pieces: on the first blow the model's renderers hide and the pieces are drawn in their place (the same meshes `Burst` uses, so
   nothing moves). A loosened piece becomes a `RockChunk` with a small outward throw (`RockChunk.Make`, made public as `Knock`).
3. State resets on regrow (`OnRegrown`), on a terrain stand reused for another rock (`TerrainNodeHarvesting.Release`: the stands are
   pooled) and on disable, so no stand keeps a chipped look.
4. **Stopping halfway.** A session starts fresh (`PlayerGathering` makes a new `GatheringSession`), so a chipped rock would show progress
   that is gone. Either keep the node's worked share in memory (`ResourceNode.Worked`, not saved, cleared on regrow; the session starts
   from it, which is what Valheim does), or put the pieces back after a few seconds idle. **Recommended: keep the worked share.** With 2-3
   swings it changes little in balance and keeps what the player sees honest.
5. Co-op: feedback stays local, as the shake is now. A friend's blow on the same rock isn't seen as chips (the node's shared state is
   only depleted or not).
6. Checks: a Play probe swinging at Copper Ore, a Boulder and the Great Boulder (close-up captures paused after each blow: seams,
   interior faces, LOD swap at distance); `GatheringTests`-style edit tests for the piece-count rule and the reset.

Cost: about one batch (two files plus a small PlayerGathering change), plus the visual pass.

**Built 2026-12-08** as mapped, with the recommended choice (the rock keeps its damage until it regrows, in memory, not saved). Pieces
come off in step with the work done (`ResourceNodeFeedback.LooseFor`: at least one for any blow that bites, at most half before the
last), nearest the blow first, so a critical, which counts for more, takes more. Seen in Play on a Boulder: the first blow took a wedge out
of the side facing the player with the moss staying on the rest; the last burst the remaining six pieces and left nothing behind.
Not seen yet: ore nodes (none near the fresh Haven's start), a rock at a distance (every level of the model hides while the pieces
stand in), a terrain-painted rock.

## Proposed next, best value first

1. ~~Rocks lose a piece with every sound blow~~ (built, see above).
2. **Tune running after a playtest:** the 1.35x speed against the wolves' chase, the 12/s cost, the 30% winded threshold, the 1.6x noise.

Built after the first commit: **Toggle Run** (Options › Gameplay, off by default), as Toggle Sneak, for players who can't hold a key:
a press runs until another press, a stop or running dry. Checked and dropped: "paths quicken walking" (Manor Lords' roads) is already
built (`HavenPaths`: 10% on dirt, 15% on stone, since 11-15); a run on a path stacks with it.

