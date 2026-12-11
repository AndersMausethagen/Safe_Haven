# The Haven's world and the raids: two roads, or one? (research, 2026-12-11)

The user's question: the game feels as if it is going two ways. A big world to explore and instanced raids behind the portal could
pull against each other as ways to progress. Is that feeling right? Can the two be combined, so that going out into the world
matters *and* raids stay at the core? The user's own idea: the player must go out into the world for something that opens the
portal for a raid. A rare drop from creatures in the Misty Woods nearest the Haven opens tier I; tier II and up need something from
further away. Perhaps a roguelite layer too, where exploring makes you stronger in raids and opens more levels or other raid
upgrades. Look at similar games, Hades and other roguelites included. Changing something completely is fine; we are early in the
prototype.

Marks: **[E]** = an estimate, not measured. Sources are listed at the end.

## Short answer

**Is the feeling right? Yes, for a reason we can fix.** It is not the mix of a persistent world and instanced runs that causes it:
Valheim, Enshrouded, Moonlighter and Hades II all join the two into one loop. The trouble is that our three places (the meadows at
home, the lands of the map plan, the raids) hand out **the same kinds of reward**, and **nothing in one is needed for the other**:

- Raid tiers open from home alone: a gear-score floor plus a portal ward level paid in Purified Essence, which itself comes from
  raids (`RaidLauncher.CheckGear`, `CheckWard`; BaseProgression "Depth"). The lands are not in that loop at all.
- The map plan's reason to walk out is "each land holds what home needs (stone, ore, a resident's work site)". Raids bring ore and
  materials too, so the lands and the raids compete. Whichever is quicker wins, and the other turns into a chore.
- The only real links today are Territory's "burn the rot's heart" (a raid halves a forest push), the tithe of Secure lands, and
  forays.
- The logs agree. In 5 of 6 long runs the player never left the meadows. In the longest run, 9 minutes of walking in 82 at home
  found 2 of 27 places (`HavenWorldStory_2026-11-26.md` §1.2). The time at home itself is near its target: 52% of the first two
  hours in the latest clean run (`DeepDive2_FirstTwoHours_2026-12-10.md`; the older 58-72% came from the old logger). So the
  problem is not too much home. It is that **the land outside the meadows has no pull**.

**Can they be combined? Yes, and the user's idea is the right core.** Recommended loop, in one line:

> **The land finds the way; the raid opens the land.**

1. **The world feeds the portal.** The portal needs something of a place to find its way there: a **Trace** (working name). Traces
   come from the lands: the near Misty Woods for tier I, farther and harder places for higher tiers. This is the same shape as
   Valheim's boss offerings, Moonlighter's dungeon keys, Hades II's surface incantation and Minecraft's Eyes of Ender.
2. **Exploring gives raid options, not raw power.** Places found and land arcs finished teach the portal **Ways**: small raid
   perks such as a second exit stone, a cache marked on the map or a free minute. You choose them at the portal within a budget,
   as Hades II's Arcana cards are chosen within Grasp. This is the roguelite layer, kept *horizontal* (choices), so the raid tiers
   stay honest.
3. **The raid opens the world.** Beating a raid tier's boss pushes the Mist back at home and opens the next land ring (Valheim,
   Enshrouded). Raid rescues settle in the lands, and raid materials build land shortcuts (Gungeon, Spelunky 2).

Each place keeps **one clear job**: home is people and building; the lands are discovery, Traces and land goods; the raids are
risk, power materials, essence, rescues and bosses.

**Four lessons from games that tried this** (each has a guard in §5):
- Make the first key of every tier **certain**, never a rare drop. Path of Exile 2's waystone drought is the warning.
- Let keys **sustain** themselves: raids sometimes give the next Trace back.
- Make a key a **choice**, not a chore: *where* you found it shapes the raid.
- Never make it a per-person attunement: World of Warcraft removed those.

## 1. What the game has today

