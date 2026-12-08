# World Tools review (2026-12-08)

The user: "investigate whether there are improvements we can make to World Tools in Unity; analyse and report". A code and docs
review (Unity was closed for a LocalSpawn 3D batch): Editor/Level/Tools, Editor/Level/World, Level/World, HavenWorldGenerator,
BugPatterns, TODO and the 119 world tests, against Unreal 5 (Landscape, Foliage, PCG, Landmass/Water, spline meshes), Unity
Terrain Tools, Gaia/GeNa, World Creator and Houdini Engine. Two findings checked by hand (A2, A6). Nothing measured in the Editor.

## A. Bugs and risks

| # | What | Evidence | Size |
|---|---|---|---|
| A1 | Every edit in the Haven rebuilds the whole terrain (~14-20 s, no progress, no cancel): WorkRect is the union of all shaping features and every feature's objects are reconciled | WorldBuilder.Build 612-800, WorkRect 1437; SafeHaven has one WorldTerrain, buildAutomatically on, ~171 features | L (dirty-rect build); S stopgap: progress bar + switch to "build on Build Now" when the last build took > 3 s |
| A2 | Selecting a generated Haven feature changes its fingerprint: OnSceneGUI resizes empty per-knot lists to [1,1,...] (no Undo, no dirty), so the next build anywhere rebuilds the terrain (checked) | WorldEditors.cs KnotHandles `values.Resize`; HavenWorldGenerator.ClearKnotValues; WorldBuilder Hash 490-499 | S |
| A3 | The fingerprint is still fragile: asset references hashed by path (a rename rebuilds), a random default seed can drop a feature's seed from its hash, hidden defaults holders leak per reload, the whole spline JSON is hashed; and nothing stops a rebuild storm after a load | WorldBuilder.cs 594, 560; WorldFeature.cs 174 | S-M (GUIDs, always hash the seed, a "many changed with no gesture" guard that pauses and offers Settle / Build / Show why; a test that the committed scenes have no stale features) |
| A4 | Terrain assets are saved on every build but the scene isn't: a revert or Don't Save leaves the terrain ahead of the scene (a full rebuild on next open); tens of MB rewritten per knot release | WorldBuilder.cs 756-758 | M (save the terrain with the scene: sceneSaving / OnWillSaveAssets) |
| A5 | Undo records the whole TerrainData, alphamaps and stash on every build (tens of MB per step) | WorldBuilder.Record 808-815 | M (record the work rect only, or undo the features and rebuild) |
| A6 | A surface chosen on a World Builder object (Original / Grey Stone) is lost on the next rebuild: SetSurface isn't a hand edit; cliff-kit pieces aren't keyed at all (checked) | WorldSelect.SetSurface 764-777; GeneratedEdits.Edit | S (+M to key cliff pieces) |
| A7 | Generate Haven World destroys hand-drawn features, sculpt layers, set pieces and their edits, with no Undo, and resets the stash's hand paint | HavenWorldGenerator ClearOld 151-158, Resize 184-200 | M (clear only what the recipe made) |
| A8 | Rebuild Everything has no confirm and rebuilds every loaded scene | WorldMenus.cs 122-123; BugPatterns 763 | S |
| A9 | Hot spots: BrushFilter re-reads the full alphamap (~38 MB) every second; every build check hashes every feature twice; HeightsFingerprint reads the whole heightmap; the feature list runs FindObjectsByType + OrderBy each OnGUI; outlines resampled with LINQ each OnSceneGUI; FeatureEdits.SnapshotAll on every undo | BrushFilter 150-155; BuildChangedIn ~308; RecordBuilt ~864; WorldToolsWindow 715; WorldEditors 851-854 | S each |

## B. Enhancements

| # | What | Like | Size |
|---|---|---|---|
| B1 | Build feedback: stale/pending badge and last build time per feature, a Scene view note when done, "why it rebuilt" | UE Landmass/PCG live state | S-M |
| B2 | Feature list as a brush stack: names for Lake/Island/Wall/Stamp/Set Piece/Sculpt Layer (KindOf lacks them), search and kind filter, drag to reorder Order, solo/hide without a rebuild, sculpt-layer list with strengths | UE Landmass Brush Manager, Edit Layers | M |
| B3 | Rebindable shortcuts ([Shortcut] tool contexts) instead of hard-coded Tab/B/PageUp/Home/[ ]/End | Unity Shortcut Manager | S-M |
| B4 | Knot editing inside World mode: Ctrl-click insert, Delete remove, per-knot depth/height | UE landscape splines | M |
| B5 | Surfaces in features: a cliff kit, palette entry or feature picks Original / Grey Stone / Realistic | | M |
| B6 | Top-down overlays: slopes past walkable, NavMesh islands, what the gameplay camera can't see past | | M |
| B7 | Known parity items: GPU stamp preview, non-modal sculpt session (L); wall spline-mesh bending, terrain conform, corners (M-L); path spots keyed by knot id (S); one prefab browser (S) | UE Spline Mesh/PCG | |

