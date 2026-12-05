using UnityEngine;

/// <summary>
/// The raven's rules as plain C#, tested (Docs/TamingResearch_2026-12-05.md §5.1): it is courted with a share left at a kill, once an
/// outing, until Gifts To Tame; tamed, each flight makes it fonder, and its bond opens what it does: Keen Eye (caches under it glint),
/// Watch (it calls when something comes at the player from behind), Dive (sent at a creature, it stuns it for a backstab).
/// </summary>
public static class RavenRules
{
    public const float MostBond = 100f;

    /// <summary>The outing a share counts for: each raid, or each day at home, takes one.</summary>
    public static string OutingKey(bool onRaid, int raidsEver, float today) => onRaid ? "raid:" + raidsEver : "day:" + Mathf.FloorToInt(today);

    /// <summary>True when it will take a share now: not yet the player's, and none taken this outing.</summary>
    public static bool TakesAShare(RavenRecord raven, string outing) => raven != null && !raven.tamed && raven.lastGiftOuting != outing;

    /// <summary>A share left for it: counted, and true when that was the share that made it the player's.</summary>
    public static bool Give(RavenRecord raven, string outing, BeastSettings settings)
    {
        if (!TakesAShare(raven, outing))
        {
            return false;
        }

        raven.gifts++;
        raven.lastGiftOuting = outing;
        if (raven.gifts < settings.GiftsToTame)
        {
            return false;
        }

        raven.tamed = true;
        raven.bond = Mathf.Max(raven.bond, settings.BondWhenTamed);
        if (string.IsNullOrWhiteSpace(raven.name))
        {
            raven.name = settings.RavenName;
        }

        return true;
    }

    /// <summary>A flight flown: it is fonder.</summary>
    public static void Flown(RavenRecord raven, BeastSettings settings)
    {
        raven.flights++;
        raven.bond = Mathf.Clamp(raven.bond + settings.BondPerFlight, 0f, MostBond);
    }

    /// <summary>How wide round its spot the raven sees: Reveal Radius, Ring Reveal Scale times that while the player wears the Raven-eye
    /// Ring.</summary>
    public static float RevealRadius(BeastSettings settings, bool wearsRing) => settings.RevealRadius * (wearsRing ? settings.RingRevealScale : 1f);

    /// <summary>How long it rests after a flight: Cooldown, Ring Cooldown Scale times that with the Raven-eye Ring worn.</summary>
    public static float Cooldown(BeastSettings settings, bool wearsRing) => settings.Cooldown * (wearsRing ? settings.RingCooldownScale : 1f);

    /// <summary>True while <paramref name="player"/> wears <paramref name="ring"/> on a finger.</summary>
    public static bool Wears(Player player, ItemDefinition ring)
    {
        if (player == null || ring == null || player.Equipment == null)
        {
            return false;
        }

        GearSet gear = player.Equipment.Gear;
        return gear.Get(GearSlot.Finger1).Item == ring || gear.Get(GearSlot.Finger2).Item == ring;
    }

    public static bool HasKeenEye(float bond, BeastSettings settings) => bond >= settings.KeenEyeBond;
    public static bool Watches(float bond, BeastSettings settings) => bond >= settings.WatchBond;
    public static bool Dives(float bond, BeastSettings settings) => bond >= settings.DiveBond;

    /// <summary>Where a flight goes: the pointed spot, brought in to Raven Reach from the player (on the ground, x and z only).</summary>
    public static Vector3 Target(Vector3 player, Vector3 pointed, float reach)
    {
        Vector3 offset = pointed - player;
        offset.y = 0f;
        if (offset.magnitude > reach)
        {
            offset = offset.normalized * reach;
        }

        return new Vector3(player.x + offset.x, pointed.y, player.z + offset.z);
    }

    /// <summary>
    /// The camera sits close over the player, so the cursor only reaches some 30-40 m: a spot pointed nearer than
    /// <paramref name="nearPoint"/> sends it on along that line to its full <paramref name="reach"/> (review 2026-12-05). Farther, as pointed.
    /// </summary>
    public static Vector3 FlyOn(Vector3 player, Vector3 pointed, float nearPoint, float reach)
    {
        Vector3 offset = pointed - player;
        offset.y = 0f;
        if (offset.magnitude >= nearPoint || offset.sqrMagnitude < 0.01f)
        {
            return pointed;
        }

        Vector3 far = player + offset.normalized * reach;
        return new Vector3(far.x, pointed.y, far.z);
    }

    /// <summary>True when a creature at <paramref name="offset"/> from the player is behind them as the camera looks: Watch calls it.</summary>
    public static bool IsBehind(Vector3 offset, Vector3 viewForward, float angle)
    {
        offset.y = 0f;
        viewForward.y = 0f;
        return offset.sqrMagnitude > 0.01f && viewForward.sqrMagnitude > 0.01f && Vector3.Angle(viewForward, offset) >= angle;
    }
}
