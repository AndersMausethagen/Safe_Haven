# Who does what: trades first, then shared work (2026-11-30)

The user: "There's still a lot of issues where I add tasks to do, and the NPCs just stand still and stare. ... having an NPC work as for
example a smithy. That should mean that that's what that NPC will prioritise, and as long as an NPC has a job covered, other NPCs
should not do that job. But there are a lot of jobs that all can do. Like building, repairing, farming."

## What other games do (short)

- **RimWorld, Going Medieval:** a priority grid per person and work type. Powerful, but a chore. This is the "too heavy" model the user
  ruled out.
- **Banished:** professions, and anyone with nothing to do works as a laborer until their own work returns. This is the core of the
  rule below.
- **Dwarf Fortress v50:** "specialised" dwarves do only their trade. "Everybody does this" details are shared.
- **Oxygen Not Included:** personal priority, then the errand's priority, then distance.
- **Against the Storm, Manor Lords, Songs of Syx:** slot systems. Their worst complaint is that nobody is left to build, which shared work
  avoids here.

## Why people stood idle before (code review)

1. A worker whose bench had nothing to do stood at it:
   - they never took marks or rings (those were the woodcutter's or mason's only);
   - they never watered (the Farmer's only);
   - they hauled only in the evening.
2. The woodcutter and mason are also the builders, and any scaffold came before their marks.
3. Two people with the same job were both sent to the nearest workplace of that kind, and the second one stood unworked.
4. A spot without walkable ground within 3 m set no path, so they counted as arrived where they stood.
5. An ordered scaffold they couldn't reach was dropped without a word.

## The rule now

1. **Needs and danger first.** Sleep, meals, shelter, festivals: as before.
2. **Orders from the Keeper's view.** As before: at once, whoever they are.
3. **Their own trade.** The bench's work and its fetching. Woodcutters and masons work their marks and rings. The Farmer works their plots.
   **A covered trade stays its holders'.** Nobody else uses a staffed bench.
4. **Shared work when free.** Free means their own trade has nothing for them right now, or they have no workplace. They help with:
   - **Scaffolds and ordered repairs.** As before: anyone free, helpers at half a builder's pace.
   - **Marked trees and rocks.** Only while more marks wait than the trade has free hands (`WorkRules.HelperTakesMark`). A woodcutter
     at a scaffold or a tree isn't free.
   - **Rings.** Only when nobody of the trade is free to work them (`WorkRules.HelperWorksRing`).
   - **A dry plot no Farmer tends.** Out of every free Farmer's reach, and nobody fetching for it already.
   - **Hauling.** Finished work from benches nobody staffs to the chests, now also in working hours, not only in the evening.
5. **Back to their trade** as soon as it has work again (GoToNextTree and BenchHasWork, as before).
6. **Outings** only from an idle bench.

Fixes alongside:
- One worker per workplace while there are enough workplaces (`HavenHomes.Settle`).
- Walkable ground looked for up to 8 m out, and the old path dropped when there is none.
- A message when an order is left because there's no way to the scaffold.

## Not built (ask first)

These were in the research but add controls:
- per-person "also helps with" toggles;
- a "Now" priority above High;
- claim lines in an overlay.
