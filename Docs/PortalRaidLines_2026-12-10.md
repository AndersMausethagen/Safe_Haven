# The portal on raids: draft lines (2026-12-10)

**Status:** approved 2026-12-10 (your answers at the end) and built in code, unplayed: `RaidPortalVoice`, `PortalHomeVoice` and `PortalVoiceSettings` (see ARCHITECTURE.md, "The portal's voice"). The lines go into `Resources/PortalVoiceSettings` with `AgentScripts/AddPortalVoiceLines.cs`; they are not voiced yet.

**From your answer 9** ([GameplaySystemsAnalysis_2026-12-10.md](GameplaySystemsAnalysis_2026-12-10.md) §5, finding [quests-9](GameplaySystemsAnalysis_2026-12-10.md#quests-9)): the portal may speak 10-15 lines on raids. It speaks at four moments:

- arrival, only after the first visit to that biome
- the danger stages
- an exit lit
- overtime

Each line is said at most once a raid and never over dialogue. A switch in Options › Audio, The Portal's Voice, turns the lines off.

This page has:

- 15 lines
- one home line after them, a proposal that waits on deep dive question 3
- two alternatives for each of the three lines heard most
- where each trigger is in the code
- how the feature would be built

---

## 1. How the portal speaks

The lines copy the voice of the portal's existing lines (speaker "The Portal" in `Tools/Audio/Voices/dialogue_lines.json`, about 120 lines):

- It speaks in the first person: old, gentle and a little sad. It calls the player "little one" in about half its lines.
- It uses short, plain sentences and no contractions: "I cannot", "do not", "it is".
- It has its own words for itself: my doors, my stones, my light, my ward.
- It starts with the senses: "Listen.", "Do you feel that?", "Look".
- Its themes:
  - home and the hearth
  - the forest forgets
  - it holds the way open, and that costs it
  - it can bring home what you wear, but not what you carry
- It never uses tree imagery for itself. Its raid lines never say keys, game numbers or game words (loot, stage, Mist-touched).
- Its lines are stored in italics (`<i>…</i>`) with no line breaks. Line breaks made the voice cut lines into parts (11-16).

Lines it already says, and these drafts copy:

- "Go, little one. She is just beyond me, off the path. Come back through one of my doors before I close. What you wear I can always bring home. What you carry I cannot."
- "Little one. You have gone through me and come home, again and again. Each time you go, I hold the way open behind you. Each time, it costs me."
- "Little one, behind you! My ward is too thin yet. They are coming up through it."
- "I felt that. Out past the meadows, a stone remembers me again."

---

## 2. The moments, and where they are in the code

| Moment | What happens in the game | Code hook | How often it is reached (logs in the 12-10 analysis) |
|---|---|---|---|
| **Arrival** | The loading screen lifts and the clock starts. The feed says "<Raid>: grab what you can…". | `RaidDirector.BeginRaid`, after the boss-encounter early return. "First visit" is decided in `PlayFirstVisit`: `CharacterProgress.MarkRaidVisited(raid.Id)` returns true only the first time, per character. In co-op the visit is marked even though the cinematic is skipped. **No event exists yet.** The director would keep that answer and raise a "raid began" event. | Every raid after the first one in that biome. |
| **Danger stages** | Three stages a raid, at 8:00, 4:00 and 1:00 left. Each one makes creatures stronger, raises loot and gathering, starts or deepens Mist-touched and shortens holds. Each plays a stinger, and the feed shows the stage's message. | `RaidDirector.StageChanged(int index, RaidStage stage)`, an existing event raised at the end of `EnterStage`. A raid joined inside a stage (a friend following late, a short test raid) gets no event, so it gets no line. | Counted on one sample: the 23 raids in the 11-27 log that lasted 4 minutes or more. Stage 1 began in 21 of them. Stage 2 in 10 (The Hunt 9, The Trolls Wake 1). Stage 3 once (Collapse, at minute 139.9). |
| **An exit lit**, part 1: the light | The player presses "Light the way home" at a stone. The hold starts, and the lit stone calls creatures every 5 s within 35 m. | `ExtractionPoint.OnCompleted`, just after `hold.Light(Duration)` and the `ExitLit` log row, where "… is lit! Hold its circle…" is posted. **No event exists yet.** Stones that turn back (boss arrival stones) are skipped. | 20 logged raids lit an exit. |
| **An exit lit**, part 2: the portal opens | The hold is full. Since your 11-27 call, a portal opens at that stone and waits for the rest of the raid. The player steps through, or sends a freed person home first. | `ExtractionPoint.OpenPortal`, where "The portal at … stands open!" is posted. **No event exists yet.** | Every raid that goes home by a held stone. |
| **Overtime begins** | The clock runs out and a portal opens at every stone. The player may stay for 180 s while the mist grips harder. | `RaidDirector.OvertimeBegan`, an existing event raised once in `Update`, right after the feed message. It only happens when `OvertimeAllowed` is true (never in a boss encounter). | Not reached in the logs. |
| **Overtime: portals closing** | The feed warns at 60, 30 and 10 s. | `RaidDirector.Update`, in the `nextOvertimeWarning` block ("The portals close in …"). **No event exists yet.** The listener can also read `RaidDirector.OvertimeLeft` and speak once at 30 s or less. | Not reached in the logs. |

**What is left out, and why:**

- **Boss encounters** (Guardian's Hollow, Brukam's Bridge). They have no stages and no overtime, and their arrival stone turns back. Their own Arrival Line and the boss carry the moment. Your answer says "biome", and these are not biomes.
- **Teaching hints** (idea O2 from 11-17: a contested circle, a closing window, "at risk"). That is a separate feature with its own triggers. It is not in this set.

---

## 3. The lines (15)

A biome-specific line names the biome's own stage. In all three biomes, stage 1 starts at 8:00 left, stage 2 at 4:00 and stage 3 at 1:00.

| id | Trigger (code hook) | Biome | The line | Note |
|---|---|---|---|---|
| `arrive-woods` | Arrival, not the first visit (`RaidDirector.BeginRaid`) | Misty Woods | Into the mist again, little one. Take what you need, and listen for me. | "Listen for me" tells the player it will speak again. It avoids "near" and "deeper" woods, so it holds at every tier. |
| `arrive-valley` | Arrival, not the first visit | Troll Valley | The valley's old road. Walk softly, little one: the trolls sleep lightly, and I am far away. | "The valley's old road" is the portal's own name for it. It points at noise. "Far away" fits the portal's thin sight past the Woods. |
| `arrive-marsh` | Arrival, not the first visit | Moss Marsh | The fen, little one. Lights walk on the water here, and none of them are mine. | Points at the Marsh Light and the Lights on the Water event. It warns without telling the player to refuse: following the lights can pay. |
| `stage1-woods` | Stage 1 (`StageChanged`, index 1) | Misty Woods: The Mist Stirs | The mist is waking, little one. It gives more now, and it will want more back. | The stage's trade without numbers: more loot and gathering against stronger creatures, Mist-touched and tool wear. |
| `stage1-valley` | Stage 1 | Troll Valley: Stones Stir | Listen. Stones moving on the slopes. The valley knows you are here, little one. | Matches the stage text "the valley has heard you". |
| `stage1-marsh` | Stage 1 | Moss Marsh: The Mist Rises | The mist is dancing on the pools. That is the fen, looking for you. | Matches the stage text "Mist lifts off the pools and starts to dance". |
| `stage2-woods` | Stage 2 (index 2) | Misty Woods: The Hunt | Howling. Whatever was wandering is hunting now, little one, and it is hunting you. | The stage's groups go straight for the player. It does not say "wolves", because the groups vary. |
| `stage2-valley` | Stage 2 | Troll Valley: The Trolls Wake | Feel that, under your feet? The trolls are awake, and they are coming down the valley. | Troll footfalls already shake the camera. Matches "Something big is walking down the valley". |
| `stage2-marsh` | Stage 2 | Moss Marsh: The Dead Stir | The peat is giving up its dead. What the fen drowned, it is sending after you, little one. | Echoes the portal's Act II line that the fen "drowned everything it touched". It does not name the Black Pool, whose door Act II shuts and whose stair Act III opens. |
| `stage3` | Stage 3 (index 3) | All three: Collapse, Rockfall, The Fen Closes | Leave the rest, little one. Come home. | One minute left and the holds are shortest. This is the shortest line. Shared by all three biomes to stay within 15. |
| `exit-lit` | The first stone lit this raid (`ExtractionPoint.OnCompleted`) | All | I see your light, little one. Hold the circle. They will see it too. | The lit stone calls creatures. "Hold the circle" is the HUD's own wording. |
| `portal-open` | The first portal opened by a hold this raid (`ExtractionPoint.OpenPortal`), with nobody freed following | All | I am here, little one. Step through when you choose. I will wait. | Says your 11-27 rule in the portal's voice: the portal waits, and you may stay. |
| `portal-open-freed` | The same moment, with a freed person following (a `RescuableTraveler` that `IsFollowing`) | All | I am here, little one. Bring them into my circle, and I will take them home first. | Teaches "Send home" (`HomewardSpot`). "Them" fits anyone. |
| `overtime` | Overtime begins (`RaidDirector.OvertimeBegan`) | All three biomes | Every stone is my door now. Stay if you must, little one, but I cannot hold them all for long. | Your overtime call: the player may stay. "Cannot hold them long" is the 180 s, and it ties to "each time, it costs me". |
| `overtime-closing` | 30 s of overtime left (`RaidDirector.Update`, the "portals close in" warning) | All three biomes | My doors are closing. I can catch you, little one, but not what you carry. | It is true: running out of time wakes you at the portal and the bag is lost (on Harsh, worn gear too). It echoes "I caught you" and "What you carry I cannot". |

### After the 15: the home line (a proposal)

This line is not one of the 15. Your answer 9 approved 10-15 lines on raids, and this one is said at home. It comes from question 3 of [DeepDive2_FirstTwoHours_2026-12-10.md](DeepDive2_FirstTwoHours_2026-12-10.md) and waits on your answer there. The 15 raid lines above stay the set for approval here.

| id | Trigger | Where | The line | Note |
|---|---|---|---|---|
| `home-wait` | At most once per home stay: after 15 minutes at home, while a rescue's rumour waits | The Haven | I can open the way, little one. Someone still waits for you in the mist. | It nudges toward a raid without forcing one. It shares the switch with the raid lines (section 5). Where it hooks into the code is worked out only if you approve it. |

---

## 4. Alternatives for the three lines heard most

These three are heard most. The arrival line comes on every Woods raid after the first. The Mist Stirs began in 18 of the 19 Woods raids that lasted 4 minutes or more (11-27 log), and 20 logged raids lit an exit. The first version is the one in the table.

**`arrive-woods`** (Misty Woods, arrival)
1. Into the mist again, little one. Take what you need, and listen for me.
2. Go softly, little one. The mist is listening, and so am I.
3. My light is thin out here, little one. Take what you need, and do not stay long enough to be forgotten.

**`stage1-woods`** (The Mist Stirs)
1. The mist is waking, little one. It gives more now, and it will want more back.
2. Do you feel it thicken? The woods have your scent. Fill your bag, and think of home.
3. Listen. The mist has noticed you. Everything out there is worth more now, little one, and so are you.

**`exit-lit`** (the first stone lit)
1. I see your light, little one. Hold the circle. They will see it too.
2. A light, out in the dark. Hold it for me, little one, and keep the hungry out of it.
3. There you are. Stay in the circle, little one. I am coming, and so is everything that saw your light.

---

## 5. How it would be built (a note, no code)

**Where the lines live.**
- All lines go in one data asset, for example `Resources/PortalRaidLines` (the name is open).
- Each row holds:
  - **Moment:** Arrival, Stage, Exit Lit, Portal Open, Overtime or Overtime Closing.
  - **Raid:** a `RaidDefinition`. Empty means every raid. Misty Woods is `MistyWoods.asset`, whose id is `wildlands`.
  - **Stage:** 1-3, for Stage rows.
  - **Only With Someone Freed:** for `portal-open-freed`.
  - **Text.**
- The asset also holds the timing numbers below, and the rest rule if you say yes to question 1.
- This copies `BeastSettings` › Animal lines, where the portal's animal lines already live. The voice harvest (`DialogueVoices.Collect`) reads those lines and the bank voices them.
- A fourth biome gets its lines by adding rows. No code is needed.
- If you approve the home line, it goes in the same asset and is voiced with the rest.
- I also considered a field on each `RaidStage`, beside its Message. That spreads the 15 lines over four assets and needs two harvest readers.

**Once a raid.**
- A small listener lives with the raid. `RaidDirector.Awake` adds it, as it adds `StageReveal` and `RaidPlacesSeen`, so it ends with the raid scene.
- It remembers which ids it has said this raid.
- Only the first stone lit and the first portal opened speak.
- The overtime warning speaks once, at 30 s.
- On the first visit to a biome, the arrival line stays silent.

**Never over dialogue.**
- The portal speaks only when `DialogueBox.BarkWouldInterrupt` is false: no conversation, subtitle, voice or cinematic is running.
- It says the line through `DialogueBox.Bark`, with the speaker "The Portal" (`HomePortal.SpeakerName`). `AnimalTalk.PortalSpeaks` already does this at home.
- A story or quest line that starts meanwhile cuts the portal short. Companions' fight barks do not talk over it.
- If someone is talking, the line waits up to about 10 s. After that it is dropped for this raid and not counted as heard.
- The portal's own lines stay about 15 s apart. Companions keep 12 s between barks.
- Nothing is said while the player is down or dead, or once the raid is decided.
- **Timing:**
  - the arrival line about 3 s after the clock starts, after the raid's name has shown
  - a stage line about 2 s after the stage's stinger
  - the others at once

**The switch.**
- A toggle in `GameOptions`, drawn on the Audio tab under Other, beside Mute in Background.
- Label: "The Portal's Voice". The name also fits the home line, if you approve it.
- Help text: "The portal speaks a few lines on raids: as you arrive, as the danger grows, when you light the way home and when the clock runs out."
- If you approve the home line (deep dive question 3), the help text adds: "At home, it speaks up when someone still waits for you in the mist."
- It is kept in PlayerPrefs, so it applies to all saves.
- Off means no voice and no subtitle. The feed's messages stay as they are either way.

**Subtitles.**
- Every line has a subtitle, as all spoken lines do. It uses the strip at the bottom of the screen: "The Portal:" and then the line in italics.
- The subtitle points at no place, because the voice comes through every stone.
- It stays up for the length of the recording plus `VoiceBank.SubtitleTail`.
- With the Voice volume at 0, the subtitle still shows.
- It adds nothing new to the HUD.

**Voicing (only after you approve the words).**
- The harvest learns to read the new asset.
- Safe Haven › Voice Lines › Speak new lines speaks them in the portal's voice (`portal_g_mysterious`, calm like all its lines).
- `DialogueVoices.Apply` adds them to the bank. `VoiceBankTests` already fails when a bank line has no recording.
- `stage3` and `overtime-closing` may want a touch of urgency, set per line in the Voice Lines window, as "Little one, behind you!" has.

**Co-op.** Each player's game says its own portal's lines, and nothing is sent between games. A friend hears the arrival line according to their own visits.

**Log.** One playtest row for each line said or dropped (`PortalLine`), so a playtest shows how often each line is heard.

---

## Questions for you

1. **Should a line rest after it is heard?** With one line per moment, the Woods' arrival line would come on every Woods raid after the first. The Mist Stirs line would come on almost every raid.
   *Recommended:* yes. A heard line rests for that character's next two raids, saved like the portal's animal lines (`BeastRoster.portalSaid`). The portal then speaks about once or twice a raid, not four times. Write second versions only if a playtest still finds the lines repetitive.

2. **An exit lit: speak at the light, at the opened portal, or both?** They are 15-30 s apart and say different things: hold the circle, then step through or send someone home.
   *Recommended:* both. If it feels talkative in play, drop `exit-lit` and keep `portal-open`, which teaches your 11-27 rule.

3. **Is the switch on by default?**
   *Recommended:* on. The voice is the point of the feature, and it adds no HUD element. The switch is for players who want quiet raids.

4. **Which versions of the three main lines?**
   *Recommended:* the first version of each: "Into the mist again…", "The mist is waking…" and "I see your light…".

### Your answers (2026-12-10)

The 15 lines are approved for voicing. 1: a heard line rests for that character's next two raids. 2: speak both when the exit is lit and when the portal opens. 3: the switch "The Portal's Voice" is on by default. 4: the first version of each of the three main lines. The home-stay line is approved too (deep dive question 3).
