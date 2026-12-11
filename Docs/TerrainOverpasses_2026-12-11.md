# Terrain over terrain: paths over valleys, arches, overhangs (2026-12-11)

The user: "a big weakness of Unity Terrain is that terrain cannot pass over itself, e.g. a path over a valley. Then we have to place
objects to make it. Is it possible to add support for this in Unity Terrain?" Analysis only; nothing built.

## Short answer

Not inside Unity Terrain itself. A `TerrainData` is a heightmap: one height for each (x, z). The engine side is closed C++, so no
script or shader can give one terrain two surfaces at the same spot. Unity's announced replacement (Unite 2024: concurrent binary tree
tessellation, built on ECS) is slated for the next generational release, not Unity 6.x. Nothing published says it will have overhangs.

What we can do is make an overpass *look and play* like terrain, made in the World Tools in one step. Three ways, ranked.

## The options

### 1. Recommended: a stacked terrain tile with holes, plus a generated underside

A second, small `Terrain` (for example 64 x 64 m, heightmap 129) placed over the valley at deck height. The Holes brush, already in the
World Tools (`TerrainBrushes.Sculpt` "Holes"), cuts away everything but the path. Below it, a generated rock underside: an arch or crag
mesh from the cliff kit (Wall Crag Kit, columnar cliffs) gives the deck thickness, and edge rocks hide the hole edge.

What it gets for free, because it *is* terrain:
- the same shader (Terrain (World), with tessellation and displacement), the same layers, and the same paint, sculpt and grass tools, so
  the deck matches the ground on both banks exactly;
- terrain grass, details and trees on the deck;
- a `TerrainCollider` that respects holes;
- NavMesh: NavMeshSurface collects both tiles, and the NavMesh is 3D, so agents walk over and under.

What it costs:
- **Code that assumes one terrain under a point.** 94 script files read terrain height. `Terrains.Under` returns the first terrain
  whose x-z rectangle holds the point, and 20 runtime calls still use `Terrain.activeTerrain`. Under a stacked tile both are wrong:
  the valley floor would get the deck's height. The fix is a height-aware lookup, then moving the hot callers to it (footsteps, ground
  marks, hoof prints, decals, harvesting, placement, the raid generator). The lookup returns the highest surface at or below the
  point, ignoring spots in a hole, with the holes mask cached per tile. This is the biggest piece of work.
- **Height-field maps** (sky occlusion, ground light, GroundBlend, mist and fog ground, rain, the minimap) see one height per cell.
  Under a narrow deck they treat the valley as open sky. That is acceptable for a path a few metres wide, and wrong for a wide arch:
  the map could take the lower surface where a stacked tile overlaps.
- **Edges.** Holes have the heightmap's resolution (0.5 m cells on a 129 / 64 m tile), so the cut is stepped. Edge rocks and grass
  cover it, as cave mouths do today.
- **Rendering.** One more terrain draw. Our tessellated terrain shader runs over the whole tile, including the cut-away parts, so keep
  the tiles small. Holes need the `_ALPHATEST_ON` variant: terrain variant stripping stage 1 removes it unless its guard finds holes in
  a TerrainData. The guard reads TerrainData, so this works, but a test must cover a stacked tile.
- **Saves and generated worlds.** The Haven world and the raid generator write one terrain per area. Raids would need a "crossing"
  rule that adds the tile, as bridges are placed today (`RaidBridgeFit`, `RaidLayoutField.Bridges`).

### 2. Terrain-look meshes (what we do now, made better)

A spline tool that builds a land bridge or arch as a mesh, shaded with Mesh Surface (Tessellated) plus GroundBlend.
- **For:** any shape (thick arches, overhangs, cave ceilings); no change to how scripts read terrain height; cheap to draw.
- **Against:** the top does not match the terrain unless Mesh Surface learns to sample the terrain's own layers (a "terrain layers"
  mode with painted vertex weights). There is no terrain grass on it, only scattered meshes. Painting it in the World Tools is a
  separate path. This is today's "place objects" approach with a better generator, not real terrain.

### 3. Voxel overhangs: Digger, or our own

