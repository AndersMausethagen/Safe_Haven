using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The F1 menu's Animals tab (Docs/TamingResearch_2026-12-05.md; the user: animal cheats, so a playtest reaches each animal's states in
/// minutes, not raids): the raven courted or the player's at a bond, the hound as a pup or grown at a bond, lost animals on the ledger, a
/// wild herd near. Each is a cheat: the run's log marks it (Cheats.Used).
/// </summary>
public static class BeastCheats
{
    private const string NotHome = "Only in your own Haven.";

    /// <summary>The raven is the player's, at this bond (its flight ready).</summary>
    public static string Raven(float bond)
    {
        RavenRecord raven = GameSession.Progress.Beasts.raven;
        raven.tamed = true;
        raven.gifts = Mathf.Max(raven.gifts, BeastSettings.Current.GiftsToTame);
        raven.bond = Mathf.Clamp(bond, 0f, RavenRules.MostBond);
        if (string.IsNullOrWhiteSpace(raven.name))
        {
            raven.name = BeastSettings.Current.RavenName;
        }

        PlayerRaven.RestNow();
        return Cheats.Done("Animals: raven", $"{raven.name} is yours, bond {raven.bond:0}.");
    }

    /// <summary>Courting from the start: the raven not yet the player's, and the one-eyed raven waiting at their feet for a share.</summary>
    public static string RavenVisit()
    {
        Player player = Player.Current;
        if (player == null)
        {
            return "There is no player here.";
        }

        RavenRecord raven = GameSession.Progress.Beasts.raven;
        raven.tamed = false;
        raven.gifts = 0;
        raven.lastGiftOuting = "";
        RavenFlight visitor = RavenFlight.Visit(player.transform.position + player.transform.forward * 3f);
        if (visitor == null)
        {
            return "No raven in this game.";
        }

        visitor.GetComponent<RavenVisitor>().Waiting = true;
        return Cheats.Done("Animals: raven visit", "The one-eyed raven waits in front of you. Have food in the bag.");
    }

    /// <summary>The raven rested: it can fly at once.</summary>
    public static string RavenRested()
    {
        PlayerRaven.RestNow();
        return Cheats.Done("Animals: raven rested", "The raven can fly now.");
    }

    /// <summary>A pup of the Haven's (it asks its name once home).</summary>
    public static string Pup()
    {
        if (!Place.InOwnHaven)
        {
            return NotHome;
        }

        GameSession.Home.SetHound(HoundRules.NewPup(BeastSettings.Current));
        return Cheats.Done("Animals: pup", "A wolf pup is the Haven's.");
    }

    /// <summary>A grown hound of the Haven's, at this bond.</summary>
    public static string Hound(float bond)
    {
        if (!Place.InOwnHaven)
        {
            return NotHome;
        }

        HoundRecord hound = GameSession.Home.Hound.owned ? GameSession.Home.Hound.Copy() : HoundRules.NewPup(BeastSettings.Current);
        hound.growth = 1f;
        hound.bond = Mathf.Clamp(bond, 0f, HoundRules.MostBond);
        GameSession.Home.SetHound(hound);
        return Cheats.Done("Animals: hound", $"{hound.name} is grown, bond {hound.bond:0}.");
    }

    /// <summary>The hound beaten down where it stands (to see it lie hurt and be helped up).</summary>
    public static string HoundDown()
    {
        Hound hound = PlayerHound.Body;
        if (hound == null)
        {
            return "No hound with you.";
        }

        var blow = new DamageInfo(null, null, hound.Health.MaxHealth * 10f, DamageType.Physical, false, hound.transform.position + Vector3.up, Vector3.forward, 0f, HitTechnique.None);
        hound.Health.ApplyDamage(blow);
        return Cheats.Done("Animals: hound down", $"{hound.Name} is down.");
    }

    /// <summary>The nearest horse of the player's goes on the ledger as lost on a raid (a rumour may find it).</summary>
    public static string LoseHorse()
    {
        Player player = Player.Current;
        Horse nearest = null;
        foreach (Horse horse in Horse.All)
        {
            if (horse != null && horse.IsTamed && horse.IsMine && player != null
                && (nearest == null || (horse.transform.position - player.transform.position).sqrMagnitude < (nearest.transform.position - player.transform.position).sqrMagnitude))
            {
                nearest = horse;
            }
        }

        if (nearest == null || !Place.InOwnHaven)
        {
            return "No horse of yours here.";
        }

        string name = nearest.HorseName;
        FoundBeasts.Lose(nearest, false);
        SaveableEntity.RemoveForGood(nearest.gameObject);
        return Cheats.Done("Animals: lose horse", $"{name} is lost: listen for it in a raid's briefing.");
    }

    /// <summary>The Haven's hound goes on the ledger as lost on a raid.</summary>
    public static string LoseHound()
    {
        if (!Place.InOwnHaven || !GameSession.Here.Hound.owned)
        {
            return "No hound of the Haven's.";
        }

        string name = GameSession.Here.Hound.name;
        FoundBeasts.LoseHound(GameSession.Home.Hound);
        return Cheats.Done("Animals: lose hound", $"{name} is lost: listen for it in a raid's briefing.");
    }

    /// <summary>A wild herd round its lead stallion, a little way ahead.</summary>
    public static string WildHerd()
    {
        Player player = Player.Current;
        HorseDefinition kind = HorseSettings.Current.WildHorse;
        if (player == null || kind == null)
        {
            return "No horses here.";
        }

        Vector3 at = player.transform.position + player.transform.forward * 25f;
        if (!NavMesh.SamplePosition(at, out NavMeshHit hit, 10f, NavMesh.AllAreas))
        {
            return "No ground for a herd ahead.";
        }

        Horse lead = HorseHerd.SpawnAt(kind, hit.position);
        HorseBand band = HorseHerd.SpawnBand(kind, lead, Mathf.Max(2, kind.HerdSize.y), new System.Random());
        return Cheats.Done("Animals: herd", $"A herd of {band.Horses.Count} ahead, its lead stallion the biggest.");
    }

    /// <summary>Every animal of the player's at full bond: horses near, the raven, the hound.</summary>
    public static string FullBond()
    {
        string horses = Cheats.BondHorses();
        RavenRecord raven = GameSession.Progress.Beasts.raven;
        if (raven.tamed)
        {
            raven.bond = RavenRules.MostBond;
        }

        if (Place.InOwnHaven && GameSession.Here.Hound.owned)
        {
            GameSession.Home.Hound.bond = HoundRules.MostBond;
        }

        return Cheats.Done("Animals: full bond", "Every animal at full bond. " + horses);
    }
}
