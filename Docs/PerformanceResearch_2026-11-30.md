# Performance without lowering graphics (2026-11-30)

The user: "gjør en analyse på optimalisering. Hva kan vi gjøre for å forbedre ytelse uten å senke grafikkinnstillinger? Forsk på
hvordan andre spill har optimalisert ... Kjør gjerne en lokal build og test ytelse der ... rangér mulige løsninger, størst forbedring
først."

The research itself changed nothing in the game. Only the dev-only benchmark (`FrameBenchmark`) learned new tricks so the numbers
below could be taken.

## Status

### Item 1 done (2026-11-30): depth priming, -1.8 to -2.4 ms GPU, same picture

The user: "start med punkt 1 ... deretter jobber vi oss nedover listen".

**What the digging showed.** Two parts of the first guess were wrong.
- **Triangles are not the cost.**
  - Forcing LOD2 everywhere removed 11.5 M triangles but saved only 0.8 ms.
  - The lighter LODs are visibly different from the game camera (6-12% of pixels changed, against a 0.02% noise floor). The
    no-lower-LOD rule stands for good reasons.
  - The trees' cost is pixels: overdraw from layer on layer of alpha-cut leaves, shaded in full by the colour pass.
- **There is no second camera.** Only the Main Camera renders. Item 5 below is withdrawn.

**The fix: depth priming.** The renderer already ran a depth-normals prepass for SSAO, so depth priming lets the colour pass shade
each visible pixel once:
- PC_Renderer is set to Auto.
- URP primes only without MSAA (in practice: DLSS, FSR 2, TAA or AA off).

**The catch.**
- Tree Wind's colour pass uses alpha-to-coverage. On one sample (no MSAA) the NVIDIA driver dithers soft leaf edges in its own
  pattern, which no depth pass can repeat.
- With priming, the soft-alpha maples lost leaves (hard depth cut) or got blue blots (soft depth cut).
- **Fix:** without MSAA (`_SafeHavenSoftLeafEdges`, set by GraphicsOptions) the colour pass dithers the edge in a fixed 4x4 pattern,
  and every depth pass cuts the same pixels (`ClipAsDrawn`). DLSS and TAA blend the dither as they did the driver's.
- Under MSAA nothing changed.
- `TreeWindTests.ThePrimedDepthPassesCutLeavesAsTheColourPassDraws` guards it.

**Measured:** the user's save, the dev build, DLSS Quality at 5120x1440, with time stopped. "Before" is the old cut without
priming, switched in the same player.

| Place | GPU before | GPU after | Pixels changed vs before (noise floor) |
|---|---|---|---|
| Haven, far woods | 13.0 ms | 10.6 ms (-2.4) | 1.4% (0.02%): the dither pattern at leaf edges |
| Misty Woods raid | 12.8 ms | 11.0 ms (-1.8) | 3.5% (2.4%) |
| Home (maples) | 7.3 ms | 6.7 ms (-0.6) | 4.7% (1.4%): same leaf cover, edge pixels differ |

### Item 2 under way (2026-11-30): hitches in play

