using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The journal's "Your animals" shelf (Docs/TamingResearch_2026-12-05.md: the animals were easy to miss): the raven, courted or the
/// player's; the Haven's hound, a pup growing or grown; their horses; and any of them lost out there. Each is its picture and name with
/// one short line, and its bond as a column of what it opens, each with its kit icon: reached in gold, the next one with the bond it
/// wants, the rest dimmed. Shown at the top of the Mechanics tab once there is anything to show. Nothing here touches the screen.
/// </summary>
public static class AnimalJournal
{
    /// <summary>The shelf, or null with nothing to show yet. Its choices change <paramref name="home"/> (the player's own Haven: GameSession.Home
    /// when left out), never the view it reads.</summary>
    public static HavenShelf Shelf(CharacterProgress progress, IHavenView here, SettlementState home = null)
    {
        var shelf = new HavenShelf("Your animals");
        BeastSettings settings = BeastSettings.Current;
        RavenRecord raven = progress.Beasts.raven;
        if (raven.tamed || raven.gifts > 0)
        {
            shelf.Entries.Add(Raven(raven, settings));
        }

        // In a friend's Haven its hound and lost animals are theirs, not the player's.
        bool own = here != null && !HavenVisit.IsVisiting;
        if (own && here.Hound.owned)
        {
            shelf.Entries.Add(Hound(here.Hound, home ?? GameSession.Home, settings));
        }

        HorseSettings horses = HorseSettings.Current;
        foreach (Horse horse in Horse.All)
        {
            if (horse != null && horse.IsTamed && horse.IsMine)
            {
                var entry = new HavenEntry
                {
                    Key = "animal:horse:" + horse.SaveId,
                    Name = horse.HorseName,
                    Line = $"Bond {horse.CurrentBond():0}",
                    Icon = UIStyle.Current.Icon("HorseHead"),
                    State = HavenEntryState.Good,
                    Status = horse.IsStabled ? "In the stable" : "At home",
                };
                entry.Details.Add(new HavenDetail("Its bond", Steps(horse.CurrentBond(),
                    (horses.SentinelBond, "Eye", "Sentinel", "snorts at what you haven't seen"),
                    (horses.FaithfulBond, "Heart", "Faithful", "never left behind"))));
                shelf.Entries.Add(entry);
            }
        }

        if (own)
        {
            for (int i = 0; i < here.LostBeasts.Count; i++)
            {
                LostBeast lost = here.LostBeasts[i];
                shelf.Entries.Add(new HavenEntry
                {
                    Key = "animal:lost:" + i + ":" + lost.name,
                    Name = lost.name,
                    Line = lost.comingHome ? "On its way home" : "Lost in the forest",
                    Icon = lost.kind == BeastKind.Horse ? UIStyle.Current.Icon("HorseHead") : Picture(settings.HoundPicture),
                    State = lost.comingHome ? HavenEntryState.Good : HavenEntryState.Attention,
                    Status = lost.comingHome ? "Waits at the portal when you're home" : "Listen for it in a raid's briefing",
                });
            }
        }

        return shelf.Entries.Count > 0 ? shelf : null;
    }

    private static HavenEntry Raven(RavenRecord raven, BeastSettings settings)
    {
        if (!raven.tamed)
        {
            return new HavenEntry
            {
                Key = "animal:raven",
                Name = "One-eyed raven",
                Line = $"Courting {raven.gifts}/{settings.GiftsToTame}",
                Icon = Picture(settings.RavenPicture),
                State = HavenEntryState.Attention,
                Status = "Leave it a share at a body, once a raid",
            };
        }

        var entry = new HavenEntry
        {
            Key = "animal:raven",
            Name = raven.name,
            Line = $"Bond {raven.bond:0}",
            Icon = Picture(settings.RavenPicture),
            State = HavenEntryState.Good,
            Status = $"[{GameInput.KeyLabel(GameInput.Raven)}] or the world map: send it",
        };
        entry.Details.Add(new HavenDetail("Its bond", Steps(raven.bond,
            (settings.KeenEyeBond, "Coin", "Keen eye", "caches glint"),
            (settings.WatchBond, "Eye", "Watch", "calls what's behind you"),
            (settings.DiveBond, "Sword", "Dive", "opens a backstab"))));
        if (settings.RavenEyeRing != null)
        {
            bool worn = RavenRules.Wears(Player.Current, settings.RavenEyeRing);
            entry.Details.Add(new HavenDetail("Gear", $"{HearthKit.InlineIcon(worn ? "Eye" : "Lock")} {settings.RavenEyeRing.DisplayName}: "
                + (worn ? $"sees ×{settings.RingRevealScale:0.#} as wide" : "worn, it sees wider · Hunter's Lodge")));
        }

        entry.Actions.Add(new HavenAction("Rename", () => HorseNameWindow.Ask(BeastNames.Raven()), true, true, false, true));
        return entry;
    }

