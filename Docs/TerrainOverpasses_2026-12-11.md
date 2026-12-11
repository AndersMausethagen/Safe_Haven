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

**Next (steps 2-4).**
- The World Tools "Overpass" verb.
- Pictures in both cameras.
- The stripper's hole-guard test with a stacked tile, and a perf row.
- Later, the raid crossing rule and the SeeThrough fade for decks.

Sources: [Unity worldbuilding update, Q3 2024](https://discussions.unity.com/t/new-worldbuilding-update-q3-2024-info-revealed-at-unite/1519292),
[Digger documentation](https://ofux.github.io/Digger-Documentation),
[Unity manual: Paint Holes](https://docs.unity3d.com/Manual/terrain-PaintHoles.html).
