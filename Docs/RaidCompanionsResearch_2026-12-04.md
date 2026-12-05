# Raid companions: a reason to bring each person (2026-12-04)

The request: "look at how we can make npcs better to use in raids. give them unique mechanics and a progression system which
makes them stronger over time". Nothing is built yet. The questions at the end decide what gets built.

## 1. What a companion is today

| | As built |
|---|---|
| How they fight | Two kinds for eleven people: **Fighter** (Bjarne, Eirik, Liv, Sigrid, Tor, Gunnar, Hild, Ingrid, Yrsa) and **Archer** (Runa, Asa). A smith, an alchemist and a rune scholar all fight the same way. |
| What they do besides fighting | Bandage themselves, keep low while the player sneaks, take orders from the Alt wheel (follow, stay, guard me, keep back, attack my target). They don't gather, carry, scout or use a skill. |
| How they grow stronger | Every gain is a percentage nobody sees in play. Bond Trusted (3 raids) and Sworn (8 raids) give +15/30% health and +10/20% damage. Melee or Archery gives +1.5% damage and +0.5% dodge a level above 10. A Fighting Heart gives +20% for a raid. Traits, marks and two kit slots give small percentages. |
| What they risk | Lost to the forest: found again on a later raid as a stranger, with bond 0, no job and lost memories (GDD §8.4). |

**The problem.** GDD §15.5: "a companion's utility must justify the genuine risk of losing them". Today the honest answer is
"some extra damage". It is the same whoever comes along, so who you bring isn't a choice, and losing them costs a lot more than
bringing them gains. The progression has the problem you raised about skill perks on 12-01: "boring increases in numbers".

## 2. What similar games do

| Game | What makes companions matter | What fits Safe Haven |
|---|---|---|
| **Elden Ring** (Spirit Ashes) | Few summons, each with its own move set and role (tank, ranged, swarm). One clean upgrade line. | A role per person beats a stat per person. |
| **Palworld** | Each pal has one **Partner Skill** the player calls on, plus work it is suited to. | One signature action per person, from their trade. |
| **Mass Effect / Dragon Age** | A loyalty quest unlocks the companion's best power and settles who they are. | A personal quest at the top bond rank. |
| **XCOM** | Classes, and at each rank a **pick between two abilities**. Losing a veteran hurts because you shaped them. | Two-way picks at the bond ranks. |
| **Dragon's Dogma** (pawns) | Pawns **learn enemies** by fighting them and tell you their weaknesses. | Kills per creature are already counted (`Companion.KillsBy`): turn them into lore you can see. |
| **Darkest Dungeon** | Expeditions leave quirks, good and bad; the class decides the role. | Marks already do this. |
| **Fire Emblem** | Friends side by side get support bonuses. | Friends and rivals already exist, but not on raids (one companion). |
| **Diablo IV** (mercenaries) | One **Reinforcement** skill fires on a trigger the player picks, e.g. "when I dodge". | Signatures that fire by themselves when the moment is obvious. |
| **Enshrouded / Valheim** | Followers are workers, not fighters. | A warning: a raid companion has to do something on the raid. |

Lessons, in order of weight:
1. **Who you bring should be a choice of role**, not of percentage.
2. **Progress should unlock actions and rules**, with a pick, as in XCOM and Mass Effect. Numbers go underneath, as now.
3. **Learning by doing, made visible**: "Gunnar knows wolves" says more than +5% damage.
4. **Little to manage**: one call, good defaults. This also follows your note that RimWorld is too heavy.

## 3. The recommendation

Each person brings three things on a raid, all set by data on their `ResidentDefinition`, so changing one person never means
changing code:

- **A fighting style**: how they fight (five, up from two).
- **A knack**: something useful their trade does on a raid, always on, never managed.
- **A signature**: one action you call when you want it (Alt wheel, or a key of its own). It also fires by itself when the
  moment is obvious, so ignoring it still works.

The bond ranks become the progression: each rank unlocks something new and asks for a pick.

### 3.1 Styles (replace Fighter and Archer)

