# Deep dive 2: the first two hours

2026-12-10. This covers the stretch from the prologue, through the first raids, to the Keeper's view. It is research only: nothing was built, played or tested for it. It follows your answer to Q5 in [GameplaySystemsAnalysis_2026-12-10.md](GameplaySystemsAnalysis_2026-12-10.md) ("Start deep dive 2 now"). Your other 12-10 answers stand and are not reopened here (section 11).

Minutes in this document are played minutes from the playtest logs (`played_min`).

## 1. The answers in short

| # | The question | Recommendation |
|---|---|---|
| 1 | Can a rescue's gate quest be capped at "built and used once", while one person comes home at a time? | **Yes.** Only two quests change: Cleansing the Curse (3 Purified Essence becomes 1) and The Woodcutter's Lodge (8 Fine Planks becomes one cut). The cap alone saves only minutes, because the use steps were never the stall. The stalls were a workplace left unbuilt for 70-96 minutes and one missed "give work" step that blocked a whole rescue for 96 minutes. So do three things together: the cap, people taking up their own trade when they arrive, and the workplace as the tracked next step at the homecoming. The one-person-at-a-time rule stays. |
| 2 | How do we cut idle home time? | **Fix the stalls; add no new system.** The 58-72% home figures from 11-19 to 11-22 were inflated by the old logger. In the most recent clean run, home was 52% of the first two hours, which is about the "half" target. The "idle" part comes in short still moments (the longest was 1.7 minutes), not in time away. What is left is long home stretches while a rescue waits. Cut those with the three fixes above, plus at most one line from The Portal during a long stay (question 3). Log the idle split in the logging batch that is already planned. |
| 3 | Can a new co-op friend join now and walk the prologue later? | **Yes, build it.** A friend with no save makes a character and joins at once as a visitor. Their own journey remembers that the road is still to walk. The next time they play alone, the prologue starts. Their kit is set aside for the walk and comes back when they arrive at their own Haven. Their own story starts there, as it does today. Use in-game invites, since App 480 blocks Steam's "Join Game" (Q23). |
| 4 | Should returning players get a "Begin at the Haven" skip? | **Yes, but only on a machine where the prologue has been finished once, and with walking the road as the default.** The skip gives the same arrival as the walk: the prologue's worn kit, the prologue marked done and one of the three motives (CameForTruth, CameForCoin, CameForKin), because SafeHaven.unity listens for them. The Catch still plays and can be skipped as usual. Pair it with the Tutorials option that is already queued (All / Only new to me / Off). |

## 2. The runs used, and why

The logs are in `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Safe Haven\Playtests`. A run counts only if you played it yourself, without cheats and with the game full screen (`FullScreenWindow 5120x1440` on the Machine row), and if it is either a fresh start or a long run that started fresh.

| Log | Used up to | Why it was used | Caveats |
|---|---|---|---|
| `20261121-151353` | 303.6 min | The only long run played under the one-person-at-a-time rule (commit 5a61b6210, 11-21 00:53, came before the run started) with no cheats. A fresh start, played full screen. | Written by the logger from before 11-23. That logger counted time with the game out of focus, and its home-time rows only exist for sessions 6-10 (82 min). Sessions 11-45 at minute 303.57 are probe loads, so they are left out. |
| `20261127-202056` | 120 min for time shares, 144 min for stalls | The second long run from a fresh start, closer to today's quest order. | **Caveated.** The first cheat ("Breach") comes at 145.19, followed by more cheats and agent probes. Reloads also make played minutes jump back now and then, for example from 121.64 to 113.81 (session 6 to 7). Only the first 144 minutes are used. Tor's arrival at 219.6 is after the cheats, so it is shown but not used. |
| `20261123-194209`, `20261125-144615`, `20261125-184424`, `20261128-161904`, `20261129-180301` | to the end of each (24-44 min) | Fresh starts played full screen. They cover the prologue, the first homecoming and the first raids. | Short runs. `20261123-194209` has no Machine row. `20261128-161904` ends with an F8 bug report. `20261129-180301` is a co-op evening where you hosted from minute 10.5. |
| `20261119-184435`, `20261120-214517` | context only | Your runs from before the rule, kept for comparison. | Written by the old logger, which counted unfocused time and read walking as idle. Rescues were not gated yet. |

