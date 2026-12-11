# Unity 6.7 upgrade plan (2026-12-10)

The project moved from Unity 6000.6.5 (URP 17.6) to **6000.7.0f1 LTS (URP 17.7)** on 2026-12-10. Commit f3556062b made it
compile and render again (upscaler API, Lit shader contract, VFX authoring assembly, stale NavMesh collider copies). This plan
lists what 6.7 offers that is worth taking, in order, with what the project already has, the cost, and how each is judged.

6.7 is the last Unity 6 release (LTS, two years of fixes) and the bridge to Unity 7 (CoreCLR, early 2027).

## Already in place (nothing to do)

| 6.7 feature | Project state |
|---|---|
| GPU Resident Drawer + GPU occlusion culling | On (PC_RPAsset), every renderer Forward+ |
| Static batching off (Surface Cache GI needs it) | Off |
| Fast Enter Play Mode | On (no domain reload; statics reset per session, EngineHazardTests) |
| Upscaler priority list | Asset upgraded (Bilinear); the game picks its own upscaler at runtime (GraphicsOptions) |
| Unity CLI | 1.3.0, `com.unity.pipeline` 1.0.1 (latest), agent skills refreshed |

## Phase 0: check the upgrade did not break play (first)

Compiling is not playing. Before new features:

1. **Play check in the Haven and one raid**: console clean, every Upscaling choice (Bilinear, FSR 1, STP, DLSS, FSR 2) and
   MSAA combination renders (DLSS/FSR 2 under MSAA once drew a black world), Mesh Surface rocks and See-Through walls look as
   before (their shaders were adapted to URP 17.7).
2. **Packages that jumped a major version**: Netcode for GameObjects 2.13 → **3.2.1** (co-op), Input System 1.20 → 6.7.0,
   Cinemachine 6.6 → 6.7. Run CoopTests, InputActionsTests and the camera tests; a co-op session in Multiplayer Play Mode.
3. **WorldBuilderDemo Terrain.asset can't be read by 6.7** (the only one of 42 terrain assets): the old demo scene, not in the
   build. Delete the demo scene, or regenerate its terrain if it is still used.
4. **CPU occlusion culling is deprecated** and no scene has baked occlusion data, so `SkyOcclusionMap` (`useOcclusionCulling`)
   and `ResourceNodeFeedback` (`allowOcclusionWhenDynamic`) set something that does nothing: remove both.

## Phase 1: quick wins, low risk

| # | Change | Why | Judged by |
|---|---|---|---|
| 1 | **Upscalers: FSR 3 and FSR 4**, and an **Auto** choice (DLSS → FSR 4 → FSR 3 → STP, first one the card runs) | 6.7 ships FSR 3 (all cards) and FSR 4 (RDNA 4, `GraphicsDeviceFeature.FSRUpscale4`); FSR 2 is the oldest of them. Auto spares the player from knowing their card. | Options screen; each choice on this PC; MSAA off under the temporal ones |
| 2 | **GTAO** as the ambient occlusion method | 6.7's new default: darkens contact areas less than SSAO, with an optional temporal filter. The project has SSAO on PC_Renderer. | A/B captures Haven + raid, day and night; GPU ms from the perf rows |
| 3 | **Slope-scale shadow depth bias** (Project Settings › Graphics › URP) | New projects default to it; ours kept Legacy. Per-light slope bias: less acne on the ground's small relief that the Ultra 8192 sun map was raised for. | Close-ups of the ground and rock feet at low sun |

## Phase 2: visual upgrades that need your eye

| # | Change | Why | Cost / risk |
|---|---|---|---|
| 4 | **Screen Space Reflections** (renderer feature + volume override) on water and wet ground | Meres, the bog, the lake and rain-soaked surfaces (SurfaceWetness) reflect what is on screen. URP's Lit materials already got the SSR properties; `Water.shader` and our custom lit shaders must read the SSR texture themselves. Mesh Surface (rocks, cliffs) writes no smoothness yet: it needs `_WRITE_SMOOTHNESS`, `_SpecColor` in its CBUFFER and `#define _METALLICSPECGLOSSMAP 1` / `_OCCLUSIONMAP 1` in `MeshSurfaceInput.hlsl`, because URP's `GetSmoothness`/occlusion helpers skip the maps without them. | GPU cost to measure; screen-space gaps at screen edges |
| 5 | **AgX tone mapping** vs our FilmicTonemapping (Khronos PBR Neutral) | AgX handles very bright colours (fire, sun) more gently. The raid grades were tuned on Neutral, so a switch means retuning them. | Side-by-side captures; probably keep ours |
| 6 | **Quadratic light falloff** | Matches Built-in point/spot falloff. Fires and lamps were tuned on the current falloff. | Not recommended unless the lamps look wrong |

