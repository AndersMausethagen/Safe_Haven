using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Letters the game's own fonts don't have (a Steam friend's name in Japanese, Chinese, Korean, Thai, Hindi...) are drawn from the
/// player's own system fonts, made into TextMeshPro fonts as the game starts and put last in TMP's fallbacks. They showed as boxes, and
/// every time the text was made again TMP logged a warning for each missing letter (the 2026-11-29 build: one friend's name, eighteen
/// times). Nothing is shipped: the families are those Windows has; any missing is skipped. While playing in the Editor they are taken
/// out again as Play stops, so the project's TMP settings never keep them.
/// </summary>
public static class SystemFontFallbacks
{
    // Windows' own UI faces, by the scripts they cover.
    private static readonly string[] Families =
    {
        "Yu Gothic UI", "Meiryo UI",   // Japanese
        "Microsoft YaHei UI",          // Chinese
        "Malgun Gothic",               // Korean
        "Leelawadee UI",               // Thai
        "Nirmala UI",                  // Indian scripts
        "Segoe UI Symbol",             // symbols
        "Segoe UI",                    // what else Windows draws
    };

    private static readonly List<TMP_FontAsset> added = new List<TMP_FontAsset>();

    /// <summary>The system fonts added as fallbacks this session.</summary>
    public static IReadOnlyList<TMP_FontAsset> Added => added;

    // Entering Play doesn't reload scripts in this project: the last session's go first (their fonts were taken out as it stopped).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => added.Clear();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AddFallbacks()
    {
        TakeOut();
        if (TMP_Settings.instance == null || TMP_Settings.fallbackFontAssets == null)
        {
            return;
        }

        foreach (string family in Families)
        {
            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(family, "Regular");
            if (font == null)
            {
                continue;
            }

            font.name = family + " (system)";
            font.hideFlags = HideFlags.DontSave;
            added.Add(font);
            TMP_Settings.fallbackFontAssets.Add(font);
        }

        Application.quitting -= TakeOut;
        Application.quitting += TakeOut;
    }

    private static void TakeOut()
    {
        if (TMP_Settings.instance != null && TMP_Settings.fallbackFontAssets != null)
        {
            TMP_Settings.fallbackFontAssets.RemoveAll(font => font == null || added.Contains(font));
        }

        added.Clear();
    }
}
