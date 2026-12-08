using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The Haven's oaths (Docs/HavenOaths_2026-12-08.md): two a rank from Homestead, each opening a building of its own; the oath waiting is
/// the lowest rank's, one sworn closes its pair and they are saved; an oath's strength is its building's tier; and the rules each oath
/// works by: doves' loads, the seekers' finds, the briar's ward line and seeds, the Norns' draw, the drill, the straw warrior's tally,
/// the sagas' deeds, the leader's word.
/// </summary>
public sealed class HavenOathsTests
{
    private static ContentDatabase Content => Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);

    private static HavenOathDefinition[] PairAt(int rank) => HavenSettings.Current.Ranks[rank].oaths;

    [Test]
    public void EveryRankFromHomestead_OffersTwoOaths_EachOpeningItsOwnBuilding()
    {
        HavenSettings settings = HavenSettings.Current;
        var ids = new HashSet<string>();
        for (int rank = 1; rank < settings.Ranks.Count; rank++)
        {
            HavenOathDefinition[] pair = PairAt(rank);
            Assert.AreEqual(2, pair.Length, $"{settings.Ranks[rank].name} offers two oaths");
            Assert.IsFalse(string.IsNullOrWhiteSpace(settings.Ranks[rank].oathQuestion), $"{settings.Ranks[rank].name} asks its question");
            foreach (HavenOathDefinition oath in pair)
            {
                Assert.IsNotNull(oath);
                Assert.IsTrue(ids.Add(oath.Id), $"{oath.Id} is one oath");
                Assert.IsNotNull(oath.Building, $"{oath.DisplayName} raises a building (a choice of buildings, the user's ask)");
                Assert.AreSame(oath, oath.Building.RequiredOath, $"{oath.Building.DisplayName} can only be built where its oath was sworn");
                Assert.IsNotNull(oath.Building.Prefab, $"{oath.Building.DisplayName} has its prefab");
                Assert.IsNotNull(oath.Building.Prefab.GetComponent<OathBuilding>(), $"{oath.Building.DisplayName} shows what it does when used");
                Assert.AreSame(oath, oath.Building.Prefab.GetComponent<OathBuilding>().Oath);
                Assert.IsNotNull(UIStyle.Current.Icon(oath.Icon), $"{oath.DisplayName}'s icon {oath.Icon} is in the UI style");
                Assert.GreaterOrEqual(oath.Does.Length, 2, $"{oath.DisplayName} says what it lets the player do");
                foreach (string row in oath.Does)
                {
                    int bar = row.IndexOf('|');
                    Assert.Greater(bar, 0, $"\"{row}\" leads with its icon");
                    Assert.IsNotNull(UIStyle.Current.Icon(row.Substring(0, bar)), $"\"{row}\"'s icon is in the UI style");
                }
            }
        }

        foreach (string id in new[] { OathSettings.Dovecote, OathSettings.SeekersLodge, OathSettings.SparringRing, OathSettings.BriarWard,
                     OathSettings.NornsWell, OathSettings.MeadHall, OathSettings.HearthTree, OathSettings.Barrow })
        {
            Assert.IsNotNull(HavenOaths.Find(id, settings), $"the code's oath {id} is in the ranks");
        }
    }

    [Test]
    public void TheOathWaiting_IsTheLowestRanks_AndOneSwornClosesItsPair_AndIsSaved()
    {
        HavenSettings settings = HavenSettings.Current;
        var home = new SettlementState();
        Assert.AreEqual(-1, HavenOaths.Waiting(home, settings), "the camp swears nothing");

        home.ReachHavenRank(2);
        Assert.AreEqual(1, HavenOaths.Waiting(home, settings), "Homestead's oath first, though the Haven is a Hamlet");
        home.AddOath(PairAt(1)[1].Id);
        Assert.AreEqual(2, HavenOaths.Waiting(home, settings), "then the Hamlet's");
        Assert.IsFalse(HavenOaths.IsSworn(home, PairAt(1)[0].Id), "the other of the pair is gone");
        Assert.AreSame(PairAt(1)[1], HavenOaths.SwornAt(home, settings, 1));
        CollectionAssert.AreEqual(PairAt(2), HavenOaths.Offered(home, settings));

        home.AddOath(PairAt(2)[0].Id);
        Assert.AreEqual(-1, HavenOaths.Waiting(home, settings), "nothing waits until the next rank");

        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), Content);
        CollectionAssert.AreEqual(home.Oaths, back.Oaths);
    }

    [Test]
    public void AnOathsStrength_IsItsBuildingsTier_AndOnlyWhereItWasSworn()
    {
        HavenSettings settings = HavenSettings.Current;
        HavenOathDefinition dovecote = HavenOaths.Find(OathSettings.Dovecote, settings);
        var home = new SettlementState();
        home.NoteBuilt(dovecote.Building, 2);
        Assert.AreEqual(0, HavenOaths.TierIn(home, OathSettings.Dovecote, settings), "a building standing without its oath gives nothing");
        home.AddOath(dovecote.Id);
        Assert.AreEqual(2, HavenOaths.TierIn(home, OathSettings.Dovecote, settings));
        Assert.AreEqual(0, HavenOaths.TierIn(new SettlementState { }, OathSettings.Dovecote, settings));
        Assert.Greater(OathSettings.Current.DovesAt(2), OathSettings.Current.DovesAt(1), "the second loft adds a dove");
        Assert.AreEqual(0, OathSettings.Current.DovesAt(0));
    }

    [Test]
    public void ADove_CarriesAsMuchOfAStackAsItsLoad()
    {
        ItemDefinition heavy = Content.Items.First(item => item != null && item.Weight >= 1f && item.Stackable && item.MaximumStack >= 20);
        int fits = Mathf.FloorToInt(10f / heavy.Weight + 0.0001f);
        Assert.AreEqual(Mathf.Min(20, fits), RaidOathPowers.Carried(new ItemStack(heavy, 20), 10f));
        Assert.AreEqual(1, RaidOathPowers.Carried(new ItemStack(heavy, 1), 1000f), "never more than there is");
        Assert.AreEqual(0, RaidOathPowers.Carried(ItemStack.Empty, 10f));
    }

    [Test]
    public void ADove_LeavesKeepsakesAndTheOathsOwnThings()
    {
        ItemDefinition keepsake = Content.Items.First(item => item != null && item.IsKeepsake);
        ItemDefinition plain = Content.Items.First(item => item != null && !item.IsKeepsake && !item.IsOathItem);
        Assert.IsFalse(RaidOathPowers.Sendable(keepsake), "a keepsake or a quest's thing comes home by hand");
        Assert.IsFalse(RaidOathPowers.Sendable(OathSettings.Current.AncestorHorn), "the Barrow's horns are the raid's own");
        Assert.IsTrue(RaidOathPowers.Sendable(plain));
    }

    [Test]
    public void TheSeekers_LeaveOnlyWhatALostOneTookFromThisDeath()
    {
        ItemDefinition[] items = Content.Items.Where(item => item != null && item.Stackable).Take(2).ToArray();
        var before = new Dictionary<ItemDefinition, int> { { items[0], 3 } };
        var after = new Dictionary<ItemDefinition, int> { { items[0], 3 }, { items[1], 2 } };
        HashSet<ItemDefinition> taken = SeekersLodge.TakenSince(before, after);
        CollectionAssert.AreEquivalent(new[] { items[1] }, taken, "what the Lost carried before this death isn't held against the seekers");
        CollectionAssert.AreEquivalent(new[] { items[0] }, SeekersLodge.TakenSince(before, new Dictionary<ItemDefinition, int> { { items[0], 5 } }));
    }

    [Test]
    public void TheSeekers_FindAShareOfEachLostStack_ButNotWhatTheLostCarryOff()
    {
        ItemDefinition[] items = Content.Items.Where(item => item != null && item.Stackable).Take(2).ToArray();
        var lost = new List<ItemStack> { new ItemStack(items[0], 10), new ItemStack(items[1], 4) };
        List<ItemStack> found = SeekersLodge.Recover(lost, 0.5f, () => 0f);
        Assert.AreEqual(5, found.First(s => s.Item == items[0]).Count);
        Assert.AreEqual(2, found.First(s => s.Item == items[1]).Count);

        List<ItemStack> spared = SeekersLodge.Recover(lost, 0.5f, () => 0f, new HashSet<ItemDefinition> { items[0] });
        Assert.IsFalse(spared.Any(s => s.Item == items[0]), "what a Lost One carries off is theirs to win back");
        Assert.IsEmpty(SeekersLodge.Recover(lost, 0f, () => 0.99f), "no Lodge, nothing found");
        Assert.LessOrEqual(SeekersLodge.Recover(lost, 0.5f, () => 0.99f).Sum(s => s.Count), lost.Sum(s => s.Count), "never more than was lost");
    }

    [Test]
    public void TheBriarWard_CatchesInsideTheWard_AndTheGroveKeepsItsSeeds()
    {
        Assert.IsTrue(BriarWard.Inside(new Vector3(3f, 10f, 4f), Vector3.zero, 5f), "height doesn't matter, the ground distance does");
        Assert.IsFalse(BriarWard.Inside(new Vector3(4f, 0f, 4f), Vector3.zero, 5f));
        Assert.AreEqual(BriarWard.SeedsATier, BriarWard.SeedsGrown(1, 0));
        Assert.AreEqual(0, BriarWard.SeedsGrown(1, BriarWard.SeedsATier + 3), "a full store grows none");
        Assert.AreEqual(BriarWard.SeedsATier * 2 - 1, BriarWard.SeedsGrown(2, 1));
        Assert.AreEqual(0, BriarWard.SeedsGrown(0, 0), "no grove, no seeds");
    }

    [Test]
    public void TheWell_DrawsDifferentFates_TheSameForAHomecoming_EachAGiftAndACost()
    {
        IReadOnlyList<RaidModifierDefinition> fates = OathSettings.Current.Fates;
        int shown = OathSettings.Current.FatesShown;
        Assert.Greater(fates.Count, shown, "more fates than are shown, so homecomings differ");
        List<RaidModifierDefinition> first = NornsWell.Draw(fates, shown, 7);
        Assert.AreEqual(shown, first.Distinct().Count(), "three different fates");
        CollectionAssert.AreEqual(first, NornsWell.Draw(fates, shown, 7), "the same homecoming shows the same");
        Assert.IsTrue(Enumerable.Range(8, 6).Any(seed => !NornsWell.Draw(fates, shown, seed).SequenceEqual(first)), "another homecoming, other fates");

        foreach (RaidModifierDefinition fate in fates)
        {
            Assert.IsTrue(NornsWell.IsFate(fate));
            bool gift = false, cost = false;
            foreach (RaidStatModifier effect in fate.Effects)
            {
                // Good for the player: more time, more loot; less extraction time, enemy health or power, elites, pressure.
                bool more = effect.Value > 0f;
                bool good = effect.Stat == RaidStat.Duration || effect.Stat == RaidStat.LootQuantity ? more : !more;
                gift |= good;
                cost |= !good;
            }

            Assert.IsTrue(gift && cost, $"{fate.DisplayName} gives something and costs something");
        }
    }

    [Test]
    public void TheDrill_GrowsWithTheRing_AndTheStrawWarriorKeepsADamageASecondTally()
    {
        Assert.AreEqual(0f, SparringRing.DrillPractice(0, 100f, 0.3f), "no Ring, no drill");
        Assert.AreEqual(2f * SparringRing.DrillPractice(1, 100f, 0.3f), SparringRing.DrillPractice(2, 100f, 0.3f), 0.001f);
        Assert.Less(SparringRing.DrillPractice(1, 100f, OathSettings.Current.DrillShare), 100f, "a dawn's drill is less than a raid along");
        Assert.AreEqual(50f, SparringDummy.PerSecond(100f, 10f, 12f), 0.001f);
        Assert.AreEqual(30f, SparringDummy.PerSecond(30f, 10f, 10f), 0.001f, "a single blow counts over a second, not over nothing");
    }

    [Test]
    public void ASaga_IsSungForItsDeed()
    {
        SagaDefinition slaying = OathSettings.Current.Sagas.First(s => s != null && s.Deed == SagaDeed.Slay && s.Creatures.Count > 0);
        var progress = new CharacterProgress();
        var home = new SettlementState();
        for (int i = 0; i < slaying.Count - 1; i++)
        {
            progress.NoteSlain(slaying.Creatures[0].Id);
        }

        Assert.IsFalse(MeadHallSagas.IsEarned(slaying, progress, home), "one short");
        progress.NoteSlain(slaying.Creatures[slaying.Creatures.Count - 1].Id);
        Assert.IsTrue(MeadHallSagas.IsEarned(slaying, progress, home), "any of its creatures count");
        Assert.Greater(slaying.Bane, 0f, "a slaying saga bites its foes");

        SagaDefinition homeward = OathSettings.Current.Sagas.First(s => s != null && s.Deed == SagaDeed.QuickReturns);
        progress.Journal.AddRaid(new RaidRecord { Raid = "Misty Woods", Extracted = true, Seconds = homeward.Seconds + 1 });
        progress.Journal.AddRaid(new RaidRecord { Raid = "Misty Woods", Extracted = false, Seconds = 10 });
        progress.Journal.AddRaid(new RaidRecord { Raid = "Misty Woods", Extracted = true, Seconds = homeward.Seconds - 1 });
        Assert.AreEqual(1, MeadHallSagas.Done(homeward, progress, home), "only quick ways home count, and only ways home");

        foreach (SagaDefinition saga in OathSettings.Current.Sagas)
        {
            Assert.IsTrue(saga.Bane > 0f || saga.Bonuses.Count > 0, $"{saga.DisplayName} gives something");
            Assert.IsNotNull(UIStyle.Current.Icon(saga.Icon), $"{saga.DisplayName}'s icon is in the UI style");
        }
    }

    [Test]
    public void TheLeadersWord_NamesTheBestAndTheWorst()
    {
        var scores = new Dictionary<HavenAspect, float>
        {
            { HavenAspect.Rest, 0.5f }, { HavenAspect.Defence, 0.9f }, { HavenAspect.Craft, 0.2f }, { HavenAspect.People, 0.5f }, { HavenAspect.Portal, 0.6f },
        };
        HavenAppraisal.BestAndWorst(scores, out HavenAspect best, out HavenAspect worst);
        Assert.AreEqual(HavenAspect.Defence, best);
        Assert.AreEqual(HavenAspect.Craft, worst);
        Assert.AreEqual(1f, HavenAppraisal.Against(5f, 3f));
        Assert.AreEqual(0.5f, HavenAppraisal.Against(1f, 2f), 0.001f);
        foreach (HavenAspect aspect in System.Enum.GetValues(typeof(HavenAspect)))
        {
            HavenSettings.AppraisalLines lines = HavenSettings.Current.Appraisal.FirstOrDefault(l => l.aspect == aspect);
            Assert.IsNotNull(lines, $"the leader has words for {aspect}");
            Assert.IsFalse(string.IsNullOrWhiteSpace(lines.good) || string.IsNullOrWhiteSpace(lines.lacking));
        }
    }
}
