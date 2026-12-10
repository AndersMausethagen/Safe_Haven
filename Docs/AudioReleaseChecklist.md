# Audio release checklist (AI-made sounds and voices)

Written 2026-12-10, from the audio analysis. Do these before the game is sold (Early Access included).

## 1. Register the Stable Audio 3 sounds with Stability AI

- **Why:** 56 sound effects in `Assets/_Project/Audio/SFX` were made with Stable Audio 3 (listed in
  `Tools/Audio/licence_manifest.json`, beside the 138 MOSS-SoundEffect sounds and ambience clips, which need
  nothing). The Stability AI Community License says: "If You are using or distributing the Stability AI Materials
  for a Commercial Purpose, You must register with Stability AI."
- **Where:** https://stability.ai/community-license (free). The licence: https://stability.ai/community-license-agreement
- **Limits:** free while the business earns under US$1,000,000 a year. Above that the licence ends and an enterprise
  licence is needed (https://stability.ai/enterprise). The sounds themselves are ours ("You own any outputs"); they may
  not be used to train another foundation model.
- **The other way:** remake the 56 with MOSS-SoundEffect v2 (Apache-2.0, nothing to register) or in Python. Then no
  Stability terms apply to the game.
- [ ] Registered (date, e-mail used): ______

## 2. Ship the notices

- [ ] Run LocalSpawn's licence report on the project (it reads the manifest and the WAV recipes):
  `python licence_report.py "D:\Safe Haven\Safe Haven" --notices NOTICES.md --uses index-tts`
- [ ] Ship NOTICES.md with the game, and put its credit lines in the credits screen. Today that is Stable Audio 3
  (credit line in the notices) and IndexTTS-2.5 (bilibili's statement, and a copy of its agreement).
- [ ] If any MiniMax Music 3 music ships: "MiniMax-Music3" must be shown in the game's UI (credits).
- [ ] Copy the corrected `Tools/Audio/Staging/Assets/_Project/Audio/SFX/CREDITS.md` over
  `Assets/_Project/Audio/SFX/CREDITS.md` (the old one calls every sound CC0).
- [ ] After new sound picks: `python Tools/Audio/ai_sound_manifest.py` (or `--check` to see if it is out of date).

## 3. Steam's AI content disclosure

Steamworks › your app › Content Survey › "AI Generated Content Disclosure". Steam asks about AI-made content that
players see or hear and that ships with the game ("Pre-Generated"), and about content made by AI while the game runs
("Live-Generated"). Tools used only behind the scenes need no mention. Steam shows the answer on the store page.

**Pre-Generated** (draft, edit to what is true at release):

> Some of the game's sound effects were generated with AI audio models (Stable Audio 3 and MOSS-SoundEffect), then
> chosen, edited and mixed by the developer. Character voice lines were spoken by text-to-speech models (IndexTTS-2.5
> and Qwen3-TTS) from the developer's own script. Other sounds were synthesised by the developer or come from licensed
> sound libraries. [Add images, icons, textures or 3D models here if AI-made ones ship.] All AI tools were run
> locally, on models whose licences allow commercial use.

**Live-Generated:** none. The game makes no content with AI while it runs.

- [ ] Disclosure filled in on Steamworks
- [ ] Check where the music came from: the three default MP3s (Heartwood Sanctuary, Roots Against the Dark, Raid last
  minute), Nightsong, Misty woods - Eerie raid, the intro song and `Folktale/AshesAmongThePines.wav` carry no record
  of how they were made. If any is AI-made, name it in the disclosure (and its licence in the notices).

## 4. Check before shipping

- [ ] `licence_report.py` lists nothing under "Cannot ship" and nothing under "Check the licence" (a manifest entry
  whose file was renamed shows up there).
- [ ] The Mixkit and Horse AnimSet Pro sounds stay inside the build only (not in a public repository or a mod kit).