**Left out:**
- `20261202-233006` (422 min): played in a window, starts at home, and looks like a soak.
- `20261205-183154` and `20261207-145819`: build runs with 21 and 10 cheats.
- The short co-op probe files: a host and a friend for a few seconds each, many on 11-29 to 12-10.
- Any run whose Machine row says "win" (an Editor or probe run).

**The friends' 11-22 logs were not found.** Your answer to Q5 counted on them. The inbox `Tools/Playtest/Inbox` is empty, and no other copy turned up. The build that was shared, `Safe Haven Builds/Safe Haven 2026-11-22.zip`, exists, but no CSVs came back from it. Everything about friends below comes from your side of the co-op sittings. The ask in [PlaytestDiscord.md](PlaytestDiscord.md) still stands.

**How time was measured:** the time spent in a scene is the gaps between rows in that scene, counted only within one session. Gaps of 5 minutes or more are dropped, so breaks are not counted. Since 11-23, the logger also leaves out time with the game out of focus, and it counts standing still only after 0.25 s.

## 3. The first two hours, measured

### 3.1 Milestones per run

| Run | Prologue | Errands taken | Home to The Door Wakes | First raid starts | First raid | Ingrid home | Bjarne home | Tor home |
|---|---|---|---|---|---|---|---|---|
| 11-21 (clean, long) | 15.3 | yes | 6.2 | 39.6 | came back with Ingrid | 44.1 | 154.3 | 200.4 |
| 11-23 | 7.2 | no | 2.7 | 13.3 | came back without her | (run ended at 28) | | |
| 11-25 a | 15.8 | yes | 3.1 | 21.8 | fell, and the session ended | | | |
| 11-25 b | 7.3 | no | 4.5 | 12.9 | fell (wolf) | 26.0 | | |
| 11-27 (to 144) | 7.5 | no | 4.2 | 13.2 | fell 3 times in a row | 35.8 | 71.0 | (219.6, after cheats) |
| 11-28 | 19.1 | yes | 4.0 | 25.4 | came back with Ingrid | 30.6 | | |
| 11-29 (co-op host) | 9.6 | no | 14.9 | 25.9 | fell | | | |

What this shows:
- **The prologue is short when the errands are skipped**: 7.2-9.6 minutes. Wood for the Road, Anything But Porridge and Meat for the Road add 6-10 minutes when taken (3 of 7 runs). The 11-18 target was 13-14 minutes.
- **A Lesson from Eirik was never started** in any of the 7 runs. It is an optional errand at the camp.
- **Home to The Door Wakes takes 3-6 minutes alone.** The co-op evening took 14.9, with 6.8 minutes on A Light in the Wood while the friend was there.
- **The first raid starts at a median of minute 21.8** (12.9 to 39.6). The plan said about minute 22.
- **4 of 7 first raids ended in a fall.** You chose "no change" here (Q4): a fall means trying again, and the quest waits. It is listed only as time spent. In 11-27, three falls took 22.6 minutes between the first raid and Ingrid coming home.
- **Ingrid comes home at 26-44 minutes** (4 runs). That is on plan.
- **Bjarne and Tor come far later than planned.** That gap is the subject of decision 1.

### 3.2 The plan against what happened

The plan is the first-two-hours table in [QuestRedesign.md](QuestRedesign.md) (lines 206-218).

| Beat | Planned | Measured |
|---|---|---|
| Home from the prologue | about minute 13 | 7.2-9.6 without errands, 15.3-19.1 with them |
| First raid | about minute 22 | median 21.8 |
| Ingrid home | 30-45 | 26.0-44.1 |
| Bjarne home (the second raid in the plan) | 45-60 | 71.0 (11-27), 154.3 (11-21) |
| Tor home, the Hollow found | 60-90 | Tor at 200.4 (11-21). The Breathing Hollow done at 100.1 (11-27) and 225.4 (11-21) |
| The Heartroot | 90-120 | Not reached in two hours in any run. The clean run's two tries, at 242.3 and 291.6, both ended in a fall |
| The Keeper's view (comes with Bjarne since 11-30) | (after the plan) | Not reached in two hours in any clean run. In 11-27 it was first used after minute 290 |