[Digger](https://assetstore.unity.com/packages/tools/terrain/digger-caves-overhangs-135178) sculpts caves and overhangs on top of a
Unity Terrain: it cuts holes and builds marching-cubes meshes that blend with the terrain. It supports URP 17 through a shader package,
and its listing shows Unity 6.0-6.3 as tested. Runtime digging is the PRO version only.
- **For:** true caves and overhangs, brush-sculpted.
- **Against:**
  - Its meshes use its own terrain shader. Ours is generated (`GenerateWorldTerrainShader.py`: tessellation, displacement, hex tiling,
    wetness), so matching the look means porting our shader to its meshes. The raid-look rule (raids must match Haven) makes this a
    hard requirement.
  - It is untested on 6.7.
  - It is a paid asset.
  - Generated raids would need it at generation time.

Building our own voxel or SDF terrain is months of work, and it would replace systems that already work. Not recommended.

## Gameplay notes (apply to any option)

- **Top-down camera** (Keeper's view, the user's first check for terrain): a player or residents under a deck are hidden. `SeeThrough`
  already fades what stands between the camera and the player; it would need to fade the deck and its underside too.
- **Falls:** `RaidChasm` decides when a fall is fatal. Paths over valleys make real drops, so chasm rules and Unstuck must know a deck.
- **Building placement and fields:** Haven placement reads ground height. Without the height-aware lookup, nothing can be built
  under a deck.

## Recommendation

Build option 1 as a World Tools feature, "Overpass", in this order:

1. A height-aware `Terrains.SurfaceBelow(point)` (holes cached per tile), with tests that can fail. Move the runtime callers of
   `Terrain.activeTerrain` and `Terrains.Under` that matter under a deck: player and monster ground, footprints, decals, harvesting,
   placement and NavMesh-adjacent code.
2. A World Tools "Overpass" verb: drag a line across a valley and it creates a small tile at deck height, sculpts the deck and cuts the
   holes, then places the underside rocks and the edge cover. The tile is saved in the world data like other areas.
3. Picture checks in both cameras, the stripper guard test for holes, and a perf row (one stacked tile, top-down camera first).
4. Afterwards: a raid "crossing" rule that uses it where a bridge is placed today, and a SeeThrough fade for decks.

Option 2 stays the route for thick arches and overhangs (rock meshes), which a heightmap tile cannot shape.

## Step 1: built (2026-12-11)

The user approved option 1 ("ja, bygg Overpass etter målingene").

**`Terrains.SurfaceBelow(point, out terrain, out height)`.** Of the terrains whose area holds the point and that have no hole there, it picks the highest surface at or below the point. It still counts a surface up to `Terrains.Reach` (1.5 m) above the point, because feet and marks sit a little into the ground. If every surface is above the point, it picks the lowest one.
- The choice is a small struct, `Terrains.SurfacePick`, which `TerrainsTests` checks with plain numbers: the deck and the valley, holes, sunk feet, a point under the ground, the order of the terrains, and a single terrain.
- The holes come from `TerrainData.IsHole` (a CPU read, about 35 ns).
- Each terrain's position, size and data are read once a frame with the terrain list.
- `At`, `Under`, `GroundHeight` and `GroundSeenFromAbove` (for callers with only x and z) build on it.

**Callers moved.** Each of these was a rectangle test or `Terrain.activeTerrain`. Several also made a new `Terrain.activeTerrains` array per call.
- Ground marks, ground impacts, horse ground and hoof prints.
- Winter tracks, skill effects' ground and decal rings.
- Deep water (NavMesh), placement (build overlay, yards, module dressing, path pieces), tree ground patches.
- The Haven atlas's ground (`HavenPlaceVerbs.Ground`), story nodes, the in-game cinematic's ground and the territory spawner.

The callers that kept their own lookup are the height-field maps, which see one height per cell, as planned. A few others also kept theirs: ambience, the meadow fluff, the ward-breach road, the home portal, the frame benchmark and Haven land.

**An old bug, fixed.** `Terrains.Active` cached its list by `Time.frameCount`, which stays 0 out of Play. In edit mode it never refreshed, so tools saw the terrains of whatever scene asked first. Edit mode now gathers the list on every call.

**Checked.**
- **A throwaway additive scene in the Editor,** never saved. It held a 200 m valley at 2 m and a 64 m deck tile at 12 m, with holes everywhere but an 8 m path along x. All seven cases were right: on the path, under it, over a hole (which also tests the x/z order of the holes), near both edges, beside the deck, and a bird high over the path. The Haven scene stayed clean.
- **Cost in edit mode,** where the list is gathered every call: about 0.5 µs on the Haven, against 49 ns for one `SampleHeight`. In play the list is cached per frame. That cost was not measured in play.
- **Tests:** TerrainsTests 6/6, GroundMarksTests, HorseTests, InGameCinematicTests, HavenPlaceScenesTests and ConventionTests all pass.

**Review fixes (same day).**
- `Terrains.Main`: Unity's active terrain, unless that is a deck, then the largest other tile. Every runtime `Terrain.activeTerrain` call now asks it (ambience, meadow fluff, Haven land, the frame benchmark, the home portal, the ward-breach road). A ConventionTests guard (`TheMainTerrain_IsAskedOfTerrains`, with its canary) keeps it so.
- `Terrains.Invalidate()` after the runtime terrain swaps its data and after the raid map swaps collider data. Edit mode gathers into a new list each call, so a list handed out earlier never changes under its holder.
- `Terrains.HeightUnder` for callers that had their own rectangle tests: bird and goose shadows, fireflies, the raven, the Keeper's view. Water's ground below uses `GroundHeight`.
- Three callers asked at y = 0, which picks the lowest surface under a deck: the ambient swarm point, the Keeper's land marker and the world map's point. They now ask from above.
- TerrainsTests gained four tests on real stacked TerrainData: the deck path and its holes, the far edge and off the tiles, seen from above, and a deck switched off in edit mode.
- The variant stripper: a lightmap check that cannot run now fails the build (it only warned), and a failed build clears its scene request.

## Step 2: built (2026-12-11)

**The verb.** World Tools › the Ravine/Wall row › **Overpass**, or GameObject › Safe Haven › World › Overpass. Draw a line from bank to bank. `OverpassFeature` holds:
- width (3 m), shoulder (1 m), rise (0.5 m arch), thickness (2.5 m: the underside's depth at the middle);
- path ground, edge ground, underside rocks (a cliff kit; default the rock faces), edge cover (a palette; default Rubble) and its density.

**What it builds** (`OverpassBuilder`). It is built with the terrain, and `AffectsHeights` is false, so the valley's heights are never touched.
- **The deck.** A TerrainData asset at `<ground data folder>/Overpasses/<name> Deck.asset` and a child terrain "Deck", marked `OverpassDeck`. Cells are at most 0.5 m, the heightmap 33 to 1025, and the tile may be rectangular.
  - It runs straight from bank height to bank height, plus the arch. The shoulder falls 0.35 m to the edge, and past the line's ends the deck dives into the bank (2 m a metre).
  - A cell is deck where it stands more than 0.15 m above the ground, otherwise a hole.
  - Paint: the path layer over the path, fading into the edge layer over the shoulder.
- **Settling.** Near its holes, where the deck lies within 0.3 m of the ground, its corners go down to 5 cm under the ground over 1 m. The settling fades out up to 0.6 m. That covers its ends on the banks, and its sides where a bank falls away slowly. The deck meets the ground in a smooth line instead of standing on it as a slab, and the ground hides the holes' stepped edge.
- **Its look.** The ground's World shader, with the deck's own displacement material (`TerrainDisplacementEditor`, refreshed when stale) and the ground's surface quality. Pixel error, basemap, shadows, layer and static flags are copied from the ground. Auto-connect is off and the grouping id is the ground's + 1000.
- **The underside.** A rock keel mesh with a MeshCollider. Its material, "Overpass Underside.mat", is Cliff Rock on Mesh Surface (Tessellated), made once beside the Cliff Rock layer.
  - Its side walls go as deep as the side rocks hang, measured from each rock's own points (not its renderer bounds, which MeshSurface pads) and smoothed along the line, so the foot runs in a line.
  - The keel lies below the walls and keeps the section convex, so the far side's rocks never show their backs from under the deck.
  - Its tops follow the deck's edge as built.
- **Side rocks.** Kit pieces along both sides, sized to the underside's depth, only where the edge stands 0.6 m or more over the ground (where it never settles).
- **Edge cover.** Palette pieces on the shoulders, on the deck or on the ground at its ends. None are dropped into the valley.
- Grass within 2 m under the deck is cleared, and so are trees by it. Forests keep their distance as from a path.

The World Builder skips decks: `WorldGround.TerrainAt` and `BuildChangedIn` pass over them, and `RebuildTerrain` warns and does nothing.

**Checked.**
- **OverpassTests 12/12** with plain numbers over a V valley:
  - the deck's shape, holes, heights and paint, and the tile's size;
  - the settling at the bank end, the underside's section depths and the smoothing of the rocks' reach;
  - the World Builder knows the feature.
- **A throwaway additive scene in the Editor:** a 128 m valley with banks at 20 m.
  - The first build took about 1.6 s and a rebuild about 1 s.
  - `SurfaceBelow` and raycasts agree on the path (the deck), the valley floor under it, beside it, the shoulder and the bank.
  - Pictures from the valley floor, the side, top-down, on the deck and at the bank end. They found four problems, all fixed: the backs of rocks showing under the deck (the underside was too shallow at its sides), steps in the underside's foot, the deck's end standing on the bank as a slab, and cover dropping into the valley.
  - The Haven scene stayed clean and the Scene view unchanged.

**The review of step 2** (a subagent read the code; no fault was found in the deck maths). Fixed:
1. **The deck's data is saved with its scene.** It is created as an empty asset and then changed only in memory, and the hook that saves a world's terrain with its scene only knew `WorldTerrain`s. `WorldBuilder.TerrainAssets()` now lists every deck's data too, for the save hook, for the scenes closed unsaved, and for holding it back from other tools' saves.
2. **Editor tools no longer take the deck for the ground.** The Haven generator, the grass, water and terrain-surface tools and World Tools' focus terrain ask `Terrains.Main`. Relief, the water bed carve, erosion's grid, a sculpt session, the World editors' knot heights and their mouse pick on the ground all skip decks. `ConventionTests.TheMainTerrain_IsAskedOfTerrains` now reads the editor's tools as well.
3. **The Keeper's view picks the nearest terrain hit** (the deck over a valley, not the valley under it).
4. **No stale deck.** A line too short to cross, or with no ground under it, removes its deck. The deck is found by its `OverpassDeck`, so a renamed one is not doubled.
5. **The underside's section is really convex.** With one side's rocks hanging much deeper, it bent inwards at the other keel; the depths between the walls now follow the upper hull. Both ends are closed.
6. **Old fallbacks kept.** A Keeper region mark off every terrain keeps the main terrain's height, and `WaterSurface.GroundBelow` in a hole on every terrain the height under it.

Checked: OverpassTests 13/13 (with a deck built by the real builder: it has holes the build's alpha-test guard finds, its data is among the scene's terrain assets, and shortening the line removes it), ConventionTests, WorldToolsReviewTests, ErosionTests and SculptLayerTests pass.

**Known gaps.**
- Deleting an Overpass leaves its deck asset and displacement files in the Overpasses folder. Undoing a first build forgets the asset, so the next build makes another.
- The World shader's puddles show on the deck as on any flat path.
- Height-field maps see one height per cell, as planned.

**Next (steps 3-4).**
- Pictures on real Haven terrain in both cameras, top-down first. An Editor probe built one over a Haven gully (11.6 m deep over 28 m at (-260, 208)) in 1.7 s, and the lookups agree. But a hidden probe camera does not draw the Haven terrain far from the Main Camera, so the pictures need a Play session.
- A perf row on a quiet GPU. (The stripper's hole guard is covered: OverpassTests builds a deck and `TerrainVariantGuards.HasHoles` finds its holes.)
- Later, the raid crossing rule and the SeeThrough fade for decks.

**Found on the way** (both bugs were there before step 2).
- **The Haven's fog after a script reload.** `DayNightCycle` could enable before the weather it reads was loaded. It then set a clear sky's fog (0.006 instead of the climate's 0) and left the Haven with unsaved changes after recompiles. Fixed three ways:
  - `WeatherSystem.Current` gives the opening weather until it has begun;
  - the cycle counts the weather as present when it is switched on;
  - in the editor it applies once more after the reload.
- **The ambient probe every frame.** Unity 6.7 hands back a slightly different ambient probe than it was given, so `DayNightCycle` compared against its own value and set the probe again on every frame. Each new probe makes the GPU Resident Drawer re-light every instance. It now remembers the probe Unity keeps. `WeatherTests.Cycle_SetsTheAmbientProbeOnlyWhenTheChangeShows` had been failing on this.

Sources: [Unity worldbuilding update, Q3 2024](https://discussions.unity.com/t/new-worldbuilding-update-q3-2024-info-revealed-at-unite/1519292),
[Digger documentation](https://ofux.github.io/Digger-Documentation),
[Unity manual: Paint Holes](https://docs.unity3d.com/Manual/terrain-PaintHoles.html).
