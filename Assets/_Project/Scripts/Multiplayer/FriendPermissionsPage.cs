using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The host's say over their Haven, friend by friend, for this session (the user, 2026-11-29: "its own window opened from the pause
/// menu, where the owner easily can set the permissions individually"): for each friend in the session, building, the stash and
/// crafting at the stations, each a click to allow or stop, with a question they asked marked on its row. One page in the
/// ActionMenuWindow (rebuilt after every click and twice a second), opened from the Escape menu's "Permissions". What is set holds
/// while the friend stays (VisitorAccess).
/// </summary>
public static class FriendPermissionsPage
{
    private static readonly VisitorRight[] Rights = { VisitorRight.Build, VisitorRight.Stash, VisitorRight.Craft };

    /// <summary>Opens the page for <paramref name="user"/> (the host's player), wherever they stand.</summary>
    public static void Show(GameObject user)
    {
        if (ActionMenuWindow.Current != null && user != null)
        {
            ActionMenuWindow.Current.Open(Build, user, user.transform, 9999f);
        }
    }

    public static MenuPage Build()
    {
        var page = new MenuPage { Title = "Permissions" };
        CoopSession coop = CoopSession.Current;
        if (coop == null || !coop.IsHost)
        {
            page.Body = "Only the Haven's own player sets what friends may do there.";
            return page;
        }

        VisitorAccess access = coop.Access;
        var friends = new List<NetworkPlayerAvatar>();
        foreach (NetworkPlayerAvatar avatar in NetworkPlayerAvatar.All)
        {
            if (avatar != null && !avatar.IsOwner)
            {
                friends.Add(avatar);
            }
        }

        if (friends.Count == 0)
        {
            page.Body = "No friends are in your Haven now. What you set here holds while a friend stays.";
            return page;
        }

        page.Body = "Click to allow or stop, for each friend. It holds while they stay. Gathering, fighting and talking are always theirs.";
        foreach (NetworkPlayerAvatar friend in friends)
        {
            ulong id = friend.OwnerClientId;
            string name = string.IsNullOrEmpty(friend.DisplayName) ? NetworkPlayerAvatar.NameOf(id) : friend.DisplayName;
            foreach (VisitorRight right in Rights)
            {
                bool allowed = access.IsAllowed(id, right);
                bool asked = Asked(access, id, right);
                VisitorRight chosen = right;
                page.Add(new MenuAction($"{name}: {What(right)}", Detail(right, allowed, asked), true, () => access.Set(id, chosen, !allowed))
                {
                    Icon = IconOf(right),
                    Status = asked ? "Asks" : allowed ? "Allowed" : "Not allowed",
                    Current = allowed,
                    Group = name,
                });
            }
        }

        if (access.AnyAllowed)
        {
            page.Add(new MenuAction("Take back building and the stash", "From every friend, until they ask again", true, access.RevokeAll) { Icon = "Lock" });
        }

        return page;
    }

    private static bool Asked(VisitorAccess access, ulong id, VisitorRight right)
    {
        foreach (FriendAsk ask in access.Asks)
        {
            if (ask.ClientId == id && ask.Right == right)
            {
                return true;
            }
        }

        return false;
    }

    private static string What(VisitorRight right) => right switch
    {
        VisitorRight.Build => "Build",
        VisitorRight.Stash => "Use your stash",
        _ => "Craft at your stations",
    };

    private static string Detail(VisitorRight right, bool allowed, bool asked)
    {
        string does = right switch
        {
            VisitorRight.Build => "Place, move, upgrade and take down buildings, with their own materials",
            VisitorRight.Stash => "Put things in and take things out of your stash and your carts",
            _ => "Queue crafts with their own materials and collect from the stations' output",
        };
        return asked ? $"They ask. {does}. Click to allow" : $"{does}. Click to {(allowed ? "stop" : "allow")}";
    }

    private static string IconOf(VisitorRight right) => right switch
    {
        VisitorRight.Build => "Hammer",
        VisitorRight.Stash => "Bags",
        _ => "Gear",
    };
}
