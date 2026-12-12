# The Haven world map: a bigger world, laid out like V Rising, ringed by forest (plan, 2026-12-11)

The user (translated from Norwegian): "Make a plan for replacing the Safe Haven map with a terrain of this size, inspired by this
map, but without the rocks along the edge. Instead the play area is surrounded by forest, with an invisible boundary that limits
where the player can go. Is this something we can do? How big must the terrain be? Imagine the physical layout is more like picture
2, V Rising's map: made for top-down, with cliffs and flat areas."

Picture 1 is a painted 3:2 map. From bottom-left to top-right it shows Safe Haven Meadows, the Misty Woods, Troll Valley and the
Frostpeak Mountains, ringed by cliffs. Picture 2 is V Rising's Vardoran. This is analysis only: nothing has been built.

The tags below say where each fact comes from:
- **[M]**: measured or read in the project (the file is named);
- **[E]**: my estimate or arithmetic;
- **[W]**: from the web (the number points to Sources).

## Short answer

**Can we do it? Yes.** The pipeline is closer to this than it looks:
- the World Builder already builds features across several terrains and shares the heights at their seams;
- the runtime ground lookups (`Terrains.SurfaceBelow` and friends) handle several terrains, and 46 scripts already loop over every
  terrain;
- the Haven generator already lays the land out as V Rising does: flat benches with cliffs between them, ramps, and roads in
  valleys;
- the prologue already uses the forest-wall edge the user asks for: a boundary of walls, a forest fringe and backdrop terrains left
  out of the NavMesh.

**What must change:**
- the generator plans one square of rings round the portal. It must plan a rectangle of *lands* and write it out tile by tile;
- about a dozen systems assume one terrain (§2);
- the edge needs a forest-wall feature;
- each new land needs its content: places, creatures, resources and art.

**How big? Recommended: 3 × 2 km, six 1000 m tiles.**
- Each tile has a 1025 heightmap, a 1024 alphamap and a 1024 detail map, as today's Haven tile does.
- Today's Haven tile stays where it is, bottom-left as in picture 1, so its coordinates and saves keep working.
- A forest band about 70 m deep runs inside the world's edge. The playable ground is about 5.3 km², 6× today's Haven.
  That is about V Rising's size [E from W].
- From the portal to the far corner takes about 5-7 min on a horse along the roads, or 9-12 min on foot [E].
  So lit boundary stones should become travel points.

**The biggest decision** is whether the new map is a bigger *home world*, with raids still behind the portal (recommended), or an
*open world* that takes in the raid biomes (§4).

**Main risks:**
- **Players don't walk out today.** In 5 of 6 logged runs the player never left the meadows. A 6× world needs reasons to go out,
  not only room.
- **Scene size.** About 35,000 objects/km² today would be about 200k objects.
- **GPU cost** of dense forest seen from above, at the boundary.
- **Save migration** of today's Haven.

## 1. What the game has today

| Fact | Value | Where |
|---|---|---|
| Haven terrain | 1000 × 1000 m at (-500, -30, -500), centred on the portal; height 150 m; heightmap 1025, alphamap 1024 (5 control maps), detail 1024 (29 prototypes); 130,998 trees of 79 prototypes; 18 layers; basemap 1000, pixel error 5, tree distance 680, detail distance 80 | [M] given in the request; `Haven World Recipe.asset` |
| Terrain data on disk | 43.8 MB (`Haven World Terrain.asset`); World Builder stash 11.5 MB; displacement masks 89 MB (raid maps: 22 MB) | [M] file sizes |
| NavMesh | about 161k vertices, 15.0 MB on disk; NavMeshSurface tiles of 256 voxels × 0.167 m (42.7 m), built from physics colliders | [M] `SafeHaven/NavMesh-NavMesh 1.asset`, scene |
| Scene | `SafeHaven.unity` 31.9 MB; about 35,000 objects | [M] file; `HavenWorldDesign.md` |
| Generator | Prepare 21 s + Build 26 s + Finish (NavMesh) 24 s on 1 km², all on the main thread | [M] `ARCHITECTURE.md` › The Haven world |
| World Builder | an edit's rebuild about 2.0 s warm; about 20 MB undo a build | [M] `WorldToolsReview_2026-12-09.md` §I, §J |
| Layout | benches 7 m apart, cliff faces 3.5 m wide, 30 m ramps on paths, scrambles every 90-150 m, roads in valleys (0.9 step); a rim rising 28 m over 45 m at the edge | [M] recipe |
| Content | 12 named regions, 27 places + 30-35 glades (a draw about every 130 m), longest dull walk 52-72 m; building in Haven Meadows (~170 m round the portal) | [M] `Resources/Atlases/SafeHaven.asset`, `HavenWorldDesign.md` |
| Story gating | regions are remembered ring by ring: the near ring after raid 3, the outer ring after the Heartroot, the last at Act II's end | [M] `HavenRings.cs`, `HavenWorldStory_2026-11-26.md` |
| Raids | separate scenes, generated per run on 200 m maps (400 m large); timer 720 s (+750 s large) | [M] `MistyWoods Layout.asset`, `MistyWoods.asset` |
| Boundaries | Haven: a `Boundary` object of box walls; raids fit theirs (`RaidMap.FitBoundary`); prologue: walls + backdrop terrains with forest, out of the NavMesh (`AgentScripts/PrologueLook/Backdrop.cs`, `ForestEdge.cs`) | [M] |
| Perf, far woods (5120×1440, RTX 4090) | GPU 14.0-14.8 ms; trees about 6 ms of it (33 M triangles), shadows 2.5-3 ms, tessellated ground 3.8 ms | [M] `PerformanceResearch_2026-11-30.md` |
| Player log | 5 of 6 long runs never left the meadows; in the longest, 9 min of walking in 82 at home found 2 of 27 places | [M] `HavenWorldStory_2026-11-26.md` §1.2 |
| The user on walking | "walking for several minutes is not fun" (2026-11-27), behind the horse's road bonus | [M] `HorseSettings.cs` tooltip |

## 2. Can we do it? What each part needs

The "Today" column is read in the project [M]. Numbers in the other columns are estimates [E] unless tagged.

| Part | Today | What must change | Size |
|---|---|---|---|
| **Several tiles** | World Builder: `WithSeamNeighbours` builds both sides of a seam a feature crosses, and `ShareEdges` gives the seam one height. The prologue runs on 2 terrains + 3 backdrops. Overpass decks keep out of neighbour stitching (`groupingID + 1000`) | Keep every tile the same size and resolution, one grouping ID, one Y range (-30..120 m, or taller for Frostpeak, the same on all tiles). Lands must not follow tile lines: seams stay invisible | small |
| **One-pass layer limit** | `TerrainSurface` draws at most **14 painted layers** in one pass (64 textures; the all-layers pass already uses all 64, Unity 6.7 plan). A tile painting more falls back to four a pass, up to 3× the ground cost | The limit is per tile, so tiles *raise* the world's total. Rule: a land paints at most about 8 layers, and a tile on a land border at most 14 of the two lands together. The planner counts them per tile and warns | small |
| **Displacement masks** | One `Texture2DArray` per TerrainData (`TerrainDisplacementEditor`): Haven 89 MB | Share one material and mask array between tiles with the same layer list (one per land look), instead of 89 MB a tile | small |
| **NavMesh** | One NavMeshSurface, baked by the generator (24 s/km²); terrain trees left out (`AI_NAVIGATION_IGNORE_TERRAIN_TREES`) | Keep **one** surface over the whole world. Separate surfaces don't connect without NavMesh Links [W9]. Rebuild only the changed area (`UpdateNavMeshDataAsync` with bounds [W10], as `NavMeshColliderCopies` already does). R: about 1 M vertices, about 90 MB, a full bake about 2.5 min [E] | small |
| **Streaming and loading** | One scene, loaded whole (first load about 9 s on D3D11, dev build) | R: no distance streaming. Load all six tiles. Measure whether the scene file and load time call for one additive scene of generated content per tile, loaded behind the loading screen. L: streaming is advisable | medium (tile scenes) |
| **Saves** | Entities are saved by id, with their position, per scene name (`SaveData.EntitySaveData`). Felled trees by index per terrain (`TerrainTreeMemory`). `ExplorationMap` keeps its bits only if the grid is the same size | Keep the scene name `SafeHaven` and the Haven tile's coordinates: old entities load as they are. `ExplorationMap` must save its origin and copy an old 1000 × 1000 grid into the new rectangle. Region names (`TerritoryState`) and place ids are kept or mapped. Trees felled in regenerated woods stand again (by design) | medium |
| **World Builder build and undo** | An edit rebuilds only the terrains it touches | Per tile, unchanged: about 2 s and 20 MB. A feature across a seam builds both, about 4 s and 40 MB [E]. Regenerating everything: about 7 min (6 × 71 s) [E], so each tile must be regenerable alone | small |
| **Memory** | About 44 MB terrain data + 15 MB NavMesh + 89 MB masks | R: about 0.6-0.9 GB of world data [E] (§3.5). Fine on a PC; measure it in the prototype | n/a |
| **Editor terrain workflows** | Unity brushes paint across connected tiles (`HandEdits` respects the grouping ID). World Tools picks the terrain under the mouse, else `Terrains.Main` | Fix the fallbacks: `TerrainSurfaceWindow`, `GrassSetup`, `WaterSetup`. The Haven World Planner previews a rectangle, not a square | small |
| **Code that assumes one terrain** | `Terrains.Main` in 20 places, 11 files. Runtime: `PlacedAmbience`, `MeadowFluff`, `HavenLand`, `HomePortal`, `WardBreachDirector`, `FrameBenchmark`. Editor: `HavenWorldGenerator`, `GrassSetup`, `TerrainSurfaceWindow`, `WaterSetup`, `WorldToolsWindow`. `GrassTerrainColour` is one global map ("the last enabled"). `SceneGroundLight` lays all terrains on one 1025 grid with no bounce (3 m cells at R). `TerrainMist`/`HavenLand` region maps are one terrain's | Each becomes "the tile under the point" or a world-wide map. The grass colour map and the ground light field go per tile, picked by the camera's tile, or become one world atlas | medium |
| **Generator** | `HavenWorldPlan`: square, radial rings round the portal, one terrain | A rectangle of *lands* (§5), heights planned world-wide, written per tile. A keep mask for the Haven's middle. Regenerate per tile | large |

