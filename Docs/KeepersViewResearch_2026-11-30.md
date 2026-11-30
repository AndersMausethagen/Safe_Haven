# The Keeper's view next to full colony sims

Research date: 2026-11-30. Read-only: no game code, data, scenes or prefabs were changed. Code read at `test` 9f1fab48f.

The user asked:

> "look at how keepers view works today. compare it with similar colony sim games. what do they do good in those games? what is
> safe haven missing from this being a full flushed mechanic? research, analyse and report back findings. look for full gameplay
> loops and mechanic."

The first study (`Docs/ColonyModeResearch_2026-11-21.md`) compared hybrid action/base games (Fallout 4, Necesse, Kenshi,
Soulmask, Palworld and others) to decide *whether* to build the view. This one compares full colony sims (RimWorld, Gord,
Going Medieval, Frostpunk, Against the Storm, Banished, Farthest Frontier, Manor Lords, Timberborn, Oxygen Not Included and
others) to find out what makes their management a complete loop, and what the Keeper's view still lacks.

---

## Part 1: The Keeper's view today

## 0. Summary

**The short answer.** The Keeper's view sits on a simulation as deep as many colony sims' (talents, traits, spirits,
friendships, carrying, fields, work while away). But the view is a **command surface, not yet a management loop**. Full colony
sims run one loop over and over:

> **pressure → see what's wrong → set a rule or make a choice → watch it pay off → new pressure**

The Keeper's view is strong at the third step (13 orders) and weak at the other four:

| Step of the loop | Safe Haven today | Where it falls short |
|---|---|---|
| Pressure | Foretold corruption nights and breaches, blight, charcoal for torches, meals | Rare, and quiet in the view; the raid is the real pressure, and the view doesn't show it |
| See what's wrong | Stores strip, 6 kinds of alert, the people column | Nothing says *why*: no idle or stalled workers, no "food for N days", no flows, no overlays |
| Decide | Orders to one person, rings, marks, posts, the horn, build | Almost no **standing rules** the player owns (stock targets are fixed in data, no priorities) and no **choices with a trade-off** |
| Payoff | Homecoming card, gifts, wishes met, Haven rank | What the Haven gives the next raid (time, Well Rested, rumours, kit) isn't shown in the view |
| New pressure | Corruption nights scale with portal tier and blight | Fine as designed; nothing new comes from growing the Haven itself |

**What the genre says matters most**, ranked by how often reviews and designers name it (Part 3):
1. interlocking pressures;
2. a rhythm of build-up, crisis and rest;
3. needs you can read, with causes;
4. consequences that hurt without killing;
5. standing labour rules, with idle workers visible;
6. bottleneck ("why not?") readouts;
7. cheap, periodic choices (laws, cornerstones);
8. growth tied to how content people are;
9. named people with relationships;
10. goals that renew.

Safe Haven is already **genre-leading on 9** (a small named cast with traits, bonds, marks and wishes is exactly what
reviewers missed in Gord). It is **good on 2 and 10** (foretold threats with a direction, quests and the requests board). It is
**missing 5, 6 and 7**, and **thin on 1, 3 and 4** in the view.

**The biggest risk is Gord's.** Gord's most-cited complaint was settlers who "must be constantly switched between roles".
Today the Keeper's view's richest verb is *Order this person*. In full colony sims, orders are the exception on top of
**rules the player sets once**. The view needs those rules.

**What I recommend** (Part 5), in order:
1. **"Why?" everywhere** (S-M): a status line on every person and workplace, and new alerts for idle, stalled, low food,
   charcoal nights, broken buildings and full chests.
2. **Rules the keeper owns** (M): stock targets, pausing and keeping back inputs on every work order, and one simple priority
   (Low/Normal/High) on workplaces and scaffolds.
3. **The raid in the view** (S): a readiness panel (time out there, Well Rested, rumours, companion and kit, the shopping
   list), so the view's payoff is the next raid.
