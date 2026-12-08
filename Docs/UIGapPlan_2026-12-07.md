# UI gaps and redesigns (2026-12-07)

The user: "don't just look for small tweaks, also add to ui or redesign parts if there are better ways to show data or
interactions etc. look at ways we are lacking and what other games do better as well as small tweaks".

A read-only gap analysis by the standing UI reviewer (code checked before calling anything missing). Keep the Hearthline look,
pictures with names, light management.

## Already built (surface better, don't rebuild)
- Edge-of-screen quest arrow (QuestWaypointHud); boss bar (BossBar); elite ring and name (EliteCreature).
- Death recap "Brought down by" (RecentBlows); radial menus and ping (CommandWheel); extraction summary (RaidResultsScreen).
- Crafting queue (StationWindow, StationProgressBars); Haven log (HavenLog, KeeperLogCard); tutorials (TutorialWindow).
- Stash search (Stores); many accessibility options, but no colour-blind palette; Keeper inspection (KeeperReadouts).

## Missing features
| | Feature | Reference | Effort |
|---|---|---|---|
| F1 | Track this: pin any cost (recipe, upgrade, hand-in); "Gathering for" section in the quest list with have/need pictures; minimap brightens sites giving a tracked material; raid briefing "Bring home"; results tick-off. TrackedCosts in the save. | Valheim, WoW professions | S/M |
| F2 | Enemy target frame: portrait, name, tier, health + poise, elite affix chips, statuses, journal know-how line; top centre; bosses keep BossBar. | WoW, D4 | M |
| F3 | Hover tips on the buff/debuff chips (PlayerConditionsView): name, what it does, source, time left. | WoW, D4 | S |
| F4 | Daily settlement snapshots (14 days, ~8 numbers) and sparklines: Stores tiles, Keeper top-bar hover, a "Last 7 days" strip. | Frostpunk, Manor Lords | M |
| F5 | Map pins and notes (six pictures + 30-char note), minimap rim, saved at home, per raid on raids. | Valheim, WoW | M |
| F6 | Message history: the feed keeps 60 lines; a Log list (journal tab or hover). | WoW, D4 | S |
| F7 | Loot rules: "Always take" stars; E takes starred at once. Needs the user's yes. | Valheim, PoE2 | M |
| F8 | Colour-blind palette (Good/Danger/Warning, bar fills, telegraph rims). | D4, PoE2 | S/M |
| F9 | Gear comparison side by side: the worn piece's tooltip beside, marked Worn. | WoW, D4 | M |
| F10 | Edge arrows for the nearest exit, the cart, a downed companion on raids. | Hunt | S |
| F11 | Production at a glance in Haven › Buildings rows. | Manor Lords | S |

## Redesigns
- R1 One bag panel shared by Kit (doll), Crafting and Stats tabs; drag between doll and bag. (L)
- R2 Stores as a 72px tile grid with sparklines, low edges, tracked pins, "Used for". (M)
- R3 Recipe browser: 56px rows with count badge; detail as a card with stat chips, cost tiles have/need, Craft/Craft xN/Track under the costs. (M)
- R4 Haven overview as a hearth board: five gauges (food, firewood, beds, mood, defence) with sparklines; What next as picture cards; renown breakdown on hover. (M)
- R5 Journal picture pages: full-width 16:9 picture with a play button, text in a 60-character column. (S)
- R6 Results screen "Where you went": route, kills, finds, death or exit marks. (M)
- R7 World map layers and legend, hover cards. (S/M)

## Build order
1. F1 Track this. 2. F3 buff tips. 3. F4 snapshots. 4. F2 target frame. 5. R4 hearth board. 6. R3 recipe browser.
7. R2 Stores grid. 8. F6 message history. 9. R1 shared bag panel. 10. F5 + R7 map pins and layers.
Next tier: F8, F10, F11, F9, R5, R6, F7 (after the user agrees).

