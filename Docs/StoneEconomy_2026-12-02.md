# Stone: Grey Stone, Granite, Deepstone (2026-12-02)

The user: "we did some changes to the different Wood types yesterday. can we look at Stone and see what we can do there?"
Follows Docs/WoodEconomy_2026-11-30.md. Then: "do 1-5". Suggestions 1-5 are built (2026-12-02, unplayed); 6 is not.

## Built (2026-12-02, unplayed)

1. **Dry-stone Wall and gap:** their own stats, `Data/Combat/Stats/DryStoneStats` (250 health).
2. **Worths:** Rough Block 2, Fine Block 3, Granite Block 7.
3. **Mortar the stone walls:** this is a portal choice.
   - It costs 12 Granite Blocks, once for the whole Haven.
   - It gives +50% health to the Stone Wall and its gate, and to the Dry-stone Wall and its gap.
   - `WallBracing` now handles both bracing and mortar. The settings are `WardBreachSettings` › Mortared stone, and the saved flag is
     `SettlementState.WallsMortared`.
4. **Whetstone:** 1 Granite makes 2 at the Workbench.
   - Using one gives back 25% durability to the weapon in hand and to the axe, pickaxe and sickle on the belt. It does not mend armour,
     which the Field Repair Kit still does.
   - The fields are `ItemDefinition` › Repairs Edges Only and `Mends(GearSlot)`.
   - Its icon is painted with LocalSpawn (`item_icons.json` › whetstone).
5. **Granite from the remembered quarry:**
   - Once Ravenwood Remembered is done, the Old Quarry has "A granite seam" to split: 3 Granite every 4 days
     (`HavenPlaceVerbs` › finds).
   - Masons breaking any rock then find 1 Granite 10% of the time, at home and while away (`WorkerSettings` › Granite from the
     quarry, `RingWork.AddQuarryFind`). This is any quarry ring, not only one by the Old Quarry: it is simpler, and the chance is
     small.

Tests: `StoneEconomyTests`.

## Today

| | Small Rocks | Grey Stone | Granite | Deepstone | Trollstone |
|---|---|---|---|---|---|
| Worth | 1 | 1 | 3 | 8 | 8 |
| From | Picked up by hand, every rock's burst | Grey Stone nodes (113 at home), Boulders, Great Boulders, masons' Quarry rings, 10 Small Rocks | Granite nodes in raids (Troll Valley most), Great Boulders at home (1-2 each, cleared for good), forays, the Ravenwood tithe, the Pedlar at Smithy I | Deepstone nodes in raids (bronze pick), the Ravenwood outpost, forays (20%), the Pedlar at Smithy III | Troll kills and hoards, Troll Valley loot and events |
| Used directly | First stone tools, crude arrows, Campfire | About 15 buildings, Dry-stone Wall, three blocks, Stone Axe, a few runes | Barkskin Draught, Blood Moon Rune | Forge upgrade, Ward Totem, Signet, two runes, two draughts, Moonsilver Hauberk, Trollstone Maul | Troll gear (9 recipes), station upgrades |
| Used through | Grey Stone | Rough Block (Cottage, Kitchen, Stone Path, camp kits, upgrades), Fine Block (Stone Wall, Trading Post, higher upgrades) | Granite Block: Stone Wall and gate, Ward Totem, Forge, Furnace and Altar upgrades, two modules, the Iron War Hammer | none | none |

Trollstone is a raid prize for troll gear and is in good shape. It is left alone below.

## What is wrong

1. **The Dry-stone Wall is as weak as a fence.**
   - It uses the Skigard's stats: 100 health.
   - Its text says it "stands up to more than a wooden fence does".
   - Since yesterday's Hardwood bracing, a braced Skigard has 150, so the stone wall is now the weakest wall.
   - Walls today: Skigard 100 (150 braced), Dry-stone 100, Palisade 400 (600 braced), Stone Wall 1200.
2. **Blocks are worth less than their stone.**
   - A Fine Stone Block is worth 1 but takes 2 Grey Stone and a Sturdy Workshop.
   - A Granite Block is worth 3 but takes 2 Granite and half a Grey Stone, which is about 6.5.
   - Selling the block loses money, and anything priced by worth undervalues them.
3. **Granite is only ever seen as an ingredient of one block.** This is the same problem Hardwood had. Its only other uses are two
   recipes.
4. **Granite has no steady home source.**
   - At home it comes only from Great Boulders, 1-2 each, and they never come back.
   - The Old Quarry gives squared stone every few days, but no Granite, even after "Ravenwood remembered: the quarry worked again".
   - That is fine early, since Granite is a raid prize. Late, the Stone Wall (2 Granite Blocks a length) asks for a lot of raid stone.
5. **Deepstone is rare and scattered.** It has many single uses but no role of its own.

## The roles (as for wood)

- **Grey Stone is bulk:** buildings, blocks, dry-stone, paths. Nothing below replaces it; every new use sits on top of it.
- **Granite is strength:** walls that hold, anvils, hammer heads, and the edge on a blade.
- **Deepstone is the deep stone:** wards, signets, runes, the things that keep the mist out.

## Suggestions

1. **Fix the Dry-stone Wall.** Give it and its gap their own stats at 250 health. That is above a braced Skigard (150) and below a Palisade
   (400), and the Stone Wall stays far above both. This is a data change.
2. **Fix the worths.** Rough Block 2, Fine Block 3, Granite Block 7. Then the cut is worth more than the stone, as planks are.
3. **Mortar the stone walls.** This is the counterpart to Hardwood bracing.
   - It is one choice at the portal: "Mortar the stone walls", 12 Granite Blocks, once for the whole Haven.
   - After that, every Dry-stone Wall, gap, Stone Wall and Stone Wall Gate gets +50% health.
   - It reuses `WallBracing` (a second list and cost in `WardBreachSettings`). There are no per-piece upgrades.
4. **Granite whetstone.**
   - At the Workshop, 1 Granite makes 2 Whetstones.
   - In a raid, using a Whetstone gives back a quarter of the held weapon's or tool's durability.
   - It stacks small and gives a raid reason to want Granite, matching the "points durability" work.
5. **The quarry gives Granite once remembered.**
   - After Ravenwood is remembered, the Old Quarry's squared stone sometimes comes with 2-3 Granite.
   - Masons working a Quarry ring next to it get a small Granite chance (10%).
   - This gives a slow home trickle without making raids pointless.
6. **Deepstone as the ward stone.**
   - Inscribing a piece with a Deepstone in the bag raises that inscription's budget by one step, used up on the inscription.
   - This gives the rare stone a clear late role.
   - It needs a look at the Inscription budget code first, so it is the last step.

## Left as ideas

- Stone hearths in homes for home quality (Fine Blocks), and a sling with Small Rocks as ammunition.
- Measuring the mortar cost and +50% against breaches needs a playtest, as with bracing.
