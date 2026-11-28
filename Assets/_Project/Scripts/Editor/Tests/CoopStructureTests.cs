using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;

/// <summary>
/// Co-op's choke points (Docs/BugPatterns.md, tenth round), held by one rule each instead of a check in every part:
/// <list type="bullet">
/// <item>every message goes out through CoopLink, which holds what a guest says before it is let in and sends it as it is (a horse's
/// hello sent straight through the NetworkManager was dropped unheard);</item>
/// <item>"a friend here, and how" is asked of NetworkPlayerAvatar.Is/Friends (seven copies of it disagreed on downed, drawn and dead);</item>
/// <item>what goes home with a friend is FriendBelongings' (horses were let go of, carts never, and only in the loaded scene).</item>
/// </list>
/// </summary>
public sealed class CoopStructureTests
{
    private static IEnumerable<(string file, string source)> Scripts()
    {
        foreach ((string path, string source) in ConventionTests.RuntimeScripts())
        {
            yield return (path.Substring("Assets/_Project/Scripts/".Length), source);
        }
    }

    [Test]
    public void EveryMessage_GoesOutThroughCoopLink()
    {
        var bypassing = new List<string>();
        foreach ((string file, string source) in Scripts())
        {
            if (file != "Multiplayer/CoopLink.cs" && Regex.IsMatch(source, @"\.\s*SendNamedMessage\s*\("))
            {
                bypassing.Add(file);
            }
        }

        CollectionAssert.IsEmpty(bypassing, "send with CoopLink.Send/ToHost/ToGuests: it holds a guest's messages until it is let in");
    }

    [Test]
    public void AFriendHere_IsAskedOfTheAvatar()
    {
        var restating = new List<string>();
        foreach ((string file, string source) in Scripts())
        {
            if (file != "Multiplayer/NetworkPlayerAvatar.cs" && Regex.IsMatch(source, @"Look\s*\.\s*Place\s*\.\s*Equals\s*\(\s*CoopPlace\s*\.\s*Key"))
            {
                restating.Add(file);
            }
        }

        CollectionAssert.IsEmpty(restating, "ask NetworkPlayerAvatar.Is(FriendState...) / Friends / Friend: one answer to whether a friend is here, drawn, " +
            "down or out");
    }

    [Test]
    public void WhatGoesHomeWithAFriend_IsFriendBelongings()
    {
        var restating = new List<string>();
        foreach ((string file, string source) in Scripts())
        {
            if (file != "Multiplayer/FriendBelongings.cs" && file != "Multiplayer/HavenVisit.cs" && file != "Horses/Horse.cs" && file != "Transport/Transport.cs"
                && Regex.IsMatch(source, @"(Horse|Transport)\s*\.\s*OwnerIn\s*\("))
            {
                restating.Add(file);
            }
        }

        CollectionAssert.IsEmpty(restating, "whose a saved horse or cart is: FriendBelongings.OwnerOf");
    }

    [Test]
    public void AFriendsThings_AreKnownByTheirOwner_InStateKeptOrLoaded()
    {
        Assert.AreEqual("", FriendBelongings.OwnerOf(new Dictionary<string, string>()), "the Haven's own");
        Assert.AreEqual("", FriendBelongings.OwnerOf(null));
        Assert.AreEqual("ann", FriendBelongings.OwnerOf(new Dictionary<string, string> { ["transport"] = "{\"owner\":\"ann\"}" }), "a cart set down from Ann's kit");
        Assert.AreEqual("bob", FriendBelongings.OwnerOf(new Dictionary<string, string> { ["horse"] = "{\"owner\":\"bob\"}" }), "a horse Bob tamed");
    }
}
