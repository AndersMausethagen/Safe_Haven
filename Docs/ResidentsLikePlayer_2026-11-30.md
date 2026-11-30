# Residents work like the player (2026-11-30)

The user: "the NPC should act a lot like the player when walking around, harvesting, building etc. No items should teleport, no shortcut
on work, same work should start same animations etc". And: "when an NPC harvests something, it should not go directly to the chest, but
NPC inventory. The NPC should then carry it to a chest or nearest available storage". On the economy question, the answer was "player-like,
retune".

The rule holds at home, where the player can see. Away from home, the abstract simulation stays (nobody's walks are seen).

## Built

| What | Before | Now | Where |
|---|---|---|---|
| Felling and quarrying gesture | The job's own gesture (a carpenter hammered at trees) | Chopping and Mining emotes, with the Chop and Mine sounds | WorkerSettings › Felling/Quarry Gesture, ResidentLife.WorkGestureNow |
| A felled tree | Fell for show and vanished, logs straight into the chests | Lies there; limbed and cut section by section; the player can work it too; logs come a share per step | RingTarget.FellToWork, FelledLog.WorkStep, RingWork.ShareOf |
| Logs and stone | Into the chests as the tree fell | Carried in their load, put in on reaching the chest; a change of plan takes the load to a chest first | ResidentLife load, CarryToChest, Trip.LoadToChest |
| Repairs | The portal mended everything at once | Ordered and paid, then hammered over time by builders or the player | Construction repair |
| Staffed stations | Ran at 0.6 through the night | Work only with hands at them, × Attended Scale 1.8 (a day's output kept); away as before | StationQueue.Speed, WorkerSettings |
| Breakfast | Everyone's food left the chests at dawn | Each resident walks to a chest after waking and eats in hand there | ResidentMeals.EatOne, Trip.ToBreakfast/Eating |
| Job looks | Cook with a dagger, scholar reading at the cauldron, warden talking, stablehand nothing | Cook bare-handed, scholar stirring, warden watching with a bow, stablehand tending | Job assets |
| Idle bench | Mimed the work all day | Stands by until there is work; no work sound | ResidentLife.BenchIdle |
| Watering | One load filled every plot in 30 m | One plot a load, the driest, walked to and poured | ResidentLife.DriestPlot |
| No chest within 120 m | Work went straight to and from the stores | Walk to the nearest chest anywhere | ResidentLife.ChestFor |
| Supplies at an unstaffed station | Back in the chests by themselves | Carried back by someone in free time | WorkerProduction.HasSuppliesToTakeBack, ResidentLife haul |

## Not yet (from the audit)

- **Essence and other resources:** outputs into storage and inputs from it, the altar purifying wherever the Alchemist is. Carry
  resources as items are carried; the alchemist works at the altar.
- **Build plans:** paid from the chests at once. Builders should carry the materials from a chest to the site.
- **Sowing and harvest:** the crop appears in the plot's output. A planting step, a crouch-and-pick harvest, and the farmer walking
  between plots.
- **Stablehand:** every stabled horse is tended at dawn. A walk to each stall with the tending gesture.
- **Watch post:** shoots by itself, and the warden's faster shots count from anywhere. The warden should stand at the post.
- **Thank-you gift:** appears in the chests. The giver should walk it there, or hand it over.
- **Fisher:** one held pose. Cast, wait and catch, as the player's fishing goes.
