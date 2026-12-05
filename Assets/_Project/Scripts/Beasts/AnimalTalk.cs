using System.Collections.Generic;
using UnityEngine;

/// <summary>When an animal line is true to say (BeastSettings › Animal lines).</summary>
public enum AnimalMoment
{
    /// <summary>The one-eyed raven is being courted: a share given, not yet the player's.</summary>
    RavenCourting,
    /// <summary>The raven is the player's.</summary>
    RavenTamed,
    /// <summary>The Haven has a wolf pup.</summary>
    Pup,
    /// <summary>The Haven's hound is grown.</summary>
    HoundGrown,
    /// <summary>An animal of the player's is lost out in the forest.</summary>
    Lost,
    /// <summary>A horse in the Haven is lame (Horse.IsLame).</summary>
    HorseLame,
}

/// <summary>One thing said about the animals: when, by whom (none: the portal), and the words. Never the animals' names, which the
/// player chooses: the lines are recorded ahead (DialogueVoices harvests them).</summary>
[System.Serializable]
public struct AnimalLine
{
    public AnimalMoment moment;
    [Tooltip("Who says it in passing; empty: the portal says it, once, when the player next comes near it.")]
    public ResidentDefinition speaker;
    [TextArea(2, 4)] public string text;
}

/// <summary>
/// The Haven talks about the player's animals (the user, 2026-12-05: residents' asides and the portal's lines mention the raven, the den
/// and the hound, voiced): a resident says their line in passing now and then while it is true (ResidentAsides); the portal says each of
/// its lines once, in the player's own Haven, when the player comes near it while it is true (what it has said is kept in the save,
/// BeastRoster.portalSaid). It also teaches the animals' gear once they are the player's: the Raven-eye Ring with the raven, the Hound
/// Harness with a hound. Made by itself, lives across scenes, reads only but for those.
/// </summary>
public sealed class AnimalTalk : MonoBehaviour
{
    private const float LookSeconds = 3f;
    private const float PortalReach = 14f;
    private static AnimalTalk current;
    private static readonly List<string> choices = new List<string>();
    private float nextLook;
    // What the last look saw, so a step crossed since is announced once (not on a load: the first look only takes note).
    private bool noted;
    private bool ravenTamedSeen;
    private float ravenBondSeen;
    private float houndBondSeen;
    private bool houndGrownSeen;