| Place | What you do there | What it gives | What it needs from the others |
|---|---|---|---|
| **Meadows (home)** | build, people, craft, defend, story | buildings, crafting, residents, comfort, renown | materials and essence from raids; land goods (tithe) |
| **Lands (map plan, step 1 built as a prototype)** | find places, light boundary stones, hold land (Territory), hunt and gather | Insight, renown, tithe (stone, copper ore, bog venom, cloudberries...), forays | nothing from raids except "burn the rot's heart" |
| **Raids (instanced, 12 min clock, tiers I-V)** | fight, loot, rescue, get out in time | Cursed Essence (raid only), ore, tier materials (moonsilver, Elderwood), gear, rescued people, bosses | gear score and ward level from home. **Nothing from the lands** |

Two more facts matter for the design:
- **Raid runes already exist.** Six items (`BloodMoonRune`, `DeepWoodsRune`, `HushRune`, `RuneOfPlenty`, `WayfinderRune`,
  `NornsHourglass`) are raid modifiers: picked at the portal and used up when the raid starts (`ItemDefinition.raidModifier`,
  `RaidModifierDefinition`). The Watch Post teaches their recipes. So the portal already takes items that shape a raid: half of a
  key system is built.
- **There are already many currencies.** The 11-13 design review counted Life Orb, Life Mote, Radiant Life Orb, Orb Tincture,
  Portal Spark, Cursed and Purified Essence, Pact Rune, Old Silver Penny, Insight, renown, comfort, blight and hold. A key must
  therefore be an *item* of the kind the portal already takes, not one more metered bar.

## 2. How other games join a persistent world to instanced runs

| Game | The persistent place | The run or danger zone | How one feeds the other | Lesson for us |
|---|---|---|---|---|
| **Valheim** | the open world | boss altars | Each boss is summoned with an offering from its biome (the first: two deer trophies). Its drop unlocks the tool for the next biome | **Keys from the land, the boss opens the next land.** The clearest version of the user's idea |
| **Enshrouded** | the world and the base | the Shroud: a timed danger zone | Flame Altar levels lengthen the time you can stay in the Shroud and let you push it back | **Home upgrades give more time in the danger zone**, which is close to our Portal Sparks. **Pushing back the danger opens land** |
| **Moonlighter** | the town shop by day | dungeons by night | Four bosses each hold a key; the four keys open the fifth gate. Shop money buys town services | **Home and run trade one for the other.** One reviewer found the progression badly explained: show it clearly |
| **Hades II** | the Crossroads hub | Underworld and Surface routes | The Surface route opens with incantations brewed at the hub from things gathered on runs (Moly, Nightshade from Erebus, Cinder from a boss). The first incantation lets you up only for minutes; a second lifts the curse | **Gather in one place to open another route**, in steps |
| **Minecraft** | the Overworld | the End | Eyes of Ender from blaze rods (Nether) and ender pearls (Overworld) find and open the End portal | **A key made of two places** |
| **Diablo II (Uber Tristram)** | the acts | the Uber event | Three keys from three acts' bosses open portals whose bosses drop the organs | **Keys from different places combine into a bigger door** |
| **Diablo IV (Infernal Hordes)** | the open world | the Hordes instance | Infernal Compasses drop in Helltides, Whispers, Nightmare Dungeons and the Pit. The first comes from a quest. Abyssal Scrolls raise their tier | **First key certain, later keys from many activities, the key's tier is upgraded** |
| **Path of Exile 2** | the Atlas | maps opened with waystones | Each waystone is used up. Players complained of waystone droughts until sustain was added | **Keys that can run dry stop the game.** Sustain is essential |
| **Nightingale** | the Abeyance realm | realms through portals | Realm cards (a Biome card and a Major card) open a realm; Minor cards modify it. Cards are crafted or found | **A key that is a recipe for the run**: the biome plus modifiers |
| **Last Epoch** | the campaign zones | dungeons | Dungeon keys drop from rare enemies in zones of a set level and from Monolith bosses | **Key level follows where you found it** |
| **V Rising** | the open map | V Blood bosses | Bosses spread across regions unlock tech and forms; regions open by level | the map plan's layout model |
| **World of Warcraft (attunements)** | the world | raids | Long per-character quest chains before you may enter. Removed in patch 2.4; writers called them a reason players quit | **No per-person attunement chores** |
| **Elden Ring (Shadow of the Erdtree)** | the DLC realm | — | 50 Scadutree Fragments found by exploring raise a blessing to level 20 that works **only in that realm** | **Exploration power can be scoped to one place**, so it can't break the rest |

