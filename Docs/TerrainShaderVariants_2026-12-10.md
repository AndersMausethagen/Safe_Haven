# Terrain shader build time: findings and plan (2026-12-10)

This was a read-only analysis. Nothing in the project changed, and no Unity CLI or Editor command was run. Every count below was re-derived from the build's own shader compiler logs with a scratch script (factor_all.py, not kept). Path shorthands: Lit = `Assets/_Project/Shaders/Terrain/WorldTerrainLit.shader`, Base = `WorldTerrainBase.shader`, Add = `WorldTerrainAdd.shader` (same folder), Gen = `AgentScripts/GenerateWorldTerrainShader.py`, URP = `Library/PackageCache/com.unity.render-pipelines.universal@713cdbd875f7`.

## 1. Is a 6-hour build normal?

**No.** The time goes to the project's own generated terrain shaders, not to the build in general.

**How long so far.** The log's progress clock runs from [22618s] (Editor.log:321057) to [46375s] at 23:28. That is 6.6 h of shader compiling, and the build is still going: it is in the DX12 half of the Add shader (1937/3072).

| ForwardLit fragment pass | Variants dx11 + dx12 | CPU-s per variant | CPU-s | Wall time |
|---|---|---|---|---|
| Safe Haven/Terrain (World) | 4,608 + 4,608 = 9,216 | 39.1 | 360,011 | 4.18 h (7,543 s + 7,507 s; the two APIs ran one after the other, Editor.log:325454, :325550) |
| Hidden/Safe Haven/Terrain/Add | 1,536 + 1,536 = 3,072 | 36.4 | 55,887 for dx11; about 112,000 with dx12 | about 1.3 h (dx11 took 2,347 s; dx12 still running) |
| Hidden/Safe Haven/Terrain/Base | 768 + 768 = 1,536 | 20.4 | 31,313 | 22 min (Editor.log:326067-326068) |
| URP stock Terrain/Lit + Add Pass + Base Pass | 4,224 per API | 6.5 to 7.7 | 62,866 | about 26 min |

**Our three terrain shaders: about 5.9 h of the 6.6 h.** Everything else seen so far is about 48 min.

**For comparison:**
- URP's own terrain shader costs 7.6 CPU-s per variant (Editor.log:324442). Ours costs 39.
- The next-largest non-terrain shader, Forest Ground ASE, took 7.5 min.

## 2. Why it is slow: number of variants × cost per variant

**The variant count.** The World shader's ForwardLit fragment pass has 4,608 variants per graphics API. The dx12 compiler log has exactly 4,608 distinct keyword sets.

- **4,608 = 6 material keyword sets × 768**
- **768 = 2 × 3 × 2 × 2 × 2 × 2 × 2 × 2 × 2**, one factor per keyword:

| Keyword | Ways | Pragma |
|---|---|---|
| Main-light shadows: {_MAIN_LIGHT_SHADOWS, _MAIN_LIGHT_SHADOWS_CASCADE} | 2 | Lit:144 |
| Fog: {off, EXP, EXP2} | 3 | Lit:169, via Fog.hlsl |
| {none, LIGHTMAP_ON + DIRLIGHTMAP_COMBINED} | 2 | Lit:174-175 |
| _SCREEN_SPACE_OCCLUSION | 2 | Lit:163 |
| _SHADOWS_SOFT | 2 | Lit:162 |
| _LIGHT_COOKIES | 2 | Lit:166 |
| _SCREEN_SPACE_IRRADIANCE | 2 | Lit:164 |
| INSTANCING_ON | 2 | Lit:187 |
| _ALPHATEST_ON | 2 | Lit:119 |