The user: "gå videre med punkt 2". The Pipeline runtime server is now in development builds (the user allowed it; release builds
don't carry it). `-sh-benchmark hold` loads a journey and stays. `HitchWatch` names every frame of 50 ms or more by its player-loop
phase, and keeps profiler captures of hitchy stretches. Actions were driven through runtime eval.

**What hitched, and what was done.**

| Where | Cost (5120x1440, dev build) | Cause | Done |
|---|---|---|---|
| Opening windows, residents' asides, any new text | 30-46 ms for each new character; the bag's first opening 424 ms | The fonts are dynamic and emptied for builds, so each new character was added mid-play, re-reading the font's kerning table every time | **FontWarmup**: every font gets the game's characters in one go behind the first loading screen (0.34 s there), with the same glyphs and kerning. FontWarmupTests fails on new text outside the set. Bag 424 → 104 ms, Skills 178 → 33 ms, Character 106 → 62 ms, Haven 240 → 129 ms, Journal 112 → 79 ms (first opens) |
| Saving (coming home, setting out, by hand) | the save picture 54 ms | 5120x1440 screenshot read back at once and JPG-encoded on the main thread | **SavePicture**: copied and shrunk on the GPU, read back asynchronously, encoded on a worker. Same picture (checked) |
| The rest of a window's first opening | Haven 128 ms, Journal 71 ms, bag 63 ms; second opening 5-28 ms | Code run for the first time: Mono compiles each method on its first call (JIT) | Open: IL2CPP compiles ahead (item 8). Measure it in an IL2CPP build |
| A tree planted (by the player, or by residents replanting a ring) | 75-185 ms in each of 3 cameras (main, sky occlusion, reflection probe), one after another | `AddTreeInstance` makes the terrain's tree renderer rebuild all 130,000 trees for every camera. Changing a tree is free, but a tree can't be moved or change kind | Open: keep planted trees on a small terrain of their own, so a rebuild covers a few trees |
| Dawn | 26-98 ms `Shader.CreateGPUProgram` | Variants first drawn at dawn are not in the warm-up recording | Open: record dawn into Warmup.shadervariants (RecordShaderWarmup Merge) |
| Standing at home, otherwise | none in 1.5 game days at 10x | | |

**Second batch (2026-11-30).** The user: "gjør som anbefalt, men vent med punkt 4" (IL2CPP waits).
- **Planted trees.** At first this looked like several causes, so each suspect was tested in the running player:
  - Changing or hiding a tree is free.
  - Felling is free.
  - Edits to alphamaps and details are free.
  - Height edits cost about 85 ms, but nothing edits heights at home.
  - Adding a tree, replacing the tree list or a Flush rebuilds everything.
  - What actually happened twice a game day (9.7 and 15.1) was a planting: residents replanting their rings. The planted count went
    from 2 to 4 during the runs.

  **Built:** `PlantedTrees`. A sapling planted mid-play stands as an object of its own, keeping only the prototype's LOD group,
  meshes and trunk capsule (made under an inactive holder, so no gameplay part wakes). It joins the terrain behind the loading
  screen when the place next loads.

  **Checked in the build:**
  - Planting gives 0 hitches, and the terrain is untouched.
  - After a save and reload, the trees are on the terrain (+2) with no stand-ins left.
  - Stand-in and terrain-drawn tree look the same in pictures.

  **Not done:** a second terrain for planted trees. About 50 places look terrains up (`Terrain.activeTerrain` and friends), and a
  ground-less terrain over the Haven risked wrong heights there.
- **Shader warm-up from the player's own log.** The dev build is made with GraphicsSettings › Log Shader Compilation on (only for
  that build). Its Player.log names every variant compiled in play: 183-199 per run, past a 196-variant warm-up.
  `RecordShaderWarmup.MergeFromPlayerLogs` adds them from the logs of a Haven day, a raid by day and a raid by night.
  - Warmup.shadervariants: 196 → 664 variants.
  - Warm-up time: 0.1 → 2.3 s behind the loading screen. The Haven still loads in about 10 s.
  - Variants compiled mid-play: 188 ms and up to 15 ms each → 84 ms and up to 3.3 ms each.
- **Measured after both, in the running player:**

  | Stretch | Hitches of 50 ms or more |
  |---|---|
  | A whole Haven day at 10x | 0 (before: two tree rebuilds of 3 hitches each, and shader compiles at dawn) |
  | Arriving in the Misty Woods (first 20 s) | 0 |
  | A minute in the raid | 0 |
  | The results screen | 0 |
  | Home again (first 20 s) | 0 |

### Items 4-8 (2026-11-30): looked at, nothing invisible left to take

