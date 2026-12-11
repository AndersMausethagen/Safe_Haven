using System.Collections.Generic;

/// <summary>
/// Something on a creature that adds to what its kill leaves (LootOnDeath asks every one as the kill is settled, on the body or into the
/// bag): a land creature's Trace (TraceDrop). Rolled once a kill, and only when there is someone to take the loot.
/// </summary>
public interface IKillLootExtra
{
    /// <summary>Adds what it gives to the kill's items.</summary>
    void AddTo(List<ItemAmount> items);
}