## 3. Hades and other roguelites: what carries over between runs

The user asked for Hades and roguelites in particular. Their whole design is the same question as ours: what does the time
*between* runs give to the run?

| Game | What carries over | What opens new content | What it does well |
|---|---|---|---|
| **Hades** | Mirror of Night talents (Darkness); Chthonic Keys unlock weapons and Mirror talents; House Contractor renovations (Gemstones, Diamonds) change the House *and* the Underworld; Keepsakes; relationships | Keys; story; the Pact of Punishment (Heat): difficulty you choose yourself. Each new Heat on a weapon pays a one-time bounty. Infernal Gates in Erebus need a minimum Heat (5, 10, 15) | **Dying brings you home, and home is where the story moves.** Supergiant: "we tried to make sure the moment of dying and restarting was as interesting as possible". **Each currency has one obvious use.** **The player sets the challenge** (Heat) and is paid for raising it. The Pact can even switch Mirror talents off for more Heat: meta power can be traded back for reward |
| **Hades II** | Arcana cards unlocked with Ashes, then **activated within a Grasp budget** (10 at the start, raised with Psyche). Some cost 0 Grasp and switch on by a condition. Incantations at the Crossroads cauldron | Incantations open the Surface route and more | **A budget of meta perks**: you choose a loadout, and raising the budget *is* the progression. **New routes come from things gathered on runs** |
| **Dead Cells** | Runes from set elites: **permanent abilities that open alternate paths** and new biomes. Boss Stem Cells: chosen difficulty | Boss Cell doors open only with enough active cells and hold shops, treasure or new exits | **Exploring opens new routes, not more damage.** Difficulty you choose opens doors |
| **Rogue Legacy 2** | Heirlooms found in puzzle rooms are movement abilities that **unlock the next biomes**; manor upgrades with gold | Heirlooms | **A found ability is the key** |
| **Enter the Gungeon** | NPCs rescued from cells (with keys found on runs) open shops in the Breach hub; Hegemony Credits from bosses (doubled for a hitless boss) buy unlocks | Rescues, credits | **People you save on a run make the hub richer** |
| **Spelunky 2** | Mama Tunnel builds a shortcut when you bring her items on **three separate runs** (money, a bomb, a rope, a weapon, a mount...) | Shortcuts | **Deliveries over several runs build a lasting shortcut** |
| **Cult of the Lamb** | Followers rescued on crusades join the base; base upgrades help crusades | The base | home and run feed each other |
| **Darkest Dungeon** | Heirlooms brought back upgrade the Hamlet. The region lock was removed to make players visit varied zones | Upgrades | **Don't force grinding one zone** |
| **Path of Exile (Atlas)** | Atlas passive points from finishing maps shape the endgame | The Atlas tree | **What you have done steers what you find** |

**On meta-progression itself.** Writers on roguelite design split it into *vertical* (permanent stat power) and *horizontal*
(more options: weapons, routes, characters). Vertical meta power makes early runs feel like grinding to unlock, and enough of it
flattens the challenge. Horizontal meta keeps the challenge honest and runs varied. Hades mixes them, but keeps the Mirror small
and lets the Pact take it back. **For us horizontal fits better**: raid tiers are tuned to the measured kits by gear score, and
hidden power from exploring would break that tuning.

## 4. Three directions

### A. "The land finds the way; the raid opens the land" (recommended)

Keep the map plan's direction C (a bigger home world, raids behind the portal), and give the three places one loop.

