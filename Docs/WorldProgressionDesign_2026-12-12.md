# World design for progression (2026-12-12)

What the world and the game's build-up now follow, after the analyses of 2026-12-12 (`WorldProgressionPlan`, `RescueAndWorldProgression`,
`WorldExplorationAndDiscovery`, `WorldEconomyAndLogistics`, `LivingWorldAndRegions`, `MidgameAndEndgame`,
`AfterHeartrootAndKeepersView`). It is the working version of those texts for this project: what was decided, where it lives, what is left.
Map work itself is in `HavenWorldMapPlan_2026-12-11.md`.

Marks: **Built** = in code or data, with tests. **Prototype** = in the world prototype only, not in today's Haven. **Next** = not started.

## 1. The rules

1. The story keeps its order: eleven rescues, one at a time. The world gives other reasons to go out between them.
2. A way into the Mist is found, not won by luck. Every raid and tier has one **known source** in the world that renews.
3. A special Trace (one with a tale) is never the only way. It is spent only when the player chooses it. **Built.**
4. Nothing is taken away before what replaces it stands: the ward's gate goes only when the sources stand in the real Haven.
5. A wider world must give choices, not only distance: a fork, a stone or a path at least every 300-400 m of road.
6. A lit stone is a place to set out from: at least two ways on from it.

## 2. The Traces' sources (Built in the plan, Prototype in the world)

One per raid and tier, twelve in all. No fight, no wait, no luck, worth nothing to a trader. It is there whenever the character holds no plain Trace
like it (bag and chests). No creature zone lies within 60 m. Metres are along the roads from the Haven's road ends, seed 1212.

| Raid, tier | What stands there | Where | Road from home |
|---|---|---|---|
| Misty Woods I | Moss on stones by the first road, about 100 m in under the cedars | Misty Woods, on the verge | 680 m |
| Misty Woods II | The fallen cedar | the same woods, a short path off the road | 840 m |
| Misty Woods III | The hunter's cold fire | deeper in, off the road | 1.2 km |
| Misty Woods IV | The dead bloomery | 130-260 m off a side road | 1.4 km |
| Troll Valley II | The toll post at the first ford | about 410 m up the valley road | 2.3 km |
| Troll Valley III | The bone heap | off the far valley road | 2.9 km |
| Troll Valley IV | The leaning stone | far off the valley road | 2.5 km |
| Moss Marsh III | The peat stack by black water | Troll Valley, by a lake or river | 3.0 km |
| Moss Marsh IV | The sunken boards | Troll Valley, by the valley's lake | 2.5 km |
| Misty Woods V, Troll Valley V, Moss Marsh V | Cut cedar under snow; a ring of field stones; a boat in the ice | Frostpeak | 2.2-2.8 km |

From a lit stone every one is a walk of a few minutes, so the long distances count once.

**The portal remembers** (imprints): Misty Woods I until Ingrid is home, Troll Valley II until The Toll is done. A fall on the first try never sends
the player to look again.

**Tier V** lies in the last land, so the land's own opening sets when it can be had. Saves that can play V today keep it: the rule is not
switched on for them before step 5 gives those characters their followed ways.

**Still to decide by playing:** IV and V as repeated trips. If the same walk is made more than three times for one tier, shorten it (a path from the
stone) before adding two-part Traces.

