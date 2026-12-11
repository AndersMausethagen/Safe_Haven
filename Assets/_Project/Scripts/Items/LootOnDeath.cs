using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// What a monster leaves its killer: items rolled from its loot table, given straight to the killer's bag, resources
/// (hides, Cursed Essence) given to their resource bars, and recipes it teaches (a boss unlocking iron smithing). Only a
/// killer with an inventory (the player) collects anything; what falls to someone on the player's side who carries no bag
/// (a companion, a spike trap, a watch post's archer) is the player's haul (<see cref="TakerOf"/>). Whatever doesn't fit is
/// reported rather than silently lost.
/// <para>
/// A creature's loot waits on its body (BodyLootSettings, 2026-11-24): the same roll, left in LootableRemains for the player to loot,
/// whoever on the player's side struck the last blow; a relic or inscription it holds is found on opening it. What breaks (a crate, a
/// pot) still hands its loot over at once, and a boss's recipes are learned at once.
/// </para>
/// <para>
/// The loot comes from its Loot Table asset (the creature's own, shared with its MonsterDefinition) when one is set. In a raid the
/// rows of the raid's tier drop, scaled by the tier's Loot (not the hour's or the modifiers': the night already doubles essence in
/// Reaped, 2026-11-17 review), Fixed Amount rows not at all; at home (where the Haven's portal
/// stands) a creature leaves no Cursed Essence and none of the raid-only parts (GDD §13.5: only raids give them).
/// </para>
/// </summary>
[RequireComponent(typeof(Damageable))]
[OnAFriendsCopy(CopyRule.Same, "personal loot: each game rolls its own")]
public sealed class LootOnDeath : MonoBehaviour
{
    [Tooltip("What it drops (Data/Loot). Empty: the inline Drops list below.")]
    [SerializeField] private LootTable table;
    [SerializeField] private ItemDropTable drops = new ItemDropTable();
    [Tooltip("Recipes the killer learns, for bosses that unlock new crafting.")]
    [SerializeField] private List<RecipeDefinition> unlocksRecipes = new List<RecipeDefinition>();
    [Tooltip("Chance it leaves a relic (RelicSettings), in a raid only: for what stands at the end of the map.")]
    [SerializeField, Range(0f, 1f)] private float relicChance;
    [Tooltip("A great creature's own enchantments (Source Boss), in a raid only: while the killer doesn't know one, it always leaves " +
             "an inscription of one; after that, at Essence Settings › Boss Repeat Chance (Docs/EnchantingResearch.md #3).")]
    [SerializeField] private List<EnchantmentDefinition> inscriptions = new List<EnchantmentDefinition>();

    private Damageable damageable;

    public ItemDropTable Drops => table != null ? table.Drops : drops;
    public LootTable Table => table;

    /// <summary>
    /// This creature leaves no Cursed Essence: what is killed outside a raid (home's night prowlers) doesn't pay in what only
    /// raids should give (GDD §13.5).
    /// </summary>
    public bool WithholdsEssence { get; set; }

    /// <summary>Killed at home: in the Haven, not in a raid. What only raids give stays on the body.</summary>
    public static bool KilledAtHome => Place.InAHaven;
    public IReadOnlyList<RecipeDefinition> UnlocksRecipes => unlocksRecipes;
    public IReadOnlyList<EnchantmentDefinition> Inscriptions => inscriptions;

    private void Awake()
    {
        damageable = GetComponent<Damageable>();
    }

    private void OnEnable()
    {
        damageable.Died += OnDied;
    }

    private void OnDisable()
    {
        damageable.Died -= OnDied;
    }

    private void OnValidate()
    {
        drops.Validate();
    }

    /// <summary>
    /// Who collects what <paramref name="killer"/> brought down: the killer, or the player when the killer fights on their
    /// side and has no bag of its own. Before this a companion's finishing blow lost the player the whole drop.
    /// </summary>
    public static Combatant TakerOf(Combatant killer, Combatant player)
    {
        if (killer == null || player == null || !killer.Faction.IsPlayerSide() || killer.GetComponentInParent<ItemInventory>() != null)
        {
            return killer;
        }

        return player;
    }

    /// <summary>Whether a death leaves its loot on the body (BodyLootSettings): bodies on, a creature (not a crate or a pot), struck down
    /// by the player's side near the player (<paramref name="nearPlayer"/>: a trap or a companion far off hands it over as before), and a
    /// player here to loot it.</summary>
    public static bool LeavesOnBody(bool fromBodies, bool creature, Combatant taker, bool playerHere, bool nearPlayer = true) =>
        fromBodies && creature && taker != null && taker.Faction.IsPlayerSide() && playerHere && nearPlayer;

    /// <summary>Whether the last blow came from the player or from close by them (BodyLootSettings › Hand Over Beyond).</summary>
    public static bool StruckNearPlayer(Combatant striker)
    {
        Player player = Player.Current;
        if (striker == null || player == null)
        {
            return false;
        }

        if (striker.gameObject == player.gameObject)
        {
            return true;
        }

        float beyond = BodyLootSettings.Current.HandOverBeyond;
        return (striker.transform.position - player.transform.position).sqrMagnitude <= beyond * beyond;
    }

