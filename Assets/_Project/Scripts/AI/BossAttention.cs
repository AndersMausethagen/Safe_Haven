using System.Collections.Generic;

/// <summary>
/// Who a boss turns to in co-op (combat review 2026-12-03, B9): every few seconds, the one who hurt it most lately, so its blows spread
/// over the party instead of staying on whoever it chose first (in co-op only health was added, while the attack turns were each
/// player's: a party of four faced a boss whose whole attention stayed on one). Plain C#, owned by BossEncounter, which feeds it the
/// blows and acts on its answer in the host's game.
/// </summary>
public sealed class BossAttention
{
    private struct Blow
    {
        public object Who;
        public float At;
        public float Amount;
    }

    // A rival must have done this much more than the one it faces before it turns: no flicking between two even hitters.
    public const float Margin = 1.25f;

    private readonly List<Blow> blows = new List<Blow>();
    private readonly Dictionary<object, float> totals = new Dictionary<object, float>();

    public void Note(object who, float now, float amount)
    {
        if (who != null && amount > 0f)
        {
            blows.Add(new Blow { Who = who, At = now, Amount = amount });
        }
    }

    /// <summary>
    /// The one to turn to: whoever hurt it most within <paramref name="window"/> seconds, when that isn't <paramref name="facing"/> and
    /// did Margin times what it did. Null to stay as it is (nobody else, or not by enough).
    /// </summary>
    public object Choose(object facing, float now, float window)
    {
        blows.RemoveAll(blow => now - blow.At > window);
        totals.Clear();
        foreach (Blow blow in blows)
        {
            totals.TryGetValue(blow.Who, out float sum);
            totals[blow.Who] = sum + blow.Amount;
        }

        object best = null;
        float bestSum = 0f;
        foreach (KeyValuePair<object, float> pair in totals)
        {
            if (pair.Value > bestSum)
            {
                best = pair.Key;
                bestSum = pair.Value;
            }
        }

        if (best == null || Equals(best, facing))
        {
            return null;
        }

        float facingSum = facing != null && totals.TryGetValue(facing, out float sumOfFacing) ? sumOfFacing : 0f;
        return bestSum >= facingSum * Margin ? best : null;
    }
}
