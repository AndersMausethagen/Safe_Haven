# World Tools review (2026-12-09)

The user: "did we finish the World Tools improvements? Review the tool again if needed", then "start on what's missing in
the meantime". Two read-only reviews ran: a stability review of the code (WorldBuilder, FeatureEdits, Sculpt, Stamp, Select,
PropSurfaces) and a UX review against Unreal 5 (Landscape, Foliage, PCG, spline meshes), Unity Terrain Tools and Gaia/GeNa.
This follows [WorldToolsReview_2026-12-08.md](WorldToolsReview_2026-12-08.md).

## Left from 12-08

| What | Status |
|---|---|
| Walls bend along their line (spline meshes) and can follow the ground | **Done** (d06e8c8e1): WallKit Bend / Follow Ground, BendAlongLine |
| GPU stamp preview | **Not needed now** (I): the CPU preview follows a drag at its 30-a-second cap (31-36 ms a step in the Haven) |
| A sculpt session that isn't modal | **Done**: the active sculpt layer (F) |
| The build's fixed cost of ~3.5 s | **Halved** (I): one knot of Trail 72 moved, 4.1 s → 2.0 s, the same ground to the bit |

## A. Stability review

| # | What | Status |
|---|---|---|
| 1 | The storm guard was defeated: a feature's OnValidate (scene open, reload, the hidden defaults holder) counted as a user edit | **Fixed**: Edited only schedules a build and skips DontSave holders |
| 2 | After a sculpt session cleared the terrain's undo, undoing a knot move put the feature back but not the ground | **Fixed**: after an undo, a terrain whose heights aren't those it was built with is rebuilt |
| 3 | A second edit made while a build waited was merged into the first edit's undo step | **Kept as it was**: a step of its own for the build let Ctrl+Z undo only the build and leave both edits unbuilt (found by the code review) |
| 4 | A throw in QuestTargetGuard or the object builder left `Building` stuck on, or left half-made objects beside "(previous)" ones | **Fixed**: `Building` is set next to its try; RegenerateObjects puts the old objects back |
| 5 | Each build records the whole ground stash for undo (tens of MB) | **Done** (J): 76 → about 20 MB a build in the Haven, Ctrl+Z under a second |
| 6 | Any other tool's SaveAssets (or File > Save Project) wrote the terrain ahead of its unsaved scene | **Fixed**: WorldTerrainSaveGuard holds a world's terrain and stash back while their scene has unsaved changes |
| 7 | Select's surface row held 12+ buttons in one line | **Fixed**: a popup and Apply |
| 8 | Mixed scattered every surface (Frost, Scorched, Shore and Marsh in one run) | **Fixed**: Mixed draws from a ticked subset (the plain stones by default) |
| 9 | "Clear all" hand edits didn't rebuild the feature (edits aren't in its fingerprint) | **Fixed**: WorldBuilder.Rebuild clears its build record |
| 10 | A feature's Prop Surface was a text field: a typo silently meant "as made" | **Fixed**: a popup of the surfaces there are |
| 11 | Slow spots: KeepHashTexts each build, HeightsFingerprint reads the whole heightmap, Pending every 3 s, SurfaceChoices each OnGUI | **Done** (L): measured; the two that cost something fixed |
| 12 | The stone-variant menu overwrote hand-tuned materials | **Fixed**: it only makes missing ones; "Remake..." asks first |

Also fixed on the way: BendAlongLine's live set wasn't cleared when Play starts (ConventionTests), and the Scatter Brush's
toolbar icon name (an error in the Console on every reload).

## B. UX review: top 10

