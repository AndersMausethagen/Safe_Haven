# World look review, 2026-12-04

The user (2026-12-04): "Look at the prologue world. Especially the starting zone. Do every trick you have learned while creating
procedural generation for Misty Woods and Troll valley ... make the prologue really stand out and be a beautiful starting area,
filled with details ... the grass in Troll valley looks way to thin and small ... much longer and denser and wind shall move through
it like waves in the ocean in patches ... look at details on every biome ... Have a world designer and artist review the world and
implement what they suggest. Do the same thing with Haven as well. It looks very barren and flat in a lot of areas. Especially the
middle-zone."

Two review agents (a world designer, an environment/technical artist) looked at baseline shots of the prologue and the Haven and at the
grass shader and data. Their points, condensed, with what was done. P1 must, P2 should, P3 nice.

## Grass (artist A)
| Item | Status |
|---|---|
| P1 Troll Valley tall grass as camera-facing long blades (5 segments, ~1 m), not cards | Done: Valley Meadow Grass (24 blades, 240 tris) |
| P1 Density: most of the floor covered | Done: Meadow Grass 1.5/cover 1, Mossy Forest Floor 1.2/0.9 |
| P1 Far thinning without holes (widen survivors by 1/sqrt(kept)) | Done (all camera-facing grass) |
| P1 Gust fronts across the wind, calm patches, tips lowered, phase coherence | Done (Grass.shader, opt-in) |
| P1 Wind sheen + normals tilting downwind | Done |
| P1 Creatures part the grass | Done (GrassInteractor on every creature) |
| P2 Valley colours drier | Done |
| P2 One shared gust map for grass, trees and sound | Done: Shaders/WindGusts.hlsl (the grass's fronts), trees sway harder in a passing front, the wind loop swells at the player (WindGusts.cs) |
| P1 Telegraphs above tall grass | Checked in a launched raid: attack rings show over the 1 m grass |

## Prologue (designer 1-2, artist B-D)
| Item | Status |
|---|---|
| P1 West void | Done: backdrop terrains W/N/S (forested hills, layered-rock rim, the road leaving through a notch) |
| P1 Waterfall hero view | Done: the raids' falls sheet with foam/spray/mist, the stream meanders, pool under the fall, stepping stones |
| P1 North escarpment ("crates") | Done: terrain faces of layered rock, heights by knot, hero rocks at the foot, trees on the rim (both escarpments) |
| P1 Camp sense of place | Done: lean-to, woodpile, racks, barrels, sacks, trodden earth, trail and bucket at the stream; ruined foundation and broken skigard NW |
| P2 Road | Done: darker prologue Cart Track layer, natural look, edge stones. Ruts: tried as Dirt Path decals along the road, dropped (no visible ruts, square edges, a seam every piece); the paint is too coarse (~0.6 m) for them |
| P2 Lawn, slabs | Done: tall-grass and flower drifts, heather patches, ferns only near trees, granite slab clusters, erratics |
| P2 Hero tree | Done: lone birch at (-305, 28) |
| P1 Errors | Stripes fixed (base repainted); no tree stands in the lake (checked); floating trees outside: covered by backdrops |
| P1 Orange strip / forest edge | Done: meadow paint and grass to the trees, Forest Edge Fringe grove with lobes, threshold spruces and waystone |
| P1 Trees in rows | Done: birch/spruce/maple palettes, clumped; two grove islands (thickets with a shrub skirt) on the open lawn between road and river, clear of the boar run and the wolves (GroveIslands.cs). The designer's other spots are already wooded or story ground |
| P2 River | Done: widths vary (pools, narrow runs), irregular meander, boulder rapid, gravel bar; beds paint dark Muddy Bank instead of pale Gravel (RiverBed.cs; a darker Gravel copy was tried and taken off: a 13th layer is a fourth splat map on every prologue terrain, ~5 MB). The water itself still renders pale. The ravine by the forest: the river falls ~3-4 m at x -125 into a layered gorge to the forest's descent (ForestRavine.cs). Water itself: rivers were milky (white-water colour) with a white line along both banks (stone-trail foam reading banks as stones): fixed on all river materials |
| P2 Lake | Done: reeds, lily pads, half-sunk boulders; the SW islet with its tree was already there; the shoreline warped into coves and points (LakeShore.cs); both river mouths reopened after the warp dammed them (LakeMouths.cs) |
| P2 Wolves' Rock / ridge | Done: the ring opened into an arc (6 m face north, ~4 m east, meadow ramps west and south: WolvesRockRamp.cs), slabs and pine on top. Ridge tapered |
| P3 Beats along the road | Done: fieldstone boundary wall (broken, gaps), cairn on the ridge, fallen giant spruce; a skigard-fenced seter field with hesjer by the boar meadow (SeterField.cs; the hesje is a new generated model, Art/Haven/Old Farm) |
| P1 Macro hue | Done: _MacroHue in the terrain shader (Haven 1, prologue 0.85). Curvature term not done: needs per-pixel terrain normals, which the meadow (not drawn instanced) doesn't have; the hue covers much of it |
| P1 Rocks grounding | Done: hero rocks sunk a third; the foot blend (ground colour and a contact band, GroundBlend.hlsl) already runs in the prologue and the Haven in play through SceneGroundLight (edit-mode shots don't show it). Not done: top moss (the rock textures carry their own) |
| P1 Grade, haze | Grade done as a prologue-only local volume over the meadow (cooler white balance, saturation, split toning). Haze: misty mornings' fog now lies in the hollows and clears off the rises (HollowHaze.cs; clear mornings have no fog, by design) |
| P2 Dew, light shafts, fluff, butterflies | Fluff and butterflies done (prologue). Dew done: clear mornings 04:30-11:00, grass only (WeatherSystem.Dew, SurfaceDew). Light shafts: a mild local lift at the forest edge (ForestShafts.cs); stronger read as a pale slab from the high camera |

## Haven middle zone (designer 3, artist B6/C1)
| Item | Status |
|---|---|
| P1 Clump the trees | Done: saplings gathered into clumps (2,240 removed), four groves at 115-175 m, a landmark tree per quadrant |
| P1 Height that reads | Partly: 22 slab clusters and erratics on rises; a fieldstone boundary wall along the slope by the farm. The middle ring has almost no shelf lips (a search found its slopes are the ring stream's valley sides), so walls went with the farm. Not done: sculpted knolls (they change building land and saves' ground) |
| P1 Outcrops read as craters (Haven) | Done: Outcrops 1 and 2 opened into arcs (rock round the back, grass ramps from the portal's side), a Scots pine on each (HavenCascadeOutcrops.cs; SafeHaven.unity saved) |
| P1 Ponds read as craters | Done: dark silt beds, a thin sand line, mud and moss beyond, tall grass to the bank (the ring ~6 m to a thin line) |
| P2 Hue patches, flowers, tall grass by water | Done (paint, blade grass lawn, drifts, flower clumps, heather) |
| P2 Old hay fields, natural paths, ring stream | Done in the TerrainData (the scene untouched): an old farmstead in the south meadow, two mown hay fields in grey skigard with 11 hesjer, cairns, a barn foundation and the boundary wall, all gatherable painted kinds (Fieldstones, Old Fence, Hay Rack; HavenFarm.cs, OldFarmKit.cs; save remap updated). Roads: ragged edges, wandering width, grey-brown (HavenPaths.cs). Streams: dark beds, grass to the water (HavenStreams.cs; a rebuild of a Haven river repaints its own bed: run it again after). Only one open meadow takes fields. Footbridge and stepping stones placed from data at load (SceneDressing, HavenDressing.cs; the scene file untouched). Hesjer: bunched hay with loose straws. Riverside birch clumps (35, painted, choppable; HavenStreamTrees.cs). The ring stream's 7 m drop is five ~1.3 m steps with stone ledges across them (HavenCascadeOutcrops.cs, Scene Dressing) |
| P3 Herds, butterflies | Butterflies done (Haven Butterflies from data, kept to the meadows). Herds: scenery herds are off by design (Haven World Recipe: anything seen can be hunted; the Haven has huntable deer) |

Saves: the Haven's tree list changed; Resources/Terrain Tree Remaps.asset carries old saves' felled trees and gathered rocks over.
Cost: Haven grass at (95, -60) +1.1 ms GPU, ~5.7 M triangles in view (Editor Game view); Troll Valley meadow within noise.

Also found and fixed on the way: young trees that couldn't be felled yet lit up magenta when aimed at (the outline left their leaf slots without a material).