### 3.3 Home time and raid time

| Run | Span | Home share of all play | Home share of home + raid |
|---|---|---|---|
| 11-19 (old logger) | 84 min | 58% | 68% |
| 11-20 (old logger) | 82 min | 69% | 81% |
| 11-21 clean | first 120 min | 75% | 87% |
| 11-21 clean | whole, 304 min | 67% | 72% |
| 11-27 | first 120 min | **52%** | 57% |
| 11-27 | first 144 min | 55% | 59% |
| Fresh starts (11-23, 11-25 a, 11-25 b, 11-28, 11-29) | 24-44 min | 38%, 25%, 46%, 44%, 54% | 54%, 71%, 60%, 79%, 76% |

The target in [CampaignAudit_2026-11-23.md](CampaignAudit_2026-11-23.md) is home at or below about half of the first two hours. The most recent long run (11-27) is at 52%. The clean 11-21 run is at 75% because of one stretch. From minute 80 to about 150, there was no raid at all. That stretch held A Horse of Your Own (34 minutes, 92.6 to 126.8), the chest, fences, Cut Stone and the Cauldron. Between The Smith in the Woods starting (83.6) and Bjarne's rescue (154.3), 65.6 minutes were spent at home.

### 3.4 What home time is made of

These are the home-time rows from the clean runs since 11-23, pooled: 149.8 minutes in all.

| Part | Share |
|---|---|
| Windows | 38% |
| Walking | 26% |
| Standing still ("idle") | 25% |
| Gathering | 8% |
| Building | 3% |

Window time split: Station 19%, Dialogue 17%, Items 14%, the raid planner (RaidPreparation) 10%, Build 8%, Altar 6%, Portal 5%, Character 4%, Skills 4%, Stash 3%, Tutorial 2%.

The idle share is not time away. In the 11-27 clean part, idle came only as short still moments: the longest lasted 1.7 minutes, and only 17.7 minutes in all came in moments over 30 seconds. That looks like reading, looking around and waiting on a craft. The old 11-21 logger shows longer blocks (9.5 minutes in 2-5 minute blocks, and one 5.5-minute block). That is most likely the game out of focus, which that logger still counted.

The median home stay before a raid was 4.7 minutes (11-27) and 5.4 minutes (11-21). Most homecomings are short. A few long stretches make up the large share.

## 4. What the game teaches, and when

Typical minutes come from the fresh starts where the errands were skipped.

| Minute | Quest or trigger | What it teaches | Seen in the logs |
|---|---|---|---|
| 0-1 | A Morning by the Fire | Talking, walking | all runs |
| 0-8, optional | Wood for the Road, Anything But Porridge, Meat for the Road | Chopping, fishing, hunting | 3 of 7 runs |
| optional | A Lesson from Eirik | Striking the dummy, a dodge, parrying Eirik | **0 of 7 runs** |
| 1-4 | The Road East, Shelter from the Storm | Walking with the expedition, building a Campfire | all |
| 4-6 | A Moment of Warmth, Eyes Between the Trees | Resting, the first fight (defending the camp) | all |
| 5-7 | Something Is Coming, The Last Connection | The centre stone, holding the connection | all |
| 7-9 | The One It Caught, A Light in the Wood | Gathering sticks and small rocks, repairing the hearth. Pages: The Ward and Renown, Stations and Work | all |
| 9-11 | The Rootbound Stones | Freeing Life Orbs from the stones | all |
| 11-12 | The Door Wakes | **Four Raids pages open at once:** Setting Out, The Clock and the Way Out, What You Can Lose, Carrying It Home | all |
| 12 | Into the Misty Woods, Bring Ingrid Home, Tools of the Clearing, Strength for the Road | The Companions page, tools, food and drink | all |
| 13 onward | The first raid | Combat pages, each on first use (guard, dodge, parry and so on) | |
| after Ingrid's return | A Roof for the Work, The Weakening Ward, The Alchemist, Cut Stone, A Safe Place, Word at the Fire, Cleansing the Curse, A Draught for the Road, The Smith in the Woods | Pages: Nights and Breaches, Essence, Horses. In 11-27 **these 9 quests started within 8.8 minutes** (36.2 to 45.0) | 11-21, 11-27 |
| with Bjarne | The Keeper's Eye | The Keeper's view: open it, pick a person, mark, give an order | not reached in two hours |
| about 40-85 | Cut Stone | The walk to the Old Quarry (the first lookout, at the Raven Stair, goes on this route per Q25) | 11-27: 40.0 to 85.6 |