- **Keywords that are always on** and add no factor: _CLUSTER_LIGHT_LOOP, PROBE_VOLUMES_L1, _ADDITIONAL_LIGHT_SHADOWS, _REFLECTION_PROBE_BLENDING, _REFLECTION_PROBE_ATLAS, REFLECTION_PROBE_ROTATION.
- **The 6 material sets:**
  - {BH} and {BH, AL} come from the build materials.
  - {}, {N}, {N, M, BH} and {N, M, BH, AL} come from `Warmup.shadervariants`, which is in the build through `Resources/RenderingSettings.asset:68`.
  - (BH = _TERRAIN_BLEND_HEIGHT, AL = _WORLD_ALL_LAYERS, N = _NORMALMAP, M = _MASKMAP.)
- **Add:** 4 material sets × 384. It has no screen-space irradiance and no _WORLD_ALL_LAYERS (Add:140-179), so the 6 sets fold to 4.
- **Base:** 2 sets (_NORMALMAP) × 384 (Base:116-159).
- **Both APIs are compiled in full.** ProjectSettings.asset:568 lists `m_APIs: 02,12`, which is D3D11 first (the default), then D3D12. Both are compiled with FXC.

**The cost per variant.** FXC time grows linearly with the instruction count, about 5-7 ms per instruction slot (measured offline in the cost report).
- A World four-layer variant is about 5,342 slots; the all-layers variant is 7,302. URP's stock terrain is about 1,100.
- So: 9,216 × 39.1 CPU-s = 360,000 CPU-s. Spread over about 24 compilers in parallel (180,312 / 7,543), that is **4.2 h for this one pass**.

**Why it grew.** The 8 Nov build had 2,304 World variants for both APIs together (Logs/ShaderVariants.txt:152). Two new factors explain the ×4:
- Surface Cache GI was made active in PC_Renderer (an uncommitted change), which adds _SCREEN_SPACE_IRRADIANCE.
- The lightmap pair started to survive.

Because the 6.7 upgrade emptied the shader cache, this build got only 1 cache hit (Editor.log:325454).

**Corrections to the inputs:**
- **The lightmap factor ("K") is LIGHTMAP_ON + DIRLIGHTMAP_COMBINED, not SHADOWS_SHADOWMASK.** Each appears in 2,304 of the 4,608 dx12 variants, always together. SHADOWS_SHADOWMASK and LIGHTMAP_SHADOW_MIXING appear in none.
- **The shader's name** is "Safe Haven/Terrain (World)" (Lit:3).
- **The cost is 39 CPU-s per variant, not 45.** For Base it is 20 CPU-s, not 1.4 s.
- **The Add shader is the second-largest item**, at about 1.3 h, and was not analysed in the inventory.
- **The Mobile quality level is not a factor** (see section 3c).
- **The Meta passes must stay.** One reviewer refuted the proposal to strip them (see section 5).

## 3. Safe strips

### 3a. One C# stripper (IPreprocessShaders): rules that both reviewers confirmed

