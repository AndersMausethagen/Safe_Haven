# Tidings: tale-born happenings at home

Date: 2026-12-01. Built the same day (see "As built").

The user asked:

> "Let's create an event system, based on norwegian fairy tales. Kind of like the events in raids. But here they can pop up as an event
> kinda like Rimworld. Let's keep it light now in the beginning. Small negative or positive effects. Taken by night can be one such
> event. Create a couple dozen events based on the theme of Safe Haven and some can be inspired by Norwegian fairy tales or norrøn
> mythology. Could this fit Safe haven?"

## Does it fit?

Yes, if it stays light. Four reasons:

1. **It fills the gap the colony research named.** The Keeper's view lacked pressure and stories at home (KeepersViewResearch §3.1, §3.11).
   RimWorld's letters and Frostpunk's requests give a settlement a pulse between the big threats. Here the big threats are raids,
   breaches and corruption nights. Tidings are the small beat between them.
2. **The setting is already folk-tale.** Nøkken, the Huldra, trolls, lindorms, the Oskorei and a wisp's bargain are already in the game
   (SpiritBonds, raid legends). Tidings let the Haven itself meet that world, not only the raids.
3. **"Taken by the Night" ties home to the raid loop.** A corruption night let through carries goods off, and the next raid has a
   rumour of where they lie. The loss is bounded and can be won back (your earlier answer to "stakes from a night let through").
4. **It costs no management.** Most tidings simply happen and are told in a line. The few that ask wait in the Keeper's view; left
   alone, the quiet answer is given by itself.

What would work against it, and the answer to each:

| Risk | Answer |
|---|---|
| Home stops being calm (GDD §1.4) | At most one a day, never two days running, and only small effects: a share of a few goods, a day of spirits or work speed |
| Popup spam (Frostpunk 2's lesson) | A toast and a log line; nothing opens by itself |
| Punishing a player who is away a lot | Drawn only while the Haven is the scene; nothing ever kills, breaks for good or takes a person |
| Free loot | Gifts are common goods in small amounts; never Cursed Essence, runes or gear |

## How it works

- **Drawn days.** Each game day at home has a set chance (Day Chance, 45%) of one tiding at an hour drawn from the day itself, so a load
  changes nothing. Never the day after one (Gap Days). Day tidings come 9:00-19:00, night ones 22:00-03:00.
- **Corruption nights.** One let through brings Taken by the Night at dawn. One beaten back brings What the Band Dropped.
- **Possible now.** Each tiding has its hours, an earliest day, a cooldown (or once only), and what it needs: a building, goods in the
  chests, a crop growing, a number of people.
- **Effects (light).**
  - goods into or out of the chests (never more than they hold);
  - the night's taking (a share of two common goods, at most 20 each);
  - spirits for everyone or one person, for a day or two;
  - everyone's work speed (±10%) for a day or two;
  - blight (±0.06 at most);
  - a building knocked about (a quarter of its health, never below a third);
  - a rumour for the next raid;
  - fields watered or dried.
- **Asking.** Six tidings ask, with two answers. The first is always the quiet one: it costs nothing and is given by itself after a day
  and a bit. The second costs a little from the chests and does more good.
- **Starts** with the Keeper's view (its quest, The Keeper's Eye), when the Haven has people and a view to read them from.
- **Co-op.** Only the keeping game draws them. An answer goes through the `haven.tiding` decision.

## The tidings (26)

**From corruption nights**

| Tiding | What happens |
|---|---|
| Taken by the Night | Two common goods, a quarter of each (at most 20), carried off; the next raid's rumour leads to them |
| What the Band Dropped | Bones, hides and flour where the beaten band fled |

**That ask**

| Tiding | Tale | The quiet answer | The other answer |
|---|---|---|---|
| The Gardvord's Porridge | the nisse/gardvord | Everyone a little low for a day | 3 Flour: everyone works 10% faster for 2 days |
| The Fossegrim's Fiddle | the fossegrim | Nothing | 1 Smoked Boar: everyone in good heart for 2 days |
| The Folk Beneath | the underground folk | One person trips: low for a day | 4 Barley: blight eases, everyone glad for a day |
| The Troll Under the Bridge | the three billy goats | One person bruised: low for a day | 10 Oak Wood toll |
| A Pedlar at the Portal | | Nothing | 2 Rough Hide: 3 Honey and 3 Healing Herb |
| The Old Mound | the haug and blót | Nothing | 1 Honey Mead: blight eases, everyone glad for a day |

**Good**