## Progress
- F9 built (e3fab2e4c): the worn piece's tooltip beside the hovered item's (ItemTooltipView companion).
- F1 rest built (12-07): tracked recipes are WantedAtHome targets (briefing cards, raid pickup counts, tooltips, "Everything is
  home for"), "Closer to X" facts on the results (the tick-off), wanted materials first and gold-rimmed with a house in the
  briefing's Likely finds, the Stores flag every target (portal tier, levels, plans, recipes: "Wanted for"), and a raid's
  resource site giving a wanted material is drawn larger on the minimap (no new marks). Building tracking already existed.
- F1 built (9147aa9e4): Track on recipes, "gathering" section in the quest list (TrackedCosts, JournalRecord.Tracked). Still to do:
  minimap highlight of sites giving a tracked material, raid briefing "Bring home", results tick-off, building/upgrade costs.
- F3 built (fbf507af8): buff/debuff chip hover tips.
- F4 built (e07b3d973): HavenHistory snapshots at dawn (SettlementState.History, saved).
- R4 (56193bc6f, aac5a1f76, then): Haven overview gauges with history bars (HavenGauges); What-next rows lead with a picture card
  (HavenOverview.Step.Picture: the building, the person, a kit icon), the key a chip on its corner.
- F2 built: TargetFrame (enemy card under the clock: portrait, name, health + poise, affixes, statuses, journal advice).
  The user (2026-12-07): now the Enemy Card option (Gameplay), off by default; the bar over the enemy stays.
- F10 built: RaidEdgeMarkers (a downed companion or hound with its bleed-out seconds, the cart left behind) on a ring round the
  player, not the screen's edge: the edges are the HUD's. The way out keeps RaidHudView's arrow.
  Taken out again (the user, 2026-12-07: "less is more... not everything needs to be an icon on the screen"); the minimap's
  rim already pins a downed companion in red.
- R2 built: the Stores as picture tiles (HavenListPage.UseTiles), a flag on what tracked recipes want (TrackedCosts.Wanted), an amber
  edge and "need N more" while short, "Tracked for" in the detail. Per-item sparklines left out: they need per-item history in the save.
- R1 built as a dock (KitDock), not one merged window: with the bag and the sheet both open, the sheet keeps its gear and portrait,
  the bag its bag, side by side at full size, stats and crafting back when the other closes. It replaced the old side-by-side, which
  shrank the whole Bag & Crafting window beside the full sheet and ran off the screen at 1080p.
- F5 + R7 built: the world map's legend down its right side (WorldMapLegend: each mark's picture and name, a click turns that layer
  off/on, remembered; replaced the words along the foot), and pins (MapPins: six pictures, right-click to put down or lift, saved in
  the journal at home, the raid's own on a raid, on the minimap's rim). The 30-character note on a pin is left out for now.
- F11 built: Buildings rows say who works a station, what it makes and how far, what waits behind it, or why it stands still (amber).
- F8 built: Colour Vision option (Accessibility: Normal, Red-green, Blue-yellow) swaps UIStyle Good/Warning/Danger (and their hex)
  and turns the stamina bar amber in Red-green only; Normal is the game as made. Telegraph rims keep High-Contrast Warnings.
- R5 built: the journal's backstory and mechanics pages lead with their painting across the pane (name on a dark band over its foot),
  words in a 640-unit column, a play mark on a cinematic's painting (HavenEntry.PictureAction); square pictures keep a small header.
- R6 built: "Where you went" under the results' haul: the raid's painted map with the path walked, skulls for the player's kills, the
  start flag and the doorway or the fall (RaidRoute, recorded by RaidDirector, session-only).
- R3 detail built (341a48c09): costs as picture tiles (had/needed strip, green/amber, name under, tooltip on hover). The stat
  chips were left out: the detail's words are the item tooltip's own, and rebuilding them as chips risked dropping lines.
- F5 pin notes built (341a48c09, fixes 69ad66eee): 30 letters, written when a pin is put down or on Shift-click (a plain click
  still sends the raven), shown under the pin, saved; not with a pad.
- The user's answers (12-08): F7 loot rules NO; quick loot as a Gameplay option, off by default (GameOptions.QuickLoot,
  LootableRemains.HoldsOnlyCommon); the Keeper's clock as the day dial (838a61e6c).
- Unreviewed screens looked at (12-07): Buildings detail costs as tiles (KitCostTiles shared with the recipe browser, d5206e0c3);
  Keeper's view chips hidden under its panels; BreachHud, Raids tab and Options kept as they are (on par, compact). Left as words:
  Lands' "What it gives" (free text in the region data, not items).
- Day dial (the user's ask, 12-07): the day line became a circle in the medallion ring, painted per part (UI Day Dial shader),
  the hour on hover; the third review's fixes (Allot, Closer, recipe homecoming line, tier-true minimap, no midnight seam).
- Second review's fixes: docked effects fit their half; a stalled station shows over another one making; raid map layers kept apart
  from the Haven's; no stale route; per-frame arrays static; the dock reads UIWindow's fit; pins only in the own Haven (not the
  prologue camp); route map copied with its own format; overhead stamina follows Colour Vision; whole recipe names in "Tracked for".
