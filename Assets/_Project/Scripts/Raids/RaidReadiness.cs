using System.Collections.Generic;
using UnityEngine;

/// <summary>One thing to know before going through the portal: its kit icon, a short line, the words on hover, and whether it is worth
/// asking "go anyway?" about.</summary>
public readonly struct ReadinessNote
{
    public readonly string Icon;
    public readonly string Line;
    public readonly string Detail;
    public readonly bool Serious;

    public ReadinessNote(string icon, string line, string detail, bool serious)
    {
        Icon = icon;
        Line = line;
        Detail = detail;
        Serious = serious;
    }
}

/// <summary>
/// What a player would rather know before a raid than find out in it (the user, 2026-11-28: "a warning if the player is about to go on a
/// raid without food buffs, or with too low a gear score or no backpack, or with lots of items in the bag ... and if a breach is
/// triggered on coming back, show it in the raid window before going in"). One list for the planner's Ready page, its tab badge and
/// the "go anyway?" asked at Enter Raid. Reads only; the kit's own problems (no weapon, empty skill slots, nearly broken gear) come from
/// Loadouts.Check and are added here so the page shows everything in one place.
/// </summary>
public static class RaidReadiness
{
    /// <summary>Things in the bag that aren't kit (Pack for Raid's: the bar's, the tools, draughts...) from which the bag is "full of
    /// other things".</summary>
    public const int LooseStacksWarned = 4;

    /// <summary>Everything worth knowing before going on <paramref name="tier"/> now, serious things first.</summary>
    public static List<ReadinessNote> Check(GameObject player, RaidDifficulty tier, IHavenView here, List<string> kitProblems)
    {
        var notes = new List<ReadinessNote>();
        if (player == null)
        {
            return notes;
        }

        // Fed: any meal at work goes through the portal with the player (PlayerSnapshot).
        if (player.TryGetComponent(out PlayerBoons boons) && !HasMeal(boons))
        {
            notes.Add(new ReadinessNote("Wheat", "Not fed", "No meal is at work on you. A meal lasts half an hour or more and goes through " +
                "the portal with you: eat one from home below.", true));
        }

        if (tier != null)
        {
            int score = GearScore.Of(player);
            if (score < tier.minimumGearScore)
            {
                notes.Add(new ReadinessNote("Stats", $"Gear score {score}, tier {Tiers.ToRoman(tier.tier)} asks {tier.minimumGearScore}",
                    $"This tier's creatures are made for gear of about {tier.recommendedGearScore}. Better pieces, mended or upgraded, raise it.", true));
            }
            else if (score < tier.recommendedGearScore)
            {
                notes.Add(new ReadinessNote("Stats", $"Gear score {score}, tier {Tiers.ToRoman(tier.tier)} recommends {tier.recommendedGearScore}",
                    "Enough to go, though the fights will be hard.", false));
            }
        }

        PlayerEquipment equipment = player.GetComponent<PlayerEquipment>();
        ItemStack backpack = equipment != null ? equipment.Gear.Get(GearSlot.Backpack) : ItemStack.Empty;
        if (equipment != null && backpack.IsEmpty)
        {
            notes.Add(new ReadinessNote("Bags", "No backpack", "Without one the bag has only its own few slots for what you find.", true));
        }
        else if (!backpack.IsEmpty && backpack.Item.HasDurability && backpack.IsBroken)
        {
            notes.Add(new ReadinessNote("Bags", $"{backpack.Item.DisplayName} broken", "It holds what is in it, but takes nothing new until it " +
                "is mended at the Workshop.", true));
        }

        int loose = LooseStacks(player);
        if (loose >= LooseStacksWarned)
        {
            notes.Add(new ReadinessNote("Weight", $"{loose} things in the bag that aren't for the raid", "They take room from what you find and are " +
                "lost if you fall. The stash keeps them safe.", true));
        }

        if (here != null && here.Breach == BreachStatus.Pending)
        {
            notes.Add(new ReadinessNote("Skull", "A breach waits at home", "The ward is giving way: start the defence at the portal when you are " +
                "ready. Put off too long, it breaks by itself at a nightfall.", false));
        }
        else if (here != null && here.BreachIsNear)
        {
            notes.Add(new ReadinessNote("Skull", "A breach after this raid", "Come home from this one and the ward gives way: creatures will come " +
                "down the lanes to the portal and the buildings. Bring back what you need to defend.", true));
        }

        if (kitProblems != null)
        {
            foreach (string problem in kitProblems)
            {
                if (!string.IsNullOrEmpty(problem))
                {
                    bool unarmed = problem.StartsWith("no weapon");
                    notes.Add(new ReadinessNote(unarmed ? "Sword" : "Info", char.ToUpperInvariant(problem[0]) + problem.Substring(1), "Your kit page shows it.", unarmed));
                }
            }
        }

        notes.Sort((a, b) => b.Serious.CompareTo(a.Serious));
        return notes;
    }

    /// <summary>True when one of <paramref name="notes"/> is worth asking about at Enter Raid.</summary>
    public static bool AnySerious(IReadOnlyList<ReadinessNote> notes)
    {
        foreach (ReadinessNote note in notes)
        {
            if (note.Serious)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when a meal is at work on the player.</summary>
    public static bool HasMeal(PlayerBoons boons)
    {
        foreach (BoonRecord boon in boons.Capture())
        {
            if (boon.IsMeal)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Stacks in the bag that aren't kit for a raid (PackForRaid.IsKit) nor a raid rune: what would be lost or crowd the finds.</summary>
    public static int LooseStacks(GameObject player)
    {
        if (player == null || !player.TryGetComponent(out ItemInventory inventory))
        {
            return 0;
        }

        int loose = 0;
        ItemContainer bag = inventory.Container;
        for (int i = 0; i < bag.SlotCount; i++)
        {
            ItemStack stack = bag.GetSlot(i);
            // A Portal Spark is spent going through: for the raid as much as a draught.
            if (!stack.IsEmpty && !stack.Item.IsRaidModifier && !PackForRaid.IsKit(stack, inventory.Quick) && stack.Item != SettlementSettings.Current.PortalSpark)
            {
                loose++;
            }
        }

        return loose;
    }
}