## 3. How big must it be?

### 3.1 Speeds and travel

| Mover | Speed | Where |
|---|---|---|
| On foot, normal | **5.0 m/s** | [M] `PlayerMovementSettings.asset` moveSpeed |
| Running (Shift) | 6.75 m/s for about 8 s from full (100 stamina, 12/s; regen 26/s after 0.9 s). Kept up in bursts: **about 6 m/s** | [M] settings; [E] average |
| Horse (Wild Horse) | trot 6.0; canter 7.2 (free); gallop 8-10 for 7-11 s (10.8 stamina/s of 80-120) | [M] `Wild Horse.asset` |
| Horse canter on a road | 7.2 × 1.15 (road ground) × 1.1 (road canter) = **9.1 m/s**, free | [M] `Resources/HorseSettings.asset`; [E] product |
| Horse off-road | ground factor 0.68-0.92, so a canter of about 5-6.5 m/s | [M] same |
| V Rising | on foot 4, horse 8-11 (game units, about m/s) | [W1] |

### 3.2 What the top-down camera shows

The exploration view [M]: pitch 50°, distance 14-28 m, vertical FOV 40°, starting at mid zoom. The combat view: pitch 58°, 12-20 m.
The Keeper's view: 18-50 m at 50-64°, up to 100 m at 74° on the map step, kept within 210 m of the portal.
The ground it covers [E: frustum geometry, flat ground]:

