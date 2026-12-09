"""Builds the illustrated World Tools guide from one source: index.html (the page, opened by each World Tools tab's "?")
and README.md (the same guide as Markdown). Run: python Docs/WorldToolsGuide/build_guide.py

Images live in images/ (WebP). They were captured from the Editor in a throwaway scene (2026-12-07) and finished with
numbered callouts; the numbers in each plate match its legend below.
"""
import html
import os

HERE = os.path.dirname(os.path.abspath(__file__))

TITLE = "World Tools Guide"
INTRO = ("World Tools builds Safe Haven's worlds in the Scene view: put down rocks, trees and buildings, draw rivers, paths, "
         "cliffs and groves that shape and paint the terrain, paint the ground, add water, plants and sky, and make a scene "
         "playable. Open it from Safe Haven › World Tools, or from the Safe Haven World panel in the Scene view. Every action "
         "can be undone.")

# Each section: id (the tabs' "?" links here), title, the point in one line, then blocks.
# Blocks: ("plate", image, alt, legend list or None, caption), ("steps", [(title, text, image or None)]),
# ("table", [headers], [[cells]]), ("text", paragraph), ("pair", [(image, label)], caption).
SECTIONS = [
    {"id": "start", "title": "Find your way around",
     "lead": "Seven tabs, laid out like Unreal's editor modes, one for each kind of job, and a small panel in the Scene view for the things you do all the time.",
     "blocks": [
         ("tabs", [
             ("place", "Place", "tab_Place", "Put down any level prefab: rocks, trees, ruins, resources, creatures."),
             ("landscape", "Landscape", "tab_Landscape", "Sculpt and paint the terrain with brushes; manage the terrain and its look."),
             ("foliage", "Foliage", "tab_Foliage", "Paint a biome, props or grass with a brush."),
             ("splines", "Splines", "tab_Splines", "Draw rivers, paths, cliffs, ravines and walls."),
             ("areas", "Areas", "tab_Areas", "Draw lakes, islands, groves, stamps, ground paint, set pieces and biome areas; water by hand."),
             ("sky", "Sky", "tab_SkyAndWeather", "Time of day, weather and fog."),
             ("scene", "Scene", "tab_Scene", "Make the scene playable, check it, play it with a test save."),
         ]),
         ("plate", "world_panel", "The Safe Haven World panel in the Scene view", [
             "Place, Scatter, Biome and Select: the four World tools, from the Scene view itself.",
             "Tools… opens World Tools; Sculpt selects the terrain under the view for Unity's brushes.",
             "Stick to ground: dragged-in, duplicated or moved props settle on the ground.",
             "Drop, Drop + Align, Physics: set the selection down; Build World and Check Scene.",
         ], "The panel sits in the Scene view's corner; the Scene view's overlay menu hides or moves it."),
     ]},
    {"id": "quick-start", "title": "Quick start: a valley in ten minutes",
     "lead": "The order that works: ground first, then the big shapes, then props, then tidy, then play.",
     "blocks": [
         ("hero", "build_after", "A valley built with World Tools: a cliff, a river that steps down from it, a path that fords it and a grove", [
             "Cliff: the shaped terrain in tessellated Cliff Rock, rubble at its foot.",
             "Grove: the Haven's open maples, logs and stones, grown inside a drawn loop.",
             "River: dug into the ground; it never runs uphill, so it steps down where the land drops.",
             "Path: a trodden track; where it meets the river the river cuts a ford.",
         ]),
         ("steps", [
             ("Give the ground its look",
              "Landscape › pick the look (Haven · Forest Lake or Dark Forest · Mossy Forest) › Manage › Use the Look, then Paint › Auto-Paint. The "
              "terrain gets the look's tessellated material, its grounds and paint rules, and paints itself by shape: grass on the "
              "flats, rock on the steep.", None),
             ("Draw a river",
              "Splines › River, then click points along the ground. A line follows your clicks; near another line's point or line "
              "a ring shows where it snaps to (Ctrl places it freely), so forks and fords meet. Backspace takes the last point "
              "away, Enter (or Finish in the World tool panel) builds it. The river digs its bed, lays stones and ferns, and fills "
              "with water.", "build_drawing"),
             ("Add a path, a cliff and a grove",
              "The same way: Splines › Path and Cliff, Areas › Grove. A grove is a loop: it closes when you finish. Features build lowest first "
              "(cliffs, then paths, then rivers, then areas), so a river cuts a ford through a path and a grove grows round both.",
              None),
             ("Put down rocks",
              "Place › Rocks & Cliffs › click a picture, then click in the Scene view. Each click places one with a new random "
              "turn and size; Tab shows the next look; Esc stops.", "place"),
             ("Tidy up with Select",
              "World: Select (the panel's Select, or Esc out of placing): brush over props to pick them, then Reapply, Drop, "
              "Thin out, Replace or change their Surface.", "select"),
             ("Make it playable and play",
              "Scene › Make Playable as Safe Haven (or As a Raid). What is missing lists the rest, each with a button. Then Play "
              "the Haven plays with a test save: your real save is never touched.", "tab_Scene"),
         ]),
     ]},
    {"id": "place", "title": "Place: putting things down",
     "lead": "Every level prefab as a picture. Click one, click in the Scene view; it lands on the ground.",
     "blocks": [
         ("plate", "tab_Place", "The Place tab", [
             "Placement settings: stick to ground, align to slope, random turn and size, tilt, sink, face out of slope.",
             "Search by name. Right-click a picture to star it (★ Favourites and Recent, the last picked, are shelves of their own) or to Scatter this with the brush.",
             "Groups: Rocks & Cliffs, Trees, Forest Floor, Plants & Grass, Resources, Buildings, Raid, Creatures, Other.",
             "Sets: the Forest Lake and Mossy Forest looks, or the Original assets.",
             "The pictures. A rock with several looks is one picture (Shard Rock A to K): each placement can take another look.",
             "Scatter Brush (picking a palette starts painting, and the World panel's Scatter and Biome buttons start with the last one used; Paint on keeps it on the ground, off roofs, rocks and paths; fill to a density per 100 m², paint only the ticked entries, Shift erases this palette's or every "
             "palette's; hovering shows what a dab would do: a red ring on each object an erase takes, green and red dots "
             "where the filters let something stand or not, and the count), and Drop / Drop + Align / Physics Drop for what "
             "is selected.",
         ], None),
         ("plate", "place", "Placing crag chunks below a cliff", [
             "The World tool panel while placing: what is being placed, which look, and the settings you change most.",
             "Surface: the material it is put down in (see Surfaces below).",
             "The keys, shown in the Scene view while you place (Place › Show the keys).",
             "Three crags placed with three clicks, each turned and sized at random.",
         ], None),
         ("keys", [
             ("Click", "place one"), ("Click + drag", "place, turned the way you drag"),
             ("Ctrl + drag", "paint a row (spacing in the Place tab)"), ("Shift + click", "erase a placed prop"),
             ("Right-drag · Alt-drag · wheel", "look around, orbit, zoom (keeps placing)"), ("Shift + wheel", "smaller / larger"),
             ("Ctrl + wheel", "turn 15°"), ("Alt + wheel · Page Up / Down", "raise / sink 0.1 m (Shift + Page: 0.5 m)"),
             ("Tab / Shift + Tab", "next / previous look"), ("B", "new random turn and size"),
             ("Home", "undo your size, turn and height changes"), ("Ctrl + Z", "undo the last placed or erased"),
             ("Esc", "stop placing"),
             ("Alt + Shift + P · S · B · E", "Place (the last picked) · Scatter · Biome · Select, again to stop (Edit › Shortcuts › Safe Haven)"),
         ]),
         ("subhead", "surfaces", "Surfaces: the same rock in another material"),
         ("text", "Every generated rock and cliff piece comes in several surfaces: the grey Cliff Rock stone the cliff kit "
                  "wears, its Original texture, and ten more stones: Realistic and Realistic Brown; Marsh, Dry Lichen, Frost, "
                  "Heavy Moss and Shore for the biomes; Haven Granite; and Scorched and Mist-touched for the story. Pick one in "
                  "the World tool panel's Surface before you place, or switch placed ones in World: Select (pick a surface, then "
                  "Apply). Mixed takes a random one each time from the surfaces ticked under Mixed from: the plain stones until "
                  "you tick others. It is the same prefab either way: only the material changes, so there is no second copy of "
                  "the model to keep up to date. As made puts a prop back to what its prefab wears."),
         ("text", "From biome (in Place's Surface, or a feature's Prop Surface) gives each rock the stone of the Biome Area it "
                  "stands in: a biome preset's Stone Surface (Marsh for a bog, Frost for the heights, Shore for a riverbank). "
                  "Where areas overlap, the one painted last wins; outside them a rock is as made. A cliff crossing from a "
                  "marsh to a meadow changes its stone where the marsh ends, and is built again when the area moves."),
         ("text", "A feature's rocks and cliff pieces take the surface chosen in its Prop Surface (in the Inspector); one "
                  "switched by hand in World: Select keeps its own. The stones hide their repetition by themselves: Hide "
                  "repetition on the material's layers blends the texture with a turned copy of itself, so a big cliff shows no "
                  "tiling pattern."),
         ("text", "To see which rock wears what: World Tools › Overlays › Prop surfaces puts a disc on each rock round the "
                  "view's middle in its surface's colour (grey for As made), with a legend in the Scene view's corner; click a "
                  "row to select those rocks."),
         ("pair", "surface_compare", "Left: Crag Chunk in the grey stone (as made). Right: the same model in its Original surface."),
     ]},
    {"id": "select", "title": "World: Select: tidy what is placed",
     "lead": "Brush over placed props to pick them, then change them all at once.",
     "blocks": [
         ("plate", "select_panel", "The World tool panel in World: Select", [
             "How many are selected; Done (or Esc) leaves Select.",
             "Radius of the brush ([ ] or Shift + wheel); World Builder objects too picks trees and rubble of features with Stable Spots.",
             "All like these, Same surface (every prop in the selected ones' surface), Invalid (floating or buried props), None.",
             "Reapply what is ticked (Size, Turn, Lean, Ground) from the Place settings; Drop; Delete; Thin out a share at random.",
             "Surface: pick one and Apply to switch the selected props' material.",
             "Replace them with another prefab, the last picked Place picture by default.",
         ], "Click: one · Drag: select · Shift: deselect · Ctrl: add · Esc: done."),
     ]},
    {"id": "landscape", "title": "Landscape: sculpt and paint the terrain",
     "lead": "Unreal's Landscape mode: pick a brush and drag on the ground. Each stroke is final and one Ctrl+Z; nothing is rebuilt after it.",
     "blocks": [
         ("plate", "tab_Landscape", "The Landscape tab in Sculpt", [
             "The look (Haven · Forest Lake or Dark Forest · Mossy Forest) and the terrain in view, which the brushes work on.",
             "Sculpt, Paint or Manage, as in Unreal's Landscape mode.",
             "The brushes. Click one and drag in the Scene view; the lit one is on. Size and strength are in the brush overlay in the Scene view.",
             "More brushes: slope flatten, smudge, pinch, twist, contrast, sharpen peaks, thermal and wind erosion.",
             "Layers: a Sculpt Layer or an Erosion Area.",
         ], "While a brush is on, Stop sculpting (or Esc in the Scene view) goes back to the Move tool. The Scene view panel's Sculpt does the same as the Sculpt brush here."),
         ("plate", "tab_LandscapePaint", "The Landscape tab in Paint", [
             "The look's grounds, or every other ground.",
             "Click a ground: it joins the terrain if it is missing, and Unity's paint brush turns on with it picked. A dot marks the grounds the terrain has.",
             "Paint the whole terrain at once: Auto-Paint, Rock on Steep Ground, Add Moss.",
         ], None),
         ("table", ["Mode", "What is in it"], [
             ["Sculpt", "Sculpt, Smooth, Flatten, Ramp, Erosion, Noise, Terrace, Stamp, Copy, Holes, and more under More brushes. A stroke changes the ground and nothing else: rocks, trees and the World Builder's objects standing there move with the ground, and the drawn rivers and paths stay as they are."],
             ["Paint", "Click a ground to paint with it: Unity's paint brush turns on with that ground picked. Paint the whole terrain: Auto-Paint (by its shape and the look's rules), Rock on Steep Ground, Add Moss."],
             ["Manage", "Use the look, Gentle Relief, the Terrain Toolbox; the Haven World Planner and Generate Haven World; ground relief, Refresh Relief and Layer Palettes; Rebake NavMesh; the Scene view overlays."],
         ]),
         ("text", "Sculpt Layer keeps hand sculpting apart from the ground: switch it off, weaken it, move it, or bake it in. "
                  "Every brush works in it, Terrain Tools' too. Erosion Area: rain wears the ground under it, gullies down the "
                  "slopes and fans of soil at their feet, and it wears again when the ground under it is built again."),
         ("text", "A terrain paints at most 14 grounds in one pass; more and it falls back to a slower path. Paint with the grounds "
                  "it already uses where you can."),
     ]},
    {"id": "foliage", "title": "Foliage: paint a biome, props or grass",
     "lead": "Unreal's Foliage mode: pick what to paint, then drag in the Scene view. Shift + drag erases, [ and ] size the brush, Esc stops.",
     "blocks": [
         ("plate", "tab_Foliage", "The Foliage tab painting a biome", [
             "Biome, Props or Grass: what the brush paints.",
             "The biome: Haven Meadow, Misty Woods Floor, Riverbank (the last one used is picked). New makes another.",
             "Brush radius and strength ([ and ] in the Scene view).",
             "What a stroke lays: ground, plants, props; Filters keep it off steep ground or water.",
             "Paint: drag in the Scene view (Shift erases, Esc stops).",
             "The biome's plants and props: untick one to leave it out. Its settings fold open below.",
         ], None),
         ("table", ["Kind", "What it paints"], [
             ["Biome", "A biome's ground, plants and props in one stroke (a riverbank's reeds and ferns by the water, a meadow, a forest floor). Its rules keep each plant where it belongs, near water or away from it."],
             ["Props", "A palette of rocks, logs and plants, filled to a density per 100 m²; Paint on keeps it on the ground and off paths. Hovering shows what a dab would do."],
             ["Grass", "The terrain's own grass and small plants, with Unity's detail brush; add a look's plants, fill with grass, clear grass under water."],
         ]),
         ("text", "Painting river plants: Foliage › Biome › Riverbank, then drag along the river. Near water is measured from the "
                  "river's edge across the ground, so the reeds stand on the bank, not only in the stream."),
         ("text", "World: Select picks what the brushes painted, to thin it out, drop it or replace it."),
     ]},
    {"id": "splines", "title": "Splines: rivers, paths, cliffs and walls",
     "lead": "Unreal's landscape splines: draw a line on the ground and the World Builder shapes, paints and fills the terrain along it. Move a point later and it builds again.",
     "blocks": [
         ("plate", "tab_Splines", "The Splines tab", [
             "Draw one: River, Path, Cliff, Ravine, or a Wall ▾ (fence, wall or hedge).",
             "Presets: ready-made lines (creeks, fords, trails, crags, fences) as one-click tiles.",
             "Build Now, Rebuild Everything, and Build Terrain as I edit.",
             "Every line in the scene: switch one off, or Select it to frame it.",
         ], None),
         ("plate", "draw_panel", "The World tool panel while drawing", None,
          "Click adds a point, Backspace takes the last away, Finish (or Enter) builds, Cancel drops it. A new point within "
          "12 px of another line's knot or line snaps onto it (Ctrl places it freely)."),
         ("table", ["Spline", "What it makes"], [
             ["River", "A bed dug into the ground with stones, banks and ferns; water a little below the ground that never runs uphill, falling where the land drops."],
             ["Path", "A trodden track painted on the ground."],
             ["Cliff", "A ledge shaped into the terrain in Cliff Rock with rubble at its foot, the ground sloping away behind it (Back Slope, 30° for a new cliff). Close the loop for an outcrop or a pit; a Kit stands rock pieces along it."],
             ["Ravine", "A cut with steep walls on both sides, ledges, moss on the shaded wall, rubble on the floor."],
             ["Wall", "A fence, wall or hedge of a kit along a line, posts and gates at its points. Its sections bend along "
                      "a curving line (the kit's Bend), and can follow the ground's bumps (Follow Ground)."],
         ]),
         ("text", "Ctrl+Z takes back one thing at a time: drawing a second line builds the first in a step of its own, so "
                  "undoing the second never takes the first with it."),
         ("text", "After drawing, Edit Knots in the Inspector moves points with Unity's spline tools; the white dots beside a "
                  "river's or path's points set its width, the dots above a cliff's set its height. Seed gives another version of "
                  "the same shape. Freeze Objects keeps the rocks and plants it made as they are, so you can move single pieces by "
                  "hand. Stable Spots (per feature) keeps your hand edits to its objects through rebuilds; Clear all (under "
                  "its hand edits) forgets them and builds it again."),
     ]},
    {"id": "areas", "title": "Areas: lakes, groves, stamps and biomes",
     "lead": "Draw a loop, or set down a shape, and the World Builder fills it. Water placed by hand is here too.",
     "blocks": [
         ("plate", "tab_Areas", "The Areas tab", [
             "Draw one: Lake, Island, Grove / Forest, Stamp ▾, Ground Paint ▾, Set Piece ▾.",
             "Presets: ready-made areas as one-click tiles.",
             "Biomes: Draw Area paints a loop with a biome and keeps it painted; Brush paints by hand (Foliage › Biome); Edit changes the biome.",
             "Water objects: a Pond, a Straight River, a Waterfall placed by hand; make a mesh still or flowing water.",
             "Build Now, Rebuild Everything, and every area in the scene.",
         ], None),
         ("table", ["Area", "What it makes"], [
             ["Lake · Island", "Draw a shore: a dug basin, a sealed bank and still water at the lowest shore's level; an island rises out of a lake."],
             ["Grove / Forest", "The Haven's open groves, or the Mossy Forest's dense cedars, grown inside a loop."],
             ["Stamp", "A hill, mound, crater, mesa, ridge or flat pad you move, turn and size with the normal tools; the ground follows."],
             ["Ground Paint", "A loop painted by a set of paint rules (steepness, height, hollows)."],
             ["Set Piece", "A prefab of props placed as one, on levelled ground."],
         ]),
     ]},
    {"id": "sky", "title": "Sky",
     "lead": "Time of day, weather and fog, previewed in the Scene view.",
     "blocks": [
         ("plate", "tab_SkyAndWeather", "The Sky tab", [
             "Open the Sky Controller: time of day, weather, lightning.",
             "Fog presets (Clear, Morning Mist, Ground Blanket, Misty Woods, Marsh) and Fog Areas; the scene's volumes.",
             "Scene setup: the once-per-scene steps, and what is missing.",
         ], None),
     ]},
    {"id": "scene", "title": "Scene: make it playable",
     "lead": "Turn any scene with ground into one you can press Play in, and see what is still missing.",
     "blocks": [
         ("plate", "tab_Scene", "The Scene tab", [
             "Make this scene playable: as Safe Haven (a home) or as a Raid.",
             "What is missing: errors (it will not play), warnings (it will play badly), notes; most with a button that fixes them.",
             "More: Level Check, Assign Save Ids, Tidy Hierarchy.",
             "Play the Haven or the Prologue with a test save; your real save is never touched.",
         ], None),
     ]},
    {"id": "trouble", "title": "When something goes wrong",
     "lead": "The few traps worth knowing.",
     "blocks": [
         ("table", ["You see", "Do this"], [
             ["Props floating or buried after a terrain edit", "World: Select › Invalid, then Drop (or Delete)."],
             ["A \"Scene(s) Have Been Modified\" dialog that won't go", "Save the scene before running tests or switching scenes; the dialog blocks the Editor until answered."],
             ["Monsters or residents can't walk the new ground", "Landscape › Manage › Rebake NavMesh."],
             ["The terrain suddenly draws slower after painting", "It has more than 14 painted grounds: paint with the ones it already uses."],
             ["A rebuild changed things you moved by hand", "Turn on Stable Spots (or Freeze Objects) on that feature before editing its objects."],
             ["A prop looks wrong in one place only", "World: Select it and check its Surface; As made puts it back to its prefab."],
         ]),
     ]},
]