| # | What | Like | Size | Status |
|---|---|---|---|---|
| 1 | Biome-aware surfaces: a biome preset or scatter palette picks the stone surfaces its rocks wear ("From biome" in Place) | Gaia biome spawners, UE PCG attribute sets | M | **Done**: a biome preset's Stone Surface; From biome in Place and in a feature's Prop Surface (no palette holds a rock with surfaces, so palettes got none) |
| 2 | Raid biome kits: presets, palettes and wall/cliff kits per raid biome (Woods, Troll Valley, Marsh) | Gaia biomes | M | **Not now**: the raid scenes (Misty Woods, Moss Marsh, Troll Valley) hold no World Builder features (their maps come from the raid tools), so kits would serve nothing built today |
| 3 | Scatter brush up to Foliage parity: density, erase only what the brush placed or everything, per-entry weights, a preview | UE Foliage mode | M | **Done**: fill to a density per 100 m², paint only ticked entries, Shift erases every palette's if wanted; the preview (K) |
| 4 | Sculpting that isn't modal | UE Landscape, Terrain Tools | L | **Done**: a Sculpt Layer can be the active layer; sculpting with the terrain selected goes into it, no Sculpt here or Keep (F) |
| 5 | GPU stamp preview and a lower fixed build cost | UE Landmass | L | **Done** the build half (I); the GPU preview isn't needed at today's speed |
| 6 | Walls bend along their line | UE spline meshes | M | **Done** |
| 7 | Tool keys, favourites and search-to-place | UE Place Actors search | S | **Done**: Alt+Shift+P/S/B/E for Place/Scatter/Biome/Select (Alt+1-4 are the Scene view's render modes), ★ Favourites and Recent shelves in Place (search was there) |
| 8 | An erosion feature | World Creator, Gaea | M | **Erosion by hand works now**: Terrain Tools (installed) has hydraulic, thermal and wind erosion brushes, and they work inside a Sculpt Layer (checked: a hydraulic erosion stroke through the brush's own GPU chain moved 6249 samples up to 0.36 m, Keep took it into the layer and put the ground back exactly). **Done** too: the Erosion feature (G) |
| 9 | A surface overlay and "select by surface" | | S | **Done**: World: Select › Same surface, and the Prop surfaces overlay (L) |
| 10 | The guide brought up to date (surfaces, Mixed, wall bending) | | S | **Done** |

Smaller UI points from the UX review: naming that confuses (As made / Original / Grey Stone; Grove / Forest / Area), Scatter
and Biome taking two steps to start, the brushes using different controls, scatter erase removing only the current
palette's objects, and the Terrain Toolbox button giving no warning when it fails.

## C. Code review of these fixes

A reviewer read the batch before it was committed. Its 8 findings, all fixed:

1. A build split into its own undo step left edits unbuilt after Ctrl+Z: put back to one step (A3 above).
2. The rebuild after an undo absorbed the undone shape as a hand edit: such terrains are built from their kept base.
3. Every undo, even an unrelated one, let the storm guard through for 8 s: an undo is no longer a gesture.
4. The Rebuild test scheduled a real build on the open scene: Rebuild(feature, schedule: false).
5. A scene closed with Don't Save left its terrain changed in memory for the next save to write: it is read again from disk.
6. A failed build counted its half-made spots as lost hand edits: FeatureEdits.AbortBuild.
7. The Prop Surface popup did nothing for several selected features: a change check.
8. Unticking every Mixed surface came back as the defaults: an empty list stays empty.

## D. From biome

A biome preset's Stone Surface (empty: as made) is what From biome gives a rock standing in a Biome Area painted with it
(the one painted last where areas overlap). Offered in Place's Surface and in a feature's Prop Surface; World: Select ›
Same surface finds where a stone went. The stone is never part of a Biome Area's own fingerprint (nothing it grows wears
it), so setting one regrows nothing; a From-biome feature has the stone-giving areas over it (their knots, place and stone)
in its fingerprint and is built again when one moves or its stone changes. Its review's 4 findings are fixed (stone out of
the area fingerprint, From-biome areas included, knots instead of sampled points, the old fingerprint left alone).

Known limit: a From-biome feature rebuilds fully when the stone over it changes (a terrain-shaping one, its ground too),
and on a feature without Stable Spots a surface switched by hand in World: Select is lost at that rebuild (as at any
rebuild, before this). Turn Stable Spots on to keep hand surfaces.

## E. Scatter brush, favourites, keys

The scatter brush fills to a density per 100 m² (rounded at random so a small brush still fills, capped at what the
palette's spacing can hold), paints only the ticked entries, and Shift can erase every palette's objects (bare palette
folders only). Place has ★ Favourites (right-click a picture) and Recent (every way a placement starts). Alt+Shift+P/S/B/E
start Place/Scatter/Biome/Select. The Terrain Toolbox button now says if Unity's Terrain Tools package is missing. (Correction:
the package is installed, 5.3.3 through the World Building feature set, so the button always worked; only the manifest
was checked at first.) The review's 5 findings on this batch are fixed.

