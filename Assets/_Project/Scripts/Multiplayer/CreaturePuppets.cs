using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// A friend's side of raid creatures in co-op (<see cref="CoopCreatures"/>): on the host's run this game makes no
/// creatures of its own (<see cref="FromHost"/>) and shows the host's as puppets (<see cref="MonsterAI.MakeRemote"/>):
/// built from what the host says, moved, struck with and killed by its word, and this player's blows sent to it. What
/// this player wakes (an extraction alarm, an event's creatures, the forest's wrath) is asked of the host, and the world's
/// sounds for the creatures (a beacon's call) are heard there (<see cref="IRaidCreatureSource"/>).
/// If the host leaves the run first, the puppets become this game's own creatures. Plain C#.
/// </summary>
public sealed class CreaturePuppets : IRaidCreatureSource
{
    /// <summary>Seconds a friend waits, once the host has left the run, before the creatures become their own.</summary>
    private const float HostGoneSeconds = 2f;

    /// <summary>Seconds after which a strike that arrived late (a lost packet sent again) is no longer played.</summary>
    private const double StaleStrike = 0.6;

    // One of the host's creatures as shown here.
    private sealed class Puppet
    {
        public int Id;
        public MonsterAI Ai;
        public Damageable Health;
        public bool HitByMe;
    }

    private readonly Dictionary<int, Puppet> byId = new Dictionary<int, Puppet>();
    private readonly Dictionary<MonsterAI, Puppet> byCreature = new Dictionary<MonsterAI, Puppet>();
    private readonly List<MonsterAI> scratch = new List<MonsterAI>();
    // The poses messages' list, reused (read in place): they come ten times a second.
    private readonly List<CreaturePose> posesIn = new List<CreaturePose>();
    private CoopLink link;
    private ContentDatabase content;
    private Scene scene;
    private bool following;
    private bool handedBack;
    private float hostGoneSince = -1f;

    /// <summary>True on the host's run: the host's game sends the creatures, none are made here.</summary>
    public static bool FromHost { get; private set; }

    public void Begin(CoopLink session)
    {
        link = session;
        content = ContentDatabase.Current;
        HandBack(quiet: true);
        MonsterAI.RemoteClock = () => link != null ? link.Now : 0.0;
        link.On(CoopCreatures.SpawnMessage, OnSpawn);
        link.On(CoopCreatures.PosesMessage, OnPoses);
        link.On(CoopCreatures.StrikeMessage, OnStrike);
        link.On(CoopCreatures.DiedMessage, OnDied);
        link.On(CoopCreatures.GoneMessage, OnGone);
        link.On(CoopCreatures.StatusShownMessage, OnStatusShown);
        link.On(CoopCreatures.ReactionShownMessage, OnReactionShown);
        Damageable.AnyDamaged += OnAnyDamaged;
        MonsterAI.RemoteStaggered += OnStaggeredHere;
        MonsterAI.RemotePoiseBlow += OnPoiseBlowHere;
        StatusEffects.Applied += OnStatusHere;
    }

    /// <summary>The session ended: mid-raid, puppets become this game's own creatures rather than standing still.</summary>
    public void End()
    {
        Damageable.AnyDamaged -= OnAnyDamaged;
        MonsterAI.RemoteStaggered -= OnStaggeredHere;
        MonsterAI.RemotePoiseBlow -= OnPoiseBlowHere;
        StatusEffects.Applied -= OnStatusHere;
        HandBack(quiet: true);
        MonsterAI.RemoteClock = null;
        link = null;
    }

    /// <summary>This friend is going into the host's run: from the raid's start, the host's game sends its creatures.</summary>
    public void FollowHost()
    {
        following = true;
        handedBack = false;
        SetFromHost(GameSession.ActiveRaid != null);
    }

    // The host's game makes the raid's creatures: none here (MonsterAI, spawn groups, events ask the raid's source).
    private void SetFromHost(bool fromHost)
    {
        FromHost = fromHost;
        if (fromHost)
        {
            CreatureSource.Remote = this;
        }
        else if (CreatureSource.Remote == this)
        {
            CreatureSource.Remote = null;
        }
    }

