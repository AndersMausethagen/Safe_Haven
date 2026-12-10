using System.Collections.Generic;
using UnityEngine;

/// <summary>How much a milestone is made of: the ceremony is scaled to the effort behind it.</summary>
public enum MilestoneSize
{
    /// <summary>A building raised or upgraded: the card of what it opened, when it opened anything.</summary>
    Minor,
    /// <summary>A Haven rank, a breach won: the banner, the people gathering at the portal, the card.</summary>
    Major,
    /// <summary>The portal woken or raised a tier: the portal flares, the banner, the gathering, the card.</summary>
    Great,
}

/// <summary>
/// Every milestone of the Haven goes through here (Docs/BaseProgressionReview_2026-12-08.md R1, R3, R4, R5), so its growth lands as
/// something earned rather than a line in the feed: a ceremony scaled to the milestone (<see cref="MilestoneSize"/>), one card of what it
/// opened (HavenUnlocks: what is open now against the last milestone), an entry in the saved chronicle (SettlementState.Chronicle), and
/// something for the people to say of it the first time the player passes them (<see cref="RemarkFor"/>). The biggest moments had been
/// the quietest: a portal tier was a line of text.
/// <para>Only in one's own Haven, in Play: a friend's Haven celebrates in their game. Callers say what happened; this decides how it shows.</para>
/// </summary>
public static class HavenMilestones
{
    private const int MostShown = 8;