## F. The active sculpt layer

Unreal's active edit layer: tick "Active layer" on a Sculpt Layer once. From then on, selecting a terrain under it opens a
sculpt session by itself (builds wait while the terrain is selected), and selecting anything else, or taking up one of the
World tools (their brushes need builds), keeps the strokes in the layer and builds; the session opens again once that build
is done. A label at the bottom left of the Scene view says which layer the strokes go into, with Keep now and Stop. Sculpt
here / Keep / Cancel stay as they were, and a session started by hand is never kept by a selection change. Keep with
nothing sculpted now leaves the layer as it was: no data made, no resampling, no build, no undo cleared.

Its review's 7 findings are fixed: putting the ground back was taken for a hand edit (a build after every terrain
deselect, the scene dirty again after a save); Resume during a session was paused again when it ended; a layer deleted
mid-session left builds paused for good; a paint-only Keep never saved its data; every session cleared the terrain's undo;
an undo inside a session marked the terrain as stale output; Play right after sculpting showed the ground without the
strokes (built on the way into Play now, unless paused by hand). Also: the active layer comes back when its deletion is
undone, and the tests put the user's own active layer back.

Not checked by hand in the Editor: real brush strokes on the Haven's terrain through the active layer, and the Scene view
label (tests drive the session directly; the Haven was not changed).

## G. The Erosion feature

World Tools › Erosion (or GameObject › Safe Haven › World › Erosion): a rectangle that rain wears, built at order -3
(after stamps and sculpt layers, before cliffs, paths, lakes and rivers, which stay crisp on the worn ground). Drops carry
soil downhill (Beyer's droplet model), cutting gullies and laying fans; slopes steeper than Slump settle. Built again with
the rest: moving a stamp under it wears the new ground. Paint layers for laid-down soil and worn ground. It works out once
per build on its first Heights, across terrain seams, and reuses the last result when the ground, grid and settings under
it are the same.

The maths (TerrainErosion, ErosionSettings) is plain game code, not editor code, so the raid generator can use it later
(raid terrain is shaped per run on a worker thread; the World Builder itself is editor-only).

Tuned on a rough 160 m test landform (shaded relief before/after): the first version left speckled pits (too few drops,
each carrying too much), and with more drops dug pits without end (its wear brush lowered the cut it fell into); now no
cell is worn below where the drop landed and speed is capped. Rain counts per grid cell (the same look at any Detail). At
the Haven's 1 m cells a 160 m square takes about 220 ms. Not tried on the Haven's own ground.

## H. Erosion in the raids (tried, left off)

Layout Rules › Erosion (0 = off), Erosion Cell, Erosion Settings: the raid generator wears its finished heights with the same
TerrainErosion, on a coarse grid (1 m) on the loading thread, never on trails, clearings, water, the map's rim, or steep
ground and the 1.5-4 m beside it. That last rule came from the top-down view: the first try blurred Troll Valley's terrace
walls (the edges a player reads from above) into branching noise; the mask takes the steepest fine cell under each coarse
cell, so a roughened cliff stays crisp too (a test checks that no cell steeper than 40° moves).

Tried live in Troll Valley (seed 4242, the game's top-down camera, the same four spots with it off and on): no clearer from
above. Tall grass, mist and the light hide the relief at that height; what changed was where trees and boulders landed. It
costs about 0.4 s a load. So every raid keeps it at 0 (a test holds that); it is there for a raid with open, gentle ground.
Misty Woods' wild ground is a thin band under forest, so it would change even less there.

## I. The build's fixed cost (measured first)

The Haven's every feature (171: 83 paths, 75 cliffs, 9 rivers, 4 ravines) is worked out on each build, as a path's
profile reads the ground along its whole line. Limiting a build to the changed place can't be exact: a feature's Prepare
reads the ground earlier features left, and growing the place to hold every feature it touches reached 88% of the terrain
from any edit (the rivers' and long roads' boxes chain everything together). So the same work, done faster, giving the
same bits:

- **LineField.Build** (the distance field behind paths, cliffs, rivers, ravines and walls) was 2-3 s of it. Rows are
  worked out on their own, in parallel on a big field, each taking the segments in the old order (ties break the same);
  the segment distance is written out with a rounding wherever Vector2 stores one (Vector2.Distance kept: written out it
  differed in 318 of a million points); a closed outline's inside is found once per row, not by walking its few hundred
  points for each cell. LineFieldTests hold every cell to the plain definition.
- **Paint and grass** asked the stash's dictionary about each cell (and for grass, each of 21 plants: 21 million
  questions); a mask from the stash's own lists now says which cells to ask. An empty "released" set no longer rebuilds
  the stash's lists and index on every build.
- The build's report lists the slow steps of paint and grass ("paint into the stash 300 ms").

Measured on the Haven (the 12-08 probe: Trail 72's knot moved 2 m): **4.1 s → 2.0 s** warm (heights 1.4 s → 0.4 s, paint
1.3 s → 0.85 s, grass 0.8 s → 0.3 s); the first build after a script reload is about 3 s. A checksum of every feature's
heights, paint and grass came out the same before and after each step, and moving the knot back gave the Haven's ground,
paint and plants back to the bit. Left: paint's write into the stash (300 ms, its byte lists), the features' own paint
(250 ms), Prepare (200 ms). The stamp preview got the same speed-up: 60-80 ms → 31-36 ms a drag step, which is its 30 a
second cap, so the GPU preview isn't needed now.

A reviewer read it before the commit: one regression, fixed. A build that lets no cell go no longer remakes the stash's
lookups, but an undo puts the stash's lists back without them, so the next build (one starts right after an undo) read past
the lists' end. The stash now drops its lookups whenever it is deserialized (WorldTerrainStashTests; it fails without
that). Also: the test's messages only for a cell that differs, a clipped field tested, the step lines labelled as parts of
paint and grass.