What stands out:

1. **The parry is barely taught before the first raid.** The only lesson is optional, and nobody took it. In the first raids, parries were logged in only 2 of 7 runs (1 and 4 parries). Light swings were 44-101 per run. The co-op host was hurt 40 times in the first raid. Parry, then backstab, is the move the combat design pays best for. This is a teaching gap, not a first-raid change: the raid stays as it is (Q4). See question 4.
2. **Four Raids pages arrive in one moment**, right at The Door Wakes. A better fit is to give each page when its rule first matters: Setting Out at the door, The Clock and the Way Out on entering, What You Can Lose at the first fall or first exit, and Carrying It Home at the first return. This is a small change to when pages open. It fits the Tutorials option that is already queued. It was not checked in play how the four pages appear on screen today.
3. **The "give work" step is taught only by quest text.** In the clean run it worked for Ingrid (minute 54.3) and Bjarne (minute 155.5, at once). For Tor it was never done, and that blocked a rescue (section 5).
4. **The first homecoming with Ingrid starts 9 quests in 9 minutes.** That matters for your Q12 ("count first"): it is the homecoming to count.
5. **The Keeper's view is taught well, but it comes late,** because it comes with Bjarne. Moving Bjarne earlier (decision 1) brings it into the first two hours without changing the Keeper's Eye itself.

## 5. Where the first two hours stall

Ranked by minutes lost in the clean runs.

1. **A missed step in a gate quest: 96 minutes.** In 11-21, Tor's The Woodcutter's Lodge started at 207.8. The Lodge was built at 212.1. But Tor was never given the Carpenter's work (there is no JobAssigned row for him). The steps must be done in order, so the quest stood at "Give Tor the Carpenter's work" until the run ended at 303.6, and Eirik's rumour never opened. Fine Planks did come home from raids, but none were cut at the Lodge. Why the job was never given is not known: the logs do not show what the talk menu offered.
2. **A cheap workplace left unbuilt: 71+ minutes.** In 11-27, A Smith's Hearth started at 73.1. The Smithy (24 Grey Stone, 8 Rough Stone Block, 8 Rough Plank) still stood unbuilt when the clean part ended at 144, after 3 raids. Rough Stone Blocks were being cut at 115-122. You were playing the main story and the Tale quests in between (The Breathing Hollow, Smoke in the Grey Pines, What Breathes Under the Roots). The 12-10 analysis (whole-4) found the same pattern in the whole log: the Forge was built 96 minutes after the quest started, and the Lodge waited 222 minutes.
3. **A long home stretch while a rescue waits: 65.6 minutes.** This is 11-21, Bjarne's rumour, described in 3.3. It was your choice of home work, not a wall, and some of it was the horse, which you want early ("horse first").
4. **A workplace waiting on raid items: 37.6 minutes.** In 11-21, The Alchemist took two raids, because the Purification Altar needs 4 Life Orbs. In 11-27, The Alchemist and Cleansing the Curse together took 8.5 minutes. It depends on what the raid gives.
5. **The repair step: 18 minutes.** In 11-21, A Smith's Hearth's Smithy stood 12 minutes after the quest started. The single repair took 18 minutes more, with a breach and a death at home in between.
6. **The use steps themselves: 1-5 minutes.** Cleansing the Curse took 1.8 minutes (11-21) and 2.6 minutes (11-27). The 8 Fine Planks took 5 minutes (11-27, inside the cheat part).
7. **First-raid falls: 5-23 minutes.** Not a change (Q4). Listed only so the times add up.

So the delays come from **finding the next step and getting round to it**, not from how much each step asks.

## 6. How similar games pace their first two hours

"From knowledge" marks facts not checked against a source today. "Uncertain" marks facts where the sources disagree or are old.

