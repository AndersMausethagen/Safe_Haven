# Skill rewards: from numbers to new play (research, 2026-12-01)

The user: "proficiencies and the skills we can choose from leveling up ... right now they are boring increases in numbers mostly.
Look at what other similar games give and suggest better rewards for each skill and rank that makes the player much better at that
skill or even changes how it plays."

Read for this: Docs/Skills.md, ARCHITECTURE.md › Skills, AgentScripts/BuildProficiencies.cs, all 140 perk assets in
Data/Proficiencies/Perks, PerkTechnique.cs, GDD §16. 14 skills (Horsemanship joined the 13). Sources at the end; claims about
games other than Dragonwilds and Kingdom Come are from knowledge, not looked up.

## 1. What's boring now

- **112 of 140 perks are plain stats.** Seven skills offer the same +8/+10/+15 Max Stamina (Forester's Lungs, Work Song, Wild Tea,
  Strong Wrists, Trail Rations, Builder's Back, Endurance).
- **The level-50 "Master X" perks repeat the level bonus.** Master Feller gives +25% Sweet Spot, which the levels already give.
  Master Angler is +20% Reel Zone; Runemaster is +10% Spell Damage.
- **Even the techniques are mostly multipliers.** Examples: Quick Bite 2x, Raise in a Day 2x, Shadowstep +33%, Potent Remedies
  +30%, Spare Dose 25%, Deadly Draw +50%. Only six change how you play: Riposte, Sweep, Pinning Shot, Silent Takedown, Trample
  and Second Vial.
- **Ranks 20 and 40 aren't real choices.** A technique faces a small stat (Riposte vs +8 Armour). Only Reaver and Warden trade off.
- **Off-theme perks.** Fishing gives Holy Resistance (Nokken's Respect), Woodcutting gives Melee Damage, Mining gave Strength.
- **Text has drifted from the numbers.** Hunter's Eye and Hunter's Patience share a line; Stone Skin's text talks of refining.
- **Gathering and crafting perks barely touch raids**, the core loop.

## 2. Principles from other games

1. **New verbs, not percentages.** Each Old School RuneScape level opens content. Dragonwilds gives spells at milestones
   (Rocksplosion at Mining 11, ore detection at 24). Skyrim's Eagle Eye adds bow zoom. → Every skill's 10 gives a new action.
2. **Forks between two good playstyles.** Stardew's professions at 5 and 10 (Rancher/Tiller, then Artisan/Agriculturist). Kingdom
   Come's either/or perks. → Forks at 20, 40 and 50.
3. **Rule changers with a price.** Path of Exile keystones (Resolute Technique), Grounded's mutations, Kingdom Come's Ironclad.
   → At least one rule-bender per skill.
4. **Change existing moves.** Hades boons change attack, special, cast and dash; Skyrim Sneak multiplies backstabs. → Hook what
   the player already does; no new buttons.
5. **Skills feed each other.** Hades duo boons, Skyrim's smithing feeding combat, Stardew's artisan goods. → Gathering and
   crafting rewards show up in raids.
6. **Visible.** Skyrim's slow time, Valheim's skill-up popups. → Every reward fires the first-use banner (`Techniques.FirstUsed`)
   and has a visible effect.
7. **Identity capstones.** Skyrim's legendary perks, Last Epoch's masteries, V Rising's ultimates. → 50 offers two identities.
8. **Risk rewards mastery.** → Some rewards change what comes home from raids.

## 3. Per skill

**Structure.**
- 10 is a new action and 30 a rule change, the same for everyone. This needs single-perk milestones, a small code change.
- 20, 40 and 50 are two-way forks. Option A keeps the existing technique where it is good.
- Level bonuses stay as background numbers.
- Each reward is a `PerkTechnique` checked through `Techniques.Has`, with its numbers in `TechniqueSettings`.
- UI: a picture card with the name, the words on hover.
- Never touched: movement, dodge windows, invulnerability and swing timing.

### Woodcutting
Hooks: `PlayerGathering`, `FellDirection`, `FelledLog`, `TreeImpacts`, `ForestAnnoyance`, `GatheringNoise`.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Lay the Fall**: choose where a tree falls; a tree landing on a creature knocks it down and hurts it, making trees a raid trap. | M |
| 20 | Steady Rhythm / **Quiet Axe**: half the noise, and the forest's anger builds half as fast. | S |
| 30 | **Clean Through**: a perfect run strips the fallen tree's branches in one stroke. | S |
| 40 | Heartwood Strike / **Hewer**: a charged axe swing breaks shields and wooden barricades. | M |
| 50 | **The Forest's Leave** (the forest's wave never comes for you; perfect runs drop Heartwood) / **Timberfall** (a felled tree's landing knocks down everything near it). | M |

### Mining
Hooks: `PlayerGathering`, the blunt strike type, the breakables from World reactions.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Prospector's Ear**: rich nodes glint within 25 m on raids. | S |
| 20 | Rich Seam / **Rock-Breaker**: the pickaxe hits as a blunt weapon, smashing armoured and stone foes off balance. | M |
| 30 | **Fire-Setting**: a burning node (fire arrow, ember, torch) splits on its next strike. | S-M |
| 40 | Shatter / **Tunneller**: rockfalls and stone breakables open to your pick, for shortcuts and caches. | M-L |
| 50 | **Seam-Sight** (the raid's richest vein shows on the map when you arrive) / **Mountain's Heart** (a run's last critical can bring a geode). | M |

### Foraging
Hooks: `ResourceNode.GatherBy`, statuses, Farm Plot, the raid's small finds.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Herb-Sense**: ingredient icons show from afar on raids. | S |
| 20 | Sweep / **Field Remedy**: chewing a matching herb clears Burning, Frostbite or Rend. | M |
| 30 | **Cuttings**: a rare raid plant can be brought home and planted at the Farm Plot. | M-L |
| 40 | Forager's Haste / **Wild Pantry**: picking and eating at once gives a small heal over time, outside the meal slots. | S |
| 50 | **Huldra's Garden** (once per raid, a marked rare plant leads to a hidden cache) / **Green Hands** (home plots you tend yield double). | M |

### Fishing
Hooks: `FishInTheWater`, `FishSizes`, `FishFight`, `NokkenEncounter`.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Read the Water**: see each fish's size before you cast. | S |
| 20 | Quick Bite / **Trophy Hunter**: big fish take your bait, and trophies can be mounted at home. | S-M |
| 30 | **Turn the Nøkken**: breaking free in time drags it out instead; it drops a Nøkken scale. | M |
| 40 | Double Catch / **Hand-Net**: cast a net for several small fish with no fight. | M |
| 50 | **River Pact** (once per raid, the Nøkken drags a foe standing near water under; M-L) / **Master Angler** (hooked fish tire twice as fast and can't snap the line; S). | M-L / S |

### Weaponcrafting
Hooks: `CraftedWork`, `ItemQuality`, durability, `Inscriptions`.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Field Whetstone**: sharpen on a raid to restore wear and give a short edge bonus. | S-M |
| 20 | Sure Hand / **Smith's Choice**: a Fine piece takes one trait you pick, Heavy (more poise damage) or Keen (more crit). | M |
| 30 | **Reforge**: turn a found weapon into your own make, with your name on it. | M |
| 40 | Runed Make / **Kin-Blade**: a weapon you made gains a visible notch for each boss it kills. | M |
| 50 | **Master's Mark**: your Masterworks carry their material's nature (troll-bone staggers, moonsilver burns the dead). | M |

### Armorcrafting
Hooks: armour wear, `PlayerNoise`, the results screen's kept/lost list.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Field Patch**: mend armour on a raid with hide and cord. | S |
| 20 | Sure Fit / **Quiet Fitting** (silent while sneaking) vs **Heavy Fitting** (more poise, louder). | S |
| 30 | **Trophy Hide**: armour made from an elite's hide keeps one of its affixes. | M-L |
| 40 | Runed Armour / **Bound to You**: on a raid death, one piece you made still comes home. | S-M |
| 50 | **Ward-Sewn**: your Masterworks take one extra Inscription. | M |

### Cooking
Hooks: `PlayerEating`, dishes, resident spirits.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Campfire Cook**: cook one simple dish at a raid campfire. | M |
| 20 | Third Plate / **Shared Pot**: your meals also feed companions and co-op friends. | S-M |
| 30 | **Fine Fare**: meals roll Fine or Masterwork quality with stronger effects. | M |
| 40 | Hearty Meals / **Lure-Meat**: drop cooked bait and creatures go to it (Investigation). | M |
| 50 | **Haven Feast** (a feast before a raid lifts every resident's spirit for a day; M) / **Iron Gut** (spoiled food and raw meat do no harm and count as half a meal; S). | M / S |

### Alchemy
Hooks: `PlayerBoons`, `CoatedFire`, Second Vial, essences into items.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Blade Oils**: frost and bane coatings, after Ember Pitch. | M |
| 20 | Potent Remedies / **Throwing Flask**: throw draughts as a splash, to heal a friend or put fire or frost on foes. | M |
| 30 | **Second Vial**, moved here as the rule change for everyone. | built |
| 40 | Spare Dose / **Bitter Draught**: draughts work at once, but cost max health until home. | S-M |
| 50 | **Beast-Draught** (drink a creature's essence for one of its traits for the raid, like Grounded's mutations or the Witcher's mutagens; L) / **Distiller** (every tonic brews three; S). | L / S |

### Construction
Hooks: `Construction`, `BuildingRepairs`, breaches, residents working like the player.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Stake Line**: hammer a short stake barricade from carried planks on a raid. | M |
| 20 | Patch Up / **Braced Walls**: what you build takes half the damage from breaches. | S |
| 30 | **Raise Together**: idle residents come with hammers to help you build. | M |
| 40 | Raise in a Day / **Plank Bridge**: lay a plank over a stream or gap on a raid. | L |
| 50 | **The Haven Holds**: what you built mends itself overnight. | S-M |

### Melee
Hooks: `PlayerCombat.*`, `MonsterAI.Answers`, `BackstabMemory`, `PlayerFocus`.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Shield Bash**: block then attack staggers small foes and breaks an answering guard. | M |
| 20 | Riposte / **Feint**: release a heavy early to fake it; it baits an answer and resets what the foe has learned about your repeats. | M |
| 30 | Flourishes, already given at 30, plus **Shieldwall** (blocks build Focus like parries) / **Berserker** (no blocking; heavies can't be interrupted). | M |
| 40 | Second Wind / **Execution Chain**: after a finisher, a rush finisher reaches the next staggered foe within 6 m. | M |
| 50 | **Warden** (once per raid, a killing blow leaves you at 1 health with a war cry that Cows nearby foes) / **Reaver** (a kill within 3 s of the last makes the next swing a sure stagger). | M |

### Archery
Hooks: `PlayerArchery`, `ArcheryRules`, `ArrowProjectile`, body loot.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Recover Arrows**: arrows that hit come back with the body's loot. | S |
| 20 | Deadly Draw / **Snap Shot**: a shot right after a dodge looses at full draw. | M |
| 30 | **Steady Breath**: no arm shake for 3 s past a perfect draw, and the nimble can't read the held bow. Slowing time is out because of co-op. | S |
| 40 | Pinning Shot / **Volley**: a charged shot looses three arrows in a fan. | M |
| 50 | **Hunter's Mark** (the first arrow marks a foe; it can't lose you, and everyone's hits on it wear its poise double) / **Ranger** (a shot from the shadows doesn't break stealth). | M |

### Runecraft
Hooks: `PlayerSkills`, Focus circles, statuses, `SkillDefinition.Leaves`.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Ward-Rune**: carve one ground rune; foes crossing it are slowed or get Frostbite. | M |
| 20 | Spell Echo / **Overchannel**: cast without Focus, paying health instead (the GDD's Cursed path). | S-M |
| 30 | **Weaving**: an ability landing on another school's status sets off a reaction, e.g. Ember on Frozen bursts into steam. | M |
| 40 | Soul Siphon / **Bound Rune**: carve an ability onto your weapon; your next swings carry its status, like V Rising's veils. | M |
| 50 | **Galdr** (hold an ability to chant it bigger while you stand still and exposed; the unused Spell_*_Channel loops exist; M-L) / **Runemaster** (ultimates cost one circle less; S). | M-L / S |

### Sneaking
Hooks: `PlayerStealth`, `PlayerNoise`/WorldNoise, `MonsterAI.Investigation`, lockpicking, keys.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Thrown Stone**: a noise where it lands; creatures go to look. | S-M |
| 20 | Silent Takedown / **Still as Stone**: crouched and still in grass or shadow, you go unseen even inside a creature's sight. | M |
| 30 | **Lift**: take keys or loot from a sleeping or unaware creature. | M |
| 40 | Shadowstep / **Vanish**: a perfect dodge when nothing is watching drops you back into stealth. | M |
| 50 | **Chain Ambush** (an ambush kill lunges to the next unaware foe within 8 m) / **Ghost of the Woods** (creatures that lose you are Cowed). | M |

### Horsemanship
Hooks: `PlayerRiding`, `HorseWhistle`, `HorseTravel`, `PlayerBurden`.

| Rank | Reward | Effort |
|---|---|---|
| 10 | **Saddle Pick**: gather plants and loot without dismounting. | S-M |
| 20 | Sure Seat / **Horse Sense**: your horse shies at hidden foes, and a warning shows. | S |
| 30 | **Saddle Haul**: the horse carries a haul sack with no burden on you. | M |
| 40 | Trample / **Rear Up**: stopping from a gallop rears the horse; its hooves stagger and Cow what's in front. Needs a clip. | M |
| 50 | **Faithful Horse**: on a raid death, a bonded horse comes home with its load even if it wasn't tied at the portal. | S-M |

## 4. Build first (fun per effort)

1. **Sneaking 10, Thrown Stone.** WorldNoise and Investigation already exist: a new stealth action on every raid. [S-M]
2. **Runecraft 20, Overchannel.** One cost swap in `PlayerSkills` makes a Cursed playstyle. [S-M]
3. **Woodcutting 10, Lay the Fall.** `FellDirection` and `TreeImpacts` exist; gathering becomes raid tactics and looks great. [M]
4. **Armorcrafting 40, Bound to You** (and **Horsemanship 50, Faithful Horse**). Small edits to what comes home after a death,
   and crafting gains raid stakes. [S-M]
5. **Melee 20, Feint.** Turns "enemies learn your repeats" into something to play against. [M]

**Before building:**
- Retune `GearBalance`, which expects Melee levels per raid tier.
- Settle how single-perk milestones work in code.
- Check every reward in co-op.

## Sources

- [Dragonwilds wiki, Skills](https://dragonwilds.runescape.wiki/w/Skills)
- [PC Gamer, Dragonwilds skill guide](https://www.pcgamer.com/games/survival-crafting/runescape-dragonwilds-skill-tree-levelling-guide)
- [Hack the Minotaur, Dragonwilds skills list](https://hacktheminotaur.com/runescape-dragonwilds/complete-runescape-dragonwilds-skills-list/)
- [Gamer Guides, KCD2 Warfare perks](https://www.gamerguides.com/kingdom-come-deliverance-ii/guide/stats-and-skills/warfare/warfare-leveling-and-perks-guide)
- [Dot Esports, KCD2 perks ranked](https://dotesports.com/kingdom-come/guides/best-perks-in-kingdom-come-deliverance-2-ranked)
