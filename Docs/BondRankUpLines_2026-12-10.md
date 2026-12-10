# Bond rank-up lines: a draft for your approval

Date: 2026-12-10. Draft only. Nothing is in the game data yet, and nothing is voiced.

This follows your answer 19 of 2026-12-10 (GameplaySystemsAnalysis_2026-12-10.md, section 5): rank-up lines first, drafted for you
before any voicing, then short home scenes at Trusted and Sworn. The finding behind it is
[people-5](GameplaySystemsAnalysis_2026-12-10.md#people-5): bond ranks pay in picks and stats, not in moments with the person, and only
Sigrid has her own rank-up line.

Below: how rank-up lines work today, one Trusted and one Sworn line for each of the 11 people, the plan for the home scenes, and a
few questions.

Sigrun's Trusted and Sworn lines come with Act III, written after her rescue is approved.

## 1. How it works today

- **The ranks.** Settlement Settings › Bond Ranks (`Assets/_Project/Resources/SettlementSettings.asset`): **Trusted** at bond 3,
  **Sworn** at bond 8. A raid along gives 1 bond. Gifts, lessons, asks, wishes, kit, a healed mark and help in a breach give less.
  A friend brought home counts as much as a raid along: 1 (People Settings › Bond with the player).
- **What every rank-up gets.** A message, the same for everyone: "Hild is Trusted with you now: there is a passion they would grow."
  (`PeopleBond.Grow`). Then a passion pick and a calling pick.
- **Where the person's own words live.** `ResidentDefinition` › Raids › **Memory Lines**, the entry whose Kind is **Rose In Rank**
  (saved as `kind: 4`), in its **Lines** list. Only Sigrid has one: "I've served under worse than you. Don't let it go to your head."
  When a person has none, they use the two general lines in Settlement Settings › Memory Lines › Rose In Rank.
- **When it is said.** Once, the next time you talk to them at home. But only in one case: the rank was crossed by a raid along
  (`SettlementState.RecordRaidAlong`), and nothing bigger happened on that raid. A boss beaten, being helped up or a failed raid
  takes the slot instead (`CompanionBond.Remember`). A rank reached through a gift, an ask or a wish gets only the message.
- **Which line.** `CompanionBond.StableIndex` gives a person the same line every time. So two lines in the list would **not** give
  one per rank. One would be said at both ranks, and the other never. A small code change is needed first (question 1).
- **Voice.** The Voice Lines tool reads every line on a `ResidentDefinition`. Once these lines are in the data, they join the next
  voice batch. They go in only after you approve them.

## 2. How the lines are written

- Short and spoken, 10 to 25 words, in the voice of the person's own lines, traits and scenes.
- **Trusted** shows them warming to you. **Sworn** shows a little more of who they are: something they admit or give up.
- Each line works whether the rank came from a raid or from home. No line names a fight or the raid just gone.
- No new names, places or backstory. Each line is built only from what the data already says. The "Built from" line names the source.
- The man in grey and the jarl stay unnamed. No line mentions the portal.
- For Eirik, Ingrid and Runa, their own quest opens at Sworn (bond 8), but only after an earlier quest of theirs is done. So their
  Sworn lines point to it with "one day" or "soon", not "now".

**Fills, for every person:** their `ResidentDefinition` › Memory Lines › the **Rose In Rank** entry › **Lines**: element 0 is said at
Trusted, element 1 at Sworn (after question 1). Sigrid's entry exists. Everyone else needs a new entry with Kind Rose In Rank.

## 3. The lines

### The model: Sigrid

*Who:* "Expedition Leader from the expedition into the Unquiet Forest." Leader. Born Leader, Brave. Friend Eirik, rival Gunnar.

- **Trusted** (exists, kept as it is): "I've served under worse than you. Don't let it go to your head."
- **Sworn:** "I led seven into those woods. Now you lead, and I follow. That's an order. My last."
- *Built from:* her quest ("I led seven into those woods"), her fallen line ("That's an order"), Born Leader. At Sworn the leader
  hands you the lead.
- *Fills:* `Assets/_Project/Data/Prologue/Residents/Sigrid.asset` › Memory Lines › Rose In Rank › Lines 1 (new; Lines 0 is her line now).

### Gunnar

*Who:* "A hunter who has been walking these woods for years, alone by choice, until the choice ran out." Hunter, Fisher. Loner,
Light Sleeper. Friend Runa, rival Sigrid.

- **Trusted:** "Twenty years I walked these woods alone. You're quiet enough. I'll walk with you."
- **Sworn:** "I lived out there alone by choice, till the choice ran out. If it came back tomorrow, I'd stay. Fires and all."
- *Built from:* his welcome line ("Twenty years I never lost a path in these woods"), his description, the Loner tell ("Too many
  fires in this place"). The Loner chooses home.
- *Fills:* `Assets/_Project/Data/Settlement/Gunnar.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Hild

*Who:* "A mason who followed the smoke. She has opinions about your footings." Mason. Opinionated, Tireless. Friend Tor, rival Eirik.

- **Trusted:** "Your hearth still isn't level. But you listen when I tell you. That's rarer than good stone."
- **Sworn:** "Wood burns. Stone remembers. I've cut a mark for you in my hearthstone, low, where nobody looks. Don't make me chisel it out."
- *Built from:* her welcome line ("Your hearth isn't level"), her first quest ("Wood burns. Stone remembers."), the Opinionated
  tell ("Stone forgives nothing. Neither do I."). She praises once, and in stone.
- *Fills:* `Assets/_Project/Data/Settlement/Hild.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Eirik

*Who:* "Soldier from the expedition into the Unquiet Forest." Warden. Steadfast, Brave. Friend Sigrid, rival Hild.

- **Trusted:** "I know the walk of every man I ever stood beside. I'd know yours now, mist or no mist."
- **Sworn:** "I swore to keep someone once, and didn't. I've sworn nothing since. One day I'll tell you."
- *Built from:* his welcome line ("I knew the walk ... and I know every man I stood beside"), The Warden's Oath (his sister Sigrun,
  and its thanks: "So I'll swear it again, to you"). The Sworn line leads into that quest without telling it.
- *Fills:* `Assets/_Project/Data/Prologue/Residents/Eirik.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Bjarne

*Who:* "Smith from the expedition into the Unquiet Forest." Smith. Hammer-Gruff, Tireless. Friend Tor, rival Liv.

- **Trusted:** "Don't thank me. Here. Hold the tongs. Nobody holds my tongs."
- **Sworn:** "Iron doesn't care how you feel about it. I do, it turns out. Don't go telling Tor."
- *Built from:* both Hammer-Gruff tells ("Don't thank me. Hand me the tongs." and "It's iron. It doesn't care how you feel about
  it."), his friendship with Tor. The gruff man owns up to caring.
- *Fills:* `Assets/_Project/Data/Prologue/Residents/Bjarne.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Liv

*Who:* "Rune Scholar from the expedition into the Unquiet Forest." Rune Scholar. Bookish, Wary. Friend Ingrid, rival Bjarne.

- **Trusted:** "I've started writing you down. Where you go, how you come back. Somebody has to."
- **Sworn:** "Runes are promises the woods remember. I've written one down for you. I won't say what I wrote. You'll know when it keeps."
- *Built from:* her fallen line ("Somebody has to write it down"), her first quest ("Runes aren't magic. They're promises the woods
  remember."). The scholar who records everything keeps one thing back, for you. She writes it, where Hild carves hers.
- *Fills:* `Assets/_Project/Data/Prologue/Residents/Liv.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Runa

*Who:* "Tracker from the expedition into the Unquiet Forest." Tracker. Night Eyes, Wary. Friend Gunnar, rival Bjarne.

- **Trusted:** "You still leave a trail like a cart. I've stopped minding. It means I can always find you."
- **Sworn:** "There's something I owe you. Not silver. The truth. Soon, when I've the stomach for it."
- *Built from:* her rescue line ("You leave a trail like a cart"), The Man in Grey (paid in silver, "I want to give him back his
  silver"). The Sworn line leads into that quest without telling it.
- *Fills:* `Assets/_Project/Data/Prologue/Residents/Runa.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Tor

*Who:* "Carpenter from the expedition into the Unquiet Forest." Carpenter. Patient Hands, Early Riser. Friend Bjarne, rival Gunnar.

- **Trusted:** "Measure twice, have a cup, measure again. I've measured you. You'll do."
- **Sworn:** "A good joint takes the time it takes. Ours took a while. It'll hold now, whatever leans on it."
- *Built from:* both Patient Hands tells ("Measure twice. Then have a cup of something. Then measure again." and "A good joint takes
  the time it takes."), his scene with Hild about what leans. The careful man trusts slowly, then for good.
- *Fills:* `Assets/_Project/Data/Prologue/Residents/Tor.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Ingrid

*Who:* "The expedition's alchemist, and the first of the seven to come home. She knows more about the curse than she lets on."
Alchemist. Secretive, Kind. Friend Liv, rival Yrsa.

- **Trusted:** "I keep my own counsel. Always have. But I keep a draught back for you now, and I never decided to."
- **Sworn:** "'Another day,' I always say. I've run out of other days with you. Ask me some night what I'm brewing."
- *Built from:* the Secretive tell ("Ask me about the curse another day. Or don't."), What the Mist Takes (its question in talk is
  "What are you brewing, this late?"). The Sworn line leads into that quest without telling it.
- *Fills:* `Assets/_Project/Data/Settlement/Ingrid.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Asa

*Who:* "A farmer from a village that isn't there any more. She brought the seed, and little else." Farmer, Weaver, Stablehand.
Seed-Keeper, Early Riser. Friend Yrsa, rival Eirik.

- **Trusted:** "I brought the seed and little else. I'd share it with you. From me, that's no small thing."
- **Sworn:** "I walked home once, and my village wasn't at the end of the road. I've stopped looking. This is the end of the road."
- *Built from:* her description, her welcome line ("I walked home last spring and the road went somewhere else, and my village wasn't
  at the end of it"). She stops searching for home.
- *Fills:* `Assets/_Project/Data/Settlement/Asa.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

### Yrsa

*Who:* "She cooked for a jarl once, and tells you so. People came from three valleys for her stew." Cook, Fisher. Proud Cook,
Sharp-Tongued. Friend Asa, rival Ingrid.

- **Trusted:** "The jarl never once thanked me. You do, every time. It's unsettling. Don't stop."
- **Sworn:** "People came from three valleys for my stew. I'd cook it for one, if it were you. Now eat, before I take that back."
- *Built from:* her description, her first quest ("I cooked for a jarl once. He never thanked me either."), Sharp-Tongued. The jarl
  stays unnamed. The sharp tongue covers a soft word.
- *Fills:* `Assets/_Project/Data/Settlement/Yrsa.asset` › Memory Lines › new Rose In Rank entry › Lines 0 and 1.

## 4. Next: home scenes at Trusted and Sworn (plan only)

These are not written yet. Each is a short scene at home, 4 to 8 lines, with you there, at the person's own place. It opens after
their rank line has been said and is held for the next homecoming. Each pays one thing: a recipe, a decoration, or later an
heirloom. Never a stat. Drafts come to you before any voicing.

**Gunnar and Hild first.** They have no side quests and no quest of their own at Sworn.

| Person | Rank | Scene idea | Pay idea | Fact the data lacks |
|---|---|---|---|---|
| Gunnar | Trusted | At dusk he walks his round of the Haven's edge and, for once, lets you come. He shows you where the deer still cross. | A decoration for his lodge or house | None |
| Gunnar | Sworn | At the fire, in front of Sigrid, he says he won't go past the north stones alone again, and that it's your doing. This settles their old quarrel. | A recipe from his trade | Why he went to the woods alone (question 4) |
| Hild | Trusted | She hands you her level and has you set the last stone of a course. She says one good word about it, once. | A stone decoration | None |
| Hild | Sworn | By her hearth she shows you the mark from her Sworn line and tells you what she was walling in, or out, in the deep woods. | That hearthstone, as a decoration | What the wall was for (question 3) |

**Then the others**, one line each. Eirik, Ingrid and Runa already have a quest that opens at Sworn, so for them a Sworn scene is
just that quest's first talk at home.

| Person | Trusted scene | Sworn scene |
|---|---|---|
| Sigrid | At night she counts heads at the fire and counts you in, out loud. | She asks you to do the count the next time everyone comes home. |
| Bjarne | He lets you strike at his anvil, to the "Strike once for the iron" chant from his scene with Tor. | What he was making in the deep woods, the slow one-handed hammering Ingrid heard. *Fact the data lacks: what it was.* |
| Tor | At dawn, his best hour, he has you split wood beside him in silence. | He and Hild launch the boat he promised her in their scene ("A boat."), and you are the first aboard on the still water. *Needs a boat model.* |
| Liv | After dark at the Rune Stone she reads a line of the old stones to you, aloud. | She shows you that the line runs along the Brukam's road north. By now she knows who drew it, and wants to know why (Act III answers this). |
| Asa | At the sowing she sings the half of her mother's sowing song she remembers, and has you sow the first row. | The first loaf from the six seeds of old barley from home (her scene with Yrsa), shared with you and Yrsa. |
| Yrsa | She makes you taste the stew people came from three valleys for, and waits for your verdict. | She cooks for you alone after the kitchen closes and talks of the jarl's kitchen. The jarl stays unnamed. |
| Eirik | He takes you on his night watch at the Watch Post and shows you where the wall is weakest. | The Warden's Oath's first talk. |
| Ingrid | She teaches you one of her recipes "older than the Haven" (her Secretive tell). | What the Mist Takes' first talk. |
| Runa | She walks you along her marks that only show after dark. | The Man in Grey's first talk. |

Small personal asks at Sworn, built from existing deed and rumour pieces, come after the scenes, as your answer 19 says. For Gunnar
and Hild, that ask would be their own quest, which is what makes a person Oathbound (bond 12 plus their quest). So their heirlooms
wait until then.

## 5. Questions for you

1. **One line per rank: in the existing field, in rank order?** Lines 0 for Trusted and Lines 1 for Sworn in the Rose In Rank entry,
   with a small change so the rank picks the line, not `StableIndex`.
   *Recommended:* yes. No new field, Sigrid's line stays where it is, and the voice tool already finds it. The general lines keep their
   stable pick.
2. **Say the rank line whatever raised the bond?** Today a rank reached by a gift, an ask, a wish or a lesson says nothing personal,
   and a boss, a help-up or a failed raid on the same raid takes its place.
   *Recommended:* yes. A rank reached owes its line once, kept the way the picks are (a deed per rank). It is said at the next talk,
   before any raid memory. This matters most for people who seldom go along, like Hild and Yrsa.
3. **Hild's wall: what was she walling in, or out?** Her rescue quest says nobody knows. Her Sworn scene needs an answer.
   *Recommended:* stay close to what Bjarne and Tor saw, that the roots moved the roads in the night. She was walling one piece of
   ground to see whether stone could hold it still, and it held. This is a new fact, so it is yours to approve.
4. **Gunnar: why did he go to the woods alone?** The data says only "by choice, for longer than he will say".
   *Recommended:* keep it unsaid, even at Sworn. His scene is about choosing company, not explaining the past.
5. **Found again after the forest: say the rank lines again?** A person found again comes home a stranger and earns the ranks again
   (their picks aren't paid twice).
   *Recommended:* say each line once per person, like the picks. A stranger who doesn't remember their twenty years in the woods
   shouldn't talk about them.
6. **What the scenes pay.**
   *Recommended:* use recipes and decorations that already exist where one fits. Make new ones only where nothing fits, and send their
   names to you with the scene drafts.

### Your answers (2026-12-10)

The lines are approved for voicing. 1: Lines 0 (Trusted) and 1 (Sworn) in the existing Rose In Rank entry, the rank picks the line. 2: the rank line is said whatever raised the bond, once per rank, at the next talk. 3: Hild walled one piece of ground to see whether stone could hold it still, and it held. 4: Gunnar's reason stays unsaid. 5: each line once per person. 6: scenes pay with existing recipes and decorations where one fits; new ones are named to you with the scene drafts.

## Built: the code (2026-12-10, branch ans/rankup)

The lines themselves still have to be typed into the data (the Fills above). Until they are, everyone without their own line says a
general Rose In Rank line at each rank.

- **Owed.** A rank reached, whatever raised the bond, owes its line once, as a deed per rank (`rankline:Trusted`, `rankline:Sworn`:
  1 owed, 2 said) set in `PeopleBond.Grow`, beside the pick. A bond that jumps two ranks owes both.
- **Said.** At the next talk, after a found-again stranger's first line and before any memory coming back or the raid's memory
  (`ResidentNpc.Remembered`). One a talk, lowest rank first. The line is the person's Rose In Rank Lines at the rank's place in Bond
  Ranks (0 Trusted, 1 Sworn), else the general line with its stable pick (`CompanionBond.RankLineFor`).
- **A raid that crosses a rank** no longer spends the raid's memory on the rank: the line comes first, then what else the raid left
  (a hard fight, a close call), at the talk after.
- **Once a person.** The deed goes through the forest with them. Found again, they say no line they said before. A line still owed
  when the forest took them is said once they have climbed back to that rank.
- **Old saves** (on load, `PeopleBond.SettleRankLinesOnLoad`). A Rose In Rank memory waiting in an old save becomes the held rank's
  line, owed, and the memory goes, so a rise to Sworn before that talk says Trusted's line, then Sworn's, each once. Any other rank
  reached with no line deed counts as said (`PeopleBond.CountReachedRankLinesSaid`), so nobody suddenly owes lines for ranks reached
  long ago. Reached means held now, or its passion pick was owed once (`pick:<rank>`, kept through the forest), so someone lost, or
  found again and climbing back, doesn't say a line they said the old way. With Picks At Bond Ranks off there is no such evidence for
  a rank not held. To hear the lines on such a save: F1 › People › Rank lines again.
- **The old way** stays behind People Settings › Rank Line Each Rank (on): off, a rank line comes only after a raid that crossed it with
  nothing bigger, one stable pick.
