using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>The Haven's hound (Docs/TamingResearch_2026-12-05.md §5.2): a pup that grows up over raids, its bond's orders, the raid's end,
/// and the rumours that lead to a den or to a lost hound.</summary>
public sealed class HoundTests
{
    private static BeastSettings Settings => BeastSettings.Current;
    private const string Rumours = "Assets/_Project/Data/Raids/Rumours/";

    [Test]
    public void APup_GrowsUpOverItsRaids_ThenGoesAlong()
    {
        HoundRecord pup = HoundRules.NewPup(Settings);
        Assert.IsTrue(pup.owned);
        Assert.IsFalse(pup.IsGrown, "a pup comes home small");
        Assert.IsFalse(HoundRules.GoesAlong(pup), "a pup stays home");
        for (int raid = 1; raid < Settings.RaidsToGrow; raid++)
        {
            HoundRules.AfterRaid(pup, false, Settings);
            Assert.IsFalse(pup.IsGrown, $"not grown after {raid} raids");
        }

        HoundRules.AfterRaid(pup, false, Settings);
        Assert.IsTrue(pup.IsGrown, $"grown after {Settings.RaidsToGrow} raids");
        Assert.IsTrue(HoundRules.GoesAlong(pup));
        float bond = pup.bond;
        HoundRules.AfterRaid(pup, true, Settings);
        Assert.Greater(pup.bond, bond, "a raid along makes it fonder");
    }

    [Test]
    public void AHoundLeftHome_DoesntGoAlong_AndTheJournalSaysSo()
    {
        HoundRecord hound = HoundRules.NewPup(Settings);
        hound.growth = 1f;
        Assert.IsTrue(HoundRules.GoesAlong(hound));
        hound.staysHome = true;
        Assert.IsFalse(HoundRules.GoesAlong(hound), "left at home by the player");

        var home = new SettlementState();
        home.SetHound(hound);
        HavenShelf shelf = AnimalJournal.Shelf(new CharacterProgress(), home, home);
        Assert.IsNotNull(shelf, "a hound puts the shelf in the journal");
        HavenEntry entry = shelf.Entries.Find(e => Equals(e.Key, "animal:hound"));
        Assert.IsNotNull(entry);
        HavenAction toggle = entry.Actions.Count > 1 ? entry.Actions[0] : null;
        Assert.IsNotNull(toggle, "it can be taken along again from its entry");
        toggle.Run();
        Assert.IsFalse(home.Hound.staysHome, "the entry's action takes the Haven's hound along again");
        Assert.IsTrue(HoundRules.GoesAlong(home.Hound));
    }

    [Test]
    public void TheJournal_ShowsNoAnimalsShelf_BeforeThereIsAny()
    {
        Assert.IsNull(AnimalJournal.Shelf(new CharacterProgress(), new SettlementState()));
    }

    [Test]
    public void BroughtOut_MeansUpAndNearAtAnExtraction()
    {
        Assert.IsTrue(HoundRules.Brought(true, true, true));
        Assert.IsFalse(HoundRules.Brought(false, true, true), "a failed raid brings nothing out");
        Assert.IsFalse(HoundRules.Brought(true, false, true), "down");
        Assert.IsFalse(HoundRules.Brought(true, true, false), "far off");
    }

    [Test]
    public void AHoundsName_FitsItsCoopMessage_ByBytesNotLetters()
    {
        string long_ = "Ærefrykt-Østerdølen-Åsmund-Bjørn";
        string clipped = HoundPose.ClipName(long_);
        Assert.LessOrEqual(System.Text.Encoding.UTF8.GetByteCount(clipped), Unity.Collections.FixedString32Bytes.UTF8MaxLengthInBytes);
        Assert.IsTrue(long_.StartsWith(clipped), "only cut from the end");
        Assert.DoesNotThrow(() => new Unity.Collections.FixedString32Bytes(clipped), "it fits the message");
        Assert.AreEqual("Geri", HoundPose.ClipName("Geri"), "a short name is left whole");
    }

    [Test]
    public void APat_CountsOnceADay()
    {
        var hound = new HoundRecord { owned = true };
        Assert.IsTrue(HoundRules.Pat(hound, 3.2f, Settings));
        Assert.IsFalse(HoundRules.Pat(hound, 3.9f, Settings), "the same day again");
        Assert.IsTrue(HoundRules.Pat(hound, 4.1f, Settings));
        Assert.AreEqual(2f * Settings.HoundBondPerPat, hound.bond, 0.001f);
    }

