using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Mead Hall's sagas (Docs/HavenOaths_2026-12-08.md): with the Hall standing, each deed done (SagaDefinition) is sung there, once, as
/// a milestone in the Chronicle; and every saga sung goes along on each raid: its bonuses as one boon for the raid ("Sung at the Hall"),
/// its bane as a share more damage from the player's blows against its creatures (SagaBane on each such creature). Deeds done before the
/// Hall stood count: the Hall remembers them. Counted from what the game keeps (kills, bosses, breaches, the journal's raids, the people).
/// </summary>
public static class MeadHallSagas
{
    private const string BoonId = "mead-hall-sagas";
    private const string BoonName = "Sung at the Hall";
    private const float ForTheRaid = 3600f;

    /// <summary>The creatures' banes for the raid under way, by creature id (set as it begins).</summary>
    private static readonly Dictionary<string, float> banes = new Dictionary<string, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => banes.Clear();

    /// <summary>How far along a saga's deed is: done so far, and how many it takes.</summary>
    public static int Done(SagaDefinition saga, CharacterProgress progress, IHavenView home)
    {
        if (saga == null)
        {
            return 0;
        }

        switch (saga.Deed)
        {
            case SagaDeed.Slay:
                int slain = 0;
                foreach (MonsterDefinition creature in saga.Creatures)
                {
                    slain += creature != null && progress != null ? progress.TimesSlain(creature.Id) : 0;
                }

                return slain;
            case SagaDeed.Bosses:
                return progress != null ? progress.BossesBeaten : 0;
            case SagaDeed.BreachesWon:
                return home != null ? home.BreachesWon : 0;
            case SagaDeed.CameHome:
            case SagaDeed.QuickReturns:
                int home_ = 0;
                if (progress != null)
                {
                    foreach (RaidRecord raid in progress.Journal.Raids)
                    {
                        home_ += raid.Extracted && (saga.Deed == SagaDeed.CameHome || raid.Seconds <= saga.Seconds) ? 1 : 0;
                    }
                }

                return home_;
            case SagaDeed.PeopleHome:
                return home != null ? home.Residents.Count : 0;
            default:
                return 0;
        }
    }

    public static bool IsEarned(SagaDefinition saga, CharacterProgress progress, IHavenView home) =>
        saga != null && Done(saga, progress, home) >= saga.Count;

    /// <summary>The sagas sung for this player: the Hall stands in their Haven and the deed is done, or was once sung (a saga in the
    /// Chronicle stays sung, though the journal forgets old raids or someone leaves).</summary>
    public static List<SagaDefinition> Sung()
    {
        var sung = new List<SagaDefinition>();
        if (HavenOaths.OwnTier(OathSettings.MeadHall) <= 0)
        {
            return sung;
        }

        foreach (SagaDefinition saga in OathSettings.Current.Sagas)
        {
            if (saga != null && (GameSession.Home.HasMoment(MomentKey(saga)) || IsEarned(saga, GameSession.Progress, GameSession.Home)))
            {
                sung.Add(saga);
            }
        }

        return sung;
    }

    /// <summary>The sagas go along on a raid: one boon of all their bonuses, and their banes for the creatures met.</summary>
    public static void GoAlong(GameObject player)
    {
        banes.Clear();
        List<SagaDefinition> sung = Sung();
        if (sung.Count == 0)
        {
            return;
        }

        var bonuses = new List<StatBonus>();
        foreach (SagaDefinition saga in sung)
        {
            bonuses.AddRange(saga.Bonuses);
            foreach (MonsterDefinition creature in saga.Creatures)
            {
                if (creature != null && saga.Bane > 0f)
                {
                    banes[creature.Id] = (banes.TryGetValue(creature.Id, out float had) ? had : 0f) + saga.Bane;
                }
            }
        }

        if (bonuses.Count > 0 && player != null && player.TryGetComponent(out PlayerBoons boons))
        {
            boons.Add(BoonId, BoonName, bonuses, ForTheRaid, false);
        }

        GameMessages.Post($"{BoonName}: {sung.Count} saga{(sung.Count == 1 ? "" : "s")} go with you.", MessageKind.Gain);
        // The creatures already standing woke before the raid began: their banes now; later ones get theirs as they wake (MonsterAI.Start).
        foreach (MonsterAI creature in MonsterAI.Active)
        {
            SagaBane.Fit(creature);
        }
    }

    /// <summary>The raid is over: the sagas' boon was for it.</summary>
    public static void End(GameObject player)
    {
        banes.Clear();
        if (player != null && player.TryGetComponent(out PlayerBoons boons))
        {
            boons.End(BoonId);
        }
    }

    /// <summary>The share more damage the player's blows do to <paramref name="creature"/> on this raid (0: none).</summary>
    public static float BaneFor(MonsterDefinition creature) =>
        creature != null && banes.TryGetValue(creature.Id, out float share) ? share : 0f;

    /// <summary>At home, with the Hall standing: each saga newly earned is sung once, into the Chronicle with its banner.</summary>
    public static void SingNew()
    {
        if (!Place.InOwnHaven)
        {
            return;
        }

        foreach (SagaDefinition saga in Sung())
        {
            string key = MomentKey(saga);
            if (GameSession.Home.HasMoment(key))
            {
                continue;
            }

            HavenMilestones.Mark(MilestoneSize.Major, "A SAGA IS SUNG AT THE HALL", saga.DisplayName, saga.DeedText,
                $"They sing of you at the Hall now: {saga.DisplayName}", "building:" + MeadHallName(), key: key);
        }
    }

    private static string MomentKey(SagaDefinition saga) => "saga:" + saga.Id;

    private static string MeadHallName()
    {
        HavenOathDefinition oath = HavenOaths.Find(OathSettings.MeadHall, HavenSettings.Current);
        return oath != null && oath.Building != null ? oath.Building.name : "";
    }
}

/// <summary>
/// A share more damage from the player's blows to a creature a sung saga is about (MeadHallSagas.BaneFor), as a blow shaper on the
/// creature: put on it as it wakes on a raid (MonsterAI.Start).
/// </summary>
public sealed class SagaBane : MonoBehaviour, IBlowShaper
{
    private float share;

    public static void Fit(MonsterAI creature)
    {
        // Only in a game that runs the creatures (alone, or the host): a friend's copies are the host's to hurt, and it can't see this bane.
        float share = creature != null && CreatureSource.Remote == null ? MeadHallSagas.BaneFor(creature.Definition) : 0f;
        if (share > 0f && creature.GetComponent<SagaBane>() == null)
        {
            creature.gameObject.AddComponent<SagaBane>().share = share;
        }
    }

    public float Shape(in DamageInfo hit, float final, float maxHealth) =>
        Player.Current != null && hit.Source != null && hit.Source.gameObject == Player.Current.gameObject ? final * (1f + share) : final;
}
