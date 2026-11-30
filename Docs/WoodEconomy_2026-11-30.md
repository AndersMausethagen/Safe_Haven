# Wood, Hardwood and Elderwood (2026-11-30)

The user: "i spillet har vi vanlig wood, hardwood og elderwood. Men føler ikke at vi har så mye å bruke det til. Hvordan passer det
inn i økonomien i dag? Brukes det til noe? Har du noen forslag til hvordan vi kan utnytte det bedre? Men samtidig ikke gjøre vanlig
wood avlegs?" Then, on the suggestions: "gjør det, nydelige forslag".

## Today

| | Wood (`softwood`) | Hardwood | Elderwood (`greatwood`) |
|---|---|---|---|
| Worth | 1 | 3 | 8 |
| From | Every tree, residents, land tithes | A felled tree's better-wood roll (`TreeChoppingSettings`: 8% + 20% an axe tier + 12% a size step), Hardwood nodes in raids, the Root Guardian and Heartroot, old stumps, forays, tithes, the Pedlar | Felling at higher axe tiers, tier III nodes, Misty Woods regional loot (6%, tier 2+), the Cursed Tree, forays, the Pedlar at Smithy III, Elder Sapling's farm recipe |
| Used directly | About 30 buildings, Rough and Fine Plank, charcoal (every ingot), early tools and weapons, smoking | One recipe: Hardwood Plank (4 Hardwood + 1 Wood → 2). And the Elder Tree landmark | The last upgrade of three workshops, late bows, troll and moonsilver gear |
| Used through | Planks everywhere | Hardwood Plank: all iron tools and weapons, 13 station upgrades, 4 modules, the Traveller's Pack | none |

**Why it feels unused:**
- Hardwood is only ever seen as an ingredient of one plank.
- Elderwood comes late. The user's save holds none.
- The Elder Sapling's farm recipe gave back exactly the cutting it took: 1 Elderwood in, 1 out, in 15 minutes. Every other crop gives 3.
- The three woods were the same thing at three strengths, not three roles.

## The roles

- **Wood is bulk:** building, charcoal, planks, fuel. Nothing here replaces it: every new use sits on top of it.
- **Hardwood is strength:** gear that holds, walls that hold.
- **Elderwood is the old wood:** the best gear's hafts and staves, grown from the Elder Sapling.

## Built (2026-11-30, unplayed)

1. **Finer wood in plain recipes.**
   - Beside a wooden or plank-hafted piece of gear stands its finer-wood make. It is the same piece, made Fine more often
     (`RecipeDefinition` › Fine Chance, added to the maker's and the station's).
   - The plain recipe is unchanged, so Wood stays what gear is made of. The finer make is a choice for a better piece.
   - **Hardwood, +25% Fine (9 makes):**
     - Bronze Hatchet, Pickaxe, Sickle, Spear, Sword and Hand Axe;
     - the Hunter's Bow;
     - the Round Shield and the Bronze-Bound Shield.

     Each plank is one Hardwood.
   - **Elderwood, +40% Fine (6 makes):**
     - Iron Sword, Spear, Greatsword and War Hammer;
     - the Iron Kite Shield and the Bearded Greataxe.

     Each Hardwood Plank is one Elderwood.
   - Only for recipes known from the start, so a finer make never needs teaching of its own. Workers make one only when the player
     orders it.
   - At a station, the plain and the finer pieces share the output slot. Each finer piece's chance waits beside it
     (`StationQueue.FinerWood`, saved) and is used by whoever collects it. Repairs and salvage go by the plain recipe.
   - The recipe list and its hover say "Finer wood: +25% Fine or better". The chance is added to the whole quality roll, so Masterwork
     gets its share of it too.
   - In co-op, the host takes each finer piece's chance and sends it with the piece to the friend who collects it.
2. **Elderwood grows.** The Elder Sapling's farm recipe gives 2 for the 1 it takes, in 15 minutes (slower than a crop, since it is
   worth eight times as much).
3. **Hardwood bracing.**
   - It is one choice at the portal: "Brace the wooden walls", 40 Hardwood, once for the whole Haven.
   - After that, every Palisade and Skigard piece and gate, standing now or built later, has +50% health.
   - There is no piece to upgrade one by one (`WallBracing`, `WardBreachSettings` › Hardwood bracing, `SettlementState.WallsBraced`).
   - Stone walls are not braced.

## Not yet

- **Hardwood furniture for home quality, hardwood charcoal, traders buying the finer woods.** These are left as ideas.
- **Measured against breaches.** Whether 40 Hardwood and +50% feel right needs a playtest.
