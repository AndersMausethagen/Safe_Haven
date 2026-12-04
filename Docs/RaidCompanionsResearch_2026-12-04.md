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
