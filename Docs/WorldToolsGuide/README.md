# World Tools Guide

World Tools builds Safe Haven's worlds in the Scene view: put down rocks, trees and buildings, draw rivers, paths, cliffs and groves that shape and paint the terrain, paint the ground, add water, plants and sky, and make a scene playable. Open it from Safe Haven › World Tools, or from the Safe Haven World panel in the Scene view. Every action can be undone.

![A valley built with World Tools](images/hero.webp)

<a id="start"></a>
## Find your way around

Six tabs, one for each kind of job, and a small panel in the Scene view for the things you do all the time.

| Tab | For |
|---|---|
| [Place](#place) | Put down any level prefab: rocks, trees, ruins, resources, creatures. |
| [Build](#build) | Draw rivers, paths, cliffs, groves, lakes and walls; presets and biomes. |
| [Ground](#ground) | Sculpt, give the terrain a look, auto-paint, paint grounds by hand. |
| [Water & Plants](#water) | Ponds, waterfalls, grass and plants on the terrain. |
| [Sky](#sky) | Time of day, weather and fog. |
| [Scene](#scene) | Make the scene playable, check it, play it with a test save. |

![The Safe Haven World panel in the Scene view](images/world_panel.webp)

1. Place, Scatter, Biome and Select: the four World tools, from the Scene view itself.
2. Tools… opens World Tools; Sculpt selects the terrain under the view for Unity's brushes.
3. Stick to ground: dragged-in, duplicated or moved props settle on the ground.
4. Drop, Drop + Align, Physics: set the selection down; Build World and Check Scene.

*The panel sits in the Scene view's corner; the Scene view's overlay menu hides or moves it.*

<a id="quick-start"></a>
## Quick start: a valley in ten minutes

The order that works: ground first, then the big shapes, then props, then tidy, then play.

![A valley built with World Tools: a cliff, a river that steps down from it, a path that fords it and a grove](images/build_after.webp)

1. Cliff: the shaped terrain in tessellated Cliff Rock, rubble at its foot.
2. Grove: the Haven's open maples, logs and stones, grown inside a drawn loop.
3. River: dug into the ground; it never runs uphill, so it steps down where the land drops.
4. Path: a trodden track; where it meets the river the river cuts a ford.

### 1. Give the ground its look

Ground › pick the look (Haven · Forest Lake or Dark Forest · Mossy Forest) › Use the Look, then Auto-Paint. The terrain gets the look's tessellated material, its grounds and paint rules, and paints itself by shape: grass on the flats, rock on the steep.

![Give the ground its look](images/tab_Ground.webp)

### 2. Draw a river

Build › River, then click points along the ground. A line follows your clicks; near another line's point or line a ring shows where it snaps to (Ctrl places it freely), so forks and fords meet. Backspace takes the last point away, Enter (or Finish in the World tool panel) builds it. The river digs its bed, lays stones and ferns, and fills with water.

![Draw a river](images/build_drawing.webp)

### 3. Add a path, a cliff and a grove

The same way: Build › Path, Cliff, Grove. A grove is a loop: it closes when you finish. Features build lowest first (cliffs, then paths, then rivers, then areas), so a river cuts a ford through a path and a grove grows round both.

### 4. Put down rocks

Place › Rocks & Cliffs › click a picture, then click in the Scene view. Each click places one with a new random turn and size; Tab shows the next look; Esc stops.

![Put down rocks](images/place.webp)

### 5. Tidy up with Select

World: Select (the panel's Select, or Esc out of placing): brush over props to pick them, then Reapply, Drop, Thin out, Replace or change their Surface.

![Tidy up with Select](images/select.webp)

### 6. Make it playable and play

Scene › Make Playable as Safe Haven (or As a Raid). What is missing lists the rest, each with a button. Then Play the Haven plays with a test save: your real save is never touched.

![Make it playable and play](images/tab_Scene.webp)

<a id="place"></a>
## Place: putting things down

Every level prefab as a picture. Click one, click in the Scene view; it lands on the ground.

![The Place tab](images/tab_Place.webp)

1. Placement settings: stick to ground, align to slope, random turn and size, tilt, sink, face out of slope.
2. Search by name. Right-click a picture to star it (★ Favourites and Recent, the last picked, are shelves of their own) or to Scatter this with the brush.
3. Groups: Rocks & Cliffs, Trees, Forest Floor, Plants & Grass, Resources, Buildings, Raid, Creatures, Other.
4. Sets: the Forest Lake and Mossy Forest looks, or the Original assets.
5. The pictures. A rock with several looks is one picture (Shard Rock A to K): each placement can take another look.
6. Scatter Brush (picking a palette starts painting, and the World panel's Scatter and Biome buttons start with the last one used; Paint on keeps it on the ground, off roofs, rocks and paths; fill to a density per 100 m², paint only the ticked entries, Shift erases this palette's or every palette's; hovering shows what a dab would do: a red ring on each object an erase takes, green and red dots where the filters let something stand or not, and the count), and Drop / Drop + Align / Physics Drop for what is selected.

![Placing crag chunks below a cliff](images/place.webp)

1. The World tool panel while placing: what is being placed, which look, and the settings you change most.
2. Surface: the material it is put down in (see Surfaces below).
3. The keys, shown in the Scene view while you place (Place › Show the keys).
4. Three crags placed with three clicks, each turned and sized at random.

| Keys while placing | Does |
|---|---|
| `Click` | place one |
| `Click + drag` | place, turned the way you drag |
| `Ctrl + drag` | paint a row (spacing in the Place tab) |
| `Shift + click` | erase a placed prop |
| `Right-drag · Alt-drag · wheel` | look around, orbit, zoom (keeps placing) |
| `Shift + wheel` | smaller / larger |
| `Ctrl + wheel` | turn 15° |
| `Alt + wheel · Page Up / Down` | raise / sink 0.1 m (Shift + Page: 0.5 m) |
| `Tab / Shift + Tab` | next / previous look |
| `B` | new random turn and size |
| `Home` | undo your size, turn and height changes |
| `Ctrl + Z` | undo the last placed or erased |
| `Esc` | stop placing |
| `Alt + Shift + P · S · B · E` | Place (the last picked) · Scatter · Biome · Select, again to stop (Edit › Shortcuts › Safe Haven) |

<a id="surfaces"></a>
### Surfaces: the same rock in another material

Every generated rock and cliff piece comes in several surfaces: the grey Cliff Rock stone the cliff kit wears, its Original texture, and ten more stones: Realistic and Realistic Brown; Marsh, Dry Lichen, Frost, Heavy Moss and Shore for the biomes; Haven Granite; and Scorched and Mist-touched for the story. Pick one in the World tool panel's Surface before you place, or switch placed ones in World: Select (pick a surface, then Apply). Mixed takes a random one each time from the surfaces ticked under Mixed from: the plain stones until you tick others. It is the same prefab either way: only the material changes, so there is no second copy of the model to keep up to date. As made puts a prop back to what its prefab wears.

From biome (in Place's Surface, or a feature's Prop Surface) gives each rock the stone of the Biome Area it stands in: a biome preset's Stone Surface (Marsh for a bog, Frost for the heights, Shore for a riverbank). Where areas overlap, the one painted last wins; outside them a rock is as made. A cliff crossing from a marsh to a meadow changes its stone where the marsh ends, and is built again when the area moves.

A feature's rocks and cliff pieces take the surface chosen in its Prop Surface (in the Inspector); one switched by hand in World: Select keeps its own. The stones hide their repetition by themselves: Hide repetition on the material's layers blends the texture with a turned copy of itself, so a big cliff shows no tiling pattern.

To see which rock wears what: World Tools › Overlays › Prop surfaces puts a disc on each rock round the view's middle in its surface's colour (grey for As made), with a legend in the Scene view's corner; click a row to select those rocks.

![Left: Crag Chunk in the grey stone (as made). Right: the same model in its Original surface.](images/surface_compare.webp)

*Left: Crag Chunk in the grey stone (as made). Right: the same model in its Original surface.*

<a id="select"></a>
## World: Select: tidy what is placed

Brush over placed props to pick them, then change them all at once.

![The World tool panel in World: Select](images/select_panel.webp)

1. How many are selected; Done (or Esc) leaves Select.
2. Radius of the brush ([ ] or Shift + wheel); World Builder objects too picks trees and rubble of features with Stable Spots.
3. All like these, Same surface (every prop in the selected ones' surface), Invalid (floating or buried props), None.
4. Reapply what is ticked (Size, Turn, Lean, Ground) from the Place settings; Drop; Delete; Thin out a share at random.
5. Surface: pick one and Apply to switch the selected props' material.
6. Replace them with another prefab, the last picked Place picture by default.

*Click: one · Drag: select · Shift: deselect · Ctrl: add · Esc: done.*

<a id="build"></a>
## Build: drawing the world

Draw a line or a loop on the ground and the World Builder shapes, paints and fills the terrain. Move a point later and it builds again.

![The Build tab](images/tab_Build.webp)

1. Draw a feature in the chosen look: River, Path, Cliff, Ravine, Grove, Stamp, Ground Paint, Lake, Island, Wall, Set Piece, Sculpt Layer, Erosion.
2. Presets: ready-made features (creeks, fords, trails, crags, fences and walls) as one-click tiles.
3. Biomes: Draw Area paints a loop with a biome and keeps it painted; Brush paints by hand; Edit changes the biome.
4. Build Now, Rebuild Everything, and Build Terrain as I edit.
5. Every feature in the scene: switch one off, or Select it to frame it.

![The World tool panel while drawing](images/draw_panel.webp)


*Click adds a point, Backspace takes the last away, Finish (or Enter) builds, Cancel drops it.*

| Feature | What it makes |
|---|---|
| River | A bed dug into the ground with stones, banks and ferns; water a little below the ground that never runs uphill, falling where the land drops. |
| Path | A trodden track painted on the ground. |
| Cliff | A face shaped into the terrain in Cliff Rock with rubble at its foot. Close the loop for an outcrop or a pit; a Kit stands rock pieces along it. |
| Ravine | A cut with steep walls on both sides, ledges, moss on the shaded wall, rubble on the floor. |
| Grove / Forest | The Haven's open groves, or the Mossy Forest's dense cedars, grown inside a loop. |
| Stamp | A hill, mound, crater, mesa, ridge or flat pad you move, turn and size with the normal tools; the ground follows. |
| Ground Paint | A loop painted by a set of paint rules (steepness, height, hollows). |
| Lake · Island | Draw a shore: a dug basin, a sealed bank and still water at the lowest shore's level; an island rises out of a lake. |
| Wall | A fence, wall or hedge of a kit along a line, posts and gates at its points. Its sections bend along a curving line (the kit's Bend), and can follow the ground's bumps (Follow Ground). |
| Set Piece | A prefab of props placed as one, on levelled ground. |
| Sculpt Layer | Hand sculpting kept apart from the ground: switch it off, weaken it, move it, or bake it in. Every Paint Terrain brush works in it, Terrain Tools' too: Erosion (hydraulic, thermal, wind), Terrace, Noise, Bridge, Smudge. Tick Active layer and just sculpt with the terrain selected: selecting anything else keeps the strokes in the layer (or use Sculpt here, then Keep). |
| Erosion | Rain wears the ground under it: gullies down the slopes, fans of soil at their feet, steep slopes slump. Built again with the rest (move a stamp under it and the new hill wears). Strength, Rain and Slump set how much; Detail how fine; paint layers for laid soil and worn ground. |

To judge the ground as players see it without pressing Play: World Tools › Overlays › Game camera shows, in a corner of the Scene view, the ground under the view's middle as the game's top-down camera frames it (its pitch and distance; a Zoom slider under it). It looks the way the Scene view faces and never moves the Scene view.

After drawing, Edit Knots in the Inspector moves points with Unity's spline tools; the white dots beside a river's or path's points set its width, the dots above a cliff's set its height. Seed gives another version of the same shape. Freeze Objects keeps the rocks and plants it made as they are, so you can move single pieces by hand. Stable Spots (per feature) keeps your hand edits to its objects through rebuilds; Clear all (under its hand edits) forgets them and builds it again.

<a id="ground"></a>
## Ground: shape and paint

Shape the terrain, give it a look and paint it, by rules or by hand.

![The Ground tab](images/tab_Ground.webp)

1. The look: Haven · Forest Lake or Dark Forest · Mossy Forest, and the terrain in view.
2. Shape: Sculpt & Paint (Unity's brushes), Terrain Toolbox, Gentle Relief.
3. Look: Use the Look, Auto-Paint, Rock on Steep Ground, Add Moss.
4. Paint ground: click a ground and paint it; your paint wins over the World Builder's.
5. Ground relief (the tessellated depth of each ground), and Rebake NavMesh after big changes.

A terrain paints at most 14 grounds in one pass; more and it falls back to a slower path. Paint with the grounds it already uses where you can.

<a id="water"></a>
## Water & Plants

Water you place by hand, and the grass and plants that cover the terrain.

![The Water & Plants tab](images/tab_WaterAndPlants.webp)

1. Water: a Pond, a Straight River, a Waterfall.
2. Selected object: make a mesh still or flowing water, or a moving object that ripples water and bends grass.
3. Plants on Terrain: add a look's plants, fill with grass, clear grass under water.

*Rivers and lakes drawn in Build make their own water; this tab is for water placed by hand.*

<a id="sky"></a>
## Sky

Time of day, weather and fog, previewed in the Scene view.

![The Sky tab](images/tab_SkyAndWeather.webp)

1. Open the Sky Controller: time of day, weather, lightning.
2. Fog presets (Clear, Morning Mist, Ground Blanket, Misty Woods, Marsh) and Fog Areas; the scene's volumes.
3. Scene setup: the once-per-scene steps, and what is missing.

<a id="scene"></a>
## Scene: make it playable

Turn any scene with ground into one you can press Play in, and see what is still missing.

![The Scene tab](images/tab_Scene.webp)

1. Make this scene playable: as Safe Haven (a home) or as a Raid.
2. What is missing: errors (it will not play), warnings (it will play badly), notes; most with a button that fixes them.
3. More: Level Check, Assign Save Ids, Tidy Hierarchy.
4. Play the Haven or the Prologue with a test save; your real save is never touched.

<a id="trouble"></a>
## When something goes wrong

The few traps worth knowing.

| You see | Do this |
|---|---|
| Props floating or buried after a terrain edit | World: Select › Invalid, then Drop (or Delete). |
| A "Scene(s) Have Been Modified" dialog that won't go | Save the scene before running tests or switching scenes; the dialog blocks the Editor until answered. |
| Monsters or residents can't walk the new ground | Ground › Rebake NavMesh. |
| The terrain suddenly draws slower after painting | It has more than 14 painted grounds: paint with the ones it already uses. |
| A rebuild changed things you moved by hand | Turn on Stable Spots (or Freeze Objects) on that feature before editing its objects. |
| A prop looks wrong in one place only | World: Select it and check its Surface; As made puts it back to its prefab. |
