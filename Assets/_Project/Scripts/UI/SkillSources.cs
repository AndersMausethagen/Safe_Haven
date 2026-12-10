using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where a skill not yet known is learned, in a line for the skill book (UX pass 2026-11-28: unknown skills shown as silhouettes with
/// "Learn from: …", so an early book reads as a list of goals; Hades II, V Rising). Read from the content: a quest's reward, a lore
/// find that teaches it, a weapon technique learned by wielding, a starting skill; anything else is won from a great foe. A lore find the
/// Haven's land holds (HavenPlaceVerbs › Finds) names the land's place first, then the raids (Docs/GameplaySystemsAnalysis_2026-12-10.md
/// gap1-2, the user's answer 25): the place by name once it is seen or found, only its direction from the portal before that.
/// </summary>
public static class SkillSources
{
    private static Dictionary<SkillDefinition, string> lines;
    // The lore item that teaches each lore skill: its line is made when asked, as what the player has seen of the land changes.
    private static Dictionary<SkillDefinition, ItemDefinition> lore;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        lines = null;
        lore = null;
    }

    /// <summary>"Learn from: …" for a skill, as one line.</summary>
    public static string Of(SkillDefinition skill, PlayerSkillSettings settings)
    {
        if (skill == null)
        {
            return "";
        }

        if (lines == null)
        {
            lore = new Dictionary<SkillDefinition, ItemDefinition>();
            lines = Build(settings, lore);
        }

        if (lore.TryGetValue(skill, out ItemDefinition item))
        {
            return LoreLine(item, WorldAtlas.For(HavenVisit.HavenScene), HavenPlaceVerbs.Current, GameSession.Progress);
        }

        return lines.TryGetValue(skill, out string line) ? line : "Won from a great foe out in the wilds.";
    }

    /// <summary>
    /// Where a lore item is found, the land first: "Said to lie at the Windy Cairn, in Greyfell: read from the Fimbul Saga-Stave. Rare in the
    /// raids too." Before the place is seen or found only its direction from the portal is given; once its find is taken, or where the land
    /// holds none, only the raids are named.
    /// </summary>
    public static string LoreLine(ItemDefinition item, WorldAtlas atlas, HavenPlaceVerbs verbs, CharacterProgress progress)
    {
        if (item == null)
        {
            return "";
        }

        string raids = $"Read from {item.DisplayName}, a rare find in the raids.";
        if (!LandHolds(item, atlas, verbs, out WorldAtlas.Place place, out HavenPlaceVerbs.Find find)
            || (progress != null && progress.HasUsedStone(PlaceFind.KeyOf(place, find, 0))))
        {
            return raids;
        }

        JournalRecord journal = progress != null ? progress.Journal : null;
        bool known = journal != null && (journal.HasSeen(place.id) || journal.HasDiscovered(place.id));
        string region = atlas.RegionAt(new Vector3(place.at.x, 0f, place.at.y))?.name;
        string where = known
            ? $"Said to lie at {place.name}{(string.IsNullOrEmpty(region) ? "" : $", in {region}")}"
            : $"Said to lie out in the land, to the {HavenPlaceVerbs.Compass(Vector2.zero, place.at)} of the portal";
        return $"{where}: read from {item.DisplayName}. Rare in the raids too.";
    }

    // The place of the Haven's land where a lore item lies (a find taken once), if any.
    private static bool LandHolds(ItemDefinition item, WorldAtlas atlas, HavenPlaceVerbs verbs, out WorldAtlas.Place place, out HavenPlaceVerbs.Find find)
    {
        place = null;
        find = null;
        if (atlas == null || verbs == null)
        {
            return false;
        }

        foreach (HavenPlaceVerbs.Find left in verbs.Finds)
        {
            if (left == null || left.item != item || left.everyDays > 0)
            {
                continue;
            }

            foreach (WorldAtlas.Place named in atlas.Places)
            {
                if (named != null && named.id == left.placeId)
                {
                    place = named;
                    find = left;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Every skill the book can show (known or not): the content's skills, weapon arts left out (they come with the weapon in hand).</summary>
    public static List<SkillDefinition> All()
    {
        var all = new List<SkillDefinition>();
        ContentDatabase content = ContentDatabase.Current;
        if (content == null)
        {
            return all;
        }

        foreach (SkillDefinition skill in content.Skills)
        {
            if (skill != null && skill.Kind != SkillKind.Art && !all.Contains(skill))
            {
                all.Add(skill);
            }
        }

        return all;
    }

    private static Dictionary<SkillDefinition, string> Build(PlayerSkillSettings settings, Dictionary<SkillDefinition, ItemDefinition> loreItems)
    {
        var found = new Dictionary<SkillDefinition, string>();
        ContentDatabase content = ContentDatabase.Current;
        if (settings != null)
        {
            foreach (SkillDefinition skill in settings.StartingSkills)
            {
                if (skill != null)
                {
                    found[skill] = "Known from the start.";
                }
            }

            foreach (SkillDefinition skill in settings.WeaponTechniques)
            {
                if (skill != null && !found.ContainsKey(skill))
                {
                    found[skill] = $"Wield {WeaponFamilies.Names(skill.Weapons)} of copper or better, and it comes to you.";
                }
            }
        }

        if (content == null)
        {
            return found;
        }

        foreach (QuestDefinition quest in content.Quests)
        {
            if (quest == null)
            {
                continue;
            }

            foreach (SkillDefinition skill in quest.RewardSkills)
            {
                if (skill != null && !found.ContainsKey(skill))
                {
                    found[skill] = $"The reward of \"{quest.DisplayName}\".";
                }
            }
        }

        foreach (ItemDefinition item in content.Items)
        {
            if (item != null && item.TeachesSkill != null && !found.ContainsKey(item.TeachesSkill))
            {
                found[item.TeachesSkill] = $"Read from {item.DisplayName}, a rare find in the raids.";
                loreItems[item.TeachesSkill] = item;
            }
        }

        return found;
    }
}