# ------------------------------------------------------------------------------------------------- page


def e(text):
    return html.escape(text, quote=True)


def img(name, alt, cls=""):
    return f'<img class="{cls}" src="images/{name}.webp" alt="{e(alt)}" decoding="async">'


def legend(items):
    return "<ol class=\"legend\">" + "".join(f"<li><span class=\"n\">{i}</span><span>{e(t)}</span></li>" for i, t in enumerate(items, 1)) + "</ol>"


def block_html(b):
    kind = b[0]
    if kind == "tabs":
        cards = "".join(
            f'<a class="tabcard" href="#{sid}"><span class="tabimg">{img(im, name)}</span><strong>{e(name)}</strong><span>{e(text)}</span></a>'
            for sid, name, im, text in b[1])
        return f'<div class="tabs">{cards}</div>'
    if kind in ("plate", "hero"):
        _, image, alt, items, *rest = b
        caption = rest[0] if rest else None
        side = legend(items) if items else ""
        cap = f"<p class=\"cap\">{e(caption)}</p>" if caption else ""
        wide = " wide" if kind == "hero" or image in ("place", "select", "build_after", "build_drawing") else ""
        return f'<figure class="plate{wide}"><div class="shot">{img(image, alt)}</div><figcaption>{side}{cap}</figcaption></figure>'
    if kind == "steps":
        out = []
        for i, (title, text, image) in enumerate(b[1], 1):
            pic = f'<div class="stepimg">{img(image, title)}</div>' if image else ""
            out.append(f'<li class="step{" noimg" if not image else ""}"><div class="steptext"><span class="big">{i}</span>'
                       f'<h3>{e(title)}</h3><p>{e(text)}</p></div>{pic}</li>')
        return f'<ol class="steps">{"".join(out)}</ol>'
    if kind == "keys":
        rows = "".join(f"<tr><td><kbd>{e(k)}</kbd></td><td>{e(v)}</td></tr>" for k, v in b[1])
        return f'<div class="keys"><h3>Keys while placing</h3><div class="scroll"><table>{rows}</table></div></div>'
    if kind == "table":
        head = "".join(f"<th>{e(h)}</th>" for h in b[1])
        rows = "".join("<tr>" + "".join(f'<td data-l="{e(b[1][i])}">{e(c)}</td>' for i, c in enumerate(r)) + "</tr>" for r in b[2])
        return f'<div class="scroll"><table class="stack"><thead><tr>{head}</tr></thead><tbody>{rows}</tbody></table></div>'
    if kind == "text":
        return f"<p class=\"body\">{e(b[1])}</p>"
    if kind == "subhead":
        return f'<h3 class="sub" id="{b[1]}">{e(b[2])}</h3>'
    if kind == "pair":
        return f'<figure class="pair">{img(b[1], b[2])}<figcaption class="cap">{e(b[2])}</figcaption></figure>'
    raise ValueError(kind)


