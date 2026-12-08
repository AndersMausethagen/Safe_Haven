# Base progression: making the Haven's growth feel earned (2026-12-08)

The user: "look into the building and base progression of the game. How can we improve that loop and make it a proper base progression
system that makes the player feel accomplished?"

## 0. The short answer

The progression **mechanics** are already a full system, deeper than most of the genre:
- a five-tier building chain where each building opens the next (BaseProgression.md);
- people who bring their workplaces home (RescueOrder.md);
- renown made of variety, cleared land, people and found places, climbing four ranks that each bring a settler and widen the ward;
- the portal's tiers (Dormant, Awakened, Stabilized, Restored, Reclaimed) as the spine, each a checklist of materials, buildings,
  people and bosses, and each opening deeper raids;
- modules and extensions per building, a Raids tab showing what home gives the woods, What-next cards, the Keeper's view, breaches that
  test the walls.

The pacing was studied and tuned in November (EconomyAndPhases_2026-11-22.md). Playtests show players spend **68-89% of their time at
home**, so this is the loop players actually live in.

What is missing is the **payoff layer**: the moments, the visible change and the record that turn "a number went up" into "look what I
built". Measured against the games that do this best, Safe Haven's biggest milestones land as lines in the message feed:

| Milestone (how often) | Effort behind it | What the player gets now |
|---|---|---|
| Portal tier raised (4 in a game) | Hours: ward materials, buildings, people, a boss | A line of text ("The portal glows brighter": it doesn't), and the moss circle spreading |
| Haven rank (4) | Many buildings, people, land | A HUD banner, a chime, a small shake, Insight, a feed line |
| A building upgraded (dozens) | Raid materials, hammering | A pop, dust, a sound; what it teaches as more feed lines |
| A new kind of building (about 30) | A raid's worth, often a rescue | The same pop; "The Smithy stands!" in the feed |
| Looking back | Everything | The Haven's log keeps 40 lines for the session only, unsaved; HavenHistory keeps numbers for gauges |

Nobody at home reacts to any of it either: on Built, a resident just refreshes their work plan.

## 1. How the best do it

| Game | The spine | Why it feels earned |
|---|---|---|
| **Enshrouded** | The Flame Altar's levels | A list of rare things to fetch from named places; the flame **visibly grows**; a short **ceremony** as the shroud recedes; a **card of what opened** (base size, survivor slots, shroud time) |
| **V Rising** | The Castle Heart's levels | Each needs materials from a boss tier; the heart is the castle's visible core; **unlock list** on levelling |
| **Palworld** | Base level | A few named missions per level; a **fanfare and an unlock popup**; the base's cap grows in plain numbers |
| **Dragon Quest Builders 2** | Base level from villagers' gratitude | **Villagers thank you for what you build** (hearts float up, you gather them); a level-up is a **celebration where everyone gathers**, then new recipes and residents |
| **Stardew Valley** | The Community Center's bundles | A **checklist** of things from every corner of the game; each room restored is a **cutscene that changes the town for good** |
| **Valheim** | Bosses, then the workbench's extensions | **Trophies on the wall** as a record; extensions are **physical pieces placed round the bench**, so its level is visible |
| **Manor Lords** | Settlement ranks | Rank needs named buildings and people; each rank **gives a choice** (development points) |
| **Animal Crossing** | Island rating | An **evaluation moment** by a character, stars that stay; residents **comment on what you built** |

The patterns, and how Safe Haven stands:

| What makes progress feel earned | Safe Haven |
|---|---|
| 1. Requirements you can see and aim for (a checklist, not an opaque number) | **Good.** Portal tiers and building levels list what they need; locked recipes and buildings show what they wait for; What-next cards |
| 2. A **ceremony scaled to the effort** | **Weak.** The four portal tiers, the biggest moments in the game, get less than a rank does |
| 3. The world **visibly changes** and stays changed | **Partly.** Overgrowth clears, moss spreads with the ward, buildings rise and change model by tier. The **portal itself never changes** with its tier |
| 4. A clear **reveal of what opened** | **Weak.** A stream of feed lines ("Learned ...") that scrolls away, often while something else is posted |
| 5. **People recognise** it | **Missing.** Residents don't gather, cheer or remark on a new building, a rank or a tier |
| 6. A **record** to look back on | **Missing.** The log is session-only; no chronicle of firsts, ranks, tiers, breaches won |
| 7. The next goal pulls at once | **Good.** What-next cards and the next tier's checklist |
| 8. The payoff is tested | **Good.** Breaches test walls and traps; deeper raids test gear |

## 2. Recommendations, best value first

### R1. A milestone ceremony, scaled to the milestone (build)
One `HavenMilestones` that every milestone goes through, with three sizes:
- **Great** (a portal tier): the portal flares (its lights surge, motes burst) as the moss circle runs out; the camera eases to the portal and
  back; a banner with the tier's name; the residents at home **gather at the portal and applaud**, and one of them says a line; then the card
  of what opened (R3). About 6 seconds, skippable, never in a fight or a breach.
- **Major** (a Haven rank, a breach won): the banner and sound as now, residents nearby turn and applaud, the card.
- **Minor** (a new kind of building raised, a building upgraded): the pop as now, plus the card when something opened, and the nearest
  resident's remark ("A smithy of our own!").

Reuses: `HavenHud`'s banner, `Festivals`' gathering (residents already leave work for a festival's fire), the Applaud and Salute emotes,
`ResidentAsides` for lines, `TerrainMossBloom`.

### R2. The portal shows its tier (build)
The portal is the Haven's heart, as Enshrouded's flame and V Rising's castle heart are. Its lights (two blue, one gold), its motes and its
surface rise with each tier, so a glance tells how far the Haven has come and the raise's "glows brighter" becomes true. Data: a list of
looks per tier in `SettlementSettings`.

### R3. "What this opened": one card instead of a stream of lines (build)
At a milestone, one card shows the pictures of what it opened (buildings, recipes, modules, raid tiers, settlers on their way, the ward's new
reach), as Enshrouded's and Palworld's unlock popups do. It is a moment card, gone after a few seconds or a click, so the HUD stays clear
(HUD: less is more). The feed lines stay for the record.

### R4. The Haven's Chronicle (build)
A saved timeline of firsts and milestones: the day and a picture for each (the first Smithy, Hamlet, the portal Restored, the first breach
won, each rescue home). Shown in the Haven window as a page to scroll through, newest first. It gives the "look how far we've come" that
Valheim's trophy wall and RimWorld's history give, and it is cheap (a list of short records in `SettlementState`).

### R5. People remark on what you build (build, small)
When a building of their trade stands or is upgraded, its worker says so the next time they pass it or are talked to, and a resident nearby
reacts to a new kind of building (Dragon Quest Builders 2, Animal Crossing). A line or two per trade, from the People system's asides.

### R6. Later, and worth asking about
- **A choice at each rank** (Manor Lords' development points): a rank lets the keeper pick one of two Haven boons (say, faster builders, or one
  more output slot everywhere). It adds decisions to a climb that now only adds. Changes the balance: the user's call.
- **A Haven evaluation** (Animal Crossing's rating, by Sigrid as leader) after each rank: what the Haven is good at and what it lacks.
  Overlaps with What-next; only if the user wants a character to own it.
- **Early-game grind** (EconomyAndPhases §0: hand-gathering wood and stone at home is the bottleneck): measure from new playtest logs first,
  as that study advised.

## 3. Built from this (2026-12-08), seen in Play on a copy of Hakon's save, then corrected after the review agent's pass

- **R1 milestones** (`HavenMilestones`, `MilestoneSize`). Only **firsts** count: the first of a kind raised, the first of a kind to
  reach a tier, each rank, each portal tier (a key on each chronicle entry, so a second house, a plan laid beside the first, or a kind
  pulled down and raised again marks nothing).
  - **Great** (the portal woken or raised): the portal flares, its sound, the banner ("THE PORTAL GROWS STRONGER · Reclaimed"), the
    gathering, the card.
  - **Major** (a rank, the **first** breach held): the banner, the sound, the gathering, the card. Later breaches held are told, kept in
    the chronicle and show what they opened, without the gathering (they come every few raids).
  - **Minor** (a building's first): a small card with its title, only when it opened something.
  - The sound, the flare and the gathering play when the milestone's banner shows. A rank or portal tier goes ahead of small cards
    waiting (a building finished in the same frame as the rank it brought). Small cards waiting together merge into one.
- **The gathering** (`HavenCelebration`): those awake, outdoors and within 60 m of the portal walk there and applaud. Nobody is got out
  of bed or out of a house. It ends at once if something hunts at home, and 8 s after the last of them has applauded (25 s at most).
  Seen: all five of Hakon's people gathered and applauded; four stood 5-6 m from the portal.
- **R2 the portal shows its tier** (`PortalTierLook`, `SettlementSettings` › Portal Looks and Dormant Look). Lights go from x0.45
  asleep to x1 awake and x2.4 at the top tier; reach x0.8 to x1.7; motes x0.3 to x5.5. It flares when raised. Seen: lights 2.2 at
  Awakened, 4.4 at tier 4.
- **R3 "Now open"** (`HavenUnlocks`, the card in `HavenHud`). A snapshot of what can be built, ordered, made and raided, against
  everything open before (a running union, so a station broken in a breach and mended isn't announced again). Seen: the portal at
  Reclaimed showed the ward's 44 m and five raids at tier IV with their paintings. A tutorial notice waits while a milestone shows. Not
  built: modules and settlers on the way, and closing the card with a click (it fades after 7 s).
- **R4 the Chronicle**: a seventh tab in the Haven window (H), the milestones by day, newest first, each with its picture. Saved
  (`SettlementState.Chronicle`, at most 500).
- **R5 people remark on it**: the first time the player passes each person after a milestone, they say one of the generic Milestone
  Remarks lines about it (Haven Settings), e.g. "The portal stands Reclaimed! Drinks are on the keeper, I say." Not by trade yet.
- Found on the way: the top portal tier (the fourth ward level, tier V raids) had no name and showed as "Tier 5". It is **Hallowed** now.

Differs from §2: no skipping (the banner is 5 s and nothing waits on it), no camera move for a Great milestone, the remarks aren't per
trade, the place sound is one knock for every material. A guest in co-op sees the host's people gather but no banner (milestones are the
host's). Not done: R6 (a choice at each rank, a Haven evaluation, the early-game grind) waits for the user.