| Style | How it fights | Who |
|---|---|---|
| **Shield** | Slow blows, blocks, keeps enemies on itself (draws their attention when it hits) | Eirik, Bjarne |
| **Blade** | Quick blows, flanks to the enemy's back while you hold its front | Sigrid, Yrsa, Tor |
| **Heavy** | Two-handed, slow; staggers (fills the enemy's poise) and sets up your finishing blows | Hild, Gunnar |
| **Bow** | As the Archer today | Runa, Asa |
| **Support** | Stays back, light blows, works through the signature and knack | Ingrid, Liv |

Each style is a `CompanionDefinition` asset as today, plus a few new tuning fields (draw attention, flank, poise damage). The five
styles keep their AI in `CompanionTactics`: Shield and Blade add a place to stand relative to the enemy, and Heavy is
Fighter with other numbers.

### 3.2 Knacks and signatures, per person

| Person (trade) | Knack (always on) | Signature (called; fires by itself when...) |
|---|---|---|
| **Ingrid** (Alchemist) | Bodies and plants she passes give a herb now and then | **Tonic**: throws a healing draught to you (...you drop below 30%) |
| **Bjarne** (Smith) | Your weapon loses half the wear while he is up | **Brace**: shield up, takes the next heavy blow meant for you (...a heavy is aimed at you) |
| **Tor** (Carpenter) | Mends a broken cart wheel or a breach-damaged bridge on the raid | **Stakes**: a short row of sharpened stakes that slows and hurts what crosses (...three or more close in) |
| **Eirik** (Warden) | Enemies need longer to notice you while he keeps watch beside you when you stand still | **Hold the Line**: taunts everything near onto him for 6 s (...you are hit from two sides) |
| **Yrsa** (Cook) | At a camp or rest stone she cooks: the raid's hunger and thirst fall slower for both of you | **Hot Broth**: stamina back and a short warm buff (...in frost or a long fight) |
| **Gunnar** (Hunter) | Skins beasts he helped kill: an extra hide or meat on the body's loot | **Snare**: a trap at a spot, roots the first beast (...a beast charges you) |
| **Liv** (Rune Scholar) | Opens rune locks and reads the raid's event stones without the right item | **Frost Rune**: marks an enemy; it slows and takes more from you (...an elite or boss is fought) |
| **Asa** (Farmer, Stablehand) | Beasts calm near her: wolves and boars notice the party later | **Pinning Shot**: an arrow that holds an enemy still for a moment (...one flees with something, or charges) |
| **Hild** (Mason) | Breaks ore and stone nodes on the way: a share of each node you work goes in your bag | **Ground Strike**: a slam that knocks down the small enemies around her (...three or more are on her) |
| **Runa** (Tracker) | Hidden enemies and a lost person's tracks show near her; the briefing's rumour is a step closer | **Raven's Mark**: shows every enemy near for 10 s, through mist (...entering a site) |
| **Sigrid** (Leader) | The extraction alarm brings fewer enemies; a lit exit holds a little longer | **Rally**: you both get stamina, poise and a short damage lift (...you get up from a knockdown) |

**How signatures are built:** most reuse the player's skill data (`SkillDefinition`: status on enemies in a radius, traps left
behind, a heal, buffs, attack, look and VFX). Frost Rune, Raven's Mark and Hunter's Snare exist as player skills already. A
`CompanionSignature` asset names a `SkillDefinition` (or a companion-only action such as Brace or Hold the Line), its cooldown
(about 30-60 s) and its "fires by itself when" rule. One caster for companions reads the same skill data as the player's.

**Knacks** are new `TraitEffectKind`s with readers, the way traits already work: a knack is a short list of effects on the
person's calling, read by the system it touches (loot on bodies, wear, gathering, detection, raid needs, extraction alarm).

### 3.3 Progression: the bond ranks unlock things, with picks

Today: Trusted at 3 raids, Sworn at 8, worth percentages only. Proposed ladder, using the bond points that already exist
(raids, lessons, gifts, asks):

| Bond rank | What it unlocks |
|---|---|
| **Companion** (first raid) | Style and knack. |
| **Trusted** (3) | The **signature**. **Pick one of two upgrades**, e.g. Ingrid's Tonic also cures poison, *or* splashes both of you. Eirik's Hold the Line lasts longer, *or* he hits back at what strikes him. |
| **Sworn** (8) | A **second pick** of two rule changes for their style, e.g. "Bjarne takes a killing blow for you once a raid", "Runa's arrows go through mist". Their **personal quest** opens. |
| **Oathbound** (their quest done, about 12) | A **stand**: a once-a-raid action that turns a fight (Sigrid: "Haven!", the party ignores staggering for 10 s; Hild: brings down a tree or rock face on what is in front). Their **heirloom** kit piece. |

