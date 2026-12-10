using UnityEngine;

/// <summary>
/// A rescued person takes up their own trade by themselves when they come home (Docs/DeepDive2_FirstTwoHours_2026-12-10.md §7.2, the
/// user's answer 2 of 2026-12-10): the first of their jobs (ResidentDefinition › Jobs, the one suggested), once, as their quest line
/// starts at home: in their first conversation there, as the quest that brought them home is handed in (ResidentQuests.HandInRescue), or at
/// the rescue itself when no such quest waits (RescuableTraveler). Only when nobody holds that trade and they have no work yet, and only
/// once its workplace may be learned (SettlementState.JobsOpenTo). The first to come home (Ingrid) waits to be given hers, so the player
/// learns where work is given (her The Alchemist asks it); from whom on is Settlement Settings › Own Trade On Arrival From (0: nobody, the
/// player gives all work as before). A quest step "Give Tor the Carpenter's work" counts it at once: every such step counts a job already
/// held (Count Already Owned, QuestObjective.HasJob), and the job given raises the same deed as one given by hand (ResidentNpc.LearnFromJob).
/// The player can change it afterwards, as any work. One's own Haven only (GameSession.Home), also when the rescue was on a friend's raid.
/// </summary>
public static class ArrivalTrade
{
    /// <summary>
    /// The trade <paramref name="resident"/> takes up on coming home to <paramref name="home"/>, or null: the first of their jobs, when they
    /// live there with no work, they are at least the <paramref name="fromPerson"/>th to have come home (the living and the lost; 0: nobody
    /// takes one), nobody else holds it and it is open to them (its workplace may be learned).
    /// </summary>
    public static JobDefinition TradeFor(SettlementState home, ResidentDefinition resident, int fromPerson)
    {
        ResidentRecord record = home != null && resident != null ? home.Find(resident) : null;
        JobDefinition own = resident != null && resident.Jobs != null && resident.Jobs.Length > 0 ? resident.Jobs[0] : null;
        if (record == null || own == null || record.Job != null || fromPerson <= 0 || home.Residents.Count + home.Fallen.Count < fromPerson)
        {
            return null;
        }

        foreach (ResidentRecord other in home.Residents)
        {
            if (other != record && other.Job == own)
            {
                return null;
            }
        }

        return home.JobsOpenTo(resident).Contains(own) ? own : null;
    }

    /// <summary>
    /// <paramref name="resident"/>, just home in the player's own Haven, takes up their own trade if <see cref="TradeFor"/> gives one, says so
    /// in one line, and the player learns from it as from work given by hand. Not while the quest that brought them home waits to be handed
    /// in to them: their line, and their work with it, start in that conversation. Returns the trade taken, or null.
    /// </summary>
    public static JobDefinition TakeUp(ResidentDefinition resident, GameObject user)
    {
        if (resident == null || ResidentQuests.RescueToHandIn(resident) != null)
        {
            return null;
        }

        SettlementState home = GameSession.Home;
        SettlementSettings settings = SettlementSettings.Current;
        JobDefinition job = TradeFor(home, resident, settings.OwnTradeOnArrivalFrom);
        if (job == null)
        {
            return null;
        }

        home.AssignJob(resident, job);
        GameMessages.Post(settings.OwnTradeLineFor(resident, job), MessageKind.Gain);
        ResidentNpc.LearnFromJob(resident, job, user);
        return job;
    }
}