    /// <summary>Ten times a second.</summary>
    public void Tick()
    {
        Scene now = SceneManager.GetActiveScene();
        if (now != scene)
        {
            scene = now;
            byId.Clear();
            byCreature.Clear();
            hostGoneSince = -1f;
            handedBack = false;
        }

        bool raid = GameSession.ActiveRaid != null;
        if (!raid)
        {
            following = false;
        }

        // On the host's run (followed in from its start) or in their Haven, the host's game makes the creatures; unless it
        // handed them over here when the host left.
        SetFromHost((raid ? following : HavenVisit.IsVisiting) && !handedBack);
        // Only once the place is set up (the raid running, the Haven loaded), not while its scene is still coming in. Not while the
        // transition is busy either: this game's place reads as nowhere until it ends (CoopPlace), so the host can't be here yet. A
        // raid's director stands from the scene's start, and a friend's slower setup (2.4 s on a 4090) passed HostGoneSeconds: their
        // game took the host for gone, made its own creatures and showed none of the host's for the whole run (playtest 2026-12-01).
        bool settled = raid ? RaidDirector.Current != null : HavenVisit.IsVisiting && PersistentScene.For(scene) != null;
        settled &= !SceneTransition.IsBusy;
        if (!settled)
        {
            hostGoneSince = -1f;
            return;
        }

        if (HostHere())
        {
            hostGoneSince = -1f;
            // Back in their Haven: their game makes the creatures again (these make way below, theirs are sent anew).
            if (handedBack && !raid)
            {
                handedBack = false;
                SetFromHost(true);
            }
        }
        else if (FromHost && hostGoneSince < 0f)
        {
            hostGoneSince = Time.unscaledTime;
        }
        else if (FromHost && Time.unscaledTime - hostGoneSince >= HostGoneSeconds)
        {
            // The host left: the creatures here are this game's from now on.
            HandBack(quiet: !raid);
            return;
        }

        if (!FromHost)
        {
            return;
        }

        // This game's own creatures make way for the host's (a safety net; MonsterAI removes them as they wake).
        scratch.Clear();
        foreach (MonsterAI creature in MonsterAI.All)
        {
            if (creature != null && !creature.IsRemote && creature.gameObject.scene == scene)
            {
                scratch.Add(creature);
            }
        }

        foreach (MonsterAI creature in scratch)
        {
            Object.Destroy(creature.gameObject);
        }
    }

    // The host stands in this place (their avatar's place is this game's).
    private static bool HostHere()
    {
        return NetworkPlayerAvatar.Friend(NetworkManager.ServerClientId, FriendState.Here) != null;
    }

    private void HandBack(bool quiet)
    {
        bool hadAny = byId.Count > 0;
        foreach (Puppet puppet in byId.Values)
        {
            if (puppet.Ai != null)
            {
                puppet.Ai.MakeLocal();
                if (puppet.Health != null)
                {
                    puppet.Health.HealthFloor = 0f;
                }
            }
        }

        byId.Clear();
        byCreature.Clear();
        following = false;
        handedBack = true;
        hostGoneSince = -1f;
        SetFromHost(false);
        RefillTheRaid();
        if (hadAny && !quiet)
        {
            GameMessages.Post($"{HavenVisit.HostName} has left the raid. You're on your own out here.", MessageKind.Warning);
        }
    }

    // The host gone, the follower's map gets the creatures its layout skipped (the host's game made them), each where the seed's
    // rolls put it, beyond the reach the host's own were handed back in. One player's raid again (the user, 2026-11-16: "make sure
    // they get scaled down to 1-player difficulty"): everything here is made and readied as this game makes its own (Prepare:
    // the tier's and the stage's strength, no party share, which is only ever the host's game's), and the handed-back ones keep
    // only their share of health.
    private static void RefillTheRaid()
    {
        RaidDirector raid = RaidDirector.Current;
        Player player = Player.Current;
        if (raid == null || !raid.IsRunning || player == null)
        {
            return;
        }

        foreach (SpawnGroup group in Object.FindObjectsByType<SpawnGroup>(FindObjectsInactive.Exclude))
        {
            foreach (GameObject made in group.PlaceSkipped(player.transform.position, CreatureHost.SendReach))
            {
                raid.Creatures.Prepare(made, false);
                // A trail walker made here walks its round, as the host's did (Docs/RaidLayoutAnalysis_2026-11-26.md R10).
                if (group.List != null && group.List.walksTheTrails)
                {
                    RaidGenerator.WalkTheTrails(made);
                }
            }
        }
    }

