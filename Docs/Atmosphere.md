# Atmosphere: fog, fog of war, light and night

The world's mood in the way of Gord: mist that lies in the low ground and glows around torches, ground the player has
never seen lost in darkness, and at night a grey, colourless veil over everything beyond the reach of sight and light.
Safe Haven stays bright inside the ward; torches push the dark back; creatures prowl the night outside.

## What the player sees

| | Day | Night |
|---|---|---|
| Ground never explored | Dark, slowly turning fog | Same |
| Explored, far from the player | Plain to see | Grey, dim veil |
| Within the player's sight (12 m) | Plain | Plain, cold moonlight |
| Inside the ward, around a campfire or torch | Plain | Plain, lit warm by the fire |

Volumetric fog lies over all of it: thin morning mist at home, thick drifting mist in the Misty Woods, darker and
denser at night, lit through the shadow maps by the sun or moon (shafts between trees) and glowing around fire. It can
lie as a blanket that follows the ground and spills down slopes, rolls in and out in large banks, thickens with the
weather, gathers in fog areas (hollows, marshes) and makes monsters see less far.

## How it is built

- **`AtmosphereFeature`** (renderer feature on `Settings/Rendering/PC_Renderer`, shader `Shaders/Atmosphere.shader`).
  Game cameras only; the Scene view stays clear. Two Render Graph passes before post-processing:
  1. *March* at half resolution, with separate fog and shaft targets: each view ray is sampled (`steps`) up to the scene depth or `maxDistance`; density =
     `density` × e^(−height above `baseHeight` × `heightFalloff`) × drifting value noise, thinned by `clearing` inside
     visibility sources; light = ambient + sun/moon × its shadow cascades × Henyey-Greenstein phase + the nearest 8
     `AtmosphereLight`s. Output: in-scattered fog light and transmittance, plus light-only shaft energy.
  2. *Composite*: shafts add a soft, near-neutral glow in the air without tinting surfaces; actual fog
     still uses scene × transmittance + fog light. Then the night veil (× `_SafeHavenNight` from `DayNightCycle`)
     outside every `VisibilitySource`, then the unexplored fog from the `ExplorationMap` texture. The fog of war is
     laid on the ground the player stands on: a pixel of something tall near the camera takes the ground behind it.
- **Volume overrides** (Add Override › Safe Haven): **Atmospheric Fog** and **Fog of War**. Set in `SafeHaven_Volume`
  (thin mist, fog of war), `SafeHaven_Night` (denser, darker mist, stronger moon and fire in the fog) and
  `MistyWoods_Volume` (thick mist, fog of war). Because they are volume components, weather or event volumes can
  change them too.
- Safe Haven's weather volume uses `SafeHaven_HomeOvercast`, a home-specific, less desaturated grade. Its terrain mist
  is lighter than the forest preset and remains driven by the current weather; Clear weather disables it.
- **`VisibilitySource`**: the player (`PlayerArmature`: sight 12 m, reveals 20 m, not a light), the portal (follows
  the ward radius + 4 m), campfires (10 m) and torches (9 m), a lit extraction beacon. `IsLight` sources count as light
  for night creatures (`VisibilitySource.IsLit`).
- **`AtmosphereLight`** on a `Light`: it glows in the fog with the light's own colour, intensity and range (flicker
  included). On torches, campfires and lit beacons.