**Status (2026-12-11): built, no build has run it yet.** `TerrainVariantStripper.cs` with its guards in `TerrainVariantGuards.cs` (EditMode: TerrainVariantStripperTests). It reads keywords through `shader.keywordSpace.FindKeyword` (as URP's ShaderScriptableStripper does) rather than `new ShaderKeyword(shader, …)`. Off for one build: `SAFEHAVEN_KEEP_TERRAIN_VARIANTS=1`. **S1 strips the ForwardLit pass only** (after review): see the warm-up note under S1.

**Where it goes.** New file `Assets/_Project/Scripts/Editor/Rendering/TerrainVariantStripper.cs`, built like `DecalIrradianceStripper.cs`:
- callback order 100 (DecalIrradianceStripper.cs:25), which runs after URP (0) and before ShaderVariantReport (int.MaxValue);
- `new ShaderKeyword(shader, …)` and removal from the back of the list (:40-49);
- a log line after the build (:53-57).

**What it matches.** The three shader names. **Leave the Meta pass alone.**

**Why it does not cost a recompile.** It changes no shader source, so surviving variants keep their cache entries. A stripped variant that is requested anyway falls back to the nearest variant (`strictShaderVariantMatching: 0`, ProjectSettings.asset:211). Every rule has a build-time guard: if the guard trips, the rule switches itself off and logs a warning.

**S1. INSTANCING_ON** (as built: the ForwardLit pass only; the plan said all passes except Meta)
- All 11 build-scene terrains have `m_DrawInstanced: 0` (e.g. SafeHaven.unity:293325).
- No runtime code sets drawInstanced.
- Displacement needs non-instanced vertices (TerrainDisplacementEditor.cs:198-199).
- The variant survives today only because 6 terrain materials tick GPU Instancing (e.g. Haven World Terrain Displacement.mat:19), plus a bare warm-up entry.
- **That warm-up entry was drawn by a player, so S1 keeps the shadow and depth passes.** World's `INSTANCING_ON` entry (pass type 13, no other keyword) is not in the Editor-recorded collections (12c51cc3f, 5d58f9b33). It arrived in b699f6f1b through `RecordShaderWarmup.MergeFromPlayerLogs`, which reads a development player's "Uploaded shader variant to the GPU driver" lines and maps every named pass to type 13, so the pass is lost. With no other keyword it cannot be ForwardLit (always _CLUSTER_LIGHT_LOOP, PROBE_VOLUMES_L1 and more); only ShadowCaster without a punctual shadow, DepthOnly, DepthNormals or Meta fit. Nothing found explains it: every terrain has `m_DrawInstanced: 0`, no code sets drawInstanced, and no runtime code draws instanced. Stripping it there could put the patch's depth or shadow in the wrong place with every guard clear, while those passes cost about 40 variants per API and a few CPU-seconds each (Editor.log:325300-325600). ForwardLit holds the saving, so the counts below do not change. To learn the pass: one development build with Log Shader Compilation, grep `Safe Haven/Terrain (World).*keywords INSTANCING_ON`.
- **Guard (mandatory):** every build-scene Terrain must have drawInstanced false. RaidMapBaker.cs:221 turns it on during a rebake. An instanced draw that falls back to a non-instanced variant would draw the ground in the wrong place.
- The "Live" list in TerrainTextureBudgetTests.cs:22 is a stale worst case. That test compiles from source, so the stripper does not affect it.

**S2. LIGHTMAP_ON, DIRLIGHTMAP_COMBINED** (plus SHADOWS_SHADOWMASK, LIGHTMAP_SHADOW_MIXING, DYNAMICLIGHTMAP_ON, which cost nothing today)
- There are no lightmaps. The Encounter LightingData assets have 0 lightmaps (parsed), and the other scenes use the built-in empty LightingData (SafeHaven.unity:96).
- Every light is Realtime (`m_Lightmapping: 4`).
- Unity's Automatic stripping (GraphicsSettings.asset:57) still kept the pair, because Baked GI is on for APV.
- **Guard:**
  - no `Lightmap-*` texture among the dependencies of the build scenes (use AssetDatabase.GetDependencies; do not open the scenes);
  - no scene or prefab light with bake type Mixed (check `lightmapBakeType`, not the mixed-lighting mode).
- A future static-land lightmap bake brings the variants back automatically.

**S3. _ALPHATEST_ON** (all passes except Meta)
- All 11 build TerrainData assets have empty `m_Holes` (parsed from the binary files).
- The only call to SetHoles is in a test (TerrainMossTests.cs:159).
- URP's own holes rule only applies to URP's shaders (URP/Editor/ShaderScriptableStripper.cs:166-168), so `m_SupportsTerrainHoles` (PC_RPAsset.asset:26) does nothing for ours.
- **Guard:** no build-scene TerrainData has a holes texture allocated. As built it also scans the player scripts for Unity 6.7's ways to write holes: `SetHoles`, `SetHolesDelayLOD`, `TerrainPaintUtility.EndPaintHoles`, `PaintContext.ScatterHoles`, and the holes texture by name (`TerrainData.HolesTextureName` with `CopyActiveRenderTextureToTexture`, `DirtyTextureRegion` or `SyncTexture`).

**S4. _SCREEN_SPACE_IRRADIANCE on D3D11 only** (World only)
- This one was not in the reviewers' list, because the keyword is reachable on DX12. I verified it myself.
- `RayTracedLightDecision` refuses every API except Direct3D 12 (GraphicsOptions.cs:168).
- Unity 6.7 has separate `ShaderCompilerPlatform.D3D11` and `D3D12` values (UnityEditor.CoreModule.xml).
- The worst case is that DX11 terrain draws without screen-space irradiance, which is the intended DX11 look.

**Side effect.** S3 and S4 each remove the dx11 variant that failed with "out of memory" (Editor.log:325603).

**Resulting counts, ForwardLit fragment** (dx11 / dx12, then the total):

| Shader | Today | After S1 | After S2 | After S3 | After S4 |
|---|---|---|---|---|---|
| World | 4,608 / 4,608 = 9,216 | 2,304 / 2,304 | 1,152 / 1,152 | 576 / 576 | **288 / 576 = 864** |
| Add | 1,536 / 1,536 = 3,072 | 768 / 768 | 384 / 384 | 192 / 192 | **192 / 192 = 384** |
| Base | 768 / 768 = 1,536 | 384 / 384 | 192 / 192 | 96 / 96 | **96 / 96 = 192** |
| Sum | 13,824 | | | | **1,440 (−89.6%)** |

The World vertex, hull and domain stages go from 48 to 12 per stage per API.

### 3b. Generator pragma changes for the confirmed rules
None are needed. **Do not** delete the dead pragmas in Gen: it saves nothing, because they are already single-valued, and changing the source forces a cold recompile.

### 3c. The Mobile quality level
This is not a lever.
- QualitySettings.asset:61-62 already excludes Mobile on Standalone.
- `_LIGHT_LAYERS`, which only Mobile turns on, came out off-only in this build. That proves Mobile is not in the union.

### 3d. Other options (need a decision or a check)

**Lightmap Modes = Custom** (GraphicsSettings.asset:57, 62-67)
- It would remove the lightmap pair from every shader in the build, not only the terrain.
- It is a project-wide setting, so it needs your OK. Use the same guard idea.

**URP's stock terrain shaders** (62,866 CPU-s, about 26 min)
- No build material is known to use them.
- Find why they are in the build: the BuildReport, or `Temp/shader-stripping.json` (ExportShaderVariants is on).
- Suspects: `UsePass "Universal Render Pipeline/Terrain/Lit/SceneSelectionPass"` (Base:360), or URP's default terrain material.
- Strip them only after confirming that no terrain falls back to them.

### 3e. Further levers with an unchanged picture (not checked by the reviewers; I verified URP support)

**R2 (C#): drop the variants where _SHADOWS_SOFT is off**
- The soft variant already checks at runtime whether each light is soft (`shadowParams.y`, URP/ShaderLibrary/Shadows.hlsl:539-547).
- URP sets that value to 0 for hard lights or when soft shadows are unsupported (URP/Runtime/ShadowUtils.cs:552).
- URP only keeps the off variant because of an open TODO (ShaderScriptableStripper.cs:645).
- There is no soft-shadow option in GraphicsOptions.
- SeeThroughVariantStripper already makes the same bet.
- Effect: ÷2.
- **Built another way (§8):** stripping the hard variants turned out unsafe (URP draws with them when shadows are off), so the soft-shadow keywords became a runtime branch instead.

**G1 (Gen): fog as a runtime branch**
- In `tessellate_shader()` (Gen:547), which runs on all three shaders, replace the `#include_with_pragmas …/Fog.hlsl` line with `#pragma dynamic_branch _ FOG_LINEAR FOG_EXP FOG_EXP2`.
- This is exactly what URP's own Fog.hlsl:5-6 does when its dynamic-fog option is on, and Fog.hlsl contains nothing else.
- URP's DistanceFog.hlsl handles `FOG_*_KEYWORD_DECLARED`.
- Effect: ÷3, in every stage.

**G2 (Gen): screen-space AO and cookies as runtime branches**
- Change _SCREEN_SPACE_OCCLUSION and _LIGHT_COOKIES from `multi_compile_fragment` to `dynamic_branch_fragment` (Lit:163/166, Base:134/135, Add:158/159).
- URP supports this: AmbientOcclusion.hlsl:10-17 and LightCookie/LightCookie.hlsl:10-17.
- No terrain or GroundLight code tests these keywords with `#if` (checked with grep).
- Effect: ÷4.
- Texture budget: each such variant binds what today's all-on variant binds, and that variant already fits. TerrainTextureBudgetTests must still pass.

**Counts after S1-S4 + R2 + G1 + G2** (dx11 / dx12):
- World 12 / 24 = 36
- Add 8 / 8 = 16
- Base 4 / 4 = 8
- **Sum: 60 (−99.6%)**

**Later, after a check in the Play view:** trim the warm-up entries that create the 4 extra material sets. That takes World from 6 sets to 2, i.e. 36 → 12.

## 4. Making each variant cheaper (from the cost report)

All of these were measured with offline FXC. The slot counts are exact; the times are ±10%. Every one changes the shader source, so do them in one batch with G1 and G2.

| Fix | Where | Effect | Look | GPU |
|---|---|---|---|---|
| P1: vectorise the noise hashes | Gen:126-135, Gen:353-360, WorldTerrainDisplacement.hlsl:204-213 | four-layer −843 slots (33→28 s); all-layers −1,066 (51→39 s) | none | none, or less |
| P2: anti-tiling and macro-colour noise in one loop over the layers | Gen layer_sampling | −359 | none | low |
| P3: the 4 height taps in one loop | WorldTerrainDisplacement.hlsl:358-361 | −307 | none | low; A/B near the player |
| P4: frost and snow share their noise | Gen CALL | −174 | none | none |
| P5: one shared footprint lookup | Gen CALL + WorldSurfaceNormal | −123 | none | none |
| P6: surface debug view behind an editor-only keyword, stripped in players | Gen | −140 | none in game | removes a branch |
| P7: Base pass compiles out the displacement normal, footprints and debug | Gen CALL | Base 17.2 → 9.7 s | none (Base only draws beyond 1,000 m, where the displacement fade is 0) | none |
| P8 (optional): frost shadow as one hardware-filtered tap | Gen | −126 | frost edges slightly harder; needs a side-by-side | fewer taps |
| P9 (needs checks): DXC for DX12 only | pragma | 2.2 s vs about 33 s per variant | different backend; A/B on DX12 | measure |

For P9, check the Unity 6.7 docs for the `use_dxc` syntax and its tessellation support first.

**Combined P1-P6:** 39.0 → 22.3 s per variant, about −43%.

**How much these matter depends on the stripping:**
- With only section 3a done, they save about 15 min per cold build.
- Once the count is down to 60, they barely change build time. They still matter for:
  - Editor iteration: every regeneration compiles variants on demand, at 30-50 s each;
  - headroom against out-of-memory failures;
  - the case where G1 and G2 are rejected.

## 5. What must stay, and why

- **_SCREEN_SPACE_IRRADIANCE on D3D12.** SCGI is planned as a player switch. It must stay `multi_compile`: URP's GlobalIllumination.hlsl:21/243/296 and GroundLight.hlsl:48/62/210 test it with `#if`, so as a runtime branch it would silently always be off.
- **The Meta passes, at least Base's.** At runtime SCGI renders the terrain's base material through its Meta pass (URP SurfaceCacheWorldAdapter.cs:1011, :1081, :1279).
- **_SCREEN_SPACE_OCCLUSION, both values.**
  - The Ambient Occlusion option switches it (GraphicsOptions.cs:436).
  - Keep the Sky Occlusion renderer in PC_RPAsset:20-21. It is what keeps the off variant alive until G2 lands.
- **_MAIN_LIGHT_SHADOWS and _CASCADE.** Low shadows use 1 cascade (GraphicsOptions.cs:27, :430).
- **_LIGHT_COOKIES, both values.** Used by CloudShadows and SiteLight.
- **_SHADOWS_SOFT, on.**
- **Fog EXP and EXP2.** The Haven uses Exp2; the raids, encounters and prologue use Exp.
- **APV:** PROBE_VOLUMES_L1.
- **_ADDITIONAL_LIGHT_SHADOWS and _CASTING_PUNCTUAL_LIGHT_SHADOW.** Torches and point lights.
- **The material features:** _TERRAIN_BLEND_HEIGHT, _WORLD_ALL_LAYERS, _NORMALMAP, _MASKMAP.
- **D3D11 itself.** It is the default API. Going DX12-only would halve every number above, but that is your decision:
  - It costs main thread time, and first load took 42 s instead of 9 s (Docs/PerformanceResearch_2026-11-30.md:262-263).
  - "Direct3D 12 first" is still open (Docs/Unity67UpgradePlan_2026-12-10.md:193-195).
- **_VOLUMETRIC_FOG: do not hard-strip it.** URP brings it back by itself if its volumetric fog feature is added later. Mind the texture budget then.
- **_WRITE_RENDERING_LAYERS: do not strip it.** It is a suspected existing bug, not verified:
  - The build decides the variants from MSAA 4 (PC_RPAsset.asset:29).
  - With AA Off, TAA or an upscaler (MSAA 1, GraphicsOptions.cs:16), ground decals on the terrain may disappear.
  - The default is 4x MSAA (GameOptions.cs:75, default index 2), so the default look is not affected.
  - A fix would double World's ForwardLit count (864 → 1,728, or 36 → 72).

## 6. How to verify

**A. The build log**
- In the "Compiling shader" blocks, "After scriptable stripping" should read:

| Pass | After stage 1 (dx11 / dx12) | After stage 2 (dx11 / dx12) |
|---|---|---|
| World ForwardLit fp | 288 / 576 | 12 / 24 |
| Add ForwardLit fp | 192 / 192 | 8 / 8 |
| Base ForwardLit fp | 96 / 96 | 4 / 4 |

- The `[TerrainVariantStripper]` line shows counts per rule and each guard's verdict.
- There is no "Shader error in 'Safe Haven/Terrain (World)'".
- Turn on ShaderVariantReport for that build (ShaderVariantReport.cs:30-38) and compare against Logs/ShaderVariants.txt.
- The next build without terrain changes should show large "Local cache hits" numbers.

**B. Guard tests** (EditMode, through RunTests.ps1)
- Give each guard a positive case and check that it turns its rule off: holes allocated, drawInstanced on, a lightmap dependency, a Mixed prefab light.
- Check that the three shader names resolve with Shader.Find.
- After G1/G2, run TerrainTextureBudgetTests.

**C. Pictures, in the built player** (build only when you ask for one)
- **Baseline:** take the "before" shots from this build.
- **Where:** the Haven plus one raid that uses APV (e.g. Encounter_BrukamsBridge).
- **Cameras:** top-down camera first, then the action camera.
- **APIs:** DX11 (the default) and DX12 (`-force-d3d12`; also with `-sh-scgi` where the card supports ray tracing).
- **Keep fixed:** time of day and weather.
- **Settings to cover:**
  - the defaults;
  - Shadows Low (1 cascade);
  - AO off;
  - AA Off and TAA (decals);
  - visible fog;
  - cloud-shadow cookies;
  - night torches.
- **Compare with a pixel diff.** Stage 1 should be identical. Stage 2 should be identical except for last-bit noise.
- **Frame time:** an A/B with FrameBenchmark on a quiet PC, top-down first, for G1, G2 and the P fixes.

## 7. Expected build time afterwards

| State | Terrain fragment variants (both APIs) | CPU-s | Wall time at about 24 compilers |
|---|---|---|---|
| Today | 13,824 | about 503,000 | about 5.9 h |
| Stage 1 (C# only) | 1,440 | about 51,700 | about 36 min |
| Stage 1 + P1-P7 | 1,440 | about 29,000 (estimate) | about 20 min |
| Stages 1 + 2 | 60 | about 2,200 | 2-3 min |
| Unchanged terrain source, warm cache | 0 compiled | about 0 | about 0 (not verified) |

- **The rest of a cold build:** about 75 min of other shaders so far, including about 26 min for the stock terrain shaders, plus whatever follows the Add shader. A cold build after stages 1 + 2 should take roughly 1.3-1.5 h, or about 1 h if the stock terrain shaders go too.
- **Later builds** reuse the local shader cache in Library, unless the terrain source changes. A change to the generator, to WorldTerrainDisplacement/Domain/AllLayers.hlsl, GroundLight.hlsl or SpecularAA.hlsl, or a URP or Unity update all force a cold recompile. That is why the stripping matters.

**Order of work:**
1. Keep this build as the baseline and check the decal question in it.
2. Stage 1 (C# only, no source change). The next build should hit the cache.
3. Stage 2 together with P1-P7: one regeneration, one cold build.
4. Trim the warm-up entries after a check in the Play view.

**Your decisions:** DX12-first or DX12-only, Lightmap Modes = Custom, and the stock terrain shaders.

## 8. Stage 2: built (2026-12-11)

The user approved stage 2 on 12-11 ("ja, bygg trinn 2 etter målingene"). It was built after the Unity 6.7 measurements. There has been no build since, so the counts in §6A are still unread.

**Built:**
- **G1, G2 and R2 (generator).** `runtime_branches()` in `tessellate_shader()` turns four keyword sets into `dynamic_branch` in all three shaders:
  - fog: `_ FOG_LINEAR FOG_EXP FOG_EXP2`;
  - `_SCREEN_SPACE_OCCLUSION` and `_LIGHT_COOKIES`, as `dynamic_branch_fragment`;
  - soft-shadow quality, `_ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH`, as `dynamic_branch_fragment`, in the forward and GBuffer passes.

  If URP's lines change, it stops instead of passing them on.
- **R2 as a branch, not a strip rule.** A first version stripped the hard variants (rule S5). The review found it unsafe: URP draws with them when shadows are off (`m_StripShadowsOffVariants`, MainLightShadowCasterPass.cs:266, ShadowUtils.cs:822-828), and the warm-up list holds hard entries. S5 was removed. Instead, the soft-shadow keywords run as a branch:
  - URP's Shadows.hlsl supports this (`SHADOWS_SOFT_DYNAMIC_BRANCH`).
  - With `_SHADOWS_SOFT` it filters through `SampleShadowmapFilteredRuntimeQuality` with `_MainLightShadowParams.y` (lines 293 and 502-550). That is the body the static `_SHADOWS_SOFT` variant runs.
  - The LOW, MEDIUM and HIGH qualities use the same runtime filter in place of URP's unrolled ones.
- **The stock URP terrain shaders.** The base pass borrowed URP's selection pass with `UsePass "Universal Render Pipeline/Terrain/Lit/SceneSelectionPass"`. That put URP's TerrainLit (17.9 MB in the 12-11 build report) and its Add and Base passes in every build. Nothing else referenced them:
  - no asset dependency, preload, always-included entry or warm-up entry;
  - every build-scene terrain and the three raid terrain materials use the World shader.

  `own_selection_pass()` now copies the World shader's own SceneSelectionPass into Base. URP's small Basemap Gen stays: the World shader uses it to bake basemaps.
- **P1.** `WorldCliffNoise`, `WorldWetNoise` and `WorldRockNoise` compute the four or eight corners at once. Each axis has only two values, so the hash's first steps run once per axis. The operations and lerps run in the same order, so the values are the same.
- **P3.** The four height taps of `WorldSurfaceNormal` run in one `[loop]`. The sum is still right − left and front − back.
- **P4 and P5.** Frost and snow share `WorldGroundPatches`, `WorldGroundGrain` and `worldFootprintMask`, which the fragment reads once.
- **P6.** The surface preview needs the material keyword `_WORLD_SURFACE_DEBUG`, a `shader_feature_local_fragment` in World and Add. `TerrainSurfaceWindow.SetSurfaceDebug` sets it, and so do the tests. No game material has it, so no build variant carries it.
- **P7.** The base pass leaves out `WorldSurfaceNormal`, the footprint block and the preview:
  - it draws only beyond `basemapDistance` (1,000 m, checked on the Haven terrain);
  - the displacement detail fades out by 35 m;
  - the footprint field is 64 m at most.

**Not built:**
- **P2.** Only the four-layer pass uses it, and the Haven draws through the all-layers pass. It also needs an indexed loop over the layer UVs, so measure it first.
- **P8 and P9.** Both are optional, and P9 needs checks first.
- **The base pass's DepthNormals still composes the height normal.** That pass defines no `TERRAIN_SPLAT_BASEPASS`, so P7 does not reach it. It only draws beyond 1,000 m, so the saving is small.

**Checked:**
- **Edit-mode A/B on the Haven.** A hidden probe camera rendered the same four shots before and after: top-down, action camera, close ground, and the horizon with fog. On pixels that are stable within each pair, the ground is unchanged:
  - the signed mean difference is about 0;
  - the changes sit on grass edges and tree shadows, which move with the wind between sessions.

  No placeholder (cyan) pixels. No shader errors. Both shaders keep the existing `WorldRockHeightAt` warning.
- **The same A/B with the weather on** (after the review, with R2 as a branch): three states, set as globals.
  - Wet: `_SafeHavenWetness` 1, rain 0.6.
  - Frost: `_SafeHavenSeason.w` 1.
  - Snow: frost plus `_SafeHavenSnow` 0.6.

  The signed mean difference is under 0.08 in every shot. The changes are leaves and their dappled shadows, which moved with the wind. The snow and frost patterns are identical in a full-size crop.
- **Warm-up.** All 31 terrain entries in Warmup.shadervariants still name a real variant (each built as a `ShaderVariant`, none rejected).
- **Tests:**
  - TerrainVariantStripperTests 19/19. A new test fails if any of the nine branch keywords compiles as variants again, or if a terrain shader names a URP pass in a `UsePass`.
  - TerrainDisplacementTests 24/24. The Base normals case asserts that the base pass draws no height normals. A control in the same case tilts the mesh normal under a known sun and needs the picture to change, so the zero is not a dark render. The footprint case renders `_SurfaceDebug` 3 without its keyword and needs the normal picture (P6).
  - TerrainTextureBudgetTests 3/3, ShaderWarmupTests, TerrainPuddlesTests and ConventionTests all pass.

**Lightmap Modes = Custom (built 2026-12-11, the user: "gjør anbefalt").**
- Project Settings › Graphics › Shader Stripping › Lightmap Modes is now Custom with no mode ticked. Builds leave out every shader's lightmap variants (`LIGHTMAP_ON`, `DIRLIGHTMAP_COMBINED`, `DYNAMICLIGHTMAP_ON`, `SHADOWS_SHADOWMASK`, `LIGHTMAP_SHADOW_MIXING`), not only the terrain's. The game bakes no lightmaps; probe volumes light it.
- **The guard.** As a build starts, `TerrainVariantStripper` runs S2's lightmap guard even when every terrain variant is kept. If the build has a lightmap, a Mixed or Baked light, or Realtime GI while every mode is off, the build fails with a `BuildFailedException` that names what was found and the setting to change (`TerrainVariantGuards.LightmapModesProblem`). If the guards cannot read the project, it warns instead.
- **What it does not check.** A partly ticked Custom set is not compared with the modes a build needs.
- **Tests.** One test checks the decision, and one checks that this Unity version still names the six keep flags and the mode the way the guard reads them.

**Owed:**
- **The next build's log** (§6A). Look for:
  - ForwardLit fp after stripping: World 12/24, Add 8/8, Base 4/4;
  - the `[TerrainVariantStripper]` line;
  - no URP TerrainLit in the build report's shaders.
- **Pictures in the built player** (§6C).
- **A frame-time A/B** on a quiet PC: P3's `[loop]` and the dynamic branches should be neutral, but nobody has measured them yet.
