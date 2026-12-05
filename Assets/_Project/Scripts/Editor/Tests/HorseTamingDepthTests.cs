using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Horses, deeper (Docs/TamingResearch_2026-12-05.md §4): herds and their lead stallion, an eye for a horse, the sentinel's warnings, and
/// lost horses kept on the Haven's ledger until a rumour finds them.
/// </summary>
public sealed class HorseTamingDepthTests
{
    private static HorseSettings Settings => HorseSettings.Current;
    private static HorseDefinition Wild => Settings.WildHorse;
    private const string LostHorseRumour = "Assets/_Project/Data/Raids/Rumours/LostHorse.asset";

    [Test]
    public void TheWildHorse_ComesInHerds_ThatItsMostCanHold()
    {
        Vector2Int herd = Wild.HerdSize;
        Assert.Greater(herd.y, 1, "the wild horse comes in herds, so taming starts with choosing");
        Assert.GreaterOrEqual(Wild.MostWild, herd.y, "its Most Wild must hold a whole herd, or the largest never comes whole");
    }

    [Test]
    public void TheLeadStallion_IsBetter_ButNeverPastABredHorsesTop()
    {
        Vector2 range = Wild.GallopSpeed;
        float low = HorseBand.Better(range.x, range, Settings.LeadBetter);
        Assert.Greater(low, range.x, "a lead stallion is better than the herd");
        float top = HorseBand.Better(range.y, range, 0.5f);
        Assert.LessOrEqual(top, range.y * 1.1f + 0.0001f, "kept within the stretch a bred horse may reach");
    }

    [Test]
    public void AnEyeForAHorse_ReadsMore_AsHorsemanshipGrows()
    {
        var stats = HorseStats.Roll(Wild, new System.Random(3));
        string novice = HorseReading.Read(stats, Wild, false, 1, Settings);
        string middling = HorseReading.Read(stats, Wild, false, Settings.ReadBestAt, Settings);
        string master = HorseReading.Read(stats, Wild, false, Settings.ReadAllAt, Settings);
        Assert.IsTrue(novice.Contains(stats.temperament.ToString()), "its nature is read at any level");
        Assert.IsFalse(novice.Contains("★"), "no numbers before Read Best At");
        Assert.AreEqual(HorseReading.MostStars, middling.Count(c => c == '★' || c == '☆'), "one number as stars at Read Best At");
        Assert.AreEqual(4 * HorseReading.MostStars, master.Count(c => c == '★' || c == '☆'), "all four from Read All At");
        Assert.IsTrue(HorseReading.Read(stats, Wild, true, 1, Settings).Contains("lead stallion"), "the herd's lead is told");
        Assert.Less(Settings.ReadBestAt, Settings.ReadAllAt, "more is read later, not sooner");
    }

    [Test]
    public void Stars_RunFromOneAtTheBottom_ToFiveAtTheTop()
    {
        Vector2 range = Wild.Stamina;
        Assert.AreEqual(1, HorseReading.Stars(range.x, range));
        Assert.AreEqual(HorseReading.MostStars, HorseReading.Stars(range.y, range));
        Assert.AreEqual(HorseReading.MostStars, HorseReading.Stars(range.y * 1.1f, range), "a bred horse past the top is still five");
    }

    [Test]
    public void ASentinel_WarnsOnlyOfWhatHasntNoticedAnyone()
    {
        Assert.IsTrue(HorseSentinel.Unnoticing(MonsterAI.State.Idle));
        Assert.IsTrue(HorseSentinel.Unnoticing(MonsterAI.State.Investigating));
        Assert.IsFalse(HorseSentinel.Unnoticing(MonsterAI.State.Chasing), "a hunter is already seen");
        Assert.IsFalse(HorseSentinel.Unnoticing(MonsterAI.State.Attacking));
        Assert.IsFalse(HorseSentinel.Watches(Settings.SentinelBond - 1f, Settings));
        Assert.IsTrue(HorseSentinel.Watches(Settings.SentinelBond, Settings));
        Assert.Greater(Settings.FaithfulBond, Settings.SentinelBond, "never left behind is the last thing a bond gives");
    }

    [Test]
    public void TheLedger_SeeksWhoIsLostLongest_NotOneOnItsWayHome()
    {
        var home = new SettlementState();
        Assert.IsNull(home.LostBeastOf(BeastKind.Horse));
        var recent = new LostBeast { prefabId = "a", name = "Sleet", lostAt = 5 };
        var longest = new LostBeast { prefabId = "b", name = "Ash", lostAt = 2 };
        var walking = new LostBeast { prefabId = "c", name = "Fern", lostAt = 0, comingHome = true };
        var hound = new LostBeast { kind = BeastKind.Hound, prefabId = "hound", name = "Geri", lostAt = 1 };
        home.AddLostBeast(recent);
        home.AddLostBeast(longest);
        home.AddLostBeast(walking);
        home.AddLostBeast(hound);
        Assert.AreSame(longest, home.LostBeastOf(BeastKind.Horse), "the horse lost longest, never one already coming home, never another kind");
        Assert.AreSame(hound, home.LostBeastOf(BeastKind.Hound));
        home.RemoveLostBeast(longest);
        Assert.AreSame(recent, home.LostBeastOf(BeastKind.Horse));
    }

    [Test]
    public void TheLostHorsesRumour_ComesUpOnlyWhileOneIsLost_AndNamesIt()
    {
        var rumour = AssetDatabase.LoadAssetAtPath<RaidRumourDefinition>(LostHorseRumour);
        Assert.IsNotNull(rumour, LostHorseRumour);
        Assert.IsTrue(rumour.SeeksLostBeast);
        var home = new SettlementState();
        Assert.IsFalse(rumour.CanComeUp(null, home, null), "nothing lost, nothing to seek");
        home.AddLostBeast(new LostBeast { prefabId = "x", name = "Sleet" });
        Assert.IsTrue(rumour.CanComeUp(null, home, null));
        StringAssert.Contains("Sleet", rumour.BriefingFor(home));
        Assert.IsTrue(rumour.Site.OnStart.Any(outcome => outcome is StandLostBeastOutcome), "its site stands the lost horse there");

        // Every rumour that seeks a lost animal stands that same kind at its site (the kind is written on both).
        int seekers = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:RaidRumourDefinition"))
        {
            var seeker = AssetDatabase.LoadAssetAtPath<RaidRumourDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (seeker == null || !seeker.SeeksLostBeast)
            {
                continue;
            }

            seekers++;
            var stand = seeker.Site.OnStart.OfType<StandLostBeastOutcome>().FirstOrDefault();
            Assert.IsNotNull(stand, $"{seeker.name} stands its animal at its site");
            Assert.AreEqual(seeker.LostBeastKind, stand.Kind, $"{seeker.name} seeks one kind and stands another");
        }

        Assert.GreaterOrEqual(seekers, 2, "the lost horse and the lost hound");

        int pools = AssetDatabase.FindAssets("t:RaidDefinition").Select(guid => AssetDatabase.LoadAssetAtPath<RaidDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
            .Count(raid => raid != null && raid.GetSystem<RaidRumoursSystem>() != null && raid.GetSystem<RaidRumoursSystem>().Pool.Contains(rumour));
        Assert.Greater(pools, 0, "some raid can lead to a lost horse");
    }
}
