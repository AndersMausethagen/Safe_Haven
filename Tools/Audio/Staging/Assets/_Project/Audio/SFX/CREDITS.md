# Sound effect credits

The sounds in this folder come from four kinds of source, each with its own terms:

- **Made for the game in Python** (`Tools/Audio`): our own work, CC0.
- **CC0 packs** (Kenney, OpenGameArt): public domain, free for any use, credit not required. Credited here anyway.
- **Licensed recordings** (Mixkit, Horse AnimSet Pro): may ship inside the game, never as sound files on their own.
- **Made with AI models in LocalSpawn** (MOSS-SoundEffect v2, Stable Audio 3): 144 files in this folder. They are
  listed one by one, with their model and the commit that added them, in `Tools/Audio/licence_manifest.json`
  (`python Tools/Audio/ai_sound_manifest.py` rewrites it), together with the 50 MOSS ambience clips in
  `Audio/Ambience` (made by `Tools/Audio/biome_moss.py`). LocalSpawn's `licence_report.py` reads it.

## CC0 packs

| Folder | Pack | Author | Source |
|---|---|---|---|
| Kenney Impact | Impact Sounds 1.0 | Kenney (www.kenney.nl) | https://kenney.nl/assets/impact-sounds |
| Kenney RPG | RPG Audio | Kenney (www.kenney.nl) | https://kenney.nl/assets/rpg-audio |
| Kenney Interface | Interface Sounds | Kenney (www.kenney.nl) | https://kenney.nl/assets/interface-sounds |
| Kenney UI | UI Audio | Kenney (www.kenney.nl) | https://kenney.nl/assets/ui-audio |
| OGA 100 CC0 SFX 2 | 100 CC0 SFX #2 | rubberduck | https://opengameart.org/content/100-cc0-sfx-2 |
| OGA Rain Loops | Rain (loopable) | Ylmir | https://opengameart.org/content/rain-loopable |

CC0 1.0: https://creativecommons.org/publicdomain/zero/1.0/

## Licensed recordings

| Folder | Source | Terms |
|---|---|---|
| Mixkit Blades | Mixkit sound effects (`Tools/Audio/blades.py` cuts and layers them) | Mixkit Sound Effects Free License: video games and commercial use allowed; the sounds may not be redistributed on their own. https://mixkit.co/license/modal/sfxFree/ |
| Horse | Hooves on stone, wood and water, made in `Tools/Audio/horse_hooves.py` from the Horse AnimSet Pro pack's own steps (Malbers Animations) | Standard Unity Asset Store EULA: may ship inside the game, not as files on their own |

If the repository is ever made public, the Mixkit and Horse AnimSet Pro files must come out of it first.

## Made with AI models (LocalSpawn)

| Model | Files | Where | Licence and what it asks of the game |
|---|---|---|---|
| MOSS-SoundEffect v2 (OpenMOSS) | 88 | `Safe Haven Impacts/LocalSpawn` (`*_localspawn`), `Safe Haven Impacts/Remakes` (`*moss*`), and the `MOSS` takes in `Safe Haven Interface`, `Safe Haven Skills`, `Safe Haven Stealth` | Apache-2.0: nothing required. https://huggingface.co/OpenMOSS-Team/MOSS-SoundEffect-v2.0 |
| Stable Audio 3 Medium (Stability AI) | 56 | `Safe Haven Impacts/Stable`, `Safe Haven Impacts/Remakes` (`*stable*`), and the `Stable` takes in `Safe Haven Interface`, `Safe Haven Skills` | Stability AI Community License: free for a business under US$1M yearly revenue; register with Stability AI for commercial use (https://stability.ai/community-license); the outputs are ours; they may not be used to train a foundation model. Above US$1M a Stability enterprise licence is needed. https://stability.ai/community-license-agreement |

A take reworked in Python from an AI take (the stomp remakes, the third quake take) keeps its source's model. The
game's store page must disclose AI-generated sound (Steam's AI content survey).

## Made for the game (Python, CC0)

Every made sound is modelled in `Tools/Audio` and shares `foley.py`.

| Folder | What | Script |
|---|---|---|
| Safe Haven Birds | Wings going up, crows calling, small birds singing | `birds.py` |
| Safe Haven Boss | The Heartroot fight's war drum and drone, and its waking | `boss.py` |
| Safe Haven Cinematics | The Misty Woods cinematic's sounds | `misty_woods_cinematic.py` |
| Safe Haven Combat | Swings, blows, blocks, parries, a body taking a hit | `combat.py` |
| Safe Haven Creatures | Each creature's wind-up, hurt and death, a howl, a shaman's call, paws and mail | `creatures.py` |
| Safe Haven Fishing | The reel, the line creaking and snapping, a fish thrashing | `fishing.py` |
| Safe Haven Footsteps | Soft grass, forest-floor and dirt steps | `footsteps.py` |
| Safe Haven Gathering | Gathering glints | `glint.py` |
| Safe Haven Impacts/Python | The Python takes of the impact sounds, made to compare with the AI ones (commit d5ef74635) | not kept in `Tools/Audio` |
| Safe Haven Interface | Menus, quests, loot, crafting, the altar (the files without a MOSS or Stable tag) | `interface.py`, `altar.py` |
| Safe Haven Living World | Wildlife, hearth, residents and the Haven's own sounds | `living.py` |
| Safe Haven Mining | Picks on stone and nodes cracking apart | `mining.py` |
| Safe Haven Moments | The ward breach bell, horn and endings, a dropped stack, a bite | `moments.py` |
| Safe Haven Portal | The portal's voice and hum | `portal.py`, `portal_hum.py` |
| Safe Haven Raid | The raid's danger-stage horns and the beacon drum | `raid_music.py` |
| Safe Haven Skills | The skills' sounds (the files without a moss or stable tag) | `skills.py`, `skill_moments.py` |
| Safe Haven Stealth | (all four are MOSS takes, see above) | |
| Safe Haven Transport | Rolling wheels, creaks, oars and water on a hull | `transport.py` |
| Safe Haven Winter | Steps in snow and on ice, ice creaking and cracking | `winter.py` |
| Safe Haven Woodcutting | A tree creaking, cracking, rushing down and landing; branches and logs | `woodcutting.py` |
| Safe Haven Work | People at work across the clearing: anvil, mallet, chisel, knife, hoe, hide, glass, loom, page | `work.py`, `brewing.py` |
| Safe Haven World | Creatures dying and scenting you, troll steps, things breaking | `world.py` |

The wind in `Audio/Placeholder` (`Ambience_WildsWind`, `Ambience_HavenBreeze`) comes from `world.py` too, despite the
folder.

Animations: Universal Animation Library 1 and 2 (Standard), CC0, by Quaternius (https://quaternius.com), in
Assets/Quaternius.