The user: "sola flytter seg hele tiden, så det er ingen vits. hopp over skyggepass og gå videre".
- **4. Shadow caching: dropped.** The sun moves all the time, so cached cascades would be redrawn anyway.
- **5. The second camera: withdrawn earlier.** There is none.
- **6. Post passes.** Measured in the far woods with priming on (GPU about 10.1 ms): SSAO 1.6 ms, Atmosphere 1.2 ms, the rest about 0.
  - SSAO runs at full quality (12 samples, full resolution, bilateral blur, depth-normals source) by choice. Any cut is a
    quality cut, which belongs to the existing AO option. Its depth-normals prepass now also serves depth priming.
  - The atmosphere already marches at half resolution and accumulates over frames.
- **7. The terrain ground.** Its shadows cost about 0. Its 3.4 ms in the woods is the tessellated ground in the depth and colour
  passes, already tuned twice (11-06, 11-11).
- **8. Small CPU wins at home.** The biggest is `NavMeshObstacle.Transform`, 0.4 ms:
  - 926 active obstacles, 871 of them non-carving avoidance obstacles on fellable trees and minable rocks, with only 5 agents in the
    Haven.
  - Sleeping the obstacles no agent is near would save that, with the same steering. It isn't done: gameplay switches those obstacles
    itself (felling, mining), there is no agent registry, and an agent that appears near a sleeping obstacle would walk into the
    trunk until the next check.
  - The rest (`MistWakes` 0.25, `WaterInteractor` 0.15, `WorldInteractionIndicator` 0.16 ms) is small.
