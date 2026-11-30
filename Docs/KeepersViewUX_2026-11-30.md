# The Keeper's view: hover, select, command

Research date: 2026-11-30. This is a research and design document only: no code, data, scenes or prefabs were changed. The
code was read at `test` cb9072549.

The user asked (translated):

> "Improvements on the Keeper's view: Hovering over an object should display a small window that says what it is. Clicking a
> command button over for example will prompt a harvest command on a resource node or other relatable command to that object.
> Look at how other colony sim games handle input, commands and UI. Implement the best of their design and UI to this game.
> Research what we are missing and add it to Safe Haven. We should be able to control most of the game's functionality through
> the Keeper's view."

This document builds on two earlier studies:
- [ColonyModeResearch_2026-11-21](ColonyModeResearch_2026-11-21.md) asked whether to build the view, and with which camera, keys
  and pad.
- [KeepersViewResearch_2026-11-30](KeepersViewResearch_2026-11-30.md) looked at the management loop: readouts, rules,
  readiness, flows, overlays, customs and the log. All of that is built.

This one is about **input and interaction**: what the pointer tells you, and what you can do to the thing under it.

**Three rules hold throughout:**
- **Light management** (the user, 2026-11-30). Defaults run the Haven. Every command here is optional. Fewer clicks is the goal,
  not more knobs. RimWorld is too heavy.
- **No text walls.** Pictures with names, the words on hover. The card is icons and chips, and the sentences sit in their tooltips.
- **Residents work like the player.** Nothing teleports. A "collect" from afar means someone walks over and carries it.

---

## 0. Summary

**The short answer.** Our view can do a lot, but almost all of it starts from the **command bar** (a global tool mode, then a
click). Other colony sims start from **the thing**:
1. point at it, and learn what it is and how it is;
2. click it, and see the commands that fit it;
3. right-click it, and the obvious command is done.

Only people and buildings can be pointed at today. Trees, rocks, plants, chests, horses, carts, rings, marks and posts can't be
pointed at at all.

**The top 8 steps, in order. All are musts for the user's request:**
1. **The hover card** (M). Anything under the pointer gets a picture, a name, what it is, and 1-3 state chips, plus a hint of
   its right-click.
2. **Everything is a target** (M). Trees, rocks, wild plants, chests, horses, carts, boundary stones, and our own rings, marks
   and posts can all be hovered and selected.
3. **The selection card with context commands** (L). A click selects instead of opening a window. A small card beside the thing
   shows its commands as icon buttons: fell, quarry, repair, upgrade, priority, assign a worker, move, take down and the others.
   Enter or "Open" brings up the full window.
4. **Right-click does the obvious thing** (S). With nobody selected, a tree is marked to fell, a hurt building is repaired and a
   ring is removed. With a person selected, a right-click gives them an order, and Shift queues it. Holding the right button still
   turns the camera.
5. **Drag-box designations** (M). Drag with Fell or Quarry to lay a rectangular ring. Drag with Mark to mark every tree or rock
   in the box. Shift-drag removes. A new Clear Area tool removes rings, marks and posts in the box.
6. **Assign from the building** (S-M). A workplace's card has a worker slot. Click it, and pick from the portraits of those who
   can do the job, best first.
7. **Bring it in, water it** (M). Ready gear at a station and a dry field get commands. A resident walks over and does the job
   by the player's own steps.
8. **The pad's context radial** (S-M). Tap RT for the default command. Hold RT for a radial of the thing's commands, as in
   Frostpunk 2. Hold LT to drag a box.

Optional steps (9-15) are in Part 4. Part 5 lists what we deliberately leave out.

---

## Part 1: What the best games do

### 1.1 Game by game