CSS = """
/* VOICE everyday: a hands-on manual for a level designer, short and visual
   IDEA a field guide pinned beside the Editor: numbered plates with keyed legends, like a printed instrument manual
   PICTURE the valley built with the tools, full width, then one plate per tab with its own legend
   COLOUR white ground, pine ink, Haven green support, ember accent (the plates' callout badges); night pine
   TYPE Cinzel (the game's own titles) + Fira Sans (the game's text face)
   LAYOUT hero band with the title in the sky corner; section links; plates beside legends at 900px+, stacked below */
:root{color-scheme:light dark;--bg:light-dark(#ffffff,#0f1512);--ink:light-dark(#16211b,#e8efe9);--soft:light-dark(#4b5a51,#a9b8ae);--line:light-dark(#dfe5df,#26322b);--panel:light-dark(#f2f6f1,#17201b);--green:light-dark(#3d6b3b,#7fb27a);--ember:#e26d27}
:root[data-theme=light]{color-scheme:light}:root[data-theme=dark]{color-scheme:dark}
*{box-sizing:border-box;min-width:0}
html{scroll-padding-top:64px}
body{margin:0;background:var(--bg);color:var(--ink);font:16.5px/1.6 "Fira Sans",system-ui,sans-serif;overflow-x:clip}
img{max-width:100%;height:auto;display:block}
h1,h2{font-family:Cinzel,Georgia,serif;font-weight:700;letter-spacing:-.01em;line-height:1.08;text-wrap:balance;margin:0}
h1{font-size:clamp(34px,5vw,54px)}h2{font-size:clamp(26px,3.2vw,36px)}
h3{font-size:19px;margin:0 0 6px}
.hero{position:relative;background:#cfdde3}
.hero img{width:100%;aspect-ratio:16/9;object-fit:cover;max-height:78svh}
.herotext{position:absolute;left:max(5vw,16px);top:clamp(18px,4vw,56px);max-width:min(560px,60%);color:#16211b}
.herotext p{margin:12px 0 0;font-size:17px;line-height:1.5}
nav{position:sticky;top:0;z-index:5;background:color-mix(in srgb,var(--bg) 92%,transparent);backdrop-filter:blur(8px);border-bottom:1px solid var(--line)}
nav .scroll{display:flex;gap:4px;padding:8px max(5vw,16px);white-space:nowrap}
nav a{flex:none;padding:8px 12px;border-radius:999px;color:var(--ink);text-decoration:none;font-size:15px}
nav a:hover,nav a:focus-visible{background:var(--panel);outline:none}
.band{padding:clamp(28px,4vw,60px) max(5vw,16px);border-bottom:1px solid var(--line)}
.inner{max-width:1240px;margin:0 auto}
.lead{font-size:18px;color:var(--soft);max-width:62ch;margin:10px 0 26px}
.body{max-width:70ch}
.intro{font-size:18px;max-width:70ch;margin:0}
.tabs{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:14px;margin-bottom:30px}
.tabcard{display:flex;flex-direction:column;gap:6px;padding:12px;border:1px solid var(--line);border-radius:12px;background:var(--panel);color:var(--ink);text-decoration:none}
.tabcard:hover,.tabcard:focus-visible{border-color:var(--green);outline:none}
.tabimg{display:block;height:150px;overflow:hidden;border-radius:8px}
.tabimg img{width:100%;height:100%;object-fit:cover;object-position:top}
.tabcard span:last-child{font-size:14px;color:var(--soft)}
.plate{display:grid;grid-template-columns:minmax(0,1.05fr) minmax(0,1fr);gap:clamp(18px,3vw,40px);align-items:start;margin:0 0 34px}
.plate.wide{grid-template-columns:minmax(0,1.7fr) minmax(0,1fr)}
.shot img{border-radius:12px}
.legend{list-style:none;padding:0;margin:0;display:grid;gap:12px}
.legend li{display:grid;grid-template-columns:30px 1fr;gap:10px;align-items:start}
.n,.big{display:inline-grid;place-items:center;width:28px;height:28px;border-radius:50%;background:var(--ember);color:#fff;font-weight:700;font-size:14px}
.cap{color:var(--soft);font-size:15px;margin:14px 0 0}
.steps{list-style:none;padding:0;margin:0;display:grid;gap:26px}
.step{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.25fr);gap:clamp(16px,3vw,36px);align-items:center;padding-top:22px;border-top:1px solid var(--line)}
.step.noimg{grid-template-columns:minmax(0,1fr)}
.step .big{width:40px;height:40px;font-size:18px;margin-bottom:10px;background:var(--green)}
.step p{margin:0;max-width:60ch}
.stepimg img{border-radius:10px;max-height:420px;object-fit:contain;margin-inline:auto}
.keys{margin:0 0 30px;padding:18px;border-radius:12px;background:var(--panel)}
table{border-collapse:collapse;width:100%;font-size:15px}
td,th{padding:9px 10px;text-align:left;border-bottom:1px solid var(--line);vertical-align:top}
th{font-weight:600}
kbd{font:600 13.5px/1 "Fira Sans",sans-serif;padding:4px 7px;border-radius:6px;border:1px solid var(--line);background:var(--bg);white-space:nowrap}
.sub{font-family:Cinzel,Georgia,serif;font-size:24px;margin:10px 0 10px}
.pair{margin:22px 0 0}.pair img{border-radius:12px}
.scroll{overflow-x:auto}
footer{padding:30px max(5vw,16px);color:var(--soft);font-size:14px}
@media(max-width:900px){.plate,.plate.wide,.step{grid-template-columns:minmax(0,1fr)}.herotext{max-width:80%}}
@media(max-width:600px){.herotext{position:static;max-width:none;padding:18px 16px 0;color:var(--ink)}.hero{background:var(--bg)}table{font-size:13.5px}
.stack thead{display:none}.stack tr{display:grid;padding-block:8px;border-bottom:1px solid var(--line)}.stack td{border:0;padding:3px 0}.stack td::before{content:attr(data-l);display:block;font-weight:600;font-size:13px;color:var(--soft)}}
@media(prefers-reduced-motion:no-preference){.tabcard,.shot img{transition:transform .2s}.tabcard:hover{transform:translateY(-2px)}}
"""