| Game | The first two hours | What it teaches, and how | What it means for us |
|---|---|---|---|
| Valheim | You start at the stones in the Meadows. Hugin the raven appears near new things and explains them (from knowledge). The first boss, Eikthyr, is called at his altar with deer trophies (from knowledge). No reliable measured time to Eikthyr was found; guides give wide ranges (uncertain). | A hint appears when you meet the thing. Hugin can be turned off in the settings (from knowledge). A friend joins at once with their own character ([Game Server Kings](https://www.gameserverkings.com/knowledge-base/valheim/how-to-play-valheim-with-friends/)). | Give pages when their thing first matters. Joining a friend has no gate. |
| Enshrouded | You wake in the Cinder Vault. Your first Flame Altar costs 5 Stone. The quest Find the Sleeping Survivor leads to the Ancient Vault, where you wake the Blacksmith, Oswald Anders ([allthings.how](https://allthings.how/enshrouded-1-0-the-early-game-from-starting-tomb-to-first-ancient-spire/)). | Rescue one survivor, then give them a place. Once the Blacksmith is summoned, "Forge a Weapon" (do the job once) and "The Blacksmith Needs A Shop" open together (see [QuestFlowReview_2026-11-20.md](QuestFlowReview_2026-11-20.md)). Newcomers on a friend's server skip the tutorial server quests and "jump into the same action as their friends" ([Enshrouded](https://enshrouded.com/en-US/news/on-quest-progression)). | This is the same shape as our gates: one person, one building. Their first use step is one item, not a batch. Their co-op lets a newcomer skip the tutorial. |
| RuneScape: Dragonwilds | The tutorial quest First Steps passes you between four teachers: the Wise Old Man, Doric (stations and building), Vannaka (fighting rats, cooking) and Zanik (magic). Then comes Dragon Slayer ([wiki](https://dragonwilds.runescape.wiki/w/First_Steps)). The tutorial can be refused at the start and finished later ([wiki](https://dragonwilds.runescape.wiki/w/First_Steps)). | One system per teacher, given in a chain. | Our people already teach one building each. A tutorial that can be refused matches the Begin at the Haven idea. |
| Grounded | The first quest, the Mysterious Machine, is a crafting tutorial: fix the lasers with things you make ([Gamer Guides](https://www.gamerguides.com/grounded/guide/walkthrough/main-story-quests/the-mysterious-machine)). Recipes are learned by scanning at the analyzer in the field station ([guided.news](https://guided.news/en/guides/grounded-beginners-tips-release/)). BURG.L comes later, in the Oak Lab (from knowledge). How long these take is uncertain, and the guides are from different versions. | The player learns by doing one job, not from pages. | The first "use" step is a lesson worth one try, not eight. |
| Sons of the Forest | There are few tutorials. You open the emergency pack and follow the GPS. Kelvin is your early helper and takes orders. Mutants start out wary and grow bolder over the days. (All from knowledge; the guide pages found could not be read to confirm.) | You learn by exploring. A helper gives the base life. | The Keeper's view plays Kelvin's role. It matters most once there are two or three people, which is why Bjarne's timing matters. |
| Escape from Tarkov (and similar) | Early deaths are expected. A free run with a random kit makes the next try cheap. Time in the hideout is short (from knowledge). Arc Raiders' exits close on their own timers ([allthings.how](https://allthings.how/arc-raiders-extraction-elevators-hatches-and-timers-explained/)). | Losing is how you learn. | It matches your Q4: a fall means trying again. Nothing to change. |

**The lessons for us:**
1. Survival games with rescued helpers ask for **the station placed and the job done once**, not a production run (Enshrouded's "Forge a Weapon"). That supports decision 1.
2. **Co-op joining is open from minute one** in Valheim and Enshrouded. That supports decision 3.
3. **Tutorials can be refused or turned off** (Dragonwilds, Valheim). Helldivers 2 runs its training once and lets you replay it from the menu ([wiki](https://helldivers.wiki.gg/wiki/Earn_Your_Helldiver_Cape)). That supports decision 4 and the Tutorials option.
4. **Hints come when the thing first matters** (Valheim's Hugin). That supports spreading out the four Raids pages.

## 7. Decision 1: the gate quest capped at "built and used once"

**Recommendation: yes. Keep one person at a time. Make three changes together, because the cap alone saves only minutes.**

### 7.1 The cap

| Gate quest | Its rumour opens for | Its use step now | Proposed |
|---|---|---|---|
| Cleansing the Curse (Ingrid) | Bjarne | Purify until you have 3 Purified Essence | **1 Purified Essence** |
| A Smith's Hearth (Bjarne) | Tor | 1 repair | No change: already capped |
| The Woodcutter's Lodge (Tor) | Eirik | Cut 8 Fine Planks at the Woodcutter's Lodge | **One cut** (amount 2, which is what one cut gives) |
| The Watch | Yrsa | Building only | No change |
| Show Me Your Kitchen | Gunnar | Building only | No change |
| Hides and Hooks (Gunnar) | Liv | 4 Rough Hides, then the Hunter's Lodge | No change. The hides step counts hides already held, and the Lodge itself costs 4 Rough Hide, so it adds no extra use. |
| Runes for the Road | Asa | The Cauldron and one Wayfinder Rune | No change: already capped |
| Good Dirt | Runa | Farm Plot | No change |
| Eyes in the Woods | Hild | Come home from a raid | No change |
| Stone on Stone (Hild) | Sigrid | Smithy, Workshop Tier II, Cottage | No change now. It is three builds, but it lies well past two hours. Look at it after a mid-game playtest. |

This is a data change in two quest assets (each step's amount and text, and the Lodge quest's description), plus Tor's waiting line (Tor.asset, Their quests at home › The Woodcutter's Lodge › Waiting Text). That line is voiced and needs a new take. The amounts that are dropped may come back in each person's later quests where one fits. Nothing is removed from the game.

### 7.2 People take up their own trade when they arrive (from Bjarne on)

- **Now:** each gate quest has a step such as "Give Tor the Carpenter's work". The work is given from the talk menu's "Work as ..." rows, the person's page or the Keeper's view. The steps run in order, so a missed job step blocks everything after it.
- **Proposed:** from Bjarne on, a rescued person takes up their own trade by themselves on arrival if nobody holds it. The step already counts a job that is held (`countAlreadyOwned: 1`), so it completes at once, and no quest data changes. Ingrid's The Alchemist keeps the step, so the player learns where work is given. The player can still change anyone's work at any time.
- **Why:** this is the single biggest stall measured (96 minutes, and it blocked a rescue). It also follows your light-management rule.

### 7.3 The workplace as the next step at the homecoming

- **Proposed:** when a person comes home, their gate quest becomes the tracked quest in the existing quest list, with the building's cost shown. There is no new marker or icon (the HUD rule). Log a row when its scaffold is placed. This is the proposal from the 12-10 analysis (whole-4).
- **Opening the next rumour at the scaffold** stays held back. Ask about it only if the next playtest still shows long waits.

### 7.4 What it would have changed

These are estimates, not measurements.
- **11-21:** Eirik's rumour would have opened at about minute 213 instead of never, so about 90 minutes sooner.
- **11-27:** the Smithy was the tracked step from minute 73. If it had been built within one homecoming, Tor would have arrived at roughly minute 100-110 instead of after the cheats.
- **Bjarne's 65-minute wait in 11-21** would not change. That time was your choice of home work, and it stays a choice.

## 8. Decision 2: idle home time

**Recommendation: no new system. Fix the stalls, keep home a place to build and decorate, and measure again.**

- **The problem is smaller than the old numbers said.** The 58-72% home shares (11-19 to 11-22) were measured by the old logger, which counted unfocused time and read walking as idle. Measured by the new logger, the 11-27 run is at 52% for the first two hours. The fresh starts are at 25-54%.
- **Idle is not time away.** It comes as short still moments, the longest 1.7 minutes. Pushing the player out of the Haven would cut into building, which you enjoy (CampaignAudit).
- **What does cost time:**
  - homecomings where the next step is unclear (section 5, items 1-2);
  - a long stretch while a rescue waits (item 3).

  Decision 1's three fixes target the first. For the second, one line from The Portal is enough (question 3). It goes under the portal's own switch, The Portal's Voice. Nothing should force a raid.
- **What stays as it is:**
  - the bag (Q3);
  - "horse first";
  - the region arcs waiting on the horse quest (Q25);
  - no pause for play-and-tune (Q1);
  - no new HUD items.
- **Log, in the logging batch that is already planned:**
  - Split "idle" into waiting on a craft or scaffold, reading a window or page, and away (whole-6).
  - Add a row when a quest step changes, so the stalled step can be read directly.
  - Log a row for each Mechanics page opened.

Window time is the largest share (38%). Station time is choosing and queuing, because finished goods already go to storage (12-10 analysis). Nothing there is clearly wasted, so no change is proposed.

## 9. Decision 3: join now, walk the prologue later

**Recommendation: yes. This is the larger half of coop-4. The banner text ("about N minutes left") and the host's feed line are already queued as the small half.**

**What the logs show.** A new friend today waits for the whole prologue: 7.2-19.1 minutes in your own runs. A first-time player is likely slower, but that is not measured. Your side of the sittings:
- **11-29 morning** (in the 11-27 journey): the friend arrived 55 s after you started hosting and stayed 56 minutes. At minute 230 you joined their Haven for 6 minutes, so they already had a Haven of their own.
- **11-29 evening** (`20261129-180301`, your fresh start): you hosted from 10.5. The friend arrived at 13.5, 3 minutes later. That fits either a save already past the prologue or a prologue walked at the same time as yours; the logs cannot tell. They left at 32.2, 0.8 minutes after your first-raid fall.
- **12-01:** the friend arrived 21 minutes after you started hosting. That fits a prologue being walked, but the logs cannot prove it.

**The flow:**
1. A friend with no save (or with a new character) gets an in-game invite. The menu offers "Join now and walk your own road later", next to "Walk the road first (about 10-20 minutes)".
2. Character creation is the same as today: looks, name, Death Rules. They join as a visitor wearing the kit the prologue would have carried home (the same arrival kit as in decision 4).
3. While visiting, everything works as visits do today. Loot is personal, skills grow, and the guest's save writes only the character. They have no Haven and no quests of their own yet. Their journey is marked as still owing the road.
4. The next time they load that journey alone, the prologue starts at the meadow. The kit they earned is set aside and they walk with the prologue's own kit, so the prologue's fights stay as made. When they arrive, after The Catch, their kit comes back on top of what the prologue carries home. Skills keep their levels.
5. From The One It Caught on, their own story starts as for anyone. With "Only new to me", pages they have already met while visiting stay quiet.
6. The host gets the feed line when the friend reaches their Haven (already queued).

**Rejected:**
- **Skipping the prologue for joiners automatically.** It would cut the opening of the story (Sigrid, Eirik and Runa, The Catch) for exactly the players who have never seen it.
- **Walking the prologue together.** The prologue is a scripted single-player scene with its own cinematics. That is far larger work.

**To check before building:**
- How a journey with no Haven behaves when visiting: which quests and deeds count for a visitor, and what the menu shows.
- What the prologue writes into a save beyond the worn kit.

Effort M.

## 10. Decision 4: "Begin at the Haven"

**Recommendation: yes. Offer it on New Game only when this machine has finished the prologue once. Walking the road stays the default.**

- **Who it is for:** testers whose saves break (the alpha notice warns of it), you on a fresh test, and a co-op friend making a second character. It saves 7-19 minutes, plus the tutorial cards if the Tutorials option is set to "Only new to me".
- **What it gives** is the same arrival as the walk:
  - the worn kit the prologue carries home (`WornGearComesHome`);
  - the prologue's quests marked done, with the errands lapsed as they are today once the road has begun;
  - the prologue's finished event;
  - one of the three motives, asked on one picture card (Truth, Coin, Kin). SafeHaven.unity listens for CameForTruth, CameForCoin and CameForKin, and home already checks events the quest log has kept (PrologueHomecoming uses `HasHappened`).
- **The Catch plays and can be skipped** like any cinematic ("Hold Esc or Space to skip"). The One It Caught and everything after it run as usual.
- **Home already copes with a start without the prologue.** PrologueHomecoming keeps a path for old saves and direct Editor starts, so the main new work is the menu row and a full list of what the prologue writes.
- **How the machine knows the prologue was finished:** a per-machine flag, kept like the "Only new to me" page titles.

Effort S-M. To check before building: the full list of what PrologueDirector and the prologue scene write. Only the worn kit, the finished event and the motive events were traced.

## 11. What this dive leaves alone (your 12-10 answers)

- **The first raid:** no change (Q4). mustExtract stays. A fall means trying again. There is no gentler first visit and no grace. The parry lesson in question 4 is about the camp, not the raid.
- **The bag** stays as it is (Q3). There is no play-and-tune pause (Q1).
- **No toll** at the Brukam (Q8). **No Steam App ID of our own yet** (Q23), so in-game invites only.
- **The horse quest** keeps waiting before the region arcs (Q25 and the 11-27 rule). For Q25's "two homecomings" test: in 11-21, A Horse of Your Own took 34 minutes, all within one home stay. In 11-27 the first horse was tamed at minute 84, 8 minutes after it was met.
- **The first lookout** goes at the Raven Stair on the Cut Stone route (Q25). Measured, Cut Stone ran from minute 40 to 86 in 11-27, so the lookout lands in the first hour or a little after.
- **The picks you made in Q20** are not reopened.
- **building-9 (Homestead to Hamlet):** these logs predate the oaths. Homestead came at 40.4 in 11-27, and Hamlet was not reached by 144. In 11-21, Hamlet came at 179.0. R6 stays open until logs from after 12-08 exist, as building-9 said.
- **progression-4 (tier I length):** in the first two hours everything is tier I, which is as designed. The clean run raised the portal to Tier II at 189.5, after Steady the Door, which needs both Cleansing the Curse and A Smith's Hearth. Decision 1 brings that earlier as a side effect. The length of tier I belongs to the matched-tier combat session (playtest 2).

## 12. Questions for you

1. **The gate cap amounts.** Cleansing the Curse drops from 3 Purified Essence to 1. The Woodcutter's Lodge drops from 8 Fine Planks to one cut. The other gates stay.
   *Recommended:* yes to both.

2. **People take up their own trade on arrival.** From Bjarne on, a rescued person takes their own work if nobody holds it. Ingrid's The Alchemist keeps its "give work" step to teach it.
   *Recommended:* yes. This was the largest stall measured.

3. **One line from The Portal during a long home stay.** At most once per home stay: after 15 minutes at home, while a rescue's rumour waits. For example: "I can open the way, little one. Someone still waits for you in the mist." The line shares the Options › Audio switch with the portal's raid lines (Q9). That switch is named "The Portal's Voice", and its help text covers this line too if you approve it. [PortalRaidLines_2026-12-10.md](PortalRaidLines_2026-12-10.md) lists the line after its 15 raid lines, as a proposal that waits on this question. It is not one of the 10-15 raid lines.
   *Recommended:* yes, under the shared switch, which is on by default. If you count the line as a HUD extra, say no to the line instead: one switch cannot be on for raids and off at home.

4. **A Lesson from Eirik on the road.** Today it is an optional errand that nobody took. Make a short form part of A Morning by the Fire: the dummy, one dodge, one parry, about a minute. The three errands stay optional, and the first raid stays as it is.
   *Recommended:* yes. The prologue without errands is 7-10 minutes, well under its 13-14 minute target, and the parry is the move the combat pays best for.

5. **Join now, walk later: the kit during the friend's own prologue.** Set it aside and give it back on arrival, or let them walk the prologue wearing it?
   *Recommended:* set it aside, so the prologue plays as made.

6. **Begin at the Haven: who gets it, and the motive.** It is offered only once this machine has finished the prologue, walking stays the default, and the motive is asked on one picture card rather than chosen for the player.
   *Recommended:* yes to all three.

### Your answers (2026-12-10)

| # | Answer |
|---|---|
| 1 | **No.** The gate amounts stay as they are (Cleansing the Curse 3 Purified Essence, The Woodcutter's Lodge 8 Fine Planks); Tor's line is not re-recorded. |
| 2 | Yes: from Bjarne on, a rescued person takes their own trade on arrival if nobody holds it; Ingrid's The Alchemist keeps its "give work" step. |
| 3 | Yes: the home-stay line, under the shared "The Portal's Voice" switch. |
| 4 | Yes: a short A Lesson from Eirik inside A Morning by the Fire; the errands stay optional. |
| 5 | Set the kit aside and give it back on arrival. |
| 6 | Yes to all three: Begin at the Haven only after this machine finished the prologue, walking stays the default, the motive is asked on one picture card. |
