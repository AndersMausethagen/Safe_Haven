using UnityEngine;

/// <summary>
/// The one step before the player is copied to go somewhere else (Docs/BugPatterns.md, ninth round: "settle before the copy"): a raid
/// launched, ended or turned back, a save, a friend's Haven entered or left. Whatever is still on its way into the bag gets there first,
/// or it lands in a bag already copied and is lost:
/// <list type="bullet">
/// <item>crafts by hand under way stop and give their materials back (HandCraftQueue), unless a save to disk keeps them going;</item>
/// <item>loot shown with nowhere to stay (LootPile: a place's find, an event's reward) goes into the bag, the stash or the ground;</item>
/// <item>the loot window closes, so no take after the copy moves an item out of a body and into a bag no longer kept.</item>
/// </list>
/// SharedStateTests holds every runtime script that copies a player for a handover to calling this.
/// </summary>
public static class PlayerHandover
{
    /// <summary>Settles <paramref name="player"/> before it is copied. <paramref name="keepCrafts"/>: a save to disk, whose crafts go on.</summary>
    public static void Settle(GameObject player, bool keepCrafts = false)
    {
        LootWindow.HandOverPiles();
        // A save to disk (keepCrafts) isn't a handover: a body being looted stays open through F5 or an autosave.
        if (!keepCrafts && LootWindow.Current != null)
        {
            LootWindow.Current.Close();
        }

        if (!keepCrafts && player != null && player.TryGetComponent(out HandCraftQueue crafts))
        {
            crafts.Stop();
        }
    }
}