## Phase 3: Surface Cache GI (the big one, prototype first)

Real-time indirect light in URP, no baking, no lightmap UVs. It fits this game unusually well:

- **The day moves** and baked GI is one hour of the day.
- **Buildings are placed in play** (Haven) and **raids are generated** (Unity can't bake them): that is why the project built its
  own ground light field, Haven Sun Bounce and SkyOcclusionMap.
- It tracks terrains (the feature registers Terrain and TerrainData changes).

What stands in the way, and must be checked in a prototype:

- It **replaces** baked GI in a scene (Guardian's Hollow's APV bake) instead of adding to it.
- **Default Mesh Buffer Target must be Raw** (Graphics settings).
- Our custom shaders (generated terrain, Grass, TreeWind, LayeredLit, Mesh Surface) must take their GI through URP's `SAMPLE_GI`
  path; ProbeGI.hlsl and the ground light field would step aside where it runs. **The generated terrain shader is at its texture
  limit**: anything that adds a texture there turns it grey (generator, never hand-edit).
- How it behaves under **8x MSAA** (how you play) is unknown.
- Cost unknown: it keeps running at Intensity 0; only removing the feature stops it.

Plan: one raid (day and night) and the Haven with the feature and volume override in a test branch, perf rows before/after,
captures from the top-down camera, then your decision. If it wins it could replace the ground light field and Haven Sun Bounce.

## Phase 4: platform and workflow

| # | Change | Why |
|---|---|---|
| 7 | **Steam build profile** | 6.7's Build Profiles has a Steam entry with its own settings, separate from other desktop builds; BuildWindows.ps1 would build from it. |
| 8 | **CoreCLR readiness** (Project Auditor › Migrate to CoreCLR) | Unity 7 drops Mono. The analysis lists Mono-only code and packages now, while there is time; fix as found. |
| 8b | **Statics cleanup analyzers** (UAL0010 / UAL0013: ~1,900 warnings in 536 files since 6.7) | Every type with static fields should say `[AutoStaticsCleanup]` (Unity resets them on entering Play mode without domain reload; the type must be `partial`) or `[NoAutoStaticsCleanup]` (kept on purpose). The project already guards the same hazard its own way: `ResetForNewPlaySession` per system and EngineHazardTests' KeptStatics list. Migrate system by system where it replaces hand-written resets (a reset method deleted, its KeptStatics entries become `[NoAutoStaticsCleanup]`), never as one sweep; until then the warnings can be hidden for our assemblies (`-nowarn:UAL0010,UAL0013` in a csc.rsp) so real warnings are seen. **Hidden 2026-12-11** (`Assets/csc.rsp`), after the user asked about the warning spam: about 440 a compile of the Editor assembly alone. Delete the file to see them again; the system-by-system migration still stands. |
| 9 | **Neural Texture Compression** | Less texture memory and download size "on supported devices". Requirements not yet checked; weigh against the 2K cap + LZ4HC build settings. Research first. |
| 10 | Native **Dictionary serialization** in the Inspector | Could replace hand-written key/value list wrappers; only where a wrapper is touched anyway. |

Not relevant now: UI Toolkit improvements (the game UI is uGUI), built-in Localization (the game is not localized yet),
Enlighten's deprecation (realtime GI is off; only the third-party LightmapLODManager uses it).

## Order

Phase 0 → 1 (built in one batch, one Play check) → 2 and 3 as prototypes with captures for your decision → 4 as time allows.

## Progress

- **Phase 0.2 (packages)**: CoopTests 32/32, CoopWireTests, InputActionsTests 13/13, CameraStyleRulesTests 6/6 and the live
  co-op test pass on NGO 3.2.1 / Input System 6.7 / Cinemachine 6.7. The live test's teardown destroyed the guest's manager and
  transport together, and Unity Transport now disposes its driver first (an ObjectDisposedException in NGO's own shutdown):
  the test destroys the manager first. The game is not affected (NGO shuts down in OnApplicationQuit before OnDestroy).
- **Phase 0.4 (CPU occlusion)**: both calls removed.
- **Phase 1.1 (FSR 3, FSR 4, Auto)**: built. Saved choices keep their indices (OptionsTests). Availability is asked of the AMD
  plugin first, so a card without them logs nothing. MSAA follows the upscaler actually set, the authored one included.
  FSR 3 and FSR 4 run only on Direct3D 12. The game runs on DirectX 11, so on this PC (RTX 4090) both fall back to STP.
  The card itself is not the reason. Auto picks DLSS.
- **Phase 0.1 (Play check, Haven)**: every Upscaling choice at 100% and 75% switches without errors, and the saved preset is
  untouched. Found and fixed: **STP ran with MSAA on and so did nothing in 6.7**. URP now skips a temporal upscaler under MSAA
  ("MSAA is not compatible with temporal upscaler"), so the frame was only stretched. Until 6.7, STP kept the chosen MSAA. Now
  every temporal upscaler (STP when scaled, DLSS, FSR 2/3/4) turns MSAA off. That is `GraphicsOptions.AntiAliasesItself`,
  tested against URP's own `isTemporal` for each choice. Also: four bare "Main Camera"s left by test runs had been saved
  into SafeHaven.unity (StrayCameras switched them off in Play). They are removed. Five Skill VFX graphs that 6.7 upgraded
  on every compile are saved: only the resource version and a curve's weight fields changed. Left: URP itself warns
  "FSR3/FSR4 is not available on this device" each time the pipeline is made, since it builds every registered upscaler.
- **Phase 0.1 (Play check, raid)**: Misty Woods, seed 4242, from Play Haven (Isolated Saves). Every Upscaling choice at 100%
  and 75% behaves as in the Haven (DLSS turns MSAA off; at 75% STP and the FSR 2/3/4 fallbacks run STP with MSAA off), and
  the saved preset is untouched. The first switch to Auto (DLSS) cost one 0.4 s frame. Found:
  - **AI Navigation 2.0.16+ bakes terrain trees into the NavMesh** (6.7 brought 2.0.17; we had 2.0.15). Its changelog:
    "agents have to path around trees that previously left no trace in the NavMesh, and a densely forested terrain can lose
    routes that used to exist", and baking takes longer. Our raids were built and tuned without trees in the NavMesh. This
    raid: 4731 trees, NavMesh 26.7 s of a 92 s launch in the Editor, 20,025 triangles, exits still reachable. About 21
    prototypes with no bakeable geometry (shrubs, pebbles, floor patches) now each log a warning per launch. The package's
    way back is the `AI_NAVIGATION_IGNORE_TERRAIN_TREES` scripting define. **Set (Standalone), on your OK.** The same
    seed with it: NavMesh 0.5 s instead of 26.7 s (the whole map 13 s instead of 75 s, part of that a warm Editor), 19,943
    triangles instead of 20,025, exits reachable on the first attempt, and the 22 tree-prototype warnings are gone.
  - A save picture can fail with a sharing violation when two saves land in the same second (here the probe's own save
    and the launch autosave, both named `journey_<time>.jpg`). The save itself is fine; only its picture is missing.
- **Materials lost their glow and snow on import (fixed)**: 6.7 validates a material as it is imported. Its property
  drawers set each Toggle's keyword from its float, and URP 17.7's inspector keeps `_EMISSION` only with the new
  `RealtimeDirectEmission` GI flag. URP's own upgrade (V11) adds that flag, but only to URP's shaders. Our 12 glowing
  see-through materials (life orbs, ore, blooms, cauldron potions, the Haven water, cursed roots) had only the old flag,
  and the Kitchen had `_SEASON_SNOW` on with no `_SeasonSnow` float: in memory they lost glow and snow, and a scene save
  wrote that. Restored from git, then given the flag (1 -> 9) and `_SeasonSnow: 1`. The two generators that make glowing
  materials (`GeneratedTexturePostprocessor`, `LocalSpawnMaterials`) now set the flag through `MaterialEmission.Flags`.
  `MaterialValidationTests` runs every project material's drawers and inspector validation on a copy and fails on any
  keyword or render queue they would change.
- **Phase 1.2 (GTAO)**: measured in the Haven by day, same camera, A/B/A/B. GPU: SSAO 13.7 / 13.9 ms, GTAO 13.7 / 13.4 ms
  (medians of 120 frames, within noise). Pictures were rendered in one frame, so wind, clouds and poses match. With the same
  intensity and radius, GTAO shades more inside tree crowns and grass clumps but much less at the feet of the portal and
  rocks, which SSAO grounds. The frame is slightly lighter (mean luma 110.3 vs 109.2; no AO 112.2). **Recommendation: keep
  SSAO.** There is no gain in cost, and GTAO would need retuning to ground things as well.
- **Phase 1.3 (Slope-scale depth bias)**: measured with the sun at 8° and 25°, wide and close to the portal's foot, in one
  frame each. With our bias (depth 0.1, normal 0.5, 4096 map, 4 cascades, 50 m) neither mode shows acne, and the pictures
  differ in under 0.1% of pixels. Even at bias 1.0 it is 0.11%. **Recommendation: keep Legacy.** Switching is a project-wide
  setting that needs every bias retuned and gains nothing visible here.
- **Phase 2.5 (AgX)**: Game view captures from a held camera in the Haven by day, measured on the world without the HUD. Ours
  (Khronos PBR Neutral, now): luma 75, contrast 41.4, saturation 191. URP 6.7's AgX: luma 83, contrast 39.4, saturation 117,
  so the meadow goes brown and flat. Our own AgX curve: luma 94, saturation 121. **Recommendation: keep ours.** URP's AgX
  undoes the painted greens the Haven was graded for, and the project already has an AgX of its own for when one is wanted.
  (Render requests to a texture skip TonemapFeature, which leaves out cameras with a targetTexture. Compare tone mapping on
  Game view captures, not on render requests.)
- **Phase 2.4 (SSR), looked into, not built**: the water already reflects the screen itself: `Water.shader`'s
  `ScreenReflection` marches the reflected ray against depth in 24 steps and falls back to the probe at the edges. So URP's SSR
  would add something only on wet ground after rain (SurfaceWetness). For that, Grass, LayeredLit, MeshSurface and Forest Ground
  would each need `_SCREEN_SPACE_REFLECTION` and `GetScreenSpaceReflection` (SampleScreenSpaceReflection.hlsl), plus smoothness in
  their depth-normals pass. The generated terrain shader can't take URP's SSR texture, because it is at its texture limit.
  **Recommendation: wait.** It is a lot of shader work for puddle shine on props, while the ground, the biggest wet surface,
  can't have it.
- **Phase 3 (Surface Cache GI), requirements checked, not built**: the feature itself refuses to run with static batching on,
  or when Default Mesh Buffer Target isn't Raw (`SurfaceCacheGIRendererFeature.cs:102-103`). Here static batching is already off
  (the GPU Resident Drawer draws instead), and on DirectX 11 the compute ray-tracing backend has inline ray tracing, so it can
  run on this PC. Still in the way:
  - Mesh Buffer Target is None and must become Raw. That is project-wide.
  - Our own shaders must read its `_ScreenSpaceIrradiance` under `_SCREEN_SPACE_IRRADIANCE`, as URP's `SAMPLE_GI` does
    (GlobalIllumination.hlsl:243). Transparent surfaces such as the water keep the ambient probe.
  - The generated terrain shader's texture limit has to be checked for one more texture read (a LOAD, no sampler).
  A prototype needs your go-ahead for the Raw setting.
- **Phase 3 (Surface Cache GI), prototype measured: not worth it yet.** On your go-ahead: the feature is on PC_Renderer
  (**off**), and Grass, LayeredLit, TreeWind, TerrainMoss and MeshSurface read `_ScreenSpaceIrradiance` through
  `SafeHavenAmbient` (ProbeGI.hlsl) when it runs. Measured in the Haven from a held camera, off/on/off/on, 120 frames each,
  after a warm-up (RTX 4090, DirectX 11, so the compute ray-tracing backend):
  - By day: GPU 15.6 ms off, **about 61 ms on**. The shade under the portal and the rocks lifts a little and warms (mean
    brightness 0.333 to 0.350).
  - At night (22:30): 17.3 ms off, 63 ms on. No visible change (0.185 to 0.186). The runes' glow does not light the steps.
  - URP 17.7's own Decal Shader Graph does not compile with it on (`IsSurfaceTypeTransparent` missing in
    `ShaderPassDecal.hlsl:90`), so the path decals would fall back. That is URP's bug, not ours.
  **Recommendation: keep it off.** About +46 ms for a faint daytime bounce. Hardware ray tracing needs DirectX 12 (see the
  Direct3D 12 item below); that is the only route that could make it affordable. To try it: Graphics › Default Mesh Buffer
  Target = Raw (put back to None, since it does nothing while the feature is off), then tick Surface Cache GI on PC_Renderer.
- **Terrain shader generator ported to URP 17.7.** `GenerateWorldTerrainShader.py` stopped at "URP changed the gbuffer
  lighting": the World terrain was still URP 17.6's code compiled against 17.7's includes. Its Surface Cache GI variant didn't
  compile (`SAMPLE_GI` takes a fourth argument in 17.7), which is what `TerrainTextureBudgetTests` had been failing on since
  the upgrade. The fog now goes by clip position, the colour is pre-exposed, and the depth-normals pass is rewritten
  (`perpixelNormalWS`, tangent interpolators only with normal maps). The generator follows all of these; the depth-normals
  edits now fail loudly instead of doing nothing when URP changes. Regenerated: every Safe Haven token is the same count as
  before, the Haven's terrain renders pixel-identical by day from above and close up (only the trees' wind differs), and
  TerrainTextureBudget 3/3, TerrainDisplacement 24/24, GroundLightField 30/30, Atmosphere 20/20 and TerrainPuddles 3/3 pass.