    /// <summary><see cref="TakerOf(Combatant, Combatant)"/> for the player in this scene.</summary>
    public static Combatant TakerOf(Combatant killer) => TakerOf(killer, Player.Current != null ? Player.Current.Combatant : null);

    private void OnDied(Damageable victim, DamageInfo killingBlow)
    {
        Combatant killer = victim.KillerOf(killingBlow);
        Combatant taker = TakerOf(killer);
        if (taker == null)
        {
            return;
        }

        if (GameSession.ActiveRaid != null && GameSession.ActiveRaid.BossLootWithheld && GetComponentInParent<BossEncounter>() != null)
        {
            GameMessages.Post("You fought it too lately: the spoils are your friends' this time.", MessageKind.Info);
            return;
        }

        RaidDirector here = RaidDirector.Current;
        int tier = here != null ? here.Session.Tier : 0;
        float multiplier = here != null && here.Session.Difficulty != null ? here.Session.Difficulty.loot : 1f;
        bool atHome = KilledAtHome;
        if (LeavesOnBody(BodyLootSettings.Current.LootFromBodies, TryGetComponent(out MonsterAI creature), taker, Player.Current != null,
                StruckNearPlayer(killer)))
        {
            LeaveOnBody(creature, taker, tier, multiplier, atHome);
            LearnRecipes(taker);
            return;
        }

        // What the bag and bars can't take goes to the stash at home, else onto the ground at the taker's feet (LootGrant.GiveFound): a
        // crate broken with a full bag lost it before, as gathering did (items-4).
        var overflow = new LootGrant.Overflow();
        var inventory = taker.GetComponentInParent<ItemInventory>();
        if (inventory != null)
        {
            // The raid stage's bonus (RaidStage › Loot Bonus) on what creatures carry too; their essence has it in Reaped.
            List<ItemAmount> items = Drops.Roll(tier, multiplier * RaidDirector.StageLootNow);
            if (GameSession.ActiveRaid != null)
            {
                items.RemoveAll(drop => !GameSession.ActiveRaid.Allows(drop.Item));
            }

            if (atHome)
            {
                items.RemoveAll(drop => drop.Item.RaidOnly);
            }

            LeaveOutKnownPlans(items);
            AddExtras(items);
            LootGrant.GiveFound(inventory, items, overflow);
        }

        if (taker.GetComponentInParent<ResourceInventory>() != null)
        {
            List<ResourceAmount> rolled = Drops.RollResources(tier, multiplier);
            if (WithholdsEssence || atHome)
            {
                rolled.RemoveAll(entry => entry.Resource == SettlementSettings.Current.CursedEssence);
            }

            LootGrant.GiveFoundResources(taker.gameObject, Reaped(rolled, taker), overflow);
        }

        overflow.Report(inventory != null ? inventory.gameObject : taker.gameObject);

        RaidDirector raid = RaidDirector.Current;
        if (raid != null && relicChance > 0f && inventory != null && Random.value < relicChance)
        {
            RelicSettings.Grant(inventory.gameObject, new System.Random(Random.Range(0, int.MaxValue)), raid.Session.Tier);
        }

        if (raid != null && inscriptions.Count > 0 && inventory != null)
        {
            var random = new System.Random(Random.Range(0, int.MaxValue));
            EnchantmentDefinition own = global::Inscriptions.Pick(inscriptions, inventory.gameObject, random, copies: false);
            if (own == null && Random.value < EssenceSettings.Current.BossRepeatChance)
            {
                own = inscriptions[random.Next(inscriptions.Count)];
            }

            if (own != null)
            {
                global::Inscriptions.Grant(inventory.gameObject, own, name);
            }

            // A great creature's lore: sure the first time (none found yet), then now and then (SkillLore).
            SkillLore.Roll(inventory.gameObject, LoreChance(inventory.gameObject), name);
        }

        LearnRecipes(taker);
    }

    /// <summary>
    /// Plans the player already knows all of don't drop: a known plan teaches nothing (the user, 2026-11-29: the Heartroot "should drop
    /// the blueprint for it, if we dont already know it"). The local player's knowledge, as the body is looted by them.
    /// </summary>
    public static void LeaveOutKnownPlans(List<ItemAmount> items)
    {
        PlayerCrafting knows = Player.Current != null ? Player.Current.GetComponent<PlayerCrafting>() : null;
        if (knows != null)
        {
            items.RemoveAll(drop => drop.Item != null && drop.Item.IsBlueprint && knows.KnowsAll(drop.Item));
        }
    }

    // What else the creature carries (IKillLootExtra: a land creature's Trace), rolled once as the kill is settled.
    private void AddExtras(List<ItemAmount> items)
    {
        foreach (IKillLootExtra extra in GetComponents<IKillLootExtra>())
        {
            extra.AddTo(items);
        }
    }