    [Test]
    public void ItsBond_OpensFetchTrackAndHold_InThatOrder()
    {
        Assert.Less(Settings.FetchBond, Settings.TrackBond);
        Assert.Less(Settings.TrackBond, Settings.HoldBond);
        Assert.Less(Settings.HoldBond, Settings.HoundFaithfulBond, "never lost is the last thing a bond gives");
        Assert.IsFalse(HoundRules.Fetches(Settings.FetchBond - 1f, Settings));
        Assert.IsTrue(HoundRules.Fetches(Settings.FetchBond, Settings));
    }

    [Test]
    public void TheRaidsEnd_BringsItHome_WheneverItIsUp_AsACompanion_AndAlwaysWhenFaithful()
    {
        // The user, 2026-12-10 (answer 21): the hound follows the companion's rule, a fall or a quit included.
        Assert.IsTrue(Settings.HoundFindsItsWayHome, "the game's hound follows the companion's rule");
        float bond = Settings.HoundFaithfulBond - 1f;
        int ends = 0;
        foreach (bool extracted in new[] { true, false })
        {
            foreach (bool near in new[] { true, false })
            {
                string how = $"extracted {extracted}, near {near}";
                Assert.IsTrue(HoundRules.ComesHome(extracted, true, near, bond, Settings), "up when the raid ends: home, " + how);
                Assert.IsFalse(HoundRules.ComesHome(extracted, false, near, bond, Settings), "down when the raid ends: lost, " + how);
                Assert.IsTrue(HoundRules.ComesHome(extracted, false, near, Settings.HoundFaithfulBond, Settings), "faithful: always, " + how);
                ends++;
            }
        }

        Assert.Greater(ends, 0);
    }

    [Test]
    public void AFoundHound_ComesHomeAsAFoundCompanion_FollowingAndUpWhenThePlayerGetsOut_HoweverFarBehind()
    {
        Assert.IsTrue(HoundRules.FoundComesHome(true, true, true, true, Settings));
        Assert.IsTrue(HoundRules.FoundComesHome(true, true, true, false, Settings), "far behind, still following: home");
        Assert.IsFalse(HoundRules.FoundComesHome(false, true, true, true, Settings), "a failed raid: still out there");
        Assert.IsFalse(HoundRules.FoundComesHome(true, true, false, true, Settings), "down: still out there");
        Assert.IsFalse(HoundRules.FoundComesHome(true, false, true, true, Settings), "never called: left where it stood");
    }

    [Test]
    public void TheOldRule_IsStillThere_HomeOnlyUpAndNearAtAnExtraction()
    {
        BeastSettings old = Object.Instantiate(Settings);
        try
        {
            var data = new SerializedObject(old);
            data.FindProperty("houndFindsItsWayHome").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
            float bond = old.HoundFaithfulBond - 1f;
            Assert.IsTrue(HoundRules.ComesHome(true, true, true, bond, old));
            Assert.IsFalse(HoundRules.ComesHome(true, false, true, bond, old), "down when the raid ends: lost");
            Assert.IsFalse(HoundRules.ComesHome(true, true, false, bond, old), "far from the player: lost");
            Assert.IsFalse(HoundRules.ComesHome(false, true, true, bond, old), "a failed raid: lost");
            Assert.IsTrue(HoundRules.ComesHome(false, false, false, old.HoundFaithfulBond, old), "a faithful hound always finds its way");
            Assert.IsTrue(HoundRules.FoundComesHome(true, true, true, true, old));
            Assert.IsFalse(HoundRules.FoundComesHome(true, true, true, false, old), "a found one far behind: left out there");
        }
        finally
        {
            Object.DestroyImmediate(old);
        }
    }

