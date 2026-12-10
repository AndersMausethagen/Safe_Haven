# Staged audio work (waiting for the Unity build to finish)

Made on 2026-12-10 while a Windows build and frame-time measurements ran, so nothing under `Assets` was touched.
Everything here is ready to go in once the Editor is free.

## What is staged

| Staged | Goes to | What it is |
|---|---|---|
| `Assets/_Project/Audio/SFX/CREDITS.md` | the same path under the project | Corrected credits: Mixkit, Horse AnimSet Pro and the 144 AI-made sounds in SFX (the old file calls everything CC0). The 50 MOSS ambience clips in Audio/Ambience are in `Tools/Audio/licence_manifest.json` too |
| `Assets/_Project/Audio/Music/Loops/*.wav` | the same path | Intro and seamless loop of the three default tracks (Heartwood Sanctuary, Roots Against the Dark, Raid Last Minute), made by `Tools/Audio/music_loops.py` |
| `Patches/music-loops-and-layers.patch` | `git apply` from the project root | The C# for looped and adaptive music (below) |
| `Music Loops/index.html` | stays here | The listening page: each track's wrap before (the whole MP3 on loop, as the game plays it now) and after, and the intro running into the loop |

## The patch

`git apply Tools/Audio/Staging/Patches/music-loops-and-layers.patch` (add `--ignore-whitespace` if line endings
complain). It changes or adds:

- **MusicPlaylist.cs:** `MusicTrack.loopBody` (a seamless loop that follows the clip) and `MusicTrack.layers` (an
  `AdaptiveMusic` asset); `MusicLoopTiming` (where a place on an intro-plus-loop timeline falls); `MusicPlaylist.IsAdaptive`
  and the playlist toggle `layersInFights`, "Layers instead of combat music", **off by default**.
- **Fights, by the user's decision (2026-12-10): unchanged by default.** A fight switches to the combat music exactly as
  today, adaptive music or not. Only with an exploring playlist's toggle on (and every track in it adaptive) does
  `MusicRules.Choose` keep that playlist in a fight and raise its layers (`MusicChoice.LayersRise`). A scene's own combat
  music still wins over it.
- **AudioManager.cs (LoopLayer):** each crossfade slot has a second source for the loop body, scheduled with
  `PlayScheduled` on the DSP sample the intro ends on, and a `MusicLayers` for stems. A track with a loop body repeats
  it until the music changes. `startAt` past the intro starts that far into the body (combat's 15 s does). A place
  left in a playlist is found again in the body. The layers' intensity is 1 only while the chosen music carries the
  fight in its layers (the toggle on); otherwise they rest at 0. Such music is not restarted by a new fight.
- **AdaptiveMusic.cs** (new): the stems of one piece and each one's volume curve over the fight's intensity, with
  rise and fall times. **MusicLayers.cs** (new): plays them, every stem started on one scheduled sample.
- **Editor:** `MusicPlaylistGUI` shows Loop and Layers on each track, the "Layers instead of combat music" toggle on a
  playlist with adaptive music, and "Load in memory" for a looped part that streams; a new row no longer copies the
  last row's loop body, layers or start. The Sound Editor's "Now playing" names the clip heard now (intro, loop body or
  stem) with its own length, and the layers' intensity. `MusicLoopImport`: *Safe Haven › Setup › Audio › Use Music Loops* (puts the staged loops on Audio
  Settings' default exploring, combat and breach tracks) and *Import Adaptive Music...* (an AdaptiveMusic asset from a
  LocalSpawn `layers.json`).
- **Tests:** `MusicLoopTests` (new) and `SoundtrackMusicTests`: adaptive music still switches to the combat music by
  default; with the toggle its layers rise (and only when every track is adaptive; a scene's combat music still wins);
  the default-music test accepts an intro and a loop body loaded in memory.

It compiled against Unity 6000.7.0f1's engine and editor assemblies with stand-ins for the project's other types. It
has not been compiled in the project, run in Play mode, or listened to.

## Steps once the build is done

1. Copy `Tools/Audio/Staging/Assets/...` over the project's `Assets/...` (CREDITS.md and Music/Loops/).
2. Apply the patch. Let Unity compile and import (the loop WAVs get .meta files).
3. *Safe Haven › Setup › Audio › Use Music Loops*: it also sets the loop WAVs to Compressed In Memory (Unity imports a
   WAV as Decompress On Load, which AudioSystemTests rejects for long clips). Save Audio Settings.
4. Run `AgentScripts/RunTests.ps1 -Filter "MusicLoopTests;SoundtrackMusicTests;AudioSystemTests;EngineHazardTests"`.
5. Play: the Haven's music after its 5 s intro, a fight (the combat track starts at 15 s, 0.1 s before its loop:
   the loop starts at 15.1 s, so the part the game skips never comes back), and let each wrap once (Heartwood 165 s,
   Roots 160 s, Raid Last Minute 55 s). Listen for a gap or a click at the wrap.
6. Commit the assets, the patch's code and Audio Settings.

The loop points (`Music Loops/loops.json`) were picked by PyMusicLooper; the listening page is for the user's ear.
