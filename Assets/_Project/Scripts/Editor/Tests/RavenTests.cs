using NUnit.Framework;
using UnityEngine;

/// <summary>The player's raven (Docs/TamingResearch_2026-12-05.md §5.1): courted a share an outing, and what its bond opens.</summary>
public sealed class RavenTests
{
    private static BeastSettings Settings => BeastSettings.Current;

    [Test]
    public void TheRaven_IsCourtedOneShareAnOuting_UntilItStays()
    {
        var raven = new RavenRecord();
        int needed = Settings.GiftsToTame;
        Assert.Greater(needed, 1, "courting takes more than one outing");
        Assert.IsFalse(RavenRules.Give(raven, "raid:1", Settings));
        Assert.IsFalse(RavenRules.TakesAShare(raven, "raid:1"), "one share an outing");
        Assert.IsFalse(RavenRules.Give(raven, "raid:1", Settings));
        Assert.AreEqual(1, raven.gifts, "a second share the same outing isn't counted");

        bool tamed = false;
        for (int outing = 2; outing <= needed; outing++)
        {
            tamed = RavenRules.Give(raven, "raid:" + outing, Settings);
        }

        Assert.IsTrue(tamed, "the last share makes it the player's");
        Assert.IsTrue(raven.tamed);
        Assert.IsFalse(string.IsNullOrWhiteSpace(raven.name), "it has a name once it is theirs");
        Assert.IsFalse(RavenRules.TakesAShare(raven, "raid:99"), "a tamed raven isn't courted again");
    }

    [Test]
    public void AnOuting_IsARaid_OrADayAtHome()
    {
        Assert.AreNotEqual(RavenRules.OutingKey(true, 4, 9.5f), RavenRules.OutingKey(true, 5, 9.5f), "each raid is its own outing");
        Assert.AreEqual(RavenRules.OutingKey(false, 4, 9.1f), RavenRules.OutingKey(false, 4, 9.9f), "the same day at home is one outing");
        Assert.AreNotEqual(RavenRules.OutingKey(false, 4, 9.9f), RavenRules.OutingKey(false, 4, 10.1f));
    }

    [Test]
    public void ItsBond_GrowsWithFlights_AndOpensMoreAsItGrows()
    {
        var raven = new RavenRecord { tamed = true };
        RavenRules.Flown(raven, Settings);
        Assert.AreEqual(1, raven.flights);
        Assert.AreEqual(Settings.BondPerFlight, raven.bond, 0.001f);
        raven.bond = RavenRules.MostBond;
        RavenRules.Flown(raven, Settings);
        Assert.AreEqual(RavenRules.MostBond, raven.bond, 0.001f, "bond stops at its most");

        Assert.Less(Settings.KeenEyeBond, Settings.WatchBond, "Keen Eye, then Watch, then Dive");
        Assert.Less(Settings.WatchBond, Settings.DiveBond);
        Assert.IsFalse(RavenRules.Dives(Settings.DiveBond - 1f, Settings));
        Assert.IsTrue(RavenRules.Dives(Settings.DiveBond, Settings));
        Assert.IsFalse(RavenRules.HasKeenEye(0f, Settings), "a new raven only circles and shows");
    }

    [Test]
    public void AFlight_GoesWherePointed_ButNoFartherThanItsReach()
    {
        Vector3 player = new Vector3(10f, 2f, 10f);
        Vector3 near = RavenRules.Target(player, new Vector3(30f, 5f, 10f), 120f);
        Assert.AreEqual(30f, near.x, 0.001f, "a spot within reach is flown to");
        Vector3 far = RavenRules.Target(player, new Vector3(510f, 5f, 10f), 120f);
        Assert.AreEqual(130f, far.x, 0.001f, "a farther one is brought in to its reach");
        Assert.AreEqual(10f, far.z, 0.001f);
    }

    [Test]
    public void ANearPoint_SendsItOnToItsFullReach_AFarOneAsPointed()
    {
        Vector3 player = Vector3.zero;
        Vector3 near = RavenRules.FlyOn(player, new Vector3(0f, 0f, Settings.NearPoint * 0.5f), Settings.NearPoint, Settings.RavenReach);
        Assert.AreEqual(Settings.RavenReach, near.z, 0.01f, "under the close camera a point 20 m off means 'that way'");
        Vector3 far = new Vector3(0f, 0f, Settings.NearPoint + 5f);
        Assert.AreEqual(far, RavenRules.FlyOn(player, far, Settings.NearPoint, Settings.RavenReach), "a far point is flown to as it is");
        Assert.Less(Settings.NearPoint, Settings.RavenReach);
        Assert.GreaterOrEqual(Settings.MapReach, Settings.RavenReach, "the map reaches at least as far as pointing");
    }

    [Test]
    public void Watch_CallsOnlyWhatComesFromBehind()
    {
        Vector3 looking = Vector3.forward;
        Assert.IsTrue(RavenRules.IsBehind(Vector3.back * 10f, looking, Settings.WatchAngle));
        Assert.IsFalse(RavenRules.IsBehind(Vector3.forward * 10f, looking, Settings.WatchAngle), "what is in front is seen");
        Assert.IsFalse(RavenRules.IsBehind(Vector3.right * 10f + Vector3.forward * 2f, looking, Settings.WatchAngle), "to the side and a little ahead is seen");
    }

    [Test]
    public void TheRavenPrefab_CanBeCourted_AndDrawn()
    {
        RavenFlight prefab = Settings.RavenPrefab;
        Assert.IsNotNull(prefab, "BeastSettings names the raven");
        Assert.IsNotNull(prefab.GetComponent<RavenVisitor>(), "it can be left a share");
        Assert.IsNotNull(prefab.GetComponent<Interactable>());
        var renderer = prefab.GetComponent<ParticleSystemRenderer>();
        Assert.IsNotNull(renderer != null ? renderer.sharedMaterial : null, "it is drawn with the flocks' bird sheet");
        Assert.IsNull(prefab.GetComponent<Birds>(), "it is one bird, not a flock");
    }

    [Test]
    public void TheRavenEyeRing_WidensItsCircle_OnlyWhileWorn()
    {
        BeastSettings settings = BeastSettings.Current;
        Assert.AreEqual(settings.RevealRadius, RavenRules.RevealRadius(settings, false));
        Assert.Greater(RavenRules.RevealRadius(settings, true), settings.RevealRadius * 1.2f, "the ring widens it");
        Assert.IsFalse(RavenRules.Wears(null, settings.RavenEyeRing));
        Assert.Less(RavenRules.Cooldown(settings, true), RavenRules.Cooldown(settings, false), "worn, it rests less between flights");
        Assert.AreEqual(settings.Cooldown, RavenRules.Cooldown(settings, false));
        ItemDefinition ring = settings.RavenEyeRing;
        Assert.IsNotNull(ring);
        Assert.AreEqual(ring, settings.RavenEyeRingRecipe.Output);
        Assert.AreEqual(CraftingStationType.Tannery, settings.RavenEyeRingRecipe.Station);
        Assert.IsFalse(settings.RavenEyeRingRecipe.KnownFromStart, "learnt with the raven");
    }
}
