# "The Heartroot" — cinematic after the first boss

The user (2026-11-29): "When I talk to the portal and she teaches me about the lore and the Heartroot, that should be a cinematic
in the same style as the others. Create one where she explains that lore into a cinematic and change the quest thereafter."

**Where:** the portal's talk at the start of The Road North (scene story "Story - The Road North" in SafeHaven.unity, after the
RoadNorthMoment whisper). The painted cinematic plays first; the choice ("Then we broke the pact first." / "Why didn't you tell
me?") and the Came-For answers stay after it as live talk, so the player still answers her. The story still ends by raising
RoadNorthHeard, which completes the quest step.

**Style:** as The Catch and The Misty Woods: layered paintings with slow parallax, the portal's voice (portal_g_mysterious, Qwen,
one clip per sentence), Nightsong under it. Enemies only as shapes at the edges. Replayable from the journal after The Road North.

## Shots (the lines are the portal's own, unchanged)

1. **The hollow, after.** The great root-guardian fallen in Guardian's Hollow, its red heart-light going out; mist; a small figure
   with a lantern far off. — "You brought it down. Lay what you carried out of the hollow by the fire, little one, where it can
   feel the warmth. It is owed that much."
2. **The pact.** Long ago, summer: a huge living tree-guardian standing over a ring of standing stones and a burning hearth;
   grown men and women at the fire, offering bread. — "I have not told you everything. The Heartroot was no monster. It was the
   forest's guardian: its half of the pact."
3. **The cold hearth.** The same stones in winter, the hearth out and snowed over, footprints leading away; the guardian alone at
   the edge of the clearing. — "Your kind let the hearth beside me go cold a hundred winters ago."
4. **The long watch.** The guardian through the seasons, older each time; black rot creeping up its roots, red light in its
   cracks. — "It kept its half for ninety winters after that, alone, until the hunger got into its roots."
5. **Its last word.** Close on the fallen guardian's face-bark, a last breath of light towards the viewer. — "Its last word was
   for you. Hearth-keeper. Nobody has called anyone that in a hundred winters, and I did not teach it to you. One day you will
   tell me why these stones woke for your hand."
6. **The road north.** A road winding north past troll country, broken standing stones, a huge dark shape far off on the road,
   only a silhouette. — "With its roots gone quiet I can reach further. North, past the troll country, the road is open. The old
   one that broke my stones the night you fell walks that road. It came for the door then. Go carefully."

Line 3's sentence of the talk ("That is what you killed. I am sorry. Someone had to." etc.) stay in the live answers after the
choice.

## The quest after it

The Road North's step stays "Speak to the portal" (it now plays the cinematic, story node Play Painted Cinematic). After it comes
**Owed That Much**: the portal's own first line asks for it ("Lay what you carried out of the hollow by the fire... It is owed that
much"): build the Heartroot's Rest, the trophy made from the Heartroot's heartwood (renown 15; its plans drop from the Heartroot
while unknown, and the quest teaches it too, for saves that beat the boss before the plans existed). The Keeper's view no longer
waits for The Road North: it opens with "The Keeper's Eye" once Bjarne is home.

## As built (2026-11-30)

- Paintings: `Tools/LocalSpawn/generate_heartroot.py` (h3 repainted fresh: the redraw kept the fire burning; h6 repainted so the
  old one shows as a far silhouette). Layers in `Art/Cinematics/Heartroot`.
- Voice: the portal's own recorded takes (`Tools/Audio/heartroot_voice.py`); the long line is cut at its pauses, each piece checked
  by Whisper.
- Asset `Data/Cinematics/TheHeartroot.asset`; replay from the journal after The Road North.
