using System.Collections.Generic;

/// <summary>
/// The journal's "Your animals" shelf (Docs/TamingResearch_2026-12-05.md: the animals were easy to miss): the raven, courted or the
/// player's; the Haven's hound, a pup growing or grown; their horses; and any of them lost out there. Each says where it stands and what
/// its bond opens next, in a line or two. Shown at the top of the Mechanics tab once there is anything to show. Nothing here touches the
/// screen.
/// </summary>
public static class AnimalJournal
{
    /// <summary>The shelf, or null with nothing to show yet.</summary>
    public static HavenShelf Shelf(CharacterProgress progress, IHavenView here)
    {
        var shelf = new HavenShelf("Your animals");
        BeastSettings settings = BeastSettings.Current;
        RavenRecord raven = progress.Beasts.raven;
        if (raven.tamed || raven.gifts > 0)
        {
            shelf.Entries.Add(Raven(raven, settings));
        }

        if (here != null && here.Hound.owned)
        {
            shelf.Entries.Add(Hound(here.Hound, settings));
        }

        foreach (Horse horse in Horse.All)
        {
            if (horse != null && horse.IsTamed && horse.IsMine)
            {
                shelf.Entries.Add(new HavenEntry
                {
                    Key = "animal:horse:" + horse.SaveId,
                    Name = horse.HorseName,
                    Line = $"Bond {horse.CurrentBond():0}",
                    Icon = UIStyle.Current.Icon("HorseHead"),
                    State = HavenEntryState.Good,
                    Status = horse.IsStabled ? "In the stable." : "At home.",
                    Description = "Its own page is on its menu (E). At a bond of " + $"{HorseSettings.Current.SentinelBond:0} it snorts at what you haven't seen; at {HorseSettings.Current.FaithfulBond:0} it is never left behind.",
                });
            }
        }

        if (here != null)
        {
            foreach (LostBeast lost in here.LostBeasts)
            {
                shelf.Entries.Add(new HavenEntry
                {
                    Key = "animal:lost:" + lost.name,
                    Name = lost.name,
                    Line = lost.comingHome ? "On its way home" : "Lost in the forest",
                    Icon = lost.kind == BeastKind.Horse ? UIStyle.Current.Icon("HorseHead") : Picture(BeastSettings.Current.HoundPicture),
                    State = lost.comingHome ? HavenEntryState.Good : HavenEntryState.Attention,
                    Status = lost.comingHome ? "It will be at the portal when you are home." : "Word of it may come in a raid's briefing. Find it and bring it to an exit.",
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
                Name = "A one-eyed raven",
                Line = $"Courting: {raven.gifts}/{settings.GiftsToTame}",
                Icon = Picture(settings.RavenPicture),
                State = HavenEntryState.Attention,
                Status = "It comes down to the bodies you leave. Leave it a share (E), once each raid or day at home.",
            };
        }

        var entry = new HavenEntry
        {
            Key = "animal:raven",
            Name = raven.name,
            Line = $"Bond {raven.bond:0}",
            Icon = Picture(settings.RavenPicture),
            State = HavenEntryState.Good,
            Status = $"{GameInput.KeyLabel(GameInput.Raven)} sends it to circle where you point, or click the world map.",
        };
        entry.Details.Add(new HavenDetail("What its bond opens", Steps(raven.bond,
            (settings.KeenEyeBond, "Keen eye: caches under it glint"),
            (settings.WatchBond, "Watch: it cries out at what comes from behind"),
            (settings.DiveBond, "Dive: it strikes a creature for your backstab"))));
        return entry;
    }

    private static HavenEntry Hound(HoundRecord hound, BeastSettings settings)
    {
        int raids = UnityEngine.Mathf.CeilToInt((1f - hound.growth) / UnityEngine.Mathf.Max(0.001f, (1f - settings.PupSize) / settings.RaidsToGrow) - 0.01f);
        var entry = new HavenEntry
        {
            Key = "animal:hound",
            Name = hound.name,
            Line = hound.IsGrown ? $"Bond {hound.bond:0}" : $"A pup: grown in {raids} raid{(raids == 1 ? "" : "s")}",
            Icon = Picture(hound.IsGrown ? settings.HoundPicture : settings.PupPicture),
            State = HavenEntryState.Good,
            Status = hound.IsGrown
                ? $"Goes with you on raids. {GameInput.KeyLabel(GameInput.Hound)}: fetch or hold where you point; hold it: follow a trail."
                : "It stays home and tumbles after you until it is grown.",
        };
        // The Haven's own choice: not a visitor's to make in a friend's Haven.
        if (hound.IsGrown && !HavenVisit.IsVisiting)
        {
            entry.Status = hound.staysHome ? "Stays home when you go through the portal." : entry.Status;
            entry.Actions.Add(new HavenAction(hound.staysHome ? "Take it on raids" : "Leave it home on raids",
                () => hound.staysHome = !hound.staysHome, true, false, false));
        }

        entry.Details.Add(new HavenDetail("What its bond opens", Steps(hound.bond,
            (settings.FetchBond, "Fetch: it brings what lies on a body"),
            (settings.TrackBond, "Track: it leads you to a quest's place"),
            (settings.HoldBond, "Hold: it pins a creature for your backstab"),
            (settings.HoundFaithfulBond, "Faithful: never lost on a raid"))));
        return entry;
    }

    // The animal's painting, or the kit's eye when it has none.
    private static UnityEngine.Sprite Picture(UnityEngine.Sprite painted) => painted != null ? painted : UIStyle.Current.Icon("Eye");

    // Each step with a mark: ✓ reached, the next one with how far, the rest plain.
    private static string Steps(float bond, params (float at, string what)[] steps)
    {
        var lines = new List<string>();
        bool next = false;
        foreach ((float at, string what) in steps)
        {
            if (bond >= at)
            {
                lines.Add("✓ " + what);
            }
            else if (!next)
            {
                next = true;
                lines.Add($"→ {what} (at {at:0})");
            }
            else
            {
                lines.Add($"   {what} (at {at:0})");
            }
        }

        return string.Join("\n", lines);
    }
}