    private void LearnRecipes(Combatant taker)
    {
        var crafting = taker.GetComponentInParent<PlayerCrafting>();
        if (crafting == null && Player.Current != null && taker.Faction.IsPlayerSide())
        {
            crafting = Player.Current.GetComponent<PlayerCrafting>();
        }

        if (crafting != null && unlocksRecipes.Count > 0)
        {
            crafting.Unlock(unlocksRecipes);
        }
    }

    // The roll the bag used to get, the same rules (the raid's tier and loot, what the raid allows, raid-only parts and essence kept from
    // home), left on the body for the local player to loot.
    private void LeaveOnBody(MonsterAI creature, Combatant taker, int tier, float multiplier, bool atHome)
    {
        List<ItemAmount> items = Drops.Roll(tier, multiplier * RaidDirector.StageLootNow);
        if (GameSession.ActiveRaid != null)
        {
            items.RemoveAll(drop => !GameSession.ActiveRaid.Allows(drop.Item));
        }

        if (atHome)
        {
            items.RemoveAll(drop => drop.Item.RaidOnly);
        }

        LeaveOutKnownPlans(items);
        AddExtras(items);
        List<ResourceAmount> rolled = Drops.RollResources(tier, multiplier);
        if (WithholdsEssence || atHome)
        {
            rolled.RemoveAll(entry => entry.Resource == SettlementSettings.Current.CursedEssence);
        }

        // Essence Find is the looter's: the player's own gear, whoever struck the last blow.
        Combatant looter = Player.Current.Combatant != null ? Player.Current.Combatant : taker;
        IReadOnlyList<ResourceAmount> reaped = Reaped(rolled, looter);

        RaidDirector raid = RaidDirector.Current;
        bool relic = raid != null && relicChance > 0f && Random.value < relicChance;
        EnchantmentDefinition inscription = null;
        if (raid != null && inscriptions.Count > 0)
        {
            var random = new System.Random(Random.Range(0, int.MaxValue));
            inscription = global::Inscriptions.Pick(inscriptions, Player.Current.gameObject, random, copies: false);
            if (inscription == null && Random.value < EssenceSettings.Current.BossRepeatChance)
            {
                inscription = inscriptions[random.Next(inscriptions.Count)];
            }
        }

        string title = creature.Definition != null ? creature.Definition.DisplayName : name;
        // A great creature's lore lies on its body with the rest: sure the first time, then now and then (SkillLore).
        if (raid != null && inscriptions.Count > 0 && Random.value < LoreChance(Player.Current.gameObject))
        {
            ItemDefinition lore = SkillLore.Pick(Player.Current.gameObject, new System.Random(Random.Range(0, int.MaxValue)));
            if (lore != null)
            {
                items.Add(new ItemAmount(lore, 1));
                SkillLore.NoteFound(lore, "on " + title);
            }
        }

        Skin(items, creature.transform.position);
        LootableRemains.Leave(damageable, title, items, reaped, relic, raid != null ? raid.Session.Tier : 0, inscription);
    }

    // A companion's knack (Gunnar's: Skinning): one more of each of its items the body gives, at its chance.
    private const float SkinReach = 15f;

    private static void Skin(List<ItemAmount> items, Vector3 body)
    {
        CompanionKnack knack = CompanionKnacks.WorkingNear(KnackKind.Skinning, Player.Current, body, SkinReach);
        if (knack == null || knack.items.Count == 0)
        {
            return;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Item != null && knack.items.Contains(items[i].Item) && Random.value < knack.amount)
            {
                items[i] = new ItemAmount(items[i].Item, items[i].Amount + 1);
                CompanionKnacks.Credit(KnackKind.Skinning, Player.Current, 1f);
                GameMessages.Post($"{knack.name}: one more {items[i].Item.DisplayName} on the body", MessageKind.Info);
            }
        }
    }

    // The great creatures (those with inscriptions of their own) carry lore: the first one for sure while none has been found.
    private static float LoreChance(GameObject player) => SkillLore.AnyFound(player) ? SkillLoreSettings.Current.GreatCreatureChance : 1f;

    private static IReadOnlyList<ResourceAmount> Reaped(IReadOnlyList<ResourceAmount> rolled, Combatant killer)
    {
        // The night's share and Essence Find on gear multiply: both are "more of what fell".
        float find = (1f + killer.Stats.Get(StatType.EssenceFind)) * NightSettings.Current.EssenceAt(NightSettings.Darkness) * RaidDirector.StageLootNow - 1f;
        ResourceDefinition cursed = SettlementSettings.Current.CursedEssence;
        if (find <= 0f || cursed == null)
        {
            return rolled;
        }

        var reaped = new List<ResourceAmount>(rolled.Count);
        foreach (ResourceAmount entry in rolled)
        {
            reaped.Add(entry.Resource == cursed ? new ResourceAmount(cursed, GearPower.Reaped(entry.Amount, find, Random.value)) : entry);
        }

        return reaped;
    }
}