    [Test]
    public void Tracking_LeadsAStepAlongThePath()
    {
        var corners = new[] { Vector3.zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 10f) };
        Vector3 ahead = Hound.AlongPath(corners, 7f);
        Assert.AreEqual(4f, ahead.x, 0.001f, "round the first corner");
        Assert.AreEqual(3f, ahead.z, 0.001f);
        Assert.AreEqual(corners[2], Hound.AlongPath(corners, 50f), "no farther than the trail's end");
    }

    [Test]
    public void TheDen_IsSoughtOnlyWhileTheHavenHasNoHound()
    {
        var den = AssetDatabase.LoadAssetAtPath<RaidRumourDefinition>(Rumours + "WolfDen.asset");
        Assert.IsNotNull(den);
        Assert.IsTrue(den.WantsHound);
        var home = new SettlementState();
        for (int i = 0; i < 3; i++)
        {
            home.RecordExtraction();
        }

        Assert.IsTrue(den.CanComeUp(null, home, null), "no hound: a den may be found");
        home.SetHound(HoundRules.NewPup(Settings));
        Assert.IsFalse(den.CanComeUp(null, home, null), "a hound at home: no den");
        home.SetHound(null);
        home.AddLostBeast(new LostBeast { kind = BeastKind.Hound, prefabId = "hound", name = "Geri" });
        Assert.IsTrue(home.HasHound, "one lost out there is still the Haven's");
        Assert.IsFalse(den.CanComeUp(null, home, null), "lost, it is sought, not replaced");
        Assert.IsTrue(den.Site.OnStart.Count > 0, "the den has its pup");
    }

    [Test]
    public void ALostHound_IsSoughtByItsOwnRumour_NotTheHorses()
    {
        var hound = AssetDatabase.LoadAssetAtPath<RaidRumourDefinition>(Rumours + "LostHound.asset");
        var horse = AssetDatabase.LoadAssetAtPath<RaidRumourDefinition>(Rumours + "LostHorse.asset");
        var home = new SettlementState();
        home.AddLostBeast(new LostBeast { kind = BeastKind.Hound, prefabId = "hound", name = "Geri" });
        Assert.IsTrue(hound.CanComeUp(null, home, null));
        StringAssert.Contains("Geri", hound.BriefingFor(home));
        Assert.IsFalse(horse.CanComeUp(null, home, null), "a horse's words aren't said of a hound");
    }

    [Test]
    public void TheHoundPrefab_IsOnThePlayersSide_AndNoMonster()
    {
        Hound prefab = Settings.HoundPrefab;
        Assert.IsNotNull(prefab, "BeastSettings names the hound");
        Assert.AreEqual(Faction.Ally, prefab.GetComponent<Combatant>().Faction);
        Assert.IsNull(prefab.GetComponent<MonsterAI>(), "it is not a monster: nothing counts it as a kill or a creature met");
        Assert.IsNull(prefab.GetComponent<LootOnDeath>());
        Assert.IsNotNull(prefab.GetComponentInChildren<Animator>(), "it moves on the wolf's clips");
    }

    [Test]
    public void TheHarness_MakesAGrownHoundTougher_AndItsEntrySaysSo()
    {
        HoundRecord hound = HoundRules.NewPup(Settings);
        hound.growth = 1f;
        float bare = HoundRules.MaxHealth(hound, 1f, Settings);
        Assert.AreEqual(0f, HoundRules.Armour(hound, Settings), "no armour without the harness");
        var home = new SettlementState();
        home.SetHound(hound);
        HavenEntry entry = AnimalJournal.Shelf(new CharacterProgress(), home, home).Entries.Find(e => Equals(e.Key, "animal:hound"));
        HavenDetail gear = entry.Details.Find(d => d.Heading == "Gear");
        Assert.IsNotNull(gear, "the entry names the harness");
        StringAssert.Contains("Hunter's Lodge", gear.Body, "unharnessed: where it is made");

        home.Hound.harnessed = true;
        Assert.Greater(HoundRules.MaxHealth(home.Hound, 1f, Settings), bare * 1.2f, "the harness adds health");
        Assert.Greater(HoundRules.Armour(home.Hound, Settings), 0f, "and armour");
        Assert.Less(HoundRules.MaxHealth(home.Hound, Settings.PupSize, Settings), HoundRules.MaxHealth(home.Hound, 1f, Settings), "a pup is still smaller");
        entry = AnimalJournal.Shelf(new CharacterProgress(), home, home).Entries.Find(e => Equals(e.Key, "animal:hound"));
        StringAssert.DoesNotContain("Hunter's Lodge", entry.Details.Find(d => d.Heading == "Gear").Body, "harnessed: it says it wears it");

        RecipeDefinition recipe = Settings.HoundHarnessRecipe;
        Assert.AreEqual(Settings.HoundHarness, recipe.Output, "the recipe makes the harness");
        Assert.AreEqual(CraftingStationType.Tannery, recipe.Station, "at the Hunter's Lodge");
        Assert.IsFalse(recipe.KnownFromStart, "learnt with a hound (AnimalTalk), not from the start");
    }

    [Test]
    public void TheAnimalLines_AreRecordable_AndEachMomentHasThePortalsWordOnce()
    {
        var portal = new System.Collections.Generic.HashSet<AnimalMoment>();
        foreach (AnimalLine line in Settings.Lines)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(line.text), $"a {line.moment} line has words");
            Assert.IsFalse(line.text.Contains("\n"), "never a line break: the recording would be cut in parts");
            Assert.IsFalse(line.text.Contains("{"), "no name put in: the lines are recorded ahead");
            if (line.speaker == null)
            {
                Assert.IsTrue(portal.Add(line.moment), $"the portal says one line for {line.moment}: it says each once");
            }
        }

        Assert.IsNull(AnimalTalk.LineFor(null));
    }
}
