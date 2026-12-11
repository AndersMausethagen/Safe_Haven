using UnityEngine;

/// <summary>
/// The portal's one line during a long stay at home (Docs/DeepDive2_FirstTwoHours_2026-12-10.md question 3, the user's yes of 2026-12-10):
/// "Someone still waits for you in the mist", at most once a home stay, after PortalVoiceSettings › Home Stay Minutes at home (played, the
/// game in focus, not paused) and only while a rescue's rumour waits on a raid the portal opens to (RaidRumours.RescueWaits). It nudges
/// towards a raid without forcing one. Said like the portal's raid lines (PortalLines), never over talk, a fight or a cinematic, under the
/// same switch (Options › Audio › The Portal's Voice). A stay is the player's own Haven from arriving to leaving: each homecoming loads the
/// Haven anew, so a new HomePortal is a new stay. Only in the player's own Haven, so in co-op each game speaks for its own. Made by itself,
/// lives across scenes, reads only.
/// </summary>
public sealed class PortalHomeVoice : MonoBehaviour
{
    // How often a stay past its minutes looks again whether the line may be said.
    private const float LookSeconds = 5f;
    private static PortalHomeVoice current;
    private HomePortal stay;
    private RaidPortal ways;
    private float stayed;
    private bool said;
    private float nextLook;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => current = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Make()
    {
        if (current != null)
        {
            return;
        }

        var holder = new GameObject("Portal Home Voice");
        DontDestroyOnLoad(holder);
        current = holder.AddComponent<PortalHomeVoice>();
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    private void Update()
    {
        HomePortal portal = Place.InOwnHaven ? HomePortal.Current : null;
        if (portal == null)
        {
            // Away (a raid, a friend's Haven, the menu): the next homecoming is a new stay.
            stay = null;
            return;
        }

        if (portal != stay)
        {
            stay = portal;
            ways = portal.GetComponent<RaidPortal>();
            stayed = 0f;
            said = false;
            nextLook = 0f;
        }

        if (said)
        {
            return;
        }

        if (!GamePause.IsPaused && Application.isFocused)
        {
            stayed += Time.unscaledDeltaTime;
        }

        PortalVoiceSettings settings = PortalVoiceSettings.Current;
        if (stayed < settings.HomeStaySeconds || Time.unscaledTime < nextLook)
        {
            return;
        }

        nextLook = Time.unscaledTime + LookSeconds;
        Player player = Player.Current;
        if (!GameOptions.PortalVoice.On || player == null || !PortalLines.CanHear(player.gameObject) || DialogueBox.BarkWouldInterrupt
            || MonsterAI.AnyHuntingPlayerSide() || !settings.TryPick(PortalMoment.HomeStay, null, 0, false, out PortalVoiceLine line)
            || !RescueWaits(player))
        {
            return;
        }

        if (PortalLines.Say(line.text))
        {
            said = true;
            PortalLines.Log(line.id, true, $"{Mathf.RoundToInt(stayed / 60f)} min at home");
        }
    }

    // "I can open the way": only once the portal works, and only for someone a raid it opens to can lead to.
    private bool RescueWaits(Player player)
    {
        if (ways == null || !ways.IsRepaired)
        {
            return false;
        }

        return RaidRumours.RescueWaits(ways.Destinations, GameSession.Home, player.GetComponent<PlayerCrafting>(),
            RaidRumours.QuestsUnderWay(GameSession.Quests));
    }
}