| Tiding | Tale | What happens |
|---|---|---|
| The Huldra's Herd | the huldra's cattle | Every field with a crop watered |
| A Vardøger at the Gate | the vardøger | Everyone glad for a day |
| Two Ravens | Huginn and Muninn | A rumour for the next raid |
| The Eating Match | the boy who out-ate the troll | 5 Iron Ore and 6 Grey Stone (once) |
| Caught by the Dawn | trolls burst in sunlight | 15 Grey Stone |
| The Lindorm's Old Skin | the lindorm | 6 Rough Hide and 2 Thick Hide (once) |
| A Fylgja | the fylgja | One person glad for 2 days |
| A Wedding in the Hill | the hidden folk | Everyone glad for a day |
| Ægir Brews | Ægir's kettle | Every field with a crop watered |
| The Portal Hums | the Heartroot | Blight eases, everyone works 10% faster for a day (once the Heartroot's trophy stands) |

**Bad**

| Tiding | Tale | What happens |
|---|---|---|
| The Kvernknurren | the mill gnome | 6 Flour lost |
| The Oskoreia Rides | the wild ride | Everyone works 10% slower for a day (once a Stable stands) |
| The Mara | the mara | One person low for 2 days |
| Bergtatt | taken into the mountain | One person low for 2 days |
| Mist on the Fields | the forgetting mist | Every field dries (grows at half pace until watered) |
| Frost-Giant's Breath | the frost giants | 6 Charcoal burned |
| Ratatoskr's Gossip | Ratatoskr | One person low for a day |
| A Storm in the Night | | A building loses a quarter of its health |

## Side quests from tidings

The user added on 2026-12-01: "some of the haven events could start sidequests as well". A bad tiding can start the tale's own
remedy as a side quest (`startsQuest` on the tiding or on an answer). Doing it keeps that tiding away for good (`untilQuest`).
The quests are side quests (silver), started by their tiding.

| Tiding | Side quest | What to do | Reward | Keeps it away |
|---|---|---|---|---|
| The Kvernknurren | A Ladle of Hot Tar | Make Ember Pitch at a campfire (taught as it starts) | 8 Flour | Yes |
| The Mara | A Charm Against the Mara | Make a Bone Charm at the Workshop | 3 Healing Herb | Yes |
| The Oskoreia Rides | Light Over the Stable Door | Raise a Lantern Post | Experience | Yes |
| Frost-Giant's Breath | Warmth Against the Frost | Lay in 20 Charcoal in the chests | 4 Honey | No |
| The Troll Under the Bridge, "Send the biggest across" | The Troll's Big Brother | Defeat a Stone Troll | 12 Oak Wood | — |

Each needs The Keeper's Eye done, plus the quest that teaches its station. The quest audit knows tidings start quests
(`QuestSceneIndex.StartingTiding`).

## Seasons, follow-ups, pins and talk

These were added on 2026-12-01, from the list of improvements the user approved.

- **Seasons.** A tiding can keep to seasons from the Season Cycle (Summer, Autumn, Late Autumn, Winter, Spring):
  - the Oskoreia and the frost-giant come in the dark of the year;
  - the gardvord comes in late autumn and winter;
  - the huldra's herd comes in summer and spring;
  - the wedding in the hill comes in summer and autumn.
- **Follow-ups (once each).** Each follows an earlier tiding and the answer given to it:
  - The Toll, Again: the troll comes back after you paid him (and can start The Troll's Big Brother).
  - The Gardvord Helps: after porridge, he weeds and waters the fields.
  - The Fossegrim's Pupil: after meat, someone learns three tunes.
  - The Folk Beneath Remember: after barley, twice the grain comes back, with honey.
  - The Mound Answers: if left unpoured, cold lights and a little blight.
- **Pins.** Each tiding records where it happened: the portal, its building, the one it struck, a field, the person, or the Haven's
  edge. On the Keeper's view's map a pin stands there for 8 days, with the tale on hover. The keeper's log line flies there.
- **Talk.** Each tiding has a few lines the people say in passing over the next two days, once each (ResidentNpc.News).
- **The alert.** The hover shows each answer and what it costs.

## As built

- **Data.** `HavenTidingDefinition` assets in `Data/Settlement/Tidings`, listed in `Resources/HavenTidingSettings`, along with the
  chance, gap, hours, answer time and Night Takes (the common goods the night may carry off).
- **Code.**
  - `HavenTidings`: the draw, Possible, Apply, Answer and the decision.
  - `HavenTidingsDirector` (on the portal): brings them and settles one left unanswered.
  - `KeeperTidingCard`: the answers in the Keeper's view, opened from its alert.
  - Spirits (`ResidentSpirits`) and work speed (`HomeLife.WorkBonus`) read the tidings in force.
  - `RaidLauncher` hands their rumours to the next raid.
  - `CorruptionNights` brings the night's own.
- **The raid side.** The rumour `TakenByNight` (urgent while goods lie out there; in the Misty Woods, Moss Marsh and Troll Valley pools)
  stands the site event `WhatTheNightTook` at the gathering place. Its first answer is `ReturnTakenOutcome`: the goods in the loot
  window. Left, they stay out there for another raid.
- **Saved** with the settlement: when each came, the one waiting, the rumours, the work share and what the night took.
- **Tests.** `HavenTidingsTests`.

Not built (later, if the light version plays well): voiced lines for tidings, a picture per tiding, tidings that send someone away for a
day, seasonal tidings (Christmas, the Oskorei's season), chains (the troll under the bridge coming back).