def page():
    names = {"start": "Overview", "select": "Select", "trouble": "Troubleshooting"}
    links = "".join(f'<a href="#{s["id"]}">{e(names.get(s["id"], s["title"].split(":")[0]))}</a>' for s in SECTIONS)
    body = []
    for s in SECTIONS:
        blocks = "".join(block_html(b) for b in s["blocks"])
        body.append(f'<section class="band" id="{s["id"]}"><div class="inner"><h2>{e(s["title"])}</h2>'
                    f'<p class="lead">{e(s["lead"])}</p>{blocks}</div></section>')
    return f"""<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{TITLE}</title>
<meta name="claude:search" content="An illustrated how-to guide for Safe Haven's World Tools in the Unity Editor. Numbered screenshots with keyed legends walk through placing props, selecting, drawing rivers, paths, cliffs and groves, painting the ground, water, sky and making a scene playable. A field-guide style manual with a quick start, keys and troubleshooting.">
<link rel="preconnect" href="https://fonts.googleapis.com"><link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Cinzel:wght@700&family=Fira+Sans:wght@400;600;700&display=swap" rel="stylesheet">
<style>{CSS}</style></head><body>
<header class="hero">{img("hero", "A valley built with World Tools: a river from a cliff, a path fording it, a grove", "")}
<div class="herotext"><h1>{TITLE}</h1><p>Build Safe Haven's worlds in the Scene view, step by step.</p></div></header>
<nav aria-label="Sections"><div class="scroll">{links}</div></nav>
<section class="band"><div class="inner"><p class="intro">{e(INTRO)}</p></div></section>
{"".join(body)}
<footer><div class="inner">Captured in Unity 6 from the Safe Haven project, December 2026. Each tab's ? button in World Tools opens its section here. Rebuild with Docs/WorldToolsGuide/build_guide.py.</div></footer>
</body></html>
"""

