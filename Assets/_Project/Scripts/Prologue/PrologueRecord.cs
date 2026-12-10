using UnityEngine;

/// <summary>
/// Whether the prologue's walk has been finished on this computer, by any character: New Game offers Begin at the Haven only then
/// (BeginAtHaven, the user's answer 6 of deep dive 2, 2026-12-10). Kept in PlayerPrefs like the cinematics seen (CinematicArchive),
/// not in a save, because the main menu has no character and a new character should get the offer too.
/// </summary>
public static class PrologueRecord
{
    private const string Key = "Prologue.FinishedHere";

    /// <summary>
    /// True once the walk has reached its end on this computer. A computer that finished it before this record existed counts too
    /// when it has seen the prologue's ending cinematic (it plays at the stones, after the walk's last step), so nobody walks again.
    /// </summary>
    public static bool FinishedHere(PrologueDefinition prologue) =>
        PlayerPrefs.GetInt(Key, 0) == 1 || (prologue != null && CinematicArchive.HasSeen(prologue.EndingCinematic));

    /// <summary>Notes that the walk was finished here (PrologueDirector.EndSequence, as the prologue's Finished event is raised).</summary>
    public static void NoteFinished()
    {
        if (PlayerPrefs.GetInt(Key, 0) == 1)
        {
            return;
        }

        PlayerPrefs.SetInt(Key, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Forgets the record (tests).</summary>
    public static void Forget() => PlayerPrefs.DeleteKey(Key);
}