| View | Camera height | Ground ahead of the player | Width (16:9) | Width (32:9, the user's 5120×1440) |
|---|---|---|---|---|
| Exploration, closest | 11 m | 10 m | 14-26 m | 28-52 m |
| Exploration, middle (default) | 16 m | 14 m | 21-39 m | 42-78 m |
| Exploration, furthest | 21 m | 19 m | 28-52 m | 56-104 m |
| Keeper's view, map step | 96 m | 42 m | 117-145 m | 234-289 m |

At the furthest zoom one screen is about **40 × 30 m of ground**. A cliff 7 m high is a third of the camera's height and reads at
once. A tower 40 m off is outside the frame: landmarks must reach the player as sound, smoke, light or the minimap, as
`HavenWorldStory` §2 (point 5) already says.

### 3.3 How dense the things to find must be

- **Today** [M]: a place or glade about every 130 m, about 70 draws/km², no walk longer than 90 m with nothing on it.
- **What that feels like** [E]: at 5 m/s, 130 m is 26 s, or 4-5 screen depths. That is about right. V Rising's cells read the same:
  every cell has a camp, a resource field, a lair, a ruin or a road.
- **For the new lands** [E]: keep the 90 m dull-walk rule along roads. Allow about 40-50 draws/km² in the wild cells, fewer but
  bigger: camps, lairs, a boss arena, bridges. At R, about 4.5 km² of new land needs **180-220 places and glades**.
- **The content cost**: today's 15 place kinds would repeat. Each land needs about 8-12 kinds of its own, dressed with its own kit.

### 3.4 V Rising for comparison

| | V Rising (Vardoran) | Safe Haven today |
|---|---|---|
| World size | Stunlock never published one [W8]. Early access (4 regions, 2021) was said to be about 4.5 km² [W5][W6]. A guide's 36 km² is unsourced [W7]. **Derived** [E from W2, W3]: teleport positions run X 961-6300 and Y 61-7039 in TilePosition units, 320 to a chunk, and a chunk is 160 world units. That is a bounding box of about **2.7 × 3.5 km (9.3 km²)**, sea and void included, so perhaps 6-7 km² of land | 1 × 1 km (about 0.83 km² inside the rim) |
| Speeds | foot 4, horse 8-11 [W1] | foot 5 (6 with runs), horse 9.1 on a road |
| Crossing the long axis | 3.5 km: about 14.5 min on foot, 5.3-7.3 min on a horse in a straight line [E]. A guide says 12-15 min on a horse end to end without waygates [W7] | 1 km: about 3 min on foot |
| Fast travel | waygates (22 in v1.1 [W2]); they refuse a player carrying resources [W11] | none at home; the portal goes to raids |
| Regions | 9 (Farbane Woods, Dunley Farmlands, Silverlight Hills, ...), about 1-1.5 km across each [E from the map] | 12 small regions inside 1 km² |

### 3.5 Three sizes

The tile grid is aligned on today's tile: tile (i, j) has its corner at (-500 + 1000·i, -500 + 1000·j). The portal is at (0, 0),
500 m from the south-west corner. All figures are [E], scaled from the measured tile in §1. They assume a 70 m forest band inside
the edge and roads 1.3× the straight line.

| | **S: 2 × 2 km** | **R: 3 × 2 km (recommended)** | **L: 4 × 3 km** |
|---|---|---|---|
| Tiles (1000 m: 1025 heights, 1024 paint, 1024 detail) | 4 (2 × 2) | 6 (3 × 2) | 12 (4 × 3) |
| Shape | square; picture 1's four lands squeezed | 3:2, like picture 1 | 4:3, bigger than V Rising |
| Playable ground | 3.5 km² | 5.3 km² | 11.0 km² |
| Portal to the far corner, horse on roads / on foot | 4.8 / 8.8 min | 6.7 / 12.2 min | 10 / 18 min |
| Portal to the far land's middle (horse / foot) | about 3.5 / 6.5 min | about 5.3 / 9.7 min (Frostpeak) | about 9 / 16 min |
| Terrain trees (today's density) + forest band | about 0.5 M + 63k | about 0.8 M + 80k | about 1.6 M + 114k |
| Terrain data / NavMesh | about 175 MB / 60 MB | about 260 MB / 90 MB | about 525 MB / 180 MB |
| Displacement masks (one per land look) | 2-3 × 22-89 MB | 3-4 × 22-89 MB | 4-5 × 22-89 MB |
| Scene objects at today's density | about 120k | about 180-210k | about 400k |
| World data in memory [E] | 0.4-0.6 GB | 0.6-0.9 GB | 1.2-1.8 GB |
| Loading | all at once | all at once; additive tile scenes if the prototype says so | streaming by distance |
| Verdict | if there is no fast travel | **target**: about V Rising's land, built one land at a time | only with streaming, co-op checks and far more content |

The tile size is 1000 m, not 1024 m, so today's tile keeps its place, size and resolution, and its middle stays as it is (§7). Its
1025 heightmap could also split cleanly into four 500 m tiles of 513, if smaller tiles are ever wanted.

## 4. The design decision: a bigger home, or an open world?

| | **A. Bigger home world** | **B. Open world** | **C. Hybrid: A now, land gates later (recommended)** |
|---|---|---|---|
| What the map is | The Haven's land grows into picture 1's four lands: remembered ring by ring, held with boundary stones, with outposts and work sites | The raid biomes *are* the lands; you walk or ride into Troll Valley to raid it | A. Each land is the near, remembered side of a raid biome. The raid of that name is deep in the Mist, through the portal. Later, a lit land may get a raid gate at its far edge as a second way in |
| Raid generation | unchanged (a 200-400 m map per run, fresh each time) | lost: the lands are fixed ground. Only spawns and sites could vary, so replay value drops | unchanged |
| Portal | still the way to raids and the voice of the story | only a fast-travel point | unchanged; gates are optional |
| Extraction | unchanged (Pillar C: risk and essence) | walking home replaces it. The essence rule ("at home it would be free") breaks | unchanged |
| Saves | one bigger home scene | the whole world persists, every camp and boss | as A |
| Co-op | as today: the host's world, a guest may be in another scene | everyone in one 6 km² scene. Creatures and the host's authority cover all of it, and network interest management is needed | as A |
| Performance | home scenes are calm | raid combat density across the open world | as A |
| Effort, risk | large, low risk | very large; most raid systems are reworked | large, low risk |

**Recommendation: C, starting as A.**
- It keeps everything that works: generated raids, the portal, extraction, essence and co-op.
- It gives picture 1's geography a meaning. The lands open in the order `HavenRings` already uses: Misty Woods land as the near
  ring, Troll Valley as the outer ring, Frostpeak last.
- It fixes the logged problem, because each land holds what home needs (§8 risk 1).
- A whole land can still become an open raid later, as an experiment, without touching the rest.

## 5. V Rising's layout, for our top-down camera

### 5.1 Cells, levels and ways between them

- **Cells**: flat benches about 60-150 m across, at least two screens wide (§3.2), each with one use. This is the generator's
  terrace model: `terraceStep` 7 m, `riserWidth` 3.5 m, `benchRoll` 0.3. Fights need a room; ramps and fords are choke points
  (`HavenWorldDesign` rule 2).
- **Levels per land** [E]:
  - Haven Meadows: shelves of 3.6 m, as today.
  - Misty Woods: 2-3 benches of 7 m.
  - Troll Valley: plateaus 3-5 benches up, cut by gorges 2 benches (14 m) deep with the river at the bottom.
  - Frostpeak: 6-9 benches (42-63 m) climbing to a summit plateau.
  - Water runs from Frostpeak down to a lake near the Haven, as today's lake is the low point.
- **Ways between cells**:
  - ramps of 30 m on every road that climbs a step (13°, fine for horses and residents);
  - scrambles every 90-150 m so no bench is cut off;
  - **passes**: a road valley cut through a ridge between two lands;
  - fords, and bridges as Overpass decks over Troll Valley's gorges. A deck measured +0.5 ms GPU top-down, so use 3-5 in the world.
- **Land borders**: a cliff line or a river with 2-3 crossings, so each land reads as its own, as V Rising's regions do.
- **Roads**: one trunk road from the Haven into each land, with branches, all painted as Road ground. A horse canters at 9.1 m/s
  there, so the roads are the fast way.

### 5.2 Picture 1 on the tile grid (north up)

```
 z=1500 +-------------------+-------------------+-------------------+
        | (0,1) Misty Woods | (1,1) Troll Valley| (2,1) Frostpeak   |
        | north: dense      | plateaus, gorges, | Mountains: snowy  |
        | conifers, mist    | river, bridges    | benches, summit   |
 z=500  +-------------------+-------------------+-------------------+
        | (0,0) Safe Haven  | (1,0) Misty Woods | (2,0) Troll Valley|
        | Meadows (today's  | south + the great | lowlands, pools,  |
        | tile, portal *)   | lake              | river to the lake |
 z=-500 +-------------------+-------------------+-------------------+
      x=-500              500                1500                2500
```

| Land | Ring (opens) | Ground and trees | Cliff kit | Signature |
|---|---|---|---|---|
| Safe Haven Meadows | home | today's Haven look; the meadows stay | Haven Lake Crags | the settlement; fields, the pond |
| Misty Woods | near ring (after raid 3) | Mossy Forest look, cedars, always in mist | Mossy Forest Crags | glades on benches, a lake with islands |
| Troll Valley | outer ring (after the Heartroot) | stone, gravel, meadow grass (Raid Troll Valley look) | Troll Valley Wall Crags, columnar cliffs | gorges, bridges, pools |
| Frostpeak Mountains | last (Act II's end) | **new**: snow, scree, ice; spruce | **new** (or snow on existing kits, to check) | stepped peaks, shrines, rare ore |

Today's 12 regions become the sub-regions of Haven Meadows and the edge of the Misty Woods land. Their names and boundary stones
are kept.

### 5.3 Cliffs from what we have

- **The terrain makes most cliffs**: the plan steps the land and the World Builder's cliffs sharpen it with Shaping Cut. Far from
  paths the tessellated Cliff Rock layer is the face, as today.
- **Rock pieces only where walked beside**: along cliffs within 30 m of a path, glade or place (`cliffRockNear`). Rock pieces are
  the heaviest objects in the world, at 2.5 objects a metre.
- **Kits by land**: Haven Lake Crags, Mossy Forest Crags, Troll Valley Wall Crags and the columnar cliffs. Frostpeak needs a kit or
  a snow variant.
- **Ravines** for gorges, **Walls** for ruins, and **Overpass** for bridges.

### 5.4 Read from above (the rules already in `HavenWorldDesign`, kept)

Height is a line, never a slope. No tree stands within 4.5 m of a cliff. A crown that hides a cliff or a path goes. Each land has
its own ground, trees, water and mist.

Checks per land, as the planner does today:
- the share of ground that can be reached;
- the longest dull walk;
- dead ends;
- a top-down screenshot at every place (visual care: close-ups and the game view of every seam).

## 6. The forest boundary

### 6.1 Its bands, from the playable ground outwards

1. **Fringe** (10-25 m, walkable): meadow into shrubs, young birch, then spruce, with a lobed edge of bays and headlands. This is
   the prologue's `ForestEdge` ecotone.
2. **Thicket at the wall** (8-12 m): fallen trunks, root walls and bramble along the wall line, so the stop is *seen*. The player
   never walks into air.
3. **Deep forest** (from the wall to the terrain edge, about 55-85 m; the wall line wanders ±15 m about 70 m inside the edge):
   dense canopy, the mist thicker deeper in. In the story's terms it is where the forest forgets: the Mist begins.
4. **Backdrop skirt** (outside the tiles, about 150-250 m): for the action camera's horizon only. Low-resolution terrains or a canopy
   mesh, with no colliders, no NavMesh and no shadows (the prologue's `Backdrop.cs`).

Today's rim (28 m over 45 m) becomes bands 2-3 on the Haven tile's south and west edges, so the playable ground there stays the same.

### 6.2 The invisible boundary

| Who | How they are stopped |
|---|---|
| Player | A closed chain of tall box colliders (or a mesh strip) on a new *World Edge* layer, along the wall line. The `CharacterController` stops there, dodges and rolls included. Projectiles and the camera ignore the layer |
| Horses (ridden too) | Ridden horses move with `NavMeshAgent.Move` (`HorseMotion`), so the NavMesh edge is their wall. NavMesh Modifier Volumes, *Not Walkable*, cover bands 2-4, as `DeepWaterMarks` does for deep water. They are needed because the NavMesh ignores terrain trees |
| Hound, residents, creatures, game | NavMesh only. Spawn zones and resource points stay inside, as the planner already places them only on reachable ground |
| Raven, world map | Flights and map clicks are clamped to the playable outline |
| Cameras | Top-down: no clamp needed. The deep band (55-85 m) is deeper than the view reaches past the player: 19 m ahead, 52 m to the side on 32:9. Keeper's view: stays within its 210 m circle round the portal. Action camera: the skirt and fog close the horizon |
| Feedback | No HUD marker (HUD rule). The thicket shows the edge. The portal speaks one line the first time, and `GameMessages` posts nothing more |

### 6.3 How it looks from above

At the wall, half the frame is canopy: lawn, shrubs, birch, then a dark spruce wall with mist in it. A few trails lead to places at
the edge, such as the existing Farewell Stones, and end at a barricade of trunks. They never end at nothing. The world map paints
the band dark, because the map is read off the NavMesh.

### 6.4 What it costs [E]

- **Trees**: R has a wall line of about 9.4 km. The deep band (60 m at a tree per 10 m²) is about 57k trees; the fringe and thicket
  (20 m at one per 8 m²) about 24k. That is **about 80k instances**, about 10% of the world's trees, spread over the edge tiles.
- **GPU**: only what is in view draws. At the wall the frame is like the measured **far woods** spot: GPU 14.0-14.8 ms at 5120×1440,
  of which trees 6 ms and shadows 2.5-3 ms. That is the target to beat.
- **Savings**:
  - Trees more than about 40 m past the wall cast no shadows. A low sun throws a tree's shadow up to about 40 m.
  - The wall itself uses the existing shadow proxies.
  - The skirt uses impostor-first prototypes.
  - LOD0 stays inside the top-down view (the 11-09 rule).

## 7. Moving today's Haven over (nothing deleted)

- **Kept as it is**:
  - the Haven tile's place and data in the middle, about 250 m round the portal: the yard, shelves, knolls, stream, pond and
    buildings;
  - every object in 05 Gameplay and 06 Story & Events.
  A *keep mask* in the new plan protects these, plus a stamp of about 20 m round each story or quest object further out. The plan
  blends into its new ground over about 50 m.
- **Planned again**: the Haven tile's outer ring (rim, edge woods) as part of the new lands. Today's 12 regions, 27 places and
  their ids and names carry over, so `PlaceDiscovery`, `TerritoryState` and quests keep working. A place that must move keeps its id.
- **Rebuilt from the plan**: the atlas (`BuildHavenAtlas.cs`), the mist map, `HavenLand`'s maps and the exploration map (old bits
  copied in at the tile's offset).
- **Tested**: on a copy of Hakon's journey save in isolated play. Never `sh_save` in a probe.

## 8. Staged plan

| # | Work | Effort [E] | Measure, and the gate to go on |
|---|---|---|---|
| 0 | The user answers §9 | - | - |
| 1 | **Prototype, one tile.** A scratch scene, never the live Haven. One new 1000 m tile of Misty Woods land: cells on 3 levels, a road with ramps, one Overpass, a 300 m stretch of forest wall (all four bands). Then the seam with a copy of the Haven tile | 3-4 days | **Top-down first** (quiet PC, FrameBenchmark spots at a cell, a cliff edge, the wall and the seam). GPU at the wall must be no worse than the far woods (≤ 14.8 ms at 5120×1440). Then the action camera. Also: tile memory, load time, NavMesh bake time and size. Probes: the horse, hound and a resident never path past the wall. No step or crack at the seam in close-ups. A build across the seam ≤ 4 s, undo ≤ 40 MB |
| 2 | **World plan for lands**: a rectangle; the lands painted on a small picture (1 px = 10 m) that the planner reads; a recipe section per land; the keep mask; the planner shows the whole world | 1-2 weeks | replans in ≤ 5 s; reachable share, dull walks and dead ends per land; painted layers per tile ≤ 14 and all layers ≤ 16 (the user, 12-11) |
| 3 | **Multi-tile generator** and the single-terrain fixes (§2): per-tile output and regeneration, a shared displacement array per look, `Terrains.Main` call sites, grass colour and ground light per tile, `HavenLand`/mist per tile, exploration map origin, a 3:2 world map, one NavMeshSurface; rivers and lakes across the lands (the user, 12-12) | 2-3 weeks | generate R; per tile ≤ 2 min; tests: no seam step (as `PrologueMeadowTests`), one-pass layers, saved positions |
| 4 | **World Edge feature** in the World Builder: a closed spline gives walls, Not-Walkable volumes, the three bands, mist and the skirt | 3-5 days | targeted tests: player blocked; agents never beyond; raven clamped; top-down screenshots at the wall |
| 5 | **Haven migration** (§7) | about 1 week | Hakon's save copy loads: buildings, found places, lit stones and residents in place; the exploration map is kept |
| 6 | **Lands, in ring order**: Misty Woods land, then Troll Valley, then Frostpeak. Each with places, creatures by distance band, resources, one region arc, and its kit (Frostpeak's art is new: snow layers, kit, trees) | 2-3 weeks a land, plus art | per land: FrameBenchmark spots, the dull-walk rule, a reason to go (what home needs from it), a playtest log of walking |
| 7 | **Travel**: the road web; travel between the portal and lit boundary stones | 3-5 days | in logs: the time from home to each land; walking share |
| 8 | **Build pass** per land: load time, build size, a co-op visit (`HavenSync` over all tiles), the hitch count | 2-3 days each | load ≤ 2× today's, no new hitches ≥ 50 ms |

**Step 1, broken down (2026-12-11).**
- **1.1 A safe prototype scene. Built 2026-12-11** (`HavenPrototypeScene`). It is a copy of `SafeHaven.unity`, because the game
  knows the Haven by that scene's content (its player, camera, light and mist) and a bare scene would measure nothing real.
  - **Copied and re-pointed (20 files, 181 MB, git-ignored):** the terrain data, the World Builder stash, the displacement
    material, masks and layers, the grass colour map, the surface profile, the mist map, the Haven Lake palettes, crags and
    paint rules, and the overpass deck. Also copied: the shared `Riverbank` biome preset, because it holds two of those palettes.
  - **Not copied:** the NavMesh. It is binary and holds the terrain's data, and a rebake deletes the asset its surface held. The
    prototype bakes its own. The Haven has no lighting data asset.
  - **Checks:** a leak check refuses a copy still reaching a Haven file. The Haven generator refuses to run in a prototype. A
    NavMesh rebake refuses while the Haven is open beside one, and pickers in the Haven never offer the copies.
  - **Play caveat:** the game knows the Haven by the scene name `SafeHaven` (`HavenVisit`, `HorseHerd`, `FrameBenchmark` starts
    a new game in it). So 1.4 measures in the prototype with its own probe, not FrameBenchmark's route.
- **1.2 A land tile beside the Haven. Built 2026-12-11** (`HavenLandTile`, `LandTilePlan`,
  `LandTileRoute`; Safe Haven › World › Haven Prototype › Make Land Tile, with `Data/World/Lands/Misty Woods Land.asset`).
  - **The tile:** (1, 0), 1000 m east of the Haven's. Its terrain data, material, stash and mist map are its own, in the
    prototype's `Lands/Land Tile 1,0` folder. It is placed after the Haven's in the hierarchy, so the Haven stays
    `Terrains.Main`.
  - **Its ground:** benches a terrace step apart, and cliff lines that wander (two octaves of noise). Each shared edge has a
    scramble under 30°, and there are ragged glades. It is painted by the Mossy Forest rules, which use world noise, so they
    meet the Haven's paint without a seam. The woods hold 170,870 trees and rocks, kept clear of glades, cliffs and the road;
    the grass covers 1.05 M cells.
  - **The Haven's east rim is opened once** (a marker file records it):
    - heights are spread out from the band inside the rim;
    - the woods' paint is eased in;
    - details and trees are carried out from the band;
    - the edit is told to the World Builder as a hand edit, so later builds keep it.
  - **The road:** 1079 m from the Haven's path across the seam. It is routed on 5 m cells, with a cost that rises with slope and
    near cliffs (a line smoothed between points otherwise cut a corner over a cliff). The World Builder builds it as one path
    over both terrains.
  - **The overpass:** a ravine 9 m deep crosses the road on a bench. It is placed where the road runs straightest and the
    ground across is flattest, near 45 % of the road's length on the tile, at least 8 m from a cliff line. It bends more the
    farther it runs from the road, so it reads as worn by water. The ravine is cut first. Then the road is split where it
    meets unchanged ground, and an `OverpassFeature` carries it 14 m over the ravine: a deck of the road's own ground, with
    the woods' rubble along its edges. The deck's data lies in the tile's folder, so a new make takes it away.
  - **Measured:**
    - the seam differs by 0.000 m, both after the road and after a second make;
    - a make takes 57 s;
    - where the rim is opened, the ground stays within 4.1 m of the band after the road's build, so the build did not raise
      the 28-50 m rim again;
    - no object is left off the ground;
    - top-down, the road runs on across the seam.
  - **Not yet:**
    - a grass colour map per tile (step 3; the Haven keeps the one map);
    - the Haven's save and regrowth parts on the tile (`TerrainMoss`, `SaveableEntity`, `TerrainTreeMemory`,
      `PlantedTrees`), so the game does not yet remember changes made there.

    A make cannot be undone: the undo history is cleared after it.
- **1.3 A 300 m stretch of forest wall. Built 2026-12-11** (`LandTileWall`, made with the tile; recipe fields under Forest
  Wall). It runs on the tile's south edge from x 650 to 950. The wall line wanders ±15 m about 70 m inside the edge and turns
  down to the edge at both ends, which closes the deep band; with the ends it is 416 m long.
  - **Fringe:** young cedars, saplings, maples and shrubs, thick at the thicket and thinning out over a lobed 10-25 m. Before
    it lies a strip of open ground: the woods give way 3-14 m before the fringe.
  - **Thicket:** 10 m deep. Two rows of trunks lie along the line, with stumps, boulders and shrubs among them. There are 1,016
    pieces.
  - **Deep forest:** tall cedars about 3.2 m apart (one per 10 m²), with young ones under them (1,932). The mist map is thicker
    in this band, 0.7 to 1 deeper in.
  - **Skirt:** a terrain of its own past the edge, along the stretch only (past its ends the edge is open, and a skirt there
    looked like ground to walk on). It reaches 6 m in under the tile's edge, 1 m below the tile's lowest ground there, so the
    two unstitched terrains never open a crack, and rises into forested hills. It has no collider, lies out of the NavMesh and
    of light bakes, casts no shadow, is painted with one layer (the displacement keeps a 1024² height map a layer: the tile's
    eight cost 42.7 MB) and carries a `TerrainSkirt` marker: the World Builder never takes it for ground (`WorldBuilder.NotGround`,
    wherever overpass decks were skipped).
  - **Stops:** box colliders on the **World Edge** layer (layer 9), 7 m in from the thicket's playable side (`StopDepth`, 0.7 of
    the thicket): the player walks in among its stumps and shrubs and is stopped at its trunks. Each box is at most 10 m long and
    reaches from 2 m under the lowest ground along it to 28 m over the highest (read every metre), so no dip or rise opens a gap.
    Not-Walkable volumes (2.5 m cells) cover only what lies wholly past the stop; the boxes stand in the NavMesh as a wall, so it
    runs right up to the stop and nothing that follows the player there is out of reach (a stop at the wall line left a 10 m safe
    strip). The road is routed outside the wall's bands (`LandTileRoute.Find`'s `barred`, a 12 m margin).
  - **The layer:** layer 8 has no name in Tags and Layers, but the player's Starter Assets prefabs stand on it. The first make
    named it World Edge (the player then stood on the wall's layer); it was moved to layer 9, which nothing uses, and the code
    only finds the layer by name. HavenLandTileTests holds that no prefab stands on it and that it stops the player.
  - **Not yet:**
    - projectiles and the camera do not yet ignore the World Edge layer (step 4);
    - trees deep past the wall still cast shadows (to try if 1.4 measures too much).
- **1.4 Measurements** as in the table above, top-down first, on a quiet PC. So far (2026-12-11, in the prototype, before the
  review fixes above were remade into it):
  - **NavMesh:** a bake of both tiles 3.8 s (deep-water marks 0.24 s); 179,033 vertices, 78,501 triangles, a 15.9 MB file.
  - **Agents never path past the wall:** one agent type (Humanoid) serves the horses, the hound and the residents. 134 paths from
    the playable side towards the deep band ended outside it, no corner past the wall, no NavMesh triangle in the deep band or the
    skirt, and no way round the two ends.
  - **A build across the seam:** the road's knot 7 m from the seam moved 2 m and back: 1.9-2.0 s a build (the Haven's own Trail 72:
    1.25-1.5 s); undo 26 MB for the two builds (Trail 72: 22 MB); the ground came back to the bit. Within the gate (≤ 4 s, ≤ 40 MB).
  - **Tile memory:** terrain data 16.7 MB + paint 21.3 MB (file 26.6 MB), its own displacement maps 48 MB (height maps 26.7 MB,
    paint 21.3 MB); the Haven's: 15.7 + 53.3 MB, maps 128 MB. The tile's features: 1,024 objects (723 renderers, 76 colliders);
    the tile's folder 103 MB on disk, of which the old skirt's masks were 42.7 MB (now one layer, about 5 MB). The prototype scene
    file is 32.0 MB against the Haven's 30.4 MB.
  - **Found and fixed:** the tile's road painted three Haven layers in after its displacement was made (masks for 5 of its 8
    layers: the road lay flat on the tile and displaced on the Haven, a step at the seam). The make now rebuilds the tile's
    displacement after the road; the editor's watch on layers only knew terrains seen before.
  - **Measured 2026-12-12, after the tile was remade with the 1.3 fixes** (61 s; seam error 0.000 m; the NavMesh baked again in
    4.0 s, 179,339 vertices, 15.9 MB):
    - **Conditions:** a quiet PC (no game, LocalSpawn paused), the editor's Play (isolated saves) at 1628×916, two rounds after a
      thrown-away warm-up. GPU is from FrameTimingManager, median of 120 frames. The editor adds its own cost, so the spots are
      compared with the Haven's far woods (FrameBenchmark "far", 260, 180), not read as absolute.

      | Spot | Top-down GPU | Main thread | Triangles | Action GPU | Triangles |
      |---|---|---|---|---|---|
      | Far woods, Haven (the reference) | 12.9-13.3 ms | 14.7 ms | 17 M | 22.1-22.3 ms | 54 M |
      | Cell (760, 120) | 12.1-12.8 ms | 14.6-14.8 ms | 28 M | 23.5-23.6 ms | 97 M |
      | Cliff edge, the ravine (938, -110) | 13.6-13.8 ms | 15.1-15.4 ms | 29-30 M | 20.4-21.0 ms | 80 M |
      | Wall (800, -405), facing it | 11.7 ms | 14.2-14.8 ms | 17-18 M | 22.4-22.5 ms | 97 M |
      | Seam on the road (500, -220) | 12.3 ms | 14.4-14.5 ms | 15 M | 20.4 ms | 58 M |

    - **The gate holds.** Top-down, the wall costs less GPU than the far woods (11.7 against 12.9-13.3 ms). With the action
      camera it costs the same (22.5 against 22.2 ms, within the 2 ms noise). The cliff edge is 0.5 ms over the far woods top-down,
      also within noise.
    - **To watch:**
      - The land's woods draw 1.7× the far woods' triangles top-down at a cell or the ravine, and 1.8× with the action camera at
        the cell and the wall (97 M against 54 M). On this GPU it costs little time; on a weaker one triangles weigh more.
      - Before step 6, measure a dev build on a lower-end setting and try the woods' LOD distances or density first. The trees
        deep past the wall still cast shadows (1.3's open point).
    - **The seam close-ups,** top-down and action, on the road and in the woods: no step, crack or line in paint or grass.
    - **Load:** from Play to the prototype's scene entered, about 9 s in the editor (the scene file is now 34.4 MB; the
      prototype's folder 265 MB). A build's load time waits for a dev build, on request.
- **1.5 The loop test** (added 2026-12-11; the user agreed to every recommended answer in
  [WorldAndRaidsResearch_2026-12-11.md](WorldAndRaidsResearch_2026-12-11.md) §7). Run it in the prototype before step 2, so the lands are
  designed around it:
  - **Traces** from the prototype land's elites, camps and places open the Misty Woods raid at tier I. The first one is certain,
    and there is a pity counter.
  - **A Trace's origin** picks the raid's tale (rumour, set piece).
  - **Raids give a little less of the basic goods**, as one tunable number.
  - **One playtest with logging**: walking share, lands entered, the time from home to a Trace to a raid.
  - **Ways** (the raid options exploring teaches, within a budget the ward sets) follow once Traces work. Until then the ward's
    gate stays, so nothing is taken away before its replacement exists.
  - **Built 2026-12-12** (code in ARCHITECTURE.md "Traces"; tests `RaidTracesTests`, 10):
    - Two Traces for Misty Woods tier I (`Data/Items/Traces`):
      - **Moss from the Old Barrow**, a place's find. It is certain, taken once per character, and its tale is Barrow Hoard.
      - **Fang from the Old Den**, dropped by the den's wolves. The elite's chance is 0.5 with the pity counter (sure on the 4th
        kill without one); a plain wolf's is 0.08. Its tale is Wolf Den.
    - In the prototype scene (not in git), under "Land Loop Test": the rules, where to look and the land's log over tile 1,0.
      The barrow is at (565, -150) and the den at (945, -262), 3-4 wolves with one elite, west of the ravine.
    - Raids give 0.85 of the basic goods (oak wood, grey stone, sticks, small rocks, nettle fibre), and a harvest that gave some
      keeps at least one. The number is RaidPacingSettings › Raid Basic Goods.
    - The live Haven is unchanged: its scene has no rules, so no raid asks for a Trace there.
  - **Play-checked 2026-12-12** (Play Loop Test, isolated saves; the real saves' and the build list's checksums were the same
    before and after):
    - The portal refused tier I without a Trace, with the "where to look" line. The moss went to the bag through the loot window.
    - The camp stood 3-4 wolves on the NavMesh as the player came near. The elite had its ring and title and paid no raid prize.
    - Over 11 clearings, the elite left a fang 7 times (missed 0→1→2, then the 50% roll). The plain wolves left one 4 times in
      about 30 kills, near their 8%.
    - The planner listed both Traces first ("opens tier I · The Open Hoard / A Wolf Den") and opened the tier. Choosing the fang
      made Wolf Den the tale.
    - The launch took the fang only, and the raid stood all three rumours, the tale's site included.
    - Extracting came home to the prototype. The cleared camp stayed empty (15 minutes not yet passed). The log held LandEntered,
      LandLeft (192 s), LandCampCleared, TraceFound, TraceUsed and RaidFinished.
    - Found and fixed in the check: a return from a raid logged the land as entered "first" again (`LandTileLog` now keeps the
      session's lands).
    - From a 13-point review, fixed:
      - a Trace's darkness reaching friends and the briefing;
      - the loop test's backup kept in `Library/`, so a quit or crash can't leave the prototype on the build list;
      - saves isolated again after a reload during Play (the prologue preview too);
      - the content audit's new field, plus six older unsorted fields (prologue, oaths, sagas);
      - a Trace's row naming a tale that won't come up;
      - false "camp cleared" rows;
      - the camp's refill not holding across raids;
      - the planner's default tier;
      - the pity tooltip;
      - TraceUsed logged only for a launch that went;
      - the planner rebuilding on every click.
  - **Not yet / unverified:**
    - Co-op: the camp answers to the host only. Only the host's kills give Traces, and a friend's copy of the elite shows no ring.
    - The camp's state and the lands entered are not saved, only kept for the session.
    - The icons are TrollMoss and WolfFang's.
    - The den does not read as a den from above (logs and a dark column; art work).
    - The pity-forced drop has been seen only in the test, not in play.
    - A human playtest.

**Step 2, the world plan for lands. Built 2026-12-12** (code in ARCHITECTURE.md "The Haven's world as lands"; tests
`HavenWorldMapTests`, 9). Safe Haven › World › Haven World Map Planner, with `Data/World/Lands/Haven World Map.asset` and its land
map `Haven World Lands.png`. It plans only: nothing touches a scene.
- **The recipe** (`HavenWorldMapRecipe`): the world's rectangle (origin (-500, -500), 3 × 2 tiles of 1000 m), the land map
  (300 × 200 px, 1 px = 10 m, picture 1's layout), the keep mask, the benches, the forest wall, the ways and a section per land:
  - its key colour, ring, levels, woods and grass, paint rules and grounds, and the few **border grounds** it paints on a tile
    another land holds;
  - its places, creatures, resources and scenes, the same kinds the Haven's recipe uses.

  The four lands: Safe Haven Meadows (ring 0), Misty Woods (1), Troll Valley (2) and Frostpeak (3). Troll Valley and Frostpeak
  hold stand-in places and resources only, until step 6.
- **The plan** (`HavenWorldMap`), in this order:
  - **Benches** over the whole world, the land tile's model: each bench takes its land from the picture and its level from the
    land's range, and no two neighbours are more than a step apart. Where two lands meet on one level, one bench steps, so the
    border reads by a cliff. A point's land is its bench's, so borders follow the cliff lines.
  - **The keep mask**: today's Haven within 250 m of the portal, the lake with its bank, and a stamp round each story or quest
    object beyond (Take From The Haven Scene fills these). Inside the mask the plan is the Haven's own ground and paths; it eases
    out over 50 m, and to nothing at the Haven tile's seams.
  - **Trunk roads**: from where the Haven's roads leave the mask, one to each stretch of a land, in ring order, each branching
    from the nearest road. Each ends at the stretch's **boundary stone**.
  - **Closed borders**: a border's cliff can be climbed only at its crossings, which are where the roads cross it plus a few
    spread along it (2-3, at least 150 m apart).
  - **The rest**, each land by its own rules: places, glades with trails, creature zones (lairs first), resource clusters, and
    scenes where a walk passes nothing. A spur or trail starts from a way in its own land and never climbs a border's cliff off a
    crossing (before the review fix, 1 spur and 1 trail did, in the real world).
- **The measures**, per land: walkable area, the share reached from the portal, dull walks (longest, and how many are over
  90 m), dead ends and empty ground. Per border: crossings, and metres on one level. Per tile: painted ground layers and slots,
  each land counting all its layers where it holds the tile and only its border grounds elsewhere. On the Haven's tile the live
  terrain's painted layers count, plus any home layer it does not hold yet.
- **The planner window** shows the whole world at 1152 px (lands, relief, the Haven's own plan in the keep, ways, stones,
  problems) beside the stats.
  - **Paint Lands** paints onto the PNG; a stroke saves it and replans. Undo Stroke puts it back, only into the same file.
  - Point at the map to read a spot: its land, bench, height, and whether it is past the wall or out of reach.
  - Checked by hand in the editor: a stroke changed 652 pixels and replanned, Undo gave back the file to the byte, Take From
    The Haven Scene found 38 story objects and the same two keep points, and the console showed no errors.
- **Measured** (seed 1212; 792 benches, 744 scrambles, 8 crossings, 4 stones):
  - **Replan:** 1.9-2.0 s for the world plus 1.1 s to draw it, so about 3 s while the Haven's plan is kept (the window keeps it
    until the Haven's recipe changes) and 4.5 s cold. Within the gate (≤ 5 s).

    | Land | Walkable | Reached | Longest dull walk (over 90 m) | Dead ends | Empty ground |
    |---|---|---|---|---|---|
    | Safe Haven Meadows | 0.60 km² | 100% | 60 m (0) | 0 | 35% |
    | Misty Woods | 1.77 km² | 100% | 68 m (0) | 0 | 29% |
    | Troll Valley | 1.82 km² | 100% | 476 m (23) | 0 | 46% |
    | Frostpeak | 0.83 km² | 100% | 332 m (8) | 0 | 56% |

  - **Tiles:** painted layers 14, 10, 7 (south row, west to east) and 10, 7, 4 (north row); slots 16 on the Haven's tile and the
    same as painted elsewhere. All within the cap (≤ 14 painted, ≤ 16 in all).
  - **Borders:**
    - Meadows | Misty Woods: 3 crossings, 655 m on one level.
    - Misty Woods | Troll Valley: 2 crossings, 205 m on one level.
    - Troll Valley | Frostpeak: 3 crossings, 338 m on one level.
    - Meadows | Troll Valley: they meet only at a corner.
- **From the review, fixed:**
  - Spurs and trails could climb a closed border from the other land's road.
  - Routes starting deep in the keep mask could not get out; checked with keep radii 250-450 m: 4 stones and every place reached.
  - Undo Stroke could write into another land map.
  - A land map that is not PNG or JPEG was read as the stand-in picture; painting is now for PNG only.
  - A stroke released outside the window was lost, and a replan could drop a stroke.
  - Metres Per Pixel was ignored (the picture was stretched over the world); the planner now warns when the sizes differ.
  - The keep mask stopped hard at the Haven tile's seams.
  - A road that climbs a border off a scramble did not count as a crossing.
  - The border test only mirrored the plan's bookkeeping. It now walks the ground and every way of five worlds.

  Found in the hand check: after a script reload the window lost the Haven's plan.
- **Not yet:**
  - **Generation:** step 3 must paint the border grounds on tiles a land does not hold, as counted here.
  - **Haven Old Moss:** the Meadows land's Old-Growth rules ask for it. The Haven terrain holds it in a slot but paints nothing
    with it today (Fit keeps the Haven at 14 painted). Step 3 or 5 chooses on purpose.
  - **Water:** rivers, lakes and meres across lands. Now step 3.2.
  - **Open borders:** the metres where two lands still meet on one level (655 m Meadows | Misty Woods).
  - **Content (step 6):** Troll Valley and Frostpeak have no creatures or scenes yet; empty ground is 29-56%. *Planned since (see
    "Progression" below); their creatures and resources are still not in the world itself.*
  - **Frostpeak's art.**
  - **Timing:** the replan time is measured on this PC only.

**Progression in the plan. Built 2026-12-12** (the user: "Tilpass world design og spilloppbygning"; the design and its reasons are in
`WorldProgressionDesign_2026-12-12.md`; tests in `HavenWorldMapTests`).
- **Sources:** the twelve known places of the raids' Traces, with nothing hostile within 60 m. The tile maker stands them as finds that
  renew, with the portal's rules.
- **Choices:** every fork of the roads is marked, with a cairn 25-35 m before it. Lookouts have a second way back to the road. Each
  boundary stone has at least three ways. Roads run on through Troll Valley and the Misty Woods.
- **Content planned:** Troll Valley 19 places, 21 creature zones; Frostpeak 8 and 9. Iron is the valley's; the woods show three small seams.
- **Ground kept for step 5:** nine more keep points, so act II's places and five territory stones stay where they are.
- **Changes to the steps below.** Step 5 also gives each place that loses its mountain a high bench, with its id. Step 6 places the planned
  creatures and resources. Step 7 already has its stones' ways.

**Step 3, broken down (2026-12-12).** The gate: generate R; each tile in 2 min or less; tests for no seam step, one-pass layers
and saved positions. The user asked for more rivers and lakes (12-12), so water comes in as 3.2, before the lands get content.
- **3.1 The generator. Built 2026-12-12** (code in ARCHITECTURE.md "The world's tiles"; tests `HavenWorldTilesTests`, 5). It runs
  in a second prototype, `Prototypes/Haven World R`, so step 1's prototype keeps its loop test. To use it, run Safe Haven › World ›
  Haven Prototype › Make World Prototype Scene, then Make World Tiles there.
  - **What each tile gets:**
    - ground from the plan's benches, eased into the Haven's edge;
    - paint within the layers the planner counted: the holding land in full, the others' border grounds, rock on the steep;
    - each land's woods on its own ground, grass by ground, and mist per land;
    - the Haven's east and north rims opened once.

    The plan's ways become World Builder paths over all six terrains.
  - **Measured** (seed 1212, the quiet PC; plan 3.4 s, all in 194 s):

    | Tile | Holder | Time | Layers painted / held | Trees, undergrowth and rocks |
    |---|---|---|---|---|
    | 1,0 | Misty Woods | 32 s | 9 / 10 | 196,852 |
    | 2,0 | Troll Valley | 19 s | 6 / 7 | 139,560 |
    | 0,1 | Misty Woods | 32 s | 9 / 10 | 199,962 |
    | 1,1 | Troll Valley | 19 s | 6 / 7 | 138,487 |
    | 2,1 | Frostpeak | 11 s | 3 / 4 | 7,779 |

    - **Ways:** 94 paths, 19.6 km, built in 51 s.
    - **Tiles:** every tile well inside the gate (2 min or less).
    - **Seams:** all seven at 0.000 m.
    - **Layers:** after the ways, each tile paints all it holds; the Haven still paints 14 of 16.
    - **Checks:** no prototype file reaches the Haven, nor the other way; the console showed no errors.
  - **Found while building, fixed:**
    - **Undo:** Unity's undo stack overflowed when the World Builder recorded six 1 km terrains, and the groves' thousands of
      objects, in one build. The generator's builds now record no undo (`WorldBuilder.WithoutUndo`). The history is cleared
      after each tile.
    - **East seam:** the opened rim was painted with the holding land's ground, which drew a straight line where the land just
      across is Meadows. The rim now paints the land just across the seam.
    - **The mountain's flank:** the Haven's mountain meets its north edge (x -500 to -80) 40-70 m above the benches beyond. There a
      60 m ease made a straight 60° wall of rock 420 m long, with a trail down it. The ease now widens as far as keeps the
      flank at 30° or less, up to 250 m; measured, 28° at its steepest.
    - **Paused builder:** opening a fresh prototype pauses the World Builder, because every feature looks changed. Make takes
      that as built itself.
  - **From the review, fixed:**
    - Making a tile again stitched it to the old ground of tiles also being made again. All of them are removed first now, and a
      stitch eases over 30 m and is reported.
    - A failure halfway left half a world unsaved. It now saves what was made and says so.
    - The ways' build outcome was not checked.
    - Other open scenes would have been built too. Make now refuses while another scene is open.
    - A land's own rock rule also painted its soft grounds. It now paints rock grounds only.
    - The tile's paint rules pointed at the Haven's copy instead of the prototype's.
  - **Fixed in 3.2:** a step in the ground at the Haven's north-west corner (see there).
  - **Not yet:**
    - **Frostpeak:** grey rock only, with no woods (its art is step 6).
    - **Meadow Grass:** Troll Valley's border ground is not among the Haven's 16 layers, so the opened rims leave it out.
    - **Haven Old Moss:** still unused.
    - **Trees:** a Misty Woods tile has about 200,000 trees, undergrowth and rocks (the Haven has 131,000). Measure this in 3.8
      before step 6.
    - **The plan and the flank:** the plan's ways and reach measures do not see the flank below the mountain.
    - **The forest wall:** step 4.
- **3.2 Water: rivers and lakes across the lands. Built 2026-12-12** (code in ARCHITECTURE.md, the planner's and the tiles'
  bullets; tests `HavenWorldMapWaterTests`, 10, and two in `HavenWorldTilesTests`). **The gate holds:** water seen from above costs
  0.17-0.22 ms of GPU (below).
  - **What the world has now** (seed 1212):

    | Land | Water's share | Lakes | Rivers and streams | Falls | Fords | Bridges |
    |---|---|---|---|---|---|---|
    | Safe Haven Meadows (new ground only) | 0.2% | 0 | 0.2 km | 1 | 1 | 0 |
    | Misty Woods | 2.8% | 6 | 3.6 km | 6 | 18 | 0 |
    | Troll Valley | 3.9% | 5 | 4.1 km | 12 | 20 | 0 |
    | Frostpeak Mountains | 1.3% | 3 | 2.0 km | 6 | 4 | 1 |

    - **Cold Water** runs from a tarn in Frostpeak through Troll Valley's big lake (about 100 m from middle to shore) and a lake in
      Misty Woods to the Haven's lake.
    - **North Water** ends in a lake north of the Haven, **South Water** in one south-east of it.
    - Seven meres and five springs each send a stream to the nearest water.
    - Every land is still 100% reached.
  - **How it lies:** water runs over the benches, so it never climbs. The benches beside it step down to it, and it falls a whole
    cliff (7 m) where it leaves one. Lakes lie on level benches, clear of the cliffs.
  - **Crossings:** deep water (over 0.7 m) is crossed at fords and bridges only. A trunk road gets a stone bridge where one spans the
    river bank to bank; every other way gets a ford: a gravel bar 0.3 m deep, 10 m long. A river nothing crosses for 160 m gets a ford
    of its own.
  - **Amounts are data:** rivers and their stops, meres, springs, widths and ford spacing are on the Haven World Map recipe, the
    lakes' water and shore ground on each land. The planner shows the result in about 3 s and reports what there was no room for.
  - **Measured on the remake:** all in 274 s, the slowest tile 37 s, ways and water 111 s. Seams 0.000 m, no console errors. No
    river knot is dry, and the bank lies under the water at 4 of 623. Tiles paint 14 / 13 / 9 / 13 / 10 / 6 layers or fewer.
  - **Water from above, measured 2026-12-12** (the world prototype in the editor's Play, 1920×1080, LocalSpawn paused, no game
    running; the water pass on the GPU with every water renderer shown and hidden, two pairs a spot):

    | Spot | Top-down | Action |
    |---|---|---|
    | Far woods, Haven (no water in view) | 0.01 ms | 0.00 ms |
    | The big lake's shore, Troll Valley | 0.19 ms | 0.08 ms |
    | The largest lake's shore, Misty Woods | 0.19 ms | 0.02 ms |
    | Below a fall, Frostpeak | 0.20 ms | 0.16 ms |
    | A ford | 0.22 ms | 0.32 ms |
    | The bridge | 0.17 ms | 0.40 ms |

    - The RTX 4090 ran at about 1.7-1.9 of 3.1 GHz, so at full clock it costs less. At 5120×1440 (3.6× the pixels) expect at most
      0.8 ms top-down and 1.5 ms with the action camera [E].
    - **In scripts:** `WaterInteractor` takes about 0.5 ms with the profiler on: 46 interactors each ask all 69 water surfaces. The
      lands added about half of them. Done in 3.8 (a world box per surface, asked first).
    - **How not to measure:** the editor is held up by the main thread here (17-20 ms), and `FrameTimingManager`'s GPU time then
      follows the main thread, not the GPU's work. It hid the water in ±1 ms. Ask each pass instead (`ProfilerRecorder` with
      `GpuRecorder`). Step 1.4's GPU numbers have the same weakness.
    - **The main thread:** 17-20 ms against 14-15 in step 1's prototype, even in empty Frostpeak. `CullScriptable` takes 8.4-8.8 ms.
      This was first blamed on the world's 50,900 renderers. 3.8 measured it: it is the 800,000 painted trees, and it is fixed there.
  - **Found while building, fixed:**
    - **Seam corners (a defect of 3.1):** the tile north of the Haven had a step of up to 54 m between its first two columns. Each
      edge's ease was spread by itself, so a corner had two widths. The four edges are one ring now.
    - **Fords as deep as the river:** the World Builder moves a feature's knot values when a knot is put into its line, so values set
      before the line were lost: no ford was shallow and no river grew wider. The line is laid first now.
    - **Falls without foam:** at 61° the water shader shows almost none. Falls stand at 70-78° now and run white.
    - **Trails beside a bridge or a ford:** a way that meets a river within 16 m of a crossing goes over that crossing.
    - **Perched water** by the Haven's seam: the river lies to its lower bank now.
    - **The prototype used two of the Haven's own palettes.** It uses its copies now.
  - **To know:**
    - River valleys run through the lands' borders, so more of a border has no cliff: Misty Woods | Troll Valley 205 → 667 m, Troll
      Valley | Frostpeak 338 → 647 m. The boundary stones and step 4 must allow for it.
    - South Water's second stretch is 1.5 km on one level, with no fall.
    - Fish need no work: they live in any open water.
    - The plunges' foam and mist only run in Play.
- **3.3 `Terrains.Main` call sites. Done 2026-12-12.** In Play in the world prototype `Terrains.Main` was World Tile 1,0, not the
  Haven, so all 11 files would have read the wrong ground.
  - **New lookups** in `Terrains`: `LandAt` and `LandHeight` (the tile under a point, never an overpass deck) and `RaycastLand`
    (a pointer against every tile).
  - **Runtime:** placed sounds (high ground, trees, cliffs, still water), meadow fluff, building from the portal, the breach's road
    line, `HavenLand`'s area and the frame benchmark ask for the land where they need it. Trees are indexed a tile at a time, only
    the tiles in hearing range.
  - **Editor:** the Haven's generator takes the Haven's own tile (the one over the portal). The grass, surface and water tools take
    the selected terrain or the one in view.
  - **Guard:** `ConventionTests.TheMainTerrain_IsAskedOfTerrains` now fails on `Terrains.Main` outside the World Tools too. Tests:
    two in `TerrainsTests` (tiles side by side with a deck, the pointer).
  - **Found, for 3.5:** the lands' tiles have no `TerrainTreeMemory` or `PlantedTrees` (a tree felled there is forgotten on a
    reload, and nothing can be planted there), no `TerrainMoss` and no `GrassTerrainColour`.
- **3.4 One set of height maps for the world. Done 2026-12-12.** Each tile kept an array of its own with the displacement height of
  every ground it paints, so the same ground lay in up to six of them.
  - **Now:** a `TerrainReliefSet` (`World Displacement Masks.asset`) holds each ground's heights once. A terrain with a set on its
    `TerrainSurface` › Relief reads that, and its baked layer settings say which slice each layer is. The set grows when a tile paints
    a ground it lacks, and never moves a slice, so the tiles already reading it stay right. A changed map is baked again in place.
  - **Who uses it:** the prototype's Haven copy, its overpass decks (a deck takes its ground's set) and the five land tiles. A
    terrain without a set keeps its own array as before (today's Haven, raids, the prologue, arenas).
  - **Measured:** 19 grounds for 6 tiles that paint 67 layers between them. On disk 386 MB became 53 MB; in GPU memory about 190 MB
    became 53 MB [E from the slice counts; 3.8 measures it in a build]. The world is made in 251 s (274 s before).
  - **Tests:** `TerrainReliefSetTests` (3) and, in `TerrainDisplacementTests`, a layer told to read another slice draws as that slice.
  - **Left for 3.8:** every layer's colour, normal and mask textures are shared assets already; only the settings textures are per tile.
- **3.5 Per tile:** grass colour (`GrassTerrainColour`), ground light, `HavenLand`, mist, felled trees' memory, planting and moss.
  - **Seen in 3.4's pictures:** the lands' grass is a flat bright green, as only the Haven's tile has a ground colour map.
  - **Built 2026-12-12 (code and tests; the prototype is not remade with it yet):**
    - *Grass colour:* every tile bakes its own map, last of all, with the ways' paint in it. Maps of terrains that touch are laid
      together into one texture as they load, so the grass reads one map as before and nothing is added per blade.
    - *Felled trees, gathered rocks, saplings:* every tile has a `TerrainTreeMemory` and a `PlantedTrees` and a save id that stays
      the same when it is made again ("world-tile-1-0"). A placed node belongs to the land it stands on. `PlantedTrees.Current` is
      gone: callers ask for the land under the spot, and a sapling at an edge checks the next land's trees too.
    - *Mist:* each of the four mists drawn has its own map of where mist lies (only one tile's could be drawn before), and a mist
      no longer fades out along a side where another tile's joins (a clear stripe lay along every seam).
    - *The Haven's look* (`HavenLand`: forgotten ground, tints) eases out over the last 45 m toward a side where another land begins.
    - *Ground light:* the field keeps the size it has in the Haven (1000 m, 2 m a texel) and follows the player. It moves in steps of
      500 m when the player is within 200 m of an edge the world goes on beyond, and fades to open ground over the last 60 m there. By
      the portal it is exactly the Haven's tile, so the Haven looks as it did. A move is worked out on two threads and drawn and handed
      over a little each frame.
    - *Moss on the stones* (`TerrainMoss`): **not on the new tiles.** Its surface is one sheet of 128 x 128 cells over the whole
      terrain, 8 m a cell on a kilometre, which can't follow rough ground. The lands' moss is painted ground.
  - **Seen in Play 2026-12-12** in the prototype made again (255 s, height seams 0.000 m): grass, mist and light join over the seams. A
    move of the light field takes 7.6-9.3 s beside the game; its slowest frame costs 17-24 ms (29-38 before the cover was drawn in
    8 x 8 blocks).
  - **Paint over a land border, fixed 2026-12-12:** each land's rules used to be laid over the last one's, so the order decided what
    showed, and a tile could lack the land just past its seam. Every land is now painted by itself on the ground as it was, and the
    results are mixed by their shares (`PaintMixed`). A land within 6 m of a tile counts on it. Where the total stays within 14
    painted layers a land brings all its grounds, else only its border grounds. The tiles paint 10 / 8 / 10 / 8 / 4. The paint's step
    over a seam is 0.036-0.090, against 0.031-0.071 between ordinary neighbouring cells.
- **3.6 The exploration map. Built 2026-12-12 and seen in Play.**
  - It lies over all the world's terrains from their south-west corner, in cells of 2 m over 3 x 2 km (the Haven alone keeps its size).
    A save from the Haven's own map keeps what it knew, where it lies.
  - Insight for explored ground is counted by area, so a finer or coarser cell gives the same.
  - The painted map is 1536 x 1024 for the 3:2 world, read terrain by terrain and a row of paint at a time.
  - The whole world is too dense in one picture, so the world map can be looked at closer: the wheel or the right stick goes to
    the pointer, the middle button drags (`WorldMapView`).
- **3.7 One NavMeshSurface** over all tiles. **Done 2026-12-12:** baked in 11.2 s; 31.8 MB, 327,142 vertices, 139,880 triangles, 2,235
  deep-water marks. Of 530 legs along the ways 519 are whole. The other 11 are spurs that end inside a seter's house, on its step or
  at a small cliff, and one way that lies wholly on the Haven's tile and is not built before step 5. Nothing to fix.
- **3.8 Measures and tests. Done 2026-12-12 in the editor; a build is still to be measured.** Quiet PC, LocalSpawn paused.
  - **Painted trees were the main thread's cost.** Unity goes through every painted tree of every terrain for every camera, also of a
    tile three kilometres away. `TileTrees` (new) stops drawing the trees of the tiles no camera can show. Main thread, ms:

    | Spot | Top-down before | after | Action before | after |
    |---|---|---|---|---|
    | The portal | 23.8 | 13.3 | 26.3 | 16.0 |
    | Far woods, Haven | 21.5 | 14.1 | 32.2 | 25.4 |
    | Misty Woods | 22.3 | 14.5 | 32.8 | 25.5 |
    | Misty Woods, deep | 21.3 | 13.9 | 34.5 | 29.1 |
    | Troll Valley, where four tiles meet | 20.7 | 15.9 | 23.2 | 19.5 |
    | Troll Valley, east | 18.8 | 11.1 | 19.4 | 11.3 |
    | Frostpeak | 18.6 | 11.2 | 19.5 | 11.2 |

    `CullScriptable` fell from 8-11 to 0.8-6 ms. A tile's trees coming or going gives no hitch that can be told from the noise. The
    tile the player stands on still costs 2-3 ms, the Haven's 131,000 trees as before.
  - **Far renderers:** switching off 57,000 of them saved less than 1 ms. They need no work.
  - **While riding** over a seam (12 m/s) every tenth frame takes 40-60 ms in the editor. The same ride wholly inside the Haven does
    the same, so it is not the world's size. The profiler's shares in the slow frames: the editor's own loop about 9 ms; the reflection
    probe following the player 4-9 ms; physics about 5 ms, most of it the broad phase (`BpSAP.postUpdateWork`).
    *Suggested, not done:* Physics › Broadphase Type to Automatic Box Pruning. It is a setting for the whole project, so it is the user's call.
  - **Memory in the editor:** graphics 5.9-6.0 GB, of which textures 1.7-1.9 GB.
  - **Saved positions:** a copy of a mid-game Haven save loaded in the six-tile world. 463 saved things found, none missing, 18
    destroyed as saved; buildings within 0.10 m of the ground; the five residents on the NavMesh; a stable set down in Frostpeak
    stood there after a save and a load. Loading took about 21-25 s in the editor.
  - **One-pass layers:** `HavenWorldMapTests` holds every tile to 14 painted layers, for five seeds.
  - **Still to measure:** frame time, load time and memory in a Windows build at 5120 x 1440. Builds are made when the user asks.

**Step 4, the forest edge. Built and seen in Play 2026-12-12, in the prototype.**
- **The line** is worked out from the plan (`HavenWorldMap.WallInset`, 70 m in, 45 m on the Haven's tile, wandering 15 m), not drawn as
  a spline: it follows the map when the map changes. It is 9,587 m long and closed. `WorldEdgeLine` measures from it.
- **The bands** (`HavenWorldTiles.Edge`): an open strip, a lobed fringe of young trees, a thicket of trunks, stumps and shrubs, and deep
  forest with mist to the world's edge. About 52,000 deep trees, 19,000 things in the thicket, 12,000 in the fringe. On the Haven's
  own tile only the thicket is laid, in the old woods of its rim.
- **The player** is stopped by the line itself (`WorldEdge`), 7 m into the thicket, **not by box colliders as 6.2 says**: about 70 physics
  queries in the game ask every layer and would have hit 900 invisible walls. Their own steps end at the line and turn along it;
  a blink, a blow or an old save that lands outside is put right before the camera follows.
- **The NavMesh** ends there too: 1,607 Not-Walkable volumes, and not one triangle past the line. Of 530 legs along the ways the same
  519 are whole as before. A ridden horse that walks off the NavMesh over a gap asks `WorldEdge.Allows`.
- **The portal** says one line the first time (`PortalMoment.WorldEdge`). It has no recording yet.
- **No skirt** was built: in the action camera the deep forest and its mist hide the world's end at all the 13 places looked at.
- **Nothing planned lies outside it**; making the world says so, or names what does. A test holds the real map to it.
- **Review:** the wall first cleared 6-7% of the woods in the middle of the tiles (the depth was known only to 40 m, the strip could
  ask for 49 m). Fixed and counted again: 18.6 against 18.7 trees per 100 m2.
- **Seen in Play:** stopped, sliding and set back at five places; a tamed horse at three; the line said; the map's dark band.
- **Still to measure:** the wall's frame time in a build, against the far woods. In the editor, with other work on the GPU: 14-18 ms.
- **Not checked:** arrows and loot that land just past the line, creatures that leap off the NavMesh.

In all, R takes **about 2-3 months** of work plus Frostpeak's art [E]. After step 1 a stop costs little, and the prototype tile
stays useful.

### Risks

| Risk | What helps | What to measure |
|---|---|---|
| 1. A bigger world nobody walks (5 of 6 runs never left the meadows) | Lands open ring by ring; each land gives what home needs (stone, ore, a resident's work site); travel points; sound and smoke landmarks | walking time and lands entered (`PlaytestLogger`: `RegionEntered`, `PlaceFound`) |
| 2. Scene size: about 200k objects, a scene file of about 190 MB [E]; editor and load times | Generated content in one additive scene per tile; rock pieces only near paths | the prototype's objects and MB a tile; scene open, save and load times |
| 3. GPU at the forest wall and in dense woods | No shadows deep; shadow proxies; impostor skirt | FrameBenchmark at the wall, top-down then action |
| 4. Systems that assume one terrain (§2) | Fix the list first (step 3), with a test per system | no errors and the same pictures at a seam |
| 5. Too many layers on a land-border tile (more than 14 painted falls back to 3 passes; more than 16 in all leaves the rest flat) | Planner budget per tile; `TerrainLayerSlots` caps every terrain at 16 | painted and total layers per tile |
| 6. Save migration (exploration bits, region names, place ids, felled trees) | Ids and names kept, origin saved, a copied save tested | Hakon's save copy |
| 7. Content volume (180-220 places at R) and Frostpeak art | Build lands in order; per-land place kinds; LocalSpawn kits | dull walks, repetition in screenshots |
| 8. Co-op: a bigger world to send a guest; `HavenSync` watches only the active scene | Keep one active scene, or teach `HavenSync` the tile scenes | a co-op visit at each build pass |

## 9. Open questions for the user (recommended answer first)

**Answered 2026-12-11.** The user: "gjør anbefalt på kartplanen" ("do what is recommended in the map plan"). Every answer below is
the recommended one: a bigger home world (C) of 3 × 2 km in six 1000 m tiles; the Haven bottom-left on its own tile and
coordinates; the outer Haven planned again; free travel between the portal and lit boundary stones; a visible thicket and one
portal line at the edge; the raids stay; Frostpeak's art after the prototype and the Misty Woods land. Step 1 (the one-tile
prototype) starts now.

1. **A bigger home world with raids behind the portal, or an open world?** Recommended: a bigger home world (C). The lands are the
   remembered near side; the raids go deep into the Mist.
2. **How big?** Recommended: 3 × 2 km in six 1000 m tiles, opened one land at a time.
3. **Where does the Haven go?** Recommended: bottom-left, as in picture 1, on its own tile and coordinates (saves keep working).
4. **May today's outer Haven (past about 250 m) be planned again into the new lands?** Recommended: yes, keeping the meadows, every
   building and every story or quest object, and every region and place name.
5. **Fast travel?** Recommended: between the portal and each lit boundary stone, free. The first trip to a land is on foot or on
   horseback.
6. **How does the edge tell you?** Recommended: a thicket you can see, and one line from the portal the first time. No HUD marker.
7. **Do the Misty Woods, Troll Valley and Frostpeak raids stay too?** Recommended: yes. The land is the near side; the raid is deep in
   the Mist.
8. **Frostpeak's art (snow ground, cliff kit, spruce)?** Recommended: after the prototype and the Misty Woods land, made with LocalSpawn.

## Sources

**In the project:**
- `Assets/_Project/Data/Player/PlayerMovementSettings.asset`, `PlayerStaminaSettings.asset`
- `Assets/_Project/Data/Horses/Wild Horse.asset`, `Assets/_Project/Resources/HorseSettings.asset`
- `Assets/_Project/Data/Camera/PlayerCameraSettings.asset`, `Assets/_Project/Resources/KeeperViewSettings.asset`
- `Assets/_Project/Data/World/Safe Haven/Haven World Recipe.asset`, `Assets/_Project/Resources/Atlases/SafeHaven.asset`
- `Assets/_Project/Data/Raids/MistyWoods.asset`, `Maps/MistyWoods Layout.asset`
- `Assets/_Project/Scripts/Environment/Terrains.cs`, `TerrainSurface.cs`, `GrassTerrainColour.cs`
- `Assets/_Project/Scripts/Editor/Level/World/WorldBuilder.cs`, `OverpassBuilder.cs`, `HandEdits.cs`
- `Assets/_Project/Scripts/Editor/Environment/TerrainDisplacementEditor.cs`
- `Assets/_Project/Scripts/Rendering/SceneGroundLight.cs`, `Environment/Atmosphere/ExplorationMap.cs`
- `Assets/_Project/Scripts/Save/SaveData.cs`, `Gathering/TerrainTreeMemory.cs`, `Horses/HorseMotion.cs`, `Raids/Map/RaidMap.cs`
- `AgentScripts/PrologueLook/Backdrop.cs`, `ForestEdge.cs`
- `Docs/HavenWorldDesign.md`, `LevelDesign.md`, `HavenWorldStory_2026-11-26.md`, `PerformanceResearch_2026-11-30.md`,
  `WorldToolsReview_2026-12-09.md`, `Unity67UpgradePlan_2026-12-10.md`, `Territory.md`
- `Assets/_Project/Scripts/ARCHITECTURE.md` › Drawing a large world, The Haven world

**On the web:**
1. TheGamer, V Rising horse guide: "a speed of four" on foot, horses 8 to 11.
   https://www.thegamer.com/v-rising-horse-guide-locations/
2. Michaelangel007, vrising_cheat_sheet (v1.1): TilePosition = chunk × 320 + 160; boundary points 961-6300 × 61-7039; 22 waygates.
   https://github.com/Michaelangel007/vrising_cheat_sheet
3. odjit, KindredPortals README: "Chunks are 160x160 coordinate points / 32x32 tiles". https://github.com/odjit/KindredPortals
4. Stunlock Studios, Dev Update 11, The World of Vardoran: four regions in early access.
   https://blog.stunlock.com/v-rising-dev-update-11-the-world-of-vardoran/
5. Steam discussion, 2021-12: "with 4,5km² V Rising is roughly as big as ONE standard island in Valheim" (a player's figure;
   staff: "the size of the game is changing all the time").
   https://steamcommunity.com/app/1604030/discussions/0/3192487812591024886/
6. Steam discussion, 2022-05: the same 4.5 km² figure, unsourced. https://steamcommunity.com/app/1604030/discussions/0/5154944131321287563/
7. vrisingguides.com, Map guide: 12-15 min end to end on a horse; 36 km² (unsourced, low confidence). https://vrisingguides.com/map
8. ExitLag, V Rising map guide: no dependable official size. https://www.exitlag.com/blog/v-rising-map/
9. Unity AI Navigation, Connecting NavMesh Surfaces: separate surfaces need a NavMesh Link.
   https://docs.unity3d.com/Packages/com.unity.ai.navigation.components@1.0/manual/ConnectingSurfaces.html
10. Unity Scripting API, `NavMeshBuilder.UpdateNavMeshDataAsync` (rebuilds the NavMesh inside the given bounds).
    https://docs.unity3d.com/ScriptReference/AI.NavMeshBuilder.UpdateNavMeshDataAsync.html
11. Game Voyagers, How to travel across the map in V Rising: waygates teleport "provided you carry no resources".
    https://gamevoyagers.com/how-to-travel-across-the-map-in-v-rising/