    private void OnSpawn(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out CreatureSpawnMessage spawns);
        foreach (CreatureSpawn spawn in spawns.Creatures)
        {
            int id = spawn.Id;
            string prefabId = spawn.PrefabId;
            Vector3 position = spawn.Position;
            float yaw = spawn.Yaw;
            byte health = spawn.Health;
            string affixes = spawn.Affixes;
            if (!FromHost || byId.ContainsKey(id))
            {
                continue;
            }

            SaveableEntity prefab = content != null ? content.FindPrefab(prefabId) : null;
            if (prefab == null)
            {
                Debug.LogWarning($"Co-op: no creature prefab '{prefabId}' to show the host's creature {id}.");
                continue;
            }

            GameObject copy;
            MonsterAI.SpawningRemote = true;
            try
            {
                copy = Object.Instantiate(prefab.gameObject, position, Quaternion.Euler(0f, yaw, 0f));
            }
            finally
            {
                MonsterAI.SpawningRemote = false;
            }

            if (!copy.TryGetComponent(out MonsterAI ai))
            {
                Object.Destroy(copy);
                continue;
            }

            ai.MakeRemote();
            if (spawn.Summoned)
            {
                ai.MarkSummoned();
            }

            // As strong as this raid makes its creatures, at its stage: the strikes play out here, so what they do to this
            // player is worked out from this copy's stats. Unreadied, a tier IV creature hit a friend as a tier I one does.
            if (Place.InRaidScene)
            {
                RaidDirector.Current.Creatures.Prepare(copy, false);
            }

            MakeElite(ai, affixes);
            var puppet = new Puppet { Id = id, Ai = ai, Health = copy.GetComponent<Damageable>() };
            if (puppet.Health != null)
            {
                puppet.Health.HealthFloor = 1f;
                puppet.Health.ShowShare(health / 255f);
            }

            byId[id] = puppet;
            byCreature[ai] = puppet;
        }
    }

    // The same elite in this game: the run's affixes by name, scaled as this raid scales its creatures.
    private static void MakeElite(MonsterAI puppet, string names)
    {
        RaidSession run = GameSession.ActiveRaid;
        RaidDirector director = RaidDirector.Current;
        if (string.IsNullOrEmpty(names) || run == null || director == null)
        {
            return;
        }

        var chosen = new List<EliteAffixDefinition>();
        string lostName = null;
        int lostRank = 1;
        LostOneSettings lostOnes = LostOneSettings.Current;
        foreach (string name in names.Split('|'))
        {
            // One of the host's Lost: its rank and name come first (LostOne.Pack), its traits from the Lost's own list.
            if (LostOne.TryUnpack(name, out string title, out int rank))
            {
                lostName = title;
                lostRank = rank;
                continue;
            }

            EliteAffixDefinition found = null;
            foreach (EliteAffixDefinition affix in run.Definition.EliteAffixes)
            {
                if (affix != null && affix.name == name)
                {
                    found = affix;
                    break;
                }
            }

            if (found == null)
            {
                found = lostOnes.FindTrait(name);
            }

            if (found != null)
            {
                chosen.Add(found);
            }
        }

        if (chosen.Count == 0 && lostName == null)
        {
            return;
        }

        EliteCreature elite = EliteCreature.Make(puppet, chosen, run.Difficulty, director.HealthMultiplier, director.PowerMultiplier);
        if (lostName != null)
        {
            // Its strikes play out here on this player, so they are as hard as its rank makes them; its health is the host's word (a
            // share), its size here held to the same cap as the host's (its scars aren't sent). Its moves are the host's to choose.
            LostOneSettings.Rank row = lostOnes.RankAt(lostRank);
            float health = LostOneRules.StrengthenHealthBy(elite.OwnHealth, new LostOneRecord { Rank = lostRank }, lostOnes);
            elite.Strengthen(health, row.damage, director.HealthMultiplier, director.PowerMultiplier);
            // What its rank taught it, so its warnings here wait out a hold as the host's do. Its strikes, guard and steps are still the
            // host's creature's: a copy plays them as sent and thinks nothing.
            puppet.Learned = LostOneRules.MovesLearned(new LostOneRecord { Rank = lostRank }, lostOnes);
            elite.Rename(lostName, LostOne.LabelFor(lostName, chosen, null, lostOnes.LabelColour));
        }
    }

    private void OnPoses(ulong sender, FastBufferReader reader)
    {
        var poses = new CreaturePosesMessage { Poses = posesIn };
        reader.ReadNetworkSerializableInPlace(ref poses);
        double time = poses.Time;
        foreach (CreaturePose pose in poses.Poses)
        {
            byte hunting = pose.Hunting;
            if (byId.TryGetValue(pose.Id, out Puppet puppet) && puppet.Ai != null)
            {
                puppet.Ai.ApplyRemotePose(time, pose.Position, pose.Yaw * (360f / 256f), pose.Speed / 10f, (MonsterAI.State)pose.State,
                    (MonsterAI.RemoteHunt)(hunting & CreatureHost.HuntMask), pose.Poise / 255f, (hunting & CreatureHost.WaitingFlag) != 0,
                    (hunting & CreatureHost.FelledFlag) != 0, (hunting & CreatureHost.GuardingFlag) != 0, pose.Notice / 255f, (MonsterAI.RemoteHunt)pose.Noticing,
                    (hunting & CreatureHost.MarkedFlag) != 0, (hunting & CreatureHost.ShieldBrokenFlag) != 0,
                    (hunting & CreatureHost.StrikeToppleFlag) != 0, pose.Topple / 10f);
                if (puppet.Health != null)
                {
                    puppet.Health.ShowShare(pose.Health / 255f);
                }
            }
        }
    }

    private void OnStrike(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out CreatureStrikeMessage strike);
        if (link == null || link.Now - strike.Time > StaleStrike || !byId.TryGetValue(strike.Id, out Puppet puppet) || puppet.Ai == null)
        {
            return;
        }

        IDamageable me = strike.At == link.LocalId && Player.Current != null ? Player.Current.Health : null;
        puppet.Ai.PlayRemoteStrike(strike.Action, me, strike.From, strike.Yaw, strike.Aim, strike.FollowUps, strike.Hold);
    }

    private void OnDied(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out CreatureDiedMessage died);
        if (!byId.TryGetValue(died.Id, out Puppet puppet))
        {
            return;
        }

        Forget(puppet);
        if (puppet.Health != null)
        {
            // This player's own killing blow: the blow is theirs (the crowd's momentum, PlayerCombat.OnAnyDied). Only a hand in it: the kill
            // and its loot still count for them (KillCredit, read by Damageable.KillerOf), but the blow is no one's here.
            Combatant me = Player.Current != null ? Player.Current.GetComponent<Combatant>() : null;
            if (died.Killer == link.LocalId)
            {
                puppet.Health.Finish(me);
            }
            else
            {
                puppet.Health.KillCredit = puppet.HitByMe ? me : null;
                puppet.Health.Finish((Combatant)null);
                if (puppet.Health != null)
                {
                    puppet.Health.KillCredit = null;
                }
            }
        }
    }

    private void OnGone(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out CreatureIdMessage gone);
        if (byId.TryGetValue(gone.Id, out Puppet puppet))
        {
            Forget(puppet);
            if (puppet.Ai != null)
            {
                Object.Destroy(puppet.Ai.gameObject);
            }
        }
    }

    private void Forget(Puppet puppet)
    {
        byId.Remove(puppet.Id);
        if (puppet.Ai != null)
        {
            byCreature.Remove(puppet.Ai);
        }
    }

    /// <summary>An extraction beacon's alarm (a waiting spawn group) this player woke: the host's game fills it.</summary>
    public bool Wake(SpawnGroup group)
    {
        if (link == null || group == null)
        {
            return false;
        }

        string path = RaidGenerator.PathOf(group.transform);
        using var writer = CoopLink.Writer(16 + path.Length * 2);
        writer.WriteNetworkSerializable(new CreatureWakeMessage { Path = path });
        link.ToHost(CoopCreatures.WakeMessage, writer);
        return true;
    }

    /// <summary>
    /// A creature an event (or the forest's wrath) made for this player: the host's game makes it, by prefab id. A pack whose root
    /// carries no id of its own (the Misty Woods' WolfPack, the wrath's table there) is asked for member by member, each where it
    /// stands in the pack, turned with it; before, the whole wave was refused.
    /// </summary>
    public void Spawn(GameObject prefab, Vector3 position, float yaw, bool hunt)
    {
        if (link == null || prefab == null)
        {
            return;
        }

        string prefabId = prefab.TryGetComponent(out SaveableEntity entity) ? entity.PrefabId : null;
        if (!string.IsNullOrEmpty(prefabId))
        {
            Call(prefabId, position, yaw, hunt);
        }
        else if (!CallMembers(prefab, position, yaw, hunt))
        {
            Debug.LogWarning($"Co-op: '{prefab.name}' has no prefab id, so the host's game can't make it for this player.");
        }
    }

    // The creatures of a pack prefab, each by its own prefab id. False when none has one.
    private bool CallMembers(GameObject pack, Vector3 position, float yaw, bool hunt)
    {
        bool any = false;
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
        foreach (SaveableEntity member in pack.GetComponentsInChildren<SaveableEntity>(true))
        {
            Transform above = member.transform.parent;
            // A member's own saved parts (inside another member) aren't creatures of their own.
            if (string.IsNullOrEmpty(member.PrefabId) || above == null || above.GetComponentInParent<SaveableEntity>(true) != null
                || member.GetComponentInChildren<MonsterAI>(true) == null)
            {
                continue;
            }

            Vector3 offset = pack.transform.InverseTransformPoint(member.transform.position);
            Call(member.PrefabId, position + turn * offset, yaw + member.transform.localEulerAngles.y, hunt);
            any = true;
        }

        return any;
    }

    private void Call(string prefabId, Vector3 position, float yaw, bool hunt)
    {
        using var writer = CoopLink.Writer(32 + prefabId.Length * 2);
        writer.WriteNetworkSerializable(new CreatureCallMessage { PrefabId = prefabId, Position = position, Yaw = yaw, Hunt = hunt });
        link.ToHost(CoopCreatures.CallMessage, writer);
    }

    /// <summary>
    /// A sound of this world meant for the creatures (a lit beacon's call, an event's noise, the forest's hunt): the host's
    /// creatures hear it, sent by this player's avatar the way their own sounds go (NetworkPlayerAvatar.SendNoise).
    /// </summary>
    public void Hear(Vector3 position, float radius)
    {
        if (link == null || !FromHost)
        {
            return;
        }

        foreach (NetworkPlayerAvatar avatar in NetworkPlayerAvatar.All)
        {
            if (avatar != null && avatar.IsOwner)
            {
                avatar.SendNoise(position, radius);
                return;
            }
        }
    }

    // This player staggered their copy of one of the host's creatures: the host's game staggers the real one.
    private void OnStaggeredHere(MonsterAI creature, float seconds)
    {
        if (!FromHost || link == null || creature == null || !byCreature.TryGetValue(creature, out Puppet puppet))
        {
            return;
        }

        using var writer = new FastBufferWriter(16, Allocator.Temp);
        writer.WriteNetworkSerializable(new CreatureStaggerMessage { Id = puppet.Id, Seconds = seconds });
        link.ToHost(CoopCreatures.StaggerMessage, writer);
    }

    // This player's parry or crush wore a puppet's poise, which it keeps none of: the host's creature takes it (a break staggers or
    // topples it, which comes back in its poses). Before, a friend's parries never brought a great beast or a boss nearer a break.
    private void OnPoiseBlowHere(MonsterAI creature, MonsterAI.PoiseBlow blow)
    {
        if (!FromHost || link == null || creature == null || !byCreature.TryGetValue(creature, out Puppet puppet))
        {
            return;
        }

        using var writer = new FastBufferWriter(16, Allocator.Temp);
        writer.WriteNetworkSerializable(new CreaturePoiseMessage { Id = puppet.Id, Blow = (byte)blow });
        link.ToHost(CoopCreatures.PoiseMessage, writer);
    }

    // A status this player laid on a puppet (Frostbound's chill, Rootbinder's roots): the host's creature, which does the fighting,
    // takes it too. Without this a friend's status only slowed their own copy (Docs/EnchantingResearch.md #9).
    private void OnStatusHere(Damageable target, StatusEffectDefinition status, Combatant source)
    {
        if (!FromHost || link == null || target == null || status == null || source == null || !IsMine(source)
            || !target.TryGetComponent(out MonsterAI creature) || !byCreature.TryGetValue(creature, out Puppet puppet))
        {
            return;
        }

        using var writer = new FastBufferWriter(80, Allocator.Temp);
        writer.WriteNetworkSerializable(new CreatureStatusMessage { Id = puppet.Id, StatusId = new FixedString64Bytes(status.Id ?? string.Empty) });
        link.ToHost(CoopCreatures.StatusMessage, writer);
    }

    // A status the host's game laid on (or took off) one of its creatures: shown on this copy, which never ticks it.
    private void OnStatusShown(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out CreatureStatusShownMessage shown);
        if (!FromHost || !byId.TryGetValue(shown.Id, out Puppet puppet) || puppet.Health == null)
        {
            return;
        }

        StatusEffectDefinition status = StatusCatalog.ById(shown.StatusId.ToString());
        StatusEffects.Mirror(puppet.Health, status, shown.Seconds);
    }

    // Two statuses the host's game had react on one of its creatures: the reaction's look and sound on this copy.
    private void OnReactionShown(ulong sender, FastBufferReader reader)
    {
        reader.ReadNetworkSerializable(out CreatureReactionShownMessage shown);
        if (!FromHost || !byId.TryGetValue(shown.Id, out Puppet puppet) || puppet.Health == null)
        {
            return;
        }

        StatusEffectDefinition holder = StatusCatalog.ById(shown.HolderId.ToString());
        string with = shown.WithId.ToString();
        if (holder == null)
        {
            return;
        }

        foreach (StatusReaction reaction in holder.Reactions)
        {
            if (reaction != null && reaction.with != null && reaction.with.Id == with)
            {
                StatusEffects.ShowReaction(puppet.Health, holder, reaction);
                return;
            }
        }
    }


    // This player, or the companion they brought on the raid: the blows that are theirs to send. Not anyone else on their
    // side who stands in this game too (the host's residents, in a visit: the host's game counts those itself).
    private static bool IsMine(Combatant source)
    {
        if (Player.IsPlayer(source.gameObject))
        {
            return true;
        }

        // A horse this game runs (ridden, roped or kept by this player): its kicks and charges are theirs too.
        if (source.TryGetComponent(out Horse horse) && !horse.IsPuppet)
        {
            return true;
        }

        // An ancestor this player called from the Barrow (RaidOathPowers) fights for them too.
        if (source.GetComponent<AncestorShade>() != null)
        {
            return true;
        }

        RaidDirector raid = RaidDirector.Current;
        Companion mine = raid != null && raid.Companions != null ? raid.Companions.Companion : null;
        return mine != null && source.gameObject == mine.gameObject;
    }

    // A blow this player (or their companion) landed on one of the host's creatures goes to the host. A companion's blows
    // were left out before, so the one a friend brought fought the whole raid without leaving a mark.
    private void OnAnyDamaged(Damageable victim, DamageInfo damage, DamageResult result)
    {
        if (!FromHost || link == null || victim == null || damage.Source == null || !IsMine(damage.Source)
            || !victim.TryGetComponent(out MonsterAI creature) || !byCreature.TryGetValue(creature, out Puppet puppet))
        {
            return;
        }

        puppet.HitByMe = true;
        CreatureHitMessage hit = CreatureHitMessage.Of(puppet.Id, damage, result);
        // This player's fire on their copy (a pitch brazier tipped here: Burning lives on the copy, the host never sees it) wears the
        // host's poise as it would here (tenth round: a friend's brazier never doubled it); sent apart, so the host takes the larger of it
        // and its own fire's (MonsterAI.FriendPoiseWear), never both.
        if (creature.TryGetComponent(out Burning burning))
        {
            hit.PoiseWear = burning.PoiseWear;
        }

        using var writer = new FastBufferWriter(96, Allocator.Temp);
        writer.WriteNetworkSerializable(hit);
        link.ToHost(CoopCreatures.HitMessage, writer);
    }

    // Entering Play doesn't reload scripts in this project: statics carry over from the last session unless cleared.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        FromHost = false;
        CreatureSource.Remote = null;
    }
}