**4.1 Traces: the land opens the portal (the user's idea).**
- A **Trace** is an item: something of a place the portal can follow into the Mist. A wolf's fang from the old den, a lock of moss
  from the barrow, a troll's charm. It is the same kind of item the raid runes are: chosen at the portal, used up when the raid
  starts. **It opens the land's raid at the Trace's tier.** The gear floor stays.
- **Where Traces come from follows the map plan's rings:**

  | Tier | Where its Trace is found | How |
  |---|---|---|
  | I | the Misty Woods land nearest the Haven | the **first one is certain** (the portal asks for it in a story beat; the first boundary stone's place holds it). Then elites, camps and finds in the near woods: common, about one per 8-12 minutes out [E], with a **pity counter** (a Trace at the latest on the 4th elite without one [E]) |
  | II | deeper in the Misty Woods land, or the Moss Marsh side | guarded sites (a camp, a barrow) that refill every few days [E] |
  | III | the Troll Valley land (the outer ring) | as II, harder |
  | IV-V | Frostpeak and the far edges | sites, and **two-part Traces** (a part from each of two lands, as Minecraft's eyes and Diablo II's keys) |

- **Sustain, so nobody gets stuck** (Path of Exile 2's lesson): a tier's raid boss gives a Trace for that tier about half the
  time [E], and caches sometimes give a lower one. Every Secure land adds one to the tithe now and then (Territory).
- **The Trace shapes the raid** (Nightingale, Path of Exile, Hades' Heat). *Where* it was found sets the raid's tale: its rumour,
  its set piece, sometimes its boss. That fits pillar B ("every raid a small fairy tale"): "the fang from the old den leads the
  portal to the wolf-mother's lair". A Trace from a **Slipping or blighted** land is darker: a harder raid with more loot, like
  Heat. The first clear of a darker raid pays a one-time bounty, as Hades does.
- **Rarity belongs to the special Traces** (a boss's lair, a dark Trace), not to the plain way in. A rare drop as the only door
  to tier I would make the start a grind. That is the one change recommended to the user's idea.

**4.2 Ways: exploring gives raid options (the roguelite layer).**
- Each land teaches the portal **Ways** for its raids: found places, finished land arcs and rescued people's knowledge. Examples:
  "Know the paths" (the stream lines show on the raid map), "Old caches" (one cache marked from the start), "A second door" (+1
  exit stone), "Early dusk" (+1 minute before the first danger stage), "A friend in the woods" (the raven scouts the first
  minute).
- At the portal you choose Ways **within a budget**, as Hades II's Arcana within Grasp. The **ward level becomes that budget**
  (Ward I: 2 points, and so on [E]), so the Purified Essence that pays for the ward keeps its job.
- Ways are **utility, listed on the portal card, and capped**. Any power is scoped to that land's raids, as Elden Ring's blessing
  is to its realm. This keeps the tier tuning true (gear-tier memory: "no hidden" power).
- Later, a land can teach a **tool** that opens sealed ways *inside* raids: a rope for cliff routes, a light for dark barrows, a
  ferryman's token (Dead Cells runes, Rogue Legacy heirlooms). Act II's snow door is already this kind of door.

**4.3 The raid opens the world.**
- **The Mist recedes**: a tier's first boss kill pushes the Mist back at home and opens the next land ring (Valheim, Enshrouded).
  The forest wall built in prototype step 1.3 becomes that edge. This gives the map plan's "opened ring by ring" its trigger.
- **Rescues settle in the lands**: a freed person can run an outpost or a ferry, or teach a Way (Gungeon, Cult of the Lamb).
- **Raid materials build land shortcuts**: a bridge, an overpass, a ferry, delivered over several raids (Spelunky 2's tunnels).
- **Territory stays**: burning the rot's heart on a raid still breaks a forest push. Holding land gives the tithe and Traces.

**4.4 Each place has its own job.**

| Place | Its job | Only here | Not here |
|---|---|---|---|
| Meadows (home) | people, building, crafting, story between outings (Hades' House) | buildings, residents, Ways chosen, the ward | Traces, essence |
| Lands | discovery, holding land, finding the way | **Traces**, Ways learnt, land goods in bulk (tithe, gathering), tame animals, land arcs | Cursed Essence (the GDD rule stays: "at home it would be free"), tier power materials |
| Raids | risk, power, rescue, bosses | Cursed Essence, tier materials, gear, rescues, the Mist pushed back | the steady stock of basic goods: raids still give some, but the lands are the steady source [E] |

**A target for the loop [E]:** home stays at about half of the first two hours (the existing target in
`CampaignAudit_2026-11-23.md`). Of the time away, about a third goes to the lands and two thirds to raids. Measure it with
`PlaytestLogger` (`RegionEntered`, `PlaceFound`, raid times).

### B. Raid gates out in the lands

Raids start at gates found out in the world (V Rising- or Diablo-style dungeons). Walking there *is* the exploring, and the key is
being there.
- Good: exploring comes naturally.
- Bad: the portal stops being the voice and heart of the story; long walks before every raid; it needs fast travel.
- The map plan already keeps this as an *option* ("a lit land may get a raid gate at its far edge as a second way in"). It fits
  on top of A later.

### C. Drop the big world; put exploring into the raid map

Home plus raids only, with a Hades- or Path of Exile-style map of raid nodes as the "world".
- Good: the cheapest, and a pure roguelite.
- Bad: it throws away the map plan the user asked for, and the pleasure of a home world. Pillar A (a home worth protecting)
  loses its land.

**Recommendation: A**, with B kept as a later option, as the map plan already says.

## 5. Pitfalls and their guards

| Pitfall (seen in) | Guard |
|---|---|
| Key drought (Path of Exile 2) | the first Trace of each tier is certain; a pity counter; raids give Traces back; Secure lands tithe them |
| Chores before fun (WoW attunements) | a Trace is an item, not a per-character flag; plain Traces are common; travel to lit boundary stones |
| Backtracking: walking to the near woods at tier IV | lower Traces come back from higher raids' caches; plain Traces for old tiers sell or craft cheap |
| Breaking the tier tuning | Ways are utility, shown on the card, capped by the ward budget; power only inside that land's raids |
| One more currency (11-13 review) | Traces are raid-rune items the portal already takes; the ward keeps Purified Essence; no new bar |
| New systems on top of new systems (12-10 deep dive chose "add no new system" for home time) | Traces reuse the rune item and the portal window. Ways are the one new system: they wait until the loop test shows Traces work |
| Co-op | one Trace opens the way for the whole party; each player finds their own (personal loot) |
| The campaign budget (systems enter through story) | the portal voice introduces Traces ("I need something of the place to find it"); the first one is a story beat |
| Lands that are dull to walk | the map plan's dull-walk rule; Traces come from *play* (elites, camps, places), not from gathering nodes |
| Unclear progression (Moonlighter review) | the portal window and the journal show which Trace opens what and where to find it; no new HUD marker |

## 6. What changes if A is chosen

- **Map plan.** Add step **1.5, a loop test in the prototype**, before step 2: Traces from the prototype land's elites and places,
  the tier I gate, a Trace's origin picking the raid's tale, and one playtest with logging. Ways follow once that works. Step 6 (lands) then lists each land's Traces and Ways.
  Step 4's World Edge gets a per-ring state, so the Mist edge can move.
- **Raids.** `RaidDifficulty` gets the Trace it needs beside `wardLevelNeeded` (which moves to the Ways budget).
  `RaidLauncher.CheckWard` becomes a Trace check. The preparation window shows a Trace slot as it shows runes. A Trace's origin
  picks the raid's tale through the existing rumours, omens and set pieces.
- **Items.** A Trace is an `ItemDefinition` like the runes, with the raid and tier it opens and an optional modifier.
- **Ways.** A small definition asset per Way, with effects as `RaidStatModifier` (already used by the runes). It is learnt from
  places and arcs and chosen at the portal.
- **Territory.** Secure lands sometimes tithe a Trace; blight darkens Traces; burning the rot's heart stays.
- **Loot.** Land elites and places get Trace drops through the existing `LootTable` assets, with a pity counter in the save.

**Effort [E]:** Traces with the gate and drops, 3-4 days; Ways with the budget, about a week; the Mist receding per ring,
2-3 days; Territory hooks, 1-2 days.

## 7. Open questions for the user (recommended answer first)

**Answered 2026-12-11.** The user: "I agree with the recommended. Not sure if raids should give less resources, but let's try
lowering it a little bit. We can always tune that later." So:
- every answer below is the recommended one;
- for question 6, raids give **a little** less of the basic goods. It is one tunable number, not a rework of the raid loot.
Map-plan step 1.5 (the loop test) comes next.

1. **Which direction?** Recommended: **A**, "the land finds the way; the raid opens the land". Others: B (raid gates out in the
   lands), C (drop the big world), or keep things as they are.
2. **Does tier I need a Trace?** Recommended: **yes, but common and certain the first time.** Rarity is kept for special and dark
   Traces. Other: tier I stays free; Traces start at tier II.
3. **Does the Trace replace the ward-level gate?** Recommended: **yes. The ward level becomes the budget for Ways**, and still
   costs Purified Essence. Other: keep both gates.
4. **How strong may Ways be?** Recommended: **utility only, shown on the card, with any power only inside that land's raids.**
   Other: small general power, in Hades' Mirror style.
5. **What opens the next land?** Recommended: **the first boss kill at a tier pushes the Mist back.** Other: story beats only.
6. **Do raids still give basic goods?** Recommended: **yes, but less**; the lands become the steady source. Other: unchanged.
7. **Name.** Recommended: **Trace** ("something of the place the portal can follow"). Others: Waymark, Scent, Token. "Rune" is
   taken by the raid runes, and Inscriptions must never be called runes.
8. **When?** Recommended: **a loop test in the prototype (step 1.5) before map-plan step 2**, so the lands are designed around
   it. The paused GPU measurements of step 1.4 come first or after, as the user prefers.

## Sources

Valheim
- [PC Gamer: Valheim boss fights guide](https://pcgamer.com/valheim-boss-fights-guide)
- [allthings.how: Valheim progression, every biome, boss and key drop](https://allthings.how/valheim-progression-guide-every-biome-boss-and-key-drop/)

Enshrouded
- [Enshrouded wiki: Flame Altar](https://enshrouded.wiki.gg/wiki/Flame_Altar)
- [games.gg: Enshrouded progression guide](https://games.gg/enshrouded/guides/enshrouded-progression-guide/)

Moonlighter
- [PC Gamer: Moonlighter review](https://www.pcgamer.com/moonlighter-review/)
- [RPGamer: Moonlighter review](https://rpgamer.com/review/moonlighter-review/)

Hades II
- [GamesRadar: how to get to the Surface in Hades 2](https://gamesradar.com/games/hades/hades-2-surface-ward-incantation)
- [GameSpot: Hades 2, reaching the Surface and surviving](https://gamespot.com/gallery/hades-2-surface-wards-survive-guide/2900-5381/)
- [Maxroll: Hades 2 Arcana guide](https://maxroll.gg/hades-2/guides/hades-2-arcana-guide)
- [Destructoid: Hades 2 Arcana cards, how they work](https://www.destructoid.com/hades-2-arcana-cards-how-they-work-and-how-to-get-more/)
- [Exitlag: Chaos in Hades 2](https://www.exitlag.com/blog/chaos-hades-2/)

Hades
- [Prima Games: Mirror of Night and the Fated List](https://primagames.com/gaming/hades-guide-mirror-of-night-upgrades-fated-list-of-prophecies)
- [PC Invasion: House Contractor](https://www.pcinvasion.com/hades-guide-house-of-hades-house-contractor-upgrades/3)
- [RPG Site: Pact of Punishment, Heat and rewards](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)
- [TheGamer: Heat and Pact trivia](https://www.thegamer.com/hades-heat-pact-punishment-trivia/)
- [GamesRadar: Hades Erebus chambers](https://gamesradar.com/hades-erebus-chambers)
- [Tom's Guide: Supergiant interview](https://www.tomsguide.com/features/hades-exclusive-interview-supergiant)
- [Game Developer: narrative rewards in Hades](https://gamedeveloper.com/design/how-supergiant-weaves-narrative-rewards-into-i-hades-i-cycle-of-perpetual-death)
- [VICE: how Hades made the genre accessible](https://www.vice.com/en/article/how-hades-made-a-genre-known-for-being-impossibly-hard-accessible)

Dead Cells
- [Dead Cells wiki: Runes](https://deadcells.wiki.gg/wiki/Runes)
- [TrueAchievements: obtaining the 1st Boss Stem Cell](https://www.trueachievements.com/game/Dead-Cells/walkthrough/8)

Rogue Legacy 2
- [GameSpot: Rogue Legacy 2 review](https://Gamespot.com/reviews/rogue-legacy-2-review-grand-lineage/1900-6417870/)
- [NME: Rogue Legacy 2 review](https://www.nme.com/reviews/game-reviews/rogue-legacy-2-review-3220102)

Enter the Gungeon
- [Gungeon wiki: NPCs](https://enterthegungeon.wiki.gg/wiki/NPCs)
- [Gungeon wiki: Hegemony Credit](https://enterthegungeon.wiki.gg/wiki/Hegemony_Credit)

Spelunky 2
- [PC Gamer: every shortcut in Spelunky 2](https://www.pcgamer.com/how-to-unlock-spelunky-2-shortcuts-levels)

Minecraft
- [Beebom: how to make an Eye of Ender](https://beebom.com/how-make-eye-of-ender-minecraft)

Diablo II and Diablo IV
- [Maxroll: Diablo II ubers explained](https://maxroll.gg/d2/meta/ubers-explained)
- [Maxroll: Diablo IV Infernal Hordes](https://maxroll.gg/d4/resources/infernal-hordes)
- [PC Gamer: Infernal Hordes, compasses and Abyssal Scrolls](https://pcgamer.com/games/rpg/diablo-4-infernal-hordes-compass-abyssal-scrolls)

Path of Exile and Path of Exile 2
- [Sportskeeda: sustaining waystones in Path of Exile 2](https://sportskeeda.com/mmo/path-exile-2-poe2-sustain-waystones-how)
- [Maxroll: Path of Exile 2 Atlas tips](https://maxroll.gg/poe2/getting-started/atlas-tips-and-tricks)
- [poewiki: Atlas tree](https://poewiki.net/wiki/Atlas_tree)

Nightingale
- [PC Gamer: Nightingale realm cards](https://pcgamer.com/nightingale-realm-cards)
- [GameSpot: Nightingale realm cards crafting guide](https://gamespot.com/articles/nightingale-realm-cards-crafting-guide/1100-6521181/)

Last Epoch
- [Maxroll: Last Epoch dungeon guide](https://maxroll.gg/last-epoch/dungeons/dungeon-guide)

V Rising
- [GamesRadar: V Rising boss locations](https://gamesradar.com/v-rising-boss-locations-map-rewards-blood-carriers)

World of Warcraft
- [Warcraft wiki: Instance attunement](https://warcraft.wiki.gg/wiki/Instance_attunement)
- [Engadget: attunements and why they must never return](https://www.engadget.com/2012/07/05/attunements-and-why-they-must-never-return/)

Elden Ring
- [Elden Ring wiki: Scadutree Fragment](https://eldenring.wiki.fextralife.com/Scadutree+Fragment)
- [GamesRadar: Scadutree Fragments](https://www.gamesradar.com/games/action-rpg/shadow-of-the-erdtree-scadutree-fragments)

Darkest Dungeon
- [Darkest Dungeon wiki: Heirlooms](https://darkestdungeon.wiki.gg/wiki/Heirlooms)

Cult of the Lamb
- [PC Gamer: Cult of the Lamb followers](https://pcgamer.com/cult-of-the-lamb-followers)

Meta-progression
- [GameBrief: meta-progression](https://www.gamebrief.net/glossary/meta-progression)
- [ModDB: meta-progression](https://www.moddb.com/features/meta-progression)
