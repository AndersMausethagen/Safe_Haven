using System.Text;
using UnityEngine;

/// <summary>
/// An eye for a horse (Docs/TamingResearch_2026-12-05.md §4): watching a wild horse a moment reads it, more the better the player's
/// Horsemanship. At any level its nature and sex (and whether it leads its herd); from HorseSettings › Read Best At its best number as
/// stars; from Read All At all four. Plain rules, tested; HorseHud shows the words over the horse.
/// </summary>
public static class HorseReading
{
    public const int MostStars = 5;

    /// <summary>1 to 5 stars: where <paramref name="value"/> lies in its kind's <paramref name="range"/> (a bred horse past the top is 5).</summary>
    public static int Stars(float value, Vector2 range)
    {
        float low = Mathf.Min(range.x, range.y), high = Mathf.Max(range.x, range.y);
        float share = high - low > 0.0001f ? Mathf.Clamp01((value - low) / (high - low)) : 1f;
        return 1 + Mathf.RoundToInt(share * (MostStars - 1));
    }

    public static string StarText(int stars) => new string('★', Mathf.Clamp(stars, 0, MostStars)) + new string('☆', MostStars - Mathf.Clamp(stars, 0, MostStars));

    /// <summary>The four numbers a horse rolls, with their names and kit icons, as stars against its kind.</summary>
    public static (string name, string icon, int stars)[] Numbers(HorseStats stats, HorseDefinition kind) => new[]
    {
        ("Speed", "Bolt", Stars(stats.gallopSpeed, kind.GallopSpeed)),
        ("Stamina", "Hourglass", Stars(stats.maxStamina, kind.Stamina)),
        ("Health", "Heart", Stars(stats.maxHealth, kind.Health)),
        ("Carry", "Weight", Stars(stats.carryWeight, kind.CarryWeight)),
    };

    /// <summary>What a player at Horsemanship <paramref name="level"/> reads of a wild horse. With <paramref name="icons"/>, as the HUD
    /// shows it: each number its kit icon and gold stars, no words (HearthKit.InlineIcon).</summary>
    public static string Read(HorseStats stats, HorseDefinition kind, bool leadsHerd, int level, HorseSettings settings, bool icons = false)
    {
        var text = new StringBuilder();
        if (icons && leadsHerd)
        {
            text.Append(HearthKit.InlineIcon("Star")).Append(' ');
        }

        text.Append(stats.temperament).Append(' ').Append(leadsHerd ? "lead stallion" : stats.SexName);
        if (kind == null || level < settings.ReadBestAt)
        {
            return text.ToString();
        }

        (string name, string icon, int stars)[] numbers = Numbers(stats, kind);
        string Label((string name, string icon, int stars) number) => icons ? HearthKit.InlineIcon(number.icon) : number.name;
        string Shown(int stars) => icons ? $"<color={UIStyle.Hex(UIStyle.Current.Accent)}>{StarText(stars)}</color>" : StarText(stars);
        if (level < settings.ReadAllAt)
        {
            (string name, string icon, int stars) best = numbers[0];
            foreach ((string name, string icon, int stars) number in numbers)
            {
                if (number.stars > best.stars)
                {
                    best = number;
                }
            }

            text.Append(" · ").Append(Label(best)).Append(' ').Append(Shown(best.stars));
            return text.ToString();
        }

        text.Append('\n');
        for (int i = 0; i < numbers.Length; i++)
        {
            text.Append(i > 0 ? "  " : "").Append(Label(numbers[i])).Append(' ').Append(Shown(numbers[i].stars));
        }

        return text.ToString();
    }

    /// <summary>The player's Horsemanship level (0 with no game).</summary>
    public static int PlayerLevel()
    {
        LevelingSettings leveling = LevelingSettings.Current;
        ProficiencyDefinition skill = leveling != null ? leveling.SkillTrainedBy(ProficiencyTraining.Horsemanship) : null;
        return skill != null && GameSession.Progress != null ? GameSession.Progress.LevelOf(skill, leveling) : 0;
    }

    /// <summary>The wild horse nearest where the player points (the cursor in the top-down camera, the crosshair in the action one),
    /// within reach of them and the cone round the pointing ray; null with none.</summary>
    public static Horse LookedAt(Camera view, Vector3 from, HorseSettings settings)
    {
        if (view == null || !CameraPointer.TryGetRay(view, out Ray ray))
        {
            return null;
        }

        Horse best = null;
        float bestAngle = settings.ReadCone;
        foreach (Horse horse in Horse.All)
        {
            if (horse == null || !horse.IsWild || !horse.IsAlive)
            {
                continue;
            }

            Vector3 body = horse.transform.position + Vector3.up * 1.2f;
            if ((body - from).sqrMagnitude > settings.ReadReach * settings.ReadReach)
            {
                continue;
            }

            float angle = Vector3.Angle(ray.direction, body - ray.origin);
            if (angle < bestAngle)
            {
                bestAngle = angle;
                best = horse;
            }
        }

        return best;
    }
}
