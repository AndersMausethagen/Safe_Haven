# World Tools Guide

World Tools builds Safe Haven's worlds in the Scene view: put down rocks, trees and buildings, draw rivers, paths, cliffs and groves that shape and paint the terrain, paint the ground, add water, plants and sky, and make a scene playable. Open it from Safe Haven › World Tools, or from the Safe Haven World panel in the Scene view. Every action can be undone.

![A valley built with World Tools](images/hero.webp)

<a id="start"></a>
## Find your way around

Seven tabs, laid out like Unreal's editor modes, one for each kind of job, and a small panel in the Scene view for the things you do all the time.

| Tab | For |
|---|---|
| [Place](#place) | Put down any level prefab: rocks, trees, ruins, resources, creatures. |
| [Landscape](#landscape) | Sculpt and paint the terrain with brushes; manage the terrain and its look. |
| [Foliage](#foliage) | Paint a biome, props or grass with a brush. |
| [Splines](#splines) | Draw rivers, paths, cliffs, ravines and walls. |
| [Areas](#areas) | Draw lakes, islands, groves, stamps, ground paint, set pieces and biome areas; water by hand. |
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

Landscape › pick the look (Haven · Forest Lake or Dark Forest · Mossy Forest) › Manage › Use the Look, then Paint › Auto-Paint. The terrain gets the look's tessellated material, its grounds and paint rules, and paints itself by shape: grass on the flats, rock on the steep.

### 2. Draw a river

Splines › River, then click points along the ground. A line follows your clicks; near another line's point or line a ring shows where it snaps to (Ctrl places it freely), so forks and fords meet. Backspace takes the last point away, Enter (or Finish in the World tool panel) builds it. The river digs its bed, lays stones and ferns, and fills with water.

![Draw a river](images/build_drawing.webp)

### 3. Add a path, a cliff and a grove

The same way: Splines › Path and Cliff, Areas › Grove. A grove is a loop: it closes when you finish. Features build lowest first (cliffs, then paths, then rivers, then areas), so a river cuts a ford through a path and a grove grows round both.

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

<a id="landscape"></a>
## Landscape: sculpt and paint the terrain

Unreal's Landscape mode: pick a brush and drag on the ground. Each stroke is final and one Ctrl+Z; nothing is rebuilt after it.

![The Landscape tab in Sculpt](images/tab_Landscape.webp)

1. The look (Haven · Forest Lake or Dark Forest · Mossy Forest) and the terrain in view, which the brushes work on.
2. Sculpt, Paint or Manage, as in Unreal's Landscape mode.
3. The brushes. Click one and drag in the Scene view; the lit one is on. Size and strength are in the brush overlay in the Scene view.
4. More brushes: slope flatten, smudge, pinch, twist, contrast, sharpen peaks, thermal and wind erosion.
5. Layers: a Sculpt Layer or an Erosion Area.

*While a brush is on, Stop sculpting (or Esc in the Scene view) goes back to the Move tool. The Scene view panel's Sculpt does the same as the Sculpt brush here.*

![The Landscape tab in Paint](images/tab_LandscapePaint.webp)

1. The look's grounds, or every other ground.
2. Click a ground: it joins the terrain if it is missing, and Unity's paint brush turns on with it picked. A dot marks the grounds the terrain has.
3. Paint the whole terrain at once: Auto-Paint, Rock on Steep Ground, Add Moss.

| Mode | What is in it |
|---|---|
| Sculpt | Sculpt, Smooth, Flatten, Ramp, Erosion, Noise, Terrace, Stamp, Copy, Holes, and more under More brushes. A stroke changes the ground and nothing else: rocks, trees and the World Builder's objects standing there move with the ground, and the drawn rivers and paths stay as they are. |
| Paint | Click a ground to paint with it: Unity's paint brush turns on with that ground picked. Paint the whole terrain: Auto-Paint (by its shape and the look's rules), Rock on Steep Ground, Add Moss. |
| Manage | Use the look, Gentle Relief, the Terrain Toolbox; the Haven World Planner and Generate Haven World; ground relief, Refresh Relief and Layer Palettes; Rebake NavMesh; the Scene view overlays. |

Sculpt Layer keeps hand sculpting apart from the ground: switch it off, weaken it, move it, or bake it in. Every brush works in it, Terrain Tools' too. Erosion Area: rain wears the ground under it, gullies down the slopes and fans of soil at their feet, and it wears again when the ground under it is built again.

A terrain paints at most 14 grounds in one pass; more and it falls back to a slower path. Paint with the grounds it already uses where you can.

<a id="foliage"></a>
## Foliage: paint a biome, props or grass

Unreal's Foliage mode: pick what to paint, then drag in the Scene view. Shift + drag erases, [ and ] size the brush, Esc stops.

![The Foliage tab painting a biome](images/tab_Foliage.webp)

1. Biome, Props or Grass: what the brush paints.
2. The biome: Haven Meadow, Misty Woods Floor, Riverbank (the last one used is picked). New makes another.
3. Brush radius and strength ([ and ] in the Scene view).
4. What a stroke lays: ground, plants, props; Filters keep it off steep ground or water.
5. Paint: drag in the Scene view (Shift erases, Esc stops).
6. The biome's plants and props: untick one to leave it out. Its settings fold open below.

| Kind | What it paints |
|---|---|
| Biome | A biome's ground, plants and props in one stroke (a riverbank's reeds and ferns by the water, a meadow, a forest floor). Its rules keep each plant where it belongs, near water or away from it. |
| Props | A palette of rocks, logs and plants, filled to a density per 100 m²; Paint on keeps it on the ground and off paths. Hovering shows what a dab would do. |
| Grass | The terrain's own grass and small plants, with Unity's detail brush; add a look's plants, fill with grass, clear grass under water. |

Painting river plants: Foliage › Biome › Riverbank, then drag along the river. Near water is measured from the river's edge across the ground, so the reeds stand on the bank, not only in the stream.

World: Select picks what the brushes painted, to thin it out, drop it or replace it.

<a id="splines"></a>
## Splines: rivers, paths, cliffs and walls

Unreal's landscape splines: draw a line on the ground and the World Builder shapes, paints and fills the terrain along it. Move a point later and it builds again.

![The Splines tab](images/tab_Splines.webp)

1. Draw one: River, Path, Cliff, Ravine, or a Wall ▾ (fence, wall or hedge).
2. Presets: ready-made lines (creeks, fords, trails, crags, fences) as one-click tiles.
3. Build Now, Rebuild Everything, and Build Terrain as I edit.
4. Every line in the scene: switch one off, or Select it to frame it.

![The World tool panel while drawing](images/draw_panel.webp)


*Click adds a point, Backspace takes the last away, Finish (or Enter) builds, Cancel drops it. A new point within 12 px of another line's knot or line snaps onto it (Ctrl places it freely).*

| Spline | What it makes |
|---|---|
| River | A bed dug into the ground with stones, banks and ferns; water a little below the ground that never runs uphill, falling where the land drops. |
| Path | A trodden track painted on the ground. |
| Cliff | A ledge shaped into the terrain in Cliff Rock with rubble at its foot, the ground sloping away behind it (Back Slope, 30° for a new cliff). Close the loop for an outcrop or a pit; a Kit stands rock pieces along it. |
| Ravine | A cut with steep walls on both sides, ledges, moss on the shaded wall, rubble on the floor. |
| Wall | A fence, wall or hedge of a kit along a line, posts and gates at its points. Its sections bend along a curving line (the kit's Bend), and can follow the ground's bumps (Follow Ground). |

Ctrl+Z takes back one thing at a time: drawing a second line builds the first in a step of its own, so undoing the second never takes the first with it.

After drawing, Edit Knots in the Inspector moves points with Unity's spline tools; the white dots beside a river's or path's points set its width, the dots above a cliff's set its height. Seed gives another version of the same shape. Freeze Objects keeps the rocks and plants it made as they are, so you can move single pieces by hand. Stable Spots (per feature) keeps your hand edits to its objects through rebuilds; Clear all (under its hand edits) forgets them and builds it again.

<a id="areas"></a>
## Areas: lakes, groves, stamps and biomes

Draw a loop, or set down a shape, and the World Builder fills it. Water placed by hand is here too.

![The Areas tab](images/tab_Areas.webp)

1. Draw one: Lake, Island, Grove / Forest, Stamp ▾, Ground Paint ▾, Set Piece ▾.
2. Presets: ready-made areas as one-click tiles.
3. Biomes: Draw Area paints a loop with a biome and keeps it painted; Brush paints by hand (Foliage › Biome); Edit changes the biome.
4. Water objects: a Pond, a Straight River, a Waterfall placed by hand; make a mesh still or flowing water.
5. Build Now, Rebuild Everything, and every area in the scene.

| Area | What it makes |
|---|---|
| Lake · Island | Draw a shore: a dug basin, a sealed bank and still water at the lowest shore's level; an island rises out of a lake. |
| Grove / Forest | The Haven's open groves, or the Mossy Forest's dense cedars, grown inside a loop. |
| Stamp | A hill, mound, crater, mesa, ridge or flat pad you move, turn and size with the normal tools; the ground follows. |
| Ground Paint | A loop painted by a set of paint rules (steepness, height, hollows). |
| Set Piece | A prefab of props placed as one, on levelled ground. |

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
| Monsters or residents can't walk the new ground | Landscape › Manage › Rebake NavMesh. |
| The terrain suddenly draws slower after painting | It has more than 14 painted grounds: paint with the ones it already uses. |
| A rebuild changed things you moved by hand | Turn on Stable Spots (or Freeze Objects) on that feature before editing its objects. |
| A prop looks wrong in one place only | World: Select it and check its Surface; As made puts it back to its prefab. |
