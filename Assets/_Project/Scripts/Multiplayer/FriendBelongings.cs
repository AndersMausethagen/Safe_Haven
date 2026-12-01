using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What in the host's world belongs to a visiting player and goes home with them (tenth round, 2026-11-28): the horses they tamed there
/// (Horse.OwnerId) and the carts they set down from their own kit (Transport.OwnerId). The guest's game takes them home
/// (HavenVisit.TakeHorsesHome); the host's lets go of the same things here as they leave, in the scene loaded and in the scenes kept,
/// so nothing stays behind twice. Before this only horses were let go, and only in the loaded scene: a guest's cart and its cargo were
/// left in the host's Haven as well as taken home. Owners are journeys' ids (GameSession.Playtest.Id), the host's told of each guest's
/// as they connect (CoopSession.PlayerIdOf).
/// </summary>
public static class FriendBelongings
{
    private const string HorseKey = "horse";
    private const string CartKey = "transport";

    /// <summary>Whose a saved thing is (a horse's or a cart's state), or "" for the Haven's own.</summary>
    public static string OwnerOf(IReadOnlyDictionary<string, string> components)
    {
        if (components == null)
        {
            return "";
        }

        if (components.TryGetValue(HorseKey, out string horse) && !string.IsNullOrEmpty(horse))
        {
            return Horse.OwnerIn(horse);
        }

        return components.TryGetValue(CartKey, out string cart) ? Transport.OwnerIn(cart) : "";
    }

    /// <summary>The host lets go of everything of <paramref name="owner"/>'s, loaded or kept. How many things went.</summary>
    public static int LetGo(string owner)
    {
        // Never the host's own (a guest on a copy of the host's journey carries the same id), and only in the Haven, the one place a
        // guest takes things home from (HavenVisit.TakeHorsesHome).
        string own = GameSession.Playtest != null ? GameSession.Playtest.Id ?? "" : "";
        if (string.IsNullOrEmpty(owner) || owner == own)
        {
            return 0;
        }

        int gone = 0;
        bool havenLoaded = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == HavenVisit.HavenScene;
        foreach (SaveableEntity saved in havenLoaded ? Object.FindObjectsByType<SaveableEntity>() : new SaveableEntity[0])
        {
            if (saved == null || !saved.IsPersistent || OwnerOfLive(saved) != owner)
            {
                continue;
            }

            // Off it first: the host riding the guest's horse as it went home was left aboard nothing, unable to move.
            if (saved.TryGetComponent(out Horse horse) && horse.Rider != null && horse.Rider.Riding == horse)
            {
                horse.Rider.Dismount(thrown: false);
            }

            saved.MarkDestroyed();
            Object.Destroy(saved.gameObject);
            gone++;
        }

        // What their crafts made at the Haven's stations, and the crafts they queued there, are the Haven's now (StationQueue.LetGoOf).
        foreach (StationQueue queue in GameSession.Home.Workshops.Queues)
        {
            queue.LetGoOf(owner);
        }

        // The scenes not loaded now (the host on a raid as the guest left): their kept state.
        foreach (SceneState scene in GameSession.World.Scenes.Values)
        {
            if (scene.Scene != HavenVisit.HavenScene)
            {
                continue;
            }

            foreach (EntityState entity in scene.Entities.Values)
            {
                if (!entity.Destroyed && OwnerOf(entity.Components) == owner)
                {
                    entity.Destroyed = true;
                    gone++;
                }
            }
        }

        return gone;
    }

    private static string OwnerOfLive(SaveableEntity saved)
    {
        if (saved.TryGetComponent(out Horse horse))
        {
            return horse.IsTamed ? horse.OwnerId ?? "" : "";
        }

        return saved.TryGetComponent(out Transport cart) ? cart.OwnerId : "";
    }
}
