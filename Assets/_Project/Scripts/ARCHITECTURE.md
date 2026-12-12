# Safe Haven – Code Architecture

A map of the scripts in `Assets/_Project/Scripts`: what lives where, how systems talk to each other,
and where to make common changes. Each script's own summary comment explains its details.

The *what and why* of the game lives in the design document,
[Docs/GameDesignDocument.md](../../../Docs/GameDesignDocument.md) (GDD). This file is the *how*.

Scene environment defaults: new scenes come from the **Safe Haven Scene** template (`Scenes/Templates`, pinned in
File › New Scene); its `SafeHavenScenePipeline` calls `SceneEnvironmentDefaults.AddTo`, which wires the scene through
`WeatherSetup` and `AtmosphereSetup` to the weather/day-night systems, shaft rendering and ground sampler. Scenes made by
code (tests, tools) are left as made; Edit Mode tests that need a scene use `TestScenes.StartClean`.
`TerrainMist` has calm rolling wave crests and stronger density in hollows and over `WaterSurface` footprints.
`MistVolume` and the **Mist Volume** prefab provide movable, rotatable local clouds without terrain or a ground bake;
the nearest four share the terrain cloud kernel, with independent density, bounds, flow and optional weather control.
Shaft lighting has a separate half-resolution target and bounded chromatic composition; only actual fog/mist
adds extinction. This preserves saturated surfaces and darks under golden sunlight or cool moonlight.
`FogGround` bakes RGBA terrain height, mist-support height, water mask and local depression depth (once in play, at Start: the ground once per cell, still water only over its bounds, rivers stamped by centreline segment via `WaterSurface.WorldCentreline`; testing every water at every cell of the 1 km Haven took 70-150 s on entering play, now under a second);
water searches happen at bake time, not per raymarch sample. Global fog stays stationary and uses terrain height only.
Terrains added to weather scenes with a ground sampler receive weather/golden-hour-driven `TerrainMist`; existing
authored components are preserved. Private transient volume profiles are persisted beside the scene on first save.
`WeatherSystem.Weather Only Atmosphere` gates fog fully by weather and suppresses baseline/golden-hour terrain mist,
allowing random Mist/Fog weather with fully clear periods while shaft parameters remain independent.
`WorldToolsWindow` separates continuous fog setup from light-shaft setup; `ScenePlayability` completes atmosphere
after copying game rigs. See [Atmosphere](../../../Docs/Atmosphere.md).

Terrain geometry detail: `Editor/Environment/TerrainDisplacementEditor` configures per-terrain persistent height arrays,
layer UV/remap data and a dedicated world material. `TerrainSurfaceProfile` owns authored height sources and shape
settings; `TerrainSurface` owns per-terrain runtime quality overrides through MaterialPropertyBlock (future graphics
options hook). `Editor/Environment/TerrainSurfaceWindow` is the unified setup/tuning UI. The generated
`Shaders/Terrain/WorldTerrain*` passes share distance-adaptive tessellation/displacement and height-derived lighting
normals across all painted layers; colliders and NavMesh are unchanged.
The Haven's terrain is the standard for footprints and ground shape: a new `TerrainSurfaceProfile` starts from its values and `TerrainDisplacementEditor.UseStandardFootprints` brings an existing terrain in line.
A layer added to a terrain takes its height settings from any profile where it is already tuned (the Haven's first), and `TerrainLayerWatcher` rebuilds a tessellated terrain's displacement when its layer list changes in the Editor (`Editor/Level/Tools/GroundLayerPainter`). The generated shader's steep-ground rock is displaced too (`WorldCliffOffset` in the hand-written `WorldTerrainDisplacement.hlsl`): along the normal, by the rock mask's blue height, triplanar, around `_CliffHeightMidpoint` measured at setup. Rock comes in two kinds (rocky ground, `_Cliff*`; Cliff Rock on the steepest, `_Steep*`), placed by `WorldRock`: by slope, or with `_RockFromLayers` by the painted weight of layers whose profile entry is marked Rocky/Cliff (`TerrainSurfaceProfile.RockKind`, layer data row 2 green), so painting replaces it; `Editor/Environment/TerrainRock` paints them by slope; faces past `_RockAlwaysFrom` (50°) are rock regardless (paint from above stretches there). Ground relief is calibrated in metres by `Editor/Environment/GroundRelief` (midpoint = height map mean, amplitude from its 1st-99th percentile spread); `VegetationPackConverter` reads pack height maps raw (not through their sRGB import) and never through the HDRP mask height remap, which is blend amplitude/base, not a 0-1 range. Layer albedo with Large Colour Variation is clamped to white: above it the lighting produced values bloom and motion blur spread into flashing black and white blocks.
Mined nodes crack apart: a `GatheringNodeDefinition` with Break Apart pieces has its models cut ahead of time by `Editor/Content/MeshCracker` (`NodeFractureBuilder`, Safe Haven › Setup › Resources › Crack Mined Nodes; run it after changing its models or pieces) into a `NodeFracture`: solid pieces in the model's own space with rough broken faces in a second submesh. When gathered, `RockChunk`s take the model's place exactly and fly apart, and its Burst Yields are granted on top of the yield, with no second experience. How they fly and the inside's material are on the family's `HarvestFeedbackProfile`; sounds come from `Tools/Audio/mining.py`.
`TerrainFootprints` owns a bounded, rolling RFloat GPU impression field per terrain; its stamp shader draws recovering
boot tread without changing source assets; a stamp can carry its own `FootprintShape` (a shod hoof of a given size, `HoofPrints`) instead of the profile's boot. `PlayerAudio.FootPlanted` shares animation/bone-based contacts with
`PlayerTerrainFootprints`, which raycasts the actual surface before stamping (not through bridges or water).
`PlayerAudio` ensures that contact routing exists on every runtime player, including players in other scenes.
Terrain displacement setup disables instanced terrain patches, which the current domain passes do not support.
**Terrains of one world share their height maps** (2026-12-12): `TerrainSurface` › Relief names a `TerrainReliefSet` (one half-float array,
a slice per ground), filled by `TerrainReliefBaker.SlicesOf` as `TerrainDisplacementEditor.Apply` runs on each terrain. The baked layer
settings' row 2, blue, holds the slice + 1 (0: the layer's own number, a terrain with its own array); `DisplacementSlice` in
`WorldTerrainDisplacement.hlsl` reads it. Slices are only added, never moved. No set: the terrain bakes its own array beside its data.
**A world of several terrains, each with its own** (2026-12-12, map plan step 3.5): `GrassTerrainColour` lays the maps of terrains that
touch (1 m or less apart) into one texture for the grass; `TerrainTreeMemory.Keeps` gives a placed node to the land it stands on (on none:
the first land by x, then z); `PlantedTrees.At/CanPlantAt/TryPlantAt` find the land under a spot; `Atmosphere.shader` reads a region map
for each of its four terrain mists and doesn't fade a side where another mist joins (`TerrainMist.Joins`); `HavenLand.Inland` eases the
Haven's look out toward such a side. `HavenLandTile.Remember` gives a made tile its memory and a lasting save id.
Profile controls own lifetime, sole shape, depth and flattening; baked per-layer response excludes hard surfaces.
All terrain geometry passes and height-derived normals sample the same footprint field.
The four nearest active footprint fields also feed `Safe Haven/Grass`, so trampled plants recover with the ground
instead of hiding it immediately after the player passes. Globals are cleared on scene teardown/subsystem reset.
See [terrain displacement](../../../Docs/LevelDesign.md#true-terrain-displacement).

Mesh geometry detail: `Shaders/MeshSurface.shader` is an opt-in URP Lit surface with adaptive hardware
tessellation and world-metre height displacement. Forward-only lighting (also in Deferred), shadows, depth and
depth normals share `MeshSurfaceTessellation.hlsl`; the Meta pass exports the undisplaced surface for baking.
`Environment/MeshSurface` expands renderer-local culling bounds without modifying shared meshes or colliders.
`Editor/Environment/MeshSurfaceWindow` creates dedicated material copies and exposes all material controls.
Existing terrain and mesh materials are never globally replaced.

**UI kit (Hearthline 3, 2026-11-13)**: `Scripts/UI/Kit`: `HearthKit` (gilded window: panel, gold rim, scroll corners, round close, fit to screen; rounded cards and rims, section headings with an icon, rules, icons tinted by meaning, the display-face name) and `KitParts` (`KitStatRow`, `KitBar`, `KitTabs`, `KitChips`, `KitButton` for a `MenuAction` with its `Icon`, `KitActionList`, `KitSlotGrid`, `KitFactRow`, `KitSlotCard`, `KitProgressRow`), after the user's reference picture; first used by `HorsePanelWindow`. Art: `Tools/UI/hearthline_kit_art.py` into `Art/UI/Kit`, put on the UI Style by Safe Haven › Setup › UI › Install Hearthline Kit Art (`UIStyle.ScrollCorner/Card/CardRim/Icon(name)`). Every `UIRole` takes it up at runtime: windows get scroll corners sized to them (over the edge), insets, slots and buttons the rounded card, buttons a faint gold edge. Later the same day: warm-brown palette (UIStyle panel #211810, inset #302317, control #403020, controlLit #59432B; `Disabled`/`Inactive` grey only for what can't be used, `HearthKit.GreyTint`); a rugged leather ground (`HearthKit.Ground`, Hearthline Leather) under a vignette; animated bars (`Safe Haven/UI Kit Bar` shader, `KitBarFill`); hover sheen and lift (`UIHighlight`); lone numbers gold (`HearthKit.ToneNumbers`); kit icons inside text (`Resources/Kit Icons`, `HearthKit.InlineIcon`); window paintings from LocalSpawn (`Tools/LocalSpawn/window_art.json` → `Resources/WindowArt`, `KitBanner` on station windows and the skills window); `PortalWindow` (the Haven portal's own window: painting, `MenuPage.Story`, `MenuAction.Status`/`Group`); the bag's compact grid and Sort, recipe search, favourites and amount (`ItemInventoryWindow.Kit`, `RecipeBrowser.Kit`); the skills window's Overview tab (`SkillsWindow.Overview`); `HudGivesWay` (the HUD fades while a window is open); `QuestToast` and the restyled `CraftFeedback`; windows settle in as they open (`UIWindow`); live portraits before a painting (`KitPortrait`, a camera of its own through `PortraitStage`, in the horse and horse-name windows); the item tooltip's framed icon, kind line and hints foot (`ItemTooltipView`); a raid's haul as picture cards (`KitHaul` through `RaidReportCards`, on the results screen and the Haven's summary, with `RaidReportText.Describe(report, true)` leaving those lists out of the words); the results paintings move with their place's sound (`RaidDefinition.ResultMotion`/`ResultSound`, played by `RaidResultsScreen.Scene` over a see-through panel; loops made by `Tools/LocalSpawn/result_motion.py` with MiniMax H3, prototype only, and `Tools/Audio/result_ambience.py`); window paintings also on the altar, the cargo window (`ICargoHold.CargoArt`: `TransportDefinition.WindowArt`, `HorseSettings` saddle bags and trough) and the Haven's raid summary (`KitBanner.Show` with a sprite). Check overlaps after UI changes with `AgentScripts/UIOverlapAudit.cs` in Play.

**Hover tips (2026-12-02, the user: "We got icons, but that's not enough")**: `HoverTips` is one tooltip for the whole screen on its own overlay canvas (sorting 30000, no raycaster), the game's own `ItemTooltipView`. `HoverTips.Add(part, describe)` puts a `HoverTip` on any UI part (adds an invisible raycast target if needed); `HoverTips.Describe(thing)` says an item, resource, skill or building as the bag, skill window and build menu do. Used by every `KitHaul` card (costs and hauls everywhere, the last card naming the rest), the Upgrade tab's cost chips and its Makes/Opens pictures, the altar's rows (`AltarSubject.Thing`; offers show `AltarWork.RankNumbers`: each number of the skill with an arrow to the rank's), the horse's treats and the skill bar. The skill bar takes the pointer while seen: a faint gold ring on hover, and `SkillBarPress` makes a left press/release the slot's key down/up (not while the bag or skill book arranges it). `BuildingToughness` words a wall's or gate's health, armour and fire resistance (Keeper card, the wall's page).

**No walls of text (the user, 2026-11-21: "UI windows should normally not have a wall of text, unless it makes logical sense")**: lists of things are pictures with names and their words on hover. `KitPictureCard` (a painting cropped to fill, or a picture or kit icon laid whole; name under it, a count badge sized to its words, a tinted rim, dimmed when not yet known; the window's tooltip on hover; `KitPictureCard.Lay` rows them) and `KitCardRow` (a heading over a row of them). The portal's briefing (`RaidPreparationWindow.Briefing`): chips with signs for the hour, map and sky; a card for each Lost One walking the run (`LostOneSettings.BriefingArt`), rumour (its site's painting and name), Watch Post sighting, Haven ask and thing wanted at home; the known dangers as portraits (grey with a ? until met; the journal's knowledge on hover) and a card per harm. The raid report's lessons are a card a skill (`RaidReportCards` with a `KitCardRow`; `RaidReportText.LessonsHeading`). `PortalBriefingArtTests` keeps every rumour, known danger and the Lost in pictures. Reading text stays where reading is the point (dialogue, journal, tutorials, story), and no label ends in "…" (`KitStatRow` values take the room their name leaves).

## Design reference: GDD sections and the systems that implement them

Status: **Done** = playable as designed, **Partial** = a working base that differs from or covers only part
of the GDD, **Not started** = design only. Update this table when a system is added or the GDD changes.

| GDD section | Status | Implemented by | Differences / missing |
|---|---|---|---|
| §5 Gameplay loops | Partial | `RaidPortal` → `RaidLauncher` → `RaidDirector` → `RaidReport`; `SettlementSystem`, `PurificationAltar`, `HomePortal` | The first-90-minutes loop works: home → raid → home, purification and the first ward upgrade. Later loops (seasons, endgame) not built |
| §6 Safe Haven, ward breaches | Partial | `WardBreachDirector`, `WardBreachDefinition`, `WardBreachSettings`, `BreachLanes`, `BuildingRepairs`, `WallMending` (walls mended at dawn), `BreachHud`: warning, preparation, defense, recovery, see "Ward breaches". Missing from the design: runic ward totems, resident guards, watch post arrows. After the first is won, weak wolves prowl outside the light at night (§6.3, see [atmosphere](../../../Docs/Atmosphere.md)). Since 2026-11-14 (GDD v0.5): the portal's tier is the spine (`PortalTiers`: Dormant to Reclaimed from the repair and the ward level; each `SettlementSettings.WardLevel` also asks for buildings, residents and bosses beaten); `CorruptionNights` are foretold after an extraction and come at the next nightfall, by portal tier and blight only (`CorruptionSettings.ChanceAt/CountAt`); a won breach opens the upgrades that wait for it (`BuildingLevel.breachesWon`, `BuildingUnlocks.OpenedByBreaches`); lanes start beyond the outermost building (`WardBreachDirector`) |, `Territory/*` (regions claimed at boundary stones and held against the forest's pushes: Docs/Territory.md)
| §7 Raids, timer, planning | Partial | `RaidDefinition`, `RaidSession`, `RaidParameters`, `RaidLauncher` (Portal Sparks), `RaidPreparationWindow` (built in code: destination tabs, tier picker, Spark stepper, modifiers; the briefing at a glance with its details on hover) | 12 min timer and Portal Sparks (+3 min, max 2, paid once) as designed, and `MistyWoods.asset` and `TrollValley.asset` run the designed 720 s since 2026-11-14 (to be measured in play); raid modifiers are crafted runes. Danger stages escalate the raid (`RaidStage`, see "Raid tension"). Each run's reason is a rumour (`RaidRumourDefinition`, see "What only raids give"); no other objectives. In the Haven World prototype, Traces from the lands open a raid's tier and pick its tale (see "Traces") |
| §8 Extraction, loss | Partial | `ExtractionPoint` (lit once, then held: `ExtractionHold`, `ExtractionZoneView`; windows, availability, cost, alarm), `RaidRisk`, `PlayerSnapshot.AfterFailedRaid`, `DurabilitySettings`, safe pocket in `ItemInventory`, `RaidSummaryWindow`, `PlayerArrivalPoint` | Death/time-out rules as designed (deployed gear kept at −25% durability). No companions in raids. Carts come through the portal and home again: see "Transport" |
| §9 Raid world, events | Partial | `LootCache`, `ItemDropTable`, `GameEventTrigger`, `RescuableTraveler` | Misty Woods is generated anew each run from rules (`RaidLayoutRules`, see "Generated raid maps"), not from modules; a raid without rules plays the painted map. Random events: `Raids/Events/*` (ten for Misty Woods, see "Raid events") |
| §10 Movement, combat, enemies | Partial | `Player*`, `PlayerEquipment`, `PlayerDodge`, `PlayerGuard`, `Combat/*` (`ComboRules`, `GuardRules`, `PoiseMeter`, `CombatTechniqueSettings`), `MonsterAI`, `MonsterAttack`, `MonsterProjectile`, `MonsterPack`, `MonsterHowlBuff`, `AttackTelegraph` | Slow, deliberate melee: timed combo chains with finishers, heavy attack, guard and parry, flinch, monster poise and stagger, perfect dodge and counters (see "Combat technique"). Composable enemy tactics/temperaments and multiple attacks; small ranged troll, low-hover charging Mistwing, wolf packs/howl. Monsters notice through senses: a sight cone blocked by cover, a close sense, hearing; the player can sneak (see "Senses and stealth"). Apex: the Old Moss Troll walks a round (`MonsterPatrol`) and is heard coming (`CreatureFootfalls`). More creatures, built by `AgentScripts/BuildCreatures.cs`: Marsh Light, Draug, Bog Spitter, Blight Boar, Rootling swarms and the Moss Shaman (a `MonsterAttackKind.Summon` action). Status effects: `StatusEffectDefinition` + `StatusEffects` (Poison, Chill, Roots; `AttackDefinition` › Applies Status, cured by `ItemDefinition` › Cures). Shields: `WeaponKind.Shield` in the off hand. Player weapons: melee and a bow (`PlayerArchery`, see "Combat technique" › Bow). Wading and swimming in ponds and rivers (`PlayerSwimming`: swimming forward costs stamina, empty stamina swims slower, never drowns; held items are put away; no diving or swimming clips yet). Since 2026-11-15 every melee family has its own chain, context attacks, signature and moving art, there are art runes and a runic staff, and parrying, interrupts and Regain were rebalanced (see "Combat rework (2026-11-15)"). Dodge is **0.18 s / 2 s cooldown** (GDD: ~0.35 s / 2–3 s). Running on foot since 2026-12-08 (`PlayerRunning`, see "Running"). No boss |
| §11 Survival, farming | Partial | `Survival/*` (`PlayerNeeds`, `NeedMeter`, `SurvivalSettings`, `WaterSource`), campfire recipes | Hunger and thirst as decided (never lethal). Meals with timed bonuses and tonics: `PlayerBoons`, `ItemDefinition` › Boon Bonuses (two meal slots, `SurvivalSettings` › Meal Slots; carried through the portal; since 2026-12-10 meals are written to the save with their time left, `PlayerSaveData.meals` via `SaveMapper`, while tonics, the sauna and Well Rested stay session-only; a co-op visit's reload carries those in memory, `SaveGameService.ForPlay`). Farming: a Farm Plot is a station whose recipes are crops, so they grow during raids |
| §12 Resources, inventory | Done | Materials are items (`Data/Items/Materials`, each with a weight, bag capped at 150 by `ItemContainer`'s weight budget). Essences only in `ResourceInventory/*` (weightless bars). `GatheringNodeDefinition` + `ResourceSource`/`ResourceNode`, `MaterialPool`, `ItemInventory`, `BackpackCapacity` (slots + carry bonus), `Gathering/*` (axe/pickaxe/sickle timing minigame, raid noise, Forest Annoyance, raid summary stats). Every tree can be felled with an axe: tree prefabs carry the shared Tree node and `ChoppableTree` (logs by axe tier and tree size, a chance of Hardwood/Elderwood: `TreeChoppingSettings`, Systems Editor › Tree Chopping); painted terrain trees get invisible stand-ins near the player and shrink away when felled (`TerrainTreeFelling`, added to terrains by itself, on a runtime copy of the terrain data). Oak Wood is shown as Wood | |
| §13 Crafting, refining | Partial | `RecipeDefinition`, `RecipeBook`, `PlayerCrafting` (hand recipes only), `CraftingStation` + `StationQueue`/`WorkshopState`/`StationCrafting`/`StationWindow` (timed station queues; `StationMenu` is the text fallback), `Durability/*` (repairs), `PurificationAltar` | Stone → Copper → Iron ladder, station queues (pay on queue, keep working during raids, resources to storage first, output slot), repairs and purification work. Gear runs Stone → Copper → Iron → Moonsilver, with jewellery, shields and meals (`AgentScripts/BuildGear.cs`, `BuildFood.cs`). New stations: Kitchen, Tanning Rack, Farm Plot and Beehive; a crop is a recipe with long Craft Seconds. Essence uses: see "Essence" |
| §14 Base building | Partial | Progression: [base progression](../../../Docs/BaseProgression.md): the Workshop, Woodcutter's Lodge and Smithy (assets ConstructionTable, Sawbench, Forge; ids kept for saves) have tiers I to V; `BuildingUnlocks` reads `BuildingDefinition.Requires`, `RecipeDefinition.RequiredStationTier` and `StationQueue.Tier` gate recipes, `Construction` switches on a model's `Tier N` parts, `HavenReadiness` adds up what the base gives raids. `WorkerProduction` runs residents' `JobDefinition` work orders from the stash, `HomeHunting` keeps game outside the light by day, and `SettlementState.NoteBuildings` remembers what stands for raids, which can't see it. Content: `AgentScripts/BuildBaseTiers.cs` then `BuildFoundation.cs`, which run after `BuildHaven`/`BuildFood` and override their numbers. Torch (light against the night: `VisibilitySource`, `AtmosphereLight`), `BuildPlacer` (G: preview anywhere in Haven Meadows, the region the portal stands in on the map (`HomePortal.InBuildLand`), on the terrain as it lies, out of the water and level enough for the footprint (`HomePortal` › Build Unevenness, 0.5 m); buildings with Build Work become a `Construction` scaffold the player hammers up (E), the rest stand at once; "Upgrade or repair a building"; move for free; wheel/Shift+wheel rotate, grid + flush-beside-neighbour snapping, Alt = free; entrance yards kept clear; walls dragged in lines), `BuildPlacement` (footprint geometry), `BuildingDefinition` (Build Work, Renown, Upgrades: `BuildingLevel` cost/work/craft speed/queue/output/storage/renown), `BuildingObject`, `Construction` (level, scaffold, rising model, generated level dressing, saved), `SaveableEntity`; Safe Haven starts overgrown (`Overgrowth` on never-regrowing gathering nodes) with a ruined shed; `HavenRenown`/`HavenSettings`/`HavenProgress` (renown, ranks that widen the ward), `HavenHud`, the Haven window (`HavenWindow`; H, or ask the portal), where the base is run from: the Overview tab draws a `HavenOverview`, and Stores, Buildings and People are `HavenListPage`s drawing `HavenEntry` lists read by `HavenStores`, `HavenBuildings` and `HavenPeople`, with buttons to build, order an upgrade, give a job (`ResidentNpc.GiveJob`) and go straight to a building or person (`HavenTravel`); a Readiness tab shows `HavenReadiness` (its id `Tab.Raids`; "Raids" until 2026-12-10, when the journal's Raids tab of past raids kept the name); the Chronicle tab opens on Lately, the last few days of the home log (`HavenLog`: one list saved with the Haven, `SettlementState.HomeLog`, that the keeper's lines, `PeopleNews`, the homecoming card and `HavenMilestones` all write into, and the keeper's log (L) and the journal's Messages › At home read too); decorations under the build menu's Decorations tab (`BuildingDefinition.Decoration`, `BuildCategory.Decorations`): Lantern Post, Haven Banner, Herb Planter and ten kit-modelled pieces since 2026-11-14 (`Tools/Blender/haven_decor.py`, `BuildStructureModels.Decor`); the big buildings are shown at `BuildingDefinition.ModelScale` × `ModelHeight` (half across, 0.65 up; `AgentScripts/BuildBuildingScale.cs`), with wall torches lit at dusk (`NightFlame`, `AgentScripts/BuildWallTorches.cs`); since 2026-11-15 the Haven is a town: people live in the houses, yards, station extensions and paths (see "The Haven as a town") | Building damage; real art for level dressing. Twelve buildings are kit-built models (Workshop, both lodges, Smithy, Tailor's Shop, Trading Post, Cottage, Hut, Sauna, and since 2026-11-13 the Dock, the Stable with its skigard paddock (`BuildStructureModels.Fences`) and the Wainwright's Yard; `BuildStructureModels.DockStableYard` remakes only those three; raid event sites are kit-built too (`Tools/Blender/raid_sites.py`, `BuildStructureModels.RaidSites`) and every site and world prop has a `Mark` (`BuildStructureModels.Marks`: a glowing rune ring decal, motes and a soft light; gold for sites, out with the beacon via `RaidEventSite.mark`, blue for props; rings from `Tools/LocalSpawn/site_rings.py`); hay is the kit's own `Kit Hay`, made by `Tools/LocalSpawn/kit_textures.py`: a Blender script each on `Tools/Blender/building_kit.py`, after a concept image, put in by `AgentScripts/BuildStructureModels.cs` with grass grown on their sod roofs, `Grass.shader` `_BAKED_ROOTS`; since 2026-12-04 roofs read from the top-down camera: the roof grass has its own drier colour (`Art/Haven/Kit/Roof Grass.mat`, no longer a copy of the meadow's) and is lit as its slope (each roof-grass mesh carries the roof's normal in UV2), and the work buildings have the roof of their trade instead of sod (`building_kit.py` `slab_roof` Smithy, `shingle_roof` Workshop, `board_roof` Woodcutter's Lodge and Wainwright's Yard, `thatch_roof` Stable with `Kit Thatch`; `RoofReadabilityTests`); a building's front is +Z and a new piece starts turned to the camera); the stations and the rest are still primitives. Added by `AgentScripts/BuildFood.cs`: Kitchen, Tanning Rack, Farm Plot, Beehive (stations), Well (`WaterSource`), Sauna (`BoonSource`), Watch Post, Spike Trap (`SpikeTrap`), Cottage |
| §10.9 Horses | Partial | `Horses/*`: `HorseDefinition` (ranges, gaits, taming, home and hours, sounds, manes), `HorseStats` (rolled or bred per horse: sex, temperament, mane, growth), `HorseTemperament`, `HorseSettings` (kinds, temperaments, whistle, bond, breeding, swimming, the first horse), `HorseBondRules` + `HorseBreeding` (plain rules), `Horse` (state, bond, saddle bags as `ICargoHold`, barding, foal growth, stabling, menu, save), `HorseMotion` (wild, fleeing, coming to the whistle, stalled, ridden, swimming, striking; one clip at a time; hoofbeats; `Acted` for the rider), `HorseTaming` + `HorseTamingRules` (struggle with leaning, breaking ride with balance), `HorseStable` (stalls, healing, foals; its own menu), `HorseWhistle`, `PlayerHorsemanship` (the skill's stats and practice), `HorseLasso`, `PlayerRiding` (mounting, dismounting, ridden distance, fighting from the saddle via `PlayerStateMachine.CanFightAboard`), `PlayerRidingAnimation` (the Riding layer of PlayerAnimator), `HorseHitch` (an `IHauler` for `Haulable`), `HorseHerd` (spawns round the Haven and in the bog, the promised first horse), `HorseHud` (bars over the horse), `HorseNameWindow` (suspends gameplay keys while a name is typed), `HorsePanelWindow` (the tamed horse's window, opened with E in place of a menu: live portrait, stat rows with icons, tabs Overview/Care/Equipment/Skills/History whose buttons are `Horse.MenuFor`'s actions sorted by `MenuAction.Group`; the player is held still (`PlayerHold`) and the horse stands still (`HorseMotion.SetInspected`) until it is hurt; made of the UI kit), `HorseGround` (terrain layer, grade, surface; a ground marked Road makes a canter `HorseSettings.RoadCanter` quicker, kept under the slowest gallop), `HorseJobs` (work at stations; `CraftingStation.Speed` adds it), `HorseGlow`, `HairSway` (the pony's mane and tail swinging on top of the clips), riding keys: Shift taps a canter and holds a gallop (`Player/HorseGallop`), Space jumps on request only (`HorseMotion.RequestJump`: straight ahead, a clear arc, never snapped aside), rears, bucks and strikes root the horse (no gliding under an in-place clip) and a fidget gives way when it moves off, and a gallop leads the camera ahead (`PlayerCameraController.SetLead`); `HoofPrints` (each hoof presses a shod hoof's print into the terrain's footprint field where it lands; the horse the player rides carries the field along), `HorseTrader` (the Trading Post's menu), `HorseTravel` (through the portal, tied at it), `KnightSteed` (a monster's horse), `RiderIK`; deeper (2026-12-05, Docs/TamingResearch_2026-12-05.md): `HorseBand` (a wild herd round its lead stallion, `Horse.LeadTheBand`; spooked together from `HorseMotion` and the rope; spawned by `HorseHerd.SpawnBand`, a kind's `HerdSize`), `HorseReading` (an eye for a horse: watched for Read Seconds, `HorseHud` reads its nature, then stars by Horsemanship level), `HorseSentinel` (bond 60: unnoticing creatures near shown through `UI/MinimapSightings`, which since 2026-12-10 also keeps who was warned of: one warning per creature, whichever of the hound, a horse or the raven notices it first, `MinimapSightings.FirstToWarn`, Beast Settings › One Warning Per Creature), `Horse.IsFaithful` (bond 90: `HorseTravel.LeaveRaid` brings it home), `HorsePaddock` (a horse in a Paddock yard at the people's morning is `Tended`), `Horse.HoldOnRaid`/`RunOffWounded` (a floor of 1 on raids: beaten down it drops its load and runs, `HorseTravel.RanOff`), and `Beasts/FoundBeasts` + `LostBeast` (the Haven's ledger of lost animals on `SettlementState.LostBeasts`, saved; rumour `LostHorse` with `RaidRumourDefinition` › Seeks Lost Beast and `StandLostBeastOutcome`; brought to an exit it is Coming Home and `ArriveHome` sets it by the portal, keeping Found Bond); `IStatusImmunity` (StatusEffects asks it); built by `AgentScripts/BuildHorses.cs` (and the undead knights by `BuildUndeadKnights.cs`), the Horsemanship skill by `BuildProficiencies` | Tamed, ridden, saddled, hitched and saved, checked in Play; mounting, the rider's clips, the toxic horse and the HUD seen in Play, the rest tested in edit mode and unplayed by hand. In co-op through `CoopHorses` (see "Horses together"): checked in one Editor with a second NetworkManager, not yet between two machines. The skeleton, clips and tack are MalberS' Undead Horse & Knight (Asset Store). The wild horse (since 2026-11-13) is a pony generated in LocalSpawn, fitted and weighted to the pack's skeleton in Blender, its coat made neutral for the tints (`Tools/Horses/make_coats.py Pony`), with mane and tail hair cards and mane bones from `Tools/Blender/horse_hair.py` that `HairSway` swings (seen in Play: up to its 40° cap at a gallop, back to rest in 1.5 s); the pony wears its own saddle (a LocalSpawn western saddle fitted in Blender: scaled to the pack saddle's length, pushed out of the body with a smoothed push, skinned to Spine..Spine2 with the stirrups hanging rigid, under 1 cm into the body in any clip), the toxic (bog) horse keeps the pack's undead body, mane and tail with a coat baked in Blender; the pack's saddle shown when saddled, and five Horse AnimSet Pro gaits played one at a time at the speeds measured from their root motion. Only the files BuildHorses uses were taken from the pack (extracted from the .unitypackage, without its Packages/manifest.json) |
| §15 NPCs, companions | Partial | `RescuableTraveler` → `ResidentDefinition`, `JobDefinition`, `ResidentNpc`, `ResidentSpawner`; `Companions/*` (`Companion`, `CompanionDefinition`, `CompanionOrder`, `CompanionTactics`, `CompanionBarks`); `ResidentRoutine`, `ResidentLife` | One recruit (Ingrid) and one job (Alchemist). Companions fight beside the player with orders (follow, stay, defend, retreat, attack my target) given in conversation; the prologue expedition uses them. Knocked down, they get up after a while: no player revive, permanent death or raid deployment yet. Residents keep a daily routine and companions fight with some sense (see "The living world"). Since 2026-11-23 they are people: talents and passions, traits, spirits and inspired days, friends and rivals, marks and their own kit (see "People"). People are modular humans with emotes and talking gestures, and the player is made on a character creation screen (see "Characters") Since 2026-12-04 each person who goes along has a raid calling (style, knack, signature, picks, stand, creature lore): see "Going along" › Raid callings |
| §16 Skills, levels, bosses | Partial | `SkillDefinition`, `SkillSchool`, `SkillLoadout` (a slot holds a skill or a consumable: a skill key over a usable item in the bag puts it there, its key uses one, saved as `skillBarItems`; since 2026-11-27 slots 1-5 take a kind each, `[Art][Technique][Technique][Power][Power or Ultimate]`, and 6-9 only consumables: `SkillLoadout.Fits`, an older bar sorted by `SetAll`), `SkillKind` (Technique: no Focus, on its cooldown; Power: 1-2 circles; Ultimate: the full bar; Docs/SkillChoiceResearch_2026-11-27.md; `SkillPriceTests`; a technique for each kind of weapon (`SkillDefinition.Weapons`/`NeedsWeapon`, learned by wielding one of copper or better, `PlayerSkillSettings.WeaponTechniques`, named by `WeaponFamilies`), set-ups and payoffs built into skills (`SkillDefinition.Combos`, run by `PlayerSkills.AfterOptions` with the altar's options); the playtest log's `Loadout` row and `SkillDamage.<id>` combat rows, read per skill by the Playtest Runs window), `PlayerSkills`, `SkillWindow` (K; since 2026-11-27 a 1040-wide frame fitted to the screen, the book a scroll of sections by type or by element (`SkillGroups`, two tabs, the choice in PlayerPrefs), each skill a picture card with its name; `SkillAimTests.TheSkillBook_GroupsEverySkillOnce_ByTypeOrElement`); skills that level by doing in `Progression/*` (`ProficiencyDefinition` × 13: Woodcutting, Mining, Foraging, Fishing, Weaponcrafting, Armorcrafting, Cooking, Alchemy, Construction, Melee, Archery, Runecraft, Sneaking; `PerkDefinition` × 130 at their milestones; `CraftedWork` (goods, quality, condition); `CharacterProgress` in `GameSession.Progress`, `ExperienceTracker`, `PlayerTraining`, `PlayerProficiencies`, `LevelingSettings`, `ExperienceStone`), `SkillsWindow` (N), `ExperienceHud`, the Rune Book; see "Skills"; skill ranks bought with Purified Essence (see "Essence") | Bosses |
| §17 Quests, trade | Partial | `Quests/*`, `Events/*`, story graphs (`Story/*`: `StoryScript` in the scene with `[SerializeReference]` `StoryNode`s and links, edited in `Editor/Story/StoryGraphWindow` (GraphView); see [story graphs](../../../Docs/StoryGraphs.md)); chains "The First Days" and "The Lost Expedition" (why the haven is built: GDD §4.1; rebuilt by `AgentScripts/BuildHomeStory.cs`, then `BuildOpeningOrder.cs` for the order of the first days, moments under Home Moments in SafeHaven; who is rescued when and what each opens: [rescue order](../../../Docs/RescueOrder.md), `BuildRescueOrder.cs`); trade at the Trading Post: `Settlement/Trade/*` (see "Trade: traders, barter and standing") | Trade built 2026-11-28 (three traders, barter window, standing, haggling, asks), unplayed; Hidden Folk bargains with costs other than goods, a trader to see at the post, and a reactive world not built |
| §18 UI, accessibility | Partial | `UI/*` (TMP), `DialogueBox` (conversations at the bottom of the screen: live `DialoguePortrait` of the speaker, name, typed-out line, answers 1-4; QuestGiver, companions and story graphs talk through it), `ActionMenuWindow` (world menus), `UIStateManager`, `UITheme`, `TutorialWindow` + `TutorialNoticeHud` (see "Journal") | Options screen with key rebinding, UI and text size, reduced shake and flashes (see "Options"). Tutorials open the first time a mechanic is tried. Status icons beside the vitals (`PlayerConditionsView`: a tray of picture chips, debuffs first on red). Colour-independent signals and audio cues are still open |
| §19 Art, audio | Partial | `Audio/*` (a `SceneAudio` "Scene Music" component per scene), volumes `SafeHaven_Volume` / `MistyWoods_Volume`; environment in `Environment/*` (terrain moss, tree wind, `SurfaceLayerController` moss/rust on LocalSpawn models, grass and glowing plants, water and waterfalls, day/night and weather) | Dialogue is spoken: 412 lines in twelve generated voices (`VoiceBank`, see "Spoken dialogue"), unheard. Composed music (`Audio/Safe Haven - *.mp3`) set per scene and as game-wide defaults in `AudioSettings`; effects from a CC0 library (`Audio/SFX`, credits in `Audio/SFX/CREDITS.md`), most of it made for the game by `Tools/Audio` because the free packs' interface blips and cartoon impacts read as arcade: combat, footsteps by ground layer (`PlayerAudio`), quests, crafting, building, interface, rain, wind, thunder and stream loops (`WorldAudio`), gathering. Models are placeholders. Day/night and weather are visual only; the Haven's hour is saved (`DayNightCycle` is an `ISaveable` on a SaveableEntity, and time spent on a raid moves the clock on), the weather is not (§11 "weather influences plans" not built); the raid has the same sky rig and stops the clock at the rolled hour (`RaidSky`). Volumetric fog, fog of war (unexplored ground, the night veil) and fire in the fog: `Environment/Atmosphere`, see [atmosphere](../../../Docs/Atmosphere.md) |
| §20 Technical design | Done | Definitions vs runtime state vs `Save/*`, with any number of saved games (see "The save system in layers"); rules in settings assets (`GameSettings<T>`) | Raid crash recovery and seeds not built |
| §21 First 90 minutes | Done (prototype), prologue added | `Prologue_MistyWoods.unity`, `Prologue/*`, `SafeHaven.unity`, `Raid_MistyWoods.unity`; quest chains "Prologue - The Unquiet Forest", "The Hearth and the Door" (the story at home), "The Lost Expedition" (rescues), "The First Days" and "Hands at Home" (Haven quests); `Playtest/*` | Prologue uses a separate authored scene, not a raid. Three story escorts (Sigrid, Eirik, Runa) with camp topics; Bjarne, Tor, Liv and Ingrid are left out to be rescued later: Ingrid in the raid scene, the others through rumours (`Data/Raids/Rumours`). Weapon choice, cooking, troll ambush and the old troll are story graphs. Shelter and waystones are blockout art. |
| §23–24 MVP / milestones | M0–M3 (no boss-earned skill enhancement yet), plus M4's recruit with a job and M5's scripted ward breach | – | Next per GDD: M4 companions (down/revive); M5 boss, environmental event and polish |

## Folders

| Folder | What it holds |
|---|---|
| `Core` | Game-wide plumbing: `GameInput` (the game's input: the project-wide Input Actions asset `Input/InputSystem_Actions.inputactions`, maps Player, Camera, Build, System and UI, control schemes Keyboard&Mouse and Gamepad; every action named once here, bindings only in the asset; listeners subscribe in OnEnable and unsubscribe in OnDisable, and PlayerInputHandler turns the Player map off while paused. Active Input Handling is the Input System only. Tested on virtual devices in `InputActionsTests`), `InputDevices` (keyboard and mouse or a controller, and which kind: the last device that did something through an action; see "Controllers"), `ControllerGlyphs` (a pad's button as an inline TMP sprite or its printed name), `GameSession` (in-memory game state), `GameSystems` (starts persistent systems), `Options/*` (the player's settings, see "Options"), `SceneLoader` (scene changes; thin front for `SceneTransition`, the async loader with the loading screen and `ISceneSetup`), `GameStateManager` / `UIStateManager` (scene singletons), `GamePause` + `BackHandlers` (pause ownership, Escape routing), `GameMessages` (on-screen text), `GameSettings<T>` (rule assets loaded from `Resources`), `PlayerArrivalPoint` (where the player appears at home), `AmountText`, `Tiers` |
| `Events` | The game-event bus (`GameEvents`, `GameEvent`) and designer-facing pieces: `GameEventDefinition` (Quest Events), `GameEventTrigger` (zones/interactions raise events), `GameEventListener` (events trigger scene changes) |
| `Player` | The player: `Player` (the front door to the player's parts), movement, input, combat, `PlayerSwimming` (wading slows the player the deeper the water; from Swim Depth they float and swim, no fighting, dodging or interacting: `PlayerStateMachine.IsSwimming`; numbers in `PlayerMovementSettings` › Water) and `PlayerSwimAnimation` (procedural treading and breaststroke, no clips), `PlayerEquipment` (worn gear, weapon and tool belt; see "Equipment"), interaction, `PlayerPersistence` + `PlayerSnapshot` (carrying the player across scenes, and what a failed raid keeps) |
| `Combat` | Stats, damage, status effects (`StatusEffectDefinition`, `StatusEffects`: poison, chill, roots), `Damageable` (health, death, invulnerability, revive), attacks and hit detection, and combat feel: `CombatFeedback` (hit stop, shake), `HitReaction` (flash, punch, knockback), `CombatFeelSettings`. `Faction` (Player, Enemy, Neutral, Ally): the player and Ally (companions, travellers) are one side with no friendly fire (`FactionRelations.AreAllies`); Enemy AI hunts both (`WillAttack`). Whose hits land on whom is `AreAllies` for every path: blades, thrown weapons, arrows and staff bolts all strike Neutral game and props (a bow hunts deer) and fly past their own side. `DamageResult.Landed` is false for a hit that met nothing (dodged, dead, a friend's body in the host's game): pulls and a hammer's Crush need it. `Damageable.Finish(in DamageInfo)` ends a body with the real blow (a Draug's `RisesAgain`), and the blow's result then says Killed. Damage over time and hazards (statuses, burning, ground hazards, a gas flash) scale like blows with their source's Damage Bonus, taken as they begin (`DamageCalculator.BonusScale`: raid tier and stage, elite, boss phase, gear). Kills carry the fallen side (`GameEvent.KilledFaction`), so a quest's "kill 5 enemies" (`QuestObjective` › Faction, used when no monster is set) never counts the player or a companion falling |
| `Companions` | People who fight beside the player. `Companion` (on the NPC: carries out its order, walks, is knocked down and gets up, takes orders in conversation through `IConversationTopics`; its plain C# parts are `CompanionLeader` (whom it follows and what they last hit), `CompanionWeapon` (swings and arrows at the strike delay) and `CompanionBody` (Animator and the weapon in its hand)), `CompanionDefinition` (a kind of companion: attack or arrow, order ranges, the orders it takes and its answers; `Data/Companions`), `CompanionOrder` and `CompanionTactics` (plain C#, tested in `CompanionTests`: which enemy, where to stand, per order). Monsters go for a priority target first while they can reach it (`Combatant` › Priority Target, set on the player prefab; `TargetPriority`, `MonsterTargeting.CanReach`); a companion only when the player is out of reach. A definition also gives the weapon in their hand (`HeldItemView.CreateModel` at the definition's grip for their humanoid rig; a bow in the left hand), optional animations (Archer: `ArcherAnimations` override whose Attack is a bow draw) and the strike delay. Orders in conversation can be switched off per companion (the prologue expedition follows the story). Content: `AgentScripts/BuildCompanions.cs`. A new order = a `CompanionOrder` value at the end + its case in `CompanionTactics` + an answer line in the definitions |
| `AI` | `MonsterAI` (the state machine: idle, investigating, chasing, attacking, staggered, returning; leash and home) and its plain C# parts: `MonsterTargeting` (whom it may hunt, Player Only, avoided ground, reachability, a better target in sight), `MonsterMovement` (the NavMesh: walking, stopping, turning, charging), `MonsterAttacks` (carrying out a strike and its actions: projectiles, charges, howls, cooldowns) and `MonsterPose` (body language of wind-ups, staggers and hovering); its animation driver and `AttackTelegraph` (ground warning during a wind-up). `AI/Perception`: how monsters notice things (`MonsterSenses`, `Awareness`, `PerceptionRules`, `WorldNoise`, `AwarenessIndicator`, `PerceptionSettings`; see "Senses and stealth"). `MonsterPatrol` (walks a route of waypoints through `MonsterAI.Roam`, keeps its monster awake), `CreatureFootfalls` (step sounds and camera shake of heavy creatures), `MonsterIdleLife` and `MonsterIdleDriver` (plain C#: wander, graze, sleep; see "The living world"), `MonsterPositioning` (plain C#: flanking, finding a line for a shot, a target's speed), `MonsterPack` (a group that can break and run). What needs the state machine is in partial files of `MonsterAI`: `.Investigation`, `.Backstabs`, `.Gizmos`, `.Tells` (what it shows of itself in a fight: reeling, waiting its turn, its opening, drawing, wavering, what its foe is doing; with `ReelingTell`, plain C#) |
| `Camera` | `PlayerCameraController` (top-down and over-the-shoulder action style on one Cinemachine camera, framing per game state), `CameraPreferences`/`CameraStyleRules` (which style applies), `CameraPointer` (mouse vs screen-centre aiming) and `CameraShake` (Cinemachine extension) |
| `Items`, `ResourceInventory`, `Crafting`, `Content` | Data definitions (ScriptableObjects) and their runtime containers. `Crafting/MaterialPool` is the one place costs are paid from |
| `Survival` | Meals, tonics and other timed bonuses: `PlayerBoons` (two meal slots), `BoonSource` (the Sauna: its Warmed Through is on its clock at home and lasts the raid it sets out with until that raid ends, as Well Rested does: `RaidLauncher` → `PlayerBoons.SetOut`, `RaidDirector.Finish` → `PlayerBoons.EndUntilRaidEnds`, a turn-back or a failed launch → `PlayerBoons.CallOffRaid` gives the clock back; `BoonSource.Lasting` Seconds is the old timer, Until Raid Ends drops the home clock), `PlayerEating`. Hunger and thirst: `PlayerNeeds` (on the player), `NeedMeter` (one meter's rules), `SurvivalSettings`, `WaterSource` (drink and fill waterskins) |
| `Durability` | Wear on deployed equipment: `DurabilitySettings` (loss per failed raid, repair cost share), `Repairs` (cost and repair), `RepairBench` |
| `Building` | `BuildPlacer`: placing, moving buildings, snapping, yards and line drawing; G toggles `UI/BuildMenuWindow` (code-built picture-card grid with tabs by `BuildCategory`, a detail pane with have/need costs, and Manage cards for upgrade/move), which calls back `BuildPlacer.Place` / `PickBuilding`. `BuildGhost` (plain C#): the see-through preview and the yard markers. `IBuildArea` / `BuildArea.Current`: where and what may be built (the `HomePortal`'s land, Haven Meadows, the `PrologueDirector`'s camp: its guidance, ground, spot rules and buildable list), so the placer knows neither. `BuildPlacement`: pure footprint/yard/snap/line geometry (tested in `BuildPlacementTests`) |
| `People` | Who residents are (Docs/PeopleResearch_2026-11-23.md): `TalentSheet` + `ResidentTalents` (skills, passions, rank by level), `ResidentTraitDefinition` + `MarkDefinition` + `ResidentTraits` + `ResidentMarks` (effects by `TraitEffectKind`), `ResidentSpirits`, `Inspirations`, `PeopleStandings` (+ `StandingsState`), `PeopleWork`, `PeopleDay`, `CompanionPeople`, `CompanionKit`, `PeopleSettings` |
| `Settlement` | Safe Haven as a place: `SettlementState` (portal, ward level, breach, residents, purification queue), `SettlementSystem` (persistent; ticks purification), `SettlementSettings`, `HomePortal`, `WardBreachDefinition` + `WardBreachDirector`, `HomeRevival`, `SpikeTrap`, residents and jobs (`ResidentDefinition`, `JobDefinition`, `ResidentNpc`, `ResidentSpawner`, `RescuableTraveler`), `ResidentRoutine` + `ResidentLife` (their day), `PurificationAltar` |
| `Interaction` | `Interactable` – anything the player interacts with on E. Its **Kind** says how it runs (`InteractionKind`): **Work** over Duration with a work bar and animation (gathering, repairing; Duration 0 = until `Complete()`), or **Use**, done on the press with no player state, animation or bar (talking, chests, stations, portal, altar, lighting an exit). Set it in data; `BuildingPrefabBuilder` makes stations Use. Side concerns are small interfaces: `IInteractionCondition`, `IInteractionVerb`, `IInteractionNote`, `IInteractionName` (the prompt's name). `Talkable` is the one way to talk to someone: on Use it opens a DialogueBox conversation gathered from every `IConversationTopics` on the object in component order (the first with a line speaks it; each adds answers: `QuestGiver` offers, `PrologueCompanion` camp topics, `Companion` orders, `ResidentNpc` jobs), and after an answer opens again with its follow-up line. It holds the speaker's name, portrait, camera distance and an optional talked event. A `QuestGiver` without a Talkable starts or hands in on the press (notice boards) |
| `Raids` | Raid definitions, modifiers, the `RaidLauncher` (departure, Portal Sparks), the `RaidDirector` that runs a raid scene, extraction, loot caches, the portal, `RaidSpots` (finding a place out of sight). `Raids/Events`: raid events (see "Raid events"). `Raids/Map`: painted raid maps (`RaidMapDefinition`, `RaidMapZone`, `RaidZoneGrid`, `RaidMap`, `MapRotation`, `RaidMapMarkers`; see "Raid maps") |
| `Progression` | Skills, their experience, perks and Insight (see "Skills") |
| `Quests` | Quest data (`QuestDefinition`, `QuestObjective`), per-player progress (`QuestLog`), `QuestManager`, `QuestGiver` (state-aware: marker, start, hand-in), `QuestMarker` + `QuestMarkerSettings` |
| `Audio` | `AudioManager`, `SceneAudio` + `MusicPlaylist`/`MusicRules` (music), `SoundDefinition` + `DeathSound`/`SoundEmitter` (effects), `PlayerAudio` (footsteps, landing), `WorldAudio` (weather and water loops, thunder, interface sounds), `AmbienceBed` (a biome's day and night beds, by the hour and the rain), `PlacedAmbience` (one-shots from the nearest cliff, trees or still water), `AudioSpace` + `PlaceAcoustics` (the listener's reverb by place, roof or swimming; each effect voice's low-pass by distance and by the ground or a building in between), `VoiceBank` + `VoicePlayer` (recorded lines, found by speaker and words; see "Spoken dialogue"). Edited in **Safe Haven > Sound Editor**; the library is set up by **Safe Haven > Setup > Audio > Set Up Free Sound Library**, then `AgentScripts/BuildAudio.cs` for what lives outside it |
| `Cinematics` | Narrated sequences of layered paintings: `CinematicDefinition` (the data), `CinematicTimeline` and `CinematicCamera` (timing and parallax, plain C#), `CinematicScreen` (plays one over any scene), `CinematicMotesGraphic` (specks), `CinematicArchive` (seen on this computer). Three exist: the opening, "The Catch" as the prologue ends, and "The Misty Woods" on a first raid; the journal and the main menu (`CinematicsScreen`) play them again. Written by scripts with `Editor/Cinematics/CinematicBuilder`. See "Cinematics" |
| `Environment` | `TerrainMoss`: disposable terrain-alphamap-masked PBR moss and optional leafy sprigs; `MossWind`: shared shader wind, driven by a Directional `WindZone` on the same object when present (moss, `TreeWind.shader` trees and particles share it; see [tree wind](../../../Docs/TreeWind.md)); `TerrainMossBloom`: animated moss paint of the portal ward circle (runtime copy of TerrainData, so the asset is untouched in Play mode); `SurfaceLayerController`: per-object amount (`SetAmount`/`FadeTo` by layer name, via `MaterialPropertyBlock`) of the two live layers of `LayeredLit.shader` ("Safe Haven/Layered Lit"), which grows tileable moss/rust/dirt over a Local Generator model from its exported `_BlendMask` (curvature, edge wear, cavity, coverage). Grass: `Grass.shader` ("Safe Haven/Grass") on instanced terrain detail prototypes, `GrassInteractor` (up to 8 objects that push grass, as shader globals), `GrassTerrainColour` (baked ground colour the grass is tinted with); `Editor/Environment/GrassSetup` builds the assets and prototypes and rebakes on terrain paint (see [grass](../../../Docs/Grass.md)). Water: `Water.shader` ("Safe Haven/Water": depth colour, refraction, caustics, flow, waterfalls, foam; foam streaks along a river's current, procedural floating duckweed or leaves in drifts, bubble rings in still pools; a strip's flow in uv2 varies with width, fall, banks and bends: `RaidMapGenerator.FlowAlong`/`FlowAcross`), `WaterSurface` (a pond/river interactors look up; switches the simple look for cameras without depth/opaque textures), `WaterInteractor` (player/stone ripples, wake foam, splashes, or constant churn), `WaterRipples` (GPU ripple height field around the player, `Shaders/Resources/WaterRipples.shader`), `Waterfall` (generated falling sheet + plunge); `Editor/Environment/WaterSetup` makes the assets, creates water and carves beds (see [water](../../../Docs/Water.md)). Sky: `DayNightCycle` (+ `DayNightProfile` asset: sun/moon light, ambient probe, fog, reflections, Night/Golden Hour volume weights, `_SafeHavenNight`), `WeatherSystem` (+ `WeatherDefinition`s and a `ClimateDefinition`: wind via `MossWind.SetWeather`, `RainEffect`, Overcast volume, lightning); `Editor/Environment/WeatherSetup` adds the rig, `SkyControllerWindow` previews and drives it (see [weather](../../../Docs/Weather.md)). Air life: `AmbientLife` + `AmbientLifeProfile` (one per raid scene, per biome: swarms kept round the view over ground, open water or lights, in columns or loose, drifting with the wind; debris carried across the view by gusts at the grass waves' speed; a big bird's shadow aimed through the view; `Shaders/AmbientMote.shader` dot, leaf or dragonfly shapes lit through the sun's shadows). Grass also has glowing mushrooms/flowers, Nordic plants (fern, blueberry, lingonberry, heather, wild flowers) and `GrassSetup.FillByGround` (grass and plants by ground layer, none under water or objects). `TreeWind.shader` has Fast Leaf Lighting for leaf cards. `GeneratedTexturePostprocessor` gives new generated materials with a blend mask that shader (Assets > Safe Haven > Use Layered Lit converts others). `Editor/Environment` contains setup, `TreeWindMaterials` (Local Generator trees → Tree Wind materials and `_Wind` prefab variants), deterministic `ForestGroundTextures`, native Amplify graph creation (`ForestGroundShaders`) and preview-only `ForestGroundShowcase`. See [terrain moss usage](../../../Docs/TerrainMoss.md) for maps, materials and budgets. No gameplay/save coupling |
| `Save` | The save system, in layers (see below), with any number of saved games (`SaveSlotInfo`, `SaveGameService.CurrentSlot`), plus `SaveableEntity` / `ISaveable` for objects in scenes |
| `Environment` (raids) | The Misty Woods have their own weather and light: `Misty Woods Climate` (every weather in it has mist), `Misty Woods Day Night`, and the `MistyWoods_*` volumes (cold and darker than Haven, greens pulled toward teal), set by `AgentScripts/BuildPlaytestFixes.cs`. Generated raids keep the world's look: `TerrainGrowth` grows grass and plants by ground layer for both the editor's Grass and Plants tool and `RaidMap.Dress`, which also bakes the ground colour for grass and refreshes `TerrainSurface` on the map that was kept. `RaidMapDefinition` › Growth sets how much grows on each layer. The look is set up by `AgentScripts/BuildRaidLook.cs` (tessellated material, wind trees, mist, moss, footprints, Forest Wind); `RaidLookTests` guards it |
| `Environment/Atmosphere` | The look of the world in the way of Gord ([atmosphere](../../../Docs/Atmosphere.md)): `AtmosphereFeature` (URP Render Graph feature on PC_Renderer, `Shaders/Atmosphere.shader`: half-resolution volumetric fog ray march with shadows and fire light, full-resolution composite with the fog of war), the volume overrides `AtmosphericFog` and `FogOfWar`, `VisibilitySource` (sight and light: lifts the night veil, thins fog, reveals ground, `IsLit` for night creatures), `AtmosphereLight` (a Light that glows in the fog), `ExplorationMap` + `ExplorationGrid` (explored ground, saved at home), `FogGround` (baked ground heights: fog that follows the terrain), `FogArea` (pockets of extra fog), `AtmosphereConditions` (weather fog, fog density for monster sight). `Environment/LightFlicker` for fire. `Camera/StrayCameras`: the game's camera switches off any other base camera drawing to its display on Start (a bare test "Main Camera" left in the open scene once took over the game view). `Environment/SeeThrough` + `Shaders/SeeThrough/` (Gord-style dithered see-through of whatever stands between camera and player; in Tree Wind, Layered Lit and the See-Through copies of URP Lit/Unlit). Designer tools: `Editor/Environment/AtmosphereSetup` (Set Up Open Scene, presets, Fog Area), `SeeThroughMaterials` |
| `UI` | Views and windows. They only read game state and send requests; no game rules live here. `UI/Options`: the Options and Saved Games screens, built in code from `OptionsWidgets`. `PlayerConditionsView` lists boons and status effects above the vitals. `ActionMenuWindow` is the shared menu for world objects (Portal, portal, residents, altar, repair bench, building upgrades). `MessageFeedView` (the message feed, in `ItemHUD.prefab`) follows the player on screen so pickups and notices appear beside them, falling back to the lower right when the player is off screen. `DialogueBox.ClaimsClick` keeps a left-click that continues dialogue from also drawing the bow. `StationWindow` is the crafting-station window (recipe icon grid with `RecipeTabs` tabs, selected recipe + Queue, queue grid with progress bar, output grid, extension actions as buttons); its prefab is generated by Safe Haven > UI > Build Station Window (`Editor/UI/StationWindowBuilder`). `ItemTooltipView` also describes recipes and bare definitions (`ShowRecipe`, `ShowDefinition`), used for hover tooltips on station cells and on the bag's hand-recipe rows. `UIRoot` (root canvas, UI scale) and `PauseMenu` (Escape menu); see "UI root, pause and the Escape menu" |
| `Keeper` | The Keeper's view: running the Haven from above (see "The Keeper's view"). `KeeperView` (on the HomePortal: opening, input, picking, presentation), `KeeperViewRules` and `KeeperCameraRig` (plain C#, `KeeperViewTests`), `KeeperPicker` (people and buildings under the pointer, outlined), `KeeperHud`, `KeeperViewSettings` (Resources) |
| `Farming` | The fields (see "Fields (phase 5)"): `Fields` (plain rules: water, rain, the Farmer away, watering by hand; `FarmingTests`), `FarmSettings` (Resources), `FarmPlotLook` (the plot's crop and soil, added by a Farm Plot's `CraftingStation`) |
| `Editor` | The Content Editor (`Editor/Content`), the Systems Editor (`Editor/Systems`), the level tools (`Editor/Level`), the UI theme tool (`Editor/UI`), prefab builders, placeholder generators and Edit Mode tests (`Editor/Tests`) |

**Assemblies:** `SafeHaven` (everything outside `Editor`), `SafeHaven.Editor` (`Editor`, editor-only) and `SafeHaven.Tests`
(`Editor/Tests`). Editing editor tools or tests no longer recompiles the game code. Runtime code can't see editor code;
`internal` members are visible to the editor and tests (`Core/AssemblyInfo.cs`, `Editor/AssemblyInfo.cs`). A new
package used by game code must be added to `SafeHaven.asmdef`'s references. A `[SerializeReference]` class
created before the split carries `[MovedFrom(sourceAssembly: "Assembly-CSharp")]`.

## How systems talk to each other

### Designer-authored prologue

The game starts in the sun: a meadow west of the walled forest (second terrain, *Meadow Terrain*, sharing the forest's west
edge), then the walk down the old road into the forest. Built by `AgentScripts/BuildPrologueMeadow.cs` (`Data`, `Land`,
`Moments`), but made entirely of the designer pieces below, so all of it can be edited in the Content Editor, Quest Map and
Story Graph. A chapter's whole setup is on its quest's Content Editor page (**Story Chapter** panel, `PrologueChapterPanel`).

`Data/Prologue/ForestPrologue.asset` owns the ordered `PrologueChapter` list: quest, behaviour, automatic-entry
messages, HUD text, duration and initial enemy count. A chapter with behaviour **Story** has no mechanic of its own: story
graphs and scene reactions make its moments, and the chapter only says where it is (**Site**: where a checkpoint goes back to,
what the companions talk about), what the companions do (**Stand Still**, **Wait At Site**, **Follow**, **Story Leads**) and
whether there is **Time To Talk** (their topics). A new step of the story that needs no new mechanic is a Story chapter. Sigrid's ordinary `QuestGiver` component owns the ordered
**Offers** for briefings and return objectives: quest reference, briefing text, acceptance label and waiting text.
Her `Talkable` makes the offers a conversation (close-camera framing, walk-away close); reading or closing it does not
accept anything. Set a chapter quest's Start to **By Quest Giver**, then author its offer on the giver.
Before another briefing, the previous quest uses **Turn In To Giver** so "Return to Sigrid" stays tracked.
The standard ordered-offer handoff accepts the next briefing and hands in the previous quest together.
Acceptance uses `QuestGiver → QuestManager → QuestLog`; there is no director acceptance API or leader flag.
The director does not run an unaccepted chapter's timer/encounter.
Automatically-started emergency chapters need no conversation; once its quest starts (it waits its turn, see "Story
pacing"), a fighting chapter (camp defence, portal hold) says its arrival line and starts at once: in a fight a line
without answers is a subtitle that leaves the controls to the player (`DialogueBox`), so nothing waits for it, and story
graphs can Spawn Enemies before Say (Troll Ambush). Add or reorder chapters together with their quest prerequisites in
the existing Quest Map; chapter list order does not rewrite the prerequisite graph. A chapter waits for its quest
to complete, or with **Ends At Objective** for the part of it up to that objective: then the next chapter takes the same quest on
(Shelter from the Storm is the shelter, then the fire), its line is said in passing, and `PrologueDefinition.OpensItsQuest`
tells the parts apart. A camp defence can come in **Waves** (the next when the last has fallen, with an optional **Next Wave
Text**). Reusable behaviour presets handle shelter, fuel, fire, rest, camp defence, travel, activation and the
portal hold; new kinds of scene mechanics still require code. The same asset holds the field building, building radius,
starting armor, dialogue camera distance scale, waiting-for-leader text, and each fighting chapter's own
Enemies (prefab, weight, from wave: wolves at the camp; wolves, small moss trolls and from the second wave mistwings at
the portal; ExpeditionSmallMossTroll/ExpeditionMistwing are unsaved copies made by `AgentScripts/BuildPrologueFinale.cs`,
which also sets the one-minute hold), wave interval, first-wave size, wave growth/caps, rumble, ending/recovery/homecoming text and transition timing. It is never mutated at runtime.

Select an expedition NPC in `Prologue_MistyWoods` to edit its `PrologueCompanion`: resident identity, forest/camp/
portal dialogue, camp topics (questions the player can ask around the camp, from gathering fuel until the wolves) and
the alchemist's healing amount/interval; the speaker's name, camera distance and TalkedTo event are on its `Talkable`. Walking and fighting are its `Companion`
(formation offset, Fighter or Archer definition): the director's rally points become Stay orders, no rally is Follow,
and it stands still until the expedition sets out. A chapter whose quest starts by itself gives its orders only once that
quest has started (StoryPacing can hold it back seconds after a fight), so a story that opens with Hold the Party (the old
troll at the night camp) has the party before it sets off; restoring a save and quest-giver chapters rally at once.
When an NPC also has a `QuestGiver`, keep it above the `PrologueCompanion`: the first part with a line speaks it (the
offer before the camp chatter), and every part adds its answers (`IConversationTopics`).
The morning's moments are story graphs under **Prologue Meadow › Morning Moments**, the forest's under **Intro Moments** (both
in `Docs/StoryGraphs.md`): Eirik's waterskin for the cooking chapter (**Berries for the Pot**, started automatically after the fire),
the small trolls' ambush in the berry clearing, and the old troll walking towards the fire when the wolves are beaten.
By the morning fire the companions stand still (chapter **Stand Still**, `PrologueDirector.CompanionsHeld`). All companions stop and stow their held weapon during peaceful
conversations, restoring its prior visibility afterward; combat retains armed behaviour. Separate torch props remain lit.
Hand-mounted `ExpeditionTorch` objects keep their authored lit models upright during animation; their Light and
LightFlicker components are scene-editable. Scene `GameEventTrigger`s control discovery zones;
`PrologueInteraction` handles portal activation, with editable before/after-step prompts. `PrologueDirector` derives its
chapter from `GameSession.Quests`, owns temporary enemies/timers, and raises encounter/story facts. The camp quest
counts the cleared encounter, not player kill credit. No `RaidSession`, regular raid loot loss, result screen or
durability penalty is involved. What the player wears at the end (armour, weapon, belt tools, backpack, lantern) and their
arrows come home, by the rule of a failed raid (`PlayerSnapshot.WhatWasWorn`, handed over in `PrologueDirector.EndSequence`;
the definition's **Worn Gear Comes Home** turns it off). Everything carried stays behind, and the Haven's own starting contents,
recipes, hunger and thirst stand.

`BuildPlacer` retains its ordinary placement, footprint checks, material payment and Built event. In the forest
the `PrologueDirector` enters its `PrologueBuildArea` as the build area (`IBuildArea`), which exposes only the prologue definition's Campfire, the same `Data/Buildings/Campfire.asset` the player builds at home
(Sticks and Small Rocks; upgrades only at home), only during the accepted building chapter, and only inside the
shelter's build radius. Keep the gathering objectives aligned with its Construction Items when tuning costs
(PrologueTests checks this). The fire quest counts **Build Structure**, not a use-fire event.
Its ground is the director's TerrainCollider (height resampled after snapping), and it rejects footprints whose
corners differ by more than 0.2 m from the base; the portal's ward is a flat plane.
`PersistentScene` and the campfire's registered prefab preserve the player's placement and resource depletion.
The expedition wolf prefab has no SaveableEntity: encounters intentionally restart at checkpoints.
Armor is granted and auto-equipped once from the prologue definition (Starting Torch is empty: the story hands one out on the road), before the saved
Started event is raised; loading never grants duplicates. The forest player's inventory defaults are empty.
The definition's Starting Weapon is empty: at the tree line the player picks a Tier I sword, axe, spear, club or bow (with
arrows) in the **Choose a Weapon** story. L (`PlayerEquipment.ToggleTorch`) swaps the torch and a two-handed weapon. Z (`PlayerEquipment.SwapWeapon`) swaps the weapon in hand for the one held before it (or puts the only one away). Torches are normal
`WeaponDefinition` / `ItemDefinition` / `RecipeDefinition` assets, crafted by hand for two Sticks. `WeaponKind.Torch`
allows the appended `GearSlot.OffHand` (17); existing saved slot indices stay unchanged. `GearSet` enforces hand
occupancy in its container rule as well as equip commands, so drag/drop and auto-equip cannot pair an occupied off
hand with a TwoHanded/Polearm weapon. Conflicting equips are rejected, not silently unequipped.
`HeldItemView` renders both hands, preserves only the torch's Light/LightFlicker alongside normal visual components,
and stows the off-hand light during gathering. **Held Item Grips** fits both palms and previews torches in the left hand.
Dialogue camera framing uses `PlayerCameraController`'s owned
BeginDialogue/EndDialogue override without changing saved zoom or camera style. The menu's close callback releases
it on close, replacement, walk-away or disable; combat closes conversations.

Safe chapter entries auto-save. Manual saves are blocked during combat/transition; loading restarts the chapter.
Early death revives at the chapter rally point; death during the hold and surviving its countdown both reach the
narrative homecoming. `PrologueHomecoming` starts the home Awakening event (also for legacy/direct-home starts),
then raises the homecoming event; the expedition-search quest uses ordinary **On Quest Event** start configuration.
It saves the first arrival for prologue survivors only. Portal inspection
is a normal quest event; its repair objective can count an already-raised event, preventing early repair softlocks.
The home portal allows inspection immediately; `RaidPortal.repairRequires` retains the existing repair quest gate
on the repair action itself, with designer-editable locked text.
`MainMenuView` keeps new-game destination and missing-save-scene fallback separate.

**Begin at the Haven** (deep dive 2, decision 4, 2026-12-10): once this computer has finished the walk (`PrologueRecord`, a
PlayerPrefs flag noted in `PrologueDirector.EndSequence`, filled in from The Catch having been seen), New Game first shows
`BeginJourneyScreen`: Walk the Road (the default) or Begin at the Haven, which asks the weapon and the motive on picture cards.
A guest in a friend's game never sees it. `BeginAtHaven.Arrive` runs as the new game begins (`SaveGameService.TryStartNewGame`'s
prepare step, after The Catch): it writes what the walk leaves (chapter quests completed, their story events and deeds, the director's
events, Weapon Chosen, the motive; errands lapse) and hands home the worn kit by `PlayerSnapshot.WhatWasWorn`'s rule. The cards'
answers live on `PrologueDefinition` › Begin at the Haven; `BeginAtHavenTests` checks them against the scene's own story graphs and
the arrival against a walked quest log. `BeginAtHaven`'s summary lists what the walk writes and what is left out.

For safe designer playtesting use **Safe Haven > Scene > Play Prologue (Isolated Saves)**. It starts only the
prologue, preserves open scene setup, and redirects checkpoints to Unity's temporary cache before scene loading,
including across domain reloads. Stopping restores the previous start scene, background setting and normal storage.
Ordinary Editor Play is blocked when the prologue is loaded alongside other scenes without an explicit Play Mode
start scene: duplicate players and raid setup otherwise compete for the global player and spawn position.
Open the prologue alone for ordinary Play, or use the isolated preview while keeping other scenes open.

The game uses four communication paths. Picking the right one keeps systems independent.

1. **Game events (`GameEvents.Raise` / `GameEvents.Raised`)** – facts about the game: an item was obtained, a
   monster killed, a raid finished, a quest completed. Anyone can listen without the raiser knowing.
   *Quests count these, the audio manager plays death sounds from them, and `GameEventListener` turns them into scene
   reactions.* Use this when *other systems might care* that something happened.
2. **Per-object C# events** (`Damageable.Died`, `Interactable.Completed`, `ItemContainer.SlotChanged` ...) – for
   components on or next to that object (a health bar watching its own Damageable). Use this when the listener already
   holds a reference to the object.
3. **`GameMessages.Post`** – text for the player to read. Presentation only; never use it as a signal between systems.
4. **Shared state** – `GameSession` (what survives scene changes) and the registries (`Player.Current`,
   `RaidDirector.Current`, `MonsterAI.Active`, `Interactable.Active`, `SaveableEntity.Live`, `BuildingObject.Active`, `UIStateManager.Find<T>(UIWindowId)` for window scripts). Systems read these instead
   of searching the scene.

The quest scene index reads real `QuestGiver` references, including ordered Offers, in saved scenes and
prefabs. Sigrid is indexed exactly like any other giver; the index has no prologue binding rules.
A **By Quest Giver** quest without a placed giver still warns. Ordered offers select the first unfinished
quest without skipping locked prerequisites or required turn-in; old single-quest givers retain their
immediate-interaction behavior. **Select All Uses in Open Scenes** finds the same serialized references,
including unsaved edits. `QuestLog` owns progress; `QuestManager` alone dispatches lifecycle and authored
start/completion events through `GameEvents`, feeding them back into the log and designer reactions.

### Quest handoffs, tracking and countdowns

These are shared quest-system features, not prologue rules:

- **Closed By** (`QuestDefinition`) makes a quest optional for as long as a later one hasn't begun. Once that quest starts it
  is no longer offered; if it is under way it lapses (`QuestStatus.Lapsed`: off the tracker, no rewards, saved) and if it only
  waits to be handed in it is handed in by itself (`QuestManager.CloseQuestsEndedBy`).
- **Side Offers** (`QuestGiver`) are optional quests beside the ordered **Offers**: each is its own answer in conversation
  (**Ask Text**, **Thanks Text**), in any order and at the same time as the others, and doesn't hold up the main sequence. The
  floating mark shows the most pressing one. They need a `Talkable`.
- **Rank** (`QuestDefinition`), the kind of quest: Main Story (gold), Rescue (teal: one of the lost expedition), Haven (green:
  building and learning at home), Side Quest (silver, shown as "Tale") and Optional (bronze, "Errand"). The colours are in
  `QuestMarkerSettings` (Systems Editor) and reach the giver's mark, the tracker, the waypoint arrow, both maps, dialogue answers
  and the Quest Map's strip. The enum's numbers are the order the kinds were added in (saves keep them); lists use
  `QuestMarkerSettings.RankOrder`: story, rescues, haven, tales, errands. What belongs where is in
  [QuestRedesign.md](../../../Docs/QuestRedesign.md): something happens in every Main Story quest, and nothing but the story
  and rescues may stand before a Main Story or Rescue quest (`QuestCategoryTests`).
- Answers that do something to a quest say so in its rank's colour (`DialogueChoice.QuestTag`: "Starts errand: ...",
  "Hands in: ..."). Quest givers set it through `MenuAction`; a story's Choice sets it when an answer leads straight to Start Quest.
- **Catch Fish** objectives count `GameEventKind.FishCaught`, raised by `PlayerFishing` for a landed fish: of one kind, or any
  when the item is empty.

- **Turn In To Giver** retains the current quest after its task is done. If the next ordered offer directly depends on
  it and its other prerequisites are met, the giver presents the next briefing; accepting it hands in the old quest
  and starts the next. Reading, closing or replaying an obsolete choice cannot accept another quest.
- **Available Objective** is optional tracker text shown once prerequisites are complete, before acceptance. Use it
  for instructions such as "Speak to the Smith". `QuestWaypoint` can point to an **Available**, **Active** or
  **Ready To Turn In** quest, so task locations and return-to-giver locations are separate authored waypoints. Waypoints
  show on the minimap and the world map (M) too; one with **Until Gathered** goes once its gathering spot is used, though the
  quest goes on: each of the Haven's three rootbound stones has one for The Rootbound Stones (`BuildFirstAct.Marks`).
  Since 2026-11-27 no deed needs one placed by hand: `QuestTargetWaypoints` (one per scene, made by itself; the Haven's also
  knows its land through `HavenPlaceVerbs.Begin`) puts a waypoint on every open Talk To / Reach Place / Use Object / Rescue
  Person objective of every quest under way, tracked or not, at its place, find or boundary stone in the Haven's land or at
  whatever in the scene is that person or thing (a person's goes with them). The journal's Go there goes to one out in the
  land only once a place by it is found. `PlaytestTrips` times each one for the playtest log (`Trip`; `Travel` for the old
  ways and Go there, which `HavenTravel` takes the ridden horse and following horses along on). The world map draws one mark
  where two quests ask for the same person.
- **Announce Start** and **Announce Completion** control messages and quest sounds. Intermediate chain stages can
  be silent while preserving their progress, rewards, lifecycle events, scene reactions and story pacing.
- `QuestTimers.Set/Clear` raises `Changed`, so registering a clock after a quest starts updates the tracker immediately.
  **Show Timer In Hud** also uses `RaidHudView`'s existing countdown display, with Large Timer and urgency colours.
  Raids take priority; otherwise the soonest active prominent quest timer is shown. Keep the HUD GameObject active
  in gameplay scenes: the view hides its Canvas, rather than disabling itself, when there is no clock.

`MoveObjectNode` has an **Animation Speed** multiplier for a slower or faster gait without changing its travel duration.
It restores playback speed when movement ends or is cancelled. `MonsterAnimationDriver` yields locomotion control while
AI is disabled, and `CreatureFootfalls` counts real horizontal movement, including story-driven motion, ignoring warps.
Each authored stride produces the same sound and distance-attenuated camera feedback; no timed imitation stomps are needed.

### Walking the party, and a scene with two looks

**Walk The Party** (`WalkPartyNode`, moved by plain C# `PartyWalk`) walks companions along a route (an object whose children
are its points) at one pace: they keep their formation, turned with the road, and stride towards a spot a little ahead so they
don't catch up and stop. The walk waits for a conversation, a fight, a companion left behind, or a player too far behind.
While an in-game cinematic holds the player (Hold Player), the walk leads the player too, at the party's back
(`WalkPartyNode.LeadPlayer` drives `PlayerMovement.SetMovementInput`; 2026-11-15, "the player stands still while the NPCs
walk"). **Hold the Party** / **Let the Party Go** (`HoldPartyNode`, `Companion.HoldForStory`) keeps every companion where it
stands through a scene that runs on after its cinematic (the night camp's troll scene, until Sigrid's "Now!").
**Wait Until The Walk Reaches** and **Change Time of Day** (Follow Walk) follow `PartyWalk.Current`, so talk and sunset belong
to places on the road and wait along with the party. A load restarts the walk from the chapter's site (**Also After Loading**).

`SceneLook` (on Sky and Weather) gives one scene a second look: pairs of volumes, and optionally a second `DayNightProfile`. The
sky rig goes on driving the first volume of each pair and `SceneLook` splits that weight by how far the fade has come, so the
second look follows the hour and the weather as well. The prologue's first look is the Haven's, its second the raid's own
(`MistyWoods_Raid_*`, Misty Woods Day Night). Change it with the story's **Change Look** or the scene reaction **Change Look**.
Scene reactions also have **Change Time of Day**. A reaction replayed on loading skips its transition (`SceneEventAction.Execute`
`atOnce`), so what stays changed belongs in a reaction with **Respond If Already Happened**, and the moment itself in a story.

The forest's second day and night profile is `Data/Prologue/Prologue Forest Night` (more moon and night ambient than the raid's, which it
copies), and its global volume is `Data/Prologue/Prologue Forest Look` (the raid's, with a thinner night veil): change the forest's moonlight
there, as the raid's own assets are left alone. A `CompanionTopic` can raise a Quest Event when asked.
A chapter's companions can **Watch Only**: they wait at the site and leave enemies to the player (`Companion.HoldFire`). An attack that starts a
fighting chapter closes any conversation (`PrologueDirector.RefreshStep`).

The player stands still in a conversation (`PlayerInputHandler.IsListening`; in a fight the feet stay free). The camera glides between
speakers and leans at most **Dialogue Max Lean** towards someone far off (`PlayerCameraSettings`). The view follows the player to
the edge of the map; the Boundary walls keep the player well inside its terrains (a view limit there overrode the prologue's
opening framing and was removed: the maps are to grow past what the camera can see). With a fish on the line the view comes
down close behind the player (`BeginCloseUp`), and while a float is out it leans to keep it in view (`KeepInView`).

Any `WaterSurface` can be **Drinkable** (a World Builder river always is): it makes a `WaterSource` reached across
its whole edge (`WaterShore`) while playing. **Oval** makes a disc mesh's outline the oval, not its bounding box.

Scenes can have several terrains, even one over another (a deck tile over a valley, Docs/TerrainOverpasses_2026-12-11.md):
`Terrains.SurfaceBelow(point)` is the ground under a point, the highest surface at or a little above it (`Terrains.Reach`) that has
no hole there. `Terrains.At`, `Under`, `GroundHeight` and `GroundSeenFromAbove` (for x-z-only points: maps, overlay rings, yard
spots) build on it, and the hot callers use it: footprints, hoof prints, ground impacts and marks, decal rings, deep water, placement,
paths, cinematics. `Terrains.LandAt`, `LandHeight` and `RaycastLand` answer for the land itself, the tile under a point and never a
deck (building, meadow fluff, placed sounds). Use them, not a rectangle test, `Terrain.activeTerrain` or `Terrains.Main`: in a world
of several tiles those two are any one of them, so only the World Tools fall back on `Terrains.Main` (ConventionTests keeps the rest
off both). `Terrains.HeightUnder` is the height under a point that may be off every tile. `Terrains.Active` is gathered once a frame in play (`Terrains.Invalidate()` after swapping terrain
data) and on every call in edit mode, where `Time.frameCount` stays 0. **Overpass** (World Tools › Ravine/Wall row) lays such a deck:
`OverpassBuilder` makes a holed terrain tile at bank height along a line (marked `OverpassDeck`, which the World Builder skips), settles
its edges into the ground where it lies close over it, and dresses it with a rock underside, side rocks and edge cover; the valley's
heights are never changed. The World Builder gives terrains that touch one
height along their shared edge (`WorldBuilder.ShareEdges`). A terrain
may sit below y = 0 once the builder has made room for a river bed: compare terrains in world heights.

### Hearthline: one style for all the UI

**The HUD shows what matters (2026-11-18, the user: "right now its cluttered").** Options › Gameplay › HUD: Full (everything all the
time, as before), Contextual (the default) and Minimal. A HUD piece asks `UI/HudRules` (`ShowsEverything`, `IsMinimal`, `InAFight`,
`MinimapScale`), never the option. On Contextual: the vitals go when everything is full and quiet (hunger and thirst only below 60% or
just after a meal), the day's timeline only from two hours before dusk and an hour and a half before dawn (and over the world map),
empty skill-bar slots only while something could go into them, the experience strip while it has something to say, the noise meter
near something hostile or while sneaking, the tutorials as an unframed "book 4 (T)", the minimap three-quarters size (the region's
name reads `MinimapHud.TopCentre`), the quest list as the quest on top in full and the rest by title (Minimal: the top one alone), an
interaction marker out of reach as its name only. On every density: a message repeated while it is up is one line counted ("×2"), and
floating words and numbers close together step upwards. A new HUD piece decides its Contextual rule here and asks `HudRules`.

`UI/UIStyle` (`Resources/UIStyle`, Systems Editor › Settings › UI Style) holds the fonts and colours. Prefabs and scenes carry a
`UIRole` (window, inset, slot, button, primary button), which colours them from it on waking, so a colour changed there reaches the
whole game with nothing to re-run; code-built UI reads the style directly. `UIStyle.OnWorld` sets up text that sits on the world, with
its shadowed material. `HearthlineArt` adds non-interactive carved corners behind window contents and places the hearthmark in the
home badge, map and loading screen. `UIRole` adds the corners when a window first appears, without affecting layout; the action-camera
aiming indicator is not a window and must not receive a decorative frame. `UIStyle.AccentFor`
and `RimFor` use colder decorative ink on a raid; primary controls and warning colours retain their usual meanings. The minimap and world
map share separate exit, quest, event and rumour sprites; the minimap also has a companion mark. World-map labels state quest rank and exit status in words.
The player interaction prompt has a nearly opaque always-on-top slate and lightened status text for contrast over bright scenery.

**Safe Haven › Setup › UI › Regenerate Hearthline Artwork** (`HearthlineArtworkBuilder`) redraws the original sprites under `UI/Hearthline`,
assigns them to `UIStyle`, and updates the main-menu mark and player-prompt prefab. It overwrites those generated sprites and refuses
to run while an open scene is dirty. `EnvironmentHudView` enlarges existing clock labels at runtime, and `EnvironmentHudSetup` gives
new clocks the same sizes. **Safe Haven › Setup › UI › Apply Hearthline** (`HearthlineSetup`) is idempotent: it puts roles on new UI prefabs and
lays out the frameless HUD. Keep window colours solid: this project blends in Linear, so a faint light overlay on a dark panel comes
out far brighter than its alpha. Fonts are in `UI/Fonts` with their licences (OFL), which must ship with the game. Text that must draw
over the world needs a material from its own font: TextMesh Pro silently drops one made for another atlas. Every `UIWindow` fades in as it
opens (`UIStyle` › Window Fade Seconds, `CanvasGroup` on its content, added if it has none) and closes at once, so a window's own open
animation should only move things, not touch the alpha. The fade advances by a capped step, so a slow first frame can't use it up, and a window
that reopens within a tenth of a second (the next line of a conversation) doesn't fade again.

**Hearthline 2** (`AgentScripts/BuildHearthline2.cs`; art from `Tools/UI/hearthline_art.py`, the hover tick from
`Tools/Audio/hover.py`). A full-screen window (a canvas sorted at 100 or more: the Haven, skills, journal, raid planner, pause)
lays a blurred, dimmed picture of the game under itself: `UIWindow` tells `UIBackdrop`, which shows `UIBlurFeature.Output` (a
quarter-resolution blur of the finished frame, made only while wanted) on its own overlay canvas one below the window. A `UIRole`
window gets the `UI/Hearthline Panel` material (lift, inner shadow, grain; solid) when its image has no sprite, and its own `Title`
label (searched three levels down; tooltips excluded) is carved in the display face (`UIStyle.Display`: Cinzel, a shadowed title
material made from Cinzel's own atlas, a vertex gradient) with `HearthlineArt.AddTitleRule` under it, placed from the text's last
baseline because the shadow pads the text bounds. `UIStyle.Title` stays the serif for names and headings inside windows: the Haven
overview's camp name uses it. A primary button gets a glow sibling (`HearthlineArt.AddGlow`, `UIGlowFollow`, which copies the
button's real rectangle, not its `sizeDelta`, as a stretched button's isn't its size). `ItemSlotView` lights rare things from
behind the icon and adds `SlotShimmer` to the best; `ItemTooltipView` tints a header band by rarity (a solid mix, never a wash),
glows rare names (a cached `GLOW_ON` copy of the title material per rarity) and compares gear score with what is worn in the same
slot. `UIPress` plays `AudioSettings` › Hover; `UICursor` sets the Hearthline pointer.

### Story pacing: room between beats

Quests that start by themselves (**Automatically**, **On Quest Event**) don't start on the spot. `QuestManager.Begin` asks
`StoryPacing` (plain C#, tested in `QuestPacingTests`, numbers in `Resources/StoryPacingSettings`, Systems Editor › World ›
Story Pacing) and keeps the quest waiting until: `BetweenQuestsSeconds` after the last quest completed (a quest's own
**Start Delay** replaces this), no monster hunting the player's side (`MonsterAI.AnyHuntingPlayerSide`) for
`AfterFightSeconds`, and nobody talking (`DialogueBox.IsSpeaking`) for `AfterDialogueSeconds`. `LongestHoldSeconds` caps
the waiting for a fight or a conversation, so a monster nobody can reach can't stop the story. Someone asking (a Quest
Giver, a story's Start Quest, Start Now in the Content Editor) starts a quest at once. Because stories and prologue
chapters react to a quest starting, delaying the quest delays them too. Say and Choice also wait out the pause after a
fight themselves (**After Fight Pause**, on by default), for lines that follow a fight directly; a line said during a
fight stays a subtitle. **Wait For Quiet** does the same for steps without a line.

Waiting quests aren't saved. Automatic ones are found again by `StartAvailableQuests` on entering a scene, and On Quest Event
ones by `StartQuestsWhoseEventHappened`, since their event won't come again (the homecoming saves right after raising its
event, so without this the search quest would be lost on reload). That also means an On Quest Event quest whose event came
before its prerequisites were done now starts on the next scene entry once they are.

### Authoring dynamic quest reactions

1. Open the intended gameplay scene. In **Safe Haven > Content Editor**, select a quest (or select its node in
   **Quest Map** and open the Content Editor). Its **Scene Reactions** panel offers **On Quest Started** and
   **On Quest Completed**. Quest Event pages offer **When Event Is Raised**.
2. The button creates an undoable, always-active `GameEventListener` in that scene. Edit its ordered **Actions**
   directly in the same panel: **Play Music**, **Silence Music**, **Resume Music** (automatic scene rules),
   **Change Weather** (definition + transition seconds), **Set Object Active**, or **Parameters**.
3. **Parameters** uses UnityEvent's standard target/property/method picker, not reflection/property-path strings.
   Examples: Light intensity, AudioSource volume, component enabled, Animator trigger, and exposed gameplay setters.
   Unity's supported single float/int/bool/string/Object arguments are available; vector/multi-argument operations
   need a small explicit public adapter method. Optional **Response** remains compatible with existing listeners.
4. Save the **scene**, not just the quest asset. Shared quests/events never store scene object references. Keep the
   listener active; disable target objects, not its host. Missing action references report runtime errors explicitly.
5. To signal other quests or several scenes, add named events to a quest's **On Started** / **On Completed** lists.
   Legacy **Completion Event** still fires first on completion. The event index/Used By panel recognises both lists.
   **Play Test > Raise event now** on the event page exercises its listeners in Play Mode.
6. **Respond If Already Happened** restores state from saved quest/event history on scene load. Uncheck it for
   one-shot sounds/cinematics. Put persistent state and one-shots on separate listeners. For multiple historical
   reactions writing the same property, author an explicit final-state restore response/condition; listener order
   is not a timeline. **Already Happened Response**, when configured, replaces the optional Response only;
   typed Actions still restore. Changes to live weather/music are restored by listeners, not serialized as assets.

`SceneAudio.Start Silent` (and Silence Music) suppresses automatic/default/final-stretch music, not ambience; a fight
still brings combat music (the prologue's wolves and trolls), and event music beats both. Event music
holds priority until Silence/Resume/another Play Music action or leaving the scene. The forest starts silent and its
Hold Portal **Quest Started** listener plays the authored defence playlist, including checkpoint replay. Designers
can replace that clip or add weather, lights and object actions in the quest's Scene Reactions panel.

### Quest deeds: who or what, not an event per person

An objective names its target as an asset, so one objective type serves every person, place and thing, and a designer
assigns the target instead of making an event:

- **Talk To** a person (their `ResidentDefinition`) or a thing (a `QuestTargetDefinition`, such as the Portal).
- **Reach Place** / **Use Object**: a `QuestTargetDefinition` ("Quest Target", `Data/Quests/Targets`) that a scene's Quest Zone
  or Inspect Point (`GameEventTrigger.Target`) is marked with. A target says how "use" reads for it (Inspect, Light, Touch).
- **Rescue Person** (found and freed, or brought home), **Assign Job**, **Defend Breach**, **Reach Haven Rank**; and as before
  Collect, Gather, Kill, Craft, Build, Catch Fish, Complete Raids.
- **Store Item** (put something, or one kind, in the stash at home), **Repair Item** (at the Workshop or with a kit) and
  **Upgrade Building** (raise a building, or any, to a tier; Count Already Owned counts one standing there): quests teach an
  answer by doing it (A Safe Place, A Smith's Hearth, Heavy Loads).
- **Story Event** (the old Quest Event objective): one-off moments only: a lesson learnt, an answer chosen.
- **Kill Monster** with **Count Already Owned** counts a boss whose defeat is saved (its prefab's `BossEncounter`), as it won't
  come again. Other monsters never count that way.

Who someone is comes from the object: `Talkable` asks any `IQuestPerson` beside it (`ResidentNpc`, `PrologueCompanion`,
`Companion`) for its resident record, so talking to an expedition member or resident needs no setup at all. Deeds are
remembered in the quest log's saved set (`QuestDeeds` keys, e.g. `talked:expedition.sigrid`), so Count Already Owned, a
quest's **When Player Does** start (`QuestDefinition.StartWhen`, any objective as the condition) and once-per-game triggers
know a deed done earlier; old saves' per-person event ids map to the deeds (`QuestDeeds.FromLegacy`). Stories use the same
vocabulary: the trigger **When Player: …** (`WhenPlayerDid`, in `Story/StoryTriggers.cs`) and the step **Count As
Done** (`CountAsDoneNode`, in `Story/StoryQuestNodes.cs`).

For designers (Content Editor › Quests):

- **New Quest** shows only the essentials (name, chain, rank, what comes first, how it starts, objectives, hand-in, rewards)
  with a first Talk To objective to fill in and **Given By**: someone in the open scenes, or a new Quest Giver at the Scene
  view. Other settings are on the quest once it exists. Fields that a quest's choices make meaningless are hidden
  (`ContentSection.HiddenFieldsFor`): the start event unless it starts on one, Start When unless When Player Does...
- **Make It Work** (`QuestChecklist`), at the top of every quest: how it starts (who offers it), each objective's person,
  place or thing in the scenes (`QuestSceneIndex.MarkedAs`, the `[QuestIdentity]` fields), how it is handed in, its
  rewards; each missing piece has buttons: give it to someone in the open scenes (or the selected object, or a new giver),
  create a Quest Zone or Inspect Point for the target at the Scene view, make the selected object the target, add a first
  objective. A Quest Target field has **New** beside it (`QuestTargetTools`). It also flags (2026-11-11 audit): a Talk To,
  Reach or Use that counts deeds done before the quest when an earlier quest asks the same (it is done the moment it
  starts: fix, **Count Only After It Starts**; for a conversation raise a Story Event at its end), someone talked to or given
  work before the rescue that brings them home, a building nothing teaches, an item no recipe makes.
- **The whole game's loose ends** (`QuestAudit`, `QuestAuditTests`): a quest that can never start or waits for one that
  can't, something a story or gate waits for that nothing raises (`WaitForEventNode` counts as waiting, not raising), a
  portal whisper's moment no story plays (the click is swallowed), a rescue no raid places, and every quest's Make It Work.
  Reads saved files only. Run it after any quest, story or scene change.
- **Story builders and saves.** A story's save id and its triggers' ids are random (`SaveableEntity.AssignNewId`,
  `StoryNode.id`): a builder that destroys and remakes a story makes every saved game play it again. Keep the object and
  the trigger ids (`BuildHavensReach.Fresh`/`KeepTriggerIds`), or patch a story in place (`FixQuestAudit`).

### Quests in co-op: decided in one place

A quest needs no multiplayer code. Quests are each player's own (the character's part of the save), and while a player
visits a friend's Haven (`HavenVisit.InHostsHaven`) one rule decides what moves their quests on, per objective type
(`QuestObjective.InAFriendsHaven`, applied in `Progress` and `Owned` and to what the log remembers, `QuestLog.Handle`):

| Counts in a friend's Haven | Only in one's own Haven |
|---|---|
| Collect, Gather, Kill, Craft, Raids, Fish, Rescue (the traveller goes to their own Haven), Reach Place, Repair | Build, Upgrade, Destroy, Store, Assign Job, Haven Rank, Defend Breach, Talk To (the friend's people and portal), Use Object (the friend's things) |

A Story Event decides for itself (Quest Event › **Home Only**: the boundary stones' events, the portal repaired). A Home
Only event raised in a friend's Haven is not remembered either, so it can't count once home, and starts no quest. A
friend's people and notice board offer a visitor nothing and take nothing in (`QuestGiver.StateFor`); stories don't play
for visitors (`StoryScript`); the portal keeps its story moments and Talk To for the player's own (`HomePortal`). On a raid
followed with the host everything counts. Arriving anywhere recounts Count Already Owned objectives (`QuestManager.RecountOwned`,
only ever adding), so a quest begun on a raid or in a friend's Haven sees the player's own buildings once home. A new
objective type must be given a rule (`QuestCoopTests`).

**Beyond quests: a guest's settlement is a mirror.** In a guest's game `GameSession.Settlement` is the host's, taken on every
couple of seconds, so a change made to it there is quietly undone. Anything a visitor (or a follower on the host's raid)
earns or does must go where it belongs (2026-11-11 sweep, `CoopHomeTests`):
- **Theirs: to their own Haven**, the game kept as home (`HavenVisit.ChangeHome`, which reads it into a `SettlementState`, runs
  the change by the usual rules and writes it back; also `RescuedHome`, `SpiritGiftHome`, `BossBeatenHome`): an extraction
  (their Haven's breaches come by extractions), the Huldra's respect, a rescue, the Nøkk's air, a boss.
- **The host's: to the host's game**, which applies it and sends the result back with the settlement: the lands
  (`Territory.ForHost`/`FromFriend`), a breach source struck and one of the host's lost led home (`HavenHelp`), both carried by
  `CoopLands`, once a run where every player has the same rumour.
- **Neither: refused** (`HavenVisit.LeftToHost`): jobs, trades, the portal and ward, lighting stones.

A new system that changes the settlement from something a guest can do needs one of the three. If one is missed, the change says so: every
`SettlementState` and `TerritoryState` change made to a guest's borrowed copy logs an error naming the change and the three
ways out (`SettlementState.IsBorrowed`, `CoopHomeTests`), and `CoopLiveTests` plays a host and a friend over 127.0.0.1.
A changed co-op message fails `CoopWireTests` until `MultiplayerSettings.WireFormat` is raised and its fingerprint noted.

### Safeguards against loose ends (2026-11-11)

- **Audits as tests, and before every build.** `QuestAuditTests` (quests, stories, gates, portal moments, rescues) and
  `ContentAuditTests` (`ContentAudit`: references to deleted assets or objects, recipes and buildings nobody can learn, items
  asked for that nothing gives, monsters nothing spawns). `SafeHavenBuild.BuildWindows` runs both and refuses to build on any
  finding (`SafeHavenBuild.SkipAudits` or `SAFEHAVEN_SKIP_AUDITS=1` for an emergency). A new field pointing at items,
  recipes, buildings or monsters fails `EveryContentField_IsSorted` until ContentAudit is told whether it gives, uses or teaches.
- **Story builders share `StoryBuilder`** (Editor/Story): `Remember` before clearing, `Fresh`, `Link`, `Finish` before saving.
  A story rebuilt keeps its save id and its triggers' ids, so saved games don't play it again; new ones get ids from their name.
- **Builds that remove quest targets say so** (`QuestTargetGuard`, in the World Builder and the Haven World Generator).
- **No story step waits for ever**: each gives up (`IStoryWait`), waits for the player (`[WaitsForThePlayer]`) or doesn't wait
  (`StoryWaitTests`).
- **The World Builder saves the terrain's assets after a build** (heights, paint, ground stash) and remembers the heights it
  built (`WorldTerrain.BuiltHeights`): unsaved, every Editor start loaded old heights and rebuilt the Haven; a heightmap
  "change" that leaves the heights as built no longer rebuilds.

### Who raises which game event

| Event | Raised by |
|---|---|
| ItemObtained | `ItemInventory.Give` (loot, caches, crafting results, quest rewards). `AudioManager` plays the rarity's pickup sound from it |
| ResourceGathered | `ResourceSource.GrantTo` and loot grants, for essences only (materials are items and raise ItemObtained) |
| Killed / Destroyed | `GameEvents`, translated from every `Damageable`'s death |
| Crafted | `PlayerCrafting.TryCraft` (hand recipes) and `SettlementSystem` when a station finishes a queued craft (no actor) |
| Built | `BuildPlacer` when a building is placed (quests count it; `ResidentNpc` reacts) |
| Consumed | `ItemInventory` when food or drink is used (berries and herbs are items too) |
| RaidEvent | `RaidEventDirector` when an event begins (Amount 0) and `RaidEventSite` when the player acts on it (Amount: the choice, from 1). The playtest log's record of event participation |
| RaidFinished | `RaidDirector` when a raid ends |
| QuestStarted / QuestCompleted | `QuestManager` |
| Talked / Reached / Used | Deeds by target (`QuestDeeds.Raise`): `Talkable` when talked to (Subject: who it is: an `IQuestPerson`'s resident record, or its Quest Target), `HomePortal` when a talk ends (its Quest Target), and `GameEventTrigger` with a Target (a zone or area: Reached; an interaction or Raise: Used). Stories raise them with **Count As Done** |
| PersonFreed / PersonRescued | `RescuableTraveler` when found and freed, and when they come home (Subject: their resident) |
| JobAssigned | `ResidentNpc.GiveJob`, and `ArrivalTrade.TakeUp` when a rescued person takes up their own trade on coming home (Subject: the job; Detail: the person) |
| BreachRepelled | `WardBreachDirector` when a breach is beaten back (Subject: the breach) |
| HavenRankReached | `HavenProgress` each time it counts the ranks (Amount: the rank, from 1) |
| LeftBehind | Loot that didn't fit and is gone, through `LootGrant.LeftBehind`: finds with nowhere to go at all (`LootGrant.Overflow.Report`: no bag, essences away from home), a loot pile closed with no one, a body that fades. `RaidDirector` counts the player's into the session for the summary. Items a full bag can't take are no longer gone (items-4, 2026-12-10): `LootGrant.GiveFound` (`ResourceSource` gathering, `LootOnDeath` and `EliteCreature` handed over at once) sends them to the stash at home (with a chest standing to hold it: `LootGrant.StashTakesFinds`), else onto the ground at the finder's feet; on a raid what still lies there unclaimed at its end is counted as left behind then (`DroppedItem.NeverPickedUp`, `RaidSession.RecordLeftLying` in `RaidDirector.Finish`) |
| Stored | `StashStorage.Store`, `StoreMaterials` and `StoreResources`: the stash window and a cart's Send to Storage |
| Repaired | `Repairs.TryRepair` (at the Workshop) and a repair kit (`ItemInventory`), one per piece |
| Upgraded | `Construction.Finish` when an upgrade is done (Amount: the tier it stands at now; building it the first time raises Built) |
| PersonRanked | `ResidentTalents.Practise` when someone's job skill reaches a new worker rank (Subject: their `ResidentDefinition`; Amount: the rank, from 1 = Apprentice). Only the player's own people (`PeopleBond.IsOwn`) |
| BecameFriends | `PeopleStandings` when two of the player's own people become Friends (Subject: one; Detail: the other) |
| MarkHealed | `ResidentMarks.Heal` (talk, an ask brought, a Friend's scene; Subject: the `MarkDefinition`; Detail: whose) |
| KitGiven | `CompanionKit.Give` (Subject: the piece's `ItemDefinition`; Detail: who carries it) |
| ForayReturned | `Forays.Tick` when a foray comes home, gone well or not (no subject); counted by `ObjectiveType.CompleteForay` (Tor's Past the Ridge) |
| Custom (Story Events) | One-off moments only: `GameEventTrigger`'s Quest Event, `GameEventDefinition.Raise`, a quest's completion event and On Started/On Completed lists, story nodes, `RaidPortal` (repaired), the prologue's chapter events, and the optional Story Event fields on `Talkable`, `HomePortal`, `RescuableTraveler`, `JobDefinition` and `WardBreachDefinition`. Talking to someone, reaching a place, using a thing, rescuing someone, hiring, defending and Haven ranks are deeds above: a Quest Event made per person or place is not needed (and the shared traveller and companion prefabs used to raise one person's event for everyone). The Content Editor's "nothing raises this event" check finds raisers by `[RaisedByGame]` on the field; fields naming who or what an object is for quests carry `[QuestIdentity]` |

### Base building: clearing, construction, upgrades, renown

Safe Haven starts overgrown: brambles, fallen logs, old stumps and boulders are gathering nodes (`Data/Gathering/Overgrowth`,
Respawn Seconds 0, so they never grow back) with an `Overgrowth` beside them (dark ground that heals when cleared). They
block building until cleared; the big stumps and boulders need tier 3 tools. A ruined Storage Shed (`Construction.Starts
Ruined`) waits to be repaired (hold E with its cost at hand). Placing a building with Build Work from the build menu
(`BuildPlacer`, existing placement rules) puts up a scaffold: holding E hammers it (dust, sound, a little shake), the
model rises out of the ground, and when done it pops, raises dust and the Built game event. Upgrades are ordered from the
build menu (Manage › "Upgrade or repair"): the next `BuildingLevel` is paid and the scaffold goes up again; each level
adds generated dressing (stone plinth and lanterns, then banners and a flower box) and its bonuses, read by
`CraftingStation` (Speed, QueueLength, OutputCapacity; a resident whose job's workplace is the building adds 50%) and
`StashChest` (slots). Looks and sounds: `Resources/ConstructionSettings`. `HavenRenown` adds up renown (every standing
building and its levels, a second of a kind counts half, cleared overgrowth, residents); `HavenProgress` (added to the
Portal) celebrates each `HavenSettings` rank once and records it in `SettlementState.HavenRank`, which widens the
ward (`HomePortal.WardRadius`). (The ground round the portal starts as brown earth, and the first extraction turns it back into the moss that lies round it:
`TerrainMossBloom` on SafeHaven's Portal Bloom answers Portal Bloomed (and, loading a game past it, paints at once) by turning
Cedar Soil and Cedar Litter back into Haven Lush Moss out to 36 m, the earth's outer radius, leaving the meadow and paths
(its Paint Layer and Turn Back fields; the green Haven Mossy Ground skin it painted before 2026-11-15 is not used). The earth:
`HavenWorldGenerator.TurnMossToEarth` turns the Haven's moss paint into Cedar Soil and Cedar Litter within the recipe's
`portalEarth` radii, meadow kept, and the grass colour follows the paint; both layers are already bound by the one-pass terrain
shader, which draws a layer it hasn't bound dark.) Content is built by `AgentScripts/BuildHaven.cs`. A level can ask for other buildings (`BuildingLevel.requires`), a building for a rank (`requiredRank`); `BuildingUnlocks` answers both. Ranks can bring a settler (`HavenSettings.Rank.settler`). Beds are counted in `SettlementState.NoteBuildings` and never gate anyone. What every reached upgrade adds, where raids can't look at the scene, comes from `SettlementState.UpgradeBonus`. The Trading Post is `TradingPost` + `TradeSettings`; `WatchPostArcher` and `WardTotem` act only in a breach; `FieldCamp` and any other `ItemDefinition.placesInRaid` kit are set down by `ItemInventory` through `FieldKits` (refused at home; a kit that opens a way home, the Waystone Shard, refused in every encounter raid and kept, as the Hearth-Tree oath is; the user, 2026-12-10, answer 24). A camp's own circle keeps the night away: creatures not yet hunting that stand outside it and farther than its `seenWithin` (7 m, past every swing's reach) from someone in it notice no one there and look at what they hear there from where they stand (`FieldCamp.HidesFrom`, `MonsterTargeting.IsKeptOutByCamp`, `FieldCamp.keepsTheNightAway`); their wander spots, rounds' stops and roamers' hunts keep out of that reach (`FieldCamp.KeepsAway`/`KeptAwayFrom` in `MonsterIdleDriver`, `MonsterPatrol`, `RoamingSpawner`). One already hunting follows its prey in, one in the circle or within reach sees as ever, and a way home's circle is never hidden, lit or not (lit state is each game's own), unless that way has closed. In co-op `CoopKits` (`KitSet`, wire 41) makes each kit in every friend's game in the same place (they heal in the camp, and may leave by the shard's way home on their own game); the host tells friends who arrive later, a camp with its time burnt. See [base progression](../../../Docs/BaseProgression.md).

### Lanterns and fireflies

A lantern is an item with a `LanternDefinition` (its light, colour, flicker, hours and refill). It is worn in the Light gear
slot (`GearSlot.Light`, appended at 18, so saves keep their indices; the character screen's right column) and keeps the
light it has left as its condition (`ItemStack.LightHours`, like a waterskin's water). `PlayerLantern` hangs it from the
left hip on a short swing, lights it (L, the light key: the lantern first, else the off-hand torch), breathes its light and
glass, and burns it down in in-game hours (from the `DayNightCycle`'s clock), writing what is left back every 3 in-game
minutes. Right-clicking a lantern that isn't full with its refill in the bag refills it (`ItemInventory.Refill`); empty,
L refills it the same way. The Primitive Firefly Lantern (6 Sticks and a Firefly, by hand) is what the prologue hands out
on the road instead of a torch. Fireflies (`Fireflies`, a particle swarm per place, `FireflyProfile`) send a share of new
ones to the fires and lamps near the view (`WorldLights.Current`) and the player's lantern; `CatchableFireflies` keeps a few
real ones about at night (by lights, or near the player), pooled and moved by one Update, each an Interactable on a still
anchor ("Catch Firefly") that gives a Firefly. Content: `AgentScripts/BuildFireflyLantern.cs`.

### Fishing and the Nøkken

**Fish you can see, and their sizes (2026-11-12).** `FishInTheWater` (made by itself in every scene) keeps a few fish of the
kinds that bite there swimming under the open water round the player (`FishingSettings.PickFish`, about one to 60 square
metres, two to eight a water, 22 in all, gone past 55 m). How they swim is `FishingSettings` › Swimming (`SwimTuning`): deep
(a share of the water under them, 0.35-1.4 m), cruising in a few tail beats and a glide, turning in curves at a rate set by
size, now and then hanging still; every 16-50 s one rises a little way ahead to sip a fly at the top (a `WaterRipples` stamp,
the quiet Fish Rise sound from `Tools/Audio/fishing.py rise`) and dives again; a wader or a float landing on one makes it bolt
deeper. Each has its own copy of the landed fish's shape (`FishingLine.SharedFishMesh`), bent every frame in a wave running
from head to tail and curving into turns (only when seen and within 45 m), with Fish Material tinted by kind. The shape once
had NaN corners at the mouth (a fractional power of a sin(pi) a hair below zero), drawn as a black head on a pale body: the
"tadpoles"; `FishSizeTests.TheFishShape_HasNoBrokenCorners` guards it. A cast
`Attract`s one of those near the float, chosen by `FishSizes.BiteWillingness` (big fish are wary, less so on good bait), and
at the strike `PlayerFishing` takes that fish (`TakeBiter`) as the hooked one; with none it rolls one of the water's unseen fish.
`FishSizes` (plain rules): a length in cm from a log-normal curve (median 33 cm times the kind's Length Scale, spread 0.45:
about 80% are 20-60 cm, 1% over a metre, clamped 10-200), its weight by the cube of the length from the kind's typical
weight, and `Difficulty` (a 40 cm fish is 1; `FishFight` gets it as heft: it tires that much slower and pulls a little harder)
eased by the bait's Ease (`FishingSettings.Bait`: Grubs 0.35, Berries 0). The length goes with the fish into the bag
(`ItemStack.Size`: a stack shows its biggest, the container keeps it through every top-up, move, split and save, `SlotSaveData.size`;
the tooltip says it) and the journal keeps the biggest of each kind (`JournalRecord.NoteCatch`, `JournalSaveData.biggestFish`),
listed on the fishing page. Size is for show and the fight only: a fish feeds the same whatever it measures. Each game shows
its own fish (not shared in co-op). Tests: `FishSizeTests`.

A Fishing Rod is a weapon of kind Fishing Rod (`WeaponDefinition.TakesAttackInput`, like the bow), so `PlayerFishing`
owns the attack and guard buttons while it is held: hold to raise the rod and swing it back, let go to cast at the
cursor (the float leaves at the throw's flick; one bait from the bag, best first: Grubs from rotten logs and stumps, or
Berries), wait for the float to go under, strike, then the fight (`FishFight`, plain C#): the fish rests, warns and runs
to a side or straight out; hold attack to reel, let go to give line, lean the rod against a run with the movement keys
(`PlayerMovement.MoveKeys`); too much tension for too long snaps the line, slack lets a fresh fish throw the hook, steady
pressure tires it, and a tired fish at the bank is landed (swung out, or held up when heavy). The Fishing skill's Line
Control (`StatType.ReelZone`) stretches the line's patience and tires fish sooner. The poses are the Interaction layer's
fish states (`PlayerAnimationController.Fishing`: `FishingPose`, `FishSpeed`); the view closes in on the player and the
float (`PlayerCameraController.BeginCloseUp`); `FishingLine` draws the float, the line and the landed fish. Which fish bite
where (`WaterSurface.IsStill`: the Safe Haven tarn; rivers flow), bait, timings and the Nøkken are in
`Resources/FishingSettings`. In still water a struck bite can be the Nøkken (`NokkenEncounter`): it rises at the water's
edge, the camera closes in, it drags the player towards the deep and hurts them until Space is hammered enough (or it
wins and takes a third of their health); the first meeting raises Met The Nøkken. `FishingHud` draws it all. Content:
`AgentScripts/BuildFishing.cs`. Editor scripts that play a scene without opening it use `TemporaryPlayScene.Play`, which
clears Unity's play mode start scene again whenever Play mode ends.

### Skills

What the player gets better at by doing (design and numbers: [Skills](../../../Docs/Skills.md)). They replaced the character level and
talents on 2026-11-07. `ProficiencyDefinition` (a skill; "proficiency" in code because `SkillDefinition` is a spell, which the game now
calls an ability) holds Level Bonuses, stats that are 0 at `LevelingSettings` › Baseline Level (10, the player the game was tuned for),
At First Level at 1 (a beginner's penalties) and At Last Level at 50, and Milestones every ten levels offering two `PerkDefinition`s
(the talents' old script, GUID kept). `GameSession.Progress` (`CharacterProgress`, plain C#) owns total experience per skill (levels
follow from `LevelingSettings`), the chosen perks, unspent Insight, the altar's spell ranks, items crafted once and experience stones
touched; `SaveMapper` writes it to `SaveData.progress` and turns an old save's character experience into Insight
(`LegacyExperience`).

`ExperienceTracker` (a game system) turns practice into experience: `Practise(skill, tier, amount)` scales by `LevelingSettings.Multiplier`
(less below the skill's tier band, x1.5 on a raid) and keeps fractions; a node gathered trains the skill whose Gather Tool it needs
(`ResourceSource.Harvested` now carries the node); everything that isn't practice (quests, raids, first crafts, buildings, catches,
exploration, rune books, stones, `GrantInsight`) is Insight, put into a skill in the window. `PlayerTraining` (added by `Player`) reports
the player's own practice: weapon swings (`HitTechnique.Melee`), arrows (`Shot`) and spells (`Spell`) that hurt monsters, for Melee,
Archery and Runecraft; parries and perfect dodges for Melee; every spell cast for Runecraft; ambushes
(`MonsterAI.LastHitAmbushed`), sneaking within a monster's sight, `MonsterAI.LostTrackOfPlayer` and silent lock pins
(`PlayerLockpicking.PinPressed`) for Sneaking; per-monster limits live as long as the player object. `PlayerProficiencies` (on the
player prefab, once `PlayerTalents`) turns levels and perks into `StatModifier`s, again only when a level or perk changes. The skill stats
are read by `PlayerGathering` (Chop/Mine Speed and Sweet Spot; Forage Speed for the sickle and picking by hand), `ResourceSource`
(Chop/Mine/Forage Yield), `PlayerFishing` (Reel Zone; a catch trains Fishing), `PlayerArchery` (Arrow Damage, Draw Speed),
`PlayerSkills` (Spell Damage and Stamina Cost), `ArrowProjectile` (Ambush Damage), `PlayerCombat.Strike` (Melee
Damage, Ambush Damage) and `CostOf` (Melee Stamina Cost), `PlayerGuard` (Block Stamina Cost), `PlayerNoise` and `PlayerStealth`
(Sneak Noise and Visibility) and `PlayerLockpicking` (Lockpick Zone). `GearBalance` counts the Melee skill expected at each raid tier
(`LevelingSettings.ExpectedLevel`), and the raid planner shows the best fighting skill against it. `PlaytestLogger` writes
`SkillLevel` and `InsightSpent` rows; `PlaytestLog.SkillPace` and the Systems Editor's Skills page (`Editor/Systems/SkillsPage`)
measure the pace from them. `CoopLessons` (an `ICoopPart`) shares a quarter of each player's practice with friends nearby
(`ExperienceTracker.Practised`, `LearnByWatching`). `RecipeDefinition.RequiredSkill` gates a few special crafts; `ItemStack.Maker`
signs a better make; `TradeSettings.CoinsFor` prices it at the Trading Post; `LevelingSettings` gives the total level a title and
`HavenRenown` a share of renown. Residents learn too: `SettlementSystem` counts a worker's crafts (`ResidentRecord.WorkDone`) for
their rank (`SettlementSettings.RankFor`), which `CraftingStation` adds to its speed (`SettlementState.WorkerSpeed`) and which may
put an extra in the output slot; `JobDefinition.Teaches` is the skill `ResidentNpc` offers a lesson in (`ExperienceTracker.TakeLesson`,
once between raids: `TaughtSinceRaid`, cleared by `RecordExtraction`). A perk may teach a technique (`PerkDefinition.Technique`, `PerkTechnique`): `Techniques.Has` is asked by the system it changes
(gathering, fishing, `CraftedWork`, `PlayerBoons`, `PlayerEating`, `BuildingRepairs`, `Construction`, `PlayerArchery`, `PlayerSkills`,
`PlayerCombat`, `PlayerStealth`), and `PlayerTechniques` (added by `Player`) carries out the ones that answer events (Riposte,
Second Wind, Soul Siphon, Pinning Shot, Sweep via `ResourceNode.GatherBy`, Forager's Haste); numbers in `TechniqueSettings`.
Sneaking's (2026-12-01, Docs/Skills.md): Backstabber and Headshot are judged with the blow in `PlayerBlows.FromTheShadows` (its `ranged`
flag); Thrill of the Kill, Blood Crazed, Chain Ambush, Ghost of the Woods, Vanish and Shadowrun (asked by `PlayerDodge`) are
`PlayerSneakTechniques` (added by `PlayerStealth`). A milestone with one perk is given, not chosen (`CharacterProgress.IsGiven`,
`GrantGiven` on reaching it, after a reset and a load); a perk can teach a bar skill (`PerkDefinition.GrantsSkill`). Mistborn's mist
is `PlayerStealth.Cloak` (visibility 0; `SeenBy`/`HiddenFrom`/`StrikesUnseen` for `MonsterSenses` and `MonsterAI.IsUnawareOf`;
keen eyes are `MonsterAI.KeenEyed`), cast only where `MistCover.Shelters`; a friend's mist travels as a visibility byte of 0
(`PlayerLookState`, `FriendHitbox.IsCloaked`); its look is `MistShroud` (a small Mist Volume, `TechniqueSettings` › Mist Aura).
From Melee 30 Weapon Arts have their weapon kind's flourish (`Techniques.HasFlourish`/`FlourishOf`, read by `PlayerCombat.Swings` for
damage and poise and by `PlayerTechniques` for Flurry's Focus refund and Pin's roots). Perks are chosen again for free beside the Portal. Feedback: `UIMotion` (UI) runs small unscaled motions (punch, pop, shake, flash,
fade, spark bursts) on one hidden runner; `UIPress` (added to every painted button by `UIRole`) lifts and sinks buttons;
`ExperienceHud` pops the level and milestone banner on override-sorted canvases above windows; `CraftFeedback` shows what
`CraftedWork.Made` announces (`ExperienceHud` also flies practice motes into the bar, `ExperienceTracker.SinceLastRaid` tells the
planner what the stretch at home came to, `Techniques.FirstUsed` pops a technique's banner once); sounds are `AudioSettingsDefinition` › Milestone, Perk Chosen, Insight, Craft Fine/Masterwork/Queued. To add a skill: create one (Create > Safe Haven >
Progression > Skill) with a unique id, its Training and (for gathering) Gather Tool or (for crafting) Crafts, level bonuses and
milestones, add it to LevelingSettings' Skills, and report its practice to `ExperienceTracker.Practise`.

Crafting skills: `CraftedWork` (Crafting) sorts what a recipe makes into `CraftedGoods` (weapons, tools, arrows, armour, meals, tonics,
materials; catches at the Dock, which train Fishing; nothing at the Farm Plot, Beehive or portal) and turns out gear as its maker would: quality rolled from Weaponcraft or
Armorcraft Quality (`ItemQuality` on `ItemStack`, saved in `SlotSaveData.quality`, shared by `StashShare`, worth part of an empowering
in `GearPower.QualityBonuses` and `GearScore`) and the condition it starts in (Finish). `PlayerCrafting.TryCraft` and
`StationCrafting.Collect` give gear through it (`ItemInventory.GiveMade`); `ExperienceTracker.PractiseCraft(recipe)` is called by hand
crafts and by `SettlementSystem` for the player's own station orders (not workers'), which may also put an extra portion in the output
slot (`StationQueue.AddExtra`). `PlayerEating` stretches meals and tonics by Meal and Tonic Duration, `Construction` hammers faster by
Build Speed. `ExperienceTracker.Boost` multiplies all practice by the skill's mentor building's tiers above I
(`ProficiencyDefinition.Mentor`, `LevelingSettings.MentorBonus`) and the player's Experience Gain (in `HavenSettings` › Rested Bonuses
and the Sauna's boon). Crafting orders are `HavenRequestDefinition`s with a Quality: `CanAsk` waits for the making skill's From Level,
`HavenRequestSettings.Choose` lets one stand at a time, `HavenRequestBoard` counts and takes pieces of at least that make
(`ItemContainer.Count/Remove(item, least)`) and pays a lesson (`ExperienceTracker.Teach`, in full) and renown
(`SettlementState.OrderRenown`, saved, a part of `HavenRenown`). `PlaytestLogger` writes per-minute `SkillXp` rows that
`PlaytestLog.SkillRate` and the Skills page turn into experience per hour. Content: `AgentScripts/BuildProficiencies.cs`,
`BuildHavenRequests.cs` (orders), `BuildDock.cs` (the Dock and the Fisher).

### Trade: traders, barter and standing (2026-11-28)

Research and numbers: [Docs/TradeResearch_2026-11-28.md](../../../Docs/TradeResearch_2026-11-28.md) (RimWorld, Tarkov, Dwarf
Fortress, Valheim, Slime Rancher, Project Gorgon). Data: `TraderDefinition` assets in `Data/Trade` (Pedlar, Tinker, HiddenFolk:
visits, what they buy and refuse, stock entries by Smithy and standing tier, wants, asks), listed in `Resources/TradeSettings`
(the coin, standing tiers and their sell/buy shares, quality and wear, flooding, haggling). Runtime state: `TradeState` on
`SettlementState.Trade` (standing, what each was sold, ask, the visit's stock, wants, haggle, pack taken; saved as
`SettlementSaveData.traders` by SaveMapper, round trip in `TradeTests.TheTraders_SurviveASave`).

- `MissingWords` (data in `HomecomingSettings`): a word on the homecoming card of someone still out there, once each, after a quest or after
  raids where their rescue could not be found. Counted and remembered as marks in the journal. The portal offers the next talk in the same
  visit (`HomePortal.TryFindOffer`): a quest the story gives there, whose prerequisites are done and whose moment is untold.
- `Caravans` rolls each homecoming's visits once (seeded by the homecoming, so a reload brings the same traders); the
  `TradingPost` component does it while the post stands and says who came. A visit lasts until the next raid survived.
  `RecordExtraction` makes the traders forget a share of what they were sold (`TradeState.AfterRaid`).
- `TradeRules` prices: sell = worth (Value × make × wear, valuables ×1.8) × standing share × wanted × flooded × haggle; buy =
  Value × standing share, never below `SellCeiling` × margin (the most any trader could pay), so trade is no money loop
  (`TradeTests.NothingBought_SellsBackAtAGain_ToAnyone_AtAnyStanding` checks every stock item against every trader).
- `TradeDeal` is one barter: goods of the Haven (bag and stash, stackables by kind, gear by slot), the trader's lines, the
  balance in coin (`Weigh`), and `Make`, which checks everything again and changes nothing when it fails. `TradeFavours`:
  the haggle (once a visit) and asks (`Answer`). The raid planner shows the traders' asks beside the Haven's.
- `TradeWindow` (`UIWindowId.Trade`, Hearthline kit, opened from the post's menu; the horse trade stays on that menu).
  `PlaytestLog.Trade` rows: deals, haggles, asks.

## Lifetimes

| Lives... | Examples | Created by |
|---|---|---|
| For the whole run | `AudioManager`, `QuestManager`, `CombatFeedback`, `SettlementSystem` | `GameSystems` (automatically; no scene setup) |
| For the current game | stash, world state, quest log, settlement (`SettlementState`), active raid | `GameSession` (cleared by New Game, replaced by Load) |
| For one scene | player, `RaidDirector`, `WardBreachDirector`, HUDs, monsters | the scene |
| Forever, as authored data | items, monsters, quests, sounds, raids, residents, jobs | ScriptableObject assets, edited in the Content Editor |
| Forever, as rules | survival, durability, settlement and rarity settings | Settings assets in `Resources`, edited in the Systems Editor |
| On disk | save files | `SaveGameService` → `SaveStorage` |
| As preferences | everything on the Options screen: `GameOptions`, volumes (`AudioManager`), camera style and per-situation overrides (`CameraPreferences`), the window (`DisplayOptions`), key bindings (`InputRebinds`) | `PlayerPrefs` |

Persistent systems implement `IGameSystem.OnSceneEntered`, which `GameSystems` calls once per scene after the scene's
objects have woken up. Use that instead of `SceneManager.sceneLoaded` (it also covers the editor's "no scene reload"
play mode). Use `SceneLoader.Load` for gameplay scene changes so saveable objects are recorded first.

## Conventions: reaching a system, and keeping classes to one job

**Reaching a system.** Every scene or game singleton is reached the same way: `public static X Current { get; private
set; }`, set when it wakes or is enabled, cleared when it goes (only if it is still the current one), and reset by a
`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` hook, because domain reload is off.
No system is reached through an `Instance` (a private copy made on first use, as `BloodEffects` and `PrefabPool`
keep, is their own business). Settings assets are `XSettings.Current` too. A static list, set or table is cleared by
the same hook (by name: `ConventionTests` reads the hook, and the methods it calls, for `Current = null` and each
`.Clear()`; `MeshSurface` keeps its edit-mode registry and is the one listed exception); a static event isn't (Editor tools listen to some and wouldn't subscribe again), so whatever subscribes
to one in the game unsubscribes. `ConventionTests` checks all of these. `Player.Current` is the local player; in co-op a
friend is a puppet, so code acting for whoever did something uses the object it was given (the `user` of an
interaction, a hit's `Source`) rather than `Player.Current`.

- A MonoBehaviour reads `X.Current` where it needs it, or keeps it from `OnEnable` when it subscribes to its events.
- A plain C# part is given what it needs in its constructor (`new RaidCompanions(raid)`, `new ConstructionLook(this,
  building)`) and reads nothing global it could be given.
- Where a lower system must not know a higher one, it asks through an interface: `IRaidCreatureSource`
  (`CreatureSource.Remote`, so AI doesn't know co-op), `IBuildArea` (so `BuildPlacer` knows neither the Haven nor the
  prologue), `IQuestTarget` and `IQuestPerson` (so quests don't know who people are).

**A class that grows a second job** gives it to a class of its own, usually plain C# owned by the component. Callers use
that part directly (`director.Creatures.Wake(...)`, `director.Companions.Companion`), not forwarding methods.

| Owner | Its parts |
|---|---|
| `RaidDirector` (the raid's life: clock, stages, ending) | `RaidCreatures` (strength, hunting, alarms), `RaidCompanions` (who came along, the lost one), `RaidLostOnes` (one of the Lost walking the raid) |
| `Construction` (level, work, payment, saving) | `ConstructionLook` (rising, scaffold, dressing, dust), `ConstructionUpgradeOffer` |
| `HomePortal` (the ward and the voice) | `HomePortalMenu` (what using it offers) |
| `PlayerCombat` (the swing state machine) | `MeleeTargeting` (aim assist, what can be finished), `PlayerCombatMode` (Combat and Exploration) |
| `RaidPreparationWindow` (the planner's view) | `RaidPlan` (the choices, their rules and launching) |
| `PlayerFishing` (casting, biting, reeling) | `FishingLine` (the float and the line) |
| `PrologueDirector` (the chapters) | `PrologueBuildArea` (where the campfire may go) |

**A state machine** whose behaviour all reads and writes the same state stays one class and is split into partial files
by concern: `X.cs` holds the state (fields, properties, events) and the lifecycle; each `X.Concern.cs` holds behaviour,
and its summary ends "Part of X, in its own file". `MonsterAI` (Awareness, Investigation, Targets, Fighting, Home,
Reactions, Backstabs, Remote, Gizmos), `PlayerCombat` (Input, Swings, Arts, Finishers, Reactions), `PlayerAnimationController`
(Locomotion, Combat, Work, Debug), `RaidPreparationWindow` (Briefing, Preparation, Building), `BuildPlacer` (Spots,
Lines) and `RaidLayoutPlanner` (Rooms, Sites, Ground, Cliffs, Regions, Routes, Height, Rivers, Landmarks, each with its own tuning
constants; the map's data is `RaidLayoutPlan`), `RaidLayoutField` (Levels, Ravines, Rivers, Ground), `RaidMapGenerator` (Points, Scenery, Water, Reach) and `HavenWorldPlan` (Ground, Water, Paths, Woodland, Rock, Resources, AlongTheWay). A raid map step draws random numbers in a fixed order: moving code
between parts changes nothing, but reordering draws within a step changes every map a seed makes.

**Files and serialized types.** A MonoBehaviour or ScriptableObject stays in the file named after it (moving it
changes its script GUID and breaks every reference); partial files beside it are free. Plain `[Serializable]` types
kept by `[SerializeReference]` (story nodes, raid outcomes) are found by class name, so they may move between files, but
renaming one needs `[MovedFrom]`. Story nodes live in one file per graph menu category (`Story/StoryTriggers.cs`,
`StoryTalkNodes.cs`, `StoryFlowNodes.cs`, `StoryQuestNodes.cs`, `StoryWorldNodes.cs`, `StoryCameraSoundNodes.cs`).

**Guards: a choke point, and a test that fails until a new case declares itself** (Docs/BugPatterns.md, after the 2026-11-16
reviews). When adding something, go through these, and the tests say when one is missed:
- Saved state: a new field of SettlementState, QuestLog, CharacterProgress or an ISaveable's state comes back from a save or says
  `[NotSaved("why")]` (`SaveCoverageTests`).
- Co-op messages: a struct (`INetworkSerializable`) written whole; never `WriteValueSafe` field by field (`CoopMessageTests`).
- A creature's component: `[OnAFriendsCopy(CopyRule..., "how")]`; one the host decides is an `ICopyAware` (`CopyRuleTests`).
- Something answering an Interactable: `[InAFriendsHaven(HavenUse..., "how")]`; HostOnly is refused by Interactable
  (`InteractionRuleTests`). A quest objective type: its co-op rule (`QuestObjective.TypesWithACoopRule`).
- A player activity (building, fishing, working...): an `IPlayerActivity` registered with `PlayerInterrupts`, ending on death and
  on what it says; it never listens to the player's death, a pause or a flinch itself (`PlayerInterruptsTests`).
- A player's blow from the shadows: `PlayerBlows` (`ConventionTests`).
- A serialized `-1` placeholder: read through a nullable or its rule, never handed out raw (`ConventionTests`).
- Something coming to the player: its `ArrivalCause`; what counts arrivals asks `ArrivalCauses.IsNewlyHad` (`QuestCoopTests`).
- The settlement: `GameSession.Here` to read the Haven one stands in, `GameSession.Home` to change one's own; never the old
  `GameSession.Settlement` (`ConventionTests`).
- Where the player is: ask `Place` (`OnRaid`, `InRaidScene`, `RaidRunning`, `RaidDecided`, `AtHome`, `InFriendsHaven`,
  `FollowingAHost`, `InAHaven`, `StashUsable`), or add a meaning there; a line putting two of its parts together
  (`GameSession.ActiveRaid`, `RaidDirector.Current`, `HavenVisit.IsVisiting`, `HavenVisit.MayUseStash`, `HomePortal.Current`)
  fails unless it is listed with its reason (`SharedStateTests`).
- The player's controls: held in an owner's name, `PlayerControl.Hold(player, this)` / `Release` / `Set`; they come back when
  nobody holds them, and a destroyed holder lets go. Never `PlayerInputHandler.enabled = ...` (`SharedStateTests`).
- A stack: copied from itself (`stack.WithCount(n)`, `WithSize`, `WithDurability`...), never re-made from its item
  (`new ItemStack(stack.Item, ...)` dropped its inscription and size) (`SharedStateTests`).
- The Player map's keys: switched only by `GameInput.SetPlayerKeys`; a hold keeps a few with `PlayerControl.Kept`, a suspension its own
  key with `SuspendGameplay(owner, keep)` (`SharedStateTests`).
- A save slot: `SaveMapper.SlotOf(stack)` or `slot.With(slot, count)`, never field by field (`SharedStateTests`).
- A scene load that can fail: `SceneLoader.Load(scene, caption, ifItFails)`, one cleanup for a refusal and a later break-off
  (`SharedStateTests`).
- A text field: `KitSearchGuard.On(field)` (or a suspension of its own) (`SharedStateTests`).
- An item given: `ItemInventory.Give(item, n, cause)` has no default cause; say why it came (the compiler asks).
- "Near the player" on a raid: `RaidPlayers` (friends too). Anything every game works out from the seed never depends on positions.
- One's own values (pocket, journal, quests about one's stash) read `GameSession.Home`, not `Here`.
- Something of the game being played kept in a static (it outlives a scene, and quitting to the menu doesn't reset it): forgotten in
  a `public static void ForgetGame()` that `GameSession.Reset` calls, or the next game started or loaded in one sitting keeps it
  (`SharedStateTests`; `QuitToMenuLiveTests` plays the way out).
- A Play-mode test that fails on errors listens through `LiveTestErrors` (every thread: the renderer logs from its jobs).
- A lease (invulnerability, a hold, a speed) owned by a static class or a moment: a `LeaseKey` with a name, never `new object()`, so
  LeaseWatch's Stuck rows say what held it (`SharedStateTests`).
- Time away (home while on a raid): stamped with `DayNightCycle.AwayStamp` beside `DayNightCycle.Run`, read back with
  `SecondsAwaySince`; game time, never a saved state's own clock (`SharedStateTests`).

## Scene changes, raid results and raid layouts

- **What the loading screen shows:** `SceneTransitionSettings` › Destinations gives a scene its own picture and tips (`Art/UI/Loading`; `AgentScripts/BuildLoadingScreens.cs`); what a destination leaves empty comes from the general ones. Keys in tips follow a rebind.
- **Async transitions:** `SceneLoader.Load(scene, caption)` → `SceneTransition` fades to a loading screen, records saveable
  objects, loads the scene with `LoadSceneAsync` (activation held until the bar is full and a minimum time has passed),
  then runs every `ISceneSetup` in the new scene (by `SetupOrder`, spread over frames) *after Awake and before Start*,
  and only then fades in and raises `SceneTransition.SceneReady`. Gameplay that must wait for the screen to be visible
  (the raid clock) uses `SceneTransition.WhenReady(callback)`. The first scene in play mode gets the same setup pass.
  Look and timing: `Resources/SceneTransitionSettings` (Systems Editor > Raids & Portal).
- **Results screen:** a raid ends → `RaidDirector` loads the small `RaidResults` scene → `RaidResultsScreen` takes the
  `RaidReport` from `GameSession`, shows artwork (per raid on `RaidDefinition` › Results Screen, else the screen's
  defaults) and the haul, and `SceneTransition.Preload`s Safe Haven while the player reads. Continue activates it.
  Player state and the arrival point stay in `GameSession` across the extra scene. `RaidSummaryWindow` is only the
  fallback when `RaidResults` isn't in Build Settings.
  - **Layout (UX pass of 2026-11-26):** built in code by `RaidResultsScreen.BuildLayout`.
    - A haul panel at the top left holds the status word, the raid and time, the haul as pictures (`RaidReportCards`; on a fall, what was kept comes before what was lost), what was learned and the companion.
    - On the right, `RaidReportFacts` rows are drawn by `KitFactList`: a picture or icon, a title, at most one line, grouped into What happened, To see to at home and On the way. Events show their own paintings (`RaidReportFacts.EventPicture`).
    - The button and the playtest card sit at the bottom right. The panels fade in one after the other.
    - It lays out again when the screen size changes. `RaidReportText.Describe` is no longer shown there. Tests: `RaidResultsLayoutTests1126`.
- **Raid layouts:** each raid has a per-raid `RaidSession.Seed`. `RaidGenerator` (an `ISceneSetup` on "Raid Layout") gives
  every `SpawnGroup` its own seed from that seed and the group's path, so editing one group never reshuffles another.
  A group fills *min–max of its hand-placed points* (child transforms) with prefabs rolled from a `SpawnTable`
  (weights, per-group caps, guaranteed minimums so quest resources always exist). Fixed story objects and extraction
  points are ordinary scene objects outside "Raid Layout". Add a point: duplicate a "Point NN" child. Add variety:
  add an entry to the table (`Data/Raids/SpawnTables`). Same seed = same layout (`RaidGenerator.fixedSeed` for testing).
- **Spawn lists (what spawns lives on the raid, the scene only supplies points):** `RaidDefinition.spawnLists` holds
  `RaidSpawnList`s, each with a category (Enemies / Resources / Loot & Events / Escalation, only for the editor tabs),
  the names of the scene's Spawn Groups whose points it may fill, a min–max count over *all* those points, entry band,
  separation, trigger/stage/hunt, and entries (prefab, share % — kept at 100 by `SetShare`/`Normalize` — min, max).
  `RaidGenerator.BindLists` binds each named group to one list (first list wins; a group serves one list) and fills the
  list once from `SeedFor(seed, "List:" + name)`. Groups no list names still roll their own `SpawnTable` (legacy path).
- **Spawn rules:** `RaidDefinition` carries `enemyDensity` (× `RaidGlobalSettings.GlobalEnemyDensity`; multiplies
  min/max of *enemy* lists/groups only, i.e. whose prefabs all carry a `MonsterAI`) and optional own `near/farDistance`
  (`overrideBands`, else the global ones). `RaidGenerator.Rules` builds a `SpawnRules` from them, measured from the
  turned `RaidMap.PlayerStart`; an `entryBand` (Any/Near/Middle/Far) limits a list to points at that distance. Counts
  are capped by the points in band. `SpawnGroup.Plan` rolls a layout without placing it (same draws as spawning).
- **Global raid rules:** `Resources/RaidGlobalSettings` (Systems Editor > Raids & Portal > Global Rules): sleep/wake
  distances, default near/far bands, global enemy density, max creatures alive.
- **Raid systems:** `RaidDefinition.systems` is a `[SerializeReference] List<RaidSystem>`; each system (subclass of
  `RaidSystem`: `DisplayName`, `Description`, `enabled`, `Install(RaidDirector)`) is added per raid in Systems Editor >
  Raids & Portal > Raid Systems (the "+ Add System" menu lists every non-abstract `RaidSystem` type). `RaidDirector`
  installs the enabled ones when the raid starts. New system = new `RaidSystem` subclass with a parameterless
  constructor; no editor code needed. `RoamingSpawnsSystem` wraps the roaming spawns below.
- **Roaming spawns** (on top of the seeded camps): Raid Systems › Roaming Spawns (`RoamingSpawnSettings`: table, first
  delay, interval, alive cap = base + per stage + per alarm (× enemy density, ≤ max), total budget, min/max distance,
  despawn distance, camp clearance, hunt spread). `RoamingSpawner` (auto-added by `RaidDirector`) places a roamer out of
  sight in a ring around the player, grounded by a downward raycast, on the NavMesh, away from other creatures and only
  with a complete path to the player. It walks (`MonsterAI.Roam`) to a reachable spot near the player, attacking what it
  notices; idle roamers re-hunt each interval. Roamers that lose the player (idle, beyond despawn distance, unseen) are
  removed and refunded to the budget. Empty table or alive cap 0 disables it.
- **Sleep:** `CreatureSleep` (auto-added by `RaidDirector`) disables AI, animation driver, Animator and NavMeshAgent of
  idle, non-roaming creatures beyond 85 m and wakes them within 70 m or when hit (the attacker is engaged). Creatures
  are not pooled (low spawn rate, lots of state to reset); see "Pooling".

## The Lost: named hunters who grow (2026-11-17)

A nemesis system. The Lost are settlers the mist took and forgot so completely that nothing is left of them but a hunger for the flame,
and so for its Keeper (the player). Each character has a few (`CharacterProgress.LostOnes`, a `LostOneRoster` of `LostOneRecord`s,
saved in `ProgressSaveData.lostOnes`; older saves load with none). Tuning, names and every line said: `Resources/LostOneSettings`
(`LostOneSettings`, Systems Editor › World › The Lost). The rules are plain C# in `LostOneRules` (tested in `LostOneTests`).

- **Rising:** once the story gate (Story Gate: The Weakening Ward, completed) is met and the Haven has enough successful extractions,
  each raid's end (a homecoming, `RaidLostOnes.Settle`) fills the roster to its size. A new one is born from the roster's seed and its
  number: a given name none of the Lost has had, an epithet and a past life ("once the Haven's smith"), rank 1 and its first traits
  (elite affixes from Settings › Traits usable at its rank as a tier, kept by asset name). One laid to rest holds its place open for
  Homecomings Before A New One.
- **Walking a raid:** `RaidLostOnes.ForRun(raid, seed, tier)` picks one walking (higher ranks likelier) and rolls the tier's chance (more
  for a higher rank), from `RaidLayout.SeedFor(seed, "The Lost")`: the briefing (`RaidPreparationWindow.Briefing`) and the raid
  (`RaidDirector.BeginRaid` → `RaidLostOnes.Summon`, after the elites) get the same answer. Never in a boss encounter or the prologue,
  never two, never when following the host. The briefing names it only once it has been met.
- **In the raid:** its body is a `MonsterDefinition` from Settings › Body Grades for its rank (cloth, leather, mail), the same place in
  each grade's list for the same Lost One (from its id), else the Fallback Body (the Draug). It appears out of sight 60–120 m from the
  start, strengthened as the raid's creatures are, made an elite with its traits (`EliteCreature.Make`), then by its scars (and its rank
  only with Ranks Add Health on) (`EliteCreature.Strengthen`, folded into the elite's shares so they multiply), its own health held to
  Most Own Health (x2.5) of its body's before the raid's scaling (`LostOneRules.OwnHealth`, worked out each time, so old saves are
  held to it too; the user, 2026-12-10: no damage sponges). A rank adds moves instead: Move Tiers Per Rank sets `MonsterAI.MoveTierBonus`,
  so it knows its body's actions, combos, guard and whiff punishes of a raid that many tiers higher (`MonsterAttacks.KnownTier`; the
  pressure budget stays the raid's). That alone adds nothing where the raid's tier already reaches all its body learns, so each rank
  also teaches a move at every tier (Moves By Rank, cumulative: II holds its swing, III sidesteps arrows, IV strings its blows, V guards
  early), set as `MonsterAI.Learned` (`LostOneRules.MovesLearned` → `LearnedMoves`: floors on hold and combo chance, arrow dodge, fewer
  light blows to guard, read by the same rules that roll, book and warn: `MonsterAttacks.ComboChance`/`HoldChance`/`MayHold`,
  `MonsterAI.GuardNeeds`/`ArrowDodgeChance`). A friend's copy is given the same, only so its warnings wait out a hold. The journal tells
  them under How it fights. `CreatureRepertoire.Of` lists what a creature can do at a tier by those rules; `LostOneTests` requires every
  rank to know more than the rank below in every body at every tier. It walks under its own name (`EliteCreature.Rename`; the label
  shows its traits in their colours once seen through, "?" until then). `LostOne` (on the creature) catches the scent after a while,
  then turns towards the player every few seconds (`MonsterAI.Roam` to a point near them) whenever it isn't already on them; it hunts
  only the player (`PlayerOnly`) and never sleeps (`KeepAwake`).
- **What becomes of it:** met (it set on the player, or a blow passed between them) it is in the journal. Wounded below Flee Below
  (once a raid, never at the highest rank, and at most Most Escapes (2) times in its life: `LostOneRules.FightsToTheEnd`, told as its
  last escape is used and in the journal) it runs, unhurt, and the mist takes it (`Vanish`, no loot): an escape (it comes back with a
  scar, +health) and one of its traits learned. Laid to rest, it drops what it carried as `DroppedItem`s where it fell (carried out like
  any find), pays its rest's Cursed Essence and Insight on top of the elite's loot, and every trait is known. If it kills the player
  (the blow, or the last blow before bleeding out in co-op), the raid's end raises it a rank, gives it the traits its rank has room for,
  and it keeps the most valuable stacks the death took (`LostOneRules.TakenStacks`: held at the end, less what comes home; wear and
  essence work kept). Each of these is a line in the raid's report and journal (`RaidSession.RecordEvent`).
- **Journal:** the "The Lost" tab (`LostOneJournal`), shown once one has been met: walking and laid to rest, rank, what has been seen
  through, what it carries, what has passed between you, its epitaph.
- **Co-op:** the host's game decides and spawns; `LostOne` is HostOnly. Friends' copies get its rank and name packed before the
  affixes in `CreatureSpawn.Affixes` (`LostOne.Pack`: "~3~Halvard Hollow-Eyed|Frenzied", wire format 31) and are made the same elite,
  as hard-hitting as its rank, under its name (`CreaturePuppets.MakeElite`). Each character's Lost are their own: a friend's death to
  it changes no roster, and a friend's raid end only brings their own homecoming.

## God rays over raid places (2026-12-01)

The user replaced the solid coloured beams over ways home and event sites with god rays (their `Beam` / beacon `Cylinder`
meshes and the old point lights are gone from every prefab; `SiteLightTests.TheSolidBeamsStayGone`). `SiteLight` is added by
`ExtractionPoint.Start` and `RaidEventSite.Bind` and builds, from `Resources/SiteLightSettings`:

- **Colour by kind** (`SiteLightKind`): way home warm yellow-white, rescue teal, find pale gold, legend silver, danger ember
  (`RaidEventSite.LightKindOf`). **Strength** is asked each frame: a way home faint before it opens, louder as the clock runs
  down (`ExtractionPoint.SiteLightCall`), out once done; a site faint until found, out once resolved.
- **The pool:** a spot light 26 m up through a dappled cookie, a darker decal ring round it, slow motes.
- **The beam:** an additive cone (`Shaders/GodRays.shader`) leaning 35° toward the camera like low sunlight. It is clear over
  the place (fades in above Clear Above). It is drawn by `AtmosphereFeature`'s God Rays pass *after* the fog composite: anything
  see-through drawn the usual way lies under the fog, and the beams were lost in the Misty Woods' mist.
- **The air:** the spot is an `AtmosphereLight` shaft (cone only, its glow ending 4 m over the place) and clears fog and ground
  mist round the place (`SetShaftClearing`, centred `ClearingDepth` down the shaft; the user: "thin out the mist almost
  completely on the object itself"). An ordinary spot light still clears nothing. The fog picks its 8 lights by where a shaft
  lands (`RankPosition`) and skips lights that do nothing, or torches crowd the shafts out.
- **Near and far:** beam and shaft are full from 24 m and drop to 30% within 8 m, so up close the place shows, not a glare (the
  user: "too strong, making it hard to see the object").
- **Off the screen:** the gameplay view shows only ~±14 m sideways and 12-20 m ahead (pitch 50°, 14-28 m away), and a vertical
  beam always leans out of a view from above, so a place off the screen glows in its colour at the screen's edge toward it
  (`SiteEdgeGlow`, under the HUD, out past Edge Glow Reach).
- **Subtle by design** (the user: "more subtle hints that there is something there", not "God pointing a giant flash light"):
  a Look's Intensity is the light *on the ground* (the spot is set to Intensity × Height², punctual lights fall off with the
  square), the beam is wispy and drops to 30% seen from level (the action camera), and fades out within 10 m of the camera.
- **Rumours stay rough:** an unfound rumour place is dark (Unfound 0), and once found it stays lit (`RaidEventSite.LightFor`).
  Site spots never take a fire's shadow slot (`LightShadowBudget.Counts`), and their mist patch shows only from afar, so it
  doesn't crowd out the 8 fog areas near the player.

## Raid events: warnings, sites and choices

GDD §9.3. A raid opts in with the **Raid Events** system (`RaidEventsSystem`, Systems Editor › Raids & Portal › Raid Systems):
a pool of `RaidEventDefinition`s, first delay, interval, a budget per raid and a limit on open sites (§9.4).

- **Timing:** `RaidEventDirector` (added by the system) picks with `RaidEventPicker` (plain C#, tested): an event that may
  happen now (`CanHappen`: earliest second, least time left, minimum stage) and hasn't happened this raid, weighted, from a
  random stream of the raid's seed. Windows are in seconds, so they hold for any raid length.
- **Place:** `RaidSpots.TryFindSpot` finds ground out of sight with a path to the player. An event without a site prefab
  happens around the player at once (the Oskorei).
- **Warning and finding it:** the warning goes to the message feed, and `RaidHudView` lists open sites under the exits with
  distance and which way they lie as the player sees it. Sites and ways home carry god rays (see "God rays over raid places").
- **Choices:** `RaidEventSite` opens them in the `ActionMenuWindow`. The clock keeps running while the player thinks. A choice
  has a label, a plainly stated price, an item cost, a result line and `RaidEventOutcome`s. Walking away leaves the site open.
- **Outcomes** (`[SerializeReference]`, `RaidEventOutcomes.cs`): Give Loot, Heal or Wound (a wound never kills), Change Raid Time
  (`RaidSession.AddTime`; it can't end the raid on the spot), Give Boon or Curse, Apply Status, Spawn Creatures, Make Noise,
  Reveal Map, Tell the Player, Chance (two lists). `RaidEventOutcomeDrawer` gives the lists their kind menu.
- **Report:** `RaidSession.EventLog` reaches the raid summary ("On the way"), and each event raises `GameEventKind.RaidEvent`
  for the playtest log.

- **What is at stake (2026-11-26, Docs/RaidEventsPlan_2026-11-26.md):** `RaidEventDefinition` › Stakes (loot, danger, time) is told in words with the open site's alert. `EventReached` and `EventSkipped` playtest rows say whether players went and chose.
- **Choices that need something:** `RaidEventChoice` › Requires (`ChoiceRequirements.cs`: Skill At Least, Carries Item, Companion Along, Hour Is, Knows Mark; kind menu in the Content Editor). An unmet choice shows greyed with its reason and can't be taken.
- **Tasks at the site:** `DefendOutcome` puts a `DefendTask` on the site (hold its ring for N seconds; Each Wave's outcomes at the start and every Wave Every held; On Held's once). `CarryOutcome` puts a `CarriedBurden` prefab in the player's hands (slower, heard, set down by attack, dodge, bash, skill, guard, swimming or death, picked up with Use; On Delivered's outcomes in an open exit's circle). Both are `RaidEventTask`s and show a line on the raid HUD under the companions. `RaidEventContext.Site` is the event's site.
- **Memory across raids:**
  - `SetMarkOutcome` writes a mark into the save, as a journal noticed flag.
  - `RaidEventDefinition` › Needs Mark / Blocked By Mark make follow-ups. Every choice of a follow-up sets its blocker.
  - The needed mark is checked against the save as the raid began (`RaidEventDirector.TakeStock`), so a follow-up comes in a later raid.
  - Once Per Save makes legends. `RaidEventSite` notes `OnceMark` when the player reaches the site.
  - `RaidEventPicker` and `RaidForecast` skip what `AllowedBy` refuses; the forecast is checked with `RaidEventDirector.SaveHasMark`.
  - `CalmForestOutcome` calls `ForestAnnoyance.Calm`.
- **State and the kind of day:**
  - `RaidEventDefinition` › More Likely When (`RaidEventState`: bag mostly full, forest angry, fell last raid, night) multiplies the weight. `RaidEventDirector.StatesNow` reads them.
  - `RaidEventSettings` › Conditions (`RaidEventCondition`) roll at most one kind of day from the seed (`ConditionFor`). It boosts a few events and shows as the "Today" card in the preparation briefing, from the same seed.
  - Tests: `RaidEventsMemoryTests1126`.
- **More tasks (2026-11-26, the rest of the plan):**
  - `TrackOutcome` puts a `TrackTask` down: signs show one by one along a NavMesh path to a hidden place 60-120 m off, and `TrackLeader` (an animal prefab, e.g. White Hart Leader) walks on ahead to each. On Found at the end.
  - `EscortOutcome` spawns an `EscortFollower` prefab (NavMeshAgent, Damageable, Combatant): it follows and can fall (On Lost). On Delivered fires when it stands in an open exit's circle.
  - `CrossOutcome` moves the player near the farthest or nearest exit. `ShowSitePartOutcome` shows the site's "After" child. `EaseBlightOutcome` eases `SettlementState.Blight`.
  - Requirement `Mounted`. A choice can be `hiddenUntilMet`.
  - `RaidEventDefinition` has `nearWater` (`RaidSpots.TryFindShore`; the site faces the water), `moreLikelyWithMark` and `legendPage`.
  - At home, `HomecomingSettings` › Visits (`AwayGifts.Visit`): someone met in a raid comes by the gate once, and their mark is set.
  - `JournalSettings` › Legends feeds the journal's Raids › Strange Things (`JournalContent.StrangeThings`).
- **Site models:** generated props in `Art/World/Props/<name>` each have their own Layered Lit `<name>.mat`, and the prefabs use it, not the FBX's material. `PropMapImport` imports their normal and data maps (`PropMaterialTests`).
Content: `AgentScripts/BuildRaidEvents.cs` (sites are placeholder shapes in `Prefabs/Raids/Events/Sites`). The older prefabs
in `Prefabs/Raids/Events` are static scenery for the Event Sites spawn list; they are not raid events.

## Raid maps: painted on the terrain → baked → turned per raid

- **Authoring (in the Scene view, not hand placement):** select the "Raid Map" object; its inspector hosts the **Map
  Painter** (`RaidMapEditor` → `RaidMapPainter`). The layout lives in the map's `RaidMapDefinition` (`Data/Raids/Maps`):
  - **Heights** are the terrain itself (`<Map> Terrain.asset`): **Sculpt Heights** selects the terrain for Unity's own
    Raise/Lower, Smooth and Set Height tools. Bake never touches heights.
  - **Zones** (`RaidMapZone`, byte grids of `zoneResolution`², row 0 = south, cell i at i/res like `GetPixelBilinear`):
    **Paint Zones** brushes the selected zone on the terrain (Shift erases, `[`/`]` resize, Alt orbits) and shows every
    zone as a see-through colour overlay (`RaidMapOverlay.shader`, editor only). Roles: **Path** (soil, no trees),
    **Forest** (tree density, moss), **Clearing** (some soil, no trees) and **Spawn** (see below). Several zones may
    share a role; the strongest wins. Arithmetic in `RaidZoneGrid` (tested).
  - **Markers** (`RaidMapMarker`, 0–1 position + kind + label): coloured handles to drag; click ground to add the chosen
    kind, Delete removes. Kinds/colours: `RaidMapMarkers` (start, exit, enemy camp, resource site, supply cache, event
    site, patrol).
  - The definition also holds terrain layers, weighted tree/rock prefabs, tree spacing and per-site rules (points per
    site, spread). **Top-down View** frames the map from straight above.
- **Spawn zones feed the existing spawn settings:** a Spawn zone scatters candidate points (`pointSpacing`, `maxPoints`,
  `maxSlope`, optional `clearTrees` radius; deterministic per `scatterSeed` + zone name, previewed while painting). Bake
  gives them to every `SpawnGroup` whose **Zone** field has the zone's name ("Ore 3" children, round-robin over
  groups sorted by name). How many are actually used per raid is still the group's count or the raid's
  `RaidSpawnList`, scaled by density through `SpawnRules` — zones only say *where*.
- **Bake (editor):** **Bake Map** (`RaidMapBaker`) writes terrain paint and trees into `<Map> Terrain.asset` (hand-painted
  terrain textures and trees are replaced), fills every `SpawnGroup` with a matching `site` or `zone` with points,
  moves the player start and exits, snaps content to the ground, rebuilds `TerrainMoss` and bakes the NavMesh.
  Groups with neither (`IsBakedFromMap` false) are never touched, so hand-placed points still work.
- **Images (optional):** heights export/import as 16-bit greyscale PNG (exact round trip), zones as 8-bit greyscale PNG,
  for touching up in an image editor (`RaidMapImages`). Maps made with the older three PNGs (height, RGB mask, marker
  dots, still referenced under "Legacy images") convert once with **Import from Images**; Misty Woods is converted
  (heights, zones and 55 markers identical, rebake identical).- **Trees block the NavMesh through "Tree Trunks":** NavMeshSurface ignores terrain trees, so the baker writes one
  invisible combined MeshCollider (`<Map> Trunks.asset`, NavMeshModifier → Not Walkable) under Map Content. It is
  excluded from ground snapping. Rebake if trees change.
- **One layout, four maps:** `RaidMap` (an `ISceneSetup`, order −100, before `RaidGenerator`) turns the map 0/90/180/270°
  from the raid seed (`MapRotation.Pick`): it rotates a *copy* of the terrain data (heights, paint, trees), rotates
  "Map Content" (points, exits, quest zones, story objects, trunks) around the centre, rebuilds moss, updates the
  NavMesh and places the player. `fixedQuarterTurns` forces a turn for testing. Everything that must turn with the
  map goes under Map Content.
- **The NavMesh in a build reads collider copies:** the update is built from the physics colliders, and in a player the
  runtime builder skips a mesh collider whose model isn't Read/Write. `NavMeshColliderCopies` (Resources) holds readable
  copies of those collider meshes only (render meshes stay unreadable, `ModelBudgetTests`); `NavMeshColliderCopies.Update`
  collects the sources as NavMeshSurface does (its internal `CollectSources`, by reflection) and swaps them in. After
  importing a model with a collider run **Safe Haven > Navigation > Gather Collider Copies**; `EngineHazardTests` says when.
- **Forest kit:** placeholder low-poly spruces, pine, dead spruce, boulders and log from **Safe Haven > Raids > Build
  Forest Kit** (`ForestKitBuilder`, `Art/Forest`). Replace a prefab's mesh/material to upgrade the art; rebake.
- **Event sites:** "Event Sites" fills magenta markers from `MistyWoods_Events` (Wolf Den, Spirit Spring, Ore Collapse,
  Abandoned Camp in `Prefabs/Raids/Events`). Add an event: a prefab + a table entry.
- **New map:** create a definition, a scene with a "Raid Map" (`RaidMap`), Bake once (creates the terrain), then **Start Painting**: sculpt, paint zones, place markers, Bake.

## Generated raid maps: a new forest every run

GDD §9.1. A raid with **Raid Definition › Layout Rules** gets a new map from its seed while the loading screen is up; without them it plays its painted map, turned. Three steps, each testable alone:

- **`RaidLayoutPlanner`** (plain C#): seed and `RaidLayoutRules` → `RaidLayoutPlan`: rooms (the start, exits, apex, a hub), links, wandering trails, side-trail spurs and sites. The shape and mood are rolled by `Choose` from their own stream, so the briefing can name them cheaply and a retry keeps them. Sites go in the order of the rules' list, so what comes first gets the dead ends.
- **`RaidLayoutField`** (plain C#): plan → grids of distance to open ground, and from them heights (`HeightAt`) and the three painted zones. Ridges rise with distance from a trail, so corridors are always valley floors.
- **`RaidMapGenerator`**: rewrites a runtime copy of the terrain data, on a runtime copy of the map definition (`RaidMapDefinition.UseGenerated`), so the painted map's assets never change. `RaidMapSurface` (shared with the editor's Bake) does the paint, trees and trunks. It then moves the start, exits and alarm groups, gives every Spawn Group with a Site new points (`RaidLayoutRules.Groups` names those placed by hand on the painted map) and moves whatever carries a **`RaidMapAnchor`**.

`RaidMap.Generate` drives it, rebuilds the navmesh and checks a path to every exit (`ExitsReachable`), laying the map out again if there is none. It costs about 2 s in the editor (ponds about 30 ms of that), then `Dress` about 0.5 s. Spawn lists then fill the points as on any map, so what spawns stays the raid's.

- **Ponds (`RaidLayoutRules` › Water, `RaidLayoutPond`):** the planner places them last, from their own random stream, so water never moves a site. Each lies beside a trail or at the edge of a clearing, off every trail and site. `RaidLayoutField` opens the ground around one, sets its level just under the lowest ground around it (so water can't stand above its banks) and sinks a bed; the terrain draws the waterline. `RaidMapGenerator.PlacePonds` lays a runtime disc mesh with an ordinary still `WaterSurface`, so wading, swimming, fishing, footsteps, the minimap and mist over water all just work. Each also gets a `WaterSource` on a child "Drinking Place" (Rules › Pond Drink, Pond Fill Item). It has no collider: a pond's reach is measured to its shore through `IInteractionShape` (`RaidPondShore`), as a solid collider would stop the player and enter the navmesh. Creatures can wade: a navmesh hole would make the middle of a pond a safe spot.
- **Cliffs and ravines (`RaidMapMood` › Cliffs and Ravines; the mood "The Gorges", `AgentScripts/BuildRaidGorges.cs`):** all off by default, so other moods are unchanged. **Terraces:** `RaidLayoutPlanner.AssignLevels` gives each clearing a level from broad noise, then lowers ends until no trail climbs more than one level or more steeply than a walkable ramp (about 28°), and ties to one level what stands too close for a cliff between (a trail passing a clearing, two trails side by side). `RaidLayoutField.BuildLevels` gives trails (ramps between their ends), spurs, clearings and pockets a height and the wild ground the nearest's, blending between two near the same height and keeping a hard step (a cliff) where they differ by a level. Sites and their level pockets keep off ramps (`OnRamp`, `PocketFits`). **Ravines** (`RaidLayoutRavine`, own stream after the ponds) grow from a spot both ways and stop before a clearing, site, pond, other ravine or the edge, or a trail they don't cross squarely; a crossing keeps a neck of solid ground (`Cut` blends by trail distance). The floor only falls along the line (river flows first point to last) and lies at least Depth below the rim; walls are ragged, of varying width, here and there stepped in strata, with rubble at their foot; ends narrow. A map with ravines is lifted (`Lift`) and its terrain copy grows taller (`RaidMapGenerator.ShapeGround`). `RaidMapGenerator.PlaceRavines` lays a flowing river (`Rules › River Material`, a World Builder style mesh with flow in uv2 and a `WaterSurface` centre line, running on under the end walls), copies of the scene's fog bank along the floor, rock from `Rules › Ravine Crags` set into both walls (`RaidRavineCrags`: stood on end, placed where a ray from the ravine's middle meets the terrain and mostly buried, random spacing and height; colliders and nav obstacles off, except the odd great block standing on the rim), a waterfall over the closed head of a river ravine and foam at the foot of every cascade (the floor keeps a drop of 2.5 m or more where the land falls by a cliff; `Rules › Waterfall Material/Plunge`, the runtime `Waterfall`) and a **`RaidChasm`**, which kills the player 5 m below the rim (a neck is solid ground; dodge invulnerability only delays it; the invincible cheat puts them back where they last stood) and topples a creature that a blow would push over an edge (`Damageable.AnyDamaged`, the CombatFeel knockback × `HitReaction.KnockbackScale`, 0 holds): it falls and dies, credited to the attacker, its drops at the bottom. **Spires** (`RaidLayoutSpire`): sheer pillars in the wild ground. `RaidLayoutField.KeepsClear` keeps trees, rocks and resource nodes out of ravines and off spires. Floors and spire tops are navmesh islands with no path, so roaming spawns and events (which need one) never use them. `RaidMapMood.largeByDefault` makes the raid planner offer the run large first.
- **Relief on every map (`RaidLayoutRules` › Hills, Boulders and Lookouts; set by `BuildRaidGorges`):** each run rolls a **hilliness** from its seed (`RaidLayoutPlanner.Hilliness`, Hill Variance) that multiplies the rolling ground and the **great hills** (`RaidLayoutHill`, smooth rises with their tops off trails and clearings, never steeper than 1.5 × 0.35 so trails can cross their flanks); the mood's Hills multiplies them. **Great boulders** (`RaidLayoutBoulder`, clusters from `Boulder Kit`, at most 9 m across, solid and in the navmesh) lie in the wild ground, the mood's Boulders times. **Lookouts** (`RaidLookout`): a rock at the edge of each of the highest plain clearings; looking out reveals `Lookout Reveal` metres of the map. Terrain copies grow taller for any map whose ground needs it. Why this way: top-down cameras flatten gentle slopes, so height reads through steps, rock faces and shade (terraces, cliffs, boulders), not long smooth rises.
- **Variety (`RaidLayoutPlanner.Regions`, `.Routes`, `.Height`, `.Rivers`, `.Landmarks`; rules set by `BuildRaidGorges`):** each piece from its own random stream. **Regions** on large maps (`Large Regions`, `RaidLayoutRegion`): the start's region has the run's mood (and reaches furthest), the others their own; `RaidLayoutPlan.MoodAt`/`Blend` give a point's mood (borders warped and eased over `Region Blend`), which terraces, hills, boulders, ravines, spires, rivers, ridges, forest density and tree species (`RaidMapSurface.Scatter`'s weight per spot) follow; the briefing names the others ("Further off: ..."). **Two ways out** (`Two Routes`): `EnsureRoutes` finds the short way to the exit ahead and a second avoiding it, adding a bypass trail when there is none; camps take the short way first. **Height**: the apex moves to the highest far clearing, exits lie low, quotas can `Prefer Height` (caches, rumours) or `Overlook Ramps` (camps). **A way down** (`RaidMapMood.ravineDescents`): one end of a long ravine slopes to its floor from a spur trail, with `Descent Sites` at the bottom; there only a real fall kills (`RaidChasm.FallingFrom`). **Surface rivers** (`RaidLayoutRiver`, `Surface Rivers`, mood `Rivers`): channels cut from a falling surface, fords where trails cross (`Ford Depth`), drinkable running water (`RaidMapGenerator.PlaceRivers`, the shared `WaterStrip`). **Landmarks** (`RaidLandmarkRule`): hill tops first, stripped to scenery. Runs don't repeat: the planner re-rolls a seed with the last run's mood and shape (`RaidLauncher.LastRun`).
- **The Valley shape (Troll Valley, `RaidLayoutShape.Valley`, `RaidLayoutRules` › Valley, `RaidLayoutPlanner.Valley`, `RaidLayoutField.Valley`, `RaidLayoutValley`; 2026-11-17):** a long valley from one edge of the map to the opposite one, running south-north so its walls never stand between the top-down camera and the player. Its centreline meanders; the floor (Floor Width × the mood's Valley Width) tilts up from the mouth to the head and dips gently to the river down its middle; the walls climb in steep faces and level ledges (Benches) with ragged feet, each side its own height. The start stands at the mouth, the main exit at the head, the other exits high up at the wall feet, and the stops on alternating banks, each sized to the room its bank leaves and kept 6.5 m from the water measured truly (at a bend the river runs at a slant). Trails join the stops like a Spine; after the two routes are found every trail is kept on its own bank and crosses at most once, square to the river, between two points beyond the banks (`RaidLayoutCrossing`); Bridges choose crossings (the short way's first) that keep the river deep, the rest are fords (`RaidLayoutField`'s `fordDistance`). Pockets and side trails stay on the floor and their own bank. Each piece has its own random stream, and `RaidLayoutGoldenTests` pins the Misty Woods' maps; `RaidValleyTests` checks the valley.
- **Bridges fit the ground (2026-12-02, the user: "some end in a cliff or can't be walked upon"):** `RaidBridgeFit` is the one place for a bridge's scale, ends and landing (where its deck meets the bank: Valley › Bridge Landing, read off the prefab's collider and checked by `RaidValleyTests`), used by the planner (a crossing whose water is too wide is a ford), the field and the placement. `RaidLayoutField.Bridges` levels both banks to one landing height (the mean of their ground), a pad past each end with the deck's ends sunk into it, eased back to the ground ahead and beside over a length sized by the height to make up (about 16° on average); under the deck the ground keeps below it. `RaidMapGenerator.PlaceBridges` sets the deck by the terrain at the landings. Before, the arch was set by its higher bank with the ground untouched.
- **Meadows (Troll Valley, 2026-12-02: "covered in swaying grass"):** `TerrainGrowth.Ground` › Tall Cover spreads and thickens the tall grass's patches and lets the short lawn under a clump give way (0: as before). The valley has its own Tall Grass prefab and material (Art/Vegetation/Troll Valley: more bend, stronger rolling gusts), larger clumps on its terrain, and fewer heavy plants (Ground Weed's 591 triangles a clump had covered half the floor). `TerrainGrowth.UnderTrees` keeps grass off only under solid things now: pebbles, twigs and floor patches (no collider) had kept a third of the valley bare. Measured on seed 1101: tall grass 2% → 19% of cells, detail triangles over the map 11.7 M → 7–8 M, frame triangles in view −7%, GPU time unchanged.
- **The valley's walls and river (Troll Valley, 2026-12-02):** `RaidLayoutPlanner.PlaceValleyFeatures` (its own random stream) cuts `RaidValleyFeature`s into the walls (Valley › Waterfalls, Ledge Routes): a **waterfall alcove** cut down through the first face to the floor, its pool dipped in front of a sheer back wall (`RaidLayoutValley.ShapeFeatures`, faded out by `FeatureMask` so the floor is untouched), and a **ledge route**, a ramp along the face (Ledge Ramp Slope) to a level lookout on the first ledge holding a supply cache, reached by a spur from the nearest trail (`LeadUpTheLedge`; `RaidLayoutField.LiftLedges` lifts the lookout to meet the ledge). `RaidLayoutField.HeadFall` gathers the river's own descent below the head bridge into one short step (Valley › Head Fall, a point inserted 0.35 m above it so the drop isn't a ramp). `RaidMapGenerator.PlaceValleyDressing` dresses them: waterfall sheets and pools (`MakeWaterfall`, shared with the gorge falls), the head falls, stepping stones across each ford (Ford Stones), and great stone trolls on the first bench (Skyline Trolls; one plain capsule each so nobody walks through them). `MeadowFluff` drifts seed fluff over the floor in the wind; `RaidMapDefinition` › Clearing Soil sets how bare a clearing's trampled ground is.
- **Terrain events** (`TerrainEventsSystem`, a Raid System on both raids): at a danger stage rocks close a neck whose trail isn't the last way to an exit (carved out of the navmesh), and later the ravine mist thickens.
- **Generation speed:** the raid planner lays the run out ahead on a worker thread (`RaidLayoutPrefetch`, keyed by rules, seed, size; `Rules › Map Size` must match the map); `RaidMap` does the plan, field and heights off the main thread otherwise (heights row by row on every core), retries a failed reachability check by clearing solid rocks off the blocked trails before laying out anew, and logs each step's time. Terrace levels stamp 26 m and spread the nearest two outward. Measured on a large Gorges map: 8.3 s to 6.2 s; wall rocks and boulders cost no measurable frame time (11.1 ms either way), so they are left as objects. **Safe Haven › Content › Raid Generator Report** (`RaidGeneratorReport`, `RaidMapMeasure`) lays out many runs offline and sums them up per mood (routes, height, steepest trail, ravines, rivers, timings; CSV).
- **High ground:** arrows and creatures' missiles hit harder from above (`CombatFeelSettings` › High Ground: from 1.5 m, +3 %/m, at most +25 %), for the player and creatures alike.
- **What grows (`RaidMapDefinition` › Growth, Plants):** `TerrainGrowth.Plant` is one plant's patches as data, including Love Of Wet, which spreads and thickens them where `RaidLayoutPlan.Wetness` is high (near water, and in the forest's damp patches). The prototypes themselves live on the map's TerrainData.
- **Where things stand (`RaidScatterHabitat`):** every tree, undergrowth and rock entry has a habitat (slope and forest-density ranges, wet/dry, forest edge or deep forest, near trunks or in gaps, groves, room). `RaidMapSurface.Scatter` runs three passes (canopy, then undergrowth: saplings, shrubs and clutter without colliders, then rocks and logs) and picks each spot's kind by weight × suitability among those with room to stand (trunks keep the mean of both rooms apart). Paint takes the plan's wetness (moss takes wet ground) and an optional fourth **litter** layer under the densest dry canopy; borders are broken up by fine noise. Tune it all in the World tab ("Where it belongs", Undergrowth, Litter).
- **The Misty Woods forest** is the Mossy Cedrus Forest (most of it) and the Mountain Lake Forest Pack, converted by `Editor/Environment/VegetationPackConverter` (trees → Tree Wind with baked wind UVs and LOD kept longer, leaf mips keep their coverage; rocks/logs → tessellated Mesh Surface with trunk capsules; plants → instanced Grass details; ground → terrain layers whose mask carries a softened height) and wired by `AgentScripts/BuildMistyWoodsForest.cs`. The vendor folders (`Assets/SeedMesh`, `Assets/VIVID_Arts`) are only sources; their HDRP/Shader Graph materials are never used. `MistyWoodsForestTests` guards it. Nothing in the Misty Woods reaches the old forest kit (`Art/Forest/Prefabs`): the set pieces' boulders, logs and dead trees and the painted map's tree kinds were swapped for the new ones; non-tree resource nodes (stones, boulders, stumps, logs, brambles) and the blue **Glow Mushrooms** (`Art/Generated/Grass`) stay. Young trees in the undergrowth list (young cedars, maple saplings) are solid and fellable; shrubs and clutter are not. **Mineable rocks:** a painted kind whose prefab has a `ResourceNode` and no `ChoppableTree` is gathered through **`TerrainNodeHarvesting`** (added to every terrain with tree prototypes): near the player a live copy of the prefab stands undrawn in the painted rock's pose, and takes its place once struck, so it shakes, breaks and grows back like any node. The converter gives the smaller rocks the Boulder or Great Boulder node's gathering (`Prop(..., node:)`), without its `SaveableEntity`/`Overgrowth`; cliff boulders and outcrops stay scenery. **Atmosphere** (also set up by `BuildMistyWoodsForest`, in the raid scene): **`CanopyDebris`** (Environment) sheds the pack's needle and twig meshes from the crowns of tall painted trees near the camera and lets them drift with MossWind's wind; **`AmbientOneShots`** (Audio) plays a SoundDefinition now and then near the listener (`Forest Fly`); the scene's Scene Music ambience is the pack's recorded forest wind. Painted mineable rocks set `ResourceNode` › Keep Own Model, so the live copy never takes a model variant. Trunk capsules come from the pack's own trunk colliders, so stumps match the tree. **`TreeLeafLook`** (on a tree prefab) names its own leaf-fall effect and colour; cedars use `Needle Fall`. Rerun after converter changes with `--entry BuildMistyWoodsForest.Rebuild`: it remakes prefabs and materials in place (same GUIDs), unlike deleting the output folders, which breaks every reference to them.
- **The Safe Haven forest** is the Mountain Lake Forest Pack (most of it) plus Cedrus conifers, mosses and berries, converted by the same `VegetationPackConverter` into `Art/Vegetation/Safe Haven` and wired by `AgentScripts/BuildSafeHavenForest.cs`. The Haven is a World Builder scene, so the script swaps its 9 ground layers and 11 grass slots **in place** (the `WorldTerrainStash` is indexed by layer and slot), points its groves, paint areas, paths, river and cliff at Haven-only copies of the palettes, cliff kit and paint rules (`Data/World/Safe Haven`, because the Prologue and the demo scene share the originals), rebuilds the world, regrows grass, moss and displacement, and rebakes the navmesh. Trees are the pack's Sugar Maples (gameplay copied from the oak, scaled to its height) and the raid's cedars; resource nodes are unchanged. `MergeNestedLods` folds a model's nested LOD groups (maple trunk + crown, rock composites) into one before converting. Rerun with `--entry BuildSafeHavenForest.Rebuild`. `--entry BuildSafeHavenForest.Alive` adds the groves' **Young trees** (maple saplings, young cedars) and **Forest floor** (logs, stumps, branch piles) layers, the raid's **Canopy Debris** (it sheds from standing scene trees too, through `ChoppableTree.Enabled`), **Forest Flies**, and the lake's wind recording as a second ambience track. The lake maples have roots modelled below their pivot while the World Builder rests objects on their lowest point, so tree palette entries sink by that depth (`SinkRoots`).
- **The prologue** (`AgentScripts/BuildPrologueForest.cs`): its meadow is the Haven's biome (Haven grounds, grass and `Haven Lake *` palettes), its dark forest the raid's (raid grounds and grass; the painted forest's eight kinds swapped in place for the raid painted map's, in the same order; the raid's undergrowth added by the raid's habitats, kept off paths, riverbeds and cells left without grass, which is how the story route, the camp and the portal stay clear). The forest-edge groves use `Data/World/Prologue` palettes of raid content; both terrains share one ground map so the road and river stay one ground across the seam. The forest's trunk collider (`Prologue Forest Trunks`) is rebaked from the painted trees.
- **Performance, without lowering quality** (graphics settings, LODs, shadows and ambient occlusion stay as authored; every change is measured and pixel-compared): **`MeshSurface`** (on thousands of rocks and logs) has no per-frame callback: its bounds padding depends only on scale, so one static ticker rechecks a slice each frame (`Application.onBeforeRender`) and re-pads only those whose scale changed. This was 10.7 ms of LateUpdate and 440 KB of garbage a frame in the Haven. **`InteractableGrid`** (Interaction) files every Interactable by 8 m cells, re-filing a slice each frame; the player's nearest-target search and the outline scan ask it instead of walking all of them (1224 in the Haven). Outline copies are made for the nearest level of detail only and destroyed after 10 s out of reach. **`CanopyDebris`** emits only from crowns inside the camera's view, in proportion, so what is seen falls as before, and reads the painted trees once per map. The terrain shader skips the texture reads and noise of layers with no weight at a pixel (explicit gradients, so filtering is unchanged). GPU occlusion culling is on in `PC_RPAsset` (GPU Resident Drawer); it hides only what is behind other geometry. Wind trees' mesh bounds are padded for sway sideways and up only, never below the roots. The terrain stays non-instanced: displacement needs it. **`NodeStreaming`** (Gathering) takes the placed trees of each loaded scene (a grove's, or hand-placed) that have nothing of their own to save and no model variants: once the scene has woken, each is stripped to its meshes, LODs, collider and nav obstacle, and a full live copy (from a per-kind template kept under an inactive holder) takes its place within 10 m of the player, while hovered (`PlayerInteractionOutline` wakes it via `Wake`/`KeepAwake`) or when a falling tree is about to reach it (`TreeImpacts` calls `WakeNear`; `FelledTree` treats a stripped tree's collider as a tree). The copy goes back past 14 m once standing, still and not in use. `CanopyDebris` counts stripped crowns from `NodeStreaming.Active`. Not yet measured; alternatives (switching components off instead, or a pool of live copies) are in Docs/TODO.md.
- **Materials:** a generated map takes its ground material and three layers from the definition each run (`RaidMap.ApplyGroundLook`), so changing them needs no rebake. Displacement masks are baked per layer: after swapping one, run Enable or Refresh Displacement on the raid terrain.
- **Mist:** the raid has its own fog profiles (`MistyWoods_Raid_Volume`, `MistyWoods_Raid_Night`) because the prologue and the story demo share the originals. The fog follows the terrain fully and thins fast; `FogGround`'s grid is 1 m here so thin mist doesn't float off steep ridges.
- **Where to edit all of this:** Content Editor › Raids › **World** tab (`RaidWorldEditor`): layout, materials, trees and rocks, plants, water and mist under a live strip of maps. It finds the raid's map definition and terrain through its scene's dependencies, so only Mist needs the scene loaded.
- **New mood or shape weight:** the World tab's Layout page, or `Data/Raids/Maps/MistyWoods Layout.asset`. No code.
- **See what the rules make:** the World tab's strip, or Safe Haven › Content › Raid Layout Preview for six maps at a time.
- **Something new standing on the map:** spawn groups and exits need nothing. A story object needs a `RaidMapAnchor`; make sure the rules have enough sites of its kind.
- **The painted map:** still bakes as before, and is what `rotate` applies to. Rebaking it now would change it: the terrain asset doesn't match what the definition bakes to, and hasn't since before generated maps.

**Raid tiers and gear score:** a raid's `RaidDifficulty` rows are the tiers the portal offers; the planner starts on the highest one `GearScore` is ready for, and `RaidLauncher.CheckGear` refuses anyone under its floor. `RaidSession.Tier` and `Difficulty` carry the choice into the run. The tier's multipliers go through `RaidParameters` like any modifier, spawn entries and map trees have From and To (`RaidSpawnList.EntriesFor`, `RaidMapDefinition.UseGenerated`), and `RaidDifficulty.Allows` caps drops and switches off `ResourceNode`s. `GearBalance` measures a kit against a tier. Higher tiers also change what creatures do: a `MonsterAttack` with From Tier is only chosen in raids of that tier or above, so a new ability is a row of data on the monster (`AgentScripts/BuildRaidAbilities.cs`, run after `BuildRaidTiers`). A monster with any actions never uses its plain attack, so one action has to be for every tier. `MonsterAttacks.HoldsGround` decides when one stops rather than closes in. **Elites** (`Raids/Elites`): `RaidElites` promotes creatures from the raid's seed once the raid begins, and rolls a chance on hunters sent later; `EliteCreature` applies an `EliteAffixDefinition`'s numbers and `EliteBehaviour`s, marks the creature with a ring and a name, and pays the tier's Elite Loot on a player's kill. A new affix with existing behaviours is only an asset; a new kind of behaviour is a `[Serializable]` subclass. The playtest log writes a `RaidTier` row before each `RaidFinished`, and the Run Comparison window adds them up per tier. Why these numbers, and how to tune them: [gear score and raid tiers](../../../Docs/GearScoreAndRaidTiers.md). Set up by `AgentScripts/BuildRaidTiers.cs`.

Content: `AgentScripts/BuildRaidLayout.cs`, then `AgentScripts/BuildRaidWater.cs` (ponds, plants, mist; run it after `BuildRaidLook`, which takes the prologue's mist back).

**Rough cliffs and layered rock (2026-11-18, the user's cliff-edge picture and "the edges of cliffs and along the river look unnaturally smooth").** `RaidLayoutRules` › Cliff Roughness (metres; new rules start at 1.2, Troll Valley 1.5, the Woods 1.2, the Marsh 0.6): `RaidLayoutField.Metres` carves the finished heights by how steep each spot is (ridged noise taken away: gullies down faces and notches out of lips, only small bumps raised, since raising them as much stood a saw blade of spikes on every lip) and lifts ridged patches of bank at every river and pond edge so shorelines wander, never lowering ground by water. Trails and clearings keep the field's heights exactly, and `HeightAt` (placement, the golden tests) is unchanged (`RaidRoughCliffsTests`). The terrain shader's **layered rock** (`WorldStrata`: beds by world height on faces steeper than Beds From, each its own shade, a shadowed recess under each lip) is on by default for every World terrain (Layered Rock 0 turns it off); Troll Valley and Brukam's Bridge also take cliff rock from 40°.

**Compounds (2026-11-18, world review G3).** A set piece with Owns Clearing (`RaidSetPieceDefinition`), placed by `RaidLayoutPlanner.PlaceCompounds` (Layout Rules › Compounds): in a plain clearing with no site in it, or else in a yard of its own beside a trail (`YardOffATrail`, joined by a side path through its gate), never near the start. Its ring of solid wall pieces (`CompoundWall`) leaves an opening at every trail and side path crossing (`CompoundOpenings`) plus a back way, each piece clear of every trail's edge; the yard is a pocket, so later passes keep off the wall. The generator lays the pieces off water and steep banks (`PlaceCompoundWall`). The Moss Marsh has the Bloomery Yard (the Bog-Iron Bloomery in a skigard fence) on about a third of runs; Troll Valley's clearings and floor are too full for one (its Seter Yard is kept, Compounds 0); the Woods' pinned layouts have none. Plain raid wall pieces: `Prefabs/Raids/Compounds/Wall - *`. Tests: `RaidCompoundTests`.

**Edges in the wild ground (2026-11-19, world review G2).** The wild ground deep between the trails is walled off by a band that can only
be crossed at gaps, so a map no longer plays like one open square. `RaidLayoutPlanner.Barriers` (plain C#, last, its own stream): the
walkable ground (trails at their width, roads wider, spurs, clearings, pockets, sites with Site Room, ponds, rivers and the map's margin)
is stamped on a 2 m grid, a chamfer distance transform gives each cell its metres from it, the Edge From level is traced by marching
squares and joined into lines, and each line (in a district whose `RaidMapMood` › Barrier walls it) is cut into runs with a gap every
Gap Every metres, at least one a line; points in ravines, on spires or up a valley's walls carry no wall (`RaidLayoutPlan.Barriers`,
`BarrierGaps`). The margin counts as walkable so the band only rings deep ground inside the map: without it, deep ground running out
to the edge became thin dead-end strips by the rim. `RaidMapGenerator.PlaceBarriers` stands each run as tall box colliders (draw
nothing; the navmesh is built round them); `RaidMapSurface` grows the map's Barrier Dressing thick along them (`Group.Barrier`
prototypes, after the mids; every piece keeps its whole reach inside its run, as a lying log is a disc on the navmesh and one by a run's
end closed the gap; a kind too long for its spot is picked again), and clears every tree and rock within 3.5 m of a gap's middle,
so a gap shows as an opening. A ring starts and ends in the middle of its first gap (else its first and last runs met as one wall
with the dressing kept back there: a hidden wall), and a gap is moved on (`FitGap`) off a ravine's lip, a great boulder or a
landmark. After the navmesh, `RaidMapGenerator.OpenWalledPockets` tries spots 5 and 11 m either side of every run, every 8 m, and
opens a run in the middle of a stretch with two or more spots that can't be walked to from the nearest clearing (a ring cutting off
a strip between itself and the rim or a slope; at most 8 a map), then the trunks and navmesh are rebuilt; the generation log line says "walls: runs, gaps, opened". Data: Layout Rules ›
Edges (Edge From 11 m in the Woods, 12 m in the Marsh, 16 m in the Valley, whose floor is nearly all within reach of a trail, so it
gets almost none), each mood's Barrier (Woods: Old Growth and Windthrow 1, Hollows and Cedar Ridge 0.8, Open Glades and Gorges 0;
Marsh 0.85; Valley 0.6-1), Map › Barrier Dressing (Woods: young cedar, saplings, shrubs, logs, boulders; Marsh: dead cedar, young
birch, snags, logs, may stand in water; Valley: boulders, outcrops, bushy cedar). Measured: Marsh about 240 m of wall a 200 m map,
Woods about 130 m, Valley a few metres; a launched Woods seed 4 reached 95.3% of its navmesh samples with walls (3 opened) against
96.3% without, the rest by the map's corners. **Its look (2026-11-19):** the thicket alone read as more forest, so each run gets windthrow
(Map › Barrier Logs: `RaidMapSurface.LayWindthrow`): logs and long rocks (the prefab's X is their length) laid end to end in two rows
along it, turned with it (Barrier Log Turn), some crossed (Barrier Log Cross), each whole inside its run; they stand as objects
(`LogObject`, laid by `PlaceBarriers`/`LayLog` tilted to the ground under them, since the band runs over slopes of about 35°, where a
level terrain tree hangs in the air), clear the terrain trees under them and keep off hero objects. A post (Barrier Ends: stumps,
snags, terrain trees) stands by each gap, and a gap gets a narrow game trail across the band (Barrier Gap Trail, the Path Layer, the
verge kept off it). A painted strip of litter along the band was tried and dropped: it read as a trail beside the wall. Woods: grey
boulders and rock outcrops at half size with fallen trunks; Marsh: rotten logs (they read poorly in its black water; its dead snags
do more). Openings made by `OpenWalledPockets` take the logs away but get no trail or post. Tests: `RaidBarrierTests`. The Misty Woods took districts, node
landmarks, roads, short flags, heroes and mids the same day (its golden layouts re-pinned; `RaidLayoutGoldenTests.BeforeWorldDesign`
keeps the old ones for the at-defaults check).

**Places (2026-11-26, Docs/RaidLayoutAnalysis_2026-11-26.md).** What stands on a generated map, so every place holds something and reads as a kind of place:
- **Sharing sites:** `RaidMapGenerator.PlaceGroups` shares a kind's sites by `SpawnGroup` › Site Share (`RaidMapMarkers.ShareOut(distances, weights, farthest)`; equal shares give the old turn and turn about). A group with Farthest Sites takes the sites farthest from the start (Ore Veins), and one with Every Site takes one point beside every site of its kind, outside the share (Camp Stashes). Each site is recorded as a `RaidPlace` (kind, group, position) in `RaidMap.Places`.
- **Resource sites** have one list per group (Ore Veins, Timber, Herbs and Fibres, Life Wells), each filling all its points, so a site is one kind of place. A group's Site Share is what its kinds weighed in the old single list at tier I.
- **Pockets:** the Supply Caches list fills every cache site: real caches, and small finds (`LootCache` › Small Find: own table only, no lock, regional loot, relic or inscription).
- **Camps:** `RaidSpawnList` › Pack Size puts more of a pick on the same site's other points (`PackPoints`, within 10 m), scaled by enemy density; `SpawnTable.Entry` › Alone keeps pack prefabs and great creatures single. Packs roll only for lists that place them. A camp's stash is `GuardedCache`: it can't be searched while the creatures within 12 m at the start live.
- **Events** take a free event room first (`RaidSpots.TryTakeRoom`, at the event's distance, then up to 1.6 × its far distance); the Event Sites list is empty.
- **Walkers:** a list with Walks The Trails gives each creature a `MonsterPatrol` round through the nearest camps and patrol spots (`RaidGenerator.RoundFrom`).
- **The log:** `RaidPlacesSeen` (added by `RaidDirector`) writes `CameUpon` the first time the player comes within 14 m of a site, set piece or landmark.
- **Camp dressing:** `RaidLayoutRules` › Camp Dressing stands 2-3 pieces 6-8 m round each camp, facing in (`PlaceCampDressing`, its own stream, under the map's Clutter).
- **Resource sites on the minimap:** `SpawnGroup` › Map Icon goes into the place (`RaidPlace.Icon`); `MinimapHud.ReadResourceSites` marks a site once explored until its nodes are gone.
- **Each raid's own events:** Troll Valley (Rockfall, Troll's Cookpot, Herder's Lur), Moss Marsh (Bog Body, Lights on the Water, Peat Cutter's Hut), Misty Woods (Charcoal Clamp); sites in `Prefabs/Raids/Events/Sites` on LocalSpawn models.
Tests: `RaidPlacesTests1126` (including that every raid's plans meet 90% of each quota), `RaidCampsAndEventsTests1126`.

## World rendering: light, weather on surfaces, decals

Content: `AgentScripts/BuildRendering.cs`, `BuildWeatherSurfaces.cs`, `BuildDecals.cs` (textures from `Tools/Decals/decals.py`);
numbers in `Resources/RenderingSettings`. `WorldRendering` (an `IGameSystem`) owns the runtime parts and re-binds them per scene.
- **Impact blur.** `ImpactBlurFeature` (on PC_Renderer, after the tonemap): a radial blur out from a boss's killing blow
  (`ImpactBlur.Play`, from `CombatFeedback` with the "boss stop", CombatFeel › Boss Stop and Impact Blur), enqueued only while one
  plays; scaled by Options › Screen Flashes. Shader `Shaders/ImpactBlur.shader`.
- **Tonemapping.** `FilmicTonemapping` (a volume override) with `TonemapFeature` after the Atmosphere feature: Khronos PBR Neutral
  or AgX before URP's post-processing, so a volume using it sets URP's Tonemapping to None and Bloom's threshold is in screen range.
  The Haven's base volume uses Neutral. Each raid's `RaidDefinition` › Look › Grade (`RaidGrade`) is applied by `RaidGradeVolume`, a
  global volume above the scene's own that sets only the tonemapping (so the raid's night and weather volumes still blend under
  it). Neutral alone turned the raid mist milky lavender (its volumes were graded under ACES): the grade adds `FilmicTonemapping`
  › Contrast and › Filter, at -0.9 stops, contrast 1.35, a faint teal filter.
- **Sky.** `SkyDome` puts `Shaders/Sky.shader` (RenderingSettings › Sky Material) on every scene with a `DayNightCycle` and feeds it
  where the sun and moon really stand (`DayNightProfile.SkyAt`: the light's own angle is clamped, so the sky can't use it), the moon's
  phase (Settlement days) and lightning. Its clouds are `CloudLayer`'s: one cover and drift, and one pattern (`CloudNoise.hlsl`)
  shared with the cloud-shadow cookie. Seldom seen from above, it is what every reflection shows.
- **Light.** `FollowReflectionProbe` (realtime, a face a frame, when the player moves, the hour turns, or every 6 s for the clouds),
  `CloudShadows` (a tiling cookie on the sun; URP takes only a Texture2D as a sun cookie, so the drawn pattern is copied on the GPU
  into one; softened by night, when the moon is all the light), four shadow cascades (the Shadows option's High keeps all four).
  `LightShadowBudget` gives the three fires and lamps nearest the view soft shadows at dusk and night (the nearest at the medium
  tier, so all fit the 2048 atlas). Every renderer on the pipeline's list must be Forward+: one on Forward switches the GPU Resident
  Drawer off for all cameras. SSAO reaches 0.8 m: from the camera's height a smaller reach is a few pixels. `WorldLights` finds
  the world's fires and lamps every 3 s (lights reaching 5 m or more that nobody carries) for the shadow budget and gives any
  without fog glow an `AtmosphereLight`. Measured: the Resident Drawer's occlusion culling trims triangles but no frame time, as
  the frame waits on the terrain's tessellation, not on draw calls. `SkyOcclusionMap` draws a top-down height map round the player through the Sky Occlusion Renderer
  (a Render Objects override pass, pipeline renderer #1) and `Shaders/SkyOcclusion.hlsl` dims indirect light under cover and keeps
  rain and snow off what stands under a roof. Not in the generated terrain: one more texture took it over its limit. In raids at
  0.35 strength (`_SkyOcclusionRect.w`): full strength under the forest canopy hid the player at night. A render costs about
  3 ms of CPU, 2 of them the terrain's trees whatever their distance, so it redraws on need (12 m moved, a building up or down,
  every 10 s), not on a timer; drawing it a quarter a frame cost four times as much.
- **The ground light field (generated raids; Docs/LightingBakeResearch_2026-11-17.md §2.1, step 3).** A run's hour never changes,
  so `RaidMap` ends a generated map's load with `GroundLightMap.Build`: `SkyOcclusionMap.Pin` draws the cover once over the whole
  map plus a 10% margin (so `SkyOcclusion.hlsl`'s edge fade lies outside it) with whatever moves left out (skinned meshes, and
  everything under a Rigidbody, CharacterController, NavMeshAgent, Animator or DroppedItem: `SkyOcclusionMap.HideMoving`), trees
  drawn at any distance and the follow map's level of detail, and stops the redraws round the player. `Build` adds itself as a
  late setup step (`SceneTransition.AddSetup`, order int.MaxValue) that draws the whole map again behind the loading screen once
  caches and resource nodes are placed; afterwards only patches: a felled tree's once its `FelledTree` lies still (or 15 s after
  the cut), taking in where it lies; a gathered or regrown rock's (`TerrainNodeHarvesting.NodeChanged`); a tree growing back
  (`TerrainTreeFelling.TreeBack`); a building's ground where it went up, came down or moved (`BuildingObject.ActiveChanged`,
  diffed against the last drawn). Readbacks land in reused buffers as the map's own half floats, turned into heights on the
  worker thread. With the
  raid's Look › Ground Light on, the cover is read back and `GroundLightField` (plain arrays, worker threads, EditMode-tested)
  works out a two-slice RGBA8 array: slice 0 rgb the light thrown back from sunlit ground (ground colour from the paint's growth
  colours, linear; ponds near black; × how much sun or moon reaches it at the hour through land and canopy; two box blurs), a the
  land's shade (horizon tracing, 12 directions, 1.5-30 m, on ~0.75 m cells); slice 1 r the canopy's shade on the ground itself
  (SkyOcclusion.hlsl's own five-tap test, for the terrain), g the ground's height over the map's range, b the nearest water's
  surface as metres from that ground (± `WaterReach`, 0: none), read by `GroundLightShoreWet` for the wet band on shores (terrain,
  and Mesh Surface through `Shaders/GroundBlend.hlsl`, which also blends a rock's foot into the ground's colour by the terrain's own
  heightmap, `_GroundBlendHeightmap`, bound by `GroundLightMap`). At dim hours one lift (`_GroundLightRect.w`) brings the ground's
  average back to what it was before the field: how dim is the profile's Night and how low the sun is (`GroundLightField.LiftShare`:
  all of it below Rendering Settings › Lift Below Sun, none from 15° up), so a dim dawn is lifted as dusk and night are. Shaders
  read it through `Shaders/GroundLight.hlsl` with URP's `sampler_LinearClamp` (the terrain: one texture more, 63 of 64 in its
  biggest variant, no new sampler): `SkyAmbient` multiplies in the land's shade, and every lit shader puts the factor on through
  `GroundLightApply` (URP clamps occlusion to 1 against SSAO, so the part above 1, the lift, multiplies bakedGI instead; a
  `GroundLightFieldTests` check fails on a factor written straight into occlusion), then adds the bounce to bakedGI (a tenth on
  level ground, all of it facing sideways or down). Characters are never darker than the cover alone (`SkyAmbientAtLeastCover`);
  the terrain reads it through the generator (`GROUND_LIGHT`), the terrain moss as the terrain; water and the mist through
  `GroundLightAir`/`GroundLightAirAbove` (one cover tap, never above 1, the land's shade fading out over 20 m above the ground in
  the mist). Screen-space decals (URP's Decal Shader Graph) don't read it. Without a field (`_GroundLightRect.w` 0: the Haven,
  the prologue, painted maps) every function returns what it did before. Rendering Settings › Ground Light switches it all off.
  **In a world larger than one field** (2026-12-12, map plan step 3.5) `SceneGroundLight.Follows` keeps the field's size and moves it after
  the player: `GroundLightWindow` (plain C#) says where, in steps of 500 m from the world's corner, and which edges are open (the
  field fades to open ground there). `GroundLightMap.Move` draws the cover a block a frame (`SkyOcclusionMap.StartNext`), builds
  on two threads, uploads over three frames and then swaps, so the old field stands until the new one is whole.
- **Painted trees in a world of tiles** (`TileTrees`, made by `WorldRendering`; 2026-12-12, map plan step 3.8). Unity goes through every
  painted tree of every terrain for each camera, however far off: 8-11 ms of main thread with 800,000 trees. `TileTrees` turns
  `Terrain.drawTreesAndFoliage` off on the tiles no camera can show, and keeps a tile 2 s after it was last needed. `SkyOcclusionMap`
  asks for the tiles under its own draws (`ShowOver`, `Restore`). With fewer than two terrains with trees it does nothing, so the
  Haven of one terrain and the raids are as they were. A new camera that sees far must be one it knows.
- **Weather on surfaces.** `Shaders/SurfaceWetness.hlsl` soaks whatever has "Weather Settles On It" (the old snow toggle) plus trees
  and grass; the terrain's puddles are its own (`GenerateWorldTerrainShader.py`). Include SurfaceWetness before SeasonSnow, and in
  ASE shaders after URP's Lighting.hlsl (it needs `_Time`). Characters (URP Lit) soak per character instead (`CharacterWetness`,
  added by `WetCharacters`): on copies of their materials, never destroyed, since a death ragdoll may still draw them. Rain splashes
  are placed one by one with a ray (`RainEffect`), and `RainDrips` drips off building outlines, sloping edges and tree crowns.
- **Decals.** URP's Decal feature, screen space (the terrain's DBuffer variant turned it grey, and with decal layers on nothing
  lands on the terrain, whose depth pass writes no rendering layers; so no angle fade: keep decal boxes thin). `DecalPool` (blood
  via `BloodDecals`, tinted per colour from one atlas, and `FootprintDecals`), `GroundWear` (trampled earth, scorch, wall grime on
  standing buildings, as children of them).
- **Fog, water, fire.** The atmosphere accumulates over frames (`AtmosphereFeature` › History Weight, a Resolve pass with
  reprojection and neighbourhood clamping); water adds screen-space reflection (loads, not samples, inside the march loop: a
  gradient instruction there is a compiler warning `WaterTests` catches); `LightFlicker` gives fires heat haze and embers that
  light; `EffectParticle` fades softly into what it meets.

- **Characters.** Character materials wear Lit (See-Through) with `_CHARACTER_SKIN` or `_CHARACTER_CLOTH`
  (`AgentScripts/BuildCharacterLook.cs`, on the assets: a build keeps only the keyword sets its materials use, so runtime
  copies with new keywords would lose them). `CharacterShading.hlsl` adds a sky-and-sun rim and light through skin, with global
  strengths (URP's Lit keeps its material buffer fixed); those variants are never see-through. `CharacterLook` sets the
  strengths and gives characters `CharacterWetness` in rain.
- **Depth priming** (2026-11-30). PC_Renderer primes depth (Auto): with the SSAO depth-normals prepass already drawn, the colour
  pass shades each visible pixel once (-1.8 to -2.4 ms GPU in the woods). URP primes only without MSAA. Every opaque shader's
  depth passes must cut exactly as its colour pass draws, or pixels drop out (ZTest Equal). Tree Wind's colour pass uses
  alpha-to-coverage, which on one sample the driver dithers in its own pattern. So without MSAA (`_SafeHavenSoftLeafEdges`, set by
  `GraphicsOptions`) it dithers soft leaf edges in a fixed 4x4 pattern that its depth, normals and motion passes share
  (`ClipAsDrawn`, guarded by TreeWindTests). New alpha-tested shaders must do the same.
  - **Per camera.** URP primes per camera, from that camera's own MSAA. A portrait camera's render texture has none, so
    `GraphicsOptions` sets the global in `beginCameraRendering`.
  - **No depth-only tricks in the opaque queue.** Under priming the opaque pass writes no depth, so the rowboat's Water Mask now sits
    at Transparent-60, just ahead of the water.
  - **Instancing.** Every Tree Wind depth fragment sets up its instance first (`UNITY_SETUP_INSTANCE_ID`), or the season's leaf
    fall reads the wrong tree.
- **Temporal AA.** Tree Wind writes motion vectors (`AlwaysRenderMotionVectors`, painted trees set to per-object motion), so
  TAA and STP follow its sway; terrain grass has no motion-vector path and softens under them. TAA is an option, not the default.
- **Shader warm-up.** `ShaderWarmup` compiles `Settings/Rendering/Warmup.shadervariants` behind the first loading screen (builds
  only). Record with `AgentScripts/RecordShaderWarmup.cs`: Begin, tour, Save (or Merge to add to it). The Editor logs a variant
  only when first made, so shaders drawn before Begin are missed (AddMaterials fills in from materials), and saving clears it.
- **Terrain variants left out of builds** (2026-12-11, Docs/TerrainShaderVariants_2026-12-10.md §3a, stage 1). `Editor/Rendering/
  TerrainVariantStripper` (IPreprocessShaders, order 100 as `DecalIrradianceStripper`, before `ShaderVariantReport`) strips only the
  three generated terrain shaders, by exact name, never in Meta (SCGI draws the terrain through it): S1 INSTANCING_ON in ForwardLit
  only, S2 the lightmap keywords, S3 _ALPHATEST_ON, S4 _SCREEN_SPACE_IRRADIANCE on D3D11 in the World shader. S1 keeps the shadow and
  depth passes' instanced variants: a development player drew one (the bare World `INSTANCING_ON` warm-up entry, merged from its log
  without its pass) that no guard can explain, and they cost seconds. ForwardLit goes from 13,824 variants to about 1,440; no shader
  source changes, so the rest keep their cache entries and the picture is the same. `TerrainVariantGuards`
  checks each rule as the build starts without opening a scene (the build scenes' and Resources' dependencies, their scene, prefab,
  lighting and material text, TerrainData, the player scripts, `GraphicsOptions.RayTracedLightDecision`): an instanced terrain, a
  lightmap, a Mixed or Baked light, Realtime GI, holes (or code that writes them: SetHoles, ScatterHoles, the holes texture by name) or
  SCGI allowed on DX11 turns its rule off for that build with a warning. All
  off: `TerrainVariantStripper.KeepAllVariants` or `SAFEHAVEN_KEEP_TERRAIN_VARIANTS=1`. The `[TerrainVariantStripper]` line after a
  build gives each rule's count and its guard's verdict.
  **Stage 2** (2026-12-11, the same doc §8): the generator declares fog, screen-space AO, light cookies and the soft-shadow qualities
  as `dynamic_branch` (uniform branches, no variants; `_SCREEN_SPACE_IRRADIANCE` stays multi_compile because URP tests it with `#if`).
  Stripping the hard-shadow variants instead was tried and dropped: URP draws with them when shadows are off. The base pass has its
  own SceneSelectionPass: its `UsePass` of URP's terrain shader had put all of URP TerrainLit (18 MB) in every build. It also makes
  each variant cheaper: vectorised noise
  hashes (same values), the height-normal taps in one loop, frost and snow sharing their noise and the footprint lookup, the surface
  preview behind the `_WORLD_SURFACE_DEBUG` material keyword (set only by `TerrainSurfaceWindow.SetSurfaceDebug`), and the base pass
  (beyond 1,000 m) without the height normals and footprints. Expected ForwardLit fragment variants: World 12/24, Add 8/8, Base 4/4
  (DX11/DX12), to be read in the next build's log. Graphics › Lightmap Modes is Custom with nothing ticked, so every shader loses its
  lightmap variants. S2's guard backs it: a build with a lightmap, a Mixed or Baked light, or Realtime GI fails with the reason
  (`TerrainVariantGuards.LightmapModesProblem`), even with KeepAllVariants.
- **Font warm-up.** The UI fonts are dynamic and their atlases are emptied for builds. `FontWarmup` gives every shipped font
  `FontWarmup.Characters` in one call per font behind the first loading screen. That reads the kerning table once, not once per new
  character mid-play (30-46 ms each). New game text outside the set fails FontWarmupTests: add the character there.
- **Hitch hunting.** Development builds carry the Pipeline runtime server (`ENABLE_RUNTIME_PIPELINE_DEV`). Run
  `-sh-benchmark hold -sh-journey <save>`, then use `unity command --runtime "Safe Haven.exe" script eval --file x.cs`. The game's types
  are in SafeHaven.dll, which eval doesn't reference, so reach them by reflection. `HitchWatch` lists frames of 50 ms or more by
  player-loop phase (`Report`/`Clear`), `Capture(label, frames)` writes a profiler capture, and `Hunt(frames, keep)` profiles in
  stretches and keeps the hitchy ones. While hunting, every stretch's file move is itself a ~100 ms frame.
- **Measuring.** A development build from `AgentScripts/BuildBenchmark.cs` (Build/WindowsDev) run with `-sh-benchmark`
  (`FrameBenchmark`) loads a new game in a scratch save folder, times four places by day and dusk with the CPU/GPU split, and
  writes benchmark.txt to the persistent data folder. `-sh-journey <save.json>` measures a real, grown Haven instead (plus its
  buildings' middle and the saved spot) and ends with what each part costs (trees, shadows, ground, grass, post, occlusion culling
  switched off one at a time). Frames are timed uncapped (vsync hides the headroom) with draw counters, and each place leaves a
  profiler capture (`benchmark-<mode>-<n>.raw`) for `ProfilerDriver.LoadProfile`. `-force-d3d12` compares DX12. Findings:
  Docs/PerformanceResearch_2026-11-30.md.

## Drawing a large world from a top-down camera

Measured in the 1 km Haven (editor, 1080p). Far from home, frames took 28–31 ms against 13 ms at home. Almost all of the difference was the tessellated, displaced terrain and the trees' shadows; scripts cost about 1 ms. What each fix does:
- **One terrain pass** (`Shaders/Terrain/WorldTerrainAllLayers.hlsl`, `_WORLD_ALL_LAYERS`). Unity draws a terrain four layers to a pass, and on `Terrain (World)` every pass is tessellated and displaced again, so the woods (paint in three passes) cost about three times the meadows (one). `TerrainSurface` binds every *painted* layer's own textures (nothing copied or resampled) plus a small settings table to the terrain's property block, and sets the keyword on its material. The first pass then mixes all of them, and the add passes are culled in the hull (`WorldPatchCulled`). At most 14 painted layers fit, because a shader reads at most 64 textures; a terrain painting more keeps four to a pass. A terrain holds at most **16 layers in all** (the user, 2026-12-11: past that the game slows; the relief covers only the first 16): every tool adds a ground through `Editor/Level/Tools/TerrainLayerSlots.Ensure`, which on a full terrain takes an unpainted slot so no paint moves, and **Safe Haven › World › Fit Ground Layers to 16** (`TerrainLayerSlots.Fit`) compacts one already past it. Images match the four-per-pass drawing (mean difference under 1 per channel where no trees move).
- **Relief round the player** (`TerrainDetailFocus`, set by `PlayerCameraController`). Tessellation fades by distance from the player (`_DetailFocusNear`/`_DetailFocusFar`, 15–25 m), not only from the camera, which hangs 20–40 m up. Mesh Surface props follow the same focus. Edit mode keeps the camera fade.
- **Nothing tessellated off screen** (`WorldPatchCulled`). Triangles wholly outside the view (the camera's, or a shadow cascade's) get a tessellation factor of 0. So do add-pass triangles where that pass's layers have no paint.
- **Tree shadows from a lighter level** (`Editor/Environment/TreeShadowProxies`, run by `VegetationPackConverter.Tree`). The two finest LODs stop casting and carry a shadows-only copy of LOD2. The terrain draws these to the shadow map only (checked by tinting them red: no red pixels on screen). `TreeParts` and the interaction outline skip them.
- **Tessellation target 6 px** (was 4) on the World terrain materials.
- **Tessellation target 10 px, cap 16** (2026-11-11; was 6 px and 64). From the game camera the pixel target decides the subdivision, not the cap. In the misty woods at 4K (Editor, 8x MSAA) a cap of 64 and of 16 both cost 19.7 ms of GPU a frame, and 10 px cost 17.2 ms with no visible change. The ground was about 10 ms of the frame, tessellation about 6.5 ms of that. Terrain Detail's lower steps divide the pixel target by `_TerrainDetailQuality.y` as well as scaling the cap. Scaling only the cap left Balanced costing the same as Ultra (21.9 vs 21.8 ms). Afterwards, relief cost over Off went from 8.3 to 5.5 ms on Ultra and from 8.4 to 3.7 ms on Balanced; Low stayed at almost nothing.

Result: the woods went from 28–31 ms to 13–18 ms, and home from 13.3 ms to 12.3 ms.

Profiled again on 2026-11-10 after the Haven's rework (Editor profiler, main thread; read the hierarchy, not summed marker recorders: those add in worker threads' job time, which made shadow culling look like 6 ms of the frame when it was none of the main thread's):
- **Props are one renderer a LOD level** (`VegetationPackConverter.Optimise`, run by `Prop` and by **Safe Haven › World › Optimise Props**): `MergeLodParts` joins a level's pieces into one mesh (a pile of pebbles was 33 renderers, a crag 24; the scene went from 49,000 objects to 31,300), `TrimShadows` stops levels only seen past any shadow from casting, and `DropStaticObstacle` takes the NavMeshObstacle off what can never be mined or felled. Unity's bake leaves out anything carrying an obstacle, so those rocks were only steered round frame by frame; without one the bake cuts round their colliders (2,353 obstacles to 811, the NavMesh's update 1.8 ms to 0.6 ms). Traps: set a joined mesh's index format before combining (changing it after empties the mesh), and switch `MeshSurface` off while a renderer's mesh changes, or it pads the old piece's bounds and the LOD group is measured from them.
- **The sky-occlusion camera's terrain data is kept** (`SkyOcclusionMap`: `Terrain.keepUnusedRenderingResources`). The camera draws only when the player has moved 12 m, and a terrain throws away what it built for a camera that has not drawn for a few frames: with 130,000 trees each draw rebuilt it, a 160 ms frame every couple of seconds of walking. Kept, the draw is 6 ms.
- **A river answers "is this point in me" from the stretches near it** (`WaterSurface.NearestInReach`): its centreline in runs of 12 points with a box each. It used to walk the whole line (1,400-1,800 points) for every `WaterInteractor` every frame, 2.1 ms. In Play each water's box is asked first (`WaterSurface.TryFindInPlay`, the boxes worked out once a frame; 2026-12-12).
- Left as found: the terrain's mask maps stay uncompressed (block compression steps the height, which tessellation shows); triangles in the woods follow the tessellation target and the screen's size, not the LOD bias; about 2 KB of garbage a frame (`ExperienceHud.LateUpdate` 768 B of it).

Also: `TerrainDisplacementEditor.Apply` displaces the first 16 layers of a terrain with more, instead of refusing it. The refusal had left the Haven's relief tiled for its old 400 m size at 1 km.

## The Haven world: generated as a baseline

**Safe Haven › World › Generate Haven World** (`Editor/Level/HavenWorld/HavenWorldGenerator`) builds the Haven's world from `Data/World/Safe Haven/Haven World Recipe.asset` (`HavenWorldRecipe`, set up by `AgentScripts/BuildHavenWorldRecipe.cs`; the older `BuildHavenWorld.cs` built the previous 400 m Haven by hand-coded features) through a `HavenWorldPlan` (runtime, plain C#, seeded: `HavenWorldPlan.Make(recipe, seed)`, so a new game could later roll its own Haven). Rings from the portal: a gentle buildable middle (the ward reaches about 50 m), the Haven's meadows and maple groves, then the Misty Woods; a lake with islands and a mountain in their own directions; a rim at the edge. It reuses the World Builder for everything it has a feature for: rivers, paths (radials, a ring, spurs to places), outcrops and mountain cliffs, ravines and groves are ordinary features, each copied from the scene's own tuned feature of its kind (`EditorUtility.CopySerialized`, per-knot values cleared) and built by `WorldBuilder.BuildChanged`. Around them it lays the land's shape, the ground (the Haven's and the Dark Forest's paint rules blended by distance, via `WorldPaint.RuleWeight`; layers matched by name), the lake and ponds (`RaidLayoutPond` shapes, still `WaterSurface`), the woods as terrain trees (`RaidMapSurface.Scatter` with the raids' map definition, so trees are felled and rocks mined as in raids), grass (`GrassSetup.FillByGround`), points of interest, creature spawn zones (`MobSpawnZone`, by distance band) and resource points (`RandomResourceNode`, Stable Pick, higher tiers further out). Three steps, `Prepare`, `Build`, `Finish`, each runnable alone; it keeps 05 Gameplay, 06 Story & Events and the overgrowth, and never saves the scene. Measured on 1 km: Prepare 21 s, Build 26 s, Finish 24 s (navmesh), all on the main thread. `WorldBuilder.ClearTrees` buckets the trees in a 32 m grid and visits only the cells along each open line (or a loop's box): 150 000 trees, 46 features, 177 s to 3.3 s.

Reworked 2026-11-10 for a camera that looks down (the thinking: [the Haven world's design](../../../Docs/HavenWorldDesign.md)):
- **Terraces** (`HavenWorldPlan.Ground`, `.Terraces`). `Land` is the smooth land (a climb out from the Haven that swells and sinks, the mountain, the rim, with the lake's valley, each mere's shelf, the bog's basin and a valley along each road pressed in); `Terraced` steps it into benches `terraceStep` apart with a face `riserWidth` wide whatever the land's own slope; `Tier`/`OneBench` say which bench a point is on. The cliff lines are traced from `Land` by marching squares (`Contours`). `BuildRamps` (once every path is laid) stamps a ramp field (`RampAt`: the face drawn out to `rampLength` along paths), places scrambles along each cliff and keeps what is left as `Cliffs`, only where a cliff is walked beside (`cliffRockNear`): the generator makes those `CliffFeature`s with Shaping Cut (the plan has already stepped the ground, so Cut only sharpens, paints and stands rock), and the rest are terrain alone. `FindReachable` flood-fills what can be walked to; nodes, zones and scenes are only placed there.
- **Water** (`.Water`): the lake one bench under the Haven so everything runs to it; `Meres` (smaller lakes, `HavenMere`) with islands; the bog (`BogWeight`, a basin one bench under the lowest land round it, hummocks and pools from noise under one level water sheet); rivers and streams by index (`RiverWidths`, a stream is a narrow `RiverFeature`), `Meander`, `PlaceFalls` (knots just above and below each cliff a river comes down), `PlaceMouths` (a scoured fan in the bed where a river runs into still water, painted with the river's gravel).
- **River mouths.** `WaterSurface.SetShoreline` gives still water its true outline; `RiverBuilder` runs rivers in to that instead of the mesh's bounding box (a turned lake's box reached 30 m past the water, and rivers stopped there, on dry land). A river's water now runs 3.5 m out over the pond's and fades (vertex alpha, the material's Edge Fade from Vertex Alpha), and the generator's still-water meshes fade over their last 2 m, so no edge lies across a mouth.
- **Somewhere to go** (`.Paths`, `.AlongTheWay`): a road each to the lake, the mountain and the bog (and on into it by a causeway); `RoadEnds` take the places marked At Road's End; `LinkPlaces` and `gladeLinks` give places and glades a second way out. `Interesting` says whether a walker has something to come across; scenes are set beside a path wherever one has not for `trailSceneSpacing`. `MeasureWays` reports `LongestDullWalk`, `DullWalks`, `DeadEnds`, `EmptyGround`; `HavenWorldPlanTests` holds them.
- **Places** may stand at a road's end, on a shore, in the bog or in the Haven's meadows (`HavenPointOfInterest`), are levelled (`Poi.Land`, so no cliff runs through one) and give resource points round their clearing (`rewards`). `Around` samples out to the corners of the square world.
- **Game** (`HavenCreatureBand.peaceful`): zones in the meadows and the open glades that fill by day too; `MonsterDefinition` › Game › Timid and `MonsterAI.Timid` make a creature run when struck or when it sees the player (Deer, Stag, Fox, Wild Boar: `AgentScripts/BuildGame.cs`, Faction Neutral). A glade with game gets no `WildlifeHerd`.
- **Mist where the woods are** (`HavenWorldPlan.MistAt` → `HavenWorldGenerator.BakeMist` → `TerrainMist` › Region Map/Amount → `Atmosphere.shader` `_TerrainMistRegionTex`): the mist's density is at least Region Amount where the map is white, whatever the weather.
- **The planner** (`Editor/Level/HavenWorld/HavenWorldPlannerWindow`, `HavenWorldPreview`; `AgentScripts/ProbeHavenPlan.cs` for a picture from the command line): draws a plan as a map and counts it, in about a second, without touching the scene.
- New features start as copies of the scene's own (the template), so the generator sets every setting that differs by kind (river or stream, cliff or outcrop) rather than trusting what the template happened to be.
- **A bigger world is tried in a prototype, never in the Haven** (Docs/HavenWorldMapPlan_2026-12-11.md, step 1). Safe Haven › World › Haven Prototype › Make Prototype Scene (`HavenPrototypeScene`) copies the saved `SafeHaven.unity` to `Prototypes/Haven World/HavenWorldPrototype.unity` (git ignores the folder) with its own copy of everything it reaches in the Haven's folders (`Art/Terrain/SafeHaven`, `Data/World/Safe Haven`, `Scenes/SafeHaven`) and of any shared asset holding one, pointed at the copies by GUID; a plain scene copy would share the terrain data, stash, masks, grass and mist maps, so any build there would write the Haven. NavMesh data is never copied (binary, it holds the terrain's data; a rebake deletes the asset its surface held): the prototype bakes its own. A leak check refuses a copy still reaching a Haven file, and **Check Prototype For Haven Files** also checks the other way (the Haven reaching a prototype file). Pickers offer a prototype's copies only while a prototype is open (`HavenPrototypeScene.Offered`); the Haven generator refuses to run in a prototype, and a NavMesh rebake refuses while the Haven is open beside one. Land tiles beside the Haven's come from a `LandTileRecipe` through `LandTilePlan` (benches on levels a terrace step apart on a jittered grid's cells, a cliff line where two meet, a scramble about the middle of each shared edge, the shared edge eased into the Haven's heights). **Make Land Tile** (`HavenLandTile`) builds such a tile in a prototype only:
  - its own terrain data, material, mist map and stash, after the Haven's in the hierarchy;
  - the Haven's rim opened once, as a hand edit the World Builder keeps;
  - woods and grass;
  - a road routed by `LandTileRoute` (A* on slope, near-cliff cost) and built as a `PathFeature` across both terrains;
  - a ravine bridged by an `OverpassFeature`;
  - a stretch of forest wall (`LandTileWall`): fringe, thicket, deep forest, a skirt terrain, box colliders on the World Edge
    layer and Not-Walkable volumes.

  `WorldPaint.Apply` paints a region by a share per cell, for eased seams.
- **The Haven's world as lands** (2026-12-12, map plan step 2; plan only, nothing touches a scene; tests `HavenWorldMapTests`).
  `HavenWorldMapRecipe` (runtime assembly, `Data/World/Lands/Haven World Map.asset`) holds:
  - the world's rectangle of tiles;
  - a land map PNG (`Haven World Lands.png`, a pixel per Metres Per Pixel from the south-west corner, each colour a land's key);
  - the keep mask (the Haven's recipe and terrain, keep radius, the lake, keep points);
  - bench, border, wall and way settings;
  - a `WorldLand` per land: ring, levels, woods, paint rules, grounds, border grounds, mist, and its places, creatures, resources and
    scenes (the Haven's own `HavenPointOfInterest`/`HavenCreatureBand`/`HavenResourceBand`).

  `HavenWorldMap` (editor, plain C#, seeded; partial files Benches, Water, Rivers, Fords, Ways, Sources, Measures) plans it:
  - **Benches:** the land tile's benches (`LandTilePlan`'s model) over the whole world. Each bench's land comes from the picture.
    `RaiseBorders` steps one bench where two lands meet on one level. A point's land is its bench's (`LandOf`; the home land inside
    the keep).
  - **Keep:** `KeepWeight` blends today's Haven (`HavenWorldPlan.Height`) in and fades to nothing at the Haven tile's seams.
    `KeepHavenWays` keeps its paths inside the mask and its roads up to the mask's edge.
  - **Water** (step 3.2; tests `HavenWorldMapWaterTests`). The recipe's rivers (stops, lakes at stops, into the Haven's lake or not) and
    each land's meres and springs. It has its own random stream, so water changes nothing else a seed places.
    - **Levels:** `RunWater` takes each river over the bench graph (climbs are dear), then `SettleLevels` only lowers benches until a
      river never rises, a lake's benches are level and neighbours are a step apart. Wet benches stay out of `RaiseBorders`.
    - **Lines:** `DrawRivers` draws lakes by marching out over level ground (`ShapeLakes`), then the rivers, with four knots at each
      fall. An edge water falls over has no scramble (`Closed`).
    - **Grid:** `SampleWater` puts the distance to water and the too-deep cells on the ground grid. Routes bar lakes, find rivers dear
      except at crossings (`LandTileRoute.Find`'s `dearer`) and bend round shores (`KeepOffLakes`). Places, glades and zones keep clear.
    - **Crossings:** `CrossWater` lays a way square over deep water: a trunk road on a bridge (`BridgeSpans`, `RaidBridgeFit`), others on
      a ford, and near an existing crossing over that one. `FordRivers` adds the rivers' own fords. `ShapeFords` runs last, because it
      moves the rivers' knots.
    - What was asked for and not found is in `WaterProblems`.
  - **Roads and borders:** `PlaceRoads` lays a trunk road to each stretch of a land, in ring order, ending at a boundary stone
    (`Stones`). Then `CloseBorders` closes each border's scrambles except its crossings (where the roads cross, a few spread along).
    The 5 m ground grid (`SampleGround`) is sampled again with the cliffs whole.
  - **Content:** places, glades, spurs and trails (`RouteNear`, `LandTileRoute.Find` with `OnBorderCliff` barred, from a way in the
    point's own land first), zones, nodes and scenes. A land's Roads On run out to its At Road End places.
  - **What leads on** (`.Sources`; Docs/WorldProgressionDesign_2026-12-12.md). From a random row of its own:
    - `PlaceSources` puts each land's `WorldTraceSource`s (the raids' known Trace sources) where its spot asks: by the road, at a ford, by
      the water or off the road, so many metres into the land. `ZoneFits` keeps creatures `SourceCalm` away. One without a spot is in
      `SourceProblems`.
    - `LinkHighPlaces` gives a lookout a second way back to the road. `LinkStones` gives each boundary stone at least Ways At Stone.
    - `MarkForks` finds where roads and spurs leave a trunk road, puts a Fork Mark in the widest gap and a Fore Sign 25-35 m before it.
  - **Measures:** reach, dull walks, dead ends, empty ground and water (share, lakes, falls, fords, bridges, ways in deep water) per land; crossings and open metres per border. Per tile, painted
    layers and slots (`MeasureTiles`: all of the holder's layers, the others' border grounds, every tile's layers and the ways'
    ground; on the Haven's tile the live terrain's painted layers, `TerrainLayerSlots.Painted`).

  `HavenWorldMapPreview` draws it and writes the stats. `HavenWorldMapWindow` (Safe Haven › World › Haven World Map Planner) shows
  them and replans on a change (the Haven's plan kept until its recipe changes). It also paints lands onto the PNG (Undo Stroke)
  and takes keep points from the open Haven scene's story objects. `HavenWorldPreview.Canvas` (internal) draws on a picture of any
  size and origin for both previews.
- **The world's tiles** (2026-12-12, map plan steps 3.1, 3.2 and 3.4; tests `HavenWorldTilesTests`). Safe Haven › World › Haven Prototype ›
  Make World Prototype Scene makes a second prototype, `Prototypes/Haven World R/HavenWorldR.unity` (step 1's prototype stays for
  its loop test). **Make World Tiles** (`HavenWorldTiles`, partial files Paint, Woods, Water and Places) builds a terrain for every tile of the plan
  beside the Haven's, in that prototype only, each with its own data, material and stash under `World Tiles/World Tile x,y`:
  - **Ground:** `HavenWorldMap.Height`, eased from the Haven terrain's edge (`HavenWorldTiles.Rim`: the nearest edge's height, a
    corner's beyond it). `HavenWorldTiles.Seam` sets how far: at least 60 m, wider where the Haven stands high above the benches,
    so the flank is no steeper than 30° (up to 250 m, spread along the edge). A tile next to one already built is stitched to its
    edge over a 30 m band.
  - **Paint**, within the layers the planner counted (`TileReport.Layers`): the every-tile rock under everything, then each land that
    reaches the tile or lies within `HavenWorldMap.LandBlend` (6 m) of it, painted by itself on the ground as it was and mixed by
    blurred shares that add up to 1 (`PaintMixed`; no land's order matters, so two tiles agree at a seam), cliffs last. A land brings
    all its grounds while the tile stays within `HavenWorldMap.PaintedMost` (14) painted layers (`TileReport.Whole`), else its border
    grounds only.
  - **Woods:** each land's map definition scattered (`RaidMapSurface.Scatter`) and kept on that land's ground, with glades,
    places, stones, ways and cliff feet kept clear; grass by ground; mist per land, eased into the Haven's.
  - **What stands there** (`.Places`, under "World Places", laid after the ways and water): the plan's places, boundary stones, signs and
    scenes; each source as its look and a renewing `LandFind` (id `source.<trace id>`); and `RaidTraceRules` from the recipe's Raid Ways.
    Nothing on the Haven's own tile before step 5.
  - **The Haven's east and north rims** are opened once each (`HavenLandTile.OpenRim`, here with a paint callback that paints the
    land just across the seam), marked by a text file.
  - **The world's edge** (`.Edge`, map plan step 4; tests `WorldEdgeTests`). `WorldEdgeLine` is the closed wall line from the plan, with the
    depth of any point from it. Along it each tile gets a strip, a fringe, a thicket and deep forest (`PlantEdge`; every random number is
    drawn before a tile is asked, so both sides of a seam plant the same wall), and the Haven's tile the thicket alone. `LayEdge` lays
    `WorldEdge` on `StopLine` and Not-Walkable volumes from there outwards.
  - **`WorldEdge`** (runtime, `Level/World`) keeps the player inside by the line, with no colliders (some 70 queries ask every layer).
    `PlayerMovement` asks `Hold` for each step, LateUpdate puts right what else moved them, seats are left alone. `Allows` and `Keep` do
    nothing in a scene without an edge: whatever moves something off the NavMesh there must ask one of them (a ridden horse's
    crossing and the raven do).
  - **Ways and water:** a `PathFeature` for each way that reaches past the Haven's tile, and under "World Water" a `LakeFeature` or
    `RiverFeature` for each lake, river and stream. The World Builder builds them together, once, without undo
    (`WorldBuilder.WithoutUndo`: whole-terrain records of six 1 km terrains overflowed Unity's undo stack). Paths build first, so a
    ford lies over its path. `LevelsOnGround` brings the plan's water levels down to the lower bank of the ground as made. A river's
    line is laid before its knot values (`ShapeRiver`): the World Builder moves the values with each knot put in. Bridges
    ("World Bridges") are set on the built ground.

  It makes all tiles, or only the selected one, after taking what stands as built (`WorldBuilder.SettleAndResume`). The ways, the
  water and every tile to be made again are removed first, so a new tile is stitched only to ground that stays. Undo is cleared after each
  tile. A failure saves what was made and says so.

What the Haven world keeps safe and remembers:
- **Spawn zones near home** (`MobSpawnZone.ConfigureHome`): the generator's zones refill only at night (`NightSettings.IsDark`) and never while the ward's edge (`HomePortal.WardRadius`) plus 120 m reaches them, so the ward growing over a zone quietly turns it off.
- **Felled woods** (`TerrainTreeMemory`, an `ISaveable` on the terrain's `SaveableEntity`): saves `TerrainTreeFelling.FelledNow()` (tree index and seconds left to regrow) and restores it with `RestoreFelled`; a save from a different tree count (a regenerated world) is ignored rather than felling the wrong trees. With **Keep Felled** (the Haven) nothing comes back by itself.
- **Small trees and saplings**: a painted tree shorter than `TreeChoppingSettings` › Small Tree Height (6 m) gets the Small Tree Proxy instead of the felling one: the Young Tree node, broken down by hand ("Break down", `InteractionVerb`) for sticks and a Cedar Sapling, gone for good at home. Felling a tree also gives a sapling (the Tree node's yields). A sapling (`SaplingDefinition` on the item: what it grows into, days, room) is planted at home by right-click (`ItemInventory.Plant`): `PlantedTrees` (ISaveable, on the Haven terrain) adds it to the terrain's runtime copy after the trees it was made with, so the terrain draws it and the felling stand-ins work on it (small: broken down; grown: felled). Growth is a scale from the in-game day (`SettlementState.DaysPassed` and the hour), set for all planted trees every 4 s, no distance checks; `TerrainTreeMemory` keeps only the trees the terrain was made with (`PlantedTrees.BaseCount`), and a planted tree that comes down leaves the list. Content: `AgentScripts/BuildSaplings.cs`.
- **Edge of the world:** the rim rises into a broken, ridged crest (`HavenWorldPlan.Ground`), steep enough to paint as rock, not a smooth wall.

The woods are laid out as rooms and corridors, read from the top-down camera:
- **Paths by kind** (`HavenWorldPlan.PathKind`, parallel to `Paths`): main roads, the ring, spurs to places, outer loops between neighbouring roads (`PlaceOuterLoops`) and woodland trails. Each kind has its own width (`roadWidth` … `trailWidth`). `TrailClear` checks a trail every 4 m against water, ravines, outcrops, places, the mountain's steeps and the Haven's ring.
- **Glades** (`Glade`: Meadow, Rocky, Lair, Wet; ragged rim via `Open`) are open rooms joined to the network by a trail, sometimes two (`gladeLinks`). Spawn zones take lair glades first, then any dry one (`PlaceZones`). Half the resource clusters go to a glade that suits them (`TryGladeCluster`). Wet glades hold a pool, and some hold a lone landmark tree (`gladeLandmarks`). They are painted with the Haven's meadow ground, so they show as bright rooms.
- **Corridors:** the generator's `Corridors` stamps a tree-free verge beside each tread (scatter clearing 0.45: no trees, undergrowth kept, because cedar crowns spread 4–6 m) and thins the woods for `pathClearing` metres past it.
- **Paths look worn, not ruled** (`PathFeature` natural look, off by default): `widthWander`, `patchiness`, `shoulder` (a lip that catches the light), `raggedGrass`, the Mossy Forest's `Path Edge` palette, and `gradeSmoothing`. A graded path (20–30 m) cuts into rises and fills dips, with banks of 1.6 m per metre of cut (capped at `MaxBank`, which is added to `Reach` so partial rebuilds never clip them).
- **Rivers run downhill in valleys:** `LevelRivers` gives each knot the lowest ground met so far, never under the lake. `RiverValley` (in `Height`) brings the ground down to it, with sides that widen with the cut. The generator puts the river's knots at those levels in `SplineHeight` mode. With `FollowGround`, a running minimum of the shaped terrain had dragged one river 3 m under its valley for the rest of its course. Every path crossing gets a knot of its own (`Fords`), shallow and wide.
- **Readable relief:** the woods' ridges have rounded crests. Their sharp V-crests left 17% of the woods steeper than the trees' 36°, and those bare pale ribbons read as paths; now it is 2.7%. The generator also mosses steep woods slopes instead of leaving them to tan litter.

Measured on seed 1: paths over 20° fell from 15% to 4.5% of samples, and over 30° from 6% to under 1% (what is left is mostly the mountain road). Cedars within 2–4 m of a path's centre are down to 0.14 of the deep woods' density.

Read from the top-down camera (measured at 12 spots: tree crowns covered 62–82% of the screen on woods trails, ravine edges and the Woodland Camp):
- **Canopy cutaway** (`SeeThroughCanopyClip` in `Shaders/SeeThrough/SeeThrough.hlsl`, used by Tree Wind's leaf cards; set by `SeeThrough`): a leaf above the crown start (2.5 m over the player's feet) stipples away when the camera's line through it lands within 14 m of the player. Bark, undergrowth and shadows stay.
- **Ravine rims:** bare at the lip, no trees for `rimClearing` metres beyond it, and stones (`rimStones`) every `rimStoneSpacing` metres along it, found by walking out from the floor to where the ground stops falling.
- **Places** keep `crownMargin` metres more free of trees.
- **Along the way** (`HavenWorldPlan.PlaceJunctions`, `PlaceTrailScenes`, `PlaceGladeDressing`; planned last, so nothing else moves; prefabs from `AgentScripts/BuildHavenWayScenes.cs`): a cairn where each trail leaves another path, a small scene every 60–90 m beside woods paths (none mineable), and each glade dressed for its kind. Landmark trees stand in 70% of glades.
- **Character fill light** (`CharacterFillLight`, on the player): a soft point light on rendering layer 7 that only the player and creatures (`MonsterAI.Awake` marks them) receive, so figures read against the dark woods' floor.

CC0 models for it (Poly Haven, `Art/Vegetation/Haven World/Downloaded`, see its LICENSE.txt) are converted by `AgentScripts/BuildHavenWorldProps.cs`: each download gets a source material and a mask the mesh shader reads (made from Poly Haven's ARM map), is wrapped in an identity-root source prefab (a single-mesh FBX keeps its ×100 scale and 270° turn on its root, which `VegetationPackConverter.Prop` resets) and converted. The results: four mountain rocks (`HavenWorldRecipe.mountainRocks`, strewn by `HavenWorldPlan.PlaceMountainRocks`, planned last so they move nothing else; rock faces turn their open side downhill by their area-weighted normal, and the terrain trees under them are cleared), the Boat Landing (`Prefabs/World`, the pier's straight sections and mooring gantry lowered to a 0.55 m deck, placed by `PlaceLandings` at the lake path's shore and the island with a place) and the Woodland Camp point of interest (a stone fire pit with the Misty Woods' logs, a stump, kindling and a mineable boulder).

## What only raids give

GDD §7.7. **Relics** are enchantments of the `Relic` school (`RelicSettings`, `Data/Essence/Relics`), so a relic keeps its name, tooltip, save and empowering from the enchantment system. What makes them different is `EnchantmentDefinition.Effects`: `RelicEffect`s, which are stateless because one object serves every wearer. `Attach` starts one on a wearer (`PlayerRelics`, added by `PlayerEquipment`) and returns what ends it, and anything it remembers lives in that closure. The altar skips relics (`AltarWork.Enchanting`). `RelicSettings.Grant` is the way in: rumour outcomes (`GiveRelicOutcome`), `LootCache` (`CacheChance`) and `LootOnDeath.relicChance` (the Old Moss Troll).

**Rumours** are `RaidRumourDefinition`s in the raid's Raid Rumours system: a briefing line, conditions (`CanComeUp`) and a `RaidEventDefinition`, so a rumour's site, choices and outcomes are an ordinary raid event with weight 0. `RaidRumours.For` picks them from the seed, so the briefing and `RaidRumourDirector` agree without storing anything. `RaidEventDirector.BeginAt` stands each at a `RaidMap.RumourSpots` place; pinned sites don't count against the random events. The draw goes in passes: whoever is sought (Seeks), then the other urgent by weight, then the rest (2026-12-12; the urgent took the places in the pool's order). `RaidRumours.WaitsForDark` names a rescue only the hour keeps away, and `RaidPlan.ToggleWaitForDark` gives the run a dusk seed of its own, pinned apart from the day's. A map's own standing sites (a valley's bridge tolls, `RaidBridgeToll`, on the bank the trail comes from, facing the bridge) are stood by `RaidEventDirector.Stand` in every game, a friend's too: not rumours (`StandingSites`, not `PinnedSites`), their beacon hidden beyond a rumour's 40 m, and their event (warning, sound, the raid's log) begins only when the player first comes that close; the maps mark them from then on. A rumour's reward is an outcome: `GiveRelicOutcome`, `RescueResidentOutcome`, `WeakenBreachOutcome`, or Give Loot for a found item. A site a quest counts raises its event's **Raises When Chosen** Story Event on any choice (`RaidEventDefinition.RaisesWhenChosen`, a `[RaisedByGame]` field the quest audit sees): Act II's snow door and wrong door (2026-11-21, `SecondActTests`), where each beat is an urgent rumour while its quest runs.

**People** are the expedition's residents, with jobs that are plain numbers on `JobDefinition` (`ExtraRumours`, `GearRepairDiscount`, `BuildingRepairDiscount`, `WardHealth`, `RaidSeconds`), read through `SettlementState.JobBonus` by the system each one concerns. **Knowledge and living things** are blueprint items with **Learned At Home** set: `ItemInventory` refuses them during a raid, so they are at risk until extracted. **Blows against a breach** are `SettlementState.BreachWeakening`, saved, read by `WardBreachDirector` and cleared when a breach is won. **Essence** stays a raid's: `NightProwlers` sets `LootOnDeath.WithholdsEssence`.

Content: `AgentScripts/BuildRaidReasons.cs` (after BuildRaidEvents and BuildRaidLayout).

## Raids with a reason from home

- **The Haven's asks** (`HavenRequestDefinition` in `Data/Settlement/Requests`, `Resources/HavenRequestSettings`; content by `AgentScripts/BuildHavenRequests.cs`): residents (or the Haven as a whole) ask for what only raids give, for example Bjarne asks for iron ore and Ingrid for bog venom. Each ask has a reward (an item, coin, experience, the blight eased). Up to three stand at once, never two from one person, and only from people who live there and in the ask's season (`HavenRequestSettings.Choose`, seeded by the day, so a reload asks the same). They are saved as `SettlementState.Requests`.
- **Where they show:** in the raid planner's briefing, under the rumours, with how much is home already (`HavenRequestBoard.BriefingLines`), and in the asker's words in passing (`ResidentAsides`).
- **Handing in:** `HavenRequestBoard` (SafeHaven › 05 Gameplay). An ask of someone living here is handed to them in talk, once what it wants is home in the bag or the stash (`HavenRequestBoard.AddHandIn` on their page, `ResidentNpc.AddTopics`; the player is told once that it is ready). The Haven's own asks (no asker, or one no longer here) are answered at once. Every bare piece, bag then stash, goes before one the player has empowered or enchanted (`ItemContainer.Remove(..., worked)`), and the line warns when a worked piece would have to go. Rewards go bag, stash, feet (`ItemDelivery`). New asks come with the next homecoming.
- **Staying on pays:** each danger stage has a **Loot Bonus** (`RaidStage`, Misty Woods +25/50/80%), and its message says so. `RaidDirector.StageLoot` multiplies what caches and events hold (`LootCache`, `RaidEventOutcomes`), the essence creatures drop and, since 2026-11-22, their item drops too (`LootOnDeath`).

## The raid's end: overtime, Mist-touched, gather bonus, veins (2026-11-22)

Built from Docs/RaidLoopResearch_2026-11-22.md and the user's answers; settings in `Resources/RaidPacingSettings` (`RaidPacingSettings`), stage values on each `RaidStage`. Unplayed. Tests: `RaidPacingTests`.
- **Overtime and the portals** (the user: "a portal, like the one in Haven, is in the center of the stone. It activates when the time runs out... we can choose to stay"): `RaidSession.Tick(dt, holdAtZero, overtimeSeconds)` keeps running past the clock into `Overtime` (180 s); `PlayedSeconds` = clock + overtime and is what `RaidFinished` reports. `RaidDirector.InOvertime` / `OvertimeLeft` / `OvertimeAllowed` (not a boss encounter). In overtime every `ExtractionPoint` reads Open (`IsPortal`), shows the Haven portal's Active Look at its centre (Portal Look, scaled and lifted, colliders removed) and its verb is "Step through the portal": one press, no hold. Warnings at 60/30/10 s; then `TimeExpired` as before. The old "an open circle holds the clock at zero" stays only when Overtime Seconds is 0.
- **Mist-touched** (the user: the risk of staying is "a debuff on the player", not more enemies): `RaidStage` › Mist Penalties (every stage lists all of it) plus one Mist Step Penalties per 30 s of overtime (`MistStepsAt`), summed per stat (`StatBonus.Combine`) and put on the player's `StatSheet` under one source (`RaidDirector.UpdateMist`); lifted as the raid ends or is turned back from (`LiftMist`). The HUD's risk line says "Mist-touched: …".
- **Gather bonus and its cost** (answer 2): `RaidStage` › Gather Bonus (+15/30/50%) on every node, tree and stone: `ResourceSource.YieldNow` = `RaidDirector.StageGatherNow` × a vein's own, used by `GrantTo`, `GrantItems` (felled logs, rounded by chance) and `GrantExtra` (bursts). Each node gathered while it is up wears its tool by Tool Wear Per Bonus × the bonus (`PlayerGathering.OnHarvested`). The clock shows a gold "×1.15" beside it and the stage line says "×1.15 gathering · tools wear more" (`RaidHudView`).
- **Hold Scale:** `ExtractionPoint.Duration` × `RaidDirector.HoldScale` (1 / 0.8 / 0.6 / 0.4 by stage): late exits are a sprint.
- **No regrowth in a raid** (answer 6): `GatheringNodeDefinition.RegrowsAfter` is 0 when `Place.OnRaid`, Respawn Seconds at home; `ResourceNode`, `ChoppableTree` and `TerrainNodeHarvesting` read it. New ore comes from **veins** instead: a stage with Veins (`StageReveal.SproutVeins`) places Veins Each (2) of the tier's ore (Vein Node By Tier: copper, iron, moonsilver) 70-140 m away and 50 m from exits, ×1.5 (`ResourceSource.VeinYield`), with Vein Guards (2) creatures of the raid's tier from its Enemies spawn lists at home beside them (on a friend's run the host makes them, `CreatureSource.Remote`), gold on the minimap until mined (`StageReveal.Veins`, `MinimapHud`). Misty Woods, Troll Valley and Moss Marsh sprout them at their first two stages; copper and iron weights in their Resources lists were cut ×0.85 (moved, not added).
- **Rescues don't end the raid** (answer 1): a freed person standing in an open stone's circle gets a "Send home" prompt (`HomewardSpot`, a child with its own `Interactable`, like `TendSpot`); `RescuableTraveler.SendHome` moves them in at once (`ArriveHome`, shared with the extraction) and `RaidDirector.NoteSentHome` lists them with the rescued however the raid ends. Rescues from the second on (every rumour that Seeks someone) and two late rumours (Ledger at The Mist Stirs, the Rot's Heart at The Hunt) appear at a stage: `RaidRumourDefinition` › Appears At Stage, kept spots in `RaidRumourDirector.later`, an hourglass and "Later" in the briefing.
- **Time away** (answer 4): parties, outposts (`Territory.Turn`, scaled with `RaidParameters.ScaleAmount`) and the homecoming gift's chance (`AwayGifts.Draw` › share) pay `TimeAwayShare(seconds)`: half below 4 minutes, rising to all of it at 9; the news says so.
- **Well Rested lasts the raid** (#8): Comfort sets its size (`HavenReadiness.RestedShareAt`, all of it from HavenSettings › Rested Full Comfort, 6); it is given for the raid and ended by `RaidDirector.Finish` / `TurnBack` (`HavenReadiness.EndRest`).
- **Why players leave** (#1): log rows `StageBegan`, `ExitLit` (portal: negative seconds), `RevealOpened`, `EventChoice`, `BagAtEnd`, `NodesMined`, `Rescue`, `WhyHome`; the results screen's playtest-only "Why home?" card (five pictures, one tap; `RaidResultsScreen.WhyHome`, shown where the F1 menu is).
- **Not built:** the keeper's camp in an outpost land's raid (#10: Territory's regions name no raid yet), the stage bar under the clock and "Stayed for: +N" on the results (#5b, c).

## Traces: the lands open raids (2026-12-12, map plan step 1.5)

From Docs/WorldAndRaidsResearch_2026-12-11.md §4.1 and §7 (the user agreed to every recommended answer). Built for the Haven World prototype's loop test; the live Haven is unchanged, because SafeHaven.unity has no `RaidTraceRules`, so no raid asks for a Trace there. Unplayed. Tests: `RaidTracesTests`.
- **A Trace** is an item with **Raid Trace** set (`ItemDefinition.RaidTrace`, a `RaidTrace`: raid, tier, origin line, tale, darkness). `Data/Items/Traces`: Moss from the Old Barrow (Misty Woods I, tale Barrow Hoard) and Fang from the Old Den (Misty Woods I, tale Wolf Den).
- **Which raids ask for one:** the home scene's `RaidTraceRules` (`RaidTraceRules.Current`) lists them, each with where to look (the planner's line when none is in the bag). `RaidTraces.Asked` is false for encounters and without rules. The ward's tier gate stays beside it until the rules' **Ways Replace The Ward** is on (off so far, only for a home whose lands hold a source for every tier): the listed raids then ask for Trace and gear only, and a boss's first fight for its story and gear; rematches and unlisted raids keep the ward. `RaidLauncher.CheckWard(raid, difficulty)` / `WardHolds` is the one place that decides it (`HavenUnlocks` too), and `PortalTiers.Opens` says what a raise then gives. Forays still go by the portal's tier until it is decided what stands in for it (`RaidRecord` keeps raid, tier and omens of each return for that).
- **Paying:** `RaidLauncher.TryLaunch` picks one (`RaidTraces.Pick`: the one chosen in the planner, else a plain one; a Trace with a tale is never spent unasked, `RaidTraces.Undecided` asks for the choice) from the bag or the chests at home (`StoresOf`), and pays it through the `MaterialPool`, so a failed launch gives it back where it came from. **The way remembered** (`RaidTraceRules.Imprint`, 2026-12-12): once a Trace has been followed to a raid's tier (`NoteFollowed`), the way stands without one until a quest is done, when no plain Trace is held; the planner says so apart from the list ("The stones remember the way"). Its darkness joins the modifiers (the briefing's figures too, `RaidPlan.Rules`; friends find it through `RaidInvite.ModifiersFrom`); its tale's id goes to `RaidSession.Tales` (friends get it through `RaidInvite.tales`). `RaidRumours.For(..., tales)` puts a tale's rumour on top of the run's, past its usual gates (`CanComeUp(asTale: true)`).
- **Planner:** `RaidPlan.Trace` / `ChooseTrace` (which sets the tier to the Trace's); when the gear's tier has no Trace, `Settle` takes the nearest open tier below it, else above (`NearestOpen`). `RaidPreparationWindow` lists the destination's Traces first among the runes, with tier, darkness and its tale's site (named only when the tale will come up: a tale skips the usual draw's gates, but not, say, the Wolf Den's "no hound kept"); `TierOpen` / `DescribeTierNeeds` say what is missing (`RaidTraces.Missing`). Short of the gear score, the launch line adds the nearest way to it (`GearAdvice`: a piece in the bag or chests, else one that can be made at a station that stands).
- **Where they come from:** `TraceDrop`, an `IKillLootExtra` asked by `LootOnDeath.AddExtras` in both the bag and the body path, on the creatures a `LandCamp` stands: the elite's chance 0.5 with a pity count (sure on the 4th kill without one: `RaidTraces.RollWithPity`, saved as `CharacterProgress.PlainRunOf("trace:<raid>:<tier>")`), a guard's 0.08 without. `LandFind` is a place's Trace: taken once per character (`CharacterProgress` used stones, `SafeHaven:land:<id>`), shown in a `LootPile`. With **Renews** it is a way's known source: there whenever the character holds no plain Trace for that raid and tier, gone while they do, so no tier found once is ever lost to luck.
- **Land camps** (`LandCamp`) stand when the player first comes within Wake Distance (80 m), on the NavMesh and out of the light (`AvoidArea = IsLit`). Refill Minutes (15) after they are cleared they stand again, but only with the player Refill Away Distance (120 m) away. When a camp was cleared is kept across scene loads (a raid's return reloads home) for the session, not saved. A camp counts as stood only when a creature stood. The elite is an `EliteCreature` with `PaysRaidPrize = false`; the creatures withhold essence. Camps sleep while the player visits a friend.
- **Fewer basic goods from raids** (the user: "let's try lowering it a little bit. We can always tune that later"): `RaidPacingSettings` › Raid Basic Goods (0.85) on its Basic Goods list (oak wood, grey stone, sticks, small rocks, nettle fibre). `ResourceSource` cuts them by chance in `GrantTo`, `GrantItems` and `GrantExtra` while `RaidDirector.Current` is set; a harvest that gave some keeps at least one, and the lucky bonus (`GrantBonus`) is not cut.
- **Logging:** `PlaytestLog` rows LandEntered (first or again: the session's lands are kept across scene loads), LandLeft (`LandTileLog`, a Rect over the land, so remaking the tile keeps it), LandCampCleared, TraceFound (when a kill or find rolls it), TraceUsed (once the launch went).
- **Playing it:** Safe Haven › World › Haven Prototype › Play Loop Test (Isolated Saves), or Play World (Isolated Saves) for the world's tiles (`HavenPrototypePlay`): saves in a temp folder of its own (set again if scripts reload during Play), and the prototype is put on the build list for the session (a raid's launch and return load scenes by name). The editor's state before is kept in `Library/HavenPrototypePlay.json` and put back when Play stops, when Play didn't start, on quitting, or on the next load after a crash; `SafeHavenBuild` leaves anything under `Assets/_Project/Prototypes/` out regardless. `ProloguePreview` sets its own isolated saves again after a reload too.

## The user's batch of 2026-11-22 (spiders, breaches, the portal's tier II, home regrowth, bars)

Unplayed by hand; checked in Play from the CLI (both widows, the lasso, a breach's look and music). Tests: `SpidersBreachesPortalTests`, `SharedBarsAndCharcoalTests`, `RaidPacingTests`.
- **Two widows.** The old black widow is the **Giant Black Widow** (`Data/Monsters/GiantBlackWidow`, id `black_widow` kept for saves; tier II up in the Misty Woods, at most one a group) with a **web lasso** (`WidowLasso`, AttackDefinition › Lasso Seconds 4): a hit on the local player starts `WebLasso`, which holds the controls but Dodge, reels them to Grab Settings › Hold Distance and lets go when Dodge is hammered Presses To Escape times, at its time, or when the holder falls; FishingHud's struggle plate shows it as the Nøkken's. The new **Black Widow** is the giant's prefab at scale 0.5 with its own definition, stats (140 health), loot and shorter reach (tier I up). `SpiderLegs` scales its metres with the creature (`Size`) and can **lose legs**: a landed slash (not killing) cuts the nearest leg at Sever Chance (doubled for heavy or critical), at most Most Severed and half a side; the leg falls away as a loose piece, the gait skips it, the body sags and hitches toward the missing side, and `MonsterAI.SpeedScale` drops Slow Per Leg each. Only in the game that judges the blow (a friend's copy walks eight). Trap: a copied creature prefab keeps its Combatant's `baseStats` and LootOnDeath's `table`: swap them with the definition.
- **Misty Woods' creatures:** wolves, both widows, the Marsh Light (the wisp) and small moss trolls are the common ones; Root Guardians, rootlings, blight boars, mistwings, bog spitters and the rest are rarer and later. Escalations swap boars for widows and rootlings/mistwings for wisps.
- **Ward breaches.** Everyone at home fights (`DefenceSettings` › Everyone Fights Breaches): `GuardPosts.FightsAs` gives a guard their job's way, anyone else their raid companion's or the Breach Fighter (Fighter); those without a post hold the ring round the portal. Each wave fields `WardBreachSettings.Fielded` (×1.6, +12% a defender, at most 24; the roster comes round). `BreachMood` lays `Haven_Breach` (a Volume Profile) over the Haven as it is under way; `AudioSettings` › Breach plays over every other choice (`MusicRules.Choose` › breach), the raid's last-minute track until a breach track of its own is made (MiniMax Music 3 needs Unity closed).
- **The war band (2026-12-02, the user: breaches "mostly annoying... spread outside the walls... or they run up to the closest building").** `WardBreachDirector.Band`: each wave of a breach that threatens the home comes down one lane (said: "They gather to the north-west"), waits there until all of it is out plus Gather Seconds, then comes on together. Its objective (`BandObjective`): whoever close hurt it; the ward when the way is open (`WayOpen`: the navmesh path reaches it or ends within 8 m, the portal standing on a hole), Most At The Ward of them, the rest on whoever is near; else one breach point for all (`FindBreachPoint`: the standing wall piece or gate nearest where the path to the ward stops, Breach Point Reach); else the nearest building, then the player. `BreachHud` names where they gather and what they break. The portal fights back: a ward bolt (Holy, Ward Bolt Damage +25% a ward level, every Ward Bolt Seconds) at the attacker nearest the portal within Ward Bolt Range. Defenders' blows (`HitDetector.Walled`) and arrows (`ArrowProjectile`) pass the Haven's own wall pieces and gates; the attackers' don't. The portal's arch never stops a blow (it had kept every blow off the ward since 2026-11-18).
- **Fighting at the walls (2026-12-03).** `HavenWalls` is the one rule for the Haven's own wall pieces and gates (PlaceInLines or IsGate): `HitDetector.Walled`, `ArrowProjectile` and `CompanionWeapon.HasClearShot` let the Haven's side through them. A band's shooters (`MonsterAI.Shoots`; every wave of a home-threatening breach has one, `WardBreachTests`) get `OverWallsRadius` (Thrown Shot Radius): a straight shot a wall would stop is thrown as a `LobStrike` with a small ring (`shotRadius`: `HitDetector.FindAround` + `AttackResolver.Apply`), and they go for the nearest defender within Shooter Reach. `WardBreachDirector.Guards`: as each wave gathers, repairs are ordered for hurt walls (Mend While Gathering, paid as any repair); guards with no post of the player's (`ResidentLife.GuardsFreely`) stand just inside the breach point (worked out while the band still gathers), hold the gap once it falls (`heldGap`, until the next wave), and while the band gathers the nearest Guards At A Repair walk to each ordered wall repair and hammer it (`Construction.AddWork` at `ResidentLife.BuildRate`, Mend Gesture Forging). `BreachHud` marks the band (gathering place, then the breach point) with the distance, an arrow at the screen's edge off screen (`TryGetBandMark`). `BreachLanes` takes a road the walls shut when it ends near the portal (a closed ring had left no lane).
- **Nothing lost to full chests, nothing stalled unsaid (2026-12-03, an audit on a mid-game save).** `ItemDelivery.ToStores` is the one way the Haven's own people's goods arrive (land parties, outposts, a land's gifts, a met wish, a horse sold): the stash, the rest set down at the portal as an unclaimed arrival (it lies until picked up; `SetDownNote` says so); away from home (a raid's end, a dawn on a raid, a foray home meanwhile) it waits in `SettlementState.AtThePortal` (saved) until `ItemDelivery.SetDownWaiting` at home. `HomeAssault`'s wall preference uses `HavenWalls` too; a breach point is chosen again when the buildings change. `ChestsFull` warns now and then when a worker's finished work can't go back (`ResidentLife.CanTakeBack`). `HavenWalls.IsWall` excludes paths (they are laid in lines too: a band's breach point could be a stone path). A breach point is kept until it falls; guards leave the gathering band be unless it comes at them (`Companion.LeavesBe`). Saplings keep off buildings' footprints (`PlantedTrees.OnSomethingBuilt`: fields, paths).
- **The portal's tier II.** Steady the Door opens with the portal's conversation (`Story - What the Stones Ask` in SafeHaven's Home Moments, raised by its whisper's moment); `WardLevel` › Introduced By keeps the raise off the portal's menu until its first step is heard (`PortalTiers.Introduced`). The ward's raise raises `PortalRaised` with the portal's tier; the raid portal's pocket improvement raises `PortalImproved` (the objective had counted the pocket).
- **No regrowth at home.** `Regrowth` decides for nodes, painted rocks and terrain trees: never in a raid, at home only with HavenSettings › Nodes Regrow At Home (off). A depleted node and a taken painted rock are saved as gone for good. Saplings (PlantedTrees) are how trees return.
- **One bar.** Every progress bar's fill is a `KitBarFill` (the UI Kit Bar shader, glide, pulse), moved by `KitBar.Set`/`KitBar.Drive` (Steady: exact, no pulse, for bars that move every frame). `SharedBarsAndCharcoalTests` fails on a fill moved by hand (the floating creature bars are left plain).
- **Charcoal Clamp** (Smithy module, known from the start, 6 Grey Stone + 4 Oak Wood): `Charcoal (in the clamp)`, 2 Oak Wood at the anvil (the fire's is 4, the Sawbench's 3). Its icon is the charcoal's until a module icon is made.
- **Smooth turning** while placing: with Free Place held the wheel turns Smooth Rotation Step (3°, a third with Fine Rotate), a held bumper Smooth Rotation Speed (90°/s).

## Death rules (2026-11-22)

Docs/DeathPenaltyResearch_2026-11-22.md, the user's "as recommended, also on harsh, when a player dies in a raid, everything gets lost. even equipped items". Settings in `Resources/DeathSettings` (`DeathSettings`: one `DeathRuleSet` each for Gentle, Normal, Harsh). The character's rules are `CharacterProgress.DeathRules` (saved; older saves read Normal), chosen on the character screen (`DeathSettings.ChosenForNewGame`) and changeable in Options › Gameplay › This Game (a `DeathRules` log row). Tests: `DeathRulesTests`.
- **A fall at home** (`HomeRevival` → `HomeFalls.Take`, before the wake): meals and tonics end (`PlayerBoons.EndMealsAndTonics`); outside the grace each skill loses Lesson Share of what its next level takes, never below its level (`CharacterProgress.LoseExperience`), and the grace (10 min, `FallGraceLeft`, saved as seconds left) begins again; the bag's things but gear that wears (Harsh: and the worn gear) go into a **cairn** (`Cairn`, `Prefabs/Items/Cairn`, saved, marked on the minimap) with Lessons Returned of the lessons, given back when it is emptied (one interaction; what the bag can't hold stays). A card on waking says what it cost (`HomeFalls.Card`). Spared (`HomeFalls.Spared`): Gentle, the prologue (`DeathSettings.Spared`) and the first, scripted breach. In a friend's Haven no cairn is left.
- **A fall in a real breach** (`WardBreachDirector.OnPlayerDied`): the ward loses Ward Per Fall of its strength, never below Ward Floor; waking takes `WakeSeconds` (10 s, +5 a further fall, at most 25). **A lost breach** (`Plundered`): the band carries off Plunder Share of the stash's Plunder Stacks most valuable material stacks, at most Plunder Most each (`Plunder.Take`, plain materials only), kept as `SettlementState.Plunder` (saved) under its leader (the strongest of the last wave); those who fought come home Bruised. The next raid (host, not an encounter) brings the leader in 60-130 m away (`PlunderCarrier.Summon`, named in the briefing); laid low it drops everything and the plunder is cleared.
- **A raid death under Harsh** keeps nothing: `PlayerSnapshot.AfterFailedRaid(..., keepNothing)` (the bag, worn gear and the safe pocket), used by `RaidDirector.Finish` and `RaidRisk` alike; the planner says so.
- **Co-op:** friends can help a downed player up at home too (`CoopDowned.DownedAtHome`); a fall costs the rules only when nobody does.

## Fences: the skigard

The first fence, built by the player from the start (Sticks and Oak Wood, no workshop): the old Norwegian roundpole fence and its gate, 100 health each (`Data/Combat/Stats/SkigardStats`). Modelled and textured in Blender by `Tools/Blender/skigard.py`: split spruce rails slanting between post pairs, twig bands, dark worn wood baked to one texture (`Art/Haven/Skigard`). The prefabs and buildings are made by `AgentScripts/BuildSkigard.cs`, from the Palisade's with their own save identity. Each piece is 4 m, and its rails repeat every 4 m, so pieces placed end to end make one fence.
- **The gate** (`FenceGate`): it swings open away from the player, residents and companions as they come up, and shuts behind them. Creatures have to break it. Its sides carve the navmesh; its leaf doesn't, so residents still plan through it.
- **Bending round the ward:** while dragging a line, scroll up to bend it round the portal (`BuildPlacement.LayArc`). Each piece is a chord of the circle through the line's start, spread evenly so the curve ends exactly where dragged (or on a fence end it joins), and a ring closes on itself. Line pieces of the same length join each other's ends (`BuildPlacer.Joins`), so a gate carries on from a skigard.

## Raid tension: danger stages and extraction choices

- **Danger stages** (GDD §7.3 final danger phase): `RaidDefinition` › Escalation lists `RaidStage`s (name, starts at
  *seconds left*, message, enemy health/power bonus). `RaidDirector` tracks `StageIndex` (0 = calm) through the pure
  `RaidStages.IndexAt`, posts the message, re-applies enemy strength (raid multiplier × (1 + stage bonus); wounded
  enemies only gain the extra maximum; power becomes the `DamageBonus` stat, a straight damage multiplier) and raises `StageChanged`. Thresholds count time *left*, so Portal Sparks add
  calm time instead of secretly scaling the danger. Misty Woods: The Mist Stirs 8:00, The Hunt 4:00, Collapse 1:00.
- **Waves:** a spawn list's (or unbound `SpawnGroup`'s) `trigger` is RaidStart (filled while loading), Stage (filled when stage `stage` begins) or
  Alarm (filled by `RaidDirector.Wake`). `huntPlayer` makes its creatures `PlayerOnly` + `Relentless` and engage the
  player at once. Late groups use the same seed (`RaidGenerator.SpawnNow`/`SpawnStage`) and get the raid's strength.
- **Exits are held, not waited at** (GDD §8.1): one press lights an `ExtractionPoint` (an instant interaction; the
  cost is paid and the `alarm` woken then; `IInteractionVerb` labels the prompt "[E] Light the way home"). From then
  `ExtractionHold` (plain C#, tested) fills only while the player stands inside `holdRadius` and no creature that would
  attack the player does: outside = Waiting, a creature inside = Contested; both pause, neither resets. Full = Done:
  `RaidDirector.Extract`. Every `callInterval` a lit beacon emits a `WorldNoise` of `callRadius` (35 m), so idle
  creatures come to look and the forest converges on the circle. A beacon whose window closes while lit gutters out and
  loses what was held. Hold time = the raid's Extraction Time × `timeMultiplier` (Misty Woods 30 s, Troll Valley 35 s).
  `ExtractionZoneView` (added automatically) draws the circle on the ground with the telegraph material, filling
  clockwise, coloured by state (dim unlit, gold waiting, green holding, red contested), plus a beacon light.
- **Exits are choices:** `ExtractionPoint` has an open window (`opensAtSecondsLeft` / `closesAtSecondsLeft`, pure
  `ExtractionWindow`), an `availabilityChance` rolled per raid by `RaidGenerator` (`RaidLayout.PickAvailable`, at least
  one exit always stays), a `timeMultiplier`, an optional item cost (checked as an `IInteractionCondition`, paid on
  lighting) and an optional `alarm` group woken when it is lit. Misty Woods: West Beacon (far, always open), East
  Beacon (70% of raids, goes dark at 4:00, alarm wakes two hunters), Hollow Oak (central, opens at 3:00, held in 60%
  of the time, inside the Old Moss Troll's round).
- **Time of day:** `RaidDefinition.TimesOfDay` (`RaidTimeOfDay`: name, hour, chance, loot multiplier, briefing line).
  `RaidTimeOfDay.For(raid, seed)` rolls one from the run's seed (tested); `RaidPreparationWindow` rolls the seed when it
  opens, shows the hour and passes the seed to `RaidLauncher.TryLaunch`, so the briefing is what the raid gets. The
  loot multiplier enters `RaidParameters.Calculate` like a modifier. `RaidSky` (an `ISceneSetup` on the raid's sky rig)
  sets the `DayNightCycle` hour and stops its clock, and seeds the `WeatherSystem` from the run's seed
  (`SetRandomSeed`, `RaidLayout.SeedFor(seed, "Weather")`), so every game on one run (co-op) has the same weather; lightning
  draws from its own random, as it draws every frame and frame rates differ. Night shortens monster sight (`AtmosphereConditions.Night`,
  `PerceptionSettings.SightAtNight`).
- **Weather foretold (2026-11-18, research W3):** `RaidDefinition` › Weather › Climate (its scene's climate; a boss arena has none).
  `RaidWeather.Opening(raid, seed)` picks the weather a run opens in from it by the climate's chances (`RaidLayout.SeedFor(seed,
  "Opening Weather")`); the briefing tells it first after a Lost One (`RaidWeather.BriefingLine`, whose numbers read
  `PerceptionRules.RainNoiseScale` and the wet-ground fire rule), and `RaidSky` sets the climate and starts the run in it
  (`WeatherSystem.StartIn`: the ground as wet as its rain). The sky then turns by itself as before. `RaidWeatherTests` holds the
  climate a raid foretells to the one its scene uses.
- **The apex:** the Old Moss Troll (Content Editor › Monsters; built by `AgentScripts/BuildOldMossTroll.cs`) stands under
  Map Content › Apex in Misty Woods with a `MonsterPatrol` round of four waypoints looping around the Hollow Oak. Weak
  eyes (9 m, 100°), a 6 m nose (close sense) and keen ears (×1.8); 1400 health, poise 450, a 1 s sweep and a 1.3 s
  360° stomp; it drops 2–3 Trollstone. `CreatureFootfalls` thuds every stride (`Audio/Sounds/Library/TrollStep`, heard
  55 m) and shakes the camera within 28 m. Patrols walk at `walkSpeedScale` (`MonsterAI.RoamSpeedScale`) and set
  `MonsterAI.KeepAwake`, so `CreatureSleep` leaves them walking far from the player.
- **Turned maps:** `RaidMap` turns Map Content a frame after placed creatures have started, so it calls
  `MonsterAI.ResetHome` on every monster under Map Content afterwards (their homes turn with them).
- **HUD:** text says the time and the way out, and the maps say where everything else is. `RaidHudView` shows the raid's name for its first 8 s and at a new stage, then only the stage; the nearest *open* exit with its arrow (or the lit one, with "Holding… %", "contested!" or "Back to the circle"), adding "closes in" under a minute and what it costs; and one line of news at a time (`RaidAlertLine`), only for what the message feed doesn't say: where an event opened, a rumour's site found, and the countdown of a downed companion, which takes the line over. Above the vitals: the companion and "At risk" (`RaidRisk.Of`: what a failed raid would cost, refreshed once a second, empty when nothing is). `QuestTrackerView` shows only what can be done on this raid (`QuestObjective.CanProgressOnARaid`, or a Quest Event with a waypoint here) and counts the rest as "at home". `ItemHUD` has two `MessageFeedView`s: Pickups stay beside the character, and what is posted goes in Notices over the vitals. Every exit, rumour and open event is pinned on `MinimapHud` and labelled on `WorldMapHud`; a rumour's mark is rounded (`RumourWay.RoughSpot`) until the player is close enough to see its beacon. The wording is in `RaidHudText`.
- Ideas this is built for: elites (`SpawnGroup` + stat bonus), event-driven `Wake` (a horn, a broken seal), raid
  modifiers that shift stage thresholds, and exits that cost a crafted rune.

## The save system in layers

`GameSession` (memory) → `SaveMapper` (memory ↔ file format) → `SaveData` (file format: ids and numbers only) →
`SaveStorage` (files on disk). `SaveGameService` drives them; `ContentDatabase` turns saved ids back into assets.
Objects in persistent scenes save themselves through `SaveableEntity` and `ISaveable` components.

**Saved games:** a game can have any number of saves, each its own file (a slot; `SaveStorage.ListSlots` finds them, so a
copied-in `.json` shows up too). The game being played writes to `SaveGameService.CurrentSlot`: the slot it was loaded from, or
a new one (`journey_<date>`, named "Journey N", or "<Name>'s Journey" when the character was given a name) the first time it saves, so a new game never touches another. Save, F5 and the
prologue's checkpoints all go there. `SaveData.displayName` is the name; `SaveSlotInfo` is one row of a list, read from the file
without loading it, and a file that can't be read still gets a row so it can be deleted. `UI/Options/SavesScreen.cs` lists them,
from the main menu and the Escape menu: load, overwrite and Save as New while playing, rename, delete. The old `save.json` is
just the first slot ("Journey 1"). F6 loads the current save, or the newest. Continue on the main menu loads the newest.

**Autosave and crashes (GDD §20.6):** `SaveGameService.SaveBeforeRaid` saves when a raid sets out, with the sparks and runes paid and `SaveData.raidUnderWay` set; `SaveAtRaidEnd` writes the raid's end at once (`RaidDirector.Finish`: home in the Haven with what was kept, before the results screen, so a crash there no longer loses an extraction's haul; written last in `Finish`, once the raid's end is counted: the raids done, the one rescued made a resident, the homecoming, the journal's record, and the rewards of quests it completed, which wait for home and are saved as `QuestSaveData.rewardsWaiting`, `QuestLog.HoldRewards`/`TakeWaitingRewards`), and `SaveOnceHome` saves again once the player stands at home, with what came home with them (a cart, a horse). Nothing is saved in a raid, so a raid that never comes home simply didn't happen: its haul is gone and nothing can be doubled. Loading a save with the mark tells the player so (`NoticeFor`), then saves it away. Quitting a raid to the menu goes the same way. It costs the raid's haul and spares a failed raid's wear, a fair price for a crash and little gain from pulling the plug. An Editor session playing a scene with no game loaded doesn't autosave, so it leaves nothing for Continue to find.

**Autosave at home, and the window closed (2026-12-10, review findings coop-1 and coop-v2):** `Save/HomeAutosave.cs` (a GameSystems system) saves the journey on its own in one's own Haven (`Place.InOwnHaven`): at dawn (the Haven's day count rising), soon after a building is placed or moved (`BuildPlacer` calls `HomeAutosave.AfterBuilding`) or finished (`Construction.Finished`), and every 12 minutes spent at home; when is `Save/HomeAutosaveRule.cs` (plain C#: 4 s to settle, so a run of walls saves once; at most one asked-for save a minute; any save of the journey, counted by `SaveGameService.Writes`, starts the count again). A save due waits while it can't be made: the player's own rule (`CheckPlayerSave`: loading, a raid, talk, cinematics), a co-op guest (the host keeps the Haven), a window or the pause menu open, building placement, a fight or a ward breach. It writes as F5 does, with no picture (the picture's frame hides the HUD) and one "Saved." line in the feed. Closing the game's window (X, Alt+F4, Steam's quit) where the pause menu would offer Save and Quit (`SaveGameService.CanSaveOnTheWayOut`, a friend's Haven included, where the guest's character goes into their own journey) saves first, in a build only, through `Application.wantsToQuit`, and never holds the quit up. That save and the pause menu's two Save and Quits go through `SaveGameService.SaveOnTheWayOut`: in one's own Haven it raises `LeavingHome` first, as `SaveBeforeRaid` does, so `ResidentLife` puts what its people carry (their load, and the logs a felled tree still owes, neither of which is saved) into the stores before the write, as the Haven closes after it; only when the save is going to be made, never in a friend's Haven (the people are the host's), and never for the timed autosave (mid-play it would have everyone drop their loads from where they stand). Guard: `SharedStateTests.ASaveOnTheWayOut_SettlesTheHavenFirst`. `RaidDirector.LeaveRaidOnQuit` keeps the raid's own (a fall); the two never both act, as the home one needs the player's save allowed, which it never is on a raid. The pause menu's Quit has Save and Quit to Desktop beside Save and Quit to Main Menu, and its ways to the desktop tell `HomeAutosave.QuitDecided`, so "without saving" stays without. Benchmarks, the station probe and the co-op smoke test (`HomeAutosave.MeasuredRun`) never save on their own.

Crafts by hand under way go on through a save written at home (F5, autosaves): `HandCraftQueue.CaptureState` writes them, paid, into `PlayerSaveData.handCrafts` with what each cost from where (`MaterialPool.Payment`), and a load puts them back (`PlayerSnapshot.HandCrafts`, `PlayerPersistence.Start`). Every other capture is a handover elsewhere (a raid, a friend's Haven) and stops them first, the materials going back where they were paid from. Anything removed from the world for good other than by dying goes through `SaveableEntity.RemoveForGood` (recorded gone, then destroyed): destroyed alone, a saved object is recorded as still there and comes back on the next load.

What the file holds besides the bag, stash and quests: the settlement (`SaveData.settlement`: portal, ward level,
breach, residents with jobs, purification queue), each item's wear (`SlotSaveData.wear`, so saves from before durability
load undamaged), hunger, thirst and the equipped slot, and the buildings the player knows.

Save ids are automatic: prefabs get their prefab id on import, and every scene gets missing or duplicated object ids
filled in when it is saved (`SaveableEntityTools`). Safe Haven > Scene > Assign Missing Save Ids does the same by hand.

## Common changes – where to make them

| I want to... | Do this |
|---|---|
| Add an item, monster, quest... | Content Editor (Safe Haven > Content Editor). No code. |
| Add an animation no library has (a troll's ground smash) | LocalSpawn's `animate_from_video.py` (its docs/animation.md): a start-pose picture, a generated clip, NVIDIA GEM-X, the retarget onto a Mixamo-named rig in Blender. Put the FBX in `Art/Animations/Custom`: it imports as a Humanoid clip (`CustomClipImport`: height and facing baked into the pose, ground travel left as root motion, loops by name; `CustomClipImportTests`). Keep an attack's cadence (see Combat feel). |
| Change music, add a sound effect, find unused audio | Sound Editor (Safe Haven > Sound Editor). Music lives on each scene's "Scene Audio" object (exploring / combat / final-stretch / ambience playlists); empty lists fall back to the defaults in `AudioSettings`. `MusicRules.Choose` decides: final stretch → combat → exploring → default. Object sounds (death, pickup) are `SoundDefinition` assets set on the prefab or its definition. |
| Add a new music situation (e.g. boss) | Add an `AudioMood`, a playlist on `SceneAudio`, and a step in `MusicRules.Choose` |
| Make something react when a quest completes or a zone is entered | Add a `GameEventListener` / `GameEventTrigger` in the scene (Add Component › Safe Haven › Quests › Quest Event Listener / Trigger). No code. |
| Make a one-off world event (e.g. "after the first raid, entering the ward blooms moss") | GameObject › Safe Haven › World Event (Zone + Response) or Ward Moss Bloom. The trigger has **When** (zone / interact / manually / `PlayerInsideArea`: inside any `IArea` set as its **Area**, such as the portal's ward), **Requires** (a `QuestCondition`: quest Started/Completed) and **Repeat** (`EveryTime` / `OncePerSceneLoad` / `OncePerGame`). OncePerGame events are remembered in `QuestLog.HappenedEventIds` (saved); the listener's **On Load (Already Happened)** response restores the world state, e.g. `TerrainMossBloom.BloomInstantly`. New reactions = a small component with a public method, wired in the listener |
| Place a quest giver, inspect point, quest zone or listener | GameObject › Safe Haven › Quest Giver / Quest Inspect Point / Quest Zone / Quest Event Listener (pre-wired Interactable and trigger). Create a missing Quest Event with **New** next to any Quest Event field |
| Give an NPC optional quests, offered side by side | `QuestGiver` › **Side Offers** (Ask Text, Text, Accept Text, Waiting Text, Thanks Text); needs a `Talkable`. End them when the story moves on: quest › **Closed By**. No code. |
| Add a step to the prologue | New quest in the chain (prerequisite: the step before), then its page's **Story Chapter** panel: **Add As The Last Chapter**, **Earlier** / **Later**. Behaviour **Story** needs no code: moments are story graphs and scene reactions. No code. |
| Make the party walk somewhere | An empty object with the route's points as children, then Story Graph › **Walk The Party**. Talk on the way: **Wait Until The Walk Reaches** › **Say** with **Aside** on. No code. |
| Turn day to night, or change a scene's whole look, as the story moves on | Story Graph › **Change Time of Day**, **Change Look** (a scene's `SceneLook`), **Change Weather**; for what must stay after loading, the same in the quest or event's **Scene Reactions**. No code. |
| Make a quest be handed back to its giver | Quest › **Turn In To Giver** (Content Editor). The quest waits in `ReadyToTurnIn` until `QuestGiver` (or `sh_quest --action turnin`) hands it in; rewards come then |
| Change the floating !, … and ? over quest givers | Systems Editor › World › Quest Markers (`Resources/QuestMarkerSettings`). No code. |
| Find where a quest or Quest Event is used in scenes | Content Editor quest/event page: **In the Scenes** (read from saved scene/prefab files by `QuestSceneIndex`; click to open). Warnings flag givers missing and events nothing raises. **Select All Uses in Open Scenes** selects every object in the loaded scenes that references it (includes unsaved edits) |
| See how all quests connect | **Safe Haven › Quest Map** (or *Open Quest Map* on a quest page): chains as rows, prerequisite arrows, each awaited Quest Event with what raises it; red = missing. **Drag** one quest onto another to make the second come after the first (loops/duplicates refused), or onto empty space (or use **+ New Quest**) to start a follow-up that copies the prerequisite, chain, start type and hand-in; **right-click** a quest to edit it, add a follow-up, or remove a prerequisite; right-click empty space for a new quest. Layout and link rules are `QuestMapLayout` (pure, tested) |
| Give a Quest Giver varied lines | `QuestGiver` › **Waiting Lines** / **After Lines** (`DialogueLines`: In Order, In Order Then Last, Random without repeats). A new line is picked when the player looks away and back |
| Add a new objective type | `QuestObjective` (see its "Extending" comment) |
| Report something new for quests/audio to react to | Add a `GameEventKind`, call `GameEvents.Raise` where it happens |
| Save a new piece of game-wide state | `SaveGameService` "Extending" comment (4 steps) |
| Save state of objects in a scene | Implement `ISaveable` on a component; add `SaveableEntity` to the object |
| Add a persistent system (achievements, analytics...) | `IGameSystem` + one line in `GameSystems.CreateSystems` |
| Give the player a new part other systems need | Add a property to `Player` |
| Add a Content Editor page | `ContentSection` "Extending" comment |
| Add a raid rule a modifier can change | `RaidStat` + `RaidDefinition.GetBase` + the system that reads it |
| Add a UI window | New `UIWindowId` value + a `UIWindow` on the canvas |
| Change rarity colors, names or pickup sounds | `Resources/RaritySettings` in the Inspector. No code. |
| Make an item rarer or more valuable | The item's **Loot** fields (rarity, value) in the Content Editor. No code. |
| Add a material or change its weight/stack size | New `ItemDefinition` (category Material) in `Data/Items/Materials` via the Content Editor; **Weight** and **Maximum Stack** on the item. Overview in Systems Editor > Carrying |
| Add a gatherable node (tree, ore, herb patch) | Content Editor > Gathering Nodes: a `GatheringNodeDefinition` (tool, tier, seconds, yields, respawn) and its generated prefab |
| Change how many bag slots the player starts with | `ItemInventory.baseUnlockedSlots` on the PlayerArmature prefab; backpacks add `bagSlotBonus` |
| Change the safe pocket size | `ItemInventory.safePocketSlots` on the PlayerArmature prefab |
| Tune hit stop, shake, hit flash, knockback, telegraph colors, effects, the weapon trail, blood, corpses, the hurt vignette | `Resources/CombatFeel` (Systems Editor › Movement & Combat). No code. |
| Tune combo timing, charging, focus on an enemy, backstabs, parry window, guard, flinch, poise and stagger | `Resources/CombatTechniqueSettings` (Systems Editor › Movement & Combat). No code. |
| Give a weapon a longer chain, a heavy attack, a counter or a weapon art | Content Editor › Weapons: **Combo**, **Heavy Attack**, **Counter Attack**, **Weapon Art**, the context attacks (**Backstep Attack**, **Guard Counter Attack**, **Heavy Follow Up**, **Charged Attack**) and **Signature**. Each attack names its **Animation State**; Set Up Combat Animations is retired, so a new swing is fitted to its clip with `CombatClipKit.FitAttack` |
| Give a weapon family a different swing | `CombatClipKit.PlayerSwingState` (the state on Upper Body, Attack Arms and Combat Full Body), a copy of the attack it replaces (`CombatClipKit.Attack`) fitted with `FitAttack` at that attack's Hit Delay and Recovery Time, and its `Swing(...)` line in `Editor/Characters/CombatMovesets.cs` for `CombatMovesetTests`. `WeaponIdentityTests` fails if the family's damage per second moves more than 6% |
| Change what a monster bleeds, or stop it ragdolling | Content Editor › Monsters › Body |
| Make a monster harder to stagger | Content Editor › Monsters › **Poise** (0 = the game-wide default) |
| Change how far or wide a monster sees, how well it hears, how quickly it spots you | Content Editor › Monsters › **Detection Range** (sight) and **Senses** (Sight Angle, Close Sense Range, Hearing, Alertness). All monsters side by side: Systems Editor › World › Senses & Stealth |
| Change how long the game waits between quests and after fights | `Resources/StoryPacingSettings` (Systems Editor › World › Story Pacing); one quest: its **Start Delay**. No code. |
| Tune noticing, searching, sneaking, the player's noise, the ?/! marks and their sounds | `Resources/PerceptionSettings` (Systems Editor › World › Senses & Stealth). No code. |
| Make something new heard by monsters (a horn, a falling tree, a cart) | `WorldNoise.Emit(position, radius)`; a sound the player makes goes through `Player.Noise.Make`, so it shows on the meter |
| Tune lockpicking: the bar, slips, each press's noise and sounds | `Resources/LockpickingSettings` (Systems Editor › World › Lockpicking). Pins are on each Loot Cache. No code. |
| Change a combat, footstep, world or weather sound | Sound Editor › Sound Effects › Game-wide effects (or the weapon's, attack's or monster's own sound fields) |
| Remake a made sound, or make a new one | Its recipe in `Tools/Audio` (`combat.py`, `interface.py`, `world.py`, `moments.py`) on the models in `foley.py`; run the script from the project root. Each sound seeds itself from its name, so the others stay identical. The import normalizes every clip's peak, so judge loudness at the Sound Definition's volume. Synthesis first; the local Stable Audio 3 model only for what it can't do |
| Tune the dodge (distance, speed, i-frames, cooldown) | `PlayerMovementSettings` asset, Dodge header. How it goes around an enemy: Combat Technique › Dodging around an enemy. No code. |
| Give a monster a longer attack warning | Raise its attack's **Hit Delay** (the telegraph lasts exactly that long) |
| Make one target react differently (a boss that can't be pushed) | Add `HitReaction` to its prefab and change its fields |
| React to the player dodging (sound, stamina) | Listen to `PlayerDodge.Dodged` |
| Tune hunger/thirst, carry weight, death and repairs, raid time and Portal Sparks, the ward, purification or breaches | Systems Editor (Safe Haven > Systems Editor). No code. |
| Add a setting to the Options screen | A `GameOption` in `Core/Options/GameOptions.cs`, in its tab's list. Read it where it matters; if it must act at once, handle it in `OptionsSystem`. See "Options" |
| Let a new action be rebound | A row in `InputRebinds.Rows` |
| Add a raid event | Content Editor › Raids › Raid Events: warning, site prefab (`RaidEventSite` on its root, an Interactable with Kind Use when it has choices) and choices; add it to the raid's pool in Systems Editor › Raids & Portal › Raid Systems › Raid Events. A new kind of result is a new `RaidEventOutcome` class; the editor's menu finds it. See "Raid events" |
| Give a food a lasting bonus, or make a tonic | The item's **Boon Bonuses** and **Boon Seconds** in the Content Editor; **Tonic** takes no meal slot; **Cures** lists status effects it clears. No code |
| Add a status effect | New `StatusEffectDefinition` (Create › Safe Haven › Combat › Status Effect) and set it as an attack's **Applies Status**. No code |
| Add a crop, or anything that takes time at home | A recipe at the Farm Plot or Beehive with long Craft Seconds: stations work during raids. No code |
| Add a rumour | A `RaidRumourDefinition` in the raid's Raid Rumours system (Systems Editor › Raids & Portal › Raid Systems), with a raid event at weight 0 for what is found. See "What only raids give" |
| Add a relic power | An `EnchantmentDefinition` of school Relic in `Data/Essence/Relics`, listed in Systems Editor › Relics. A new behaviour is a new `RelicEffect` class; the inspector's menu finds it |
| Change what a generated map can look like | `Data/Raids/Maps/MistyWoods Layout.asset`; check with Safe Haven › Content › Raid Layout Preview |
| Give a job something to do for the haven | A number on `JobDefinition`, read through `SettlementState.JobBonus` by the system it concerns |
| Add a raid destination | New `RaidDefinition` (Content Editor) + add it to the portal's destination list; base rules show in the Systems Editor |
| Change when a raid takes place (day/dusk/night chances, night's reward) | Content Editor › Raids › the raid › Rules › **Time of day** |
| Change how long an exit is held, its circle or how loudly a lit beacon calls | The raid's **Extraction Seconds** (Content Editor › Raids), and on the scene's `ExtractionPoint`: **Time Multiplier**, **Hold Radius**, **Call Radius** / **Call Interval** |
| Give a new map fog, fog of war and night | Safe Haven › World › Sky and Weather › Fog › Set Up Open Scene, then › Apply Preset; pockets with GameObject › Safe Haven › World › Fog Area. See [atmosphere](../../../Docs/Atmosphere.md) |
| Make a tree, roof or prop dissolve when it hides the player | Safe Haven › Setup › Rendering › Make Materials See-Through › Selected (URP Lit/Unlit → See-Through copies; Tree Wind and Layered Lit already do). Size of the circle: `SeeThrough` on PlayerArmature |
| Change the mist, the night veil or how dark unexplored ground is | The scene's volumes: **Atmospheric Fog** / **Fog of War** overrides (SafeHaven_Volume, SafeHaven_Night, MistyWoods_Volume). Independent sun/moon shafts: Atmospheric Fog's **Shaft Density / Intensity / Height**. Drifting terrain clouds: select a Terrain, **Safe Haven > World > Sky and Weather > Fog > Add Drifting Mist to Selected Terrain**, then adjust **TerrainMist** (density, finite height band, cloud size/coverage/erosion, wind, edge fade). Uses FogGround heights and the existing raymarch, up to four nearest tiles; visual only. No code. See [atmosphere](../../../Docs/Atmosphere.md) |
| Make something light the night (fog glow, veil lifted, prowlers kept off) | `Light` + `AtmosphereLight` (+ `LightFlicker`), and a `VisibilitySource` with **Is Light** |
| Change how the mist billows, creeps and answers bodies, blows and obstacles | **TerrainMist** / **MistVolume** › Clumps (Clumps, Clump Size / Height, Under Shade, Creep, Billow Density) for the look; **Resources/MistWakeSettings** for the wake field (`MistWakes`, `Shaders/MistWakeSim.shader`: Stable Fluids on a 48 m square round the player): parting, swirl, fill/settle, bodies, Blows (`MistWakes.Strike` from `AttackResolver.Execute` and `PlayerCombat`, `MistWakes.Blade` from `WeaponTrail`), What Stands in Its Way. Tests: `MistWakesTests`. See [atmosphere](../../../Docs/Atmosphere.md) |
| Make a torch push back physical mist | `AtmosphereLight` on a point Light: **Clearing Radius / Strength / Softness**, default 4 m / 1 / 0.6. Removes base fog, FogArea, TerrainMist and shaft particles in a soft 3D sphere; limited by Light range, follows enabled/intensity. HeldItemView preserves/adds it for equipped torches; ExpeditionTorch attaches it to expedition point lights in Awake. No fog-of-war reveal or gameplay sight changes. |
| Tie fog/mist to existing weather and golden hour | `WeatherDefinition.Mist` blends in `WeatherState`; existing `WeatherSystem` publishes fog/wind/mist through `AtmosphereConditions`, `DayNightCycle` publishes its existing cloud-reduced golden-hour curve. `TerrainMist` combines independent Base/Weather/Golden Hour amounts. `AtmosphereFeature` integrates weather-scaled drift once per game-time interval for fog clumps, banks and terrain clouds, avoiding time-times-speed phase jumps. No second weather/clock simulation. |
| Tune night creatures at home | `NightProwlers` on "Night Prowlers" in SafeHaven (prefabs, how many, interval, distance, light margin) |
| Spawn something that must never be saved | Plain `Instantiate`: a copy made while playing has no save id, so it isn't saved. Only `SaveableEntity.Spawn` makes a saved copy (placed buildings) |
| Make a monster walk a round | Add `MonsterPatrol` to it in the scene and give it a **Route** (an object whose children are the waypoints, under Map Content in raids). Heavy footsteps: `CreatureFootfalls` on the prefab |
| Say what pressing E does on an object | Implement `IInteractionVerb` next to its `Interactable` |
| Reshape a raid map (paths, cliffs, where camps and resources are) | Select "Raid Map" › Map Painter: Sculpt Heights, Paint Zones, Markers, then Bake Map. See "Raid maps" |
| Let ore, herbs or enemies appear in a painted area | Map Painter › Paint Zones › Add Spawn Zone (name it, paint it), set a `SpawnGroup`'s **Zone** to that name, Bake. Amount/density stay in the group or the raid's spawn list |
| Add a buildable structure | `BuildingDefinition` in the Content Editor (cost, **Show In Build Menu**, **Known From Start**) with a prefab holding `BuildingObject` + `SaveableEntity` |
| Keep the ground in front of a building clear, or build it in lines (walls) | The `BuildingDefinition` **Placement** fields: **Yard Depth** (0 = none) and **Yard Side** (Front = local +Z), **Place In Lines** for drag-to-build pieces. No code. |
| Make a sound dip the music while it plays | Tick **Takes The Mix** on its `SoundDefinition`, for what the player must not miss. Anyone talking does it by itself; how far and how fast is Audio Settings › Making Room (`AudioDucking`) |
| Give a speaker a voice | Spoken lines: add the name to the cast at the top of `Tools/Audio/dialogue_voices.py` with a description, then Safe Haven › Voice Lines › Speak new lines (see "Spoken dialogue"). A sound instead of speech, for lines without a recording: set **Voice** on their `StorySpeaker` in a story graph, or pass it to `DialogueSpeaker` in code; **Voice From** says where it comes from when they have no model. The portal's is `AgentScripts/BuildPortalVoice.cs` |
| Voice a new or changed line | Write the line where it belongs, then Safe Haven › Voice Lines › **Speak new lines**. To change how one is said, select it there, set Mood / Feeling / Take, **Speak this line again** |
| Give an item, building, skill, perk, essence or status a painted icon | Add its id and what its icon shows (one object, by its looks) to its list in `Tools/LocalSpawn/` (`item_icons.json`, `building_icons.json`, `skill_icons.json` for combat skills, `proficiency_icons.json`, `perk_icons.json`), run `Tools/LocalSpawn/generate_item_icons.py all --model qwen-image-draft --set <items|buildings|skills|proficiencies|perks> <id>` (LocalSpawn, "Safe Haven - Item icon" style, Icon 512x512, background removed, fitted to an even margin; it runs on the GPU, Unity can stay open), then `AgentScripts/BuildIcons.cs` (entry Items, Buildings, Skills, Proficiencies, Perks or All). A definition alone on its icon file gets the painting in that same file, so content builders that load the file keep it; shared files are split. A builder that renders or paints its icon every run (BuildDock, BuildTorch, BuildTransport, some in BuildHavenProgression) puts it back: `ItemIconTests` / `PaintedIconTests` fail, run BuildIcons again. Effects (motion, glow, sound) must be solid painted shapes: background removal strips thin ones. All 204 items were painted 2026-11-11; Qwen-Image (draft) was chosen over Z-Image because its icons read at slot size and follow the prompt |
| Paint a portrait, a raid's pictures, a raid event's scene, a journal page, the Haven's camp at a rank, a surface in the world or a tutorial picture | Write what it shows in its list in `Tools/LocalSpawn/` (`creature_portraits.json`, `resident_portraits.json`, `raid_art.json`, `event_art.json`, `journal_art.json`, `haven_art.json`, `surface_art.json`, `tutorial_art.json`), run `Tools/LocalSpawn/generate_ui_art.py <creatures|residents|raids|events|journal|haven|surfaces|tutorials> <key>` (Safe Haven Home or Raid style, Qwen-Image), then `AgentScripts/BuildJournal.cs` (Apply for tutorial pictures, PaintedPortraits for creatures; `Portrait` keeps a painting over the render) or `AgentScripts/BuildUIArt.cs` (Residents: the People page and their conversations; Raids: the planner's header and the results screen; Events: above an event's choices, via `MenuPage.Picture`; Haven: `HavenSettings` › Ranks › Picture, the overview's header; Surfaces: the banner's cloth and the notice board's note, which needs SafeHaven open). Journal pages: `BuildJournal.Apply` (a person's page shows their portrait). Essence, status and boon icons are `generate_item_icons.py --set resources|conditions|boons`, then `BuildIcons` (Essences, Conditions) and `BuildUIArt.Boons` (`Resources/ConditionIconSettings`, by the start of a boon's id; a meal shows its item's icon) |
| Add a resident or a job | Content Editor (Residents, Jobs). A job can teach buildings when assigned |
| Give a resident talents, traits, a friend and a friction | Their `ResidentDefinition` › Who they are (Talents: skill, level, passion; Traits; Friend; Friction) |
| Add a trait or a mark | Create > Safe Haven > People > Trait / Mark (`Data/People`); a mark also goes in `Resources/PeopleSettings` › Marks. Effects are `TraitEffectKind`s; a new kind needs its one reader (see "People") |
| Add a friends' or rivals' scene | `Resources/SmallSceneSettings` › Scenes, Kind Friends or Rivals (Rivals: Cleared and Hardened lines, said by the first) |
| Make a new cost (a station, an upgrade) payable from storage at home | Pay it through `MaterialPool.For(player)`; never take from the inventories directly |
| Give a world object a menu of choices (an NPC, a station) | Write a method that builds a `MenuPage` of `MenuAction`s and call `ActionMenuWindow.Current.Open(BuildPage, user, transform)`; the page is rebuilt after every choice (see `HomePortal`). Pass `onClosed` to react when the conversation ends |
| Keep something locked until the story reaches it (the rootbound stones, the portal) | Add `QuestGate` next to its `Interactable` and pick the quest; the prompt shows the locked text |
| Change what the portal says at each step | Portal in SafeHaven: **Quest Whispers** (one line per active quest). The last active one in the list speaks first, so the main story goes last; **Listen** goes through the lines of the other open quests. `AgentScripts/BuildQuestCategories.cs` sorts the list by kind |
| Have a conversation with the portal at a step of the story | Give that step's Quest Whisper a **Moment** (a Quest Event) and make a Story Script that starts on it (**When Quest Event**). It replaces the tree's menu once; end the story with Raise Quest Event if a quest waits for the talk |
| Make a quest wait for a Haven rank | A **Reach Haven Rank** objective (its rank as in Systems Editor › World › Haven); Count Already Owned counts a rank already reached. A story starts on it with **When Player: Reach Haven Rank** |
| Make a quest ask the player to talk to someone, reach a place or use a thing | **Talk To** (choose the person), **Reach Place** / **Use Object** (choose or make a Quest Target with **New**). The quest's **Make It Work** list then offers to put a Quest Zone or Inspect Point for it at the Scene view, or to make the selected object it. No Quest Event is needed |
| Start a quest when the player does something | **Start** › **When Player Does**, then **Start When**: any objective, e.g. Reach Place: the Wilds Echo |
| Start a story when the player talks to someone or reaches a place | Story Graph › **When Player: …** with the deed; **Count As Done** in a story counts a deed done (e.g. the talk once its lines are said) |
| Start a story after the player's Nth raid | Story Graph › **When N Raids Are Done** (`WhenRaidsDone`): checked as the story wakes (home from a raid, a game loaded), any way the raids ended; the portal's call about the boundary stones uses it (`BuildHavensReach`) |
| Add or change an enchantment | Create > Safe Haven > Essence > Enchantment, then add it to `Resources/EssenceSettings` › **Enchantments** (Systems Editor › Essence). A Cursed one must state its drawback as a negative bonus (`EssenceTests`) |
| Change what empowering or skill ranks cost and give | `Resources/EssenceSettings` (Systems Editor › Essence) |
| Add a kind of cart or boat | A `TransportDefinition` in `Data/Transport`, a prefab with `Transport`, `SaveableEntity`, an `Interactable` and a driver (`Haulable` or `Rowboat`) with every collider on Ignore Raycast, and a kit item whose Transport points back at it. See `AgentScripts/BuildTransport.cs`, and call `SaveableEntity.RefreshPrefabId` on a new prefab or it can't be recreated from a save |
| Change what a transport carries and how it slows the player | Its `TransportDefinition` (Systems Editor › Transport) |
| Change how much worse, and richer, the night is | `Resources/NightSettings` (Systems Editor › Loot & Rarity); how many more creatures a raid holds at an hour is that hour's **Enemy Density** in the raid's Time of Day list |
| Show something new on the minimap | Add it in `MinimapHud.ReadMarkers`, from a list the system already keeps; check `Found` so nothing shows through the fog of war |
| Add a ward breach | A `WardBreachDefinition` (Content Editor › Ward Breaches) with **Threatens Home**, **Lane Count** and **Waves**, then add it to `Resources/WardBreachSettings` › **Breaches** (Systems Editor › Ward Breaches). The last in the list is the one that repeats |
| Change who the Haven window counts as the lost expedition | `Resources/HavenSettings` › **Expedition** |
| Change how fast the ground soaks and dries | The scene's Climate: **Soak Seconds**, **Dry Seconds**. The puddles themselves: `WorldWetness` in `AgentScripts/GenerateWorldTerrainShader.py`, then run it (see [Weather](../../../Docs/Weather.md)) |
| Tune felling: what each stage pays, how many sections, how far it is heard | `Resources/TreeChoppingSettings`. Felling Share is how much of the old yield comes from bringing the tree down; swings per section are on `Data/Gathering/FelledTree`. No code |
| Tune what a falling tree does to things: damage, who it spares, how hard it knocks trees | `Resources/TreeChoppingSettings` › What It Hits On The Way Down. No code |
| Change which noises send birds up out of the trees | `Flush Noise` and `Flush Flocks` on the place's `BirdProfile`. Anything through `WorldNoise.Emit` counts. No code |
| Change the birds, or add them to a place | A `BirdProfile` in `Data/World`, and the Birds prefab in the scene with that profile. `AgentScripts/BuildBirds.cs` draws the sprite sheet and makes the sounds' assets; `Tools/Audio/birds.py` makes the sounds. Nothing in the game hears or sees them; they go up when a creature comes near (`Birds.MonsterNear`) |
| Change how long the seasons last or how they look | `Data/World/Season Cycle` (days, autumn, leaf fall, frost, snows, lying snow, climate per season; turning days). Which trees turn: **Deciduous** on their Tree Wind material. No code |
| Add or tune wild animals | A Wildlife prefab in `Prefabs/World/Living` (shy distance, speeds), and `HavenWorldRecipe` › Wildlife for where herds go; regenerate the world's Finish step to place them |
| Change what residents say in passing | `Resources/SettlementSettings` › Asides (homecoming, morning, day, evening lines; Aside Every) |
| Change fireflies, or add them to a place | A `FireflyProfile` in `Data/World`, and the Fireflies prefab in the scene (see [Weather](../../../Docs/Weather.md)) |
| Change how crafting looks in the bag and at stations | Both are one `RecipeBrowser` (`UI/RecipeBrowser`, built by Safe Haven › Setup › UI › Build Recipe Browsers). It reads and makes through an `IRecipeMaker`: `HandMaker` or `StationMaker` |
| Add a station recipe or tune craft time, output slot and queue size | Recipe: set **Station** and **Craft Seconds** in the Content Editor (Station "By Hand" = made from the bag through `HandCraftQueue`: paid at once, made after `Resources/HandCraftingSettings`' seconds for what it is, weapons 20 s, one-handed 10 s, at half walking speed; an attack or dodge stops it and gives the materials back). Overview in Systems Editor > Crafting; output slot and queue length per building in Systems Editor > Portal & Building. Station state lives in `SettlementState.Workshops` and is saved |
| Add a choice to a station's menu (like "Repair gear…" or "Plan a raid") | Implement `IStationMenuExtension` on a component next to the `CraftingStation`; its actions show as buttons in `StationWindow` (which closes before the action runs) or as rows in the `StationMenu` fallback |
| Recolor the windows | Safe Haven > UI > Select UI Theme, edit the colors, then Safe Haven > UI > Apply UI Theme |
| Change where monsters, resources or caches can appear in a raid | Raid scene > "Raid Layout" > the group: move/duplicate its "Point NN" children. Which groups a list uses: Content Editor > Raids > the raid > Enemies/Resources/… tab > **Where** |
| Change what a raid spawns, how many, or the % of each | Content Editor > Raids > the raid > Enemies / Resources / Loot & Events / Escalation tab (share %, min, max, count). **Preview** tab simulates 50 raids |
| Change rules for every raid (sleep distance, entry bands, global density) | Systems Editor > Raids & Portal > Global Rules |
| Add an optional system to one raid (e.g. roaming spawns) | Systems Editor > Raids & Portal > Raid Systems > pick the raid > + Add System |
| Set up something in a new scene before the player sees it | Implement `ISceneSetup` on a component in that scene (runs during the loading screen, before `Start`) |
| Tune the action (over-the-shoulder) camera | Systems Editor > Camera > Action camera (distance, pitch limits, FOV, shoulder offset, sensitivity, collision, pointer reach) |
| Make a situation always use one camera style | In game: Options › Camera (Exploration / Combat / Building / Raid). Priority is Building > Combat > Raid > Exploration; rules in `Camera/CameraStyle.cs`, tests in `Editor/Tests/CameraStyleRulesTests.cs` |
| Aim or pick something with the cursor | Use `CameraPointer.TryGetRay` / `TryGetPointOnPlane`, never `Input.mousePosition` directly, so it also works in the action camera (screen centre) |
| Fill an area with trees, rocks or resource nodes by hand | Safe Haven › World › Place › Scatter Brush with a palette (or Content Editor › Prefabs › **Paint with Scatter Brush** for one prefab). New palette: Create › Safe Haven › World › Scatter Palette. Painted objects go under "Level Scatter" in the scene. Raid maps are painted with the Map Painter instead |
| Lay a path or a trodden clearing into the terrain | GameObject › Safe Haven › World › Path, or World Tools › Build › Path (a spline you can move later; the old ground grows back) |
| Place rocks, trees or other prefabs on the ground | World Tools (Safe Haven › World Tools, or the Scene view's Safe Haven World panel) › Place: click a picture, click in the Scene view. With **Stick to ground** on, anything dragged in, duplicated or moved settles on the ground |
| Make a scene playable as a home or a raid | World Tools › Scene › Make Playable (or Safe Haven › Scene › Make Playable as …); the list below it says what is still missing, with fixes |
| Add a river, cliff, ravine, forest or biome | World Tools › Build (by look) or GameObject › Safe Haven › World › River / Path / Cliff / Ravine / Forest Area / Biome Area, then click points on the ground and press Enter. It builds itself whenever you change it; see [level design](../../../Docs/LevelDesign.md) "World Builder" |
| Lay a path over a valley (real terrain on top, walkable over and under) | World Tools › Overpass (or GameObject › Safe Haven › World › Overpass), then click from bank to bank and press Enter. It makes a holed deck tile at bank height with a rock underside; its width, arch, depth, grounds, rocks and cover are on the Overpass component ([Docs/TerrainOverpasses_2026-12-11.md](../../../Docs/TerrainOverpasses_2026-12-11.md)) |
| Paint a whole terrain by its shape | The terrain's World Terrain › Dark Forest Look or Haven Look, then Auto-Paint with Rules (rules: Data/World/Paint Rules - …) |
| Check a level before committing it | Safe Haven › Scene › Level Check, or `unity command sh_level` |
| Change the raid results artwork | `RaidDefinition` › Results Screen (per raid) or `RaidResultsScreen` in the RaidResults scene (default) |

## Safe Haven: home, survival and durability

- **At home or in a raid?** `RaidDirector.Current == null` means at home. `MaterialPool.For(player)` uses it: in a raid
  only carried things count; at home storage counts too. Costs are paid carried-first and never half paid.
- **Arriving home:** `RaidDirector` sends the player to the `PlayerArrivalPoint` named "Portal" after an extraction and
  "HomePortal" after death or time-out. Dying at home (a ward breach) is handled by `HomeRevival`.
- **Failed raids:** `PlayerSnapshot.AfterFailedRaid` keeps knowledge, condition, the safe pocket and the deployed
  equipment from the loadout captured at departure, worn by `DurabilitySettings.LossOnFailedRaid`. Durability is stored
  as wear on `ItemStack`; items with durability never stack.
- **Tools:** an item's tool tier is the highest resource tier it gathers (Stone 2, Copper 3, Iron 4); tier 1 is gathered
  by hand.
- **Gathering minigame** (`Gathering/*`): `PlayerGathering` (on the player prefab) intercepts work on nodes whose tool
  has a `GatheringToolProfile` in `GatheringMinigameSettings` (axe, pickaxe, sickle: bar speed, zone widths, loudness),
  holds the `Interactable` open and runs a plain-C#
  `GatheringSession` per node (`GatheringNodeDefinition.swings`). Crits call `ResourceSource.GrantBonus` plus
  `CombatFeedback.HitStop`; every swing calls `ResourceNode.NotifySwing`. `ResourceNode` raises `Swung`/`Harvested`/`Regrown`
  and delays hiding its renderers by the break time; `ResourceNodeFeedback` (auto-added) plays them from the node's
  `HarvestFeedbackProfile` (sound, pooled `PooledEffect` particles, node shake, break/regrow pop; per-field fallback to
  `GatheringMinigameSettings.DefaultFeedback`) and exposes UnityEvents for per-prefab one-offs. The marker rises once per
  swing and, with no press, the tool comes down as a normal swing; only a press well before the zones is glancing. Glancing blows
  wear the tool by `DurabilitySettings.WearPerGlancingBlow`. `TimingBarView` is the procedural bar. In a raid each
  swing goes through `GatheringNoise` (wakes `CreatureSleep` within a radius scaled by loudness, feeds annoyance). `ForestAnnoyanceSystem`
  is a raid system (Raid Systems tab, tuned per raid) that `ForestAnnoyanceDriver` runs: Stirring raises `RoamingSpawner` caps/rate,
  Angry calls `HuntNow`, Wrath spawns one wave from its table; `ForestAnnoyanceView` shows the meter. `RaidDirector`
  tallies swings into `RaidSession.Gathering` (`GatheringStats`, plus peak annoyance from the driver), shown in the raid
  summary by `RaidReportText.Gathering`. Tuning: Systems Editor > Player > Gathering Minigame.
- **The swing:** the result of a gathering swing is settled by the press, but the blow is not. On the Mine Wall and Mine Ground
  states `WorkSpeed` holds the clip raised `SwingWindUp` seconds before contact (measured from the clips into
  `GatheringMinigameSettings` by `BuildWoodcutting`, using `CombatAnimationSetup.ContactTimes`); the press releases it, and
  `PlayerGathering.LandBlow` runs when it lands, so sound, chips, noise and completing the node all arrive with the tool.
  A node that is more than its bounds implements `IHarvestBody`: where the tool lands, and its size for
  `AudioManager.Play(sound, position, size)`, which pitches and levels one recording for a sapling or an old oak.
- **Felling** (`Gathering/*`, all numbers in `Resources/TreeChoppingSettings`): `ChoppableTree` opens a `TreeNotch`, shakes leaves
  down and creaks on each swing, and on the last one reads its model into a `TreeParts` (plain data; a scene tree and a painted terrain tree,
  through `TerrainTreeFelling`'s stand-in, read the same way) and starts a `FelledTree` from the Felled Tree prefab. That is a
  real rigid body on a hinge at the cut: gravity does the fall, the hinge gives at 62 degrees so the butt kicks, and the
  logs of the felling (`FellingLogs`, a share of the old yield) are given when it lands. `FellDirection` picks open ground away
  from the player. Only the trunk collides, and only with a `TreeGroundPatch` copied from the terrain's heights on a layer
  of its own: the crown just sinks in, and `Physics.IgnoreCollision` on a TerrainCollider doesn't reach its painted trees,
  which would hang the trunk. So a tree passes through a wall if it falls into one; the direction it picks avoids that. Once still, `FelledLog` takes over through the Felled Tree node, so the swing minigame,
  bonus logs and noise work as usual: the first run limbs it (sticks, and the model is swapped for a clean `LogMesh` trunk),
  each later one cuts a section from the butt (logs, and a `TimberPiece` rolls free). Only the next section can be reached.
  On the way down `TreeImpacts` crushes what is under it, by how fast that part of the tree is moving: creatures are the
  feller's kills, allies are spared, the player takes a share (`CrushShare`). Standing trees it meets are lines to it
  (`TreeContact`), as painted ones have no colliders of their own: each is knocked (`TreeSway`, a damped `TreeSpring`), keeps a
  little of the lean, sheds leaves and takes speed out of the fall. A painted tree can't lean, so `TerrainTreeFelling.Knocked`
  stands a copy in for it while it sways. The stump is left until the tree grows back. The fallen tree is not saved: a save and load clears it, and it clears
  itself after `FallenTreeSeconds`. Sounds: `Tools/Audio/woodcutting.py`; textures: `Tools/Art/timber_textures.py`;
  prefabs, profiles and particles: `AgentScripts/BuildWoodcutting.cs`.
- **The portal** (`HomePortal`) is the hub: talking, starting the pending breach, strengthening the ward (which grows
  `BuildPlacer`'s radius). `WardBreachDirector` spawns the breach's enemies along its marked path and makes buildings
  invulnerable while it runs.
- **Residents:** `RescuableTraveler` follows the player in a raid (wearing the freed person's own model, swapped in by `Spawn`); extracting
  with her adds a `ResidentRecord` to `SettlementState`. One whose `ResidentDefinition` › Fights When Freed is set (Eirik) comes out as a
  fighting `Companion` instead (`RaidCompanions.FreeFighter`, settled home with the lost one), armed with Found With Weapon/Armour, which
  become their kit once home (`RescuableTraveler.GiveFoundKit`). `ResidentSpawner` places residents in Safe Haven; `ResidentNpc` offers
  their jobs in conversation (`Talkable`).
- **Spike traps** are hidden from creatures (`SpikeTrap.HiddenFromCreatures`: `MonsterTargeting.CanTarget`, `HomeAssault`), and each bite
  wears a fifth of their health until broken (repaired like any building).
- **Purification:** `PurificationAltar` queues batches in `SettlementState`; `SettlementSystem` ticks them everywhere
  (also during raids) while someone holds the Alchemist job.

## Gathering bootstrap and tiers

`Tiers.Min` is 0; Tier 0 is shown as `0`, not an absent tier. Sticks, Small Rocks, and Berries are hand-picked Tier 0 items/nodes. SafeHaven contains four Sticks and four Small Rocks nodes under **Tier 0 Forage**, with separate save ids and 90-second regrowth. The new items have simple placeholder models, pickup prefabs, and rendered icons.

`ItemInventory.GatheringTier` returns 0 without a tool. Players with `PlayerEquipment` must equip a matching, unbroken tool; inventory-only users use their best carried tool. `ResourceNode.CanInteract` enforces the requirement before preview and interaction start. `GatherTool.None` is explicitly hand-pickable; Tier I tool nodes no longer accept bare hands.

The three first stone-tool recipes consume Sticks and Small Rocks, not Oak Wood/Grey Stone. Stone Hatchet has tool strength 1; Stone Pickaxe intentionally keeps strength 2 to bootstrap copper. Item tier and tool strength are not interchangeable. Tests in `BootstrapProgressionTests` and `InteractionTests` (category `GatheringProgression`) cover the assets, hand-picked yields, crafting, and tool gating.

`Interactable` ignores inactive visual colliders when measuring reach (including the repaired portal's hidden model); without a live solid collider it uses the interaction origin. `PlayerInteractionOutline` on the player prefab outlines nearby interactables or the first unobstructed collider under `CameraPointer` (mouse or action-camera crosshair). It uses disposable mesh/skinned-renderer children (`OutlineCopies`, also used by the bow's red `ArcheryTargetOutline`) and shared `InteractionOutline`/`InteractionOutlineMask` materials, never changes original materials, hides depleted/disabled visuals and while windows/pause are open, and casts no shadows. The URP shaders draw a depth-tested, three-pixel amber silhouette, not an x-ray or a promise that tool requirements pass. A colourless mask reserves stencil bit 0 for the original silhouette; the expanded double-sided hull draws only outside it, so thin ground-level sticks do not lose their contour to buried backfaces. They run at queues 2998/2999, after opaque rendering, so URP Deferred does not override their stencil states. Tests: `InteractionReadability` (both orthographic and perspective rendered-pixel checks).

The eight starter forage nodes have slightly larger model silhouettes and 1.1-metre local clearings in SafeHavenTerrain's detail layers; vegetation elsewhere is unchanged. Light equipment still uses Quickstep, now with `Slide_Start` instead of a landing-only clip; distance, stamina, invulnerability, load thresholds and cooldown are unchanged.

## Editors for designers

| Editor | For | Menu |
|---|---|---|
| Content Editor | Things: items, resources, recipes, buildings, monsters, quests, raids, residents, jobs, ward breaches. A raid page has tabs: Overview, Rules, Enemies, Resources, Loot & Events, Escalation, Systems, Preview | Safe Haven > Content Editor |
| Systems Editor | Rules and numbers: survival, carrying, death and repair, movement and combat, raids and the portal, the portal and building, residents and purification, breaches, loot and rarity. Edits the settings assets and shows derived numbers (minutes until hungry, raids until gear breaks, raid length with Sparks) | Safe Haven > Systems Editor |
| UI theme | Window, button and text colors of every UI prefab | Safe Haven > UI |
| Level tools (`Editor/Level`) | Building the world by hand: **Scatter Brush** paints weighted `ScatterPalette`s (`Data/Level/Palettes`: forest trees, rocks and logs, wood and stone nodes, forage) on the ground with spacing, slope tilt and sink (Shift erases); **Drop to Ground** (End / Shift+End aligns to the slope) sets objects down by the bottom of their meshes; **Level Check** finds floating, buried, unreachable, under-water, crowded and off-terrain gameplay objects, save id problems, missing scripts and leftovers, with fixes, and counts the level's contents. See [level design](../../../Docs/LevelDesign.md) | Safe Haven > World, Safe Haven > Scene |
| World Tools (`Editor/Level/Tools`) | The level designer's hub. `WorldToolsWindow` (tabs Place, Terrain, Water & Plants, Sky & Weather, Scene; its buttons run the Safe Haven › World / Scene menu items, listed in `MenuPaths` and checked by `WorldToolsTests`), `WorldToolsOverlay` (Scene view panel), `PrefabCatalog` (level prefabs by folder and name into designer groups, and by set: the two `WorldLook` packs or Original), `GroundLayerPainter` (Terrain › Paint ground: adds a layer to the terrain, rebuilds its displacement and opens Unity's Paint Texture brush on it by reflection, best effort; Terrain Tools layer palettes per look; a look's plants as detail prototypes) and `TerrainLayerWatcher`, `SceneFolders` (the numbered top-level folders 00 Systems … 07 Ambience, Safe Haven › Scene › Tidy Hierarchy; tools that look for a named top-level object use `SceneFolders.Find`/`IsUnder`/`Place`, so it may sit inside a folder), `PrefabPlacer` (click-to-place with a drawn preview, never a scene object; parents under Level Props or a raid map's content), `GroundStick` + `PlacementSettings` (EditorPrefs; drag-in, duplicate and Move-tool drops settle on the ground via `GroundPlacement`, joining the move's undo step), `ScenePlayability` (Make Playable copies the gameplay roots from SafeHaven.unity or Raid_MistyWoods.unity with `Unsupported.DuplicateGameObjectsUsingPasteboard` so references between them hold, stands the player, adds the kind's pieces, bakes the NavMesh, adds to Build Settings; `Check` lists errors, warnings and notes with fixes) | Safe Haven > World Tools, Safe Haven > Scene |
| Level spawners (`Level/MobSpawnZone`, `Level/ZonePolygon`, `ResourceInventory/RandomResourceNode`) | `MobSpawnZone`: a drawn polygon that spawns creatures from its list or a Spawn Table on start, when the player comes near or on `Spawn()`, refills on a timer, raises `Cleared` (editor: `MobSpawnZoneEditor` handles). `RandomResourceNode`: becomes a gathering node of a kind and tier range from `ContentDatabase.GatheringNodes`. `ResourceNode` applies `GatheringNodeDefinition.ModelVariants`/`VariantScale` per spot. See [level design](../../../Docs/LevelDesign.md) | World Tools › Place |
| World Builder (`Level/World`, `Editor/Level/World`) | Non-destructive, spline-based world building. Runtime assembly holds only data: `WorldFeature` (a `SplineContainer` plus settings; `RiverFeature`, `PathFeature`, `CliffFeature`, `BiomeArea`), `KnotValues` (per-knot multipliers kept with their knots), `WorldTerrain` (on a terrain: settings and what was built, by hash), `WorldTerrainStash` (asset: the ground before any feature, per touched height/paint/detail cell, and removed trees), `CliffKit`, `TerrainPaintRules`, and `ScatterPalette` (moved here so scene components can use palettes). Editor: `WorldBuilder` watches feature edits, spline changes, deletions and hand sculpting, and rebuilds the affected terrains after the mouse is released (each build joins the triggering edit's undo step); a build reads the heights (absorbing hand edits: base += current − last), runs each `FeatureBuilder` (River/Path/Cliff/Area) in order over `HeightLayer`/`PaintLayer`/`ClearLayer` working sets built from `LineField` distance fields of the sampled `SplineLine`, makes room in the terrain if needed, restores cells no feature touches any more, clears and restores grass and terrain trees, moves grounded objects with the ground (`GroundGlue`) and regenerates each feature's `Generated` objects (river water mesh with per-vertex flow and a `WaterSurface` centre line, waterfall plunges, cliff pieces fitted to the face, scatter). `WorldAssets` makes the CC0 prefabs, palettes, ground layers, cliff kit, paint rules and materials; `WorldLook` describes the two converted packs the menus now build with (Forest Lake for the Haven, Mossy Forest for the raids: prefabs, grounds, palettes, crags, paint rules, the terrain material template) and makes the Mossy Forest's data; `WorldPaint` auto-paints by slope/height/hollowness; `WorldEditors` has the draw mode and knot handles (and `UseLook`, which gives a terrain its own copy of a look's tessellated material and grounds); `WorldMenus` the GameObject menu. `Shaders/Terrain/WorldTerrainLit` is URP Terrain Lit plus triplanar rock on steep ground, anti-tiling and colour variation, generated by `AgentScripts/GenerateWorldTerrainShader.py`. Tests: `WorldBuilderTests`. See [level design](../../../Docs/LevelDesign.md) | GameObject > Safe Haven > World, Safe Haven > World |
| Haven World Planner (`Editor/Level/HavenWorld`) | The Haven world's recipe drawn as a map and counted before anything is generated: seeds, layers, problems (unreachable ground, dull walks, dead ends, empty ground), a readout under the pointer. See [level design](../../../Docs/LevelDesign.md) › The Haven world | Safe Haven > World > Haven World Planner |
| Sky Controller | Time of day, clock speed and weather, in edit and Play mode | Safe Haven > World > Sky and Weather > Sky Controller |
| Environment HUD | Read-only top-centred clock/phase timeline and vector weather symbol, bound to the scene sky rig; no separate clock or saved state (see [weather](../../../Docs/Weather.md)) | Safe Haven > Setup > UI > Add Environment HUD to Scene |
| Voice Lines (`Editor/Audio/VoiceLinesWindow`, `DialogueVoices`) | Every line a character says, whether it is recorded, and the buttons that record it: **Speak new lines** finds the lines, has LocalSpawn speak the ones without a recording and adds them to the game; a selected line can be heard, given a mood, a feeling in words, a strength or another take, and spoken again. See "Spoken dialogue" | Safe Haven > Voice Lines |
| Planner import (`Editor/Planner`) | Reads `manifest.json` from the external Progression Planner app (`D:\Safe Haven\ProgressionPlanner`, outside this repo). Shows New / Changed / Error entries with old → new values and writes only after confirmation. Never deletes or overwrites; matches existing assets by GUID, then id. Kinds: items, essences, buildings, recipes, gathering nodes and weapons (`WeaponDefinition`, keyed by asset name; edited, never created: new weapons come from the Content Editor). Items carry their weapon reference and armor stats (`stats` lines). CLI: `sh_planner_preview`, `sh_planner_apply` | Safe Haven > Content > Import Planner Data |

### CLI commands (`Editor/Cli/`)

Project commands for the Unity CLI, so tools and agents don't need long `eval` scripts for routine checks. Each is a
static `[CliCommand]` method (Pipeline package), tagged `safehaven`, and returns short plain text. List them with
`unity command --query sh_`; run one with `unity command sh_give --format json --no-banner -- --id IronOre --amount 10`.

| Command | Mode | Does |
|---|---|---|
| `sh_content --type --filter --fields --limit` | any | List content (item, recipe, node, building, quest, monster, raid, modifier, essence or a class name). One match shows every field |
| `sh_health --page` | any | Runs every Content Editor page's `FindProblems` |
| `sh_find_refs --asset` | any | Files that reference an asset (by path, GUID, id, display name or file name; every asset sharing the name) |
| `sh_missing_refs --folder` | any | GUIDs in scenes/prefabs/assets that point at deleted assets |
| `sh_player` | play | Scene, raid, HP, needs, stats, bag, pocket, gear, essences, active quests |
| `sh_give --id --amount --to bag\|pocket\|stash` | play | Give items or essences; a negative amount takes them |
| `sh_clear --what`, `sh_player_set --health --hunger --thirst --invulnerable` | play | Test setup |
| `sh_quest --action list\|start\|complete\|progress\|turnin` | play | Quest state |
| `sh_raid --action status\|launch\|extract\|skip\|die` | play | Drive a raid; `skip` stops just short of the end so the director finishes it normally |
| `sh_spawn --id --count`, `sh_save --action save\|load\|info` | play | Spawn monsters on the NavMesh; save/load |
| `sh_sky --hour --weather --transition --speed --lightning` | any | Show or set the time of day, clock speed and weather (`SkyCliCommands`; the Sky Controller window does the same) |
| `sh_level --fix --census` | edit | The Level Check on the open scene: contents and problems; `--fix true` applies every fix it can (undoable, not saved) |

Lookups (`CliLookup`) match an asset by id, display name or asset name, then by a unique partial match, and fail with
the candidates when a key is ambiguous. Add a command by writing another static method in `ContentCliCommands` or
`PlaytestCliCommands`; it registers on the next recompile. New content pages are picked up by `sh_health`
automatically through `ContentEditorWindow.CreateSections()`.

## Cheat menu (F1)

For playtesting in the Editor and in builds: switches that stay on across scenes (invincible, one-hit kills, endless
stamina, no hunger or thirst, move fast, free costs, no requirements) and one-off actions on five tabs (player, items,
raid, spawn, world).

- `Cheats` holds it all as plain static calls with no UI, and `sh_spawn` shares its `Spawn`. Switches live for the session
  and are never saved. Each use raises `Cheats.Used`, which `PlaytestLogger` writes as a `Cheat` row, so a helped run shows
  in its CSV.
- The game asks `Cheats` in only three places: `MaterialPool` (free costs), `BuildingUnlocks` and `StationCrafting` (no
  requirements), and `RaidLauncher` (no requirements opens a locked raid).
- `CheatSystem` (persistent, from `GameSystems`) listens to System/CheatMenu, gives each new player the switches that are
  on, and ticks those that keep working.
- `CheatWindow` is built in code in the scene the first time it is asked for, and goes with the scene. It holds a `GamePause`
  while open, so the raid clock stops and typing in its search box can't reach the Player map.
- The Raid tab starts a raid of a chosen layout mood ("type"), shape and size (the type's own, Normal or Large): `Cheats.StartRaid` finds a seed that rolls them (`RaidLayoutPlanner.FindSeed`), so the run is an ordinary one. The state line names the running raid's mood, shape, size and seed.
- `Resources/CheatSettings` lists creatures, raids, weather and essences, as a build can't search the project. Refill it with
  `AgentScripts/BuildCheatMenu.cs` after adding one; `CheatTests` fails until then. **`inReleaseBuilds` is on so builds can be
  playtested: turn it off before release.** The Editor and development builds can always open the menu.

## Combat feel

- `Damageable` raises the game-wide `AnyDamaged` event after every hit. `CombatFeedback` (a persistent system) turns
  it into a `HitReaction` on the target, and, when the player is the attacker or the victim, a hit stop
  (`Time.timeScale` dips for a few real-time milliseconds) and `CameraShake.Add`.
- `CameraShake` is added to the scene's Cinemachine camera automatically. Other systems may call `CameraShake.Add` too.
- `AttackTelegraph` (on monster prefabs) draws the attack's range and arc from its `AttackDefinition` and fills it
  over the wind-up (`HitDelay`); when it is full, the hit lands.
- **Warnings on the ground** (`GroundMarks`, `Shaders/GroundTelegraph.shader`; Docs/LookAndFeelResearch_2026-11-18.md V1): a strike's
  area, fill and heavy edge, a spent foe's opening ring, a lob's landing (`LobStrike`), a hazard (`GroundHazard`), the Hunter's Mark and
  the backstab zone are each a box (`GroundMarks.Box`, x and z the radius, y ±2.5 m) whose shader reads the scene depth and paints the
  shape onto the surface inside it, so it lies over slopes and steps. Steep surfaces fade out, and what stands more than half a metre
  over the terrain under the mark (characters, tall rocks) never takes it (`GroundMarks.BindGround` binds that terrain's heightmap).
  The shape rides on the property block (`GroundMarks.Shape`): arc, ring, rim in metres, gradient, a fill's glowing front, the hit's
  flash, and a pattern so colour never carries the kind alone: solid rim (ordinary), dashed rim (any blow breaks it off), hatched
  (no guard stops it: unblockable fills, hazards). Options › High-Contrast Warnings widens the rims with a dark line inside. Without
  CombatFeel › Ground Mark Material, or on a pipeline with no depth texture, the flat fans of before (`AttackTelegraph.FanFor`/`BandFor`,
  Telegraph Material) are drawn.
- `PlayerDodge` dashes through `PlayerMovement.Dash`, makes the player's `Damageable` invulnerable for a moment
  (`AddInvulnerability` / `RemoveInvulnerability`, which can stack). A hit avoided this way raises `Damageable.Evaded`.
- Effects, sounds and the rest of the feedback are listed under "Combat technique" below; see [combat](../../../Docs/Combat.md).

## Combat technique: slow, deliberate, dangerous

The player is no super soldier: combat is about reading the enemy and committing, not clicking. Rules are in
`Resources/CombatTechniqueSettings` (Systems Editor › Player › Movement & Combat); the design is in [combat](../../../Docs/Combat.md).

- **Chains** (`PlayerCombat`, rules in `ComboRules`, tested): a weapon's `combo` list is walked by presses *in time*
  after each swing; a press in the Buffer Window before the chain point is kept (earlier ones are dropped: `SwingMotion.Buffers`) and,
  if before the swing lands, only misses the rhythm bonus (`EarlyPressFumbles` makes it fumble the chain instead); a press right as a
  swing recovers builds a small rhythm bonus. The last step is
  the finisher (more damage and poise). The light swing starts on the press; held for `HeavyHoldSeconds` while it still
  winds up, it turns into the **heavy attack** (`heavyAttack`, paying only the stamina difference); a ready counter
  uses `counterAttack`.
- **Poise bar:** `WorldHealthBar` copies its own parts into a thin strip under a monster's health at runtime and reads `MonsterAI.Poise`
  (Options › Gameplay › Poise Bars), so no prefab needs it.
- **Landing a swing** (`PlayerCombat`, arithmetic in `StrikeRules`, tested): `AttackDefinition` plays a build-up (`AnimationSpeed`), a
  strike (`StrikeSpeed` for the last `StrikeLead` seconds) and a follow-through; `PlayerAnimationController.UpdateSwingSpeed` drives them
  through `ActionSpeed`. The lunge (`StepIntoBlow`) runs over the attack's Lunge Share of the wind-up, at least `LungeSeconds`
  (`SwingMotion.LungeLead`), ending at contact. A held heavy swing waits at the top
  of its wind-up (`IsCharging`, `Charge`, `ChargeFull`) with its clock stopped by `chargeHeld`. `LandSwing` finds targets, orders them by
  `StrikeRules.SweepPosition` and queues each as a `PendingHit`, applied through `AttackResolver.Apply`, so a sweep strikes in the order the
  blade reaches them. `AttackDefinition.Impact` scales hit stop, shake, blood and the corpse's throw; it changes no damage. Monsters still
  use `AttackResolver.Execute`, one frame for all.
- **Dodging around** (`PlayerDodge.SteerAround`, rules in `DodgeRules`, tested): with `PlayerFocusTarget.HasFocus`, steered toward or past the target,
  the dash turns each frame (`PlayerMovement.SteerDash`) toward `DodgeRules.SpotBehind`, along the circle while the straight way is blocked, and ends on
  arrival. `CanBeCutShort` holds a rush back until then. Any dodge ignores collision with nearby monsters' bodies while it lasts (`PassThroughBodies`).
  `MonsterAI.IsOpenToBackstab` is staggering, or `State.Attacking` for a definition with `OpenWhileStriking` that isn't `IsElite`. `PlayerDodge` refunds
  part of the dodge on `PlayerCombat.Backstabbed`.
- **Enemies answering backstabs** (all in `MonsterAI`, numbers in Combat Technique): `OnDamaged` sees `HitTechnique.Backstab`, breaks off the strike and sets
  `answerAt`; `AnswerBackstab` starts a strike (`MonsterAttacks.ChooseAnswer`, ignores cooldowns) or a hop (`State.Hopping`, invulnerable). `BackstabMemory`
  (plain, tested) is per instance; those of its side nearby learn too. While striking, `SeesBackstabComing` polls the player's wind-up, one roll per swing.
- **`MonsterAI` is an `IHitGuard`** on its own `Damageable`: `parryUntil` for a parry it saw coming (`PlayerCombat.Rebuff` throws the player back), and the
  definition's shield (`GuardRules.ResolveShield`) while `Chasing`. A blocked blow still pays poise through `OnDamaged`. New shield-bearers need a
  `ShieldArc`, a slow `turnSpeed` and a `MonsterShieldPose` on the prefab, which raises the arm over the animation.
- **Taking turns at the player:** `MonsterAI.HoldsBack` counts others with `MonsterAttacks.IsClosingIn` each time one is ready to strike (no tokens to leak),
  and `AttackTurns` (plain, tested) says strike, stand ready or circle. Monsters targeting anything but the player don't take part.
- **Combos and held blows** are data on `MonsterAttack` (`followUps`, `holdChance`), melee only. `MonsterAttacks.Blow` moves on and `MonsterAI.UpdateAttack`
  raises `AttackStarted` again, so the animation, pose and telegraph treat each blow as a strike. A hold stops the strike's clock: `IsHolding` is what
  `AttackTelegraph`, `MonsterPose` and `MonsterAnimationDriver` also stop for. A new strike on a humanoid sets its attack's Animation State and a speed
  fitted so the clip's contact lands at Hit Delay (`CombatClipKit`; the bulk Set Up Combat Animations is retired).
- **Enemies of their own (2026-11-15, Docs/EnemyCombatResearch.md › Status):** humanoid creatures play clips the player never does
  (`MonsterHumanoid.controller` plus `Draug`, `Shieldbearer`, `Caster` override controllers). `MonsterAnimationDriver` plays an action without a
  state by its kind (`Call`, `Cast`, `Throw`), lets a channel go in `<state> Release` at the attack's Strike Lead before the hit, sets `Ready`,
  `MoveX`/`MoveZ` (from how it moved, so a co-op copy steps too) and `Staggered`, flinches by direction and on the `Flinch Arms` layer in its own
  recovery, and draws (`Draw`) when `MonsterAI` pauses on spotting (Monster Definition › Spotted Pause). `AttackTelegraph` colours interruptible
  strikes, edges a creature's great blow (Monster Attack › Heavy) and draws the opening ring from `MonsterAttacks.TryGetOpening`.
  `MonsterAttacks.SelectAttack` picks among weighted actions by chance (Weight, When Foe, `RepeatPenalty`, `FoeBonus`; pure and tested);
  `MonsterAI.ReadFoe` reads guard, backing off, bow and flank. Co-op poses carry poise and a waiting flag (20 bytes).
- **Creatures answering back (phase C):** `MonsterAI.Answers` (partial): `TakeBlowOnPoise` fells (`IsFelled`, Felled Seconds) or breaks a
  raised shield (`GuardBroken`, `MonsterShieldPose.Splinter`); the weapon guard (`NoteLightBlow`, `WeaponGuard` from `Guard`,
  `UpdateWeaponGuard`, Monster Definition › Answering back); `UpdateHurt` (When Hurt: Fury, Desperate); `DodgesArrow`. `ArmourDebris` breaks
  named pieces off a body (`CreatureWounds` per chip, Armour Parts). Elite kinds `UnyieldingBehaviour`, `WatchfulBehaviour`,
  `PressingBehaviour` set `MonsterAI.IsUnyielding`, `BackstabsForeknown`, `Presses`. Rules in `GuardRules` (`FellsReeling`, `IsLight`,
  `RaisesGuard`, `SidestepsDraw`). The pose stream's hunting byte also carries Felled (0x40) and Guarding (0x20).
- **Ranged and stealth (2026-11-15, Docs/RangedStealthResearch.md › Status):** `StealthReadout` (local player: the noticer's cone and
  close ring, the unseen ring, an edge arrow; sound reach is NoiseMeterView's, the noise rings were removed 2026-11-15) reads `MonsterAI.NoticeLevelOf` (`MonsterSenses.Noticing`;
  co-op: two pose bytes, 22 bytes a pose, wire format 24); `AwarenessIndicator` draws the faint "?". Ambush is judged per blow from
  where it comes (`MonsterAI.IsUnawareOf`, `JudgeAmbushFrom` from `Guard` and the host's friend-hit path; `PlayerProficiencies.CaughtUnaware`
  and `AmbushScale` overloads). Quiet kills (`PlayerNoise.IsAmbushKill`, Perception Settings › Ambush), `SuspectAt` for creatures that see
  a kill, `Concealment` on shrub prefabs (`PlayerStealth.Cover`), `BirdProfile.AlarmRadius`. Bows: `WeaponDefinition.DrawWeight`,
  `HasEscapeShot` (a Focus circle, `PlayerArchery.TryEscapeShot`), `WeaponSignature.HuntersMark` → `HitTechnique.Marking` → `MonsterAI.IsMarked`
  (poise ×, ring; pose bit 0x10); `ArcheryRules.DamagePerSecond`. Staff: `CastVolley` through `MonsterProjectile` (spell, multipliers,
  half on a repeat), `PlayerCombat.IsCasting`/`CastTarget`/`CastLoosed`, `CastAimLine`. Telemetry: `CombatTally` Bow.*, Staff.*, Ambush,
  Spotted.* (`MonsterAI.SpottedPlayer`). Co-op: `PlayerLookState.Drawing` → `FriendHitbox.IsDrawing`; `NetworkPlayerAvatar` NoiseRpc,
  ShotRpc, CastRpc (visual-only arrows and bolts).
- **Player stats (2026-11-15, Docs/PlayerStatsResearch.md › Status):**
  - **Balance:** `FightMath` (Combat, plain C#) is the one formula for damage share, toughness and blows. It is used by `GearBalance`,
    whose `StackedKitOf` counts every source, held by `RaidTierTests` at ×1.5 toughness and ×1.35 damage, and by `FightCard` (UI),
    the character window's Fight card.
  - **Tonics:** `PlayerBoons.TonicSlots` comes from Survival Settings › Tonic Slots, plus `BuildingLevel.extraTonicSlots`, plus
    `PerkTechnique.SecondVial`. `BoonRecord.IsTonic` marks a tonic.
  - **Load:** `PlayerEquipment.LoadOf` counts a bow at `BowLoadShare`.
  - **Planner and tooltips:** `RaidHarms` (Raids, plain C#) reads fire, frost and blight off a raid's creatures, using
    `GroundHazard.Harm` for the ground they leave. `ItemTooltipView` shows `MealFamily`, `EffectOf` and per-stat arrows. `StatNames`
    shows Might and Blight.
  - **Telemetry:** Kit and Hurt rows in `PlaytestLog`.
- **Swing timing (2026-11-15):** `CombatSwingTiming` (Editor) measures a player swing's clip on the rig (weapon hand: end of
  wind-up, contact, settle) and fits Animation Speed, Strike Speed, Strike Lead and Follow-Through Speed to the attack's unchanged Hit
  Delay and Recovery Time; `CombatSwingTimingTests` hold every swing to it. Swing states leave at the clip's end (0.15 s).
- **Enchanting (2026-11-15, Docs/EnchantingResearch.md › Status):**
  - **Learning:** `EnchantmentDefinition` gains slot flags (Head to Staff; a shield is `Shield`), `Source`, `Tier`, `RequiredRunecraft`,
    `KnownFromStart`, `KnownInOldSaves` and `IsGreat`. `CharacterProgress.Knows`/`Learn` keep learned ids, saved as
    `ProgressSaveData.enchantments`; when `enchantmentsLearned` is false the save is old and learns the first 14.
  - **Inscriptions** (Essence, plain C#): pools by source and tier, `Pick` (unknown first), `Grant`, `Read`, `CanCarve` (Runecraft or
    the carver's reach: `JobDefinition.carvesPast` by rank), `Give`. An inscription is one `ItemDefinition` (`inscription`) whose
    `ItemStack.Enchantment` is what it teaches; `ItemStack` keeps an enchantment on inscriptions as on gear.
  - **Sources:** `LootOnDeath.inscriptions` (great creatures), `EliteAffixDefinition.inscription`, `LootCache`, `GiveInscriptionOutcome`,
    and `CarvedStone` (Interactable; the `CarvedStone` prefab in the Standing Stones, Livs Circle and Living Stones sites).
  - **The once rule:** `GearPower.CountsEnchantment`/`CarrierOf`, used by `GearSet.ApplyStats` (it reapplies every enchanted slot on
    a change) and by `PlayerRelics` (each power started once).
  - **Great enchantments:** `GreatEnchantmentEffects.cs` holds `RelicEffect`s for verbs. They use the hooks `PlayerRegain.WonScale`,
    `PlayerStealth.Veil`, `PlayerCombat.FlinchWarded` and `Near.Enemies`.
  - **Liv:** `EnchanterTalk` (ResidentNpc topics).
  - **Quests:** objectives `EnchantItem`, `LearnEnchantment` and `GiveInscription`; events `Enchanted`, `EnchantmentLearned`,
    `InscriptionGiven` and `InscriptionFound`; rewards `rewardEnchantments` and `rewardWorkFor`/`rewardWork`.
  - **Balance:** `GearBalance.StackedKitOf(tier, gear, enchanted, reached)` counts the best fitting enchantment per piece once, and
    stacking by what is within reach at a tier. `FightMath` counts physical and strike-kind resistance (`Resist`).
  - **Co-op:** `StatusEffects.Applied` → `CreaturePuppets` StatusMessage → `CreatureHost.OnStatus` (wire format 25).
- **Heavy swings that push through:** `WeaponDefinition.HeavySwingArmor`, read by `PlayerCombat.IsPushingThrough`, which sets the player's `DamageTakenMultiplier`
  and skips the flinch. The player's multiplier belongs to `PlayerCombat`.
- **Archery feel:** `ArrowProjectile.Strike` parents the arrow to the nearest bone or rigid part (`NearestBodyPart`, found before the blow, so a kill's corpse
  takes it along) and `ReturnToPool` takes it back out; its trail is made in code. Body sounds come from `CombatFeedback` (the bow's Hit Sound), `arrow.HitSound` is
  scenery only, and `HeardAt` brings the player's far blows within earshot. `PlayerFocus` earns from `Combatant.DamageDealt` on the bow's shot.
- **Rush attacks** (`SwingKind.Rush`, `WeaponDefinition.RushAttack`): `PlayerCombat.WantsRush` turns a press during or just after a dodge, or on
  the run (`StrikeRules.IsRunningAttack`), into a rush; a queued rush begins once `PlayerDodge.CanBeCutShort`, and `CutShort` ends the dash. Its lunge
  runs for the whole wind-up. **The fight:** `StrikeRules.FightIsOver` keeps `GameState.Combat` while `IsHunted` (a monster within `FightHoldRange` is
  `IsEngaging` the player); being struck, blocking or evading enters it.
- **Planted heavy swings** (`PlayerAnimationController.plantedSwing`): a heavy swing plays on Upper Body until its strike, then `StrikeWithWholeBody`
  crossfades the same clip on Combat Full Body at the same clip time. **Left hand:** `TwoHandGrip` (`[DefaultExecutionOrder(100)]`, after the animator)
  solves the left arm with `ArmSolver` onto a point along `HeldWeaponShape`'s handle.
- **Focus on an enemy** (`PlayerFocusTarget`, rules in `TargetRules`, tested): reads `MonsterAI.Active` five times a second while in
  `GameState.Combat` with a melee weapon, and calls `PlayerMovement.SetFocusDirection`. `AimDirection` then means "toward the focused enemy",
  so swings, skills and facing follow it with no change of their own; `RawAimDirection` is still the cursor. It stands aside while the aim
  points past `FocusFreeAimAngle`. `PlayerCombat.TrackFocus` keeps a winding swing turning toward it. Ring: `Graphics.RenderMesh`.
- **Weapon arts and backstabs:** `WeaponDefinition.WeaponArt` (a Focus circle; its follow-ups free in their window), `SwingKind.Art`, `HitTechnique.WeaponArt`. Input is the
  CycleArrows action (the bow ignores melee, and melee ignores the bow) or attacking while guarding without a shield. Focus pays and `CostOf`
  charges no stamina; arts earn no Focus. A hit on a `MonsterAI.IsOpenToBackstab` from within `BackstabArc` behind it is `HitTechnique.Backstab`
  (`PlayerCombat.IsBackstab`); `BackstabMarker` draws the wedge, added by `CombatFeedback` on `AnyStaggered`, warming with `BackstabReadChance`.
- **Blood and corpses** (made in `CombatFeedback.OnAnyDamaged`): `BloodEffects` is one scene-wide prefab of three world-space particle systems
  that emits each particle itself with its own velocity (`StrikeRules.HitForce`, `SprayDirection`); stains raycast the ground and lie along its
  normal. `DeathRagdoll` takes the monster's `Model` (or, without one, its non-UI children) out of it into a new corpse object at the
  moment of the blow, so `Damageable`'s own death, loot and removal carry on untouched; `MonsterPose` notices its visual has left and stops.
  Colliders are on Ignore Raycast and ignore the player's controller. `MonsterDefinition`: `Bleeds`, `BloodColor`, `RagdollOnDeath`. The corpse
  pumps `BloodEffects.Spurt` from the struck body and starts `PoolUnder` once its heaviest body is still; pools are a fourth particle system whose
  Size Over Lifetime is the spreading (built by Build Blood and Markers).
- **Weapon trail** (`WeaponTrail`): a ribbon between the held model's tip and a point along its longest axis, recorded in `LateUpdate`, smoothed
  with Catmull-Rom and drawn with the slash material. `CombatFeel.SlashArcs` keeps the old flat arc available.
- **Movesets** (`CombatMovesets.cs`, part of Set Up Combat Animations): `AttackSpec.From` names the attack a swing takes its numbers and cadence
  from, so swapping a clip changes no damage per second. `CombatMovesetTests` guards states and shape. Humanoid monsters: `MonsterAnimationDriver`
  crossfades `AttackDefinition.AnimationState` at `AnimationSpeed` (fitted to `HitDelay`) and flinches through a `Hit` state.
- **Getting out and flinch:** a dodge cuts a swing short, during the wind-up too (`DodgeCancelsWindup`; the swing is
  lost, and attacking is locked for `CancelLockout` unless it was a charging heavy). What breaks a swing off is a per-move
  cancel table (`SwingCancels`, 2026-11-20, after God of War): `AttackDefinition › Cancels` or the settings' by kind
  (`SwingMotion.WindupCancels`/`RecoveryCancels`): a light gives way to a dodge or a guard pressed in its wind-up
  (`PlayerCombat.CanGuardFrom`, `GiveWayToGuard`; a guard held since before the attack doesn't), a heavy and the rest only to
  the dodge, each combo's finisher commits (dodge only), and every follow-through to either; how the player moves while swinging is
  `SwingMotion`'s (see "Combat rework" below); a hit that gets through while winding up loses the swing and staggers
  the player (`Flinched`), or floors them when it is worth `KnockdownShare` of their health.
- **Guard and parry** (`PlayerGuard`, an `IHitGuard` that `Damageable` asks before applying a hit; `GuardRules`):
  right mouse / left trigger. Frontal hits are blocked (part gets through, stamina pays); without stamina the guard
  breaks and the player reels; raised within the parry window before a hit it parries: no damage, the attacker
  answers by its Parry Response (`MonsterAI.Stagger` for an ordinary creature, see "Combat rework" below) and a counter is ready.
  Attack while guarding = the counter just after a parry, the guard counter just after a block, else a shield bash with a shield,
  else it drops the guard into an art. Events: `Damageable.Guarded` / `AnyGuarded`, `DamageResult.Guard`.
- **Poise** (`PoiseMeter` on every `MonsterAI`; `MonsterDefinition.Poise`, attacks' `Poise Damage`): at zero the monster
  enters `State.Staggered` (attack cancelled, extra damage taken, `MonsterAI.AnyStaggered`). `AttackTelegraph` turns
  the parry colour and glints for the last parry window of the wind-up.
- **Perfect dodge:** a hit evaded during the dodge's invulnerability readies a counter (`PlayerCombat.PerfectDodge`).
- **Bow** (`WeaponKind.Bow`, `WeaponStance.Bow`; design in [combat](../../../Docs/Combat.md) › The bow): `PlayerArchery`
  takes the attack button while the main hand holds a bow (`PlayerCombat` ignores it then): hold to draw, let go to
  loose the first `ItemDefinition.Arrow` stack in the bag, then reload. The bow's numbers are on `WeaponDefinition`
  (Bow header: draw/reload seconds, arrow speed, spread, minimum draw, draw move speed, `shotAttack`); the arrow's on
  `ArrowDefinition` (damage, speed multiplier, gravity scale, `ArrowProjectile` prefab, hit sound, impact noise).
  `ArcheryRules` (pure, tested) holds the draw curves, spread and the launch angle that lands on the aim point.
  `PlayerArchery.Target` is the hostile monster nearest the cursor/crosshair in line of sight; `ArcheryTargetOutline`
  outlines it red (`OutlineCopies`, shared with `PlayerInteractionOutline`; `TargetOutline.mat`). `EnemyVisibility`
  keeps every nearby hostile monster outlined through trees and walls: white, or red while `MonsterAI.IsHuntingPlayerSide`
  (it has aggro on the player or a companion); the bow's target shows its own outline instead. Which ones is Options ›
  Gameplay › Enemy Outlines (`GameOptions.EnemyOutlines`, PlayerPrefs, so each co-op player picks for their own screen; 2026-12-10,
  combat-3): All within `PerceptionSettings.OutlineRange` (35 m, the default), Near within `OutlineNearRange` (18 m) or Hunting
  only; `EnemyVisibility.IsOutlined` (pure, `EnemyOutlinesTests`) reads it for each creature every frame. The copies are made
  when a creature first comes within `OutlineRange` whatever the choice (`MakesCopies`), and `MakeCopies` leaves out arrows
  stuck in it (a pooled arrow would carry its copies into the next shot), as `DeathRagdoll` does. `ArrowProjectile`
  (pooled) flies a swept arc, damages through `DamageCalculator` + `Combatant.ReportDamageDealt`, sticks in scenery and
  emits `WorldNoise`. Presentation: `PlayerArcheryAnimation` (the animator's "Bow" layer, under "Upper Body"; it also
  turns the spine after animation so the draw line points at the aim, since the archer clips stand sideways) and
  `HeldBowView` (string between the bow rig's tips, pulled to the right hand, and the nocked arrow),
  `ArcheryCameraAim` (`PlayerCameraController.SetAiming`, `SetBowInHand`: a bow holds the framing still, and the right button turns the view out of a fight), `ArcheryTrajectoryView` (arc preview for long shots, stray included: it is rolled as the draw starts) and
  `QuiverHud` (made by `CombatFeedback`: arrows, draw bar, quick shot). Technique: perfect release
  (`ArcheryRules.IsPerfectRelease`, forced crit), guard button aims with a bow (`PlayerGuard` ignores it then),
  the counter a perfect dodge readies looses an instant shot (`PlayerCombat.SpendCounter`), Z cycles arrow kinds
  (`PlayerStateMachine.ArrowCycleRequested`). Fire arrows add `Burning` (Fire ticks marked `HitTechnique.OverTime`,
  which `CombatFeedback` keeps quiet); stuck arrows may be `Recoverable` (walk over them). Content:
  `AgentScripts/BuildArchery.cs`; the layer: `CombatAnimationSetup.BuildBowLayer` (part of Set Up Combat Animations).
  Tests: `ArcheryTests`.
- **Focus** (`PlayerFocus`): earned from `SwingLanded` (up to `FocusTargetsCounted` targets), parries, perfect dodges, blocks and
  blows taken (`ForHurt`: `FocusWhenHurt` per whole health bar, from `Damageable.Damaged`; not blocked, over-time or own), each gain
  times `CrowdScale` (creatures after the player within `FocusCrowdRadius`, `MonsterAI.CountAt`); refunds and gifts use `Gain`
  plainly, earning goes through `Earn` and raises `Earned` (2026-11-25, tested in `CombatTechniqueTests`). Kept in circles (the user, 2026-11-24:
  `CombatTechniqueSettings.FocusPerCircle` 100 × `FocusCircles` 3). A full circle never drains; only the one filling drains after a
  hold. Every ability, spell, weapon art and escape shot spends one (`TrySpendCircles`, `SkillDefinition.FocusCircles`, 0 on the art
  proxies; `SkillCastResult.NoFocus`); a cheaper option (`SkillOption.costScale`) gives its share of the circle back. The player is
  made anew per scene, so circles start empty entering or leaving a raid. Full circles: `FocusCirclesView` on the SkillHUD's Skill
  Bar; the one filling: the thin bar in `PlayerVitalsView` (`Filling`). Tested: `CombatTechniqueTests.Focus_IsKeptInCircles`,
  `EverySkill_TakesAFocusCircle`, `ParryEconomyTests`.
  UX (2026-11-24 pass): a slot greys while no circle is full and pulses gold through an art's free follow-up window (`SkillBarView`,
  `ItemSlotView.SetDimmed`); the tooltip names the circle (`SkillText.Costs`); an aimed area greys when release would be refused; the
  journal's Stamina and Focus / Abilities pages teach circles, follow-ups, readied marks and reactions; status icons over health bars
  shade round as they run out (`WorldHealthBar`); the loot window takes all on Interact; a practised ability says so once.
- **Dodge by gear weight:** `PlayerEquipment.EquipLoad` (armour, rings, weapon) picks a `DodgeStyle` from
  `PlayerMovementSettings` (Quickstep / Roll / Heavy Roll, each a `DodgeShape` of multipliers, move speed and animation);
  `PlayerDodge.DodgeStarted` plays it; the heavy roll ends in the `shoulderBarge` attack. While the dodge cools down the
  stamina bar glows red around its edge (`PlayerVitalsView`, from `PlayerDodge.CooldownFraction`); the glow going out
  means it is ready.
- **Committed eating** (`PlayerEating`, Survival): `ItemInventory.Use` sends food and drink there; 1.3 s, slowed, no
  attacking/guarding/skills, interrupted (food kept) by a hit or dodge; healing arrives over time.
- **Monster body language:** `AttackPose` (pure, tested) coils a monster's Model through the wind-up, lunges at the hit
  and sways it while staggered; `MonsterAI.LateUpdate` applies it with the hover.
- **Hits carry** `DamageInfo.Poise` and `Technique` (`HitTechnique`: Heavy, Finisher, Counter, Rhythm, ShieldBash);
  `AttackResolver.Execute` takes the swing's damage and poise multipliers.
- **Animation:** swings are played by crossfading into the attack's **Animation State** by name
  (`PlayerAnimationController.OnSwingStarted`, `ActionSpeed` parameter), so the animation starts with the gameplay swing.
  Swings and dodges play on the **Combat Full Body** layer (legs included) when they start standing. A swing whose wind-up lets
  the player walk (`SwingMotion.WindupMove`; it was 0 for everything from 2026-11-01 to 2026-11-15, as arms over running legs
  looked wrong) starts on **Attack Arms** over the walking legs when the player is moving, and `PlayerMovement.FacingLocked` holds
  the body on the blow except for the early turn toward the aim (`SwingMotion.CanTurn`). From `SwingMotion.MoveAt` after contact
  (`PlayerCombat.ReleaseFeet`) the player moves at `SwingMotion.AfterContactMove`; walking off hands the rest of the swing to
  Attack Arms from the same moment (`PlayerAnimationController.WalkOutOfSwing`, never while it steps in: that step is the legs').
  The swing's timer runs on, so walking off doesn't bring the next attack sooner; every way out goes through `EndSwing`,
  which frees the feet. The wind-up plays at Animation Speed and, from the hit, the strike at Follow Through Speed.
  The player's body is the N-hance modular human (`ModularCharacter` + `PlayerLook`, see "Characters"); the clips the
  states play are swapped for the pack's where it has them (`CharacterAnimatorBuilder`).
  Locomotion and Combat Locomotion pick a run set by `WeaponStance` (unarmed `Run_*`, `Run_1H_*`, `Run_2H_*`,
  `Run_2HL_*` + `Walk_2HL_*` for polearms, `Run_Bow_*`), so a held weapon is carried rather than pumped with the arms.
  Thresholds are the clips' measured ground speeds (walk 1.6, run 4.8, backward runs 2.1 m/s); `MotionSpeed` scales the
  clip to the actual speed (capped at Max Motion Speed) so the feet don't slide. Rebuild with **Safe Haven › Characters ›
  Build Player Locomotion**. Moving away from the facing direction (cursor-facing in combat, or a locked facing) costs
  speed: `PlayerMovementSettings` › Backpedal Speed (0.7 = 70% straight backwards).
  States and timings came from **Safe Haven › Setup › Characters › Set Up Combat Animations** (retired 2026-11-14; new swings go in
  with `CombatClipKit`, below) (`CombatAnimationSetup`: imports
  the Quaternius UAL1/UAL2 clips, adds the states to `PlayerAnimator` and a Stagger state to `MonsterHumanoid`, measures
  each clip's contact moment from the weapon hand's speed and writes Hit Delay / Recovery, builds the weapons' chains).
- **Feedback** (`CombatFeedback`): pooled spark effects for hits, critical hits, blocks, parries, staggers and perfect
  dodges, a `SlashEffect` arc along each swing ("Safe Haven/Slash"), short hitches on parries and perfect dodges, the
  `CombatScreenEffects` vignette (hurt flash, low-health pulse), an optional `ComboHud`, and sounds from Audio Settings
  (attack, then weapon, then game-wide). Effects are built by **Safe Haven › Setup › Combat › Build Combat Effects**
  (`CombatEffectsBuilder`, Prefabs/Effects/Combat, "Safe Haven/Effect Particle"). Text callouts are empty by default.

### Combat rework (2026-11-15)

Everything in [the combat research](../../../Docs/CombatResearch.md) was built, at the user's request (commits 7a3bd7ab, 107d9078,
0df62c9d, decc03dc). The design is in [combat](../../../Docs/Combat.md); the research's Status section maps each recommendation to its commit.

- **The invariant: cadence and damage per second hold.** Nothing moves the chain point: the next swing still waits for the attack's
  Recovery Time (`RecoverAt`). A family's pace is Σ weapon ratio over Σ recovery across its chain (CombatResearch §1.3); every new swing
  copies the numbers of the attack it replaces, and `WeaponIdentityTests` fails when a family's pace moves more than 6%, when two
  families swing the same chain, or when a shield has no guard counter. Raid tiers and gear score were tuned to those paces.
- **`SwingMotion`** (plain static functions, `SwingMotionTests`) says how a swing lets the player move: `WindupMove` and
  `AfterContactMove` (shares of walking speed), `TurnRate` and `CanTurn` (the early turn toward the aim, never once it steps in),
  `MoveAt` (when the feet are free after contact, never after recovery), `LungeLead` (the step in over a share of the wind-up; a rush
  steps all through, a heavy only after its charge) and the **bounded buffer** (`Buffers`, `BuffersWithin`: a press is kept only in
  `BufferWindow` before the chain point or before a dodge, flinch or broken guard ends). Each reads `AttackDefinition` › Movement
  (player) first; a value below 0 falls back to `CombatTechniqueSettings`, which plants heavies, rushes and arts.
- **`PlayerCombat`'s parts.** `PlayerCombat.cs` holds the state, `SwingKind` (now with `GuardCounter`) and `SwingInfo`.
  `.Input` turns presses into swings: the bounded buffer (`BufferOpen`), a held early press re-made as the window opens
  (`UpdateEarlyPress`: hold to keep chaining), the lockout after a dodge cut a wind-up short (`CancelLockout`, not out of a charging
  heavy), and attacking out of the guard in this order: the counter just after a parry, the guard counter within `GuardCounterSeconds`
  of a block (`PlayerGuard.JustBlocked`; refused, it doesn't spend the block), a shield bash, else an art (the attuned rune's, else the
  weapon's). `.Swings` picks the attack as a swing starts (heavy follow-up, guard counter, backstep by `BackstepAngle`, the charged
  attack at `ChargeFull`), winds it up, turns it, steps it in and lands it; the signatures that act on a landed blow live here (Crush,
  Anti Charge, Guard Breaker, Momentum's stacks, Flurry's poise, `AlwaysCritical`). `.Arts` moves the player for an art (Blink Behind,
  Dash Through, Leap To, Throw) and fires a cast; it raises `SignatureUsed` and `ArtMoved`, and holds the signatures' constants.
  `.Reactions` is the dodge cut, the flinch, the knockdown and the perfect dodge; `.Finishers` the finishing blow, whose invulnerability
  has its own key (`FinishKey`) so ending a swing can't strip a knockdown's.
- **`GuardRules`** (plain, tested in `ParryEconomyTests`): `ParryResponseOf` (Auto becomes Stagger, or Poise Damage for a heavyweight),
  `BreaksThrough` (a heavy, counter, guard counter, finisher or art, or poise damage of at least `BreakThroughPoiseShare` of the
  monster's poise; never a heavyweight) and `RelockAfter` (`WhiffRelock` for a tap under `WhiffTapSeconds` that caught nothing).
- **Monsters.** `MonsterDefinition` › Parry Response (`ParryResponse`: Auto, Stagger, Poise Damage, Recoil); `MonsterAI.IsHeavyweight`
  is a definition not Open While Striking, an elite, or one in a boss fight. `MonsterAI.Reactions` applies the parry
  (`ParryPoiseShare`, `ParryRecoilSeconds`) and asks `MonsterAttacks.TryInterrupt(healthLost, BreaksThrough(...))`, which also breaks
  off a strike ticked Interruptible (13 light strikes); an interrupted monster waits `InterruptDelay` and raises the static
  `MonsterAI.AnyInterrupted` (the spark, the tally). `MonsterAnimationDriver` plays Hit Heavy and Knockdown by the blow's poise, and
  `MonsterAI.Reactions` scales `MonsterPose.Hit` by it (0.45-1.2) for bodies without an animator.
- **`WeaponDefinition`**: context-attack slots (`BackstepAttack`, `GuardCounterAttack` falling back to the counter then the heavy, with
  `OwnGuardCounter` for a shield's own; `HeavyFollowUp`, `ChargedAttack`), a shield's `BlockPoise`, and **Signature** (`WeaponSignature`:
  CounterChain, Assassin, GuardBreaker, Momentum, HyperArmour, Crush, AntiCharge, Flurry, Channel) with its `SignaturePower`. The
  signature is also the "kind" a rune fits. `HitTechnique` gained `GuardCounter` and `Charged`.
- **`AttackDefinition`** gained three headers: **Movement (player)** (read by `SwingMotion`), **How a weapon art moves** (`ArtMotion`:
  None, DashThrough, BlinkBehind, LeapTo, Throw; `MotionDistance`; `AlwaysCritical`) and **Cast (player)** (`CastProjectile`, a
  `MonsterProjectile` prefab fired with the player as owner as the blow would land, with count, spread, speed, radius, range and a
  `GroundHazard` left where it comes down). A cast or a throw lands later, so it isn't tallied as a whiff.
- **`ThrownWeapon`**: a copy of the held model flies out, strikes each hostile once along the way (`HitDetector.FindAlong`, up to Max
  Targets), glances off scenery and comes back, striking on the return; plain flight, no physics, so it can't be lost.
  `HeldItemView.Thrown` hides the hand's model meanwhile.
- **`BodyPassThrough`**: collisions between the player and bodies, ignored and restored counted per pair, so the dodge
  (`PlayerDodge`), the dash art and the finishing blow can overlap without one making a body solid under another.
- **`HitShake`**: added to a struck body by `CombatFeedback`. It shakes the hips bone after the animator (visual only, nothing builds
  up, the collider never moves; Combat Feel › Victim Shake). Hosting co-op (`GamePause.TimeIsShared`), where `Time.timeScale` can't
  dip, it holds the victim's animator and slows the attacker's instead, and puts back only the speed it set.
- **Reactions and stamina.** The player flinches by stance and is floored by a blow worth `KnockdownShare` of max health for
  `KnockdownSeconds`, untouchable. `PlayerStamina.TrySpendOnAttack` pauses regeneration for `PlayerStaminaSettings.AttackRegenDelay`;
  a shorter pause never shortens a longer one.
- **`PlayerRegain`** (on the player prefab): `Damageable.Damaged` fills a pool of `RegainShare` of each blow that got through, and
  `Combatant.DamageDealt` (melee) heals `RegainPerDamage` a point from it until `RegainSeconds` drain it. The arithmetic is
  `RegainRules` (`RegainTests`); `PlayerVitalsView` draws it as an amber stretch.
- **`ArtRunes`** (static): an `ItemDefinition` with Art rune (Rune Art, Rune Focus, Rune For) is usable; `ItemInventory.Use` calls
  `ArtRunes.Attune`, which records it in `CharacterProgress` (`AttuneRune`, `RuneIdFor`, keyed by the signature's name) and stays in
  the bag. Saved as `ProgressSaveData.attunedRunes` ("Kind=itemId"). `PlayerCombat.Input` strikes the rune's art when attacking
  out of the guard without a shield. `ArtRuneTests`.
- **Teaching and feel.** `JournalPage.unlockedByTechnique` (guard, parry, dodge, stagger, stamina, hurt; `JournalNotices.TriedTechnique`)
  opens each combat page on its own trigger. `HeldItemView` lights the art-ready ember while `PlayerFocus` has a full circle.
  `SkillDefinition` › Animation State plays a skill's own clip. `CombatFeedback` sparks and clangs on `AnyInterrupted` and flashes on
  `SignatureUsed`.
- **Telemetry**: `CombatTally` listens only to the player's own events, so no fighting code knows of it; `PlaytestLogger` writes one
  `PlaytestLog.Combat` row per technique each played minute (subject the technique, amount the count, detail the weapon held).
- **Clips: `CombatClipKit`** (Editor/Characters) replaces the retired Set Up Combat Animations for one swing at a time, driven
  from a CLI eval: `PlayerSwingState` adds a state on Upper Body, Attack Arms and Combat Full Body, `MonsterState` one on
  `MonsterHumanoid`, `Attack` copies a template attack, and `FitAttack` fits it to its clip so the blow lands at Hit Delay and the clip
  plays out by Recovery Time (the retired builder's fitting, kept here). `Set` writes serialized fields by name.

## Haven milestones (2026-12-08, Docs/BaseProgressionReview_2026-12-08.md)

Every milestone of the Haven goes through `HavenMilestones.Mark(size, kicker, title, line, said, picture, extra, key)`: the portal woken
(`RaidPortal`) or raised (`HomePortalMenu.RaiseWard`) is `Great`, a rank (`HavenProgress`) and the first breach won (`WardBreachDirector`)
`Major`, a building kind's first raising or first reach of a tier (`Construction.MarkMilestone`) `Minor`. A `key` already in the chronicle
(`SettlementState.HasMoment`) marks nothing: firsts only. The sound, flare and gathering play when the banner shows (`HavenHud`'s queue;
Great and Major go ahead of small cards). It records a `HavenMoment` in
`SettlementState.Chronicle` (saved; the Haven window's Chronicle tab, `HavenChronicle`), notes what people say of it
(`RemarkFor`, read by `ResidentAsides` outside the homecoming's news gate), and celebrates by size: `PortalTierLook.Flare` and the
portal's sound for Great, the banner and `HavenCelebration` (residents awake, outdoors and within 60 m gather at the portal like a
festival: `HavenCelebration.Joins`, `ResidentLife.Gathered`; it ends if anything hunts at home) for Great and Major, and
`HavenHud.ShowMilestone`'s card of what opened for all (Minor only when something opened). What opened is
`HavenUnlocks.Take(player).NewSince(known)`, `known` a running union of everything ever open: buildings that can be raised, next tiers that can be ordered, recipes at the stations' tiers,
raid tiers the ward holds open. `HavenProgress` calls `Settle` once the player is home and `Forget` on load, so what opened away isn't
claimed by the next milestone. Only in one's own Haven, in Play. `PortalTierLook` (added by `HomePortal`) scales the portal's lights and
motes by `SettlementSettings` › Portal Looks. Numbers and lines: `HavenSettings` › Milestones.

One ceremony for a rank and a portal tier in the same homecoming (the user's answer 6, 2026-12-10; whole-8: Hamlet and tier II came 90 s
apart). Ranks go through `HavenMilestones.MarkRank`, the portal's wake and raises through `MarkTier`. A rank reached while the portal's
next tier is within reach (`PortalTiers.WithinReach`: nothing missing, the materials at hand) waits (`HavenMilestones.RankHold`, plain,
tested) for the raise, whose Great banner then says both (`HavenSettings` › Rank With Tier Line) over one card and one gathering; it has
its own ceremony once Rank Waits For Tier Seconds (150) pass, the tier slips out of reach, another Major/Great milestone comes first
(`Tick`, `Mark`) or the player picks Plan a raid instead of raising (`EndWait` from `RaidPortal.OpenPlanner`: the ceremony and the oath
card come then, at home, and the planner is opened again after them, so neither comes a raid late). A rank still waiting at a new
homecoming (`Homecoming.Homecomings`; the player left another way) is stale (`RankHold.Stale`): only its card shows, quietly, no banner.
A rank reached while a tier's banner is up or waiting joins it (`HavenHud.JoinTier`). What a rank opened is counted when it is reached
(`RankHold.Entry.Things`), so a milestone marked while it waits, or a load, can't take it; a shared card puts the rank's pictures first
with one ward reach, the newest (`HavenMilestones.SharedCard`, tested). Its chronicle entry, feed line and insight come at once; its oath
waits for it: the card doesn't open by itself (`HavenProgress.FreeForOath` reads `RankWaiting`; `Tick` says when a wait has ended), and
the portal's row and What next's step are greyed "after the portal's raise" and listed under the raise (`HomePortalMenu.OathRow`,
`HavenOverview.OathStep`, tested), so a rank, its oath and the raise are never three ceremonies. One Ceremony For Rank And Tier off: each
its own, as before. Dropped on another game (`ForgetGame`).

## Haven oaths (2026-12-08, Docs/HavenOaths_2026-12-08.md)

Each Haven rank from Homestead offers two oaths (`HavenSettings` › Ranks › Oaths, `HavenOathDefinition` in Data/Settlement/Oaths); one is
sworn for good through the `haven.oath` decision (`HavenOaths.Swear`) and saved (`SettlementState.Oaths`, `SettlementSaveData.oaths`). The
oath waiting is the lowest reached rank with neither sworn (`HavenOaths.Waiting`), so ranks are answered in order and nothing forces a
choice. `HavenOathWindow` shows it: the rank's question, the leader's word (`HavenAppraisal`: Rest, Defence, Craft, People, Portal weighed
against the rank, the best and worst said from `HavenSettings` › Appraisal, by the Appraiser once home or else the portal) and the two
oaths with their paintings (`Art/UI/Oaths`, `Tools/LocalSpawn/oath_art.json`). It opens once by itself after a rank's banner
(`HavenProgress`, when the screen is free), from the portal (`HomePortalMenu`), and What next names it (`HavenOverview`). Swearing marks a
Major milestone (key `oath:<id>`). Each oath opens its building (`BuildingDefinition` › Required Oath; `BuildingUnlocks.OathSworn`; an
unsworn one is never known, `PlayerCrafting.IsKnown`), and what it does scales with that building's tier as the Haven last noted it
(`HavenOaths.TierIn`/`OwnTier`, from `SettlementState.BuiltTier`), so raids can read it. Each building's prefab has an `OathBuilding`
(its page when used: what it does and how it stands now). Numbers and things: `OathSettings` (Resources).

| Rank | Oath | Where it works |
|---|---|---|
| Homestead | Dovecote | `RaidOathPowers.Send` from the bag's right-click (`ItemInventoryWindow.OfferBreakDown`); `Settle` puts the bundles in the stash at `RaidDirector.Finish` |
| Homestead | Seekers' Lodge | `SeekersLodge.AfterFall` after `LostOnes.Settle` in `RaidDirector.Finish`: a share of each lost stack, none a walking Lost One carries |
| Hamlet | Sparring Ring | `SparringRing.Drill` at `PeopleDay.Morning`; the straw warrior `SparringDummy` (never falls, a damage-a-second tally) |
| Hamlet | Briar Ward | `BriarWard.Watch` in `WardBreachDirector.Update` (each attacker inside the ward caught once, Briar Snare); seeds at `Homecoming.Tell`; `BriarWard.Burst` from the Briar Seed |
| Village | Norns' Well | `NornsWell.Offered`: three fates drawn per homecoming, shown with the Omens on the raid's preparation; one at most (`RaidPlan.ToggleOmen`), sent as an Omen (`RaidLauncher`, `RaidInvite`) |
| Village | Mead Hall | `MeadHallSagas`: `SagaDefinition` deeds counted from kills, bosses, breaches, the journal's raids (`RaidRecord.Extracted`) and the people; sung once at home (`SingNew`, milestone `saga:<id>`); on a raid one boon and `SagaBane` (an `IBlowShaper` put on creatures in `MonsterAI.Start`) |
| Haven | Hearth-Tree | `RaidOathPowers`: holds health at 1, and the blow that reaches it makes the player untouchable and extracts them after Hearth Pull Seconds |
| Haven | Barrow | the Barrow Horn put in the bag as a raid begins; `RaidOathPowers.UseItem` → `CallAncestor` (a `Companion` with `AncestorShade`: a shade for Ancestor Seconds, untouchable) |

`RaidOathPowers` is added to the `RaidDirector` in `BeginRaid`. Content and stand-in models: `AgentScripts/BuildHavenOaths.cs`. Tests:
`HavenOathsTests`.

## Running (2026-12-08, Docs/SystemsFunReview_2026-12-08.md)

`PlayerRunning` (on the PlayerArmature) runs the player while the run key is held (`GameInput.Run`, the same action as
`HorseGallop`: Shift, held or pressed on and off with `GameOptions.ToggleRun`; only a keyboard's counts on foot, since a pad's is the stick click
that sneaks) or Dodge is held past
`PlayerMovementSettings` › Dodge Held To Run (the dodge itself goes on the press). The rules are `RunningGait` (plain C#, tested in
`RunningTests`): a run needs the key, a free body (`FreeToRun`: no swing, guard, aim, channel, swim, seat, dash or locked facing, and the
move pushed past Run From Push) and stamina; running dry leaves the player winded until the bar is back to Run Again From.
It drives `PlayerMovement` through a speed scale (Run Speed) and `PlayerMovement.IsRunning` (face the way it runs, turn at Run Turn
Speed, no backpedal), drains `PlayerStaminaSettings` › Run Cost Per Second (times the burden's `CostScale`), makes `PlayerNoise`'s
footsteps Run Noise times louder, leads the view by `PlayerCameraSettings` › Run Lead, and is shown winded by `PlayerVitalsView` (the
stamina fill pulses the exhausted colour). `Asked` runs it from code (probes, scenes). The locomotion trees reach the Stylized pack's
`Sprint_Forward` at the run's speed (`AgentScripts/BuildRunning.cs`: rerun after changing Move Speed or Run Speed;
`PlayerAnimationController` › Sprint Clip Speed / Sprint Blend Speed keep the playback matched). An attack out of a run is a rush
(`CombatTechniqueSettings` › Rush on the run).

## Senses and stealth: monsters notice, the player hides

Monsters no longer know about anything inside a radius; they see, hear and lose track (GDD §10.8). Rules are in
`Resources/PerceptionSettings` (Systems Editor › World › Senses & Stealth); each monster's eyes and ears are on its
`MonsterDefinition` (Detection Range = sight range, plus Senses: Sight Angle, Close Sense Range, Hearing, Alertness).

- **Awareness** (`Awareness`, plain C#, tested): a level 0–1 and the place of the last thing noticed. Suspicious from
  `SuspiciousAt`, Alerted (spotted) at 1, sticky until the monster loses track or calms down. `MonsterSenses` (owned by
  `MonsterAI`) fills it: an `OverlapSphere`, then per candidate `PerceptionRules.NoticeRate` (close range from any
  direction; otherwise only inside the cone, slower with distance; scaled by visibility × alertness) and a line of
  sight raycast to the chest or the head (`HeadAboveTarget`, so a bump in the ground hides nobody) against `SightBlockers` (terrain, terrain trees, the baked "Tree Trunks", rocks, buildings; characters
  with a NavMeshAgent or CharacterController never block). Seeing nothing drains it.
- **Hearing:** `WorldNoise.Emit(position, radius)` first raises `WorldNoise.Emitted` (`CreatureSleep` wakes sleepers
  inside it), then calls `MonsterAI.Hear` on every awake monster: `PerceptionRules.HeardLevel` lifts awareness to at
  least suspicious but never to spotted, so a sound only brings them to look. Cover between the sound and the monster
  (`MonsterSenses.HasClearPathTo`, the same `SightBlockers`) cuts its reach to `HeardThroughCover`, and the monster places
  it up to `HeardSpreadAtEdge` metres off, less the nearer it is (`HeardError`), so a far sound brings it to the area
  and a near one to you. Sources: `PlayerNoise` (see below), a monster that spots its target (a call), an arrow
  striking (a distraction: it stays off the player's meter), and `GatheringNoise.Investigate` (Forest Annoyance "Angry").
- **The player's noise** (`PlayerNoise` on PlayerArmature, `Player.Noise`): every sound the player makes goes through
  `Make(position, radius)`: its own footsteps (`SneakingFootstepNoise` while sneaking), swimming strokes, hard landings,
  dodges and hits landed or taken, plus those handed to it by `GatheringNoise`, `PlayerArchery` and `PlayerLockpicking`.
  Footsteps, strokes and landings are louder in heavy gear (`GearNoiseScale`, up to `HeavyGearNoise` at the Heavy Load),
  and rain hides the player's noise (`AtmosphereConditions.WeatherRain`, `NoiseInRain`). `NoiseMeter` (plain C#, tested)
  adds a share of each sound to a build-up the next ones carry, so a long fight or a string of slips reaches further and
  further (`NoiseBuild*`); walking stays below its decay and doesn't add up. `Level` holds the last sound for
  `NoiseHoldSeconds` and then falls; `NoiseMeterView` shows it (made by `PlayerNoise`, shown in raids and near monsters),
  with the band's word (`NoiseBands`) so it doesn't rest on color alone.
- **`MonsterAI.State.Investigating`** (added at the end of the enum): idle, roaming or searching monsters that are
  suspicious walk (at `InvestigateSpeedScale`) to the stimulus, clamped inside their leash and defensive radius, then
  look around for `SearchSeconds` and walk home (roamers resume their roam). A new glimpse sends them there instead.
  Spotting, a hit or a pack alert turns it into a hunt where it stands.
- **Hunting and losing track:** `SetTarget` alerts awareness and, when it was not already alerted, shows the "!", plays
  `SpottedSound` for the player (once per pack) and emits the call. While hunting, `TrackTarget` checks `CanSee`
  (chase range, no cone, line of sight, or close range); out of sight for `LoseTrackSeconds` or beyond chase range, the
  monster `LoseTrack`s: it investigates the last known position at `LostTrackAwareness` (a pale "?"). `Relentless`
  monsters (ward-breach attackers, hunt waves, alarms) never lose track; `Engage` still targets at once.
- **Idle gaze:** idle monsters glance up to `IdleGlanceAngle` either side of the way they first faced, every
  `IdleGlanceSeconds`, so a sneaking player has to time their approach.
- **Ambush:** an unaware monster has `Damageable.DamageTakenMultiplier = AmbushDamageTaken` (`MonsterAI.RefreshAmbush`;
  a stagger still sets its own multiplier).
- **The player** (`PlayerStealth` on PlayerArmature, `Player.Stealth`): hold Left Ctrl / left bumper to sneak
  (`SneakSpeedScale` through `PlayerMovement.SetSpeedScale`). `Visibility`: fighting (for `FightingSeconds` after a hit
  landed or taken) > moving > still > sneaking; sight range scales with √visibility between `Min/MaxRangeScale`.
  Other targets (the traveller, residents) are always fully visible. Sneaking crouches the body: the animator's "Sneak"
  layer sits right above Base, so Base keeps running under it and every action layer plays over it; the `Sneaking`
  parameter (off in the air, in water and in death) fades it in and out over a blend of the UAL1 crouch clips on Speed.
  Safe Haven › Setup › Characters › Set Up Sneak Animation rebuilds it.
- **Presentation:** `AwarenessIndicator` (created on a monster the first time it notices anything) floats a "?" that
  brightens with awareness (amber; pale while searching for a lost target) and a red "!" for `SpottedShowSeconds`, in
  the quest markers' font. `SpottedSound` is `Audio/Sounds/Library/Spotted` (a low iron stroke over a drum);
  `SuspiciousSound` is `Audio/Sounds/Library/Suspicious` (a creature's sniff and low grunt), both made by `Tools/Audio/world.py`.
- **Gizmos:** a selected monster draws its sight cone (yellow), close sense (orange), chase range and leash.
- Night, fog and light will plug in through visibility and sight range, the only inputs `PerceptionRules` needs.
- Tests: `Editor/Tests/PerceptionTests.cs` (rates, cone, sneaking range, hearing, noise build-up, stages, line of sight).

### Lockpicking: chests are heard

A `LootCache` with `lockPins` (3 by default; 0 is a pack with no lock) must be picked before it can be searched. Its
Interactable has to be Work, not Use. `PlayerLockpicking` on PlayerArmature holds the interaction open (like
`PlayerGathering`) and runs a `LockSession` (plain C#, tested): green sets a pin silently, yellow with a click, anywhere
else slips and drops a pin; each pin set narrows the zones; `SlipsAllowed` slips force the lock, so a chest always opens,
just loudly. The marker never times out, since the raid's clock is the pressure. Every press goes through `PlayerNoise`,
and on a picked lock the lid is heard as well (`LootCache.LiftLid`). Auto-gather (Options) picks by itself, never in the
green. Rules, noise and sounds: `Resources/LockpickingSettings` (Systems Editor › World › Lockpicking). The bar is
`TimingBarView`, shared with gathering through `ITimingBar`.

### Creating enemies with multiple attacks

In **Safe Haven > Content Editor > Monsters**, use the **Composable combat** fields:

- **Movement Tactic** is Chase or Keep Distance. Preferred Distance and Distance Tolerance control ranged spacing.
- **Temperament** is a multi-select: Aggressive initiates combat, Cowardly retreats below Flee Health Fraction until
  it gains Flee Distance, and Defensive confines engagement to Defensive Radius around home. Defensive bounds take
  priority over pursuit; cowardly retreat takes priority over attack selection. No flags means retaliation only.
- **Attacks** replaces the legacy single attack only when nonempty. Each `MonsterAttack` has its own definition,
  damage, minimum/maximum range, priority and cooldown. Highest eligible priority wins; list order breaks ties.
  Melee, Projectile, Charge, Howl and Summon are supported. Cooldowns start after recovery, including interrupted wind-ups.
  Summon calls up Summon Count of a prefab around the monster, up to Summon Limit alive at once, hunting the player.
  An attack's **Applies Status** leaves a status effect behind on a hit that gets through.
- Projectile actions require a prefab with `MonsterProjectile`; they re-aim for each shot in a burst, never home,
  and stop at solid scenery/allies. They use the existing damage calculation and damage-dealt events.
- **Pooling:** `PrefabPool` (Core, one per scene, built on `UnityEngine.Pool.ObjectPool`, ≤ 64 idle per prefab) reuses
  monster projectiles and damage numbers. `PrefabPool.Spawn` instead of `Instantiate`, `PrefabPool.Release` instead of
  `Destroy`; pooled objects must reset themselves in `OnEnable`/their initialize call. Releasing twice is harmless.
- Charges lock direction at wind-up, remain on the NavMesh, stop at an edge or first hit and expose the creature
  for Exposed Seconds after either a hit or miss. Hover Height moves only the Model, not navigation or hit detection.
- Howl applies a timed `DamageBonus` modifier through `MonsterHowlBuff` to living allied monsters in its radius,
  including the caster. Repeated howls replace/refresh the one modifier rather than stack. The buff expires or clears
  on disable. Pack Leader Only limits the wolf howl to the authored leader.
- `MonsterPack` alerts its 2-3 wolves together, reserves staggered attack starts and designates one howler.
  Misty Woods uses a separate `MistyWoods_WolfPacks` table at raid start, preserving single wolves in alarm/stage waves.
  `SpawnGroup.minimumSpawnSeparation` prevents separate packs filling adjacent points of the same camp.

Small Moss Troll has a three-stone burst and weak close-range shove. Mistwing follows at a distance, charges and
lands for two seconds before retreating. Their new spawn groups are under RaidMap Content so rotations include them;
their hand-placed points remain unchanged by map baking (`Site=None`). Visuals are distinct primitive placeholders.
Edit Mode regression tests: `Editor/Tests/MonsterBehaviorTests.cs`. `AgentScripts/VerifyEnemyEncounters.cs` additionally
checks saved assets and runs isolated live combat probes without loading a player save.

## The tusse: a thief (2026-11-13)

`MonsterDefinition` › Game › **Thief** (`MonsterAI.Thief`, beside Timid): on noticing the player it runs in, to them or to a
cart near them with cargo (`Transport.Cargo`), takes one stack at random (Steal Reach) and runs, as game bolts. It runs when
struck too. It fights only when cornered (the player within 2.6 m and it getting nowhere for a second), for Cornered Seconds,
through the ordinary fighting (`Engage`); otherwise any target it takes on is let go. Killed, it drops what it took
(`DroppedItem.Drop`); at Escape Distance with it, it is gone with the stack. Its faction must be one that would fight the player.
The **Tusse** (`Data/Monsters/Tusse`, `Prefabs/Enemies/Tusse`, `AgentScripts/BuildTusse.cs`) roams the Misty Woods alone; its body
is the user's forest troll, smaller and paler (`BuildCreatureModels.ForestTrolls`, which also gives the small moss trolls that
model: a Mixamo-rigged Humanoid on MonsterHumanoid's clips, with Unity's Mesh LODs to level 4).

**One thief, one thrower (answer 20, 2026-12-10; GameplaySystemsAnalysis enemies-8).** The Troll Runt stole the same way, so in
Troll Valley about one roamer in four was a thief. Theft is now the Tusse's alone (`MonsterRoleTests.OnlyTheTusse_Steals`); the Runt
has Thief off and is the Valley's pelter: it keeps its distance (Keep Distance), flings Dirt (a shot that leaves Grit) and lobs a
Clod at where its foe stands (Monster Attack Kind › Lob, `Data/Combat/Attacks/ClodLob`, the TrollStone seen in flight), with its
scratch and break-away up close. Its Steal Reach, Escape Distance and Cornered Seconds are kept, unread: ticking Thief brings the
old runt back. A lob leaves its thrower's raised hand (`MonsterAttacks.LobHand`: a small body's own height plus 0.3 m, never above
the 2.2 m every troll threw from). Each theft is a playtest row: EnemyAI Stolen, GotAway and Recovered (amount the stack's size).
The Runt also roams the Misty Woods (`MistyWoods_Roamers`, which Guardians Hollow shares), the first raid, so the clod is From
Tier 2: Troll Valley starts at tier II and every runt there lobs, while a tier I runt only throws Dirt, one to a group (the user's
"fewer ranged at tier I", enemies-6; `MonsterRoleTests.TheRunts_Clod_SparesTheFirstRaid`). A group of runts can't keep a player
slowed: Grit doesn't refresh and rests 3.5 s after it ends (under Dirt's 7 s cooldown less Grit's 3 s, so a lone runt's every hit
still takes hold, with half a second to spare for a throw that lands early), which holds any number of runts to Grit at most three
seconds in six and a half (`MonsterRoleTests.AGroupOfRunts_CantKeepYouGritted`).

## Folk-tale creatures and world props from LocalSpawn (2026-11-13)

**Creatures** (`Tools/LocalSpawn/creatures_manifest.json`): a concept image and a Hunyuan3D + UltraTex model
(`generate_gathering.py --group creatures images|3d`), rigged by Make-It-Animatable (`D:/ComfyUI/rigging/rig_mia.py`, 52
Mixamo bones, T-pose rest), cleaned in Blender (`Tools/Blender/folk_creatures.py`: seams welded, every vertex weighted, 4
weights, height and ground pivot; keep leaf bones, the head and toes are leaves), then Humanoid bodies on MonsterHumanoid's
clips (`BuildCreatureModels.FolkBodies`, Mesh LODs to level 3) and their definitions, stats, traits and spawning
(`AgentScripts/BuildFolkCreatures.cs`): the **Fossegrim** (waterfall fiddler, from the Moss Shaman's kit without the summon:
keeps away, cold spray, a rallying tune; frail), the **Trollkjerring** (troll hag: stones, rally, rootlings; tougher) and the
**Berg-jutul** (stone giant, from the Old Troll: slow, armour 70). They roam the Misty Woods (tables Roamers and Trolls).
Journal portraits: `creature_portraits.json` (`generate_ui_art.py creatures`), then `BuildJournal.PaintedPortraits`.
`BuildJournal.Apply` rebuilds the journal's creature list from its own table and writes its notes over quests: run only
`PaintedPortraits`, or add every creature to its table first (the undead knights aren't in it).

**Bodies that can't be put in a T-pose** (2026-12-12: the Old Moss Troll and the Trollkjerring's new body, `Art/Enemies/Downloaded/OldMossTroll`
and `TrollkjerringV2`, concepts in `Tools/LocalSpawn/Creatures`): Make-It-Animatable broke a deep stoop and a cape, so
`Tools/Blender/rig_own_pose.py` keeps the mesh in its own pose with joints placed by hand, and `AgentScripts/SetCreatureBody.cs` tells the
Avatar the T-pose (`HumanDescription.skeleton`) and swaps the prefab's Model, its controller, colliders and height kept.

**World props** (`Tools/LocalSpawn/props_manifest.json`, `generate_gathering.py --group props all`, baked to `Art/World/Props`):
Rune Stone and Rune Cairn (blue runes glowing from the baked emission), Offering Stone, God Post, Sleeping Troll Rock.
`AgentScripts/BuildWorldProps.cs` makes `Prefabs/World/Props/<Name>`: Layered Lit with every map, moss, snow and rain, a LODGroup
and a convex hull. Five stand along the prologue's walk (`BuildPrologueMeadow.PlaceProps`; Moments places the same).

## People: talents, traits, spirits, friends and rivals, marks, kit (2026-11-23)

Built from Docs/PeopleResearch_2026-11-23.md on the user's "implement as recommended" (RimWorld first, Darkest Dungeon, XCOM, Mount &
Blade, Wildermyth). Numbers in `Resources/PeopleSettings`; who has what in each `ResidentDefinition` › Who they are. Unplayed by hand.
Tests: `PeopleTests`.

- **Talents** (`TalentSheet` on `ResidentRecord.Talents`, and on `FallenRecord` while the forest has them; rules in `ResidentTalents`):
  experience by skill id on the player's own curve (`LevelingSettings`), every skill, seeded from `ResidentDefinition` › Talents (others
  at Unlisted Level). Practice (`ResidentTalents.Practise`) = the player's formula for the same work (`LevelingSettings.Multiplier`)
  times Work Share, passion learning (None 0.5, Keen 1, Burning 1.5), traits' Learning, over Practice Time Scale; past Daily Practice
  in one skill in a Haven day, only Beyond The Day's share. Sources: a worker's craft (`SettlementSystem.WorkerLearned` →
  `PractiseCraft`: always their job's skill, as the old ranks rose with the station's own work), carving and inscriptions and quest work (`PractiseWork`), raids along (`PractiseRaid`, Melee or Archery by
  `FightSkill`), forays (the land's `ForaySettings.Destination.skill`), land parties (the leader's job skill), felling/quarry rings
  at home and away (`RingWork`, `ResidentLife`), building at scaffolds (`ResidentLife`, `ResidentBuilders.WorkAway`).
- **The job's skill** (`JobDefinition.Skill`: Skill, else Teaches; none: their best) replaces the old crafts ladder:
  `SettlementState.WorkerSpeed` = `ResidentTalents.StationSpeed` (1 + Speed Per Level × (level − 10), never below Least Speed 1: talents
  only ever help, so helpers and ring workers at an unlisted 5 work as before), the extra-piece chance, the rank
  name (`SettlementSettings.WorkerRank.level`; `RankName`, `RankIndex`) read by lessons (`ExperienceTracker.LessonTier` = the level's
  tier band), Liv's carving reach, land parties and the Keeper's tags. `WorkDone` still counts crafts (shown, and an old save's rank
  becomes its level once: `ResidentTalents.FromOldRank`, at least the level that gives the old rank's speed, so nobody converts slower).
  The old ranks' speed is read only by that conversion.
- **Worker gear quality**: a worker's finished gear rolls their own quality (`ResidentTalents.QualityChance`: the skill's Quality bonus
  at their level + traits) and an inspired morning lifts it a step (`WorkerPiece`); a finer one waits in `StationQueue.Lifts`
  ("quality|maker|item id", saved, at most 8) and lifts and signs the next piece of that same item collected there (`StationCrafting` →
  `ResidentTalents.Lift`). No job's work orders make gear yet, so this waits for gear orders; an inspired Craft at a bench of other
  goods gives Inspired Extra more of the next craft instead (`SettlementSystem.WorkerLearned`). Craft is only chosen for someone whose
  job has work orders.
- **Passions**: Keen/Burning per skill; a share quicker at the work (`Joy`); a pick owed at each bond rank (`RaidCompanions.SettlePerson`
  → `OwePick`, once a rank: deed "pick:<rank>", so being found again pays nothing more), chosen in talk from two offers
  (`ResidentNpc.AddPeopleTopics`) or on the window's Talents tab.
- **Traits and marks** are data: `ResidentTraitDefinition` (Data/People/Traits) and `MarkDefinition` (Data/People/Marks) hold
  `TraitEffect`s; each system asks `ResidentTraits.Sum(record, kind, skill)` for the kinds it concerns (no garbage: indexed loops).
  Readers: WorkSpeed `PeopleWork`; Learning `Practise`; QualityChance `QualityChance`; WorkLater/StartEarlier `ResidentRoutine.HoursOf`;
  CarryWeight `WorkerCarry.ByHand`; ForayPowerSmall/Large and LeadsParty `Forays.PowerOf(party)`; FightDamage/FightDodge/FightHealth/
  DefendHealth/NightSight `CompanionPeople.Apply`; DamageAgainst `CompanionWeapon.Against`; ExtraHarvest `WorkerLearned` (the farm);
  StandingGain `PeopleStandings.Change`; SceneCheer `SmallScenes.CheerOf`; RivalsDontBother, KindWords and Spirits `ResidentSpirits`;
  BoldWords `PeopleStandings.Argue`; AskReward `HavenRequestBoard`; FeedsWell `ResidentMeals.FedWell`. A new kind needs its reader.
  Lines in passing: a third of the time a trait's line (`ResidentAsides.PersonalLine`), or asking after a friend the forest has.
- **Marks** (`ResidentMarks`, ids on the record, at most Most Marks good and hard): `AfterRaid` counts kills by creature id
  (`Companion.KillsBy`) into deeds, turns a fear into its opposite after Count kills of its Creature since it came, and gives each mark
  whose Cause happened at its Chance; a Kills mark is earned once (deed "earned:id"), a Downed mark with a Creature only when that
  creature downed them (`Companion.DownedBy`), and a fear never comes beside its opposite. Ways back: Healed By (an item in talk), Friends Heal (a Friend's scene), Turns Into; the Forest
  Mark comes with being found again and holds while memories are lost (never pushed out by newer marks).
  The cap: Most Dodge 0.8 sits above every kind's Reads Attacks (0.6), so dodge bonuses count (PeopleTests guards it).
- **Spirits** (`ResidentSpirits`): worked out from what is (meal, content home, scene cheer, bruised, passion work, inspired, kind words,
  a friend near work, a rival next door, a friend missed, a hard mark, traits' Spirits): Bright at Bright At steps, Low at Low Steps
  down. Low: −Low Work at work (`PeopleWork`, cached 2 s by `ResidentDefinition`). Bright: `Inspirations.Dawn` may give an inspired day
  (`PeopleDay.Dawn`, from `HavenDawn.Pass`; a dawn passed away from one's own Haven, `Place.InOwnHaven`, waits and its morning comes once
  home has settled: `PeopleDay.Tick` from `SettlementSystem.Update`), its kind weighted by passion: Craft (gear skills), WorkFever, GoodFind (`Forays.Send`), FightingHeart
  (`CompanionPeople`), Lesson (`ExperienceTracker.TakeLesson`), Story (`SmallScenes.CheerAll`).
- **Friends and rivals** (`SettlementState.Standings`, `StandingsState`: "idA|idB" → −2.5..2.5, saved): written Friend/Friction on
  arrival (`PeopleStandings.Welcome` from `AddResident`); scenes (`SmallScenes.Shared`), forays together, a dawn's work near each other;
  rivals' scenes (`SmallSceneSettings.Kind.Rivals`) clear the air or harden (`Argue`); Friends' scenes once each (deed "scene:i").
  Effects: friends near work (`WorkShare`), foray friends (`ForayBonus`), missed when lost (`Lost`/`Found`, feelings "lost:id").
- **Kit** (`CompanionKit`, `ResidentRecord.KitWeapon/KitBody`, saved, and kept with the lost): given and taken back in talk; a weapon
  that suits how they fight (bow for an archer); shown in hand (`Companion.KitWeapon` → `CompanionBody.Arm`); stats via
  `GearPower.BonusesOf` under `CompanionPeople.Source`; damage scale against the kind's own weapon (only when fighting as their own kind:
  a guard defending as their job's kind uses its weapon); wear per raid; raids with it are deeds by item ("kit:id": mending keeps them,
  the forest keeps them); named after Kit Named After raids.
- **UI**: `ResidentWindow` tabs Talents (every skill, best first, level, band, passion hearts) and Bonds (spirits with reasons, standings,
  marks as picture cards with hover words, kit); Overview shows traits as picture cards. `KeeperPeople` adds a sun/drop for Bright/Low
  and a heart for passion work. Passion is shown with the Heart icon (the Flame reads as a drop at small sizes).
- **Co-op**: the host's residents only; talk topics and asides are skipped in a friend's Haven (`HavenVisit.InHostsHaven`); a dawn
  passed while visiting forgets feelings only (`PeopleDay`); standings change through `SettlementState.SetStanding` (guarded).
- **Hot paths**: station speed reads `PeopleWork.Bonus` every frame: spirits are counted by `ResidentSpirits.StepsOf` (no lists or
  words, cached 2 s), trait sums and kind words are indexed loops; building practice is counted a second's worth at a time.
- **Traps**: `SaveCoverageTests` can't invent kit stacks, passions or standings pairs: they are in its CheckedElsewhere (PeopleTests).
  The Content Audit wants `MarkDefinition.healedBy` sorted (done). An eval that sets a `GameSettings` asset needs `SetDirty` +
  `SaveAssetIfDirty` (one write was lost without it).

### The Campaign's budget (Docs/CampaignAudit_2026-11-23.md, built 2026-11-23, unplayed)

The rules every Haven system is held to (`Docs/CampaignAndSandboxResearch_2026-11-23.md`):
- a system comes through a story beat or a person;
- upkeep never blocks the story;
- the writing wins;
- the raid stays the centre.

A Sandbox mode comes only after the Campaign is done (`Docs/TODO.md`). What the rules changed:
- **The horse** comes after Heavy Loads (carts to pull).
- **Forays** come with Tor's Past the Ridge (`ForaySettings.UnlockedBy`, `Forays.Unlocked`; the Lands tab hides the sending until then).
- **The resident window shows itself as it fills:** `KitTabs.SetVisible` for Bonds (three people or a mark); kit after the first
  raid along; Who does what at three known trades.
- **`PeopleSettings.KeepToTheWriting`:** written friends stay at least Friendly, and only a rivals' scene makes Rivals
  (`PeopleStandings.Banded`).
- **The playtest logger** leaves out unfocused time, judges walking over 0.25 s, and names the window (`window:<UIWindowId>`, from
  `UIStateManager.Front`).

### How the game runs on a playtester's machine (Docs/QualityLevers_2026-11-24.md §2, 2026-11-24)

- **`Perf` rows**, one a played minute and one at each change of place (a raid's id, `home`, or the scene): `FrameTally` (plain C#,
  a quarter-millisecond histogram, nothing allocated) gives p50/p95/p99, the worst frame, hitches over 50 ms and the CPU main/GPU
  split from `FrameTimingManager`. Paused, unfocused and loading frames (and the second after a load) are left out.
- **`Machine` rows**: GPU and its memory, screen, quality, vsync, frame cap, API, CPU, RAM and OS, once a session and again when the
  display settings change.
- **F8's fps** is `PlaytestLogger.RecentFps`, an average of real frames (it read 10000 while paused).
- **`LeaseWatch.ILastingHold`**: an owner whose hold lasts by design (`HavenPaths`, `PlayerEquipment`, `PlayerBurden`) is a leak only
  when it is gone, never for its length.
- **Blood tints ahead of the blow**: a bleeding creature asks `BloodDecals.Prepare` as it starts; `DecalPool` tints one waiting colour
  a frame (`WarmOne`), so the first hit on a new kind doesn't pay the atlas pass (`BloodTintWarmTests`).

### The review's steps 1-8 (Docs/PeopleSystemReview_2026-11-23.md, built 2026-11-23, unplayed)

- **Measuring**: playtest rows PersonLevel, PersonRank, PersonInspired, PersonMark, Standing, PassionPick, Bond and a morning's Spirits;
  the F1 menu's People tab (`PeopleCheats`); a People page in the Systems Editor; Traits and Marks in the Content Editor.
- **Bond** (`PeopleBond`, `ResidentRecord.Bond`, old saves start at their raids along): grows from raids, lessons, asks answered, wishes
  met, kit first given, gifts, a mark healed in talk, being helped up in a breach, a friend brought home (`PeopleSettings` › Bond). Its
  ranks owe a passion pick once each. **Gifts** (`PeopleGifts`): two loved things each (`ResidentDefinition` › Loves), one a day, in talk.
- **News** (`PeopleNews`): paced at home, kept for the homecoming card away.
- **Any job for anyone** (`SettlementState.JobsOpenTo`, `KnownJobs`, `HasRoom`, `FillsTrade`): a trade known here (its written person
  lives here or is lost) is open to anyone while it has room (one per standing workplace, one for a job without one); a job's bonus counts
  once; quests that name no person count only the trade's own person (`FillsTrade`). **Who does what** (`WorkGridWindow`) shows everyone's
  level in every known trade.
- **Raid planner and results**: the companion's skill, fighting traits and marks lit when they count, kit, spirits; the results' cards.
- **Habits** (`TraitHabit` on traits; `PeopleHabits.Now`; spots in `ResidentLife.HabitSpot`): free time or a meal at the edge, the
  stones, the water, the lanes or a watch post. A spot is looked up once a day per place (the lanes each half hour, moving on to the next
  door), a failed look-up too. Friends sit beside where a friend really sits (`seatAngle`, a free seat either side), rivals across.
- **Rivals and mentors**: a rival working near −5% (`PeopleStandings.WorkShare`), rivals on a foray −10% a pair (`ForayBonus`); a Friend
  Mentor Gap levels better teaches Mentor Share faster (`ResidentTalents.Mentored`), at home only (`Practise(..., atHome: false)` for
  raids, forays and land parties).
- **More marks**: Defended the Ward (`WardBreachDirector.Win`, for those who stood at it: a post, or everyone with Everyone Fights), Lost in
  the Mire (a marsh foray gone wrong), Night Terrors (downed on a corruption night, `ResidentDefender.Remember`; a guard keeps whether a
  breach called them out from when they were posted, as the breach has ended by the time they stand down); the Haven window's lost show their marks, kit and who misses them.
- **Tastes** (step 8): a favourite dish (`ResidentDefinition` › Favourite Dish) is a treat: eaten first at breakfast at most once in
  Favourite Every Days (deed "favourite-day"), and only while the chests hold more than Favourite Keeps of it (the rest is the player's
  raid food; `HomeLifeSettings`); it lifts spirits that day (feeling "dish") and the breakfast line names who had one. A festival leaves
  the feeling "festival" on one's own people until the next day (`Festivals.Begin`), so the morning's spirits see it. Home likings live on the person (`ResidentDefinition` › Home Liking;
  `HomeLifeSettings.LikingOf` asks the person first, the old list is empty; `Likings` builds everyone's for tools). "Move them" says when
  a rival lives in or next to a house (`PeopleStandings.RivalBy`).
- **Asks from who they are** (`HavenRequestDefinition` › Who they are): While Marked / While Trait, with no Asker asked of whoever here
  fits (`AskerIn`); Heals Mark heals it when brought. One ask per person counts by who would ask (`HavenRequestSettings.SameAsker`).
  Posted, it is fixed to that person (`SettlementState.RequestAsker`, saved as "id|resident" pairs) and comes down when they stop
  fitting, rather than moving to someone else who may hold an ask already.
  Content: old-wound-salve, cook-chanterelles (Proud Cook), bookish-parchment.
- **Quest kinds** (`ObjectiveType` ResidentRank, BecomeFriends, HealMark, GiveKit; none count in a friend's Haven) and rewards
  (`QuestDefinition` › Reward Passion, Reward Mark for Reward Work For).
- **The Stablehand** (`Data/Settlement/Stablehand.asset`, Horsemanship, at the Stable; one of Asa's trades): each people's morning the
  best stablehand at work tends every tamed horse in a stall (`Stablehands.Morning` → `Horse.Tended`: Tends Horses × their skill speed in
  bond, and no idle wear for the days missed). The stable's menu says who tends. Riders on forays are not built.

## The player's beasts (2026-12-05)

Docs/TamingResearch_2026-12-05.md; the user picked suggestions 1-3 (horses deeper, the raven, the hound), animals along beside companions,
and lost animals got back. Scripts in `Beasts/`, numbers in `Resources/BeastSettings` (horses keep `HorseSettings`).
- **What is saved where.** The raven (and the hound next) is the character's: `CharacterProgress.Beasts` (`BeastRoster`, `RavenRecord`),
  saved as it is (`SaveData` progress `beasts`), so each co-op friend has their own. Lost animals are the Haven's: `SettlementState.LostBeasts`
  (`LostBeast`: kind, prefab id, captured state, name), saved with the settlement; `FoundBeasts` loses, stands, settles and brings them home.
- **The raven.** `PlayerRaven` (made by itself, lives for the game): the Raven key (`GameInput.Raven`, U; `CommandWheel` on a pad), courting
  through `Damageable.AnyDied` (the player's kills, `RavenRules.OutingKey`), and the Watch. `RavenFlight` (Prefabs/Beasts/Raven: the Birds
  prefab's particle system, one bird drawn by hand as `Birds` draws its flocks, set up by the shared `Birds.Prepare`) visits a body, circles
  a spot or dives; `RavenVisitor` (an `Interactable` on it) takes the share (`OfferingStone.LeastFood`). Rules in `RavenRules` (tested by
  `RavenTests`). What it finds shows through `UI/MinimapSightings` (creatures; caches in gold). Its circle is under the camera (8 m: the
  camera is 13.6 m over the player). The look is the bird sheet in black: a 3D raven is open art work.
- **The hound.** The Haven's (`SettlementState.Hound`, a `HoundRecord`; `HasHound` counts one lost on the ledger), so the den rumour
  (`RaidRumourDefinition` › Wants Hound) agrees for every co-op friend. `PlayerHound` (made by itself, lives for the game) puts a `Hound`
  body (Prefabs/Beasts/Hound: the ForestBittenWolf prefab without its monster parts, Faction Ally, coat and eyes in Art/Beasts/Hound) beside
  the player in their own Haven and, grown, on their raids (never in co-op or a friend's Haven), reads the Hound key (`GameInput.Hound`, O:
  tap Hold/Fetch, hold Track; `PlayerHound.Order` from the pad's wheel), and settles the raid's end from `RaidDirector.Finish` after
  `FoundBeasts` (`HoundRules.ComesHome`, `AfterRaid` growing a pup; lost: `FoundBeasts.LoseHound` puts the record on the ledger as JSON).
  Since 2026-12-10 the hound follows the companion's rule: up when the raid ends, home, a fall or a quit included; a found one comes home
  following the player out, however far behind (`HoundRules.FoundComesHome`); BeastSettings › Hound Finds Its Way Home off is the old
  rule. Rumours of the lost (`RaidRumourDefinition.Recovers`) come on top of a run's count (`RaidRumoursSystem` › Recovery Takes Slots
  off) and never take one of the run's own map spots: all the lost stand together at a spot the run's own leave, else beside the run's
  own spot farthest from the arrival, never left out (`RaidRumours.WhereTheyStand`, `RaidSpots.TryFindBeside`); a found horse and a found
  hound can both stand in one raid.
  `Hound` is its own small state machine (Follow, Fight, Fetch, Track, Down, Waiting), not a MonsterAI, so nothing counts it as a creature
  met or a kill; it plays the Wolf controller's Speed/Attack/Resting. It holds a health floor of 1 (monsters let a broken Damageable go).
  Fetch takes a `LootableRemains` with `TakeAll(player)` when it is back at their feet, so what a body grants on opening is the player's.
  Rumours: Wolf Den (`StandPupOutcome` with two wolves `SpawnCreaturesOutcome` not hunting, choice `LeadPupOutcome`), Lost Hound
  (`StandLostBeastOutcome` kind Hound, choice `CallLostBeastOutcome`). Sounds: Hound Growl/Bark from `Tools/Audio/creatures.py`. Tests:
  `HoundTests`. Open: no pack of its own.
- **Refined (2026-12-05, second round):** `RavenRules.FlyOn` (a near point flies on to Raven Reach) and `WorldMapHud.TryGetWorldPoint` /
  `PlayerRaven.SendTo` (a map click, Map Reach); `PlayerRaven.CountTheBand` (a breach's attackers counted and shown);
  `RavenFlight` › Perched Model (the standing raven, pecking; the drawn bird in the air); `Hound.RunSpeed` (a gallop's pace when the
  player rides), a fight resumes its fetch or trail, breach attackers near it (`WardBreachDirector`); `HoundRecord.staysHome` (journal
  action); naming through `NameAsk` in `HorseNameWindow` (`HoundRecord.named`); `Journal/AnimalJournal` (the "Your animals" shelf atop
  Mechanics, `JournalContent.Mechanics`) and the pages "The One-eyed Raven"/"Your Hound" (techniques "raven"/"hound" in
  `JournalNotices.Techniques`); `BeastHud` (one line each beside the minimap); playtest rows `RavenShare`, `RavenFlight`, `HoundOrder`,
  `HoundDown`, `BeastLost`, `BeastFound`, `HoundGrows`; `HorseSettings.LeadSize`. Review fixes: the reading aims with `CameraPointer`;
  `FoundBeasts.ArriveHome(runner)` takes a horse off the ledger and saves a frame after it is spawned; report lines are kept with their
  raid; `HoundRules.Brought`; `RaidReport.AddTransportLine`; `HorseBreeding.Top`; the hound's own Found Bond.
- **Open items and UI pass (2026-12-05, third round; the user: "do the still open ... a ux-pass and ui design pass ... no big buttons
  of text and walls of text"):** painted portraits (Art/Beasts/Portraits, `generate_ui_art.py creatures Raven Hound WolfPup`) on
  `BeastSettings` › Raven/Hound/Pup Picture, used by the journal, the HUD and the name window (`NameAsk.Picture`); a raven flight counts
  even when its scene goes (`RavenFlight.Report`/`OnDestroy`); **the hound in co-op**: `Multiplayer/CoopHounds` (the host's game runs it
  and sends `HoundPose` ten times a second, unreliable; friends draw `Hound.BecomePuppet`/`Puppet`; a friend's hound stays home;
  wire format 40); `BeastHud` is two picture chips (an opaque cooldown wedge on the raven's: this canvas blends see-through darks very
  faintly; a thin health bar on the hound's) under `HudRules`; the world map draws the raven (a gold eye) and says why a click can't
  send it (`PlayerRaven.SendTo` returns the reason); the minimap marks the hound and the flying raven; the journal's bond steps are kit
  icon rows and its actions small chips (`HavenAction.Compact`, drawn in one row by `HavenListPage.DrawActions`), with Rename and Stay
  home / Follow on raids (`BeastNames`); the horse reading shows kit icons and gold stars (`HorseReading.Read(..., icons: true)`); every
  animal line in the feed is an icon and a few words (`BeastSay`). Review fixes: horse name asks are read afresh as they open, the
  asker survives scene loads, raven/hound names are written to the game played when answered, the hound forgets a set-aside order once
  given another or downed, the raven counts a breach band once it has finished coming and names the wave's own front, a found horse's
  arrival runs on a runner that outlives the Haven scene.
- **Fourth round (2026-12-05; the user: "do 1,2,3,5,7", a cheat-menu UX pass, buffs easier to see, the build menu's scroll and
  organisation):** `Playtest/BeastCheats` (the F1 menu's Animals tab: raven courted/at a bond/rested, a pup, a hound at a bond, hound
  down, lose a horse or the hound, a wild herd, full bond); **horses can't die at home**: a tamed horse in the player's own Haven holds
  a health floor (`Horse.HoldAtHome`, lease `HomeFloor`) and goes lame (`Horse.IsLame`; `PlayerRiding.CanMount` refuses), mending
  `HorseSettings.LameMendPerSecond` to `LameUntil`; **`Beasts/AnimalTalk`** (self-made): `BeastSettings` › Animal Lines
  (`AnimalLine`: an `AnimalMoment`, a speaker or none for the portal, words without the animals' names), said by residents in passing
  (`ResidentAsides`, 30% when they have one) and by the portal once each near it (`BeastRoster.portalSaid`), harvested and voiced
  (`DialogueVoices`, kind "animal line"); it also teaches the animals' gear: the **Raven-eye Ring** (worn, `RavenRules.RevealRadius`
  × `RingRevealScale`) and the **Hound Harness** (buckled on from the bag by the pat, `HoundRecord.harnessed`; `HoundRules.MaxHealth`
  / `Armour`), both Hunter's Lodge recipes; the raven's own croak (`Tools/Audio/creatures.py` `raven_croak`, Sounds/Creatures/Raven
  Croak). UI: `CheatWindow` rebuilt as icon tiles with hover tips, switches with a lamp and a bright rim, creatures and raids as
  picture cards; `UI/Kit/KitScrollHint` (a thumb and breathing chevrons on any vertical list); `PlayerConditionsView` is a tray of
  picture chips (harmful first on red, then gold; short times; a blink in the last seconds; a new one's name for a moment) over
  `ActiveEffects.Fill` (no words, a steady harmful-first order); the build menu has a **Defence** tab (`BuildingDefinition.defence`:
  torch, watch post, traps, ward totem), icons on its tabs, and keeps a station's add-ons and a wall's gate right after it
  (`BuildCategories.CompareInTab`); its Manage count matches its three cards.
- **Reviews of the fourth round (2026-12-05):** design: a raven flight grows its bond only when it saw something, dived, or flew on a
  raid (`PlayerRaven.flightCounts`: flights over an empty Haven were a bond farm); the ring also shortens its rest
  (`RavenRules.Cooldown`, `RingCooldownScale`); a bond step reached is announced with its key and a pup grown says it follows now
  (`AnimalTalk.AnnounceSteps`, `ForgetGame`); `BeastHud` chips carry their key on a plate and the resting raven's picture dims; the F1
  tiles are named by the bond steps. Bugs: a horse's lameness and lead size are saved and shared (`Horse.Saved.lame/leadsBand`), its
  home floor holds in any Haven (a guest's copy too) and is set the moment it is tamed or loaded (`State`'s setter; a horse hit that
  frame died), only mending clears lameness, a lame horse doesn't follow to a raid (`HorseTravel.Coming`); the hound's body follows a
  replaced record (`PlayerHound.Ensure`); the harness goes only on the Haven's own hound; a recalled raven reports nothing more; the
  buff tray announces nothing already on at a load.

## The living world: how creatures and people behave

Rules are plain C# and tested in `Editor/Tests/LivingWorldTests.cs`; every number and gesture is on a data asset. Not behaviour trees: `MonsterAI` stays the one state machine and these are parts it asks. `AgentScripts/BuildBetterAI.cs` set the first values.

**Monsters** (`MonsterDefinition` › Idle Life, In a Fight):
- **Idle life:** `MonsterIdleLife` picks what a calm creature does between pauses: stand, walk, graze or sleep. `MonsterPose.Rest` shows it. It only runs while idle, and a sleeper's attention is scaled by Idle Sleep Attention through `MonsterSenses.Attention`, so it is easier to sneak past.
- **Surrounding:** Flank Spread makes those on one target take different sides (`AttackTurns.FlankSpot`).
- **Shooting:** a shot needs a clear line (`MonsterAI.CanShoot`). Without one the shooter moves to find a line (`FindALine`). `MonsterAttack.leadTarget` aims ahead of a moving target; 0 aims straight at them, and only a few attacks have it.
- **No way there:** `MonsterMovement.IsCutOff` notices a target it can't walk to. After `PerceptionSettings.CutOffSeconds` a melee creature goes home and ignores targets for Cut Off Forget Seconds; one that can shoot stays. Careful when testing: the prologue lake has NavMesh under the water, so it doesn't cut anyone off.
- **Answering a hit:** whatever is struck hunts back past its usual ranges for `PerceptionSettings.ProvokedSeconds` (`IsProvoked`).
- **Packs:** `MonsterPack` › Breaks With Its Leader, Breaks At Losses. `MonsterPack.Breaks` decides, and `MonsterAI.Rout` sends the rest running for a while.

**Companions** (`CompanionDefinition` › Fighting well, Keeping up; rules in `CompanionTactics`):
- **Formation:** `FormationPoint` turns with the leader's heading, so they stay behind whichever way the player walks.
- **Choosing a target:** `CompanionThreat.TakenBy` and `TakenPenalty` spread them over the enemies.
- **Archers:** they need a clear shot (`CompanionWeapon.HasClearShot`), back away (`ArcherStep`), and their arrows pass through friends (`ArrowProjectile`).
- **Dodging:** on a wind-up aimed at them they may step out of the way (`InTheWay`, `StepOutOfTheWay`).
- **Stealth:** while the player sneaks they keep low (`IsKeepingLow`), and monsters don't sense them unless they fight (`IsHidden`).
- **Catching up:** `HowToCatchUp` makes them run when far behind and warp when very far or stuck.
- **Callouts:** `CompanionBarks` picks spotted, behind-you, hurt and won lines. The lines are `FightLines` on the `CompanionDefinition`, or on the `ResidentDefinition` for someone with a name.

**Residents** (`SettlementSettings` › Daily Life; `JobDefinition.workGesture`):
- `ResidentRoutine.Decide` turns the hour, whether they have a workplace, and danger into `Work`, `Meal`, `Fire`, `Sleep` or `Shelter`. `ResidentLife`, added by `ResidentNpc`, walks them there on the NavMesh and plays the gesture.
- The work spot is outside the walls: the yard, else just off the side (`ResidentNpc.TryGetWorkplace`). They eat and sit in a ring round the Gathering Place, or the portal if there is none, and they sleep at their own spot.
- On arriving in a scene they are already in place, so a whole haven doesn't set off at once on every load. They stop to talk and carry on after. Stuck for 4 s, they go straight there.
- Danger is a ward breach, or a monster hunting the player's side within Danger Radius of that person. They run for the portal.
- To see it: **Safe Haven › Scene › Play Haven (Isolated Saves)** plays the Haven without touching the real save.

## The Haven, lived in: animals, spirits, smoke, sounds and seasons

Set up by `AgentScripts/BuildLivingWorld.cs` (entry `BuildLivingWorld.Apply`). It makes the sound assets (`Audio/Sounds/Living`, synthesised by `Tools/Audio/living.py`), the prefabs (`Prefabs/World/Living`), the season cycle and the scene's `07 Ambience/Living World`. Everything runs near the camera only and stops when no one is there.
- **Wildlife** (`Environment/Wildlife`, `WildlifeHerd`; models are Quaternius CC0 deer, stag and fox in `Art/Wildlife`, see CREDITS.md): a herd spawns its animals when the player comes within 55 m, never in sight closer than 18 m, at its hours (`byHour`), and clears them past 85 m. Animals graze and wander until the player comes within shy distance plus heard noise, or a monster within 14 m. Then they bolt and are gone; the herd stays empty for 300 s. The generator's `PlaceWildlife` puts grazers in meadow and wet glades and at grove centres (dawn and dusk), and a fox in half the other glades (night) (`HavenWorldRecipe.grazers`, `foxes`).
- **Warnings:** settled birds go up when a monster comes within 9 m (`Birds.MonsterNear`). `Aftermath` tramples the grass where a creature died (a `GrassInteractor` for 150 s) and often sends crows to land there afterwards (`Birds.LandAt`).
- **Glimpses** (`GlimpseWatcher` → `Glimpse`): now and then something watches from ahead of the camera: a Hollowed Deer, the Huldra, a small spirit. Further from the portal, rarer ones. It sinks away when approached or after a few seconds. Never while something hunts the player.
- **Hearths** (`HearthSmoke` on the Cottage, Hut, Kitchen, Smithy, Sauna, Trading Post and Furnace prefabs): chimney smoke that leans with the wind, a warm window light after dark, and a washing line on homes (the `livedIn` object). Only while the building stands.
- **Residents:** `ResidentLantern` (a lantern light after dark, out while asleep) and `ResidentAsides` (walk past and they speak: the news once per homecoming, `ResidentNpc.News()`, then a line for the time of day; lines on `SettlementSettings` › Asides) are added in `ResidentNpc.Bind`.
- **Offerings** (`Survival/OfferingStone` on the Waystone): leave the least filling food in the bag for The Forest's Favour (+10% gathering, +5% speed, 8 min); once a Haven day across every stone, the day kept in the player's own Haven (`SettlementState.OfferingDay`, saved; answer 25). Once Per Haven Day off: the old rule, each stone resting 20 min of play, not saved.
- **Morning** (`AtmosphereConditions.MorningAt`): mist rises before dawn and burns off by mid-morning (`TerrainMist.morningAmount`, less in rain). A dawn chorus and owls at night (`AmbientOneShots.byHour`).
- **Sounds from places** (`Audio/PlacedAmbience`): wind from the ridge above you, creaking from the nearest dead trees, howls from the way the creature spawns lie, the Nøkk's song over still water at night.
- **Seasons** (`Seasons` + `SeasonCycle` asset `Data/World/Season Cycle`): each dawn counts a day (`SettlementState.DaysPassed`, saved). The day sets `_SafeHavenSeason` (autumn, leaf fall, frost). Tree Wind turns, then thins, leaves on materials marked **Deciduous** (maple, broadleaf, birch, forest shrubs; never cedar) and frosts all leaves. `Grass.shader` yellows and frosts. The year: summer 10 days, autumn 6, late autumn 4, winter 6, spring 6, each turning into the next over 2 days. A season may bring its own `ClimateDefinition` (`WeatherSystem.Active.SetClimate`). Raids keep the summer look (`Seasons` only runs in the Haven).
- **Frost and snow on the ground** (`WorldFrost`, `WorldSnow` in the terrain passes, written by `AgentScripts/GenerateWorldTerrainShader.py`: change the generator and run it, never the generated files): hoarfrost is `_SafeHavenSeason.w` (`Seasons.GroundFrost`: the season's frost by the hour, thickest with the morning mist, lingering in shade). A season marked **Snows** (winter) has `WeatherSystem.SetSnowfall` turn rain into snowflakes (`RainEffect`'s Snowflakes, from `WeatherSetup`; no rain sound, splashes or rings) and keeps its **Lying Snow** on the ground. `WeatherSystem.AdvanceSnow` builds it up while snow falls and lets it linger, and the snow (`_SafeHavenSnow`) whitens level ground (footprints show through), sinks and whitens the grass, and settles on whatever faces up in Tree Wind. Snow doesn't soak the ground, so there are no puddles; out of winter it thaws and wets the ground a little.
- Worn paths where people walk: `Footpaths`, decals over a coarse wear map (see "The Haven as a town"), never the terrain itself.

### Winter, and the year in play

Set up by `AgentScripts/BuildWinter.cs` (sounds from `Tools/Audio/winter.py`) and `AgentScripts/BuildSeasonalLife.cs` (music from `Tools/Audio/festival.py`, geese from `Tools/Audio/seasons.py`). Both are re-runnable.
- **Snow on things** (`Shaders/SeasonSnow.hlsl`): whatever faces up whitens, in clumps. Materials opt in with **Snow Settles On It** (keyword `_SEASON_SNOW`) on Mesh Surface, Layered Lit, Mossy Stone and the See-Through Lit/Unlit copies, so floors stay clear (BuildWinter turns it on by material name). URP's own lit pass gets it by renaming its `UniversalFragmentPBR` call (`SEASON_SNOW_WRAP_PBR`). Thatch and shingle roofs moved to See-Through Lit to take it.
- **Ice** (`WinterIce`, `IceSheet`): still water freezes once snow lies in a snowing season. It forms over a minute and waits until nobody is swimming in it. It gets a walkable collider at the surface, the `_IceAmount` look in `Water.shader` (cracks, drifted snow), and `WaterSurface.IsFrozen` (no wading, swimming, fishing, drinking or water sound). Rivers keep running. Wells (`WaterSource`) freeze each night: the first use of the day breaks the ice.
- **Steps and tracks:** steps crunch in snow and knock on ice (`AudioSettings` › footstepSnow, footstepIce). Prints last up to five times as long in lying snow, and falling snow fills them in (`TerrainFootprints.SnowLifetime`). Animals and creatures leave prints too (`WalkerFootprints.AddTo(go, step, spacing)`). `WinterTracks` lays a trail of prints from each lair and herd towards home, near the player only.
- **Cold** (`PlayerWarmth`, `ColdBreath`): breath shows in the cold. Out in it the player chills over about four minutes (slower with Frost Resistance gear, faster at night) and becomes **Chilled** (-8% speed, -15% stamina). Any fire in the world (`LightFlicker`, not one carried) or a burning hearth (`HearthSmoke.Burning`) warms them. In hard cold residents leave afternoon work for the fire (`ResidentRoutine.InTheCold`).
- **Seasonal gathering:** `GatheringNodeDefinition` › In Seasons (empty means all year). At home, random resource spots pick only what is in season (`Seasons.Today`). If nothing of a kind is in season, a spot keeps its usual pick, so it is never empty.
- **Festivals** (`Festivals`, `FestivalDefinition` in `Data/World/Festivals`): the Harvest Feast (day 15, evening) and the Midwinter Bonfire (day 23). A bonfire is lit (`Prefabs/World/Living/Festival Bonfire`) with its music, residents gather round it and say its lines, and the player who joins gets its boon once.
- **Scenery game notices as huntable game does** (the user, 2026-11-16): `Wildlife` › Senses points at the huntable kind it looks like (`Data/Monsters` Deer, Stag, Fox) and notices the player through `MonsterSenses.CanNotice` (its cone, sneaking, cover, fog, night) and sounds through `PerceptionRules.HeardLevel` against Game Startle Level, as `MonsterAI.Timid` does; seen, it lifts its head first and goes back to grazing if the player stops short or backs off. The stealth readout draws the cone of the game being stalked.
- **The year's creatures:** fireflies by season (`Season.fireflies`). Geese fly over in a V in autumn and spring (`MigratingGeese`, drawn with the birds' sheet). Winter coats: the fox goes white, deer greyer (`Wildlife` › Winter Coat).
- **Blight** (`SettlementState.Blight`, saved): a corrupted night whose creatures get away spreads it, beating them back eases it, and each day eases it a little. As it spreads, hollowed deer come more often and nearer home (`GlimpseWatcher.Entry.moreWithBlight`), and herds shrink and may hold a hollowed one (`WildlifeHerd` › Hollowed).
- **Residents go out** (`ResidentActivity.Outing`): about one day in three each, for an hour or so between ten and two, to a waystone or the lakeshore away from lairs (`ResidentRoutine.Outing`, `ResidentLife.GoingOut`).
- **Spirits that remember** (`SpiritBonds`, saved on `SettlementState`): once you have met the Nøkken (`SpiritBonds.MayTeachNokkAir`, FishingSettings › Nokk Air After Meeting; answer 25), stand at still open water at night and the Nøkk plays to you. Stay for its whole air (about 28 s) and fish bite half again as fast, and the Nøkken leaves you be (`PlayerFishing`). Fishing 40's Nøkken's Respect teaches the air too (`PerkDefinition › Grants Spirit Gift`, given by `PlayerProficiencies` through `SpiritBonds.GiveFromPerks`) and adds Bite Speed (`StatType.BiteSpeed`). Let the Huldra go in her own time twice and she leaves Huldra Silk where she stood. Chase her and she stays away three days.
- **Raids follow the year:** `Raid_MistyWoods` has the same Seasons (same cycle and start day, so the same date), WinterIce, WinterTracks and SpringMelt. A winter raid is snowy and its marsh pools freeze into ways across. In spring, running water stands `Season.riverRise` higher (0.45 m), so fords are swum (`SpringMelt`).

## The Haven as a town: homes, yards, extensions and paths (2026-11-15)

Built from `Docs/BuildingSystemResearch.md` Part 3 after the user chose option A (premade buildings made meaningful) plus C4
(yards as rooms), steps 1-5, with their answers to its open questions: interiors wait, yards need a gate, every effect is
positive, homes are assigned automatically with an override, bonuses are a mix capped once per kind, a house wall may close
a side of a yard, more fence kinds, the Carpenter and Mason build while the player raids, paths speed the player at home.
Everything is added to what was there: the home spots by the portal, first-of-kind lookups and the Tier N parts stay.

- **Homes** (`HavenHomes` on the portal, rule `HomeRules`): every house with beds (`BuildingObject.Beds`) shares them out:
  the player's choice first (`ResidentRecord.HomeChosen`, the `resident.home` Haven decision), then the house they live in
  (homes are sticky since the 2026-11-16 review: they move only for a free bed `HomeLifeSettings` › Move Home For, 15 m,
  nearer their work, or when their house is gone, and a message says so, with the comforts that stay behind; a house being
  moved keeps its people), then the nearest free bed to each one's work, the shortest walks first, ties by id, so every
  machine works the same answer out. Worked out on
  `BuildingObject.ActiveChanged`, `Construction.Finished` and `Settlement.Changed`, never per frame; written to the
  records (`Home`, `Workplace`, `WorkQueue`, saved) so they are mirrored to a co-op friend. `HasBed` is having a house once
  homes are known. Without a bed: the home spots, as before.
- **Their day** (`ResidentLife`): at night they walk to the house's door (`BuildingObject.Door`: the middle of the yard side)
  and go in: hidden, agent and talk off, counted in `HavenHomes.Indoors`, so the house's `HearthSmoke` light is on only then;
  at dawn they come out of the door. Their quest marker stays at the door. Knocking (`HouseDoor`, a Use on a child of the
  house, "Tor, asleep until dawn" / "Knock to wake") brings everyone inside out (`ResidentLife.Wake`): the one with a quest
  marker talks at once, the rest stand at the door a while; they go back in after. A creature prowling past doesn't bring a sleeper out, a breach does. They work at the
  workplace of their kind nearest home (`HavenHomes.WorkplaceOf`; `CraftingStation.Worker` and `WorkerProduction.QueueOf`
  give the +50% and the work orders to that one station), and gather at a Feast Green's fire, else the fire nearest home.
- **The resident window** (`ResidentWindow`, `UIWindowId.ResidentPanel`, Hearthline kit like `HorsePanelWindow`): live
  portrait (the painted one while they sleep indoors), tabs Overview, Home (the house, its quality line by line, the two
  comforts to buy, every house to move them into, "Let them choose"), Work and Story. From H › People ("Their page") and
  from talking to them ("Your home and work").
- **Home quality** (`HomeQuality`, pure; `HomeLife` reads the scene and caches until something changes; numbers in
  `Resources/HomeLifeSettings`): warm, water close, a lit or paved lane, a place to sit, near work, +1 a tier above the
  first, the comforts (Proper Beds, Kitchen Hearth: `SettlementState.HouseComforts`, the `house.comfort` decision) and its
  yard's role. Only adds. A comfort that also gives a feature (the Kitchen Hearth is warm) counts once: it meets the feature
  when nothing round the house does, else adds its own point. A co-op friend's cache is dropped when the host's comforts
  change (`HavenHomes.SeenNew`). The level (Bare, Plain, Snug, Fine, Grand) gives those who live there work speed at their own
  station (`CraftingStation.Speed`), +5% more when the home has what they like (`Likings`); the best home gives Well Rested
  comfort (`HavenReadiness.Comfort`) and renown (`HavenRenown`), once.
- **The Here readout** (`BuildHere`, drawn by `BuildOverlay`, made by `BuildPlacer` while the build menu is open or a ghost is
  placed): what is near, lit (`VisibilitySource`), within the Watch Post's bowshot or a Ward Totem; the yard it would stand
  in; a house's quality and who would move in (`HavenHomes.WouldMoveIn`); a workplace's walk from its worker's home; an
  extension's station and slot; a path's speed. Circles on the ground for lights, the Watch Post, Ward Totems and extension
  reach, and every fenced ring with its name, quality and hint. The build menu's backdrop blur hides the overlay while the
  menu is open; it reads while placing. The readout and circles follow a moving ghost five times a second and once more where
  it stops; Watch Posts, Ward Totems and which building a light belongs to are looked up once per placement session
  (`BuildHere.BeginSession`, again on `BuildingObject.ActiveChanged`). A house's door is on its yard side
  (`BuildingObject.DoorAt`, shared with `Door`).
- **Yards** (`YardRings` pure ring finder; `Yards` on the portal; `YardSettings` and `YardRoleDefinition` assets in
  `Data/Buildings/Yards`): line pieces marked `Encloses` (Skigard, Palisade, Stone Wall, Hedge, Dry-stone Wall; a gate for
  each, `IsGate`: Skigard Gate, Stone Wall Gate, Palisade Gate, Hedge Gate with a wicket, Dry-stone Gap with no leaf, each
  as long as its fence's piece) and house walls (`YardSettings.HouseWallsClose`) are edges; ends within 0.9 m are one post; bounded faces of
  12-900 m² are rings, yards once they have a gate. Roles by highest score, ties to the first listed: Home Yard (+1 home
  quality), Feast Green (the gathering place), Work Yard (extensions count anywhere inside, +1 slot, +10% speed), Kitchen
  Garden (+20% to stations inside), Paddock (60 m², comfort and renown only: horses don't graze in it yet). Quality 0-5:
  decorations inside (one a kind, up to 3), lit, a path to the gate. Role clutter (decor looks without colliders) along the
  inside of the fence. A broken fence opens its ring. Derived on every machine; never saved or sent.
- **Station extensions** (`StationExtensions`; `BuildingDefinition.Extends`, `ExtensionReach`, `ExtensionBonus`,
  `ExtensionSlots` and `BuildingLevel.extensionSlots`): within 6 m of the station's walls, or in its Work Yard, an extension
  adds speed, queue, output or a worker's chance of one more (`StationQueue.ExtraChance`, kept for raids); each kind once,
  first placed first served, up to the slots (Smithy and Lodge 1, +1 at III; Kitchen 1, +1 at II; a Work Yard +1). Smithy:
  Bellows, Quench Tub, Tool Rack. Woodcutter's Lodge: Chopping Block, Log Rack, Sawhorse. Kitchen: Smoke Rack, Larder, Herb
  Garden. On the build menu's stations tab.
- **Paths** (`PathPiece`, `HavenPaths`): Dirt Path (free, +10%) and Stone Path (a Stone Block a piece, +15%, a paved lane)
  are line pieces drawn like fences (the tab is "Fences & Paths"), a decal each, no collider, no carving; they may cross yards
  and slopes (only their middle is checked). The player walks faster on one at home (`PlayerMovement.SetSpeedScale`),
  residents too. Picked by the ground under the pointer for moving. **Footpaths** (`Footpaths`): a 160 m wear map round the
  portal gains wear under walking residents and grows back; worn cells get Trampled Ground decals; never across stone;
  kept packed in `SettlementState.Footpaths`, wear from 0.05 that doesn't show yet too (a path needs a dozen passes, more
  than one short stay at home), cells in order as steps from the last.
- **Builders while away** (`ResidentBuilders`): away from home `SettlementSystem` saves up builder-seconds while paid
  scaffolds stand (`SettlementState.ScaffoldsWaiting`): each second times the builders at home (`ResidentBuilders.Builds`:
  not the raid's companion, not one whose work is paused); back home they are spent, oldest scaffold first
  (`Construction.AddWork`), builder-seconds × `BuilderWorkPerSecond`, and the message names who did it.
- **Art:** `Tools/Blender/haven_town_props.py` (on `haven_decor.py`'s helpers and the building kit) for the nine extensions
  and two fences; their look prefabs and building prefabs were made by a one-off script (the fences are copies of the
  Skigard prefab with their own look and a fitted box). The gates (2026-11-16): `Tools/Blender/haven_gates.py` cuts the
  middle out of the Stone Wall and Palisade models and draws the hedge and dry-stone sides with the kit; their prefabs are
  copies of the Skigard Gate's (side colliders, a swinging `FenceGate` leaf on its hinge; the Dry-stone Gap has none). Icons painted with LocalSpawn (`building_icons.json`); the kit icons
  House, Bed, Pot, Drop, Bench, Lantern, Path, Fence in `Tools/UI/hearthline_kit_art.py`; path decals in `Tools/Decals`.
- Tests: `HavenHomeTests`, `HavenTownTests`.

## The Keeper's view: running the Haven from above (2026-11-21)

The user's colony-mode idea, designed in [Docs/ColonyModeResearch_2026-11-21.md](../../../Docs/ColonyModeResearch_2026-11-21.md)
and approved with additions (memory: the NPC hauling, work speed, longer builds and farming asks). Phase 0-1 as built:

- **Opening.** System › Keeper View (`, rebindable; in the System map so it works while the view holds the player's keys), the
  Haven window's "Look over the Haven" button, or the pad's windows wheel. `KeeperViewRules`: only at home, once
  `KeeperViewSettings` › Unlocked By (A Light in the Wood, the first talk with the portal; The Keeper's Eye until 2026-12-12) has
  started. At first it is a look over the clearing (`Early`: 50 m round the portal and 35 m up until the hearth is lit, 110 and
  50 until The Keeper's Eye starts; `IsLookOnly`: no orders' bar or keys, no commands on what is pointed at), so it shows nothing yet to be found; the orders' lesson
  stays with Bjarne, and tidings ask their own quest (`HavenTidingSettings` › Starts After). Opened from far out in the lands, the
  character stays where it stands. (Cheats › No Requirements opens it anyway); never in a breach's
  fight, a cinematic, a conversation, swimming or riding. It closes when the player themselves is hunted (`MonsterAI.AnyEngaging`,
  not a friend) or hurt, a breach's fight starts, or a cinematic or conversation begins. Escape closes windows first (BackHandlers
  priority 60). H stays the Haven window.
- **The camera.** `PlayerCameraController.IOverview`: the player's own camera glides into the view's framing (focus, distance,
  pitch, yaw, FOV) and back; meanwhile it skips its own input, stays top-down with the cursor free, and the terrain detail focus
  follows the view. `KeeperCameraRig` pans (faster further out), turns, zooms 18-50 m with the pitch steepening, keeps within
  Bounds Radius of the portal and sits on the terrain. Measured 2026-11-21 in the Editor: 11.5 ms framing the player, 12.2 ms at
  50 m; shadows and grass still reach the ground at 50 m.
- **Keys.** The Keeper map (Pan WASD/arrows/LS, Turn Q/E, Drag MMB, Select LMB/A, FindMe Space/Y, Follow F/X) plus the Camera
  map's wheel, right button and right stick; read only while open, like the Build map. The view holds the player with
  `PlayerControl.Kept.Windows`, which keeps `WindowKeyPaths` working; the input handler is off under any hold, so `KeeperView`
  answers those keys itself. `InputRebinds.CanMeet`: Keeper keys clash only with each other, System keys and the kept window keys.
- **Presentation.** `AudioManager.HearFrom` (ears over the middle of the view), the player's `SeeThrough` off, the fog of war
  faded with the camera (`AtmosphereFeature.WarScale`), the player's HUD aside (`HudGivesWay.Covered`), the interaction prompt and
  outline hidden, `MobSpawnZone` respawns held while the view looks within 80 m.
- **Picking.** `KeeperPicker`: a resident or building under the pointer (through zone triggers, stopped by the terrain), or on a
  pad the middle of the screen with a snap radius; outlined with the player's interaction outline materials. A person opens
  their `ResidentWindow`; a station `CraftingStation.OpenFromAfar` (`StationWindow` from-afar mode: any distance, queue and watch,
  no collecting into the bag, which would be a teleport); a scaffold says how far it has come; any other building
  `BuildingUpgradeWindow`. Placing works from the view (`BuildPlacer` rays from the camera; on a pad the spot is the view's middle).
- **Builders at home.** `ResidentLife`: a builder (HomeLifeSettings › Builders) in working hours walks to the nearest paid-for
  scaffold with room (3 a site), even with no workplace built, and hammers it with their work gesture at `ResidentLife.BuildRate`
  (Builder Work Per Second × their home's work bonus) through `Construction.AddWork`, only in the game that keeps the Haven.
  `Construction.Update` recomputes the player's hammering time each frame, so helpers shorten it (work adds up, as in Palworld).
  Builder-seconds while away (`ResidentBuilders`) are unchanged.
- **Longer building (data, 2026-11-21).** Build Work is seconds of the player's own hammering: decorations ×3, fence and wall pieces
  8-18 s, small stations 12-25 s, the Hut, Woodcutter's Lodge, Watch Post and Well 40 s, the big buildings 60-100 s (the Workshop
  45 s, being the first), upgrades ×6, modules 20 s.
- **Residents' ways.** Deep water is out of their NavMesh mask (`DeepWater.MaskFor`); one who is stuck re-paths first and is put
  where they were going only out of the view's sight (`ResidentLife.Warps` counts it).

### Work and hauling (phase 2, 2026-11-21)

The user's ask: residents fetch from storage with a small carry (20-30 weight, 1-2 slots), trained by work, raids and gear, so carts,
wheelbarrows and horses matter; longer crafts where workers make the difference (Palworld's work speed). `WorkerSettings` holds it.

- **Work speed.** `CraftingStation.OwnSpeed` (Unattended Speed 0.6 + upgrades, horse, yard, extensions) and `WorkerAdds` (Worker
  Speed 1.0 + bed + home + gear, times their rank) go on the queue as `SpeedMultiplier` and `WorkerSpeed`; `StationQueue.Speed` adds
  the worker only while `WorkerHere`: at home their `ResidentLife.WorksAt` the station (not fetching, building or asleep), and while
  the player is away always (`WorkshopState.AwayFromHome`, set by SettlementSystem). Station recipes take 1.5 times as long (not by
  hand, campfire, farm, hive, portal or dock).
- **Fetching.** A worker's orders are paid from `StationQueue.Supplies` (saved), not the stash. `WorkerProduction.Work(.., howFor)`:
  `OnFoot` at home where a chest stands within Chest Reach of the workplace and their body is here (`ResidentLife.FetchesOnFoot`);
  `Away` (raids: a trip every `WorkerCarry.AwayTripSeconds` of the station's measured `TripMetres`, carrying back and fetching);
  otherwise `Instantly` as before (no chest yet, no body). On foot, `ResidentLife` makes the trip: to a free cart near the workplace
  (`Haulable.NearestFree`, its shafts taken beside it; residents are `IHauler`s), to the nearest `StashChest` (finished work goes in
  there: `WorkerProduction.TakeBack`), back with `WorkerProduction.PlanFetch` (`WorkerCarry.PlanFetch`: as many crafts as fit the
  weight and kinds, at least a start on one), delivered on arrival (`WorkerProduction.Deliver`). Nothing leaves the stash or the
  output before arriving, so a save or a change of plan mid-trip loses nothing. Seen in Play: by hand 20 wood a trip, with a handcart 80.
- **Carrying.** `WorkerCarry.ByHand`: Carry Weight 25 and Slots 1, plus Strength (`ResidentRecord.HaulDone` weight hauled and
  `RaidsAlong` × Strength Per Raid; +5 weight a level, a kind more at 2 and 4) and worker gear (`ItemDefinition` › Worker Gear:
  Carrying Frame +20/+1, Leather Haversack +10/+1, Smith's Work Tools +25% speed; given in conversation, `ResidentNpc.AddGearTopics`;
  `ResidentRecord.WorkGear`, saved). `WithHelp`: a cart's Capacity and Cart Slots, a horse working at the station ×2 and a kind.
  The resident window's work page says what they carry.

### Between raids (phase 3, 2026-11-21)

- **Plans.** A building that takes work and can't be afforded may be laid out as a plan (`BuildPlacer.CanPlan`; the build menu's
  "Lay out a plan"): `Construction.BeginPlan` (unpaid, `IsPlan`, saved as Paid = 2), costs nothing and refunds nothing
  (`BuildingDemolition`). `BuildPlans` (on the portal) pays one from the chests the moment they hold it all, then builders raise it;
  the player can hammer it with what they carry. Waiting plans are noted on the settlement (`SettlementState.Plans`, not saved) and
  `WantedAtHome` wants their materials ("the planned Hut"), so a raid's pickups and briefing count them. What an active quest asks
  built or raised is wanted the same way, up to three, unless it is tracked or planned already (2026-12-12).
- **Homecoming.** `AwayGifts.Draw` (`HomecomingSettings`: nine gifts, one per job, 60% chance) heads the homecoming card with one
  good thing someone at home did, its item put in the chests; never from the one along on the raid. In the view, stations with work
  ready and waiting plans carry a small mark (`KeeperHud.ShowMarks`).
- **The portal from the view.** `HomePortal.OpenFromAfar`: its window (raids, the ward, its tier) at any distance; a story moment
  waiting is told in person instead.

Phase 2's review fixes: a worker's craft is paid in full or not at all (fetched supplies first, then the stash: `StartNext` used to
start crafts short at night), supplies left at a station nobody works at go back to the chests (and come back when it is taken
down), unattended speed only for the worked kinds (`WorkerSettings` › Worked Stations; farm, hive, campfire, portal and dock run at 1),
the player standing at a station adds their own work (Player Speed, within Player Reach), the raid companion's station isn't worked
meanwhile, one-slot workers bring several crafts of one kind per trip, no pacing with nothing to take back, a player taking a
resident's cart makes them let go, gear swaps never lose the old piece.

Phase 3's review fixes: a worker fetching on foot or away starts a craft only from what was fetched (`StartNext` › fetched only; the
stash paid the rest, so carrying limited nothing), and a recipe naming an item twice needs both lines; a station taken down takes its
queue with it (its worker kept working a dead one); the player's own work counts only at the worked kinds (Player Speed For) and not
in the prologue's camp; plans are no target, nothing to mend, no part of the Haven's edge, start whole once paid, can't be paid by a
guest, read "planned" (not "ruined") everywhere, can be laid out from the Haven window, and are noted the moment they change
(`BuildPlans.NoteNow`); the player's horse-drawn cart makes noise again; homecoming gifts never come from the one along, need a real
raid (Homecoming Settings › Min Away Seconds) and keep the card within its lines; the portal from afar is no visit for quest deeds;
the view's marks are placed every frame and never make a queue by looking.

### Felling rings (phase 4, 2026-11-21)

- **A ring for the woodcutters.** In the view, "Fell a ring of trees" (`KeeperView.BeginRing`; the wheel sizes it, a click lays it,
  right-click or Back stops) draws a `RingOrder` round the grown trees to clear, at most `WorkerSettings` › Most Rings (3). Saved on
  the settlement (`SettlementState.Rings`, `RingSaveData`); drawn on the ground while the view is open (`KeeperRings`).
- **At home.** A resident whose job is one of `WorkerSettings` › Fellers (the Carpenter) fells the first ring with a free grown tree
  in working hours, after any scaffold and only while their own bench has nothing to work on, fetch or take back
  (`ResidentLife.BenchHasWork`), so the logs they bring feed it and they go back to it when they do. `ResidentLife.FellStep`: claims
  the grown tree nearest the centre (`RingWork.Claim`: nobody else takes it, coming home doesn't lay it down), walks to it with the
  Felling Tool in hand, chops for Chop Seconds shared by their work speed, brings it down (`TerrainTreeFelling.FellByHand`, true only
  if it still stood), puts the logs in the chests at once (a tree worked to the end, `TreeChoppingSettings.AllLogs` at Feller Axe
  Tier; what won't fit at their feet) and carries them to the nearest chest for show and Strength, and plants a `Sapling` where it
  stood (`RingWork.Replant`; where a tree is still too near, again when the ring is done: `RingOrder.Unplanted`). Saplings still
  growing are never felled (`PlantedTrees.IsGrowing`), so a ring runs out; it is done when no grown tree stands in it. Rings never
  overlap. Never in a friend's Haven.
- **Away.** `RingWork.WorkAway` (from `SettlementSystem` while the player is away) counts trees at `SecondsPerTree` for each feller
  at home (not the one along) whose bench is idle, for Away Felling Share of the time (working hours), up to the trees last seen
  standing (`RingOrder.StandingSeen`, noted by `BuildPlans` every 6 s), gives an average tree's logs to the chests at once and keeps
  the trees as `PendingFells`; `RingWork.SettleAtHome` brings them down with their saplings when the Haven is next the scene (not
  before a terrain is up). Tests: `RingWorkTests`.
- **The trees' cache.** `TerrainTreeFelling.StandingNear` reads the ground cells round a point, not all 130 000 trees; a tree added
  (a sapling) joins the cache without a rebuild, so the stand-in the player is chopping keeps its work; `AnyTreeWithin` gives
  `PlantedTrees` its room-to-grow check without copying every tree. Ring work passes `skipWithin` 0 (a ring or mark may stand on a
  trunk); a falling tree's neighbours keep the half metre round itself.
- **The groves round the Haven (2026-11-30).** Most trees near home are placed objects drawn by `NodeStreaming`, not painted ones: a
  ring sees them too (`NodeStreaming.StandingNear`, `RingTarget.Grove`), fells one through its live copy (`NodeStreaming.FellByHand`:
  `ResourceNode.BreakDown`, so `PlacedNodes` saves it as one the player felled) and plants no sapling there (it grows back itself).

### Marks, orders, keys and lands (2026-11-30, the user's list of 2026-11-29)

- **The player's own hands (2026-12-02).** Opening the view no longer cancels what the player was at. `PlayerKeeperWork` (added by `KeeperView.Open`, run only while it is open, not in a friend's Haven) walks the navmesh's path on the player's own legs (`PlayerMovement.SetMovementInput`) and works through the real interaction (`PlayerInteractor.BeginWith` on `Construction.Site`): paid scaffolds and ordered repairs (`Construction.WantsHands`, the Keeper's priorities first), then planting spots. The player is a target (`KeeperPicker.Owner`): Help, Stay, Go (the view's middle), Follow; a scaffold offers "You" (also unpaid ones the player can pay for, paid on the first blow) and a "You" pick in its Who… list; a right-click on bare ground offers Go there yourself.
- **Planting saplings (2026-12-02).** `PlantingOrders` (spots checked with `PlantedTrees.CanPlant`, 3 m apart): the Plant tool (Work tab) lays one a click or a jittered 4.5 m grid a box drag (`KeeperView.Planting`), a right-click on bare ground offers one, as many as the stores hold. `PlantingOrders.Tick` (KeeperView.Update) hands waiting spots to the nearest free resident (`ResidentLife.PlantSapling`: Trip.ToSaplingChest, then Trip.ToPlant with the sapling in hand; it leaves the stash as it is planted, `WorkerSettings › Plant Gesture` Kneel) or the player's hands take them (bag first, then the stores). A taker who moves on loses the spot at the next tick. Since 2026-12-03 the spots are the home's (`SettlementState.Plantings`, saved as `SaveData.plantings`; the taker isn't), drawn in the Keeper's view (`plantLines`), and a right-click on one offers "Don't plant here". None can be laid without a finished chest (`WhyNot`). `PlantedTrees.InTheWay` ignores anyone on a NavMeshAgent (the planter kneeling on the spot had blocked every resident's sapling).
- **Marks.** One tree or rock (`KeeperView.ToggleMark`, key 3): a `RingOrder` of `RingOrder.MarkRadius` on the target's foot
  (`RingWork.NearestTarget`, `MarkFor`): saved, worked and laid down at home like any ring, not counted against Most Rings
  (`KeeperView.MarksOf`), taken once (`Regrows` is false for a mark). Spent marks go (`RingWork.ClearSpentMarks`); a ring drawn over
  marks takes them in. A mark comes before a woodcutter's or mason's bench and rings (`ResidentLife.MarkWaiting`; a ring's tree under
  way is finished first, then `GoToNextTree` turns them to it), unless it is someone's order (`IsSomeonesOrder`): that one is kept.
- **Orders.** Pick a person, then Order (O) and a click (`KeeperView.GiveOrder`): a tree or rock → `ResidentLife.OrderToTake` (a mark,
  or one tree of the ring it stands in), a paid scaffold → `OrderToBuild`, a workplace → its job (`ResidentNpc.GiveJob`). An order
  comes before the person's bench, at any hour but danger's or a festival's (`ResidentLife.Decide`, `HasOrder`). Held Shift
  (`Keeper/Queue`) queues it behind theirs (`MostOrders`), and order mode stays on; `NextOrder` moves on as one is done or lapses.
  Orders are saved on the record (`ResidentRecord.Orders`: "take|kind|x|y|z", "build|id"), kept by `SaveOrders` as they change and
  found again by `RestoreOrders` (tried for 5 s, as buildings come in). The view draws each person's way through their orders
  (`KeeperView.OrderRoads`, the style's Info colour) and their card says it (`ResidentLife.OrderWords`).
- **Buildings from above.** Move (R) and Take Down (X/Delete) act on the picked building (`BuildPlacer.BeginMove`, `TakeDown`), else
  start the build menu's pick. Every order has its key (`GameInput.Keeper*`, rebindable), shown on its button.
- **What a building does (the build menu's hover, 2026-11-30).** `BuildMenuWindow.ShowTip` shows the game's tooltip above the card
  hovered: its kind, then `BuildingFacts.Of` (the building's own `BuildingDefinition` › What It Does lines first, then what its data
  says: what its station makes, the job worked there, mends/salvages, the station an add-on helps and how, add-on room, beds, comfort,
  paths, fences and gates, yard roles, tiers, renown), then its description. Write a What It Does line only for what the data can't say;
  `BuildingFactsTests` fails for a non-decoration with nothing but renown and tiers.
- **The Keeper's Eye.** The view opens with that quest (`KeeperViewSettings` › Unlocked By), once Bjarne is home; its steps are the
  view's own moments (`KeeperViewSettings` › Opened/Picked/Marked/Ordered events, raised by `KeeperView`).
- **Lands.** A chip over each boundary stone (`KeeperHud.ShowLands`, words on hover: `LandWords`). A land lit for the first time sends
  its dawn gift at once (`Territory.FirstGift`); rings and marks on remembered land are worked faster (`Territory.WorkPaceAt`,
  `TerritorySettings` › Held Work, Secure Work), at home and away. Every stone after the first wants a Pact Rune (the arc exemption
  went: the user, 2026-11-29); the Heartroot drops one.

### Readouts, rules, readiness and flows (2026-11-30, Docs/KeepersViewResearch_2026-11-30.md Steps 1-4)

The view was a set of commands, not a management loop: the player couldn't see why work stood still, set a standing rule, or see what
the Haven gives the next raid. Steps 1-4 of the research, built as recommended (the user: "implement as recommended"):
- **"Why?" (`KeeperReadouts`).** Read from what the work already decides, never worked out a second way:
  `WorkerProduction.BenchWhy` (output full; else the first order short of an input, "waiting: ..."; else every target met or paused,
  "idle: ..."), with the kind as a `BenchStall`; `PersonWhy` adds no job, nowhere to work and paused, in working hours. The people
  column's icon (Hourglass idle, Cross stalled) and tip (spirits with their top reason, an inspiration), the tag's fact, and a
  Stalled/Full chip over the station. `KeeperAlerts` adds, most urgent first after the threats and the horn: food for N days
  (breakfasts against the chests, `FoodDays`), charcoal for N nights (`TorchFuel.NightsLeft`), torches dark tonight
  (`TorchFuel.DarkTonight`), broken or badly hurt buildings, stalled and idle people (merged by kind, the reasons on hover), dry
  fields, chests nearly full, then plans and work ready, someone inspired, someone in low spirits and why.
- **Rules the keeper owns (`WorkRules`, on `StationQueue.Rules`).** A stock target, a keep-back and a pause per product, standing over
  the job's `WorkOrder` numbers only where set (moved back to the data's number, it is the data's again); set on a worker's Work page
  (mini buttons per row, `KitMiniButton`, through the `work.rule` decision). Three priorities only (Low, Normal, High; ONI's
  "priority creep" is the genre's failure): a workplace's (the Work page's Priority, `work.priority`), a ring's (`RingOrder.Priority`)
  and a scaffold's (`SettlementState.ScaffoldPriorities`, by building id), set in the view with Priority (click to walk Normal, High,
  Low; chips and ring lines show them). `ResidentLife` weighs them before its fixed order: a helper leaves their bench or ring only for
  a scaffold above it, a builder leaves a scaffold only for a bench above it, a woodcutter's bench beats a ring unless the ring is
  higher (marks still come first); among scaffolds and rings the highest, then the nearest or oldest. Away, the builders take the
  highest scaffolds first (`ResidentBuilders`). All Normal, everything works as before. Saved: `StationSaveData.priority/.rules` (an
  idle queue with rules is kept), `RingSaveData.priority`, `SettlementSaveData.scaffoldPriorities`.
- **Ready for the next raid (`KeeperReadiness`, Ready on the bar).** Time out there, Well Rested, rumours and events foretold, who is
  spoiling for a fight, food and charcoal while away, and what the first plan still lacks (a raid's shopping list).
- **Flows (`StoreFlows`).** Made (a worker's finished work into the chests, logs and stone from rings and marks) and used (a craft's
  inputs, breakfasts, torches) over a rolling day of hourly buckets, counted only in one's own Haven while it is the scene (away results
  come at once and would read as one hour); not saved. The stores strip shows "+N/day" under each count, the tip how long it lasts.
- Tests: `KeeperRulesTests` (rules over the data, pause and keep-back, a still bench's reason, the save, the rolling day, the hour stamp
  across midnight, the clocks). Probed in Play on the user's save copy: the card, the alerts (charcoal, broken, Bjarne stalled on Tin
  Ore, Tor idle with nowhere to work), the people's icons and the Work page's rows. The bar was narrowed (72 wide) to fit 15 orders.
- **The review's fixes.** A scaffold's priority is cleared when it is finished (`Construction.Finish`: an upgrade starts Normal), and
  helpers read the highest priority from the scaffolds standing, once a second (`HighestScaffoldPriority`), not the saved list. Marks
  have no priority (always first; Priority on one says so; `RingAt` prefers the ring round it); `BestRing` skips marks, so one kept for
  someone's order isn't taken. The ring under way counts at its own priority; a tree under way or its logs on the way are finished
  before helping build. The bench check runs before any tree is looked for, and a builder on a scaffold nothing outranks doesn't look
  round (both every think). "Full" only for output the worker can't carry (gear); the chip shows it before "N ready". Who works where
  is found once a frame (`KeeperReadouts.WorkerAt`). The orders' weighing is pure (`WorkRules.BenchBeforeRing`, `HelperBuilds`,
  `BuilderBenchFirst`) and tested: all Normal keeps the old order. The dawn hour is one constant (`HavenDawn.Hour`).
- **The gaps closed (2026-11-30).** The station window says why its worker stands still and its priority, and has a Work rules
  button to the worker's page (`StationWindow.RefreshActions`), so the rules live in one place. Keys: P sets priorities, Tab the Ready
  card (`Keeper/Priority`, `Keeper/Ready`, rebindable). A plan's alert and a "spoiling for a fight" inspiration open the Ready card
  when clicked; the card lists who can go along and the kit each carries (`RaidLauncher.CanGoAlong`, `KitWeapon`/`KitBody`).
- **Steps 5-8, light (2026-11-30, the user: "fortsett i de lette variantene").** The bar's Views group (Ready, Overlay, Log), the
  three cards never open at once (`KeeperHud`).
  - *Overlays* (`KeeperOverlay`, V): Light (every light's reach from `VisibilitySource.Active` in gold, torches with nothing to burn
    in red, `TorchFuel.All`/`LightRadius`), Homes (each house's chip says its level and quality, `KeeperHud.MarkFor`), none. Lands
    already have their chips; paths were left out.
  - *The night* (Step 6): the foretold corruption night's alert says how many posts face its side (within 45°) and whether the torches
    have charcoal. The morning after is the broken-buildings alert (mend at the portal).
  - *Customs* (`HavenCustomDefinition`, `HavenCustoms`, `KeeperCustomsCard`; Data/Settlement/Customs, HavenSettings › Customs).
    Since the user's answer 6 (2026-12-10) ranks offer no new custom: HavenSettings › Offer Customs At Rank Up is off by default, so
    `HavenCustoms.Owed` is 0 (no alert, no card, the decision refuses, the Ready card and the spirits gauge promise none) and the oath is
    the rank's one pick; customs a Haven settled before keep working from its save. Switched on, all of the below as built:
    six trades (Long Days, Feast Nights, Early Hearths, Hard Hands, Quiet Evenings, Lean Larders); one owed at each rank from Customs
    From Rank (2, Hamlet), Customs Offered (3) at a time in turn through the list; settled for good by the `haven.custom` decision,
    saved (`SettlementSaveData.customs`). They move the working day's end (`ResidentRoutine.HoursOf` customHours), spirits
    (`ResidentSpirits` reasons), breakfasts (`ResidentMeals.DailyHunger`), comfort (`HavenReadiness.Comfort`) and work speed
    (`HomeLife.WorkBonus`). An alert while one is owed; the Ready card lists them. The homecoming "keep one of three asks" was left
    out: the requests board already posts several asks to answer as one likes, and a pick would add a decision, not remove one.
  - *The keeper's log* (`HavenLog`, `KeeperLogCard`, L): buildings raised, inspired mornings, hungry breakfasts, dark torches, wishes
    met, forays' news, the builders' work away; newest first, 40 kept, not saved; a line clicked flies there.
  - Tests: `HavenCustomsTests` (earned per rank, every custom a trade with a known icon, the offer turns, saved, breakfasts and spirits
    moved, the log's order and cap). Probed in Play: the customs card, the log, the light overlay at night, the 17-order bar (64 wide).
  - The review's fixes: `ResidentSpirits.StepsOf` (the cache work speed and the view read) counts customs too (`PeopleTests`' parity
    test has a custom now); idle/stalled readouts use each person's working hours with the customs; the light overlay skips torches on
    scaffolds and ruins and reds a torch only once it is dark enough for it (`TorchFuel.CanBurn`, `WantsLight`); the customs card
    settles by id. Balance: Long Days +1 hour (was 2), Early Hearths "work a tenth faster" for an hour less (its +6 comfort was already
    at Rested Full Comfort by Hamlet), and customs that move breakfasts aren't offered before the Kitchen. Left: a guest's own Haven
    reads the host's customs for work speed while visiting, and the log skips lines while visiting.
  - Co-op leftovers closed: work speed reads the customs of the Haven the person lives in (`HavenCustoms.HavenOf`), and the log keeps
    one's own Haven's lines while visiting (`HavenLog.Note(ownHaven: true)`: dawns, forays, customs; without a place).
- **Their kit as a window (`PeopleKitWindow`, 2026-11-30; the user: kit given in talk, "give sword to X", was clumsy).** Laid out as
  party games do it well: the fighters down the left (switched without closing, as Baldur's Gate 3 and Bannerlord), the chosen one in
  the middle (how they fight, their weapon and body piece as big slots with wear and how long until a piece is theirs by name, their
  blow against their kind's own and the kit's gear score), and on the right only what suits them, from the bag and (at home) the
  chests, best first, three rows each. Click or drag a piece onto them to give it; right-click a slot or drag it back to take it; a
  click on a slot shows only what fits it (Dragon Age); "Give the best" and "Take all back" (`CompanionKit.GiveBest`, `Score`,
  `Best`); a stack from the bag window can be dragged in (`ItemDrag`). The item tooltip's arrows compare with what they carry in
  that hand (`ItemTooltipView.ComparedTo`). In a friend's Haven it only shows. Opened from talk ("Your kit"; the by-name giving there
  stays) and the resident's page ("Their kit"; the page's four per-hand buttons became Give the best and Take all back). Not yet:
  an entry from the raid window's companion row. Tests: `PeopleTests.GiveTheBest_...`. Probed in Play on the user's save copy.
  - The review's fixes: a stack dragged in from another window is taken only from the bag or the chests (from the player's own gear
    slot their old piece went back into that slot, past its rules); the right side is a drop zone (`UIDropZone`), so a hand dragged
    back always lands; an offer remembers its item and is refused (and read again) when its slot changed since; the tooltip and its
    comparison go after every change; one stash rule (`Place.StashUsable`); one gone on a foray drops out; the people column reads
    everyone's kit; Give the best greys when nothing is better and says what was taken up; left-button drags only; "Their page" goes
    back to the resident's page; seven people rows (more are reached from their pages). The test covers the swap (the old piece goes
    back where the better came from) and a broken piece.
  - From the raid window too: the companion row's Kit opens it over the raid window (the plan stays; closed, the companion's line is
    read again). Kit broken or nearly worn through (`CompanionKit.Warning`, under `WornBelow` 25%) is said first in that line (red when
    broken), as a Keeper alert (clicked, their kit opens) and in the kit window beside the hand. `PeopleTests.KitWarning_...`.
    Review fixes: Escape closes the kit window alone (its own back handler above the windows', so the raid plan isn't ended), Enter
    stays off while it is open over the raid window, the companion line sizes down to fit and spirits are in its hover too, the kit
    alert opens its window only on a click (a pad's bumpers stepping through it would have held the view's input), flies to the portal
    when the person isn't in the scene, and is Danger when broken.
- **Light, not RimWorld (the user, 2026-11-30).** Everything here is optional: untouched, the Haven works as before. Keep later steps
  light (picks per rank or homecoming, readouts), never per-person grids.

### The last must-haves of the UX study (2026-12-01, Docs/KeepersViewUX_2026-11-30.md steps 2, 5, 6, 8)

- **Everything a target.** `KeeperPicker.Owner` also finds horses, carts (`Haulable`), bodies and caches to loot (`ILootSource`), boundary
  stones and resource nodes the woodcutters and masons don't work (`IsPlantOrOther`: wild plants, brambles, ore past their pick; trees and
  rocks they take stay ground targets). Guard posts are targets of their own (`KeeperTarget.OfPost`, found first at a ground point), removed
  one at a time (`SettlementState.RemovePost`). Facts: `KeeperHud.HorseFact`, `CartFact`, the node's tool, the stone's `LandWords`, what a
  body holds; the notice board's card lists its asks (`BoardFact`). Commands: Follow (horses, carts: `KeeperView.FollowThing`), Lands on a
  stone (`HavenWindow.OpenAtLands`), Remove on a post.
- **Picks as portraits.** A `KeeperAction` with `Choices` is a pick: the selection card shows a row of `KitPictureCard`s over it (loved work
  rimmed bright, what they do now on hover); the pad's radial turns to a page of them. Assign…/Swap… on a workplace
  (`KeeperActions.WorkerChoices`: love, then level, then idle; Free the place), Job… on a person (`JobChoices`), Who… on a tree, rock,
  scaffold or repair (`SendChoices`: the trade first, then the free). Pause/Resume on a person (the `resident.pause` decision). The card
  takes a second row past eight buttons.
- **Boxes.** Fell and Quarry take a drag: a box-shaped ring square to the view (`RingOrder.Box`, `HalfWidth`/`HalfDepth`/`Yaw`, `Contains`
  the box, `Radius` the circle round it for the lookups, `Overlaps` by the separating axis test; saved as `RingSaveData.halfWidth/
  halfDepth/yaw`), drawn on the ground as it is dragged with a live count; Shift-drag clears rings in a box. RingWork's lookups keep only
  what `Contains` holds, so round rings work as before. Clear Area (6, `Keeper/ClearArea`): a drag takes away the rings, marks and posts in
  the box, a click the one under it. Mark's filter (trees and rocks, only trees, only rocks: `KeeperView.MarkFilter`) on three buttons over
  the bar's right end, or the pad's radial in Mark.
- **The pad.** RT (`Keeper/Context`): a tap gives the default command on what the reticle holds (in Mark, marks); held, a radial of its
  commands (`CommandWheel.OpenEntries`, chosen as RT is let go; picks open a page). LT (`Keeper/Box`): held in Mark, a ring tool or Clear
  Area, the view panned to stretch a box on the ground. On a pad the pointer's ray is the screen's middle (`KeeperView.TryPointer`).
- **Small comforts.** The wheel zooms in toward the ground under the pointer. The People overlay (V) puts a chip over anyone idle or
  stalled at work, in low spirits or inspired (`KeeperHud.PersonMark`). The hurt-buildings alert selects the worst one (its card's Repair).
- Tests: `KeeperActionsTests` (posts), `RingWorkTests` (boxes, saved), `KeeperViewTests` (RT, LT, 6).

### Tilt-shift and the strategic step (2026-12-01)

The user: "subtle tilt-shift depth of field tied to zoom ... a strategic map step past ~50 m zoom".
- **`KeeperLook`** (owned by KeeperView, fed the camera's overview weight and the distance each frame).
- **Tilt-shift.** A global Volume (priority 45) with URP's Gaussian depth of field. The far blur starts at the depth of screen row
  Tilt From (0.6) and is softest at the top edge. `DepthAtRow` works those depths out from the camera's tilt and lens: fixed depth
  shares were "barely noticeable" on a steep view. The radius is 1.2, 20% under URP's most, as the user asked.
- **The lines stay sharp.** KeeperRings draws on layer 30 (`KeeperLook.LineLayer`). While the blur is up, an overlay camera stacked
  on the main one draws that layer with no post-processing, and the main camera leaves it out. URP applies post per camera, so the
  overlay's lines come after the blur. The chips are screen UI. Not under TAA or an upscaler that resolves over frames (STP below
  100%, DLSS, FSR 2-4, `GraphicsOptions.OwnAntiAliasing`): URP gives a stacked camera no jitter, so there is no stack and the lines
  soften with the far band.
- **Option.** GameOptions › Keeper's View Depth of Field, on by default.
- **Measured** in a dev build at 1080p over the user's 161-building Haven: about 1 ms CPU, mostly the overlay camera, and about 0.1 ms
  GPU. Use the `-sh-benchmark keeper` mode.
- **The strategic step.** The rig's zoom runs 0-1 over the usual range (18-50 m), then 1-2 up to Strategic Distance (100 m), steeper
  to Pitch Strategic. Helpers: `KeeperCameraRig.DistanceAt/PitchAt/ZoomFor`, `SetDistanceNow`.
- **Map detail.** Past Strategic From (55 m, ±2 m so it doesn't flicker) the view's camera draws no shadows (its own camera data),
  the terrains no grass, and the trees at Strategic Tree LOD. All of it is put back on the way down or on close; the pipeline asset
  is never touched.
- **Map chips.** Workplaces, homes and chests show as icons (`KeeperHud.MapIcon`; no walls, gates, paths or decorations).
  Neighbours of a kind share one icon with "×N", and an icon that would cover another kind's is left out. Every chip over the
  ground grows by Strategic Chip Scale.
- **Heights measured.** As shipped: 65 m 8.7 ms, 80 m 8.4 ms, 100 m 8.9 ms, under the 30 m view. Full detail at those heights cost
  0.2-0.5 ms more, so the cap stays at 100 m.
- Tests: `KeeperViewTests` (the rig's map range, the tilt band).
- **More on the map (2026-12-01, the user's picks).**
  - *Lands.* `KeeperLands` paints them on the ground at the map step: one DecalProjector over the bounds, with a copy of
    KeeperViewSettings › Lands Decal (Site Ring.mat, so the Decal shader is in the build). Its 256-pixel picture comes from
    `Territory.RegionAt`: Secure green, Held gold, Slipping amber, home and the wild left clear. Edges are drawn, then blurred
    premultiplied so the region grid's steps soften. It is redrawn as standings change.
  - *Tiding pins.* `SettlementState.TidingPins`, shown for 8 days.
  - *Corruption-night lane.* The foretold night's way in is drawn from its side to the portal.
  - *Map key.* Z or the right stick's click (`Keeper/Map`), plus a Map button in the Views group.
- **The view re-opens where it was left** (static focus, zoom and turn, the session through; `KeeperView.ForgetGame` on a new game).

### Tidings (2026-12-01, Docs/HavenTidings_2026-12-01.md)

Small things from the tales and the Haven's own troubles, now and then (the user: "an event system, based on norwegian fairy tales ...
kinda like Rimworld ... small negative or positive effects").
- **Data.** `HavenTidingDefinition` (told line, icon, tone, trigger, hours, earliest day, cooldown or once, needs a building, goods, a crop
  or people; effects; answers with a cost), listed in `Resources/HavenTidingSettings` (Day Chance, Gap Days, day and night hours, Answer
  Hours, Night Takes). 26 in `Data/Settlement/Tidings`.
- **Drawn.** `HavenTidings.DayBrings` from the day alone (a load changes nothing), never the day after one; `HavenTidingsDirector` (on the
  portal) brings it at its hour in one's own Haven, not in a breach's fight or a cinematic, once the Keeper's view's quest has started.
  Corruption nights bring their own (`Trigger`: let through, Taken by the Night; beaten, What the Band Dropped).
- **Effects** (`HavenTidings.Apply`, all small): goods in or out of the chests, the night's taking (Night Takes only, a share, at most Most
  Each, kept in `SettlementState.TakenByNight`), spirits for all or one (a feeling `tiding:id` or `tiding:id#answer`, read by
  `ResidentSpirits` in both ReasonsOf and StepsOf), everyone's work speed (`TidingWorkNow`, read by `HomeLife.WorkBonus`), blight, a
  building knocked about, a rumour for the next raid (`TakeTidingRumours` at launch), fields watered or dried.
- **Asking.** One that asks waits (`TidingWaiting`): an alert opens `KeeperTidingCard`, answered through the `haven.tiding` decision;
  unanswered past Answer Hours its first, free answer is given by itself.
- **The raid side.** The rumour `TakenByNight` (`RaidRumourDefinition.takenByNight`) stands `WhatTheNightTook` at the gathering place;
  `ReturnTakenOutcome` shows the goods in the loot window and clears them.
- Saved: `SettlementSaveData.tidingDays/tidingWaiting/tidingWaitingSince/lastTidingDay/tidingRumours/tidingWork/tidingWorkUntil/takenByNight`.
  Tests: `HavenTidingsTests`.

### Fields (phase 5, 2026-11-22)

Palworld's plots (sow, water, grow, harvest, haul) on the Farm Plot's queue, so the fields keep growing during raids:
- **Sow.** A crop is still a recipe paid with its seed: the player queues it, or the Farmer's work orders sow from the chests
  (fetched on foot like any worker's supplies).
- **Water.** `StationQueue.Water` (saved): seconds of growing left; it drains only while something grows. Watered, a crop grows at
  its pace (with the Farmer at it, faster); dry, at `FarmSettings` › Dry Speed (50%), never dead. One watering lasts about a raid
  (Watered Seconds, 1200), and nothing is drunk while a harvest waits with no room. Water comes from rain at home
  (`Fields.Rain`, from `SettlementSystem` every 5 s), from the player using the plot with a filled Waterskin once it runs low
  (`CraftingStation` waters it on use, half a skin, sown or not, so a crop sown after starts wet; no extra button), or from the Farmer: once a growing plot round theirs runs low they walk to the
  nearest water (`WaterSource.Nearest`, within Water Reach) and back, and every growing plot within Tend Reach is watered
  (`ResidentLife` › Trip.ToWater). Away, a Farmer at home (not the one along) keeps them watered (`Fields.WorkAway`).
- **Grow and harvest.** The plot shows it (`FarmPlotLook`): a bare bed with nothing sown, the crop rising from a sprout to full,
  full while the harvest waits, the soil darker while watered. The harvest waits in the output; the Farmer takes it to the chests on
  their trips within what they carry. In the view, a dry plot is marked "Dry" and a ready one "N ready"; its window says how long
  the water lasts. Fields saved before water start watered (`StationSaveData.water` reads -1 when missing). In co-op only wet or
  dry is compared for the host's settlement (`HavenSync.CollectSettlement`), as progress is, so a growing crop sends nothing.

### People (phase 6, 2026-11-22)

- **Wishes met.** What someone likes in a home (`HomeLifeSettings` › Likings) is their wish: the view's tag shows it while unmet
  ("Tor · wishes: A place to sit"; `HomeWishes.WishOf`), and again if a home loses it. The first time their home has it,
  `HomeWishes` (on the portal, a look every 5 s, one at a time) has them say their Liking's Thanks aloud, puts the gift their trade
  makes in the chests (`HomecomingSettings` › Gifts, by job) and marks it (`ResidentRecord.WishMet`, saved). A save from before
  wishes marks those already content quietly, once (`SettlementState.WishesSeeded`). Positive only.
- **The raid, in passing.** Once per homecoming, after the older news (grief, a boss, a new face), `ResidentNpc.News` says a word
  about the raid just come home from (`Homecoming.LastOutcome`, `LastAlong`), once each per raid (`FirstWordOnTheRaid`): to a
  player who came home beaten or out of time, from the one who went along, or about what the player carries that their work uses
  (`HomecomingSettings` › Fell, Along, Brought Lines).
- **Badges in the view.** The tag gives a person's rank before their job ("Journeyman Carpenter", `SettlementSettings` › Worker
  Ranks) and a house who lives in it.
- Orders are opened person by person through the jobs that do them (builders: Carpenter and Mason; rings: the Carpenter; water:
  the Farmer). Companion signatures wait for the playtest, as decided on 2026-11-13. Tests: `HomeWishesTests`.

### Defence by the people (phase 7, 2026-11-22)

- **Posts.** In the Keeper's view, "Set a guard post" (`KeeperView.BeginPost`; red marks on the ground) adds a post to the
  settlement (`SettlementState.Posts`, saved), in the order guards take them, on walkable ground inside the Haven's lands, one for
  each guard who may stand; "Clear the posts" removes them. On a corruption night only the posts on its side are taken
  (`GuardPosts.PostsFor`, within Night Post Side of its bearing).
- **Who stands.** Those whose job keeps guard (`JobDefinition` › Defends As: the Warden and the Hunter) turn out in a ward breach
  and now on a corruption night too, from its warning until its band is gone (`GuardPosts.CalledOut`; `DefenceSettings` ›
  Corruption Nights). As many as the defences allow (`GuardPosts.Cap`: Base Posts 2, and one more for each tier of each standing
  Watch Post, at most 8), in the order they live in the Haven; the rest shelter as before. Each stands at their post, else as before
  (up on the Watch Post, or a ring round the portal), or on a corruption night toward the side it comes from (`TowardTheNight`).
  Guards get up by themselves, so nobody dies.
- **The Watch Post archer** shoots on a corruption night at its band (not prowlers or game), as in a breach. A guard talking with
  the player finishes first.
- Tests: `GuardPostsTests`.

### The rest of the plan (phase 8, 2026-11-22)

- **Quarry rings.** A ring is a `RingKind`: Fell (as phase 4) or Quarry ("Quarry a ring of stone" in the view; pale lines). A mason
  (`WorkerSettings` › Quarriers: the Mason) breaks the rocks in it that a pickaxe of Quarry Pick Tier gathers (`RingWork.Quarries`:
  scene `ResourceNode`s, found through `ResourceNode.Active`; not a painted rock's stand-in, which isn't saved when gathered), their
  yield and burst into the chests (`RingWork.Stone`), carried to the nearest chest for Strength. A ring with rocks that grow back
  (Grey Stone) stays a quarry for good (`RingWork.Regrows`, `IsDone`); one of boulders is done when they are gone. Away: Away Quarry
  Share of the time, Away Rock Yield a rock. `RingTarget` is a tree or a rock; claims for both; `ResidentLife` works either. Rings of
  a kind never overlap; at most Most Rings of each. Ring workers away now skip time with a scaffold waiting (as at home). Saved:
  `RingSaveData.kind` (older saves: felling).
- **Parties to the held lands** (`LandParties`, `TerritorySettings` › Parties; Docs/Territory.md "Not yet"): in the Lands tab, "Send
  Gunnar hunting" (the Hunter), fishing (the Fisher) or scouting (the Tracker) to a held land, one land a kind (`SettlementState`
  › Parties, saved). On every raid of Party Min Seconds or more the first holder of the job (not the one along, not paused) goes:
  hunting and fishing bring a rolled yield to the chests (the range shown first, Party Rank Bonus more a rank) and that turn's wear
  on the land is Party Wear Share of it; scouting adds Scout Warning Turns when the forest gathers against the land. Settled in
  `Territory.Turn(false, raidSeconds)`, told on coming home. Meanwhile their station isn't worked (`StationQueue.PartyAbsentAt`,
  `WorkerProduction`): a party costs a station's raid. Never a raise in hold; nobody is hurt.
- **The horn** (`HavenHorn`, `DefenceSettings` › Horn Keeper (Sigrid), Seconds, Sound): "Sound the horn" in the view, once Sigrid
  lives here. For Horn Seconds the guards are called out (`GuardPosts.CalledOut`, to their posts, capped as ever) and everyone else
  shelters at the portal (`ResidentLife.InDanger`; those asleep indoors stay in); sounding it again stands them down. Not saved.
- **An empty house** (`EmptyHouses`): someone lost on a raid keeps their house (`FallenRecord.Home`, saved): `HavenHomes` gives
  their bed to nobody else, the house's torches stay out while nobody else lives there (`NightFlame`), the view's tag says
  "Tor's, empty · lost in Misty Woods", and found again (`FindAgain`) the house is theirs.
- **Small scenes** (`SmallScenes` on the portal, `SmallSceneSettings`: nine written pairs): now and then, in free time at the fire,
  two who are both content with their homes meet by a fire or the water and laugh, sing or tell a story. Heard when the player is
  within Hear Reach, or by clicking its mark over them in the view (`KeeperHud.ShowScene`); its lines are barks in turn. Run to its
  end, everyone within Cheer Reach is a little quicker at work for Cheer Seconds (`SmallScenes.CheerOf`: Cheer Speed of a worker's
  own speed at a bench, and on a builder's rate). One at a time, each once a day, nothing saved.
- **Crop looks** (`FarmSettings` › Crop Looks): barley, flax, healing herb, cloudberries and chanterelles grow their wild plant's
  model (Art/Gathering, model-only LOD prefabs) in the bed's 15 places (`FarmPlotLook`); turnips and the rest keep the plot's own.
  Looked at in Play (barley 0.85, flax 0.8 read as full fields when grown).
- **Breach lanes in the view**: while a ward breach is coming or under way its lanes' roads are drawn on the ground
  (`KeeperRings.ShowRoads`), so posts can be set on them.
- **The HUD, reworked (2026-11-22, the user: "boring, big buttons on a screen ... look at how other games lay out their hud, like
  gord")**, in the Hearthline kit: `KeeperStores` (top left: rank and renown, day and hour, the stores in KeeperViewSettings ›
  Stores as pictures and counts), `KeeperAlerts` (under it: a breach or corruption night coming, the horn, dry fields, work ready, a
  plan waiting, a scene, a wish; clicked, the view flies there: `KeeperView.LookAt`), `KeeperPeople` (down the right, Gord's column:
  portrait, name, rank and work, an icon for what they are about, a heart for a wish; clicked, the view follows them:
  `FollowPerson`), `KeeperCommandBar` (along the bottom: Work / Defence / Haven groups of icon buttons with a word under each, lit
  while under way, grey with the reason on hover, counts in the corner; the build menu and the Haven window from here too),
  `KeeperTip` (the sentences, on hover), chips over buildings and a scene's mark in a world layer under the panels, the view's name
  carved in the display face for a moment as it opens. New kit icons: Horn, Flag, Return, Cross (Tools/UI/hearthline_kit_art.py; the
  four PNGs added to UIStyle by hand, not by the retired installer: the inline atlas wasn't rebuilt). Tests: `KeeperHudTests`;
  overlap audit clean.
- **The known gaps, closed (2026-11-22):** on a controller the HUD is reached with Keeper › Command (the d-pad's left and right walk
  the bar's orders, lit with their words; A gives the lit one, Back lets go), Person (up and down: the view follows each in turn) and
  Alert (the bumpers: the view flies to each), pad-only, so the keyboard is as it was (`KeeperViewTests`); a small scene's cheer is
  kept apart on the queue (`StationQueue.WorkerCheer`) and cleared while away, so it is no longer carried through a raid; Horn, Flag,
  Return and Cross are in the inline icon atlas too (the installer's inline step alone, with a new atlas: names, so every old icon
  holds); painted rocks are remembered (`TerrainNodeHarvesting`: one gathered and walked away from, or broken by a mason with no
  stand-in, is kept gone, saved with the felled trees by `TerrainTreeMemory`; before, a painted boulder came back after a reload), and
  quarry rings break painted Boulders as well as placed ones (`RingTarget.Painted`; `PaintedRockTests`). The small scenes' lines and
  the wishes' thanks are harvested for voicing (DialogueVoices).
- **Phase 8's review fixes:** a small scene's clock starts once both are in their places (dropped after 60 s on the way; by the water
  only within 60 m of the first one), its mark replays it, and its end doesn't send anyone walking while the Haven unloads; the horn
  ends with the scene it was sounded in (a raid); a harvest that finished while away shows its crop (`FarmSettings.LookForHarvest`);
  parties set out only once a raid has run Party Min Seconds (said in the Lands tab) and come home when their land is lost; a lost
  one's house is kept for Keep House Raids raids (SettlementSettings, 10); rocks broken away fall quietly on coming home
  (`ResourceNode.BreakDown(true)`: no sound, burst or bloom; still counted); a quarry can be drawn on an outcrop broken to the ground;
  a destroyed rock's claim is let go; masons quarry only WorkerSettings › Quarried (Boulder, Grey Stone: no ore). Left as is: a
  cheer active when a raid sets out lasts that raid (the stored station speed is refreshed at home).
- Probed in Play (2026-11-22): Hild quarried a 5-rock ring 20 m out (a rock about every 22 s, 4 Grey Stone each, the ring kept for
  its outcrops); the horn called Gunnar to guard and Hild to the portal, and stood them down; Tor and Hild's scene placed, heard and
  cheered; a hunting party brought Boar Meat home; a Hut kept dark for Tor and Hild while lost and lit again once found. Tests:
  `RingWorkTests`, `LandPartiesTests`, `EmptyHousesTests`, `SmallScenesTests`, `FarmingTests`. Not built: patrols (cut, the user may
  want them later) and companion signatures (after the playtest, as decided 2026-11-13).

### Playtest fixes and the economy answers (2026-11-22)

- **Work kept, shown kept.** `Interactable.ShownProgress` (cleared on End) lets the hammering bar show `Construction.Share`, so a
  scaffold started again carries on visibly (the work was always kept; the bar restarted at 0). `Interactable.Elapsed` replaces
  Progress × Duration in Construction's shortened bar.
- **Helpers at scaffolds.** `ResidentBuilders.Helps`/`ShareOf`: anyone at home and not paused who isn't a builder lends a hand at
  HomeLifeSettings › Helper Share of a builder's pace once their own bench and ring have nothing for them (`ResidentLife.ScaffoldToBuild`),
  and while the player is away (`WorkAway`, with `FreeToHelp`).
- **Tap or hold.** `IInteractionHold` (on an Interactable's object): `PlayerInteractor` waits on the press, a release before HoldSeconds
  (0.35 s) runs the tap, a hold runs `Held`. The tamed horse: tap its menu, hold to ride; the prompt shows "Hold [E] Ride".
- **Riding camera.** `PlayerCameraController.SetSteadyAnchor` (PlayerRiding sets the horse): the focus follows the horse's body and the
  rider's place on it smoothed (`FollowPoint`, PlayerCameraSettings › Riding Steady Time); the lead along the horse's facing is Gallop
  Lead / Canter Lead.
- **Horse sleep.** `Horse.controller`: Sleeping (H_Sleep_Start, the lie-down) → Sleep Loop → Sleep End → Move; `HorseMotion` holds
  sleep through a shuffle and doesn't fidget asleep.
- **Runtime thriftier recipes.** `BuildingModuleDefinition` › One Fewer: `RecipeVariants.ThriftierOf` makes a copy of each recipe at the
  module's stations that needs two or more of a listed item (`RecipeDefinition.MakeThriftierCopy`, `IsThriftierCopy`), id
  "<recipe>+<module>" (`ContentDatabase.FindRecipe` makes it again on load); `StationCrafting.KnownRecipesFor` shows it in place;
  `PlayerCrafting.IsKnown` knows it as its recipe. The Herb Rack: Healing Herb and Chanterelle. Healing that comes partly at once:
  `ItemDefinition` Heal At Once, Heal Seconds (`PlayerEating`; the Mending Draught 30 + 40 over 10 s).
- **Meals.** `ResidentMeals` (+ `HavenDawn.Pass`, which both dawn paths call): once HomeLifeSettings › Meals From stands, each dawn
  every resident eats Daily Hunger from the chests, cooked and prepared food first, then raw, never above Most Meal Tier nor the
  Uneaten (raw meat and fish). Well fed (cooked only) / fed / hungry is `ResidentRecord.Meal` (saved), counted in `HomeLife.WorkBonus`.
- **Limits and caps.** `BuildingDefinition` › Limit By Rank (`BuildingUnlocks.HasRoom`, in IsOpen and Missing): the Farm Plot
  2/3/4/6/8. `TreeChoppingSettings` › Home Max Wood Tier: off a raid, logs no better than Hardwood (`ChoppableTree.Roll`).
- **Forays** (`Forays`, `ForaySettings`, `ForayRecord`; Docs/Territory.md): residents raiding on their own from the Lands tab.
  `ResidentRecord.IsAway` (rebuilt by `SettlementState.SetForay`, not saved itself) is part of `WorkPaused`; `PausedByPlayer` is the
  player's own pause (toggles, save). `ResidentSpawner` hides the away. **Who is out** is asked in one place: `ResidentsOut.Now`
  (stations, builders and helpers away, rings away); `LandParties.Leads`/`WhoGoes` and `Outposts.Candidate` keep one standing order
  each; `Outposts.IsOut` only for a working outpost. `HomeLife.HomeBonus` is the home's own share of `WorkBonus` (meals, bruises
  added). The home wood cap is the caller's (`ChoppableTree.Roll` with `maxTier`; the player's chop asks `Place.OnRaid`).
- **Outposts** (`Outposts`, Docs/Territory.md). **Measurement**: `PlaytestLog` CameHome, Eaten, HomeStay, Stock, RaidNodes rows
  (`PlaytestLogger.TrackHome`). The rule "home makes plain, raids make tier" is `EconomyRulesTests`.

## Going along, set-pieces and bosses

**Raid companions (GDD §8.4, §15.5).** `ResidentDefinition` › Raid Companion says how someone fights; the raid planner offers everyone who has one and lives in the Haven, one per raid (`RaidLauncher.CanGoAlong`, `RaidSession.Companion`). `RaidDirector.BringCompanion` spawns them beside the player from `SettlementSettings` › Raid Companion Prefab with their own model (`Companion.SpawnAs`), scaled by the raid's multipliers the other way round: enemy power makes them tougher and enemy health makes them hit harder, so they stay as much help at any tier. On a raid they don't get up by themselves: `CompanionDefinition` › Bleed Out Seconds (45) to help them up, or they are gone. Down when the raid ends counts the same, because nobody went back. Alive but elsewhere, they find their own way home. `SettlementState.LoseResident` takes them off the list: raids don't seek them as a new face (`HasResident`). A `FallenCairn` goes up near the portal for as long as they are out there, `ResidentNpc` speaks of it for `GriefRaids` raids, and their job goes on `VacantJobs`, open to anyone (`JobsOpenTo`), so a loss never blocks crafting (GDD §7). A crash brings them back, like everything else in a raid that never came home.

**The lost are found again (GDD §8.4).** Found, they come home with the player who gets out, alive and still following, however far behind, as a rescued traveller does (the user, 2026-11-16; `RaidCompanions.SettleTheLost`). Nobody dies for good. `RaidRumourDefinition` › Seeks Lost (`Data/Raids/Rumours/TheLost`, urgent, in every raid's pool) comes up while `SettlementState.LostToFind` has someone, longest lost first, and its event stands them at its site: `StandTheLostOutcome` → `RaidDirector.StandLostAt` spawns them as a `Companion`, `StandLost` (waiting, untouchable, not on the minimap). The choice (`LeadTheLostOutcome`) sets them following. `RaidDirector.SettleTheLost` brings them home only if the player extracts with them alive, up and within `Found Comes Home Within`, because they don't know the way; otherwise nothing changes and the rumour comes up again. `FindAgain` makes a new `ResidentRecord`: no bond, no job, `IsStranger` for their first words (`Stranger Lines`). What the forest took is kept, not lost: `ResidentRecord.Remembers` collects what happens, `LoseResident` moves it to `FallenRecord.Forgotten` (`CompanionBond.WhatIsForgotten`, biggest last), and one comes back every `Memory Returns Every` raids together, said once in `ResidentNpc.Remembered` (`ResidentDefinition` › Returning Lines, else `SettlementSettings`), the last with `All Back Line`. The words and the rumour: `AgentScripts/BuildCompanionAmnesia.cs`.

**Bonds.** Raids together make a rank (`CompanionBond`, `SettlementSettings` › Bond Ranks: Trusted at 3, Sworn at 8) that adds to their health and damage on a raid. Each raid leaves one memory, the biggest thing that happened (`Remember`), which they bring up once when next spoken to: their own line from `ResidentDefinition` › Memory Lines, else the general one. A bond rank reached, whatever raised it, owes its own line once a person (`PeopleBond.TakeRankLine`, deed `rankline:<rank>`: 1 owed, 2 said, kept through the forest): Memory Lines › Rose In Rank › Lines 0 at Trusted, 1 at Sworn (the rank picks, `CompanionBond.RankLineFor`), else the general line; said at the next talk before any raid memory (`ResidentNpc.Remembered`); on load (`SettleRankLinesOnLoad`) an old save's waiting Rose In Rank memory becomes the held rank's owed line, and ranks it already reached (held, or their pick owed, at home or in the forest) count as said (`CountReachedRankLinesSaid`); `PeopleSettings` › Rank Line Each Rank off keeps the old raid-only way. `ResidentRecord` keeps Raids Along, Kills Along and Times Helped Up, saved, and a cairn says how long they were at the player's side.

**What the boss changes.** `BossDefinition` also holds its waking (`Wake Seconds`, sound, a title card from `BossBar`, untouchable and harmless meanwhile), its `Music`, played through `SceneAudio.PlayEventMusic` until it falls, its `Trophy` and `Home Lines`. `RaidDefinition` › Unlocked By opens a locked raid once that boss is beaten. Troll Valley is `AgentScripts/BuildBossTurningPoint.cs`: the Misty Woods scene with its own Layout Rules (steeper, thinner forest), creatures, tiers from II and rumours. It has no art of its own yet.

**Large raids.** Raid Definition › Large Raid: width (2), extra seconds (750) and Extra Exits, by name: `RaidMapGenerator.AddExits` copies the raid's own (`ExtractionPoint.CopyAs`: its hours and cost, no alarm, never a quest's) and `SpreadOver` keeps every exit as far apart as the sites allow, with West and East still at the ends. The planner offers Normal or Large on any raid with generated maps; `RaidSession.IsLarge` carries it. `RaidMap` grows a runtime copy of the terrain at the same detail per metre (`GrowTerrain`), moves the walls (`FitBoundary`), and works from `RaidLayoutRules.ScaledBy` and `RaidMapDefinition.ScaledBy`, copies that never touch the assets: four times the clearings and sites, rumour sites and rumours only doubled. `SpawnRules.AreaScale` multiplies spawn lists, except Escalations, which come where the player is. Stages and exits count seconds left, so more time is only more calm first. Anything that reads the terrain's size before `RaidMap.Setup` has to be told: `ExplorationMap.Refit`. **One long `NavMesh.CalculatePath` on a large map runs out of nodes and reports a partial path even where the way is open**, so ask in hops: `RaidMapGenerator.RoomsReached` walks the plan's trails. Measured in the Editor: 4.7 s to load a normal raid at 90 fps, 10.7 s for a large one at 87 to 90 fps, with 533 resource nodes and 93 creatures, 31 awake.

**Rumours point roughly.** The HUD gives a rumour's place and a rough way (`RumourWay`: "at the Old Barrow, far off, south-east"), and its beacon stays out until 40 m off (`RaidEventSite.HideBeaconBeyond`). Exits and random events still say metres. **Foretelling:** `BuildingLevel` › Foretold Events (Watch Post upgrades) names that many of a raid's events in the briefing (`RaidForecast`, from the seed), and `RaidEventDirector` draws those first so it comes true.

**Raid callings (2026-12-04, Docs/RaidCompanionsResearch_2026-12-04.md, the user's "as recommended").** Who goes along is a choice of role,
not of percentage. Code in `Companions/Callings`, data in `Data/Companions` (styles), `Data/Companions/Callings` and `.../Signatures`, numbers in
`Resources/CompanionCallingSettings` (Systems Editor › People). Tests: `CompanionCallingsTests`.
- **Styles** are `CompanionDefinition`s (`ResidentDefinition` › Raid Companion): Shield (Draws Attention: a struck foe turns on them,
  `MonsterAI.Taunt`), Blade (Flanks: round a foe that is on the player, `Companion.Flanking`), Heavy (warhammer, `CompanionHeavyStrike` at 2.5x
  poise), Bow (the Archer), Support (Stays Back: following works as Defend). Health Share on the style goes into `CompanionPeople.Apply`.
  Fighter and the Archer stay for the prologue and the guards (`JobDefinition` › Defends As).
- **A calling** (`CompanionCalling`, `ResidentDefinition` › Raid Calling) is a knack, a signature, two two-way picks and a stand. Taken up by
  `Companion.TakeUpCalling` from `CompanionPeople.Apply` on a raid (not in a breach), worked by `CompanionSignatureCaster` (plain C#, ticked
  by the Companion; released at the raid's end, on Disable and when lost).
- **Knack** (`CompanionKnack`): stats on the player's sheet while the companion is up and within Knack Reach (`KeepKnack`, its own
  `LeaseKey`), and one `KnackKind` with a reader of its own, asked through `CompanionKnacks.Sum/Working/Left`: Weapon Care `ArmourWear`, Cart
  Load `PlayerTransport`, Skinning `LootOnDeath.Skin`, Tracks `MinimapHud.ReadCreatures`, Hold Exit `ExtractionPoint` (hold tick). A new kind
  needs its reader.
- **Signature** (`CompanionSignature`, its `SignatureAction`: Blow, Shot, Curse, Heal, Guard, Taunt, Rally, Reveal): from the first raid
  along (the improvements of 2026-12-04; Trusted's pick shapes it).
  Called with `GameInput.CallCompanion` (Q; rebindable), on a pad both bumpers pressed together (`PadChord`: within 0.15 s; the bumpers'
  own taps and holds are swallowed through `PlayerInputHandler.PadBusy` until both are up), or the Alt/LB wheel (`CommandWheel.AddCalls`), and by itself when its
  `SignatureTrigger` is met (`ItsMoment`; Settings › Fires By Itself). Borrows a player skill's look (`SkillFx.Release`) and attack. Timed
  buffs share one `LeaseKey` per caster and refresh rather than stack; Self Guard (signature + pick) is the companion's own resistance while
  it lasts (a taunt mustn't simply kill them). Reveal is static (`CompanionSignatureCaster.Reveals`, read by the minimap).
  `MonsterAI.Taunt` (a grudge without the one-at-a-time rule): a shield's blows never hold a boss or an elite, any taunt holds a boss
  3 s at most, and a guest's copy of a creature is never taunted (the host's fights). The knack is kept every frame (`Update`), so it
  leaves the player while the companion is down.
- **Picks** are deeds on the record ("calling:trusted"/"calling:sworn" = 1 or 2), so the forest keeps them: `CompanionCallings.Effects` counts
  the Trusted pick (changes to the signature) only while Trusted, the Sworn pick (how they fight) always. Made in talk
  (`ResidentNpc.AddCallingPicks`) or on the Talents tab's two pick buttons when no passion waits. Their kinds' readers: the caster (Signature*),
  `CompanionPeople.Apply` (Damage, Dodge, Attack Speed, Reach, Clear Shot, Hits Lay Status), `Companion.OnKnockedDown` (Gets Up Once), lore.
- **Stand**: `IsOathbound` = deed "calling:oath" (`QuestDefinition` › Reward Oath → `CompanionCallings.Swear`) and the bond at Oath Bond;
  `KeepOath` (on swearing, each `PeopleBond.Grow` and talking to them) tells it once and gives the calling's Heirloom through `ItemDelivery`, at home only. Once a raid,
  holding the companion key (on a pad both bumpers, `PadChord`). Ingrid, Eirik and Runa have one.
- **Their own quests** (2026-12-05, the research doc's §8): The Warden's Oath (Eirik), What the Mist Takes (Ingrid), The Man in Grey (Runa),
  side offers in talk (`ResidentDefinition` › Side Quests) handed in to them, each Reward Oath. `QuestDefinition` › Bond With / Bond At
  Least (8, Sworn) holds the offer back: `QuestLog.PrerequisitesMet` asks `QuestLog.BondMet` (`HavenPeople.RecordOf`). Each is an urgent
  rumour while the quest is under way (Misty Woods' Sigrun's Barrow and Runa's Marks, the latter only on a dark run; Troll Valley's Moonmoss
  Stone), whose choice needs the person along (`CompanionAlong`): a hold (`DefendOutcome`) that gives the quest's item, or Runa's trail
  (`TrackOutcome`, sign `Runa Mark Sign.prefab`) whose end stands the Grey Man's Camp (`StandEventOutcome`, reusable: an event whose site
  stands where an outcome plays out) with its two choices, each leaving a mark ("calling:runa:grey-alone"/"-stood") for later.
  Ingrid's "home alive" is Complete Raids › Person: `RaidDirector` puts the companion who came home on RaidFinished's Detail. The quest
  audit follows held, tracked, carried and stood outcomes (`IOutcomesOnSuccess` in `QuestReachability.SureOutcomes`). Heirlooms (Warden's
  Clasp, Ingrid's Phial, Raven-feather Ring) are tier-3 jewellery; worn with their person along the signature comes back
  `HeirloomCooldownCut` (20%) sooner (`CompanionCallings.WearsHeirloom` in the caster's `CooldownOf`). Reward Oath swears
  `QuestManager.SwornBy` (Bond With, else Reward Work For). Heirlooms are `ItemDefinition` › Keepsake (`IsKeepsake`, also every Quest item): no thief
  (`MonsterAI.CanLift`) takes one and no trader (`TradeRules`) buys one. On a pad the chord swallows only the bumpers (`PadBusy`), and
  calls only where Q would (not under PadCursor, not paused); `GiveLootOutcome` gives a Quest item whole, never scaled by the raid's loot.
- **After the oath**: `CompanionCallings.OathWords` (Talents tab note, `RaidReport.CompanionOath` in the results' calling words).
  `RaidEventChoice.leavesSiteOpen` walks away without resolving the site; `QuestDefinition.TakesOnTurnIn` must be had to hand in (`QuestManager.MissingHandOver`) and is taken as the quest completes (`TakeHandedOver`, before rewards wait for home).
- **The column over the vitals**: `RaidHudView` stacks At risk and the companion's line at their own height (`LeftLinesHeight`),
  `PlayerConditionsView` stands above them and reports `ColumnTopPixels`, and `MessageFeedView` rests above that when it isn't following the player.
- **Partners, not extra damage** (the improvements of 2026-12-04): a signature's taunt (Hold the Line, Brace: `Taunt(..., opensBack)`)
  makes the foe `IsCalledOut`, which `MonsterAI.IsOpenToBackstab` counts (backstab marker and bonus; never an elite or a boss). A
  foe their own blow staggered (`HurtLately` by them) is called to the player (`CallOpening`, Settings › Opening Lines); the Heavy strike
  is 45 poise so it can. What a knack did is counted (`CompanionKnacks.Credit/CreditOnce` from each reader, `KnackSeconds` for stat knacks)
  and said on the results (`KnackWords` → `RaidReport.CompanionKnack`); skinning also posts "+1 Rough Hide" as it happens.
- **Creature lore** reads ResidentMarks' "kills:&lt;id&gt;" deeds (exact creature id): levels at Lore Kills, Lore Damage through
  `CompanionWeapon.Against`, warning barks (`WarnOfKnown`). Shown on the planner (`RaidPreparationWindow.CallingLine`) and the results
  (`RaidReport.CompanionLore`).
- **Measured**: playtest rows CallingPick, CallingUse (called 1 / by itself 0), CompanionShare (their share of the damage the two dealt,
  downs, calls, knack). F1 › People: bond +8, Oathbound, +10 kills of everything, signature ready.

**Guards.** `JobDefinition` › Defends As: through a ward breach that resident is on guard (`ResidentDefender`, held by `ResidentLife`): they step out and a Companion with their model holds a post, the Watch Post if that is their workplace, else a ring round the portal. A guard gets up by itself, so nobody dies of a breach. The rest shelter. Warden and Hunter do this now.

**Set-pieces (GDD §9.2).** `RaidSetPieceDefinition` is an authored place: a prefab built round a clear middle, the room it needs, the moods it suits, its guards by tier. `RaidLayoutPlanner.PlaceSetPieces` gives one to every rumour site and to a few camps, from its own random stream so it never moves a site, and adds a pocket of level ground. `RaidMapGenerator.PlacePieces` stands them, each direct child on the ground by itself. Guards come out in `RaidDirector.BeginRaid` (`RaidSetPieceSite.BringGuards`), strengthened like any spawn. A rumour can name the place it wants (`RaidRumourDefinition` › Set Piece, `RaidRumourDirector.TakeSpot`); if the map lacks it, it takes what is there. A new place is an asset and a prefab in Layout Rules › Set Pieces: `AgentScripts/BuildSetPieces.cs` makes the first six from the forest kit.

**Bosses (GDD §16.5).** `BossDefinition` holds the name, phases and reward; `BossEncounter` on the prefab moves the fight on as health falls, opens attacks by `MonsterAttack` › From Phase, and shows `BossBar`. Each phase can make it reel, and hit harder. The reward is learned at once and kept even if the player falls before getting home (`SettlementState.MarkBossDefeated`, given once); drops are ordinary drops and have to be carried out. The Heartroot (`AgentScripts/BuildFirstBoss.cs`) is fought only in its encounter since 2026-11-17 (Guardian's Hollow, below). The Woods keep its stump as the find step: `TheHeartroot` rumour is urgent from the third raid until it is beaten and points the HUD at the Guardian's Hollow set-piece (Always There, on the rumour site farthest from the apex), where the choice "Lay your hand on the split" spawns nothing. The quest "The Breathing Hollow" asks to reach its Quest Zone (Quest Target Guardian's Hollow, Count Already Owned) and then get out of the Woods alive (Complete Raids, in order); it is Closed By What Breathes Under the Roots, so saves already on that quest never get it. What Breathes starting opens the encounter. A phase gate has two sides: `SelectAttack` for what it may use and `HoldsGround` for where it stops, or it waits at the range of an attack it hasn't learned.

**Boss encounters (2026-11-17, Docs/BossEncounterResearch_2026-11-17.md, option C).** A second kind of raid: one boss in a small hand-built arena, with no way out but winning or dying. `RaidDefinition` › Encounter (a `BossEncounterDefinition`) makes a raid one, and everything else stays the raid's (launch, saves, crash recovery, results, quests, co-op). The definition holds the boss, Opens When (a `QuestCondition`: `IsLocked` also checks it), the first fight's tier (`DifficultyFor`; rematches at the chosen tier), Rematch Hours (24 in-game hours, since 2026-12-10: `RaidLauncher.CheckRematch` from `CharacterProgress.HoursSinceKill`, counted on `DayNightCycle.HoursAwaySince` (game time at the day's pace, wherever the player is: home, raid or a friend's Haven), saved as the hours since (`StampSaveData.gameHours`; an older save's real hours since each kill are taken as in-game hours, `SaveMapper.EncounterKillsOf`) and begun again on loading (`GameSession.LoadGame`); `LastKill` stays the real time, a record only), the gate's text and price, the enrage clock (Enrage Seconds 480, +50%, +15% every 30 s after) and Wear On Failure (10%, used by `RaidDirector.Finish` in place of `DurabilitySettings` › Loss On Failed Raid). The arena scene's `EncounterArena` runs it: the boss waits held (`BossEncounter.Hold`: still, untouchable, no bar) beyond an `EncounterGate`, whose menu shows the stake (`RaidRisk`), wear and price; stepping through seals the mist (the Seal object), closes the arrival stone (`ExtractionPoint.Close`), wakes the boss (`WakeNow`) and starts the enrage clock the HUD shows; the way home is held shut (`ExtractionPoint.HoldShut`) until `BossEncounter.Fell`. A character who has reached the gate (`CharacterProgress.MarkGateReached`, saved) starts the next try at the rest stone (`RaidMap.StartAt`, from the arena's setup step at -110). The launcher leaves the horse and cart at home and refuses Sparks, large maps and raid modifiers for an encounter; the director posts no clock warnings, no guards, tolls or elites, and its own end lines. A friend helping on the host's encounter whose own story hasn't opened it gets the drops only (`BossEncounter.OnDied`). A rematch (the boss fallen in this Haven before: `BossDefinition.IsRematchIn`, settled as the boss starts, `MonsterAI.SetRematch`) brings its new moves: the entries of its creature's own list marked `MonsterAttack` › Rematch Only (kept in that list so a friend's game plays the host's choice by its place; the journal lists them as "In a rematch also"). Tests: `EncounterTests`, `BossTests` (rematch moves).

**Arenas.** Each is a scene of its own (`Scenes/Raids/Encounter_<Name>.unity`), made from its biome's raid scene so the look, rig and systems match, with the generated map's content taken out, `RaidMap` › Rotate off and a painted terrain of its own (`Data/Raids/Maps/<Name> Terrain.asset`, displacement from `TerrainDisplacementEditor.Apply`) and its own baked navmesh. Parts: the arrival stone (an `ExtractionPoint` with Turns Back: leaving before the gate is `RaidDirector.TurnBack`, no raid's end, so it can't be farmed as an extraction), the rest stone, the gate (`EncounterGate` on the Toll Post) with a solid wall of mist; stepping through moves the player Beyond it (`ArenaFall.SetDown`). `CollapsingGround` drops pieces of ground in a fixed, telegraphed order from a boss phase (never the piece the boss stands on; a carving `NavMeshObstacle` closes each gap). `ArenaFall` is a trigger under a drop: the player is set down on a landing with a share of health taken, never the last of it. The hidden limit is the raid's Duration (an hour), with one warning ("The mist is closing in") and no time-out once the boss has fallen. **Brukam's Bridge** (`Data/Raids/BrukamsBridge.asset`, encounter `Data/Raids/Encounters/Brukam's Bridge Encounter.asset`, scene `Encounter_BrukamsBridge`): Troll Valley's look at dusk, a 160 m gorge, six 8 m spans (`Bridge Span`, LocalSpawn) on five piers (`Bridge Pier`), the Brukam asleep at the far end, his camp and the way home on the far bank; at 66% the three spans nearest the gate fall, so the fight moves toward his camp and nobody is cut off; a fall lands on the far bank. The Brukam left Troll Valley's expeditions for it (Layout › Valley › Boss Bridge empty: every valley bridge asks its toll). **At the rage** an arena can drip (`ArenaHazardDrops`, Guardian's Hollow's black sap, the boss review's C8): from `EncounterArena.IsEnraged`, every Interval a drop lands at the next of a fixed ring of places (`DropPoint`, stepping Stride places so each falls far from the last) as a `LobStrike` warned in the dodge colour, made by the boss (so its stage and rage scale it), leaving a pool (`RotDripPool`) whose Seconds set how many lie at once; each co-op game drips its own from its own clock. Keep the ring on the flat floor: a pool is a flat disc, hidden under any slope (`BossToppleTests`).

**Finishing blow.** A press close behind a staggered creature that Can Be Finished (person-shaped: Draug, Barrow Shieldbearer) locks the two bodies for the stab (`PlayerCombat.BeginFinish`, `StrikeRules.CanFinish`, `CombatTechniqueSettings` › Finishing Blow). The numbers and timing are the weapon's own rush, and only the look is `Finish Stab`, a clip whose reach peaks at the 0.28 s where every rush lands, so it can't change the balance. `MonsterAI.HoldForFinish` keeps it reeling and stands it up to take the blow.

**A heavy bag (GDD §12.4).** `PlayerBurden`, on the player, reads the bag's weight: past Player Movement Settings › Carrying › Heavy From Share (80%) speed, stamina costs and footstep noise ease toward their Full Bag values (rule: `CarryLoad`). 100% is still a hard cap. A backpack can have a cost of its own: `ItemDefinition` › Carry Noise, Carry Speed Scale, Carry Sound. The Haul Sack carries 90 to the Hide Rucksack's 40, with half its slots, 8% slower, and every step 5 m louder.

**Work.** `JobDefinition` › Work Tool, Work Tool Scale, Work Sound, Work Sound Delay: `ResidentLife` shows the tool only while working. A repeated gesture sounds at its moment of contact (read off the clip by `AgentScripts/BuildHavenWork.cs`), and a held one every so often.

## Loot: rarity, carry space and the safe pocket

- **One rule for what is the same, one way to give** (review 2026-11-16): `ItemStack.SameKind` (item, quality, maker,
  empowering, enchantment), `StacksWith`, `IsUnique` (a piece moved as it is: gear, containers, anything that doesn't stack
  or carries an enchantment) and `IsWorked` decide moving, stacking (`ItemContainer`, the bag's Sort), matching what was
  carried into a raid (`PlayerSnapshot.AfterFailedRaid`) and what an order takes. Rewards, refunds, finds and moved gear
  arrive through `ItemDelivery.Give`: bag, then the stash at home, then the feet; ItemObtained only for a new find. Quest rewards too (`QuestManager.GiveRewards`; resources past what is carried go to the stash at home). Finds handed over at once (a gathered node, a broken crate, an elite or a kill far off) go through `LootGrant.GiveFound` / `GiveFoundResources` into a `LootGrant.Overflow`, whose `Report` says in one feed line where the rest went ("went to the stash", "dropped at your feet", "left behind") and writes the playtest log's `Overflow` rows (items-4, the user 2026-12-10: the bag stays as it is, overflow must not vanish). What falls lands on a like stack that fell within 2.5 m and still lies there (`DroppedItem.Fall`/`Heap`: same item and cause, not tossed, not shared), so a full bag gathering a vein leaves one sack, not one a swing. Co-op (corrected by the fix's review, 2026-12-10): on a raid the drop is only in the finder's game (no DropByChoice, so `CoopDrops` never shares it); a Haven is kept in step between the games (`HavenSync` shares and saves every drop there), so a guest in a friend's Haven gets their overflow held for their own Haven instead (`LootGrant.HeldForOwnHaven`: `SettlementState.HoldAtThePortal` through `HavenVisit.ChangeHome`, set down at their portal when they are home; the feed says "will wait at your portal at home"), and nothing heaps in a Haven shared with friends (`Place.InASharedHaven`: a heap racing a friend's pickup within a look could double or delete the sack). A host with friends over drops theirs in their own world, which friends see too. Only food put down on purpose lures a wild horse (`HorseMotion.NearestLure` skips what fell: `DroppedItem.Tossed`).

- **Loot tables are assets** (`LootTable`, `Data/Loot`, 2026-11-17; Docs/LootAndDropsResearch_2026-11-17.md): one per creature
  (its `MonsterDefinition.LootTable` and its prefab's `LootOnDeath` point at the same one, so the journal can't lie), per kind of
  cache (`LootCache.table`), and per raid: `RaidDefinition.RegionalLoot` (what only that raid holds, rolled with every cache searched
  there) and `EliteLoot` (rows by tier; each tier's inline Elite loot only when a raid has none). `ItemDropEntry` rows carry From/To
  Tier (a row with a From Tier never drops outside a raid) and Fixed Amount (a trophy the raid's `LootMultiplier` leaves alone);
  `ItemDropTable.Roll(tier, multiplier)` applies both. Creature drops scale with the tier's loot multiplier like caches do. Killed at
  home (`LootOnDeath.KilledAtHome`: the Haven's portal stands, no raid), a creature keeps its Cursed Essence and every
  `ItemDefinition.RaidOnly` part. The inline `drops` lists remain for what has no table (the test dummy, the prologue's own chest).
  Editing: the Content Editor's **Loot Tables** (one-line rows, a per-tier grid, who uses it), a raid's **Loot & Events** tab (all
  that drops there, tier by tier), Safe Haven › Loot › Write Loot Overview (`Docs/LootTables.md`). Trap: a nested prefab instance
  overrides only the fields it changed, so clearing a base prefab's inline list blanks the rest of its instances' rows (the Fog Bank,
  the Old Smithy Chest had to be restored by hand).
- **Breaking down** (`Salvage`, `SalvageBench` on the Workshop's prefab beside `RepairBench`; "Break down…" in its menu): an item's
  `BreaksInto` (junk finds in `Data/Items/Salvage`), or for gear and tools `DurabilitySettings.SalvageShare` of the recipe `Repairs.RecipeFor`
  finds, times its durability. The page shows what each gives, and what is lost with it, before anything is broken; the output goes
  through `ItemDelivery` (bag, stash, floor). **What an item is for** (`ItemUses`): the recipes and building levels that take it, worked
  out from the player's recipe book and shown on the tooltip with what it breaks into and "Only raids give it" (`ItemTooltipView.AppendUses`).
  A new item from a script: run `ContentDatabase.CollectAll` (the postprocessor's delayed sync may not have run) or saves can't find it.
- **Rarity and value** live on `ItemDefinition` (Loot header). `Rarity` (in `Items/ItemRarity.cs`) turns a rarity into a
  color, name and pickup sound from `RaritySettingsDefinition`. Slots tint by rarity, tooltips and the message feed
  color names, `AudioManager` plays the pickup sound from the `ItemObtained` event, and `RaidReport` sums value and
  lists the rarest finds first.
- **Who collects a kill**: `LootOnDeath` gives a creature's drop to whoever landed the last blow, if they carry a bag.
  A blow from the player's side that carries none (a companion, a spike trap, a watch post's archer) pays the player
  (`LootOnDeath.TakerOf`, used by `EliteCreature` too): a companion finishing a creature must not cost the drop. Nobody's
  kill (a fall, a creature's) drops nothing.
- **Carry space**: `ItemContainer` has locked slots (past `UnlockedSlots`): they keep items but take no new ones.
  `ItemInventory` unlocks `baseUnlockedSlots`; `BackpackCapacity` adds the best carried backpack's `bagSlotBonus`.
  Losing the backpack in a raid shrinks the bag again.
- **Dropping**: Ctrl+right-click in the bag calls `ItemInventory.Drop`, and the stack lies on the ground as a `DroppedItem`
  until E picks it up, keeping its wear and essence work. One prefab serves every item (`Resources/DroppedItemSettings`, built
  by `AgentScripts/BuildDroppedItem.cs`): it copies the item's meshes, or shows a sack, as most items have no model. Saved at
  home; raid scenes aren't persistent, so a drop stays behind with the raid. Picking up goes through
  `ItemContainer.TransferTo`, not `Give`: raising `ItemObtained` again would let a drop fill a collect quest.
- **Safe pocket**: `ItemInventory.SafePocket`, a separate small container. `PlayerSnapshot` carries it, and
  `WithoutBelongings` (a failed raid) keeps it. It is saved as `PlayerSaveData.safePocket`.

## Equipment and the character screen (C)

- **Gear model**: `Items/GearSlot.cs` (the slot enum, plus `GearSlots` for count, labels and `Describe`) and `Items/GearSet.cs`
  (an `ItemContainer` with a `SlotRule`, so each slot only takes items whose `ItemDefinition` gear slot matches; there is
  one ring). Slots: 7 armor slots (Head, Body, Hands, Feet, Belt, Amulet, Ring; Shoulders, Back, Wrists, Legs and the second ring are retired: `GearSlots.IsRetired`, numbers kept for saves, gear found there moves to the bag on load), MainHand, Off Hand, Backpack, and a tool belt of Axe, Pickaxe and Sickle.
- **Held items**: `HeldItemView` (on PlayerArmature) shows the main-hand weapon in the right hand (a bow in the left), or,
  while gathering, the belt tool for the job. Models come from `ItemDefinition` › Held In Hand (held model, else the world prefab; position,
  rotation, scale in the grip). Held models are visual only (colliders, rigidbodies and scripts stripped). The grip is a fist
  fitted to the rig's own fingers; tune items in **Safe Haven › Content › Held Item Grips** (live in Play mode). Stand-in
  models come from the Kevin Iglesias demo props until LocalSpawn makes real ones.
- **Generated gear** (LocalSpawn's ⚔ Armory and 👕 Gear packages, imported by `GeneratedGear.Import`/`ImportHeld`):
  each mesh carries a `GearSurface` with its fresh and worn materials and whether it has inscriptions (an emission map).
  `HeldItemView` (both hands) and `PlayerLook` (per worn slot, matched by Gear Look) tell it the stack's state: worn at
  `DurabilitySettings` › Worn Look Below, inscriptions lit in `GearGlow`'s colour × `EssenceSettings` › Inscription
  Glow through a property block. Generated shields keep the shield items' held pose (Human_Shield's frame).
- **Swing bones**: the N-hance skeleton's robe chains (8 round the hips), cape chain and thigh plates are not moved by
  the clips. `SecondaryMotion` (added by `ModularCharacter.Build` in Play mode when a worn mesh uses one of them; cleared
  when none does) springs them each `LateUpdate`: trailing, gravity, spring back to the held pose, kept off leg
  capsules. Profiles per chain kind in `SecondaryMotionSettings` (Resources). LocalSpawn weights skirts, coats and capes
  onto these chains ("swing bones", instead of `GarmentCloth`).
- **`PlayerEquipment`** owns the `GearSet`. It applies each worn item's `StatBonus` list to `CombatStats` and removes it
  again when the item comes off or breaks. It exposes the weapon and `ToolTier`; tools only count while on the tool
  belt. Gear arriving through Give or crafting auto-equips into an empty matching slot.
- **Put away, still worn** (2026-11-15): `StowedWeaponView` (added to the local player by `PlayerInputHandler`) wears
  `PlayerEquipment.Stowed` (the two-handed weapon put away for the torch, else the one Z would take out again) on the body:
  two-handed weapons, polearms, staffs (Channel signature) and bows across the back, one-handed weapons at the left hip.
  Each model is laid by its own biggest mesh's box (length from the grip, flat against the body), so items need no extra
  pose; places and directions are `Resources/StowedWeaponSettings`. The character window's portrait plays the idle and turns
  when dragged (`DragToTurn`).
- **Shields**: a weapon of `WeaponKind.Shield` goes in the Off Hand, never the Main Hand. `PlayerEquipment` hands it to
  `PlayerCombat.Shield`; its Guard Let Through decides blocks, and attacking while guarding bashes. L stows it for the torch.
- **Stats**: `Strength` adds physical power 1:1 (`CombatRules.powerPerStrength`). MaxHealth bonuses scale current
  health proportionally, so swapping gear never heals.
- **UI**: `UI/CharacterWindow.cs` (prefab `Prefabs/UI/CharacterHUD.prefab`, `UIWindowId.Character`, the C key) builds
  slot views at runtime and shows the stat sheet. `UI/ItemDrag.cs` is the shared drag context, so items drag between the
  bag and the character screen; it validates slot rules and swaps. While both windows are open, `ItemInventoryWindow`
  sits right of the character screen and shrinks if the screen is narrow.
- **Saving**: `PlayerSaveData.hasGear` and `gear`. Old saves without gear move equippable items out of the bag
  (`equippedSlot` is legacy). `PlayerSnapshot` carries the gear across scenes. A failed raid keeps gear that was worn
  at raid start, with durability loss, and loses gear looted during the raid.
- Worn gear is repairable at the `RepairBench` and counts toward collect-item quests. Tests: `Editor/Tests/GearTests.cs`.

## Characters: modular humans, character creation and emotes

People are built from the N-hance Stylized Modular Human packs (`Assets/StylizedCharacter`; runtime code never references
the pack's scripts, only `SafeHaven.Editor` does).

- **Data**: `CharacterBodyDefinition` (one per gender, `Data/Characters`: model, avatar, skins, faces, eyes, underclothes,
  hair/brows/beards in each hair colour, the female clip swaps), `GearLookDefinition` (worn meshes and skin overlays per
  gender, and the body parts they hide), `EmoteDefinition` (clip, optional begin/end, held or one-shot, on the wheel) and
  `CharacterCatalog` (`Resources/CharacterCatalog`: both bodies, the starting look, the name dice lists, the emotes and
  the speaking / quest-taken / sit-at-fire gestures, the plain clothes and shoes). `CharacterAppearance` is the plain,
  saved choice of indices plus the name (`GameSession.Appearance`, `SaveData`).
- **`ModularCharacter`** builds a body from an appearance and an outfit (a list of gear looks), rebinding meshes to one
  skeleton and swapping in the female clips; it only rebuilds what changed. `PlayerLook` dresses the player from
  `GameSession.Appearance` and the worn gear's `ItemDefinition` › Worn Look; with nothing in Body or Feet the chosen plain
  clothes / plain shoes are worn. NPCs keep the outfit authored on their prefab.
- **Character creation**: New Game opens `UI/Options/CharacterCreationScreen` (name with a random-name dice, body, skin,
  face, hair, hair colour, brows, beard, eyes, clothes; Randomise) over a `CharacterPreviewStage` (a RenderTexture studio
  far below the scene, drag to turn). Confirm calls `SaveGameService.TryStartNewGame(scene, look)`. The name is used in
  dialogue (`DialogueSpeaker.Player`) and save names.
- **Emotes**: `CharacterEmotes` plays them on the controllers' **Emote** layer (weight only while one plays; held poses
  end when the character moves). The command wheel (Alt) has an Emotes slot: hover it to open the emote page.
  `CharacterGestures` adds the incidental ones: talking gestures on each dialogue line, a gesture from giver and player
  when a quest is taken, and sitting down when cooking at a campfire.
- **Builders** (Safe Haven › Characters): `CharacterLibraryBuilder` (bodies, emotes, catalog, armour and plain-clothes
  looks), `CharacterAnimatorBuilder` (player and Villager controllers, clip swaps, Emote layers), `PlayerBodySetup`
  (player prefab, grips via `HeldItemGrips`), `PeopleSetup` (people prefabs, residents, the traveler and the prologue
  expedition, including their expedition torches).

## UI root, pause and the Escape menu

- **One UI root per scene.** Gameplay scenes hold one `UI Root` prefab instance (`Prefabs/UI/UIRoot.prefab`). It has
  the `UIStateManager`, the `EventSystem`, and `Screen Canvas`: the only root screen canvas and the only `CanvasScaler`.
  Every HUD and window prefab is a nested canvas under `Screen Canvas`. It is stretched to fill, has `overrideSorting`
  on and keeps its own sort order, so a change in one window only rebuilds that canvas. New screen UI goes under
  `Screen Canvas` and needs no `CanvasScaler`. World-space canvases (health bars, prompts) and the runtime loading
  screen stay separate. MainMenu and RaidResults are single-canvas scenes with a `UIRoot` component on their canvas.
- **UI scale:** `UI/UIRoot.cs` sits on the root screen canvas. `UIRoot.Current.Scale` (0.5–2) divides the scaler's
  reference resolution, so one value scales all screen UI. The player's UI and Text Size setting multiplies it.
  Scalers use Expand, so the whole 1920x1080 layout stays on screen at any aspect (on ultra-wide the height sets the
  size). Screen canvases made in code (HUDs, dialogue box, loading screen) call `UIRoot.ConfigureScaler` instead of
  setting up their own `CanvasScaler`.
- **Pause:** `Core/GamePause.cs` owns pausing. Systems call `Request(owner)` / `Release(owner)`, and the game stays
  paused while any request is held. In single-player a pause freezes time (`Time.timeScale = 0`), which also stops the
  raid timer. For multiplayer, set `GamePause.FreezesTime = false`: the menu still opens and input is still blocked,
  but the world keeps running. `PlayerInputHandler` ignores gameplay input while paused. Hit-stop leaves
  `Time.timeScale` alone while time is frozen, and while it is shared (`GamePause.TimeIsShared`: hosting friends).
- **Escape:** `UI/PauseMenu.cs` (inside the UI Root, `UIWindowId.PauseMenu`) is the only Escape listener. It first
  offers the press to `Core/BackHandlers.cs` in priority order: build placement (300), then open windows (200,
  `UIStateManager.CloseAll`), then a timed interaction (100). The menu opens only if none of them used the press. To
  make something cancellable with Escape, register a handler in OnEnable and unregister it in OnDisable. Gamepad back
  (east button) still cancels in `PlayerInputHandler`.
- **Menu:** Continue, Save and Saved Games (to the save being played, and opening `SavesScreen`; both disabled with the reason during a raid),
  Options (opens `OptionsScreen`, see "Options") and Quit (to the main menu or the desktop). Audio is not paused. Tests: `Editor/Tests/PauseTests.cs`.

- **Camera styles:** V toggles between top-down and the action camera at any time. In action style the cursor is
  locked (mouse looks around, wheel zooms, `UI/ActionCrosshair.cs` shows the aim point) and released whenever a window
  or the pause menu is open. If an override forces the current situation, V still changes the choice and a message says
  which situation overrides it. The top-down cursor lean is measured from the ground under the screen centre, not the
  player, so the view holds still while the cursor does; aiming a bow leans 1.5x further and blocks right-mouse orbit.
- **Fight Camera** (Options › Gameplay › Camera, `GameOptions.FightCamera`; the user, 2026-12-10, finding combat-2 in
  `Docs/GameplaySystemsAnalysis_2026-12-10.md`): by default a fight keeps the exploring distance. `PlayerCameraSettings.GetProfile(state,
  fightKeepsDistance)` gives the Combat profile the Exploration profile's distances and keeps its own pitch, follow, cursor lean and locked
  orbit. Pull In uses the Combat profile's own closer distances, as before 2026-12-10, kept for the A/B in the combat playtest. Only the
  top-down view: the action camera, the Keeper's view, riding leads, close-ups and skill wind-ups are unchanged. Tests: `FightCameraTests`.

## Transport

Carts, barrows and boats (GDD §8.5). They are real rigidbodies; the rules read the same weight the physics feels.

- **Definitions:** `TransportDefinition` (capacity, overload limit, the three points of the speed curve, mass, pull force), `TransportSettings` (extraction range, noise, strain). Built by `AgentScripts/BuildTransport.cs`, with the kits, recipes and the Wainwright's Yard (`CraftingStationType.Wainwright`).
- **`Transport`** is the object in the world: a Rigidbody with an `ItemContainer` of cargo whose weight limit is the overload limit. Weight sets `Body.mass`. Left alone it rests and goes kinematic. It is an `ISaveable` and spawned through `SaveableEntity`, so position and cargo persist, and it catches its own fall (`CatchFall`) so physics can't lose someone's haul.
- **`Haulable`:** the player is a CharacterController, which no joint can hold, so the hands are a spring at the handle with the force capped at `PullForce`. Wheels are frictionless spheres and the script supplies side grip and rolling drag. Pulled and pushed are different on purpose: pushing is unstable twice over (a gripping wheel ahead is a reversing trailer, and a push at the handle is behind the centre of mass), so a barrow in the hands has no side grip, takes the shove at its centre of mass and is steered by torque.
- **`Rowboat`:** float points pushed up by how deep they are, so draught follows the load. Steering reads `PlayerMovement.MovementInput`. The player is parked with `PlayerMovement.SitAt`, which turns the CharacterController off.
- **`PlayerTransport`** owns what the player is using, the speed scale and everything that lets go. `PlayerStateMachine.IsAboard` gates fighting like swimming does. `PlayerTransportPose` bends bones after the Animator, as there are no animations for this.
- **Between scenes:** `GameSession.CarriedTransport` holds a definition and its saved cargo. `PlayerTransport.Start` waits until the player stands on the ground before setting it down: set down earlier it falls through a scene still waking.
- **`TransportAudio`** reads everything from the physics: the loop follows real speed and load. The clips are made by `Tools/Audio/transport.py`, and the sounds are set in `TransportSettings`.
- **`CargoPile`** shows the load on the cart itself: pieces grow in as weight rises and heap over the rim when overfilled.
- **`CartScavenging`** is the risk of letting go in a raid: creatures nearby catch the scent (`MonsterAI.Investigate`, as a smell isn't a noise) and take cargo a bite at a time. `RaidRisk.WithCargo` and `RaidReport` put what is at stake in the briefing and the results.
- **Rivers:** `WaterSurface.CurrentAt` gives the flow at a point, and `Rowboat` takes its drag relative to that water, so a boat left alone drifts downstream.
- **Hauling is work:** rowing, climbing and pulling an overfilled load cost stamina, and costs paid through `MaterialPool` can draw on the cargo of a transport standing near the player.
- **Colliders are on Ignore Raycast** so a wheel's ground ray doesn't find its own cart; `Transport.GroundMask` also skips water.
- **Looks (2026-11-13):** the Handcart and the cargo (sack, crate, keg, birch bundle) are LocalSpawn models (`Tools/LocalSpawn/transport_manifest.json`, `generate_gathering.py --group transport`). `ingest_generated.py` cuts each generated wheel out by the manifest's `wheels` into its own look centred on its hub, so it spins; `BuildTransport.DressLooks` (also run by `BuildCart`/`BuildBarrow`) puts the body under `Frame`, each wheel under its pivot's `Spin` at the model's hub, refits the colliders and handle from the `Look` table, and lays the load from the generated cargo (the Rowboat's too). The handcart has no leg: it rests tipped onto its shaft tips and rides level in the hands. The painted item icons stay. `BuildPrologueMeadow.CartLook` swaps the abandoned cart's look in place. No generated barrow had one usable wheel, so the Wheelbarrow was generated without one (its fork's crossbar cut away by the manifest's `remove`) and borrows the Handcart's wheel, scaled to the fork (`Look.WheelFrom`, `WheelScale`, `WheelHubs`). The Rowboat (`DressBoat`) is a generated faering made without oars plus the Oar on its own (laid flat by the manifest's `lay_flat`), so the oars still swing; its hull hangs 0.28 below the origin (Rowboat sets its centre of mass from there), its convex collider on the Hull, and the water mask is measured off the new rim (`BoatMask`).

## Ward breaches

Attacks on the home (GDD §6.6–6.9): warning → preparation → defense → recovery. Bounded on purpose: nothing the player built is ever lost, and a lost defense mends by itself.

- **Pacing:** `WardBreachSettings` lists the breaches in order; the last comes back stronger once they run out. `SettlementState` holds `BreachesWon`, `NextBreachAt` and `BreachPendingSince`. A breach only comes due arriving home after a successful raid. It waits for the player at the portal, but after `RaidsPutOff` more raids the ward gives way at the next nightfall.
- **The defense:** `WardBreachDirector`. The first breach keeps its gentle rules (`ThreatensHome` off): one marked path, enemies hunt only the player, buildings shielded, falling ends it. Later ones come in waves down `BreachLanes`, found on the NavMesh beyond the ward from a seed and drawn with copies of the scene's path marker. Each attacker is re-aimed once a second: every other one at the ward while a road to it is open, the rest at the nearest building; anyone close is fought first, and a chase over `ChaseLimit` is given up. Breach enemies carry no loot, as the breach has its own reward.
- **The ward** is a `Ward Anchor` prefab raised at the tree only while a breach runs. If its `Damageable` falls the breach is lost: the attackers leave, `WardStrain` draws the ward in for a few raids, and the same breach waits to be tried again. The player falling doesn't end a real breach, as `HomeRevival` wakes them at the tree.
- **Buildings break, they aren't lost:** `BuildingObject` sets `Damageable.HealthFloor`, so `destroyOnDeath` on a building can't fire. At the floor it is `IsBroken`: `Construction` darkens it and opens the NavMesh under a wall, and `CraftingStation.Usable` turns false. `BuildingRepairs` mends everything at once from the portal or the recovery page, for `RepairShare` of what the damage cost to build.
- **Mended at dawn (2026-12-10, the user's answer 13; building-10 of Docs/GameplaySystemsAnalysis_2026-12-10.md).** The keeper's rule "Keep the walls mended" (`KeeperRules.MendWalls`, on by default: `WardBreachSettings` › Mend Walls At Dawn): each dawn in one's own Haven (`HavenDawn.Pass` → `WallMending.Dawn`), repairs are ordered for the hurt wall pieces, gates and traps (`WallMending.Covers`: `HavenWalls.IsWall` or a `SpikeTrap` prefab; never paths, homes or workplaces), broken first, paid from the chests alone at the usual cost (`Construction.TryOrderRepairFrom`, a chests-only `MaterialPool` as `BuildPlans` pays a plan), up to a small cap (`WardBreachSettings` › Mended at dawn; `WallMending.OrderWithin`): only pieces below Mend At Dawn Below (0.75, the hurt-buildings alert's line; broken ones always), at most Mend At Dawn Most Repairs (6) a dawn, never more than Mend At Dawn Spend Share (half) of what the chests hold of any material, and never what a plan waiting for its materials needs; the rest waits for a later dawn or the keeper's order. The builders and free hands hammer them as any ordered repair. A dawn at home is ordered once home has settled (`WallMending.Tick` from `SettlementSystem`), one in a breach once it is over; a dawn passed away (a raid over 6:00) as home comes back, in `ResidentBuilders.Start` before the builders' time saved away is spent (`WallMending.OrderDue`), and given that time after the scaffolds standing when the player left. So that there is time for it, home notes its next dawn on the away clock and the hammering that dawn's repairs would need, and once it has come round the builders left at home go on to the walls (`WallMending.WorkWaitingAway` in `SettlementState.ScaffoldsWantHands`); the line home says "the walls are mended". One line says the morning with what it spent (`WallMending.Line`: "Dawn: 3 wall repairs ordered (9 Log from the chests).", feed and keeper's log; a `WallsMended` log row); the repairs end without a line each (saved as ",r<share>q"). The keeper turns it off or on with Mend on any wall, gate or trap's card in the Keeper's view (the `keeper.rule` decision). `KeeperRules` is the pattern for standing rules: a rule stands at its data's default until the keeper sets it (`SettlementState.RuleChoices`, saved as `SettlementSaveData.ruleChoices` "id|1"; older saves: the defaults). Tests: `WallMendingTests`.

## Night

Anywhere the sky is dark, `Resources/NightSettings` applies, scaled by `AtmosphereConditions.Night`, so dusk counts for a little.

- **Danger:** `RaidDirector` multiplies its enemy health and power by the hour; `NightProwlers` calls `NightSettings.Strengthen` on what it spawns and lets more prowl with every breach won (`ProwlersAlive`, `DeepProwler`). They still never step into light. How many creatures a raid holds is the hour's own: `RaidTimeOfDay.enemyDensity`, used by `RaidDefinition.GetSpawnRules`.
- **Reward:** `LootOnDeath.Reaped` multiplies Cursed Essence by the night's share and the killer's Essence Find. Breach attackers carry no loot, so this can't turn a defense into a farm.

## Cinematics: the backstory that opens a new game

A new game starts with "The Fire at the Stones" ([script](../../../Docs/BackstoryCinematic.md), the user's, 2026-11-16; it
replaced "The Old Story"): eleven painted shots, the portal's narration with subtitles, sounds and the game's own music,
1:45, skippable by holding Esc, Space or Enter. Its last painting is the prologue's own first view, painted over.
`MainMenuView` › **Opening Cinematic** plays it after character creation and starts the game when it ends or is skipped;
empty goes straight to the first scene. **Load During Cinematic** loads that scene in the background meanwhile
(`SceneTransition.Preload`), so the wait afterwards is a few seconds.

- **A cinematic is data.** `CinematicDefinition` (`Data/Cinematics/Backstory.asset`) holds shots; a shot holds layers back to
  front, a camera move, the lines spoken and the sounds heard. Nothing changes the asset at runtime.
- **Depth is arithmetic, not a 3D scene.** Every layer is a UI image in a 16:9 frame. `CinematicCamera.Place` gives a layer at
  depth d (0 = the subject, 4 = a far forest, -0.45 = a fern in front) its scale and slide for a camera pose, so near
  layers move more than far ones. It draws over any scene, at any aspect (`ArtCover`: a wider screen crops at most a
  fifth of the height, then black at the sides), with no camera, render feature or layer of its own.
- **The voice sets the time.** A shot lasts its pauses, its lines' clips and the hold after them (`CinematicShot.Seconds`), and
  `CinematicTimeline` adds the shots up: a line spoken again never breaks the timing. A layer's **Opacity** curve runs over
  the shot (left edge its start), which is how the ember dies, the seasons change and the lanterns go out.
- **Moving details are layers too:** a round additive glow with **Flicker** (firelight), a sliding **Drift** (mist), and
  **Motes** (`CinematicMotesGraphic`: embers, snow, pollen, fireflies, placed from the speck's number and the time, so a
  shot looks the same every time). Additive layers use `Resources/Cinematics/Cinematic Additive` (`SafeHaven/UI/Additive`).
  That shader multiplies the light by its strength itself and blends One One, and reads the texture's alpha as
  perceived brightness (raised to 2.2): with the strength left to the blend (SrcAlpha One) a glow on black came out in
  rings with a hard rim, as its faint end is smaller than 8 bits can hold.
- **While it plays** the game is paused (`GamePause`), the scene's music and ambience are held back
  (`AudioManager.HoldMusic`/`ReleaseMusic`) and its own sources ignore the pause. Narration follows the new **Voice**
  volume (`AudioChannel.Voice`, Options › Audio); music dips under each line (`Music While Speaking`).
- **A stalled frame counts for at most 0.1 s** (`CinematicScreen`): the background scene load can hold a frame for seconds,
  and jumping ahead by that much skipped the first line.
- **Dissolves fade the new shot's layers in one by one**, not as one picture, so a near layer shows a little of its own
  background through it halfway. Not noticeable at these lengths; a render texture per shot would cure it.

**Changing it.** The asset is the source of truth: it was written once by a one-off script from `CinematicBuilder`'s parts
(the old builder, `AgentScripts/BuildBackstoryCinematic.cs`, is retired), so change shots, pauses and glows in it. The parts:

| Part | Made by | Kept in |
|---|---|---|
| Paintings | `Tools/LocalSpawn/generate_backstory.py paintings` (LocalSpawn's Safe Haven styles; prompts in the script) | `Tools/LocalSpawn/Backstory/` |
| Layers | `... generate_backstory.py layers` (`backstory_layers.py`: a depth estimate splits the painting, what a nearer layer hid is filled with its surroundings mirrored) | `Art/Cinematics/Backstory/` |
| Glow, mist, vignette | `Tools/Art/cinematic_overlays.py` | `Art/Cinematics/Shared/` |
| Unlit copies | `Tools/LocalSpawn/opening_unlit.py`: a flame put out (the hearth, the lanterns), made from its own layer so it sits exactly over it | `Art/Cinematics/Backstory/o05x_*, o09x_*` |
| Narration | `Tools/Audio/opening_voice.py` (Qwen3-TTS, the portal's voice `portal_g_mysterious`, one clip a sentence), then `Tools/Audio/narration.py` picks the take of each line that says its words and sets the level | `Audio/Voice/Opening/` |
| Made sounds | `Tools/Audio/opening_cinematic.py` (the stone's hum and pulse, an ember's hiss, a lantern out, a passing shadow) | `Audio/SFX/Safe Haven Cinematics/Opening *` |

Traps: the image model keeps a fire it is redrawing however cold the words are (paint the cold hearth afresh, without the
word fire); it writes letters on any signpost; and it adds a wanderer to an empty place unless told nobody is there. The
voice model has no speed control and ignores a slower reference clip. The builder saves only its own asset: saving all
assets also wrote terrain data the World Builder had changed in memory. `CinematicTests` checks the arithmetic, that
every line has a voice, that no painting's edge ever comes into frame, and that the script keeps the first act's secrets.

### A second cinematic: "The Catch", as the prologue ends

When the countdown at the waystones runs out (or the player falls in that last defence), `PrologueDirector.EndSequence`
plays `PrologueDefinition` › **Ending Cinematic** before it asks for home, which loads behind it (**Load Home During
Cinematic**). Nine shots ([script](../../../Docs/PrologueEndCinematic.md)): the hand on the stone, the old troll's blow,
the stones breaking, everyone thrown, the portal catching one, and what there is to do. Empty goes straight home.

It is made like the opening, from `AgentScripts/BuildPrologueEndCinematic.cs` (asset `Data/Cinematics/TheCatch.asset`),
`Tools/LocalSpawn/generate_prologue_end.py` (which only names its paintings and reuses `generate_backstory.py`) and
`Tools/Audio/prologue_end_voice.py` (the portal's voice through LocalSpawn's acting model, one clip a sentence).

### A third cinematic: "The Misty Woods", on a character's first raid (2026-11-14)

`RaidDefinition` › **First Visit** holds a cinematic played the first time a character enters that raid
([script](../../../Docs/MistyWoodsCinematic.md); `Data/Cinematics/MistyWoods.asset` on the Misty Woods). `RaidDirector.BeginRaid`
runs as the loading screen lifts; on a first visit (`CharacterProgress.MarkRaidVisited`, saved as `raidsVisited`) it plays the
cinematic instead and begins the raid when it ends, so the clock waits. Not for a test raid (a raid scene played straight from the
Editor) or in co-op, where a pause doesn't stop the others; the visit is remembered either way. The cinematic's **Fade Into
Scene** lifts its black off the game (`CinematicScreen` keeps only the curtain, nothing under it blocked) instead of vanishing
before a loading screen. As it lifts, the raid's **Arrival Effect** is set down at the player (`ArrivalMist`: a `MistVolume`
whose `DensityScale` rolls in, holds and thins away), its **Arrival Sound** plays, and for **Calm After Cinematic** seconds
`RaidDirector.IsArrivalCalm` makes `MonsterTargeting.IsSenseCandidate` notice nobody (a creature the player strikes still fights).
The asset was made once with `CinematicBuilder`'s parts and is edited directly now (builders are retired).

### Watching them again: the journal and the main menu (2026-11-14)

`JournalSettings` › **Cinematics** lists them in story order, each with a line and when a character has reached it
(`JournalCinematic`: **After Quest** done, or **After Raid** entered; neither for the opening, which every character saw).
`JournalContent.IsUnlocked` decides (a raid in the character's raid record counts too, for saves older than `raidsVisited`),
and the Backstory tab puts a **Cinematics** shelf first, each row with its **Poster** (`CinematicDefinition` › Poster, or the first
shot's back layer), length and a Watch button that closes the journal and plays it over the game (`CinematicScreen` pauses it
as always; greyed in co-op). The main menu's **CINEMATICS** (`CinematicsScreen`, the journal's own `HavenListPage` and rows)
lists what this computer has seen: `CinematicArchive` keeps cinematic asset names in PlayerPrefs, marked by
`CinematicScreen` as one starts, by `ExperienceTracker.OnSceneEntered` for every cinematic the loaded character has reached,
and by the menu for the opening once any save exists. A new cinematic only needs its row in that list.

**Writing another one.** The parts a shot is made of are in `Editor/Cinematics/CinematicBuilder`: `Use(artFolder,
voicePrefix)` names the cinematic's files and sets their import settings, then `Shot`, `Painting`, `Glow`, `Specks`,
`Mist`, `Snow`, `Vignette`, `Bed`, `Keys` and `Save`. A builder script is then only what is in each shot. Where a glow
sits (u, v from the painting's bottom left) is read off the painting; both scripts keep those numbers together.

## In-game cinematics: epic moments in the game's own camera (2026-11-12)

For a moment the player should *see* (the old troll breaking out of the trees), not the painted 2D cinematics above:
`InGameCinematic` (a scene component, GameObject › Safe Haven › In-Game Cinematic) holds a list of `CameraShot`s. A shot frames
a subject (empty: the player): the camera's start and end offsets in the subject's facing (x right, y up, z ahead) or in the
world, a look offset or another Look At, a field of view from start to end, an ease, a glide in from the last shot or a cut,
and whether the camera rides with the subject or stays where it was and only turns to keep looking. `CameraShot.Evaluate` is
plain maths (tested in `InGameCinematicTests`); the inspector looks through each shot's start and end in the Scene view.
While one plays, `CinematicView` has its own Cinemachine camera above the player's (the brain glides in and out over Blend
In/Out), black bars, every HUD canvas switched off (the Dialogue Box stays: lines are subtitles over the bars; a pause shows the
HUD again), the fog of war faded out (`AtmosphereFeature.WarScale`: it is laid on the player's ground and showed as black bands
from a camera elsewhere), the player held and unhurt, and a hold-Space (pad A) skip. Its shake is `CinematicShake`, the game's
trauma played as a slow sway: the game's own 22 Hz shake, meant for the high camera, juddered close up. The subject is
followed eased (its height and turning over Steadiness, so a giant on rough ground doesn't bump the shot), and is read at the
end of the frame a shot starts, after the story's other branches have turned it. Time is game time, so it keeps step with
the story's Waits. Only the camera is the cinematic's: what happens is the story graph's other branches (**Play Cinematic**,
which plays in a fight too, unlike Focus Camera; **Play Animation** by state name; Move Object's **Follow Ground**; Focus
Camera's **Even In A Fight** for a glance the player keeps control through). `PrologueDirector.EndSequence` ends any playing
first (`InGameCinematic.StopAll`). A shot with **Hold Until Cued** stays on its end until the story moves on (**Cinematic Shot**:
the next or a given shot; **Stop Cinematic** glides home), so a conversation read at the player's pace can frame whoever
speaks: the morning introductions (`Cinematic - The Morning Fire`, under Morning Moments; `--entry
BuildPrologueMeadow.MorningIntroductions`) hold a shot of Sigrid, Eirik and Runa in turn, without holding the player or taking
the skip key (the conversation does both).

**Framing for a top-down game (2026-11-19, the user: low shots showed terrain never made to be seen from there; smooth glides between
shots made players dizzy).** Shots use `CameraShot.Space.GameView`: offsets in the player's own camera direction as the cinematic
starts (x screen-right, y up, z up the screen), so the map keeps the way it lies on screen and nothing swings round. The game's slant
a little closer than play: about (0, 6.6, -5) on a speaker, (0, 9, -7) on the party, 15-26 m up for places and the troll (its back
toward the camp is the frame when it walks away from the camera; tall trees block a low one). Between shots a hard cut (Blend In 0);
only the way in and out of play glides (about a second), and a shot's own move is a slow push-in or a sideways drift, never a turn.
Into the Trees: the tree line, the way in through the forest's wall, the crag ridge, the storm over the crag ring (markers "Into the
Trees - ... (camera)"), the road walked, Sigrid; The Forest Closes In cues shots 4 and 6. Rules from game camera practice: John
Nesky's "50 Game Camera Mistakes" (GDC 2014: sharp swings and wild moves cause simulation sickness) and Adam Thiery's camera talk
(cuts add rhythm and drop needless transitions).

**The old troll** has two: at the night camp (`Cinematic - The Old Troll Comes`, under Intro Moments) it breaks out of the
trees, roars and goes for the fire; at the stones (`Cinematic - The Old Troll Returns`, Morning Moments) it comes down the low
ground east of the crag, roars, and its fist still lands as the minute runs out. Both stories are built by
`BuildPrologueMeadow` (`--entry BuildPrologueMeadow.Troll` for these alone; Moments makes the same). Trees lean away from it:
`TreeBender` (on the troll; radius, lean in degrees, a creak for each tall tree it reaches) sends up to four shovers to
`Shaders/TreeWind.shader` (`_TreeBenders`), which bows a whole tree from its foot by its sway channel, trembling; small plants
are already pushed by `GrassInteractor`, which it also has. A changed `.shader` needs a reimport: `unity recompile` doesn't.

## Camera zones: places that frame the player differently (2026-11-13)

`CameraZone` (`Prefabs/Camera/Camera Zone`, GameObject › Safe Haven › Camera Zone) is a box placed in the world (Size, with
drag handles in the Scene view, turned with the object) and a Soft Edge: while the player is in it the top-down camera comes
closer or goes out (Distance, a share of the usual) and tilts (degrees on its pitch), easing over Blend Seconds as they walk
in and out. It asks the camera through `PlayerCameraController.SetCloseness` / `SetTilt` (several zones combine), so the
player's own zoom, style and dialogue framing stay as they are. The prologue's morning fire has one (0.7 of the distance,
8 degrees flatter, over 3 s: the party close while they introduce themselves), made by `BuildPrologueMeadow`
(`--entry BuildPrologueMeadow.CameraAtFire`; Moments makes the same). `CameraZoneTests`.

## Spoken dialogue: a recording for a line, found by who says it and what they say

Characters speak their lines aloud. Nothing in the dialogue data points at a recording: whoever shows a line asks the
`VoiceBank` (`Resources/VoiceBank.asset`) for one by **speaker and words**, so every system that puts a line on screen
is voiced the same way, and a builder that rewrites a story keeps its voices as long as the words stay the same.

- **Where it hooks in.** `DialogueBox.Speak` (every `Say`, `Ask` and `Aside`: story graphs, quest givers, companions'
  barks, residents) and `HomePortal.Speak` (the portal's menu and whispers) call `VoicePlayer.Say(speaker, line)`. With
  a recording it plays on the **Voice** volume, one voice at a time, heard while the game is held still. Without one
  the speaker's own sound plays as before, and `DialogueBox.Unvoiced` is raised.
- **Finding a line.** `VoiceBank.Key` is the speaker's name and `VoiceBank.Plain(text)`: no rich-text tags, no key hints
  (`(G)`, `[E]`: the player can rebind them and it is still the same line), no case, single spaces. A key token counts as
  the key the game ships with (`GameInput.DefaultKeys`: "press {key:ToggleTorch}" is "press l"), which is also how the harvest
  hands it to the voices, so `DialogueBox` looks a line up as written and resolves keys only where it shows them. `VoiceBank.Id` is a
  short hash of that, and the recording's file name: `Audio/Voice/Dialogue/<speaker>/<id>.wav`.
- **A subtitle waits for its recording**: an aside stays up until the clip ends plus `VoiceBank.SubtitleTail`.
- **Hand Placed** on the bank holds recordings put on a line by hand (an actor's take). They win over generated ones
  and are kept when the list is rebuilt.
- **Lines the harvest can't see** (text put together while playing) are written to
  `Tools/Audio/Voices/dialogue_wanted.tsv` by `VoiceLinesWanted` when the game says them unvoiced, and picked up by the
  next harvest.

**Making the recordings** is three steps, all behind **Safe Haven › Voice Lines**:

| Step | Does | Code |
|---|---|---|
| Find lines | Reads every line a named character says from residents, the prologue, prefabs and the two story scenes (opened beside the open one, never saved) into `Tools/Audio/Voices/dialogue_lines.json` | `DialogueVoices.Harvest` |
| Speak | Gives each line a voice (the cast at the top of the script) and a mood, and has LocalSpawn speak the lines without a clip | `Tools/Audio/dialogue_voices.py new` (or `again <id>` for chosen lines) |
| Add to the game | Imports the clips (mono, Vorbis, compressed in memory) and writes the bank | `DialogueVoices.Apply` |

How a line is said, first that applies: what the Voice Lines window set for it (`dialogue_direction.json`), the
`DIRECTION` table in the script (written by reading the scenes: a mood, sometimes with its own mix of feelings), the
kind of line (a bark in a fight is shouted, the portal's whispers are calm), then plainly.

**The voices** are designed in LocalSpawn (Qwen3-TTS's voice designer) from the descriptions in the cast at the top of
`Tools/Audio/dialogue_voices.py`, and kept in `Tools/Audio/Voices/<name>/`. Each reference clip is long (15 to 25 s,
written in the character's manner with a question, an exclamation and a quiet close): every line is cloned from it,
and the first one- or two-sentence clips gave flatter lines. `Tools/Audio/redesign_voices.py` designs a voice again
with several seeds and keeps the one most like the voice it replaces (a speaker-recognition model), of the right sex
and saying all its words.

**Who speaks the lines** (the user's choice by ear, 2026-11-10): the characters by LocalSpawn's acting model
(IndexTTS-2.5), which plays the feeling as it speaks; the portal by Qwen3-TTS, plainly (better for her longer, quieter
reads; her sentences are put on lines of their own, which gives a pause between them). **Nobody is slowed**: slowed
lines sounded "drunk and slow in the head". And Qwen's moods made afterwards on the sound are not used: they sounded
bad. IndexTTS's licence is bilibili's own: read `D:\ComfyUI\agent\integrations\index-tts\README-WINDOWS.md` before
shipping these recordings.

Traps: a script run from the command line once wrote its clips beside the wrong folder (relative paths are now always
beside the script file); the clip in a voice's own folder is the *designer's* sample, not a line spoken by the acting
model; and LocalSpawn's raw recordings (`raw/` beside the clips) are not the game's and are not committed.
`VoiceBankTests` checks how lines are found and that every line the bank lists has its recording.

### The portal's voice on raids and during a long home stay (2026-12-10)

Docs/PortalRaidLines_2026-12-10.md and DeepDive2_FirstTwoHours_2026-12-10.md question 3, as the user answered them:

- **The lines are data**: `Resources/PortalVoiceSettings` (`PortalVoiceSettings`, made and filled by `AgentScripts/BuildPortalVoice.cs`).
  Each row has an id, a `PortalMoment` (Arrival, Stage, Exit Lit, Portal Open, Overtime, Overtime Closing, Home Stay), an optional
  raid (empty: every raid; a raid's own row wins), a stage number, Someone Freed (Portal Open), the words in italics and an optional
  hand-placed clip. The timing numbers live there too: rest 2 raids, wait 10 s, gap 15 s, arrival 3 s, stage 2 s, closing at 30 s,
  home after 15 min. A new biome gets its lines by adding rows. Without the asset nothing is said.
- **Said like the portal's other lines** (`PortalLines.Say`): `DialogueBox.Bark` as "The Portal" with no model, so the subtitle strip
  shows it and `VoicePlayer` finds the recording by the words. The harvest (`DialogueVoices.Collect`) reads the rows ("portal raid line",
  "portal home line"); a row's own clip goes into the bank in place of a generated one at Add to the game.
- **On a raid** (`RaidPortalVoice`, added by `RaidDirector.Awake`, ends with the raid): `RaidDirector.Began` (arrival, never on the
  character's first visit: `RaidDirector.IsFirstVisit`), `StageChanged`, `OvertimeBegan`, `OvertimeWarned` (closing), and
  `ExtractionPoint.AnyLit` (not a stone that `TurnsBack`) and `AnyPortalOpened` (the freed variant while a `RescuableTraveler`
  follows). `PortalLineQueue` (plain C#) claims each moment once a raid, waits a line for talk and cinematics
  (`DialogueBox.BarkWouldInterrupt`) and the 15 s gap, and drops it after the wait. Dropped lines are not heard. Nothing is said in
  a boss encounter, with the player down or dead, or once the raid is decided.
- **The rest rule**: `CharacterProgress.PortalHeard` (`PortalLinesHeard`) keeps each heard line's id with `JournalRecord.RaidsEver` as
  it stood; a line rests while that is within Rest Raids. Saved by `SaveMapper` as `ProgressSaveData.portalHeard`; old saves: none heard.
- **At home** (`PortalHomeVoice`, a persistent system like `AnimalTalk`): one line a home stay (a new `HomePortal` is a new stay),
  after 15 minutes played and in focus, while `RaidRumours.RescueWaits` (a rumour that seeks someone can come up on an open raid the
  portal goes to, at some hour) and nothing else is said, no fight is on and the player is up.
- **One switch**: `GameOptions.PortalVoice` (Options › Audio › Other, "The Portal's Voice"), on by default, in PlayerPrefs. Off: no
  voice, no subtitle; the feed's messages are unchanged. Co-op: each game speaks for its own player, nothing is sent.
- **Log**: a `PortalLine` playtest row for each line said or not (resting, talking, player down, raid over, switched off).
  `PortalVoiceTests` covers the choice of line, the rest rule and its save, the queue, the home rule and the switch.

## Journal

The journal (J, `Journal/JournalWindow`, or the Escape menu's Journal) has five tabs: Backstory, Quests, Creatures, Mechanics and Raids. A dot marks a row not read, and each tab counts its own. `JournalContent` turns the game into `HavenShelf` lists and the window draws them with `HavenListPage`, with a wider reading column (and, for creatures, a bigger picture) than the Haven window's.

- **Text is data.** Backstory and Mechanics are `JournalPage`s in `Resources/JournalSettings`; a page can wait for a quest to start, a creature to be met, a resident to come home or to be found in a raid. `QuestDefinition` › Journal Notes and `MonsterDefinition` › Journal Lore, Advice, Habitat, Kills To Know and Portrait hold the rest, and Resident Notes are what people at home say of a creature. `AgentScripts/BuildJournal.cs` writes them all and renders the portraits: run it after changing a body. Mechanics pages are written by hand from `Docs/Combat.md`, so a changed rule has to be changed there too. Keys written as (N) or [E] follow a rebind.
- **What is shown comes from the game where it can.** A quest's objectives, status and rewards are read from the `QuestLog`; a creature's health, attacks and traits from its definition, so those lines can't go stale.
- **The record:** `CreatureRecords` notes a creature as met when it spots the player or a blow passes between them, and slain when the player's side kills it. It lives in `CharacterProgress`, is saved in `ProgressSaveData.creatures`, and a failed raid doesn't take it back. A creature not met shows only as "???".
- **A creature gives itself up in steps** (`JournalContent.KnowledgeOf`): how it fights and what it leaves after the first kill, how to live through it after Kills To Know (or being killed by one), and what is told of it after twice that. What is only ever fought once or twice has Kills To Know 1.
- **`JournalRecord`** (in `CharacterProgress`, saved in `ProgressSaveData.journal`) holds pages read, announced and found, the skills tried, what has killed the player, the quest pinned to the top of the tracker and the last 60 raids. `JournalNotices` announces new pages, rolls `LootCache` searches for the next lost page and writes each raid down in `GameSession.EndRaid`. The window only reads what these leave behind, so all of it goes on with the window closed.
- **Tutorials are the Mechanics pages.** A mechanics page has a Summary (what it is) above its body (how it works), an Art painting (LocalSpawn: `Tools/LocalSpawn/tutorial_art.json`, `generate_ui_art.py tutorials`, copied in by `BuildJournal`) and may wait for a skill to be tried (`JournalPage.unlockedBySkill`, `BuildJournal.MechanicsTriedBy`) or, for a combat page, for a technique (`JournalPage.unlockedByTechnique`, from `JournalNotices.TriedTechnique`; pages a save already announced stay open). `JournalNotices.Tried(skill)` marks it on first practice (`ExperienceTracker.Practised`) and where a system starts one before any experience is earned: a swing at a node (`PlayerGathering`), a cast (`PlayerFishing.Throw`), a crouch (`PlayerInputHandler.OnSneak`). A save with experience in a skill counts it as tried. A mechanics page that opens is not announced in words but queued in `Tutorials` (this session only; cleared by `GameSession.StartNewGame`/`LoadGame`): `TutorialNoticeHud` shows a card at the right edge with the newest one's picture until all are read, and `TutorialWindow` (T, `UIWindowId.Tutorial`, or a click on the card) shows them large, oldest first, with Previous/Next; a page shown counts as read. The journal's Mechanics tab shows each page's picture and opens it in the tutorial window. To add one: a page in `BuildJournal.Mechanics` (with its skill in `MechanicsTriedBy`), its picture in `tutorial_art.json`, paint, `BuildJournal.Apply`. `TutorialTests`.
- **Tutorials learned by doing (Docs/QualityLevers_2026-11-24.md §1, 2026-11-24).** A page's `steps` are a few words with one key each
  ("[{key:Guard}] Hold to guard"). The newest waiting page with steps is taught on `TutorialNoticeHud`'s card, which grows under its head
  with the page's summary and the steps: "TRY IT", the step to do bold, each ticked (a star, struck through) when its key is pressed
  (`TutorialLesson`, in order; `GameInput.ActionForToken` resolves the token, verbs included; the press that opened the page doesn't
  count). All done: "LEARNED" for 2.5 s, the page is read (`Tutorials.MarkSeen`), then the next waiting page. The card stays up while a
  lesson runs, at most 45 s, and steps aside under windows as before; T and the window still show the whole page. Steps are data in
  `Resources/JournalSettings` (the builder is retired: edit the asset). `TutorialTests` check every step names a real action and that no
  page writes a key out ("Left Ctrl", "mouse button").

## Creature bodies

Bodies come from CC0 models in `Art/Enemies/Downloaded` (`CREDITS.md` says whose). `AgentScripts/BuildCreatureModels.cs` imports them and replaces each creature's `Model` child, and nothing else on the prefab, including the prologue's own copies in `Data/Prologue`.

- **Person-shaped** creatures are Humanoid and keep `MonsterHumanoid.controller`, so strikes, staggers, finishers and the shield pose all work unchanged. The downloads had their feet on separate IK chains and weren't in a T-pose, which Humanoid needs, so each FBX was re-exported from Blender with the feet parented to the legs, the arms and legs straightened and that pose made the rest pose, which dropped their own animations.
- **Clips of their own** go over the shared ones in an `AnimatorOverrideController`, but never over a strike: strike speeds are fitted to each attack's Hit Delay, so a clip of another length would change the DPS and the parry. Treants get their idle, run, Taunt (as Roar) and Death from `Treant1Clips.fbx`/`Treant2Clips.fbx`, the full file imported as Humanoid with the limbs straightened in its description. The Draug shambles on the Universal Animation Library's zombie clips. Bodies of one model share a controller.
- **Falling:** a body with Falls By Animation that has a Death state plays it instead of going limp (`DeathRagdoll`). The rest ragdoll, or bake if they are animals.
- **Fitted:** each body's capsule, agent and `MonsterAnimationDriver` Stride Speed are set from its height. Stride keeps a beast's feet to the ground at its real speed. A creature at rest plays a `Resting` state when its controller has one, instead of `MonsterPose` tipping and pressing it down.
- **Beasts that walk and gallop (2026-11-24, Docs/QualityLevers_2026-11-24.md §3):** Stride Speed had been the chase speed, but a wolf's
  gallop covers 3.4 m/s at playback 1 (fox 2.2, deer 5.3, stag 5.8), so they slid over the ground. `BeastStrides` (Safe Haven › Tools ›
  Fit Beast Strides) measures each Locomotion clip's planted-foot speed on the prefab and writes it as the tree's threshold, the walk's as
  Walk Stride Speed and the fastest as Stride Speed; `MonsterAnimationDriver.StrideRate` then plays the blend at 1 up to the gallop's
  speed and faster past it (to 3: a fox chases at 6.2). Run it again after changing a beast's clips or body size; `BeastStrideTests`
  measures the shipped assets. Single-clip bodies keep the old rate (boars: their only stride, a walk at 0.7 m/s, can't keep up with a
  5.6 m/s charge and needs a run clip).
- **Turning on the spot:** beasts have no turn clips, so a fitted beast (Walk Stride Speed set) feeds its legs the walking speed its turn
  swings its ends at (0.5 m from its middle, at most its walk: `MonsterAnimationDriver.TurnStepSpeed`): it steps round instead of spinning
  on planted feet.
- **Telling one from the next** (`AI/CreatureLook`): Size and Shade Variation give each spawn its own, an elite is tinted with its colour and its eyes take it, and each stage of a boss sets `BossPhase.glow` on its veins (`Tree02 Veins.png`, the treant's crevices) and eyes. These change the body's own copies of its materials, as a hit's flash lays a property block over them and clears it again.
- **Eyes** are anything whose material is named `Eye ...`, Unlit and HDR so they show in the dark: the model's own where it has them (wolf, goblin), and small spheres on the head bone where it doesn't. Spheres are placed in the standing pose, as the file's own pose can be far from it, and their offsets were found by rendering each head from three sides. A corpse's go dark.
- **Gear** (`Downloaded/Gear`, modelled in Blender) is rigid and hangs on bones: the Draug's mail and helm, and the Huldra's hollow back, sized from bone positions. `BuildCreatureModels.Refit` re-does only the prefabs, for tuning this without a re-import.
- **Animals** are Generic, with a small controller in `Animation/Controllers/Beasts` on the same parameters. `DeathRagdoll` bakes a skinned animal's last pose into one rigid body, as it has no ragdoll rig.
- **Old Blender files often hold several UV maps, and FBX and Unity read the first.** If a texture looks patched or shows its background colour, the wrong map is first: measure which one lands on painted texels before blaming the texture.

## Minimap

`MinimapHud` in the corner, made for every scene with a player (`ExperienceTracker`), when the scene has terrain.

- **The ground** is painted once by `MinimapMap`, from the terrain's layers and heights, the water meshes and the NavMesh (what can't be walked is darker). Painting rather than a camera keeps it the same at noon and midnight, free of the fog and veil, and nothing renders after that. It is spread over frames, as it takes a noticeable moment on a 400 m terrain.
- **`Shaders/Minimap.shader`** does the rest: the round shape, scrolling and turning, the ward's edge, and `ExplorationMap.Texture` as the fog of war. Moving the map is a few material values.
- **Markers** are read four times a second and placed every frame, from the lists the game already keeps (`BuildingObject.Active`, `Transport.All`, `DroppedItem.All`, `ExtractionPoint.Active`, `Companion.Active`, `QuestWaypoint.Active`, `WardBreachDirector`). What hasn't been explored isn't marked. Quests and breach lanes stay pinned to the rim when out of reach.
- **`MinimapHud.Project`** is the one place a world offset becomes a spot on the map; the shader does the same turn the other way round. Up is where the camera looks.
- **A world of several terrains** (2026-12-12, map plan step 3.6): `ExplorationMap` lies over all of them from the south-west corner.
  `CellFor` widens its cell only as far as `MostCells` asks (2 m over 3 x 2 km), and the save carries cell and corner, so a map saved
  over another area or cell is laid in where it belongs (`ExplorationGrid.FromBitsOf`). `MinimapMap.SizeFor` gives the painted picture
  the world's proportions. `WorldMapView` (plain C#, `WorldMapViewTests`) is the part of the world the M map shows: the wheel or a
  pad's right stick looks closer at the pointer, the middle button drags. Everything on the sheet is placed through it.
- **M** (`GameInput.WorldMap`) opens the full explored world map, and M or Esc closes it. It shows at once, reusing the minimap's painted ground (`MinimapHud.PaintedMap`) instead of painting its own. The corner minimap keeps its close-range markers and hides while the world map is open. It is drawn as a cartographer's sheet (`Shaders/WorldMap.shader`): tan parchment with a deckled, aged edge; the regions' borders and the land's big shapes sketched in charcoal everywhere; and where the player has been (`ExplorationMap`) the painted ground shows through as watercolour washes with a finer charcoal line, a ragged edge and a tide line. Names and found places are written in charcoal and ink, the player in red. The paper and grain are `Tools/UI/map_parchment.py` (Art/UI/Map), referenced by `MinimapSettings`; the look's numbers are the shader's properties.
  Sizes: `Resources/MinimapSettings`. Its reach is the player's Minimap Distance (Options › Gameplay, `GameOptions.MinimapReaches`: hidden, 30, 50, 75 or 110 m, 50 by default); the mouse wheel over the map steps it, and the camera ignores the wheel there (`MinimapHud.TakesWheel`).
- **Regions and named places (the Haven):** `WorldAtlas` (`Resources/Atlases/<scene name>`, so a scene without one has none: raids
  are laid out anew each time) holds a 512² grid of region indices over the terrain, each region's name and where to write it,
  and the named places. The world map draws the borders as one texture (a line where a cell's region differs from its east or
  north neighbour), the regions' names (smaller for small regions), and a star and name for each place found. `PlaceDiscovery`
  (made by `ExperienceTracker` when the scene has an atlas) finds a place when the player comes within its radius: once, told
  in words, kept in `JournalRecord.Discovered` and saved. `AgentScripts/BuildHavenAtlas.cs` bakes the atlas from the same
  `HavenWorldPlan` the world was generated from: the lake and meres (with a shore strip), the bog, the mountain, the meadows inside
  the recipe's Haven ring, and the Misty Woods split into one wood between each pair of roads, its borders following the roads,
  each named by the way it lies; the 27 points of interest are the places, a kind that stands more than once given a name per
  copy (`Names`). **Bake it again whenever the world is generated again**; `WorldAtlasTests.TheAtlas_IsTheWorldThatWasGenerated`
  says when it is stale.
- **Holding the land (the Haven's Reach, [Territory](../../../Docs/Territory.md)):** each region but home has a boundary stone
  (`WorldAtlas.Region.stoneAt`, beside a path near its middle, off water; `TerritorySpawner` stands them at runtime). Lighting one
  claims the region (the first free, then a Pact Rune each), and `TerritoryState` (on `SettlementState`, saved) keeps its hold,
  0-100, worn every turn (a dawn at home, `Seasons`, or a raid ending, `GameEvents.RaidFinished`), faster under blight. The forest
  gathers against the weakest held region and pushes after two turns unless a watch is held at its stone (`StoneDefence`) or rot's
  hearts are burned on raids (rumour `RotsHeart`, only while a push is coming: `RaidRumourDefinition` › Forest Pushing,
  `WeakenIncursionOutcome`). Held regions ask a task (hunt, gather, fish there; counted from `Killed` and `ExperienceTracker.Practised`
  at the player's region), bring renown (`HavenRenown`), and Secure ones a dawn tithe into the stash; corrupted nights come from the
  pushed or weakest land (`Territory.NightBearing` in `CorruptionNights`). What each region is like: `Resources/TerritorySettings`,
  written by `AgentScripts/BuildTerritory.cs`. Shown in the Haven window's Lands tab (`HavenLands`), on the world map, on entering a
  region and above the minimap (`RegionTitleHud`). In co-op the lands are the host's: a guest's copy comes with the settlement
  (`HavenSync.ApplySettlement`, then `Territory.MirrorArrived` redraws the stones), no turn passes in a guest's game, and what a
  guest does for them (a rune offered, task work, a place found, a heart burned) goes to the host's game (`Territory.ForHost`,
  `CoopLands`, `Territory.FromFriend`); a heart counts once a run, however many players burn it. Lighting stones and standing watch
  are the host's (`Territory.CanClaim`, `CanStandWatch`); the watch's creatures are shared as any of the host's are. The stones stay
  cold until the quest line opens them (`TerritorySettings` › Unlocked By, `Territory.Unlocked`): after the third raid the portal calls
  (`Story - The Cold Stones`, `WhenRaidsDone`) and starts **The Cold Stones** (hear it out, light a stone; every unlit stone is a
  `QuestWaypoint` for it), then **What the Land Asks** (a task, a rune, Secure) and **The Forest Answers** (started by the first
  push's warning); the land tells them through quest events on `TerritorySettings` › The story. `AgentScripts/BuildHavensReach.cs`
  makes the quests, events and the portal's stories and whispers in SafeHaven. `TerritoryTests`.

## Sound

`AudioManager` owns all of it, across scenes. Gameplay refers to `SoundDefinition` assets and calls `AudioManager.Play`.

- **The ears** are an `AudioListener` of the manager's, at the player's head and turned with the camera. The top-down camera is about 19 m from the player, so with the scene's listener on it a footstep (audible to 10 m) was silent. `AudioManager.UseEars` turns the camera's listener off whenever there is a player, on every scene change, and back on without one: there must only ever be one. Use `AudioManager.EarPosition`, never the camera, for anything about what can be heard. `AudioSettings › World Sounds Level` sits under everything positional, against the music and interface.
- **Voices:** `MaxSimultaneousEffects` is the limit. A sound nobody can hear takes no voice, nor does a repeat within `SoundDefinition.MinimumGap`. When they run out the lowest `Priority` gives way, the oldest first; `Background` (birds, footsteps) never takes a voice from anything, and `Important` (being hurt, a parry, warnings) only from its own kind.
- **Music:** `MusicMemory` keeps where a playlist was left for two minutes, so a short fight doesn't send it back to the first bar. Fights change the music in `CombatFadeSeconds`, the rest in `CrossfadeSeconds`, and crossfades are equal-power.
- **Pausing:** `AudioListener.pause` follows `GamePause`. `Configure` makes positional sounds obey it; music, ambience, weather, water and 2D sounds ignore it, so menus still click.
- **Creatures:** each `MonsterDefinition` has an Attack Sound (played by `MonsterAI.AnnounceStrike` as every blow winds up: a warning, so `Important`, with a caption), a Hurt Sound (not on the killing blow) and a Death Sound. `MonsterAttack` › Sound replaces the Attack Sound for one action (a howl, a call to the ground). Size is pitch: kin share clips from `Tools/Audio/creatures.py` (`Audio/SFX/Safe Haven Creatures`), and `AgentScripts/BuildCreatureVoices.cs` sets them up, with a `CreatureFootfalls` on what has a tread. `PresentationPolishTests` holds a new creature to all of this.
- **Importing:** clips of 60 s or more stream, those of 8 s or more stay compressed in memory (streaming can gap at a loop), the rest decompress. `AgentScripts/BuildAudio.cs` applies it and `AudioSystemTests` holds it. A new loop that follows the sliders should use `AudioManager.SteadyVolume`.

## Essence

What Cursed and Purified Essence buy (GDD §13.5, §16.4). The design rule is that everything is deterministic: an offer says what it costs and what it does, and it never fails or wastes essence. A risk is a stated price, written as a negative `StatBonus`.

- **Definitions:** `EnchantmentDefinition` (school, what it fits, cost, bonuses) and `EssenceSettings` (empower levels, skill ranks, the list of enchantments; saved by id through it). Built by `AgentScripts/BuildEssence.cs`, which also sets the altar's upgrades, the great building tiers (`BuildingLevel.essence`) and the two draughts.
- **Runtime state:** `ItemStack.Empower` and `.Enchantment` belong to the one item (gear never stacks) and go wherever durability goes, so a new way of copying a stack has to keep them. Skill ranks are in `CharacterProgress`, keyed by `SkillDefinition.Id`, and aren't touched by a talent reset. `SettlementState.PurificationBonus` holds the altar's speed, because `SettlementSystem` works the queue during raids when the altar isn't loaded; the altar sets it when it loads and when a building finishes.
- **Rules:** `GearPower` (bonuses, costs, Essence Find; `CanReforge`/`ReforgeCost` for moving empowering onto a higher-tier piece of the same kind at `EssenceSettings.ReforgeShare` of the levels' cost there, 2026-12-10 answer 16) and `AltarWork` (what can be done now and doing it; the move is an `AltarOfferKind.Reforge` offer on both pieces' Empower lists, enchantments stay put) are pure enough to test; `GearSet` applies `GearPower.BonusesOf`. `Combatant` drains life from `StatType.Lifesteal`; `LootOnDeath` adds `StatType.EssenceFind` to Cursed Essence.
- **UI:** `AltarWindow`, built in code the first time an altar is used. Empower, Enchant and Skills are one flow over `AltarSubject` and `AltarOffer`, so a new use is a new list of offers, not a new window. `CodeUI` holds the parts it shares with `HavenWindow`. `GearGlow` shows the work from outside: the colour of an item's frame in a slot and the glow on a weapon in the hand.

## Options

The Options screen (`UI/Options/OptionsScreen.cs`, built in code from `OptionsWidgets`) opens from the Escape menu and the main
menu. Tabs: Gameplay, Graphics, Audio, Controls, Accessibility. It only draws settings and writes them back.

- **A setting** is a `GameOption` in `Core/Options/GameOptions.cs` (toggle, slider or choice, with a label, a help line and a
  default), kept in PlayerPrefs because it is a preference and applies to every save. Adding one to its tab's list is enough
  for the screen to draw it; whatever it affects reads `Value`, `On` or `Index`.
- **Taking effect:** most are read where they matter (`CameraShake`, `CombatFeedback`, `PlayerInputHandler`, `DialogueBox`...).
  What has to be pushed is in `OptionsSystem`, a persistent system: at start, on scene changes and on `GameOption.AnyChanged`.
- **Graphics** (`GraphicsOptions`) work on a copy of the pipeline asset made at start; the project's assets are not changed and
  ambient occlusion on the shared renderer is put back when the game ends. The defaults are the Ultra preset, which is the
  game as authored: render scale 100%, 4x MSAA, 4096 shadows, Ultra terrain. Lower quality is only ever the player's choice.
- **Look** (bloom, motion blur, film grain, brightness) is a global override volume at priority 1000, so scene profiles stay
  as authored. Brightness uses Lift Gamma Gain, which no scene profile sets.
- **Display** (`DisplayOptions`) stores the size, not a list index. A change must be kept within ten seconds or it goes back.
  The Editor's Game view keeps its own size, so none of that shows there.
- **Controls** (`InputRebinds`): `Rows` lists what can be rebound; overrides go on the Input Actions asset and into PlayerPrefs,
  so `GameInput.KeyLabel` follows them. A key in use swaps with the other row. Escape is the game's own. While waiting for a
  key every map but UI is off.
- **Keys in text are named by their action**, never written as letters: "open the build menu ({key:Build})", "{key:Dismount} gets
  you down", "[{key:Interact}] Talk". `GameInput.Keys` (inside `WithRebinds`) turns each token into the key bound now, so a
  rebind, or moving a thing to another action (dismount went from E to X), changes no journal page, quest or line. A token is
  an action's name ("Interact", "UI/Advance") or a verb from `GameInput.Verbs` ("Dismount" -> Whistle, "Feed" -> Interact,
  "Gallop" -> Dodge); add a verb there rather than naming the wrong action. In a C# interpolated string write `{{key:Talents}}`.
  Every text that is shown goes through `GameInput.WithRebinds` (quest tracker, journal, dialogue, menus, messages, prompts).
  `AccessibilityTests` fails on a token that names nothing. `AgentScripts/KeyTokens.cs` converted the old "(G)"/"hold E" texts
  and can be run again on new data. Old bracketed default keys ("(B)") still follow a rebind, as before.
- **Controllers:** prompts follow the device in use. `InputDevices` watches `InputSystem.onActionChange`: a controller's
  button or stick switches every prompt to its buttons (Xbox, PlayStation or Switch, from the device's layout and maker;
  the Controller Buttons option can pin one, for Steam Input), a key, a click or a real move of the mouse switches back.
  `GameInput.KeyLabel` / `Keys` then give the pad's binding as an inline glyph (`<sprite name="xbox_buttonWest">`), and a
  token in brackets loses them ("[{key:Interact}] Talk" is "Ⓧ Talk"). An action with no pad binding shows its key. Voice
  lines (`DefaultKeys`) always say the keyboard's. `{key:Back}` is Esc or B. Text that caches its keys listens to
  `GameInput.KeysChanged` or compares `GameInput.KeysVersion`. The glyphs: `Tools/UI/controller_glyphs.py` draws
  `Art/UI/Controller Glyphs.png`, Safe Haven › Setup › UI › Build Controller Glyphs makes `Resources/Controller Glyphs`
  (TMP Settings' default sprite asset) and an always-on-top copy for prompts in the world. A label must have rich text on.
  The pad's layout (the keyboard and mouse are unchanged): LS move / L3 sneak (always toggles), RS camera / R3 weapon
  art and next arrow, RT attack, LT guard and aim, A dodge, B back (in the saddle: get down), X interact, Y and the d-pad
  the five abilities, Start the Escape menu. Tap or hold (`tap`/`hold` interactions, 0.3 s, on the pad bindings only):
  RB draws the weapon or opens the quickbar wheel, LB swaps weapons or opens the action wheel, View opens the bag or the
  windows wheel (`Player/WindowsWheel`). On a pad `CommandWheel` picks with the right stick and keeps the last pick when it
  springs back; its pad pages hold what has no button: actions (light, whistle or get down, rear and strike, companions,
  emotes, ping, camera style) and windows (character, abilities, skills, journal, map, Haven, build, tutorial). A wheel's
  choice of a polled action goes through `GameInput.Press`/`WasPressed`. `PlayerInputHandler` leaves the pad's gameplay
  buttons alone while `PadCursor` is up or a building is being placed; skills never cast in a conversation.
  Top-down the player faces where they walk, not the idle cursor; in a fight or aiming a bow the right stick aims instead,
  twin-stick style (`PlayerCameraController.StickAims`: when that framing doesn't orbit), and turns the view again when exploring.
- **Tabs on a pad** (`PadTabs`): a window with tabs registers how to step them and where they are; while the pad cursor is up,
  LB and RB turn the front window's tabs (journal, Haven, build menu, altar, options, the bag's and stations' recipe
  categories), with the bumpers' glyphs drawn at either end of its tab row. A new tabbed window: `PadTabs.Register` in
  OnEnable, `Unregister` in OnDisable.
- **PadCursor** (a game system): in windows, the Escape menu, the map and menu scenes the left stick moves a virtual
  `Mouse` device (A left button, X right, right stick wheel; triggers are the split and discard modifiers), so every
  mouse-made window works unchanged; navigation events are off meanwhile, and it starts on the selected button. Not in a
  conversation, a wheel or a rebinding. On a pad the system pointer hides. `InputDevices` ignores its device.
- **Building on a pad** (`BuildPlacer`): RT places (hold and walk for a line), LB/RB turn a step, LT held fine-turns, Y
  held places freely, B cancels. Top-down the spot (`CameraPointer.PadTarget`) starts ahead of the player and the right
  stick moves it within reach (the camera leaves the stick alone, `BuildPlacer.UsesPadSpot`); a disc marks it while
  picking a building. In the action view the crosshair aims.
- **Rumble** (`ControllerRumble`, a game system): `CameraShake.Add` rumbles too, plus pulses for the player's parry and a
  bite; Controller Vibration option; stops when paused or unfocused. Numbers for all of this: `ControllerSettings`
  (Resources, Systems Editor › Controller).
- **Accessibility:** Sound Captions (`SoundCaptions`, a persistent system: `SoundDefinition` › Caption, with the side it came from), Rarity
  Letters on item slots, Damage Taken and Parry and Dodge Timing (`GameOptions.DamageTakenShare`, `TimingShare`). An assist in use is written to
  the playtest log as an `Assist` row, so a helped run can be told from another.
- **Not in here:** audio volumes stay in `AudioManager`, camera styles in `CameraPreferences`; the screen uses them directly.

## Conventions

- **Data vs. behaviour:** authored values live in ScriptableObject definitions, which are never changed while playing.
  Runtime state lives in plain C# classes (`ItemContainer`, `QuestLog`, `RaidSession`) owned by a component or
  `GameSession`, which keeps rules testable without a scene (`Editor/Tests`).
- **Enums that are saved or serialized:** add values at the end and never renumber.
- **Statics:** the project enters Play mode without reloading scripts, so static state must not leak between play
  sessions. Either reset it in a `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` method in the same class
  (`GameSession`, `GameEvents`, `Player`), or make it a registry that objects add themselves to in `OnEnable` and
  remove themselves from in `OnDisable` (`MonsterAI.Active`, `Interactable.Active`).
- **Listeners** subscribe in `OnEnable` and unsubscribe in `OnDisable` (or `OnDestroy` for persistent systems).
- **UI text** is TextMesh Pro (part of the uGUI package in Unity 6). Fields are typed `TMP_Text` and components are
  `TextMeshProUGUI`; don't add legacy `UnityEngine.UI.Text`. For an outline or shadow, use the material presets in
  `TextMesh Pro/Resources/Fonts & Materials` instead of the old Outline/Shadow components.
- **Hand-written URP shaders** (`Shaders/*.shader`) must declare the Forward+ reflection-probe keywords
  (`_REFLECTION_PROBE_BLENDING`, `_REFLECTION_PROBE_BOX_PROJECTION`, `_REFLECTION_PROBE_ATLAS`), as `LayeredLit` and
  `TreeWind` do. Without them, a renderer with a `MaterialPropertyBlock` (hit flashes, `SurfaceLayerController`) is
  drawn outside the SRP batcher with no reflections and turns noticeably darker.

## Generated models from LocalSpawn

LocalSpawn (the Local Generator app) exports models as GLBs into `Models/Generated/<asset>/`. `Editor/LocalSpawnMaterials`
makes glTFast import them with the project's shader instead of `Shader Graphs/glTF-pbrMetallicRoughness`:
**Safe Haven/Layered Lit** by default (base colour, normal, glTF ORM map, emission, plus two live layers), or the
shader named in the model's sidecar `<model>.material.json`. glTFast's importer has no setting for this, so the class
wraps glTFast's default material generator (reinstalled before every GLB import). Trees in `Models/Generated/Vegetation`
keep the Tree Wind flow unless they have a sidecar; cut-out or transparent materials keep glTFast's shader.

The sidecar (written by LocalSpawn's 3D export from the material editor's **Unity material** row) holds the shader, its
values (linear colours, floats, keywords), texture paths (the model's `_BlendMask.png`, layer sets in
`Art/Generated/SurfaceLayers/<name>/`) and the layer names (material tags `SurfaceLayer1/2`). Changing the sidecar or
a texture it names reimports the model. `SurfaceLayerController` finds layers by those tags, so
`GetComponent<SurfaceLayerController>().FadeTo("Moss", 1f, 30f)` grows the moss on any exported model.
`Editor/LocalSpawnPreview.Render` renders a model with its real material in a preview scene (LocalSpawn's
**Preview in Unity** calls it through the Unity CLI). Tests: `Editor/Tests/LocalSpawnMaterialsTests`.

GLB is the recommended format. FBX/OBJ exports in `Models/Generated/` get the same sidecar plus their maps as separate
files beside the model (`<model>_BaseColor.png`, `_Normal`, `_ORM_...`/`_MetallicRoughness_...`, `_Emissive`);
`LocalSpawnModelImport.OnPreprocessMaterialDescription` applies it through Unity's model importer and imports those
maps with the right settings (normal map, linear ORM). Multi-material FBX/OBJ keep Unity's own material.

| I want to... | Do this |
|---|---|
| Give an exported model another shader or values | LocalSpawn: Materials editor › Layers › **Unity material**, then 💾 Save + export model. In Unity, editing the model's material is not kept: it is rebuilt on reimport |
| Grow moss or rust on an object from code | Add `SurfaceLayerController` to the object and call `FadeTo("Moss", amount, seconds)` / `SetAmount` |
| Use a new custom shader for models | Put it in `Shaders/` with URP Lit's property names (`_BaseMap`, `_BumpMap`, `_ORMMap` + `_ORMMAP`, `_EmissionMap`, `_EmissionColor`); LocalSpawn lists it automatically |

## Fire

Flames are the **Fire** shader (`Shaders/Fire.shader`, set up by `AgentScripts/BuildFire.cs`). It is additive, procedural (no textures) and HDR, so the bloom glows round it. The flames lick upward and flicker, yellow at the heart, orange and then red at the tips, and lean with the wind; each fire is out of step with the others. It has two modes:
- **On a mesh** (the default): the round mesh the fires have always used (a Unity sphere) is pulled up into tongues. `StationFire.mat` uses it, so every torch, campfire, furnace, fire arrow and the prologue's fires burn with it.
- **Flame From UV** (`_FIRE_UV`): the flame is shaped in each particle's or quad's UVs. The festival bonfire's flame particles use it (upright, low and dense: `BuildFire.Upright`). Add **Face Camera** (`_FIRE_BILLBOARD`) for a lone quad.

The light is the fire's `LightFlicker`: warm yellow (1, 0.8, 0.46), sliding towards a deeper orange as it dims. It wanders a few centimetres so shadows move (only when the light has its own child object). With **Sparks** set, motes rise from it (`Resources/Fire Sparks`); the campfire, standing torch, hand torch, camp and bonfire have them.

## Co-op (multiplayer)

Up to four players play together; one hosts (`MultiplayerSettings`, Resources; Systems Editor › Co-op). Built on **Netcode for GameObjects** (host-authoritative listen server). With the Steam client running, sessions go through **Steam**: `SteamPlatform` starts Steamworks.NET (app 480 through the SteamAppId environment variable), `SteamLobby` opens a friends-only lobby holding the host's Steam id and protocol version, friends join from an overlay invite, "Join Game" in their friends list or a `+connect_lobby` launch, and traffic goes over Valve's relay (SteamNetworkingSockets transport: no IPs, no ports). Without Steam, sessions fall back to **Unity Transport** by IP/LAN. Steam code compiles only while the Steamworks.NET package is present (`SAFEHAVEN_STEAM`). Decided with the user: visitors may help in a Haven with the host's approval, raid loot is personal, Steam app 480 until the game has its own.

**The approach: friends beside you, not a networked player.** The player you control stays the ordinary single-player `Player` (all 60 components, `Player.Current`), run entirely on your machine. Co-op adds friends beside it:
- `CoopSession` (a game system) is the connection only: it owns the NetworkManager, made in code with Netcode's scene management **off**, so each game changes scenes on its own, and runs the **parts** of co-op through one life (`ICoopPart`: `Begin(CoopLink)` when a session starts, host or guest; `Tick` every frame while connected, each part pacing itself; `FriendLeft` on the host; `End`). The parts: `HavenShare` (the world for visitors, its changes, the settlement and the hour, and when a visit ends), `VisitorAccess`, `RaidsTogether` (following the host, raid news, extracting together), `CoopCreatures` (with `CreatureHost` and `CreaturePuppets`, one role per side), `CoopDowned`, `CoopPings`, `CoopLessons`, `CoopLands` (what a guest does for the host's lands, Territory), `CoopDrops` and `CoopHud`; a part failing in `Tick` is logged and the others go on. `CoopLink` holds the named messages every part uses (to the host, to a guest, to every guest but one, or passed on by the host for a guest), all on one reliable ordered channel unless a part asks for unreliable; `CoopPlace` is where a player is (scene, and in a raid its run). `Host`, `Join(address)`, `Leave`; joining needs the same `ProtocolVersion` and a free place. While a session runs, `GamePause.FreezesTime` is off: the Escape menu blocks your input but the world keeps running. The Escape menu's Co-op button opens your game to friends, closes it, or leaves.
- `NetworkPlayerAvatar` (the Network Player prefab, one per connection, lives across scene loads): on its owner's machine it publishes a `PlayerLookState` (name, character-creation body, gear by slot, held item, scene — ids only, a network variable) and sends `PoseSnapshot`s (position, facing, `AnimatorFrame`) 20 times a second, unreliable. Elsewhere it draws a `RemotePlayerBody` when the friend is in the same scene. A fishing line is a third value, `FishingLineState` (phase, where it was cast from and landed, the server time it was cast, the reel's progress in 32 steps; one byte when no line is out), written when it changes; friends draw it with the same `FishingLine` view on the friend's body (`RemoteFishing`), so the float arcs, bobs, dips at a bite and is reeled in for everyone. A raid companion travels the same way: `CompanionLookState` (who, and whether they are down) with their own poses beside the player's; friends draw them from the resident's own model with their animations and weapon (`RemoteCompanion`, built through `CompanionBody` as in the owner's game), and "[E] Help up" on a friend's downed companion asks the owner's game to get them up (`HelpCompanionUpRpc`; `FriendRevive` takes what helping does).
- `RemotePlayerBody`: a modular body built in code like the character preview (Animator with the player's controller, `ModularCharacter`, no player components, clip events off), dressed by `PlayerLook.Outfit` (the same rules as your own outfit), holding what they hold, with their name over them.
- `PoseBuffer` draws friends `InterpolationDelay` behind the shared server clock, between the two poses around that moment; a big gap is a teleport. `AnimatorMirror` sets the friend's parameters and blends any layer into the state their game is in, which covers triggers and code-driven cross-fades.

**Visiting a friend's Haven** (`HavenVisit`). A save divides into the *world* (`world`, `settlement`, `stash`: the host's) and the *character* (`player`, `progress`, `appearance`, `quests`, `happenedEvents`, `playtest`: yours). Once a guest is connected they ask for the Haven (`SafeHaven.WorldPlease`); the host sends `HavenVisit.WorldOf(SaveGameService.Capture())` (no character of theirs), gzipped and in 4 KB pieces (`WorldTransfer`, fragmented reliable messages). The guest keeps their own game in memory as *home* and plays `Combine(hostWorld, home)` through `SaveGameService.TryPlay`, beside the host (or at the Haven's arrival point when the host is on a raid). Saving while visiting writes `KeepHome(home, now)`: the guest's own journey with their character as it is now, never the host's world. Leaving, or the host closing, plays `KeepHome` again: home with what the character gained. The host's hour follows every 5 s (`SafeHaven.Clock`). Raids, ward breaches and loading a save are refused while visiting (`HavenVisit.Refusal`); a guest's own game doesn't run the host's settlement (`SettlementSystem` waits) and a guest crafts and builds only from what they carry (`MaterialPool` leaves out the stash and carts).

**Keeping the Haven in step** (`HavenSync`, `SafeHaven.Entities`). Every half second each side compares its loaded `SaveableEntity`s' `SharedMark` with the last one seen and sends the ones that changed, were created by play (`SaveableEntity.Created`), or are gone, in their save format (`SaveMapper.ToData`/`ReadInto`), gzipped and halved until each message is under 4 KB. The host's game has the last word: it applies a guest's changes without noting them as seen, so its next look sends the result to everyone, the sender included, and two players changing the same thing at once end with the host's. The receiver writes them into its `GameSession.World` (also when that place isn't loaded, say the host is on a raid) and onto the loaded objects (`SaveableEntity.ApplyShared`, `PersistentScene.Recreate`), noting their marks so nothing echoes back; the host passes a guest's changes on to the other guests. Components say how they are shared with `ISharedState`: nodes compare only gathered-or-not, felled trees which trees are down, buildings level, payment and whole seconds of work, health its whole points; the explored map, the clock and story scripts stay each player's own. Restores run again on live objects, so `ResourceNode` grows back and dropped items and carts replace what they hold; felled trees add up between games (each grows its own back on its timers), so a friend's list never stands a tree felled here back up. The host moves anything saved with its position; guests move only what was placed while playing. Whoever changed something last wins. All co-op messages share one reliable sequenced channel, so changes never arrive before the Haven they belong to.

**The settlement is the host's, mirrored** (`SafeHaven.Settlement`). Every 2 s the host compares its settlement as save data (purifying and workshop progress left out, so ticking alone sends nothing) and sends it when it changed; a guest takes it on in place (`SettlementState.TakeOn`, a reflective field copy that keeps the object, so `Changed` listeners such as residents, the portal and the ward marker stay subscribed and redraw). The guest's game doesn't run the host's settlement: `SettlementSystem`, `HavenProgress` (renown and rank), `HavenRequestBoard` and `CorruptionNights` wait while visiting. Decisions that would change it are the host's and are refused before anything is paid (`HavenVisit.LeftToHost`): residents' jobs, repairing the portal, strengthening the ward, the altar, trades and workshop queues.

**Raids together: friends follow the host** (`RaidInvite`, `SafeHaven.RaidOpen`/`RaidClosed`). A guest can't open the portal themselves (`HavenVisit.RaidRefusal`). When the host goes through, `RaidLauncher.Launched` hands `CoopSession` a `RaidInvite` (raid, seed, tier, modifier ids, sparks, size, extra seconds, extraction cut, foretold count, length), sent to the guests; the portal then offers "Follow (host) to (raid)" while the host's run has a minute or more left. `RaidLauncher.TryFollow` builds the same run (`Build`/`FromInvite`, shared with launching), so the seed generates the same map, with the follower's own gear and nothing paid; their clock starts where the host's stands. Loot caches roll their own (personal loot). A follower returns to the host's Haven, and their save on the way in keeps `raidUnderWay`. Friends see each other in a raid only on the same run (the avatar's place is scene#seed).

**Creatures in a shared raid, and in the host's Haven during a visit, are the host's** (`CoopCreatures`, `MonsterAI.Remote`, `FriendHitbox`). In the Haven the host's game runs its mob zones' creatures whenever friends stand there; a visitor's game makes none (its `MobSpawnZone`s hold off, so their emptiness isn't a clearing) and takes the host's over 2 s after the host leaves (quietly), giving them back when the host returns. The host numbers each creature and tells each friend on the same run (avatar place scene#seed) of those within 90 m, by prefab id (`SaveableEntity.PrefabId`; every raid creature has one, the prologue's Expedition ones don't), then ten times a second their position, facing, speed, state, health and whom it is after (unreliable, 54 to a message), each strike with whom it is at (once a string: its first blow carries the combo and hold the host's creature rolled, `MonsterAttacks.PlayAsPlanned`, so a puppet plays the same follow-ups and doesn't restart on each), and each death. In the host's game a friend's body has a `FriendHitbox` (player layer, a priority target) so creatures notice, chase and strike friends; it takes no damage there. A friend's game removes its own creatures and stops roaming spawns (`CoopCreatures.FromHost`) and builds the host's as puppets (`MonsterAI.MakeRemote`: no thinking, no path finding, follows poses). A strike plays out in the friend's game against where they really are, so it lands or misses fairly. For that the puppet has to be the host's creature in everything a strike reads: it is readied with the raid's and the stage's strength as it is built (`RaidCreatures.Prepare`, or a tier IV creature hits a friend as a tier I one does), a charge travels over the NavMesh without its agent (`MonsterMovement.Detached`), a strike at someone else goes where the host's went (the strike carries where it is aimed, and the puppet lets go of any target of its own), summons are left to the host's game, and whether it is unaware is read from the host's state and whom it hunts (`MonsterAI.IsRemoteUnaware`: its own senses never look, so by them every blow was an ambush). A friend's blows show at once but can't kill (`Damageable.HealthFloor` 1); they go to the host (`CreatureHit`, the friend's own and their raid companion's), are applied there past the creature's guard, which the friend's game has already asked (`Damageable.ApplyJudged`, told how it took it, so poise broken through a raised shield breaks the guard and counts toward the splinter; with the blow's strike kind, `DamageInfo` › stated strike, so blunt, slash and stab resistances hold; a splintered shield shows on every puppet, pose flag `ShieldBrokenFlag`; statuses sent to the host tick only there, `StatusEffects` skips a puppet's own ticks), and provoke the creature onto the friend (`MonsterAI.ProvokedBy`). Only a blow that kills carries the host's name there, when the host had struck it too. A stagger is the host's: its creature's poise is what blows wear down, and the Staggered state shows on every puppet; a stagger begun in a friend's game (their parry, a finishing blow holding it) is sent (`CreatureStagger`, `MonsterAI.RemoteStaggered`) and stands there meanwhile. A death on the host finishes the puppet (`Damageable.Finish`, which takes what health is left past any defense or invulnerability, so the number shown is what it had), with the friend as killer when they had a hand in it, so the kill, experience and loot (given straight to the killer's bag by `LootOnDeath`) are theirs; the host likewise gets the kill when a friend's blow finishes what the host had hit. If the host leaves the run first, the puppets become the friend's own creatures (`MonsterAI.MakeLocal`), and the rest of the map is filled again (the user, 2026-11-16): every creature `SpawnGroup.PlaceAt` skipped is made where its own rolls put it, beyond the 90 m the host's were handed back in (`SpawnGroup.PlaceSkipped`, `CreaturePuppets.RefillTheRaid`), readied as one player's raid readies its own (`RaidCreatures.Prepare`: the tier's and the stage's strength, no party share, which is only ever the host's game's). Puppets are drawn on the session clock 0.15 s behind (`PoseBuffer`, snapshot interpolation; a pose after a quiet spell starts from where the creature stood). Each strike carries its time and where it began: the puppet steps there before striking, and a strike more than 0.6 s late is dropped. A friend's game makes no creatures of its own while the host sends them (`MonsterAI.SpawningRemote`/`SuppressedByHost`, removed as they wake). Poses are 19 bytes (id, exact position, facing, speed, state, health and whom it is after in a byte each: nobody, this friend, or someone else on the players' side, `MonsterAI.RemoteHunt`, so a puppet's `IsEngaging(player)` and `IsHuntingPlayerSide` drive the friend's outline, combat music, overhead bars and parry and backstab rules as the host's own creatures do) and sent only for creatures that moved or changed, at least once a second each, and three times a second beyond 40 m: about 0.4 KB/s for a dozen and a half creatures where it was 4 KB/s. A friend's game makes no raid creatures at all, not even for a moment: `CreatureSource.Remote` (an `IRaidCreatureSource`, set by `CreaturePuppets`) makes `SpawnGroup.PlaceAt` skip creatures after the same rolls (the rest of the layout lands where it does in the host's game), set-piece guards and roaming spawns stay in the host's game, and what the friend wakes is asked of the host: an extraction beacon's alarm by its group's hierarchy path (`CreatureWake`, `RaidGenerator.FindGroup`), an event's creatures by prefab id (`CreatureCall`, within 60 m of the friend). The host fills them there and sends them after the friend (`RaidDirector.Wake`/`PrepareSpawned` with a `prey`). While hosting friends, hit-stop and slow motion leave time alone (`GamePause.TimeIsShared`, set by `CoopSession`): the host's time runs the creatures friends fight. A creature removed without dying (a roamer left behind) is sent as gone (`CreatureGone`), and a friend whose place changes (died, went home, came back) is told of everything again. An elite's affixes travel with it by name, and the friend's game makes the same elite of its puppet (`EliteCreature.Make`, scaled by its own raid's multipliers): same title, ring, size and behaviours, which act in the friend's game as strikes do. A boss comes as a puppet of its prefab with its own `BossEncounter`, so the bar, music and phases follow its mirrored health; its defeat counts in the friend's own Haven too (`HavenVisit.BossBeatenHome`), with its line and skill on their own first win.

**Wire format and cost.** `MultiplayerSettings.ProtocolVersion` is the asset's version plus `WireFormat` (raise it whenever a message changes), so mismatched builds are turned away cleanly. Every message is a struct (`INetworkSerializable`, mostly in `CoopCreatures.cs` and beside their senders) written and read whole (`WriteNetworkSerializable`): `CoopWireTests` fingerprints their fields, so a field added or dropped fails until the format is raised, `CoopMessageTests` round-trips every struct field by field and forbids `WriteValueSafe`/`ReadValueSafe` outside a `NetworkSerialize` (Docs/BugPatterns.md, guard 2; since format 28). Friends' poses carry animation weights and parameters at half precision (bools already as bits) and their arrays come from `FramePool`, handed back as the pose buffer drops frames, so receiving makes no garbage. Places are compared as fixed strings, worked out once per scene or run (`CoopCreatures.PlaceKey`). The world for a joining friend is packed on the main thread on purpose: it and the changes after it go out in order on one channel, and packing it elsewhere would let changes overtake it.

**Downed and helped up** (`CoopDowned`, `FriendRevive`, `SafeHaven.HelpUp`). While a friend who is standing is on the same run, the player's health is held at 1 (`Damageable.HoldFloor`: several holders, the highest counts, so a Deathless relic and this rule never undo each other). Reaching it knocks them down at the next look (after a relic has had its say): invulnerable, no input, lying as the dead lie (`PlayerAnimationController.SetDead`, mirrored to friends), left alone by creatures (`MonsterTargeting.CanTarget`, `FriendHitbox.IsDown`), and their look says `Downed`. Friends see "Help up" on their body and hold E (`MultiplayerSettings.HelpUpSeconds`); the help goes to them (through the host for a guest) and they get up with `HelpedUpHealth`. They die after `BleedOutSeconds`, or 3 s after no friend is standing on the run, and the raid ends for them as any death does. Alone, a killing blow kills as always.

**Joining late and leaving mid-raid.** The host keeps its run's `RaidInvite` while the run lasts; a friend who joins while the host is out gets it right after the Haven (`TellOfRaidUnderWay`, with the seconds already gone), so the portal still offers to follow. A session that ends during a friend's raid (they leave, the host closes or quits, the connection drops) doesn't cut the run short: their creatures become their own (`CoopCreatures.Reset` hands puppets back) and the trip home waits until they are back from the raid (`CoopSession.EndVisit`).

**Playing together** (`CoopPings`, `PartyHud`, raid news). Each friend on the run adds `MultiplayerSettings.CreatureHealthPerFriend` (60%) to every creature's health in the host's game (`CoopCreatures.ScaleForParty`, a stat modifier; health keeps its share). The Ping key (Player/Ping: Y, or the mouse's forward button) marks what is under the crosshair, an enemy or a spot, for everyone in the same place: a label in the world and a mark on the minimap for 8 s, one per player. Friends show on the minimap (pinned at the edge when far, red when down) and in the party panel at the left edge (name, health from their look, distance, "Down!" or "Elsewhere"). Each fall in the same raid leaves `BleedOutPerFall` (70%) of the last bleed-out, down to `ShortestBleedOut`. Friends hear how each other's raids ended (`SafeHaven.RaidNews`). The host can take back every yes from the Escape menu (`VisitorAccess.RevokeAll`); a guest with the stash open sends what they just changed and the stash closes.

**Down, watching, handing over, getting out together.** Down, a player crouches and crawls at `CrawlSpeed` (the input handler is off, which turns the Player map off, so only Move is switched back on; nothing while paused) and sees the seconds left and any friend helping, with their progress (`DownedHud`; `FriendRevive` sends `SafeHaven.Helping` as E is held or let go). Going down is decided the frame after the blow (a Deathless relic heals within it), before regeneration can lift health off the floor. Friends see "Name · Down!" or "· Fallen" over them; creatures leave the down and the dead alone. A death with a friend still standing on the run hands the raid's finish to `CoopSpectate`: the camera follows a friend (`PlayerCameraController.Watch`), Dodge for the next, Interact to head home, and it ends by itself when nobody is left standing or the session ends. What a player drops on a raid lies in every friend's game on the run (`CoopDrops`): a pickup asks the host, who lets one player at a time take it, and what is left or that it is gone goes to everyone; a friend who leaves mid-pickup frees it. Extracting beside a friend, or within the minute after them from the same raid, gives `TogetherExperience` for each (up to three); the party panel shows "Got out", "Fell" or "Caught" for friends whose raids ended.

**What a visitor wins stays theirs.** Quests count a visitor's own deeds, not the host's Haven: a build objective that counts standing buildings counts none while visiting (what they build there still counts). A traveller a guest rescues on the host's raid joins the guest's own Haven (`HavenVisit.RescuedHome`, into the home game that saving and going home write), and a boss they help bring down counts as beaten there too (`BossBeatenHome`); its defeat line and skill come on their own first win, whatever the host's Haven has seen.

**Building and the stash take the host's yes** (`VisitorAccess`). A guest opening the build menu or a stash chest asks (`SafeHaven.Ask`); the host is told and answers from the Escape menu ("A Friend Asks", on the confirm page), and a yes lasts while the guest stays (`HavenVisit.MayBuild`, `MayUseStash`). Building needs nothing more: it reaches the host through `HavenSync`, paid from the guest's own materials. The stash goes through `StashShare`: the host's is the real one and is sent whole (`SafeHaven.Stash`) when a guest is let in and whenever it changes; a guest sends only what they put in or took out, by item kind and condition (`SafeHaven.StashChange`), so the host's workshops keep filling it meanwhile. Changes are numbered, and a guest takes on the host's stash only once it includes their latest, or a stack just taken could show again for a moment and be taken twice. Steam is off in the Editor by default (`MultiplayerSettings.SteamInEditor`): while on, Steam treats the Editor as the running game and closes it when Steam shuts down.

Testing: `CoopTests` (edit mode). Live, one Editor can host and run a second NetworkManager as a guest over 127.0.0.1 (Netcode allows several in one process). Multiplayer Play Mode instances tagged "Host"/"Guest" start a session on their own once they have a player and always save to a throwaway folder; each instance is a whole Editor, so check free RAM first.

**Horses together** (`CoopHorses`). Whoever has a horse in hand runs it, and every other game draws it. A horse's *keeper* is the player who rides it, has it on the lasso, has its menu, bags or name open, or has it following or coming to their whistle; `CoopHorses.TakeInHand` (from `PlayerRiding.Mount`, `HorseLasso`, the horse's menu, `HorseWhistle`, and `HorseTaming` for the tamed copy) takes it at once in that game and the host settles it (`SafeHaven.HorseClaim`, then `HorseKeeper` to everyone, or `HorseRefused` to a player who was too late: whatever they began stops). With no keeper a horse is run by the game that made a copy drawn elsewhere (a wild horse, a horse brought on a raid), else by the host when the host is in that place, else by each game on its own. A guest lets go 1.5 s after nothing holds it (`HorseLetGo`, with its whole state, health and where it stands; a horse that followed them is left grazing); leaving the place with one in hand lets it go too, as it last was. The runner sends `HorsePoses` (unreliable, 15 a second while it moves, is ridden or fights the rope, 4 otherwise; about 75 bytes: position, facing, `AnimatorFrame`, health, stamina, whether it is ridden (seated or climbing on), roped or dead, the rope's strain, the Animator's speed) and `HorseState` whenever `Horse.ShareMark` changes (everything a copy needs, `Horse.CaptureShared`: 0.6 KB wild, about 2 KB tamed with its bags), and everything again when a friend arrives in the place. A guest's messages go through the host, who passes them on. Other games draw it as a puppet (`Horse.SetPuppet`: `HorseMotion` neither thinks nor uses its agent, `Damageable` is held unhurt, its hoofbeats come from how fast it is put along; a death there only fells it, and the runner's game drops its gear). A horse of the Haven's world is the same object in every copy (its key is its save id's hash, `KeyForSaveId`); a wild or raid horse is made from its prefab, and `HorseGone` takes it away. A friend in the saddle is put on the puppet's seat (`CoopHorses.SeatOf`, in `NetworkPlayerAvatar`), and a friend's lasso is drawn to it. HavenSync shares only that a horse was made or is gone (`SaveableEntity.SyncedElsewhere`): where it is and its components travel live from its runner, which a lagging copy would otherwise send back. Ownership: `Horse.OwnerId` is the taming journey's id (`GameSession.Playtest.Id`; empty for older horses, which are the Haven's own) and `Horse.IsMine` gates the owner's actions in its menu, the stable, the trader and the whistle; a friend doesn't grow its bond. A visitor's horse goes home with them: `HavenVisit.KeepHome` copies the horses their journey owns from the host's Haven into their own, marked to arrive (`Horse.ComingHome`: it grazes near their portal at the next load), and the host's game removes them when that guest leaves (`HorseHello` tells it their journey). The kicks and charges of a horse a friend runs reach the host's creatures as their own blows (`CreaturePuppets.IsMine`). `KnightSteed` reads its speed from how it moves, so a knight puppet's horse walks and gallops too. Wire format 22. Tested by `CoopHorsesTests` and two Play probes in one Editor, with a second NetworkManager as the guest: a claim and a refusal; a 6 m ride followed to the centimetre with the body on the saddle; a let-go with a new name and health; a friend's wild horse drawn, roped and gone; a visitor's horse leaving with them.

**Co-op by default: three ways in, so a new system needs no networking of its own** (researched 2026-11-12). The closest model among the games looked at is Valheim's: every networked object's state is one key-value record that is also its save, one machine simulates each object, and a client claims ownership before it acts on one. Netcode's own answer, *distributed authority* (owner-authoritative objects with ownership transfer), runs only on Unity's cloud session service, a beta that will cost money, not over Steam's relay. Don't Starve Together's answer is a hand-written client "replica" of every component, which is discipline rather than a default. Safe Haven already has Valheim's shape, so the rules are:
1. **What is saved is shared.** A `SaveableEntity` and its `ISaveable` components reach friends through `HavenSync` with nothing added: a new building, node, chest or prop works in co-op as soon as it saves. Only say what isn't shared (`ISharedState`: timers that only count down, a player's own map) or what is shared another way (`SaveableEntity.SyncedElsewhere`).
2. **What moves by itself has one runner, and the others draw it.** Creatures (`CoopCreatures`: the host's) and horses (`CoopHorses`: whoever has it in hand) are run in one game and drawn as puppets elsewhere from poses (`PoseBuffer`, `AnimatorMirror`) and state. Before a player acts on such a thing they take it in hand (`CoopHorses.TakeInHand`, Valheim's ClaimOwnership). The next thing that walks, sails or is led (a boat, a pet, a cart that drives itself) should follow the horses: when there is a second user, lift the keeper, pose and state parts out of `CoopHorses` into a shared base rather than copying them.
3. **Decisions about the Haven are made where it is kept.** A feature pays from the player's own materials, then calls `HavenDecisions.Do("name", args, paid)`; the change itself is a static method marked `[HavenDecision("name")]` that edits `GameSession.Settlement` and returns `Outcome.Made(text)` or `Outcome.Refused(why)`. At home it runs at once; visiting, `CoopDecisions` runs it in the host's game (`SafeHaven.Decision`, then `DecisionAnswer`), the settlement mirror brings the result, and a refused payment comes back (`MaterialPool.GiveBack`). Arguments are ids and numbers, and a decision checks that the state the player saw still holds (the ward level they paid to raise). Made this way: raising the ward, improving the portal, purifying at the altar, giving and pausing residents' work. Still refused for visitors (`HavenVisit.LeftToHost`) because they touch the host's stash or story: trades and the horse trader, workshop queues, repairing the portal.
What a player alone owns (their bag, skills, quests, map) needs nothing; what belongs to their own Haven while visiting goes through `HavenVisit.ChangeHome`. A new co-op message raises `MultiplayerSettings.WireFormat` and adds its fingerprint to `CoopWireTests`. The live check for a new shared feature: host in Play, a second `NetworkManager` in the same Editor as the guest (as `CoopLiveTests` does), its `CustomMessagingManager` reading what the host sends and sending what a guest would.

**Not yet:** a real join through Steam, and a visit between two machines, are untested here (they need a second account or PC; the parts were tested in one Editor). Guests make the Haven's decisions through `HavenDecisions` (the ward, the portal, the altar, residents' work), but not yet trades or workshop queues. A friend's companion is never a creature's target in the host's game (only caught by what strikes near it), and a boss fight hasn't been played through together yet. Horses: a wild horse's trust is won only by the host's player coming to it crouched with barley (the host's game runs wild horses; barley a player put down on the ground works for anyone); while the host is away from the Haven each guest's game runs its horses on its own, and what they do then isn't kept; a visitor brings no horse through the portal; the guest's side of horses (puppets made from a state, the seat, the rope) was checked by having the host's game draw a guest's horse, not in a second game. The puppet's side of a fight (charges, strikes at others, staggers) was checked in one Editor by driving a creature as a puppet, not yet between two games. Next: a playtest on two machines (Steam join, a visit, a raid together).

## Editor memory

The forest and mountain packs bring hundreds of 4K/8K textures, and the Editor held 10+ GB. Three things keep it down:
- **Editor texture cap** (`EditorTextureCap`, Safe Haven › Editor › Light Textures in the Editor): Unity's import override caps the Editor's own copies at 2048 (local Library only). `SafeHavenBuild.BuildWindows` lifts it for the build; any other build with the cap on stops with an explanation.
- **Texture streaming** (`AgentScripts/StreamLargeTextures.cs`): the large textures the game uses stream their mips (both quality levels, 2 GB budget on PC), so the game and the GPU keep only what the camera needs.
- **After Play** (`PlayModeMemory`): with no domain reload a session's assets stayed loaded (about 2 GB per Play); they are unloaded when Play ends.

Import workers are limited in the local Editor user settings (2 at most, none kept on standby).

## Look and lighting

| To change | Edit |
|---|---|
| Color grade, bloom, vignette of Safe Haven / the raid | `Settings/Rendering/Volumes/SafeHaven_Volume` / `MistyWoods_Volume` (each scene's Global Volume uses one) |
| Sun, ambient light, fog | The scene's Lighting window (Environment) and its Directional Light |
| Anti-aliasing, shadow quality, HDR, render scale | `Settings/Rendering/PC_RPAsset` (Mobile_RPAsset for the Mobile quality level). Shadows are fitted to the top-down camera (14–28 m away, the ground 16–30 m from the lens): 4 cascades at 0.24 / 0.42 / 0.66 of 50 m (2026-11-18, Docs/LookAndFeelResearch_2026-11-18.md 3.1), so the play area has cascades of its own; over the shoulder and in cinematics `GraphicsOptions.UseNearShadows` (called by `PlayerCameraController`) swaps in near splits (0.08 / 0.22 / 0.48) on the runtime copy. Lowering quality for frame rate belongs in player options, not these defaults |
| A heavy model's triangle count (Local Generator trees reach 100k) | **Safe Haven › Setup › Art Pipeline › Simplify Model Meshes** (`Editor/Environment/ModelSimplifier`): picks a Unity mesh-LOD level per mesh, bakes it to `Simplified/` beside the prefab and points the prefab at it (vertices and wind data kept; level 0 restores). Trunks and rocks simplify well; leaf cards lose whole cards, so leave leaves alone. The oak trunks round the Haven use it |
| A model's budget (generated models arrive at ~10k triangles whatever their size) | Top-down rule (the user, 2026-11-09): nothing in the top-down view draws a lower LOD; LOD0 is sized for that view and the lighter levels only serve the action camera's horizon (`Editor/Environment/ScreenBudget`: 147 px a metre at 2160p at the default zoom, 40 px per visible triangle, LOD0 down to the farthest ground at full zoom-out). `Tools/Blender/ingest_generated.py` decimates each generated look as far as its shape allows, measured in a fraction of a second without baking (95% of the surface within 2% of its size, silhouette from the game camera 95% the same), and writes the result to `<Asset>_Budget.json`. Since 2026-12-06 (the user approved the measured method) a measured look's LOD0 is instead the game-ready budget: `Tools/LocalSpawn/game_ready_props.py` runs LocalSpawn's `game_ready.make` on each look's source (faces no game camera sees removed, meshoptimizer to the lowest count whose textured top-down look stays under its threshold, no 5,000 floor), the ingest reduces its own mended mesh that way and bakes as before, and the ingested LOD0 is scored again (raised one candidate if it lost more than a full-mesh ingest); the manifest's `lod0_triangles` is a cap and `lod0_budget` an override; LOD1/LOD2 come from Blender or, where its collapse fails, Unity's mesh LOD generator (`ModelSimplifier.Lighter`). `Editor/Tests/ModelBudgetTests` checks every gathering node: LOD0 in the whole top-down view, pixels per triangle at the default view (shape-limited looks reported, leaf cards excluded: their cost is overdraw), LOD0 cap by size, vertices per triangle, hull size, readable meshes, texture size. Known debt listed there: the scanned FallenLog, GreatBoulder and OldStump are denser than the view needs |
| Ambient occlusion | The SSAO feature on `Settings/Rendering/PC_Renderer` |
| A new place's mood | Duplicate a volume profile, assign it to the new scene's Global Volume, set its lighting |

## Skills that stand out: VFX Graph effects (2026-11-24, slice 1)

Docs/CombatSkillsResearch_2026-11-24.md, the user: "do as you recommend, but the skills should be visible. ... stay 1-5 on the bar, and can
be placed around. use the paid pack and if you can, use vfx graph to increase the vfx quality". VFX Graph 17.6 is installed; Unity's
sample textures and flames are in `Art/Effects/VFX Graph/Additions` (Unity Companion License).
- **Graphs from code.** VFX Graph's editor model is internal; `Editor/VfxAuthoring` is its own assembly named
  `Unity.Testing.VisualEffectGraph.Editor` (a name the package grants internal access), editor-only. `VfxBuilder` adds contexts and blocks by
  library name, links flows, sets and exposes inputs, saves. `SkillVfxArchetypes` (Safe Haven › Tools › Effects › Rebuild Skill VFX Graphs)
  writes five reusable graphs to `Art/Effects/Skills/Graphs`, each with exposed values: Burst (sparks, shards, embers; capacity 512), Mist
  (flipbook smoke, soft), Ring (a flat mark: shockwave or rune circle), Spikes (lit ice crystals, `SkillMeshes.Crystal`), Flames (the
  sample's). Graph traps: Initialize bounds must be Automatic (empty bounds cull it), a mesh output needs its base colour map off for an
  unwrapped mesh, a mesh particle's Size defaults to 0.1, flipbook blending is `uvMode Flipbook` + `flipbookBlendFrames`.
- **Textures** by `Tools/Effects/skill_textures.py` (glow, ring, shard, a rune circle of elder futhark, ember).
- **A skill's look** (`SkillDefinition.Look`, `SkillLook`): cues for the cast, the release and each creature struck, placed on the caster,
  the ground under them, along the attack's reach, across its arc, round its reach or on what it struck (`SkillFxPlace`), stepped one after
  another; a light flash and a shake at the release. `SkillFx` plays them from pools (one runner per scene); `VfxValues` on each prefab sets
  its graph's exposed values. `SkillAreaMark` shows the attack's area on the ground in the school's colour while it winds up (the projected
  telegraph's shader, faint, a softer flash than a monster's). `PlayerSkills` calls `SkillFx.Cast` and, after its hit (collecting what it
  struck through `Damageable.AnyDamaged`), `SkillFx.Release`. A cast that draws on the caster's own ground (its rune circle, dust at the
  feet: `SkillLook.CasterGroundSeconds`) plants the feet until that mark is gone (`PlayerSkills.HoldsStillFor`, speed scale 0; never for
  a lunge; a dodge, stagger or death lets go). `SkillAimTests.ACastsRuneCircle_HoldsTheCasterInItUntilItIsGone`.
- **From the VFX pack** (2026-11-27, `SkillFxPrefabs.Pack`, Safe Haven › Tools › Effects › Dress From the VFX Pack, also run by
  `DressMoments`): frost, earth, fire and blood cues and status looks swapped to toned copies of the Game VFX Mega Pack (URP)'s particle
  effects (`Art/Effects/Skills/Prefabs/Pack`, materials in `Pack Materials`), each school's saturation and brightness cut (`Tone`), HDR
  glows damped, copies capped per cue; our own frost/fire/earth layers toned once (importer marker). The pack itself
  (`Assets/Game VFX Mega Pack(URP)`) is gitignored and kept in Plastic; its shaders were renamed `Eric/...` (they shadowed built-ins).
  `SkillFx` restarts a pooled effect's particle systems; `StatusBearerLook` stops a status's particles emitting and lets them fade.
  Second group (same day): Combat Feel's hit and critical sparks (pooled copies with `PooledEffect`; the skills' sparks a separate
  unpooled copy, `SkillLookTests.NoSkillOrArtCue_UsesAnEffectMadeForTheBlowsPool`), Phys Slash for skills and weapon arts (turned
  flat inside a root of our own: `MakeFromPack`'s `turn`), gold and wind rune circles (Huldra's Blessing, Elf-Shot, Whirling Steel),
  Poison and Heartrot looks. A swapped cue runs as long as the pack effect draws (`PlayLength`, bursts measured to the last one).
  Weather stays ours. A circle's hold is capped at 1.6 s (`PlayerSkills.LongestHold`).
  The rest (`SkillFxPrefabs.PackRest`): block, parry and stagger sparks; ice rune, ember swirl and root seal cast circles; Ember Bolt and
  Elf Bolt (variants of WispBolt flying a pack bullet; `MonsterProjectile` Impact Effect, pooled, only on a real contact and never on a
  co-op friend's visual bolt) for Kindling Bolt and Elf-Shot; the fire arrow's flames (started and stopped with `ArrowProjectile`'s
  trail); grave smoke on a Draug's rise (`RisesAgain` Rise Effect) and a Lost One's vanish. A hold lasts the cast and its blow plus
  0.5 s (`PlayerSkills.HoldsStillFor`). `SkillLookTests.ImpactsAndRisings_ReturnToThePool`.
- **Dressed so far** (`SkillFxPrefabs`, Safe Haven › Tools › Effects › Dress the First Skills; prefabs in `Art/Effects/Skills/Prefabs`):
  Frost Rune (frost rune circle, hand mist; spikes, shards and mist racing along a lance now 25° wide; chills, and
  `AttackDefinition.OnRepeatStatus` freezes what is already chilled: Frozen, 1.5 s rooted, 4 s before again), the Ash Lad's Ember (ember
  circle, hand sparks; a breath of fire down the cone, embers, small fires left on the ground; Burning, 3 a second for 4 s), Trollsbane
  Wrath (gold circle; shockwave ring, dust round its edge, sparks; a heavy shake). `SkillLookTests`.
- **Weapon skills on the 1-5 bar** (slice 2): `SkillDefinition.WeaponArt` (Own, Rune) makes a bar entry strike the weapon in hand's art
  (`PlayerCombat.TryArt`: the middle button's checks and Focus cost, its cooldown shown by `PlayerSkills.CooldownFraction` through
  `ArtCooldownFraction`). `Data/Skills/WeaponArt` (Weapon's Art) and `RuneArt` (Rune Art). Entries can be dragged anywhere on the bar as
  before. A newly learned ability goes into the first free slot of 1-5, so it is seen at once.
- **Every ability has a teacher** (slice 2): a new game starts with Weapon's Art in slot 1 and Rune Art in the book
  (`PlayerSkillSettings`); `QuestDefinition.rewardSkills` teaches at a quest's end: The Alchemist (Ingrid) Huldra's Blessing, The Smith
  (Bjarne) Whirling Steel, The Warden (Eirik) Trollsbane Wrath, The Cook (Yrsa) the Ash Lad's Ember, The Hunter (Gunnar) Wolf's Lunge, The
  Rune Scholar (Liv) Frost Rune; bosses keep theirs (Brukam: Mountain Leap, the Heartroot: Heartroot's Grasp). Saves keep what they know.
  `SkillLookTests.EveryAbility_HasATeacher...`.
- **All eight abilities dressed** (slice 3): Wolf's Lunge (dust, a red bite on what it strikes), Whirling Steel (a gold ring, sparks),
  Huldra's Blessing (a green rune circle, golden motes rising), Mountain Leap (an earth shockwave, dust round the landing), Heartroot's
  Grasp (thorns breaking out along the line, dust). A lunging skill's area shows where it lands.
- **Physical skills stand out too** (slice 4; the user: "a lot of the skills and vfx be physical skills. not necessary magic"):
  `AttackDefinition.Look` gives a weapon art its own cues, played by `SkillFx.ArtBegin` (as the swing starts) and `ArtLand` (in
  `PlayerCombat.LandSwing`, with what it struck and, for a dash, where it began: `SkillFxPlace.Trail`). The physical kit (`Phys *` prefabs):
  a crescent slash (`Slash.png` on the Ring graph), a wind ring, dust, rock debris (`Skill Debris` graph, `SkillMeshes.Rock`), an impact
  flash, hit sparks, speed lines (`Streak.png`), a smoke puff, a punch ring, blood. All 16 arts dressed by how they move: spins (slash,
  wind, dust), the sword's dash (dust and speed lines along its path, a slash at its end), the dagger's blink (smoke where it leaves and
  arrives), leap slams (flash, wind, debris, dust, a shake by weight), the fists' and the knee's strikes (a punch ring), throws (a gust,
  lines ahead). Trollsbane Wrath, Mountain Leap, Whirling Steel and Wolf's Lunge are physical now (no rune circles: dust, debris, slashes,
  speed lines, blood).
- **Review fixes (2026-11-24):** saves from before keep gaining Weapon's Art and Rune Art (`PlayerSkills.Restore`); the altar doesn't deepen
  the art entries; consumables take slots 6-9 first so 1-5 stay free for taught abilities; an art refused says so (`CastRefused`) and
  never reports a cast it didn't start; Frost Rune leaves its own Frostbite (12 s, longer than its cooldown) so its next cast freezes;
  quest rewards name the abilities they teach; a cast cut short takes its area mark away; only blows that got through play their struck
  effects; the Abilities tutorial opens with the first fight; `Editor/VfxAuthoring` compiles only against VFX Graph 17.6.x.
- **Each ability its own move** (the user: "i have some casting animations from the stylized pack. also check what other animations we
  can use for slam, whirlwind etc"): candidate clips were measured on the player's rig (hand speed, reach, lowest/highest hand, hips rise,
  body turn) and each ability's Hit Delay set to its clip's contact. Frost Rune: `Cast High` (the strong forward throw); Ash Lad's Ember:
  `Spell Push` (Spell_Unarmed_Forward_Impact, both hands); Huldra's Blessing: `Spell Raise` (Spell_Unarmed_Up_Impact; it played nothing
  before); Heartroot's Grasp: `Staff Burst` (hands low, drawn up out of the ground); Trollsbane Wrath: `2H Slam` (the spinning leap);
  Mountain Leap: `KI 2H Leap Slam` (0.76 m leap, contact 0.50 s); Whirling Steel: `Skill Whirlwind` (two turns of Combat_Whirlwind);
  Wolf's Lunge: `1H Low Cut` (the reaching thrust). The three new states are on Combat Full Body, Upper Body and Attack Arms (walking
  hands a swing over). `WalkOutOfSwing` leaves a skill's own dash alone until `PlayerSkills.LungeEndsAt`: the dash speed used to hand
  Wolf's Lunge and Mountain Leap to the walking layers 0.15 s in. `SkillLookTests` keeps one move per ability, on a state the body has.
  Unused but measured: Emote_Roar / Emote_Shout (2 s, for a war cry), Spell_*_Channel loops (for a held cast), Combat_Defend_Spell.
- **The schools' statuses** (research 3.2): Beast's **Rend** (a bleed: 3 a second for 5 s, Burning's measure) on Wolf's Lunge; Steel's
  **Sundered** (armour cracked: 15% more taken for 8 s) on Whirling Steel and Trollsbane Wrath. Made by `SkillFxPrefabs.DressAll` with
  the others. `StatusEffectDefinition.DamageTaken` is the new lever; `Damageable.TakenScale` (stagger/ambush × statuses) is what a blow
  takes after armour, and every estimate of one uses it too: the heart strike (`MonsterAI.Answers`), co-op kill credit
  (`CreatureHost.WouldKill`) and the takedown ring (`PlayerBlows.UnawareBlowWorth`, by `StatusTakenScale`). Sundered also deepens
  damage over time (bleeds, burns). Wyrd's is Heartroot's roots, as before. Numbers are first guesses, unplayed.
- **Statuses you can see on what bears them** (the user: "it could also just be a subtle icon over the object or a color tint. or both"):
  `StatusBearerLook` (Rendering; added by itself on the first status with a look, from `StatusEffects.Applied`/`Changed`, never
  changes a status) draws an outline in the colour of the status laid last (OutlineCopies, as the loot glow is; this is the tint, and
  what reads from the high camera) and the status's `Look` (a looping VFX prefab, `Status *` in Art/Effects/Skills/Prefabs, spread over
  the body by its Radius). `WorldHealthBar` shows up to four status icons (`StatusEffectDefinition.Icon`, 36 units, a dark edge) over a
  creature's bar and keeps the bar up while any lasts; the player's own stay beside the vitals. Burning orange (flames), Frostbite pale
  blue (rime), Frozen ice glints, Rend red (drips), Sundered steel grey (glints; not tan, which read as the gold loot glow). Icons
  painted for Burning, Frostbite, Frozen, Rend, Sundered, Weapon's Art and Rune Art (they were missing, so PaintedIconTests failed since
  slice 1); put in by hand as BuildIcons does (it is retired): half size, Chill's/Frost Rune's importer, `painted:<md5>` userData.
- **Statuses hold creatures too, and Shatter** (research 3.2, the consume): a status's Move Speed slowed only the player; creatures
  now ask `StatusEffects.MoveScale` (`MonsterAI.ApplySpeed`, refreshed by `RefreshSpeed` when a status starts or ends), so Frost
  Rune's Frostbite slows (x0.7), Frozen and Heartroot's Grasp's Roots hold fast, and the runic staff's Chill slows (x0.65): all were
  only looks on creatures before. `StopsStrikes` (Frozen) breaks off the creature's strike and holds its blows while it lasts
  (`MonsterAI.Recoil`). `ConsumedBy` (HitTechnique flags), `ConsumeDamage`, `ConsumeLook`, `ConsumeLine`: a blow of those kinds ends the
  status and bursts it (`StatusEffects.BeforeHitStatuses`, from `AttackResolver.Apply` before the blow's own statuses). Frozen: a heavy,
  a finisher or a weapon art shatters it for 75% of the blow again as frost, "Shattered!", an ice burst (`Status Shatter`).
- **Ground left behind** (research 6, lingering): `SkillDefinition.Leaves` (a GroundHazard prefab) and `LeavesCount`; `PlayerSkills.
  LeaveGround` spreads them along the reach as the blow lands, made by the caster (they hurt only their foes). Ash Lad's Ember leaves 3
  `Ember Ground` (5 fire a second, 4 s; doesn't run through grass, so a cast in the Haven's meadow can't set it alight); Frost Rune 3
  `Rime Patch` (Frostbite on whoever stands in them, 6 s; so its next lance freezes them). Both live with the monsters' hazards
  (Prefabs/Enemies/Hazards) and meet fire and frost as theirs do. `GroundHazard` now plays its effect's own look (VfxValues) and draws
  the player's side's patches as a plain soft disc: the hatching means "stay out", which a player's own ground is not.
- **The blade lights through an art** (research 6, "a hand or weapon glow"): `ArtBladeView` (on the player, as `CoatedBladeView`,
  fitted to the weapon's mesh the same way) shows `CombatFeelSettings.ArtBladeGlow` (Art Blade Glow: sparks of light along the blade,
  Radius = the blade's half length) in the art's colour (its look's light, else its slash colour) with a small light, from the art's
  wind-up while `PlayerCombat.ArtBlowPending`, then fades over 0.3 s.
- **War Cry** (the user: "war cry can be teached by the portal after the first death. create a quest for it"): `WarCry` (Steel; 30 s
  cooldown; +15% Damage Bonus for 8 s; the Stylized Emote_Roar as state `War Cry` on all three swing layers, x1.5). `SkillDefinition.
  FoesStatus/FoesRadius/FoesDelay`: `PlayerSkills.RingOut` lays it on every foe within 7 m at 0.5 s (`HitDetector.FindAround`, the same
  side and wall tests as a blow; a dodge or a stagger before then cuts the cry off). **Cowed** (`StatusEffectDefinition.DamageDealt`
  0.8 for 8 s): `DamageCalculator.DealtScale`/`BonusScale` multiply the attacker's own statuses in. Quest **Back Through the Door**
  (after The Door Wakes; starts on the new objective `FallInRaid` = a RaidFinished with outcome Died; Talk To the Portal; teaches War Cry);
  the portal's whisper for it is on the Haven scene's HomePortal.
- **Abilities pay off (the user's playtest, 2026-11-25: "underwhelming ... almost no damage"; tested in `SkillPayoffTests`):** every
  ability's blow is twice what it was at a copper sword and grows with the weapon (Frost Rune, Ember, Winter's Breath and Heartroot's
  Grasp had fixed or near-fixed damage); abilities cost no stamina (`staminaCost` 0: Focus is the price, stamina the dodge's; Spell
  Stamina Cost now prices the staff's casts in `PlayerCombat.CostOf`, so Runecraft, Spellsung and Mist Custard still count); each grants
  its own buff (`SkillDefinition.Buffs`, `BuffName`, shown on the card via `StatBonus.Describe` and beside the health bar). Their blows
  carry `HitTechnique.Ability` (`PlayerSkills.AbilityTechnique`), so `CombatTally` writes `Skill.Cast`, `Skill.<id>`, `Skill.Hit`,
  `Skill.Damage`, `Skill.NoFocus` and `Focus.Earned` Combat rows and the boss row has a `skill` share (appended last).
- **Combat safety round (the user's playtest, 2026-11-25; tested in `CombatSafetyTests`):** `IBlowShaper` on a Damageable reshapes a
  blow after armour (not ticks, not exact blows; looked up on the first blow). `PlayerBlowGrace` (Player.Awake) caps a creature's blow
  that isn't a boss's at `HeaviestBlowShare` (0.4) of max health, and after a blow of `BigBlowShare` (0.15) eases the next ones to
  `GraceTaken` (0.5) for `GraceSeconds` (0.5), rules in `BlowShaping`. Parry window 0.2 s (was 0.15), dodge invulnerability 0.35 s (was
  0.3); `AttackTelegraph` glints an unblockable strike at the player at the dodge's moment. `OffScreenWarnings` also marks an on-screen
  strike from behind (past `BehindAngle`) beside the player. Ability blows shove as an art's, up to `CombatFeel.KnockbackAbilityMost`
  (3 m); Whirling Steel impact 1.8, Trollsbane 2.4. `LowHealthHint` (Player.Awake): once a scene, under 35% in a fight, the key of the
  healing on the bar. Healing Draught brews two. `Homecoming.BetterWeapon`: the card names the next known melee weapon of the same
  stance (at least 1.2x). `RaidIntensity`'s breather is 30-45 s and travel ends it only after `MinRelax` (20 s). With `CrowdedAt` (3)
  creatures engaging within `CrowdRadius`, `RangedAtOnceInACrowd` (1) may shoot. The log: Hurt rows end " health N/M"; a `DeathRecap`
  row follows PlayerDied (every blow of the last 10 s, small ones and ticks, by source, the health it started at, the crowd).
- **Combat feel round (Docs/CombatFeelAnalysis_2026-11-26.md; tested in `CombatFeelTests1126`, `WeaponIdentityTests`):** one-handers'
  heavies +40%, every charged blow x1.29 (data). `MonsterAttack.breakAwayDelay`: the creature stands open before it breaks away
  (`MonsterAI.TryGetBreakAwayOpening`; `TryGetOpening` adds the wait to the strike's own opening so the ring runs on as one); the wolf's
  bite 0.3 s. `CombatTechniqueSettings.LightReachAssist` (0.6 m): a light swing at the enemy in focus may step that much past its Lunge
  (`SwingMotion.StepDistance`, the search reach in `StepIntoBlow` grows by it). `CombatTally.MoveName`/`WhiffName`: `Move.*` and
  `Whiffed.*` rows. `ReelingHint` (Player.Awake): the first `MostShows` (3) times in a save the focused creature reels, "Heavy [key]" on
  its own overlay canvas over it; counted in the journal's noticed set as `hint:reeling:N`, so the save format is unchanged.
  Beasts (`MonsterAnimationDriver`): a Charge on a controller with a "Pounce" state plays it instead of the Attack trigger, its clip
  driven in phases through ActionSpeed (crouch to `pounceLaunchAt` over the wind-up, leap to `pounceLandAt` over
  `MonsterAI.ChargeSeconds`, the time to meet a standing target, then the settle; a leap cut short falls the rest in 0.1 s). "Hit Left"/
  "Hit Right" states: `TryBeastFlinch` on a standing (or spent) beast, the strike tail hands it back to the legs when it moves. Wolf.controller
  has all three (Jump_ToIdle, Idle_HitReact_Left/Right). The beast flinch hands back to the legs on moving only (`UpdateBeastFlinch`).
  `SwingExaggeration` (Editor/Characters): a swing clip's humanoid bake on the player's rig (HumanPoseHandler per 1/60 s; RootT/RootQ,
  DOFs, goals and fingers copied from the source; copying the source's bindings alone was lossy), the trunk and arm muscles drawn by
  `Strength`·w(t) away from their contact values (w a smoothstep bump, 0 at the start and at contact, 1 at `WindupTop`: the last pause
  of the striking hand). `RemakeAll` (menu Exaggerate Big Swings) remakes the copies and refits blends and torso aim.
- **Sounds** (Docs/CombatSkillsResearch 6): `SkillLook.castSound/releaseSound/releaseSoundDelay` (SkillFx plays them; the effects builder
  keeps them when it remakes a look) and `StatusEffectDefinition.consumeSound` (Shatter). Takes for 13 sounds wait on the user's ear:
  MOSS and Stable Audio 3 (two each) and `Tools/Audio/skills.py` (two each; none for the war cry's voice) on the Skill sound picks page.
- **Co-op: what friends see** (the user: "then fix the network issues"). Statuses: the host tells friends who know a creature when a
  status takes hold on it (with the seconds it has left; only when new or lasting a second longer, as a patch refreshes it every half
  second) and when it ends (`CreatureStatusShown`, `CreatureHost.OnStatusTookHold/OnStatusEnded`, `StatusEffects.EndedOn`); the friend's
  copy shows it (`StatusEffects.Mirror`: the copy never ticks it), so its outline, effect and icon appear there too. Reactions (steam)
  likewise: `CreatureReactionShown` (holder and with ids) -> `StatusEffects.ShowReaction` (wire 34). An altar option never uses up a
  status on a copy (`StatusEffects.IsCopy`): the host keeps it. Ground: a player's
  skill that leaves ground (`PlayerSkills.GroundLeft`) is shown to everyone in the same place (`CoopGround`, `GroundLeft`, passed on by
  the host as pings are) as a look-only patch (`GroundHazard.SpawnLook`: no touch, burn or meeting fire and frost there; the caster's own
  game does those, and its touches reach the host's creatures as that player's blows). `StatusCatalog` finds statuses by id for both.
  Wire format 33.

## Skill moments, payoffs and lore (2026-11-27)

The user: "make sure that ultimates look, feel and sound satisfying ... non-ultimates can be a bit more grounded", and "we could also
unlock abilities other ways. through exploring or finding rare items".
- **A skill's moment** (`SkillLook.moment`, `SkillMomentLook`; `Rendering/SkillMoments`, one runner per scene made on first use):
  `SkillFx.Cast` calls `SkillMoments.WindUp` (the camera pushes in to Wind Up Zoom through `PlayerCameraController.SetCloseness` with its
  own `LeaseKey`, let go by itself if the cast never lands); `SkillFx.Land` calls `Impact` (after Impact Delay for a skill with no blow):
  a punch on a runtime global volume at priority 1101 (post exposure, chromatic aberration, lens distortion, a colour tint), slow time
  after the hit stop (`CombatFeedback.SlowTimeAfterStop`), a camera recoil, and an afterglow on a second volume (1100: colour filter and
  saturation fading out). Screen Flashes scales the flash, tint and afterglow, Screen Shake the bulge and recoil; real time throughout.
  A moment always gets the hit stop, struck or not. Ultimates carry one; techniques and powers mostly don't.
- **Sound layers** (`SkillLook.sounds`, `SkillSoundCue`: Cast or Release, a real-time delay) on top of cast and release sounds:
  an ultimate's rise, impact and tail (`Tools/Audio/skill_moments.py`, synthesized, two takes each; `Audio/Sounds/Skills`).
- **Payoffs**: when a skill uses up a status (`PlayerSkills.AfterOptions`) it raises `StatusEffects.NoteConsumed` ->
  `StatusBearerLook` plays the status's Consume Look and Consume Sound (Payoff Bleed, Sunder, Roots, Cowed, Burn), and the cast's first
  payoff gets a hit stop (0.07 s) and a shake. Only statuses the foe had before the blow count (`NoteStatusesBefore`, `hadBefore`):
  Surtr's Brand can't pay off on the Burning it lays itself.
- **The effects builder** (`SkillFxPrefabs.Moments.cs`, menu Dress the Moments and Newer Skills; also the end of Dress All, safe to
  run again): the four ultimates' layered prefabs (rune, gathering, flare, pillar or column, waves, cracks, quakes in
  `Data/Combat/GroundImpacts`), the grounded looks of the weapon techniques and newer powers, the payoff composites. New graphs
  Skill Gather and Skill Pillar (`SkillVfxArchetypes`); textures from `Tools/Effects/skill_textures.py`. An ultimate shows no flat
  area disc (its own rune circle says where).
- **Lore** (`Skills/SkillLore`, `Resources/SkillLoreSettings`: Systems Editor): an item with `ItemDefinition.teachesSkill` is read from
  the bag (`IsSkillLore`; `ItemInventory`) and teaches its ability (`PlayerSkills.Learn` with the lore's words, one announcement).
  Found in a raid's rare moments (`SkillLore.Roll`/`Pick`: a great creature, sure the first time, `LootOnDeath`; an elite,
  `EliteCreature`; one of the Lost struck down, `RaidLostOnes`; a rare supply cache, `LootCache`) and in strange places
  (`GiveLoreOutcome` in `RaidEventOutcomes`; the Haven's Windy Cairn, Wayfarer's Stones, Grandmother Cedar). Lore found
  on a body is announced when it reaches the bag (`OnBagReceived` -> `SkillLore.Announce`). Teaches Fimbulwinter, Surtr's Brand,
  Raven's Mark, Bear-Hide. Playtest rows LoreFound, LoreRead. `SkillLoreTests`. The skill page names the land's place first
  (`SkillSources.LoreLine`: its direction from the portal until the place is seen, then its name and region; only the raids once
  its find is taken), then the raids (answer 25). `HomeLandTests`.
- **Weapon techniques on load**: `PlayerSnapshot` learns the restored weapon's technique after the gear is back; bare hands learn
  theirs on a landed blow, not on an empty hand at load.

## Loot on bodies (2026-11-24)

The user: "killing enemies is gonna change so we have to go to the killed monster and loot it. a window with the loot shows. The monster
will glow faintly and have some glittering coming off the body". Settings: `Resources/BodyLootSettings` (Systems Editor › World › Loot on
Bodies; Loot From Bodies off restores the old straight-to-bag behaviour).
- **`LootOnDeath`** rolls as before (tier, raid loot and stage bonus, what the raid allows, raid-only parts and essence kept from home,
  Essence Find now the local player's). When `LootOnDeath.LeavesOnBody` (a creature with `MonsterAI`, struck down by the player's side, a
  player present) the roll goes to `LootableRemains.Leave` instead of the bag; a relic and an inscription are rolled now and found on
  opening (their own `Grant`s: words, sound, InscriptionFound). Boss recipes are learned at once. Breakables and the Lost's rest reward
  are unchanged; gathering never went through here.
- **`LootableRemains`**: an Ignore Raycast trigger with an `Interactable` (Use, `Reach`) and verb "Loot", named for the creature. It finds
  its corpse (`DeathRagdoll.Of(victim)`) over the first frames and sets `DeathRagdoll.HoldsLoot` (no sinking, and the corpse limit clears
  others first). It follows the corpse's renderer bounds every 0.4 s and re-files its `Interactable` when it moves (`InteractableGrid`
  files by position). Glow: `OutlineCopies` of the corpse with a copy of the player's hover outline material (made hidden: shown with
  `SetShown`), one shared material breathing (`BodyLootSettings.GlowAt`). Glitter: a world-space box `ParticleSystem` over the body
  (`Materials/Effects/Loot Glitter`, Effect Particle additive, the combat star). Emptied: destroyed, the corpse sinks. Past Lootable
  Seconds, or when the scene ends with loot on it: a `LootLeft` playtest row.
- **`LootWindow`** (`UIWindowId.Loot`, canvas 98, under the full-screen layer so the world stays in view): the body's items as the bag's
  slots (click takes into the bag through `ItemInventory.Give`, so pickups count as before), resources as icon chips (click takes;
  hover names it), Take all (selected first on a controller); closes past `WindowReach` or when the body empties. Tests:
  `BodyLootTests`, `DamageRulesTests.ACreatureStruckDown...`.
- Co-op: personal as before (`OnAFriendsCopy` Same): each game rolls and leaves its own; a kill by a friend leaves a body to loot too.
- **Review fixes (2026-11-24):** a kill by someone else on the player's side further than Hand Over Beyond (20 m) goes straight to the
  bag as before (`LootOnDeath.StruckNearPlayer`: a wall defended while away, the Keeper's view). An elite's own roll, relic and inscription
  join its body (`LootableRemains.Leave` again for the same creature merges; `Rename` to its title). Most Loot Bodies and Lootable Seconds
  can cap them, but both are 0 (the user: "make sure bodies dont dissapear until after we loot them"): a body waits until looted. A fading body raises `LeftBehind` (the raid report's count) and writes `LootLeft`. The corpse is held at once
  in `Leave` (it is made before Died), and the limit's choice is `DeathRagdoll.ToClear` (tested). The loot point stops following once
  the corpse has settled. `LootableRemains.Version` drives the window's redraws. `[InAFriendsHaven(Anyone)]` on the remains.
  Loot left on a body when the raid ends or the game is left (saved and quit, at home too) disappears: the user's decision
  (2026-11-24, "leftover loot dissapears"); bodies aren't saved.

## Storage: a chest each, quick stack, water as a cost (2026-11-15)

From the user's playtest list. **Each chest has its own items**: `StashStorage.Items` is cut into blocks of
`StashStorage.ChestSlots` (60), up to `MaxChests` (16); a `StashChest` takes the lowest free block when it first stands (the
biggest first when several load together, so an older save's whole stash lands in the biggest chest) and saves it
(`ISaveable`, key `stash-chest`). Only the standing chests' blocks are open (`ItemContainer.SetUnlockedMask`); a gone chest's
items wait in its block for the next chest. The chest window shows its block (`StashWindow.Grid.First`), drags both ways
(`ItemDrag`), and Sort, Store all and the click all stay in the chest (`Store(..., block)`, `AddWithin`, `TransferTo(..., first,
count)`). Everything that treats the Haven's storage as one (crafting's `MaterialPool`, `WorkerProduction`, trading, quests,
the co-op share, the save) still reads all of `Items`.

**Quick stack** (`StashQuickStack`, key Stack On Stored, V; the pad's action wheel): inside the ward, every stackable stack in
the bag that a chest already holds goes onto that chest (`StashStorage.StackOnStored`); what is on the skill bar or quickbar
stays.

**Water as a recipe cost**: an `ItemDefinition` with Water Measure (`Data/Items/Water`) is never in a bag: `ItemContainer`
counts, takes and pours it from the water containers in it (`WaterHeld`, `DrainWater`, `PourWater`), so "10 Water" in
Stewed Berries takes 10 of a waterskin's 100 through every existing cost path. `ContentAudit` knows it comes from water.

**The skill bar** (`SkillBarView`): its size is the Skill Bar Size option (115% by default); a consumable new to the bag
(`ItemInventory.ConsumableArrived`, checked once a frame so moving stacks doesn't count, quiet while a bag is put back:
`BeginRestore`/`EndRestore`) takes the next empty slot of 1-9 (`PlayerSkills`); its slots catch a consumable dragged from the
bag, only while the bag is open. Hovering an essence in the bag shows `ResourceDefinition.Uses`.

## Playtest list 2026-11-20

From the user's list after their 72-minute run.
- **Store in chests** (`StashQuickStack`, key Stack On Stored, V): Palworld's Easy Bulk Storage. Inside the ward with a chest standing,
  the bag tops up what the chests already hold, then every material left goes into any chest with room. `HavenHud` shows the key in
  the bottom-right corner above the minimap whenever there is something to store (`StashStorage.HasSomethingToStore`); the bag window
  has a Store button there too.
- **Auto-drink** (`ItemInventory.AutoDrink`, once a second): below Survival Settings › Auto Drink Below (80%) a carried water
  container is drunk from. Options › Gameplay › Auto-Drink turns it off.
- **Big notices** (`BigNotice`): a card across the upper middle for a building learned (`PlayerCrafting.BuildingLearned`: picture,
  name, what it is for, its build menu tab) and for hunger (`PlayerNeeds.Alerted`: Hungry at Low Warning, Starving at 0). They wait
  while a conversation or window covers the screen.
- **A rescued resident's first quest** (`ResidentQuests`): the first quest of `ResidentDefinition › Quest Line` starts at the rescue
  whatever its prerequisites (`QuestLog.TryStart(quest, prerequisitesAside)`); their workplaces are taught only once it has started
  (`ResidentQuests.MayTeach` in `ResidentNpc.TeachWhatTheyKnow`). The giver says the offer's words while no step is done yet.
- **Their own trade on arrival** (`ArrivalTrade`; Docs/DeepDive2_FirstTwoHours_2026-12-10.md §7.2, the user's answer 2 of 2026-12-10):
  a rescued person takes up the first of their jobs as their line starts at home (`ResidentQuests.HandInRescue`, or at the rescue
  when no quest waits to be handed in), once, if they have no work and nobody holds it, with one line in the feed (Own Trade Line).
  It raises JobAssigned as work given by hand does, and every "Give X the Y work" step counts a job already held, so Tor's The
  Woodcutter's Lodge no longer stalls on it. Those in Settlement Settings › Given Work By Hand (Ingrid: The Alchemist teaches where
  work is given) are still given theirs by hand: by who they are, not by how many came home first, since in co-op a friend's raid
  can bring anyone home first. Own Trade On Arrival off is the old way, every job given by hand. A held job teaches its recipes on
  every arrival home (`ResidentNpc.TeachEveryoneHome`), since a rescue at a raid's end is settled after the player's state was taken
  home; on a friend's raid they are taught at once (`LearnFromJob` keeps out of a friend's Haven). The player changes anyone's work
  as before.
- **Taking a building down** (`BuildingDemolition`, build menu › Manage › Take down): refunds the building and every level paid for;
  refused for a chest with items in it, a station with work or output in it, a ruin the Haven came with, during a breach or as a visitor.
- **Fences and walls keep placing** after each run while another piece can be paid for (`BuildPlacer.ConfirmLine`).
- **Skill bar reorder**: drag one bar slot onto another while the bag, character screen or skill book is open (`SkillBarView`).
- **Options save on request** (`OptionsDraft`): rows edit a draft; Save Changes applies it (a preset before its members), Discard
  forgets it, and leaving with changes asks Save and Leave / Leave Without Saving / Keep Editing. A details panel explains the row in
  focus (now, saved, default). Keys still change at once.
- **One building per quest** (`QuestDefinition › Unlocks Buildings`, `BuildingGate`; the approved Docs/QuestFlowReview_2026-11-20.md):
  a building a quest lists is learned when that quest starts (announced) and no other way before; residents' and jobs' teaching is
  filtered through `BuildingGate.Open`, and `QuestReachability` counts a quest's own start as teaching. Every rescued person has a
  quest line of two or more in `ResidentDefinition › Quest Line`; the rescues follow one another (Docs/RescueOrder.md, 2026-11-21).
- **The homecoming hold** counts only quests begun at this homecoming (`QuestManager.startedInHomecoming`), and the tracker puts a
  quest a person gives first within its colour (`ResidentQuests.IsGivenByAPerson`).
- **Torches burn charcoal** (`TorchFuel` on the Torch): at dusk each takes one Charcoal from the bag and the chests (MaterialPool), burns
  until dawn (light, glow, the lit ground night creatures avoid) and is out by day; with none it stays dark and the Haven says how
  many stand dark, once a night. The night it was fed for is saved. Building wall torches (`NightFlame`) stay free.
- **Night prowlers** are a mix (wolves twice, Mistwing, Rootling, Tusse), 2 at first and at most 5, every 35 s; one hurt by the player's
  side drops its fear of the light and follows its attacker in (`NightProwlers.FollowWhenProvoked`).
- **Nettle Patch** (`Data/Gathering/NettlePatch`): a clump of four nettles about 2.9 m across, beside the single nettle in every
  RandomResourceNode pool, 9-13 Nettle Fiber, so fibre is easy to spot in raids.
- **Walls as Gord draws them** (the user, 2026-11-21): a wall line drawn round and back to where it began closes on its start
  (`BuildPlacer.UpdateLine`), and a drawn curve may run to 80 pieces. Walls and gates are hammered up as scaffolds (Build Work 2-6 s).
  A piece's Upgrade page (Manage › Upgrade or repair) offers its gate (`BuildingDefinition › Gate Version`: the gate's cost paid, the
  piece's given back, the gate's scaffold in its place) and a torch (`Wall Torch`, `WallFittings`; the fuelled wall torch burns a
  Charcoal a night). Taking a piece down gives its torch back too.
- **Building modules** (Docs/BuildingUpgradesResearch_2026-11-21.md, first slice): `BuildingModuleDefinition` (Data/Buildings/Modules)
  fits listed buildings or any station, needs a tier, may be Staffed or in a Group, and adds a `BuildingBonus` (the block `BuildingLevel`
  now derives from; tier data kept its values). Slots: one per tier at least, at most 5, shared with placed extensions
  (`StationExtensions.Slots`). `BuildingModules` fits (pays from bag and chests, or takes a spare), removes (into
  `SettlementState.SpareModules`) and builds the modules part of the building's Upgrade page (`ConstructionUpgradeOffer`, reached from
  a station's menu even at its top tier). `Construction` keeps the fitted ones (saved as a fifth part of its state) and adds them in
  `Sum`. New bonus kinds: Extra Output Slots (`StationQueue.OutputSlots`/`MoreOutput`: another kind waits, then moves up; saved) and
  Extra Chance (luck, modules + extensions at most 15%). Quests teach modules as they start (`QuestDefinition › Unlocks Modules`) and
  can ask for one (`ObjectiveType.FitModule`, `GameEventKind.ModuleFitted`). Shipped: Storage Loft and Apprentice's Corner, taught by
  Copper Fire (Bjarne 3).
- **Module catalogue** (2026-11-21, §3.7 of the research): 18 more modules from existing materials. Tiers teach them too
  (`BuildingLevel › Unlocks Modules`, known while a building of the kind stands at that tier: `SettlementState.BuiltTier`), and
  `BuildingModules.AnnounceLearned` says what each is when a quest or tier teaches it. Recipes can need a module
  (`RecipeDefinition › Needs Module`, checked in `StationCrafting.Check` against `StationQueue.Modules`, which the station keeps up);
  a thrifty variant (`› Replaces`) takes the plain recipe's place where it is open (`RecipeVariants.OpenAt`: the station's list via
  `StationCrafting.KnownRecipesFor(user, type, queue)`, and workers in `WorkerProduction`). Ore never gets cheaper (a test). Defence
  bonuses on `BuildingBonus`: Health Share (a MaxHealth stat modifier `Construction` keeps), Turn Back Share (`Construction.OnDamaged`:
  a share of the health lost comes back on the striker, never the player's side), Fight Share (`WatchPostArcher`). Fine Chance
  (`StationQueue.FineChance`) adds to gear quality when it is collected (`CraftedWork.Make`). `Construction.IsStaffed` covers buildings
  that aren't stations (the altar). Raids see fitted modules (`SettlementState.NoteBuildings` notes them, `UpgradeBonus` adds them).
  A building taken down puts its modules in store.
- **Finer woods** (2026-11-30, Docs/WoodEconomy_2026-11-30.md):
  - **Finer makes.** A recipe can carry its own Fine Chance (`RecipeDefinition.FineChance`, gear only). The finer-wood makes
    (`*Hardwood`, `*Elderwood` recipe assets) are copies of plain recipes with Hardwood or Elderwood for the plank.
  - **The chance travels with the piece.** Plain and finer pieces share a station's output slot, so each finer piece's chance waits
    in `StationQueue.FinerWood` ("item id|chance", saved, trimmed to the pieces waiting in `TakeOutput`). The collector uses it piece
    by piece through `CraftedWork.GiveTo`'s `pieceChance`. By hand it is passed straight in.
  - **Repairs.** `Repairs.RecipeFor` prefers the plain recipe.
  - **One row per item** (2026-12-10, answer 20 of Docs/GameplaySystemsAnalysis_2026-12-10.md, items-8). The recipe browser groups a
    finer make with the plain recipe of its item at the same station (`RecipeChoices`: same item, station and count, and one of them
    finer). The row carries a chip per make with the swapped material's picture (`RecipeRowView.ShowChoices`). The pick drives the
    name, costs and Make, and is kept per row in PlayerPrefs (`SafeHaven.RecipePicks`, by `BookId`; `RecipeBrowser.Choices`).
    A pick that can't be made gives way to a make that can, plain first, with the Can Make filter on or off (`RecipeChoices.Shown`;
    the pick stays kept), and the row reads the name of the make it shows (`RecipeChoices.RowName`, "Bronze Sword (Hardwood)"), so a
    quick-make never spends a finer material under the plain name. Recipes, saves and worker orders are untouched. Gameplay › Recipe Material Chips off brings back a row per make.
    `RecipeChoicesTests` covers it.
  - **Hardwood bracing** (`WallBracing`) is one Haven-wide purchase at the portal (`SettlementState.WallsBraced`, saved).
    `Construction.ApplyHealthShare` adds `WardBreachSettings.BracedHealthShare` for every piece of `BracedWalls`, standing or built
    later. `FinerWoodTests` covers both.
- **Leather and fabric** (2026-12-02, Docs/FabricLeatherEconomy_2026-12-02.md):
  - **Light leather sets** at tiers II-V beside the metal ones: Cured Leather, Stalker's, Silkshadow and Veilwalker. They are made
    at the Hunter's Lodge, and `RecipeDefinition.RequiredStationTier` makes the Lodge's armour a station tier early, as the Smithy's
    is.
  - **Score and kit.** Each piece shares its metal twin's tier and rarity, so its GearScore is the same, and the asset names sort after
    the metal set's, so `GearBalance.KitOf` stays metal. `LeatherSetsTests` covers this.
  - **Thick-hide makes** use the finer-wood mechanism (`FineChance`, `StationQueue.FinerWood`).
  - **`CompanionKit.Score`** breaks a gear-score tie on armour.
  - **Water.** `WaterSource.ContainersHeld` counts water containers by what they hold. `Fields.PlotShareOf` takes the same water from
    any container.
  - **Light and heavy armour:**
    - Chest pieces carry Blunt, Slash and Stab Resistance.
    - `RaidHarms.BlowsFor` and `Leading` name the raid's main kind of blow on the planner.
    - Heavy armour holds its ground through `CombatTechniqueSettings.Footing`, from `PlayerCombat.ArmourLoad`: worn armour only, not
      weapons. It raises the flinch and knockdown thresholds in `PlayerCombat.OnHurt`.
    - `GearSlots.IsLightPiece` labels pieces in tooltips and steers archer companions (`CompanionKit.Score`).
  - **More finer makes:** Grave Iron for the Iron Mail, and Nykk's Mane for the Hunter's Bow and the Fishing Rod (`FinerWoodTests` pairs)
    (Docs/MetalsAndParts_2026-12-02.md).
- **Stone** (2026-12-02, Docs/StoneEconomy_2026-12-02.md):
  - **Mortared stone** is `WallBracing`'s second kind: Granite Blocks once at the portal, and `MortaredWalls` (stone walls, gates,
    dry-stone) get `MortaredHealthShare` (`SettlementState.WallsMortared`, saved).
  - **The Whetstone** is a repair item with `ItemDefinition.RepairsEdgesOnly`. `ItemInventory.MendWorn` asks `item.Mends(GearSlot)`,
    so only the main hand and the belt tools are mended.
  - **Masons' Granite:** `RingWork.AddQuarryFind` adds `WorkerSettings.QuarryFind` to a broken rock, at home or away, once
    `QuarryFindAfter` (Ravenwood Remembered) is done.
  - `StoneEconomyTests` covers all three.
- **Upgrade tab and window** (2026-11-21, the user's UX pass: "proper art work, not just boxes of text"): `StationUpgradeTab` draws a
  building's next tier (medal, lines with pictures, cost chips held/needed, the button) and its modules (slot cards, rows with each
  module's painting, Fit) from the kit; `StationWindow` shows it as its Upgrade tab, `BuildingUpgradeWindow` (UIWindowId 23) for any
  other building and the build menu's Manage › Upgrade (a wall piece keeps its action-menu page). `MenuPage.Haul` (`MenuHaul`) shows
  things as KitHaul cards in any ActionMenuWindow page (the take-down refund, an upgrade's cost). Module icons:
  `Tools/LocalSpawn/module_icons.json` (`generate_item_icons.py --set modules`), in `Art/Icons/Modules`.
  Fitting is hammered (2026-11-21): `BuildingModules.Fit` pays (or takes a spare) and `Construction.BeginFitting` puts the scaffold up for
  the module's Work seconds; it counts from `FinishFitting` (ModuleFitted raised there), one job at a time with tiers, the station working
  meanwhile; saved as a sixth state part. Not yet: modules
  needing new items (Barrow-iron Anvil, Jeweller's Bench, Burl Still, Jutul Cold Store, Bloomery Hearth, Nykk-hair Lines, Brukam's Horn,
  Living Heart) and their quests and rumours; the Storage Shed's two (the shed already holds a chest's 60-slot most).

## Playtest list 2026-11-27

The user's notes after playing the build of 2026-11-27 (tests: `PlaytestFixes1127Tests`):
- **A held circle opens a portal.** `ExtractionPoint`: the hold filling no longer ends the raid; it opens the stone's portal
  (`IsOpenedByHold`, the overtime portal's look) for the rest of the raid. The player steps through with Interact when they choose, and
  can send freed people home there first (`HomewardSpot`). A boss arrival stone (Turns Back) still leaves at once. `RaidHudView` says so.
- **Results without panels.** `RaidResultsScreen`: no window behind the haul or the facts; the artwork is shaded softly at both sides and
  the words carry a TMP underlay shadow (`ShadowWords`); the title is carved by hand (no window to do it). `KitHaul`: at most 8 a row.
- **Block + attack owed its recovery.** `PlayerCombat.GiveWayToGuard` cutting a swing's recovery sets `recoveryOwedUntil`; attack presses
  wait it out (`OwesRecovery`), except a ready counter and the guard counter just after a block.
- **Build menu glow:** a ring round the whole card (`BuildMenuWindow.CardGlow`), not an outline on the picture.
- **Nodes come back at home.** `Regrowth.HomeDays/HomeRaids/HomeDue`: a non-tree node with Respawn Seconds above 0 gathered in the Haven
  grows back after HavenSettings › Regrow After Days (3) or Regrow After Raids (3, the journal's raid count), whichever first, never
  where a building stands (`BuiltOver`). `ResourceNode` saves `regrowOnRaid`; painted rocks (`TerrainNodeHarvesting.homeDue`) save
  `rockDays`/`rockRaids` in `TerrainTreeMemory`. Saves from before start counting on load. Trees still come back only from saplings.
- **Helpers hammer.** `ResidentLife.WorkJob`: anyone at a scaffold who isn't a builder works as HomeLifeSettings › Builders[0] does
  (gesture, tool, sound).
- **Meals:** every meal's boon lasts 30-60 min (data), and holds hunger for SurvivalSettings › Meal Holds Hunger (600 s), carried in
  `BoonRecord.HungerHeldLeft` through the portal; `PlayerNeeds` doesn't drain hunger meanwhile.
- **Active effects on the C sheet.** `ActiveEffects.On` lists statuses, the mist, boons (with what gave them: `SourceOf`) and skill
  buffs; `CharacterWindow.Effects` shows them as picture cards across the sheet's foot (the sheet is 800 tall), words on hover.
- **Raid hunters can be shaken off.** `MonsterAI.ShakenOffAfterFound` (set by `RaidCreatures.Prepare`): once a relentless hunter has
  seen the player and then lost them for PerceptionSettings › Hunt Shaken Off Seconds (10), it hunts as any creature does.
- **Life motes:** Misty Woods' Life Wells weight 4 → 10; the mote has a rising glimmer (loot sparkle material) and brighter emission.
- **The tusse:** `MonsterDefinition.LadenSpeed` (0.7) while it carries loot.
- **Parry and stagger effects:** bigger, white-gold (`Flash` tone), and lingering 2.5× (`SkillFxPrefabs.Linger`); the stagger plays
  at the creature's middle (`CombatFeedback.MiddleOf`), not at its feet.

## The start menu's living picture (2026-11-27)

The user asked for a start menu "in the style of the cinematics, where there is a moving foreground and background, and some vfx to
make the image come to life", with the camera and animations loopable, a flickering light on the flame and smoke from the chimneys.
The picture is their pick of 16 (8 LocalSpawn models x 2): Z-Image, seed 2711 (`Tools/LocalSpawn/HavenArt/main_menu_*`).
- **`MenuBackdrop`** (on the MainMenu scene's `Main Menu` canvas) draws the first shot of `Data/Cinematics/MainMenuBackdrop.asset`
  behind the menu, layers back to front, with the cinematics' own drawing (`CinematicScreen.DrawLayer`, shared now) and depth
  (`CinematicCamera.Place`). The camera eases from the shot's Camera From to Camera To and back over Sway Seconds (40), leaning a
  little after the pointer (not with a pad). **Loop:** the camera, each layer's Drift (a sway, not a slide) and Opacity curves (the
  trolls' blinks) all repeat every two sways (`LoopSeconds`, 80 s); flicker, embers, fireflies and smoke are random and never repeat.
  It runs on unscaled time. The scene's still picture (`Background`) is hidden while it draws; with no asset set it shows as before.
- **The asset** (29 layers): sky with the trolls and their eye glows, far mist, the houses with window glows and three chimney smoke
  plumes (Motes, not additive), ground mist, the portal and fire with the gate's light, rune light, firelight and its spill on the
  ground and stones (one Flicker Speed, so they flicker together), embers and portal motes, grass, stones, fireflies, a vignette.
  Painted layers are sized to cover the frame at the widest sway plus the lean (`MainMenuBackdropTests`).
- **Layers** come from `Tools/LocalSpawn/main_menu_layers.py` (the backstory splitter, then the back layer set to the painting
  wherever nothing nearer covers it, and the gate's light cut from the portal layer's opening). Change the asset for everything else.
- **`FitColumnToScreen`** (added by `MainMenuView`): the menu column (title, six buttons) reached 964 units on a 720-unit canvas, so at
  16:9 the title was cut and Leave the Forest sat under the screen. It is sized to its children, centred and shrunk to fit.
