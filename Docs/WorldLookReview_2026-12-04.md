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
| P2 One shared gust map for grass, trees and sound | Not done |
| P1 Telegraphs above tall grass | Not done: judge in play |

## Prologue (designer 1-2, artist B-D)
See the sections below for status; items are filled in as they are built.

### Starting zone
- P1 West void: backdrop beyond the meadow's edges (terrain + forest + rim), road enters through a gap ("the way we came").
- P1 The waterfall by the camp as the hero view: alcove, plunge pool, meandering stream, second step, banks planted, stepping stones.
- P1 North escarpment: vary heights 4-10 m, bays and headlands, slab faces, talus, a tree on a ledge, tapered ends.
- P1 Camp dressing: lean-to, firewood, packs, log seat, drying rack; trampled soil; foot trails; ruin and old fence nearby.
- P2 Road: darker earth, natural edge (Width Wander, Patchiness, Shoulder, Ragged Grass), ruts with a grass crown, bends, edge stones.
- P2 Lawn fresher green, flower drifts, tall grass bands, heather on rises, granite slabs (svaberg) breaking the turf.
- P2 A lone hero tree to draw the eye east.

### Meadow and the forest seam
- P1 Errors: a maple in the lake, trees floating outside the terrain, paint stripes at the forest edge.
- P1 The orange strip before the forest: a graded edge (lawn, shrub fringe, birch, spruce), lobes and bays, a threshold at the road.
- P1 Trees in rows: mixed groves with edges, grove islands in the meadow.
- P2 River: width and meander, gravel bar, rapid; a short ravine with a fall near the forest.
- P2 Lake: irregular shore, slab into the water, reeds, half-sunk boulders, lily pads, rocky islet.
- P2 Wolves' Rock (a ring with a hollow) and the snake ridge: break, taper, vary.
- P3 Beats along the road: seter field with hay rack, cairn, fallen giant spruce, boundary wall.

### Look
- P1 Macro hue variation and a curvature term in the terrain shader (texture-free).
- P1 Rocks: scale variety, sunk, talus, moss on tops, foot blended to the ground.
- P1 Grade: greener morning, split toning, low sun; morning haze in hollows.
- P2 Dew, light shafts at the forest edge, fluff and butterflies.

## Haven middle zone (designer 3, artist B6/C1)
- P1 Clump the scattered trees: groves at 110-170 m between radial roads, open building land 55-110 m with a few landmark trees.
- P1 Height that reads: low stone walls or fences on shelf lips, granite slabs on knolls, erratic boulders (mineable).
- P1 Ponds and outcrops that read as craters: thinner shore bands, reeds, rock on part of a rim.
- P2 Hue patches 40-80 m; flower drifts; tall grass by water.
- P2 Old hay fields with skigard fences and hesjer, clearance cairns, a ruined barn.
- P2 Natural paths; the ring stream with cascades.
- P3 Scenery herds, butterflies, birds.
