# Gameplay systems analysis (2026-12-10)

This document looks at every gameplay system in Safe Haven. The work was split into 12 groups: the whole game, player combat, enemies, the raid loop, items and crafting, survival, building and defence, people and the Keeper's view, companions and animals, quests and story, progression, and co-op with UX. Four more systems were found late and analysed on their own (section 4).

**How it was done.** For each group an analyst read the code, the design docs (the GDD, ARCHITECTURE.md and the review docs in `Docs/`), the memory notes and the playtest logs. The analyst then compared each system with similar games. A second, skeptical reviewer checked every finding against the code and against past decisions and your rulings. The reviewer marked each finding as confirmed or adjusted, dropped some, and added new ones. A final critic then read all groups together to find duplicates, contradictions and the best moves. The four late systems were checked only by their own analyst.

**What this is not.** No playtest was run for this analysis. Most systems are built but have never been played, so many findings say "play first". The log numbers come from your own runs. Some logs also contain agent probe sessions and cheat use, and the reviewers flag this where it matters. The only clean long run is `20261121-151353` (304 min, no cheats).

**Words used below**
- **Raid / extraction:** a timed trip through the portal. You keep what you carry only if you get out ("extract") at a stone.
- **Tier:** a difficulty and gear level (I-V). **Kit** is the gear you bring, and **gear score** is its total.
- **Poise / stagger:** a hidden toughness bar. When it breaks, the creature reels and takes extra damage.
- **I-frames:** the short moment in a dodge when you can't be hit.
- **Telegraph / tell:** a warning (a ground mark or an animation) that shows a blow is coming.
- **Elite / affix:** a stronger creature with a named extra trait, such as Ironhide.
- **Damage sponge:** an enemy with so much health that the fight drags.
- **Nemesis:** a named enemy that remembers you and grows (the Lost).
- **Telemetry / log rows:** the lines the game writes to the playtest CSV.
- **Boon / buff:** a timed bonus from food, rest or a building.
- **Soak test:** leave the game running with no input and see what breaks.
- **HUD:** the always-on screen overlay.
- **Priority:** P1 = do first, P3 = later. **Effort:** S = small (hours), M = medium (days), L = large.
- **Verdict:** *confirmed* (the reviewer agreed), *adjusted* (the reviewer corrected facts or the recommendation, and the text here uses the corrected view), *added by reviewer* (a new finding from the reviewer), *unverified (self-checked)* (late systems; no second reviewer).
- **Depth / cost to player (1-5):** depth is how much play a system offers. Cost is how much the player must learn or manage to use it.

## 1. Summary

### The state of the game

- **Wide, but mostly unplayed.** Safe Haven now covers more ground than most of the games it is compared with. It has Valheim-style survival and building, extraction raids with a bag and a clock, a light colony, a nemesis layer, chosen difficulty, horses and beasts, co-op, and a voiced story to the end of Act II. The weak point is not missing systems. Most systems were built in a few weeks and never played. About ten of them were built 12-04 to 12-08, after your last full-screen session on 12-03 ([whole-3](#whole-3)).
- **Where real data exists, it points to a few clear problems.**
  - The first raids are deadly: 3 of 6 full-screen new games died in combat on raid 1 ([whole-1](#whole-1)).
  - A full bag ends raids: 13 of 26 long-run raids ended with every slot used ([whole-2](#whole-2)). Ore swung at a full bag is lost: a feed line says "left behind", but nothing drops to come back for ([items-4](#items-4)).
  - Home takes 67% of active time, and 36% of that is spent in windows and 23% standing still ([whole-6](#whole-6)).
  - Side reasons to raid are skipped: 68 of 79 skipped sites were never reached, and 0 of 31 revealed caches were opened ([whole-7](#whole-7), [raids-v1](#raids-v1)).
  - The same three events open most Woods raids ([raids-4](#raids-4)). The Lost escape in every raid and are never laid to rest ([enemies-v1](#enemies-v1)).
- **Layers overlap.** Each rank asks for two picks, the home is threatened from six sources, five senses warn of the same creature, a weapon has five layers of identity, and work speed is a sum of many tiny percentages. These are merge and simplify problems, not missing features.
- **The core loop fits a sitting.** One loop is about 14 minutes at home and a 6-7 minute raid. The median full-screen session was about 24 minutes, and load times are short.
- **What already works well and should be kept:**
  - Loss with a story (death rules, the safe pocket, the cairn, the Lost).
  - Raids as small fairy tales by sheer content (41 events, 37 rumours, 16 set pieces).
  - People who arrive through the story and each open a workplace.
  - A Haven that runs itself between raids, and home attacks that are warned.
  - The game's own telemetry, which made this analysis possible.
- **Next: a short, disciplined stretch.** First one logging batch. Then fix the bugs that lose items or progress, make a handful of data-only fixes, and answer one decision sheet. After that, playtest in order: first raids, matched-tier combat with the Heartroot, the hands-off Haven, defence, companions, and tier III.
- **Nothing should be removed outright.** The proposals below merge or move jobs into places that already exist. Of the four late systems, none calls for new building. The spirit bonds already are the "folk laws" layer that [enemies-9](#enemies-9) proposes.

### Top 15 moves

| # | Move | Kind | Systems (findings) | Effort | Why |
|---|---|---|---|---|---|
| 1 | One logging batch before the next playtest build | Logging | Combat, items, raids, the Lost, companions, Haven: [whole-v2](#whole-v2), [combat-v1](#combat-v1), [items-9](#items-9), [raids-7](#raids-7), [raids-v2](#raids-v2), [enemies-v1](#enemies-v1), [companions-7](#companions-7), [companions-v1](#companions-v1), [quests-8](#quests-8), [whole-5](#whole-5), [enemies-4](#enemies-4), [whole-3](#whole-3) | S (M with the Creatures view) | The next session can only judge what it logs. These are only Note calls, with no gameplay change and one compile. One playtest then answers about 15 "tune after data" findings. Add the [enemies-4](#enemies-4) summon and elite cheats in the same pass. |
| 2 | Stop things vanishing | Bug fix | Gathering, Haven deliveries, homecoming card: [items-4](#items-4), [people-v1](#people-v1), [coop-v1](#coop-v1) | S | Ore swung at a full bag is lost (only a feed line says so). Ring yields, tiding goods and gifts are dropped when the chests are full. The homecoming card can expire while hidden. These must be fixed before the [people-1](#people-1) soak, or the soak will count these losses. |
| 3 | Autosave at home, and save when the window closes | Bug fix | Saving: [coop-1](#coop-1), [coop-v2](#coop-v2) | S | A crash or a closed window after an hour of building loses all of it. |
| 4 | First raid: any return finishes the gold quest, then retest, then gentler spawns if still deadly | Data fix + retest | First raid: [quests-v1](#quests-v1), [quests-1](#quests-1), [raids-2](#raids-2), [whole-1](#whole-1) | S | Half the logged first raids ended in a fall, and the story then waited for an extraction. The spawn list keeps the death rule intact, where a grace would bend it. |
| 5 | One matched-tier combat playtest: camera A/B, one bow raid, one staff raid | Playtest | Combat: [combat-1](#combat-1), [combat-2](#combat-2), [combat-7](#combat-7), [combat-3](#combat-3), [whole-5](#whole-5) | S | Three rounds of combat work were judged only at tiers you had outgrown, where fights never ask for the full moveset. |
| 6 | Light the Glint, Hoard and vein reveals, and say what they may hold | Small build | Stage reveals: [raids-v1](#raids-v1), [raids-3](#raids-3) | S | The richest loot in a raid is the only raid place with no god ray, so nobody reaches it. |
| 7 | Event variety as data | Data | Raid events: [raids-4](#raids-4), [raids-5](#raids-5) | S | Repetition costs Pillar B the most. The fix is earlier event time windows, a "met lately" penalty, and choices priced in what really binds. |
| 8 | The Lost: cap their health, limit escapes, play one by hand | Rule change + playtest | The Lost: [enemies-2](#enemies-2), [enemies-v1](#enemies-v1), [enemies-4](#enemies-4) | S | As built, the nemesis grows into a damage sponge and can never be resolved. |
| 9 | Repairs: round once per material, and show the Mend-all cost | Rule fix | Durability: [items-1](#items-1), [items-v1](#items-v1) | S | This is plain arithmetic. Frequent menders pay almost full price, and the bench text describes a wear rule that no longer holds. |
| 10 | Hands-off Haven soak, then a short Haven session with a checklist | Playtest | People, Keeper's view: [people-1](#people-1) | S | It tests your light-management rule directly and decides whether automation or new verbs come next. |
| 11 | One short decision sheet for you | Decisions | [people-2](#people-2), [building-3](#building-3), [whole-8](#whole-8), [raids-1](#raids-1), [whole-v1](#whole-v1), [enemies-1](#enemies-1), [quests-v3](#quests-v3), [quests-2](#quests-2), [whole-6](#whole-6), [progression-1](#progression-1), [quests-5](#quests-5) | S | Six questions block or shape the builds: customs, the full bag, the Brukam toll, the first-two-hours dive, the rank-10 skill cards and the Act III outline. |
| 12 | Name the season and the festivals where words already appear | Readout | Seasons: [survival-1](#survival-1), [survival-v1](#survival-v1) | S | A 13-hour year changes water, forage and the cold without ever saying so. Festivals can pass while you are away. |
| 13 | Two companion rule fixes before their first play | Rule fixes | Companions, animals: [companions-2](#companions-2), [companions-6](#companions-6) | S | Rumours to recover lost companions and animals eat the base rumour slots, and the same creature can be announced twice. |
| 14 | One tier III session, and skill pace measured on clean sessions | Playtest + measurement | Progression: [progression-v3](#progression-v3), [progression-v2](#progression-v2) | S | No real run has reached tier III, so everything above tier II is calculated, not measured. |
| 15 | Fix the wrong journal rule and teach the mid-game on picture cards | Content pages | Journal, Haven: [building-v1](#building-v1), [building-5](#building-5), [quests-4](#quests-4), [coop-5](#coop-5) | S-M | Let the playtest judge the systems themselves, not whether anyone could find them. |

### Play first

| System | Why | What to watch |
|---|---|---|
| Combat at a matched tier (moveset, camera, bow, staff, stealth openers) | Three rounds of changes were judged only at tiers you had outgrown. Feel over numbers needs a session played by hand. | Heavy share (below about 7%?). Refused dodges and why (cooldown or stamina). Any skill above 50% of skill damage. Crowds leaving the frame at combat distance. Ambushes versus being spotted. Rune-art use. Whether the bow earns its slot. |
| The first three raids of a fresh game | The 11-27 game began with 2 deaths and 1 quit. Tier I and the stone burst changed on 12-03, and [quests-v1](#quests-v1) changes the gold line. | Extractions versus falls versus quits. Which creature killed. Whether the story moves after a fall. The bag at the end, and the reason for going home. |
| The Heartroot (current version) | Its data has changed three times since its one try by hand. | 6-10 minutes. No damage kind above 35%. At least one topple each from parry, Rootlings and fire. A friend who is told nothing about the braziers or the Rootlings. |
| The hands-off Haven and the Keeper's view | This tests light management directly and decides between more automation and more verbs. | Share of idle people while work waits (under 5%). Anyone hungry while food is in the chests. Torches dark while charcoal is stored. Lost goods. Alerts that read as noise. Decisions per hour. Home time against the earlier 58-72%. Whether the grid is used. |
| The defence loop (breaches, war bands, guards, corruption nights, prowlers, falls at home) | Built in separate pieces and mostly unplayed. [building-2](#building-2) and [whole-9](#whole-9) pull in opposite directions until it is played. | Your share of band kills. Waves that feel like filler. Threat warnings per home day. Falls at home and lessons lost. Whether walls and posts change the outcome. |
| Raid companions, callings, the hound, the raven, horses and carts on raids | Built 12-04/05, after your last full session. The tuning findings all wait on it. | Revives per raid. The hound's damage share against the companion's. Duplicate warnings. Whether the horse or cart came home and what it carried. Recovery rumours pushing other rumours out. |
| Oaths, milestones and customs at rank-up | Built 12-08 and unplayed. The customs question is easier to answer after seeing both picks at once. | Whether the oath window reads as a real choice. Ceremonies landing on the same homecoming. Customs picked or ignored. The Homestead to Hamlet time (over 90 min?). |
| Tier III and above | No real run has reached it. | Gear score against the recommended score. Melee level against the portal's open tiers. Crafting level when Trollstone arrives. Omens taken when overgeared. |
| Seasons and winter | Built in every scene and unplayed. The cold at home may become a chore. | Chilled at home versus in raids. Trips to the fire. Frozen and flooded routes. Festivals missed while away. Fields in winter. |
| Controller, and a second co-op evening | Full pad support and the 11-29 co-op fixes are built and unplayed. | Windows where the pad cursor feels slow. A guest's kit tier against the raid tier. Quest steps that wait while visiting. Whether guests miss the home story. |

### Remove / merge / simplify shortlist

Nothing here is removed without your decision. Each row keeps what the system does and moves the job to a place that is already built.

| What | What it does now | Where its job goes | Why |
|---|---|---|---|
| Offering new customs at rank-up ([people-2](#people-2), [whole-8](#whole-8), [building-3](#building-3)) | At Hamlet, Village and Haven you owe one of three small numeric trades. They are offered only inside the Keeper's view. | The rank's one pick is the oath. If you want customs, they come back as rule-changers (Open Door, Charcoal Burners, Wardens' Rota) that a person brings at a homecoming, as the approved research proposed. A setting keeps the code, the data and the customs already settled in saves. | Two permanent picks per rank go against light management and your "one pick a rank". All six built customs are numbers. |
| The Troll Runt's theft ([enemies-8](#enemies-8), [enemies-6](#enemies-6)) | A second thief. About one Troll Valley roamer in four steals. | The Tusse keeps theft. Its counter is the "steel binds" law in [enemies-9](#enemies-9). The Runt stays in the Valley as a dirt-throwing pelter. | It reads as an annoyance, not a fairy-tale beat. |
| Editing in the Who-does-what grid ([whole-10](#whole-10)) | A people-by-trades grid where you can set jobs. | Jobs are set in talk, on the resident page and with the Keeper's portrait picks. The grid still shows levels and passions. Ask first. | Your rule against per-person work grids. |
| Four history feeds and two "Raids" tabs ([people-9](#people-9), [coop-12](#coop-12)) | The keeper's log forgets on load. Haven › Raids and Journal › Raids mean different things. | One saved list, shown in Journal › Messages (with a Home filter) and on the Chronicle's "Lately" shelf. The Keeper's L opens the same list. Haven › Raids becomes "Readiness". | One place to look, and nothing lost on load. |
| Finer-make recipe rows ([items-8](#items-8)) | 27 extra recipe rows for the same items. | A material chip on one recipe row cycles plain, Hardwood or Elderwood with its +Fine%. Recipes, saves and worker orders stay as they are. | Shorter lists, with the choice shown where it is made. |
| Daily pat and groom bonuses ([companions-8](#companions-8)) | +3 bond (hound) and +8 bond (horse), once a day. | One press when the horse and the hound meet you at the portal counts that homecoming's bond. Idle loss stays, and the Paddock, a Stablehand or a filled trough already answer it. | Daily chores go against light management. |
| Omens on offer from the start ([raids-7](#raids-7)) | A difficulty knob before you know the tier. | Shown from the first extraction at each tier. The readiness note suggests an Omen when your gear is ahead ([combat-1](#combat-1)). | It works like Hades, which holds back its Pact until the first clear. |
| Duplicate creature warnings ([companions-6](#companions-6)) | The hound and the horse can each announce the same wolf, with two lines and two sounds. | One shared "already announced" set, owned by MinimapSightings. Whoever notices first speaks. | Less noise. |
| Stags in HomeHunting (late find, [gap2-3](#gap2-3)) | Stags can appear 30-48 m from the ward from day one, dropping tier 3 Thick Hide. | Stags stay in the three grove and woodland zone bands. | The best hide should cost a walk toward the wolves (Pillar C). |

## 2. How Safe Haven compares

Each row merges what the groups found for that game. "(from knowledge)" marks claims that had no source link. Sources are listed in section 7.

| Game | What it does better | What we do better |
|---|---|---|
| **Valheim** | Food is a baseline with no hunger nag. Each biome is known by its own creatures and fish, and its water has a creature (the Leech). Raids follow boss progress. Comfort keeps adding Rested time. Repair is free at the station that made the item. Set bonuses read as roles (Troll for sneaking, Root for the bow). Sneak attacks decide an opening (3x, knives higher). A fresh character joins any friend's world at once. World modifier presets, a timed autosave with backups, and boss drops that point to the next biome. | Well Rested lasts the whole raid with no sitting ritual, and death costs no skill. Much richer enemy AI and senses. Gathering noise feeds raid danger. Seasons that change the maps. Breaches are warned and started by you (Valheim raids are random and can't be escaped). Crafting draws on chests and carts. A written story with real people. Raid saves work like a transaction. Far more accessibility options. |
| **Enshrouded** | Flame Altar levels are short checklists. Comfort lengthens Rested to high totals. Spires chart their area and become travel points. Rune upgrades keep a favourite piece useful, and recycling returns the upgrade currency. Newcomers join a long-running world and skip tutorial quests. Lasting permission groups. Long recipe lists split on purpose. | The Haven is threatened, defended and lived in. Altar results are fixed in advance with stated prices. Each player keeps their own Haven and story. The land changes with the story (mist and colour return). Clearer tier identity for weapons and armour. |
| **V Rising** | A small, readable ability kit with no second resource. One camera distance in and out of fights. Every weapon type at every material tier. Each V Blood boss has its own gimmick and hands out its own recipes. Relaxed, Normal and Brutal presets up front. Servant hunts as clear income choices. | Stamina, guard, parry, poise and backstab depth. Ground warnings with patterns. The Heartroot's three routes to an opening. No hidden gear-level damage modifier. No castle decay. Durability you can read. |
| **Hades / Hades II** | Power moves are a hold with a clear charge cue. Repeat bosses get new moves under Heat. The Pact opens after the first clear and pays bounties per Heat level. Death moves the story on, and dialogue reacts to how you died. A short hub visit where news arrives one place at a time. The Fated List gathers small goals. Each currency has one place. Training in the hub. | Positional depth (backstabs, guard counters, enemies that learn). A home that grows and persists. Extraction stakes. Omens and Fates pay in world state. New systems are taught when they appear (the TRY IT card and journal pages), which critics say Hades II lacks. |
| **Diablo IV** | One evade with clear charges. The same view distance in fights. Difficulty tiers that pay players to stay challenged. Codex aspects follow you onto new gear. Group play at any level with per-player scaling. A controller-first UI. Saves kept on the server all the time. | The dodge is skill expression (perfect dodge, steering behind, weight styles). Healing is committed and costs supplies. No gambling in crafting. No hidden scaling: the gap is shown. Calmer windows and a HUD that shows only what the moment needs. |
| **Path of Exile 2** | A dodge roll with no cooldown or cost. A visible heavy-stun bar. Rarity and quantity as separate levers, read on the waystone before a run. Public lessons on modifier stacking: stacked defensive mods were cut because they made fights "exponentially" long. | A parry and block layer, and enemies that answer back. Poise shown by default. Fewer, calmer elite affixes, each with a written answer. Every run carries its own story instead of a modifier grind. |
| **Elden Ring** | The heavy attack has its own button, the guard counter is easy to find, and stance breaks are taught because fights need them. Throwing pots, including setup pots (Oil Pot: +50% to the next fire hit). Boss openings are visible targets (Rennala's students). Summons and Torrent are simple (revived for a flask charge). | Telegraphs readable from above. Crowd fairness rules. Creatures never read the healing input. Extraction stakes. Companions feed your own combat, and they have bonds and personalities. |
| **No Rest for the Wicked** | One system for weapon add-on moves (runes slotted into weapons, paid with Focus), with one input. Dodge cost tied to weight. It is the reference feel you asked for. | Enemies learn repeated backstabs. More context attacks. A typed skill bar with setup and payoff. Stealth. |
| **Escape from Tarkov** | Value per slot makes a full bag a real swap choice, with one sure keep (the secure container). Loot that doesn't fit stays in the world. Traders are open from the start, and loyalty grows through their own tasks. Bigger backpacks are bought early, and leaving early is recorded apart from death (both from knowledge). | Gear taken in is kept, with wear. The briefing tells the truth. The Lost let you win a loss back. Barter with coin as the balance, and folklore traders. Gentler losses. |
| **Arc Raiders** | Map conditions and night raids raise loot value. Exits close on their own timers, so leaving stays a live choice. Free loadouts soften early deaths. It measured its key-bought exit (40% of playtest extractions) and tightened it. | A seeded briefing before you commit. A held circle instead of a lift wait. A results screen tied to home goals. The Waystone Shard still needs a contested hold. PvE fairy-tale content and a home. |
| **Dark and Darker** | Extraction is something you find. Lockpicks are a scarce resource or a class perk. Sound is the main information, with no outlines through walls. | Locks always open, and noise is the risk. Stealth readouts for solo players. Gentle, Normal and Harsh death rules. PvE and solo friendly. Rescues, and sending people home through a held stone. |
| **Darkest Dungeon** | One stated goal per expedition. A full inventory forces a clear discard choice. Few, strong quirks with a priced removal. The roster is chosen right before embarking. Level mismatch is a stated rule. The narrator speaks during expeditions. Camping is a deliberate stop. | Real-time raids with stages and events. Marks with story ways back. No permadeath losses, and permanent written people. No stress micromanagement. The portal's voice is a character in the plot. |
| **Monster Hunter** | Monsters with lives of their own (they limp to the nest and sleep, and fight each other in turf wars). Several routes to a topple. Arena quests that test one creature at a time. | Ground telegraphs that encode the answer. Crowd pacing for many small foes. Stealth based on sight and sound. |
| **Middle-earth: Shadow of Mordor / War** | Nemeses have weaknesses and fears as well as strengths. Intel reveals them before the fight. Scars and lines recall what you did, and growth is never only more health. | The Lost carry your own lost stacks and give them back. They tie into homecomings, oaths and the journal, and they work per character in co-op. |
| **RimWorld** | Mood crosses thresholds, and every cause is named. Events arrive as bodies on the map. A history archive survives loads. Caravans trade with no building needed. | Far lighter management (no priority grid, no needs to babysit). A written cast. Losses that can be undone. A tested price ceiling. |
| **Stardew Valley** | Heart events with every villager. Fish depend on season, weather, place and hour. The date and season are always visible, and festivals are announced ahead. One visible bundle checklist that changes the town. | No crop dies, and there is no watering chore. Fish are visible and put up a real fight. Residents work, fight, are marked by raids and befriend each other. Rescues are action set pieces. |
| **Cult of the Lamb** | One doctrine moment per milestone. Both halves of the loop stay short. The developers cut about 60% of their work to stay manageable. New followers arrive nearly every run. The post-game lets you reclaim missed doctrines. | Written people with quest lines. No needs meters to babysit. Deeper work simulation. Four-player co-op. Oaths raise buildings that the Chronicle records. |
| **Gord** | Sending settlers out is one clear verb. Darkness and sanity form one readable pressure. | Everything its reviewers missed: relationships and rivalries, distinct people, and readouts that say why work has stopped. |

Also cited in the findings: Red Dead Redemption 2, Ghost of Tsushima, Kingdom Come: Deliverance II, Dragon's Dogma 2, Mass Effect 2, Baldur's Gate 3, Sea of Thieves, Spiritfarer, The Witcher 3, Deep Rock Galactic, Dredge, Hunt: Showdown, RuneScape: Dragonwilds, Old School RuneScape, Terraria, The Long Dark, Medieval Dynasty, Don't Starve (Together), Kingdom Two Crowns, Tribes of Midgard, Manor Lords, Bellwright, Frostpunk 2, Against the Storm, Palworld, Helldivers 2, Moonlighter, The Legend of Zelda: Breath of the Wild, Year Walk, Grim Dawn, Grounded, Diablo II, Monster Hunter Wilds and Farthest Frontier / Banished.

## 3. System by system

Each group starts with a status table. In the table, *depth* means how much play the system offers, and *cost* means how much the player must learn or manage (both 1-5). Next comes what to keep. Then the findings, in three kinds: missing, improve, and remove / merge / simplify. Evidence links are relative to `Docs/`. A memory note or a playtest log has no link, because it is not in the repository.

### 3.1 The whole game: core loop, pacing and system load

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Raid loop (clock, danger stages, exits, overtime, Portal Sparks) | Played | A 12-minute timed run through a generated forest. Danger stages raise loot, gathering and risk. You hold a stone to extract. When the clock runs out, every stone opens as a portal for 180 s of overtime. | 4 | 3 |
| Raid events, rumours, set pieces | Played | 41 events with priced choices, 37 rumours and 16 authored places. | 4 | 2 |
| Combat and enemies | Played | Slow, deliberate top-down melee. Monster senses and sneaking. Enemy roles and phases. | 5 | 4 |
| Death, loss and recovery | Played | A raid death loses the bag and wears your gear (Harsh loses everything). A fall at home leaves a cairn and costs skill lessons. The Lost carry what you lost into later raids. | 4 | 3 |
| Gathering, bag and carrying | Played | Timed swings on nodes. A bag that grows with packs. Carts and horses for heavy loads. | 3 | 2 |
| Crafting stations and queues | Played | Timed station queues that keep working during raids. Quality rolls. Tiers gate recipes. | 4 | 3 |
| Base building, tiers and modules | Played | Free placement, lines and curves, scaffolds hammered up, building tiers I-V and modules. | 4 | 3 |
| Skills by doing | Played | 13 skills grow from practice. Perks every 10 levels. Insight catches a skill up. | 4 | 3 |
| Gear tiers, gear score, raid tiers | Played | Stone to Trollstone gear. Gear score picks the planner's default raid tier. Reviewer: tier V raids exist, and tier II opened at 187 min. | 3 | 2 |
| Altar (purify, empower, inscriptions, relics, ability ranks) | Partial | Turns essence into power on gear and abilities. | 4 | 4 |
| Survival (hunger, thirst, meals, tonics, Well Rested) | Played | The meters drain faster on raids. Meals fill buff slots. Comfort sets Rested. | 2 | 2 |
| Portal tier spine | Played | Ward levels open raid tiers and add 90 s to the raid clock. | 3 | 2 |
| Haven rank, renown, milestones, oaths, customs | Ranks played. Oaths and milestones unplayed. | Renown raises the rank. Each rank offers an oath, and from Hamlet also a custom. | 3 | 3 |
| Rescues, residents and quest lines | Played | 11 written people found one at a time. Each one opens a workplace. | 4 | 2 |
| People layer (talents, traits, spirits, bonds, marks, kit, homes, grid) | Partial | Personalities, moods and friendships, plus a work grid. | 4 | 3 |
| Raid companions and callings | Built, unplayed | A resident comes along with a style, a signature move and personal quests. | 4 | 2 |
| Keeper's view | Played | A top-down manager's view with light orders and readouts. | 4 | 3 |
| Home defence (breaches, war bands, corruption nights, prowlers, plunder) | Partial | Warned attacks on the Haven, fought while you are there. | 4 | 3 |
| Territory (lands, stones, pushes, outposts, parties, forays) | Partial | Claim land around home and hold it against the forest. | 3 | 3 |
| Tidings | Built, unplayed | At most one small folk-tale event a day, with a free default answer. | 2 | 1 |
| Trade | Built, could not be reached in your run | Barter at the Trading Post. | 3 | 2 |
| Horses, raven and hound taming, fishing | Horses played lightly. Raven and hound unplayed. | Ride, breed and work horses. Tame helper beasts. Fish. | 4 | 2 |
| Story, quests, cinematics, spoken lines | Played | Prologue, Act I and Act II, with pacing held for homecomings. | 4 | 2 |
| Haven asks and crafting orders | Partial | Residents ask for raid-only goods. | 2 | 1 |
| Co-op (up to 4, host-approved) | Played | Friends join the Haven and its raids. | 4 | 2 |

Reviewer notes on status:
- Forays come with Tor's "Past the Ridge" quest, which never started in your run. Their only log rows come from probes.
- Tidings write no log row.
- Callings were built after your last full-screen session.
- 3 raids ran past 11 minutes, not 1.
- Two raid "deaths" were quits, because quitting counts as a fall.
- Two home falls cost lessons (396 at 310 min and 405 at 348 min).

**Keep**
- Every loss has a story, and the rules are readable (death rules, safe pocket, cairn, the Lost).
- Raids are small fairy tales by content volume. The problem is reach, not a lack of content.
- People arrive through the story, and each one opens a workplace.
- The Haven runs itself between raids. The Keeper's view is optional (6% of home time).
- Home attacks are warned and happen only while you are there.
- One home-raid-home loop fits a 30-minute session.
- Skills grow by doing, with Insight as catch-up. There is no XP wall.
- The game measures itself (HomeStay, BagAtEnd, LeftBehind, WhyHome and other rows).
- Nothing in this scope needs deleting outright.

#### Missing

<a id="whole-11"></a>**whole-11. Nothing to play for after the last tier** (P3 · effort M · impact medium · adjusted)
- Now: tier V raids do exist (the reviewer corrected the finding). But Act III and the post-game Haven are not built. Opt-in danger exists only in pieces (six raid runes, three Omens, boss rematches). There is no ladder, and no one-time rewards for climbing it.
- Elsewhere: the Hades Pact of Punishment pays for each Heat level cleared ([RPG Site](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)). Against the Storm split new content from power-ups ([Eremite](https://eremitegames.com/progression-update/)).
- Do: no work now (Campaign first). Ask Q7 again when Act III is planned. Fix the stale "tier V can't be offered" lines in [GearScoreAndRaidTiers.md](GearScoreAndRaidTiers.md):191 and [PowerCurveResearch_2026-11-22.md](PowerCurveResearch_2026-11-22.md):40. Critic: this is the same writing task as [quests-5](#quests-5) and [progression-6](#progression-6).
- Evidence: [SystemDesignReview_2026-11-17.md](SystemDesignReview_2026-11-17.md) K16/Q7, [TODO.md](TODO.md) 6-13, [MistyWoods.asset](../Assets/_Project/Data/Raids/MistyWoods.asset) 122-125.

#### Improve

<a id="whole-1"></a>**whole-1. Half of first raids end in death, and nothing makes the first raid gentler** (P1 · effort S · impact high · adjusted)
- Now: in 3 of 6 full-screen new games, the first raid ended in a combat death. The killers were a wolf, a Small Moss Troll, and a crowd of wolves, trolls, a Marsh Light and a Mistwing. Two more logged "deaths" were quits, which count as falls on purpose. So the first thing a raid teaches is losing the bag, the opposite of GDD 21.4's "memorable success". Only a cinematic marks the first visit.
- Elsewhere: Valheim's starting Meadows are gentle ([PC Gamer](https://www.pcgamer.com/games/survival-crafting/valheim-biome-order/)). Hades turns early deaths into story and offers God Mode (from knowledge).
- Do: use a first-run spawn list for the Misty Woods until the first extraction: wolves plus one Root Guardian, as GDD 21.4 names. Read the count of successful extractions to know when it ends. Log quits apart from deaths. Critic: do [quests-v1](#quests-v1) first, then retest the first 3 raids on the 12-03 build. Use this spawn list before any grace ([raids-2](#raids-2)).
- Evidence: [GameDesignDocument.md](GameDesignDocument.md) §21.4, [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 338-358, [CampaignAudit_2026-11-23.md](CampaignAudit_2026-11-23.md) §6. Logs `20261125-*`, `20261127-202056`, `20261129-180301`.

<a id="whole-2"></a>**whole-2. Raids end at half the clock because the bag fills** (P1 · effort M · impact high · adjusted)
- Now: the median raid lasts 379 s of a 720 s clock. Players lit an exit with a median 336 s still left. 13 of 26 long-run raids ended with every slot full, and The Hunt stage was reached in only 9 of 34 raids. The greedy choice near the deadline rarely happens. Reviewer: 3 raids did pass 11 minutes. Also, "Did what I came for" ended raids as often as "Bag full" (3 against 2). Meanwhile, home progress keeps adding clock time that nobody uses.
- Elsewhere: Arc Raiders' exits close on their own timers ([allthings.how](https://allthings.how/arc-raiders-extraction-elevators-hatches-and-timers-explained/)). In Tarkov a full rig forces swap choices (from knowledge).
- Do: first, as data, move the answers to a full bag earlier (see [whole-v1](#whole-v1)). Then add compact finds worth swapping for at the later stages. Leave the clock rewards alone unless you reopen raid length. Critic: ask before adding carry space ([raids-1](#raids-1)).
- Evidence: [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) 37, 256; [PowerCurveResearch_2026-11-22.md](PowerCurveResearch_2026-11-22.md) 107-108. Log `20261127-202056.csv` (BagAtEnd, LeftBehind, ExitLit).

<a id="whole-4"></a>**whole-4. Cheap workplaces wait hours unbuilt, so the next person never comes** (P2 · effort S · impact high · adjusted · play first)
- Now: rescues came at raids 4, 6, 12, 22 and 23, so 5 of 11 people arrived in 10.4 hours. When a workplace was built at once, the next rescue opened within minutes. The long waits came from cheap workplaces left unbuilt. The Forge was built 96 minutes after The Smith started. The Sawbench waited 222 minutes for 28 materials while you did other things.
- Elsewhere: Cult of the Lamb brings new followers on nearly every crusade. Darkest Dungeon's stagecoach brings new recruits each week. A Valheim boss drop opens the next step at once (from knowledge).
- Do: keep your one-person-at-a-time rule. At the homecoming, pin "build X's workplace" as the next step, and log when its scaffold is placed. Ask about opening the next rumour at the scaffold only if that fails. Critic: this belongs to the first-two-hours dive, together with [quests-2](#quests-2), [whole-6](#whole-6) and [building-9](#building-9).
- Evidence: [RescueOrder.md](RescueOrder.md), [EconomyAndPhases_2026-11-22.md](EconomyAndPhases_2026-11-22.md) 26-35. Memory note `safe-haven-quest-flow-1121`.

<a id="whole-5"></a>**whole-5. After the first hour, raids stop being dangerous for hours** (P2 · effort M · impact high · adjusted · play first)
- Now: 21 of 22 raids after raid 4 extracted, and tier I was used in 19 of 26 raids. Reviewer: tier II only opened at 187 min, so the plateau is 8 raids. The step from tier I to II is x2.40 the work; the x2.97 wall is between II and III. Risk moved home instead, with 3 home deaths at 310-350 min.
- Elsewhere: Darkest Dungeon veterans refuse easy dungeons (from knowledge). Hades lets a strong player raise the danger for better rewards ([RPG Site](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)).
- Do: name the amber state on the tier II button, with the danger it brings. Log which tier was offered and which was picked. With your yes, make the first tier II run a quest beat. Ease the step from I to II through gear (for example a cheaper first copper weapon), not by moving the recommended score. Critic: this goes with [combat-1](#combat-1) and [progression-v3](#progression-v3).
- Evidence: [PowerCurveResearch_2026-11-22.md](PowerCurveResearch_2026-11-22.md) 40-43, 190. Memory note `safe-haven-gear-tiers`. RaidTier rows.

<a id="whole-6"></a>**whole-6. Two thirds of play is at home, and much of it is in windows or standing still** (P2 · effort M · impact high · adjusted · play first)
- Now: home took 67% of active time (419 of 627 min). Players spent a median 14 minutes at home for a 6-7 minute raid. Home time split into windows 36%, walking 27%, standing still 23%, Keeper's view 6%, building 5% and gathering 4%. Window time split into Station 22%, Dialogue 11%, raid planner 10%, bag 10% and altar 7%. Reviewer: the "about half" target is for the first two hours only. Finished goods already go to storage, so Station time is spent choosing and queuing.
- Elsewhere: the Hades hub is a short stop (from knowledge). Cult of the Lamb's developers want players to "keep that balance" between the two halves ([PC Gamer](https://www.pcgamer.com/games/roguelike/cult-of-the-lamb-woolhaven-presented-a-great-opportunity-to-make-the-game-harder-but-the-devs-promise-they-werent-necessarily-trying-to-stress-players-out)). Moonlighter's shop half is short ([PC Gamer](https://pcgamer.com/moonlighter-review)).
- Do: bring deep dive 2 back to you with these numbers. Until then, only instrument. Split "idle" into waiting on a scaffold or queue, reading, and away. Ask friends for their CSVs.
- Evidence: [CampaignAudit_2026-11-23.md](CampaignAudit_2026-11-23.md) §1-2, [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 2288-2304, [StationWindow.cs](../Assets/_Project/Scripts/UI/StationWindow.cs) 14. Memory note `safe-haven-deep-dive-backlog` item 2.

<a id="whole-v1"></a>**whole-v1. The answers to a full bag arrive hours after the problem** (P1 · effort S · impact high · added by reviewer)
- Now: the raid report says "A Wheelbarrow would have carried it". But the Wainwright's Yard needs Lodge II, which you reached at 451 min. The two bigger packs (+20 and +24 slots) are made only at the Tailor's Shop, which comes near the end of the rescue order. In 10.4 hours you built neither.
- Elsewhere: in Valheim the cart arrives in the same age as heavy ore. Tarkov sells bigger backpacks early (both from knowledge).
- Do: data only. Move the Traveller's Pack to a station you have in hour 1-2 (Workshop II, or Bjarne's Smithy), and keep the Wayfarer's Frame at the Tailor's Shop. Check that the Wainwright's Yard can be reached in about three hours. Then measure BagAtEnd, LeftBehind and WhyHome again. Critic: this adds carry space, so ask first ([raids-1](#raids-1)).
- Evidence: [RescueOrder.md](RescueOrder.md) 35, 41, 55; [WainwrightsYard.asset](../Assets/_Project/Data/Buildings/WainwrightsYard.asset) 33-35; [TravellersPack.asset](../Assets/_Project/Data/Crafting/Recipes/TravellersPack.asset) 28.

<a id="whole-v2"></a>**whole-v2. The unplayed systems the next playtest should judge write no log rows** (P1 · effort S · impact medium · added by reviewer)
- Now: tidings, customs, oaths, Mead Hall sagas, milestones and the Lost have no playtest log call. A fresh run would not show whether a tiding fired, which oath was sworn, or whether a Lost One walked.
- Do: before the next playtest build, add TidingCame, CustomChosen, OathSworn and MilestoneMarked rows. For the Lost, use the four rows from [enemies-v1](#enemies-v1). Count all of them in the Playtest Runs window. Critic: this is part of the single logging batch (top move 1).
- Evidence: no log calls in [HavenTidings.cs](../Assets/_Project/Scripts/Settlement/HavenTidings.cs), [HavenCustoms.cs](../Assets/_Project/Scripts/Settlement/HavenCustoms.cs), [HavenOaths.cs](../Assets/_Project/Scripts/Settlement/Oaths/HavenOaths.cs), [MeadHallSagas.cs](../Assets/_Project/Scripts/Settlement/Oaths/MeadHallSagas.cs), [HavenMilestones.cs](../Assets/_Project/Scripts/Settlement/HavenMilestones.cs) or [RaidLostOnes.cs](../Assets/_Project/Scripts/Raids/Lost/RaidLostOnes.cs).

#### Remove / merge / simplify

<a id="whole-3"></a>**whole-3. Too many systems are built and unplayed: play and tune before building more** (P1 · effort S · impact high · adjusted)
- Now: a new player meets about 25 systems whose numbers are first guesses. Reviewer: callings, personal quests, taming, oaths, sagas, Norns' omens and running were all built 12-04 to 12-08, after your last full-screen session (12-03). Trade could not be reached in your run, and forays are locked behind Tor's "Past the Ridge". So most of the absence comes from gating and build dates, not from players skipping these systems.
- Elsewhere: Cult of the Lamb cut "about 60 percent" of its work to avoid becoming "unwieldy" ([Game Developer](https://gamedeveloper.com/design/interview-corralling-the-inherent-cuteness-of-cult-of-the-lamb)). In Moonlighter, depth per system mattered more than the number of systems ([GamesRadar](https://gamesradar.com/moonlighter-review)).
- Do: a play-and-tune stretch, with no new player-facing systems until a fresh Campaign run reaches the Heartroot. First make every unplayed system write a log row ([whole-v2](#whole-v2)). This pauses the keep-going queue, so it is your call.
- Evidence: [DesignReview_2026-11-13.md](DesignReview_2026-11-13.md) line 32 and decision 8.16; [GameDesignDocument.md](GameDesignDocument.md) §25, §26.2.

<a id="whole-7"></a>**whole-7. Too many things ask for the next raid, and the side reasons are skipped** (P2 · effort M · impact high · confirmed)
- Now: many things can each want the next raid: main and rescue quests, 2-3 rumours, three Haven asks, orders, land pushes, breach weakening, personal quests, tidings, plunder carriers, the Lost and Omens. In full-screen play, 79 sites were skipped against 42 chosen, and 68 of the skipped ones were never reached. The Breach Source was taken once in 26 raids. "Did what I came for" is the most common reason to go home.
- Elsewhere: Darkest Dungeon states one goal per expedition (from knowledge). Hades has one goal per run, with extra challenge chosen beforehand ([RPG Site](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)).
- Do: pin one reason per raid in the briefing (a person, an ask or a home threat), and fold the rest under "Also out there". On tier I, show the pinned job plus one rumour. Make "weaken the breach" and "burn the rot's heart" share one "threat at home" slot. Nothing is removed. Critic: [raids-10](#raids-10)'s pictures go on that one slot. The recovery rumours in [companions-2](#companions-2) are one cause of the overload.
- Evidence: [SystemDesignReview_2026-11-17.md](SystemDesignReview_2026-11-17.md) 300-310, [RaidEventDirector.cs](../Assets/_Project/Scripts/Raids/Events/RaidEventDirector.cs) 98, [RaidPreparationWindow.Briefing.cs](../Assets/_Project/Scripts/UI/RaidPreparationWindow.Briefing.cs) 6-10.

<a id="whole-8"></a>**whole-8. Two picks at one rank, and two ceremonies a minute apart** (P3 · effort M · impact medium · adjusted)
- Now: Haven ranks (from renown) and portal tiers (from ward levels) both "widen the ward", and in play they moved almost together: Hamlet at 185.95 and tier II at 187.44, Village at 510 and tier III at 616. From Hamlet on, each rank asks for an oath and a custom. That goes against your own "one pick a rank".
- Elsewhere: Against the Storm split new content from power-ups after players said its upgrades didn't feel like upgrades ([Eremite](https://eremitegames.com/progression-update/)). Hades ties each currency to one place ([gamepressure](https://www.gamepressure.com/hades/charons-obol-nectar-and-darkness/z6d9c6)).
- Do: keep ranks as the place where the choice lives (your 12-08 request). Fold the custom into the same pick. When a rank and a portal tier come in the same homecoming, show one ceremony card. Ask you, and test after the oaths have been played. Critic: one question with [people-2](#people-2) and [building-3](#building-3).
- Evidence: [HavenSettings.asset](../Assets/_Project/Resources/HavenSettings.asset) 76-125, [HavenCustoms.cs](../Assets/_Project/Scripts/Settlement/HavenCustoms.cs) 5-9, [PortalTiers.cs](../Assets/_Project/Scripts/Settlement/PortalTiers.cs) 3-8, [DesignReview_2026-11-13.md](DesignReview_2026-11-13.md) decision 8.3.

<a id="whole-9"></a>**whole-9. Home is attacked from six sources, and a fall at home costs skill progress** (P2 · effort M · impact medium · adjusted · play first)
- Now: the six sources are breaches (with war bands and plunder), corruption nights, land pushes, night prowlers, Taken by the Night and the plunder carrier. Two falls at home cost lessons. One cost 396 lessons, during a breach at 310 min. The other cost 405, in a fight at home with no breach, at 348 min.
- Elsewhere: Tribes of Midgard's rebuilt Survival mode dropped the nightly village defence ([PCGamesN](https://www.pcgamesn.com/tribes-of-midgard/survival-mode-update)).
- Do: bring deep dive 4 back with these rows. The smallest Pillar A change to propose: a fall inside the ward never costs lessons, only the cairn walk and the meals. Merge the warnings onto one card that foretells what is coming. Critic: hold [building-2](#building-2) until deep dive 4 has been played.
- Evidence: [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 1331-1352, [Territory.md](Territory.md), [DesignReview_2026-11-13.md](DesignReview_2026-11-13.md) decision 8.5. HomeDeath and LessonsLost rows in `20261127-202056.csv`.

<a id="whole-10"></a>**whole-10. The "Who does what" grid is a per-person work grid** (P3 · effort S · impact low · adjusted)
- Now: a RimWorld-style grid of people by trades, with each cell showing a level, shown once you know three trades. Reviewer: it has no priority cells, each person holds one job, and a click does what talk does. You approved it in the 11-23 audit, and the logs show no time spent in it. Your 11-30 rule says no per-person work grids, so the conflict is real but small.
- Elsewhere: in Cult of the Lamb you give a follower a job by talking to them (from knowledge).
- Do: ask in one line whether the grid stays as an optional overview. If not, make it read-only, showing levels and passions.
- Evidence: [WorkGridWindow.cs](../Assets/_Project/Scripts/Settlement/WorkGridWindow.cs) 7-10, [CampaignAudit_2026-11-23.md](CampaignAudit_2026-11-23.md) §6 item 3. Memory note `safe-haven-light-management`.

### 3.2 Player combat

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Melee chains (combo, buffer, finisher, rhythm, reach assist, focus target) | Played | Each weapon family has a 3-4 swing chain. Presses count only in the last 0.25 s before the chain point. A press on the beat adds a small bonus. | 4 | 2 |
| Heavy, charged and heavy follow-up | Played | Hold attack 0.22 s during a light wind-up to make it a heavy. Hold longer to charge (x1.4 damage, x1.5 poise). | 3 | 3 |
| Context attacks (rush, backstep, counter, guard counter, shield bash, finishing blow) | Played | Where you attack from changes the attack. | 4 | 3 |
| Guard, block and parry | Played | A block lets part of a hit through and costs stamina. A guard raised within 0.2 s of a hit parries it and readies a counter. | 4 | 3 |
| Dodge (quickstep, roll or heavy roll by load; perfect dodge) | Played | A 4 m dash with 0.35 s of invulnerability (*i-frames*). Costs 25 stamina. Gear weight picks the dodge type. | 4 | 2 |
| Poise, stagger, flinch, knockdown, blow grace | Played | A poise bar under each monster's health. A creature's blow is capped at 40% of your health, with half damage for 0.5 s after a big blow. | 4 | 2 |
| Backstab and enemies that learn | Played | A hit from behind on a staggered creature deals x1.75 and always crits. Creatures remember repeated backstabs and answer them. | 4 | 2 |
| Strike kinds and gore (blunt, slash, stab; smash and sever) | Strike kinds played passively since 11-14. Smash and sever only seen in probes. | Each physical blow has a kind, with its own resistance. Big killing blows can smash or sever. | 2 | 1 |
| Weapon identity: signatures, arts, art runes | Partial | Each family has a signature and a moving art paid with one Focus circle. Eight runes give a second art. | 4 | 3 |
| Skill bar (typed slots, techniques, powers, ultimates, setup and payoff) | Played | Slots 1-5 are typed (art, two techniques, power, power or ultimate). 31 skills. Slots 6-9 hold consumables. | 5 | 4 |
| Focus circles | Played | 3 circles of 100, earned in fights, spent on arts, powers and ultimates. Reviewer: most Focus earned was spent, not wasted. | 3 | 3 |
| Regain (rally) | Always on since 11-15, never judged, not logged | 40% of each blow taken can be won back by hitting within 3 s. | 2 | 1 |
| Stamina and running | Partial | One pool of 100 pays for swings, dodges, blocks and swimming. Running (built 12-08) drains it. | 3 | 2 |
| Bow and runic staff | Built, unplayed | Draw and release, perfect release, arrow kinds, Escape Shot, Hunter's Mark. Staff volleys leave hazards. | 4 | 3 |
| Sneaking and stealth | Partial | Sight cones, hearing, cover. Hits on unaware creatures deal x1.5 and always crit. Mistborn at Sneaking 10. | 4 | 3 |
| Lockpicking | Played (met in about 45 raids), not logged | A timing bar. Slips force the lock open loudly, so a chest always opens. | 2 | 2 |
| Status effects | Partial | 16 statuses (Poison, Chill, Frozen, Burning, Rend and more). Some skill combos burst a status. | 3 | 2 |
| Consumables in a fight | Played | Eating takes 1.3 s and heals over 6 s. A hit stops it, and the food is kept. | 2 | 2 |
| Going down and death | Partial | Solo, a killing blow kills. In co-op you go down, crawl and can be helped up. | 3 | 2 |
| Combat readability layer | Played | Ground warnings painted on the terrain (dashed = breakable, hatched = unblockable), off-screen warnings, outlines through cover within 35 m. | 4 | 2 |

The data listed "Strike kinds and gore" twice. The reviewer's row (played passively) was merged into the table above.

**Keep**
- Ground warnings that never rely on colour alone. From a top-down camera they read better than animation tells alone, and they suit crowds.
- Crowd fairness built as rules, not luck: attack turns, the pressure budget, the 40% blow cap, the grace after a big blow, off-screen warnings and the death recap.
- Parry, backstab and enemies that learn. The dodge-behind move works without becoming the answer to everything.
- Poise bars shown by default, like Path of Exile 2's visible stun bar ([poe2wiki](https://poe2wiki.net/wiki/Heavy_Stunned)) and clearer than Elden Ring's hidden stance ([wiki](https://eldenring.wiki.gg/wiki/Stance)).
- Committed healing that costs carried supplies, with no refilling flask.
- Senses and noise the player can read, deeper than most survival-game stealth.
- Gear weight changes how the dodge moves, not only the numbers.
- Combat telemetry (CombatTally rows). Every finding here leans on it.
- Nothing in this scope should be removed outright.

#### Missing

<a id="combat-9"></a>**combat-9. No throwables: slots 6-9 hold only food** (P3 · effort M · impact medium · confirmed)
- Now: there is no fire pot, frost jar or stone to throw to draw a guard. The only distraction is an arrow. Every part exists (thrown flight, player-owned casts, ground hazards, WorldNoise, status payoffs), but no consumable uses them. Bombs were a could-do in the 11-13 review (K5); oils were built as coatings, bombs never.
- Elsewhere: Elden Ring's Oil Pot adds 50% to the next fire hit, a setup like our setup-and-payoff skills ([Fextralife](https://eldenring.wiki.fextralife.com/Oil+Pot)). Valheim has craftable bombs (from knowledge).
- Do: after the playtest, add three Cauldron throwables that reuse existing parts: a Fire Pot (Burning), a Frost Jar (Chill that sets up Frozen and Shatter) and a Noise Stone (pulls a guard away). Aim with the skill aim path, give the throw a short commit like eating, and add no HUD.
- Evidence: [SkillLoadout.cs](../Assets/_Project/Scripts/Skills/SkillLoadout.cs) 9-12, [ThrownWeapon.cs](../Assets/_Project/Scripts/Combat/ThrownWeapon.cs), [GroundHazard.cs](../Assets/_Project/Scripts/Combat/GroundHazard.cs), [CoatedFire.cs](../Assets/_Project/Scripts/Combat/CoatedFire.cs), [DesignReview_2026-11-13.md](DesignReview_2026-11-13.md) K5.

<a id="combat-10"></a>**combat-10. No place to practise the moves unless you swear the Sparring Ring oath** (P3 · effort S · impact low · adjusted)
- Now: the only straw target comes with the Sparring Ring oath at Hamlet, which competes with the Briar Ward. Reviewer: TrainingDummy and ArmoredDummy prefabs already exist (used only in test scenes), and FightBlows already pays Focus on a dummy. The low use of guard counters and backsteps more likely comes from fights not asking for them ([combat-1](#combat-1)). A free dummy would also take away a perk of an oath you designed on 12-08.
- Elsewhere: the Hades II hub has training grounds (from knowledge).
- Do: ask you after the combat playtest. If yes, reuse TrainingDummy as a cheap Workshop build with technique words in the world, and keep the oath's dummy for its damage tally and resident drills.
- Evidence: [SparringDummy.cs](../Assets/_Project/Scripts/Settlement/Oaths/SparringDummy.cs) 4-6, [TrainingDummy.prefab](../Assets/_Project/Prefabs/Enemies/TrainingDummy.prefab), [FightBlows.cs](../Assets/_Project/Scripts/Combat/FightBlows.cs) 13, [TODO.md](TODO.md) 738.

#### Improve

<a id="combat-1"></a>**combat-1. The moveset goes unused because fights don't ask for it** (P1 · effort S · impact high · confirmed · play first)
- Now: players fight with "click, click, roll". About 83% of swings are plain lights, heavies 8%, parries 2%, and guard counters and backsteps are near zero. Players brought gear 14-21 to raids recommended at 10. The 12-03 round (pressure budget, the wolf's double bite, tier I elites, Omens) was built to make fights ask for more, and nobody has played it at a matched tier. RaidReadiness warns only when you are under-geared.
- Elsewhere: Elden Ring teaches stance breaks by needing them in harder areas ([wiki](https://eldenring.wiki.gg/wiki/Guard_Counter)). Diablo IV pays more at higher difficulty (from knowledge).
- Do: next session, a combat playtest at a matched tier (Misty Woods II/III, one raid with an Omen), read against the 12-03 targets. When gear is a tier or more above the raid, the planner's readiness note should suggest the next tier or an Omen (reviewer: Omens already exist for this). Do [combat-v1](#combat-v1) first. Critic: one item with [whole-5](#whole-5) and [progression-v3](#progression-v3).
- Evidence: [CombatFeelAnalysis_2026-11-26.md](CombatFeelAnalysis_2026-11-26.md) §0, [CombatAndAnimationReview_2026-12-03.md](CombatAndAnimationReview_2026-12-03.md) 37-47 and 79-103, [RaidReadiness.cs](../Assets/_Project/Scripts/Raids/RaidReadiness.cs) 57-61. Log `20261127-202056.csv` sessions 56-67.

<a id="combat-2"></a>**combat-2. The camera pulls in when a fight starts, though crowds are what kill** (P1 · effort S · impact high · adjusted · play first)
- Now: in a fight the camera drops from 14-28 m (pitch 50) to 12-20 m (pitch 58). Deaths come from crowds of 5-7, and some hits come from creatures that just left the frame. Reviewer: you said "do all suggestions" to LookAndFeelResearch on 11-18, which included this (U1, the fight camera), but it was left waiting. A second cause: the fight camera leads up to 4 m toward the cursor, so a creature behind you leaves the frame first.
- Elsewhere: Diablo IV, Hades II and V Rising keep one distance in and out of fights (from knowledge).
- Do: confirm in one line. Then A/B in the combat playtest: give the fight profile the exploring distances (14-28 m) and cut the look-ahead from 4 m to 1.5-2 m. Keep the steeper pitch only if it reads better. Judge from the top-down camera.
- Evidence: [PlayerCameraSettings.asset](../Assets/_Project/Data/Camera/PlayerCameraSettings.asset) 52-70, [CombatFeelReview_2026-11-19.md](CombatFeelReview_2026-11-19.md) §3 G2, [GameDesignDocument.md](GameDesignDocument.md) §10.1, [OffScreenWarnings.cs](../Assets/_Project/Scripts/Player/OffScreenWarnings.cs).

<a id="combat-3"></a>**combat-3. Every enemy within 35 m is outlined through trees, rocks and mist** (P2 · effort S · impact medium · adjusted · play first)
- Now: outlines are white while unaware and red while hunting, drawn through everything, with no option. You always know where every creature stands, so scouting, sneaking and "heard before seen" lose their tension. The outlines came from your 11-01 playtest fix, before senses and stealth existed.
- Elsewhere: Valheim has no outlines through walls ([GameSkinny](https://www.gameskinny.com/fkzrg/the-valheim-backstab-how-to-master-this-critical-attack)). In Dark and Darker, footsteps are the information (from knowledge).
- Do: add Gameplay > Enemy Outlines (All / Near 18 m / Hunting only), default All until you pick one after a sneaking session. Reviewer: "through trees but not rock" needs per-layer occlusion work (effort M), so do it later if at all. This reverses part of your own request, so it is your call (see section 5).
- Evidence: [EnemyVisibility.cs](../Assets/_Project/Scripts/Player/EnemyVisibility.cs) 12, 42, 46; [GameOptions.cs](../Assets/_Project/Scripts/Core/Options/GameOptions.cs) 52; [GameDesignDocument.md](GameDesignDocument.md) §10.8. Commit b9dc1410a.

<a id="combat-4"></a>**combat-4. The payoff test makes area techniques the best pick in crowds** (P3 · effort S · impact medium · adjusted · play first)
- Now: each ability must hit every foe for at least 2.5 light swings, with no falloff on extra targets. So a free 8 s spin that hits 4 foes pays 4 times a single-target move. Before 12-03, Whirling Steel did 76-97% of all skill damage ("spam the one that does the most damage", your words on 11-27). Reviewer: in the one session after 12-03, Whirling Steel did no skill damage at all, so the problem may already be eased. Cutting its felt size risks your 11-25 "underwhelming" complaint again.
- Elsewhere: V Rising keeps a small kit with long ultimate cooldowns ([PCGamesN](https://www.pcgamesn.com/v-rising/abilities-best)). Diablo IV area skills hit each target for less (from knowledge).
- Do: wait for the combat playtest. If one skill still does more than 50% of skill damage, add falloff on extra targets (for example 100/80/60/45%), keeping 2.5 swings on the first target. Change SkillPayoffTests to match.
- Evidence: [SkillPayoffTests.cs](../Assets/_Project/Scripts/Editor/Tests/SkillPayoffTests.cs) 14, [WhirlingSteel.asset](../Assets/_Project/Data/Combat/Attacks/Skills/WhirlingSteel.asset) 20-29, [CombatAndAnimationReview_2026-12-03.md](CombatAndAnimationReview_2026-12-03.md) 55, 88-89. Memory note `safe-haven-combat-skills-plan`.

<a id="combat-5"></a>**combat-5. The dodge is limited twice, by a 0.9 s cooldown and by full stamina** (P3 · effort S · impact medium · adjusted · play first)
- Now: a dodge needs the full 25 stamina and can start again only 0.9 s after the last began, so a second press against two close blows can be refused. Reviewer: there is no evidence players hit the cooldown. Refused presses are not logged, and your 12-03 complaint was about a blend that was fixed. A much shorter cooldown would chain four dodges with about 64% invulnerability.
- Elsewhere: Path of Exile 2's roll has no cooldown or cost ([poe2wiki](https://poe2wiki.net/wiki/Dodge_roll)). No Rest for the Wicked uses stamina by weight ([Fextralife](https://norestforthewicked.wiki.fextralife.com/Combat)). Diablo IV uses a 5 s cooldown ([Sportskeeda](https://www.sportskeeda.com/mmo/how-get-evade-charges-diablo-4)).
- Do: log Dodge.Refused (cooldown or stamina) in [combat-v1](#combat-v1). If refusals are common in the playtest, try 0.7 s before going lower. Keep the full-cost rule, the i-frames and the perfect-dodge window.
- Evidence: [PlayerMovementSettings.asset](../Assets/_Project/Data/Player/PlayerMovementSettings.asset) 21-24, [PlayerDodge.cs](../Assets/_Project/Scripts/Player/PlayerDodge.cs) 156, 199-200, 218-219, [GameDesignDocument.md](GameDesignDocument.md) §10.3.

<a id="combat-6"></a>**combat-6. The heavy attack hides behind a 0.22 s hold on the same button** (P3 · effort S · impact medium · adjusted · play first)
- Now: heavies fell reeling creatures and break shields, yet they are 7-10% of swings, and a player who taps never learns that holding makes a heavy. Reviewer: the heavy share (8.0%, then 9.4% after 12-03) already meets the 12-03 target of 6.7%. Sound cues for charging already exist, and hold-to-heavy was your call on 11-15.
- Elsewhere: Hades II uses a hold with a visible charge ([wiki](https://hades.fandom.com/wiki/Gameplay_mechanics/Hades_II)). Elden Ring puts the heavy on its own button ([wiki](https://eldenring.wiki.gg/wiki/Guard_Counter)).
- Do: no cue change now. Log Felled and Crush ([combat-v1](#combat-v1)) and add an optional "Heavy Attack" binding, unbound by default. Revisit cues only if the heavy share falls below about 7%.
- Evidence: [CombatTechniqueSettings.asset](../Assets/_Project/Resources/CombatTechniqueSettings.asset) 49, [CombatFeedback.cs](../Assets/_Project/Scripts/Combat/CombatFeedback.cs) 217, 899. Memory note `safe-haven-combat-feel-1126`.

<a id="combat-7"></a>**combat-7. You have never played the bow or the runic staff** (P2 · effort S · impact medium · confirmed · play first)
- Now: a whole play path (draw, perfect release, arrow kinds, Escape Shot, Hunter's Mark, staff volleys) is built and probed, but your runs have no bow or staff rows. Nobody knows if the bow is worth carrying next to a sword, or if it is fun. The ranged questions have waited in TODO since 11-15.
- Elsewhere: in V Rising, ranged weapons are full weapons with their own skills. Elden Ring bows sit in a weapon slot for pulling single enemies (both from knowledge).
- Do: in the [combat-1](#combat-1) playtest, run one raid bow-first and one with the staff. Then decide one thing: does a bow as the second weapon (Z) earn its load at tier II and up? Hold new ranged features until then.
- Evidence: [CombatTally.cs](../Assets/_Project/Scripts/Playtest/CombatTally.cs), [TODO.md](TODO.md) 184-193, [RangedStealthResearch.md](RangedStealthResearch.md), [PlayerEquipment.cs](../Assets/_Project/Scripts/Player/PlayerEquipment.cs) 389.

<a id="combat-8"></a>**combat-8. A stealth opener may pay too little to be worth the raid clock** (P3 · effort S · impact medium · adjusted · play first)
- Now: the log shows 144 "spotted by sight", 28 ambushes and 4 ambush kills, so players walk in. Reviewer: an ambush is already about x2.25 (x1.5 and a sure crit), and ambush damage grows with gear from six sources. "Spotted" counts every fight, so it does not show failed sneaks. An outright kill would bring back Silent Takedown, which you removed on 12-01.
- Elsewhere: Valheim sneak attacks deal 3x, and knives far more (guides list 6x or 10x by patch) ([GameSkinny](https://www.gameskinny.com/fkzrg/the-valheim-backstab-how-to-master-this-critical-attack), [gamever](https://gamever.io/knowledge-base/every-knife-in-valheim-6-sneak-damage-and-one-that-only-kills-your-own-animals)).
- Do: log sneak attempts first (ambush versus spotted, with the kit). If sneak openers stay rare, raise the ambush factor to 2.0 and give the dagger's Assassin signature an extra ambush factor. No outright kill.
- Evidence: [PerceptionSettings.asset](../Assets/_Project/Resources/PerceptionSettings.asset) 50, [StrikeRules.cs](../Assets/_Project/Scripts/Combat/StrikeRules.cs) 71-75, [GameDesignDocument.md](GameDesignDocument.md) §10.8. Memory note `safe-haven-sneaking`.

<a id="combat-13"></a>**combat-13. Lockpicking can't be judged, because nothing is logged** (P3 · effort S · impact low · confirmed · play first)
- Now: every locked chest is a timing-bar minigame that risks noise, and it shares its bar with gathering. Nobody knows if players enjoy it, force it, skip chests, or use auto-gather to avoid it. It is old (10-31) and on by default, so you have met it many times without a record.
- Elsewhere: Dark and Darker gates locks with scarce lockpicks, a resource gate where ours is a noise gate ([Shacknews](https://shacknews.com/article/134147/pick-locks-dark-and-darker)).
- Do: add Lock rows (pins, green and yellow sets, slips, forced, seconds, caches left unopened) in [combat-v1](#combat-v1). If most locks are forced or skipped, make 1-pin locks a single press, or let a Sneaking pick quiet the yellow click.
- Evidence: [PlayerLockpicking.cs](../Assets/_Project/Scripts/Raids/PlayerLockpicking.cs), [LootCache.cs](../Assets/_Project/Scripts/Raids/LootCache.cs) 27, 102, [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 2144-2153.

<a id="combat-v1"></a>**combat-v1. Log what the combat playtest must answer, in one small batch, first** (P1 · effort S · impact high · added by reviewer)
- Now: several findings depend on rows that don't exist: heavies that fell or crushed, which art was struck and how, refused dodges, health won back by Regain, blows softened by the cap or grace, strikes held by the pressure budget, sneak openers, and locks. Without them, the session cannot settle [combat-5](#combat-5), [-6](#combat-6), [-8](#combat-8), [-11](#combat-11) or [-13](#combat-13).
- Do: one small batch on the existing CombatTally and PlaytestLog pattern, with no gameplay change: Felled, Crush, Swing.Art with id and input, Dodge.Refused, Regain.Healed, Grace.Saved, Pressure.Held, Sneak.Opened and the Lock rows. Then run the [combat-1](#combat-1) playtest. Critic: part of the single logging batch (top move 1).
- Evidence: [CombatTally.cs](../Assets/_Project/Scripts/Playtest/CombatTally.cs) 12-32, [PlayerDodge.cs](../Assets/_Project/Scripts/Player/PlayerDodge.cs) 166-180, [LootCache.cs](../Assets/_Project/Scripts/Raids/LootCache.cs) 102. Precedent: [CombatFeelAnalysis_2026-11-26.md](CombatFeelAnalysis_2026-11-26.md) 37-38.

#### Remove / merge / simplify

<a id="combat-11"></a>**combat-11. Weapon identity has five layers, and art runes may be the one nobody finds** (P3 · effort M · impact low · adjusted · play first)
- Now: a weapon has a signature, its art, maybe a rune art, two techniques on the bar, and the context attacks. The rune art needs Runecraft 5, carving and attuning. Reviewer: the rune art is also its own bar entry for slot 1, so it competes with the weapon's own art, while guard+attack strikes it anyway. The log records only "Swing.Art".
- Elsewhere: No Rest for the Wicked has one rune system with one input ([Fextralife](https://norestforthewicked.wiki.fextralife.com/Combat)). V Rising takes moves from the weapon alone (from knowledge).
- Do: log the art's id and input in [combat-v1](#combat-v1). After the playtest, if rune arts are rare, either merge them into techniques or make guard+attack the only place a rune art lives, freeing slot 1 for the weapon's art.
- Evidence: [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 1846-1849, 2012-2015; [RuneArt.asset](../Assets/_Project/Data/Skills/RuneArt.asset), [WeaponArt.asset](../Assets/_Project/Data/Skills/WeaponArt.asset).

<a id="combat-12"></a>**combat-12. The rhythm bonus is hidden and too small to feel** (P3 · effort S · impact low · adjusted · play first)
- Now: a press on the beat adds +5% damage per stack (up to +10%) with no speed change. Its only cue is a 15% brighter slash, and the Combo HUD that names it is off by default. That is below your "effects must be felt" line, yet it adds a timing rule. Reviewer: speeding up on-beat swings would break your 11-25 clip-pace rule and the "0 keeps every swing deliberate" design note.
- Elsewhere: Hades II shows timing on the character when it matters ([wiki](https://hades.fandom.com/wiki/Gameplay_mechanics/Hades_II)).
- Do: keep the swing pace. If you haven't noticed the bonus, add a sound-only cue on an on-beat press and keep +5% a stack. Otherwise leave it hidden.
- Evidence: [CombatTechniqueSettings.asset](../Assets/_Project/Resources/CombatTechniqueSettings.asset) 19-20, [CombatFeedback.cs](../Assets/_Project/Scripts/Combat/CombatFeedback.cs) 847, [PlayerCombat.Swings.cs](../Assets/_Project/Scripts/Player/PlayerCombat.Swings.cs) 238-240. Memory note `safe-haven-player-stats`.

### 3.3 Enemies, AI and bosses

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Monster brain (states, home, leash, roaming) | Played | Idle, investigate, chase, attack, stagger, return home. Gives up past its leash. | 4 | 2 |
| Senses and stealth (sight cones, hearing, noise, awareness marks, bird alarms) | Played | Creatures see and hear rather than sense a radius. Rain hides noise. | 5 | 3 |
| Attack warnings and tells (*telegraphs*) | Partial | Ground warnings that say what to do: break it off, dodge it, parry now, punish now. | 4 | 3 |
| Creatures with many attacks | Played | Each creature has a move list with ranges, cooldowns, From Tier and From Phase. Strike choice reads what you do. | 4 | 2 |
| Crowd pacing (attack turns, pressure budget, flanker, break-away) | Built, unplayed | Caps how many creatures close in and how much damage is on its way at once. | 4 | 1 |
| Each monster's own move (roles) | Built, unplayed | Lobs, hazards, unblockable pulls, howl calls, the Draug rising unless burned, Marsh Light decoys. | 4 | 3 |
| Creatures answering back (phase C) | Built, unplayed | Felled when reeling, shields that break, fury when badly hurt, sidestepping a held bow. | 4 | 3 |
| Learning repeated tricks | Partial | A creature remembers backstabs it took or saw and starts to answer them. | 3 | 2 |
| Packs, morale and mixed groups | Partial | Wolf packs with a howler, routs when the leader falls, mixed packs with a shooter. | 3 | 2 |
| Elites, affixes and Omens | Built, unplayed | 1-2 elites per raid at tier I. 10 affixes (*affix* = an extra trait on an elite), each with a stated answer. Opt-in Omens. | 3 | 3 |
| The Lost (named *nemesis* hunters) | Built. Reviewer: met in 7 sessions, never laid to rest. | Up to three named Lost per character. One may hunt you, ranks up when it kills you and keeps your best stacks. | 4 | 3 |
| Thieves (the Tusse and the Troll Runt) | Tusse played. Runt and cornered fight unplayed. | Run in, lift one random stack, run. Killed, they drop it. | 2 | 2 |
| Folk-tale creatures | Built, unplayed | Fossegrim, Trollkjerring, Berg-jutul, Stone and Bog Trolls, Draug, Marsh Light, Huldra and Nøkk. | 3 | 2 |
| Spiders and widows | Built, unplayed | Small widow at Woods tier I, Giant Black Widow from tier II. IK legs that can be cut off. | 3 | 2 |
| Apex roamers (Old Moss Troll, Berg-jutul) | Old Moss Troll played (it killed you). Berg-jutul unplayed (tier III+). | Huge, slow, heard before seen, meant to be avoided. | 2 | 2 |
| Boss framework | Partial | Phases with lines, title card and music, topples, heart strikes, BossTry log rows. | 4 | 2 |
| The Heartroot (Guardian's Hollow) | Played once in an older version (11-22). Current fight unplayed. | First boss: 19 moves in three stages, three routes to an opening (parry, Rootlings, fire). | 5 | 4 |
| The Brukam (Brukam's Bridge) | Built, unplayed | Second boss on a 160 m bridge. Spans fall at 66%, stone skin at 33%. | 2 | 2 |
| Boss encounters as a raid kind | Partial | Fog gate with the stake shown, rest stone, 10% wear on failure, rematch after 24 real hours. | 3 | 2 |
| World reactions to fights | Built, unplayed | Hit materials, limps and blood trails, fire burning webs, frost freezing bile, rain dousing fire. | 4 | 1 |
| Living world creatures | Built, unplayed | Herds, watchers, warning birds, crows on kill sites, spirit bonds, winter tracks. | 3 | 1 |
| Bestiary and companion creature lore | Built, unplayed | Journal pages open in steps. Companions learn creatures and warn of known ones. | 3 | 1 |
| Co-op creatures | Played | The host decides. Friends replay strikes locally so dodges are fair. | 3 | 1 |

**Keep**
- Stealth that runs on senses, not a radius. Deeper than Valheim's sneak, close to Hunt: Showdown's sound game (from knowledge).
- Crowd pacing taken from real AI practice (DOOM tokens, The Last of Us flanker, Left 4 Dead pacing). It costs the player no attention.
- Warnings that tell you the answer, not only the danger, with shapes as well as colours. Whether six meanings is too many is still open ([TODO.md](TODO.md) 204).
- Enemies that learn without cheating, and never punish healing.
- Restrained elites with a stated answer and a reward to carry home.
- The Heartroot's three routes to an opening (skill, targets, world and tools). It needs play, not features.
- A world that reacts to the fight. No survival comparable has hazards that interact like this (from knowledge).
- A folk-tale roster: pillar B made into enemies.
- A real nemesis frame for an extraction game, closer to Shadow of Mordor than any extraction game.
- Nothing in scope needs removing. The only overlaps are the two thieves ([enemies-8](#enemies-8)) and the two meanings of "the Lost" ([enemies-11](#enemies-11)).

#### Missing

<a id="enemies-4"></a>**enemies-4. No way to see, creature by creature, what is fun, annoying or forgettable** (P1 · effort S · impact high · adjusted)
- Now: 41 creature definitions, 10 affixes and 3 Omens, most never fought by hand. TODO has carried 15 enemy questions since 11-15. The logs record every kill and hurt, but nothing rolls them up per creature, so new creatures keep coming before old ones are judged. Reviewer: the gauntlet can't run yet, because the spawn cheat makes only plain creatures (no chosen affix, no Lost One).
- Elsewhere: Monster Hunter's arena quests give a clean read on one monster at a time ([PC Gamer](https://www.pcgamer.com/games/rpg/monster-hunter-wilds-first-title-update-is-overflowing-with-new-stuff-a-long-awaited-grand-hub-arch-tempered-monsters-arena-quests-and-most-importantly-fashion/)). Hunt: Showdown bosses share a frame so players learn them one by one ([progameguides](https://progameguides.com/hunt-showdown/how-to-beat-every-boss-in-hunt-showdown/)).
- Do: (1) a Creatures view in the Playtest Runs window and analyse.py: met, killed, killed you, seconds to kill, share of damage taken. (2) Two F1 cheats: spawn a creature as an elite with a chosen affix, and summon a Lost One at rank N. (3) One 30-40 minute gauntlet tagged Liked or Confusing, before any new creature. Critic: the view is part of the logging batch.
- Evidence: [TODO.md](TODO.md) 200-224, [PlaytestRunsWindow.cs](../Assets/_Project/Scripts/Editor/Playtest/PlaytestRunsWindow.cs) 92, 121, [analyse.py](../Tools/Playtest/analyse.py) 150-204, [KillLedger.cs](../Assets/_Project/Scripts/Playtest/KillLedger.cs), [Cheats.cs](../Assets/_Project/Scripts/Playtest/Cheats.cs) 485-510.

<a id="enemies-5"></a>**enemies-5. Each Lost One has strengths but no weakness of its own, and its lines don't remember you** (P3 · effort M · impact medium · adjusted · play first)
- Now: a Lost One's traits are all strengths, and you learn one only when it flees. Its lines use only its name, past, raid and trait, never how it last met you. Reviewer: all Lost bodies already share a fear of fire and blunt ("Fire was always their fear"), so a shared weakness exists. What is missing is a personal one and a history in the lines.
- Elsewhere: Shadow of Mordor captains have weaknesses and fears found through intel, and come back scarred and angry ([GamesRadar](https://gamesradar.com/shadow-mordor-nemesis-system-amazing-how-works), [TechRadar](https://www.techradar.com/gaming/skulking-in-middle-earth-shadow-of-mordor-is-superb-and-the-nemesis-system-is-still-yet-to-be-bested-by-12-years-of-action-games)). Shadow of War captains show old wounds ([Game Developer](https://www.gamedeveloper.com/design/core-system-analysis-of-middle-earth-shadow-of-war)).
- Do: after [enemies-v1](#enemies-v1), [enemies-2](#enemies-2) and one hand-played Lost encounter: (1) history words in the lines (what last hurt it, where it fled, what it carries). (2) One personal weakness, learned through existing channels (companion lore, the Norns' Well, the Seeker's Lodge). No new title card, or only as an option that is off by default.
- Evidence: [LostOneSettings.cs](../Assets/_Project/Scripts/Raids/Lost/LostOneSettings.cs) 136, 177-221; [LostOneRules.cs](../Assets/_Project/Scripts/Raids/Lost/LostOneRules.cs) 167; [RaidLostOnes.cs](../Assets/_Project/Scripts/Raids/Lost/RaidLostOnes.cs) 111-177; [CompanionSignatureCaster.cs](../Assets/_Project/Scripts/Companions/Callings/CompanionSignatureCaster.cs) 474.

<a id="enemies-7"></a>**enemies-7. Nothing swims, so in the Marsh the deep is safe from every melee creature** (P3 · effort M · impact medium · adjusted)
- Now: no creature can swim, and melee creatures wait 20 s at the shore. The Marsh's rule is "the deep belongs to the Lindorm", but the deep belongs to nobody. Reviewer: shooters never give up on a swimmer, and the Marsh's commonest roamers shoot, so water is already exposed. The Lindorm exists only as a raid event.
- Elsewhere: Valheim's Leech lives only in water, can't leave it, and can be shot from shore ([TheGamer](https://www.thegamer.com/valheim-swamp-aggresive-creatures-surviving-attacks/), [wiki](https://valheim.fandom.com/wiki/Creatures)).
- Do: make it the Marsh's one new creature, built only after the [enemies-4](#enemies-4) gauntlet and a Marsh playtest: a water-bound grabber (the Lindorm's young or a drowned Draug) that can't follow onto land. Critic: [survival-5](#survival-5) asks for the same creature; build it once.
- Evidence: [MonsterDefinition.cs](../Assets/_Project/Scripts/Content/MonsterDefinition.cs) 97-98, [MonsterAI.Fighting.cs](../Assets/_Project/Scripts/AI/MonsterAI.Fighting.cs) 54-66, [DeepWater.cs](../Assets/_Project/Scripts/AI/DeepWater.cs), [RaidIdentityResearch_2026-11-17.md](RaidIdentityResearch_2026-11-17.md).

<a id="enemies-9"></a>**enemies-9. Folk laws: knowing the old stories does not help you beat folk creatures** (P2 · effort M · impact medium · adjusted)
- Now: only one old law works in a fight: fire ends the Draug. Iron does nothing against the hidden folk, trolls don't stiffen at dawn, and steel does nothing against the Nøkk. Reviewer: this is your open question D3 from 11-17 ("adopt the Old Ways as laws?", recommended: start with steel and fire), never answered. Some laws already work outside combat (the Hidden Folk trader refuses iron; a Petrified Trolls set piece).
- Elsewhere: Shadow of Mordor fears weaken an orc ([GamesRadar](https://gamesradar.com/shadow-mordor-nemesis-system-amazing-how-works)). Hunt: Showdown bosses have weaknesses you bring ammo for ([bloxodes](https://bloxodes.com/wiki/hunt-showdown/targets)). Valheim's Elder is weak to fire ([PCGamesN](https://www.pcgamesn.com/valheim/the-elder-guide)).
- Do: ask D3 again in short form. If yes, build two laws: "steel binds the hidden folk" (iron in the bag protects it from the Tusse and keeps the Huldra off, which also answers [enemies-8](#enemies-8)) and "trolls stiffen at dawn" (a slow window, not a kill). One line per creature page, nothing on the HUD. Critic: extend the existing SpiritBonds rather than adding a parallel FolkKind (see [section 4.4](#gap4)).
- Evidence: [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) 812-819, [MonsterAI.Thief.cs](../Assets/_Project/Scripts/AI/MonsterAI.Thief.cs) 186-187, [RisesAgain.cs](../Assets/_Project/Scripts/AI/RisesAgain.cs), [RaidMapGenerator.ValleyDressing.cs](../Assets/_Project/Scripts/Raids/Map/RaidMapGenerator.ValleyDressing.cs) 187.

<a id="enemies-13"></a>**enemies-13. Creatures never meet each other: no quarrels, hunts or turf fights** (P3 · effort M · impact low · confirmed · play first)
- Now: every hostile creature is on one side, so creatures are only ever seen hunting you. A troll never chases a Draug from its barrow, and wolves are never found on a deer.
- Elsewhere: Monster Hunter's turf wars are scripted clashes the hunter can use ([wiki](https://monsterhunterwiki.org/wiki/Turf_Wars)).
- Do: not a faction system. Two or three written raid events from existing parts: a Stone Troll and a Draug quarrelling over a hoard, wolves on a kill that leave it if you are quiet, a Fossegrim playing a troll to sleep. After the existing creatures have been played.
- Evidence: [Faction.cs](../Assets/_Project/Scripts/Combat/Faction.cs) 8-18, [Wildlife.cs](../Assets/_Project/Scripts/Environment/Wildlife.cs).

#### Improve

<a id="enemies-1"></a>**enemies-1. The Brukam, the second boss, plays like a Stone Troll with a bigger health bar** (P2 · effort M · impact high · adjusted)
- Now: he uses the Stone Troll's four moves, has no topple, no target or tool that opens him up, and no hoard to tempt you in phase 3. After the Heartroot's 19 moves, it feels like a step back. You chose a toll for his bridge on 11-17, and it was never built. Reviewer: blunt weakness and the stone throw at 66% are already built, and the GDD asks for part of the shared kit.
- Elsewhere: V Rising bosses each have their own gimmick and answer ([PlayStation Blog](https://blog.playstation.com/?p=392590)). Monster Hunter uses the arena for openings (via [HeartrootPlaytest_2026-11-23.md](HeartrootPlaytest_2026-11-23.md) §3). Valheim bosses each have their own summon, arena and power ([BisectHosting](https://www.bisecthosting.com/blog/valheim-forsaken-powers-buffs-stats-boss-summons-how-to-get)).
- Do: (1) build the toll: a second gate choice "Pay the toll" (Hearth Ember and Life Orbs) that opens the Marsh without Mountain Leap; it needs a small EncounterGate code change. (2) One opening of his own: a charge across the deck that topples him for about 5 s if it ends against a pier, plus stage falls at 66% and 33%. (3) The phase-3 hoard ledge from GDD 10.7. Tune moves only after a logged Heartroot try. Critic: the toll design was approved ([BossEncounterResearch_2026-11-17.md](BossEncounterResearch_2026-11-17.md) lines 143 and 240), so confirm in one line, then build. [quests-v3](#quests-v3) is the confirmation.
- Evidence: [Brukam.asset](../Assets/_Project/Data/Monsters/Brukam.asset) 41-229, 305; [StoneTroll.asset](../Assets/_Project/Data/Monsters/StoneTroll.asset) 41; [EncounterGate.cs](../Assets/_Project/Scripts/Raids/Encounters/EncounterGate.cs) 92-93; [GameDesignDocument.md](GameDesignDocument.md) §10.7; [RaidIdentityResearch_2026-11-17.md](RaidIdentityResearch_2026-11-17.md) decision 1.

<a id="enemies-2"></a>**enemies-2. The Lost grow into *damage sponges* bigger than the bosses, and each death makes them bigger** (P1 · effort S · impact high · adjusted)
- Now: (*damage sponge* = an enemy that is hard only because it has a lot of health.) A Lost One's health multiplies its traits, rank and scars with no ceiling. A rank 4 Lost One averages about 1,500 health (the Brukam has 1,260). A rank 5 one in mail reaches about 2,600 to 3,900, Heartroot size or more. Each time it kills you, it gains a rank, so a player who is losing meets a longer fight more often. Reviewer: there are 10 traits (average x1.36), not nine. You were told on 11-17 that rank 5 is about 7x a body's health. The Berg-jutul example is wrong (it can't be an elite). Below rank 5 it flees at 30%, so the full fight happens only at rank 5. It breaks your accepted "elites about one minute" target several times over.
- Elsewhere: Grinding Gear Games nerfed stacked defensive modifiers in Path of Exile because they "extend the length of the fight exponentially" ([forum](https://www.pathofexile.com/forum/view-thread/3299347/filter-account-type/staff)). Shadow of Mordor captains grow but always have weaknesses ([Game Developer](https://www.gamedeveloper.com/design/core-system-analysis-of-middle-earth-shadow-of-war)).
- Do: (1) cap the Lost One's own multiplier at about 2.5x its body's health, before the raid tier (one Mathf.Min). (2) Let ranks add moves, not health. (3) Weight the trait pool toward offence and behaviour over Ironhide and Regrowing. Ship with [enemies-v1](#enemies-v1).
- Evidence: [RaidLostOnes.cs](../Assets/_Project/Scripts/Raids/Lost/RaidLostOnes.cs) 91-94, [EliteCreature.cs](../Assets/_Project/Scripts/Raids/Elites/EliteCreature.cs) 61-73, 146-150, [LostOneSettings.asset](../Assets/_Project/Resources/LostOneSettings.asset) 60-90, [LostOneSettings.cs](../Assets/_Project/Scripts/Raids/Lost/LostOneSettings.cs) 138-141. Memory note `safe-haven-boss-encounters`.

<a id="enemies-3"></a>**enemies-3. Freeze the Heartroot until it is played again** (P1 · effort S · impact high · confirmed · play first)
- Now: the only hand-played try (11-22) ended in a death at 4:10 with about 70% of its health left. A later logged run beat it in 3 minutes, with backstabs, heart strikes and fire doing 55-75% of the damage. Its data has changed in three rounds since your try. The fight swings between "no way in" and "too easy" depending on whether you find the topple route. It gates Troll Valley, so most players will meet it.
- Elsewhere: Elden Ring's Rennala and the Greatwood show the opening clearly (via [HeartrootPlaytest_2026-11-23.md](HeartrootPlaytest_2026-11-23.md) §3). Monster Hunter gives several routes to topples (from knowledge).
- Do: change nothing until two logged tries exist, one by you and one by a friend who isn't told about the Rootlings or braziers. Judge against the 12-03 targets: 6-10 minutes, no damage kind above 35%, at least one topple from each route. If one route dominates, cut its payoff rather than add a fourth route.
- Evidence: [HeartrootPlaytest_2026-11-23.md](HeartrootPlaytest_2026-11-23.md), [CombatAndAnimationReview_2026-12-03.md](CombatAndAnimationReview_2026-12-03.md) balance table, [TheHeartroot.asset](../Assets/_Project/Data/Monsters/TheHeartroot.asset), [BossTryLog.cs](../Assets/_Project/Scripts/Playtest/BossTryLog.cs).

<a id="enemies-6"></a>**enemies-6. Each raid's creatures blur together** (P2 · effort S · impact medium · adjusted)
- Now: about 30% of the roamer weight in Troll Valley and the Moss Marsh is the same wolves, Mistwings and boars as the Misty Woods, so a new raid opens with familiar fights. Woods tier I pulls nine kinds, including the Marsh-named Bog Troll. Reviewer: "fewer ranged at tier I" (Marsh Light moved to tier II) was your own 11-20 call. The Troll Runt is a small troll and fits your "small trolls" signature. The Bog Troll at tier I does break "specials rarer and later".
- Elsewhere: in Valheim each biome is remembered by its own creatures ([wiki](https://valheim.fandom.com/wiki/Creatures)). Monster Hunter locales are known by their monsters (from knowledge).
- Do: data only. In the Valley and Marsh, lower wolf, Mistwing and boar to about 10-15% together. In the Woods, keep fewer ranged at tier I, extend the small widow to tiers I-III, move the Bog Troll to tier II or later, and keep the Runt (but see [enemies-8](#enemies-8)). Ask before adding a weak Marsh Light at tier I.
- Evidence: [MistyWoods_Roamers.asset](../Assets/_Project/Data/Raids/SpawnTables/MistyWoods_Roamers.asset), [TrollValley_Roamers.asset](../Assets/_Project/Data/Raids/SpawnTables/TrollValley_Roamers.asset), [MossMarsh_Roamers.asset](../Assets/_Project/Data/Raids/SpawnTables/MossMarsh_Roamers.asset). Commit 78a27c2df. Memory note `safe-haven-batch-1122-spiders-breaches`.

<a id="enemies-10"></a>**enemies-10. Boss rematches only add numbers** (P3 · effort S · impact medium · adjusted · play first)
- Now: a rematch at a higher tier is the same fight with more health and damage. Every Heartroot and Brukam move is From Tier 0, while ordinary creatures already gain moves by tier. The rematch waits 24 real hours, the only real-time wall in the game. Reviewer: the 24-hour wait is your own 11-17 decision. Only "real or game hours" (Q3) is open.
- Elsewhere: Hades' Extreme Measures gives bosses new moves and arenas ([Supergiant](https://www.supergiantgames.com/blog/hades-welcome-to-hell-update-patch-notes/)). Valheim paces rematches by the offering, with no lockout ([BisectHosting](https://www.bisecthosting.com/blog/valheim-forsaken-powers-buffs-stats-boss-summons-how-to-get)).
- Do: keep the wait and ask Q3 again (24 game hours, as R7 recommended). Add one or two From Tier moves per boss for rematches, as BossEncounterResearch 1.6 planned. An offering at the gate would come on top of the wait, and challenges your 11-17 call.
- Evidence: [TheHeartroot.asset](../Assets/_Project/Data/Monsters/TheHeartroot.asset), [Brukam.asset](../Assets/_Project/Data/Monsters/Brukam.asset), [Draug.asset](../Assets/_Project/Data/Monsters/Draug.asset), [SystemDesignReview_2026-11-17.md](SystemDesignReview_2026-11-17.md) 342, 377, [GameDesignDocument.md](GameDesignDocument.md) §5.4.

<a id="enemies-12"></a>**enemies-12. The apex trolls don't change when badly hurt** (P3 · effort M · impact low · adjusted · play first)
- Now: reviewer: many creatures already change when hurt (Fury, Desperate, Below Health moves). What is true is that the Old Moss Troll and the Berg-jutul have no hurt mood, and no creature breaks off to a lair. Your only choices are to fight them to the death or walk away.
- Elsewhere: a hurt Monster Hunter monster limps to its nest to sleep, and hunters follow ([Shacknews](https://www.shacknews.com/article/103008/monster-hunter-world-how-to-trap-a-monster)).
- Do: data only first: give both apex trolls a hurt mood like the Stone Troll. Consider "limps home along its blood trail and sleeps" only after they are played, and only if players want to finish them. Reviewer: a sleeping, wounded apex is easier to farm, against the GDD's "avoid, don't farm".
- Evidence: [CreatureWounds.cs](../Assets/_Project/Scripts/AI/CreatureWounds.cs), [CreatureSleep.cs](../Assets/_Project/Scripts/Raids/CreatureSleep.cs), [GameDesignDocument.md](GameDesignDocument.md) §10.5.

<a id="enemies-v1"></a>**enemies-v1. A Lost One below the top rank escapes every raid, so a good player can never lay it to rest** (P1 · effort S · impact high · added by reviewer)
- Now: below rank 5 it flees at 30% health unless staggered, can't be hurt while fleeing, and vanishes with no loot. Next raid it is back at full health with more scars. So laying it to rest needs one burst from above 30% to dead, or killing it while staggered. Otherwise it must first kill you four times to reach rank 5. A good player sees "it fled" forever, and the three-slot roster never frees. Its Desperate mood starts at the same 30%, so it never shows. Critic: your log has Hurt rows from Lost bodies in 7 sessions and none laid to rest, which supports this (the run mixes in probe sessions).
- Elsewhere: Shadow of Mordor captains can flee, but you can kill one for good once you know its weaknesses ([gamepressure](https://gamepressure.com/shadowofmordor/weak-and-strong-points-of-the-members-of-the-saurons-army/z669b5)).
- Do: a small rule change. (1) Limit escapes (for example at most two in its life), after which it fights to the end. (2) Or let a finishing blow during the flee lay it to rest. (3) Move the hurt mood above the flee line (for example 40%). (4) Add LostMet, LostFled, LostRested and LostKilledYou rows. Build with [enemies-2](#enemies-2), then play one Lost encounter by hand. Critic: use these four rows, not the ones in [whole-v2](#whole-v2).
- Evidence: [LostOneRules.cs](../Assets/_Project/Scripts/Raids/Lost/LostOneRules.cs) 163-165, [RaidLostOnes.cs](../Assets/_Project/Scripts/Raids/Lost/RaidLostOnes.cs) 17, 37, 130-141, [LostOne.cs](../Assets/_Project/Scripts/Raids/Lost/LostOne.cs) 117-121, 165-177, [LostOneTests.cs](../Assets/_Project/Scripts/Editor/Tests/LostOneTests.cs) 219-238, [AgentDecisions_2026-11-17.md](AgentDecisions_2026-11-17.md) 143-145.

#### Remove / merge / simplify

<a id="enemies-8"></a>**enemies-8. Two thieves overlap, and in Troll Valley about one roamer in four is a thief** (P2 · effort S · impact medium · adjusted)
- Now: the Tusse and the Troll Runt steal the same way. In Troll Valley they are about 27% of roamer weight from tier II, and the Runt is the second commonest creature. The Tusse's escape distance was cut to 18 m, but the Runt's is still 40 m. No log row records theft. Reviewer: you have met the Tusse and asked for it to be slower when laden, so you wanted it catchable, not rarer.
- Elsewhere: Diablo's treasure goblin is rare, and chasing it is a bonus, not getting your own items back (from knowledge).
- Do: now, set the Runt's escape distance to 18 m, let at most one Runt in a group steal, and add Stolen and Recovered rows. Then propose the merge: theft stays on the Tusse (the folk-tale thief), and the Runt becomes the Valley's dirt-throwing pelter. Your call.
- Evidence: [Tusse.asset](../Assets/_Project/Data/Monsters/Tusse.asset), [TrollRunt.asset](../Assets/_Project/Data/Monsters/TrollRunt.asset), [TrollValley_Roamers.asset](../Assets/_Project/Data/Raids/SpawnTables/TrollValley_Roamers.asset), [PlaytestLogger.cs](../Assets/_Project/Scripts/Playtest/PlaytestLogger.cs). Memory note `safe-haven-monster-roles`.

<a id="enemies-11"></a>**enemies-11. Later idea: a long-lost companion could walk as one of the Lost** (P3 · effort S · impact medium · adjusted · play first)
- Now: the nemesis Lost and companions lost on a raid are both "a settler the mist took". Reviewer: players see different words (the companion rumour is "Someone Wandering"), so no rename is needed. The overlap is only in code names. The new part is the idea itself: a grudge with someone you knew.
- Elsewhere: the best Shadow of Mordor stories come from shared history ([Game Developer](https://www.gamedeveloper.com/design/core-system-analysis-of-middle-earth-shadow-of-war)).
- Do: no rename. Keep the idea as a later proposal, after both systems are played. If built, the companion always kneels and comes home, so your 11-03 rule (no permanent companion death) holds.
- Evidence: [TheLost.asset](../Assets/_Project/Data/Raids/Rumours/TheLost.asset), [RaidCompanions.cs](../Assets/_Project/Scripts/Raids/RaidCompanions.cs) 30-33, [LostOneJournal.cs](../Assets/_Project/Scripts/Journal/LostOneJournal.cs). Memory note `safe-haven-raid-companions`.

### 3.4 The raid loop

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Destinations, tiers and gear score | Played | Misty Woods (tiers I-V), Troll Valley (II-V), Moss Marsh (III-V). The planner opens on the highest tier your gear is ready for. | 3 | 2 |
| Briefing | Played | Picture cards for everything the run's seed holds: hour, mood, weather, rumours, the Lost, asks, dangers. Rumours are true. | 4 | 3 |
| Planner knobs (Sparks, map size, runes, Omens, Fates, companion) | Reviewer: Omens (12-03) and Fates (12-08) built, unplayed | Extra time, a bigger map, raid modifiers, opt-in difficulty, two-sided modifiers, a companion slot. | 3 | 4 |
| Ready page | Unknown | Lists problems before leaving (not fed, broken pack, a breach near) and lets you eat or craft for the road. | 2 | 2 |
| Generated raid maps | Played | A new forest from each seed. Checks that every exit can be reached. | 4 | 1 |
| Raid places (themed sites, small finds, guarded camps, trail walkers) | Played | Resources in themed groups. Every pocket holds a cache or a small find. | 3 | 1 |
| Raid events, chains and legends | Played | 43 events with a warning, a lit site and priced choices. Marks lead to follow-ups. Legends happen once per save. | 4 | 3 |
| Rumours and the Haven's asks | Played | 2-3 seeded rumours plus up to three residents' asks. | 3 | 2 |
| Danger stages, stage loot, gather bonus, Mist-touched | Played (Mist-touched starts at the first stage). Only overtime mist steps unplayed. | Stages at 8:00, 4:00 and 1:00 left bring stronger creatures and +25/50/80% loot. | 3 | 2 |
| Stage reveals (Glint, Hoard, guarded veins) | Played | A richer cache is marked gold on the map at a stage. | 2 | 2 |
| Raid clock, Portal Sparks, overtime portals | Clock played. Overtime unplayed. Sparks probably never used. | A 12-minute clock. When it runs out, every stone opens for 180 s of overtime. | 2 | 2 |
| Extraction (light, hold, contest, windows, alarms, held portal) | Played, including late and alarmed exits | One press lights a stone. The circle fills only while you are in it and no hostile is. The beacon calls the forest in. | 4 | 2 |
| Death and time-out rules (Gentle, Normal, Harsh) | Played. Reviewer: the first three "Died" results were 2 deaths and 1 quit. | A failed raid keeps knowledge, the safe pocket and worn gear, and loses the bag. Gentle and Normal are identical in raids. | 3 | 2 |
| Durability and repair | Played | Weapons wear per swing, the pack per blow taken. Mend All at the bench. | 2 | 2 |
| Safe pocket | Unknown | Never lost (except on Harsh). Grows from 1 slot to 4. | 2 | 1 |
| Loot tables, rarity, regional and elite loot | Played | Loot table assets per creature, cache and raid, scaled by tier, night, stage and modifiers. | 4 | 1 |
| Body loot and the loot window | Played | Loot waits on a glowing body. Quick Loot (off by default) came on 12-08. | 2 | 3 |
| Carry space (slots, weight, packs, carts, doves) | Played | 10 base slots plus a pack, 90 carry weight. Carts and doves add more. | 3 | 3 |
| Results screen | Played | The haul as pictures, kept before lost, with "Everything is home for X" and "Closer to X". | 4 | 1 |
| What only raids give | Played | Relics, people, plans, living things, breach blows, essence. | 4 | 2 |
| Raid companions | Built, unplayed | A resident comes along. If lost, they must be found again as a stranger. | 3 | 2 |
| The Lost and the plunder leader | Played (met in several raids; one plunder at home) | Named hunters carry what a death took. A lost breach's leader carries the plunder. | 4 | 2 |
| Oath powers in raids (Dovecote, Hearth-Tree, sagas) | Built, unplayed | Doves carry stacks home. The Hearth-Tree turns one killing blow into an extraction. | 3 | 2 |
| God rays and edge glow over raid places | Possibly played in the last sessions only | Coloured light that clears the mist over each kind of place, and a glow at the screen edge. Stage reveals have none. | 2 | 1 |

**Keep**
- The 11-22 pacing changes worked: raids are about 60% longer (median 440 s against 273 s), The Hunt began in 10 raids against 0, and 40% of events were reached against 25%. Tune numbers, not structure.
- A truthful briefing from the same seed, so choosing a run is informed, not a gamble.
- Extraction is a stand, not a button. The fill rules are clearer than Deep Rock Galactic's or Dark and Darker's.
- Loss that stings but can be won back (kept gear with wear, kept practice, the Lost carry what a death took). Tarkov and Arc Raiders have no way to win a loss back.
- The results screen ties the haul to home, with pictures, not a text wall.
- Generated maps with fairness checks: every exit is checked reachable.
- Nothing in this group needs to go.

#### Missing

<a id="raids-2"></a>**raids-2. No grace for a new character's first raid falls** (P2 · effort S · impact high · adjusted)
- Now: in your 11-27 new game, the first three raids ended as "Died". Reviewer: the second one was a pause-menu quit, so it was 2 deaths and 1 quit. Each death cost the whole bag. Gentle changes nothing in raids. The stone burst and tier I were re-tuned on 12-03, after these deaths, so the evidence comes from older tuning.
- Elsewhere: Arc Raiders gives free loadouts and a companion to "soften the blow of defeat" for new players. Hades makes death "not a waste" (both via [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) §4.2). Deep Rock Galactic pays something for a failed mission ([wiki](https://deeprockgalactic.wiki.gg/wiki/Mission)).
- Do: (1) replay the first 3 raids of a new game on the current build. (2) Then ask about a one-time first-raid grace (until the first extraction, not on Harsh) that reuses the Hearth-Tree's "fall becomes extraction" path. (3) Ask separately if Gentle should soften raid falls; this reverses your accepted 11-22 "raids stay as they are". Critic: first [quests-v1](#quests-v1), then a retest, then [whole-1](#whole-1)'s spawn list, which keeps the death rule, before any grace.
- Evidence: [DeathSettings.asset](../Assets/_Project/Resources/DeathSettings.asset), [RaidOathPowers.cs](../Assets/_Project/Scripts/Raids/RaidOathPowers.cs) 8-11, [GameOptions.cs](../Assets/_Project/Scripts/Core/Options/GameOptions.cs) 46-51, [TODO.md](TODO.md) 738. Log `20261127-202056.csv` 14.61-27.00 min.

<a id="raids-6"></a>**raids-6. The West Beacon wins because the other Woods exits are shut or missing when players leave** (P2 · effort M · impact medium · adjusted)
- Now: West Beacon 15 lights, East Beacon 4, Hollow Oak 3. Reviewer: the exits' own data explains it. The West is always open. The East shows in 70% of raids and goes dark at 240 s left. The Hollow Oak opens only at 180 s left, but players light at a median of about 305 s left. No exit stands mid-map, and no rumour leads to a hidden door.
- Elsewhere: Dark and Darker portals appear after a while, so you must find a way out ([wiki](https://darkanddarker.wiki.spellsandguns.com/Escape_Portal)). Tarkov and Arc Raiders have paid, keyed and closing exits (via [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) §4.1).
- Do: (1) data only: open the Hollow Oak at The Mist Stirs (480 s left) or about 360 s, keep its fast hold, and read ExitLit by name. (2) Bring R8 (a mid-map stone that opens at a stage; a rumour's back door) back to you as a question. You deferred it until a playtest, which has now happened.
- Evidence: [RaidLayoutAnalysis_2026-11-26.md](RaidLayoutAnalysis_2026-11-26.md) F7, R8, Q3; [ExtractionPoint.cs](../Assets/_Project/Scripts/Raids/ExtractionPoint.cs) 35-50. Log ExitLit rows.

#### Improve

<a id="raids-1"></a>**raids-1. Full bags end raids, mostly through overflow at ore nodes** (P2 · effort M · impact high · adjusted)
- Now: 11 of 23 raids ended with every slot used, and 16 at 90% or more. Reviewer: most refusals are gathering overflow at nodes (copper ore 44, small rocks 27, tin ore 10), not at the loot window. The 146 "loot left" rows are bodies never opened before the raid ended. The bag already has Drop (Ctrl+right-click), so a swap would be a convenience. Only Rough Hide stacks to 20; the other commons stack to 50-99.
- Elsewhere: Darkest Dungeon makes you pick what to leave, and a full pack is an accepted reason to go home ([Steam forum](https://steamcommunity.com/app/262060/discussions/0/1696045708647193695)). In Tarkov, value per slot matters most ([AFK Gaming](https://afkgaming.com/esports/guide/everything-about-secure-containers-in-escape-from-tarkov)).
- Do: (1) make the next playtest build with Quick Loot on, and split "never opened" from "no room". (2) Raise Rough Hide's stack to 50. (3) After that playtest, read LeftBehind by source. (4) Ask whether a full bag should end raids, as in Tarkov and Darkest Dungeon, before adding carry space. That topic is your deep-dive item 7. Critic: this question comes before [whole-v1](#whole-v1) and [companions-1](#companions-1). [items-4](#items-4) is safe either way.
- Evidence: [LootWindow.cs](../Assets/_Project/Scripts/UI/LootWindow.cs) 360, 411; [LootableRemains.cs](../Assets/_Project/Scripts/Items/LootableRemains.cs) 314, 680; [ResourceSource.cs](../Assets/_Project/Scripts/ResourceInventory/ResourceSource.cs) 232, 245; [ItemInventoryWindow.cs](../Assets/_Project/Scripts/UI/ItemInventoryWindow.cs) 143, 357. Log `20261127-202056.csv`.

<a id="raids-3"></a>**raids-3. Glints and Hoards already pay better, but nobody reaches them** (P2 · effort M · impact high · adjusted)
- Now: in 31 stage reveals, not one cache was opened. Reviewer: caches do roll relics and inscriptions more often at a Glint (about 1.9x) and a Hoard (about 2.7x), so the better pay exists; the player just can't see it. Reveals land 102-132 m away, marked only by a message and gold on the minimap rim (see [raids-v1](#raids-v1)).
- Elsewhere: Path of Exile 2 splits rarity from quantity on the waystone ([Maxroll](https://maxroll.gg/poe2/resources/rolling-waystones-and-precursor-tablets)). Arc Raiders' night raids raise loot value ([GamesRadar](https://www.gamesradar.com/games/third-person-shooter/arc-raiders-electromagnetic-storms)). (Reviewer: the Dark and Darker "down portal" example is out of date.)
- Do: (1) make reveals findable first ([raids-v1](#raids-v1)) and say the upside in the existing line ("a relic or an inscription is likelier there"). (2) Read RevealOpened after one playtest. (3) Only if players reach reveals and still ignore them, move part of the stage bonus from amounts to rarity for creature drops.
- Evidence: [LootCache.cs](../Assets/_Project/Scripts/Raids/LootCache.cs) 102, 256-263; [ItemDropTable.cs](../Assets/_Project/Scripts/Items/ItemDropTable.cs) 92-94, 128-135; [MistyWoods.asset](../Assets/_Project/Data/Raids/MistyWoods.asset) 941-981.

<a id="raids-4"></a>**raids-4. The same three events open most Woods raids** (P1 · effort S · impact medium · adjusted)
- Now: the first event slot comes about 45 s in, and only three common events may start that early: the Charcoal Clamp, the Overturned Wagon and the Trapped Pedlar. So every Woods raid's first event is one of them. The wagon's "Search it carefully" was chosen 7 times of 7, and the bridge riddle got the same answer 4 times (it has one riddle). Nothing remembers earlier raids. Reviewer: the Old Barrow (earliest 90 s) came in the second slot; the Woods pool holds 23 events.
- Elsewhere: Darkest Dungeon varies curios by dungeon and length ([wiki](https://darkestdungeon.wiki.gg/wiki/Expedition)). Hades favours what you haven't seen (from knowledge).
- Do: (1) data only: let 3-4 more Woods events open at 45 s or earlier (for example Snare Line, Woodcutter's Last Tree, Thickening Fog, Beacon Light). (2) Add a per-character memory: x0.3 weight for an event met in the last 2 raids, in both RaidEventPicker and RaidForecast. (3) Add 2-3 riddles to the Bridge Toll.
- Evidence: [RaidEventPicker.cs](../Assets/_Project/Scripts/Raids/Events/RaidEventPicker.cs) 23-36, [MistyWoods.asset](../Assets/_Project/Data/Raids/MistyWoods.asset) 1083, [BridgeToll.asset](../Assets/_Project/Data/Raids/Events/BridgeToll.asset) 26. Memory note `safe-haven-raid-events-plan`.

<a id="raids-5"></a>**raids-5. Choices priced in seconds are free** (P3 · effort S · impact medium · adjusted)
- Now: players light the way home with about 5 minutes left, so "costs 30 seconds, quiet" costs nothing (chosen 7 of 7), and Portal Sparks buy time nobody runs out of. Reviewer: Mist-touched and the shrinking holds do apply (The Mist Stirs began in 21 of 23 raids). Only overtime and Collapse go unreached. You chose overtime portals and Mist-touched on 11-17 and rejected a shorter clock.
- Elsewhere: Dredge raises one readable panic meter at night ([guide](https://casualgameguides.com/walkthroughs/dredge/night-panic-aberrations-explained)). Darkest Dungeon spends time through provisions ([wiki](https://darkestdungeon.wiki.gg/wiki/Expedition)). Arc Raiders shuts exits as the round goes on (via [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) §4.2).
- Do: keep the clock. In the event content pass (with [raids-4](#raids-4)), re-price "costs N seconds" choices in what binds now: noise, tool wear, bag room, a rescued person's safety. Build nothing at the clock's end until a raid reaches it.
- Evidence: [TradersWagon.asset](../Assets/_Project/Data/Raids/Events/TradersWagon.asset) 34-35, [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 1317-1330, [PlaytestLogger.cs](../Assets/_Project/Scripts/Playtest/PlaytestLogger.cs) 591.

<a id="raids-9"></a>**raids-9. Safety nets pile up later in the game** (P3 · effort S · impact medium · adjusted · play first)
- Now: on top of kept gear and practice, a later player can have a 4-slot safe pocket, doves carrying stacks home, a Hearth-Tree rescue that turns death into an extraction, and an exit held open all raid. Together they can quietly erase Pillar C (meaningful risk). Reviewer: the Hearth-Tree is the 4th-rank oath (late game), and each oath is one of a pair, so no player has every net. No oath existed during your run.
- Elsewhere: in Tarkov only the secure container is sure ([AFK Gaming](https://afkgaming.com/esports/guide/everything-about-secure-containers-in-escape-from-tarkov)). Arc Raiders' safe pocket needs a paid augment ([allthings.how](https://allthings.how/arc-raiders-safe-pockets-increase-slots-and-keep-loot-on-death)).
- Do: a watch item for a late-game playtest. Log when the Hearth-Tree fires and when doves fly. Narrow the Hearth-Tree only if late raids stop feeling risky. Critic: add no new safety net ([companions-4](#companions-4), [raids-2](#raids-2), [survival-2](#survival-2)) until those rows exist.
- Evidence: [ItemInventory.cs](../Assets/_Project/Scripts/Items/ItemInventory.cs) 73-90, [RaidOathPowers.cs](../Assets/_Project/Scripts/Raids/RaidOathPowers.cs) 8-13, [ExperienceTracker.cs](../Assets/_Project/Scripts/Progression/ExperienceTracker.cs) 22-23, [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) 29.

<a id="raids-10"></a>**raids-10. Striking a breach's gathering place is offered but almost always skipped** (P3 · effort S · impact medium · confirmed)
- Now: the rumour came up in 6 raids and was reached once. The card says "the next breach comes weaker" but not how much, though the system tracks it and the GDD promises up to 60% off. Two of the skips were in the death and quit raids, so the sample is small.
- Elsewhere: Deep Rock Galactic shows secondary objective bonuses up front (via [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) §4.1). Darkest Dungeon shows quest rewards before you embark (from knowledge).
- Do: on the rumour card, show the coming breach as pictures with numbers: the attackers' faces with "about 14 → about 9" and its day. A won strike shows "Closer to a safe night" on the results screen. Words and pictures only. Critic: these pictures go on [whole-7](#whole-7)'s single "threat at home" slot.
- Evidence: [BreachSource.asset](../Assets/_Project/Data/Raids/Rumours/BreachSource.asset) 16, [GameDesignDocument.md](GameDesignDocument.md) §7.7. Log EventSkipped rows.

<a id="raids-11"></a>**raids-11. Raid companions are built but were never taken** (P3 · effort S · impact low · confirmed · play first)
- Now: no human raid included a companion. The GDD's worked raid and the callings (12-04) assume one. We don't know if players skip it because a resident is needed at home, or because they don't see the slot. Reviewer: the only companion rows are agent probes, and the planner row already shows the calling.
- Elsewhere: in Darkest Dungeon, the party is chosen against the dungeon's known threats (from knowledge).
- Do: play the next raids with a companion on purpose. Change nothing else until then.
- Evidence: [RaidCompanions.cs](../Assets/_Project/Scripts/Raids/RaidCompanions.cs), [GameDesignDocument.md](GameDesignDocument.md) §22.1. Memory notes `safe-haven-raid-companions`, `safe-haven-companion-callings`.

<a id="raids-v1"></a>**raids-v1. Glint, Hoard and vein reveals are the only raid places with no light** (P1 · effort S · impact high · added by reviewer)
- Now: a reveal gets one message line and a gold mark on the minimap rim, 77-156 m away. Events, rescues, legends and exits all get the 12-01 god ray and the screen-edge glow. You chose beams plus edge glow on 12-01 because "a beam alone can't lead the way from afar". From the top-down camera nothing leads the eye to a reveal. 0 of 31 revealed caches were opened.
- Elsewhere: Dark and Darker portals glow blue on the ground before they rise ([wiki](https://darkanddarker.wiki.spellsandguns.com/Portals)). Diablo IV's Helltide chests show only when you are near, the opposite of what a timed reveal needs ([Icy Veins](https://www.icy-veins.com/d4/guides/helltide-mystery-chest-locations/)).
- Do: (1) give revealed caches and veins the existing pale-gold "Find" light, fading once opened or mined. (2) Add one clause to the reveal line about what it may hold. (3) Read RevealOpened before touching stage loot numbers ([raids-3](#raids-3)).
- Evidence: [RaidEventSite.cs](../Assets/_Project/Scripts/Raids/Events/RaidEventSite.cs) 129-147, [ExtractionPoint.cs](../Assets/_Project/Scripts/Raids/ExtractionPoint.cs) 120, [StageReveal.cs](../Assets/_Project/Scripts/Raids/StageReveal.cs) 106-107, 162, [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) §2.4.

<a id="raids-v2"></a>**raids-v2. A pause-menu quit is logged and remembered as a raid death** (P2 · effort S · impact medium · added by reviewer)
- Now: quitting mid-raid ends the raid as a fall (your K1 rule: quitting must not be cheaper than dying). That is right, but nothing tells a quit from a death. The quit also counts toward Grows With Falls and weights "where you fell" events for a place where nobody fell. This review's own death count was off because of it.
- Elsewhere: Tarkov charges a death's price for leaving early but records it as "Left the Action" (from knowledge).
- Do: keep the cost rule. Mark the report as a quit, write "Died (quit)" in the row, and fold it into [raids-7](#raids-7)'s RaidPlan logging. Ask whether a quit should still count for Grows With Falls and "where you fell". Critic: [whole-1](#whole-1) asks for the same; part of the logging batch.
- Evidence: [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 685-699, [RaidSession.cs](../Assets/_Project/Scripts/Raids/RaidSession.cs) 6-14, [GameSession.cs](../Assets/_Project/Scripts/Core/GameSession.cs) 167-170, [RaidEventDirector.cs](../Assets/_Project/Scripts/Raids/Events/RaidEventDirector.cs) 235-237.

#### Remove / merge / simplify

<a id="raids-7"></a>**raids-7. Omens are always on offer, and no planner choice is logged** (P2 · effort S · impact medium · adjusted · play first)
- Now: before a raid you can weigh the tier, Sparks, map size, a companion, runes, Omens, Fates, the Ready page and the kit, on top of up to a dozen briefing cards. Reviewer: most choices already appear only when they apply. Only tiers and Omens are always shown, and Omens arrived 12-03, so your run barely had them. The logging gap is real: the launch row records only gear, recommended score and hour.
- Elsewhere: Hades' Pact of Punishment opens only after the first clear ([RPG Site](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)). Path of Exile 2 puts map modifiers on the waystone ([poe2wiki](https://www.poe2wiki.net/wiki/Waystone)).
- Do: (1) write a RaidPlan row at launch: tier, size, Sparks, runes, Omens, Fate, companion, and Ready warnings ignored, plus the quit flag ([raids-v2](#raids-v2)). (2) Show Omens only after the first extraction at that tier, like Hades' Pact. Remove nothing. Critic: part of the logging batch.
- Evidence: [RaidPreparationWindow.Preparation.cs](../Assets/_Project/Scripts/UI/RaidPreparationWindow.Preparation.cs) 14-43, 274-290, [NornsWell.cs](../Assets/_Project/Scripts/Raids/NornsWell.cs), [PlaytestLogger.cs](../Assets/_Project/Scripts/Playtest/PlaytestLogger.cs) 588-591, [DesignReview_2026-11-13.md](DesignReview_2026-11-13.md) 239.

### 3.5 Items, crafting and the economy

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Bag, carry limits and backpacks | Played (at 8 base slots for most of the run; you chose 10 on 12-01) | 10 open slots, 90 carry weight, 1 safe-pocket slot. Packs add slots and weight. Past 80% weight you slow and make more noise. | 3 | 3 |
| Gear slots, gear score and kit tools | Played | Seven armour slots, two hands, a pack and a three-tool belt. Saved loadouts and "Pack as last time". | 3 | 2 |
| Materials and refining chains | Played | Each family has a bulk, a strong and a rare material (Wood, Hardwood, Elderwood; Grey Stone, Granite, Deepstone; metals; fabrics). | 4 | 3 |
| Hand crafting | Played | Crafts from the bag take a few seconds. An attack or a dodge cancels and refunds. | 2 | 1 |
| Station crafting (13 stations) | Played | Queues run during raids. Station tiers gate recipes. Modules open thriftier variants and add luck. | 4 | 3 |
| Craft quality and finer makes | Quality roll played but unmeasured. Finer makes built, unplayed. | Gear comes out Plain, Fine or Masterwork. A finer make swaps in a better material for +25-40% Fine. | 3 | 3 |
| Durability, wear and repair | Played | Wear in points per swing, blow and glancing blow. A failed raid adds wear. | 3 | 3 |
| Salvage and junk finds | Built, unmeasured ("Break down" works anywhere, raids included) | Gear breaks down for 10-50% of its recipe. A quarter of empowering essence comes back. | 2 | 1 |
| Essence purification | Played | Cursed Essence purified 2:1 at the altar. The Alchemist works it during raids. | 2 | 1 |
| Altar (Empower, Inscriptions, skill ranks, Codex) | Partial | Empower adds +1 to +3 per piece. 49 enchantments learned once from Inscriptions. | 4 | 3 |
| Relics | Built, unplayed | Gear with a power the Haven can't make, often with a price. | 3 | 2 |
| Trade (Pedlar, Tinker, Hidden Folk) | Built, barely reachable in your run | Barter with coin as the balance, standing, wants, one haggle per visit. No sell price can reach a buy price. | 4 | 2 |
| Storage and stash | Played | Each chest owns a 60-slot block. Quick stack, skip flags, picture tiles, crafting draws on storage. | 3 | 2 |
| Loot tables, rarity and body loot | Played | Loot tables per creature, cache and raid. Kills leave a glowing body. | 3 | 2 |
| Planning helpers (item uses, Wanted at home, Track recipe) | Partial | Tooltips say what an item goes into. Tracked recipes mark what home wants. | 3 | 1 |
| Gear tiers, weapon families and armour sets | Partial | Five gear tiers, 8 armour sets, 12 jewellery pieces, about 30 weapons. Reviewer: tier II items are named Bronze, not Copper. | 3 | 2 |

Reviewer note: the run log `20261127-202056.csv` mixes cheat use and agent probes, so "played" evidence from it needs filtering.

**Keep**
- The altar never gambles. Cost and result are stated up front; nothing fails. This serves Pillar C better than random rerolls.
- Enchantments are learned once, like Diablo IV's Codex of Power ([Icy Veins](https://www.icy-veins.com/d4/guides/legendary-aspects-codex-of-power-guide/)), but simpler.
- Trade that cannot turn into a money loop, tested for every item and trader. Depth like RimWorld ([wiki](https://rimworldwiki.com/wiki/Trade)) and Tarkov traders without a currency economy.
- Crafting reads the bag, the chests and a parked cart, and stations work while you raid.
- Players can see what an item is for and what home wants.
- Storage tools among the best in the genre. You stored 474 times without a complaint.
- Durability that avoids the genre's known traps (a torn pack keeps its contents, one-click mending). You asked for it on 11-28. What needs fixing is how costs round ([items-1](#items-1)).
- Economy rules written down and tested (EconomyRulesTests, ContentAuditTests).
- Nothing in this scope needs removing.

#### Missing

<a id="items-10"></a>**items-10. Armour sets differ only in numbers** (P3 · effort M · impact medium · confirmed · play first)
- Now: you want a real build choice (metal for melee, leather for sneaking and the bow). Today the eight sets differ only in stat ratios. Wearing three Stalker pieces feels the same as three Iron Mail pieces. There is no set-bonus code.
- Elsewhere: Valheim's Root set gives +15 Bow and the Troll set a sneak bonus, so a set reads as a role ([GamesRadar](https://www.gamesradar.com/au/best-valheim-armor-tier-list)). Grim Dawn sets define builds ([Grim Dawn](https://www.grimdawn.com/guide/items/the-hunt-for-loot)).
- Do: give each set one action at 3 of 5 pieces, shown on the tooltip, no HUD icon. Leather: for example "footsteps carry half as far while sneaking". Metal: for example "a heavy blow taken doesn't stagger you". Keep it inside the tested enchant budget (x1.12 / x1.08). Build after the leather path has been played once.
- Evidence: no SetBonus code; [PlayerStatsResearch.md](PlayerStatsResearch.md) 300; [GameDesignDocument.md](GameDesignDocument.md) §13.6. Memory note `safe-haven-leather-sets`.

#### Improve

<a id="items-1"></a>**items-1. Repair costs round up per material, so frequent mending costs nearly full price** (P1 · effort S · impact high · confirmed)
- Now: every material is rounded up, with at least 1 of each. Mending an Iron Mail Hauberk at 10% worn costs 1/1/1/1; at 60% it costs 2/1/1/1. One "Mend everything" round on the 20-ingot iron kit costs 7 ingots at 10% wear, where the exact share is 1. The Smith's 50% discount is swallowed by the minimum. You mend often (93 repairs in about 24 raids), so tidy play is punished and raid metal drains.
- Elsewhere: Valheim repairs are free at the station ([PC Gamer](https://www.pcgamer.com/how-to-valheim-repair-tools-items-axe)). RuneScape: Dragonwilds charges a small fraction ([allthings.how](https://allthings.how/how-to-repair-gear-in-runescape-dragonwilds-benches-and-magical-mending/)). Arc Raiders had to walk back pricier repairs (via [DurabilityResearch_2026-11-28.md](DurabilityResearch_2026-11-28.md)).
- Do: keep the formula and share; change only the rounding. In Mend All, add each material's fractions across all pieces and round once. Apply the minimum of 1 only to a broken piece. Add a saved "mending owed" fraction only if that is not enough (it adds saved state and co-op work). Ship with [items-v1](#items-v1). Pure arithmetic, no playtest needed.
- Evidence: [Repairs.cs](../Assets/_Project/Scripts/Durability/Repairs.cs) 84, 106-108; [DurabilitySettings.asset](../Assets/_Project/Resources/DurabilitySettings.asset) 17-18; [Smith.asset](../Assets/_Project/Data/Settlement/Smith.asset) 42; [IronMailHauberk.asset](../Assets/_Project/Data/Crafting/Recipes/IronMailHauberk.asset); [DurabilityResearch_2026-11-28.md](DurabilityResearch_2026-11-28.md) 3.5.

<a id="items-2"></a>**items-2. Most weapon families end at one tier, so a chosen weapon dies at the next tier** (P2 · effort L · impact high · confirmed)
- Now: only the sword, bows and shields run from tier I to V. The dagger exists only at tier II, the one-handed axe and club stop at II, the staff is only at III, and there is no tier IV hammer. A player who learns the dagger's blink-backstab must give it up at iron. You empowered your Fang Dagger and will hit exactly this. At tier III, the greataxe beats the greatsword on the same swings (TODO 416).
- Elsewhere: V Rising's weapon types each run from Bone to Sanguine ([PCGamesN](https://www.pcgamesn.com/v-rising/weapons-best)). Valheim adds a new version of most families each biome (from knowledge). Enshrouded's rune upgrades let a favourite keep up ([Enshrouded](https://enshrouded.com/en-US/news/enshrouded-forging-the-path-is-live)).
- Do: add a family-by-tier grid to the Content Editor with a check that flags empty cells. Fill cells as data (stats from the tier rule, models from LocalSpawn or a retint). Start with a dagger at III (the only urgent cell, since you have played tiers I-II), then a spear at V and the staff at IV-V. Name one main two-hander per tier instead of filling all three.
- Evidence: weapon tier fields in `Data/Items/Weapons`; [GameDesignDocument.md](GameDesignDocument.md) §10.4; [TODO.md](TODO.md) 416-418. Empowered rows in your run.

<a id="items-3"></a>**items-3. Ask the open reforge question (Q5) again, with the run's evidence** (P2 · effort M · impact high · adjusted)
- Now: you took Copper Scale Gauntlets and Greaves to +3 and empowered a Woven Hide Jerkin and the Fang Dagger. Moving to iron throws that essence away; breaking down returns 25%. Players learn to stop investing until the last tier, so essence has no pull in the mid game (K9). Reviewer: raised twice already (11-17 Q5, 11-19 #12). A carried +3 makes tier entry easier, which softens your "hard at entry" model. The Copper Scale empowering came after cheat use in the same run, so the cost you paid is unclear.
- Elsewhere: Diablo IV's Codex lets an aspect follow you onto new gear ([Icy Veins](https://www.icy-veins.com/d4/guides/legendary-aspects-codex-of-power-guide/)). Enshrouded's recycling returns runes ([Enshrouded](https://enshrouded.com/en-US/news/enshrouded-forging-the-path-is-live)). Valheim players spend little on gear they will replace (from knowledge).
- Do: your question, not a build. If yes, build SystemsGapReview #12 (50% of the levels' cost at the new tier). Offer "carry one level less" as the alternative.
- Evidence: [Salvage.cs](../Assets/_Project/Scripts/Durability/Salvage.cs) 124-171, [AltarWork.cs](../Assets/_Project/Scripts/Essence/AltarWork.cs) 163-204, [SystemDesignReview_2026-11-17.md](SystemDesignReview_2026-11-17.md) K9, R10, [AgentDecisions_2026-11-17.md](AgentDecisions_2026-11-17.md) Q5.

<a id="items-4"></a>**items-4. Gathering overflow is deleted, in raids and at home** (P1 · effort S · impact medium · adjusted)
- Now: when a node's yield doesn't fit, the overflow vanishes with only a line in the feed. Reviewer numbers: 114 rows and 307 units in raids (127 of them copper and tin ore), plus 52 rows and 102 units lost at home, where the stash is right there. Other home deliveries already overflow to the stash. Bag "Break down" and the Dove oath are partial reliefs.
- Elsewhere: in Tarkov, loot that doesn't fit stays in the world (from knowledge). Valheim drops harvested resources as items that stay on the ground ([Steam](https://steamcommunity.com/app/892970/discussions/0/2950411088482807788)).
- Do: in ResourceSource.Give, use the existing delivery helper (as LootPile does): overflow goes to the stash at home and onto the ground at the node in a raid. Keep the LeftBehind event for what is never picked up. Critic: safe whatever you decide about carry space.
- Evidence: [ResourceSource.cs](../Assets/_Project/Scripts/ResourceInventory/ResourceSource.cs) 229-245, [LootGrant.cs](../Assets/_Project/Scripts/Items/LootGrant.cs) 43-53, [DroppedItem.cs](../Assets/_Project/Scripts/Items/DroppedItem.cs), [GameDesignDocument.md](GameDesignDocument.md) §12.5.

<a id="items-7"></a>**items-7. Trade went unused: nothing brings a trader before the Trading Post** (P3 · effort M · impact medium · adjusted)
- Now: no trade rows and no Trading Post in your run. Reviewer: rank 3 came at minute 510 of about 582, and the post also needs Construction Table II, so trade was barely reachable, not passed over. The 12-08 "Now open" card covers finding the post. The trader events (Overturned Wagon, Pedlar's Thanks, Pedlar's Brother) don't touch trader standing.
- Elsewhere: RimWorld caravans walk in with no building ([wiki](https://www.rimworldwiki.com/wiki/Imperial_trader_caravan)). Tarkov traders are open from the start ([guildorder](https://guildorder.com/games/tarkov/wiki/trader-loyalty-system)). Valheim's Hildir links raids and the trader ([PC Gamer](https://www.pcgamer.com/au/valheim-hildir-location-items/)).
- Do: play trade before changing it. If the post is still unused after a run that reaches it, add a trader-standing outcome to the pedlar events (TradeResearch §4's "rescuing a trader, +15"). Only then consider the Pedlar's first visit before the post.
- Evidence: [TradingPost.asset](../Assets/_Project/Data/Buildings/TradingPost.asset) 37-39, [Caravans.cs](../Assets/_Project/Scripts/Settlement/Trade/Caravans.cs), [TradersWagon.asset](../Assets/_Project/Data/Raids/Events/TradersWagon.asset) 53-80, [TradeResearch_2026-11-28.md](TradeResearch_2026-11-28.md) §4.

<a id="items-8"></a>**items-8. Finer makes double the recipe list: 27 extra rows for the same items** (P2 · effort M · impact medium · confirmed)
- Now: every finer make is its own row beside the plain one, so station lists show "Copper Sword" and "Copper Sword (Hardwood)", and Iron Mail in five Grave Iron versions. Lists you already spent 31 minutes in grow longer. Reviewer: most of that window time predates the finer makes, so the cost is inferred.
- Elsewhere: Terraria's "Any Wood" keeps one row per item ([wiki](https://terraria.wiki.gg/wiki/Any_Stone_Block)). Enshrouded added tables "to declutter the very long recipe lists" ([Enshrouded](https://enshrouded.com/en-US/news/enshrouded-forging-the-path-is-live)).
- Do: keep the recipe assets (saves and orders stay the same). Change only the browser: one row per item, and a picture chip on the swapped material that cycles plain and finer ("Hardwood Plank: +25% Fine"). Remember the last pick per station. This is a merge in the list, not a removal.
- Evidence: 27 recipe assets in `Data/Crafting/Recipes`; [RecipeDefinition.cs](../Assets/_Project/Scripts/Crafting/RecipeDefinition.cs) 61-69; [RecipeBrowser.cs](../Assets/_Project/Scripts/UI/RecipeBrowser.cs) 457. Memory note `safe-haven-wood-economy`.

<a id="items-9"></a>**items-9. Log what the item loop costs before tuning it** (P1 · effort S · impact medium · confirmed)
- Now: the logs can't say how much metal repairs eat, how often crafts come out Fine, or if salvage is used. Repaired and Crafted rows carry no detail, and salvage writes no row. Reviewer: the run also contains cheat crafts and probe sessions, so totals need filtering.
- Elsewhere: Arc Raiders had to walk back a durability patch tuned without measuring (via [DurabilityResearch_2026-11-28.md](DurabilityResearch_2026-11-28.md)).
- Do: Repaired gets materials paid, share missing and discount. Crafted gets quality and the finer material. A new Salvaged row. Add a "cheat" flag on rows written after any cheat row in a session. Critic: part of the single logging batch.
- Evidence: [PlaytestLog.cs](../Assets/_Project/Scripts/Playtest/PlaytestLog.cs); Repaired rows in `20261127-202056.csv`. Memory notes `safe-haven-deep-dive-backlog` item 7, `safe-haven-playtest-logs`.

<a id="items-v1"></a>**items-v1. The repair bench says gear only wears on failed raids, and "Mend everything" hides its cost** (P1 · effort S · impact medium · added by reviewer)
- Now: since 11-28 gear wears in normal use, but the Repair page still says "Gear only wears when a raid goes wrong". "Mend everything worn (N)" says only "In the order worn, as far as the materials go", so you pay an unseen batch cost (up to 7 iron ingots for a light scratch, see [items-1](#items-1)). You mend in batches of 3-9, so this is your most-used path.
- Elsewhere: New World's "repair all" shows the total first (from knowledge). Valheim's repair is free, so cost is never hidden ([PC Gamer](https://www.pcgamer.com/how-to-valheim-repair-tools-items-axe)).
- Do: (1) replace the two texts with the current rule ("Gear wears as you use it; mend at home"). (2) Give "Mend everything" a cost line as picture chips and what it can afford ("mends 5 of 7"), using items-1's summed figure. Critic: write it in the same teaching pass as [building-v1](#building-v1).
- Evidence: [RepairBench.cs](../Assets/_Project/Scripts/Durability/RepairBench.cs) 75-76, 88-89; [DurabilitySettings.cs](../Assets/_Project/Scripts/Durability/DurabilitySettings.cs) 43-61; [Repairs.cs](../Assets/_Project/Scripts/Durability/Repairs.cs) 66-108.

#### Remove / merge / simplify

<a id="items-11"></a>**items-11. "Rune" means six different things** (P3 · effort S · impact low · adjusted)
- Now: 37 display names contain "Rune": art runes, raid runes (Blood Moon, Deep, Hush, Plenty, Frost, Quick), the Pact Rune, the Rune Stone, Rune Book, Rune Shelf, "Runed" perks and the Runecraft skill. "Needs a Rune" in a tooltip tells little. Reviewer: the 11-15 naming rule says enchantments are never "runes", and art and raid runes keep the word, so this is a re-ask.
- Elsewhere: Valheim gives each magic resource its own plain noun (from knowledge).
- Do: ask once whether raid runes should get another family noun, with the cost of checking the voice lines. If not, close it.
- Evidence: display names across `Data`. Memory note `safe-haven-enchanting`.

<a id="items-12"></a>**items-12. GDD section 12 describes carry and storage rules that no longer exist** (P3 · effort S · impact low · confirmed)
- Now: GDD 12.1 lists Life Orbs, Motes and Portal Sparks as weightless bars (items since 11-28). GDD 12.4 says a "150-point carrying budget" (play starts at 90) and that every chest opens the same stash (each chest has its own block since 11-15). ARCHITECTURE gives the Stone Pickaxe strength 2 (data says 1). Reviewer: GDD 13.4 (wear only on death) and the repair bench text are stale too.
- Do: one short edit of GDD 12.1, 12.4, 13.4 and the ARCHITECTURE bootstrap note to the built rules. The GDD isn't binding, but reviews use it.
- Evidence: [GameDesignDocument.md](GameDesignDocument.md) §12.1, §12.4, §13.4; [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) "Gathering bootstrap"; [EconomyAndPhases_2026-11-22.md](EconomyAndPhases_2026-11-22.md) 1.7.

### 3.6 Survival, gathering, farming, fishing and the world

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Hunger and thirst | Played | Two meters that always drain, 2.5x faster in raids. Neither kills. Empty meters cut stamina. | 2 | 2 |
| Water (sources, waterskins, auto-drink, water as a cost) | Played | Any lake, river or well fills skins. A carried skin is drunk from by itself below 80%. | 2 | 1 |
| Meals and dishes | Partial | 36 foods, drinks and tonics. Meals give 34-60 min boons in two slots. One boon per family. | 4 | 4 |
| Tonics and coatings | Partial | 10-15 min fight boons in one tonic slot. Ember Pitch coats a weapon with fire. | 3 | 3 |
| Well Rested from comfort | Played | Comfort sets the size of Well Rested, which lasts the whole raid. No sitting ritual. | 3 | 1 |
| Sauna, Offering Stone, festival boons | Built, unplayed (festival boons last 25 and 30 min) | Sauna: +20 health, frost resistance and XP for 10 min. Offering: +10% gathering for 8 min. | 2 | 2 |
| Warmth and the cold | Built, unplayed | In winter and hard frosts you chill in about 4 min (-8% speed, -15% stamina). Any fire warms you in 25 s. | 2 | 2 |
| Seasons and the year | Built, unplayed (in the Haven and all five raid scenes) | A 32-day year (about 13 h of play; winter about 2.4 h). Water freezes, spring floods fords, forage is seasonal. | 3 | 1 |
| Day/night and weather as gameplay | Partial | 24-minute days. Night raids are darker, hold more creatures and pay more. Fog and night lower creature sight. | 3 | 1 |
| Gathering swings and noise | Played | 2-8 swings on a timing bar. A press in the sweet spot crits; an early press wears the tool. Raid swings make noise. | 4 | 2 |
| Felling physics and rock chipping | Partial (rock chipping built 12-08, unplayed) | Trees fall as bodies and crush what is under them. Rocks lose a piece per blow. | 4 | 1 |
| Tool tiers and the hand-picked start | Played | Sticks, rocks and berries make the stone tools. Tool strength gates the node tier. | 2 | 1 |
| Regrowth and seasonal forage | Built, unplayed | Home nodes grow back after 3 days or 3 raids. Raid nodes never regrow. | 2 | 1 |
| Fields and the Farmer | Built, unplayed | A Farm Plot is a station queue. Crops never die. Rain or the Farmer waters them. | 2 | 2 |
| Fishing (cast, strike, fight, bait) | Partial | Hold and release to cast, strike on the dip, reel against runs. Two baits, four fish. | 3 | 2 |
| Visible fish, sizes and records | Built, unplayed | Fish swim visibly and bolt from waders. Size changes only the fight and the journal. | 2 | 1 |
| The Nøkken and the Nøkk's song | Built, unplayed | A still-water strike can be the Nøkken (6%). Staying through the Nøkk's 28 s song makes fish bite faster. | 2 | 1 |
| Swimming, deep water, ice, spring melt | Swimming played lightly (11-21). The rest unplayed. | Swim at chest depth with no fighting. Creatures wait 20 s at the shore. | 2 | 1 |
| Lantern and fireflies | Played | A firefly lantern lifts the night veil and thins fog. Fireflies refill it. | 2 | 1 |
| Interaction | Played | One key works everything, with a hold for a second action. | 2 | 1 |

Reviewer notes: ARCHITECTURE lines 2470 and 2490 about seasons in raids are stale. The memory note `safe-haven-systems-fun-review` still calls rock chipping "proposed, not built".

**Keep**
- Well Rested lasts the whole raid and needs no ritual. Valheim's Rested needs 20 s by a fire and runs out in the field ([Mobalytics](https://mobalytics.gg/gamebase/guides/valheim-comfort-rested-guide)).
- Gathering is part of the raid's risk: noise wakes sleepers, crits are quieter.
- Trees and rocks react like bodies. The 12-08 review rated this ahead of the field.
- Food is the baseline the tiers expect, and the planner says what answers each harm.
- Fields that look after themselves (crops never die), unlike Stardew ([wiki](https://stardewvalleywiki.com/Crops)) or Medieval Dynasty ([TechRaptor](https://techraptor.net/gaming/guides/medieval-dynasty-farming-guide)).
- Winter changes the maps, not only the colours, and is never a death sentence.
- Folklore water (visible fish, the Nøkk's song, the Nøkken). Pillar B.
- Auto-drink and water as a recipe cost. Dragonwilds had to cut eat-and-drink frequency after complaints ([Dragonwilds](https://dragonwilds.runescape.com/news/cooking-overhaul)).
- Nothing in this scope needs removing. Thirst is the closest call (see section 6, survival-3).

#### Missing

<a id="survival-1"></a>**survival-1. The game never names the season, so you can't plan for winter** (P1 · effort S · impact high · confirmed)
- Now: winter changes real things (the tarn freezes, wells ice over, berries stop, the cold chills you, residents leave work for the fire, marsh pools freeze, spring floods the fords). Nothing ever says which season it is or that one is coming. Reviewer: fireflies are gone for 10 of the 32 days, and they are the lantern's only refill apart from one trader. Drinking at a frozen tarn's shore probably still works (not checked in Play), so don't write "no drinking" yet.
- Elsewhere: Stardew shows the season on the clock all game ([wiki](https://stardewvalleywiki.com/Crops)). Don't Starve Together players prepare for winter in autumn ([wiki](https://dontstarve.wiki.gg/wiki/Winter)). Medieval Dynasty players check fields at each season change ([TechRaptor](https://techraptor.net/gaming/guides/medieval-dynasty-farming-guide)).
- Do: name the season only where words already appear, with no new icon. (1) The environment strip's hover text: "Late autumn, day 2 of 4 · winter in 3 days". (2) The Keeper's stores line: "Day 18 · Late autumn · Evening". (3) At a season's first dawn, one picture card (season painting, name, 2-3 rows of what changed, including "Fireflies gone till spring"). (4) Drive the card from a short data list per season. (5) Fix [Weather.md](Weather.md) and the stale ARCHITECTURE lines.
- Evidence: [EnvironmentHudView.cs](../Assets/_Project/Scripts/UI/EnvironmentHudView.cs) 189, [KeeperStores.cs](../Assets/_Project/Scripts/Keeper/KeeperStores.cs) 229, [Seasons.cs](../Assets/_Project/Scripts/Environment/Seasons.cs) 24-36, [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 2472-2491, [RaidCreatureConditions.cs](../Assets/_Project/Scripts/Raids/RaidCreatureConditions.cs) 85-95.

#### Improve

<a id="survival-2"></a>**survival-2. The sauna's 10-minute boon can't cover a 12-minute raid** (P2 · effort S · impact medium · adjusted)
- Now: Warmed Through gives +20 max health, +10% frost resistance and +10% XP for 10 minutes. A raid lasts 12 minutes plus the walk and the planner, so the boon ends mid-raid and takes health away mid-fight. Well Rested did exactly this until it was made to last the raid. The flat +20 health also fades as tiers rise. Reviewer: festival boons last 25 and 30 min and are evening events, not raid preparation.
- Elsewhere: Valheim's Rested runs out in the field ([Mobalytics](https://mobalytics.gg/gamebase/guides/valheim-comfort-rested-guide)). Enshrouded's comfort only lengthens Rested ([Destructoid](https://www.destructoid.com/how-to-get-rested-buff-in-enshrouded/)).
- Do: give Warmed Through the Well Rested rule (lasts until the next raid ends), and make the +20 a percent (about +8-10%). Leave festival boons alone. Critic: this adds a safety net, so weigh it with [raids-9](#raids-9).
- Evidence: `Prefabs/Structures/Sauna.prefab` (BoonSource), [BoonSource.cs](../Assets/_Project/Scripts/Survival/BoonSource.cs) 5, [HavenReadiness.cs](../Assets/_Project/Scripts/Settlement/HavenReadiness.cs) 38, [RaidLoopResearch_2026-11-22.md](RaidLoopResearch_2026-11-22.md) 226, 333, [BuffBalance_2026-11-23.md](BuffBalance_2026-11-23.md) B1.

<a id="survival-4"></a>**survival-4. Fishing has four fish, chosen only by still or running water** (P3 · effort M · impact medium · adjusted · play first)
- Now: Perch anywhere, Brook Trout in running water, Pike and Arctic Char in still water, and two baits. Hour, season, weather and raid never change what bites. The journal is a text list. Reviewer: a whole catch has never been played by hand, and the 12-08 review rated fishing "on par". Conditions need a small code change, and ice-hole fishing is a new verb (M).
- Elsewhere: Stardew fish depend on season, weather, water and hour ([wiki](https://stardewvalleywiki.com/Fishing)). Dredge ties fish to zones, depths and night ([guide](https://gameplay.tips/guides/dredge-encyclopedia-guide.html)). Valheim has biome fish with biome baits ([eip.gg](https://eip.gg/valheim/fishing-bait/)).
- Do: first play one whole catch by hand. Then add optional conditions (hours, seasons, place), one signature fish per raid biome, and one night fish that bites after the Nøkk's song. Make the journal page picture cards with silhouettes for fish not yet caught. Size stays for looks only.
- Evidence: [FishingSettings.asset](../Assets/_Project/Resources/FishingSettings.asset), [FishingSettings.cs](../Assets/_Project/Scripts/Fishing/FishingSettings.cs) 227-247, [JournalContent.cs](../Assets/_Project/Scripts/Journal/JournalContent.cs) 466-483. Memory note `safe-haven-fish`.

<a id="survival-5"></a>**survival-5. Cold water costs nothing, and the Marsh has no swimmer** (P3 · effort M · impact medium · adjusted · play first)
- Now: no creature swims, treading water is free, and a monster gives up after 20 s at the shore. Swimming in winter doesn't chill you. Reviewer: shooters keep attacking a swimmer, and your 11-27 call was that every raid mob must be shakeable, so a pond escape fits your intent.
- Elsewhere: in Valheim, being Wet weakens you and frost resistance stops working ([wiki](https://valheim.fandom.com/wiki/Wet)). In The Long Dark, wet clothing loses its warmth ([wiki](https://thelongdark.fandom.com/wiki/Hypothermia)).
- Do: keep pond escapes. (1) In a cold season, swimming makes you Wet and the chill rises 3-4x faster until a fire dries you: one flag, no HUD. (2) One swimming creature for the Moss Marsh (the open 11-21 item). Critic: [enemies-7](#enemies-7) asks for the same creature; build it once, after the gauntlet and a Marsh playtest.
- Evidence: [Water.md](Water.md) 52, [DeepWater.cs](../Assets/_Project/Scripts/AI/DeepWater.cs) 10, [MonsterAI.Fighting.cs](../Assets/_Project/Scripts/AI/MonsterAI.Fighting.cs) 54-56, [PlayerWarmth.cs](../Assets/_Project/Scripts/Survival/PlayerWarmth.cs) 47-58.

<a id="survival-6"></a>**survival-6. Meals and boons are lost on save and quit** (P3 · effort S · impact low · adjusted)
- Now: a dish lasts 34-60 minutes and may cost raid-only ingredients. Quitting throws away every meal, tonic and sauna boon. Reviewer: this is agent-written design, not your ruling. Only raid-only dishes are a real loss.
- Elsewhere: in Valheim, food stays through a logout, but mead and Rested are cleared ([Steam](https://steamcommunity.com/app/892970/discussions/0/3731827313780587225)).
- Do: ask you, then save only meals with their seconds left. Tonics, the sauna and Well Rested stay session-only. A failed raid still clears them. Add a save-and-load test.
- Evidence: [PlayerSnapshot.cs](../Assets/_Project/Scripts/Player/PlayerSnapshot.cs) 69, [PlayerBoons.cs](../Assets/_Project/Scripts/Survival/PlayerBoons.cs) 34-38, [BuffBalance_2026-11-23.md](BuffBalance_2026-11-23.md).

<a id="survival-7"></a>**survival-7. Seasons skip the fields** (P3 · effort S · impact low · adjusted · play first)
- Now: wild food follows the year, but a Farm Plot grows everything at the same pace in winter as in summer (snow counts as rain). The farm has nothing to do with the Harvest Feast or winter. GDD 11.3 is stale (it says watering and the gardener are not built).
- Elsewhere: Stardew crops wither at season change, strong but a heavy chore ([wiki](https://stardewvalleywiki.com/Crops)). Medieval Dynasty is heavier still ([guide](https://progameguides.com/guides/how-to-farm-in-medieval-dynasty/)).
- Do: after the fields have been played once, crops in season give +1 yield (one picture row in the plot window), tied to the Harvest Feast. No crop ever slows or dies by default. A winter rest is only your question. Fix GDD 11.3.
- Evidence: `Farming/Fields.cs`, `Farming/FarmSettings.cs` (no season input), [CloudberryPatch.asset](../Assets/_Project/Data/Gathering/CloudberryPatch.asset), [Festivals.cs](../Assets/_Project/Scripts/Environment/Festivals.cs), [GameDesignDocument.md](GameDesignDocument.md) §11.3.

<a id="survival-8"></a>**survival-8. A lit lantern never gives you away** (P3 · effort S · impact low · confirmed · play first)
- Now: the lantern lifts the night veil and costs a firefly a day, but creatures see you just as well with it lit. A code comment says a lantern counts toward being seen; the sum ignores it. Night creatures don't avoid your lantern as they avoid fixed lights.
- Elsewhere: in The Long Dark a torch keeps wolves off; in Don't Starve Together darkness itself attacks (both from knowledge).
- Do: at night, a lit lantern or torch makes you easier to see (about x1.3, shown in the existing stealth cone), so putting it out becomes part of sneaking. Night-only creatures keep away from it. Later, one better lantern (for example a Huldra-silk shade).
- Evidence: [PlayerStealth.cs](../Assets/_Project/Scripts/Player/PlayerStealth.cs) 227-250, [MonsterSenses.cs](../Assets/_Project/Scripts/AI/Perception/MonsterSenses.cs) 162, [RaidTimeOfDay.cs](../Assets/_Project/Scripts/Raids/RaidTimeOfDay.cs) 5-10, [VisibilitySource.cs](../Assets/_Project/Scripts/Environment/Atmosphere/VisibilitySource.cs) 7.

<a id="survival-v1"></a>**survival-v1. Festivals can pass while you are away, with no word beforehand** (P2 · effort S · impact medium · added by reviewer)
- Now: the Harvest Feast (day 15) and Midwinter Bonfire (day 23) are each a window of about 7 real minutes once a year, and run only in the Haven. A raid that spans the window skips the festival completely: no bonfire, no boon, no residents' festival feeling. The only message comes when it starts.
- Elsewhere: Stardew's mayor sends a letter before each festival, and the calendar marks it ([wiki](https://stardewvalleywiki.com/Festivals)). Animal Crossing announces events in the days before (from knowledge).
- Do: (1) name it ahead through existing channels: the homecoming card or dawn message ("Tonight: the Harvest Feast") and one briefing line ("a raid now runs past dusk"). (2) A festival missed while away waits for the first evening home, within 2 days. (3) Show it on the [survival-1](#survival-1) season card. Keep the rule of at most one big home event per homecoming.
- Evidence: `Data/World/Festivals/Harvest Feast.asset` 16-18, [FestivalDefinition.cs](../Assets/_Project/Scripts/Environment/FestivalDefinition.cs) 38, [Festivals.cs](../Assets/_Project/Scripts/Environment/Festivals.cs) 58-122, [DayNightCycle.cs](../Assets/_Project/Scripts/Environment/DayNightCycle.cs) 11, 169, [ResidentSpirits.cs](../Assets/_Project/Scripts/People/ResidentSpirits.cs) 87, 216.

#### Remove / merge / simplify

<a id="survival-9"></a>**survival-9. Eating can push out a boon you wanted, with no warning** (P3 · effort S · impact low · confirmed)
- Now: four rules interlock (two meal slots, one tonic slot, one boon per family across both, work boons outside families). The "X gives way" message comes only after eating, so a Fierce tonic can replace a Fierce meal eaten 20 minutes earlier.
- Elsewhere: Valheim has one rule: three food slots, no duplicates ([PC Gamer](https://www.pcgamer.com/best-valheim-food-recipes-combo-list)). Enshrouded has one slot per food type ([allthings.how](https://allthings.how/enshrouded-every-food-and-potion-buff-and-duration/)).
- Do: before eating, the tooltip and Ready page show one picture row, "Replaces: [picture]". As a question for you: apply the family rule within meals and within tonics separately, so a tonic never deletes a meal. This challenges your 11-22 "one of each boon".
- Evidence: [BoonFamily.cs](../Assets/_Project/Scripts/Survival/BoonFamily.cs) 3-9, 61; [PlayerBoons.cs](../Assets/_Project/Scripts/Survival/PlayerBoons.cs) 126, 224, 260; [ItemTooltipView.cs](../Assets/_Project/Scripts/UI/ItemTooltipView.cs) 906-910. Memory note `safe-haven-playtest-1127`.

<a id="survival-v2"></a>**survival-v2. In winter at home, the cold sends you back to a fire every few minutes** (P3 · effort S · impact medium · added by reviewer · play first)
- Now: outside a hearth's 7 m or a fire's 2.5-6 m, you go from warm to Chilled in 240 s (about 190 s at night), with three messages each cycle. Frost resistance gear only stretches the cycle. Winter is 6 of 32 days and home is most of play, so this is the needs-babysitting loop your light-management rule forbids. In raids the cold is a fair, planned harm and should stay.
- Elsewhere: Don't Starve Together's freezing winter is the heavy model to avoid ([wiki](https://dontstarve.wiki.gg/wiki/Winter)). Valheim keeps hard cold for the Mountains and Deep North ([wiki](https://valheim.fandom.com/wiki/Wet)).
- Do: proposals for deep dive 6, after a winter playtest that logs Chilled at home against raids. (a) Inside the ward, lit hearths and the portal count as shelter, or the cold stops at "getting cold". (b) Or at home, Chilled comes at most once a day with one message. (c) Raids keep today's cold. No meter is removed. Critic: part of the home-pressure question, with [whole-9](#whole-9).
- Evidence: [PlayerWarmth.cs](../Assets/_Project/Scripts/Survival/PlayerWarmth.cs) 21-23, 72-79, 107-136, 160-183; [ResidentLife.cs](../Assets/_Project/Scripts/Settlement/ResidentLife.cs) 503; [RaidPreparationWindow.Briefing.cs](../Assets/_Project/Scripts/UI/RaidPreparationWindow.Briefing.cs) 389-395.

### 3.7 Base building, the Haven's growth and its defence

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Placing, moving and taking down | Played | Grid and neighbour snapping. Walls and paths dragged as lines that bend round the portal and close into rings. Free moves, full refunds. | 4 | 2 |
| Construction, scaffolds and builders | Played | You hammer scaffolds up. Residents help, and the Carpenter and Mason finish paid scaffolds while you raid. | 3 | 2 |
| Building tiers I-V and upgrades | Played | Five main buildings climb five tiers. Each tier opens recipes or a raid tool, never speed alone. | 4 | 3 |
| Modules and station extensions | Built, unplayed | Extensions within 6 m of a station share slots with modules and add speed, queue, output or luck. | 3 | 3 |
| Decorations, torches, wall fittings | Built, unplayed | 13 decorations, torches that light at dusk, a wall piece that turns into a gate. | 2 | 1 |
| Homes, home quality, resident window | Built, unplayed | Residents live in houses. Home quality gives 0-20% work speed. | 3 | 2 |
| Yards (fenced rings as rooms) | Built, unplayed. The Paddock feeds a tamed horse and grows its bond. | A closed fence ring with a gate gets a role and a quality 0-5. | 3 | 4 |
| Paths and footpaths | Built, unplayed | Dirt and stone paths speed walking at home. Footpaths wear in where residents walk. | 2 | 1 |
| Fences, walls, gates, bracing, mortar | Partial | Five wall kinds, each with a gate. Bracing and mortar are one-time, Haven-wide health buys. | 3 | 2 |
| Clearing land and home regrowth | Played | Overgrowth blocks building until cleared. Home nodes return after 3 days or 3 raids. | 2 | 1 |
| Renown and Haven ranks | Played. Reviewer: ranks bring no settlers since commit 1160dd0ce. | Renown from buildings, upgrades, clearing, residents, homes, yards and lands. Ranks widen the ward and offer an oath. | 3 | 2 |
| Portal tiers and the ward | Played | The spine of progress. Each raise asks for materials plus a building tier, a person or a boss, and opens raid tiers. | 4 | 2 |
| Haven milestones | Built, unplayed | Firsts marked at three sizes, with a Now-open card and a Chronicle. | 3 | 1 |
| Haven oaths | Built, unplayed | Two oaths per rank, one sworn for good. Each opens a unique building with a new verb. | 4 | 2 |
| Haven customs | Built, unplayed | From Hamlet, each rank owes a custom (Long Days, Feast Nights...). Chosen only in the Keeper's view. | 2 | 2 |
| Territory, lands, outposts, parties, forays | Partial | Claim regions at boundary stones. The forest pushes on a land every few turns. Secure lands pay a tithe. | 4 | 4 |
| Ward breaches and war bands | Partial | Every 3 raids a warned breach waits at the portal until you start it. Reviewer: a won breach pays Life Orbs plus marks, a milestone, quest deeds and a saga. | 4 | 3 |
| Corruption nights | Partial (foretold variant unplayed) | A band of 3-8 creatures may come at the next nightfall from the side the forest pushes on. | 2 | 2 |
| Night prowlers and light | Played | After the first breach, weak creatures prowl outside the light. Torches push the dark back. | 2 | 1 |
| Guards, guard posts and the horn | Built, unplayed | Wardens and Hunters take the posts you set. The horn sends guards to their posts. | 3 | 2 |
| Traps, Watch Post archer, Ward Totem, ward bolts | Partial | Hidden traps that wear out, a Watch Post that shoots, a totem that slows attackers. | 2 | 1 |
| Repairs and breach consequences | Played | Buildings never die; worn down they collapse until mended. | 3 | 2 |
| Light morale view (ResidentSpirits) | Built, unplayed | Low, Steady or Bright per person, no meter, no decay. Bright gives inspired days. | - | - |

Reviewer notes: the morale row was added by the reviewer (decision 8.13, built as ResidentSpirits). GDD 6.4.1 and ARCHITECTURE line 574 still say ranks bring settlers. The ARCHITECTURE line "horses don't graze in it yet" is stale since 12-05.

**Keep**
- Breaches are started by you and bounded: never during a raid or absence, never destroying anything. Fairer than Valheim's random raids or Kingdom Two Crowns' blood moons.
- Placement tools on par with the best: lines, rings, cost shown first, free moves, plans laid before the materials are home.
- Wall layout matters in a fight since 12-02 (named lanes, one breach point, shooters over walls).
- The portal as one visible spine with ceremony, matching Enshrouded's Flame Altar and V Rising's Castle Heart.
- Oaths add verbs, not numbers.
- No upkeep tax on growth (decision 8.6). Reviewer: breach waves do grow with residents at home ([building-7](#building-7)).
- People live in what you build: doors, sleepers, hearth smoke, builders who finish while you raid.
- Nothing in this group should be removed. The overlaps are in presentation, not mechanics.

#### Missing

<a id="building-5"></a>**building-5. The town and defence layers are not taught** (P2 · effort M · impact medium · adjusted)
- Now: the journal has five Haven pages. Nothing explains yards, homes and their quality, extensions and modules, gates and wall torches, bracing and mortar, guard posts and the horn, or foretold corruption nights. Players find them only through hover tips while placing. Your rule is that special actions get lore first. Reviewer: oaths are the exception; their card already explains them.
- Elsewhere: Valheim's raven Hugin gives one line at each new thing. Enshrouded's survivors explain their station when they join (both from knowledge).
- Do: short picture-card pages opened at the first moment each matters (first fence ring without a gate, first home, first extension, first foretold night, first breach warning), each voiced by the resident who owns it. Skip oaths for now. Critic: one teaching pass with [quests-4](#quests-4), [building-v1](#building-v1) and [coop-5](#coop-5). quests-4 adds an oath page while this skips it; choose one when the pages are written.
- Evidence: [JournalSettings.asset](../Assets/_Project/Resources/JournalSettings.asset) 1038-1106, [BuildingFacts.cs](../Assets/_Project/Scripts/UI/BuildingFacts.cs) 8-57. Memory notes `safe-haven-batch-1122-spiders-breaches`, `safe-haven-quality-levers`.

<a id="building-10"></a>**building-10. Nothing mends the walls by itself after a night** (P3 · effort S · impact low · confirmed)
- Now: after a corruption night, or a breach whose page was closed, hurt walls, gates and worn traps stay hurt until you order repairs. Only during a breach's gathering do guards mend on their own. The H window and a Keeper alert do flag hurt buildings, so it is one manual order, not something hidden.
- Elsewhere: Kingdom Two Crowns' idle builders repair walls by day ([wiki](https://kingdomthegame.fandom.com/wiki/Walls)).
- Do: an optional "Keep the walls mended" rule in the Keeper's view, on by default, for walls, gates and traps only. At dawn it orders repairs from the chests up to a small cap; the morning line says what was mended. Critic: use one Keeper rule pattern and one morning line with [people-10](#people-10).
- Evidence: [BuildingRepairs.cs](../Assets/_Project/Scripts/Settlement/BuildingRepairs.cs) 76, 99-130; [WardBreachDirector.Guards.cs](../Assets/_Project/Scripts/Settlement/WardBreachDirector.Guards.cs) 103-110; [SpikeTrap.cs](../Assets/_Project/Scripts/Settlement/SpikeTrap.cs) 3-10; [KeeperAlerts.cs](../Assets/_Project/Scripts/Keeper/KeeperAlerts.cs) 429.

<a id="building-12"></a>**building-12. The stash doesn't show in the Haven** (P3 · effort M · impact low · confirmed)
- Now: everything gathered goes into chests. No woodpiles fill, no sacks gather by the Kitchen, no ore heap by the Smithy. From the top-down camera a rich Haven and a poor one look the same apart from buildings. It was recommended in November and never built.
- Elsewhere: Manor Lords shows goods stacked in storehouses. Valheim players display wealth on item stands (both from knowledge).
- Do: each store building gets 3-4 fill stages of existing decor props, set by how much of its material the stash holds. Cheap looks, no colliders, updated on stash change. It also gives breaches something visible to protect.
- Evidence: [BuildingSystemResearch.md](BuildingSystemResearch.md) 91, 846 (#7); [ColonyModeResearch_2026-11-21.md](ColonyModeResearch_2026-11-21.md) 166, 788.

<a id="building-13"></a>**building-13. Outposts have no body and no raid hook** (P3 · effort M · impact low · confirmed · play first)
- Now: an outpost costs 30 Fine Planks, 20 Fine Stone Blocks, 6 Linen and 4 Iron Ingots, then exists only as a line in the Lands tab. No building at the stone, no effect on that land's raid. Territory.md's own "Not yet" lists both.
- Elsewhere: Frostpunk 2 outposts sit on the map and can grow into settlements ([Sportskeeda](https://sportskeeda.com/esports/all-outposts-resource-deposits-frostlands-frostpunk-2)). Bellwright outposts are camps bandits raid ([PCGamesN](https://www.pcgamesn.com/bellwright/new-update-steam)).
- Do: after territory has been played, a small kit-built outpost (hut and banner) beside its stone, and one raid hook: an extra exit stone near it.
- Evidence: [Territory.md](Territory.md) "Not yet", [Outposts.cs](../Assets/_Project/Scripts/Territory/Outposts.cs).

#### Improve

<a id="building-1"></a>**building-1. Comfort stops paying at 6** (P2 · effort M · impact high · adjusted · play first)
- Now: Well Rested is full at 6 comfort since 11-27. A Hut with sleepers, a Lantern Post and a Well reach 6 in the first hours, so every later decoration, home level and yard adds nothing to raids. Their other payoff is work speed, which limits nothing. So "where and how nicely you build" changes little you can feel. Reviewer: the approved light morale view (8.13) is already built as ResidentSpirits; a new 0-100 "Hearth" meter would be a second morale layer.
- Elsewhere: Valheim's Rested grows by a minute per comfort point up to about 17 ([gamever](https://gamever.io/knowledge-base/the-rested-buff-in-valheim-what-it-gives-you-and-how-long-it-lasts)). Enshrouded comfort keeps paying up to a reported 107 ([xgamingserver](https://xgamingserver.com/blog/enshrouded-base-building-guide/)). Manor Lords plot quality produces Regional Wealth that never saturates ([GamesRadar](https://gamesradar.com/manor-lords-regional-wealth-how-to-get)).
- Do: playtest first and log the minute comfort reaches 6 (logging batch). Then send the surplus into Spirits: "A fine Haven" (+1 for everyone when comfort is well above 6) and a dressed or lit yard round one's own home (+1). Bright spirits then pay through inspired days already built. No new meter.
- Evidence: [HavenSettings.asset](../Assets/_Project/Resources/HavenSettings.asset) 48, [HavenReadiness.cs](../Assets/_Project/Scripts/Settlement/HavenReadiness.cs) 28-35, [HomeLifeSettings.asset](../Assets/_Project/Resources/HomeLifeSettings.asset) 105-125, [Yards.cs](../Assets/_Project/Scripts/Settlement/Yards.cs) 479-523, [BaseProgression.md](BaseProgression.md) 17-21, [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) 366-410.

<a id="building-2"></a>**building-2. Breaches don't grow with the portal, and the last one repeats forever** (P1 · effort M · impact high · adjusted · play first)
- Now: a breach's strength depends only on how many were won. After four set breaches, "The Forest Remembers" returns every 3 raids, 20% stronger each time, while raid tiers scale enemy health 1.16x to 4.2x. A player who rushes the portal meets weak breaches; one who lingers meets hard ones. Decision 8.6 (strength follows portal tier) is wired for corruption nights but not breaches. Reviewer: breach rosters already include Troll Valley and Marsh creatures; what's missing is the roster changing with opened biomes. Co-op defender counting is your deferred deep-dive item 5.
- Elsewhere: Valheim's raids follow boss kills ([gamever](https://gamever.io/knowledge-base/valheim-raids-every-event-what-triggers-it-and-why-running-away-does-not-work)). Tribes of Midgard's attacks escalate over the saga ([IBTimes](https://ibtimes.com/tribes-midgard-tips-how-complete-saga-mode-3262294)). Kingdom Two Crowns' waves grow and change per island (from knowledge; [wiki](https://kingdomthegame.fandom.com/wiki/Waves)).
- Do: after the war-band playtest, finish 8.6 for breaches: scale attackers by about 0.5-0.6 of the highest open raid tier's multipliers, keep +20% per repeat only as a top-up, and give each breach a "from portal tier" so new biomes' creatures come home. Critic: hold this until deep dive 4 (the defence loop) has been played, because [whole-9](#whole-9) says home is already attacked from six sources.
- Evidence: [WardBreachDirector.cs](../Assets/_Project/Scripts/Settlement/WardBreachDirector.cs) 352, 407-413; [WardBreachSettings.cs](../Assets/_Project/Scripts/Settlement/WardBreachSettings.cs) 165-169; [ForestRemembersBreach.asset](../Assets/_Project/Data/Settlement/ForestRemembersBreach.asset) 24-66; [CorruptionNights.cs](../Assets/_Project/Scripts/Settlement/CorruptionNights.cs) 217, 240. Memory notes `safe-haven-design-decisions-1113` (8.6), `safe-haven-deep-dive-backlog` items 4-5.

<a id="building-7"></a>**building-7. Who wins the breach: you or the guards?** (P2 · effort S · impact medium · confirmed · play first)
- Now: everyone at home fights, and waves grow 12% per resident defender (up to 24). Guards can't die. An earlier test saw two guards kill a first wave while the player stood still. The outcome may depend more on resident count than on you. Co-op players don't add to wave size. The band's on-screen edge arrow predates your 12-07 "no new HUD markers" rule. Reviewer: you asked for "more monsters" in breaches (11-22), so this is tuning, not a bug.
- Elsewhere: Tribes of Midgard villagers hold the first attacks alone, then need you ([GameSpace](https://www.gamespace.com/all-articles/news/tribes-of-midgard-tips-and-tricks/)). Kingdom Two Crowns' monarch never fights, the opposite pole (from knowledge).
- Do: a checklist for the war-band playtest (share of the band you killed, time, waves that felt like filler). If residents carry it, let them hold and slow rather than kill, and lower the per-defender growth. Count co-op players as defenders. Ask if the edge arrow stays, becomes an option, or moves to the minimap.
- Evidence: [TODO.md](TODO.md) 804, 882; [WardBreachSettings.cs](../Assets/_Project/Scripts/Settlement/WardBreachSettings.cs) 139-140; [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 1338; [GameDesignDocument.md](GameDesignDocument.md) §6.8. Memory note `safe-haven-hud-less-is-more`.

<a id="building-8"></a>**building-8. Breaches stop teaching after the second win** (P2 · effort S · impact medium · adjusted)
- Now: "A won defence teaches" (GDD 6.7) stops at the Watch Post's Lookout (1 win) and Beacon (2 wins). After that a held breach pays 2-6 Life Orbs and a Chronicle line, so by the repeating breach there is nothing new to win. Reviewer: a win also gives resident marks, a milestone, quest deeds and (with the Mead Hall) a saga step.
- Elsewhere: Tribes of Midgard's attackers' souls pay for defence upgrades ([GameSpace](https://www.gamespace.com/all-articles/news/tribes-of-midgard-tips-and-tricks/)). Valheim's raids give only drops and feel like a nuisance (from knowledge).
- Do: in the defence pass you deferred, carry 8.7 on as data: breach wins 3-6 each open one defence step (a trap tier, a totem level, a guard-post slot, a gate upgrade). Never pay Essence. Critic: this adds to home pressure; weigh it in deep dive 4.
- Evidence: [WatchPost.asset](../Assets/_Project/Data/Buildings/WatchPost.asset) 94-154, [BuildingUnlocks.cs](../Assets/_Project/Scripts/Settlement/BuildingUnlocks.cs) 59, 141, [WardBreachDirector.cs](../Assets/_Project/Scripts/Settlement/WardBreachDirector.cs) 540-564, [GameDesignDocument.md](GameDesignDocument.md) §6.7.

<a id="building-9"></a>**building-9. The climb from Homestead to Hamlet is the slow stretch** (P2 · effort S · impact medium · adjusted · play first)
- Now: in your two long runs, Homestead (25 renown) to Hamlet (90) took about 2h15m, and gathering was only 2-12% of home time. This is where the second oath and the first custom wait. Oaths were built after the measurement. Reviewer: no settler waits at a rank anymore.
- Elsewhere: Enshrouded's Flame Altar levels ask for named items, a checklist ([Sportskeeda](https://www.sportskeeda.com/mmo/enshrouded-flame-altar-upgrade-levels)). V Rising's Castle Heart levels point at a place to go ([Gamer Guides](https://www.gamerguides.com/v-rising/database/structures/castle/castle-heart)).
- Do: read rank times again in the next logs. If Hamlet still takes more than about 90 minutes, change data only: renown for each first trade building, Hamlet at about 70, or a short named checklist. Your ruling (R6 is open). Critic: part of the first-two-hours dive with [whole-4](#whole-4), [whole-6](#whole-6) and [quests-2](#quests-2).
- Evidence: [HavenSettings.asset](../Assets/_Project/Resources/HavenSettings.asset) 89-122, [TODO.md](TODO.md) 75, [BaseProgressionReview_2026-12-08.md](BaseProgressionReview_2026-12-08.md) R6. Memory note `safe-haven-haven-oaths`.

<a id="building-14"></a>**building-14. Milestone ceremony leftovers** (P3 · effort S · impact low · confirmed · play first)
- Now: a portal raise plays the same banner length as a rank, with no camera move and no skip. The Now-open card leaves out modules and settlers and fades after 7 s with no click to close. Remarks are generic, not by trade. TODO asks whether the 25 s gathering gets in the way.
- Elsewhere: Enshrouded's Flame Altar plays a short ceremony, then a card ([wiki](https://enshrouded.wiki.gg/wiki/Flame_Altar)). Dragon Quest Builders 2 gathers villagers to celebrate (from knowledge).
- Do: after the first milestone playtest: a 2-3 s skippable camera ease to the portal for Great milestones, modules and settlers on the card, click to close, and one remark per trade.
- Evidence: [BaseProgressionReview_2026-12-08.md](BaseProgressionReview_2026-12-08.md) §3, [TODO.md](TODO.md) 55-58, [HavenMilestones.cs](../Assets/_Project/Scripts/Settlement/HavenMilestones.cs).

<a id="building-v1"></a>**building-v1. The journal teaches the wrong rule for holding land** (P2 · effort S · impact medium · added by reviewer)
- Now: the Haven's Reach page says a region's hold "wears a little at every turn". Since decision 8.14 (11-14), hold wears only under blight. A player reading the page expects land to slip away as upkeep, the "growth is punished" feeling you ruled out, and it hurts claiming, which you already questioned. The Nights and Breaches page never mentions foretold corruption nights.
- Do: data edits only. Correct the Holding paragraph ("It starts at 40 and stands still while the woods round home are clean; blight wears it"). Add one line about foretold corruption nights, never from a Secure land. Do it with [building-5](#building-5).
- Evidence: [JournalSettings.asset](../Assets/_Project/Resources/JournalSettings.asset) 1090-1111, [TerritorySettings.cs](../Assets/_Project/Scripts/Territory/TerritorySettings.cs) 79-85, 242-243, [GameDesignDocument.md](GameDesignDocument.md) §6.3.

#### Remove / merge / simplify

<a id="building-3"></a>**building-3. Two rank pickers in two places: oaths and customs** (P2 · effort S · impact medium · adjusted)
- Now: from Hamlet, each rank owes two for-good choices. The oath opens by itself after the rank banner. The custom is offered only on a card in the Keeper's view, which is story-locked. A player who never opens the Keeper's view never settles a custom. Reviewer: this challenges your "one pick a rank" wording.
- Elsewhere: Manor Lords spends all rank points in one development screen ([VideoGamer](https://www.videogamer.com/guides/manor-lords-settlement-level-development-points/)). Frostpunk 2 keeps laws and research in their own screens (from knowledge).
- Do: first, add an owed custom as a What next step beside the oath step (one line). Then ask: a smaller second row on the oath card, or fold customs into the oath moment so each rank keeps one pick? Critic: one question with [people-2](#people-2) and [whole-8](#whole-8).
- Evidence: [HavenProgress.cs](../Assets/_Project/Scripts/Settlement/HavenProgress.cs) 68, 127; [KeeperCustomsCard.cs](../Assets/_Project/Scripts/Keeper/KeeperCustomsCard.cs) 5-9; [HavenCustoms.cs](../Assets/_Project/Scripts/Settlement/HavenCustoms.cs) 4-11; [HavenOaths_2026-12-08.md](HavenOaths_2026-12-08.md); [BaseProgressionReview_2026-12-08.md](BaseProgressionReview_2026-12-08.md) §2 R6.

<a id="building-4"></a>**building-4. The land push is the one threat missing from the alerts** (P3 · effort S · impact medium · adjusted)
- Now: home can be threatened four ways, each with its own clock. Reviewer: most is already built. Breaches show in three places, foretold nights in the Keeper alerts with their side, and corruption nights already come from the pushed land. The real gap is small: the land push is missing from the Keeper alerts and the raid readiness notes.
- Elsewhere: in Kingdom Two Crowns a blood moon follows a portal you destroyed, one visible cause ([yekbot](https://www.yekbot.com/kingdom-two-crowns-portals/)). In Bellwright, held land and attacks on it are one loop ([Steam](https://steamcommunity.com/app/1812450/discussions/0/4361250264575076136)).
- Do: add the push to Keeper alerts and readiness notes, one line each ("The forest pushes on X in N turns: stand watch at its stone or burn the rot's heart"). Make the foretelling say "from X, where the forest pushes" when it is. Leave the night's chance until the defence playtest.
- Evidence: [KeeperAlerts.cs](../Assets/_Project/Scripts/Keeper/KeeperAlerts.cs) 247-271, [KeeperHud.cs](../Assets/_Project/Scripts/Keeper/KeeperHud.cs) 492-497, [TerritoryState.cs](../Assets/_Project/Scripts/Territory/TerritoryState.cs) 156-196, [DesignReview_2026-11-13.md](DesignReview_2026-11-13.md) 25, 260.

<a id="building-11"></a>**building-11. Yards ask a lot for small payoffs** (P3 · effort S · impact medium · adjusted · play first)
- Now: a yard needs a closed ring of 12-900 m² with a gate. Its role comes from what stands inside, and its quality runs 0-5. The payoffs (+1 home quality, +10-20% speed) hardly matter ([building-1](#building-1)). Reviewer: the Paddock has a real horse job, and the Home Yard and Feast Green feed spirits.
- Elsewhere: a Manor Lords burgage plot takes one backyard extension with one clear job ([GamesRadar](https://gamesradar.com/manor-lords-regional-wealth-how-to-get)).
- Do: only if the playtest shows players don't make yards: keep all five roles, show quality as three ticks (gate, dressed, lit), and name each role's payoff on its label.
- Evidence: [Yards.cs](../Assets/_Project/Scripts/Settlement/Yards.cs) 4-15, 479-523; [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 2537-2545; [HorsePaddock.cs](../Assets/_Project/Scripts/Horses/HorsePaddock.cs) 4-31.

### 3.8 People, the colony and the Keeper's view

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Rescues and the rescue order | Partly played (5 of 11 in your save) | Eleven written people found one at a time. Each answers a problem you just felt and opens a workplace. | 3 | 1 |
| Jobs, workplaces, Who-does-what grid | Partial | Any job open to anyone while it has room. Given in talk, from the Keeper's view or the Work Grid. | 3 | 2 |
| Work and hauling | Partial | Workers fetch inputs from chests on foot with carry limits. Carts and horses raise them. | 4 | 1 |
| Who does what (trade first, shared work when free) | Built, unplayed | A covered trade stays with its holder. Free people help at scaffolds and errands. Four priorities. | 3 | 1 |
| Keeper's view: camera, picking, orders | Partial. Reviewer: 21 commands in a tabbed command centre since 11-30. | A top-down view from 18 to 100 m. Pick people and buildings, give orders, draw felling and quarry rings, set guard posts. | 4 | 3 |
| Keeper readouts, alerts, flows, Ready card, work rules | Built, unplayed | Says why each person or bench stands still. Up to 5 merged alerts. Stores show +N a day. | 3 | 1 |
| Keeper overlays, log, map step, tiding pins | Built, unplayed | Light, Homes and People overlays, a 40-line session log, a map step past 55 m. | 2 | 1 |
| Customs | Built, unplayed. Shown only in the Keeper's view. All six are number trades. | At Hamlet, Village and Haven, settle one of three customs for good. | 1 | 1 |
| Talents and passions | Built, unplayed | Residents level the 13 skills with Keen or Burning passions. Job skill sets station speed. | 3 | 2 |
| Traits and habits | Built, unplayed | 18 traits, two per person, each with a flaw and an upside. | 3 | 2 |
| Spirits and inspirations | Built, unplayed | Low, Steady or Bright from about 12 reasons. Low costs 10% at work and nothing more. Bright can bring an inspired day. | 3 | 2 |
| Marks | Built, unplayed | 12 kinds of mark from raids and breaches, each with a way back. | 3 | 2 |
| Friends, rivals and small scenes | Built, unplayed | Written friend and friction pairs. Scenes at the fire cheer those near. | 3 | 1 |
| Bond, gifts, lessons, asks, personal quests | Partial. Reviewer: 24 side-quest offers over 9 people; Gunnar and Hild have none. Only Sigrid has her own rank-up lines. | Trusted (3) and Sworn (8) give picks. Only Eirik, Ingrid and Runa have a Sworn quest. | 3 | 2 |
| Homes, wishes, meals, favourite dishes | Built, unplayed | Homes give 0-20% work. A wish met gives a gift. Residents eat at a chest at dawn; nobody starves. | 3 | 2 |
| Resident window and kit window | Partial | Six tabs that appear as they fill. A two-slot kit window with Give the best. | 3 | 2 |
| Forays, land parties, outposts | Built, unplayed | Three ways to send people out, all from the Lands tab. | 3 | 3 |
| Tidings and Taken by the Night | Built, unplayed | 26 small folk-tale happenings at home, at most one a day. | 3 | 1 |
| Lost and found, empty house, cairn, returning memories | Built, unplayed | A fallen companion is lost, not dead, and found again as a stranger. | 4 | 1 |

**Keep**
- A written cast found in a designed order. Gord's settlers were called "interchangeable units" ([eXputer](https://exputer.com/reviews/gord/)).
- Friends, rivals and scenes at the fire: the layer Gord was criticised for lacking ([PC Gamer](https://www.pcgamer.com/gord-review/)).
- Loss that hurts without killing: a cairn, a dark kept house, a stranger who remembers one raid at a time.
- Light management done right: the untouched Haven works, and every person and bench says why it stands still. This answers Bellwright's "walk to each workstation" complaint ([PCGamesN](https://www.pcgamesn.com/bellwright/early-access-impressions)).
- Residents visibly work like you at home, readable from the main camera.
- Home stakes that loop back into the raid: Taken by the Night goods can be won back.
- Depth that shows itself as it fills (tabs appear when there is something in them).
- Nothing here should be deleted outright. The findings are merges, not deletions.

#### Missing

None found.

#### Improve

<a id="people-1"></a>**people-1. Prove the untouched Haven runs itself before building more** (P1 · effort S · impact high · confirmed · play first)
- Now: almost every system here was built 11-21 to 12-05 and is unplayed. Nobody has watched a Haven run for days with no input, which is your first rule for this layer. The 12-03 audit still found goods lost to full chests and residents who never planted. Fields, errands, the horn, parties and outposts were not audited live.
- Elsewhere: Bellwright's reviewer was "still mostly tied up with admin" even with delegation ([PCGamesN](https://www.pcgamesn.com/bellwright/early-access-impressions)). Gord's players call villager management clunky ([vaporlens](https://vaporlens.app/app/1351210/gord)).
- Do: two checks before any new people or keeper feature. (1) A hands-off *soak test* (a long run with no input) on an isolated copy of Hakon's journey: three Haven days and three raids' worth of away time. Pass if under 5% of person-looks are idle while work waits, nobody is hungry while food is stored, no torch goes dark while charcoal is stored, no goods are lost, and fields, parties and outposts pay out. (2) A 60-90 minute Haven session by you with a one-page checklist. If home time rises above 58-72%, the next work is automation and readouts, not more verbs. Do [people-v1](#people-v1) first.
- Evidence: memory notes `safe-haven-light-management`, `safe-haven-hakon-save-audit`, `safe-haven-work-priorities`, `safe-haven-playtest-logs`, `safe-haven-deep-dive-backlog` items 2 and 6.

<a id="people-5"></a>**people-5. Bond ranks pay in picks and stats, not in moments with the person** (P2 · effort L · impact high · adjusted)
- Now: reaching Trusted or Sworn gives a passion pick, a calling pick and stats. Only Eirik, Ingrid and Runa have a Sworn quest. Reviewer: Gunnar and Hild have no side quests at all, and only Sigrid has her own rank-up lines (the field is empty for 10 of 11). This was proposed on 11-19 as "Bond Tales" (D4) and is still unanswered.
- Elsewhere: Stardew has heart events at 2, 4, 6, 8 and 10 hearts with every villager ([wiki](https://stardewvalleywiki.com/Friendship)). Gord is the cautionary case: "no developing relationships" ([PC Gamer](https://www.pcgamer.com/gord-review/)).
- Do: bring D4 back to you. Cheapest first step: write each person's own rank-up lines. Then home scenes at Trusted and Sworn, Gunnar and Hild first. Pay in recipes, decorations and heirlooms, hold each for a homecoming, and send drafts to you before voicing.
- Evidence: [PeopleBond.cs](../Assets/_Project/Scripts/People/PeopleBond.cs); [TheWardensOath.asset](../Assets/_Project/Data/Quests/TheWardensOath.asset) 28-29; [Gunnar.asset](../Assets/_Project/Data/Settlement/Gunnar.asset) 99; [Hild.asset](../Assets/_Project/Data/Settlement/Hild.asset) 77; [CompanionBond.cs](../Assets/_Project/Scripts/Settlement/CompanionBond.cs) 19-27; [GameDesignDocument.md](GameDesignDocument.md) §15.4, §15.6.

<a id="people-6"></a>**people-6. Tidings are told, not seen** (P3 · effort L · impact medium · adjusted · play first)
- Now: the 26 tidings arrive as a toast, a log line and a map pin. "A Pedlar at the Portal" has no pedlar; "What the Band Dropped" puts the goods straight into the chests. About half pay only in a day of gladness or ±10% work, through the invisible channel in [people-3](#people-3). Reviewer: residents do mention recent tidings, and three effect kinds change the world visibly.
- Elsewhere: RimWorld's visitors and raiders walk in as bodies ([Wikipedia](https://en.wikipedia.org/wiki/RimWorld)). Cult of the Lamb shows base life in the camp itself ([PC Gamer](https://pcgamer.com/cult-of-the-lamb-followers)).
- Do: after the playtest shows whether tidings are noticed: (1) a painted picture per tiding card (already listed as not built). (2) Tiding goods through ItemDelivery, so they lie where the tale says ([people-v1](#people-v1)). (3) Only then world figures, where a LocalSpawn model exists.
- Evidence: [HavenTidings.cs](../Assets/_Project/Scripts/Settlement/HavenTidings.cs) 282-291, [WhatTheBandDropped.asset](../Assets/_Project/Data/Settlement/Tidings/WhatTheBandDropped.asset) 19, [HavenTidings_2026-12-01.md](HavenTidings_2026-12-01.md). Memory note `safe-haven-npc-like-player`.

<a id="people-7"></a>**people-7. Close the open items of the "residents work like the player" audit** (P2 · effort M · impact medium · confirmed)
- Now: a laid-out plan is paid from the chests at once, so builders never carry materials. The stablehand tends every horse without walking to a stall. Crops appear with no sowing or picking. A wish's gift appears in the chests. The fisher holds one pose. All visible from the main camera, and all against your ALWAYS rule. Reviewer: the watch post and essence at the altar belong in the same queue.
- Elsewhere: RimWorld haulers carry resources to a blueprint first (from knowledge). Bellwright players praise watching villagers work ([vaporlens](https://vaporlens.app/app/1812450/bellwright)).
- Do: in order: (1) builders fetch a plan's materials to the site in loads (this also makes carts matter at home); keep paying from chests only while you are away. (2) The farmer sows and picks with a kneel gesture. (3) The stablehand walks stall to stall. (4) The thanks-gift is handed over in person or set on a chest as a bundle. (5) The fisher casts, waits and reels.
- Evidence: [ResidentsLikePlayer_2026-11-30.md](ResidentsLikePlayer_2026-11-30.md) "Not yet", [BuildPlans.cs](../Assets/_Project/Scripts/Settlement/BuildPlans.cs) 1-8, 51, [Stablehands.cs](../Assets/_Project/Scripts/Horses/Stablehands.cs) 11, [ResidentLife.cs](../Assets/_Project/Scripts/Settlement/ResidentLife.cs) 83-102, [HomeWishes.cs](../Assets/_Project/Scripts/Settlement/HomeWishes.cs) 6, 66.

<a id="people-10"></a>**people-10. Companion kit needs mending by hand** (P3 · effort S · impact low · adjusted · play first)
- Now: kit wears each raid, and you must open the kit window and press Give the best. Reviewer: the chore is smaller than claimed. One companion goes per raid, kit wears 6% a raid, so a piece needs attention about every 12-13 raids. Pieces take the person's name after 8 raids, so auto-swap would rarely fire on the pieces that matter. Mending is the real chore.
- Elsewhere: Bellwright's companion upkeep is a reviewer complaint ([PCGamesN](https://www.pcgamesn.com/bellwright/early-access-impressions)).
- Do: let the Smith mend people's worn kit at home (carried to the anvil and back, paid from the chests, on by default), then a one-click "Mend" on a worn slot. Auto-swap only as an option for unnamed pieces. Critic: one Keeper rule pattern and one morning line with [building-10](#building-10).
- Evidence: [CompanionKit.cs](../Assets/_Project/Scripts/People/CompanionKit.cs), [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) "Their kit as a window". Memory note `safe-haven-kit-window`.

<a id="people-v1"></a>**people-v1. Goods still vanish into full chests from away rings, tidings and homecoming gifts** (P1 · effort S · impact medium · added by reviewer)
- Now: the 12-03 audit fixed six paths by routing goods through ItemDelivery.ToStores ("never lost"). Others still drop what doesn't fit without a word: logs and stone from rings while you raid, a tiding's goods, and the part of a homecoming gift the chests can't take. Your save already hits full chests.
- Elsewhere: in RimWorld, items with no storage room stay on the ground where they were made (from knowledge).
- Do: route these three paths through ItemDelivery.ToStores with its set-down note, and add one test per path (full chest, nothing lost). Do this before the soak in [people-1](#people-1).
- Evidence: [RingWork.cs](../Assets/_Project/Scripts/Settlement/RingWork.cs) 940-944, [HavenTidings.cs](../Assets/_Project/Scripts/Settlement/HavenTidings.cs) 283, [HomecomingSettings.cs](../Assets/_Project/Scripts/Settlement/HomecomingSettings.cs) 117-125, [ItemDelivery.cs](../Assets/_Project/Scripts/Items/ItemDelivery.cs) 64-71.

#### Remove / merge / simplify

<a id="people-2"></a>**people-2. Two rank picks: number-only customs, hidden in the Keeper's view, beside oaths** (P2 · effort S · impact medium · adjusted)
- Now: at Hamlet, Village and Haven you get an oath (a new verb) and a custom (one of three small number trades; four of six move spirits a step). You asked on 12-08 that rank choices be "not just a simple numbers upgrade". Reviewer: the research you approved described customs as rule changers (Open Door, Charcoal Burners, Wardens' Rota) brought by a person. As built, all six are numbers, offered only from a Keeper's view alert. You approved customs on 11-30, so retiring them is a proposal.
- Elsewhere: Cult of the Lamb has one doctrine moment per milestone ([PC Gamer](https://pcgamer.com/cult-of-the-lamb-doctrines)). Against the Storm's cornerstones change rules, one per cycle ([Game Developer](https://gamedeveloper.com/business/how-against-the-storm-managed-to-mix-city-building-and-roguelite-play)).
- Do: one question with three options. (a) Recommended: stop offering customs at rank-up with a settings switch, keeping code, data and settled customs in saves. (b) Make them rule changers brought by a person at a homecoming. (c) Keep both. Don't fold Feast Nights into the Mead Hall. Critic: one question with [building-3](#building-3) and [whole-8](#whole-8).
- Evidence: `Data/Settlement/Customs/*.asset`; [HavenSettings.asset](../Assets/_Project/Resources/HavenSettings.asset) 76-77; [HavenCustoms.cs](../Assets/_Project/Scripts/Settlement/HavenCustoms.cs) 39-40; [KeeperAlerts.cs](../Assets/_Project/Scripts/Keeper/KeeperAlerts.cs) 335-343; [HavenOaths.cs](../Assets/_Project/Scripts/Settlement/Oaths/HavenOaths.cs) 60-86; [KeepersViewResearch_2026-11-30.md](KeepersViewResearch_2026-11-30.md) 415-423.

<a id="people-3"></a>**people-3. The people layer pays through many tiny, double-counted percentages** (P2 · effort M · impact high · adjusted · play first)
- Now: a resident's pace sums about a dozen small parts (home, content, meal, bruises, custom, tiding, passion, traits, spirits, friends, rivals, inspiration, talent). Several causes count twice, as a spirits step and as a work share (a friend near work, loving the work, a gathering's cheer, a content home, the meal). The station window shows only the total. Reviewer: with about nine +1 sources, Bright is likely the norm and costs nothing. Spirits' reasons are already listed; only the work-speed figure lacks a breakdown.
- Elsewhere: RimWorld's mood matters because it crosses thresholds, and each cause shows in a list ([Wikipedia](https://en.wikipedia.org/wiki/RimWorld)). Against the Storm's Resolve is one number with visible sources ([wiki](https://wiki.hoodedhorse.com/Against_the_Storm/Resolve)). Darkest Dungeon's quirks are few and strong ([wiki](https://darkestdungeon.wiki.gg/wiki/Quirk)).
- Do: step 1 now (no playtest needed): a hover on every "% speed" figure that lists its parts as picture rows. Step 2, after the Spirits and PersonInspired rows: if Bright is near-constant, raise the Bright threshold or count each cause once. Changing the approved rival -5% or Low -10% goes to you as explicit choices.
- Evidence: [HomeLife.cs](../Assets/_Project/Scripts/Settlement/HomeLife.cs) 152-161, [PeopleWork.cs](../Assets/_Project/Scripts/People/PeopleWork.cs) 10-18, [ResidentSpirits.cs](../Assets/_Project/Scripts/People/ResidentSpirits.cs) 92-131, 165-166, 217-224, [PeopleSettings.asset](../Assets/_Project/Resources/PeopleSettings.asset), [ResidentWindow.cs](../Assets/_Project/Scripts/Settlement/ResidentWindow.cs) 603, 709.

<a id="people-4"></a>**people-4. Forays, land parties and outposts: three send-out systems, invisible where the raid is planned** (P2 · effort M · impact medium · confirmed)
- Now: all three are set in the Lands tab, each with its own rules, and all cost the person's station while they are out. Neither the raid planner's Ready page nor the Keeper's Ready card shows who will be out, and results are not on the homecoming card.
- Elsewhere: Palworld's Expedition Station shows each destination's risk, time and recommended strength in one panel ([wiki](https://palworld.wiki.gg/wiki/Expedition)). Darkest Dungeon picks the roster right before embarking ([GameSpot](https://gamespot.com/reviews/darkest-dungeon-review/1900-6416354/)).
- Do: keep the three rule sets underneath, and present them as one verb, "send out". Add a "While you're away" row to the Ready page (mirrored on the Keeper's Ready card): a portrait per person, where, and the expected haul or odds, with one click to change. The last choice carries over. Report all three in one block on the homecoming card.
- Evidence: [Forays.cs](../Assets/_Project/Scripts/Territory/Forays.cs) 4-16, [LandParties.cs](../Assets/_Project/Scripts/Territory/LandParties.cs) 15-24, [Outposts.cs](../Assets/_Project/Scripts/Territory/Outposts.cs) 4-12, [KeeperReadiness.cs](../Assets/_Project/Scripts/Keeper/KeeperReadiness.cs), [Territory.md](Territory.md).

<a id="people-8"></a>**people-8. The Keeper's work bar has three ways to harvest and three ways to clear** (P3 · effort S · impact medium · adjusted · play first)
- Now: Fell, Quarry and Mark all take things; Area, Clear rings and Clear posts all clear, with three look-alike icons. Reviewer: your 11-30 space complaint was already answered with the tabbed command centre, so what remains is learnability. Rings are standing orders and marks are one-off, a real difference a merge must keep.
- Elsewhere: RimWorld has one Cancel tool for every kind of order (from knowledge). Bellwright's "clumsy menu system" was a headline complaint ([PCGamesN](https://www.pcgamesn.com/bellwright/early-access-impressions)).
- Do: after you have played the view, give the three clears different icons, or one Clear with "rings / posts / area" on its hover card. Merge Fell, Quarry and Mark into one Gather tool only if the playtest shows confusion.
- Evidence: [KeeperHud.cs](../Assets/_Project/Scripts/Keeper/KeeperHud.cs) 1854-1960, [KeeperView.cs](../Assets/_Project/Scripts/Keeper/KeeperView.cs) 160, [KeeperCommandBar.cs](../Assets/_Project/Scripts/Keeper/KeeperCommandBar.cs) 15-17.

<a id="people-9"></a>**people-9. What happened at home is split over four feeds, and the keeper's log forgets on load** (P3 · effort S · impact low · confirmed)
- Now: the keeper's log (L) holds 40 lines for the session only. The Chronicle keeps milestones. PeopleNews and the homecoming card tell what happened while away. The journal keeps happenings. To find "what did Tor do while I was out", you must know which of four places to open.
- Elsewhere: RimWorld's History tab and letter archive keep the story readable after loads (from knowledge).
- Do: save the log's last few Haven days with the settlement, show it as the Chronicle tab's top shelf ("Lately"), and make the Keeper's L open that same list. Homecoming and PeopleNews stay, but write into it too. Critic: one home log with [coop-12](#coop-12).
- Evidence: [HavenLog.cs](../Assets/_Project/Scripts/Settlement/HavenLog.cs) 1-12, [HavenChronicle.cs](../Assets/_Project/Scripts/Settlement/HavenChronicle.cs), [PeopleNews.cs](../Assets/_Project/Scripts/People/PeopleNews.cs), [HavenHappeningsKeeper.cs](../Assets/_Project/Scripts/Level/HavenHappeningsKeeper.cs), [KeepersViewResearch_2026-11-30.md](KeepersViewResearch_2026-11-30.md) 3.11.

### 3.9 Companions, beasts, horses and transport

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Raid companion (one person along, orders, tactics) | Built, unplayed | A resident follows, holds, defends, keeps back or goes for your target. Dodges, bandages, sneaks with you. | 4 | 2 |
| Knocked down and helped up | Built, unplayed | A beaten companion bleeds out in 45 s unless you hold E beside them. They cannot help you up in solo. | 2 | 2 |
| Barks and call-outs | Built, unplayed | Fight lines for five moments and lore warnings about creatures they know. | 2 | 1 |
| Raid callings (style, knack, signature, picks, lore) | Built, unplayed | Five styles, an always-on knack from their trade, and a signature on Q that also fires by itself. | 4 | 3 |
| Personal quests, Oathbound stands, heirlooms | Built, unplayed | Eirik, Ingrid and Runa have a quest at Sworn, then a once-a-raid stand and an heirloom. | 3 | 2 |
| Lost to the forest and found again | Built, unplayed | Nobody dies for good. A lost companion is found through a rumour and comes home as a stranger. | 4 | 2 |
| The raven (Huginn) | Built, unplayed | Courted with food at kills. Sent up, it uncovers 40 m of map and shows every creature for 30 s. | 3 | 2 |
| The hound (Geri) | Built, unplayed | A pup grows over 3 raids, then bites, growls at unaware creatures within 25 m, and fetches, tracks and holds. | 4 | 2 |
| Horse taming | Core loop played (11-11 and in this journey). 12-05 additions unplayed. | Herds with a lead stallion, lasso, telegraphed pulls, a breaking ride, temperaments. | 5 | 3 |
| Riding | Played | Walk, canter, gallop on stamina, jumps, swimming, mounted swings and bow, whistle. | 5 | 2 |
| Keeping horses (bond, stable, paddock, gear, jobs) | Partly played (Stable built) | Bond 0-100 from feeding, grooming and riding, minus 2 a day left idle. Steps add verbs. | 5 | 3 |
| Breeding and foals | Built, unplayed | Foals average their parents' numbers and inherit coats and traits. | 4 | 3 |
| Horses on raids | Built, unplayed | The horse goes through the portal with its bags and comes home if ridden, near or tied. | 3 | 3 |
| Animal Handling skill | Built, unplayed | Trained by taming, riding, raven flights and hound work. | 3 | 1 |
| Carts, barrows and the rowboat | Built, unplayed | Physics transport from the Wainwright's Yard. Cargo goes straight to chests at home. | 4 | 2 |
| Carts on raids | Built, unplayed | A cart comes home if within 12 m at extraction. Left alone, creatures tear cargo out of it. | 3 | 3 |
| Animal UI and voice | Built, unplayed | Picture chips by the minimap, an animals journal shelf, 18 voiced lines. | 2 | 1 |

Reviewer note: the ARCHITECTURE GDD status table (rows for GDD 8, 15 and 23-24) is stale. It still says "No companions in raids".

**Keep**
- Nobody dies for good, but a loss still costs something you feel. This avoids RDR2's horse permadeath ([gamepressure](https://www.gamepressure.com/red-dead-redemption-2/horse-can-it-die/z8b778)) and Ghost of Tsushima's cost-free horse ([GamesRadar](https://www.gamesradar.com/your-horse-cant-die-in-ghost-of-tsushima-and-were-eternally-grateful)).
- Companions feed your best move (parry, then backstab) instead of just adding damage.
- Signatures fire by themselves when the moment is obvious; calling them is optional depth.
- Taming a horse is a skill, and you played it and kept it.
- Horse bond unlocks actions, not only numbers, like RDR2's bond levels ([Fextralife](https://reddeadredemption2.wiki.fextralife.com/Horse+Bonding)). Keep this ladder as the model for companion picks.
- Carts are physical, and their risk is built into the raid.
- Knacks say what they did on the results screen.
- Small, contextual animal UI, and residents who haul carts like you.
- Nothing here should be removed.

#### Missing

<a id="companions-1"></a>**companions-1. Let the companion take the cart's shafts on a raid** (P2 · effort M · impact high · adjusted)
- Now: a companion has no bag. Their kills go to your bag, and what doesn't fit is lost. Their value on the haul is close to zero. Reviewer: the game's answer to a full bag is the Wheelbarrow and the bags, which the raid report already names, and you never brought a barrow or cart. An automatic pack would undercut them. Most LeftBehind rows are ore overflow, and the unlooted bodies were left by choice.
- Elsewhere: Dragon's Dogma 2 pawns carry heavy loot for you ([Escapist](https://www.escapistmagazine.com/dragons-dogma-2-stamina-and-weight-system-explained/)). In Valheim hauling is the cart's job ([Prima](https://primagames.com/gaming/valheim-guide-how-to-use-boats-and-carts-to-transport-ores)).
- Do: step 1: a wheel order "Take the cart" lets the companion take a cart's shafts (the same code residents and horses use). Step 2, only if HorseAlong and CartAlong rows ([companions-7](#companions-7)) show the bag still binds: a small pack as one person's knack or a Sworn pick, not for everyone. Critic: this adds carry space, so ask first ([raids-1](#raids-1)).
- Evidence: [LootOnDeath.cs](../Assets/_Project/Scripts/Items/LootOnDeath.cs) 74-77, [LootGrant.cs](../Assets/_Project/Scripts/Items/LootGrant.cs) 43, [CompanionKnack.cs](../Assets/_Project/Scripts/Companions/Callings/CompanionKnack.cs) 15, [IHauler.cs](../Assets/_Project/Scripts/Transport/IHauler.cs), [RaidCompanionsResearch_2026-12-04.md](RaidCompanionsResearch_2026-12-04.md) §1.

<a id="companions-4"></a>**companions-4. In solo the companion never saves you** (P2 · effort M · impact medium · adjusted · play first)
- Now: you can revive a downed companion, but a killing blow on you ends the raid even with them beside you. Co-op already has a downed state for players. The proposed "Bjarne takes a killing blow for you" pick was not built. Reviewer: the Deathless relic already gives a once-a-raid survival, so this must play differently (they must be near, run to you, and can be interrupted). The right comparison is Far Cry 5's Guns for Hire, not Dragon's Dogma 2.
- Elsewhere: Baldur's Gate 3 party members can help a downed ally up (from knowledge). Dragon's Dogma 2's Help makes pawns put support first ([Prima](https://primagames.com/tips/how-pawn-commands-work-in-dragons-dogma-2)). Elden Ring spirit ashes never revive you (from knowledge).
- Do: one Sworn rule pick for Shield and Support people (Eirik, Bjarne, Ingrid, Sigrid), replacing a number pick ([companions-3](#companions-3)). Once a raid, while they are up and within about 20 m, a killing blow downs you instead, and they come to help you up unless struck. Doesn't stack with Deathless. Critic: add no new safety net until the Hearth-Tree and dove rows exist ([raids-9](#raids-9)); only as a Sworn pick that replaces a number pick.
- Evidence: [CoopDowned.cs](../Assets/_Project/Scripts/Multiplayer/CoopDowned.cs) 6-13, [CompanionRevive.cs](../Assets/_Project/Scripts/Companions/CompanionRevive.cs), [RaidCompanionsResearch_2026-12-04.md](RaidCompanionsResearch_2026-12-04.md) §3.3.

#### Improve

<a id="companions-3"></a>**companions-3. Sworn picks were designed as rule changes, but 13 of 22 are number bumps** (P2 · effort M · impact medium · adjusted)
- Now: about half of the 44 picks are numbers ("lasts 60% longer", "20% quicker"). Reviewer: the approved design allowed numbers at Trusted. The drift is at Sworn, defined as "a second pick of two rule changes". Asa, Gunnar, Ingrid and Tor have no rule choice at Sworn at all.
- Elsewhere: Mass Effect 2's loyalty missions unlock a new power ([GamesRadar](https://gamesradar.com/mass-effect-2-loyalty-guide)). RDR2's bond levels unlock moves ([Fextralife](https://reddeadredemption2.wiki.fextralife.com/Horse+Bonding)).
- Do: leave Trusted picks. Rewrite number-only Sworn picks as rule changes from each person's trade, starting with Asa, Gunnar, Ingrid and Tor. Put the help-you-up rule ([companions-4](#companions-4)) there. Add new pick kinds at the end of the enum.
- Evidence: `Data/Companions/Callings/*.asset`, [CompanionPick.cs](../Assets/_Project/Scripts/Companions/Callings/CompanionPick.cs) 7-46, [RaidCompanionsResearch_2026-12-04.md](RaidCompanionsResearch_2026-12-04.md) §2, §3.3. Memory note `safe-haven-skills`.

<a id="companions-5"></a>**companions-5. Who you bring rarely changes the raid's story** (P2 · effort M · impact medium · confirmed)
- Now: of 80 raid and rumour events, only 6 have a choice that needs a companion, and 4 of those are the personal quests. Companions don't speak at sites, at event choices or about their past places.
- Elsewhere: Baldur's Gate 3 companions react to choices ([bg3.wiki](https://bg3.wiki/wiki/Approval)). Dragon's Dogma 2 pawns guide you to secrets ([Prima](https://primagames.com/tips/how-pawn-commands-work-in-dragons-dogma-2)). Every Mass Effect 2 squadmate has a loyalty mission ([GamesRadar](https://gamesradar.com/mass-effect-2-loyalty-guide)).
- Do: let the companion requirement take a style or trade (Bow, Smith, Hunter), not only a name. Add one extra choice to about 15 common events per trade (Gunnar reads the tracks, Tor shores the beam). Add one spoken reaction, remembered so they bring it up at home (needs a small new memory kind). No approval meter. Critic: event choices per trade add to briefing load; see [whole-7](#whole-7).
- Evidence: [Ferryman.asset](../Assets/_Project/Data/Raids/Events/Ferryman.asset), [ThickeningFog.asset](../Assets/_Project/Data/Raids/Events/ThickeningFog.asset), [ChoiceRequirements.cs](../Assets/_Project/Scripts/Raids/Events/ChoiceRequirements.cs) 91-110, [CompanionBarks.cs](../Assets/_Project/Scripts/Companions/CompanionBarks.cs) 4-18.

<a id="companions-7"></a>**companions-7. No playtest row tells whether a horse, cart or hound earned its place on a raid** (P1 · effort S · impact medium · adjusted · play first)
- Now: companions, raven and hound have rows; horses and carts on raids have none. Horses are the largest code in this group (34 files, about 11,000 lines). Reviewer: BeastLost and BeastFound rows exist, and the cited "rode 0%" trips were short hand-ins, so they say nothing about horses on raids.
- Do: add HorseAlong (went, km ridden, bag slots used, came home / tied / ran off) and CartAlong (went, peak load, cargo scavenged, came home). Add the hound's damage to CompanionShare ([companions-v1](#companions-v1)). Then play one full loop by hand before building more horse, cart or beast features. Critic: part of the logging batch.
- Evidence: [PlaytestLog.cs](../Assets/_Project/Scripts/Playtest/PlaytestLog.cs) 174-194, 258-260; [TamingResearch_2026-12-05.md](TamingResearch_2026-12-05.md) §4.1.

<a id="companions-10"></a>**companions-10. Co-op guests leave their animals at home** (P3 · effort M · impact low · adjusted · play first)
- Now: a guest's horse is left behind at the portal, a guest's hound stays in their own Haven, and only the host sees a companion's called-out foe. Reviewer: the co-op hound has not been tried between two machines.
- Elsewhere: in Valheim every player's tames and carts exist in the shared world (from knowledge).
- Do: first test the host's hound between two machines. Then let guests bring their own hound (cap one per party if creature counts suffer), and later their horse. Fix the call-out flag when the pose format next changes.
- Evidence: [HorseTravel.cs](../Assets/_Project/Scripts/Horses/HorseTravel.cs) 122-127, [CoopHounds.cs](../Assets/_Project/Scripts/Multiplayer/CoopHounds.cs). Memory notes `safe-haven-taming-research`, `safe-haven-companion-callings`.

<a id="companions-v1"></a>**companions-v1. The hound out-bites every companion style, and nothing measures it** (P2 · effort S · impact medium · added by reviewer · play first)
- Now: you accepted that beasts are "mostly utility", but the grown hound deals about 10 damage a second against 3.3-6.1 for the companion styles. The bite is flat, so it is strongest at tier I and fades later. CompanionShare compares only the companion and you, so the hound's share is invisible.
- Elsewhere: Kingdom Come: Deliverance II's Mutt is a helper who runs off rather than tanking fights ([Sportskeeda](https://sportskeeda.com/esports/using-mutt-kingdom-come-deliverance-2-explained)). Valheim's fighting wolves must be bred and fed for that role (from knowledge).
- Do: add the hound's damage (and Hold openings used) to CompanionShare now. After play, if the hound carries fights, keep the bite's feel but cut its damage and lean on its utility verbs. If damage stays, scale it with raid tier. Critic: part of the logging batch.
- Evidence: [BeastSettings.asset](../Assets/_Project/Resources/BeastSettings.asset) 74, 80-81; `Data/Companions/{Shield,Blade,Fighter,Heavy,Support}.asset`; [Hound.cs](../Assets/_Project/Scripts/Beasts/Hound.cs) 410; [RaidCompanions.cs](../Assets/_Project/Scripts/Raids/RaidCompanions.cs) 147; [TamingResearch_2026-12-05.md](TamingResearch_2026-12-05.md) 219.

#### Remove / merge / simplify

<a id="companions-2"></a>**companions-2. Four different come-home rules, and losses that fill the next raid with recovery chores** (P1 · effort M · impact high · adjusted)
- Now: a companion alive anywhere finds their way home; the hound must be up and within 12 m; the horse must be ridden, near or tied; a cart must be near. Each lost companion, horse and hound raises an urgent rumour, and urgent rumours take the 2 base slots first. Reviewer: it is worse than stated. LostHorse and LostHound are picked before every rescue, so one failed raid with horse and hound can push the next rescue out of the briefing. 26 of 35 rumours are urgent.
- Elsewhere: Ghost of Tsushima's horse runs off and comes back to the whistle ([GamesRadar](https://www.gamesradar.com/your-horse-cant-die-in-ghost-of-tsushima-and-were-eternally-grateful)). Elden Ring's Torrent costs one flask charge to revive ([wiki](https://eldenring.fandom.com/wiki/Torrent)). Kingdom Come: Deliverance II's Mutt runs away rather than dying ([Sportskeeda](https://sportskeeda.com/esports/using-mutt-kingdom-come-deliverance-2-explained)).
- Do: (1) fix now: recovery rumours never take a base slot (their own slot, or all the lost at one site), or at least sort them after rescue and story rumours. (2) Proposal for you: the hound follows the companion rule (alive and up means it finds its way home). The horse keeps its rule, because its bags are the stake. Critic: this is one cause of [whole-7](#whole-7)'s overload.
- Evidence: [RaidCompanions.cs](../Assets/_Project/Scripts/Raids/RaidCompanions.cs) 206, [HoundRules.cs](../Assets/_Project/Scripts/Beasts/HoundRules.cs) 71-75, [FoundBeasts.cs](../Assets/_Project/Scripts/Beasts/FoundBeasts.cs) 191, [HorseTravel.cs](../Assets/_Project/Scripts/Horses/HorseTravel.cs) 161-216, [RaidRumourDefinition.cs](../Assets/_Project/Scripts/Raids/Events/RaidRumourDefinition.cs) 231-239, 306.

<a id="companions-6"></a>**companions-6. Five warning senses overlap, and one creature can be announced twice** (P2 · effort S · impact medium · adjusted · play first)
- Now: the hound growls at every unaware creature within 25 m, the horse's Sentinel snorts within 30 m, the raven marks every creature in 40 m, plus Runa's Tracker, Raven's Mark, Eirik's Watchful and the "Behind you!" bark. The hound and horse keep separate "already warned" lists, so one wolf can bring two lines. Together they remove much of the surprise stealth relies on. Reviewer: the minimap shows one mark, not two. The hound's Track going to the exact spot was in the approved build.
- Elsewhere: RDR2's horse spooks at predators, a body reaction, not a marker (from knowledge). Kingdom Come: Deliverance II's dog is a finder, not a radar ([wiki](https://kingdomcomedeliverance.wiki.gg/wiki/Houndmaster)). Ghost of Tsushima's guiding wind points without marking enemies (from knowledge).
- Do: (1) one shared "already announced" set, so each creature gets one line. (2) Count warnings per raid in the logs before changing who senses what. (3) Ask before changing Track to the rumour's rough ring ("to the ring, then the scent at 40 m").
- Evidence: [Hound.cs](../Assets/_Project/Scripts/Beasts/Hound.cs) 574-595, [HorseSentinel.cs](../Assets/_Project/Scripts/Horses/HorseSentinel.cs) 46-71, [PlayerRaven.cs](../Assets/_Project/Scripts/Beasts/PlayerRaven.cs) 182, 390, 409, [MinimapHud.cs](../Assets/_Project/Scripts/UI/MinimapHud.cs) 853, [BeastSettings.asset](../Assets/_Project/Resources/BeastSettings.asset).

<a id="companions-8"></a>**companions-8. Daily pats and grooms are small chores** (P3 · effort S · impact low · adjusted)
- Now: the hound counts one pat a day (+3), and a horse one groom a day (+8), so the best bond play is to visit every animal every day. Reviewer: mostly not a chore today. The hound has no decay at all; the pat is a bonus. A horse's idle loss is stopped by any of three one-time choices (Paddock, Stablehand, feed trough), which is what light management asks for.
- Elsewhere: RDR2's care loop is heavier ([Fextralife](https://reddeadredemption2.wiki.fextralife.com/Horse+Bonding)). Ghost of Tsushima's horse needs no care ([GamesRadar](https://www.gamesradar.com/your-horse-cant-die-in-ghost-of-tsushima-and-were-eternally-grateful)). Valheim tames never go wild again (from knowledge).
- Do: keep idle loss. Replace the daily pat and groom bonuses with a homecoming greeting: hound and horse meet you at the portal, and one press counts that homecoming's bond. Show on the horse's Care tab what stops the wear. Removing the daily verbs is your call.
- Evidence: [HoundRules.cs](../Assets/_Project/Scripts/Beasts/HoundRules.cs) 49-58, [HorseBondRules.cs](../Assets/_Project/Scripts/Horses/HorseBondRules.cs) 26-28, [HorseSettings.asset](../Assets/_Project/Resources/HorseSettings.asset), [Stablehands.cs](../Assets/_Project/Scripts/Horses/Stablehands.cs). Memory note `safe-haven-taming-research`.

### 3.10 Quests, story and onboarding

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Prologue: The Unquiet Forest | Played | Seven Main quests and four Errands in nine chapters: meadow camp, the forest road, wolves, shelter, camp defence, the old troll, the waystone hold. | 4 | 2 |
| Painted cinematics and replay | Played (opening, The Catch, The Misty Woods). The Heartroot cinematic came after your kill. | Layered painted shots narrated by the portal. Only the opening has your verdict ("too slow", fixed). | 3 | 1 |
| In-game cinematics | Played | Camera shots in the game's own view, such as the troll breaking out of the trees. | 3 | 1 |
| Quest machine (kinds, givers, tracker, waypoints) | Played | 129 quests in five colours: 23 Main, 11 Rescue, 53 Haven, 36 Tale, 6 Errand. | 4 | 3 |
| Story pacing and homecoming holds | Played | Haven, Tale and Errand quests are held for homecomings (2 per return). Main and Rescue never wait. | 3 | 1 |
| Quest deeds and authoring checks | Played (designer side) | Objectives name their target as an asset. QuestAudit and a reachability test catch quests nothing has taught. | 4 | 1 |
| Story graphs, events, scene reactions | Played | Designer-built graphs (Say, Choice, Walk the Party, Play Cinematic) and scene reactions restored on load. | 4 | 1 |
| Rescue spine: The Lost Expedition | Played | Eleven people found one at a time. Each rescue waits for the previous person's core quest. | 4 | 2 |
| Act I main story | Played | The fire, the three stones, the first breach, the Hollow, the Heartroot, The Road North. | 4 | 2 |
| Act II main story | Built, unplayed | The Toll, the Brukam, the man in grey, the Moss Marsh, the room beneath, Sigrid's rescue. | 4 | 2 |
| Act III and the ending | Proposed outline only, not agreed | North to the First Hearth, a marsh guardian, and a new pact. | 1 | 1 |
| Haven world story arcs | Built, unplayed | Twelve regions remembered as residents' Tales, places that change in stages. | 4 | 2 |
| Homecoming layer (card, talk, memories, Tidings) | Partial | A card of up to 8 lines after a raid. Residents mention the raid in passing. | 3 | 2 |
| Journal | Played (no verdict); Messages tab and 12-07 changes unseen | Eight tabs with picture pages, a cinematics shelf and found notes. | 3 | 2 |
| Tutorials: Mechanics pages and the TRY IT card | Partial | A page opens the first time a thing is tried. Keys are ticked as pressed. | 3 | 2 |
| Spoken dialogue and the portal's voice | Played | 805 recorded lines by 13 speakers. The portal whispers the next step and narrates. | 4 | 1 |
| Raids with a reason from home | Played | Haven asks, trader asks, rescue rumours, story sites, as picture cards in the briefing. | 3 | 2 |
| Campaign vs Sandbox | Partial | The current game is the Campaign. Sandbox and post-game Haven come after the ending. | 3 | 1 |
| Quests and story in co-op | Built, unplayed. Reviewer: stories do run in raids followed with the host. | Quests are each player's own. Story graphs don't play for a visitor in the host's Haven. | 2 | 1 |

Reviewer note: hour figures from Hakon's run are not clean measures (probes and cheats write into the same log, and played minutes rewind).

**Keep**
- The quest redesign fixed the opening's pace: the first raid now starts at minute 12.9-25.9, close to the 22-minute target. Keep the rules and QuestCategoryTests.
- Homecomings are the story's stage, with holds against floods, like the Hades hub ([Game Developer](https://gamedeveloper.com/design/how-supergiant-weaves-narrative-rewards-into-i-hades-i-cycle-of-perpetual-death)).
- Rescues are story events and teach through people, as in Spiritfarer ([VideoGamer](https://www.videogamer.com/reviews/spiritfarer-review)).
- Authoring checks no comparable game shows publicly. Keep running QuestAuditTests after every story change.
- A voiced cast and a narrator who is also a character. Darkest Dungeon's narrator is the closest comparison ([TechRaptor](https://techraptor.net/gaming/features/darkest-dungeon-narrator)).
- Bosses are chapter ends with a told payoff.
- Nothing here should be removed. The nearest to cuts are trimming The Catch ([quests-6](#quests-6)) and folding the bronze Errand kind into an asks ledger ([quests-7](#quests-7)).

#### Missing

<a id="quests-5"></a>**quests-5. The Campaign has no ending, and the Sandbox and post-game Haven both wait for one** (P2 · effort L · impact high · confirmed)
- Now: the gold line stops at What Sigrid Knows, whose last word is "Act III opens". Act III is a five-line outline "to agree before writing". Seeds from Acts I-II (the First Hearth, Sigrun, the debt from The Toll, why the stones woke for you) have no payoff.
- Elsewhere: Cult of the Lamb's arc is four bishops and a finale, visible from the start ([wiki](https://cultofthelamb.wiki.gg/wiki/Story)). Hades has a payoff and an epilogue; Darkest Dungeon names its final dungeon from the start (both from knowledge).
- Do: write, without building, a one-page Act III outline and ending for you to approve: about six Main quests, one or two bosses, the pact's terms as your choice, Sigrun's return through the Lost flow. Scope it to existing places (the Moss Marsh's Black Pool as the door). There is no Frost Peaks raid, so decide if that biome is needed. Build only after the middle is tuned ([quests-2](#quests-2)). Critic: one writing task with [progression-6](#progression-6) and [whole-11](#whole-11).
- Evidence: [WhatSigridKnows.asset](../Assets/_Project/Data/Quests/WhatSigridKnows.asset), [Act2Outline_2026-11-21.md](Act2Outline_2026-11-21.md) 30, [QuestAndStoryResearch.md](QuestAndStoryResearch.md) 1407-1413, [BossEncounterResearch_2026-11-17.md](BossEncounterResearch_2026-11-17.md) 24, [TODO.md](TODO.md) 8-12.

<a id="quests-10"></a>**quests-10. No reminder of the story so far when a save is loaded** (P3 · effort M · impact low · confirmed)
- Now: the Campaign runs many hours, and Act II has a man in grey, doors, a room beneath and a debt. Loading a save drops you straight into the Haven with no two-sentence reminder.
- Elsewhere: The Witcher 3 plays a narrated recap on load (from knowledge); reviewer: players found long recaps annoying. Sea of Thieves' Tale Book keeps hints at hand ([wiki](https://seaofthieves.wiki.gg/wiki/Tall_Tales)).
- Do: one "story so far" line in the portal's voice per Main and Rescue quest, shown (optionally spoken) on the loading screen when a save is opened from the menu. Never on a reload after a death. Skippable. The same line heads the journal's Quests tab.
- Evidence: [JournalContent.cs](../Assets/_Project/Scripts/Journal/JournalContent.cs). Memory note `safe-haven-loading-art`.

<a id="quests-v2"></a>**quests-v2. The first raid's own story beats were planned and never placed** (P2 · effort M · impact medium · added by reviewer · play first)
- Now: the redesign gave the first raid three beats: Ingrid cornered by wolves, a figure in old expedition mail that answers to nothing, and the old troll's footfalls far off. None is in the raid; the figure and footfalls live only in Ingrid's homecoming memory.
- Elsewhere: Sea of Thieves puts tale-only clues in the world during a tale ([wiki](https://seaofthieves.wiki.gg/wiki/Tall_Tales)). Valheim's first biome shows its boss through altars and runestones (from knowledge).
- Do: after the first-raid retest ([quests-1](#quests-1)), place the beats on a first Misty Woods visit only, from existing parts: a non-hostile Lost-body figure that turns away into the mist, one distant footfall rumble with a slow shake, and two wolves at Ingrid's clearing that she helps drive off. No HUD marker. Critic: comes after [quests-v1](#quests-v1) and the retest.
- Evidence: [QuestRedesign.md](QuestRedesign.md) 182, [TODO.md](TODO.md) 397, [RescuableTraveler.cs](../Assets/_Project/Scripts/Settlement/RescuableTraveler.cs) 69-70, [CreatureFootfalls.cs](../Assets/_Project/Scripts/AI/CreatureFootfalls.cs), [CinematicShake.cs](../Assets/_Project/Scripts/Cinematics/CinematicShake.cs).

#### Improve

<a id="quests-1"></a>**quests-1. The first raid usually ended in death: retest before changing who spawns** (P1 · effort M · impact high · adjusted)
- Now: in your six fresh starts, four first raids ended in death. One came two minutes after freeing Ingrid, when a crowd took you from 119 to 1 health in under a minute. A new player meets the loss rules before seeing a good raid. Reviewer: every one of these runs predates the 12-03 combat review, which was built to stop crowd deaths (pressure budget, a readable stone burst) but also made tier I harder (1-2 elites). None of it has been played.
- Elsewhere: Sea of Thieves softens its world during the first Tall Tale ([wiki](https://seaofthieves.wiki.gg/wiki/Tall_Tales)). Valheim's Meadows are gentle (from knowledge). Hades "takes the pain out of dying" ([Game Developer](https://gamedeveloper.com/design/how-supergiant-weaves-narrative-rewards-into-i-hades-i-cycle-of-perpetual-death)).
- Do: (1) [quests-v1](#quests-v1). (2) Play one fresh start on the current build and log it. (3) Only if the first raid still usually ends in death, add a first-visit spawn rule (packs of at most 2, each signature creature met alone once). Critic: this is the agreed order: quests-v1, retest, then [whole-1](#whole-1)'s spawn list, before any grace ([raids-2](#raids-2)).
- Evidence: [GameDesignDocument.md](GameDesignDocument.md) §21.4, [QuestRedesign.md](QuestRedesign.md) 182, [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 338-354. Logs `20261125-144615`, `20261125-184424`, `20261127-202056`, `20261129-180301`.

<a id="quests-2"></a>**quests-2. The story's middle stretches to hours: bring back the first-two-hours dive** (P1 · effort M · impact high · adjusted)
- Now: the plan put Bjarne, Tor, the Hollow, the Heartroot and The Road North inside two hours. The clean no-cheat run reached Bjarne at 155 min and Tor at 208, and died twice at the Heartroot by minute 304. Reviewer: the rescue order is Ingrid, Bjarne, Tor, Eirik (4th) ... Runa (9th), Hild, Sigrid (11th). Hakon's log is not clean (probes, rewinding minutes). In the clean run, Bjarne's wait was 74 minutes with no raid at all, spent on home quests; once you raided again, things moved fast. The slowness is home time, your deferred deep dive 2. Six playtests have happened since you deferred it.
- Elsewhere: Hades has a story beat at every return ([Game Developer](https://gamedeveloper.com/design/how-supergiant-weaves-narrative-rewards-into-i-hades-i-cycle-of-perpetual-death)). Spiritfarer runs several arcs at once ([GameSpot](https://www.gamespot.com/reviews/spiritfarer-review-purrrgatory/1900-6417533/)). Stardew runs heart events in parallel ([wiki](https://stardewvalleywiki.com/Friendship)). Cult of the Lamb's followers keep arriving ([wiki](https://cultofthelamb.wiki.gg/wiki/Story)).
- Do: bring deep dive 2 back now, measured only on your own sessions and fresh starts plus the friends' 11-22 CSVs. Split gaps into home time and waits on gate quests before touching your "one person at a time" rule. Ask whether a gate quest may be capped at "built and used once". Critic: one item with [whole-4](#whole-4), [whole-6](#whole-6), [building-9](#building-9), [coop-4](#coop-4) and [coop-6](#coop-6).
- Evidence: [QuestRedesign.md](QuestRedesign.md) 178-219, [RescueOrder.md](RescueOrder.md) 91-112, [WoodcuttersLodge.asset](../Assets/_Project/Data/Quests/WoodcuttersLodge.asset), [Act2Outline_2026-11-21.md](Act2Outline_2026-11-21.md) 29, [QuestTrackerView.cs](../Assets/_Project/Scripts/UI/QuestTrackerView.cs) 333. Logs `20261121-151353`, `20261127-202056`.

<a id="quests-3"></a>**quests-3. People at home say almost nothing about a death** (P3 · effort S · impact medium · adjusted)
- Now: after a death, residents use one of two generic lines. Reviewer: the results screen already names the killer with its portrait and advice, and the journal keeps "Brought down by X". What's missing is only the people at home.
- Elsewhere: Hades characters comment on how you died, by killer and by repeats ([article](https://saschb2b.github.io/game-mechanics/games/hades/death-as-narrative)). Darkest Dungeon's narrator gives a lost hero a eulogy ([TechRaptor](https://techraptor.net/gaming/features/darkest-dungeon-narrator)).
- Do: key the residents' fell lines to the stored killer: about 12-16 lines by creature family, plus a repeat line ("a widow again"). A personal angle, not the advice again. Voice them with set B. Nothing on the HUD.
- Evidence: [HomecomingSettings.asset](../Assets/_Project/Resources/HomecomingSettings.asset) 78-80, [ResidentNpc.cs](../Assets/_Project/Scripts/Settlement/ResidentNpc.cs) 136-156, [BackThroughTheDoor.asset](../Assets/_Project/Data/Quests/BackThroughTheDoor.asset), [JournalRecord.cs](../Assets/_Project/Scripts/Journal/JournalRecord.cs).

<a id="quests-4"></a>**quests-4. The journal's story and teaching pages stop at Act I** (P3 · effort M · impact medium · adjusted)
- Now: 28 Backstory pages, none about the man in grey, Sigrun, the Brukam, the door in the snow or the room beneath. Yrsa, Gunnar, Asa and Hild have no page. 33 Mechanics pages, none for the Keeper's view, oaths, forays and outposts, fields or durability. Reviewer: the Done shelf keeps every finished quest's notes, so there is a record; the gap is lore and summary pages.
- Elsewhere: Valheim's Hugin tips stay in a compendium ([Escapist](https://www.escapistmagazine.com/forced-tutorials-are-a-nuisance-and-valheims-hugin-needs-to-stop-squawking/)). Hades' Codex fills as you meet things (from knowledge).
- Do: data only. Four people pages, 3-4 Act II reveal pages, and Mechanics pages for the Keeper's view, oaths, forays and outposts, and durability, each unlocked by its quest. Paint them in the next LocalSpawn batch. Play the "five tutorials at once" check by hand. Critic: one teaching pass with [building-5](#building-5) (which skips the oath page; choose one).
- Evidence: [JournalSettings.asset](../Assets/_Project/Resources/JournalSettings.asset), [TheKeepersEye.asset](../Assets/_Project/Data/Quests/TheKeepersEye.asset), [GameDesignDocument.md](GameDesignDocument.md) §4.5, [TODO.md](TODO.md) 316-317.

<a id="quests-8"></a>**quests-8. Homecomings carry many messages with no order between them** (P3 · effort S · impact medium · confirmed · play first)
- Now: a return can bring the results screen, the homecoming card, a rescue hand-in, a memory, up to two held quests, big notices, residents' news, Tidings, a trader and a milestone ceremony. Each channel waits politely, but nothing orders them or counts them. The 11-15 quest flood was the same problem in one channel.
- Elsewhere: in Hades, characters with something to say are marked and you choose whom to talk to (from knowledge). The Witcher 3's lesson: key points in focused moments ([Game Developer](https://www.gamedeveloper.com/marketing/10-key-takeaways-from-the-quest-design-of-cyberpunk-2077-and-the-witcher-3)).
- Do: first, a playtest row that counts notices, cards and new quests per homecoming. If a return typically carries more than about five, add one order: story first, then people, then goods, with Tidings and traders saved for a quiet return. Critic: [coop-3](#coop-3) proposes a different order; choose one. Fix [coop-v1](#coop-v1)'s timer first.
- Evidence: [Homecoming.cs](../Assets/_Project/Scripts/Settlement/Homecoming.cs) 13, 91-165; [BigNotice.cs](../Assets/_Project/Scripts/UI/BigNotice.cs) 6-14; [HavenTidingsDirector.cs](../Assets/_Project/Scripts/Settlement/HavenTidingsDirector.cs); [StoryPacingSettings.asset](../Assets/_Project/Resources/StoryPacingSettings.asset).

<a id="quests-9"></a>**quests-9. The portal's voice stops at the door** (P3 · effort M · impact medium · adjusted)
- Now: at home the portal speaks for every open quest. On a raid, stage changes, an exit lit and overtime are text in the feed. Reviewer: rescues and fallen lines are already voiced, and raid stories followed with the host run as usual. So this is a taste question for you.
- Elsewhere: Darkest Dungeon's narrator comments during expeditions ([TechRaptor](https://techraptor.net/gaming/features/darkest-dungeon-narrator)). Sea of Thieves' tale journals live inside the run ([wiki](https://seaofthieves.wiki.gg/wiki/Tall_Tales)).
- Do: as an open question, 10-15 portal lines "through the stones" for arrival after the first visit, each danger stage, an exit lit and overtime. At most once a raid each, never over dialogue, with an Options > Audio toggle.
- Evidence: [HomePortal.cs](../Assets/_Project/Scripts/Settlement/HomePortal.cs) 23-32, 456; [CompanionBarks.cs](../Assets/_Project/Scripts/Companions/CompanionBarks.cs); [VoiceBank.asset](../Assets/_Project/Resources/VoiceBank.asset).

<a id="quests-11"></a>**quests-11. In co-op, friends at the host's Haven don't see the home story** (P3 · effort L · impact medium · adjusted · play first)
- Now: story graphs don't play for a visitor in the host's Haven, and the first-visit cinematic is skipped in co-op. Reviewer: the gap is narrower than stated. Raid stories followed with the host run as usual, and a visitor's quests, rescues and bosses count in their own Haven. Only home-scene story moments and the first-visit cinematic are skipped.
- Elsewhere: Sea of Thieves crews vote to start a tale together ([wiki](https://seaofthieves.wiki.gg/wiki/Tall_Tales)). Valheim bosses are shared world progress (from knowledge).
- Do: after a two-machine test, let guests watch the host's home story moments as spectators (subtitles and voice, no choices), and offer the first-visit cinematic to each player who hasn't seen it. Keep quests per player.
- Evidence: [StoryScript.cs](../Assets/_Project/Scripts/Story/StoryScript.cs) 19-21, 222; [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 349. Memory note `safe-haven-coop`.

<a id="quests-v1"></a>**quests-v1. A first-raid death leaves the gold quest waiting** (P1 · effort S · impact high · added by reviewer)
- Now: Into the Misty Woods finishes only on an extraction. The redesign you approved says it "counts when the player returns, extracted or not". In the 11-27 run the story waited 18 minutes through three deaths. In two other fresh starts, the session ended at or just after the first-raid death with the gold quest still open.
- Elsewhere: in Hades, dying returns you to the hub where the story moves on ([Game Developer](https://gamedeveloper.com/design/how-supergiant-weaves-narrative-rewards-into-i-hades-i-cycle-of-perpetual-death)). Sea of Thieves tales have checkpoints ([wiki](https://seaofthieves.wiki.gg/wiki/Tall_Tales)).
- Do: data only. Set mustExtract to 0 on the quest's objective, and change its text to "come back through the portal". Death still takes the bag, but the story moves on. Run QuestAuditTests and HomeStoryTests. Confirm with you, since the text now promises an extraction. Critic: do this first in the first-raid group.
- Evidence: [ThroughThePortal.asset](../Assets/_Project/Data/Quests/ThroughThePortal.asset) 16-19, 68-77; [QuestRedesign.md](QuestRedesign.md) 182; [BackThroughTheDoor.asset](../Assets/_Project/Data/Quests/BackThroughTheDoor.asset); [HomeStoryTests.cs](../Assets/_Project/Scripts/Editor/Tests/HomeStoryTests.cs) 77.

<a id="quests-v3"></a>**quests-v3. The old troll was decided "fought or paid"; the Brukam can only be fought** (P3 · effort M · impact medium · added by reviewer)
- Now: decision 11 (11-15) made the old troll "fought or paid" (a Hearth Ember and Life Orbs). The game merged the troll into the Brukam, and Nobody Crosses asks only to bring him down. Its text says "Nobody crosses without paying him", with no way to pay. Ordinary Troll Valley bridges offer pay, riddle, fight or ford.
- Elsewhere: in The Witcher 3 many encounters can be settled by talk, payment or a fight (from knowledge).
- Do: if paid, use the existing bridge toll event at the Brukam's bridge. Both the defeat and the payment raise one Story Event that the quest counts. Paying skips the boss's loot and module, so fighting still pays best. Critic: the toll was approved in [BossEncounterResearch_2026-11-17.md](BossEncounterResearch_2026-11-17.md) lines 143 and 240, so confirm in one line and build with [enemies-1](#enemies-1).
- Evidence: [QuestAndStoryResearch.md](QuestAndStoryResearch.md) 21, 35, 1398; [Act2Outline_2026-11-21.md](Act2Outline_2026-11-21.md) 50; [NobodyCrosses.asset](../Assets/_Project/Data/Quests/NobodyCrosses.asset) 17, 63; [RaidBridgeToll.cs](../Assets/_Project/Scripts/Raids/Map/RaidBridgeToll.cs) 1-7; [GameDesignDocument.md](GameDesignDocument.md) §4.4.

#### Remove / merge / simplify

<a id="quests-6"></a>**quests-6. The opening tells the same story twice: The Catch, then the portal's first talk** (P2 · effort S · impact medium · confirmed · play first)
- Now: the first 25 minutes hold about 4.2 minutes of painted narration. The portal's first talk at home repeats The Catch ("I caught you. I could only catch one."). You found the opening "too slow" and it was cut by 40%; The Catch was never trimmed (9 shots), and its "drop shots 2 and 7" item is open. Reviewer: The Catch has played in all six fresh starts with no verdict, so ask directly.
- Elsewhere: CD Projekt's quest lessons: cut repeated summaries ([Game Developer](https://www.gamedeveloper.com/marketing/10-key-takeaways-from-the-quest-design-of-cyberpunk-2077-and-the-witcher-3)).
- Do: drop shots 2 and 7 (to about 1:10), and cut the portal's first talk to what is new (the hearth, the fire, the seven still out there), so the first thing at home is a task. Keep The Misty Woods. Fix the "plays again after a reload" item in the same trim.
- Evidence: [TheCatch.asset](../Assets/_Project/Data/Cinematics/TheCatch.asset), [TODO.md](TODO.md) 360-363, [GameDesignDocument.md](GameDesignDocument.md) 161. Memory note `safe-haven-backstory-cinematic`.

<a id="quests-7"></a>**quests-7. Small asks live in five places, while the bronze Errand kind is nearly empty** (P3 · effort M · impact medium · adjusted)
- Now: "what can I do" is spread over the tracker and journal, Haven asks (briefing and talk), trader asks, land tasks, tracked recipes and rumours. The bronze Errand kind has 6 quests, 4 in the prologue. Reviewer: the ledger was approved in principle on the Notice Board ("The Haven's Works"), which today is only a gate with no list.
- Elsewhere: Hades II's Fated List gathers small goals in one place ([wiki](https://hades.fandom.com/wiki/Fated_List_of_Minor_Prophecies/Hades_II)). Stardew's bundles are one checklist ([wiki](https://stardewvalleywiki.com/Bundles)). Cult of the Lamb's follower quests come in one stream ([TechRaptor](https://techraptor.net/gaming/guides/cult-of-lamb-quest-guide)).
- Do: build the read-only ledger on the Notice Board (standing Haven asks, trader asks, land tasks and wishes, each with who, what and where). Mirror it as a bronze shelf in the journal's Quests tab. Nothing on the HUD. Critic: this is the home side of [whole-7](#whole-7)'s overload.
- Evidence: [JournalContent.cs](../Assets/_Project/Scripts/Journal/JournalContent.cs) 131-184, [HavenRequestBoard.cs](../Assets/_Project/Scripts/Settlement/HavenRequestBoard.cs), [GameDesignDocument.md](GameDesignDocument.md) §17.1.

### 3.11 Progression and the power curve

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Skills by doing (14 skills, levels 1-50) | Played | Skills level from practice, with small stat steps and beginner penalties below 10. | 3 | 3 |
| Milestone perks and perk techniques | Played | Every 10 levels a choice of two perks. Ranks 20 and 40 include a technique. Free re-pick at the portal. 139 perks, most of them stats. | 2 | 3 |
| Sneaking ladder (a new verb at every rank) | Built, unplayed | Mistborn at 10 for everyone, then forks between two verbs. The template the other skills wait on. | 4 | 2 |
| Insight | Played | Experience you put into any skill. You spent about 2,500, mostly to reach Mistborn. | 2 | 2 |
| Learning boosts (lessons, orders, mentors, Rested, watching) | Built, unplayed (most boosts are shown in the skills window) | Each trade's resident teaches one lesson between raids. Mentor buildings add 5% a tier. | 2 | 2 |
| Better makes and skill-gated specials | Built, unplayed. Reviewer: the 14 level-30 recipes are 9 troll pieces plus the 5-piece Veilwalker set. | Crafting skill rolls Fine or Masterwork. Top recipes need crafting skill 30. | 2 | 2 |
| No attributes; stats with stacking caps | Built, unplayed | 59 readable stats, bounded: a stacked kit reaches x1.5 toughness and x1.35 damage. | 3 | 2 |
| Gear score and raid tiers I-V | Partial: only tiers I-II played. The tier V row is a cheat run. | Gear score is a readout with no hidden penalty. Each tier is tuned to its entry kit. | 4 | 2 |
| Empowering and Inscriptions | Built, unplayed | Essence raises a piece +1 to +3. 49 enchantments, each counted once. | 3 | 3 |
| Abilities (typed bar, techniques, powers, ultimates, altar ranks) | Partial. Raid lore never gives duplicates. | Techniques from wielding copper or better. Powers from quests. Four lore ultimates as rare finds. | 4 | 4 |
| Base unlock chain | Played | Tiers mean one thing everywhere. Locked recipes stay visible with what they need. | 4 | 2 |
| Portal tiers as the spine | Partial | Ward levels open raid tiers. Hallowed opens tier V after two bosses. | 3 | 2 |
| Renown and Haven ranks | Played | Renown climbs from Overgrown Camp to Haven (300). Each rank widens the ward. | 2 | 1 |
| Haven milestones, portal looks, Chronicle | Built, unplayed | Ceremonies sized to the effort, a Now-open card, a saved Chronicle. | 3 | 1 |
| Haven oaths | Built, unplayed | One of two oaths per rank, sworn for good, each a building with a verb. | 4 | 2 |
| Omens and raid runes | Built, unplayed | Opt-in difficulty for richer caches. Nothing records how hard a run was. | 2 | 2 |
| Total-level titles | Built, unplayed | The sum of skill levels gives a title, shown only in the skills window. | 1 | 1 |
| Campaign vs Sandbox, post-game | Designed only | Post-game Haven and Sandbox wait for the Campaign's ending. | 1 | 1 |

Reviewer notes: the 11-27 log mixes agent probes and your cheat session 19, so it is not a clean 10-hour run. Since 12-07 the skill windows are "Skill Levels" (N) and "Skill Book" (K).

**Keep**
- Nothing earned is ever taken away: only the raid's extra half of XP is at risk. Valheim takes about 5% of every skill on death.
- Tiers mean one thing everywhere, and locked recipes stay visible.
- The power curve is held by data and tests (PowerCurveTests), with no hidden under-gear penalty.
- The Haven's growth has ceremony and a record.
- Reversible build choices (free perk re-picks) beside irreversible identity choices (oaths).
- Sneaking's ladder is a ready template: a new verb at every rank.
- Insight lets you steer, while practice stays in the lead.
- Nothing here should be removed; the problems are pace, gates, naming and the missing top of the curve.

#### Missing

<a id="progression-6"></a>**progression-6. Decide where Act III's last beat sits on the power ladder** (P2 · effort M · impact high · adjusted)
- Now: no ending is written, so nothing says where the story stops on the ladder. Tier V raids, the Hallowed portal, Trollstone gear, skill ranks 40-50 and three-omen raids exist, but none is framed as "the end" or "after it". At the planned pace one skill reaches 50 in about 33 hours, so ranks 40-50 will not be seen in a campaign. Reviewer: the data already treats tier V as long-term mastery. This is a design question, not missing code.
- Elsewhere: Cult of the Lamb's post-game opens a mastery layer ([wiki](https://cult-of-the-lamb.fandom.com/wiki/Temple)). In Hades the story ending comes partway up the ladder (from knowledge).
- Do: ask, together with Q7, where Act III should end (at the Hallowed portal and second great boss, with tier V as post-game, or earlier). Write the answer into the GDD and Campaign audit. Build nothing until the Act III outline exists. Critic: one writing task with [quests-5](#quests-5) and [whole-11](#whole-11).
- Evidence: [TODO.md](TODO.md) 8-11, [SettlementSettings.asset](../Assets/_Project/Resources/SettlementSettings.asset), [Skills.md](Skills.md) pace table, [SystemDesignReview_2026-11-17.md](SystemDesignReview_2026-11-17.md) K16, Q7. Memory note `safe-haven-campaign-sandbox`.

<a id="progression-8"></a>**progression-8. The Chronicle records the Haven's firsts but none of yours** (P3 · effort S · impact low · adjusted)
- Now: a skill reaching 50, a new title, the first extraction at each tier and an ultimate learned leave only a passing banner. Titles show only in the skills window. Reviewer: the Chronicle is the Haven's record (the host's in co-op), so a guest's firsts would land in someone else's Haven.
- Elsewhere: Old School RuneScape's skill cape at 99 is a lasting public record. Hades keeps records per weapon and Heat (both from knowledge).
- Do: record your firsts (skill 30 and 50, a new title, first extraction at tiers II-V, an ultimate) in your own journal. Announce a new title through the existing level banner. Mark the Haven Chronicle only for Haven-wide firsts. Critic: needs the RaidRecord tier field, built once with [progression-v1](#progression-v1).
- Evidence: [HavenMilestones.cs](../Assets/_Project/Scripts/Settlement/HavenMilestones.cs) 61, [LevelingSettings.cs](../Assets/_Project/Scripts/Progression/LevelingSettings.cs) 201, [SkillsWindow.cs](../Assets/_Project/Scripts/UI/SkillsWindow.cs) 521.

<a id="progression-v1"></a>**progression-v1. The first-extraction reward at each raid tier, approved on 11-02, was never built** (P2 · effort S · impact medium · added by reviewer)
- Now: extracting from a new tier (II-V) for the first time passes without notice or reward. The game doesn't even remember which tiers you extracted from: the raid record has no tier. The upgrade hints from the same approved list were built.
- Elsewhere: Hades' Pact bounties pay once per weapon and Heat level ([RPG Site](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)). Each Valheim boss pays a one-time trophy (from knowledge).
- Do: add the raid's tier, runes and omens to RaidRecord. On the first extraction at tiers II-V, pay one fixed reward per tier (for example the tier's ore, an inscription or a trophy for the Haven) and mark a Minor milestone. Confirm the reward list with you. Critic: build the RaidRecord field once, with the logging batch; it also serves [progression-7](#progression-7) and [progression-8](#progression-8).
- Evidence: [JournalRecord.cs](../Assets/_Project/Scripts/Journal/JournalRecord.cs) 42-51, [JournalNotices.cs](../Assets/_Project/Scripts/Journal/JournalNotices.cs) 184-192, [PlaytestSettings.cs](../Assets/_Project/Scripts/Playtest/PlaytestSettings.cs) 23, [Homecoming.cs](../Assets/_Project/Scripts/Settlement/Homecoming.cs). Memory note `safe-haven-gear-tiers`.

#### Improve

<a id="progression-1"></a>**progression-1. Skill ranks 10, 30 and 50 still pay only in numbers** (P1 · effort L · impact high · adjusted)
- Now: most skills' rank perks are stats like +8 Max Stamina; on 12-01 you called them "boring increases in numbers". Only Sneaking gives a new verb at every rank. Reviewer: ranks 20 and 40 already have a technique in every skill, so 10, 30 and 50 are the pure-number ones. The work waits on your own text (your rule: "build from THEIR text"); your last edits were Melee 10 and 20 on 12-01. In your run, Melee reached 31 and most skills 18 or less, so rank 10 matters most.
- Elsewhere: Dragonwilds' Mining 20 lets you break Crumbled Walls ([esports.gg](https://esports.gg/guides/runescape-dragonwilds/all-skills-and-unlocks-in-runescape-dragonwilds/)). Old School RuneScape levels are doors ([wiki](https://oldschool.runescape.wiki/w/Skills)). Valheim's skills are pure numbers (from knowledge). Enshrouded gives skill points into a tree ([allthings.how](https://allthings.how/enshrouded-1-0-max-level/)).
- Do: make this your first open question, not an agent build. Bring back the picks page and suggest finishing each skill's rank 10 card first. Offer to build Melee 10 and 20 from your text once you mark them "keep", using the Sneaking route. Don't draft cards from the rejected 12-01 list. Play Sneaking's ladder next session as proof of the template.
- Evidence: [SkillRewardsResearch_2026-12-01.md](SkillRewardsResearch_2026-12-01.md) §1, `Data/Proficiencies/Perks`, [GameDesignDocument.md](GameDesignDocument.md) §5.4, picks page artifact. Memory note `safe-haven-skills`.

<a id="progression-2"></a>**progression-2. The tier V specials' level-30 crafting gate is above any measured pace** (P2 · effort S · impact high · adjusted)
- Now: 14 recipes need your own Weaponcrafting or Armorcrafting 30, and the best feast and draught need 25. Station orders check your level too, so a resident can't make them for you. In your run the crafts stood at 2-11. Reviewer: the gate is your own pick (11-07 list), so only the level can be tuned. Lessons and orders make it slower but not 190 pieces. Tier V is far away (no real run has reached tier III), so priority 1 is too high for now.
- Elsewhere: V Rising unlocks recipes from bosses and workbenches, with no crafting skill gate ([Dot Esports](https://dotesports.com/general/news/how-to-unlock-crafting-recipes-in-v-rising)). Valheim gates by workbench level; Old School RuneScape's smithing grind is what you don't want (both from knowledge).
- Do: tune the level from data. Read measured crafting XP per hour (with lessons and orders) and set the gate to the level a crafting player reaches when Trollstone ore comes in (likely 20). Or count your own repairs, empowering and station upgrades as crafting practice. Ask you before changing it. Data only.
- Evidence: `Data/Crafting/Recipes/Trollstone*.asset`, [RecipeDefinition.cs](../Assets/_Project/Scripts/Crafting/RecipeDefinition.cs) 83-92, [CraftingSkillTests.cs](../Assets/_Project/Scripts/Editor/Tests/CraftingSkillTests.cs) 139-144, [LevelingSettings.asset](../Assets/_Project/Resources/LevelingSettings.asset), [Skills.md](Skills.md).

<a id="progression-3"></a>**progression-3. The XP fall-off ignores what the portal lets you reach, and the skills window never shows it** (P2 · effort S · impact medium · adjusted)
- Now: XP drops to 60% one tier below a skill's band and 25% two below. The band follows the skill level, not what you can reach. Reviewer: mentor and other XP bonuses are already shown; only the fall-off and the held raid half are hidden. The measured harm comes from the mixed 11-27 log. The clean 11-21 run shows no harm (Melee 20 at 256 min, tier II at 268). Residents use the same rule.
- Elsewhere: Darkest Dungeon states its level-mismatch rule openly ([wiki](https://darkestdungeon.wiki.gg/wiki/Expedition)). Old School RuneScape and Valheim don't shrink XP against weak content (from knowledge).
- Do: step 1 (safe now): show the rate on the skill's detail ("Tier I woods teach Melee at 25%. Tier II opens with Ward I", plus "x1.5 kept when you extract"). Step 2, only if a clean run shows a skill more than a band ahead of the portal: count the fall-off against the highest tier the ward holds open, for the player only. Add a test.
- Evidence: [LevelingSettings.cs](../Assets/_Project/Scripts/Progression/LevelingSettings.cs) 272, 312-317; [ExperienceTracker.cs](../Assets/_Project/Scripts/Progression/ExperienceTracker.cs) 70; [SkillsWindow.cs](../Assets/_Project/Scripts/UI/SkillsWindow.cs) 556-576.

<a id="progression-7"></a>**progression-7. Omens are Hades' Heat without the ladder** (P3 · effort M · impact medium · confirmed · play first)
- Now: you can take on omens, a Norns' fate or difficulty runes for richer caches, but nothing records the hardest run extracted, and a new best pays nothing. RaidRecord doesn't even store the tier. The same idea was raised as R15 "Pact marks", with Q7 unanswered.
- Elsewhere: Hades' Pact pays bounties per weapon and Heat level ([RPG Site](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards)).
- Do: ask Q7 again after a tier III-IV playtest. If yes, first the RaidRecord tier and modifiers ([progression-v1](#progression-v1)), then one-time bounties for 1, 2 and 3 omens per raid and tier.
- Evidence: [RaidOmens.cs](../Assets/_Project/Scripts/Raids/RaidOmens.cs) 4-8, [RaidPlan.cs](../Assets/_Project/Scripts/Raids/RaidPlan.cs) 218-235, [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) §15.

<a id="progression-9"></a>**progression-9. The Haven's newer powers sit outside the power-curve tests** (P3 · effort S · impact medium · confirmed)
- Now: oaths and sagas add +15% damage against whole creature families, +15% crit damage, +5% resistance, +15 health, a once-a-raid death save and an untouchable shade, plus callings and drilled residents. PowerCurveTests don't see them. Reviewer: impact is lower than stated, since each oath is one of a pair and no player has sworn a Village or Haven oath.
- Elsewhere: V Rising sums what counts into one gear level per boss ([Gamer Guides](https://www.gamerguides.com/v-rising/guide/bosses)).
- Do: a non-failing "sworn Haven" line in the tier ladder window and PowerCurveTests, Editor only, after the first real tier III session ([progression-v3](#progression-v3)). Report, don't clamp (your 11-23 rule).
- Evidence: `Data/Settlement/Oaths/Sagas/*.asset`, [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) "Haven oaths", [RaidTierEditor.cs](../Assets/_Project/Scripts/Editor/Raids/RaidTierEditor.cs), [PowerCurveTests.cs](../Assets/_Project/Scripts/Editor/Tests/PowerCurveTests.cs). Memory note `safe-haven-player-stats`.

<a id="progression-v2"></a>**progression-v2. The skill pace is still "worked out, not measured"** (P2 · effort S · impact medium · added by reviewer)
- Now: Skills.md plans level 10 at about 1.5 h and 20 at about 4.5 h for every skill. In the only clean long run, Melee is on plan, but Woodcutting reached 10 at 202 min (half pace), Mining only 5 at 151, and the crafts 3 at 246-293 min. The curve and the specials' gates rest on an assumption that holds only for Melee.
- Elsewhere: Old School RuneScape publishes a fixed XP per action and rate per skill (from knowledge). Dragonwilds places each skill's unlocks at its own levels ([esports.gg](https://esports.gg/guides/runescape-dragonwilds/all-skills-and-unlocks-in-runescape-dragonwilds/)).
- Do: run Systems Editor > Skills over your clean sessions only (filter probe and cheat sessions). Write the measured table beside the plan in Skills.md, then tune each skill separately through its work multipliers or lessons, not the shared curve. Keep "crafting XP only from your own work". This also sets the numbers for [progression-2](#progression-2) and [progression-3](#progression-3).
- Evidence: [Skills.md](Skills.md) 95-112, 277; [SkillsPage.cs](../Assets/_Project/Scripts/Editor/Systems/SkillsPage.cs) 69; [ProgressionTests.cs](../Assets/_Project/Scripts/Editor/Tests/ProgressionTests.cs) 356. Logs `20261121-151353`, `20261127-202056`.

<a id="progression-v3"></a>**progression-v3. No real run has reached tier III: play the upper curve once before building more of it** (P1 · effort S · impact high · added by reviewer · play first)
- Now: tiers III-V, Village and Haven oaths, skill ranks above 30, omens at tier IV, the Trollstone and Veilwalker kits and the tier V raids are known only from arithmetic and short probes. The longest clean run ended at tier II and Hamlet. Several findings would add or retune systems at a level nobody has played.
- Elsewhere: Valheim tuned each biome from players' runs before adding the next (from knowledge).
- Do: ask for one focused tier III session. From a copy of Hakon's save: raise Ward II, run tier III twice, and swear the Village oath. Agents may prepare the save path and a checklist, but never sh_save the real file. Until then hold [progression-6](#progression-6), [-7](#progression-7), [-9](#progression-9) and the rank 40 and 50 cards. Critic: one item with [combat-1](#combat-1) and [whole-5](#whole-5) (overgeared play).
- Evidence: RaidTier rows in the playtest logs; memory notes `safe-haven-gear-tiers`, `safe-haven-hakon-save-audit`.

#### Remove / merge / simplify

<a id="progression-5"></a>**progression-5. "Technique" means both a perk tag and a bar slot** (P3 · effort S · impact medium · adjusted)
- Now: a rank 20 or 40 perk is tagged TECHNIQUE and pops a "Technique" banner, while the bar's weapon skills are also "Techniques". "Rank" also means four things (Haven, worker, ability and bond rank). Reviewer: the K/N window clash was fixed on 12-07, and "Animal Handling" is a deliberate name. The perk/bar clash is the one that remains.
- Elsewhere: Enshrouded keeps two ladders under two clear names ([allthings.how](https://allthings.how/enshrouded-1-0-max-level/)). Hades gives each system its own noun (from knowledge).
- Do: text only: give the perk tag and its first-use banner a word that is not "Technique" (for example "NEW MOVE"), ids unchanged. Fold into the next UI pass.
- Evidence: [SkillsWindow.cs](../Assets/_Project/Scripts/UI/SkillsWindow.cs) 301, [ExperienceHud.cs](../Assets/_Project/Scripts/UI/ExperienceHud.cs) 266-271, [SkillGroups.cs](../Assets/_Project/Scripts/UI/SkillGroups.cs) 86, [SkillWindow.cs](../Assets/_Project/Scripts/UI/SkillWindow.cs) 533-537, [GameDesignDocument.md](GameDesignDocument.md) §16.3.

### 3.12 Co-op, UX flow, onboarding and options

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Co-op session, invites and joining | Played | One player hosts (a friends-only Steam lobby, or IP without Steam), up to 4 players. Friends are invited from the in-game Friends page or Steam. The main menu shows an invite banner. | 3 | 2 |
| Visiting a friend's Haven | Played. Reviewer: the host gets a feed line for each ask, not only an Escape menu entry. | Your own character walks in the host's Haven. Saved objects sync both ways. Building and stash use need the host's yes; crafting at the host's stations is allowed by default since 11-29. | 4 | 3 |
| Raids together | Played once (the 11-29 co-op evening). The fixes from that evening (follow popup, +50% within 40 m, guest crafting) are built and unplayed. | Guests follow the host's raid with the same seed. The host runs the creatures. Loot is personal. Players go down, are helped up, crawl and spectate. Late joiners still get the invite. | 4 | 2 |
| Quests, horses and hounds in co-op | Built, unplayed | Each player keeps their own quests. A fixed table decides which objective types count in a friend's Haven. Horses follow "whoever holds it runs it". | 3 | 3 |
| Window and menu framework (Escape menu, windows, wheels) | Played | About 30 windows, each with its own key. Full-screen windows blur the world. The Escape menu holds Journal, Report, Unstuck, co-op, saves, options and quit. | 4 | 3 |
| H window (Haven overview) | Partial | Seven tabs: Overview (rank ladder, gauges, What next), Stores, Buildings, People, Lands, Raids (what the base does for raids) and Chronicle. | 4 | 3 |
| Journal (J) | Partial | Eight tabs: Quests, Backstory, Creatures, Mechanics (33 tutorial pages with paintings), Modules, Raids (the last 60), The Lost and Messages. Keys in the text follow rebinds. | 4 | 2 |
| Tutorials and onboarding (prologue and TRY IT card) | Partial. You played the prologue in several runs (11-15 to 11-21). The TRY IT card and the "What You Can Lose" lesson are built and unplayed. | A solo prologue (the meadow morning, then about 16 minutes of quests). Pages open on first use and teach on a card that ticks off each key press. Loss rules are taught before the first raid. | 4 | 2 |
| Map and navigation | Partial | Minimap with rim pins, a world map with switchable layers, pins with notes, the quest edge arrow, the raid exit arrow and lookouts that reveal land. | 4 | 2 |
| Messages, notices and toasts | Not stated. Reviewer: the quest toast and the big notice hold their time while a window is open; the homecoming card only hides, so it can expire unseen. | A message feed and history, the quest toast, the big notice, the homecoming card, the tutorial card and milestone ceremonies. | 3 | 3 |
| Raid planner and results | Played | Briefing, kit with gear score against the tier, a Ready page and "Pack as last time". The results scene shows the haul (kept before lost), fact rows, the route map and "Closer to" goals. | 4 | 3 |
| Options (Gameplay, Graphics, Audio, Controls, Accessibility) | Played | Kept per machine and edited as a draft with Save or Discard. Every action can be rebound. HUD density; Quick Loot and Enemy Card are off by default. | 4 | 2 |
| Accessibility and difficulty assists | Built, unplayed | 17 options (UI scale, shake, flashes, captions with direction, rarity letters, Colour Vision, High-Contrast Warnings, Fog Amount and more). Three assists: Damage Taken (with Grows With Falls), Raid Length and longer Parry and Dodge timing. | 4 | 2 |
| Controller support | Built, unplayed (only a virtual pad in the Editor) | Full pad layout with tap and hold, quickbar, action and window wheels, a virtual mouse in windows (PadCursor), building with the sticks, twin-stick aim, rumble and device glyphs. | 4 | 2 |
| Camera styles | Played | Top-down is the main camera. V switches to an over-the-shoulder action camera. Options can fix a style per situation. Inside the ward, V does Quick Stack instead. | 3 | 2 |
| Saving and loading | Played | Named slots with pictures, Continue, F5/F6, rename and delete. Atomic writes with a .bak. Autosaves when a raid sets out, at its end, once home and after arriving with a cart or horse. | 4 | 1 |
| Pause | Played | In single-player, Escape, cinematics, F8 and F1 freeze time. Bags, maps and stations never pause. While hosting nothing freezes. | 2 | 1 |
| Cheat menu (F1) and playtest tooling | Played | Five tabs, every use logged as a Cheat row, on in release builds for playtests. F8 sends a report with a screenshot, "Send my reports" zips the logs, and Perf and Machine rows are written. | 3 | 1 |
| Start menu and new game | Partial | A living painted backdrop, Continue, Load, New Game (sex, name, looks and Death Rules), Options, Cinematics and Quit, the invite banner, the alpha notice and the update card. | 3 | 1 |

Reviewer notes: New Game is not "looks and name only". The character screen has a Death Rules choice (Gentle, Normal, Harsh), which can be changed later in Options › Gameplay.

**Keep**
- Raid saves work like a transaction. A crash on a raid means the raid never happened, and the next load says so. Valheim and Enshrouded save on a timer and can roll back or duplicate on a crash (from knowledge).
- Co-op that new systems get almost for free: what is saved is shared, what moves has one runner, and Haven decisions run where the Haven is kept, backed by wire fingerprints and round-trip tests. Personal loot, going down and being helped up, late join, pings and in-game invites sit on top. This is fuller than most survival-craft games ship at 1.0.
- Broad accessibility, with assists that never touch what a raid costs, and every assist logged. Every key named in text follows rebinds and the pad's glyphs.
- Learning by doing: the TRY IT card ticks off real key presses, and "What You Can Lose" comes before the first raid (GDD §18.6). Critics say Hades II has "very little onboarding" ([Digital Trends](https://digitaltrends.com/gaming/hades-2-one-change-i-want)), and players call Valheim's Hugin nagging ([The Escapist](https://www.escapistmagazine.com/forced-tutorials-are-a-nuisance-and-valheims-hugin-needs-to-stop-squawking/)).
- A HUD that gets out of the way: Full, Contextual (default) or Minimal, with extras off by default. This fits your "less is more" rule.
- Playtest plumbing that real players can use: F8 reports, one-click "Send my reports", and Perf, Machine, Cheat and Assist rows.
- Nothing in this group needs to go. The proposals below are a rename and one merge of session logs. (A proposal to move V's Quick Stack job was dropped: you chose it.)

#### Missing

<a id="coop-1"></a>**coop-1. Autosave while at home** (P1 · effort S · impact high · confirmed)
- Now: nothing is saved between coming home and the next raid unless you press F5 or use Save in the menu. A home stretch is 15-25 minutes, and home is 58-72% of play. A crash, a GPU freeze or a power cut loses all building, crafting, planting and Keeper's view work since the last raid. In co-op, a host crash also loses what guests built. Reviewer: a real gap; GDD §20.6 asks for "Autosave in Safe Haven after major actions". The 58-72% comes from the playtest-logs memory note, not from the review cited.
- Elsewhere: Valheim, since patch 0.210.6 (2022), saves after you sleep or every 30 minutes and keeps backups ([GamingOnLinux](https://www.gamingonlinux.com/2022/08/valheim-gets-patched-to-prevent-the-world-resetting/page=1/)); the older 20-minute timer ([Gamewatcher](https://www.gamewatcher.com/valheim-update-0-145-6-patch-notes)) is out of date. Baldur's Gate 3 autosaves at area changes, and Diablo IV saves on the server all the time (both from knowledge).
- Do: write the current slot (atomic, with .bak, as the raid autosaves do) at dawn, after a building is placed or finished, and every 10-15 minutes at home as a fallback. Skip it during a raid, a window, dialogue, a fight or build placement. One quiet "Saved" feed line, no HUD icon. Rotating autosave files are a later step (M). Critic: top move 3, built together with [coop-v2](#coop-v2).
- Evidence: [SaveGameService.cs](../Assets/_Project/Scripts/Save/SaveGameService.cs) 165, 194, 213, 235; [PlayerTransport.cs](../Assets/_Project/Scripts/Transport/PlayerTransport.cs) 400; [HorseTravel.cs](../Assets/_Project/Scripts/Horses/HorseTravel.cs) 370; [GameDesignDocument.md](GameDesignDocument.md) §20.6; [AlphaDisclaimer.cs](../Assets/_Project/Scripts/UI/AlphaDisclaimer.cs). Memory notes `safe-haven-playtest-logs`, `safe-haven-memory-freeze`.

<a id="coop-v2"></a>**coop-v2. Closing the window at home quits without saving or asking** (P1 · effort S · impact high · added by reviewer)
- Now: the Escape menu's Quit offers "Save and Quit to Main Menu". But closing the game window (X, Alt+F4, Steam's quit) at home exits with no save and no question. The quit hook exists only on raids, where it ends the raid as a fall and saves. The Escape menu has no "Save and Quit to Desktop", only "Quit to Desktop without saving". With [coop-1](#coop-1), this is the most likely way a tester loses an evening of building.
- Elsewhere: Valheim's sleep-and-30-minute saves with backups mean a hard close loses little ([GamingOnLinux](https://www.gamingonlinux.com/2022/08/valheim-gets-patched-to-prevent-the-world-resetting/page=1/)). Diablo IV keeps state on the server (from knowledge).
- Do: in builds only, add a quit handler for home, mirroring RaidDirector's guard: when not on a raid, with a journey loaded and the save allowed, write the save before quitting. While visiting a friend, write only the guest's own character (TrySave already does). Add "Save and Quit to Desktop" next to "Save and Quit to Main Menu". Build with [coop-1](#coop-1).
- Evidence: [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 55-79; [PauseMenu.cs](../Assets/_Project/Scripts/UI/PauseMenu.cs) 762-777; no other quit handler saves (grep for `wantsToQuit`, `OnApplicationQuit`).

<a id="coop-2"></a>**coop-2. Set out together: show each friend's kit in the raid planner** (P2 · effort M · impact medium · adjusted)
- Now: guests get the "Get ready, then join" popup only after the host goes through the portal, and their raid clock already runs. The host's planner shows nothing about friends: not who is ready, not their gear against the tier. A guest with tier I kit can follow into tier III with no warning. Reviewer: the mechanism holds, but the packing loss is about 1-2 minutes of a 15-25 minute raid, so impact is medium. The gear-score part is the unbuilt quick win 13(a) from the 11-19 review.
- Elsewhere: Helldivers 2 shows every player's loadout and readiness before the drop (from knowledge). Diablo IV scales each player to their own level ([Windows Central](https://www.windowscentral.com/gaming/diablo-4-dev-sheds-light-on-campaign-co-op-progression-party-scaling)). Valheim shows nothing and scales nothing (from knowledge).
- Do: step 1 (S): add each player's gear score to the raid invite and the party state, and show "Runa's kit: tier I · this raid: tier III" in the host's planner and the guest's popup. Scale nothing. Step 2 (M, after a second co-op evening): a "Planning" message, a Ready line per friend and a soft "Set out now? Runa is still getting ready", never a hard gate. Both need the co-op wire fingerprint bump.
- Evidence: [RaidsTogether.cs](../Assets/_Project/Scripts/Multiplayer/RaidsTogether.cs) 187, 200-230; [RaidInvite.cs](../Assets/_Project/Scripts/Multiplayer/RaidInvite.cs) 11-35; [PartyHud.cs](../Assets/_Project/Scripts/UI/PartyHud.cs); [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) item 13(a).

#### Improve

<a id="coop-3"></a>**coop-3. One news queue for the homecoming** (P2 · effort S · impact high · confirmed · play first)
- Now: coming home, five things can speak at once, each in its own place: the quest toast (top), the big notice (upper middle), the homecoming card (left), the tutorial card (right) and a milestone ceremony. Each waits for open windows, but none waits for the others (only the tutorial card waits for the ceremony). Reviewer: confirmed; no shared queue exists.
- Elsewhere: in Hades II, news at the hub waits where it belongs ([Maxroll](https://maxroll.gg/hades-2/guides/hades-2-beginners-guide)). Valheim's Hugin gives one tip at a time, and Diablo IV queues notices in one corner (both from knowledge).
- Do: first capture a real homecoming after a raid with a quest finished and a building learned. Then add a small news queue that every card asks before showing, one card at a time in one lane; feed lines and captions stay outside it. Critic: fix [coop-v1](#coop-v1)'s timer first. This contradicts the order in [quests-8](#quests-8) (story, then people, then goods; Tidings and traders on a quiet return), while this queue orders ceremony, big notice, quest toast, homecoming card, tutorial card. Choose one order before building.
- Evidence: [QuestToast.cs](../Assets/_Project/Scripts/UI/QuestToast.cs) 101; [BigNotice.cs](../Assets/_Project/Scripts/UI/BigNotice.cs) 253; [HomecomingCard.cs](../Assets/_Project/Scripts/UI/HomecomingCard.cs) 92; [TutorialNoticeHud.cs](../Assets/_Project/Scripts/UI/TutorialNoticeHud.cs) 302-309; [TODO.md](TODO.md) 316. Memory notes `safe-haven-quest-pacing`, `safe-haven-hud-less-is-more`.

<a id="coop-v1"></a>**coop-v1. The "While you were away" card runs out while hidden** (P2 · effort S · impact medium · added by reviewer)
- Now: the homecoming card fades in 2 seconds after arriving and holds 6-16 seconds. If you open any window in that time (stash, bag, H, a station) or a resident speaks, the card hides, but its clock keeps running. If you go straight to the chests, the summary of what the Haven made can be gone when you come back. The quest toast and the big notice hold their time in the same case.
- Elsewhere: Hades II's hub news waits at its place until you go there (from knowledge).
- Do: while hidden, push the card's start time forward each frame, as the quest toast does, so the hold counts only while it can be seen. Add one targeted test that opens a window during the hold. Critic: top move 2; do this before [coop-3](#coop-3).
- Evidence: [HomecomingCard.cs](../Assets/_Project/Scripts/UI/HomecomingCard.cs) 83-94; [QuestToast.cs](../Assets/_Project/Scripts/UI/QuestToast.cs) 99-106; [BigNotice.cs](../Assets/_Project/Scripts/UI/BigNotice.cs) 265-269.

<a id="coop-4"></a>**coop-4. A new friend walks the whole prologue alone before joining** (P2 · effort M · impact high · adjusted)
- Now: a friend who just installed the game is told "Start a game first: you can join once you reach your Haven", about 20 minutes alone (meadow morning plus a 16-minute prologue) while the host waits. Invites during the prologue are deferred. Reviewer: the banner also offers "Continue and join" whenever any save exists, even one still in the prologue, which loads the friend into the prologue where the join is deferred again. A custom Steam presence line can't show on the test App ID (480).
- Elsewhere: Enshrouded lets a newcomer skip tutorial quests and "jump into the same action as their friends" ([Enshrouded](https://enshrouded.com/en-US/news/on-quest-progression)). Valheim and Baldur's Gate 3 let a new character join at once ([Game Server Kings](https://www.gameserverkings.com/knowledge-base/valheim/how-to-play-valheim-with-friends/), [PC Gamer](https://pcgamer.com/baldurs-gate-3-multiplayer-co-op-guide)). Helldivers 2 does put new players through a 10-15 minute training first ([wiki](https://helldivers.wiki.gg/wiki/Earn_Your_Helldiver_Cape)).
- Do: now (S): when the newest save is still in the prologue, the banner says so ("about N minutes left") instead of "Continue and join"; with no save, offer "Start a new journey". Post a feed line on the host's side when the friend reaches their Haven. Steam presence waits for the game's own App ID. Critic: the "join now, walk the prologue later" journey goes to you as one item with deep dive 2 (the first two hours), together with [coop-6](#coop-6), [quests-2](#quests-2), [whole-6](#whole-6), [whole-4](#whole-4) and [building-9](#building-9).
- Evidence: [CoopSession.cs](../Assets/_Project/Scripts/Multiplayer/CoopSession.cs) 507-512, 667-671; [MainMenuView.cs](../Assets/_Project/Scripts/UI/MainMenuView.cs) 221-230; [GameDesignResearch_2026-11-17.md](GameDesignResearch_2026-11-17.md) 144. Memory note `safe-haven-prologue-meadow`.

<a id="coop-5"></a>**coop-5. Point to the combat assists beside the Death Rules choice** (P3 · effort S · impact medium · adjusted)
- Now: Damage Taken (with Grows With Falls), Raid Length +25/50% and longer Parry and Dodge timing sit at the bottom of Options › Accessibility, and nothing points to them. Reviewer: the premise "New Game asks only for looks and a name" is wrong (it has Death Rules), and the claim that raids are the main cause of early quitting is not in the backlog note. Making the assists findable is still valid and small.
- Elsewhere: V Rising offers Relaxed, Normal and Brutal presets when a world is made ([TechRaptor](https://www.techraptor.net/gaming/news/v-rising-difficulty-levels-servers-launch)). Valheim has world modifier presets ([wiki](https://valheim.fandom.com/wiki/World_Modifiers)). Hades II offers God Mode in the options (from knowledge).
- Do: no new New Game card. Under the Death Rules row, add one help line: "Fights too hard? Options › Accessibility has Damage Taken, Raid Length and longer Parry/Dodge timing." Optionally one Mechanics page, "When the raids are too hard", after the third raid fall. Assists stay logged. Critic: part of the mid-game teaching pass with [building-5](#building-5), [quests-4](#quests-4) and [building-v1](#building-v1).
- Evidence: [GameOptions.cs](../Assets/_Project/Scripts/Core/Options/GameOptions.cs) 205-213, 222; [CharacterCreationScreen.cs](../Assets/_Project/Scripts/UI/Options/CharacterCreationScreen.cs); [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) 418-500. Memory note `safe-haven-deep-dive-backlog`.

<a id="coop-6"></a>**coop-6. Returning players and testers replay every tutorial and the prologue** (P2 · effort M · impact medium · confirmed)
- Now: tutorials have no off switch and are remembered per journey only, and the prologue can't be skipped. The alpha notice tells testers saves "can and will break", so a restart means about 20 minutes of prologue and 30-odd tutorial cards again. A co-op friend making a second character faces the same.
- Elsewhere: Valheim added an in-game setting to turn Hugin off after complaints (patch 0.213.4, cited in a [mod changelog](https://thunderstore.io/c/valheim/p/VentureValheim/Venture_Multiplayer_Tweaks/v/0.11.2)). Helldivers 2 runs its training once and lets you replay it from the menu ([wiki](https://helldivers.wiki.gg/wiki/Earn_Your_Helldiver_Cape)).
- Do: build a Tutorials option now (All / Only new to me / Off). "Only new to me" keeps learned page titles per machine and still lists them in the journal. Hold a "Begin at the Haven" skip as a question for you. Critic: the skip goes with deep dive 2, as in [coop-4](#coop-4).
- Evidence: [GameOptions.cs](../Assets/_Project/Scripts/Core/Options/GameOptions.cs); [CinematicScreen.cs](../Assets/_Project/Scripts/Cinematics/CinematicScreen.cs) 95; [Tutorials.cs](../Assets/_Project/Scripts/Journal/Tutorials.cs); [JournalNotices.cs](../Assets/_Project/Scripts/Journal/JournalNotices.cs) 123; [TODO.md](TODO.md) 316-317.

<a id="coop-7"></a>**coop-7. Remember trusted friends' permissions** (P3 · effort S · impact medium · adjusted)
- Now: every session the host must give the same friend build and stash rights again, and the guest waits until the host answers. Reviewer: half of the proposal is built (the host already gets a feed line for each ask), and crafting is allowed by default since 11-29, so only build and stash need asking. With one co-op session played, this is a convenience, not a blocker.
- Elsewhere: Enshrouded has lasting permission groups (Admin, Friend, Guest) set by the join password ([Enshrouded support](https://enshrouded.zendesk.com/hc/en-us/articles/19191581489309-Server-Roles-Configuration)). Valheim has no per-friend rights; wards protect areas (from knowledge).
- Do: add "Trust" per friend on the Permissions page, stored by Steam id (or journey id over IP) in the host's save and applied on join, with a feed line. Optionally let the ask line name a key that opens Permissions.
- Evidence: [FriendPermissionsPage.cs](../Assets/_Project/Scripts/Multiplayer/FriendPermissionsPage.cs) 5, 50; [VisitorAccess.cs](../Assets/_Project/Scripts/Multiplayer/VisitorAccess.cs) 36, 300. Memory note `safe-haven-coop`.

<a id="coop-8"></a>**coop-8. Say which quest steps wait for home while visiting** (P2 · effort S · impact medium · confirmed)
- Now: in a friend's Haven, Build, Upgrade, Store, Assign Job, Talk To and Use Object steps silently don't move. The tracker shows them exactly as at home, so a guest can't tell why nothing happens.
- Elsewhere: Enshrouded named the same confusion and plans "a clearer Quest Log that shows server versus personal progress" ([Enshrouded](https://enshrouded.com/en-US/news/on-quest-progression)). Baldur's Gate 3 has one shared campaign, so no step is ambiguous ([PC Gamer](https://pcgamer.com/baldurs-gate-3-multiplayer-co-op-guide)).
- Do: while visiting, the tracker dims each step that doesn't count there and adds "at home" after it. The quest's journal page gets one line: "Some steps only move in your own Haven." Text only, no new marker. Add a test in the quest co-op tests.
- Evidence: [QuestObjective.cs](../Assets/_Project/Scripts/Quests/QuestObjective.cs) 336-360, 399, 505; [QuestLog.cs](../Assets/_Project/Scripts/Quests/QuestLog.cs) 260-267; [QuestTrackerView.cs](../Assets/_Project/Scripts/UI/QuestTrackerView.cs); [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) "Quests in co-op".

<a id="coop-9"></a>**coop-9. Cheats in co-op, and a guard before release** (P2 · effort S · impact medium · confirmed)
- Now: F1 works for a guest in the host's Haven and raid. Free costs build in the host's Haven, and one-hit kills reach the host's creatures. Cheat use is logged only in the cheater's own log, so the host's log looks like an unhelped run. The cheat menu is on in release builds, and nothing in the build tools stops a public build from shipping with it.
- Elsewhere: Valheim allows developer commands in multiplayer only for the world's admins (from knowledge).
- Do: in a session, the first cheat use posts one feed line to everyone ("Runa used the cheat menu") and writes a Cheat row in every player's log for that run. Add a per-friend "Cheats" switch on the host's Permissions page (on for playtests, off by default once released). Make the build tools refuse a release or Steam build while the cheat menu is on.
- Evidence: [CheatSettings.cs](../Assets/_Project/Scripts/Playtest/CheatSettings.cs) 11, 19; [Cheats.cs](../Assets/_Project/Scripts/Playtest/Cheats.cs) 92-94; [CheatSystem.cs](../Assets/_Project/Scripts/Playtest/CheatSystem.cs); [CheatWindow.cs](../Assets/_Project/Scripts/UI/CheatWindow.cs); [CoopCreatures.cs](../Assets/_Project/Scripts/Multiplayer/CoopCreatures.cs) 309-355. Memory note `safe-haven-cheat-menu`.

<a id="coop-10"></a>**coop-10. Put a real controller in a human's hands before more pad work** (P2 · effort S · impact medium · confirmed · play first)
- Now: the pad layout is complete on paper but has only been driven by a virtual DualShock in the Editor. Nobody knows if the tap/hold bumpers, the virtual mouse in dense windows (recipes, Keeper's view) or the window wheel feel right. Steam Input glyph detection is missing, so a Steam Deck or a remapped pad may show the wrong buttons.
- Elsewhere: Diablo IV's UI was built for controllers, with stick-driven menus, and Path of Exile 2 shipped full PC controller support at early access (both from knowledge).
- Do: one 30-45 minute pad session (you or a friend) with a short checklist: talk, loot a body, craft, place a wall line, plan and launch a raid, parry and backstab, map and pin, the Keeper's view. Note where the pad cursor feels slow, and fix only that. Then decide whether the busiest windows need stick navigation. Add Steam Input glyphs once the game has its own App ID.
- Evidence: [PadCursor.cs](../Assets/_Project/Scripts/UI/PadCursor.cs); [InputDevices.cs](../Assets/_Project/Scripts/Core/InputDevices.cs); [GameOptions.cs](../Assets/_Project/Scripts/Core/Options/GameOptions.cs) 177-179. Memory note `safe-haven-controller-support`.

#### Remove / merge / simplify

<a id="coop-12"></a>**coop-12. Tidy the history pages: one session log, and no two different "Raids" tabs** (P3 · effort S · impact low · confirmed)
- Now: what happened is spread over five places: Journal › Raids (the last 60 raids), Journal › Messages (this session's feed), the Keeper's view Log (this session's home events, not saved), Haven › Chronicle and the homecoming card. Haven › Raids means "what the base does for raids", while Journal › Raids is raid history. Reviewer: the rename is harmless; the merge needs your say under the never-remove rule and is low value until playtests show confusion.
- Elsewhere: Diablo IV keeps one place for recent notices, apart from long-term journals (from knowledge).
- Do: rename Haven › Raids to "Readiness" (or "For the Road"), a label change only. Make Journal › Messages the one session log, with a Home filter that shows the keeper's log entries; the Keeper's view keeps its Log card but reads the same list. Nothing is removed. Critic: one home log with [people-9](#people-9) (saved, also shown on the Chronicle's "Lately" shelf); on the removal shortlist.
- Evidence: [JournalWindow.cs](../Assets/_Project/Scripts/Journal/JournalWindow.cs) 16-42; [HavenWindow.cs](../Assets/_Project/Scripts/UI/HavenWindow.cs) 37-48, 310-311; [HavenLog.cs](../Assets/_Project/Scripts/Settlement/HavenLog.cs); [MessageHistory.cs](../Assets/_Project/Scripts/UI/MessageHistory.cs); [HavenChronicle.cs](../Assets/_Project/Scripts/Settlement/HavenChronicle.cs); [BaseProgression.md](BaseProgression.md) 75.

## 4. Systems found late

The critic found four player-facing systems that no group had covered. Each was then analysed by its own analyst, who checked their claims against the code. No second reviewer checked them, so every finding here is marked *unverified (self-checked)*: treat them as one step less certain than section 3. None of the four calls for a new system.

<a id="gap1"></a>
### 4.1 Exploring the Haven's land

Named places, lookouts, place finds, happenings, kept places, fog of war, stone travel and travel from the H window. The critic's reason: it is the only home activity that is neither a window nor upkeep, and home is 58-72% of play.

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Named places and discovery | Played | 33 atlas places (27 generated, 6 authored). The first visit gives a message, 18-49 Insight, +1 renown (up to 30), a map star and a region ledger entry. | 3 | 2 |
| Lookouts | Built, unplayed | Six places of three kinds. E lifts the fog 110 m around, marks places within 180 m as seen, gives 30 Insight once and names one unfound place with a compass bearing. | 3 | 2 |
| Place thoughts and sounds | Played | On a first visit you think aloud about the place (21 kinds) while the view eases in. Four kinds give off a sound that carries (crows, a howl, ravens). | 2 | 1 |
| Place finds and yields | Built, unplayed | 29 things left at places, taken or used once. 5 lie there from the start (two stone stacks and three ability lore items); 24 depend on a region arc. Seven are work-site yields every 2-5 home days. | 3 | 3 |
| Place scenes, worked places and kept places | Built, unplayed | 19 places change with the story (a ruin becomes a rebuilt hut), with smoke, a resident at work from 14:00 to 18:00, a creature (the Old Grey) or thinner mist. | 4 | 4 |
| Haven happenings | Built, unplayed | Each 3-day span has a 65% chance of one peaceful happening at a known place, told once on the homecoming card. 8 of the 9 are piles of common goods; 1 is a sight. | 2 | 3 |
| Fog of war and the forgetting mist | Partial | Dark fog over unexplored ground, cleared in a 20 m radius. Forgotten regions stay grey and misty until their boundary stone is lit. | 3 | 3 |
| Boundary stones and stone travel | Built, unplayed | The stone menu shows a region's story, places, task and how to secure it. Light it, offer a Pact Rune or stand watch. A lit stone offers "Walk the old way home". | 3 | 3 |
| Travel from the H window and the portal | Played | Instant "Go there" to a building, person or post. Quest targets only after their place is found on foot. The portal's Old Ways go to any lit stone. | 2 | 2 |
| Raven scouting (related) | Built, unplayed | A tamed raven circles a map point, uncovers 40 m of fog and shows creatures; with Keen Eye, loot caches glint. | 2 | 2 |

**Keep**
- Walk first, then travel. "Go there" opens only after a place is found on foot, and the Old Ways lead only to stones you lit. In the long log travel saved only 242 m in three uses, so it is not emptying the land. Enshrouded's spires and Breath of the Wild's towers also unlock travel only once reached ([allthings.how](https://allthings.how/enshrouded-1-0-all-ancient-spire-locations/)).
- Everything is placed at runtime from designer data (two Resources assets and the atlas), so a world regeneration can't wipe it and a designer can add a find without code.
- The mist as the forgetting: a remembered region gets its colour back, worked places smoke, and ruins become rebuilt huts. The story is written into the ground. Enshrouded's Shroud recedes around its altars in the same way ([wiki](https://enshrouded.wiki.gg/wiki/Flame_Altar)).
- Long sightlines for a top-down camera, with no HUD clutter: a lookout pulls the view out to 1.9x and names one unfound place in your own voice.
- Happenings are deterministic and cost nothing to ignore.

#### Missing

<a id="gap1-7"></a>**gap1-7. Nothing to find away from the 33 named places** (P3 · effort M · impact medium · unverified (self-checked) · play first)
- Now: every find in the land sits at a named place. Once a region's places are found and its arc is done, it offers nothing new except an occasional happening. Leaving a path, climbing a scramble or swimming to an island pays only in fog cleared. The 11-19 plan's "secrets off the trail" (20, hinted by glints, crows, resident lines and lookout rings) was never built.
- Elsewhere: Grounded's Milk Molars raise stats for good, so players comb the yard ([Dot Esports](https://dotesports.com/general/news/all-milk-molar-locations-in-grounded)). Tower games and Palworld warn that hundreds of identical collectibles turn exploring into a checklist ([essay](https://jboger.substack.com/p/towers), [wiki](https://palworld.wiki.gg/wiki/Watchtower)).
- Do: after a playtest, add few: about one per region past the meadows (about 10), placed at runtime as loot caches with the raid's "small find off the trail" table, so the raven's Keen Eye finds them with no extra code ([gap1-3](#gap1-3)). Put them behind a fall, on a ravine floor or on an island, hint each from a lookout ring or a resident line, and pay in the ring's tier materials and a decoration plan. No HUD counter.
- Evidence: [LootCache.cs](../Assets/_Project/Scripts/Raids/LootCache.cs) 32; [HavenPlaceVerbs.cs](../Assets/_Project/Scripts/Level/HavenPlaceVerbs.cs); [HavenExplorationReview_2026-11-19.md](HavenExplorationReview_2026-11-19.md) §4.8; [Review_2026-11-19.md](Review_2026-11-19.md) 113-116.

#### Improve

<a id="gap1-1"></a>**gap1-1. The lookouts sit on the far rim and overlap, so they never chart the near ring** (P1 · effort M · impact high · unverified (self-checked))
- Now: all six lookouts are 344-501 m from the portal, and four of them stand within 67-134 m of each other in the south-west. 16 of the 33 places can never be marked from a lookout, including every place under 300 m and all six authored story places. The north and south-east have none. The long log has no LookoutUsed rows.
- Elsewhere: Breath of the Wild's designers found evenly spread towers "didn't feel appealing", but each tower still covers its own region ([talk notes](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)). Enshrouded's Ancient Spires are spread across the map and chart their area ([allthings.how](https://allthings.how/enshrouded-1-0-all-ancient-spire-locations/)).
- Do: keep the six. Add 2-3 lookouts in the empty wedges as authored atlas places at the waterfall-stair tops: the Raven Stair (on the Cut Stone route, so the first lookout comes in the first hour), the Hollow Falls (south-east) and the Seven Steps (west). Coverage rises from 15 to 24 of 33 places. Data and dressing only. First check that the falls still stand after the 12-09 World Tools rebuilds (they are still unnamed in code). Optionally give one south-west lookout its own job.
- Evidence: [SafeHaven.asset](../Assets/_Project/Resources/Atlases/SafeHaven.asset) positions; [HavenPlaceVerbs.asset](../Assets/_Project/Resources/HavenPlaceVerbs.asset); [HavenPlaceVerbs.cs](../Assets/_Project/Scripts/Level/HavenPlaceVerbs.cs) 156-158; [HavenLookout.cs](../Assets/_Project/Scripts/Level/HavenLookout.cs) 66-85; [HavenExplorationReview_2026-11-19.md](HavenExplorationReview_2026-11-19.md) §1.6.

<a id="gap1-2"></a>**gap1-2. The land's best rewards (three abilities) are not signposted, and the UI says they come from raids** (P1 · effort S · impact high · unverified (self-checked))
- Now: three hidden finds teach abilities: Raven-Bone Runes (Raven's Mark) at the Wayfarer's Stones, 437 m out; the Fimbul Saga-Stave (Fimbulwinter) at the Windy Cairn, 471 m; and the Bear-Tooth (Bear-Hide) at Grandmother Cedar, 584 m. Nothing points to them, they glitter only once on screen, and the skill page calls each "a rare find in the raids".
- Elsewhere: Ghost of Tsushima's Mythic Tales lead from a storyteller's legend to a unique technique (from knowledge), and it guides you in the world with wind and birds ([ESPN](https://www.espn.com/esports/story/_/id/29524519/how-made-world-ghost-tsushima)). Valheim's Vegvisir runestones mark the next boss on the map ([allthings.how](https://allthings.how/every-valheim-boss-in-1-0-locations-summons-and-rewards/)).
- Do: use channels that exist, no HUD. (1) The skill page says where the land holds the item ("Said to lie at the Windy Cairn, in Greyfell", or only a direction until the place is seen). (2) A lookout's first-look line prefers an unfound place with an untaken find. (3) One resident line per lore item (Liv, Sigrid, Eirik), held for a homecoming. Keep the raid source too (section 5).
- Evidence: [HavenPlaceVerbs.asset](../Assets/_Project/Resources/HavenPlaceVerbs.asset) finds; [SkillSources.cs](../Assets/_Project/Scripts/UI/SkillSources.cs) 93-98; [SkillLoreSettings.cs](../Assets/_Project/Scripts/Skills/SkillLoreSettings.cs); [HavenLookout.cs](../Assets/_Project/Scripts/Level/HavenLookout.cs) 62-84. Commit `6e627fa5f`.

<a id="gap1-4"></a>**gap1-4. Happenings are piles to pick up, not events** (P2 · effort M · impact medium · unverified (self-checked) · play first)
- Now: of the 9 happenings, 8 put a pile of common goods at a place (honeycomb, oak, perch, cloudberries) and 1 is a sight with nothing to do. The pedlar "resting on the old road" leaves a pile and does not trade. The 11-26 plan built them from the raids' event kit (a lost lamb to escort, a storm-felled tree, a fish run); they became "walk there, press E". In the long log no happening's item was taken.
- Elsewhere: Stardew Valley's Traveling Cart sells rare goods on set days, so the trip pays in choices (from knowledge); its festivals are at set places on set days ([wiki](https://stardewvalleywiki.com/Festivals)).
- Do: play the 9 as they are first. If they don't pull, give 2-3 of them a verb that already exists: the pedlar opens a small trade (Trading Post rules, 3 things), the felled oak is a trunk you chop, and a strayed ewe follows you back to the fold (the companion follow logic). Give each happening a sound that carries.
- Evidence: [HavenHappenings.asset](../Assets/_Project/Resources/HavenHappenings.asset); [HavenHappenings.cs](../Assets/_Project/Scripts/Level/HavenHappenings.cs) 16-49; [HavenHappeningsKeeper.cs](../Assets/_Project/Scripts/Level/HavenHappeningsKeeper.cs) 88-98; [HavenWorldStory_2026-11-26.md](HavenWorldStory_2026-11-26.md) §6. Log `20261127-202056` (PlaceFindTaken rows).

<a id="gap1-6"></a>**gap1-6. A worked place's output waits for you while its worker stands idle there** (P2 · effort M · impact medium · unverified (self-checked))
- Now: once a region arc is done, a resident walks out to the worked place from 14:00 to 18:00 and just stands there. The yield (charcoal 5 every 2 days, squared stone, granite, seed, fish, herbs, Liv's rune) waits for you and stops building after 3 spans. The worker carries nothing home. That reads as a chore walk and breaks "NPCs work like the player". In the long log you walked to the charcoal clamp three times.
- Elsewhere: Enshrouded's rescued craftspeople work at your base; the pull outward is the rescue, not fetching their output ([allthings.how](https://allthings.how/enshrouded-1-0-why-crafting-depends-on-rescuing-craftspeople/)). ARC Raiders' design director says a hub you must cross becomes "a chore" ([Pocket Tactics](https://www.pockettactics.com/arc-raiders/speranza)).
- Do: at the end of their hours, the worker takes what you haven't, carries it home in hand and puts it in the stores. You can still take it first. If you want walking to keep a small edge, collecting in person could give one extra unit.
- Evidence: [PlaceWorkers.cs](../Assets/_Project/Scripts/Level/PlaceWorkers.cs) 4-9, 80-97; [ResidentLife.cs](../Assets/_Project/Scripts/Settlement/ResidentLife.cs) 830-838; [PlaceFind.cs](../Assets/_Project/Scripts/Level/PlaceFind.cs) 40-62, 181-242. Log `20261127-202056`. Memory note `safe-haven-npc-like-player`.

#### Remove / merge / simplify

<a id="gap1-3"></a>**gap1-3. The raven doesn't scout the Haven's places** (P2 · effort S · impact medium · unverified (self-checked))
- Now: a raven sent over the Haven clears fog, but its Keen Eye looks only for loot caches, and the Haven has none (its finds are place finds). Its flight doesn't mark named places as seen either. At home it is a fog eraser and nothing more.
- Elsewhere: Enshrouded's spires chart the area around them ([allthings.how](https://allthings.how/enshrouded-1-0-all-ancient-spire-locations/)); the raven would chart wherever you send it.
- Do: merge the raven into the place layer: named places inside its circle become seen, as from a lookout, and with Keen Eye untaken place finds (lore items included) glint on the minimap as caches do. About 20 lines, no new system.
- Evidence: [PlayerRaven.cs](../Assets/_Project/Scripts/Beasts/PlayerRaven.cs) 346-356, 398-413; [HavenLookout.cs](../Assets/_Project/Scripts/Level/HavenLookout.cs) 74; [HavenHappenings.cs](../Assets/_Project/Scripts/Level/HavenHappenings.cs) 238.

<a id="gap1-5"></a>**gap1-5. Two happening systems with different channels, and happenings can go untold** (P2 · effort S · impact medium · unverified (self-checked))
- Now: "something happened at home" comes from two directors. Tidings (26, at most one a day) are told by a toast, the Keeper's log, a Tiding card and a map pin. Happenings (9, one per 3-day span) get one homecoming-card line and nothing else. Both have a pedlar. A happening that starts during a long stay at home stands untold, and when its place is already found nothing on the map shows it. No log row records it.
- Elsewhere: Stardew Valley announces events ahead on its calendar (from knowledge).
- Do: keep both data sets and directors, but give happenings the tidings' channels: a Keeper's log line and a map pin at the place when the span begins, cleared when it ends. Keep the card line. Add HappeningTold and HappeningTaken rows. Rename one of the pedlars, or tie the two together.
- Evidence: [Homecoming.cs](../Assets/_Project/Scripts/Settlement/Homecoming.cs) 137-146; [HavenHappenings.cs](../Assets/_Project/Scripts/Level/HavenHappenings.cs) 213-242; [HavenTidings.cs](../Assets/_Project/Scripts/Settlement/HavenTidings.cs) 577-581; [KeeperTidingCard.cs](../Assets/_Project/Scripts/Keeper/KeeperTidingCard.cs); [KeeperAlerts.cs](../Assets/_Project/Scripts/Keeper/KeeperAlerts.cs); [HavenTidings_2026-12-01.md](HavenTidings_2026-12-01.md) 73; [PlaytestLog.cs](../Assets/_Project/Scripts/Playtest/PlaytestLog.cs).

<a id="gap2"></a>
### 4.2 Hunting at home

The critic's reason: it is the only source of hide, meat and bone before raids, and it feeds the leather sneak-and-bow path, but no group checked its yield against farming, fishing and raids.

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Home hunting (game around you by day) | Played | By day with no breach, keeps up to 3 animals (6 with Lodge II, Lodge IV and the Antler Wall), one every 90 s, 30-48 m from the host and at least 6 m outside any light. | 2 | 1 |
| Haven game spawn zones | Played | 28 generated zones: 9 meadow (105-200 m), 10 woodland (200-340 m) and 9 deep (340-480 m), each with 2-4 deer, stags, foxes or wild boar. | 3 | 2 |
| Timid game AI | Played | Deer, stag, fox and boar bolt for 7 s when struck, or when they notice you with the raid monsters' senses. | 3 | 2 |
| Scenery wildlife | Partial (switched off in the Haven since 11-10) | Animals you can't hurt. They keep hours and grow a winter coat in snow. | 2 | 2 |
| Home loot rules | Played | Every Haven kill loses its Cursed Essence and raid-only parts. Deer, stag and boar spawn only at home, so stags are a home-only source of Thick Hide (tier 3). | 2 | 1 |
| Hunt party | Built, unplayed | On a raid of 180 s or more, Gunnar can lead a hunt on held land: 2-4 Boar Meat and 1-2 Rough Hide, run in the abstract. | 2 | 2 |
| Hunter's Lodge game upgrades and the Hunter job | Built, unplayed | Lodge II, Lodge IV and the Antler Wall each add +1 to home hunting's cap; the Lodge text promises more. The Hunter tans hides but doesn't hunt at home. | 1 | 1 |
| Winter tracks to dens | Built, unplayed | In snow, print trails lead from every spawn zone toward home, with no HUD marker. | 2 | 1 |

**Keep**
- Home hunting trains the raid's stealth rules: the same senses and noise, so stalking a deer is risk-free practice for sneaking and the bow. Valheim teaches the bow and the crouch on its starting deer (from knowledge).
- Light is the safety line, and raid reasons are protected: game never enters light, and every Haven kill loses its essence, so hunting at home can't replace extraction (GDD 13.5).
- No babysitting: no populations, quotas or settings. Farthest Frontier and Banished deplete overhunted wildlife (from knowledge), which is heavier than Safe Haven wants.
- Tracking in the world in winter, with no markers, as in Red Dead Redemption 2 (from knowledge).
- One kill feeds three loops: hide to leather, meat to the Cook's stew, antler to the Antler Wall.

#### Missing

<a id="gap2-6"></a>**gap2-6. No reward for a clean kill** (P3 · effort M · impact medium · unverified (self-checked) · play first)
- Now: home hunting is meant as sneak and bow practice, but loot ignores how the kill was made. One unaware blow drops the same as chasing an animal down with 4 hits. Gunnar's Skinner knack is the only per-kill yield bonus.
- Elsewhere: in Red Dead Redemption 2, pelt quality depends on the right weapon and a clean shot (from knowledge).
- Do: a game animal killed with one blow or one arrow while unaware gives +1 hide (or a better Fine chance), shown as a word on the body loot ("Clean kill"), not on the HUD. Tune after the playtest.
- Evidence: [LootOnDeath.cs](../Assets/_Project/Scripts/Items/LootOnDeath.cs) (never reads the ambush flag); [Gunnar.asset](../Assets/_Project/Data/Companions/Callings/Gunnar.asset). Logged home kills take 3-4 hits.

#### Improve

<a id="gap2-1"></a>**gap2-1. Yield check: home hunting doesn't undercut raids; it is barely used, and stags quietly became the Thick Hide mine** (P1 · effort S · impact high · unverified (self-checked) · play first)
- Now: in the 304-minute run, 2 of 74 Haven kills were game; in the 619-minute run, 5 of 304. No stag was killed in any of the 2,521 logs. Rough Hide came about 70% from raids in both runs. Both runs predate the 12-02 leather sets. Since then Thick Hide is the Stalker's key, and outside bosses, caches, forays and the Pedlar, only home stags drop it (80%).
- Elsewhere: V Rising's servant hunts are planned passive income ([Gamer Guides](https://gamerguides.com/v-rising/guide/dominance/servants/how-to-send-servants-out-for-hunts)). Valheim's deer trophies summon the first boss, so early hunting has a purpose ([PC Gamer](https://www.pcgamer.com/au/valheim-boss-fights-guide)).
- Do: change no numbers yet. In the next playtest with the leather sets, read kills and items by scene for hides, antler and meat, and add a "game at home" row to the economy source tables. Then apply one rule: (a) if home game stays under about 10% of hides and stags go unhunted, give it a pull through an occasional ask (Gunnar names a grove, as a line in the Lodge or Haven window); (b) if players farm stags beside the ward, apply [gap2-3](#gap2-3).
- Evidence: logs `20261121-151353`, `20261127-202056`; [Stag.asset](../Assets/_Project/Data/Loot/Creatures/Stag.asset); [TerritorySettings.asset](../Assets/_Project/Resources/TerritorySettings.asset) 224-233; [FabricLeatherEconomy_2026-12-02.md](FabricLeatherEconomy_2026-12-02.md) 84; [BaseProgression.md](BaseProgression.md) 97.

<a id="gap2-4"></a>**gap2-4. Live game pops out of existence at dusk or when a breach starts** (P2 · effort S · impact medium · unverified (self-checked))
- Now: when hunting time ends, home hunting removes every living animal at once, including a wounded deer you are chasing, often in plain view. The switched-off scenery wildlife already does this gently (it flees, then vanishes out of reach).
- Elsewhere: in Red Dead Redemption 2 a wounded animal runs and leaves a trail rather than vanishing (from knowledge).
- Do: at dusk or a breach, each animal bolts away from the nearest player or light and is removed only beyond about 40 m from every player, or after a timeout. A hurt animal stays until it dies or escapes.
- Evidence: [HomeHunting.cs](../Assets/_Project/Scripts/Settlement/HomeHunting.cs) 49-59; [Wildlife.cs](../Assets/_Project/Scripts/Environment/Wildlife.cs) 160-176; [MonsterAI.Timid.cs](../Assets/_Project/Scripts/AI/MonsterAI.Timid.cs) 97.

<a id="gap2-7"></a>**gap2-7. The hound's Track never leads to game** (P3 · effort S · impact low · unverified (self-checked) · play first)
- Now: holding O (Track) follows only quest waypoints and raid event sites. At home with no quest target it says "No trail to follow", even with 28 game zones about. Winter tracks cover this only in snow.
- Elsewhere: in Kingdom Come: Deliverance II, the dog Mutt helps hunt and tracks scents ([Sportskeeda](https://www.sportskeeda.com/esports/using-mutt-kingdom-come-deliverance-2-explained)).
- Do: at home with no quest waypoint wanted, Track leads to the nearest zone with living game, or first to a wounded animal that bolted. No marker.
- Evidence: [PlayerHound.cs](../Assets/_Project/Scripts/Beasts/PlayerHound.cs) 262-283, 351-385; [WinterTracks.cs](../Assets/_Project/Scripts/Environment/WinterTracks.cs); [TamingResearch_2026-12-05.md](TamingResearch_2026-12-05.md) 122.

#### Remove / merge / simplify

<a id="gap2-2"></a>**gap2-2. Two systems put game at home, and the Lodge's "+1 game" feeds only the smaller one** (P2 · effort M · impact medium · unverified (self-checked) · play first)
- Now: home hunting (3-6 animals around you, by day) and the 28 generated zones (about 80 animals, day and night) do the same job. The Lodge and the Antler Wall raise only home hunting's cap: +1 against about 80, which nobody will feel. Lodge IV's "game wanders close" and the Lodge's "where to find the next" don't happen. Home hunting spawns around the host anywhere, even beside a deep zone, so the two stack. Its header and the docs still say Blight Boars.
- Elsewhere: Valheim's deer belong to a biome's clearings, so you learn where to hunt (from knowledge).
- Do: a proposal, nothing removed. The zones are where game lives; home hunting becomes "visitors at the edge of the light" (30-60 m outside the ward or light, not around you anywhere). The Lodge's extra game raises both (for example a faster zone refill). Make "game wanders close" true, or reword it. Update [BaseProgression.md](BaseProgression.md) 107 and ARCHITECTURE.
- Evidence: [HomeHunting.cs](../Assets/_Project/Scripts/Settlement/HomeHunting.cs) 61, 68-76; `Data/World/Safe Haven/Haven World Recipe.asset` 407+; [TanningRack.asset](../Assets/_Project/Data/Buildings/TanningRack.asset) 17, 93, 182; [ARCHITECTURE.md](../Assets/_Project/Scripts/ARCHITECTURE.md) 76. Commit `9edd988d5`.

<a id="gap2-3"></a>**gap2-3. Stags (Thick Hide, Antler) appear 30-48 m from the ward with no risk** (P2 · effort S · impact medium · unverified (self-checked) · play first)
- Now: a quarter of home hunting's spawns are stags, from the first day: 80% Thick Hide (tier 3) and 70% Antler. Thick Hide makes iron mail, the Kite Shield, the Greataxe, the Traveller's Pack and the Stalker's leathers, and the Trading Post treats it as scarce. Home sources are meant to stay at tiers 0-II.
- Elsewhere: Valheim's better hides come from further, riskier biomes (from knowledge).
- Do: a proposal for you: take the Stag out of home hunting's list and keep deer and boar there. Stags stay in all three zone bands, so Thick Hide still comes from home, but from the groves near the wolves (Pillar C, meaningful risks). Data only. Decide after the [gap2-1](#gap2-1) read. Critic: added to the removal shortlist (section 1).
- Evidence: [Stag.asset](../Assets/_Project/Data/Loot/Creatures/Stag.asset); [ThickHide.asset](../Assets/_Project/Data/Items/Materials/ThickHide.asset); [BaseProgression.md](BaseProgression.md) 97; [EconomyAndPhases_2026-11-22.md](EconomyAndPhases_2026-11-22.md) 372.

<a id="gap2-5"></a>**gap2-5. The switched-off scenery wildlife holds the only winter coat** (P3 · effort S · impact low · unverified (self-checked))
- Now: scenery wildlife has been off since 11-10, and its two good parts never reached the game you hunt: the winter coat (a fox goes white, a deer greyer in snow) and the gentle exit. The horse has its own copy of the coat. So hunted deer, stags and foxes look the same in deep snow.
- Elsewhere: no comparison given.
- Do: move the coat into a small component on the deer, stag and fox prefabs, and port the gentle exit ([gap2-4](#gap2-4)). Then ask whether to retire the scenery path or keep it off. Remove nothing without your word.
- Evidence: [Wildlife.cs](../Assets/_Project/Scripts/Environment/Wildlife.cs) 39-76; [Horse.cs](../Assets/_Project/Scripts/Horses/Horse.cs) 429, 1567; `Data/World/Safe Haven/Haven World Recipe.asset` 174; [WinterTracks.cs](../Assets/_Project/Scripts/Environment/WinterTracks.cs) 45.

<a id="gap2-8"></a>**gap2-8. A redundant essence flag, a missing co-op guard and stale docs** (P3 · effort S · impact low · unverified (self-checked))
- Now: home hunting marks each animal as withholding essence, but the loot code already strips essence from every Haven kill. It has no co-op guard: on a guest's machine it keeps making animals that are removed at once. The docs still describe Blight Boars.
- Elsewhere: no comparison given.
- Do: add the co-op guard (skip spawning when the host runs the creatures, as spawn zones already do). Keep the essence flag with a comment pointing to the Haven rule, or drop it. Fix [BaseProgression.md](BaseProgression.md) 107 to say deer, stags and wild boar.
- Evidence: [HomeHunting.cs](../Assets/_Project/Scripts/Settlement/HomeHunting.cs) 88-91; [LootOnDeath.cs](../Assets/_Project/Scripts/Items/LootOnDeath.cs) 50, 152-155; [MobSpawnZone.cs](../Assets/_Project/Scripts/Level/MobSpawnZone.cs) 186-190; [MonsterAI.Remote.cs](../Assets/_Project/Scripts/AI/MonsterAI.Remote.cs) 93-103; [LootAndDropsResearch_2026-11-17.md](LootAndDropsResearch_2026-11-17.md) 191.

<a id="gap3"></a>
### 4.3 Field kits: Forward Camp Kit and Waystone Shard

The critic's reason: an exit wherever you stand and a portable heal-and-light circle change raid risk directly, and the raid group's [raids-6](#raids-6) and [raids-9](#raids-9) left both out.

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| Field kit hook | Built, unplayed | An item with a "place in raid" prefab is a consumable that spawns that prefab where you stand, with no delay or checks. At home it is refused ("X is for the woods"). | 2 | 1 |
| Forward Camp Kit | Built, unplayed | A campfire with three torches. For 120 s you heal 2% of max health per second within 5 m, also in combat. Its light lifts the night veil and fog and reveals 7 m of the map. | 2 | 1 |
| Waystone Shard | Built, unplayed | Spawns a standard exit at your feet. Light it, then hold its 5 m circle for the raid's exit time, at half speed while contested, with the usual calls. | 3 | 1 |
| Field Repair Kit (and Whetstone) | Built, unplayed | Gives 33% durability back to every damaged worn piece, anywhere. Workshop III; the Kit Bench makes pairs. | 2 | 1 |

**Keep**
- One data hook turns any prefab into a field kit: a new kit is a prefab and an item asset, not code. ARC Raiders' Utility station is the model for the Workshop's kits.
- The shard's way home still has to be fought for: a hold, a call every 5 s that carries 35 m, and the heartbeat. It is a loud choice, not a free teleport (Pillar C). Diablo II's Town Portal is instant (from knowledge).
- One field kit per Workshop tier (repair III, camp IV, shard V): each upgrade adds a tool, not a percentage.
- The Field Repair Kit now has a job: wear in use makes "mend now or carry on" a real choice, which fixes the dead item from the 11-17 review (K5).
- Honest refusal at home, so no item is wasted.

#### Missing

None found.

#### Improve

<a id="gap3-1"></a>**gap3-1. The Waystone Shard escapes a boss encounter, which the "all in" rule forbids** (P1 · effort S · impact high · unverified (self-checked))
- Now: in a boss arena (Guardian's Hollow, Brukam's Bridge), a shard set down after the gate spawns an exit the arena never shuts. Guardian's Hollow's exit time is 8 s, and the raid then ends as an extraction with the whole bag and no 10% failure wear. Set down before the gate, it turns the "turn back, nothing gained" arrival stone into a full extraction, which the turn-back code was written to prevent. The Hearth-Tree oath is already kept out of encounters for this reason.
- Elsewhere: Dark and Darker has no carried exit that skips a boss; you leave through ordinary escape portals ([wiki](https://darkanddarker.wiki.spellsandguns.com/Escape_Portal)).
- Do: refuse exit-placing items in any encounter raid, with a voiced-style line ("The mist here will not open for a sliver of stone."), and don't spend the item. The shard keeps all its use on expeditions. Add one edit-mode test that fails if an encounter accepts it.
- Evidence: [ItemInventory.cs](../Assets/_Project/Scripts/Items/ItemInventory.cs) 658-668; [EncounterArena.cs](../Assets/_Project/Scripts/Raids/Encounters/EncounterArena.cs) 109-111, 240-242; [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 572-597; [RaidOathPowers.cs](../Assets/_Project/Scripts/Raids/RaidOathPowers.cs) 70; [GuardiansHollow.asset](../Assets/_Project/Data/Raids/GuardiansHollow.asset) 40; [BossEncounterResearch_2026-11-17.md](BossEncounterResearch_2026-11-17.md) 19, 130, 387. Memory note `safe-haven-boss-encounters`.

<a id="gap3-2"></a>**gap3-2. The Forward Camp promises "the night keeps away", but no raid creature cares about its light** (P1 · effort M · impact high · unverified (self-checked))
- Now: the kit says "rest inside it, and the night keeps away", but in raids nothing reads that light. Only home systems (night prowlers, home hunting, corruption nights) and the Lost avoid areas. In a raid its light only lifts the veil and fog and reveals a little map, so a player who trusts the text will be surprised.
- Elsewhere: in Don't Starve even the edge of a fire's light protects you, so a fire is a real promise ([wiki](https://dontstarve.wiki.gg/wiki/Charlie)). Darkest Dungeon's camp has explicit safety and a stated ambush risk (from knowledge).
- Do: choose one. (a) Recommended: raid creatures not already hunting you avoid the camp's own light circle, cleared once they are provoked, as night prowlers already do. Only the camp, not every light, so torches and lanterns don't change raid stealth. The provoked exception is needed, because the AI drops a chase when its target stands in avoided ground. (b) Or reword the text to what it does now.
- Evidence: [ForwardCampKit.asset](../Assets/_Project/Data/Items/ForwardCampKit.asset) 17; [FieldCamp.cs](../Assets/_Project/Scripts/Settlement/FieldCamp.cs) 4-6; [VisibilitySource.cs](../Assets/_Project/Scripts/Environment/Atmosphere/VisibilitySource.cs) 66-84; [NightProwlers.cs](../Assets/_Project/Scripts/Settlement/NightProwlers.cs) 193, 205-223; [MonsterTargeting.cs](../Assets/_Project/Scripts/AI/MonsterTargeting.cs) 95; [MonsterAI.cs](../Assets/_Project/Scripts/AI/MonsterAI.cs) 786.

<a id="gap3-3"></a>**gap3-3. The camp heals only you: not companions, freed people, the hound or co-op friends** (P2 · effort M · impact medium · unverified (self-checked))
- Now: a companion, a freed villager being escorted home or the hound in the circle gets nothing. In co-op the camp exists only in the placer's game, and the shard's exit appears only for its owner, though its text says "for whoever can hold it". The "everyone gathers at the fire" moment is lost.
- Elsewhere: Valheim's campfire rests every player sitting at it (from knowledge). Monster Hunter Wilds' pop-up camps are shared by the party and can be attacked (from knowledge).
- Do: (1) S: heal every friendly in the circle (player, companion, freed followers, hound, horse) at the same rate, with the list cached each second. (2) M: send the placement to friends as the co-op ground patches do, so each friend's game spawns the same camp and heals that friend locally. Whether friends also get the shard's exit is in section 5.
- Evidence: [FieldCamp.cs](../Assets/_Project/Scripts/Settlement/FieldCamp.cs) 31-37; [WoundTending.cs](../Assets/_Project/Scripts/Companions/WoundTending.cs); [CoopGround.cs](../Assets/_Project/Scripts/Multiplayer/CoopGround.cs) 6-11; [WaystoneShard.asset](../Assets/_Project/Data/Items/WaystoneShard.asset).

<a id="gap3-4"></a>**gap3-4. Kits appear instantly and anywhere, and the camp vanishes without warning** (P2 · effort S · impact medium · unverified (self-checked) · play first)
- Now: setting down a camp or shard has no animation, time or checks. It works mid-swing, mid-dodge, in water, on a steep slope (the prefab may float or sink on one side) and inside another exit's circle. Eating, by contrast, takes time and is refused while attacking, guarding or dodging. At 120 s the camp simply disappears.
- Elsewhere: Darkest Dungeon's camp is a deliberate stop, never mid-fight (from knowledge). Valheim's portal is built at a chosen spot ([Gamepressure](https://www.gamepressure.com/valheim/portals/zce2d1)).
- Do: make it a short, committed action like eating: about 1.5-2 s kneeling, interrupted by a hit (the kit is kept), refused while attacking, guarding or dodging. Snap it to the ground, and refuse deep water and steep slopes with a short line. In the camp's last 15 s, shrink the flames as a world cue. Check slopes with close-ups and in the game view.
- Evidence: [ItemInventory.cs](../Assets/_Project/Scripts/Items/ItemInventory.cs) 658-668; [PlayerEating.cs](../Assets/_Project/Scripts/Survival/PlayerEating.cs) 97-117; [FieldCamp.cs](../Assets/_Project/Scripts/Settlement/FieldCamp.cs) 25-28; [ExtractionPoint.prefab](../Assets/_Project/Prefabs/Raids/ExtractionPoint.prefab).

<a id="gap3-5"></a>**gap3-5. One camp heals six times a top draught, works in combat and stacks** (P2 · effort S · impact medium · unverified (self-checked) · play first)
- Now: 2% per second for 120 s is up to 240% of max health, while you fight inside it, and overlapping camps stack. The best draught (Radiant, tier IV) heals 40%. The camp is cheap and comes at the same tier. Its 5 m circle matches an exit's hold circle, so a held exit regenerates you, and four camps cover a whole Heartroot fight. Untested by hand.
- Elsewhere: Valheim's resting needs you to sit out of the fight (from knowledge). Darkest Dungeon's camp heals spend a fixed budget per camp (from knowledge).
- Do: don't retune before a playtest; add the log row first ([gap3-6](#gap3-6)). If draughts go unused or exit holds feel safe, heal only while no hostile is inside the circle, and let overlapping camps not stack. Keep the 120 s and the cheap cost.
- Evidence: [FieldCamp.cs](../Assets/_Project/Scripts/Settlement/FieldCamp.cs) 14, 37; `Prefabs/Raids/Forward Camp.prefab` 326-328; [ExtractionPoint.prefab](../Assets/_Project/Prefabs/Raids/ExtractionPoint.prefab) 230; [BossTryLog.cs](../Assets/_Project/Scripts/Playtest/BossTryLog.cs) 196 (camp healing isn't counted). Memory note `safe-haven-boss-encounters`.

<a id="gap3-6"></a>**gap3-6. Kits explain nothing in numbers, the shard calls itself "Extraction Beacon", and no log row records their use** (P3 · effort S · impact low · unverified (self-checked))
- Now: a kit's tooltip has no numbers, so you can't compare a camp (2 min, 5 m, 2%/s) with a draught, or know that the shard needs a hold and makes a call. The shard's exit announces "Extraction Beacon is lit!". No log row records setting a kit, and camps leave no trace.
- Elsewhere: ARC Raiders knew that 40% of playtest extractions used its key-bought hatch only because exits were measured ([MP1st](https://mp1st.com/news/embark-looking-to-change-the-raider-hatch-mechanics-in-arc-raiders-to-intensify-extraction-tension-following-overuse-by-players)).
- Do: (1) one short fact row on kit tooltips ("2 min · 5 m · heals 2%/s"; shard: "hold 30 s · the forest hears it"). (2) A shard variant of the exit prefab named "Waystone". (3) A KitPlaced log row (item, seconds left, stage, nearest open exit).
- Evidence: [ItemTooltipView.cs](../Assets/_Project/Scripts/UI/ItemTooltipView.cs) 898-901, 1141-1143, 1160-1178; [ExtractionPoint.prefab](../Assets/_Project/Prefabs/Raids/ExtractionPoint.prefab) 221; [ExtractionPoint.cs](../Assets/_Project/Scripts/Raids/ExtractionPoint.cs) 511, 519; [PlaytestLog.cs](../Assets/_Project/Scripts/Playtest/PlaytestLog.cs).

<a id="gap3-7"></a>**gap3-7. In overtime, the shard is an instant portal at your feet** (P3 · effort S · impact medium · unverified (self-checked) · play first)
- Now: when the raid clock runs out, every exit becomes a portal with no hold. A shard set down in overtime skips the 180 s race to a stone, which you chose as the risk of staying. Outside overtime the shard is balanced by its hold and call. It is late-game (Workshop V, Moonsilver, Life Orbs).
- Elsewhere: ARC Raiders tightened its key-bought Raider Hatch after 40% of playtest extractions used it ([MP1st](https://mp1st.com/news/embark-looking-to-change-the-raider-hatch-mechanics-in-arc-raiders-to-intensify-extraction-tension-following-overuse-by-players), [allthings.how](https://allthings.how/arc-raiders-extraction-elevators-hatches-and-timers-explained/)). Diablo II's Town Portal opens anywhere at once, which an extraction game must limit (from knowledge).
- Do: playtest first. If shards end most late overtimes, the shard's own exit variant ([gap3-6](#gap3-6)) keeps its hold in overtime, or takes about 1.5x the time. Keep "anywhere".
- Evidence: [ExtractionPoint.cs](../Assets/_Project/Scripts/Raids/ExtractionPoint.cs) 158, 239-243, 484-493; [RaidDirector.cs](../Assets/_Project/Scripts/Raids/RaidDirector.cs) 128-131. Memory note `safe-haven-raid-pacing`.

#### Remove / merge / simplify

None proposed.

<a id="gap4"></a>
### 4.4 Spirit bonds and folk courtesies

The critic's reason: this already is the "folk laws" layer that [enemies-9](#enemies-9) proposes as new. Treat a spirit right and it rewards you; chase the Huldra and she stays away. Any folk-law build should extend spirit bonds rather than add a FolkKind field beside them. It is built, unplayed and writes no log row.

| System | Status | What it does | Depth | Cost |
|---|---|---|---|---|
| The Nøkk's air | Built, unplayed | At night, standing still within 5 m of open still water: at 6 s the Nøkk's song plays, and at 28 s the air is learnt for good. Then fish bite 1.5x faster and the Nøkken leaves you be. | 2 | 2 |
| The Huldra's respect | Built, unplayed | Coming within 14 m of a Huldra glimpse counts as a chase. Letting her be twice in a row leaves 2-4 Huldra Silk. A chase resets her respect and keeps her away for 3 days. | 2 | 2 |
| Glimpses | Built, unplayed | Every 70-150 s, a 35% chance of a Hollowed Deer, the Huldra (dusk and night) or a Small Spirit appearing 18-26 m ahead of the camera. It watches, then sinks away. | 2 | 2 |
| Offering stones | Built, unplayed | Leaves the least filling food in your bag for The Forest's Favour: +10% gathering and +5% speed for 8 minutes, carried into raids. Each stone then rests 1,200 s (not saved). | 1 | 1 |
| The Nøkken and the Nøkken's Respect perk | Built, unplayed | A 6% chance, on a bite in still water, that the Nøkken drags you toward the deep. Fishing 40 offers the perk Nøkken's Respect. | 2 | 2 |
| Spirit places at home | Partial | Elder Cedar, Mother Maple, Drowned Stones, Tarn Shrine and the Wayfarer's Stones hint at spirits in their thoughts, but do nothing about them. | 1 | 1 |
| Raid-side courtesies | Built, unplayed | One-raid choices (the Open Barrow, the Forest's Warning, the Toll Troll, the Bridge Toll, the Wisps' Bargain). They remember nothing after the raid and don't touch spirit bonds. | 2 | 2 |

**Keep**
- Folklore as behaviour, not text: the Nøkk teaches its tune to the one who sits by the water at night, and the Huldra rewards those who let her go. The raid Huldra's journal advice ("Never follow her into the trees") states the same law. Year Walk builds folklore into its rules in the same way (from knowledge).
- Zero chores and zero HUD: nothing goes wrong if a stone is passed by, glimpses add no markers, and the favour uses the existing boon icon.
- Saved and co-op correct, and partly tested: gifts and the Huldra's memory live in the settlement state, and guest and host are kept apart.
- The world reacts to the Haven's state: blight brings hollowed deer more often and nearer home, and no glimpse appears during a fight.
- The world uses the stones: residents sit at them, and the raven reuses the "least food" rule.

#### Missing

<a id="gap4-2"></a>**gap4-2. No log rows for spirits, glimpses or offerings** (P1 · effort S · impact high · unverified (self-checked))
- Now: nobody can tell whether a player ever heard the Nøkk, learnt its air, saw or chased the Huldra, got Huldra Silk or used a stone. The existing "Spirits" row is the residents' morale, so a reader could mistake it for this system.
- Elsewhere: no comparison given.
- Do: add three rows, named apart from "Spirits": SpiritBond (Nøkk or Huldra: heard, learnt, let be n of 2, chased, gift), Glimpse (kind, distance from the portal, seen on screen, chased or left) and Offering (stone, food given, or refused). Cheap, and it makes every other finding here measurable.
- Evidence: [PlaytestLog.cs](../Assets/_Project/Scripts/Playtest/PlaytestLog.cs) 92-240; [PeopleDay.cs](../Assets/_Project/Scripts/People/PeopleDay.cs) 74; [PeoplePage.cs](../Assets/_Project/Scripts/Editor/Systems/PeoplePage.cs) 124; [SpiritBonds.cs](../Assets/_Project/Scripts/Environment/SpiritBonds.cs); [Glimpse.cs](../Assets/_Project/Scripts/Environment/Glimpse.cs); [OfferingStone.cs](../Assets/_Project/Scripts/Survival/OfferingStone.cs).

<a id="gap4-5"></a>**gap4-5. Nothing shows what the spirits remember** (P2 · effort M · impact medium · unverified (self-checked))
- Now: the Nøkk's air is announced in one message and never shown again. The Huldra's let-be count and her days away are invisible. You can't tell you have a bond, plan around it, or tell a friend. A co-op guest can't see the bond they carry home.
- Elsewhere: Ghost of Tsushima's Inari shrines say how many more are needed for the next charm slot ([wiki](https://ghostoftsushima.wiki.fextralife.com/Inari+Shrines)). Year Walk's encyclopedia makes its rules learnable before they bite (from knowledge).
- Do: a "Spirits that remember you" shelf on the Journal's Mechanics tab, built like the "Your animals" shelf: one card each for the Nøkk and the Huldra (picture, name, one line, a state as pips or "Gone from the woods a while"). Unknown spirits stay dim with a hint line. Nothing on the HUD. Future folk laws would appear here too.
- Evidence: [SpiritBonds.cs](../Assets/_Project/Scripts/Environment/SpiritBonds.cs); [PlayerFishing.cs](../Assets/_Project/Scripts/Fishing/PlayerFishing.cs); [JournalWindow.cs](../Assets/_Project/Scripts/Journal/JournalWindow.cs) 16-26; [AnimalJournal.cs](../Assets/_Project/Scripts/Journal/AnimalJournal.cs).

#### Improve

<a id="gap4-1"></a>**gap4-1. The Huldra judges luck, not courtesy** (P1 · effort S · impact high · unverified (self-checked))
- Now: the glimpse appears 20-26 m ahead of the camera (the top of the screen) whichever way you walk, and it counts as a chase at 14 m. Walking up-screen you close the gap in 1.2-2.4 s, often before you notice her, which resets her respect and banishes her for 3 days. Respect counts when her timer ends, even if she was hidden or never seen. Nothing teaches the rule first. She is rare (estimated, not measured: about 7% per try at dusk, only 240 m or more out, never from 08:00 to 17:30), so two respected meetings may take hours, and one accidental chase wipes them.
- Elsewhere: Breath of the Wild's Lord of the Mountain flees if approached carelessly, and its presence is signalled first (from knowledge). Ghost of Tsushima's fox dens make the courtesy explicit ([GamesRadar](https://www.gamesradar.com/ghost-of-tsushima-inari-shrines-fox-den)).
- Do: judge intent with what exists. (1) Count respect only if she was on screen for at least 2 s (the off-screen checks already exist). (2) Count a chase only if you close on her after she was on screen (moving toward her or running). (3) Add a noticing beat: she turns her head and the gone sound starts softly. (4) Optionally place her to the side of your movement. Keep the 3-day banishment, but let a resident tell it the next morning.
- Evidence: [GlimpseWatcher.cs](../Assets/_Project/Scripts/Environment/GlimpseWatcher.cs) 80-91; [BuildLivingWorld.cs](../AgentScripts/BuildLivingWorld.cs) 432, 529; [Glimpse.cs](../Assets/_Project/Scripts/Environment/Glimpse.cs) 66-71; [SpiritBonds.cs](../Assets/_Project/Scripts/Environment/SpiritBonds.cs) 56-65, 88-93; [PlayerMovementSettings.cs](../Assets/_Project/Scripts/Player/PlayerMovementSettings.cs) 17; [Huldra.asset](../Assets/_Project/Data/Monsters/Huldra.asset) 240-242.

<a id="gap4-3"></a>**gap4-3. The Nøkk's air is learnt by accident and deletes the Nøkken** (P2 · effort S · impact medium · unverified (self-checked))
- Now: anyone fishing at a still pond at night stands still for 28 s and learns the air without meaning to. From then on the Nøkken scare can never happen, and bites are 1.5x faster for good, in raids too. The song clip is 7.9 s and plays once at 6 s, so there are about 14 s of silence in which a 1.5 m step loses it. The ambient Nøkk uses the same sound, so "it plays to you" can't be told from the background.
- Elsewhere: Stardew Valley's permanent spirit rewards come from a deliberate offering, not from idling (from knowledge).
- Do: (1) make the tune last the whole window (chain the three clips, or learn when the tune ends at about 14 s), louder and nearer than the ambient one. (2) Teach the air only to someone who has met the Nøkken (the saved event exists), so the scare comes first; or after leaving food at the water. Your pick (section 5). (3) Keep the gift as it is.
- Evidence: [SpiritBonds.cs](../Assets/_Project/Scripts/Environment/SpiritBonds.cs) 22-24, 122-144; [BuildLivingWorld.cs](../AgentScripts/BuildLivingWorld.cs) 35, 796; [PlayerFishing.cs](../Assets/_Project/Scripts/Fishing/PlayerFishing.cs) 375, 414; [NokkenEncounter.cs](../Assets/_Project/Scripts/Fishing/NokkenEncounter.cs) 55-57.

#### Remove / merge / simplify

<a id="gap4-4"></a>**gap4-4. The Nøkken's Respect perk promises what only the spirit bond gives** (P2 · effort S · impact low · unverified (self-checked))
- Now: at Fishing 40 the perk says "The water spirit lets you be" but gives +8% Holy Resistance. The Nøkken deals Physical damage and is stopped only by the spirit gift, so a player who takes the perk for its words is still dragged under.
- Elsewhere: no comparison given.
- Do: merge: the perk grants the Nøkk's air if it is not learnt yet, and swaps Holy Resistance for something a fisher feels (bite speed). Or reword it. One rule, one owner (your bug guard "one fact, two owners").
- Evidence: [NokkensRespect.asset](../Assets/_Project/Data/Proficiencies/Perks/NokkensRespect.asset); [Fishing.asset](../Assets/_Project/Data/Proficiencies/Fishing.asset) 41; [NokkenEncounter.cs](../Assets/_Project/Scripts/Fishing/NokkenEncounter.cs) 224; [PlayerFishing.cs](../Assets/_Project/Scripts/Fishing/PlayerFishing.cs) 414.

<a id="gap4-6"></a>**gap4-6. Wire the spirit places, and teach the offering in the prologue** (P2 · effort S · impact medium · unverified (self-checked))
- Now: the places that hint at spirits do nothing about them ("Offerings, or thanks", "The water here is too still"). They have no sound, glimpses ignore places, and offerings work only at the 4 generic waystones. The prologue has a prop called "Offering Stone" that takes nothing, while the real verb sits on another prop at home with no hint.
- Elsewhere: Breath of the Wild's Korok offering plates teach the courtesy through the place itself (from knowledge).
- Do: mostly data. (1) Drowned Stones and Tarn Shrine play the Nøkk's song at night. (2) An optional "near place kind" bias, so the Huldra favours Elder Cedar and Mother Maple. (3) Make the prologue's Offering Stone take offerings (on the scene instance or a variant, not the shared prop, since place prefabs are also raid set pieces), with a companion leaving a berry and saying one line. (4) Optional: a resident now and then kneels and leaves a bite.
- Evidence: [HavenPlaceVerbs.asset](../Assets/_Project/Resources/HavenPlaceVerbs.asset) 16-38, 120-127, 168-175; `Prefabs/World/Props/Offering Stone.prefab`; [GlimpseWatcher.cs](../Assets/_Project/Scripts/Environment/GlimpseWatcher.cs) 15-34; [HavenExplorationReview_2026-11-19.md](HavenExplorationReview_2026-11-19.md) 297-301. Memory note `safe-haven-review-1119`.

<a id="gap4-7"></a>**gap4-7. Make the spirit bonds the folk-law ledger before any Old Ways build** (P3 · effort M · impact high · unverified (self-checked) · play first)
- Now: the Huldra's memory is two hard-coded fields kept in four places (state, view interface, save data and mapper), and each new spirit would add more. The Old Ways proposal (a FolkKind field) and [enemies-9](#enemies-9) would add laws beside it. Raid courtesies remember nothing after the raid. The Huldra's tiding (dew waters the fields) rolls whether she was respected or chased.
- Elsewhere: Don't Starve gathers every slight in one hidden ledger that pays out as Krampus (from knowledge). Stardew Valley's Junimo offerings visibly restore the town (from knowledge).
- Do: (1) turn spirit bonds into a per-spirit record (standing, away-until day, gifts) read from a small list of spirit definitions, and migrate the two old save fields. (2) If you answer D3 with yes, hang each Old Ways law on that ledger; a FolkKind tag only points at a spirit. (3) Let raid courtesies add standing, and add a tiding condition "spirit standing at least n". Critic: [enemies-9](#enemies-9) should extend this, not add a second store.
- Evidence: [SettlementState.cs](../Assets/_Project/Scripts/Settlement/SettlementState.cs) 555-596; [IHavenView.cs](../Assets/_Project/Scripts/Settlement/IHavenView.cs) 35-38; [SaveData.cs](../Assets/_Project/Scripts/Save/SaveData.cs) 114; [SaveMapper.cs](../Assets/_Project/Scripts/Save/SaveMapper.cs) 363-365; [GameDesignResearch_2026-11-17.md](GameDesignResearch_2026-11-17.md) 323-345; [SystemsGapReview_2026-11-19.md](SystemsGapReview_2026-11-19.md) 813-818; [TheHuldrasHerd.asset](../Assets/_Project/Data/Settlement/Tidings/TheHuldrasHerd.asset); [HavenTidingDefinition.cs](../Assets/_Project/Scripts/Settlement/HavenTidingDefinition.cs).

<a id="gap4-8"></a>**gap4-8. The offering's "once a day" is per stone and resets on every Haven load** (P3 · effort S · impact low · unverified (self-checked))
- Now: each stone's rest timer is its own and is not saved. Every homecoming reloads the Haven and resets all 4 stones. Since the favour carries into raids, "once a day" is really "once before every raid, for one berry", a pre-portal routine. The tooltip calls 1,200 s "about a day", but a day is 24 minutes (1,440 s).
- Elsewhere: no comparison given.
- Do: one favour per player per Haven day across all stones, saved with your Haven data as the Huldra's memory is. Or declare it a deliberate pre-raid ritual and say so in the text.
- Evidence: [OfferingStone.cs](../Assets/_Project/Scripts/Survival/OfferingStone.cs) 5-7, 23-24, 36, 56-72; [PlayerBoons.cs](../Assets/_Project/Scripts/Survival/PlayerBoons.cs) 5, 79, 161; `Data/Environment/Safe Haven Day Night.asset` 15.

## 5. Open questions for you

These are the decisions the findings wait on. Each group's own questions were merged. Where a group's question disagreed with its reviewer or the critic, the reviewed view is used. Questions about dropped findings are left out (see section 6). The most decision-relevant come first.

### Your answers (2026-12-10, from the answer page)

| # | Answer | What it means for the work |
|---|---|---|
| Bugs | Fix them after the measurements | The loss and save bugs (items-4, people-v1, coop-1, coop-v2, coop-v1) are prepared off the live project and merged after the Unity 6.7 measurements. quests-v1 is dropped (see 4). |
| 1 | Partly: fix the bugs, keep the queue going | No play-and-tune pause. The queue and the answers below go ahead. |
| 2 | This order | The playtest order stands as recommended. |
| 3 | Keep the bag as it is: a full bag is a reason to go home | No Quick Loot build, no earlier Traveller's Pack, no swap offer. The overflow bug (items-4) is still fixed. |
| 4 | No change | Your note: a death must not stop the story, and it doesn't: dying on the first raid just means trying again. Checked: `QuestObjective` only skips a death (it counts extractions), so the quest waits, it never fails. mustExtract stays; QuestRedesign line 182 is superseded. No gentler first-visit mix, no grace. |
| 5 | Start deep dive 2 now | Written from the clean sessions, fresh starts and the friends' 11-22 CSVs. |
| 6 | As recommended | Customs no longer offered at rank-up (behind a setting); the oath is the rank's one pick; one ceremony card when rank and portal tier come together. |
| 7 | As recommended | The picks page comes back; you write each skill's rank 10 card first. |
| 8 | No toll: fight only | "Pay the toll" is not built. |
| 9 | Both | A one-page Act III outline and ending for your approval; the portal speaks 10-15 lines on raids, with a switch in Options › Audio. |
| 10 | The option, All by default | Gameplay › Enemy Outlines (All / Near 18 m / Hunting only). |
| 11 | Keep the exploring distance, A/B it | Fights keep 14-28 m; the old pull-in stays as a switch for the A/B. |
| 12 | Count first | Fix the card timer, count one real homecoming, build a queue only if there are more than about five notices. |
| 13 | Wall mending now, the rest after the test | A Keeper rule mends walls at dawn, on by default; deep dive 4 after the war-band playtest. |
| 14 | 24 game hours and new moves | The rematch wait runs on game hours; each boss gets one or two new moves for rematches. |
| 15 | As recommended | Cap at about 2.5x, ranks add moves, two escapes in a life; weaknesses after one hand-played encounter. |
| 16 | Yes, at 50% | Empowering moves to a higher-tier piece at half the levels' cost there. |
| 17 | One main two-hander per tier | Settles TODO 416; a dagger at tier III first; other new tier III-V items wait. |
| 18 | Short form, after the logs | Folk laws once log rows show players meeting the spirit bonds. |
| 19 | As recommended | Rank-up lines first, drafted for you before any voicing; then Trusted and Sworn scenes. |
| 20 | Picked: one announcement per creature, Readiness + one home log, the perk tag, the Runt's theft to the Tusse, recipe chips | Not picked: the homecoming greeting, Omens from the first extraction, stags out of home hunting, the grid change, renaming the raid runes. |
| 21 | As recommended | Recovery rumours never take a base slot; the hound follows the companion's rule; solo help-up later. |
| 22 | As recommended | Meals saved with their time left; the sauna buff lasts until the next raid ends; crops in season +1 waits until the fields are played once. |
| 23 | Not yet | No own Steam App ID for now. |
| 24 | As recommended | No Waystone Shard in encounter raids; the camp's "night keeps away" only for creatures not yet hunting, inside its circle; co-op friends see, heal in and may extract at your camp. |
| 25 | As recommended | Worked-place yields come home with the worker; a first lookout at the Raven Stair; the skill page names the place first; the Nøkk's air only after meeting it; Nøkken's Respect gives the air and bite speed; the offering's favour once per Haven day per player, saved. |

1. **A play-and-tune stretch?** Should new player-facing systems pause until a fresh Campaign run reaches the Heartroot ([whole-3](#whole-3))? This pauses the keep-going queue, so it is your call.
   *Recommended:* yes. Allowed during the stretch: the one logging batch first ([whole-v2](#whole-v2), [combat-v1](#combat-v1)), fixes for bugs that lose items or progress, the first-raid change and data-only tuning from the logs.

2. **Which playtests, in what order?**
   *Recommended:* (1) the first three raids of a fresh game; (2) a matched-tier combat session with one bow raid, one staff raid and two logged Heartroot tries, one by you and one by a friend who isn't told the tricks ([combat-1](#combat-1), [combat-7](#combat-7), [enemies-3](#enemies-3)); (3) a hands-off Haven soak on a copy of Hakon's journey, then a 60-90 minute Haven session with a checklist ([people-1](#people-1)); (4) defence; (5) companions; (6) one tier III session from a copy of Hakon's save ([progression-v3](#progression-v3)). Play the Moss Marsh and tier III before any fourth biome. Fit in a real controller session ([coop-10](#coop-10)) and a second co-op evening when it suits.

3. **The full bag: a reason to go home, or a wall to remove?** Full bags end raids at about half the clock. Three proposals add carry space: the Traveller's Pack at an hour-1-2 station ([whole-v1](#whole-v1)), swap-worthy late finds ([whole-2](#whole-2)) and the companion taking a cart ([companions-1](#companions-1)). This is your deep-dive item 7.
   *Recommended:* decide after one measured build: Quick Loot on for that build only, Rough Hide stacks of 50, and "never opened" logged apart from "no room" ([raids-1](#raids-1)). The groups lean toward keeping the bag a choice, not a wall: first a one-picture swap offer inside the loot window and compact late finds, then the earlier Traveller's Pack. The overflow bug ([items-4](#items-4)) is fixed either way.

4. **The first raid.** (a) May the first gold quest count any return through the portal ("come back through the portal"), so that a death no longer stalls the story ([quests-v1](#quests-v1))? (b) If the first raids are still deadly when retested on the 12-03 build, may the first Misty Woods visit use a gentler mix until the first extraction (wolves and one Root Guardian, as GDD 21.4 says) ([whole-1](#whole-1))? (c) Later: a one-time grace for a first fall, and should Gentle soften raid deaths ([raids-2](#raids-2))?
   *Recommended:* (a) yes, now. (b) yes, after the retest, for the first visit or two only; from raid 3 the biome is as made, so death stays something to fear. (c) not before (b) has been tried. A softer Gentle would reverse your 11-22 "raids stay as they are". The first raid's own story beats ([quests-v2](#quests-v2)) come after the retest.

5. **Start deep dive 2 (the first two hours) now?** The playtests it was waiting for now exist.
   *Recommended:* yes. Measure only on your clean sessions and fresh starts plus the friends' 11-22 CSVs (the 11-27 log mixes probes and cheats), and add one fresh Campaign run by a friend. The dive then decides: whether a rescue's gate quest may be capped at "built and used once" while you keep one person at a time ([quests-2](#quests-2), [whole-4](#whole-4)); idle home time ([whole-6](#whole-6)); a "join now, walk the prologue later" path for a new co-op friend ([coop-4](#coop-4)); and a "Begin at the Haven" skip for returning players ([coop-6](#coop-6)).

6. **One pick per rank: customs and oaths.** At Hamlet, Village and Haven you now get both a custom (a number trade, offered only in the Keeper's view) and an oath ([people-2](#people-2), [building-3](#building-3), [whole-8](#whole-8)).
   *Recommended:* stop offering new customs at rank-up, behind a settings switch, and keep the code, the data and the customs already settled in saves. The oath is the rank's one pick. If you want customs back, they return as rule changers that a person brings at a homecoming. Leave Feast Nights where they are. When a rank and a portal tier come in the same homecoming, show one ceremony card.

7. **Skill rank cards** ([progression-1](#progression-1)). Ranks 10, 30 and 50 still pay only in numbers, and the work waits on your text.
   *Recommended:* bring the picks page back and write each skill's rank 10 card first; at the measured pace rank 10 matters most. Agents build Melee 10 and 20 from your text once you mark them "keep", using the Sneaking route, and draft nothing from the rejected 12-01 list. Play Sneaking's ladder next session as proof of the template.

8. **The Brukam's toll.** On 11-17 you chose "fight or pay" for the bridge, but only the fight was built ([enemies-1](#enemies-1), [quests-v3](#quests-v3)).
   *Recommended:* confirm in one line, then build "Pay the toll" (Hearth Ember and Life Orbs) as a second gate choice that opens the Marsh without Mountain Leap. Paying skips the boss's loot and module, so fighting still pays best. Build it together with the Brukam's own moves.

9. **The story's ending, and the portal's voice** ([quests-5](#quests-5), [progression-6](#progression-6), [whole-11](#whole-11), [quests-9](#quests-9)).
   *Recommended:* yes to a one-page Act III outline and ending now, for your approval, built only after the middle is tuned. End the story at the Hallowed portal (tier V open) and the second great boss; tier V mastery, omen records and skill ranks 40-50 become the post-game Haven. Decide whether Frost Peaks is needed once the outline is agreed. Ask Q7 (Hades-style bounties for omens, [progression-7](#progression-7)) again after a tier III-IV playtest. The portal may speak 10-15 lines on raids (arrival after the first visit, danger stages, an exit lit, overtime), each at most once a raid, never over dialogue, with a switch in Options › Audio.

10. **Enemy outlines through cover** ([combat-3](#combat-3)). Every enemy within 35 m is outlined through trees, rocks and mist, as you asked on 11-01.
    *Recommended:* add Gameplay › Enemy Outlines (All / Near 18 m / Hunting only), with All as the default until you pick one after a sneaking session. "Through trees but not rock" is bigger work (M) and can wait.

11. **The combat camera** ([combat-2](#combat-2)). Should fights keep the exploring distance (14-28 m) instead of pulling in to 12-20 m?
    *Recommended:* confirm in one line, then A/B it in the combat session, judged from the top-down camera. After that session, decide on a buildable straw target ([combat-10](#combat-10)) and three Cauldron throwables ([combat-9](#combat-9)). Change the dodge cooldown or the ambush factor only if the new log rows show many refused dodges or few sneak openers ([combat-5](#combat-5), [combat-8](#combat-8)).

12. **One order for the homecoming** ([coop-3](#coop-3), [quests-8](#quests-8)). The two proposals order the coming-home messages differently.
    *Recommended:* first fix the hidden card's timer ([coop-v1](#coop-v1)) and count the notices in one real homecoming. If a return carries more than about five, build one queue that shows one card at a time, in the order from quests-8: story first, then people, then goods, with Tidings and traders saved for a quiet return.

13. **Deep dive 4: the defence loop** ([whole-9](#whole-9), [building-2](#building-2), [building-7](#building-7), [building-8](#building-8)).
    *Recommended:* run it after the war-band playtest. Then decide: should a fall inside the ward cost lessons (whole-9 proposes not); should breaches grow with the portal tier and bring the new biomes' creatures (decision 8.6); should breach wins 3-6 each open a defence step; and should the war band's edge arrow (older than your 12-07 "no new HUD markers" rule) stay, become an option (on by default during breaches) or move to the minimap. A Keeper rule that mends walls at dawn, on by default ([building-10](#building-10)), needn't wait.

14. **The boss rematch wait (Q3)** ([enemies-10](#enemies-10)). The 24-hour wait is your 11-17 decision; only "real or game hours" is open.
    *Recommended:* 24 game hours (as R7 recommended), plus one or two new moves per boss for rematches. An offering at the gate would come on top of the wait and would challenge your 11-17 call.

15. **How strong may the Lost become?** ([enemies-2](#enemies-2), [enemies-v1](#enemies-v1), [enemies-5](#enemies-5))
    *Recommended:* cap a Lost One's own multiplier at about 2.5x its body's health (before the raid tier), let ranks add moves instead of health, and limit its escapes (for example two in its life). Give each one weakness tied to its past life, learned through a companion, the Norns' Well or the Seeker's Lodge, but only after one Lost encounter has been played by hand.

16. **Reforging (Q5)** ([items-3](#items-3)). May empowering move onto a higher-tier piece at the altar?
    *Recommended:* yes, at 50% of the levels' cost at the new tier (SystemsGapReview #12). In your run you empowered tier I-II pieces that iron then replaced. The alternative: carry over one level less.

17. **Weapon families** ([items-2](#items-2)). Every family at every tier, or one main two-hander per tier?
    *Recommended:* one main two-hander per tier (this settles TODO 416), with the others given a clear trade-off. Fill the one-handed families, the spear and the staff, starting with a dagger at tier III. Hold other new tier III-V items until the tier I-II item loop is tuned.

18. **D3: the Old Ways as folk laws** ([enemies-9](#enemies-9), [gap4-7](#gap4-7)).
    *Recommended:* yes in short form, but only after new log rows show players meeting the two spirit bonds that already exist ([gap4-2](#gap4-2)). Build the laws on the spirit bonds, turned into a per-spirit ledger, not on a separate FolkKind store. First laws: "steel binds the hidden folk" (which also counters the Tusse's theft) and "trolls stiffen at dawn". Killing raid Huldras should not touch the home Huldra; let the journal state the one law they share: never follow her.

19. **D4: bond tales** ([people-5](#people-5)).
    *Recommended:* yes. Start with each person's own rank-up lines (10 of 11 are empty), then short home scenes at Trusted and Sworn, Gunnar and Hild first, with drafts to you before any voicing. Small personal asks at Sworn, built from existing deed and rumour pieces, come later.

20. **Which shortlist merges and renames may go ahead?** (section 1)
    *Recommended:* now: one announcement per creature ([companions-6](#companions-6)), the "Readiness" rename and one saved home log ([coop-12](#coop-12), [people-9](#people-9)), and a perk tag that isn't "Technique" ([progression-5](#progression-5)). After the relevant playtest: the Runt's theft moves to the Tusse ([enemies-8](#enemies-8)), recipe chips ([items-8](#items-8)), a homecoming greeting in place of daily pats and grooms, with idle loss kept ([companions-8](#companions-8)), Omens offered from the first extraction at each tier ([raids-7](#raids-7)) and stags out of home hunting ([gap2-3](#gap2-3)). The Who-does-what grid: keep it as an optional overview, or make it read-only ([whole-10](#whole-10)). Give raid runes another family name only if no voice line names them ([items-11](#items-11)).

21. **Companion and beast rules** ([companions-2](#companions-2), [companions-4](#companions-4)).
    *Recommended:* fix now: recovery rumours never take a base rumour slot. Proposal: the hound follows the companion's rule (alive and up means it finds its way home), while the horse keeps its own, since its bags are the stake. A solo help-up only as a once-a-raid Sworn pick for Shield and Support people, replacing a number pick, and only after the Hearth-Tree and dove rows exist ([raids-9](#raids-9)).

22. **Seasons, fields and boons** ([survival-7](#survival-7), [survival-6](#survival-6), [survival-2](#survival-2)).
    *Recommended:* after the fields are played once, crops in season give +1; no winter rest and no dying crops by default. Save meals with their time left across save and quit (tonics, the sauna and Well Rested stay session-only). The sauna's Warmed Through lasts until the next raid ends, as Well Rested does, weighed against the count of safety nets ([raids-9](#raids-9)).

23. **A Steam App ID of its own?** App 480 shows friends "Spacewar", blocks "Join Game" from the friends list, and rules out Steam Input glyphs, a custom presence line and Steam Playtest ([coop-4](#coop-4), [coop-10](#coop-10)).
    *Recommended:* yes, before the next co-op round with friends. Until then, itch builds and in-game invites. A shared Haven for a steady group: not now; play the visiting model more and revisit with deep-dive item 5.

24. **Field kits** ([gap3-1](#gap3-1), [gap3-2](#gap3-2), [gap3-3](#gap3-3), [gap3-5](#gap3-5)).
    *Recommended:* refuse the Waystone Shard in any encounter raid, as the Hearth-Tree oath already is. Make the Forward Camp's "night keeps away" real only for creatures not already hunting you, and only inside the camp's own circle. In co-op, every friend sees your camp and heals in it, and may extract at your shard's exit, each on their own game. Camps stay allowed in boss arenas, and camp healing stays as it is, until a playtest logs kit use.

25. **The home land and its spirits** ([gap1-6](#gap1-6), [gap1-1](#gap1-1), [gap1-2](#gap1-2), [gap4-3](#gap4-3), [gap4-4](#gap4-4), [gap4-8](#gap4-8)).
    *Recommended:* worked-place yields come home with the worker. The first lookout comes in the first hour, at the Raven Stair. The ability lore items keep both sources, but the skill page names the land's place first. The region arcs keep waiting on the horse quest (your 11-27 rule) unless taming takes more than about two homecomings in the next playtest. The Nøkk teaches its air only after you have met the Nøkken. Nøkken's Respect grants the air and gives bite speed instead of Holy Resistance. The offering's favour is once per Haven day per player, and saved.

## 6. Checked and dropped

The reviewers dropped 11 findings. They are not counted in the report's totals.

- **raids-8. A held portal stays open all raid** — refuted. The log doesn't show players holding a door early and then roaming. In the 20 raids that lit an exit, the last exit lit came 22-127 s before the end (median about 49 s, hold included). Your 11-27 call stands.
- **items-5. Slots run out long before weight** — refuted. You set the 10 slots on 12-01, and most rows the analyst used were recorded at 8. In the latest raids, weight was at 80% or more in 4 of the 6 full-bag endings, which is what the GDD intends from tier II.
- **items-6. Essence is left on half the bodies** — already decided. You ruled twice: every body opens the loot window (11-28), and Quick Loot is an option, off by default (12-08). "Take all" already empties every body within 6 m, and the log can't show the "half" figure.
- **survival-3. At home, hunger and thirst are upkeep, not choices** — deferred. This is deep dive 6, which you put off until after more playtests. Its measuring idea (hunger notices and meals at home against raids) is input for that dive.
- **whole-12. The player's own needs add chores that hold no choice** — deferred. Also deep dive 6, with little data (46 drinks at water). Auto-drink and the 10-minute meal hold already soften it.
- **building-6. Later breaches come on a counter, not from your own big steps** — deferred. How often breaches come is deep dive 4, and the war band is unplayed.
- **companions-9. 8 of 11 companions can never become Oathbound** — deferred. You chose three personal quests first (Eirik, Ingrid, Runa), the rest after playing those.
- **progression-4. Tier I lasts 4.5-7 hours against a 90-120 minute design** — deferred to deep dive 2. Its numbers were also off: 90-120 minutes is the whole Early phase, not tier I, and the 439-minute figure comes from a mixed log.
- **progression-10. Ultimates come by lottery** — already decided. Finding them by exploring was your 11-27 request, and the parts asked for already exist (no duplicates, a sure first one, dark cards that say where each is learned).
- **coop-11. Co-op difficulty may need pressure, not only health** — deferred. Co-op scaling is deep dive 5. Today only health grows per friend fighting. Bring it back after a 3-4 player raid.
- **coop-13. V does two jobs depending on where you stand** — already decided. Quick Stack on V anywhere in the ward is your Palworld-style choice (11-15, 11-20), and the bag window already has a Store button. One narrow fix fits that decision: with an empty bag, V does nothing at all at home.

**Parts dropped inside kept findings** (the finding stays, but the reviewer removed or changed a part):
- [combat-8](#combat-8): no outright kill from a sneak opener; only a higher ambush factor.
- [combat-3](#combat-3): "outlined through trees but not through rock" moved to later (M).
- [coop-4](#coop-4): a custom Steam presence line isn't possible on App 480.
- [coop-5](#coop-5): no new New Game card; the Death Rules choice is already there.
- [people-2](#people-2): Feast Nights are not folded into the Mead Hall.
- [companions-8](#companions-8): idle bond loss stays.
- [enemies-11](#enemies-11): no rename of the lost-companion rumour.
- [enemies-10](#enemies-10): the boss wait stays (your 11-17 call); only real or game hours is open.
- [progression-1](#progression-1): no cards drafted from the rejected 12-01 list.
- [progression-2](#progression-2): the level-30 gate is your own pick; only its level can be tuned.

**Group questions left out of section 5** because they concern dropped findings or settled calls: weight against slots (items-5), essence flowing to you as you pass (items-6), the held portal guttering (raids-8), home hunger and thirst (survival-3), breaches from your own big steps (building-6) and the V key (coop-13).

## 7. Method and sources

**How the analysis ran**
1. Twelve group analysts. Each read the code, the GDD, ARCHITECTURE.md, the review docs in `Docs/`, the memory notes and the playtest logs for one group of systems, then compared them with similar games.
2. One skeptical reviewer per group. The reviewer checked every finding against the code and against your past decisions, and marked it confirmed, adjusted or dropped. Reviewers also added findings of their own.
3. One critic across all groups. It looked for duplicates, contradictions, the best moves, a removal shortlist, what to play first and systems nobody covered.
4. Four late analysts for the systems the critic found uncovered (section 4). Each checked their own claims; no second reviewer ran.

**Numbers**
- All 12 groups finished; none failed.
- 177 findings in the report: 147 reviewed findings in section 3 (41 confirmed, 86 adjusted, 20 added by reviewers) and 30 self-checked findings in section 4.
- 11 findings dropped (section 6).

**Caveats**
- No playtest was run for this analysis.
- The 11-27 to 12-08 log (`20261127-202056`) mixes agent probes and your cheat session 19. The only clean long run is `20261121-151353` (304 min, no cheats). The reviewers flag where a figure depends on the mixed log.
- "(from knowledge)" marks a claim about another game that had no source link. Treat it as the analyst's memory of that game. One late analysis ran out of web-search budget (gap4-1's Breath of the Wild claim).
- The critic wrote the Top 15 and the shortlist before section 4 existed. Stags in home hunting ([gap2-3](#gap2-3)) were added to the shortlist afterwards.
- Line numbers in the evidence are from the 12-10 working tree and may drift.
- A few system rows had no status from the analyst; they say "Unknown" or "Not stated". Reviewers' corrections to system rows appear as "Reviewer" notes.

**Project sources:** `Docs/GameDesignDocument.md`, `Assets/_Project/Scripts/ARCHITECTURE.md`, the dated review and research docs in `Docs/`, the memory notes (named as `safe-haven-...`), the playtest CSVs in `%USERPROFILE%/AppData/LocalLow/DefaultCompany/Safe Haven/Playtests/` and the git history.

**Outside sources, by game** (only links that appear in this report):

- **Against the Storm**: [eremitegames.com › progression-update](https://eremitegames.com/progression-update/), [gamedeveloper.com › how-against-the-storm-managed-to-mix-city-buildi](https://gamedeveloper.com/business/how-against-the-storm-managed-to-mix-city-building-and-roguelite-play), [wiki.hoodedhorse.com › Resolve](https://wiki.hoodedhorse.com/Against_the_Storm/Resolve)
- **ARC Raiders**: [allthings.how › arc-raiders-extraction-elevators-hatches-and-tim](https://allthings.how/arc-raiders-extraction-elevators-hatches-and-timers-explained/), [gamesradar.com › arc-raiders-electromagnetic-storms](https://www.gamesradar.com/games/third-person-shooter/arc-raiders-electromagnetic-storms), [allthings.how › arc-raiders-safe-pockets-increase-slots-and-keep](https://allthings.how/arc-raiders-safe-pockets-increase-slots-and-keep-loot-on-death), [pockettactics.com › speranza](https://www.pockettactics.com/arc-raiders/speranza), [mp1st.com › embark-looking-to-change-the-raider-hatch-mechan](https://mp1st.com/news/embark-looking-to-change-the-raider-hatch-mechanics-in-arc-raiders-to-intensify-extraction-tension-following-overuse-by-players)
- **Baldur's Gate 3**: [bg3.wiki › Approval](https://bg3.wiki/wiki/Approval), [pcgamer.com › baldurs-gate-3-multiplayer-co-op-guide](https://pcgamer.com/baldurs-gate-3-multiplayer-co-op-guide)
- **Bellwright**: [pcgamesn.com › new-update-steam](https://www.pcgamesn.com/bellwright/new-update-steam), [steamcommunity.com › 4361250264575076136](https://steamcommunity.com/app/1812450/discussions/0/4361250264575076136), [pcgamesn.com › early-access-impressions](https://www.pcgamesn.com/bellwright/early-access-impressions), [vaporlens.app › bellwright](https://vaporlens.app/app/1812450/bellwright)
- **Cult of the Lamb**: [pcgamer.com › cult-of-the-lamb-woolhaven-presented-a-great-opp](https://www.pcgamer.com/games/roguelike/cult-of-the-lamb-woolhaven-presented-a-great-opportunity-to-make-the-game-harder-but-the-devs-promise-they-werent-necessarily-trying-to-stress-players-out), [gamedeveloper.com › interview-corralling-the-inherent-cuteness-of-cu](https://gamedeveloper.com/design/interview-corralling-the-inherent-cuteness-of-cult-of-the-lamb), [pcgamer.com › cult-of-the-lamb-followers](https://pcgamer.com/cult-of-the-lamb-followers), [pcgamer.com › cult-of-the-lamb-doctrines](https://pcgamer.com/cult-of-the-lamb-doctrines), [cultofthelamb.wiki.gg › Story](https://cultofthelamb.wiki.gg/wiki/Story), [techraptor.net › cult-of-lamb-quest-guide](https://techraptor.net/gaming/guides/cult-of-lamb-quest-guide), [cult-of-the-lamb.fandom.com › Temple](https://cult-of-the-lamb.fandom.com/wiki/Temple)
- **Dark and Darker**: [shacknews.com › pick-locks-dark-and-darker](https://shacknews.com/article/134147/pick-locks-dark-and-darker), [darkanddarker.wiki.spellsandguns.com › Escape_Portal](https://darkanddarker.wiki.spellsandguns.com/Escape_Portal), [darkanddarker.wiki.spellsandguns.com › Portals](https://darkanddarker.wiki.spellsandguns.com/Portals)
- **Darkest Dungeon**: [steamcommunity.com › 1696045708647193695](https://steamcommunity.com/app/262060/discussions/0/1696045708647193695), [darkestdungeon.wiki.gg › Expedition](https://darkestdungeon.wiki.gg/wiki/Expedition), [darkestdungeon.wiki.gg › Quirk](https://darkestdungeon.wiki.gg/wiki/Quirk), [gamespot.com › 1900-6416354](https://gamespot.com/reviews/darkest-dungeon-review/1900-6416354/), [techraptor.net › darkest-dungeon-narrator](https://techraptor.net/gaming/features/darkest-dungeon-narrator)
- **Deep Rock Galactic**: [deeprockgalactic.wiki.gg › Mission](https://deeprockgalactic.wiki.gg/wiki/Mission)
- **Diablo IV**: [sportskeeda.com › how-get-evade-charges-diablo-4](https://www.sportskeeda.com/mmo/how-get-evade-charges-diablo-4), [icy-veins.com › helltide-mystery-chest-locations](https://www.icy-veins.com/d4/guides/helltide-mystery-chest-locations/), [icy-veins.com › legendary-aspects-codex-of-power-guide](https://www.icy-veins.com/d4/guides/legendary-aspects-codex-of-power-guide/), [windowscentral.com › diablo-4-dev-sheds-light-on-campaign-co-op-progr](https://www.windowscentral.com/gaming/diablo-4-dev-sheds-light-on-campaign-co-op-progression-party-scaling)
- **Don't Starve**: [dontstarve.wiki.gg › Charlie](https://dontstarve.wiki.gg/wiki/Charlie), [dontstarve.wiki.gg › Winter](https://dontstarve.wiki.gg/wiki/Winter)
- **Dragon's Dogma 2**: [escapistmagazine.com › dragons-dogma-2-stamina-and-weight-system-explai](https://www.escapistmagazine.com/dragons-dogma-2-stamina-and-weight-system-explained/), [primagames.com › how-pawn-commands-work-in-dragons-dogma-2](https://primagames.com/tips/how-pawn-commands-work-in-dragons-dogma-2)
- **Dredge**: [casualgameguides.com › night-panic-aberrations-explained](https://casualgameguides.com/walkthroughs/dredge/night-panic-aberrations-explained), [gameplay.tips › dredge-encyclopedia-guide](https://gameplay.tips/guides/dredge-encyclopedia-guide.html)
- **Elden Ring**: [eldenring.wiki.gg › Stance](https://eldenring.wiki.gg/wiki/Stance), [eldenring.wiki.fextralife.com › Oil+Pot](https://eldenring.wiki.fextralife.com/Oil+Pot), [eldenring.wiki.gg › Guard_Counter](https://eldenring.wiki.gg/wiki/Guard_Counter), [eldenring.fandom.com › Torrent](https://eldenring.fandom.com/wiki/Torrent)
- **Enshrouded**: [enshrouded.wiki.gg › Flame_Altar](https://enshrouded.wiki.gg/wiki/Flame_Altar), [enshrouded.com › enshrouded-forging-the-path-is-live](https://enshrouded.com/en-US/news/enshrouded-forging-the-path-is-live), [destructoid.com › how-to-get-rested-buff-in-enshrouded](https://www.destructoid.com/how-to-get-rested-buff-in-enshrouded/), [allthings.how › enshrouded-every-food-and-potion-buff-and-durati](https://allthings.how/enshrouded-every-food-and-potion-buff-and-duration/), [xgamingserver.com › enshrouded-base-building-guide](https://xgamingserver.com/blog/enshrouded-base-building-guide/), [sportskeeda.com › enshrouded-flame-altar-upgrade-levels](https://www.sportskeeda.com/mmo/enshrouded-flame-altar-upgrade-levels), [allthings.how › enshrouded-1-0-max-level](https://allthings.how/enshrouded-1-0-max-level/), [enshrouded.com › on-quest-progression](https://enshrouded.com/en-US/news/on-quest-progression), [enshrouded.zendesk.com › 19191581489309-Server-Roles-Configuration](https://enshrouded.zendesk.com/hc/en-us/articles/19191581489309-Server-Roles-Configuration), [allthings.how › enshrouded-1-0-all-ancient-spire-locations](https://allthings.how/enshrouded-1-0-all-ancient-spire-locations/), [allthings.how › enshrouded-1-0-why-crafting-depends-on-rescuing-](https://allthings.how/enshrouded-1-0-why-crafting-depends-on-rescuing-craftspeople/)
- **Escape from Tarkov**: [afkgaming.com › everything-about-secure-containers-in-escape-fro](https://afkgaming.com/esports/guide/everything-about-secure-containers-in-escape-from-tarkov), [guildorder.com › trader-loyalty-system](https://guildorder.com/games/tarkov/wiki/trader-loyalty-system)
- **Frostpunk 2**: [sportskeeda.com › all-outposts-resource-deposits-frostlands-frostp](https://sportskeeda.com/esports/all-outposts-resource-deposits-frostlands-frostpunk-2)
- **Ghost of Tsushima**: [gamesradar.com › your-horse-cant-die-in-ghost-of-tsushima-and-wer](https://www.gamesradar.com/your-horse-cant-die-in-ghost-of-tsushima-and-were-eternally-grateful), [espn.com › how-made-world-ghost-tsushima](https://www.espn.com/esports/story/_/id/29524519/how-made-world-ghost-tsushima), [ghostoftsushima.wiki.fextralife.com › Inari+Shrines](https://ghostoftsushima.wiki.fextralife.com/Inari+Shrines), [gamesradar.com › ghost-of-tsushima-inari-shrines-fox-den](https://www.gamesradar.com/ghost-of-tsushima-inari-shrines-fox-den)
- **Gord**: [exputer.com › gord](https://exputer.com/reviews/gord/), [pcgamer.com › gord-review](https://www.pcgamer.com/gord-review/), [vaporlens.app › gord](https://vaporlens.app/app/1351210/gord)
- **Grim Dawn**: [grimdawn.com › the-hunt-for-loot](https://www.grimdawn.com/guide/items/the-hunt-for-loot)
- **Grounded**: [dotesports.com › all-milk-molar-locations-in-grounded](https://dotesports.com/general/news/all-milk-molar-locations-in-grounded)
- **Hades / Hades II**: [digitaltrends.com › hades-2-one-change-i-want](https://digitaltrends.com/gaming/hades-2-one-change-i-want), [rpgsite.net › 10287-hades-pact-of-punishment-heat-modifiers-an](https://rpgsite.net/feature/10287-hades-pact-of-punishment-heat-modifiers-and-how-to-maximize-your-rewards), [gamepressure.com › z6d9c6](https://www.gamepressure.com/hades/charons-obol-nectar-and-darkness/z6d9c6), [hades.fandom.com › Hades_II](https://hades.fandom.com/wiki/Gameplay_mechanics/Hades_II), [supergiantgames.com › hades-welcome-to-hell-update-patch-notes](https://www.supergiantgames.com/blog/hades-welcome-to-hell-update-patch-notes/), [gamedeveloper.com › how-supergiant-weaves-narrative-rewards-into-i-h](https://gamedeveloper.com/design/how-supergiant-weaves-narrative-rewards-into-i-hades-i-cycle-of-perpetual-death), [saschb2b.github.io › death-as-narrative](https://saschb2b.github.io/game-mechanics/games/hades/death-as-narrative), [hades.fandom.com › Hades_II](https://hades.fandom.com/wiki/Fated_List_of_Minor_Prophecies/Hades_II), [maxroll.gg › hades-2-beginners-guide](https://maxroll.gg/hades-2/guides/hades-2-beginners-guide)
- **Helldivers 2**: [helldivers.wiki.gg › Earn_Your_Helldiver_Cape](https://helldivers.wiki.gg/wiki/Earn_Your_Helldiver_Cape)
- **Hunt: Showdown**: [progameguides.com › how-to-beat-every-boss-in-hunt-showdown](https://progameguides.com/hunt-showdown/how-to-beat-every-boss-in-hunt-showdown/), [bloxodes.com › targets](https://bloxodes.com/wiki/hunt-showdown/targets)
- **Kingdom Come: Deliverance II**: [sportskeeda.com › using-mutt-kingdom-come-deliverance-2-explained](https://sportskeeda.com/esports/using-mutt-kingdom-come-deliverance-2-explained), [kingdomcomedeliverance.wiki.gg › Houndmaster](https://kingdomcomedeliverance.wiki.gg/wiki/Houndmaster), [sportskeeda.com › using-mutt-kingdom-come-deliverance-2-explained](https://www.sportskeeda.com/esports/using-mutt-kingdom-come-deliverance-2-explained)
- **Kingdom Two Crowns**: [kingdomthegame.fandom.com › Waves](https://kingdomthegame.fandom.com/wiki/Waves), [kingdomthegame.fandom.com › Walls](https://kingdomthegame.fandom.com/wiki/Walls), [yekbot.com › kingdom-two-crowns-portals](https://www.yekbot.com/kingdom-two-crowns-portals/)
- **Manor Lords**: [gamesradar.com › manor-lords-regional-wealth-how-to-get](https://gamesradar.com/manor-lords-regional-wealth-how-to-get), [videogamer.com › manor-lords-settlement-level-development-points](https://www.videogamer.com/guides/manor-lords-settlement-level-development-points/)
- **Mass Effect 2**: [gamesradar.com › mass-effect-2-loyalty-guide](https://gamesradar.com/mass-effect-2-loyalty-guide)
- **Medieval Dynasty**: [techraptor.net › medieval-dynasty-farming-guide](https://techraptor.net/gaming/guides/medieval-dynasty-farming-guide), [progameguides.com › how-to-farm-in-medieval-dynasty](https://progameguides.com/guides/how-to-farm-in-medieval-dynasty/)
- **Middle-earth: Shadow of Mordor**: [gamesradar.com › shadow-mordor-nemesis-system-amazing-how-works](https://gamesradar.com/shadow-mordor-nemesis-system-amazing-how-works), [techradar.com › skulking-in-middle-earth-shadow-of-mordor-is-sup](https://www.techradar.com/gaming/skulking-in-middle-earth-shadow-of-mordor-is-superb-and-the-nemesis-system-is-still-yet-to-be-bested-by-12-years-of-action-games), [gamedeveloper.com › core-system-analysis-of-middle-earth-shadow-of-w](https://www.gamedeveloper.com/design/core-system-analysis-of-middle-earth-shadow-of-war), [gamepressure.com › z669b5](https://gamepressure.com/shadowofmordor/weak-and-strong-points-of-the-members-of-the-saurons-army/z669b5)
- **Monster Hunter**: [pcgamer.com › monster-hunter-wilds-first-title-update-is-overf](https://www.pcgamer.com/games/rpg/monster-hunter-wilds-first-title-update-is-overflowing-with-new-stuff-a-long-awaited-grand-hub-arch-tempered-monsters-arena-quests-and-most-importantly-fashion/), [monsterhunterwiki.org › Turf_Wars](https://monsterhunterwiki.org/wiki/Turf_Wars), [shacknews.com › monster-hunter-world-how-to-trap-a-monster](https://www.shacknews.com/article/103008/monster-hunter-world-how-to-trap-a-monster)
- **Moonlighter**: [pcgamer.com › moonlighter-review](https://pcgamer.com/moonlighter-review), [gamesradar.com › moonlighter-review](https://gamesradar.com/moonlighter-review)
- **No Rest for the Wicked**: [norestforthewicked.wiki.fextralife.com › Combat](https://norestforthewicked.wiki.fextralife.com/Combat)
- **Old School RuneScape**: [oldschool.runescape.wiki › Skills](https://oldschool.runescape.wiki/w/Skills)
- **Palworld / tower games**: [palworld.wiki.gg › Expedition](https://palworld.wiki.gg/wiki/Expedition), [jboger.substack.com › towers](https://jboger.substack.com/p/towers), [palworld.wiki.gg › Watchtower](https://palworld.wiki.gg/wiki/Watchtower)
- **Path of Exile / Path of Exile 2**: [poe2wiki.net › Heavy_Stunned](https://poe2wiki.net/wiki/Heavy_Stunned), [pathofexile.com › staff](https://www.pathofexile.com/forum/view-thread/3299347/filter-account-type/staff), [poe2wiki.net › Dodge_roll](https://poe2wiki.net/wiki/Dodge_roll), [maxroll.gg › rolling-waystones-and-precursor-tablets](https://maxroll.gg/poe2/resources/rolling-waystones-and-precursor-tablets), [poe2wiki.net › Waystone](https://www.poe2wiki.net/wiki/Waystone)
- **Red Dead Redemption 2**: [gamepressure.com › z8b778](https://www.gamepressure.com/red-dead-redemption-2/horse-can-it-die/z8b778), [reddeadredemption2.wiki.fextralife.com › Horse+Bonding](https://reddeadredemption2.wiki.fextralife.com/Horse+Bonding)
- **RimWorld**: [rimworldwiki.com › Trade](https://rimworldwiki.com/wiki/Trade), [rimworldwiki.com › Imperial_trader_caravan](https://www.rimworldwiki.com/wiki/Imperial_trader_caravan), [en.wikipedia.org › RimWorld](https://en.wikipedia.org/wiki/RimWorld)
- **RuneScape: Dragonwilds**: [dragonwilds.runescape.com › cooking-overhaul](https://dragonwilds.runescape.com/news/cooking-overhaul), [allthings.how › how-to-repair-gear-in-runescape-dragonwilds-benc](https://allthings.how/how-to-repair-gear-in-runescape-dragonwilds-benches-and-magical-mending/), [esports.gg › all-skills-and-unlocks-in-runescape-dragonwilds](https://esports.gg/guides/runescape-dragonwilds/all-skills-and-unlocks-in-runescape-dragonwilds/)
- **Sea of Thieves**: [seaofthieves.wiki.gg › Tall_Tales](https://seaofthieves.wiki.gg/wiki/Tall_Tales)
- **Spiritfarer**: [videogamer.com › spiritfarer-review](https://www.videogamer.com/reviews/spiritfarer-review), [gamespot.com › 1900-6417533](https://www.gamespot.com/reviews/spiritfarer-review-purrrgatory/1900-6417533/)
- **Stardew Valley**: [stardewvalleywiki.com › Crops](https://stardewvalleywiki.com/Crops), [stardewvalleywiki.com › Fishing](https://stardewvalleywiki.com/Fishing), [stardewvalleywiki.com › Festivals](https://stardewvalleywiki.com/Festivals), [stardewvalleywiki.com › Friendship](https://stardewvalleywiki.com/Friendship), [stardewvalleywiki.com › Bundles](https://stardewvalleywiki.com/Bundles)
- **Terraria**: [terraria.wiki.gg › Any_Stone_Block](https://terraria.wiki.gg/wiki/Any_Stone_Block)
- **The Legend of Zelda: Breath of the Wild**: [gist.github.com › e39fe96279aa1670319bfa521d907399](https://gist.github.com/idbrii/e39fe96279aa1670319bfa521d907399)
- **The Long Dark**: [thelongdark.fandom.com › Hypothermia](https://thelongdark.fandom.com/wiki/Hypothermia)
- **The Witcher 3**: [gamedeveloper.com › 10-key-takeaways-from-the-quest-design-of-cyberp](https://www.gamedeveloper.com/marketing/10-key-takeaways-from-the-quest-design-of-cyberpunk-2077-and-the-witcher-3)
- **Tribes of Midgard**: [pcgamesn.com › survival-mode-update](https://www.pcgamesn.com/tribes-of-midgard/survival-mode-update), [ibtimes.com › tribes-midgard-tips-how-complete-saga-mode-32622](https://ibtimes.com/tribes-midgard-tips-how-complete-saga-mode-3262294), [gamespace.com › tribes-of-midgard-tips-and-tricks](https://www.gamespace.com/all-articles/news/tribes-of-midgard-tips-and-tricks/)
- **V Rising**: [pcgamesn.com › abilities-best](https://www.pcgamesn.com/v-rising/abilities-best), [blog.playstation.com › ?p=392590](https://blog.playstation.com/?p=392590), [pcgamesn.com › weapons-best](https://www.pcgamesn.com/v-rising/weapons-best), [gamerguides.com › castle-heart](https://www.gamerguides.com/v-rising/database/structures/castle/castle-heart), [dotesports.com › how-to-unlock-crafting-recipes-in-v-rising](https://dotesports.com/general/news/how-to-unlock-crafting-recipes-in-v-rising), [gamerguides.com › bosses](https://www.gamerguides.com/v-rising/guide/bosses), [techraptor.net › v-rising-difficulty-levels-servers-launch](https://www.techraptor.net/gaming/news/v-rising-difficulty-levels-servers-launch), [gamerguides.com › how-to-send-servants-out-for-hunts](https://gamerguides.com/v-rising/guide/dominance/servants/how-to-send-servants-out-for-hunts)
- **Valheim**: [steamcommunity.com › 3731827313780587225](https://steamcommunity.com/app/892970/discussions/0/3731827313780587225), [pcgamer.com › valheim-biome-order](https://www.pcgamer.com/games/survival-crafting/valheim-biome-order/), [gameskinny.com › the-valheim-backstab-how-to-master-this-critical](https://www.gameskinny.com/fkzrg/the-valheim-backstab-how-to-master-this-critical-attack), [thegamer.com › valheim-swamp-aggresive-creatures-surviving-atta](https://www.thegamer.com/valheim-swamp-aggresive-creatures-surviving-attacks/), [valheim.fandom.com › Creatures](https://valheim.fandom.com/wiki/Creatures), [pcgamesn.com › the-elder-guide](https://www.pcgamesn.com/valheim/the-elder-guide), [bisecthosting.com › valheim-forsaken-powers-buffs-stats-boss-summons](https://www.bisecthosting.com/blog/valheim-forsaken-powers-buffs-stats-boss-summons-how-to-get), [gamesradar.com › best-valheim-armor-tier-list](https://www.gamesradar.com/au/best-valheim-armor-tier-list), [pcgamer.com › how-to-valheim-repair-tools-items-axe](https://www.pcgamer.com/how-to-valheim-repair-tools-items-axe), [steamcommunity.com › 2950411088482807788](https://steamcommunity.com/app/892970/discussions/0/2950411088482807788), [pcgamer.com › valheim-hildir-location-items](https://www.pcgamer.com/au/valheim-hildir-location-items/), [mobalytics.gg › valheim-comfort-rested-guide](https://mobalytics.gg/gamebase/guides/valheim-comfort-rested-guide), [eip.gg › fishing-bait](https://eip.gg/valheim/fishing-bait/), [valheim.fandom.com › Wet](https://valheim.fandom.com/wiki/Wet), [pcgamer.com › best-valheim-food-recipes-combo-list](https://www.pcgamer.com/best-valheim-food-recipes-combo-list), [gamever.io › the-rested-buff-in-valheim-what-it-gives-you-and](https://gamever.io/knowledge-base/the-rested-buff-in-valheim-what-it-gives-you-and-how-long-it-lasts), [gamever.io › valheim-raids-every-event-what-triggers-it-and-w](https://gamever.io/knowledge-base/valheim-raids-every-event-what-triggers-it-and-why-running-away-does-not-work), [primagames.com › valheim-guide-how-to-use-boats-and-carts-to-tran](https://primagames.com/gaming/valheim-guide-how-to-use-boats-and-carts-to-transport-ores), [escapistmagazine.com › forced-tutorials-are-a-nuisance-and-valheims-hug](https://www.escapistmagazine.com/forced-tutorials-are-a-nuisance-and-valheims-hugin-needs-to-stop-squawking/), [gamingonlinux.com › valheim-gets-patched-to-prevent-the-world-resett](https://www.gamingonlinux.com/2022/08/valheim-gets-patched-to-prevent-the-world-resetting/page=1/), [gamewatcher.com › valheim-update-0-145-6-patch-notes](https://www.gamewatcher.com/valheim-update-0-145-6-patch-notes), [gameserverkings.com › how-to-play-valheim-with-friends](https://www.gameserverkings.com/knowledge-base/valheim/how-to-play-valheim-with-friends/), [valheim.fandom.com › World_Modifiers](https://valheim.fandom.com/wiki/World_Modifiers), [thunderstore.io › 0.11.2](https://thunderstore.io/c/valheim/p/VentureValheim/Venture_Multiplayer_Tweaks/v/0.11.2), [allthings.how › every-valheim-boss-in-1-0-locations-summons-and-](https://allthings.how/every-valheim-boss-in-1-0-locations-summons-and-rewards/), [pcgamer.com › valheim-boss-fights-guide](https://www.pcgamer.com/au/valheim-boss-fights-guide), [gamepressure.com › zce2d1](https://www.gamepressure.com/valheim/portals/zce2d1), [gamever.io › every-knife-in-valheim-6-sneak-damage-and-one-th](https://gamever.io/knowledge-base/every-knife-in-valheim-6-sneak-damage-and-one-that-only-kills-your-own-animals)