    private static readonly HashSet<ResidentDefinition> Told = new HashSet<ResidentDefinition>();
    private static HavenUnlocks known;
    private static string remark;
    private static int remarkSerial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Told.Clear();
        known = null;
        remark = null;
        remarkSerial = 0;
    }

    /// <summary>The Haven was loaded: what is open is read again at the next <see cref="Settle"/>, so what opened away from it (a raid, a
    /// rescue) isn't put on the next milestone's card.</summary>
    public static void Forget() => known = null;

    /// <summary>Reads what is open now, once after the Haven loads (HavenProgress, once the player is there).</summary>
    public static void Settle()
    {
        if (known == null && Player.Current != null && Place.AtHome && !HavenVisit.IsVisiting)
        {
            known = HavenUnlocks.Take(Player.Current.gameObject);
        }
    }

    /// <summary>
    /// A milestone: <paramref name="kicker"/> above the title on the banner ("THE PORTAL GROWS STRONGER"), <paramref name="title"/> and
    /// <paramref name="line"/> as the banner and the chronicle show them, <paramref name="said"/> what people say of it ("A Smithy of our own",
    /// null for nothing), <paramref name="picture"/> its chronicle picture (<see cref="PictureOf"/>), <paramref name="extra"/> what it
    /// opened that the unlocks can't see (the ward's reach), shown first, and <paramref name="key"/> what it is the first of: a key already
    /// in the chronicle marks nothing (a kind raised again, a second house reaching a tier). It is written into the home log too
    /// (HavenLog.LineOf), unless the caller <paramref name="logged"/> its own line there (a building raised, an oath sworn).
    /// </summary>
    public static void Mark(MilestoneSize size, string kicker, string title, string line, string said, string picture,
        IEnumerable<HavenUnlocks.Opened> extra = null, string key = null, bool logged = false)
    {
        if (!Application.isPlaying || !Place.AtHome || HavenVisit.IsVisiting || GameSession.Home.HasMoment(key))
        {
            return;
        }

        List<HavenUnlocks.Opened> opened = Opened(extra);
        var moment = new HavenMoment { Day = GameSession.Home.DaysPassed, Title = title, Line = line, Picture = picture, Key = key };
        GameSession.Home.RecordMoment(moment);
        if (!logged)
        {
            HavenLog.Note(HavenLog.LineOf(moment), HavenLog.MilestoneIcon, ownHaven: true);
        }

        NoteSaid(said);
        Celebrate(size, kicker, title, line, opened);
    }

    // What opened since the last milestone, with what the caller knows of first, at most MostShown (the card says how many more).
    private static List<HavenUnlocks.Opened> Opened(IEnumerable<HavenUnlocks.Opened> extra)
    {
        var opened = new List<HavenUnlocks.Opened>();
        if (extra != null)
        {
            opened.AddRange(extra);
        }

        if (Player.Current != null)
        {
            HavenUnlocks now = HavenUnlocks.Take(Player.Current.gameObject);
            if (known != null)
            {
                opened.AddRange(now.NewSince(known));
                // Everything ever open, not only what is open now: a station broken in a breach and mended, or a kind at its cap and
                // then not, isn't announced again (the review of 2026-12-08).
                known.Add(now);
            }
            else
            {
                known = now;
            }
        }

        return opened;
    }

    private static void Celebrate(MilestoneSize size, string kicker, string title, string line, List<HavenUnlocks.Opened> opened)
    {
        // The sound, the flare and the gathering go with the banner: one waiting behind another card keeps its fanfare until it shows.
        void Fanfare() => Herald(size);
        if (HavenHud.Current != null && (size != MilestoneSize.Minor || opened.Count > 0))
        {
            HavenHud.Current.ShowMilestone(size, kicker, title, line, opened, MostShown, Fanfare);
        }
        else
        {
            Fanfare();
        }
    }

    private static void Herald(MilestoneSize size)
    {
        HavenSettings settings = HavenSettings.Current;
        HomePortal portal = HomePortal.Current;
        Vector3 at = portal != null ? portal.transform.position : Player.Current != null ? Player.Current.transform.position : Vector3.zero;
        if (size == MilestoneSize.Great)
        {
            if (portal != null && portal.TryGetComponent(out PortalTierLook look))
            {
                look.Flare();
            }

            AudioManager.Play(settings.PortalRaisedSound, at);
            CameraShake.Add(0.25f);
        }
        else if (size == MilestoneSize.Major)
        {
            AudioManager.Play(settings.RankSound, at);
            CameraShake.Add(0.15f);
        }

        // The people gather where the portal stands, unless something hunts at home (they keep to their danger rules).
        if (size != MilestoneSize.Minor && portal != null && !MonsterAI.AnyHuntingPlayerSide())
        {
            HavenCelebration.Begin(portal.transform.position, settings.CelebrationSeconds);
        }
    }

    /// <summary>What the people say of the latest milestone from now on (<see cref="Mark"/> sets it): each of them once. Empty: no change.</summary>
    public static void NoteSaid(string said)
    {
        if (string.IsNullOrEmpty(said))
        {
            return;
        }

        remark = said;
        remarkSerial++;
        Told.Clear();
    }

    /// <summary>
    /// What <paramref name="who"/> says of the latest milestone, once each after it (ResidentAsides' news, the first time the player passes
    /// them), or null. A line of Haven Settings › Milestone Remarks, picked by who they are, so they don't all say the same.
    /// </summary>
    public static string RemarkFor(ResidentDefinition who)
    {
        IReadOnlyList<string> lines = HavenSettings.Current.MilestoneRemarks;
        if (remark == null || who == null || lines.Count == 0 || !Told.Add(who))
        {
            return null;
        }

        int pick = CompanionBond.StableIndex(who.Id + remarkSerial, lines.Count);
        return string.Format(lines[pick], remark);
    }

    /// <summary>A chronicle picture key's sprite: "building:&lt;asset name&gt;" (its icon), "portal", "rank" and "breach" (the kit's marks);
    /// null for none.</summary>
    public static Sprite PictureOf(string key, PlayerCrafting crafting)
    {
        UIStyle style = UIStyle.Current;
        if (string.IsNullOrEmpty(key) || style == null)
        {
            return null;
        }

        if (key.StartsWith("building:", System.StringComparison.Ordinal) && crafting != null)
        {
            string name = key.Substring("building:".Length);
            foreach (BuildingDefinition building in crafting.Buildings)
            {
                if (building != null && building.name == name)
                {
                    return building.Icon;
                }
            }

            return style.Icon("House");
        }

        switch (key)
        {
            case "portal":
            case "rank":
                return style.Hearthmark;
            case "breach":
                return style.Icon("Sword");
            default:
                return style.Icon(key);
        }
    }

    /// <summary>The chronicle key of a building's picture.</summary>
    public static string BuildingPicture(BuildingDefinition building) => building != null ? "building:" + building.name : "House";
}