| Game | Hover | Selection | Context commands | Designations | Work and priority | Info and alerts | Pad |
|---|---|---|---|---|---|---|---|
| **RimWorld** | When nothing is selected, the cell under the cursor is described bottom-left: things, floor, roof, light | Click; drag a box; a second click on a stack picks the next thing; double-click picks all of a kind on screen | **Gizmos**: a row of command buttons for the selected thing (draft, forbid, prioritise). **Right-click float menu** with a pawn selected lists what they can do with the target, and Shift queues | The Orders menu: chop, harvest, mine, cancel, deconstruct, each by drag-box | The Work tab: a per-pawn grid with 1-4 priorities | Inspect pane bottom-left; alert stack on the right with counts; letters | Console edition rebuilt for pads: "never more than three button presses" from any screen |
| **Manor Lords** | Short tooltips on buildings and resources | Click; units are RTS-style | The building panel: +/- families (also keys E and Q), tabs, pause | Areas are drawn as plots and zones | Families per building; leaving one or two families free keeps building going | Panels per building | none |
| **Frostpunk 2** | A district or building shows a tooltip | Click | **Quick radial (RT)**: depends on what is under the reticle (frostbreak, district menu, hubs) | Districts are painted | none | Many crisis notifications; reviewers found them hard to read in a crisis, and the UI was reworked before launch | **LT command radial, RT context radial; both pause.** D-pad for time; X for the city overview |
| **Gord** | Thin | Settlers are picked from a column down the right | Select a settler, then click a target | Few | Settlers moved between roles **by hand, constantly** | Weak | none |
| **Banished** | Tooltips on the toolbar | Click a building | The building window: workers, limits | **Harvest/remove tools by drag-box** (trees, rocks, everything) from the bottom-right group | Professions set as counts at the Town Hall | Town Hall statistics | The dev's next game rebuilt its UI for pads: focusable rows, one layout for both devices |
| **Going Medieval** | Tooltips | Click; drag-box | Select a settler, right-click a target to **prioritise** it (as RimWorld) | Chop H, Harvest B, Mine N, Mark M (hunt), and a Cancel tool, all by drag | Per-settler job priorities | Alerts; rally points and a bell for danger | none |
| **Timberborn** | The name and status icons over buildings ("no workers", "lacks goods") | Click opens the entity panel | The entity panel: pause, priority, workers, delete | Tree-cutting area, planting area and demolish tools by drag; keys G, F, T, X | Builder and hauler priorities per site | Status icons in the world | none |
| **Against the Storm** | Tooltips on species and specialisation icons | Click | The building panel: **worker slots**. Click an empty slot, then pick a species from a radial; fit is shown by icons | Woodcutters' glades | Recipe limits and pausing per building | Orders, alerts | Later, partial |
| **Farthest Frontier** | Tooltips | Click | The building panel: +/- workers, pause | **Harvest tool H, drag-box, with filter checkboxes** (trees, stone, clay). **Shift-drag unmarks.** A separate Clear tool C removes from the world | Workers per building | Alerts | none |
| **Oxygen Not Included** | **The hover card**: everything in the cell with its status lines, the canonical example | Click; the selected thing shows "Errands" | The side panel's buttons; Copy Building B | Dig G, Cancel C, Deconstruct X, Prioritise P, Harvest Y, by drag with **filters**. The tools carry a 1-9 priority | 1-9 priorities: **"priority creep"** is a known failure | Overlays on F1-F11 | none |
| **Songs of Syx** | Very detailed hover info | Click | Panels | Drag tools | Rooms and jobs in panels | **"Cluttered, overloaded UI"** is the top complaint | none |
| **Kingdoms and Castles** | Light tooltips | Click | A small building panel: open or close it, destroy | Few | Simple job toggles per kind (players asked for more) | Light | Xbox and Switch versions |
| **Medieval Dynasty** | none (first person) | none | **The management menu: assign a villager to a building, or a building to a villager, from either tab**; set what they produce | none | Which material each worker makes | Menus | Full pad |

### 1.2 What players praise
- **One right-click does the obvious thing** (RimWorld's float menu, Going Medieval's prioritise). It is the fastest verb in the
  genre.
- **Drag-box designations with filters, and Shift to undo** (Farthest Frontier, Banished, ONI). Marking 30 trees is one drag.
- **A hover card that says how a thing is, not only what it is** (ONI). With status icons in the world (Timberborn), problems are
  seen without clicking.
