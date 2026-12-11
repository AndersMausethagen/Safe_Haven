using UnityEngine;

/// <summary>
/// A rescued person takes up their own trade by themselves when they come home (Docs/DeepDive2_FirstTwoHours_2026-12-10.md §7.2, the
/// user's answer 2 of 2026-12-10): the first of their jobs (ResidentDefinition › Jobs, the one suggested), once, as their quest line
/// starts at home: in their first conversation there, as the quest that brought them home is handed in (ResidentQuests.HandInRescue), or at
/// the rescue itself when no such quest waits (RescuableTraveler). Only when nobody holds that trade and they have no work yet, and only
/// once its workplace may be learned (SettlementState.JobsOpenTo). Ingrid waits to be given hers, so the player learns where work is given
/// (her The Alchemist asks it): Settlement Settings › Given Work By Hand names who, by who they are and not by how many came home before
/// them, since in co-op a friend's raid can bring anyone home first. Own Trade On Arrival off: the player gives all work, as before.
/// A quest step "Give Tor the Carpenter's work" counts it at once: every such step counts a job already held (Count Already Owned,
/// QuestObjective.HasJob), and the job given raises the same deed as one given by hand (ResidentNpc.LearnFromJob). What the work teaches
/// (its recipes) comes with it, and again on every arrival home (ResidentNpc.TeachEveryoneHome: a held job teaches its recipes), since a
/// rescue at a raid's end is settled after the player's state was taken home. The player can change it afterwards, as any work.
/// One's own Haven only (GameSession.Home), also when the rescue was on a friend's raid.
/// </summary>
public static class ArrivalTrade
{
    /// <summary>
    /// The trade <paramref name="resident"/> takes up on coming home to <paramref name="home"/>, or null: the first of their jobs, when
    /// <paramref name="takesOwnTrade"/> (SettlementSettings.TakesOwnTradeOnArrival), they live there with no work, nobody else holds it and
    /// it is open to them (its workplace may be learned). How many came home before them does not matter.
    /// </summary>
    public static JobDefinition TradeFor(SettlementState home, ResidentDefinition resident, bool takesOwnTrade)
    {
        ResidentRecord record = home != null && resident != null ? home.Find(resident) : null;
        JobDefinition own = resident != null && resident.Jobs != null && resident.Jobs.Length > 0 ? resident.Jobs[0] : null;
        if (!takesOwnTrade || record == null || own == null || record.Job != null)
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
        JobDefinition job = TradeFor(home, resident, settings.TakesOwnTradeOnArrival(resident));
        if (job == null)
        {
            return null;
        }

        home.AssignJob(resident, job);
        GameMessages.Post(settings.OwnTradeLineFor(resident, job), MessageKind.Gain);
        if (HavenVisit.IsVisiting)
        {
            // Rescued on a friend's raid: the person and their work are this player's own, and so is what it teaches, so it is taught now
            // (LearnFromJob keeps out of a friend's Haven, where work given is the host's). The quests counting it count the job held on
            // coming home (QuestManager.RecountOwned).
            PlayerCrafting crafting = user != null ? user.GetComponent<PlayerCrafting>() : null;
            if (crafting != null)
            {
                crafting.Unlock(job.TeachesRecipes);
            }
        }
        else
        {
            ResidentNpc.LearnFromJob(resident, job, user);
        }

        return job;
    }
}