    /// <summary>Another game begins (GameSession.Reset): its animals are taken note of afresh, not announced.</summary>
    public static void ForgetGame()
    {
        if (current != null)
        {
            current.noted = false;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        current = null;
        choices.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Make()
    {
        if (current != null)
        {
            return;
        }

        var holder = new GameObject("Animal Talk");
        DontDestroyOnLoad(holder);
        current = holder.AddComponent<AnimalTalk>();
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    /// <summary>True while <paramref name="moment"/> holds in the game being played.</summary>
    public static bool Holds(AnimalMoment moment)
    {
        RavenRecord raven = GameSession.Progress.Beasts.raven;
        switch (moment)
        {
            case AnimalMoment.RavenCourting:
                return !raven.tamed && raven.gifts > 0;
            case AnimalMoment.RavenTamed:
                return raven.tamed;
            case AnimalMoment.Pup:
                return GameSession.Here.Hound.owned && !GameSession.Here.Hound.IsGrown;
            case AnimalMoment.HoundGrown:
                return GameSession.Here.Hound.owned && GameSession.Here.Hound.IsGrown;
            case AnimalMoment.Lost:
                foreach (LostBeast beast in GameSession.Here.LostBeasts)
                {
                    if (!beast.comingHome)
                    {
                        return true;
                    }
                }

                return false;
            case AnimalMoment.HorseLame:
                foreach (Horse horse in Horse.All)
                {
                    if (horse != null && horse.IsLame)
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>A line of <paramref name="resident"/>'s about the animals that is true now, chosen at random; null when none is. Only
    /// in the player's own Haven: a friend's people know nothing of this player's animals.</summary>
    public static string LineFor(ResidentDefinition resident)
    {
        if (resident == null || HavenVisit.InHostsHaven)
        {
            return null;
        }

        choices.Clear();
        foreach (AnimalLine line in BeastSettings.Current.Lines)
        {
            if (line.speaker == resident && !string.IsNullOrWhiteSpace(line.text) && Holds(line.moment))
            {
                choices.Add(line.text);
            }
        }

        return choices.Count > 0 ? choices[Random.Range(0, choices.Count)] : null;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextLook)
        {
            return;
        }

        nextLook = Time.unscaledTime + LookSeconds;
        Player player = Player.Current;
        if (player == null || GamePause.IsPaused)
        {
            return;
        }

        TeachGear(player);
        PortalSpeaks(player);
        AnnounceSteps();
    }

    // The animals' gear is learnt with the animals, in a game where they already were the first time this looks.
    private static void TeachGear(Player player)
    {
        PlayerCrafting crafting = player.GetComponent<PlayerCrafting>();
        if (crafting == null)
        {
            return;
        }

        BeastSettings settings = BeastSettings.Current;
        Teach(crafting, settings.RavenEyeRingRecipe, GameSession.Progress.Beasts.raven.tamed);
        Teach(crafting, settings.HoundHarnessRecipe, Place.InOwnHaven && GameSession.Here.Hound.owned);
    }

    private static void Teach(PlayerCrafting crafting, RecipeDefinition recipe, bool due)
    {
        if (due && recipe != null && !crafting.IsKnown(recipe))
        {
            crafting.Unlock(new[] { recipe });
        }
    }

    // A bond step reached is a moment (the design review of 2026-12-05: found only as a number in the journal): its icon, its name, and
    // the key that uses it. A pup grown says it will follow now.
    private void AnnounceSteps()
    {
        RavenRecord raven = GameSession.Progress.Beasts.raven;
        HoundRecord hound = GameSession.Here.Hound;
        BeastSettings settings = BeastSettings.Current;
        float houndBond = hound.owned ? hound.bond : 0f;
        bool grown = hound.owned && hound.IsGrown;
        if (noted && raven.tamed && ravenTamedSeen)
        {
            string send = GameInput.Raven != null ? $"[{GameInput.KeyLabel(GameInput.Raven)}]" : "Send it";
            Step(raven.name, ravenBondSeen, raven.bond, settings.KeenEyeBond, "Coin", "Keen Eye: caches glint under its circle.");
            Step(raven.name, ravenBondSeen, raven.bond, settings.WatchBond, "Eye", "Watch: it calls what comes at you from behind.");
            Step(raven.name, ravenBondSeen, raven.bond, settings.DiveBond, "Sword", $"Dive: {send} at a creature near you blinds it.");
        }

        if (noted && hound.owned && !HavenVisit.InHostsHaven)
        {
            string key = GameInput.Hound != null ? $"[{GameInput.KeyLabel(GameInput.Hound)}]" : "Its key";
            if (grown && !houndGrownSeen)
            {
                BeastSay.Post("Bond", $"{hound.name} is grown: it follows you on raids now.", MessageKind.Gain);
            }

            if (grown)
            {
                Step(hound.name, houndBondSeen, houndBond, settings.FetchBond, "Bags", $"Fetch: {key} at a body brings you its loot.");
                Step(hound.name, houndBondSeen, houndBond, settings.TrackBond, "Path", $"Track: hold {key} and it leads to your quest.");
                Step(hound.name, houndBondSeen, houndBond, settings.HoldBond, "Sword", $"Hold: {key} at a creature pins it for a backstab.");
                Step(hound.name, houndBondSeen, houndBond, settings.HoundFaithfulBond, "Heart", "Faithful: it always finds its way home.");
            }
        }

        noted = true;
        ravenTamedSeen = raven.tamed;
        ravenBondSeen = raven.bond;
        // A friend's Haven's hound is theirs: what is noted of the player's own stays as it was.
        if (!HavenVisit.InHostsHaven)
        {
            houndBondSeen = grown ? houndBond : 0f;
            houndGrownSeen = grown;
        }
    }

    private static void Step(string name, float before, float now, float step, string icon, string what)
    {
        if (before < step && now >= step)
        {
            BeastSay.Post(icon, $"{name}: {what}", MessageKind.Gain);
        }
    }

    // Near the portal at home: its first line not yet said whose moment holds, once.
    private static void PortalSpeaks(Player player)
    {
        HomePortal portal = HomePortal.Current;
        DialogueBox box = DialogueBox.Current;
        if (!Place.InOwnHaven || portal == null || box == null || DialogueBox.IsOpen || box.IsSubtitling
            || (player.transform.position - portal.transform.position).sqrMagnitude > PortalReach * PortalReach)
        {
            return;
        }

        List<string> said = GameSession.Progress.Beasts.portalSaid;
        foreach (AnimalLine line in BeastSettings.Current.Lines)
        {
            string key = line.moment.ToString();
            if (line.speaker != null || string.IsNullOrWhiteSpace(line.text) || said.Contains(key) || !Holds(line.moment))
            {
                continue;
            }

            if (box.Bark(new DialogueSpeaker(HomePortal.SpeakerName, portal.transform, null, 0f, null, portal.transform), line.text))
            {
                said.Add(key);
            }

            return;
        }
    }
}
