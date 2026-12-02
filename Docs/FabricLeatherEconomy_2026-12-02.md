# Fabric and leather (2026-12-02)

The user: "do the same analysis with the different fabric resources and leather". This follows Docs/WoodEconomy_2026-11-30.md and
Docs/StoneEconomy_2026-12-02.md.

Then: "do all, but i want more leather armor sets. leather should not be replaced by iron or other metal armour. but be a lighter
alternative thats more for sneaking and ranged combat. so create leather armor sets for each tier that can be an alternative to metal".
Everything is built (2026-12-02, unplayed).

## Built: a light leather set at every tier

Leather is the light path beside metal, not a step before it.

| Tier | Metal (balance kit) | Leather | Made at | Its own |
|---|---|---|---|---|
| I | none | Woven Hide (unchanged) | Workbench | the only set |
| II | Bronze Scale | Cured Leather (stats added) | Tailor's Shop II | quieter (Jack, Boots), harder to see (Cap), +4% arrows (Archer's Gloves) |
| III | Iron Mail | Stalker's: Hood, Jerkin, Bracers, Quiver Belt, Boots | Hunter's Lodge II | Thick Hide |
| IV | Moonsilver | Silkshadow: Hood, Jerkin, Gloves, Sash, Boots | Hunter's Lodge III | Widow Silk and Huldra Silk |
| V | Trollstone | Veilwalker: Hood, Coat, Grips, Belt, Boots | Hunter's Lodge IV, Armorcrafting 30 | Bog-troll Hide and Trollstone |

**Each set:**
- **Defence:** about two-thirds of the metal set's armour and four-fifths of its health.
- **Weight:** light enough to quickstep (light load ≤ 6) with the tier's bow and three pieces of jewellery. That brings +5% speed,
  cheaper dodges and normal footsteps; metal rolls.
- **Its own stats:** quieter (Sneak Noise), harder to see (Sneak Visibility), a harder first blow on the unaware (Ambush), faster and
  harder arrows (Draw Speed, Arrow Damage), and a little speed.
- **Gear score:** each piece has its metal twin's tier and rarity, so it scores the same and counts as the tier's gear. The asset names
  sort after the metal set's, so the tier's balance kit (`GearBalance.KitOf`) is still the metal set, and raid tiers are unchanged.
- **Looks:** the pack's pieces, recoloured on the cloth only (a mask from the pack's red, blue and brown textures), with a cape:
  - Stalker's is dark brown.
  - Silkshadow is charcoal.
  - Veilwalker is moss green.

  Icons are painted with LocalSpawn.

The Widow-silk Hood from suggestion 3 became the Silkshadow Hood.

**Fixed after review:**
- **Station tier.** The Lodge's leather armour is made a station tier early, as the Smithy's gear is (`RecipeDefinition.RequiredStationTier`),
  so each set comes with its metal twin, not one upgrade after it.
- **Companions.** "Give the best" breaks a gear-score tie on armour, so a fighting companion gets the metal piece
  (`CompanionKit.Score`).
- **Water.** A well counts a Bog-hide Waterskin as two plain ones (`WaterSource.ContainersHeld`), and a plot takes the same water from
  any container, so the big one waters twice the plots (`Fields.PlotShareOf`).
- **Worths.** Goods of cord, cloth and leather that the new worths put under their makings are now worth 1.2× their cheapest recipe:
  packs, belts, the Jack, gloves, boots, bronze and iron tools, the Lasso and the Fishing Rod.
