using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The people with the player on a raid: the resident who came along (walks in beside them, grows with the raid's
/// danger so they stay as much help as in the first fight) and someone lost on an earlier raid, standing where a rumour
/// said, who follows once found. At the end it settles them: the companion's bond grows or they are lost, the lost one
/// comes home only beside the player. Owned by the <see cref="RaidDirector"/>; plain C#.
/// </summary>
public sealed class RaidCompanions
{
    private readonly RaidDirector raid;
    private bool heartAlong;
    private CompanionBondRank companionRank;

    public RaidCompanions(RaidDirector raid)
    {
        this.raid = raid;
        // Same lifetime as the raid: kept up with each danger stage, as the enemies are (Creatures).
        raid.StageChanged += OnStageChanged;
    }

    /// <summary>Who came along on this raid, once they have walked in.</summary>
    public Companion Companion { get; private set; }

    /// <summary>Someone lost on an earlier raid, standing where a rumour said. Null when nobody is out there or they had nowhere to stand.</summary>
    public Companion LostOne { get; private set; }

    /// <summary>The player has found them, and they are coming along.</summary>
    public bool LostOneFollows { get; private set; }

    /// <summary>
    /// Someone freed on this raid who fights beside the player on the way out (ResidentDefinition › Fights When Freed: Eirik), rather
    /// than keeping clear as a rescued traveller does. Null when nobody such was freed.
    /// </summary>
    public Companion Freed { get; private set; }

    /// <summary>
    /// Frees <paramref name="who"/> at <paramref name="position"/> as a companion who fights (their Raid Companion), armed with what they
    /// were found with, and follows the player. They come home if they are up and with the player at the extraction (Settle). False when
    /// they can't (no fighting kind, no companion prefab, nowhere to stand, or someone is already freed so): a rescued traveller instead.
    /// </summary>
    public bool FreeFighter(ResidentDefinition who, Vector3 position)
    {
        Companion prefab = SettlementSettings.Current.RaidCompanionPrefab;
        if (who == null || !who.FightsWhenFreed || prefab == null || Freed != null
            || !NavMesh.SamplePosition(position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            return false;
        }

        Freed = Companion.SpawnForRaid(prefab, who, hit.position);
        // Behind the player, clear of the companion (2, -3) and a lost one found (-2, -3).
        Freed.FormationOffset = new Vector3(0f, 0f, -4f);
        // Who they are, before they live in the Haven: their talents, traits and what they were found with (CompanionPeople), on a record
        // of their own that the Haven's takes over when they move in (RescuableTraveler.ArriveHome).
        var record = new ResidentRecord(who);
        ResidentTalents.Seed(record.Talents, who);
        RescuableTraveler.GiveFoundKit(record);
        Freed.KitWeapon = CompanionKit.ShownWeapon(record);
        CompanionPeople.Apply(Freed, record, false, true);
        Toughen(Freed, null);
        RescuableTraveler.Thank(who, Freed.transform, RescuableTraveler.DefaultReply);
        RescuableTraveler.NoteRescue(who, "freed");
        QuestDeeds.Raise(GameEventKind.PersonFreed, who, raid.Player);
        return true;
    }

    /// <summary>The raid's companion walks in beside the player, if one came.</summary>
    public void BringCompanion()
    {
        RaidSession session = raid.Session;
        GameObject player = raid.Player;
        Companion prefab = SettlementSettings.Current.RaidCompanionPrefab;
        if (session.Companion == null || session.Companion.RaidCompanion == null || prefab == null || player == null)
        {
            return;
        }

        Vector3 beside = player.transform.position - player.transform.forward * 2f + player.transform.right * 1.5f;
        if (!NavMesh.SamplePosition(beside, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            Debug.LogWarning($"Nowhere for {session.Companion.DisplayName} to stand; they stayed at home.", raid);
            // Told, not only logged: before, they simply never appeared, and the summary said they had made it home.
            GameMessages.Post($"{session.Companion.DisplayName} found no way in beside you and stayed at home.", MessageKind.Warning);
            return;
        }

        Companion = Companion.SpawnForRaid(prefab, session.Companion, hit.position);
        Companion.FormationOffset = new Vector3(2f, 0f, -3f);
        // One's own companion, from one's own Haven: on a raid followed with a host, the Haven here is still the host's.
        ResidentRecord record = GameSession.Home.Find(session.Companion);
        companionRank = PeopleBond.Rank(record);
        // Who they are: their talents, traits, marks, an inspired fighting heart and the kit given them (CompanionPeople).
        Companion.KitWeapon = CompanionKit.ShownWeapon(record);
        CompanionPeople.Apply(Companion, record, false, true);
        // A fighting heart they set out with is spent by this raid; one that comes at a dawn while out waits for the next.
        heartAlong = record != null && record.Inspiration == Inspiration.FightingHeart;
        Toughen(Companion, companionRank);
    }

    /// <summary>Whoever is lost longest stands here, waiting, as a rumour said they would.</summary>
    public void StandLostAt(Vector3 position)
    {
        FallenRecord lost = GameSession.Here.LostToFind;
        Companion prefab = SettlementSettings.Current.RaidCompanionPrefab;
        if (lost == null || prefab == null || LostOne != null)
        {
            return;
        }

        Vector3 beside = position + Vector3.right * 2f;
        if (!NavMesh.SamplePosition(beside, out NavMeshHit hit, 8f, NavMesh.AllAreas))
        {
            Debug.LogWarning($"Nowhere for {lost.Resident.DisplayName} to stand; they weren't found this raid.", raid);
            return;
        }

        LostOne = Companion.SpawnForRaid(prefab, lost.Resident, hit.position);
        LostOne.FormationOffset = new Vector3(-2f, 0f, -3f);
        Toughen(LostOne, null);
        LostOne.StandLost();
    }

    /// <summary>The player has found them. They follow without knowing why.</summary>
    public void LeadLostHome()
    {
        if (LostOne != null)
        {
            LostOneFollows = true;
            LostOne.FollowWhoFoundThem();
            GameMessages.Post(string.Format(SettlementSettings.Current.FoundFollowLine, LostOne.DisplayName), MessageKind.Gain);
        }
    }

    /// <summary>
    /// The raid has ended: the companion's bond grows (or they are lost), and the lost one comes home or stays lost. One who
    /// never walked in (nowhere to stand beside the player, or the raid over before it began) stayed at home: the summary says
    /// nothing of them, where it said they had made it home.
    /// </summary>
    public void Settle(RaidReport report, bool extracted)
    {
        RaidSession session = raid.Session;
        // Walked in: set once they stood beside the player (a plain reference test, so it holds even if their body has gone since).
        if (session.Companion != null && !ReferenceEquals(Companion, null))
        {
            report.Companion = session.Companion;
            // Down when the raid ends is as lost as bleeding out: nobody went back for them.
            report.CompanionLost = Companion != null && (Companion.IsLost || Companion.IsDowned);
            if (report.CompanionLost)
            {
                GameSession.Home.LoseResident(session.Companion, session.Definition.DisplayName);
            }
            else if (Companion != null)
            {
                bool rose = GameSession.Home.RecordRaidAlong(session.Companion, SettlementSettings.Current.BondRanks, extracted, session.BossesBeaten,
                    Companion.TimesHelpedUp, session.TimeRemaining, Companion.Kills, SettlementSettings.Current.MemoryReturnsEvery);
                // Read back from where it was written (Home): from the Haven here, a guest's would be the host's record, or none.
                ResidentRecord record = GameSession.Home.Find(session.Companion);
                report.CompanionNewRank = rose && record != null ? PeopleBond.Rank(record)?.name : null;
                SettlePerson(record, session, extracted, rose, report);
            }
        }

        SettleTheLost(report, extracted);
        SettleTheFreed(extracted);
    }

    // Home with the player when they get out, up and still with them, as a rescued traveller is (RescuableTraveler.ArriveHome). Down
    // or gone when the raid ends, they stay out there, to be found again on a later raid.
    private void SettleTheFreed(bool extracted)
    {
        if (Freed == null)
        {
            return;
        }

        ResidentDefinition who = Freed.Resident;
        if (!extracted || Freed.IsLost || Freed.IsDowned)
        {
            RescuableTraveler.NoteRescue(who, Freed.IsLost || Freed.IsDowned ? "fell" : "left");
            return;
        }

        if (RescuableTraveler.ArriveHome(who, raid, raid.Player, $"{who.DisplayName} steps through the portal with you.", null))
        {
            RescuableTraveler.NoteRescue(who, "extracted");
        }
    }

    // What the raid made of the person (Docs/PeopleResearch_2026-11-23.md): their fighting skill grew, it may have left a mark (said in
    // the homecoming's words), their kit wore, a fighting heart was spent, and a new bond rank lets the player grow a passion.
    private void SettlePerson(ResidentRecord record, RaidSession session, bool extracted, bool rose, RaidReport report)
    {
        if (record == null || Companion == null)
        {
            return;
        }

        report.CompanionSkill = ResidentTalents.FightSkill(record);
        report.CompanionLevelBefore = ResidentTalents.LevelOf(record, report.CompanionSkill);
        ResidentTalents.PractiseRaid(record, session.Tier, Companion.Kills);
        report.CompanionLevelAfter = ResidentTalents.LevelOf(record, report.CompanionSkill);
        var facts = new RaidFacts
        {
            Extracted = extracted, TimesDowned = Mathf.Max(Companion.TimesHelpedUp, Companion.DownedBy.Count), BossesBeaten = session.BossesBeaten,
            KillsBy = Companion.KillsBy, DownedBy = Companion.DownedBy,
        };
        foreach (MarkDefinition mark in ResidentMarks.AfterRaid(record, facts, () => UnityEngine.Random.value))
        {
            report.CompanionMarks.Add(mark);
            PeopleNews.Tell($"{record.Resident.DisplayName} came home {(mark.Good ? "with" : "carrying")} something new: {mark.DisplayName}.",
                mark.Good ? MessageKind.Gain : MessageKind.Info);
        }

        CompanionKit.AfterRaid(record, extracted);
        report.CompanionWeapon = record.KitWeapon;
        if (heartAlong)
        {
            Inspirations.Use(record, Inspiration.FightingHeart);
        }
        // (A bond rank reached owed its passion pick as it rose: PeopleBond.Grow.)
    }

    // Home with the player when they get out, alive and still following, however far behind: as a rescued traveller is
    // (RescuableTraveler; the user, 2026-11-16: "same as the traveller"). They had to stand close, and one lagging behind was
    // left in the forest. Never found, nothing has changed.
    private void SettleTheLost(RaidReport report, bool extracted)
    {
        if (LostOne == null || !LostOneFollows)
        {
            return;
        }

        // Co-op: a guest leads the host's lost home to the host's Haven (HavenHelp).
        if (extracted && !LostOne.IsLost && !LostOne.IsDowned && HavenHelp.FoundAgain(LostOne.Resident))
        {
            report.FoundAgain = LostOne.Resident;
        }
        else
        {
            report.LeftBehind = LostOne.Resident;
        }
    }

    // Fights grow with the raid's tier and so do they: their health keeps up with what the enemies deal (Power), their
    // blows with what the enemies can take (Health), so they stay as much help as they are in the first.
    private void Toughen(Companion who, CompanionBondRank rank, bool fill = true)
    {
        StatSheet stats = who.GetComponent<Combatant>().Stats;
        float tougher = rank != null ? rank.healthBonus : 0f;
        float harder = rank != null ? rank.damageBonus : 0f;
        stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierOp.Percent, raid.PowerMultiplier * (1f + tougher) - 1f, raid));
        stats.AddModifier(new StatModifier(StatType.DamageBonus, StatModifierOp.Flat, raid.HealthMultiplier * (1f + harder) - 1f, raid));
        Damageable body = who.GetComponent<Damageable>();
        if (fill)
        {
            body.Heal(body.MaxHealth);
        }
    }

    // Each danger stage: toughened again to the raid's rules now (they were set once, at the start, while every stage made the enemies
    // stronger; one lost and found late came stronger than the one who walked in). Only the extra health is given, not a full heal.
    private void OnStageChanged(int stage, RaidStage _)
    {
        Retoughen(Companion, companionRank);
        Retoughen(LostOne, null);
        Retoughen(Freed, null);
    }

    private void Retoughen(Companion who, CompanionBondRank rank)
    {
        if (who == null || !who.TryGetComponent(out Damageable body) || !body.IsAlive)
        {
            return;
        }

        float before = body.MaxHealth;
        who.GetComponent<Combatant>().Stats.RemoveModifiersFrom(raid);
        Toughen(who, rank, fill: false);
        if (body.MaxHealth > before)
        {
            body.Heal(body.MaxHealth - before);
        }
    }
}