## J. A build's undo (measured first)

A build recorded the Haven's whole terrain data, its three paint textures and the stash for Ctrl+Z: some 76 MB of undo
history a build. Now:

- **Paint**: the rectangle that changed, its weights before and after (PaintUndoStep), when that costs less than the
  textures; Undo flips the step and a handler writes the weights back. Steps of one terrain are forgotten when a sculpt
  session rebuilds its ground; all steps when a scene is opened on its own (Unity clears its undo then); at most 512 MB.
- **The terrain data** by what changes in it, up to 4 000 changed heights and trees a build; past that, whole. Unity puts
  a record by changes back ever slower as it grows (Ctrl+Z of 2 000 heights 0.2 s, 20 000 3.7 s, 100 000 84 s; 8 000
  trees moved up one place 2.5 s), and one build in the Haven that cleared a few trees near the front of the 131 000 moved
  every later one up a place: its Ctrl+Z hung the Editor for over an hour (Unity had to be restarted, nothing was lost).
  Cleared trees' places now take a tree given back or the last one, so a build changes only the trees it moves (felled
  trees are kept by index, so fewer move for them as well).
- **The stash** whole (some 5 MB): its lists close up where cells go, which recorded by changes could cost as the trees did.
- MakeRoom (the terrain made taller) recorded at all: before, Ctrl+Z took back the stash but not the new size and heights.
- Found on the way: Undo.ClearUndo on any object ends every pending record by changes, so a build after an undo (which
  threw the undone paint steps away mid-build) left its trees out of its own undo. The steps are now thrown away after
  the build.

Measured on the Haven (Spur 30, whose trees sit near the front of the list): about 20 MB a build; Ctrl+Z 0.93 s, Ctrl+Y
0.95 s; two builds undone and redone give the ground, paint, grass, trees and stash back to the bit, and the Haven was left
as it is on disk. Two reviews; their findings fixed (a build that adds a ground layer, overlapping steps written in turn,
steps never destroyed, sculpt sessions, MakeRoom). Not fixed: an Undo History jump over a texture-recorded build and a step
for the same terrain at once may write the step's rectangle out of turn (not seen; a jump of one step at a time is right).

## K. The scatter brush's preview

As Unreal's Foliage mode marks what an erase takes: hovering, the brush shows what a dab there would do. Erasing (Shift, or
during an erase stroke), a red ring on each object it would take, by the same filters and folders as the erase ("Shift
erases every palette's" reaches the others before this palette has painted anything here). Painting with the filters or
the palette's ground rules on, a dot on the ground: green where something may stand, red where they refuse (none drawn
when nothing filters). The label says what is there: "Erase: 4", "Ferns: 3 of 14" (fill to a density, never past what the
spacing can hold), or "(the filters allow none here)". Worked out again when the brush moves (the dots on a grid fixed in
the world), after an undo or a scene change, or when the palette, its rules or the filters change. A reviewer read it;
its findings fixed (the first dab's folder, the fill count past the spacing, a stale preview after Ctrl+Z, its cost on
every mouse move, the tests taking over an open brush window).