The numbers stay underneath (their Melee or Archery level, kit, traits). Raise or lower them in tuning, not in this design.

**Creature lore** (Dragon's Dogma): kills per creature are counted already. At 10, 25 and 50 kills of a kind they **know it**.
They call out its attack early (its tell shows a little sooner on screen), then deal +10% to it, then +20%. This shows on the
person's card as "Knows: Wolves II". A fear mark of that creature still turns into its opposite as today.

Losing them stays as built, and costs more now. A stranger found again keeps the **picks** (the body remembers) but loses the
**rank**, so the signature waits until Trusted again. That ties into the memories already coming back.

### 3.4 Making the choice easy to read

- **Raid planner**: each person's card shows style, knack and signature as three picture cards with names (no text walls), plus
  "Knows: Wolves II" when this raid has wolves.
- **HUD**: the companion's portrait next to the vitals with a ring for the signature's cooldown. Pressing the key while it is
  ready calls it.
- **Results screen**: one line per thing they did ("Tonic ×3, 2 hides skinned, wolves known II").

## 4. Build order (if approved)

1. **Measure first**: playtest rows for a companion's share of the damage, times downed and signature uses. Run a probe raid with
   a Fighter to get today's baseline.
2. **Data**: `CompanionCalling` (style, knack, signature, picks) on each `ResidentDefinition`; the five styles as assets;
   Fighter/Archer kept for the prologue and guards so nothing breaks.
3. **Signatures**: the companion caster plus the "by itself when" rules; the six that reuse player skills first, then Brace, Hold
   the Line, Stakes, Rally, Ground Strike.
4. **Knacks**: the new effect kinds and their readers.
5. **Ranks and picks**: the picks on the person's Talents tab, using the existing passion-pick flow; Oathbound and heirlooms.
6. **Creature lore** from `KillsBy`.
7. **UI**: planner cards, HUD ring, results line. Cheats on the F1 People tab. Tests per class.
8. Personal quests: three people first (Eirik, Ingrid, Runa), the rest after you have played those.

Steps 1-7 are code and data. Step 8 is writing, the biggest piece.

## 5. Questions

1. **The whole shape (styles + knack + signature, ranks with picks)?** Recommended: yes, as above.
2. **Calling the signature**: called and also fires by itself when the moment is obvious (recommended), called only, or by
   itself only?
3. **How many companions on a raid**: keep one (recommended for now: everything is tuned for one), or a second place at a later
   portal tier? A second would bring friends/rivals into raids (Fire Emblem).
4. **Personal quests**: three first, then the rest (recommended), all eleven, or none (Oathbound from bond alone)?
5. **Found again after being lost**: picks kept, rank lost (recommended), or both lost as today's rule for the bond?

## 6. Your answers (2026-12-04): "as recommended"

1. The whole shape: yes. 2. Signature: called, and by itself when the moment is obvious. 3. One companion per raid. 4. Personal
quests: three first. 5. Found again: picks kept, rank lost.

## 7. As built (2026-12-04)

Steps 1-7 are built. Code and data map: ARCHITECTURE.md, "Going along" › Raid callings. Checked in Play on a copy of Hakon's journey
(isolated saves). Eirik walked in as a Shield with his knack on the player. Hold the Line fired by itself and turned three draugs on
him. Unbroken stood him up. All eleven signatures and the three stands fired with no errors. The knacks' readers saw their amounts, and
the planner line and Talents-tab picks read right. You haven't played it.

**Where it differs from §3:**
- **Tor's signature is Low Cut** (slowed and bleeding round what he fights), not Stakes. Stakes need a model and a hazard of their own.
- **Ingrid's knack is Field Dressing** (1% health every five seconds out of a fight), not herbs found as you go. It is a stat the game
  already reads, and herbs from bodies would cut into Foraging.
- **Sigrid's knack is a third quicker exit hold**, not a smaller extraction alarm. The alarm's spawn group has no knob to turn.
- **Asa and Gunnar both use the Hunter's Snare blow**: Asa shoots it as an arrow, and Gunnar throws it.
- **Self Guard** was added after the first Play check, where three draugs took Eirik from full to nothing inside one Hold the Line. While
  a taunt or Brace lasts, the companion now takes less: Hold the Line 35%, Brace 25%, the Warden's Oath 50%. Bulwark or Shield Wall add
  to it.
- **No heirloom items yet.** A calling's Heirloom field is empty until the personal quests are written.
- **The HUD shows the signature as text** on the companion's line ("Hold the Line 24 s", or its key when it is ready), not as a ring
  round a portrait.
- **Seen in the probe, not caused by this work:** on the raid HUD the "Well Rested" status overlaps the "At risk" line. Neither was changed here.

**Numbers to tune after playing:** signature cooldowns (25-60 s), lore at 10/25/50 kills, knack reach 25 m, Oath Bond 12, and each
style's damage, speed and health. All of them are in the assets.

## 8. The three personal quests: outlines for you to approve

Built so far: `QuestDefinition` › Reward Oath. Completing a person's quest swears their oath. With the bond at 12 they are Oathbound, and
their stand opens.

- **Eirik, "The Warden's Oath".** He swore once to keep his sister Sigrun and failed when the mist took her. A rumour (urgent while
  the quest is under way) points to a barrow where her brooch lies among the dead. On that raid he asks you to hold the barrow's
  mouth with him while the mist closes, a timed defence. At home, at the stones, he swears his oath to you instead. Sigrun herself
  stays for Act II.
- **Ingrid, "What the Mist Takes".** She wants a draught against the mist's sickness. You bring her a Mist-touched creature's heart
  and Moonmoss she must gather herself. She goes along on a raid and has to come home alive, and she won't leave the moss half-picked.
  She brews it at the cauldron, and Breath of Life is the draught's last use.
- **Runa, "The Man in Grey"** (dark, as you like it). She confesses that she was paid to report the stones. She asks you to follow her
  marks after dark on a raid to his camp. There you choose: let her settle it alone, or stand with her. Either way she comes home and
  swears. This touches Act II's antagonist, so it needs your word on how far it goes.

## 9. Improvements built (2026-12-04, the user's "do recommended")

1. **The signature comes with the first raid.** It no longer waits for Trusted, so a companion's first raid shows who they are. Trusted
   still asks a pick that shapes it, and someone found again keeps it.
2. **The knacks say what they did.** The results line reads, for example, "Watchful: at your side 3:10", "Smith's Eye: your weapon wore
   14 less", "Skinner: 3 more from the bodies", "Tracker: spotted 5 creatures early" or "Leader: held the exit 9 s quicker". Skinning also
   posts "+1 Rough Hide" as it happens.
3. **They make openings for you.** A foe Hold the Line or Brace turned on them is open to your backstab while it is on them (the
   backstab marker shows), never an elite or a boss. A foe their own blow staggered is called out ("Now! The draug's open!") so you turn
   for the backstab or the finishing blow. The Heavy strike's poise went from 25 to 45 after the Play check: Hild staggered nothing in
   20 s against three draugs (140 poise each, recovering 15 a second). The Hunter's Snare was already torn loose by Earthbreaker.

Checked in Play: fresh Eirik (bond 1.3) had Hold the Line, and it opened all three draugs to backstabs. Hild staggered a draug and
called it. The results said "Eirik made it home: Watchful: at your side 3:10, called on 4 times".

**After the review of these improvements (2026-12-04):**
- A call-out gives one backstab. Before, every swing at a called-out foe was a backstab: it broke the foe's strike at the companion
  each time and taught its whole pack to read the backstabs you earn. Now that backstab uses up the opening, the strike at the companion
  goes on, and nobody learns from it.
- The opening belongs to the companion who called the foe out.
- The backstab marker shows as soon as a foe is called out.
- **In co-op only the host sees the opening.** A guest's copy of the creature isn't told, because every bit of the creature's pose
  message is already used. Telling guests needs a new byte in that message.
- The knacks count more carefully: the tracker only for what only the tracker showed, the exit at the contested rate, and the cart only
  while moving. Skinning's message reads "one more Rough Hide on the body".

## 10. Built after the user's "do all recommended" (2026-12-05)

**The three personal quests, as outlined in §8.** Each is offered in talk once the person is Sworn (bond 8; Oathbound still needs 12),
after the second quest of their own line (Eirik: Hold the Line; Ingrid: A Draught for the Road; Runa: Read the Ground). Each one's rumour
is urgent while it is under way, and its choice needs them along.
- **Eirik, The Warden's Oath.** Sigrun's Barrow (Misty Woods): hold the barrow's mouth with him for 45 s against draugr; Sigrun's brooch
  lies among the bones. Handed in to him: you keep the brooch, he swears. Heirloom: the Warden's Clasp (neck: armour 6, health 20).
- **Ingrid, What the Mist Takes.** The Moonmoss Stone (Troll Valley): keep the trolls off her for 40 s while she picks; the last of them
  leaves a Mistheart. Three steps: the moss, the heart, and coming home from Troll Valley with her alive. Heirloom: Ingrid's Phial (neck:
  health 15, stamina 15).
