using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The player's Steam friends inside the game (the join review of 2026-11-28: inviting went only through Steam's overlay, and there was
/// no list of friends in the game): those playing Safe Haven first, each with what can be done now. A friend in an open Haven can be
/// walked to; one online can be invited straight from the game (it opens this Haven to friends first when it isn't). Offline friends are
/// counted, not listed. One page, shown from the Escape menu and the portal alike (ActionMenuWindow), rebuilt while it shows.
/// </summary>
public static class FriendsPage
{
    private const int MostListed = 24;

    /// <summary>Opens the page for <paramref name="user"/>, near <paramref name="near"/> (the player, or the portal).</summary>
    public static void Show(GameObject user, Transform near, float reach = 6f)
    {
        if (ActionMenuWindow.Current != null)
        {
            ActionMenuWindow.Current.Open(() => Build(user), user, near, reach);
        }
    }

    public static MenuPage Build(GameObject user)
    {
        var page = new MenuPage { Title = "Friends" };
        CoopSession coop = CoopSession.Current;
        if (coop == null || !coop.SteamReady)
        {
            page.Body = "Friends are found through Steam, and Steam isn't running.";
            return page;
        }

        List<SteamLobby.SteamFriend> friends = coop.SteamFriends();
        bool guest = coop.IsActive && !coop.IsHost;
        int offline = 0, listed = 0;
        foreach (SteamLobby.SteamFriend friend in friends)
        {
            if (!friend.Online)
            {
                offline++;
                continue;
            }

            if (listed++ >= MostListed)
            {
                break;
            }

            SteamLobby.SteamFriend chosen = friend;
            if (friend.Lobby != 0)
            {
                page.Add(new MenuAction($"Walk to {friend.Name}", "Playing Safe Haven, their way open", !Place.OnRaid,
                    () => coop.Visit(chosen.Lobby), closesMenu: true) { Icon = "Lead" });
                continue;
            }

            string status = friend.PlayingThis ? "Playing Safe Haven" : "Online";
            string invite = guest ? "You're in a friend's Haven: they invite" : coop.IsHost ? $"{status}: invite them" : $"{status}: opens your Haven and invites them";
            page.Add(new MenuAction($"Invite {friend.Name}", invite, !guest && !Place.OnRaid, () =>
            {
                if (!coop.InviteFriend(chosen.Id, out string problem))
                {
                    GameMessages.Post(problem, MessageKind.Warning);
                }
            }) { Icon = "Bond" });
        }

        page.Body = listed == 0
            ? $"None of your Steam friends is online{(offline > 0 ? $" ({offline} offline)" : "")}. Friends can also join you from Steam's Friends list once your Haven is open."
            : $"Invite a friend, or walk to one whose Haven is open.{(offline > 0 ? $" {offline} offline." : "")}";
        if (Place.OnRaid)
        {
            page.Body += " Sessions open and close at home.";
        }

        return page;
    }
}