## L. Slow spots, measured, and the surface overlay

Measured in the Haven (179 features): HeightsFingerprint 3.3 ms a build and an undo, the Place tab's SurfaceChoices 0.001 ms
and Select's 0.01 ms: left as they are. Two cost something:

- **Pending** (which features wait for a build: a fingerprint each, 48-54 ms) ran every 3 s while World Tools listed the
  features, whatever happened. Now only after something changed (an edit, an undo, an asset, another scene, or the build
  records: a build, Take as built, Rebuild), at most every 3 s, and every half minute in any case.
- **KeepHashTexts** (the texts behind "why is this feature changed") worked every feature's fingerprint text out again
  after each build, 42 ms. The build's own check already had them: kept from it, 1.5 ms.

**Prop surfaces** (World Tools › Overlays): every rock round the view's middle (120 m) that can wear other surfaces gets a
disc on top in its surface's colour, readable from the top-down camera, and a legend in the Scene view's corner counts
them; clicking a row selects those. Placed, scattered and every World Builder feature's props alike (the Haven has 4 777,
4 of them rocks with surfaces, all As made). The surfaces there are spread evenly round the colour wheel (named hues
collided: Realistic Brown and Frost came 6° apart), As made in grey. Gathered again when the view moves 15 m or something
changes, at most three times a second, by the Scene view last used (two views no longer take turns): 0-1 ms in the Haven
as the view moves, 20-30 ms when the scene's props are looked up again after a hierarchy change (whether a prefab can wear
others is asked once a prefab; each gather took 60-125 ms before that). The nearest 3 000 at most. Not looked at in the Scene view by eye yet: the Scene view camera is the user's, and the Haven has
no switched rocks to show.

A reviewer read L; its findings fixed: the overlay test's teardown could remove a real scene's Level Scatter folder (and
the scatter preview tests' could, or reset the user's brush settings, when their setup was skipped); two Scene views
took turns; Take as built left the waiting list stale for up to half a minute; Rebuild terrain could record an earlier
pass's fingerprints; a prefab variant took its base's answer.

## M. Names

One kind of feature had four names (Grove or Forest on the Build button, Forest or Biome in the feature list, Area in the
presets): it is a Biome area everywhere now, and the Grove and Forest buttons say they make one. As made, Original and
Grey Stone read as three looks while As made is one of the other two: the Surface popups in Place and Select now say
which, "As made (Grey Stone)" (labels only; what is kept is still As made).

## N. Review round 3 (against Unreal 5 again)

A third read-only review, after everything above was built. Its ranked gaps:

