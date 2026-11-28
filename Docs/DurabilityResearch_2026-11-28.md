# Durability as numbers: research and a system for Safe Haven (2026-11-28)

The designer's request: durability becomes a number, not a percentage. Better gear has more of it, and wear takes off a set amount. The backpack wears in fights, most of all from blows from behind. A broken pack keeps what it holds but takes nothing new until it is mended. Breaking gear down gives back a little, and very little when it is broken.

## 1. How it works today (from the code)

| Part | Today | Where |
|---|---|---|
| Stored value | Wear is a 0..1 fraction on `ItemStack` (`Durability => 1 - wear`), and the save writes `wear` as a float | `Items/ItemAmount.cs`, `Save/SaveMapper.cs:279` |
| Failed raid | -25% on every deployed piece, so a piece breaks after 4 failed raids | `DurabilitySettings.lossOnFailedRaid`, `PlayerSnapshot.AfterFailedRaid` |
| Tools | -2% on each glancing blow (50 to break). A node gathered under a raid stage's bonus also wears 0.08 x bonus (2.4% at +30%). A clean node wears nothing. The Care stat cuts this | `PlayerGathering.WearTool`, `RaidPacingSettings.ToolWearFor` |
| Weapons | **No wear from use**: weapons wear only on a failed raid | (no `SetDurability` call in `Combat/`) |
| Armour | Each landed blow wears one worn piece, picked by its share of the body (chest 30, head 14, hands 10, feet 8, belt 4). The wear is 2.5% at a 15-damage blow, scaled from 0.25x to 3x, so about 40 normal blows break a piece | `Durability/ArmourWear.cs` |
| Shield | 1% for each blocked reference blow (about 100 blocks to break). A parry wears nothing | `ArmourWear.ShieldWear` |
| Backpack | No wear in fights. A broken pack **loses its slots and carry bonus** (`BackpackCapacity.Consider` skips it) | `Items/BackpackCapacity.cs:114` |
| Repair | Recipe x 0.5 x the missing share x (1 - the Smith's discount, up to 0.5), rounded up, at least 1 of each material. Done at the Workshop or the Smithy. The Field Repair Kit gives back 33% | `Durability/Repairs.cs` |
| Salvage | Recipe x 0.5 x durability, rounded down, so **a broken piece gives nothing** | `Durability/Salvage.cs:51` |
| Not wear | Lanterns (light hours) and waterskins (water) use the same field for another meaning | `ItemStack.LightHours/Water` |

Tiers in the item data: 1 is stone or bark, 2 copper or cured leather, 3 iron, 4 moonsilver, 5 trollstone (`Tiers.Max = 5`). The raid tier's enemy health scales x1/1.5/2.3/3, enemy damage x1/1.35/2.6/3.4 and enemy count x1/1.15/1.3/1.45 (`Docs/GearScoreAndRaidTiers.md`).

## 2. What other games do

| Game | Durability by tier (numbers) | What costs durability | Repair | Salvage and condition | Notes and complaints |
|---|---|---|---|---|---|
| **Minecraft** | Tools: gold 32, wood 59, stone 131, copper 191, iron 250, diamond 1561, netherite 2031. Chestplates: leather 80, iron 240, diamond 528, netherite 592. Each armour piece has its own value (helmet:chest:legs:boots = 11:16:15:13) | 1 per block mined, 2 per mob hit with a tool (1 with a sword). Armour loses 1 per 4 HP of a blow, at least 1 | An anvil joins two items' durability plus a 5-12% bonus. The prior-work penalty doubles each time (2^c - 1) | - | The curve is uneven on purpose: wood to iron grows about 2x a step, and diamond jumps 6x to be the "keep for good" tool. Gold is fast but fragile. Unbreaking skips wear 1 time in N+1. The anvil penalty and Mending are the usual complaints |
| **Valheim** | Tools and weapons about 100-200 base, +50 for each quality level (Iron Axe 175 -> 325). Armour about 1000 (bronze plate 1000, +200 a level) | 1 for each use, stray hits on trees and rocks included. Armour: one random piece, by the damage taken. Shield: by the damage blocked | **Free**, at the station that made the item, if that station's level is high enough | - | Free repairs keep it from being a chore. The cost is only the trip home |
| **Enshrouded** | Durability is set by the item's tier. A patch raised each item's durability but cut the total uses over its life | Weapon hits (bows wear too since 0.7.2). The *Finesse* skill cuts the loss, and *Steadfast* gives durability back on a kill | At the workbench, or at anvils out in the world | - | Players complained that melee durability was too low. The developers raised it so a dungeon needs only one weapon |
| **V Rising** | (no published table) | Damage taken and blows dealt, plus a loss on death | The cost grows with the damage. Players call it steep as levels rise | - | Servers often turn `DurabilityDrainModifier` and death loss down. A broken weapon can still gather basic resources |
| **RuneScape: Dragonwilds** | (no published table) | Combat and falls | The right station brings the item back to full for materials. Magical Mending (Artisan 27) works in the field | - | The Artisan skill cuts wear by 0.5% a level (-49% at 99). Durability is a reward for skill |
| **Escape from Tarkov** | Armour durability in points. The material sets how fast it wears | Hits, scaled by the ammo and the material | **Each repair cuts the maximum for good**: steel and UHMWPE 1-3%, aramid 3-7%, aluminium and titanium 6-10%, ceramic 17-22%, glass 23-42%. Kits cost 0.5-2% less | Sold, not salvaged | Backpacks and rigs have no durability (common knowledge, no source found). Players retire plates whose maximum falls below about 80% |
| **Arc Raiders** | Weapon durability 0-100. Spawned guns came at 50, cut to 30 in 1.26 | Each shot fired. Being knocked out (-30%, cut to -15% in 1.26). Augments lose 30% on each knock-out | From the inventory, for materials. An upgrade repairs 25% (1.26) | Recycling at base gives about twice what salvaging in a raid gives | 1.26's faster wear brought a backlash ("repairing guns is one of the least enjoyable parts"). 1.29 gave some guns up to 54% longer life |
| **Diablo II** | Points on each item. Superior items get +10-15% | Your own melee attacks and melee hits you take | Cost grows with each missing point | A broken item sells for 1 gold. Ethereal items can't be repaired | A slow tax that nobody plans around |
| **Diablo IV** | Out of 100 | **Only on death**: -10% on armour and weapons (rings and amulets excepted) | Gold at the blacksmith | Salvage gives the same at any condition | No wear from use, so no chore. Durability is a death penalty only |
| **Dark Souls 1-3** | Each weapon in points (DS1 Repair Powder restores 100, DS2 restores 30) | Each hit. Hitting walls costs more | DS2 and DS3 mend everything at a bonfire for free. The DS3 blacksmith charges durability x10 souls (armour x5) | - | At 0 the weapon deals about 50% less (sources say 50-85%). A known annoyance only in DS2 |
| **Zelda BotW/TotK** | Hidden integers: Tree Branch 4 ... Royal Claymore 40. The Master Sword recharges | Each hit on anything. A thrown weapon breaks | None. Weapons are consumables | - | The most criticised durability in recent memory (Kotaku). It works only because weapons are everywhere |
| **Grounded** | By tier (pebblet to quartzite and beyond) | Use | One repair material, for example a pebblet | - | Players complained about repair costs in early tiers (Obsidian forum) |
| **Palworld** | (per item) | 1 for each use | At the Repair Bench, for part of the recipe, more when more worn | - | - |
| **Albion Online** | Every item | Knock-downs (about 5% in blue zones). PvP death destroys the gear | Item value x missing share x a constant, in silver | - | Players complain that repair bills top what dungeons earn |
| **New World** | Every item | Use, plus a loss on death on equipped gear | Repair parts (from salvage) plus gold, by rarity and missing share. "Repair all" | Salvage gives repair parts. They are capped at 2000 | Repair parts make salvage pay for upkeep |
| **The Long Dark** | Condition from New to Ruined | Time (stored, worn inside, worn outside) and use | A sewing kit and cloth or leather give back about 30-40%. The Mending skill raises it | Harvesting clothing gives cloth | Durability is survival pressure there, not a chore |
| **Sons of the Forest** | None on weapons or tools | - | The repair tool is for buildings | - | Removed so nothing gets in the way of combat |
| **DayZ** | Packs have damage states | A hit on the pack **damages what is inside** | - | - | "One shot in the back ruins 90% of the items in your backpack". Do not copy this |
| **S.T.A.L.K.E.R.** | No source found on backpack durability | - | - | - | - |

### What we take from them

1. **Points make sense when 1 point is one ordinary event** (one blow, one block). Minecraft, Valheim, Zelda and Palworld all do this. Players read "212/300" as about 212 more hits.
2. **Higher tiers last longer than their tier's extra use.** Minecraft's ratio is about x2 a step, Valheim adds +50 a level, and Enshrouded's tiers raise durability. Upkeep falls as the player rises.
3. **Durability becomes a chore when** repairs are expensive or fiddly (Albion, V Rising, Grounded, Arc Raiders 1.26), when wear comes from things you can't avoid (DayZ contents, Arc Raiders' spawn durability), or when gear breaks in the middle of a fight (Zelda). **It works when** repairs are one click at home (Valheim, New World's "repair all", DS bonfires), when skill cuts wear (Dragonwilds Artisan, Enshrouded Finesse, our glancing blows and parries), and when death is the big cost (Diablo IV).
4. **Losing maximum durability on repair** (Tarkov, the Minecraft anvil, Hytale kits) suits hardcore economies that sink gear. Players fight it with spreadsheets, and in Minecraft with Mending.
5. **Salvage tied to condition** is common where salvage pays for upkeep (New World). Nobody gives full value for broken gear (Diablo II: 1 gold).

## 3. Recommended system

### 3.1 Keep the fraction, and show and spend points

Keep `ItemStack` and the save **as they are** (wear stays a 0..1 fraction). Add a **maximum durability for each item** = *base for its kind* x *tier multiplier*, with an optional override per item. Wear events then take off **points**: `fraction -= points / max`. The UI shows `ceil(durability x max) / max`. Partial points (Care, the rear multiplier) build up exactly because the stored value is a float. This means no save migration, no change to the co-op wire format, and lanterns and waterskins carry on unchanged.

### 3.2 Maximum durability (integers)

The tier multiplier is **I x1, II x1.5, III x2.2, IV x3.2, V x4.5**, about x1.45 a step. That follows the raid health curve (x1/1.5/2.3/3), so each tier's gear lasts a little longer in raids of its own tier than the one below. Tier 0 (practice gear) is x0.7.

| Kind | Tier I | II | III | IV | V | Why |
|---|---|---|---|---|---|---|
| Weapon (melee, bow, staff) | 300 | 450 | 660 | 960 | 1350 | 1 point a blow, about 110 blows a tier I raid |
| Shield | 160 | 240 | 352 | 512 | 720 | About 3 points a normal block, about 12 blocks a raid |
| Tool (axe, pickaxe, sickle, rod) | 100 | 150 | 220 | 320 | 450 | Tier I stays 50 glancing blows, as today |
| Armour, chest | 120 | 180 | 264 | 384 | 540 | 40 normal blows, as today. The chest takes 45% of the blows |
| Armour, head | 60 | 90 | 132 | 192 | 270 | It takes 21% of the blows. Pieces are scaled by their share, so a set wears out at a similar pace |
| Armour, hands | 50 | 75 | 110 | 160 | 225 | It takes 15% of the blows |
| Armour, feet | 40 | 60 | 88 | 128 | 180 | It takes 12% of the blows |
| Armour, belt | 25 | 38 | 55 | 80 | 113 | It takes 6% of the blows |
| Jewellery (ring, amulet) | 50 | 75 | 110 | 160 | 225 | Wears only on a failed raid (it isn't struck) |
| Backpack | 120 | 180 | 264 | 384 | 540 | About 37 points a raid when the player is careful, about 50 when flanked a lot |
| Lantern, waterskin | - | - | - | - | - | Not wear: they hold hours and water, unchanged |

### 3.3 Wear for each event (points)

| Event | Points | Notes |
|---|---|---|
| A weapon blow that lands (light) | **1** | **New.** Counted once a swing, however many it hits (sweeps aren't punished). A miss, or hitting the ground or a wall, costs 0 |
| A heavy or charged blow, a combat skill or an ultimate | **2** | - |
| A bow arrow that hits | **1** | A miss costs 0 |
| Armour hit (one piece, as today) | **3 x clamp(blow / (15 x raid damage scale), 0.25, 3)**, so 0.75 to 9 | Measured against the raid tier's normal blow, so the tier multiplier alone sets the lifetime. Elites and boss slams still wear up to 3x. Damage over time and falls cost 0, as today |
| Shield block | the same formula as armour | A parry costs **0** (it rewards the skill, as today) |
| Backpack hit (landed, not blocked or parried) | **1 x the same clamp, x3 from behind** | "From behind" means `Vector3.Dot(playerForward, damage.Direction) > 0.5`, a hit travelling along the player's facing (the rear 120°). An arrow in the back counts |
| Tool, glancing blow | **2** | Care cuts it, as today. A clean node costs **0**. Keep that: gathering at home must not turn into upkeep |
| Tool, node gathered under a stage bonus | **8 x bonus** (2.4 at +30%) | The same as today at tier I |
| Failed raid (each deployed piece) | **a share of the maximum, by tier: I 25%, II 20%, III 17%, IV 14%, V 12%** | For example a weapon loses 75 / 90 / 112 / 134 / 162. Higher tiers suffer a little less, which is the designer's "higher tiers more". It stays the main penalty, the way Diablo IV uses it |

### 3.4 How long a piece lasts (target)

These are modelled numbers. **Check them against real runs** (the playtest CSVs in LocalLow; add blows landed, blows taken, blocks and rear hits to `RaidReport` if they aren't logged). The model assumes a tier I raid has about 110 blows landed, 25 blows taken (25% from behind), 12 blocks and 30 tool points. Events grow with the enemy count (x1/1.15/1.3/1.45/1.6).

| Raids of its own tier until broken (no repairs, no deaths) | I | II | III | IV | V |
|---|---|---|---|---|---|
| Weapon | 2.7 | 3.6 | 4.6 | 6.0 | 7.7 |
| Chest | 3.0 | 3.9 | 5.1 | 6.6 | 8.4 |
| Shield | 4.0 | 5.2 | 6.8 | 8.8 | 11 |
| Tool | 3.3 | 5.0 | 7.3 | 11 | 15 |
| Backpack (careful / flanked) | 3.2 / 2.4 | 4.2 / 3.1 | 5.5 / 4.1 | 7.1 / 5.3 | 9.1 / 6.8 |

The target is that **a piece needs mending (below 40%) every ~2 raids of its tier at tier I, every ~3-4 at tier IV, and every ~4-5 at tier V**. The "badly worn" warning stays at 20%, and nothing breaks within one ordinary raid. If playtests show that weapons break mid-raid, raise the weapon base before touching the tiers.

### 3.5 Repair cost

- **Formula unchanged**, with points in place of the fraction: `recipe x 0.5 x (missing points / max) x (1 - Smith discount)`, rounded up for each material, at least 1. A tier IV piece loses a smaller share each raid, so its upkeep in materials stays steady although its recipe costs more.
- **Recommended:** a repair is **free when under 5% is missing**. That avoids 1-ore top-ups. One click mends it all, as today.
- **Recommended:** repairing a **broken** piece costs **x1.25**. That rewards mending in time and makes broken mean something besides "can't use it".
- **Don't add a loss of maximum durability.** It is Tarkov's hardcore sink. Our tone is casual with raid risk. The failed-raid loss plus losing the loot is already the risk. Gear tiers are tuned to measured kits (a worn-down maximum would be a hidden under-gear penalty). The Minecraft anvil penalty shows how players push back against it. Gear already leaves the game through salvage and outgrowing it.

### 3.6 Salvage by condition

`share = 0.10 + 0.40 x condition` of the recipe, rounded down for each material. **A broken piece always gives at least 1 of its largest ingredient** (today it gives nothing).

| Condition | 100% | 75% | 50% | 25% | Broken |
|---|---|---|---|---|---|
| Share of the recipe | 50% (as today) | 40% | 30% | 20% | **10%, at least 1 main material** |

Check for profit from repairing first: repairing from broken and then salvaging gives back 0.5 for a cost of 0.625 x (1 - Smith), so it is a loss without the Smith. With the full Smith discount (0.5) it costs 0.31 and pays about +9% of the recipe over salvaging the piece broken. That is not a loop (the piece is used up), but if it matters, let the Smith discount not apply to the broken surcharge. Junk with *Breaks Into* stays as it is.

### 3.7 Backpack

| Rule | Recommendation |
|---|---|
| What wears it | Every landed blow on the player (the same filter as armour), on top of the armour piece's wear. **x3 from behind**. Blocked, parried, over-time and sourceless blows cost 0 |
| Why from behind | It ties into the existing backstab and flanking work: watching your back now protects the haul as well. The pack warns once at 20% ("Your pack is fraying") |
| Broken | **Contents stay, and its slots and carry bonus stay** (change `BackpackCapacity.Consider`, which drops a broken pack's slots today). The pack's extra slots **take nothing new**: pickups, loot-window takes and drags into them are refused with one message ("Your pack is torn - mend it to carry more"). Taking things out, using them and dropping them still work. The plain bag slots behave as normal, so a quest item can still be picked up there |
| Not copied | DayZ's damage to the contents. Nothing inside is harmed |
| Repair | Like other gear: the Workshop or the Smithy, from its recipe. The **Field Repair Kit mends it in a raid** too (33% of its maximum), which is the in-raid answer to a torn pack. Optional later: a cheap tier I "pack patch" (hide + cord, +30 points) |
| Failed raid | As other deployed gear (§3.3) |

### 3.8 Old saves

There is nothing to migrate: the save keeps the fraction, so an old axe at 64% shows 64/100 (tier I) or 141/220 (tier III). Later balance changes to a maximum keep each piece's share, which is fair. Only the editor's Systems page text and `DurabilityTests` need the point model. `FailedRaidsUntilBroken` becomes per tier.

## 4. Notes for the implementer

- Durability today only shows a percentage (`ItemSlotView`, `ItemTooltipView`, `ResidentNpc`/`ResidentWindow` kit texts, `RaidReport` wear rows). Switch these to "212/300". Keep the bar colours.
- `ArmourWear.Wear` and `PlayerGathering.WearTool` take a fraction today. Give them points and divide by `MaxDurability(item)` in one place (for example `DurabilityRules.Wear(container, slot, points)`).
- Weapon wear on hit is new: hook it where landed player blows are reported (the code already says ticks "don't wear the bow", `Combat/Burning.cs:119`). Count one per swing.
- Companions' kits (`CompanionKit`) and horse gear keep only the failed-raid loss for now.
- Tests: show that a tier V piece outlasts a tier I piece under the same events, that a broken pack keeps its contents and refuses a pickup, and that salvage of broken gear is greater than 0 and smaller than salvage at full condition.

## 5. Recommended numbers (for `DurabilitySettings`)

| Field | Value |
|---|---|
| tierMultiplier[0..5] | 0.7, 1.0, 1.5, 2.2, 3.2, 4.5 |
| baseMax.weapon / shield / tool / backpack / jewellery | 300 / 160 / 100 / 120 / 50 |
| baseMax.armour chest / head / hands / feet / waist | 120 / 60 / 50 / 40 / 25 |
| wearPerBlowLanded / heavyOrSkill / arrowHit | 1 / 2 / 1 |
| armourPointsPerNormalBlow (x clamp 0.25..3 vs 15 x raid damage scale) | 3 |
| shieldPointsPerNormalBlock (same clamp; parry 0) | 3 |
| backpackPointsPerNormalBlow / rearMultiplier / rearDot | 1 / 3 / 0.5 |
| toolPointsPerGlancingBlow / toolPointsPerStageBonus | 2 / 8 |
| failedRaidShareByTier[1..5] | 0.25, 0.20, 0.17, 0.14, 0.12 |
| fullRepairCostShare / freeRepairBelowMissing / brokenRepairSurcharge | 0.5 / 0.05 / 1.25 |
| salvageFloor / salvageSlope / brokenMinMainMaterial | 0.10 / 0.40 / 1 |
| wornWarningAt | 0.2 (unchanged) |
| maxDurabilityLossOnRepair | 0 (not used) |

## Sources

- Minecraft durability tables: https://minecraft.wiki/w/Durability. Anvil repair and prior-work penalty: https://minecraft.wiki/w/Mechanics/Anvil, https://minecraft.wiki/w/Item_Repair, anvil complaints: https://www.sportskeeda.com/minecraft/many-minecraft-fans-annoyed-anvil-work-penalty-enchanting
- Valheim: https://www.pcgamer.com/how-to-valheim-repair-tools-items-axe, https://www.gameskinny.com/329rq/valheim-best-weapons-and-how-to-craft-them, https://www.windowscentral.com/valheim-all-armor-shields, https://thunderstore.io/c/valheim/p/OdinPlus/Durability_Tweaks/, https://www.nexusmods.com/valheim/mods/17?tab=description
- Enshrouded: https://steamdb.info/patchnotes/18906706, https://enshrouded.com/news/enshrouded-melodies-of-the-mire-update, https://steamcommunity.com/app/1203620/discussions/0/4142816945495324278, https://primagames.com/gaming/how-to-repair-weapons-and-tools-in-enshrouded
- V Rising: https://bo3.gg/games/articles/how-to-repair-gear-in-v-rising, https://www.bisecthosting.com/blog/v-rising-repair-gear-how-to-fix-weapon-armor, https://steamcommunity.com/app/1604030/discussions/0/4337607287060954198
- RuneScape: Dragonwilds: https://allthings.how/how-to-repair-gear-in-runescape-dragonwilds-benches-and-magical-mending/, https://gamever.io/knowledge-base/the-artisan-skill-in-dragonwilds-four-unlocks-and-a-durability-discount
- Escape from Tarkov repair degradation by material: https://senseos.gg/guides/escape-from-tarkov/repairs-and-durability/
- Arc Raiders: https://www.pcgamer.com/games/third-person-shooter/weapons-will-break-faster-in-arc-raiders-as-the-devs-push-pvp-in-a-huge-update-that-aims-to-fix-the-chronic-state-of-weapon-accumulation/, https://pcgamer.com/games/third-person-shooter/arc-raiders-weapon-durability-changes-are-mystifying-especially-when-repairing-guns-is-one-of-the-least-enjoyable-parts-of-the-game, https://pcgamer.com/games/third-person-shooter/arc-raiders-says-our-bad-with-those-gun-durability-nerfs-reinforces-a-bunch-of-weapons-by-up-to-54-percent, https://www.destructoid.com/arc-raiders-riven-tides-update-patch-notes/, https://arcraiders.wiki/wiki/Ruined_Augment, https://allthings.how/arc-raiders-recycling-recycle-salvage-and-sell-items-efficiently/
- Diablo II and IV: https://maxroll.gg/d2/resources/durability-quantity, https://www.ginx.tv/en/diablo-4/item-durability-repair, https://gamesradar.com/diablo-4-repair-weapons-armor-durability
- Dark Souls: https://darksouls3.wiki.fextralife.com/Durability, https://darksouls.wiki.fextralife.com/Repair+Powder, https://darksouls2.wiki.fextralife.com/Repair+Powder
- Zelda BotW/TotK: https://zeldadungeon.net/wiki/Breath_of_the_Wild_Weapons, https://kotaku.com/zeldas-sword-breakage-is-some-bullshit-1793139670
- Grounded: https://gamertweak.com/repair-weapons-grounded, https://forums.obsidian.net/topic/118026-repair-cost-of-pebblet-axe-too-high/
- Palworld: https://gamesradar.com/palworld-repair-weapons, https://progameguides.com/palworld/how-to-repair-items-in-palworld/
- Albion Online: https://albionfreemarket.com/articles/view/how-albion-online-repair-costs-are-calculated, https://www.albionfreemarket.com/articles/view/albion-online-beginner-s-guide-2025, https://steamcommunity.com/app/761890/discussions/0/1679189548060619091
- New World: https://newworld.wiki.fextralife.com/Durability, https://progameguides.com/new-world/what-is-the-death-penalty-in-new-world, https://shacknews.com/article/126940/how-to-repair-weapons-armor-and-tools-new-world
- The Long Dark: https://thelongdark.fandom.com/wiki/Repair, https://breezewiki.discard.no/thelongdark/wiki/Decay
- Sons of the Forest: https://www.gamepur.com/guides/do-tools-break-in-sons-of-the-forest
- DayZ backpack damage: https://dayz.gamepedia.com/Weapons,_damage_and_armor, https://feedback.bistudio.com/T92972, https://feedback.bistudio.com/T95281

Caveats: most numbers come from fan wikis and guides, and Arc Raiders' numbers differ between patches. Valheim's per-hit rule for armour and the "Tarkov packs have no durability" point are from mod pages and common knowledge, not official data.
