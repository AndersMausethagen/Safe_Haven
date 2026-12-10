using UnityEngine;

/// <summary>
/// The portal saying its own lines (PortalVoiceSettings: RaidPortalVoice on raids, PortalHomeVoice at home), the way its other lines
/// are said: through the dialogue box as a bark under its name ("The Portal", HomePortal.SpeakerName), so its recording is found by the
/// words in the voice bank and the subtitle strip at the bottom shows "The Portal:" and the line, for as long as the recording lasts plus
/// the bank's tail. It points at no place: the voice comes through every stone. A bark gives way: it is never said over talk, a voice or
/// a cinematic, and a story or quest line said meanwhile cuts it short.
/// </summary>
public static class PortalLines
{
    /// <summary>Says <paramref name="text"/> as the portal. False when it isn't said: words missing, or something is said or heard
    /// already (DialogueBox.Bark).</summary>
    public static bool Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        DialogueBox box = DialogueBox.Current;
        return box != null && box.Bark(new DialogueSpeaker(HomePortal.SpeakerName), text);
    }

    /// <summary>True while the player can listen: there, not down in co-op, and alive.</summary>
    public static bool CanHear(GameObject player) =>
        player != null && !CoopDowned.IsDown && (!player.TryGetComponent(out Damageable health) || health.IsAlive);

    /// <summary>A playtest row for a line said or not (PlaytestLog.PortalLine): how often each is heard.</summary>
    public static void Log(string id, bool said, string detail) => PlaytestLogger.Note(PlaytestLog.PortalLine, id, said ? 1 : 0, detail ?? "");
}
