using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;

/// <summary>
/// Co-op's choke points (Docs/BugPatterns.md, tenth round), held by one rule each instead of a check in every part:
/// <list type="bullet">
/// <item>every message goes out through CoopLink, which holds what a guest says before it is let in and sends it as it is (a horse's
/// hello sent straight through the NetworkManager was dropped unheard);</item>
/// <item>"a friend here, and how" is asked of NetworkPlayerAvatar.Is/Friends (seven copies of it disagreed on downed, drawn and dead);</item>
/// <item>what goes home with a friend is FriendBelongings' (horses were let go of, carts never, and only in the loaded scene);</item>
/// <item>a friend's lobby is entered only through CoopSession.WalkThrough, which marks its answer as waited for (a join given up on
/// the main menu connected late and took whatever game was being played by then into the friend's Haven).</item>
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

    // CoopSession lets go of a lobby's answer nobody waits for (OnSteamHostFound): one entered anywhere but WalkThrough would never join.
    [Test]
    public void AFriendsLobby_IsEnteredOnlyThroughWalkThrough()
    {
        var elsewhere = new List<string>();
        int entered = 0;
        foreach ((string file, string source) in Scripts())
        {
            foreach (Match declared in Regex.Matches(source, @"\bSteamLobby\s+(\w+)\s*[;=]"))
            {
                foreach (Match enter in Regex.Matches(source, $@"\b{declared.Groups[1].Value}\s*\??\.\s*Enter\s*\("))
                {
                    entered++;
                    string before = source.Substring(0, enter.Index);
                    int walk = before.LastIndexOf("void WalkThrough(", StringComparison.Ordinal);
                    // Inside WalkThrough's own body (no method of the class closes between), after it marks the answer as waited for.
                    string body = walk >= 0 ? before.Substring(walk) : "";
                    if (file != "Multiplayer/CoopSession.cs" || walk < 0 || Regex.IsMatch(body, @"\n    \}") || !body.Contains("walkingThrough = true;"))
                    {
                        elsewhere.Add(file);
                    }
                }
            }
        }

        Assert.Greater(entered, 0, "the guard no longer finds CoopSession's own way into a lobby");
        CollectionAssert.IsEmpty(elsewhere, "enter a friend's lobby with CoopSession.WalkThrough: its answer is let go unless it is waited for");
    }
}
