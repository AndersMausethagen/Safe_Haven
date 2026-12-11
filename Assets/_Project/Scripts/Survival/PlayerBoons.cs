using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One timed bonus on the player, as snapshots carry it across scenes. Plain values, so nothing refers to a scene.</summary>
public readonly struct BoonRecord
{
    public readonly string Id;
    public readonly string Name;
    public readonly bool IsMeal;
    public readonly bool IsTonic;
    /// <summary>A weapon coating (Ember Pitch): its own slot, one at a time.</summary>
    public readonly bool IsCoating;
    /// <summary>Seconds it has left; -1 for one that lasts until a raid ends (<see cref="UntilRaidEnds"/>), which no clock wears off.</summary>
    public readonly float SecondsLeft;
    public readonly IReadOnlyList<StatBonus> Bonuses;
    /// <summary>Seconds more a meal keeps hunger from falling (SurvivalSettings › Meal Holds Hunger), 0 when it doesn't.</summary>
    public readonly float HungerHeldLeft;
    /// <summary>Lasts until the next raid ends rather than by the clock (the sauna's Warmed Through on a raid, as Well Rested does).</summary>
    public readonly bool UntilRaidEnds;
    /// <summary>On the clock at home, but still at work when a raid sets out it lasts until that raid ends (the sauna's Warmed Through:
    /// <see cref="PlayerBoons.SetOut"/>), and a raid that doesn't happen after all gives its clock back (<see cref="PausedSeconds"/>).</summary>
    public readonly bool LastsNextRaid;
    /// <summary>For a <see cref="LastsNextRaid"/> boon lasting a raid: the seconds its clock had when the raid set out, given back if the
    /// raid is turned back from (<see cref="PlayerBoons.CallOffRaid"/>). 0 otherwise.</summary>
    public readonly float PausedSeconds;

    public BoonRecord(string id, string name, bool isMeal, float secondsLeft, IReadOnlyList<StatBonus> bonuses, bool isTonic = false,
        bool isCoating = false, float hungerHeldLeft = 0f, bool untilRaidEnds = false, bool lastsNextRaid = false, float pausedSeconds = 0f)
    {
        Id = id;
        Name = name;
        IsMeal = isMeal;
        IsTonic = isTonic;
        IsCoating = isCoating;
        SecondsLeft = untilRaidEnds ? -1f : secondsLeft;
        Bonuses = bonuses;
        HungerHeldLeft = hungerHeldLeft;
        UntilRaidEnds = untilRaidEnds;
        LastsNextRaid = lastsNextRaid;
        PausedSeconds = untilRaidEnds && lastsNextRaid ? Math.Max(0f, pausedSeconds) : 0f;
    }

    /// <summary>
    /// Whether a save file keeps it: a meal on its clock (the user, 2026-12-10). Tonics, coatings, the sauna's warmth, Well Rested and
    /// every other boon are for the session: SaveMapper doesn't write them, and a reload that isn't a quit carries them in memory
    /// instead (a co-op visit: <see cref="PlayerSnapshot.WithSessionBoons"/>).
    /// </summary>
    public bool KeptInSave => IsMeal && !IsTonic && !IsCoating && !UntilRaidEnds && SecondsLeft > 0f && !string.IsNullOrEmpty(Id);
}