    private static HavenEntry Hound(HoundRecord hound, SettlementState home, BeastSettings settings)
    {
        int raids = Mathf.CeilToInt((1f - hound.growth) / Mathf.Max(0.001f, (1f - settings.PupSize) / settings.RaidsToGrow) - 0.01f);
        var entry = new HavenEntry
        {
            Key = "animal:hound",
            Name = hound.name,
            Line = hound.IsGrown ? $"Bond {hound.bond:0}" : $"Pup: grown in {raids} raid{(raids == 1 ? "" : "s")}",
            Icon = Picture(hound.IsGrown ? settings.HoundPicture : settings.PupPicture),
            State = HavenEntryState.Good,
            Status = !hound.IsGrown ? "Stays home until grown"
                : hound.staysHome ? "Stays home on raids"
                : $"[{GameInput.KeyLabel(GameInput.Hound)}] fetch or hold · hold the key: track",
        };
        entry.Details.Add(new HavenDetail("Its bond", Steps(hound.bond,
            (settings.FetchBond, "Bags", "Fetch", "brings what's on a body"),
            (settings.TrackBond, "Path", "Track", "leads to your quest"),
            (settings.HoldBond, "Sword", "Hold", "opens a backstab"),
            (settings.HoundFaithfulBond, "Heart", "Faithful", "never lost"))));
        if (settings.HoundHarness != null && hound.IsGrown)
        {
            entry.Details.Add(new HavenDetail("Gear", hound.harnessed
                ? $"{HearthKit.InlineIcon("Bond")} {settings.HoundHarness.DisplayName}: tougher in a fight"
                : $"{HearthKit.InlineIcon("Lock")} {settings.HoundHarness.DisplayName}: make it at the Hunter's Lodge, then pat"));
        }

        // The Haven's own choices: not a visitor's to make in a friend's Haven.
        if (!HavenVisit.IsVisiting)
        {
            if (hound.IsGrown)
            {
                entry.Actions.Add(new HavenAction(hound.staysHome ? "Follow on raids" : "Stay home",
                    () => home.Hound.staysHome = !home.Hound.staysHome, true, false, false, true));
            }

            entry.Actions.Add(new HavenAction("Rename", () => HorseNameWindow.Ask(BeastNames.Hound(PlayerHound.Body)), true, true, false, true));
        }

        return entry;
    }

    // The animal's painting, or the kit's eye when it has none.
    private static Sprite Picture(Sprite painted) => painted != null ? painted : UIStyle.Current.Icon("Eye");

    // Each step a row: its kit icon and name, then a few words; reached in gold, the next one with the bond it wants, the rest dimmed.
    private static string Steps(float bond, params (float at, string icon, string name, string what)[] steps)
    {
        UIStyle style = UIStyle.Current;
        string muted = UIStyle.Hex(style.Muted);
        var text = new StringBuilder();
        bool next = false;
        foreach ((float at, string icon, string name, string what) in steps)
        {
            bool reached = bond >= at;
            bool isNext = !reached && !next;
            next |= isNext;
            Color tint = reached ? style.Accent : isNext ? style.Text : style.Muted;
            text.Append(HearthKit.InlineIcon(icon, tint)).Append(' ');
            text.Append(reached ? $"<b>{name}</b>" : isNext ? name : $"<color={muted}>{name}</color>");
            text.Append($"<color={muted}>  {what}");
            if (!reached)
            {
                text.Append($" · {at:0}");
            }

            text.Append("</color>\n");
        }

        return text.ToString().TrimEnd();
    }
}