4. **Flows** (S-M): "+12 / −8 a day" on the stores strip, and "charcoal for 3 nights, food for 2 days".
5. **Overlays** (M): light and dark torches, comfort, lands, and the ward.
6. **The night in the view** (M): a readiness line before a corruption night (posts against its side, torches lit, walls'
   health) and its morning-after card in the view.
7. **Choices** (M, needs your answers): Haven customs picked at each Haven rank, and a pick of one of three tasks at each
   homecoming.

Steps 1-4 change no balance and break no design rule. Steps 5-6 are presentation over systems that exist. Step 7 and the
"stakes" ideas in Part 4 touch your earlier rulings, so they are questions (Part 6).

---

## Part 1: The Keeper's view today

### 1.1 What the player sees and does

| Part | What it does | Where |
|---|---|---|
| Opening | `` ` ``, the Haven window's button, or the pad's wheel; after the quest "The Keeper's Eye" (Bjarne home); closes on danger | `KeeperView`, `KeeperViewRules` |
| Camera | Pan, turn, zoom 18-50 m, within the Haven's bounds | `KeeperCameraRig` |
| Stores strip | Rank, renown, day and hour, a fixed list of stores (`KeeperViewSettings` › Stores) as counts | `KeeperStores` |
| Alerts (6 at most) | A breach coming or under way; a corruption night foretold or here; the horn; a dry field; output ready; a waiting plan; a small scene; a wish | `KeeperAlerts.Gather` |
| People column | Portrait, rank and job, an activity icon, sun/drop for spirits, hearts for a wish and for passion work; click to follow | `KeeperPeople` |
| Command bar (13) | **Work:** Fell, Quarry, Mark, Clear, Order. **Defence:** Post, Horn, Clear. **Haven:** Build, Move, Take down, Haven, Back | `KeeperHud` (`:690-811`) |
| On the ground | Rings, marks, order lines, posts, breach lanes, land chips, building chips (Dry, N ready) | `KeeperRings`, `KeeperHud` |
| Picking | A person → their window; a station → its window from afar (queue); the portal → raids; other buildings → upgrades | `KeeperPicker` |

### 1.2 What runs underneath

The simulation goes well past what the view shows:
- **Labour:**
  - jobs for anyone, up to the number of workplaces, set in the Work Grid (`WorkGridWindow`, like RimWorld's Work tab but
    for jobs, not priorities);
  - work orders with stock targets, which are **fixed in each job's data** (`JobDefinition.workOrders`, `WorkOrder.stockTarget`);
  - builders at home;
  - rings, marks and direct orders.
- **Logistics:** fetch trips with carry limits (25 weight, 1 slot, raised by Strength, gear, carts and horses), output to the
  nearest chest, and plans paid from the chests.
- **Needs and people:**
  - meals (well fed +10%, hungry −25%, nobody starves);
  - homes, home quality and wishes;
  - talents, passions and traits with downsides;
  - spirits (Low/Steady/Bright, with reasons) and inspired days;
  - friends and rivals, small scenes, and marks from raids.
- **Upkeep:** torches burn charcoal every night, and dark torches let the night closer; meals are eaten from the stash.
- **Threats:**
  - **Corruption nights:** foretold with a side, scaled by portal tier and blight, never by buildings.
  - **Ward breaches:** warning → preparation → defence → recovery page.
  - **Blight:** wears lands away.
- **Away:** workers, builders, rings, fields, land parties, forays and outposts, applied as results; the homecoming card and
  gifts.
- **Goals:** portal tiers, Haven rank and renown, the requests board (a new ask each homecoming), quests, plans and
  `WantedAtHome`.

### 1.3 Where the view is thin (from the code)

- **No reasons.** `ResidentActivity` has no Idle. A worker whose station has no inputs, whose chest is out of reach or whose
  output has no room still shows "Work". The alerts never name a stalled station, an idle person, hunger, a dark torch, a
  broken building or a full chest.
- **No player-owned rules.** The player can't set a stock target, pause a product, keep inputs back (stop the charcoal kiln
  burning Hardwood), or say "build first, then the bench". The order of work is hard-wired in `ResidentLife.Decide`
  (orders, then marks, then bench, then rings).
- **No flows.** The stores strip shows counts. Nothing shows what comes in and goes out each day, or how long the charcoal
  and food will last.
- **No overlays.** Light, comfort, lands and paths all exist as data, but only rings, posts and lanes are drawn.
- **The payoff is elsewhere.** `HavenReadiness` (raid seconds, Well Rested share, rumours) and the Ready page live in the
  raid preparation window, not in the view.
- **No choices with a cost.** Every verb adds. Nothing asks "this or that".
- **Time.** Real time and a 24-minute day; solo has the Escape pause; no speed control and no way to pass the night at
  home. The raid is the time skip.

---

## Part 2: What full colony sims do (the loops)

The research covered RimWorld, Gord, Going Medieval, Frostpunk 1 and 2, Against the Storm, Banished, Farthest Frontier,
Manor Lords, Timberborn, Oxygen Not Included, Dwarf Fortress (Steam), Songs of Syx, Stronghold, Kingdoms and Castles,
They Are Billions, Diplomacy is Not an Option, Norland and Clanfolk. The loops of the most instructive:

| Game | Pressure | Decision | Payoff | New pressure | What does the most work |
|---|---|---|---|---|---|
| **RimWorld** | A storyteller's threat sized to wealth | Defences, drafting, tending | Loot, recruits, a story | More wealth → bigger raids; mood debt | Cassandra's cycle (about 4.6 days on, 6 off); mood against break thresholds 35/20/5%; the 1-4 work grid; inspirations |
| **Against the Storm** | Impatience fills; Hostility grows with expansion; storms | Each cycle: orders, cornerstones, blueprints | Reputation (the win bar) | Bigger town → harsher storm | Two bars racing; 10-12 minute years; one cheap choice per cycle; Resolve against a rising Demand |
| **Frostpunk** | Cold, storms | Heat, housing, laws | Survival, research | Each law moves Hope and Discontent | The Book of Laws (irreversible, cooldowns); requests and promises |
| **Frostpunk 2** | Five city problems feed Tension | Districts; laws through a council | Progress | Every law costs a faction's trust | Who you upset, not only what you get |
| **Manor Lords** | Approval and manpower | Families to workplaces; development points | Growth (one family a month at 50%, two at 75%) | More mouths, more to defend | Development points per region, not refundable |
| **Timberborn** | Droughts and badtides, forecast | Dams and reservoirs | Well-being, growth | Bigger colony drinks more | A forecast of the drought's length; worker slots |
| **Oxygen Not Included** | Gas, heat and food | Errand priorities, overlays, machines | Stable loops | Every machine makes heat or waste | Expectations that rise with skills; overlays |
| **Going Medieval** | Winter and raids | Priorities and schedules, the keep | Comfort, newcomers | Newcomers bring attacks | Rally points and an alarm bell (announced 2025, to cut raid micro) |
| **Gord** (closest look) | Darkness, quests, sanity | Send settlers out, switch roles | Resources, quest steps | Sanity loss → frenzy | **What failed:** one drain meter; settlers switched by hand all the time; "no relationships or feuds"; thin resources |
| **Banished / Farthest Frontier** | Food and fuel for winter; disease; raiders | Job counts, production limits | Growth | Ageing, spoilage | Reviews: momentum dies once survival is solved; problems "hard to diagnose" |

---

## Part 3: What they do well, by mechanic family

Each family: how the best games do it, how Safe Haven compares, and the gap.

### 3.1 Pressure and pacing
- **Best:**
  - Several clocks out of phase (Against the Storm's seasons, Impatience and Hostility; RimWorld's cycle plus seasons).
  - Forewarning plus a rest window (Cassandra's off days, Timberborn's forecast).
  - "Hurt, don't kill" (Sylvester: raiders steal and kidnap rather than wipe out).
- **Failure modes:**
  - A fixed defence solves every threat (Kingdoms and Castles).
  - Pressure ends once survival is solved (Banished).
  - Scaling by wealth feels like a hidden tax (RimWorld players manage wealth to dodge it).
- **Safe Haven:**
  - Corruption nights are foretold, sided and scaled by portal tier and blight, **never buildings**. That deliberately
    avoids the wealth tax, and it is right.
  - The raid is the main clock, which is the GDD's intent (home is calm).
- **Gap:** in the view, pressure is invisible until a night is foretold. The clocks that do run (charcoal, food, blight,
  lands wearing away) aren't shown as clocks.

### 3.2 Labour
- **Best:**
  - Rules set once: RimWorld's priority grid, Timberborn and Manor Lords worker slots, Dwarf Fortress work details.
  - Direct orders only as exceptions (RimWorld drafting).
  - Idle workers made visible ("N colonists idle"; ONI players add work when duplicants idle).
- **What players tolerate:** standing rules, yes; repeated switching, no. It is Gord's top complaint, and Norland and Dwarf
  Fortress both patched it out. Priority grids work at about 12 people; past about 30, games move to slots and groups.
- **Failure mode:** priority creep. In ONI everything ends up at 9.
- **Safe Haven:**
  - Jobs are a set-once rule (the Work Grid). Good.
  - Rings and marks are zones. Good.
  - Orders lapse back to the routine. Good.
- **Gap:**
  - No priorities between kinds of work, and no stock targets the player can set.
  - No idle or stalled readout.
  - The richest verb in the view is a direct order, which is Gord's trap.

### 3.3 Needs, mood and consequences
- **Best:**
  - Needs feed mood against thresholds drawn on the bar, each with a named cause (RimWorld's thoughts list).
  - ONI's expectations rise with skill, a built-in treadmill.
  - Positive tails: RimWorld inspirations, ONI overjoyed.
- **Stakes without death:**
  - people leave (Against the Storm, Manor Lords, Stronghold);
  - refuse work for a while (ONI);
  - output is lost;
  - trust is lost (Frostpunk 2);
  - goods are stolen and people kidnapped (RimWorld).
- **Failure modes:** happiness as "an arbitrary number" (Kingdoms and Castles); positive-only bonuses nobody notices.
- **Safe Haven:**
  - Spirits with reasons on the Bonds tab; inspired days; the sun/drop in the column.
  - Low costs −10% at work, by your choice of 2026-11-23: no breaks, refusals or leaving.
- **Gap:**
  - In the view, spirits show as an icon without the cause.
  - Low spirits barely matter, so watching them isn't a decision.
  - That's acceptable if the positive tail is strong and visible: make inspired days loud in the view.

### 3.4 Logistics
- **Best:** stockpile zones with filters (RimWorld, Going Medieval); hauling as work that competes for hands; roads and
  carts as multipliers; a status line per building ("no input", "no worker").
- **Failure mode:** diagnosis gets hard as chains grow (Farthest Frontier). Gord was too thin to be interesting.
- **Safe Haven:**
  - Real fetch trips with carry limits, carts and horses (better than many sims at this scale).
  - Chest reach makes layout matter.
- **Gap:**
  - No status line saying a station waits for inputs, has no chest within reach, or has a full output.
  - No chest filters ("this chest takes wood"), so where a chest stands is the only logistics decision.

### 3.5 Growth and population
- **Best:** approval-gated immigration (Manor Lords 50/75%); housing as the gate; RimWorld's storyteller sends recruits more
  often when the colony is small. Sylvester caps the colony at about 12 so each person is remembered.
- **Safe Haven:** 11 named people, each found through a rescue. That is right for Pillar D and for the cap.
- **Gap:** none that matters. Don't add approval-driven immigration; rolled strangers stay "later" as decided.

### 3.6 Progression and unlocks
- **Best:** settlement tiers that give perk points (Manor Lords); one draft pick per cycle (Against the Storm's
  cornerstones); research that costs labour.
- **Failure mode:** a linear tree that ends.
- **Safe Haven:** portal tiers, Haven rank, building tiers I-V, quests that open workplaces, plans. Strong.
- **Gap:** rank-ups give renown, settlers and land, but **no choice**. Every Haven ends up the same.

### 3.7 Information and UI
- **Best:**
  - An alert stack with counts and click-to-jump (RimWorld: "Low food" at 3 days or less, "colonists idle").
  - Overlays (ONI, Frostpunk's heat view).
  - Thresholds marked on bars.
  - "Why isn't this job being done" (Dwarf Fortress Steam).
  - Forecasts.
  - Sylvester: "Anything in the Game Model that doesn't copy into the Player Model is worthless."
- **Failure modes:** "poor interface" (Gord); hidden systems (early Manor Lords); popup spam (Frostpunk 2).
- **Safe Haven:**
  - The alert stack with click-to-fly is there.
  - Tips on hover, and pictures, not walls of text.
- **Gap:** this is the largest one. Most of the simulation in 1.2 never reaches the player in the view. By Sylvester's rule,
  much of the people and logistics depth is currently worth little, because it can't be seen.

### 3.8 Time control
- **Best:** single-player sims pause and run at 3+ speeds. Co-op ones vote on speed, or keep decisions slow: deadlines in
  days, not seconds.
- **Safe Haven:**
  - Real time, as required for co-op.
  - Management decisions are already slow (rings, standing orders, nights foretold a day ahead).
  - The raid is the fast-forward.
- **Gap:** small. A shared "rest until dawn" at home (Valheim's rule: everyone in bed) would skip an empty night. It's
  optional.

### 3.9 Defence
- **Best:**
  - A preparation phase, then the fight (They Are Billions, Frostpunk storms, Cassandra).
  - Draft-and-recall: Going Medieval's 2025 rally points and bell are the genre arriving at **the same answer as the horn
    and posts**.
  - Raiders with goals: they steal valuables or carry people off, so losses are partial.
- **Failure modes:** static defence trivialises threats; walls over-built while the economy starves.
- **Safe Haven:**
  - Posts capped by Watch Posts; the horn; the archer; lanes drawn; buildings that break and are mended; a recovery page.
  - It matches the best practice.
- **Gap:**
  - No readiness readout before the night ("2 posts toward the north, 3 torches dark there, the palisade at 60%").
  - The recovery page is a menu, not a view moment.

### 3.10 Laws and policies
- **Best:**
  - Frostpunk's Book of Laws (irreversible, cooldowns, a meter trade-off each).
  - Manor Lords' development points.
  - Stronghold's three sliders (rations, tax, fear) against one popularity bar.
  - One click each, a lasting visible trade-off: high decision density for little simulation.
- **Failure mode:** a dominant path.
- **Safe Haven:** nothing of the kind.
- **Gap:** this is the cheapest way to make the view a place of decisions (Part 5, step 7).

### 3.11 Story and emergence
- **Best:**
  - Names, a small cast, relationships, scars, a named cause for each break (RimWorld).
  - Requests and promises (Frostpunk).
  - Overlapping events: "the richness comes when several events interact".
- **Safe Haven:**
  - Wishes, small scenes, marks, the empty house, homecoming lines, happenings, the requests board.
  - Better than every game in the table but RimWorld.
- **Gap:**
  - These stories happen in the world but barely in the view.
  - There's no log of what happened ("Tor felled the last oak of the north ring", "Ingrid was inspired"). RimWorld's
    letters and Clash of Clans' defence log are the models.

### 3.12 Goals and session shape
- **Best:**
  - Against the Storm's short orders every few minutes and a run that ends before boredom.
  - Milestone tiers (Manor Lords).
  - Failure mode: survival solved with nothing left to want (Banished, Timberborn's late game, Kingdoms and Castles).
- **Safe Haven:** the campaign, portal tiers, the requests board (a new ask each homecoming), plans and the shopping list.
  The raid loop renews goals by itself.
- **Gap:** the view doesn't put "what next" in one place. Plans, the portal's next tier, the standing ask and the quest step
  are in four windows.

---

## Part 4: What Safe Haven is missing for a full mechanic

Ranked by value for the cost, and by fit with the GDD (home is calm, no draining meters, attacks only foretold, the raid
stays the centre) and your rulings (no leaving or refusals; nobody dies).

| # | Missing | Genre's version | Effect on the loop | Fit | Effort |
|---|---|---|---|---|---|
| 1 | **"Why?" readouts** | RimWorld alerts, DF "why not", building status lines | Opens "see what's wrong" | Full | S-M |
| 2 | **Rules the keeper owns** | Bills "do until X", production limits, priorities | Turns orders into standing rules (Gord's lesson) | Full | M |
| 3 | **The raid as the payoff, in the view** | Against the Storm's reputation bar; Frostpunk's hope | Closes the loop to the raid (your rule: judge base features by raids) | Full | S |
| 4 | **Flows and forecasts** | Stores ± a day; "food for N days"; Timberborn's forecast | Makes the upkeep clocks into clocks | Full | S-M |
| 5 | **Overlays** | ONI, Frostpunk heat | The town as information: light, comfort, lands | Full | M |
| 6 | **The night as a view moment** | Prep phase → fight → recovery | Gives the evening a plan and a readout | Full | M |
| 7 | **Choices with a trade-off** | Laws, development points, cornerstones | Decision density; Havens differ | Needs your call | M |
| 8 | **A keeper's log** | RimWorld letters, defence logs | Makes the people's stories seen | Full | S |
| 9 | **Stakes that hurt without killing** | Theft, kidnap, lost output | Makes defence and spirits matter | Touches your rulings | M |
| 10 | **Chest filters** | Stockpile zones | One more layout decision | Full | M |

Left out on purpose:
- **Speed controls** (co-op).
- **Approval-driven immigration** (the named cast).
- **Wealth-scaled raids** (the genre's own complaint; the GDD forbids it).
- **Draining needs** (GDD §2.6).
- **Leaving, refusals and breaks** (your answer 3 of 2026-11-23).

---

## Part 5: Recommendations

### Step 1. "Why?" everywhere (S-M)
- **A status line for every person and workplace.** In the people column's hover, the card and the building chip:
  - "Working at the Sawbench";
  - "Waiting for logs: none in the chests";
  - "No chest within reach";
  - "Output full";
  - "Nobody works here";
  - "Idle: their bench has nothing to make (stock target met)";
  - "Off to the water";
  - "Hungry".

  Most of this is already decided inside `ResidentLife.Decide`, `WorkerProduction.Work` and `StationQueue`. It needs to be
  named, not recomputed. Add Idle as an `ResidentActivity` reading (or a reason on Work).
- **New alerts** in `KeeperAlerts.Gather`, most urgent first:
  - "2 idle";
  - "Sawbench stalled: no logs";
  - "Food for 1 day" (meals against the stash);
  - "Charcoal for 2 nights" (torches × per night);
  - "4 torches dark tonight";
  - "Palisade broken";
  - "Chests nearly full";
  - "Ingrid inspired";
  - "Hild in low spirits: a rival next door".

  Keep the 6-row cap and merge by kind ("3 stalled"), as RimWorld does.
- **Spirits with the cause** on hover of the sun/drop: the top reason from `ResidentSpirits`.

### Step 2. Rules the keeper owns (M)
- **Work orders the player can edit.** On the station window and the resident's work page:
  - a stock target per product (+/-, starting at today's data value);
  - a pause per product;
  - "keep N back" on an input, so the kiln never burns the last 20 Hardwood.

  Saved per station queue or per Haven, overriding `WorkOrder.stockTarget` when set. This is RimWorld's "do until you have
  X" and Banished's production limits, and the single most-used colony-sim rule.
- **One priority: Low / Normal / High.** It sits on workplaces, scaffolds and rings. `ResidentLife.Decide` reads it before
  its fixed order. Three levels only, because the genre's own failure is ONI's "priority creep to 9".
- **Orders stay**, as the exception, like drafting.

### Step 3. The raid in the view (S)
- **A "Ready for the next raid" card** by the stores strip, opened from the portal's alert or a key. It shows:
  - raid time from the ward and buildings;
  - the Well Rested share and what would raise it;
  - rumours and foretold events;
  - the companion and their kit;
  - food and torches packed;
  - the tracked plan's shopping list.

  It reads `HavenReadiness` and the Ready page.
- **Every rule and order says what it does for raids** where it does: "+4 planks a day → the Hut by the next raid".

### Step 4. Flows and forecasts (S-M)
- **Per good on the stores strip:** "+12 / −8 a day" over the last game day (made by workers, gathered, eaten, burned), from
  the existing playtest log events (Eaten, Stock) or a small rolling ledger.
- **Days left for the two goods that run out:** food for meals and charcoal for torches.

### Step 5. Overlays (M)
- One button that cycles overlays:
  - **light** (lit ground, dark torches, the ward ring);
  - **comfort** (each home's quality and the Well Rested sources);
  - **lands** (held, Secure, wearing away);
  - **paths** (worn and laid).
- The light overlay makes the charcoal clock and the corruption night's side readable at a glance. Frostpunk's heat view is
  the model.

### Step 6. The night as a view moment (M)
- **When a corruption night is foretold,** the alert opens a readiness line on its side: posts toward it (2 of 4), torches
  lit there, walls' health, traps, the archer. "Set posts" and "Sound the horn" sit beside it.
- **The morning after:** the recovery card in the view, with what broke and where (chips on the buildings), blight up or
  down, and a "Mend all" that orders the builders (`BuildingRepairs`). The breach's recovery page can open there too.

### Step 7. Choices (M; your call, Part 6)
- **Haven customs.** At each Haven rank, pick one of two or three customs. Each opens a new rule or trades one good for
  another, never a pure loss. Examples:
  - **Long Days**: work until 20:00, but spirits one step lower on long days.
  - **Feast Nights**: meals eat 25% more, and every scene cheers.
  - **Charcoal Burners**: the kiln is worked overnight, and the torches come later.
  - **Wardens' Rota**: one more post, and the guards' benches idle on foretold days.
  - **Open Door**: the traders come twice as often, and the requests board asks twice.

  Cornerstone-style, so no two Havens play alike. Bring them in through a person (Bjarne as Leader, or the portal), per
  the campaign's budget rule.
- **Homecoming tasks.** The requests board offers three asks and the player keeps one: Against the Storm's orders, at the
  raid loop's pace.

### Step 8. A keeper's log (S)
- A short scroll of what happened at home and while away, each line clickable to fly there. Examples: "Tor finished the
  north ring", "Ingrid inspired: Craft", "The Hut was raised", "Two torches went dark", "Gunnar's party came back with 6
  hides".
- It makes the people layer seen without new simulation.

### Not now
- **Stakes that hurt without killing** (Part 6, question 3).
- **Chest filters**, after Step 1 shows whether hauling is a real bottleneck.
- **Rest until dawn** (question 4).

---

## Part 6: Questions for you

Recommended answers first.

1. **Order of work.**
   - **Recommended: Steps 1-4 first (readouts, rules, readiness, flows), as one batch.** They change no balance.
   - All eight.
   - Only Step 1, then playtest.
2. **Customs at Haven ranks.**
   - **Recommended: yes, as trades between two goods (each with a small cost), one pick a rank.** Traits already have
     downsides since 2026-11-23, so this follows that.
   - Yes, but positive only (weaker: the genre says positive-only bonuses go unnoticed).
   - No.
3. **Stakes from a night let through.**
   - **Recommended: "taken by the night".** A corruption night that gets through carries off a few goods from the nearest
     chest, and the next raid has a rumour of where they went. It is bounded and recoverable, fits Pillar B, and follows
     RimWorld's "hurt, don't kill".
   - A resident carried off and rescued in the next raid (stronger, but it touches "nobody is lost in a breach").
   - Leave stakes as they are (blight and broken buildings).
4. **Rest until dawn at home.**
   - **Recommended: no for now.** The raid is the time skip, and the night has the corruption nights.
   - Yes, when every player is at a bed.
5. **Priorities.**
   - **Recommended: three levels on workplaces, scaffolds and rings.**
   - A per-person grid like RimWorld's (more control, more to manage).
   - None.

---

## Sources

The web research was done by a research agent on 2026-11-30. Primary pages behind blocks (PC Gamer bodies, the Hooded
Horse wiki) were read through search snippets and secondary guides. Numbers marked unverified there are kept out of this
summary or noted.

- **RimWorld:**
  - Wiki: Mood https://rimworldwiki.com/wiki/Mood · Mental break https://rimworldwiki.com/wiki/Mental_break · Inspiration
    https://rimworldwiki.com/wiki/Mental_inspiration · Raid points https://rimworldwiki.com/wiki/Raid_points · Cassandra
    https://rimworldwiki.com/wiki/Cassandra_Classic · Population intent https://rimworldwiki.com/wiki/Population_intent
  - Sylvester, "The Simulation Dream" https://www.gamedeveloper.com/design/the-simulation-dream
  - RPS, "How RimWorld generates great stories" https://www.rockpapershotgun.com/2016/08/12/how-rimworld-generates-great-stories
  - Wealth complaints https://ludeon.com/forums/index.php?msg=427444
  - Multiplayer mod time https://hackmd.io/@rimworldmultiplayer/faq
- **Against the Storm:**
  - IGF interview https://www.gamedeveloper.com/road-to-igf-2023/how-against-the-storm-managed-to-mix-city-building-and-roguelite-play
  - Adrian Hon https://adrianhon.substack.com/p/against-the-storm
  - Wiki: Impatience https://wiki.hoodedhorse.com/Against_the_Storm/Queen%27s_Impatience · Hostility
    https://wiki.hoodedhorse.com/Against_the_Storm/Hostility · Cornerstone https://wiki.hoodedhorse.com/Against_the_Storm/Cornerstone
- **Gord:** https://pcgamer.com/gord-review · https://wccftech.com/review/gord-review/ · https://gamesradar.com/gord-review ·
  https://gameskinny.com/reviews/gord-review-villagers-and-villains
- **Going Medieval:** https://www.cgmagonline.com/review/game/going-medieval-pc/ · rally points and bell
  https://foxyvoxel.io/2025/11/03/mmt69/
- **Frostpunk:**
  - https://www.pcgamer.com/frostpunk-developers-on-hope-misery-and-the-ultimately-terrifying-book-of-laws
  - https://www.gamepressure.com/frostpunk/the-book-of-laws/zca19a
  - Frostpunk 2: https://siliconera.com/review-frostpunk-2-makes-for-a-more-complex-sequel ·
    https://www.pcgamer.com/games/city-builder/frostpunk-2-factions
- **Manor Lords:** https://wiki.hoodedhorse.com/Manor_Lords/Approval/en ·
  https://www.videogamer.com/guides/manor-lords-settlement-level-development-points/
- **Timberborn:** https://www.ctrl.blog/entry/review-timberborn-colonysim/
- **Oxygen Not Included:** https://oxygennotincluded.wiki.gg/wiki/Stress_Responses ·
  https://forums.kleientertainment.com/forums/topic/112347-the-priority-curse/
- **Dwarf Fortress:** https://techraptor.net/gaming/news/dwarf-fortress-work-system-is-getting-major-upgrade
- **Songs of Syx:** https://store.steampowered.com/app/1162750
- **Stronghold:** https://stronghold.fandom.com/wiki/Fear_Factor
- **Banished:** https://www.pcgamer.com/banished-review
- **Farthest Frontier:** https://www.pcgamer.com/games/city-builder/farthest-frontier-review
- **Kingdoms and Castles:** https://www.pcgamer.com/kingdoms-and-castles-is-a-fun-and-breezy-medieval-city-builder
- **Diplomacy is Not an Option:** https://tryhardguides.com/diplomacy-is-not-an-option-review/
- **Norland:** https://destructoid.com/?p=560264