/// <summary>
/// Timed bonuses on the player: what a cooked meal gives (GDD §11.4), a tonic, a hot sauna, a stranger's gift. Meals share
/// a few slots (SurvivalSettings › Meal Slots): another one pushes out the one closest to ending, which is what makes the
/// meal before a raid a choice. Each adds its StatBonus list to the player's stats for its time. Boons go with the player
/// through the portal (PlayerSnapshot) and are lost on a failed raid. Of them only meals are written to the save file, with
/// their time left (SaveMapper; the user, 2026-12-10): tonics, the sauna and Well Rested are for the session. A boon can last
/// until the next raid ends instead of by the clock (as Well Rested): the raid's end takes it off (RaidDirector.Finish,
/// <see cref="EndUntilRaidEnds"/>). The sauna's Warmed Through is on the clock at home and lasts the raid it sets out with
/// (<see cref="SetOut"/> at the launch, <see cref="CallOffRaid"/> when that raid doesn't happen after all), so a sit after every
/// raid doesn't keep its bonuses (experience among them) up through the whole stay at home (review 2026-12-10).
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerBoons : MonoBehaviour
{
    private sealed class Entry
    {
        public string Id;
        public string Name;
        public bool IsMeal;
        public bool IsTonic;
        public bool IsCoating;
        public float SecondsLeft;
        public IReadOnlyList<StatBonus> Bonuses;
        public float HungerHeldLeft;
        // No clock: the next raid's end takes it off (EndUntilRaidEnds).
        public bool UntilRaidEnds;
        // On the clock at home; a raid set out with it is lasted (SetOut), with the clock kept here for a raid called off (CallOffRaid).
        public bool LastsNextRaid;
        public float PausedSeconds;
    }

    private readonly List<Entry> active = new List<Entry>();
    private Combatant combatant;

    /// <summary>Raised when a boon starts or ends.</summary>
    public event Action Changed;

    /// <summary>How many boons are at work.</summary>
    public int Count => active.Count;

    /// <summary>Seconds more hunger is held where it is by a meal eaten (the longest of them), 0 when none: PlayerNeeds doesn't drain it.</summary>
    public float HungerHeldLeft
    {
        get
        {
            float longest = 0f;
            foreach (Entry entry in active)
            {
                longest = Mathf.Max(longest, entry.HungerHeldLeft);
            }

            return longest;
        }
    }

    /// <summary>What is at work, for the HUD and for carrying across scenes.</summary>
    public List<BoonRecord> Capture()
    {
        var records = new List<BoonRecord>(active.Count);
        foreach (Entry entry in active)
        {
            records.Add(new BoonRecord(entry.Id, entry.Name, entry.IsMeal, entry.SecondsLeft, entry.Bonuses, entry.IsTonic, entry.IsCoating,
                entry.HungerHeldLeft, entry.UntilRaidEnds, entry.LastsNextRaid, entry.PausedSeconds));
        }

        return records;
    }

    private StatSheet Stats
    {
        get
        {
            if (combatant == null)
            {
                combatant = GetComponent<Combatant>();
            }

            return combatant != null ? combatant.Stats : null;
        }
    }

    /// <summary>
    /// Starts a boon, or restarts it when one with this id is at work. Returns false when it gives nothing. A coating (Ember Pitch) has a
    /// slot of its own beside the meals and the tonics: one coating at a time, and it shares no family with them, so it adds to a fed
    /// and dosed player rather than taking their food's place.
    /// </summary>
    /// <param name="holdsHunger">Seconds it keeps hunger from falling (a meal: SurvivalSettings › Meal Holds Hunger), 0 for none.</param>
    /// <param name="untilRaidEnds">No clock: it lasts until the next raid ends (as Well Rested), and <paramref name="seconds"/> is
    /// only kept for <paramref name="lastsNextRaid"/>.</param>
    /// <param name="lastsNextRaid">On <paramref name="seconds"/> of clock, but a raid set out with it on is lasted (<see cref="SetOut"/>:
    /// the sauna's Warmed Through). With <paramref name="untilRaidEnds"/> (given on a raid) it lasts this one, and a raid turned back
    /// from gives back the <paramref name="seconds"/>.</param>
    public bool Add(string id, string displayName, IReadOnlyList<StatBonus> bonuses, float seconds, bool isMeal, bool isTonic = false,
        bool isCoating = false, float holdsHunger = 0f, bool untilRaidEnds = false, bool lastsNextRaid = false)
    {
        if (bonuses == null || bonuses.Count == 0 || (!untilRaidEnds && seconds <= 0f))
        {
            return false;
        }

        Remove(id);
        // One boon of each family at a time, meal or tonic (BoonFamily; the user, 2026-11-22: "one of each boon"): a Hearty tonic takes
        // a Hearty meal's place, whatever the slots. Extra slots hold other families: breadth, not a second helping of armour.
        string family = isMeal || isTonic ? BoonFamily.Of(bonuses) : "";
        for (int i = active.Count - 1; i >= 0 && family.Length > 0; i--)
        {
            if ((active[i].IsMeal || active[i].IsTonic) && BoonFamily.Of(active[i].Bonuses) == family)
            {
                GameMessages.Post($"{active[i].Name} gives way: one {family.ToLowerInvariant()} boon at a time.");
                Stop(i);
            }
        }

        if (isMeal)
        {
            MakeRoomForMeal();
        }
        else if (isTonic)
        {
            MakeRoomForTonic();
        }
        else if (isCoating)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i].IsCoating)
                {
                    GameMessages.Post($"{active[i].Name} is wiped off for the new coating.");
                    Stop(i);
                }
            }
        }

        Begin(new Entry
        {
            Id = id, Name = displayName, IsMeal = isMeal, IsTonic = isTonic, IsCoating = isCoating, SecondsLeft = untilRaidEnds ? -1f : seconds,
            Bonuses = bonuses, HungerHeldLeft = untilRaidEnds ? Mathf.Max(0f, holdsHunger) : Mathf.Min(Mathf.Max(0f, holdsHunger), seconds),
            UntilRaidEnds = untilRaidEnds, LastsNextRaid = lastsNextRaid, PausedSeconds = untilRaidEnds && lastsNextRaid ? Mathf.Max(0f, seconds) : 0f,
        });
        Changed?.Invoke();
        return true;
    }

    /// <summary>Replaces everything at work with what a snapshot carried.</summary>
    public void Restore(IReadOnlyList<BoonRecord> records)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            Stop(i);
        }

        foreach (BoonRecord record in records)
        {
            Begin(new Entry { Id = record.Id, Name = record.Name, IsMeal = record.IsMeal, IsTonic = record.IsTonic, IsCoating = record.IsCoating,
                SecondsLeft = record.SecondsLeft, Bonuses = record.Bonuses, HungerHeldLeft = record.HungerHeldLeft, UntilRaidEnds = record.UntilRaidEnds,
                LastsNextRaid = record.LastsNextRaid, PausedSeconds = record.PausedSeconds });
        }

        Changed?.Invoke();
    }

    private void Update() => Tick(Time.deltaTime);

    /// <summary>Lets <paramref name="seconds"/> pass: each boon on the clock wears down, and ends at nothing; one that lasts until a
    /// raid ends doesn't. Update calls it every frame. Public for tests.</summary>
    public void Tick(float seconds)
    {
        bool ended = false;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            active[i].HungerHeldLeft = Mathf.Max(0f, active[i].HungerHeldLeft - seconds);
            if (active[i].UntilRaidEnds)
            {
                continue;
            }

            active[i].SecondsLeft -= seconds;
            if (active[i].SecondsLeft <= 0f)
            {
                GameMessages.Post($"{active[i].Name} has worn off.");
                Stop(i);
                ended = true;
            }
        }

        if (ended)
        {
            Changed?.Invoke();
        }
    }

    private void MakeRoomForMeal()
    {
        int meals = 0;
        int shortest = -1;
        for (int i = 0; i < active.Count; i++)
        {
            if (!active[i].IsMeal)
            {
                continue;
            }

            meals++;
            if (shortest < 0 || active[i].SecondsLeft < active[shortest].SecondsLeft)
            {
                shortest = i;
            }
        }

        int slots = SurvivalSettings.Current.MealSlots + GameSession.Here.UpgradeBonus(level => level.extraMealSlots)
                    + (Techniques.Has(PerkTechnique.ThirdPlate) ? 1 : 0);
        if (Techniques.Has(PerkTechnique.ThirdPlate) && meals == slots - 1)
        {
            Techniques.Used(PerkTechnique.ThirdPlate); // the plate only the technique made room for
        }
        if (meals >= slots && shortest >= 0)
        {
            GameMessages.Post($"{active[shortest].Name} gives way to the new meal.");
            Stop(shortest);
        }
    }

    /// <summary>How many tonics can work at once: Survival Settings › Tonic Slots, the Cauldron's top upgrade, the Second Vial perk.</summary>
    public int TonicSlots => SurvivalSettings.Current.TonicSlots + GameSession.Here.UpgradeBonus(level => level.extraTonicSlots)
                             + (Techniques.Has(PerkTechnique.SecondVial) ? 1 : 0);

    // Tonics share their slots as meals do (Docs/PlayerStatsResearch.md #4): a new one pushes out the one closest to ending.
    private void MakeRoomForTonic()
    {
        int tonics = 0;
        int shortest = -1;
        for (int i = 0; i < active.Count; i++)
        {
            if (!active[i].IsTonic)
            {
                continue;
            }

            tonics++;
            if (shortest < 0 || active[i].SecondsLeft < active[shortest].SecondsLeft)
            {
                shortest = i;
            }
        }

        int slots = TonicSlots;
        if (Techniques.Has(PerkTechnique.SecondVial) && tonics == slots - 1)
        {
            Techniques.Used(PerkTechnique.SecondVial);
        }

        if (tonics >= slots && shortest >= 0)
        {
            GameMessages.Post($"{active[shortest].Name} gives way to the new tonic.");
            Stop(shortest);
        }
    }

    /// <summary>Ends every meal, tonic and coating at work (a fall under the death rules: HomeFalls); other boons and hindrances go
    /// on. Returns how many.</summary>
    public int EndMealsAndTonics()
    {
        int ended = 0;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            if (active[i].IsMeal || active[i].IsTonic || active[i].IsCoating)
            {
                Stop(i);
                ended++;
            }
        }

        if (ended > 0)
        {
            Changed?.Invoke();
        }

        return ended;
    }

    /// <summary>A raid sets out (RaidLauncher, beside Well Rested): each boon on the clock that lasts the next raid (the sauna's
    /// Warmed Through) and is still at work stops its clock and lasts until that raid ends. Returns how many.</summary>
    public int SetOut()
    {
        int lasting = 0;
        foreach (Entry entry in active)
        {
            if (entry.LastsNextRaid && !entry.UntilRaidEnds)
            {
                entry.PausedSeconds = Mathf.Max(0f, entry.SecondsLeft);
                entry.SecondsLeft = -1f;
                entry.UntilRaidEnds = true;
                lasting++;
            }
        }

        if (lasting > 0)
        {
            Changed?.Invoke();
        }

        return lasting;
    }

    /// <summary>The raid set out on doesn't happen after all (turned back from an encounter's gate, or its scene never loaded): each
    /// boon that was lasting it for <see cref="SetOut"/> gets back the clock it had then. Nothing is lost. Returns how many.</summary>
    public int CallOffRaid()
    {
        int back = 0;
        foreach (Entry entry in active)
        {
            if (entry.LastsNextRaid && entry.UntilRaidEnds)
            {
                entry.SecondsLeft = entry.PausedSeconds;
                entry.PausedSeconds = 0f;
                entry.UntilRaidEnds = false;
                back++;
            }
        }

        if (back > 0)
        {
            Changed?.Invoke();
        }

        return back;
    }

    /// <summary>A raid is over: every boon that lasted until a raid ends (the sauna's Warmed Through) ends with it, as Well Rested
    /// does (RaidDirector.Finish). Returns how many.</summary>
    public int EndUntilRaidEnds()
    {
        int ended = 0;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            if (active[i].UntilRaidEnds)
            {
                Stop(i);
                ended++;
            }
        }

        if (ended > 0)
        {
            Changed?.Invoke();
        }

        return ended;
    }

    /// <summary>Ends a boon (or a hindrance such as the cold's Chilled) early, if it is at work.</summary>
    public void End(string id)
    {
        int before = active.Count;
        Remove(id);
        if (active.Count != before)
        {
            Changed?.Invoke();
        }
    }

    private void Remove(string id)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            if (active[i].Id == id)
            {
                Stop(i);
            }
        }
    }

    private void Begin(Entry entry) // not "Start": Unity takes that name for its lifecycle message and logs an error
    {
        active.Add(entry);
        StatSheet stats = Stats;
        if (stats == null)
        {
            return;
        }

        foreach (StatBonus bonus in entry.Bonuses)
        {
            stats.AddModifier(new StatModifier(bonus.stat, bonus.op, bonus.value, entry));
        }
    }

    private void Stop(int index)
    {
        Stats?.RemoveModifiersFrom(active[index]);
        active.RemoveAt(index);
    }
}