- **Assigning from the building** (Against the Storm's worker slots, Manor Lords' +/-, Medieval Dynasty's two tabs).
- **Context radials on a pad** (Frostpunk 2). They are short, depend on what is under the reticle, and pause the game.

### 1.3 What players complain about
- **Constant hand-switching of roles** (Gord), and **fiddly settler control** (Gord, the reviews).
- **Too many priority levels** (ONI's priority creep). We keep three, which matches the earlier research.
- **Clutter and info overload** (Songs of Syx), and **unreadable crisis notifications** (Frostpunk 2 before its rework).
- **No mass unmark, and nothing shows what is already marked** (Farthest Frontier forum threads). **No range shown while
  marking, and no demolishing of a single plant from its window** (Timberborn feature requests).
- **Pads as an afterthought** (Frostpunk 2's console input lag, RimWorld's "awkward but works").

---

## Part 2: What our Keeper's view already has

| Area | What exists | Where |
|---|---|---|
| Hover | A tag beside the pointer: a portrait or building icon, the name (with a wish), **one fact** (job and why, scaffold %, station state, house and its people, an empty house). Refreshed 4 times a second | `KeeperHud.Point/FillTag`, `TitleOf`, `FactOf`, `NameOf` |
| Hover tips on the HUD | `KeeperTip`, a gold card sized to its words, for commands, stores, alerts, people and chips | `KeeperTip` |
| Picking | **Only** residents, buildings and the portal. The pointer's ray goes through triggers and stops at the ground; on a pad the screen's middle snaps within a radius. Outlines on the hovered and picked things | `KeeperPicker.Owner` |
| Click | A person opens their window; a station opens its window from afar; the portal opens its window; a scaffold or plan **only posts a message**; any other building opens the upgrade window | `KeeperView.Pick` |
| Command bar | **Work:** Fell 1, Quarry 2, Mark 3, Clear. **People:** Order O, Priority P. **Defence:** Post 4, Horn 5, Clear. **Views:** Ready Tab, Overlay V, Log L. **Haven:** Build G, Repair, Move R, Take down X/Del, Haven, Back. They grey with the reason, light while under way and show counts | `KeeperHud.Commands`, `KeeperCommandBar` |
| Tool modes | Ring (the wheel sizes it, a click lays it), mark (a click on the ground, nearest target), order (a click on the target; Shift queues up to `MostOrders`), priority (a click walks Normal, High, Low), post. A right-button press cancels a mode | `KeeperView.ReadInput` |
| Verbs on the selection | Move, Take down and Repair act on the picked building, else start a pick. Order acts on the picked person | `MoveBuilding`, `TakeDownBuilding`, `RepairPick` |
| On the ground | Rings, marks, order roads, posts, breach lanes; chips over buildings (Dry, N ready, Stalled, Full, priority), land chips, the scene chip | `KeeperRings`, `KeeperHud.ShowMarks` |
| Info | Stores with +N/day, alerts merged by kind (click to fly), the people column (click to follow), Ready card, overlays, customs, log | `KeeperStores`, `KeeperAlerts`, `KeeperPeople`, … |
| Camera | Pan WASD/arrows/LS, turn Q/E/RMB-drag/RS, zoom by the wheel or RS, drag with MMB, Find me Space/Y, Follow F/X | `KeeperCameraRig`, Keeper map |
| Pad | A selects, the d-pad walks the bar (left/right) and the people (up/down), the bumpers step through alerts, B goes back | `KeeperView.ReadInput` |
| Shared building verbs | `MenuAction` (label, detail, enabled, icon, status, host-only) already built for repair, upgrade, modules, take down and horses | `Construction.AddActions/RepairAction`, `BuildingDemolition`, `Horse` |

Keys already used inside the view: the Keeper map plus the kept window keys (B, I, K, C, G, N, J, T, H, M). Free keys are
**U, Y, Z, 6-0, Enter, Backspace, F2-F4 and F7-F12**. On the pad, **LT, RT and the stick clicks** are free while nothing is being
placed.

---

## Part 3: Gap list

Measured against "control most of the game's functionality through the Keeper's view". **Bold** gaps are ones the user named.

### 3.1 Hover and selection
- **Hover says what, rarely how.** One line of fact. There is no health or progress bar, no stock, no "who works here", no
  priority as a chip, and no hint of what a click or right-click does.
- **Most things can't be hovered at all:** trees (painted, grove or placed), rocks, wild plants, chests, horses, carts, lootable
  bodies, boundary stones (only a chip), and our own rings, marks and posts.
- **A click opens a big window at once.** There is no in-between selected state with commands, so the view is hidden behind a
  window for every look.
- Stacked things can't be cycled (a person in a yard is always picked over the building). There is no double-click and no Esc
  to deselect.

### 3.2 Commands on a thing
- **No context commands.** Every verb is a global mode on the bar. To fell one tree you press Mark, then click near it.
- **No right-click default action.** The right button only turns the camera and cancels.
- A single ring, mark or post can't be removed. Only "Clear the rings" and "Clear the posts" exist, and they remove all.
- **A worker can't be assigned from the building.** It works only person → Order → workplace, or through the Work Grid in the
  Haven window.
- A builder can't be sent to a chosen scaffold or repair from the scaffold. It works only from the person.
- **Collect** has no command. Gear waits at the station until someone visits in person, because collecting into the bag would be a
  teleport.
- A dry field can't be ordered watered. The Farmer does it on their own schedule.
- Upgrade is only inside the upgrade window. Repair has no key.
- There is no "build another of this".
- Wild plants (berries, herbs, mushrooms) can't be gathered by anyone: no job gathers them.

### 3.3 Designations
- **No drag-box.** Rings are circles sized with the wheel, and marks are one click each (12 at most).
- Nothing removes marks over an area.
- No filter: Mark takes the nearest tree or rock, whichever is closer.

### 3.4 Pad
- There is no context menu on a pad. The d-pad bar is the only way to give commands, and it is far from the reticle.
- There is no way to draw a box on a pad.

### 3.5 Functionality still outside the view (most are fine where they are)
| Function | In the view? | Verdict |
|---|---|---|
| Raids, ward, portal tier | Yes (portal from afar) | Done |
| Station queues | Yes (from afar) | Done |
| Jobs | Through orders, or the Haven window's grid | Step 6 adds it from the building |
| Upgrades, modules, repairs | Through a window, and Repair on the bar | Step 3 puts them on the card |
| Lands and parties | Chips; parties are in the Haven window | Optional: a context command on the stone opens its tab (step 14) |
| Request board, chests' contents | No | Optional: read-only on the hover card (step 14) |
| Horses, carts | No | Info and Follow on the card; the horse's own menu stays in person |
| Talking, quests, trading, hand-ins, opening a chest into the bag | No | **Stay in person** (story told in person; no teleports) |
| Time speed, rest until dawn | No | Out of scope (co-op real time); see the earlier research |

---

## Part 4: The build plan

Each step lists: what the player sees, the classes it touches, the input, its size, and whether it is a **MUST** or optional.

**One rule runs through every step: verbs act on the selection first.** A key or button acts on what is selected when it fits.
Otherwise it starts its tool mode, as Move and Take down already do. That keeps one key per verb and needs no new modes.

### Step 1. The hover card (MUST, M)

**What the player sees:**
- **At once:** what the tag shows now (picture, name, kind).
- **After resting about 0.35 s** (`KeeperViewSettings` › Hover Expand Seconds), the card grows by:
  - **up to 3 state chips**, each an icon with a short word that is red, gold or plain. Examples: "Stalled: Tin Ore", "64% built",
    "Hurt 40%", "Dry", "3 ready", "High priority", "In a ring", "Marked", "Claimed by Tor", "Logs ×6 · Hardwood", "Needs Tier II
    pick". A thin bar shows progress or health where it fits.
  - **a strip of tiny portraits** for who lives or works there, or who is coming (claimed, ordered).
  - **one hint line**, such as "Right-click: mark to fell · Click: commands". A pad shows its button glyphs instead.
- Moving quickly over things shows only the tag, so it never flickers. The card stays away from the pointer and is clamped off the
  people column and the bar.
- The chips' sentences come through `KeeperTip` when the chip itself is hovered on the selection card (step 3). The hover card
  stays at a glance.

**Classes:**
- `KeeperHud` (`Point`, `FillTag`, the tag box).
- A new plain-C# `KeeperInspect`. It turns a target into a `KeeperCardModel`: picture, name, kind, chips, bar, portraits, hint.
  `TitleOf`, `FactOf` and `Doing` move into it, so they can be tested without UI.
- The chips read only what already decides the work: `KeeperReadouts`, `Construction.Share/Hurt/IsRepairing`,
  `StationQueue`, `WorkRules`, `RingWork`, `HomeWishes`, `EmptyHouses`, `HavenHomes`.
- A new `KeeperCard` view, in the Hearthline kit (`HearthKit.Card`, chips as `KitMiniButton`-style plates). It sizes from what it
  holds, so text is never cut with "…".

**Input:**
- Mouse: hover.
- Pad: what is under the reticle, after the same rest.
- Keyboard: nothing new.

**Tests:** `KeeperHudTests` gains: every target kind gives a name and at least one chip; no chip is wider than the card; the
overlap audit runs with the card up.

### Step 2. Everything is a target (MUST, M)

**What the player sees:** the hover card and outline appear on:
- trees: a grove's live node, a painted tree's stand-in, or the painted tree found by ground lookup;
- rocks and boulders;
- wild plants;
- chests (fullness as a bar, and the top 4 kinds as icons);
- horses (name, bond, what it does);
- carts (who has it);
- lootable bodies at home;
- boundary stones;
- **our own rings, marks and posts**, which are hovered by their decal on the ground.

**Classes:**
- `KeeperPicker`:
  - a new `KeeperTarget` struct holding a `Component` (resident, building, portal, `ResourceNode`, `StashChest`, `Horse`,
    `Haulable`, `ILootSource`), **or** a `RingTarget` (a painted or grove tree, or a rock), **or** a `RingOrder`/post index, plus
    the ground point;
  - painted trees through `RingWork.NearestTarget` at the ground point, within a small reach that grows with zoom;
  - rings, marks and posts through `RingOrder.Contains` and the post list;
  - people before buildings, as now.
- `OutlineCopies` for components. A painted tree gets a ground ring in `KeeperRings` instead of an outline.
- `KeeperView.Pick`, `PickedPerson` and `PickedBuilding` read `KeeperTarget`.

**Input:** as step 1.

**Trap:** `Picked` is a `Component` today, and the command bar's `RepairPick` and `PickedBuilding` read it. Keep those properties
as they are and add `PickedTarget`.

### Step 3. The selection card and context commands (MUST, L)

**What the player sees:**
- **A left click selects** (outline plus card). It no longer opens a window.
- The **selection card** is pinned beside the thing on screen. It follows the thing while the camera moves, flips sides by screen
  half, and docks on the left above the bar when the thing leaves the screen.
- It holds the step 1 card, plus **a row of up to 6 command buttons**: an icon, a word under it, its key in the corner, grey with
  the reason on hover. These are the "command buttons over the object" the user asked for.
- The first button is the default (step 4), with a gold rim.
- **"Open"** (Enter, double-click, or a click on the picture) brings up the full window as a click does today. The resident's
  page, the station from afar, the upgrade window and the portal window are unchanged.
- Esc, or a click on empty ground, deselects.

**Commands by target** (★ = the default):

| Target | Commands |
|---|---|
| Grown tree | ★ Mark to fell (3) / Unmark · Send someone… (O; portraits of the fellers, idle first) · Ring here (1) |
| Sapling | Info only ("grows in 2 days") |
| Rock a mason can break | ★ Mark to quarry (3) / Unmark · Send someone… · Quarry ring here (2). Too hard: greyed, "Needs a Tier II pick: only you" |
| Wild plant | Info. ★ Mark to gather, if step 11 is built |
| Resident | ★ Follow (F) · Order… (O) · Their page (Enter) · Their kit · Pause/Resume work · Job… (portraits of workplaces with room) |
| Workplace (station) | ★ Open (Enter) · **Worker slot** (step 6) · Priority (P) · Repair (Y) · Upgrade (U) · Bring it in (step 7, when gear waits) · Move (R) · Take down (X) · Build another (Z, step 10) |
| Field (Farm Plot) | ★ Open · Water it (step 7, when dry) · Worker slot · Priority · Move · Take down |
| Scaffold, or a repair under way | ★ Priority (P) · Send a builder… (portraits of builders) · Take down/Cancel (X; refund as now) |
| Plan | The missing materials as icons with counts · Priority · Cancel (X) |
| Hurt building | ★ Repair (Y; the cost as chips, from `Construction.RepairAction`) |
| House | ★ Open (upgrade window) · its people (click a face to select them) · Upgrade (U) · Move · Take down |
| Portal | ★ Plan a raid (Enter) · Ready (Tab) · Repair all (Y; `BuildingRepairs.OrderAll`) |
| Chest | Contents as icons (read-only) · "In the Haven's stores" opens the Haven window's Stores tab |
| Horse | ★ Follow · its name, bond and work. The menu stays in person |
| Cart | Who has it · Follow |
| Ring | ★ Remove (Del/X) · Priority (P) · "N trees left" |
| Mark | ★ Remove · "Claimed by Tor" |
| Post | ★ Remove · "Nth post, faces the east" |
| Boundary stone | The land's words (`LandWords`) · Send a party… (opens Lands at that land; step 14) |

**Classes:**
- A new `KeeperActions`. It has one provider per target kind (plain C#) and returns `KeeperAction`s: icon, word, title,
  why-not, key, `IsDefault`, run.
  - Building verbs wrap the existing `MenuAction`s (`Construction.RepairAction`, the upgrade from `AddActions`,
    `BuildingDemolition`), so the costs, words and co-op refusals (`HostOnly`, `HavenVisit`) stay in one place.
- `KeeperView` gains `Select`, `Deselect` and `OpenSelected`. `Pick` becomes `OpenSelected`.
- The keys move onto the selection: `Shortcuts()` asks `KeeperActions` for the selected target first.
- `KeeperHud` owns the `KeeperCard`, as it does `KeeperTip`.
- `KeeperCommandBar` stays as the global tool bar, unchanged. Its Repair, Move and Take down still act on the selection.
- New Keeper actions (rebindable, `InputRebinds.CanMeet`): `Keeper/Open` (Enter), `Keeper/Upgrade` (U), `Keeper/Repair` (Y).
- `KeeperViewSettings` gains Card Commands Max (6).

**Input:**
- Mouse: click to select; click a button; double-click or Enter to open.
- Keyboard: the keys in the table act on the selection.
- Pad: A selects and opens the card, A again opens. The buttons are given through the radial (step 8); the d-pad still walks
  the bar.

**Trap:** this changes "click opens the window" to "click selects". The Keeper's Eye quest's Picked event fires on select, as now.
The tutorial's words must be checked. Double-click keeps the old one-step path.

**Tests:** a new `KeeperActionsTests`:
- each target kind has its default;
- a visitor gets greyed verbs with a reason;
- "Unmark" appears only on a marked target;
- Repair only when `CanOrderRepair`;
- no action ever moves items without a carrier (one test per command that touches items).

### Step 4. Right-click does the obvious thing (MUST, S)

**What the player sees:**
- **A tap of the right button** (under 0.25 s and under 8 px of movement) gives the hovered thing's ★ command. A small
  confirmation pops off it ("Marked", "Repair ordered").
- **Holding and dragging still turns the camera**, as now.
- **With a person selected, a right-click is an order** (RimWorld, Going Medieval): a tree or rock to take, a scaffold or repair to
  hammer, or a workplace whose job becomes theirs. **Shift queues it**, reusing `GiveOrder` and the Shift queue exactly.
- In a tool mode, a right tap still cancels the mode, as now.

**Classes:**
- `KeeperView.ReadInput`: tap versus hold on `GameInput.CameraOrbit`. The turn starts only past the threshold.
- `KeeperActions.Default`.
- `GiveOrder(target, person, life, queued)`, unchanged.
- `KeeperViewSettings`: Context Tap Seconds and Context Tap Pixels.

**Input:**
- Mouse: RMB tap.
- Keyboard: none (the keys are in step 3).
- Pad: an RT tap (step 8).

**Why:** this is the single largest click saver. One right-click replaces "3, click, 3". It is light management in practice.

### Step 5. Drag-box designations (MUST, M)

**What the player sees:**
- **Fell (1) or Quarry (2), then drag.** A rectangle on the ground becomes a **rectangular ring**, worked exactly as a ring is (after
  the bench, with priority, regrowth, saplings and the away work). A click without a drag still lays a round ring, sized with the
  wheel.
- **Mark (3), then drag.** Every tree (with Fell's filter) or rock (with Quarry's) in the box is marked, up to Most Marks. Marks
  are urgent, so their cap stays.
  - In Mark mode, the filter is three clickable icons on the mode's hint line: trees, rocks or both. There is no key for it,
    because Tab is Ready and the number keys are the tools.
- **Shift plus drag in any of these** removes marks, or the rings whose centres fall in the box (Farthest Frontier).
- **A new Clear Area tool (6, the bar's Work group, icon Cross):** drag to remove rings, marks and posts in the box. A click
  removes the one under the pointer.
- While dragging, the box shows a live count ("14 trees · 3 marked already · 2 too hard") and the fellers' reach, as Timberborn
  players asked for.
- Already-marked things show their mark ring whenever any Work tool is active, so it is clear what is marked (a Farthest Frontier
  request).

**Classes:**
- `RingOrder` gains a shape: a circle, or a box with half-size and yaw. `Contains` and `StandingSeen` are the one test to change.
- `RingSaveData` gains a shape, width and yaw (old saves read as circles).
- `RingWork` claims (`NextTarget`, `Claim`) already go through `Contains`.
- `KeeperRings` draws a box.
- `KeeperView` gains a `BoxDrag` (press, drag and release on `KeeperSelect` in the ring, mark and clear modes).
- The Shift check reuses `Keeper/Queue`.
- New action `Keeper/ClearArea` (6).
- Rule: "rings of a kind never overlap" becomes a rectangle-versus-circle test.

**Input:**
- Mouse: LMB drag; Shift-drag removes.
- Keyboard: 1, 2, 3 and 6.
- Pad: hold LT at the reticle, pan with LS to stretch the box, release to apply. To remove, pick Clear Area from the bar or the
  radial and draw the same way. The bumpers stay on the alerts.

**Size and risk:** M. The save change is small. Away work reads `StandingSeen` and needs no change. Test it:
`RingWorkTests` gains box containment, the save round trip, and a box not overlapping a circle.

### Step 6. Assign from the building (MUST, S-M)

**What the player sees:** a workplace's card has a **worker slot**:
- the worker's portrait, or an empty frame with a plus;
- a click opens a small strip of portraits: those this job is open to (`JobsOpenTo`);
- the strip is sorted with passion (heart) and talent rank first, then idle people, then the rest;
- the hover says what they do now ("Tor, Journeyman Mason, quarrying");
- a click gives the job (`ResidentNpc.GiveJob`), the same as Order and a workplace today;
- "Free the slot" puts the worker back to no job.

The same strip is used for **"Send someone…"** on a tree, rock, scaffold or repair (`OrderToTake`, `OrderToBuild`).

**Classes:**
- A new `KeeperPortraitStrip` (kit picture cards, as `KeeperPeople`'s rows).
- `KeeperActions`.
- `ResidentNpc.GiveJob`.
- `ResidentLife.OrderToTake/OrderToBuild`.

**Input:**
- Mouse: click.
- Keyboard: Enter on the slot, the arrow keys in the strip.
- Pad: a slot in the radial opens the strip; LS or the d-pad picks, A gives.

**Why:** Medieval Dynasty and Against the Storm both offer assignment both ways. Gord's failure was having only one way, and that
way going through the settler.

### Step 7. Bring it in, water it (MUST, M)

**What the player sees:**
- **Bring it in** on a station holding finished gear. Its worker, or the nearest idle resident who can carry it:
  1. walks over;
  2. picks it up;
  3. carries it to the nearest chest, where it goes in on arrival.
  - Quality is rolled as it would be on collection.
  - The chip says "Bringing in: Tor".
- **Water it** on a dry field. The Farmer goes now (`Trip.ToWater`), as an order before their bench.

Nothing moves without a body: this is the user's rule.

**Classes:**
- `WorkerProduction.TakeBack` / `ResidentLife` load and `PutLoadAway` for carrying.
- A new order kind `bring|stationId` on `ResidentRecord.Orders` (saved like `build|id`).
- `ResidentLife.Decide` (an order comes before the bench, as now).
- `StationCrafting`'s collect, which rolls quality, split so a chest can take it.
- `Fields` and `ResidentLife.Trip.ToWater`.

**Input:**
- Mouse: a card button; it is the ★ default when gear waits.
- Keyboard: Enter on the card, or a right-click.
- Pad: in the radial.

**Trap:** gear rolled into a chest must keep `ItemStack` quality and durability. Write a test that the stack's quality equals a
bag collection's.

### Step 8. The pad's context radial (MUST, S-M)

**What the player sees:**
- **A tap of RT** gives the ★ command on what the reticle holds. With a person selected, it gives the order, as a right-click
  does.
- **Holding RT** opens a radial of the target's commands. RS picks; releasing RT gives the command (Frostpunk 2's quick radial).
  - The words sit in the middle, the icons round it, and the greyed reasons in the middle when one is pointed at.
  - It does not pause: Haven time is shared in co-op. The radial is fast, and nothing at home is urgent.
- **Holding LT** draws a box (step 5).
- The reticle hint shows the glyphs ("RT Mark · hold RT More").

**Classes:**
- `CommandWheel` (reuse its radial drawing and stick-pick; a new "Keeper" wheel).
- New actions `Keeper/Context` (RT, plus the RMB tap from step 4) and `Keeper/Box` (LT).
- `KeeperView.ReadInput` (skipped while placing, since the Build map owns the triggers then).
- `KeeperViewTests` for the bindings.

**Input:** pad only. The keyboard and mouse stay as they are.

### Step 9. Selection niceties (optional, S)
- A click again on the same spot cycles to the next thing under the pointer (RimWorld), so a building can be picked over a person
  standing in its yard.
- Double-clicking a person follows them; double-clicking a building opens it.
- Esc deselects before it closes the view (BackHandlers order).
- Classes: `KeeperPicker` (keep the sorted hits and step through them), `KeeperView.OnBack`.

### Step 10. Build another (optional, S)
- "Build another" (Z) on a building's card opens placement of the same definition, at the same tier 1 cost (ONI's Copy Building).
- Classes: `BuildPlacer` (begin a placement from a `BuildingDefinition`), `KeeperActions`, `Keeper/Copy`.

### Step 11. Gather marks for wild plants (optional, M)
- Mark (3) on berries, herbs and mushrooms. The Farmer (or the Cook, in idle hours) walks there, gathers with **the player's
  gather gesture**, and carries the yield to a chest.
- No job gathers today, so this adds work to people who already have some. Ask the user first: it could also be a new job.
- Classes: `RingKind.Gather`, `RingWork` (plant nodes via `ResourceNode.Active`, `GatherBy`), `ResidentLife`, and
  `WorkerSettings` › Gatherers.

### Step 12. Several people at once (optional, M; heavier)
- Shift-click portraits or people to select several. A right-click on a ring or scaffold sends each one (each gets its own
  `OrderToTake` or `OrderToBuild`).
- Useful for a big build or a corruption night. It is a step toward RTS control, so it is optional under the light rule.
- Classes: `KeeperPicker` (a list), `KeeperView.GiveOrder` (a loop), the people column's selection look.

### Step 13. Camera comforts (optional, S)
- Bookmarks: Ctrl+F2-F4 sets one, F2-F4 flies there (ONI uses Ctrl/Shift with the numbers; ours are taken by the tools).
- Zoom toward the pointer.
- Edge pan, off by default (an option).
- Classes: `KeeperCameraRig`, `KeeperViewSettings`, the Options page.

### Step 14. Read-only places on the card (optional, S)
- **Request board:** its open asks as item icons with counts. A hand-in stays in person.
- **Chest:** its contents.
- **Boundary stone:** "Send a party…" opens the Haven window's Lands tab at that land.
- Classes: `KeeperInspect`, `HavenRequestBoard`, `HavenWindow` (open at a tab and land).

### Step 15. Idle and stalled marks in the world (optional, S)
- A small hourglass or cross over an idle or stalled person's head, only while an overlay "People" is on. This follows
  Timberborn's status icons, and the readouts already exist (`KeeperReadouts.PersonWhy`).
- Classes: `KeeperOverlay` (a new mode), `KeeperHud` marks.

### Order and sizes

| # | Step | Must | Size |
|---|---|---|---|
| 1 | Hover card | Must | M |
| 2 | Everything is a target | Must | M |
| 3 | Selection card and context commands | Must | L |
| 4 | Right-click default | Must | S |
| 5 | Drag-box designations, Clear Area | Must | M |
| 6 | Assign from the building, Send someone | Must | S-M |
| 7 | Bring it in, Water it | Must | M |
| 8 | Pad context radial and box | Must | S-M |
| 9 | Click cycling, double-click, Esc | Optional | S |
| 10 | Build another | Optional | S |
| 11 | Gather marks (plants) | Optional (ask) | M |
| 12 | Several people at once | Optional (heavier) | M |
| 13 | Camera bookmarks, zoom to pointer, edge pan | Optional | S |
| 14 | Request board, chest, stone on the card | Optional | S |
| 15 | People overlay (idle/stalled over heads) | Optional | S |

Steps 1-2 lay the base: the target model and the inspect model. Steps 3-4 are the user's core ask. Steps 5-8 make it fast, and
make it work on the pad. After steps 1-4, check the Keeper's Eye quest and the tutorial texts.

---

## Part 5: Deliberately not

- **A per-person work grid, or 1-9 priorities.** RimWorld and ONI's priority creep; the light rule.
- **Time speed and pause controls.** The Haven runs in shared real time in co-op. The raid is the time skip.
- **Talking, quests, trading, hand-ins or opening a chest into the bag from afar.** Story is told in person, and nothing
  teleports.
- **Steering the player's own character from the view.** This was cut on 2026-11-21.
- **A "go stand here" move order for residents.** It adds nothing at home that posts and orders don't already cover.
- **Popups for every event.** Alerts stay merged by kind (Frostpunk 2's lesson).

---

## Sources

- RimWorld: [User interface](https://rimworldwiki.com/wiki/User_interface),
  [Drafting (right-click orders, Shift queue)](https://rimworldwiki.com/wiki/Drafting),
  [FloatMenuOptionProvider (context menu by target)](https://rimworldwiki.com/wiki/Modding_Tutorials/Code_FloatMenuOptionProvider),
  [Console Edition review, DualShockers](https://www.dualshockers.com/rimworld-console-edition-review-ps4-xbox-one/),
  [Windows Central review](https://www.windowscentral.com/gaming/xbox/rimworld-for-xbox-review-a-masterful-port-that-takes-its-place-in-the-stars-among-xboxs-best-games)
- Manor Lords: [Assigning families](https://gamerguides.com/manor-lords/guide/basics/overview/assigning-families),
  [Family (wiki)](https://hoodedhorse.com/wiki/Manor_Lords/Family)
- Frostpunk 2: [Adapting Frostpunk 2 to a gamepad (Xbox Wire, 2025)](https://news.xbox.com/en-us/2025/09/18/adapting-frostpunk-2s-depth-to-a-gamepad/),
  [UI improvements (PCGamesN)](https://www.pcgamesn.com/frostpunk-2/ui-improvements),
  [Notifications (PC Gamer)](https://pcgamer.com/games/city-builder/theres-two-types-of-news-in-frostpunk-2-bad-news-and-good-news-that-you-slowly-realize-is-actually-bad-news),
  [Review (GameWatcher)](https://www.gamewatcher.com/frostpunk-2/review)
- Gord: [AltChar review](https://www.altchar.com/reviews/gord-review-great-ideas-poor-execution-aqtVP3e2lCUJ),
  [GamesRadar review](https://gamesradar.com/gord-review), [Robots Over Dinosaurs review](https://robotsoverdinosaurs.net/?p=2316)
- Banished: [Harvesting trees (wiki)](https://banished.gamepedia.com/Harvesting_trees?oldid=2644),
  [Interface (GamePressure)](https://www.gamepressure.com/banished/interface/z06082),
  [Shining Rock: UI redo, controllers](https://shiningrocksoftware.com/2021-11-17-ui-redo-part-5-controllers/)
- Going Medieval: [Jobs guide](https://dev.gamebanshee.com/going-medieval/guides/jobs-going-medieval),
  [Keyboard controls](https://www.magicgameworld.com/going-medieval-pc-keyboard-controls-and-shortcuts/)
- Timberborn: [User interface (wiki)](https://timberborn.wiki.gg/wiki/User_Interface),
  [Request: demolish a single plant from its window](https://timberborn.featureupvote.com/suggestions/326512/demolish-individual-resource-delete-plant-from-its-window),
  [Request: show work ranges while marking](https://timberborn.featureupvote.com/suggestions/217093/comment/432743),
  [Tool shortcuts](https://thunderstore.io/c/timberborn/p/Zallek/ToolShortcuts/)
- Against the Storm: [Building (wiki: worker slots, species radial)](https://hoodedhorse.com/wiki/Against_the_Storm/Building),
  [Specialization](https://wiki.hoodedhorse.com/Against_the_Storm/Specialization)
- Farthest Frontier: [Basics](https://www.farthestfrontier.com/about/basics),
  [No mass unselect (forum)](https://forums.crateentertainment.com/t/v0-9-3p4-no-way-to-mass-unselect-resources-for-harvesting/137873),
  [Show what is already marked (forum)](https://forums.crateentertainment.com/t/show-resources-that-are-already-selected-for-harvest-when-a-single-resource-is-selected/119867),
  [Cancel harvesting (Shift-drag)](https://itemlevel.net/farthest-frontier-how-to-cancel-harvesting-trees-and-stones/)
- Oxygen Not Included: [Controls (wiki)](https://oxygennotincluded.wiki.gg/wiki/Controls),
  [Priority overlay](https://oxygennotincluded.wiki.gg/wiki/Priority_Overlay),
  [Usability feedback (Klei forums)](https://forums.kleientertainment.com/forums/topic/80753-usability-feedback/)
- Songs of Syx: [Review summary (aggregated)](https://vaporlens.app/app/1162750/songs_of_syx),
  [PC controls](https://magicgameworld.com/pc-controls-for-songs-of-syx)
- Kingdoms and Castles: [Job priority request (Steam)](https://steamcommunity.com/app/569480/discussions/0/1480982971160033489).
  Few sources were found, so its row in 1.1 is thin and partly from general knowledge.
- Medieval Dynasty: [Jobs guide (assign both ways)](https://www.gfinityesports.com/medieval-dynasty/medieval-dynasty-jobs-guide-how-to-assign-roles-to-villagers-and-make-workers/),
  [PC Gamer review](https://www.pcgamer.com/medieval-dynasty-review/)

Where a source was thin (the Manor Lords tooltips, Kingdoms and Castles, Against the Storm on a pad), the table says less rather
than guess. Hover delays are not documented by any of these games. The 0.35 s here is a starting value to tune in play.
