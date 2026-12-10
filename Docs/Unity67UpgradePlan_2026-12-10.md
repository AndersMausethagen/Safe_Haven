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
| 8b | **Statics cleanup analyzers** (UAL0010 / UAL0013: ~1,900 warnings in 536 files since 6.7) | Every type with static fields should say `[AutoStaticsCleanup]` (Unity resets them on entering Play mode without domain reload; the type must be `partial`) or `[NoAutoStaticsCleanup]` (kept on purpose). The project already guards the same hazard its own way: `ResetForNewPlaySession` per system and EngineHazardTests' KeptStatics list. Migrate system by system where it replaces hand-written resets (a reset method deleted, its KeptStatics entries become `[NoAutoStaticsCleanup]`), never as one sweep; until then the warnings can be hidden for our assemblies (`-nowarn:UAL0010,UAL0013` in a csc.rsp) so real warnings are seen. Your call: it is a project-wide compiler setting. |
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
  This PC (RTX 4090, DirectX 11) has neither FSR 3 nor FSR 4, so both fall back to STP here; Auto picks DLSS.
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
    way back is the `AI_NAVIGATION_IGNORE_TERRAIN_TREES` scripting define (project-wide, needs your OK); the A/B on the
    same seed with it set is still to do.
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