# ------------------------------------------------------------------------------------------------- markdown


def markdown():
    out = [f"# {TITLE}", "", INTRO, "", "![A valley built with World Tools](images/hero.webp)", ""]
    for s in SECTIONS:
        out += [f'<a id="{s["id"]}"></a>', f'## {s["title"]}', "", s["lead"], ""]
        for b in s["blocks"]:
            kind = b[0]
            if kind == "tabs":
                out += ["| Tab | For |", "|---|---|"] + [f"| [{n}](#{sid}) | {t} |" for sid, n, _, t in b[1]] + [""]
            elif kind in ("plate", "hero"):
                _, image, alt, items, *rest = b
                out += [f"![{alt}](images/{image}.webp)", ""]
                out += [f"{i}. {t}" for i, t in enumerate(items or [], 1)]
                if rest and rest[0]:
                    out += ["", f"*{rest[0]}*"]
                out.append("")
            elif kind == "steps":
                for i, (title, text, image) in enumerate(b[1], 1):
                    out += [f"### {i}. {title}", "", text, ""]
                    if image:
                        out += [f"![{title}](images/{image}.webp)", ""]
            elif kind == "keys":
                out += ["| Keys while placing | Does |", "|---|---|"] + [f"| `{k}` | {v} |" for k, v in b[1]] + [""]
            elif kind == "table":
                out += ["| " + " | ".join(b[1]) + " |", "|" + "---|" * len(b[1])] + ["| " + " | ".join(r) + " |" for r in b[2]] + [""]
            elif kind == "text":
                out += [b[1], ""]
            elif kind == "subhead":
                out += [f'<a id="{b[1]}"></a>', f"### {b[2]}", ""]
            elif kind == "pair":
                out += [f"![{b[2]}](images/{b[1]}.webp)", "", f"*{b[2]}*", ""]
    return "\n".join(out)


if __name__ == "__main__":
    with open(os.path.join(HERE, "index.html"), "w", encoding="utf-8", newline="\n") as f:
        f.write(page())
    with open(os.path.join(HERE, "README.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write(markdown())
    # One tiny page per section, which World Tools' "?" opens: Windows drops a "#section" from a file URL it hands to the
    # browser, so each page sends the browser to its section itself.
    os.makedirs(os.path.join(HERE, "go"), exist_ok=True)
    for s in SECTIONS:
        target = f"../index.html#{s['id']}"
        with open(os.path.join(HERE, "go", s["id"] + ".html"), "w", encoding="utf-8", newline="\n") as f:
            f.write(f'<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>{e(s["title"])}</title>\n'
                    f'<meta http-equiv="refresh" content="0; url={target}"></head>\n'
                    f'<body><script>location.replace("{target}")</script><a href="{target}">{e(s["title"])}</a></body></html>\n')
    print("wrote index.html, README.md and go/*.html")