- **`ExplorationMap`** (one per scene, on the "Atmosphere" object): a grid (`ExplorationGrid`, plain C#, tested) over all
  terrain tiles, revealed around every revealing source five times a second and uploaded as an R8 texture. In
  SafeHaven it is saved (`Persist`, a `SaveableEntity`, one bit per cell); in raids it starts dark every run.
- **`LightFlicker`**: perlin flicker for fire lights.
- **`FogGround`** (on "Atmosphere", an `ISceneSetup` after the raid map turns): bakes every terrain tile's height into a
  small texture, so the fog can follow the ground. **`FogArea`**: pockets of extra fog (up to 8 nearest the camera).
  **`AtmosphereConditions`**: the weather's fog factor (from `DayNightCycle`) and the fog's density as drawn, read by
  monster sight (`PerceptionRules.FogSightScale`).
- **Designer tools** (`Editor/Environment/AtmosphereSetup`): Set Up Open Scene, Apply Preset, Fog Area (below).
- **See-through occluders** (`SeeThrough`, `Shaders/SeeThrough/`, `Editor/Environment/SeeThroughMaterials`): below.
- **Torch** (`Data/Buildings/Torch`, 2 Sticks + 1 Nettle Fiber, known from the start): a post with a flame, a warm
  flickering light, `AtmosphereLight` and a `VisibilitySource`. Built inside the ward like any structure. Rebuilt by
  `AgentScripts/BuildTorch.cs`.
- **`NightProwlers`** (SafeHaven, "Night Prowlers"): see GDD §6.3. Weak wolves, at most three, appear out of view 30–48 m
  from the player and outside light at night once the first breach is won (never during one). They avoid light
  (`MonsterAI.AvoidArea`): they don't notice anyone standing in it and lose a hunt that leads into it. Every 8–16 s an
  idle prowler closes in, on the player in the dark or to the edge of the light nearest it. At dawn they walk off and
  are removed. Like every copy made while playing (not through `SaveableEntity.Spawn`), they are never saved.

## For designers: fog on a new map in a few minutes

**Default scene environment:** File › New Scene › **Safe Haven Scene** (the pinned template) makes a scene with a
camera and a sun, then adds the weather/day-night rig, terrain ground sampler and volumetric sun/moon support. Other
templates, and scenes made by code (tests, tools), are left as made; Safe Haven › Setup › World › Create Scene Template rebuilds it.
New terrains in scenes with weather and Fog Ground receive Terrain Mist automatically, including terrains added later.
The Weather component's **Weather Only Atmosphere** defaults on: mist and global fog follow the climate's random
weather, not a constant baseline or guaranteed golden-hour event. **Clear/Breezy** have Fog 0 and Mist 0;
**Mist** has Mist 1 and Fog 0; **Fog** has Fog 2.2 and Mist 0. Rain/storm can combine both. Transitions use the
existing weather blend. Shafts keep their independent density, lighting and shadows in all weathers.
New profiles carry fog strength 0.025 for foggy weather; Clear multiplies this to zero even with partial legacy
Weather Influence. Existing authored strengths and disabled mist components are preserved.

**Safe Haven > World Tools > Sky & Weather** provides:
- **Complete Scene Environment** for older scenes: the weather/day-night setup also supplies mist and shaft support.
  **Make Playable** likewise completes atmosphere support after copying the game's rig.
- **Set Up Fog**: optional continuous fog, independent of shafts. Does not add fog of war.
- **Set Up Light Shafts**: enable sun/moon scattering without adding continuous fog.
- **Add Mist to Selected Terrain**: manual repair, plus an expandable inline Inspector for terrain mist.
- A list of this scene's fog volume profiles, **Edit** for inline fog/shaft controls, **Profile** to select the asset,
  and **Save This Fog Profile** to persist that profile without saving the scene.
- Warnings for missing terrain, ground sampler, directional light or shadow support. Preview in **Game view**.

Unsaved scenes work immediately; their private atmosphere profile is stored beside the scene on first save.
Scene edits remain unsaved until you save them yourself. Additive/preview scenes are not automatically populated.
Shared volume profiles affect other scenes using those assets; the tool labels this explicitly. Existing day/night
and weather controls remain directly above Atmosphere and are not recreated by fog setup.

1. **Open the scene** and run **Safe Haven › World › Sky and Weather › Fog › Set Up Open Scene**. It adds what is missing
   and tells you what it did: the renderer feature (once for the project), an "Atmosphere" object with the
   Exploration Map (saved at home, fresh every raid: it decides by the scene's name, `Raid_…` = raid) and Fog Ground,
   a global Volume with a profile beside the scene if there is none, and Atmospheric Fog + Fog of War overrides on it
   (a raid gets the Misty Woods look, other scenes Morning Mist). Save the scene.
2. **Pick a look**: **… › Atmosphere › Apply Preset › …** on the selected Volume Profile (or else the scene's base
   volume): *Clear*, *Morning Mist* (thin, home), *Ground Blanket* (thick, low, follows the ground), *Misty Woods*,
   *Marsh* (dense, green, close clumps), *Night Mist* (for a night volume). Then fine-tune on the profile (below).
3. **Add pockets of fog**: **GameObject › Safe Haven › World › Fog Area** drops one at the Scene view's centre, on the ground
   (in a raid, under Map Content so it turns with the map). Move and size it; the gizmo shows its shape and soft edge.
   Good places: hollows, marshes, waterfalls, a cursed grove. Misty Woods has one, "Misty Hollow", as an example.
4. **Night**: add the sky rig (Safe Haven › World › Sky and Weather › Add Day, Night and Weather to Scene) and put a
   *Night Mist* override on its night volume: the veil, darker mist and stronger fire glow come with it.
5. **Check in Play mode** (the effect is drawn in the Game view only, so the Scene view stays clear for editing).

### Atmospheric Fog, field by field

| Field | Does | Try |
|---|---|---|
| Density | How thick the fog is at its base. 0 = no base fog (fog areas still show) | 0.01 thin, 0.03 misty, 0.06 dense |
| Base Height | Where it is thickest: a world height, or metres above the ground with Follow Terrain | 0–2 |
| Follow Terrain | 0: fog lies at a fixed height and pools in valleys. 1: a blanket over the ground, as deep on hills as in hollows, spilling down slopes | 1 at home, 0.6 in forests with valleys |
| Height Falloff | How quickly it thins upward. High = a thin layer on the ground | 0.2 tall, 0.6 low |
| Noise Size / Strength | Size of the drifting clumps, and how patchy they are | 10–20 m / 0.5–0.8 |
| Drift Speed / Wind | Fog is stationary at Drift Speed 0 (default). Opt into animated fog with a positive multiplier; Wind then sets direction and m/s | 0 / (0.6, 0.05, 0.3) |
| Bank Size / Strength / Speed | Large banks rolling over the land: size, how much they matter (0 = even fog), speed × the wind | 120 m / 0.5 / 0.5 |
| Weather Influence | Partial influence when Weather Only Atmosphere is off; otherwise weather fully controls global fog | 0.6 |
| Albedo, Ambient | Fog colour and the light it has everywhere | darker ambient at night |
| Main Light, Anisotropy | How strongly sun/moon lights it (through shadows: light shafts) and how much it glows toward the light | 1.2–2 / 0.5 |
| Local Lights | How strongly torches, campfires and lit beacons glow in it | 1.5–2.5 |
| Clearing | How much it thins around the player, torches and the ward | 0.4–0.6 |
| Max Distance, Steps | How far and how finely it is gathered (cost) | 90 m / 24–28 |

### Drifting morning mist on a terrain

Select a Terrain and run **Safe Haven > World > Sky and Weather > Fog > Add Drifting Mist to Selected Terrain**.
The **Terrain Mist** component is the independent cloud layer: it does not change the existing fog, fog of war,
weather or lighting. The menu ensures the renderer feature and ground-height sampler exist; save the scene.
Preview in **Game view**, not Scene view.

| Terrain Mist field | Purpose |
|---|---|
| Density | Thickness inside clouds; 0 disables this layer only |
| Tint / Sky Light | Independent cloud colour and soft fill; Sky Light helps read clouds under trees, lower it at night |
| Bottom / Thickness | Bottom offset and maximum vertical depth, metres; default 0.03 / 2. The core is dense near the ground and rapidly thins upward |
| Cloud Size / Coverage | Cloud width in metres / fraction covered; lower coverage leaves clear gaps |
| Erosion | Small billows break up cloud edges rather than making an even grey blanket |
| Flow Stretch | Elongates cloud pockets along the wind into flowing veils; default 3.5, 1 gives round pockets |
| Wind / Drift Speed | World X/Z direction and base speed, multiplied by Drift Speed (default 3.5) and Weather Wind Influence |
| Edge Fade | Soft perimeter on the terrain tile, in metres |
| Clumps | 1 (the default since 2026-11-22): a **blanket** on the ground, a thin veil swelling into soft billows; 0: the older drifting sheet; between, a blend |
| Clump Size / Clump Height | Metres across a billow (4.5) / how high the tallest rise (1.5 m: about waist high; the veil between lies over the ground plants) |
| Under Shade | How much darker a billow is at its foot than its top |
| Creep | How fast the billows creep, as a share of the drift (0.1: slowly along the ground, not sailing like clouds) |
| Billow Density | A billow's thickness, times Density (12: white and nearly opaque, where the sheet is a veil) |
| Veil | The thin veil between the billows that joins them over most of the ground, as a share of a billow's thickness (0.45; 0: billows with clear ground between) |

#### Billows that answer what moves through them (2026-11-22)

The user's reference was an Ocarina of Time style ground fog ("Stable Fluids + Stir"): puffy white billows on the ground
that part round a body, swirl behind it and fill back in. **MistWakes** (made by the first mist in Play) runs Stable Fluids
(Stam; keijiro/StableFluids as the guide) on a 48 m square that follows the player (**Resources/MistWakeSettings**):

- **Bodies**: the player, friends, creatures, residents, companions and horses part the mist and push it aside, harder
  the faster they go. The player (and a friend) leaves a wider, stronger wake than anyone else (*Player Radius*,
  *Player Strength* 2×; the user found it "way too subtle"). A felled tree sweeps it as it falls and blows it out where it lands.
- **Blows**: every melee blow (`AttackResolver.Execute`: creatures, companions, skills, the shoulder barge) and the
  player's swing throw a short gust the way they go across their arc (a spin throws it round); the player's blade also
  stirs it along its path (`WeaponTrail`). *Blows* in the settings.
- **What stands in its way**: the air creeps on at the nearest Terrain Mist's **Creep**, and trees, rocks, logs, walls
  and buildings in the square (colliders that don't move by themselves, plus the terrain's standing trees) are solid: the
  creep parts round them and leaves a gap in their lee that fills in. Looked over every 0.4 s or 3 m moved.
- The base fog is untouched: only Terrain Mist and Mist Volumes read the field.

Cost, measured in the Haven on the RTX 4090 (2026-11-22): the fluid step is 0.23 ms of CPU a frame; GPU load did not move
when it was switched on and off (192² texels, 26 small passes in one command buffer). The billows cost about 0.3 ms of
GPU over the sheet. FrameTimingManager's GPU time grows by ~3.5 ms with the fluid on, but that is idle time between the
step (in LateUpdate) and the frame's rendering, not work. Fewer **Pressure Steps** (20 by default) cost less still.

#### Existing weather and day/night integration

No separate weather or clock runs for mist. **WeatherSystem** publishes the smoothly blended **Wind**, **Fog** and
independent **Mist** from the existing WeatherDefinition assets. **DayNightCycle** publishes the existing profile's
golden-hour curve, reduced under clouds. These values reset to neutral when their driver is disabled.

On **Terrain Mist**, under **Weather and time of day**:
- **Base Amount** is the minimum amount at all times. **0** allows the clouds to disappear outside suitable conditions;
  **1** preserves the original always-on mist.
- **Weather Amount** scales the weather preset's **Mist**, independently of its **Fog** multiplier.
- **Golden Hour Amount** adds a dawn/dusk opportunity using the existing golden-hour curve, not fixed new clock times.
  **Weather Only Atmosphere** on Weather suppresses this and Base Amount, so even clear dawn/dusk can be mist-free.
  Turn that option off explicitly for a scene that should retain always-on or guaranteed golden-hour mist.
- The strongest of these amounts wins; multiplying it by **Density** gives the actual cloud density.
- **Weather Wind Influence** blends between authored drift speed (0) and the existing weather's Wind multiplier (1).
  Global fog stays stationary by default, including its banks; it only responds to its own
  **Weather Wind Influence** if **Drift Speed** is explicitly raised above 0.
  Storm's default Wind **2.8** makes terrain mist move 2.8 times its authored speed; Mist's **0.4** moves slowly.
  Drift is integrated, so a weather transition changes speed without teleporting the cloud pattern.
  Terrain Mist also multiplies its authored Wind by **Drift Speed**: the default (0.7, 0.25) and 3.5
  give about **1.04 m/s in Mist weather** and **7.28 m/s in Storm**. Flow Stretch makes long terrain-following
  veils; smaller wisps shear and billow within them rather than translating a frozen cloud pattern.

**Fog and Mist have different roles:** Fog is a dense, broad, stationary airborne veil (new-scene
authored density 0.025/m, height falloff 0.08/m, low noise). Mist has denser, separated flowing
cores close to the terrain, with rapidly fading tops. They can coexist without sharing motion.
Light shafts and torch clearing work with both.

### Placeable mist over water or selected areas

Drag **`Assets/_Project/Prefabs/Systems/Mist Volume.prefab`** into the scene, or use
**GameObject > Safe Haven > World > Mist Volume**. It uses the same billowing cloud shader as terrain mist,
but needs neither a Terrain nor a ground/water bake. Its local box follows the object's position, rotation and scale.
Selected gizmos show its bounds; **Size** controls width, height and depth.

- The pivot is the **bottom centre** of the box: place it on the ground or water surface and the mist rises **Size.y** above it.
- **Density** (default 0.22/m), **Coverage**, **Cloud Size**, **Erosion** and **Edge Fade** control thickness and shape.
- **Wind**, **Drift Speed**, **Flow Stretch** and the wave settings control flowing wisps and rolling crests.
  Drift Speed 0 freezes local mist. Tint and Sky Light control its scattering, not the scene's colour grade.
- **Follows Weather** defaults off: a placed lake/hollow cloud remains visible in Clear weather.
  Enable it to follow the current weather's independent Mist amount; Weather Wind Influence is separately adjustable.
- The nearest four local volumes are rendered, in addition to up to four terrain mist layers.
  Torches clear local clouds as well as terrain mist; fog of war still obscures unexplored ground.

Authored terrain mist in Safe Haven and Prologue Misty Woods is denser, deeper and more mobile, without changing
Clear weather's zero-mist rule. New terrain layers use density 0.2/m, coverage 0.78 and larger rolling crests.

The existing **Mist / Rain / Storm** assets use independent Mist amounts **1 / 0.25 / 0.4**. Clear and Breezy use 0.
Prologue's terrain is configured with Base Amount 0, Weather Amount 1, Golden Hour Amount 1.
To have **mist without global fog**, set Atmospheric Fog Density to 0 (and disable unwanted Fog Areas), or set a
weather's Fog to 0 with Atmospheric Fog's Weather Influence at 1. Terrain Mist still renders. For **fog without mist**,
use a weather with Mist 0 and set Base/Golden Hour Amount to 0. Both can also coexist.

Mist follows the baked **Fog Ground** height field over multiple tiles. Rebake Fog Ground after sculpting terrain
or moving tiles (the loading-screen setup does this automatically after rotating a raid map).
The nearest four mist tiles are rendered, selected by distance to their rectangles, not their origins.
Mist is visual only: it does not change monster sight, navigation or collision.

#### Rolling waves, hollows and water

Terrain Mist now has slow, broad crests rather than only translating cloud noise:
**Wave Amplitude** (default 0.8 m), **Wave Length** (12 m) and **Wave Speed** (0.9 m/s before
weather influence). Crests gently bend the ribbons sideways, thicken them and raise their tops;
they never lift the entire layer off the ground. Set amplitude to 0 to disable these waves.
Fronts use warped noise at different scales and directions, not evenly spaced sine waves.
Their shape evolves continuously rather than looping a fixed set of patches. Breezy and Storm
increase lateral shearing, internal billowing and edge breakup as well as drift/wave travel.
This follows the blended Weather Wind and Terrain Mist's Weather Wind Influence; Fog is unaffected.

**Lowland Boost** increases density in local depressions, measured against terrain 12 metres
around each sample. **Pooling Depth** sets the depression depth receiving the full boost.
This is visual pooling, not a fluid simulation or a global sea-level cutoff.
**Water Boost** adds density over enabled, ripple-taking **Water Surface** footprints (including
spline rivers), and anchors mist to the water surface instead of the submerged terrain.
Water hidden below dry land does not receive a boost. Fog and shaft heights still use actual terrain.

These habitat channels are baked into Fog Ground alongside terrain height, with no water searches
in the per-frame raymarch. Use **Rebake Mist Ground and Water Map** after editing terrain,
adding/moving water or changing river outlines. Scene startup and loading-screen setup also rebake.

### Torches push back physical fog

Point lights with **Atmosphere Light** now remove the participating medium around the flame, not just brighten it.
This applies to base fog, Fog Areas, Terrain Mist and shaft particles; it does not reveal unexplored terrain or
change the night veil. Existing torch/campfire/beacon Atmosphere Lights get the defaults automatically.
Handheld torch models retain (or receive) Atmosphere Light when equipped; expedition torches attach it at runtime.

- **Clearing Radius**: default **4 m**, capped by the Light's range. A soft 3D sphere follows a moving light.
- **Clearing Strength**: default **1**, fully clears the inner region; **0** restores glow-only behaviour.
- **Clearing Softness**: default **0.6**, smooth outer transition rather than a hard hole.
- Disabled, zero-intensity or black lights stop clearing. Intensity below 1 fades the effect.
  Fog Strength controls glow independently. Overlapping clearings use the strongest, not an additive sum.

The existing limit of eight nearest Atmosphere Lights applies. Point lights only: a spotlight does not incorrectly
clear a sphere outside its cone. This is immediate, artistic density displacement, not a fluid simulation or
shadow-tested propagation through walls. Sun/moon lights do not clear all the mist.

### Sun and moon shafts through branches

In the scene's **Atmospheric Fog** volume override, enable **Shaft Density** (Safe Haven day: **0.006**),
**Shaft Intensity** (**5**), **Shaft Height** (**18 m**), **Shaft Color** and **Shaft Glow**. Set these in the night
profile too if it overrides fog (night profiles use a cool moon tint and lower glow).
These particles gather only directional light, independently of base fog/ambient, and do not add extinction, so
they never dim or grey the scene. They are **light in the air only**: surfaces are never tinted or brightened by them.

- **Shaft Glow** (default 0.5, Safe Haven 0.35): brightness of the visible beam, a soft, mostly neutral screen blend
  (65 % luminance, 35 % **Shaft Color**). It fades out over bright surfaces, so it never clips or bleaches.
- **Shaft Color**: keep near white (Safe Haven day 1, 0.95, 0.86; night a pale moon blue). It is multiplied with the
  sun's colour; strong tints make the beams look like coloured shadows.

Only air **below foliage** forms beams: a sample contributes once its view ray has already passed through leaf shadow.
Air above the canopy and over open clearings stays clear, so shadows are never overlaid with a glow.
Shafts use a gentler phase than fog, so they stay readable from the downward-looking gameplay camera.
Actual weather fog and terrain mist retain their extinction and scattering. Zero Shaft Density restores
the original base fog; turning off Terrain Mist also removes the independent ground clouds.

The renderer samples the **directional shadow atlas at every air sample**, including when URP uses screen-space
shadows for surfaces. Branch/leaf materials must cast alpha-clipped shadows, the sun/moon must cast shadows,
and URP's shadow distance must cover the visible trees. The day/night rig uses the same directional light for
sun and moon, so shafts follow it automatically. Overcast skies and a dim moon naturally produce weaker shafts;
forward scattering is strongest looking toward the light. The extra shaft medium uses full geometric occlusion
instead of the artistic surface-shadow strength, and fades at the shadow-distance limit.

This is shadow-map single scattering, not offline multiple-scattering simulation. Shadow resolution, leaf geometry,
camera/light angle and sample spacing limit fine branch detail. Try **48–64 Steps** for shafts and shallow cloud
layers; this increases GPU cost over the original 28-step preset. Existing fog remains half-resolution. No beam
meshes or unoccluded light overlays are used.

### Fog Area, field by field

| Field | Does |
|---|---|
| Density | Extra fog at its heart, on top of the scene's fog |
| Radius / Height | Half its width / half its height (an upright ellipsoid: low and wide lies like a blanket) |
| Softness | Share of it over which it fades out at the edge |
| Follows Weather | Thickens with the weather's fog like the scene's fog |

### Distance haze in the action view (2026-11-29)

Over the shoulder (V) the land fades into the air with distance, as in Unreal's Exponential Height Fog or "aerial
perspective": clear around the player, then thicker with distance and in the low ground, never fully opaque, so far hills
stay pale shapes and the land's far edge runs into the sky. It takes the hour's and weather's fog colour, glows towards the
sun or moon, and softens far detail a little. It is laid over the opaque world and the sky before anything transparent is
drawn, so a torch flame or smoke near the player is never hazed like the hill behind it. The top-down view and cinematics
have none. Every scene gets the defaults; a raid can have its
own air with **Add Override › Safe Haven › Distance Haze** on its volume profile.

| Field | Does |
|---|---|
| Density | How thick the air is at the player's height (per metre) |
| Start Distance | Metres around the camera that stay clear |
| Height Falloff / Base Offset | How fast it thins above the player's feet (valleys hazier than peaks) |
| Max Opacity | The most it covers anything (0.82: far hills still show) |
| Tint | Over the hour's fog colour |
| Sun Glow / Sun Glow Exponent | The glow towards the sun or moon, and how tight it is |
| Sky Blend / Sky Distance | How much of the sky near the horizon it covers |
| Detail Softening | A slight blur of far detail, with the haze |
| Far Color / Far Color Blend | The hue the farthest air turns to (distance turns blue), at the hour's brightness |
| Weather Thickening / Weather Max Opacity | Fog, rain and storms thicken it and let it cover more (mist a little) |

Each map has its own (2026-11-29): the Haven lightest; Misty Woods thick and grey-green with the sun lost in it; Troll Valley
clear and blue, the longest view; Moss Marsh thick in the low ground and green; Guardian's Hollow cold and closed. Tune them on
the map's `*_Raid_Volume` profile (the Haven's on `SafeHaven_Volume`).

**Haze Landmark** (Add Component › Safe Haven › Environment › Haze Landmark): the haze thins over it within Radius, by
Clarity, so it is found from afar. The portal and every way out of a raid add one themselves; put one on a tall ruin or a
quest's place. The nearest 8 count.

Over the shoulder the game also draws simpler far models sooner (0.6 of the LOD bias, `GraphicsOptions.UseActionDetail`): the
haze hides them, and it saved about a tenth of the GPU's frame in the Haven.

The action view draws **no fog of war**: neither the night veil nor the cover over unexplored ground (the minimap keeps
its own). Back in top-down it returns. It fades with the camera (`AtmosphereFeature.ActionView`); while it fades, unexplored
ground is looked up where the eye meets the land, so the plane of the player's feet never shows as a band at eye height.

The terrain is in the camera depth texture since this change: its depth passes keep every patch (the hull-stage view cull had
dropped the whole terrain from the depth prepass, so SSAO, decals, the fog and the haze took the ground for sky).

### Fog changes gameplay

Monsters see less far in fog: at **Senses & Stealth › Fog › Dense Fog** density and above they keep **Sight In Dense
Fog** of their sight range (55%), linearly in between (Systems Editor › World › Senses & Stealth). The fog's density
comes from the scene's volume times the weather, so a misty raid is a sneakier raid.

## See-through occluders (Gord)

Trees, roofs and rocks between the camera and the player dissolve in a dithered circle around the player; the rest of
the object and its shadow stay, and nothing behind the player is touched.

- `SeeThrough` on the PlayerArmature sets where (radius 3.5 m at the player, 1.2 m at the camera, soft edge, a 1.6 m
  margin so the player's own body stays). Turn it off for a moment with `SeeThrough.Active` (it fades).
- The cut is in the shaders (`Shaders/SeeThrough/SeeThrough.hlsl`): Tree Wind and Layered Lit have it, and URP Lit and
  Unlit materials use the project's copies **Safe Haven/Lit (See-Through)** and **Safe Haven/Unlit (See-Through)**,
  which keep every property and keyword (so a material looks the same). Shadow casters never cut.
- **Safe Haven › Setup › Rendering › Make Materials See-Through › Environment** converts every URP Lit/Unlit material in the
  environment folders (forest kit, resource nodes, stations, Haven props, structures); **› Selected** converts the
  selected materials or prefabs (a new tree, a new building); **› Revert Selected** goes back. Characters, creatures,
  effects and UI are left alone.
- The two copies come from URP 17.6's own shaders: when URP is upgraded, regenerate them (the header in each says how).
- Amplify shaders (Forest Ground, Mossy Stone) don't cut yet; boulders rarely hide the player.

## Raids at day, dusk or night

A raid's **Time of Day** list (Content Editor › Raids › Rules) holds the hours it can take place at, each with a chance,
a loot multiplier and a briefing line. The hour is rolled from the run's seed when the portal's briefing opens, shown
there ("Time of day: Night (23:30) +40% cache loot"), and kept for the raid (`RaidTimeOfDay`, `RaidSession.TimeOfDay`).
The raid scene's sky rig has a `RaidSky` that sets that hour and stops the clock. At night the veil and the darker
night volume (`MistyWoods_Night`) come with the day/night cycle, and monsters see less far (**Sight At Night**, 75%,
on top of fog); they hear as well as ever. Misty Woods and Troll Valley: Day 55%, Dusk 25% (+15% loot), Night 20%
(+40% loot). A new raid scene gets the rig with Safe Haven › World › Sky and Weather › Add Day, Night and Weather to
Scene, then a `RaidSky` on it.

## Tuning

| To change | Edit |
|---|---|
| How thick, how high, how patchy the mist is, how it drifts | **Atmospheric Fog** on the scene's volume (and the night volume) |
| How bright fire looks in the fog | **Local Lights** on Atmospheric Fog; a light's own **Fog Strength** on `AtmosphereLight` |
| How dark unexplored ground is | **Fog of War › Unexplored** and its colour |
| The night veil | **Fog of War › Night Veil**, desaturation, darkening and **Veil Haze** (the grey shimmer) |
| How far the player sees at night / reveals | `VisibilitySource` on the PlayerArmature prefab |
| A torch's reach | The Torch prefab's `Light` (range) and `VisibilitySource` |
| Night creatures: what, how many, how often, how far | `NightProwlers` in SafeHaven |
| Cost / quality | **Steps** and **Max Distance** on Atmospheric Fog, **Fog Resolution** on the renderer feature |

## Not yet

- A hand-held torch for the player, and night spawns in raids.
- Some resource-node props (Elderwood) use an unlit material, so they stay dark at night; a lit material would let
  moonlight and torches reach them.