Where: `HavenWorldMapRecipe` (each land's Sources, the Raid Ways), `HavenWorldMap.Sources.cs`, `HavenWorldTiles.Places.cs`, `LandFind` (Renews), `RaidTraceRules`,
items in `Data/Items/Traces`. The icons are borrowed from other items until their own are painted.

## 3. Roads, forks and what there is to find (Built in the plan, Prototype in the world)

| | Before | Now |
|---|---|---|
| Troll Valley: places / creature zones / scenes | 7 / 0 / 0 | 19 / 21 / about 90 |
| Frostpeak: places / creature zones / scenes | 3 / 0 / 0 | 8 / 9 / about 30 |
| Longest walk that passes nothing, Troll Valley / Frostpeak | 580 m / 408 m | under 70 m / 60 m |
| Forks marked | none | all |
| Ways at each boundary stone | 1-2 | at least 3 |

- **Roads run on.** Troll Valley has two roads on from its stone and the Misty Woods one, each ending at a place.
- **One language for signs.** A cairn by the road means a fork is 25-35 m ahead, on the side it leaves by. A standing stone (a toll post in Troll
  Valley) marks the fork. Neither stands anywhere else along the ways.
- **The high way beside the low.** From a lookout near a road a second path goes back to the road 80-180 m further on.
- **One thing of its own in each land:** Mother Maple (Meadows), elder cedars and the great lake (Misty Woods), the petrified trolls (Troll
  Valley), the pilgrims' stones in the snow (Frostpeak).
- **Trails to glades stay unmarked.** Those are the player's own finds.

## 4. Iron (decided)

Iron is Troll Valley's. The Misty Woods show three small seams of one or two points, on their high benches: enough to see what iron is, not to live on.
Troll Valley has 14 clusters and Frostpeak 10. Stone and copper grew from 10 to 16 clusters in the woods, which carry the early building.
Raid iron is unchanged. An outpost that costs iron is never the only way to the first iron.

To check in play: can Smithy III's 16 bars (48 ore) be had from the valley in two or three trips with a cart?

## 5. Today's places and regions in the new world

- **The ring of eleven stays.** `Territory.AllSecure` counts today's eleven territories round the Haven. The new lands' four stones are extra and
  never needed for the ending.
- **Ids never change.** The 34 places and 12 regions of today's atlas keep their ids, names, finds and lit stones. The Haven's tile keeps its
  coordinates, so a place that stays needs no move.
- **Kept on the spot** (ground within 2 m of today's): everything within 250 m of the portal, the lake's places, and now as keep points Old Quarry,
  the Tarn Shrine, Burnt Farmstead, Drowned Stones, the Sunken Causeway, and the stones of Ravenwood, Hightarn, the Drowning Fen and Eastwood.
- **Old Quarry and the Tarn Shrine stay neighbours** (84 m), as act II needs.
- **Lose their mountain** (today's ground is 20-84 m higher): Windy Cairn, Wanderer's Stones, Farewell Stones, Raven Stair, Lookout Cairn, Greyfell's and
  Westwood's stones. In step 5 each gets the nearest high bench, with the same id. Raven Stair must keep a climb: it is the middle of the first round trip
  (Old Quarry, Raven Stair, Charcoal Camp).
- **The rest** stand on lower ground at the same spot and are set down on it.

## 6. The order of the game

| Part | What opens | What the world gives |
|---|---|---|
| Start to Ingrid | Meadows, the edge of the Misty Woods | Moss for Misty Woods I; stone, copper |
| To Heartroot | Misty Woods deeper in | II and III; bronze; lookouts; a horse |
| After Heartroot | The valley road | The toll post, iron, trolls by day |
| After Brukam | The valley's black water | Moss Marsh III and IV |
| After The Cold Stones and the ending | Frostpeak | The fifth tiers |

Done for this already: the Keeper's view from the first talk with the portal; the rescue order and dusk as a choice; gear-gap advice before a raid;
The Heartroot's Rest as a quiet quest.

## 7. What is left, in order

1. **Story after Heartroot:** The Cold Stones offered in the same portal visit; a new outdoor goal is walked to the first time before "Go
   there" works; a line from Bjarne about Tor; a line after two story trips without a rescue.
2. **One lasting change that is seen:** Eirik's watchtower without the horse requirement.
3. **Ravenwood** readable before, during and after Bjarne's work.
4. **Hild in Troll Valley** as a second place to find her after Heartroot. The Misty Woods stay a way to find her.
5. **The full bag:** one test with a full and an empty bag, and a delivery for Tor on a road made for wheels.
6. **Step 5 of the map plan:** today's Haven moved over by section 5. Then `waysReplaceTheWard` can be tried.

## 8. How to tell whether it works

- The first Trace is found in under five minutes from the portal, without help.
- A player can say at a fork what each way might give.
- In ten minutes on a road the player leaves it at least twice by choice.
- Nobody says "the portal sent me, and nothing happened" after Brukam.