## Test gaps
Fingerprint stability for no-op actions (select, reload, rename); no stale feature in the committed scenes; an undo round trip of a
build; Generate keeping hand features; surfaces surviving a rebuild.

## Suggested order
1. Quick and safe (S): A2, A6, A8, the A1 stopgap, A3's guard and GUID/seed fixes, the A9 hot spots, B2's names.
2. Data safety (M): A4, A7, A5.
3. The big one (L): A1 dirty-rect builds, then B1-B6.

## Done (2026-12-08, the same evening)

Measured on the Haven (one terrain, 171 features, 8 forests): moving one knot of a long trail (Trail 72) by 2 m rebuilt
**everything in 24 s** before; now **4.1 s** (2 features laid again, no forest regrown, the ground written in 1 block).

- **A1 build only what changed** (the exact way): every feature is still worked out as before (a path's profile reads the
  ground along its whole line), but only cells that come out different are written (compared in the heightmap's own steps,
  1/32766), noted in 32-cell blocks; objects are laid again only for features that changed or whose line passes ground that
  moved more than 3 cm (or paint that shifted more than 0.1); forests regrow only where the ground changed or was sculpted;
  trees are asked again only where a feature was or is now (4.2 s to 0.1 s); 150 000 trees aren't written again when none
  moved. A progress bar for slow builds, a Scene view note with the time, the last build's time in World Tools.
- **A2** no per-knot Resize on look (and the fingerprint reads trailing 1s as missing).
- **A3** fingerprint version 2 (references by GUID, the seed always, per-knot values without trailing 1s, splines by their
  knots); version-1 records are moved over without a build when they still match; the leaked defaults holders are swept;
  a drift guard (8+ features changed with no edit in 8 s: paused, World Tools offers Build them / Take as built / Why? with
  where each fingerprint's text first differs). The heights fingerprint counts in the heightmap's own steps.
- **A4** terrain assets are written as the scene is saved (not on every build).
- **A5** undo records the terrain's heights, paint textures (only those with a changed layer), grass and trees only when
  they change, and only those parts.
- **A6** a surface chosen by hand is a hand edit (kept through rebuilds); with Stable Spots, cliff pieces are keyed by their
  place along the face ("C12:0"), so their edits and surfaces stay.
- **A7** Generate Haven World marks what it makes (RecipeMade) and replaces only that; hand features stay unless asked; the
  scene is saved first (File > Revert undoes a generation).
- **A8** Rebuild Everything asks first, shows the last build time, and builds the active scene only.
- **A9** the brush's paint read from the layer's own texture (no 38 MB copy a second); one fingerprint per feature per
  check; the feature list found again only when the hierarchy changes; outlines sampled again only when their knots move.
- **B1/B2** the feature list: names for every kind, search and kind filter, "to build" badges, ▲▼ build order, hide/show
  in the Scene view without a rebuild (Alt-click: only this); the pause banner.
- **B3** the tools' keys changeable (World Tools > Keys while placing; WorldKeys), clashes said.
- **B4** knots edited in World mode: drag (onto the ground), click to pick and Delete, Ctrl-click the line to insert;
  ravine width and depth handles.
- **B5** a feature's own surface (WorldFeature > Prop Surface) on its rocks; a hand choice wins.
- **B6** overlays: too steep to walk, NavMesh islands (Find), tall blockers (height slider).
- **B7** wall kits' corner pieces at sharp bare knots (Corners, Corner Angle; left out of the fingerprint while unused); the
  two prefab browsers linked both ways. Paths were already keyed by knot ids.

Tests: WorldToolsReviewTests (fingerprint, keys, wall kit), StableSpotsTests (surfaces through a rebuild); all world suites pass.

**Left:** GPU stamp preview, a sculpt session that isn't modal, walls that bend along the spline (a shader deformation:
needs a look in the Editor), and the rest of a build's fixed cost (feature heights 1.4 s, paint 1.3 s, grass 0.8 s are still
worked out over every feature's ground).