| # | What | Like | Size | Status |
|---|---|---|---|---|
| 1 | The Scatter brush has no "paint on" filter: trees and ferns land on roofs, boulders, cliff pieces and paths (Biome Areas keep off them) | UE Foliage "paint on" surfaces, PCG Difference | M | **Done**: Paint on › Ground only (the terrain's own surface, never a roof or rock the ray meets first) and Off paths (the paths' painted width and half a metre), both on by default, in the Scatter brush and for the Biome brush's props; the dots show where they refuse. Measured on the Haven: Ground only refused none of 20 000 points on the terrain's collider (SampleHeight matches it to the millimetre); 100 preview samples take 0.5 ms, 13 ms the first time after a build (paths are sampled only where the brush is: all 83 up front took 0.45 s). The brush's ray had passed through everything in the Haven's "04 World" folder (buildings too): now only through what was scattered |
| 2 | Scatter and Biome took 2-3 steps to start (the palette was forgotten on every reload; picking one didn't start) | | S | **Done**: kept through reloads and between sessions; picking a palette or biome starts painting; with none picked the last one (or the first) is used; the panel's Place button places the last picked picture, as Alt+Shift+P |
| 3 | The brushes disagreed on Shift: in Place, Shift-drag painted a row and Ctrl+Shift+click erased | UE Foliage | S | **Done**: Shift + click erases in Place too; Ctrl + drag paints the row. Shift still resizes and steps back through looks: once a Shift hold has done that, the piece stays shown and a click places it (found by the code review: it erased the rock the new one was set against) |
| 4 | The Biome brush lags behind Scatter: no preview, no brush filters, no palette rules, a heavy undo | | S-M | **Filters, rules and undo done**: the filter row in its panel, kept by ground, plants and props, painting and erasing; the palette's ground rules kept by its props; a stroke's undo is the rectangle it changed (below). Preview open |
| 5 | No gameplay-camera preview in the Scene view | UE camera preview | M | Open |
| 6 | No "Keep clear" area that spawning stays out of | PCG exclusion volumes, Gaia masks | M | Open |
| 7 | No knot snapping while drawing paths, rivers and lakes | UE Landscape splines | S-M | **Done**: a new point within 12 px of another line's knot goes onto it (a filled yellow ring shows it), else onto its line (a blue ring); Ctrl places it freely. Only line kinds (paths, rivers, walls, ravines, cliffs, lake and island shores), and the point keeps the ground's height (the review: area edges and stamp rectangles pulled points onto unseen lines at their own height). Tested on the rule; not tried by hand in the Scene view, its cost per repaint not measured |
| 8 | No "Scatter this" on a Place picture | UE: drop a mesh into the Foliage palette | S | **Done**: right-click a picture › Scatter this paints it (every look of a rock with several) |
| 9 | Scattered plants are one GameObject each | UE instanced foliage | L | Measure first |

Bugs it found: the Biome brush skipped palette ground rules (**fixed**, above); each Biome brush stroke recorded the whole
terrain for undo (**fixed**: measured on the Haven, 1024² paint of 18 layers, 21 plants, 131 000 trees, the whole record was some
20 MB a stroke and reading it all up front 107 ms and 156 MB; a stroke now keeps the 64² blocks it reaches as they were and
records the rectangle round them, paint and plants, one Ctrl+Z with its props; a stroke that adds a ground layer or plant
still records the whole terrain once; plants found again by their prefab on undo); the Scatter folder was found by name in any loaded scene and only when shown, so
hiding it made a second one (**fixed**: found in the active scene, hidden or not, as Place finds its folder); an erase
made the folders and an unsaved scene (**fixed**); Place's erase says nothing when the first thing under the mouse isn't
a placed prop (**fixed**: it takes the placed prop drawn under the mouse, one without a collider too, else the nearest
along the ray, and says so when there is none; not tried by hand).

## Tests

New: WorldToolsReviewTests (a terrain with an unsaved scene is held back from another save; one left unsaved is read again
from disk when its scene closes; Rebuild marks only that feature) and PropSurfacesTests (Mixed draws only from the ticked surfaces; the Inspector's list has every variant).
WorldToolsTests 35, WorldToolsReviewTests 8, WallBuilderTests 15, StableSpotsTests 9, PropSurfacesTests 4 and
ConventionTests 10 pass. SculptLayerTests 18 pass (7 new: the active layer, Keep with nothing, the review fixes). ErosionTests 5 pass. LineFieldTests 2 and WorldTerrainStashTests 1 (new), WorldBuilderTests 23, SculptLayerTests 18 and StampDragPreviewTests 3 pass after the build speed-up (I). SurfaceOverlayTests 2 (new), PropSurfacesTests 5 (one new: As made names its surface), WorldToolsReviewTests 13 (one new: the waiting list), ScatterPreviewTests 5, WorldToolsTests 35, FeaturePresetsTests 3, SculptLayerTests 18, WorldBuilderTests 23 and ConventionTests 10 pass after L and M. BuildUndoTests 4 (new: undo and redo exact, two builds in a row, a build that adds a layer, one past the cap; the first, the layer and the cap tests were each seen to fail without their fix), ScatterPreviewTests 5 (new), WorldBuilderTests 23 and ConventionTests 10 pass after J and K. After N: ScatterPreviewTests 7 (two new: an erase makes nothing and a hidden folder is still the one; the Biome brush keeps palette rules), PrefabPlacerTests 6 (one new: a Shift hold that resized places), WorldModeTests 8 (one new: Scatter this), WorldToolsReviewTests 14 (one new: snapping), WorldToolsTests 35, BiomeBrushTests 3, WorldSelectTests 7 and ConventionTests 10 pass. Then ScatterPreviewTests 9 (two new: Ground only on a box; Off paths and the terrain's surface), BiomeBrushTests 5 (two new: a stroke undone and redone exactly by its rectangle; an erase adds no plant), BuildUndoTests 4, PrefabPlacerTests 6, WorldModeTests 8, WorldBuilderTests 23 and ConventionTests 10 pass. Not checked by hand in the Editor: the new popups and the tick list (the Inspector capture came out
blank).

## The user's hand test and the rework (12-09 evening)

The user tried five everyday jobs and none worked as expected: "a wall of buttons, and nothing really does what I expect".
The reasons, found in the code and Logs/Editor.log, and what changed. Batch 3 (gameplay-camera preview, Biome dots) is parked
on `origin/parked/world-tools-batch3` until the core verbs are right.

| The user's job | Why it failed | Now |
|---|---|---|
| Paint river plants along a river | "Near water" was measured inside the water's box: 3 m from the Haven's streams it was false, so the Riverbank biome painted nothing on the banks | Measured to the water's edge across the ground (`WaterSurface.EdgeDistance`, `IsNear`); the Biome brush, Biome Areas and the brush filter all use it |
| Smooth the terrain | Each stroke started a World Builder build (2-6 s, its log lines and reloads): the builder read a hand stroke as a change to rebuild | A stroke is final, as in Unreal: no build. What stands there (props, the features' rocks and trees) moves with the ground, and the stroke, the moves and the builder's fingerprint are one Ctrl+Z (`HandEdits`) |
| Paint the terrain | The ground tiles added a layer and selected the terrain, and then the user had to find Unity's paint tool in the Inspector and the layer again | Clicking a ground turns Unity's paint brush on with that ground picked (`TerrainBrushes.Paint`) |
| Draw a cliff | A new cliff on flat ground raised a plateau with a sheer back as tall as its face: a thin wall | A cliff's ground slopes away behind its top (Back Slope, 30° for new cliffs and the four cliff presets; 0 keeps old cliffs as they were) |
| Ctrl+Z | A waiting build was folded into the next undo step, so undoing the next thing took the river back too | Starting another feature, preset or line builds what waits first, in a step of its own (`WorldBuilder.FinishPending`) |

The window was reorganised as Unreal's editor modes: Place, Landscape (Sculpt, Paint, Manage; the brushes as buttons
that turn Unity's terrain tools on), Foliage (Biome, Props and Grass brushes drawn inside the window), Splines (river, path,
cliff, ravine, wall), Areas (lake, island, grove, stamp, ground paint, set piece, biome areas, water objects), Sky, Scene.
The Scene view panel's Sculpt turns the Sculpt brush on. The guide has the new tabs' plates.

Tests: WorldToolsReworkTests (new, 5): a stroke builds nothing and what stands there follows, one Ctrl+Z; drawing a second
feature builds the first in its own step; near water from the bank; a new cliff has a slope behind it; picking a brush or a
ground turns Unity's brush on.

A review of the rework found 9 issues, all fixed. (1) Whole-terrain writes (Gentle Relief, Flatten All, an import) and
strokes in the second after an undo were left out of the built fingerprint, so the next undo of anything rebuilt the ground
from its base: every write that is not the builder's, an undo's or a session's now joins a stroke. (2) Sculpt with a
non-terrain selected found no terrain (a "missing" component compares equal to null, so `??` never fell through). (3) New
cliff settings in `Reset()` changed the fingerprint defaults, so every existing cliff counted as changed: they moved to
`UseNewCliffShape()` on cliffs drawn from World Tools. Before that was found, the Haven's 76 cliffs were rebuilt twice
on a script reload. The ground was unchanged (0 height blocks, 2 paint blocks the first time); the cliffs' rocks were laid
again from the same seeds, and the Haven was saved. The storm guard let both rebuilds through because events during a
reload counted as the user editing; the first 5 s after a reload or a scene opening now count as no one's. (4) Unity's GPU
brushes tell of a change before its heights reach the CPU: a stroke now waits for the sync (up to 2 s). (5) Connected
terrain tiles are snapshotted too. (6) A build finishes a waiting stroke first, in a step of its own. (7) A ground the paint
brush would not take falls back to the Inspector's layer list, else says so. (8) Following looks at position first; buildings
and other big props, and props not resting on the ground (on a roof or a rock), stay. (9) Near water ignores points far
above the water; the cliff preview draws to where the back slope ends.

Tests: WorldToolsReworkTests 7 (a GPU stroke through Unity's own paint path, and a whole-terrain write kept through an
unrelated undo, added). WorldToolsTests 35, WorldModeTests 8, WorldBuilderTests 23, BuildUndoTests 4, SculptLayerTests 18,
BiomeBrushTests 5, ScatterPreviewTests 9, WorldToolsReviewTests 14, PrefabPlacerTests 6, ConventionTests 10,
FeaturePresetsTests 3, StableSpotsTests 9, ErosionTests 7 pass. Measured on the Haven: a 20 m raise started no build,
finished in 32 ms, moved 10 objects with the ground, and one Ctrl+Z put every cell back (1.0 s). Not tried by hand: real
brush strokes in the Scene view and the new window.

## Round 2: the user's second hand test (12-10)

"Faster, and painting and sculpting actually works now. But still a long way from Unreal level quality."

| The user's words | Why | Now |
|---|---|---|
| "The foliage palette puts all options in a row" | The palettes and biomes were one row of buttons, running off the side | Picture tiles in a grid that wraps, grouped by look (Safe Haven, Mossy Forest, Prologue, General); trees Unity gives no preview for are rendered (`FoliageTiles`) |
| "What does Haven Trees actually paint?" | A palette showed its name only; a biome listed names | The picked palette's entries, and a biome's ground, plants and each props palette, as pictures; a click leaves one out of the brush (the asset is not changed) |
| "Easily change the density ... dense river plants ... brush size" | Density hid behind "Fill to a density" (off by default, at most 30 per 100 m²); the palette's spacing capped it unseen | Size and Density first (density on by default, 0.1-400 per 100 m², a log slider), the palette's Spacing beside it with how many it holds; Ctrl + wheel density, Shift + wheel or [ ] size; the Scene view label shows both. The Biome brush's Strength is its Density, also on Ctrl + wheel |
| "Biome choices are outdated: low poly trees and neon green trees" | The General palettes still had the first low-poly forest (Art/Forest) and the generated oaks; the biomes used the oldest palettes | Haven Trees: sugar maples, birches, cedars; Forest Trees: the cedars; Rocks and Logs: lake boulders, fallen cedars, logs (assets and their generators). Misty Woods Floor and Riverbank use the looks' own palettes; two new biomes paint what the Haven grows: Cedar Woods and Lakeshore Maples |
| "Painting with mossy ground is just black" | The one-pass terrain gives shader slots only to painted layers and a stroke never bound again: the first stroke of an unpainted layer (Mossy Ground, Old Moss, Forest Litter, Cedar Rock) drew black | A stroke into a slotless layer binds again. Paint Ground paints with a painted twin (same textures, tint, tiling, mask) when the layer would be the 15th; Mossy Ground has none, so it warns that the terrain will draw four layers a pass |
| "... and makes the camera freeze; the camera is underneath the terrain" | The grass colour preview's water mask asked every water about each of a million cells: 6.3 s on the first stroke after a reload; each stroke then redrew the whole map (0.55 s) | Each water asked only inside its box (0.37 s, the same mask); a stroke redraws its rectangle only |
| "A mouse-up loading screen and long freeze" | Every build repainted and regrew the whole work area (about the whole Haven): some 1.5 s | Paint and grass only round the changed features and ground; a moved river or lake repaints all, then and at the next build |
| "Not sure what I would do with the list ... what if I want to edit it?" | The list selected; the settings went to the Inspector, a tab behind World Tools | Clicking a name opens its settings under the list (Draw, Edit Knots, Reverse, Build Now and all its own), with rename, Frame, Duplicate, Delete |
| "Riverbank considers road as rivers" | Not found: paths make no water, every water has its shoreline, no Riverbank props stand by a road away from water | Asked the user where |

Tests: WorldToolsRound2Tests (new): a stroke of an unpainted layer gets a slot; the painted twin; the Haven's Old Moss
twin; the water mask as before (with the Haven open); no palette or biome paints the old art; tile names; Ctrl + wheel.
GrassTests: a stroke's redraw equals a whole one. WorldToolsReworkTests: an edit paints as a full rebuild would.