- **Relics** now turn up as the leather sets too (`RelicSettings` › Gear).
- **Left as is.** Silkshadow needs no Moonsilver Folio (the Lodge's fourth level already costs Moonsilver Ingots).
  The sneak floor (90% quieter) is reachable for a master sneak in full Veilwalker with jerky; this needs a playtest.

## Built: the five suggestions

1. **Worths:** Nettle Cord 5, Linen 10, Thick Hide 8.
2. **Thick-hide makes** of the five Cured Leather pieces: +25% Fine, through the finer-wood mechanism. The text now reads
   "Finer make".
3. **The Widow-silk Hood:** the Silkshadow Hood above.
4. **Bog-hide Waterskin:** holds 200 instead of 100. It is made from 2 Bog-troll Hide and 1 Nettle Cord at the Tailor's Shop III.
5. **Wild flax:** two patches of three by the nettle meadow north of the portal (`SafeHaven` › Gathering › Flax (Wild Flax)).

Tests: `LeatherSetsTests`, and `FinerWoodTests` (the thick-hide makes).

## Not yet

- **Own meshes.** The sets share the pack's three chest shapes with the metal sets, so a hood and a long coat would set them apart.
  That needs new models (the LocalSpawn parts pipeline).
- **A playtest** of whether two-thirds armour plus quickstep and the sneak and bow stats feel like a fair trade at each tier.

## Today

### Fabric

| | Nettle Fiber | Nettle Cord | Flax | Linen | Huldra Silk | Widow Silk |
|---|---|---|---|---|---|---|
| Worth | 1 | 1 | 3 | 3 | 8 | 6 |
| From | Nettle nodes (56 at home, all raids), Bramble Thickets | 4 Nettle Fiber, by hand | Flax nodes in raids only (none at home), the farm (1 → 3 in 5 min), forays, tithes, Asa, the Pedlar | 3 Flax at the Tailor's Shop (2 with the Spinning Wheel) | Huldra Silk nodes in raids (bronze sickle), the Huldra, Misty Woods loot, forays, the Pedlar | Black widows, the Hidden Folk and the Pedlar |
| Used | Wall torches, early tools, bandages, cord | About 55 recipes and buildings: bronze tools, packs, runes, boats, carts, modules | Linen, fire arrows | About 35: iron and moonsilver gear, packs, kits, station upgrades, modules | Moonsilver gear (8), two draughts, two station upgrades | The Tailor's Shop's second upgrade, and the Widow-silk Lacing module (more Fine gear) |

### Leather

| | Rough Hide | Thick Hide | Cured Leather | Bog-troll Hide |
|---|---|---|---|---|
| Worth | 1 | 3 | 6 | 5 |
| From | Deer, boar, wolves, foxes, stags; caches, forays, tithes, hunting parties | Stags (80%), the Root Guardian and Heartroot, caches, forays, tithes, the Pedlar | 2 Rough Hide → 1 (3 at the Hunter's Lodge II); 1 Thick Hide → 2 (3 at Lodge III) | Bog trolls in the Moss Marsh, the Pedlar |
| Used | Woven Hide armour, bronze-scale armour, shields, bows, saddles, the Lasso, curing | Iron mail, the Kite Shield, the Greataxe, the Traveller's Pack, a saddle, curing | Cured Leather armour, iron armour and greatswords, bards, saddles, packs | The Dock's Long Pier and the Tailor's Shop's last upgrade |

## What is wrong

1. **Cloth is worth less than its fibre.**
   - Nettle Cord is worth 1 but takes 4 Nettle Fiber, worth 4.
   - Linen is worth 3 but takes 3 Flax, worth 9. With the Spinning Wheel it takes 2, worth 6.
   - Spinning loses money. This is the same fault the stone blocks had.
2. **Thick Hide is undervalued and has no role of its own.**
   - One Thick Hide (worth 3) cures into 2 Cured Leather (worth 12), so it is worth four Rough Hides, at less than half their price.
   - Cured, it is just "more leather". This is the problem Hardwood had: one thing at two strengths.
3. **Widow Silk and Bog-troll Hide are only keys.** Each opens a station upgrade (and Widow Silk one module), then has no use.
   - Their own text promises more: Widow Silk "makes no sound at all", and Bog-troll Hide "sheds water like a duck's back".
   - A player who kills a second widow or bog troll has nothing to do with the hide.
4. **There is no wild Flax at home.** Linen is needed in about 35 places, so Flax comes only from raids or the farm. This is fine, since
   the farm grows 3 for 1, but the first Flax always has to come from a raid.

Nettle Fiber, Rough Hide, Cured Leather and Huldra Silk are in good shape: they are used widely and come from where you'd expect.

## The roles (as for wood and stone)

- **Nettle is bulk:** cord for everything that is tied.
- **Linen is cloth:** packs, padding and comfort.
- **Rough Hide becomes leather,** the light armour's base. Nothing below replaces it.
- **Thick Hide is toughness:** the hide that turns a blade.
- **The rare silks and hides each do the one thing their text promises.**

## Suggestions

1. **Fix the worths:** Nettle Cord 5, Linen 10, Thick Hide 8. Then spinning and curing add worth, as cutting does. The Pedlar and the
   Hidden Folk will ask more for Linen.
2. **Thick-hide makes:** the same pattern as the finer woods.
   - Beside each Cured Leather piece (Cap, Jack, Gloves, Boots, Belt) stands its thick-hide make: the same piece, with each Cured
     Leather swapped for one Thick Hide, made Fine more often (+25%, `RecipeDefinition` › Fine Chance).
   - The plain recipe stays, so Rough Hide stays what leather armour is made of.
   - This reuses the finer-wood code, so it is data only.
3. **Widow-silk Hood:** a light head piece. It has little armour, and with it you make 20% less noise while sneaking (Sneak Noise).
   - It is made from 3 Widow Silk, 2 Cured Leather and 1 Linen at the Tailor's Shop II.
   - It fits the new Sneaking skill and the silk's "makes no sound at all".
4. **Bog-hide Waterskin:** a waterskin that holds twice as much.
   - It is made from 2 Bog-troll Hide and 1 Nettle Cord at the Tailor's Shop.
   - It uses the waterskins that already exist (Water Capacity).
5. **Wild flax at home:** a few flax patches in the Haven's meadows, so the first Linen and the farm's first seed don't need a raid.

## Left as ideas

- Linen bedding for home quality, and leather work for residents' kits.
- A Bog-troll Hide piece for the Marsh, if wet ground is ever made to slow or chill the player.

## Improvements (2026-12-02, "do 1-6 now")

1. **The Silkshadow Jerkin** gives +2% speed. The leather sets now get quicker with each tier: Cured +5%, Stalker +5%,
   Silkshadow +6%, Veilwalker +7%.
2. **The Veilwalker Coat** has no fire resistance. No metal chest has one, so it would have been everyone's chest for a fire raid.
3. **Thick-hide makes** take one Thick Hide for every two Cured Leather (rounded up), since a Thick Hide cures into two or three.
4. **Sneak bonuses** count as the plain sum up to half off, then each further source still helps, less and less
   (`PlayerStealth.SneakScale`). A master sneak in Veilwalker with jerky is at about ×0.25, where before it hit the ×0.1 floor and
   made every further source pointless.
5. **The Ready page** says "Light kit, blade in hand" when you go to tier II or higher in light armour with a melee weapon. It is
   informational, not a "go anyway?" (`RaidReadiness.LightKitWithBlade`).
6. **The Hunter's Lodge** and its upgrades now name the leather sets they make.

## Armour, round two (2026-12-02: "do 1,2,3,5 and 7,8 10")

1. **How each chest takes a blow** (Blunt/Slash/Stab Resistance):

   | Chest | Crushing | Cutting | Piercing |
   |---|---|---|---|
   | Bronze and Iron mail | -10% | +15% | +5% |
   | Moonsilver | -5% | +10% | 0 |
   | Trollstone | +15% | +5% | -5% |
   | Leather from tier II | +10% | 0 | -10% |

   Woven Hide is left alone, since tier I has nothing to choose instead.

   The raid planner shows the kind of blow most of the raid's creatures deal as a danger card ("Blunt blows", in the resistance's own
   word), or one "Mixed blows" card when no kind leads (`RaidHarms.BlowsFor`, `Leading`).
2. **Metal holds its ground.**
   - Footing rises from 0 to 1 with the weight of the worn armour alone, not weapons or shields
     (`CombatTechniqueSettings.Footing`, `PlayerCombat.ArmourLoad`).
   - It starts at a light kit's armour (light load 6 less 1.2 for the bow and jewellery) and is full at the heavy load (13.5).
   - Full Iron Mail has full footing, Bronze about 0.6, Trollstone 0.7, Moonsilver 0.16, and leather none.
   - At full footing a blow must be 2.5× the usual share of health to stagger, and 1.3× to floor.
   - The Fight card says so ("Holds ground").
   - Metal gauntlets make blocking cheaper: Bronze 6%, Iron 8%, Moonsilver 10%, Trollstone 12%.
3. **"Light piece" / "Heavy piece"** in every armour tooltip, with the worn weight now against the quickstep limit
   (`GearSlots.IsLightPiece`).
5. **Archer companions** take the light chest between pieces of a score, and fighters the armoured one (`CompanionKit.Score`).
7, 8, 10. **Metals, traders and creature parts:** see Docs/MetalsAndParts_2026-12-02.md.