- **Left:** IL2CPP (item 8's larger half, and the first-call JIT on windows) waits on the user. DX12 (item 9) waits until after it.

### Item 3, co-op (2026-11-30): measured, nothing to fix today

The user: "fortsett". The Editor was closed for the RAM (the user's go-ahead), and two development copies ran on this machine:
- **Host:** the user's grown Haven, via `-sh-benchmark hold -sh-journey`.
- **Guest:** a new game.
- **Connection:** the direct port. Steam is now off for `-sh-benchmark` players, as for the smoke test.
- **Control:** one Build folder means one shared runtime port file, so each copy's file was kept aside
  (`--runtime-path <folder>`).

| Host | CPU main | Frame |
|---|---|---|
| Alone | 9.7 ms | 10.9 ms |
| Open to friends, no guest | 9.8 ms | 10.9 ms |
| Guest arrived, both still | 10.5 ms | 11.7 ms |
| Guest walking circles round the host | 10.6 ms | 11.9 ms |

- **Hitches:** none of 50 ms or more in any stretch, for host or guest.
- **Profiler, with the guest walking:** Netcode's loops, `CoopSession`, the avatars, poses and the UDP jobs come to about 0.4 ms a
  frame on each side. The rest of the rise is the two copies sharing one GPU and CPU.
- **The 20-27 ms CPU of the 11-29 co-op evening can't be reproduced with today's code.** That evening predates the
  `Resources.Load` fix (the same evening) and today's font, tree and shader fixes. The next real co-op session's Perf rows will say
  whether anything is left (raids with friends, combat).

**Review of the three commits (one agent), fixed the same day:**
1. **The rowboat's Water Mask.** It is an opaque depth-only cap, and under priming the opaque pass writes no depth, so water would
   have shown through the hull. It now sits at Transparent-60.
2. **Tree Wind's depth and normals fragments.** They now set up their instance, so the leaf-fall cut reads each tree's own matrix.
3. **The soft-leaf global is set per camera.** Portrait cameras render to textures without MSAA. The global is also reset on
   quit.
4. **Saplings standing as stand-ins work again.** They get the terrain trees' proxies near the player (broken down by hand while
   small, felled once grown); this was a lost function. Planting beside one says "too close" again.
5. **FontWarmup.** Fallbacks get only what the faces lack: TMP's fallback now 7 glyphs, not 330. The game's own symbols are packed
   before the rarer Latin-1 letters, so common text stays on the first atlas page.
6. **SavePicture hardening.** The HUD is restored in a `finally`. Any error on the worker is caught. The picture is written aside
   and moved into place, and `Load` survives a locked file.

**Checked in the build:**
- A new sapling gets its small-tree proxy.
- TMP's fallback holds 7 glyphs.
- Both warm-ups run, and no errors.

**Not measured yet:**
- Combat with many creatures at once.
- Building placement and construction by the player.
- Co-op (item 3).

**Still open in item 1:** the shadow passes (cascades overlap: one cascade instead of four saves 1 ms in the woods, but at the same
quality that needs caching, item 4).

**Short answer:** the trees are the biggest cost. They draw 30-45 million triangles a frame and take about 6 ms of the GPU's 14 ms in
the woods (Haven and raid alike), plus 1-3 ms of the main thread and 2-4 ms of the render thread. Shadows (mostly tree shadows) take
another 2.5-3 ms. Scripts are cheap (about 2 ms). The hitches players feel come from things happening in play, not from standing
still. Standing still produced no hitch in any of 30 measured places.

---

## 1. How it was measured

- **Machine:** RTX 4090, i9-12900K, 5120x1440, the user's own options (quality PC), Direct3D11.
- **Build:** a development build (`Build/WindowsDev`, built from the Editor as in `AgentScripts/BuildBenchmark.cs`), run with
  `-sh-benchmark haven -sh-journey <copy of journey_20261127_202057.json>`. That is the user's grown Haven: 160 buildings and
  23,700 behaviours. It ran from a scratch save folder.
- **Raid:** `-sh-benchmark raid-night`, the Misty Woods.
- **Uncapped:** vsync and the frame cap were off while measuring. The playtest logs all read 16.7 ms because vsync holds 60 fps
  (240 Hz / 4), which hides the headroom.
- **Per place:** 300 frames with the CPU main/render thread and GPU split. Draw counters (triangles, shadow casters, SetPass) and GC
  were counted, and a profiler capture of 120 more frames was analysed in the Editor (main and render thread, self and total time).
- **Attribution:** at the heaviest Haven spot (the far woods), the saved spot and the heaviest raid spot, the same frames were
  measured with one thing switched off at a time.
- **Caveat:** dev builds add about 1.3 ms of main-thread profiler cost (`Profiler.FlushMemoryCounters`). The release build is that
  much lighter.

### Results (uncapped, median frame / CPU main / GPU)

| Place | Frame | CPU main | Render thread | GPU | Triangles | Shadow casters |
|---|---|---|---|---|---|---|
| Haven, home spots by day | 8.7-9.6 ms | 8.7-10.0 | 2.8-3.7 | 8.5-9.5 | 1.5-3.0 M | 440-880 |
| Haven, home spots at night / rain | 10.0-10.7 | 9.6-10.7 | 3.4-4.2 | 10.1-10.9 | 2.1-5.4 M | 950-1,550 |
| Haven, far woods | 13.8-15.4 | 9.8-10.6 | 4.4-4.8 | 14.0-14.8 | **33-39 M** | **6,100-8,600** |
| Misty Woods raid, night | 9.5-14.6 | 5.7-7.0 | 5.3-6.6 | 9.3-13.7 | **24-45 M** | 3,800-6,600 |

### What costs what (one thing off at a time, GPU ms saved)

| Switched off | Haven far woods (14.3 ms) | Raid spot 4 (13.7 ms) | Haven saved spot (9.5 ms) |
|---|---|---|---|
| **Terrain trees** (all painted trees, bushes, logs) | **-6.0** (33 M -> 1.1 M tris), main -2.7, render -2.1 | **-6.0** (45 M -> 2 M), main -1.2, render -4.4 | -0.9 |
| All shadows | -3.0 (triangles 33 M -> 18 M) | -2.5 | -0.5 |
| Terrain ground (tessellated) | -3.8 | -1.6 | -0.5 |
| Post-processing | -2.3 | -1.3 | -0.5 |
| Terrain grass | -0.5 | -1.1 | -0.2 |
| GPU occlusion culling | +-0.2 (noise: no gain from it here) | +-0.3 | 0 |
| "Terrain tree shadows off" | no change: the switch doesn't reach GPU-driven trees, so the shadow row above is the tree-shadow number |  |  |
| MSAA | not measured: the pipeline asset reads 1x at runtime (AA comes through GraphicsOptions), so the switch did nothing |  |  |

### The main thread in the Haven (10 ms, from the captures)

- **Rendering:** about 4.6 ms. URP's camera stack is 3.3 ms for the main camera plus about 0.7 ms for a second camera render every
  frame. Trees are culled and drawn twice a frame (`Terrain.Trees.OnWillRender` is called 2x per frame). There are four shadow
  cascades and LOD jobs.
- **Scripts:** about 2.2 ms (Update 0.9, LateUpdate 1.1-1.3). The biggest are `MistWakes` 0.25, `WaterInteractor` 0.15,
  `WorldInteractionIndicator` 0.16 and `MobSpawnZone` 0.10. Everything else is under 0.1 ms.
- **The rest:** GPU Resident Drawer bookkeeping 0.6 ms, `NavMeshObstacle.Transform` 0.40-0.47 ms (every obstacle checked every
  frame, though they almost never move), UGUI batches 0.3-0.4 ms, animators 0.3 ms, physics 0.2 ms, texture streaming 0.2 ms.
- **Garbage:** 3.5-5 KB a frame and no collections measured. GC is not a problem.

### The playtest logs (Perf rows, the user's build runs 11-21 to 11-29)

- **Home CPU grows with the base:** 7-8 ms at the start of the 11-27 journey, 10-13 ms by its end. During the 11-29 co-op evening it
  was **20-27 ms**, so the frame dropped under 60 fps (p50 21 ms).
- **Hitches over 50 ms at home:** up to 40-65 a minute on 11-28. Those minutes had three times as much crafting as calm minutes. The
  two causes found then are fixed: `HudGivesWay` scanned the scene (77 ms, df8b667a8) and `Resources.Load` of the content database
  cost 38 ms a call (9abbd886e). No build run since those fixes has been logged yet.
- **Raids:** 0.4-3.5 hitches a minute, GPU 12.5-13.5 ms.
- **Screens:** the results screen and the main menu cost 15 ms of GPU (more than a raid) at 1.5 ms of CPU.
- **Arrivals:** 45-240 ms "worst arriving" frames after a teleport in the benchmark.

---

## 2. What other games did (research summary)

These are the methods that keep the image the same. Sources are in the research notes; the numbers are the sources' own.
- **Fewer triangles where nobody can see them.**
  - Cyberpunk 2077 culled shadow casters with an 8-plane volume ("basically free") and an offline time-of-day visibility bake, which
    removed "millions" of shadow triangles. Its far cascades are refreshed over several frames instead of every frame. CryEngine
    caches static far cascades "at almost no cost". Insomniac scrolls a cached static shadow map. URP has no shadow caching built in.
  - Fortnite and Horizon use impostors and GPU placement for vegetation; the image is the same at distance.
- **Simulation on a budget.** RimWorld ticks most things every 250 ticks (about 4 s) or 2000 ticks (about 33 s). Factorio puts idle
  entities to sleep. Manor Lords went from 2-5 fps to 30-40 fps on a 3,000-resident save through CPU work. Cities: Skylines 2 found
  its late-game cost in pathfinding frequency. Timberborn gained up to 80% fps by replacing default Unity systems.
- **Unity-specific.**
  - An update manager instead of thousands of `Update()` calls: Unity measured the call overhead at more than 99% of an empty
    update's cost.
  - Animator Cull Completely.
  - Staggered `SetDestination` calls.
  - Auto Sync Transforms off.
  - DX12 split graphics jobs (vendor claim: up to 40% less render-thread CPU; users report 10-20% worse GPU in some scenes).
  - PSO tracing (`GraphicsStateCollection`) against first-use stutter on DX12.
- **Anti-aliasing.** Intel reports that 4x MSAA + CMAA2 matches 8x MSAA at lower cost. Unity 6 turns depth priming off under MSAA.

**Measured here against those ideas:**
- GPU occlusion culling gives nothing from the top-down view, as predicted.
- DX12 cut GPU time by 1.5-2 ms in the Haven, but the main thread rose 0.5-1 ms and the median frame got worse (11.5 ms against
  10.3 ms). The first load took 42 s against 9 s, because the DX12 pipeline states were compiled on the spot.
- Scripts are already cheap, so an update manager would save at most about 1 ms in the Haven today.

---

## 3. Ranked: biggest gain first

The rule from 2026-11-09 stands: nothing inside the top-down view gets a lower LOD, and LOD0 is sized for that view (`ScreenBudget`).
Every item below keeps the image the same or is checked against it.

### 1. Trees: the triangles nobody sees (estimated 3-5 ms GPU in the woods, plus 1-3 ms CPU)
- **Evidence:**
  - Trees are 32 M of the 33 M triangles in the far woods and 43 M of 45 M in the raid. They cost 6 ms of GPU, up to 2.7 ms of the
    main thread and up to 4.4 ms of the render thread.
  - That is 4-6 triangles per screen pixel at 5120x1440. The GPU shades in 2x2 quads, so it wastes most of that work.
  - Shadows hold about half the tree triangles (all shadows off: 33 M -> 18 M).
  - The cedars' LOD chains are weak. LOD1 is only 22% lighter than LOD0 (Cedar Giant 80 k -> 62 k, Cedar Tall 52 k -> 40 k), and
    LOD2 is still 9-21 k.
- **Not yet confirmed:** where the other 18 M main-view triangles come from. Candidates are trees beyond the top of the screen kept
  at LOD0 by `lodBias` 2, canopy hidden under canopy, and the second camera render.
- **What to do, image unchanged:**
  - **(a) Find the passes.** Count triangles per pass with the frame debugger or per-camera recorders: main view, each cascade, the
    second camera.
  - **(b) Lighter lower levels.** Rebuild LOD1/LOD2 of the cedars to about 40-50% / 15% of LOD0. Only the action camera's horizon,
    the shadow cascades and the off-screen passes ever see them.
  - **(c) Lighter shadow proxies in the outer cascades.** Use LOD3-class proxies there (a 4096 map over 50 m can't show the
    difference). This needs a check of the shadow edges in a screenshot.
  - **(d) Draw trees once a frame.** Stop the second camera drawing them (see 5).
- **Why first:**
  - It is measured, it is the largest single item, and it is the same in the Haven and in raids.
  - Triangle cost doesn't shrink with resolution or DLSS, so it is what will hurt friends with weaker GPUs most.
  - The same research shaped the 11-06 fixes (tree shadow proxies, impostors), which took the woods from 28-31 ms to 13-18 ms.

### 2. The hitches in real play (felt most; size unknown until new logs)
- **Evidence:**
  - Up to 65 hitches a minute at home in the user's runs.
  - 45-240 ms frames on arrival.
  - The spawn zone makes its whole group in one frame (about 18 ms, 11-24).
  - None of these happen while standing still.
- **What to do:**
  - **(a) Read the Perf rows** of the next build session. Both known causes were fixed after the last logged run.
  - **(b) Extend the station probe to the actions that hitch.** Opening each window, building, felling, chopping (PaintedColliders
    up to 2.3 ms), arriving, raid start and homecoming. Use the GC.Alloc call-stack method from 11-29.
  - **(c) Spread spawns over frames.** Pool what spawns often (creatures, loot bodies, decals).
- The image is unchanged. This ranks second only because its size is not known yet. If hitches are still there, they matter more to
  players than average frame time.

### 3. Co-op hosting (the largest CPU number seen: 20-27 ms)
- **Evidence:** the 11-29 co-op evening's home rows. Solo is 10-13 ms in the same Haven.
- **What to do:** run `CoopSmokeTest` (host and guest on this PC) with the same profiler capture, then throttle what scales with
  players. Examples: per-player perception and fights scans (`CreatureHost.Fights`), pose sends, and state written out every
  2 s for big objects.
- The image is unchanged. The cause is unmeasured.

### 4. Shadows: cache and cull the far cascades (estimated 1-2 ms GPU after item 1)
- **Evidence:**
  - All shadows cost 2.5-3 ms of GPU in the woods and 0.5 ms at home.
  - There are four cascades, a 4096 map and 50 m, re-rendered every frame. The scenery barely moves (trees sway only in the vertex
    shader).
- **What to do:** a renderer feature that renders cascades 3-4 every few frames (Cyberpunk's distant levels), or only when the sun
  has moved or the camera has moved a texel. Moving things (creatures, people, felled trees) stay in cascades 1-2 every frame. Add
  a tighter caster cull (Cyberpunk's 8-plane volume).
- **Check:** the image must be identical, so compare shadow-edge screenshots at dawn and dusk when the sun moves fastest.

### 5. ~~The second camera render every frame~~ (withdrawn 2026-11-30: only the Main Camera renders)
- **Evidence:**
  - The camera setup and the trees' OnWillRender run twice a frame. The second render costs about 0.7 ms of main thread on its own,
    plus a second tree cull.
  - The reflection probe is not it (every 20 s or 8 m). The sky-occlusion camera only renders after 12 m of walking.
- **What to do:** find which camera it is (stack overlay, UI, cinematic or minimap). If it draws nothing visible, stop it, or cull
  everything but its own layer.

### 6. Post-processing passes (1.3-2.3 ms GPU)
- **Evidence:** 2.3 ms in the far woods and 1.3 ms in the raid. Switching it off also removed 6 M triangles in the woods, so some pass
  draws geometry when post is on.
- **What to do:** time each pass (atmosphere resolve, haze, SSAO, water SSR, bloom). The fog is already accumulated over frames
  (Frostbite's approach); half-resolution fog and haze with a depth-aware upsample usually can't be told apart. Find the
  geometry-drawing pass.

### 7. Terrain ground (1.6-3.8 ms GPU)
- Already optimised (11-06/11-11). What remains is checking that the shadow and depth passes don't tessellate more than the main
  view needs. The 11-29 depth-prepass fix kept off-screen patches; check that this didn't bring back tessellation off screen.

### 8. Small CPU wins in the Haven (about 1-1.5 ms together)
- **`NavMeshObstacle.Transform` 0.4-0.47 ms a frame.** Obstacles on things that never move could be baked into the NavMesh. Only
  minable or fellable things keep an obstacle, and those obstacles are switched off when nothing is near.
- **`MistWakes` 0.25 ms and `WaterInteractor` 0.15 ms.** Skip them when nothing near is moving.
- **The second camera:** see 5.
- **IL2CPP instead of Mono:** typically 1.5-3x faster C#. Scripts are only about 2 ms here, so it gains about 1 ms today and more
  in combat and co-op. It needs a build check: Steamworks, NGO, reflection and stripping. Builds get slower.

### 9. DX12 (later, with PSO warm-up)
- **Evidence:** GPU 1.5-2 ms lower, but slower overall today, and a 42 s first load.
- Worth another A/B once items 1, 5 and 8 have made the main thread lighter. That needs DX12 PSO warm-up
  (`GraphicsStateCollection`) and split graphics jobs.

### Not worth doing (measured)
- GPU occlusion culling: no gain from the top-down camera. Leave it as it is.
- GC work: 3.5-5 KB a frame, no collections.
- Grass: 0.2-1.1 ms. It is already cheap for what it shows.

---

## 4. The tool

- **`FrameBenchmark` (dev builds only)** now takes:
  - `-sh-journey <a journey's .json>`, to measure a real, grown save. It adds the buildings' middle and the saved spot as places.
- It measures with vsync and the cap off and reports the render thread and draw counters.
- It writes a profiler capture per place (`benchmark-<mode>-<n>.raw`, loaded with `ProfilerDriver.LoadProfile`).
- It ends with the one-off-at-a-time attribution at the heaviest places.
- **To compare DX12:** add `-force-d3d12`. The build carries both APIs.