- **Runa, The Man in Grey.** Her marks (Misty Woods, only on a dark run): follow them (a trail of marked trees) to the grey man's camp.
  There: let her go in alone, or stand with her (35 s against his dead men). Either way she brings back his ledger, and the save remembers
  which you chose. Heirloom: the Raven-feather Ring (ring: crit 5%, speed 3%).

**How far Runa's quest goes (my call, open to change):** the man in grey himself is not there. The camp is where he meets those he pays,
and the men at the fire are his dead. Nothing is said of who he is or what he wants beyond the stones, so Act II's beats stay his.

**Heirlooms do something:** worn with their person along, that person's signature comes back 20% sooner (Calling Settings › Heirloom
Cooldown Cut). Their icons and the four quest items' were painted with LocalSpawn.

**Also:** the pad calls the companion with both bumpers together (held: the stand), and the raid HUD's conditions (Well Rested) now stand
above the At risk and companion lines instead of on them.

**Not voiced:** the new lines (offers, thanks, event text) have no voice yet.

**Checked in Play (2026-12-05, a copy of Hakon's journey, real saves untouched).** Eirik (bond 1.3) and Ingrid (1.9) kept their quests
back; at 8 Eirik offered his. Sigrun's Barrow: the hold, the brooch, home, handed in, Oathbound at 12, the Warden's Clasp in the bag; worn,
Hold the Line's wait went from 40 s to 32 s. Runa on a night run: her marks, a 78 m trail of seven marks, the Grey Man's Camp standing at its
end, "Stand with her" held, the ledger, the mark saved. Ingrid in Troll Valley: the moss, the heart, and her coming home counted all three
steps. What the check found, and fixed:
- **Nobody was sworn.** Reward Oath swore the oath of Reward Work For, which these quests don't set: the oath now goes to Bond With.
- **A thief ran off with Runa's ledger and the Warden's Clasp** (a troll runt in Ingrid's hold). Thieves now leave quest keepsakes and
  heirlooms alone, and the Moonmoss Stone sends a moss troll that comes for Ingrid instead of runts that come for the bag.
- **A quest's thing could be found as nothing.** Event loot is scaled by the raid's loot (0.8 on a lean run, so one in five rolled 0, the
  red thread too). A quest's keepsake is now found whole.
- **The HUD fix moved Well Rested into the message feed;** the feed now rests above the whole column.

## 11. Polish after the user's "do 1-5" (2026-12-05)

1. **How far to Oathbound** is said once the oath is sworn: "Oathbound at bond 12 (now 9)" on their Talents tab and in the results'
   line for them (`CompanionCallings.OathWords`). Said as bond, since gifts, kit and lessons grow it as well as raids.
2. **"Come back with Eirik" leaves the site standing** (Raid Event Choice › Leaves Site Open): a companion down when you arrive no
   longer costs that raid's chance.
3. **Runa's marks glow** (a small warm light on each, like a site's), so the trail reads from above at night.
4. **Quests can take things on hand-in** (Quest › Takes On Turn In, the bag then the stash): Ingrid keeps the Moonmoss and the Mistheart
   she brews. Eirik's brooch and Runa's ledger stay yours.
5. **The nine new lines are voiced** (IndexTTS, the usual voices): the offers, the waiting lines and the thanks, directed by hand
   (Eirik's and Runa's confessions Sad, Runa's "after dark" a whisper, Ingrid's thanks Glad). Unheard by anyone yet.

Checked in Play: Ingrid's hand-in took the moss and the heart and swore her oath; the results said "Oathbound at bond 12 (now 10)";
"Come back with Eirik" left Sigrun's Barrow open; the lit marks stand out at night. Applying the voices also dropped four of the
portal's Heartroot lines from the Voice Bank (they are in the Heartroot cinematic, which the harvest doesn't read): put back by hand.

