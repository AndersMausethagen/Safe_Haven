# Taming, beasts and husbandry: research and suggestions (2026-12-05)

The user asked: people love taming. How can we improve taming and horses? Can we add other creatures to tame, each with its
own use, bring in husbandry, and use animals in different parts of the game, for example a wolf that helps with loot or a
crow that reveals the map? Look at other games, then suggest.

**Built the same day** (the user: "start with 1-3 ... take animals on raid alongside companions and lets try having the ability be able
to get animals back"): sections 4, 5.1 and 5.2, with these departures from the text below.
- **Horses:** the bond steps that already existed stay (whistle 15, no throw 20, strike 40, breeding 50, fearless 70); new are **Sentinel
  at 60** and **Faithful at 90** (it is never left behind; its bags are lost on a fall, as a tied horse's are). Herds of 3-5 with a lead
  stallion, an eye for a horse at Horsemanship 1/10/20, Paddock grazing, and lost horses found again through a rumour all as written.
  On a raid a beaten horse runs off wounded (it drops its load, keeps its saddle) instead of dying.
  Only food a player put down on purpose lures a wild horse (2026-12-10, `HorseMotion.NearestLure`): what fell for want of room (a full
  bag's find, a reward or load set down at the portal) is the player's, and a horse no longer eats it.
- **Raven:** Keen Eye at 25, Watch at 50, Dive at 75 as written; the shiny-trinket fetch and seeing through the veil at 100 are not built.
  It is drawn as the flocks are (a dark bird sheet), not a 3D model yet.
- **Hound:** Fetch hands a body's loot to the player when it is back at their feet (no pack of its own); Track leads to the nearest quest
  waypoint or raid site; Hold at 75; "guard the haul" became **Faithful at 90** (never lost). It stays home in co-op for now.
- **Skill:** Horsemanship is shown as **Animal Handling** (its id, levels, perks and techniques unchanged); the raven's flights and taming
  and the hound's fetching, pats and pup train it.
- Rumours: Lost Horse, Lost Hound (urgent, while one is lost) and Wolf Den (while the Haven has no hound, from the third raid; not the marsh).

The rest of this document (husbandry, other beasts) is still a proposal.

---

## 1. Where we stand

**Horses are deep already** (GDD §10.9, `Scripts/Horses`). You sneak up, rope the horse, win the struggle and break it in
with barley. Each horse has its own rolled stats, sex and temperament. Bond grows from feeding, grooming and riding. The
Stable has stalls and foals, and rare coats come down by breeding. There are saddles, bardings, the Horsemanship skill,
fighting from the saddle, swimming, carts, work at stations, the Stablehand, the Toxic bog horse, co-op owners, and the
horse goes through the portal.

**What's missing or weak:**
- **Nobody has played horses by hand.** Everything was checked by probes only.
- **There is only one tame and one taming ritual.** Every other animal (deer, stag, fox, boar, wolf) is something to hunt or to fight.
- **Bond mostly gives numbers** (stamina, panic, whistle range). Only rearing at bond 40 is a new action. The user called number-only perks boring (Skills, 12-01).
- **Only one wild horse at a time**, so there's no choosing between horses and nothing tells you which is the good one.
- **The Paddock exists, but horses don't graze in it** (it gives comfort and renown only).
- **A horse lost in a raid is simply gone**, while companions come back through a rumour.
- **No livestock**, even though the world asks for it: the Seter event ("They took the cows"), the Mistwing Egg item, the Raven Feather Ring, and crows that already land where something died (`Aftermath` → `Birds.LandAt`).

---

## 2. What other games do, and what we can take

| Game | What the animal does | Lesson for Safe Haven |
|---|---|---|
| **Far Cry Primal** | The owl is summoned on a key, flies ahead, and **tags enemies** on approach to camps; upgrades add a dive attack and bombs. Taming: throw bait, creep up, follow the prompt. Some beasts sit behind a special hunt. Cats tag nearby foes too. | A bird is a **scouting tool on a key**, not a fighter. Legendary tames are earned through their own hunt. |
| **Assassin's Creed Origins** (Senu) / **Ghost of Tsushima** | The eagle marks targets and loot. The guiding wind and golden birds lead you to things. | Seeing from above is fun when it is **short and on demand**, not a constant overlay. |
| **Kingdom Come: Deliverance II** (Mutt) | Heel/Free/Stay, attacks what you attack, helps hunt, **tracks scents** in quests, **finds hidden items and people**, warns of danger. Obedience drops if you neglect him; at 0 he runs away. Houndmaster perks. | A dog is **fetch, track and warn**. A few clear commands. A neglected dog leaves, it doesn't die. |
| **Fallout 4** (Dogmeat), **Minecraft** (allay) | Dogmeat fetches items and finds loot. The allay collects items you show it and brings them to you. | **Loot fetching** is a beloved verb and cheap to build on top of body loot. |
| **Red Dead Redemption 2** | Horse bond levels **unlock moves** (skid turn, rear, drift, dressage). The horse **spooks** at predators before you see them. A horse can die for good. | **Bond unlocks actions**. Animals are **senses**: they react before you do. |
| **Zelda: Breath of the Wild** | Wild **herds**: you choose which horse to sneak up on, then soothe it; stables register horses. | Herds make **choosing** part of taming. |
| **Valheim** | Taming = feed the right food again and again while it is calm; hearts show progress. Wolves eat raw meat; two in a pen breed. Never starves to un-tame. | Slow, low-stress taming at the base. **Hunger never takes a tame away.** |
| **Palworld** | Every creature has **work suitabilities** (transport, mining, logging…) at the base; partner skills in the field. | Each species gets **one clear job at home** and **one in the field**. |
| **Medieval Dynasty** | One building per species (henhouse, fold, cowshed…), eggs, feathers, milk, wool, manure. Animal feed is made at a workbench. Workers assigned, Farming skill sets their output. | Husbandry = **buildings + a worker + products into crafts**. |
| **Don't Starve** (beefalo), **ARK** | Feeding and riding shape what the beefalo becomes. ARK hatches eggs, imprints babies, and makes kibble from eggs. | Raising from **egg or young** makes the strongest attachment (the Mistwing Egg). |
| **RimWorld** | Animals trained in obedience, guard, rescue and haul; lots of upkeep. | Good ideas, but **too heavy** for us (the user's 11-30 rule). Take the verbs, not the management. |
| **Under a Rock** (Early Access, announced 2026) | Taming box baited with each species' liked food; tames tie exploration, building and combat together. | Each species has **its own bait**, and you learn it by playing. |

---

## 3. Rules for our version

1. **Every tame is one or two clear verbs** that serve a pillar: the raid (scout, fetch, track, carry, warn) or the Haven (make, guard, work). Utility first, a little fighting.
2. **Each species has its own taming ritual that teaches what it does.** The horse fights the rope. The raven has to be paid. The hound grows up with you. Livestock is rescued and brought home.
3. **Bond unlocks actions, not percentages** (RDR2). Every bond step is a new thing the animal does.
4. **Light upkeep.** No hunger meters to tend. The Stablehand or herder feeds them from the stores by default. Neglect makes an animal distant, never dead. One choice now and then (which to breed, which to take along), no per-animal settings.
5. **Loss works like companions.** A beast lost on a raid comes back through a rumour, warier and with less bond. It is never erased (a hardcore mode can change this).
6. **Small UI.** Two thin bars over a head and one hint line, as for horses. Pictures with names, no walls of text.
7. **Everything feeds the raid.** Eggs, cheese, wool and feathers must end up as raid food, warm clothes or arrows.

---

## 4. Horses: what to improve (ranked)

1. **Play them first.** Before adding more, ride a whole loop by hand: tame, the breaking ride, a raid with the saddle bags, a foal. Log `HorseAlong` and distance-ridden rows to see whether bringing the horse on a raid is worth it.
2. **Wild herds (BotW, RDR2).** 3-5 horses with a lead stallion in the meadows, instead of one at a time. Spook one and the herd runs; the lead stallion is warier and better. Choosing becomes part of the hunt.
3. **An eye for a horse.** Watch a wild horse for 2 s: Horsemanship 1 shows its temperament, 10 its best stat as stars, 20 all of its stats. It's a skill that reads the world, not a number, and it makes rare horses worth stalking.
4. **Bond tiers that unlock moves** (replaces the current number gains where they read as dull; keep the numbers underneath):
   - 25: a quick turn on the spot, and the horse comes to the whistle at a canter.
   - 50: rear and strike for every horse (today bond 40 or a bold horse), and it no longer throws you.
   - 75: **Sentinel**: ears up and a snort toward any monster within 30 m, even sleeping ones, before you see it (RDR2's spook, turned into a warning).
   - 100: **Faithful**: if you fall on a raid, it carries its saddle bags home alone instead of dropping them.
5. **Grazing in the Paddock.** A horse in the Paddock feeds itself on grass: no barley needed, slow bond growth, and foals play there. This is the light version of feeding.
6. **Lost horses come back** like companions: a rumour on a later raid ("a saddled horse runs with the wild ones near…"). Rope it again; it keeps its name and half its bond.
7. **Breeds with a use, not only a look:** a **Fjord** (sure-footed on slopes and in the mountains, the pony fits), a **Draught** horse (slow, pulls a full cart without strain, works stations best), and later the **Nøkk** (the water horse of folklore, a rare quest horse that swims fast and lures, with its own taming in still water at night).

---

## 5. New beasts to tame

### 5.1 The Raven: seeing from above (top pick)
**Taming (paying a raven).** Crows already land where something died. After a few raid kills, **one-eyed Ravn** starts coming
to your kills. Leave it a share (raw meat, or a shiny trinket on the body) on three different raids, and it stays. It's
quick to tame, needs no fighting, and every player meets it.

**On a raid:** hold a key (and a pad chord) to send it to a point straight ahead or picked on the map, up to about 120 m.
It circles there for about 20 s:
- it **uncovers the map** round that point (`ExplorationMap`, about 40 m);
- it **marks the monsters** it sees for 30 s (Far Cry's owl), and the Lost by name;
- a body, cache or place of interest under it **glints**.

Cooldown is about 90 s. Generated raids are new each run, so this is always useful.

**Bond unlocks:**
- 25: it brings you one **small shiny thing** (a ring, a coin) from a body you can't reach.
- 50: **Watch**: it sits on a tree near your cart or the extraction and calls when anything comes near.
- 75: it **blinds one foe** for 3 s with a dive. That opens a backstab, which fits the parry-then-backstab design.
- 100: it can see a **reveal or the Mist-touched** through the veil.

**At home:** it sits on the portal, gives earlier warning of breaches and war bands, and widens the Keeper's view.
**Risk:** Mistwings hunt it. Hurt, it flies home and is gone for that raid; it never dies.

### 5.2 The Hound: fetch, track, warn (top pick)
**Getting one:** a **wolf pup** found at a den site on a raid (a new small find, guarded), carried home in your arms like a
quest item. Or a dog from the Trading Post caravan. At home it eats raw meat from the stores, and it **grows up over 3 raids**,
the way foals grow.

**On a raid:**
- **Fetch:** point at a looted body and it brings everything to its own **6-slot pack** while you keep fighting. Fallout's Dogmeat and Minecraft's allay show how much players like this.
- **Track:** on Track events and quest targets it follows the scent trail and leads you (a faint trail on the ground).
- **Warn:** a low growl toward hidden or sleeping monsters within 25 m.
- **Fight:** small bites that make a foe turn.
- **While you sneak** it keeps low and quiet, like companions do (`IsKeepingLow`).

**Bond unlocks:**
- 25: fetch.
- 50: track.
- 75: **Hold**: it pins a foe for a moment, opening a backstab.
- 100: **Guard the haul**: it stays by the cart or extraction and chases thieves. A tusse that steals gets run down and the item brought back (the Tusse is the one thief since 2026-12-10; troll runts throw instead).

**At home:** it guards in breaches, wakes the Haven at night, and with a herder it **herds the livestock** (fewer losses to wolves).
**Loss:** downed like a companion and can be revived. If lost, it runs wild and comes back through a rumour.

### 5.3 Livestock: husbandry at home (see section 6)
Hens, geese, goats, sheep, and later cows and the hulder cow.

### 5.4 Later and rarer
- **Mistwing hatchling** from the **Mistwing Egg** (already an item): keep it warm at the hearth for some days and it hatches. ARK and Don't Starve show how strong the pull of raising from an egg is. Grown, it is a mist-creature that **thins the mist veil round you** (like the god-rays clearing), the late-game scout after the raven. It's not a flying mount, which would break the raid maps.
- **Boar piglet / the golden boar** (Valheim boars, the boar Gullinbursti from the old tales): a **rooting pig** that turns up herbs, mushrooms and buried caches on raids. The golden boar is a legendary hunt, then a strong fighter.
- **Reindeer** (winter only): pulls a **sled** over lying snow faster than a cart. It uses the snow we already have.
- **Lynx:** a sneak companion for the leather/bow path. It kills quietly and never breaks stealth.
- **Bear cub:** very rare, a heavy fighter, slow to grow up. Only if the others land well.

---

## 6. Husbandry: the light version

One new building line, opened step by step like the other Gord-style unlocks: **the Byre** (tiers I-V).

| Tier | Animals | Product | Where it goes (raid value) |
|---|---|---|---|
| I | Hens | Eggs, feathers | Eggs into dishes; **feathers into arrows** (Archery) |
| I | Geese | Eggs, down | **Honk at breaches and war bands** before the walls are hit (Rome's Capitol geese) |
| II | Goats | Milk → cheese (Kitchen), goat hide | **Cheese: a raid ration** that lasts; sure-footed pack goats for mountain forays |
| III | Sheep | Wool → cloth at the Tailor's Shop | **Warm cloaks** for snow and winter raids; quilts in homes |
| IV | Cows / oxen | Milk, butter; oxen plough | Rich dishes; fields +yield (manure) |
| V | **The hulder cow** | The best milk | A gift from the Huldra after a quest; one per Haven |

**Where the animals come from (this ties the raids in):**
- **Rescued on raids.** A goat or sheep lost in the mist is escorted to the extraction (`EscortOutcome` already does this for people). **The Seter's stolen cows** become a follow-up: trolls drove the herd to their camp, and you bring it home. This is the classic troll tale and gives the Dairymaid event a payoff.
- The Trading Post caravan sells a few.
- **Bred at home** with a pair, slowly.

**Upkeep (light, per the 11-30 rule):**
- A **Herder** resident job (like the Stablehand) feeds them from fields and stores each morning and puts the products in the stash.
- No hunger to watch. In **winter** they need **hay** laid in from the meadows in autumn. Short of hay, they give less but never die: one gentle seasonal goal.
- **Wolves in breaches go for livestock first**, as they do for horses. Hounds and geese protect them.
- The only choices: how many of each to keep (a pen holds 4-6), and now and then which to breed or slaughter.

---

## 7. Which animal belongs where

| Part of the game | Animals |
|---|---|
| **Raids** | Horse (travel, saddle bags, Sentinel), Raven (map, marks), Hound (fetch, track, guard the haul); later the rooting pig, lynx, Mistwing |
| **Haven defence** | Hound (fights in breaches), geese (warning), raven (early sight), barded horses |
| **Haven economy** | Byre animals (food, feathers, wool, milk), horses and oxen at stations, the reindeer sled in winter |
| **Keeper's view** | Herder and Stablehand jobs; the Paddock; the raven widening the view |
| **Forays and outposts** | Pack goats and horses carrying the haul (fewer trips) |
| **Story and quests** | The Seter's cows, the hulder cow, the golden boar hunt, the Nøkk, the raven as Odin's bird (it can speak with the portal's voice in one or two lines) |
| **Co-op** | Each player's own beasts, as with horses. The raven's uncovered map is shared |

---

## 8. Skill: widen Horsemanship

The simplest fit is to **widen Horsemanship into Animal Handling**:
- Everything Horsemanship has stays: its levels, perks, Sure Seat and Trample.
- New techniques come per animal, for example the Raven's Eye (a longer circle) and a Pack Leader for the hound.
- A herder's Animal Handling sets what the Byre gives.
- It is trained by caring for and working with any animal.

The other choice is a separate Husbandry skill. That's a 15th skill and more to level, so it's not recommended.

---

## 9. Art

- The deer, stag and fox are Quaternius CC0. Cute packs were rejected before, so hens, goats and sheep need a check against the Haven's look first, or the LocalSpawn creature route (generate, rig, Blender), as for the folk creatures.
- For **wolf pups and grown hounds**, the ForestBittenWolf's rig and clips can carry a clean coat.
- The raven is the crow we already have, bigger, with one milky eye.
- Taming moments need small sounds (Tools/Audio first).

---

## 10. Recommended order

1. **Hand playtest of horses**, then the horse items 2-6 (herds, an eye for a horse, bond moves, Sentinel, Paddock grazing, lost horses come back).
2. **The Raven**: cheapest new tame (it sits on crows, `ExplorationMap`, marks, glints) and a big raid change.
3. **The Hound**: fetch from bodies, track, guard the haul; pups from dens.
4. **Byre tiers I-II** (hens, geese, goats), the Herder, livestock rescued on raids, the Seter's cows.
5. **Byre III-V**, the Mistwing hatchling, the rooting pig, the reindeer sled, the Nøkk.

### Questions for the user
1. **First step:** horse improvements plus the Raven and Hound (recommended)? Husbandry first? Or all of section 10 in order?
2. **Taking beasts along:** one beast at heel **besides** the one companion and the horse (recommended: beasts are mostly utility), or does a beast take the companion's place?
3. **Losing animals:** lost beasts and horses come back through a rumour like companions (recommended), or stay gone?
4. **Skill:** widen Horsemanship into Animal Handling (recommended), or a new Husbandry skill?

---

## Sources
- Far Cry Primal: [Wikipedia](https://en.wikipedia.org/wiki/Far_Cry_Primal), [Prima Beast Master skills](https://primagames.com/eguides/far-cry-primal-eguide/appendices/skills/beast-master-skills), [GamesRadar tips](https://gamesradar.com/far-cry-primal-tips), [Twinfinite: taming the owl](https://twinfinite.net/ps4/far-cry-primal-how-to-tame-the-owl/)
- Kingdom Come: Deliverance II (Mutt): [Sportskeeda](https://www.sportskeeda.com/esports/using-mutt-kingdom-come-deliverance-2-explained), [Gamer Guides, Houndmaster](https://gamerguides.com/kingdom-come-deliverance-ii/guide/stats-and-skills/houndmaster), [kcd2.org](https://kcd2.org/en/post/kcd2-mutt)
- Valheim: [Valheim Wiki, Taming](https://valheim.fandom.com/wiki/Taming), [GamesRadar](https://www.gamesradar.com/valheim-tame-boars-wolves-lox-how-to)
- Medieval Dynasty: [JustPlayBetter, hunting and husbandry](https://justplaybetter-web.pages.dev/medieval-dynasty/systems/hunting-and-animals), [Pindrop, animal feed](https://pindrop.gg/medieval-dynasty/guides/how-to-make-animal-feed)
- Palworld: [Palworld Wiki, Work Suitability](https://palworld.wiki.gg/wiki/Work_suitability)
- Under a Rock: [Gematsu, taming trailer](https://www.gematsu.com/2026/05/under-a-rock-taming-gameplay-trailer-screenshots), [Capsule Computers](https://www.capsulecomputers.com.au/2026/05/under-a-rock-reveals-creature-taming-and-companions-in-new-gameplay-demo-and-dev-blog/)
- RDR2, Breath of the Wild, Assassin's Creed Origins, Ghost of Tsushima, Fallout 4, Minecraft, Don't Starve, ARK and RimWorld are from general knowledge of those games, not checked against sources today.