- **Project Auditor (built into 6.7, rules package 3.2.0 installed)**: 22,636 findings over 13 modules. The Code module failed
  inside Unity ("Collection was modified" while compiling the player assemblies). That is a Unity 6.7 bug, not the project:
  `EditorCompilation.IsAnyAssemblyBuilderCompiling` walks a list that `AssemblyBuilder.Build` changes. It fails the same way
  with only the SafeHaven assembly, so the game code cannot be audited as a player build yet. Run on the Editor's own builds,
  the code check works: 12,144 findings, all in our Editor tools (they don't ship), and 8,448 in Amplify Shader Editor. For
  CoreCLR, the only flags are five precompiled DLLs inside Unity packages (Plastic, NUnit, the Pipeline package). None is ours. Most findings are deliberate here: generated palettes, masks and 64 px combat sprites have no mipmaps on
  purpose, UI icons keep mipmaps (they are drawn small), meshes stay readable where runtime NavMesh building and fractures
  need them, and Resources is how content loads. Fixed:
  - The Dirt Path and Stone Path decals' normal maps were imported as colour textures. They are Normal Map now (DXT5nm).
    URP's Decal graph samples them as normals, so they read the same, at better precision.
  - **Prebake Collision Meshes** on: mesh colliders are cooked at build time instead of when a scene loads.
  - **Strip 2D Unused Variants** on: the game has no 2D renderer.
  For your decision:
  - **Direct3D 12 first** (Player › Windows: now D3D11, then D3D12). Unity recommends it for the GPU Resident Drawer and
    occlusion culling, and it is the only way Surface Cache GI gets hardware ray tracing. It needs a measured A/B in a build
    (the Editor would have to restart on D3D12).
  - Audio: 828 voice lines are Compressed In Memory and 539 more Decompress On Load. Streaming or Vorbis quality would save RAM
    on long lines. Another session is working on the voices now, so this waits.
  - Async upload (2 ms, 16 MB per frame) could be raised while a loading screen is up, to load faster. To measure first.
  - Three small package updates (Rider 3.0.40, Visual Studio 2.0.30, Scriptable Build Pipeline 4.0.4).
  - Amplify Shader Editor's 2D Sprite templates (`Hidden/Universal/Sprite Lit/Unlit`) no longer compile on URP 17.7: they call
    `SetUpSpriteInstanceProperties`, which 17.7 removed. They are editor templates that the game never draws. An Amplify
    update fixes them; until then they only add errors to the console when they compile.
- **Seen in URP 17.7's terrain code, not used yet**: its own **volumetric fog** (`_VOLUMETRIC_FOG`), **quadratic light falloff**
  (`_LIGHT_FALLOFF_QUADRATIC`, item 6) and **pre-exposure** (`_EXPOSURE`, Graphics › URP › Exposure). All three are off here.
  The regenerated terrain has their keywords, but Grass, LayeredLit, TreeWind, TerrainMoss, MeshSurface, SeeThroughLit and Water
  don't. Turning any of them on means those shaders first, or they would light and fog differently from the ground.
  The terrain's all-layers pass already uses the full 64 textures with the game's lighting on. Volumetric fog still fits, but
  pre-exposure would make it 65. `TerrainTextureBudgetTests` now counts both and fails if URP's Exposure is turned on before a
  texture is freed.
- **Mesh Surface: no tessellation where nothing is displaced.** 12 of the 45 Mesh Surface materials have no height range
  (the Haven's rock_07/09, rock faces and fire pit, and MLRT rocks, cliffs and the Cedrus bark, leaves and billboard). They were
  still cut into up to 16 pieces per edge near the camera. Their triangles now stay whole: one line, the terrain's own guard.
  Close-ups of four of them before and after match, apart from grass moving in the wind. MeshSurfaceTests 7/7 pass.
  The GPU saving has not been measured.
- **GPU Resident Drawer coverage, read in Play (Haven, 2026-12-10).** It drew 12,203 renderers and left 15,981 to the SRP
  Batcher. 15,878 of those were Mesh Surface (no DOTS instancing), 31 Water, 29 Grass, 39 Layered Lit (a property block) and a
  few others. `FrameBenchmark` now writes these counters in its profiled window (development builds): coverage, the
  exclusion reasons, visible and GPU-occluded instances, and how often the probes are re-lit.
- **Ambient probe set only when the change shows.** `DayNightCycle` set `RenderSettings.ambientProbe` every frame. On every
  change 6.7's GPU Resident Drawer re-lights all its instances: a job the main thread waits for, then uploads. The probe is now
  set when a colour moves by more than 0.2%, on a lightning flash, a fade, a jump of the clock, or when anything else changed the
  colours or the probe (the scene's lighting data, an Editor bake). At dusk in the Haven: 12 new probes in 600 frames instead
  of about one each frame. WeatherTests 14/14 (one new test).
- **Plants no longer animate their LOD cross-fade.** 31 Tree Wind prefabs (gathering plants, Lake Ferns, Lake Grass Clump,
  Maple Saplings, Cedar A) had Animate Cross-fading on. Tree Wind has no cross-fade, so they drew both levels whole for half a
  second and then switched anyway. 6.7's GPU Resident Drawer also leaves every such LODGroup to the SRP Batcher. They switch at
  once now, as the Haven Fern already did. `BuildGatheringModels.cs` writes the same. In Play, no renderer is excluded for it.
- **Mesh Surface on the GPU Resident Drawer (M2), tried and not kept.** With DOTS instancing in its four passes, all 15,878 went
  onto the drawer (coverage 12,203 → 28,081) and the rocks looked right. But two Play sessions, the same spot by the portal,
  midday, measured in both cameras, showed no gain. Top-down: 3.22 vs 3.28 ms main-camera CPU, 2.04 ms culling in both,
  697 vs 701 draw calls. Action: 4.03 vs 4.07 ms, 2.86 vs 2.85 ms culling, GPU 14.19 vs 14.54 ms. It costs twice the
  variants. Only worth another look in a development build if the benchmark there shows culling or draw submission on top.
- **Motion vectors (M6), measured, nothing to change.** With DLSS (previewed, not saved), URP's motion-vector pass costs
  0.07 ms CPU / 0.04 ms GPU top-down, and 0.83 ms CPU / 0.30 ms GPU in the action camera. In the Haven only three See-Through
  materials on static meshes drew it (36 renderers), and turning them off saved 0.02 ms. The rest is skinned and
  wind-animated meshes, which need their motion vectors under DLSS. With Bilinear or FSR 1 the pass does not run.

## Measured in the development build (2026-12-11: M1, M5, DX11/DX12, Surface Cache GI, DirectStorage)

Development build of 2026-12-11 (Unity 6000.7.0f1, URP 17.7), `FrameBenchmark` through `AgentScripts/RunBenchmark.ps1`.
- **Machine:** RTX 4090, 5120x1440, the player's own options (Custom preset, DLSS at 100% = DLAA, Volumetric Fog High, View
  Distance High).
- **Pacing:** forced for every run (no VSync, no cap, every frame drawn).
- **Quiet PC:** no other game running, LocalSpawn paused.
- **Results:** `Build/BenchResults/<mode>-<api>-<camera>[-rt][-ds][-tag]-<time>/` (txt, Player log, captures).

**The build.**
- **Time:** 204 min from cold. D3D11 and D3D12 compile separately, and the terrain shaders alone take about 6 h of CPU
  (Docs/TerrainShaderVariants_2026-12-10.md). A warm rebuild (the DirectStorage copy) took 5.9 min.
- **One shader error:** a Terrain (World) ForwardLit variant ran out of memory in FXC (`INSTANCING_ON`, D3D11). No scene
  draws terrain instanced, so the variant is never used. Terrain stripping stage 1 removes it.
- **Size:** `sharedassets0.assets.resS` is 4.45 GB, past 4 GiB. Every run loaded it without trouble.

**Unity 6.7 against 6.6: about the same on the GPU, less on the CPU.**
- **How it was compared:** the 6.6 development build of 2026-12-01 was run the same afternoon, with the same save, the same
  places and the same options.
- **Read the GPU time per drawn frame, not the frame time.** That build's benchmark predates forcing the pacing, so the
  player's 30 fps limit (`renderFrameInterval` 2) drew only every other frame, and its frame times read 5-6 ms.

| GPU ms per frame | 6.6 | 6.7 |
|---|---|---|
| Grown Haven (trees mode, the user's save) | 11.7 | 12.0 |
| Haven: portal / ring / far, day | 10.0 / 9.2 / 11.4 | 8.6 / 8.5 / 11.7 |
| Raid trees (Misty Woods, spot 4) | 12.0 | 11.8 |
| Raid by day, clear, spots 1-4 | 8.2-9.3 | 8.2-9.0 |

- **Caveat:** in the 6.6 build the terrain shader went over D3D11's 64 textures ("uses 65 texture parameters", fixed since,
  `TerrainTextureBudgetTests`). Its terrain was cheaper there: turning the ground off saves 0.4 ms in 6.6 against 2.0 ms in
  6.7. So 6.7 does the same total with more terrain work.
- **Where the trees spot went from 8.1 ms (2026-11-30) to 12 ms:** the save, not the engine. The same 6.6 build measures 11.7
  ms GPU with the newer save, which has more trees and buildings in the Haven.
- **Main thread:** about 20% less in the Haven (6.7-8.2 ms against 8.7-10.8 ms on 2026-11-30) and about 30% less in the
  Keeper's view (6.1-6.8 ms against 8.5-10.2 ms).

**Direct3D 11 against Direct3D 12 (top-down). The decision stands: D3D11 stays the default.**

| Median (max) / worst p95, ms | D3D11 | D3D12 | D3D12 + Surface Cache GI |
|---|---|---|---|
| Haven, 16 places | 9.9 (13.0) / 13.4 | 12.5 (15.0) / 15.1 | 32.4 (36.7) / 42.0 |
| Grown Haven (trees) | 12.0 / 12.2 | 14.0 / 14.2 | 14.7 / 15.8 |
| Raid trees | 11.8 / 12.2 | 13.3 / 13.6 | 14.1 / 14.3 |
| Raid by day | 7.8 (11.4) / 12.1 | 9.5 (13.0) / 16.3 | 9.9 (14.7) / 17.3 |
| Render thread, Haven | 2.6 | 1.9 | 17.7 |

- **D3D12 costs 1.5-2.5 ms more GPU** and saves a little on the render thread. Unity's own staff describe the same: split
  graphics jobs win on the CPU, and the GPU is slower (forum, "Why is DX12 so much slower than DX11?").
- **Surface Cache GI is not usable yet.** `RayTracingAccelerationStructure.Build` takes 25.5 ms of the render thread every
  frame in the Haven (profiler capture, forest place): the acceleration structure is rebuilt whole each frame for about
  28,000 renderers. Its own markers cost only about 0.15 ms. In raids it adds about 0.4 ms, but with 1 s hitches.
  Worth another look only with fewer renderers in the structure and no per-frame rebuild.

**Direct3D 12 crashes at launch: an engine bug, reported to Unity (2026-12-11 13:29).**
- **How often:** 3 of 10 D3D12 launches crashed in the first 20 s, during the shader warm-up
  (`ShaderVariantCollection.WarmUpProgressively`); none of the D3D11 launches did. One more D3D12 run crashed on quit, in
  Mono's cleanup, after its results were written.
- **Where:** the stack, named with the player PDB that ships with the Editor, was the same in all three:
  `ConstantBuffersD3D12::ResizeConstantBuffers` < `GfxDeviceWorker::RunCommand`, on the render thread.
- **Ruled out:**
  - Video memory: no device-removed or out-of-memory message, and the budget is 23 GB.
  - One bad `dx12_pso_cache_lib.bin`: the same cache file crashed once and loaded the next time.
- **Report:** sent with `unity bug`: three logs (user name, PC name and LAN IP removed) and one dump, no project.
- **Open:** whether `-force-d3d12-disable-pso-disk-cache` or `GraphicsStateCollection` warm-up avoids it.

**Loading (M1).** Warm, 3 runs each:

| | D3D11 | D3D11 + DirectStorage | D3D12 | D3D12 + DirectStorage |
|---|---|---|---|---|
| Haven load | 8.2-8.5 s | 8.1 s | 8.3-8.7 s | 8.2-8.7 s |
| Launch to Haven ready | 18.9-20.2 s | 18.7 s | 19.0-19.8 s | 19.1-19.8 s |
| Raid load | 3.9 s | 3.8-3.9 s | 4.0 s | 4.0 s |

- **Cold:** the first launch after the build took 35.8 s to the Haven on D3D11. On D3D12 it took 53.0 s: the warm-up gave up
  at 216 of 664 variants, and one 1.2 s hitch followed. Warm, the warm-up takes 0.25 s on D3D11 and 0.55 s on D3D12.
- **DirectStorage works on D3D11 too** (`dstoragecore.dll` loads), but it **gains nothing here**: the same times within
  0.3 s, from a fast NVMe drive with the files in the OS cache. Not worth turning on.
- **The DirectStorage build wrote `enable-directstorage=False` into boot.config** although `PlayerSettings.enableDirectStorage`
  was true during the build. The A/B ran after editing the copy's boot.config by hand. Not chased, since it gains nothing.
- **ECS:** `LocalWorld` costs 0.11-0.13 ms a frame.
- **GPU Resident Drawer coverage:** 43.3% in the Haven (12,203 drawn; 15,940 left out for missing DOTS instancing, nearly
  all Mesh Surface) and 71.9% in raids.

**The action camera in the Haven is the heaviest view.**

| Place | Frame, median | GPU | Render thread | Draw calls | Triangles |
|---|---|---|---|---|---|
| Portal | 17.7 ms | 17.7 ms | 13.5 ms | 24k (top-down: 1.1k) | 16 M |
| Far | 29 ms | 29 ms | 22 ms | 98k (top-down: 9.7k) | 110 M (top-down: 33 M) |

- **The far place, from its profiler capture:**
  - SRP Batcher draws take 9.6 ms of the render thread.
  - Other draws take 8.4 ms, and main-light shadows 1.5 ms.
  - The main thread spends 12 ms in the render loop and waits 10.8 ms for the GPU.
- **This meets the 2026-12-10 condition for another look at Mesh Surface on the GPU Resident Drawer** (draw submission on
  top). It still needs a run that turns things off one at a time in the action camera before anything changes: trees mode
  with `-sh-camera action` (terrain trees, grass and ground off, and LOD rows), and Mesh Surface with DOTS instancing,
  measured here and not by the portal.
- **Raids in the action camera** are fine: 12-16 ms, render thread 6.6 ms.

**Smaller findings.**
- **Dawn** (2:00 to 10:00 in 90 s): one 106 ms hitch at 6:00. No profiler marker explains it; to look at.
- **Keeper's view:** two hitches of 62 and 83 ms while switching height. Otherwise 6.7-8.5 ms.

**Next.**
1. NVIDIA Smooth Motion off and on, measured with PresentMon on D3D11 and D3D12, once the user has switched it on in the
   NVIDIA app. It is frame generation in the driver and works on D3D11, so frame generation is no reason to switch to D3D12.
   Unity 6.7 has DLSS super resolution only, no frame generation.
2. A newer NVIDIA driver (610.88 is from July), then a short D3D12 crash count and A/B.
3. The action-camera run that turns things off one at a time (above).
