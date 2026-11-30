using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Makes the UI fonts' glyphs behind the first loading screen instead of mid-play (Docs/PerformanceResearch_2026-11-30.md, item 2).
/// The fonts are dynamic and their atlases are emptied for builds (Clear Dynamic Data On Build), so in a build every character was
/// added the first time a text showed it, and each addition read the font's kerning table again: 30-46 ms a character, the
/// bag's first opening 424 ms, the Haven's 240 ms, and residents' asides mid-play. Here the UI's faces (and any font nobody
/// falls back to) get <see cref="Characters"/> in one call, which reads the kerning once, a font a frame; their fallbacks get only
/// what they lack. The glyphs and kerning are the same ones play would have made. Fonts first loaded after the first loading screen
/// are not warmed. Builds only, like ShaderWarmup: the Editor keeps its atlases. SceneTransition holds
/// its screen until it is done, once a session.
/// </summary>
public static class FontWarmup
{
    /// <summary>
    /// What the game's text can show: ASCII, Latin-1 (players' and friends' names), and the typography and symbols the game's
    /// own text uses. FontWarmupTests fails when game text uses a character outside it.
    /// </summary>
    public static readonly string Characters = Build();

    private static Queue<(TMP_FontAsset font, string characters)> pending;
    private static HashSet<TMP_FontAsset> seen;
    private static bool finished;
    private static float startedAt = -1f;

    private static string Build()
    {
        var text = new StringBuilder();
        for (char c = ' '; c <= '~'; c++)
        {
            text.Append(c);
        }

        // In order of use: the atlas fills its first page first (the four UI faces take two pages), and a text drawing from both
        // pages is one more draw, so the game's own symbols go before the Latin-1 letters only names use.
        // Dashes, quotes, bullets, ellipsis, per mille, primes, angle quotes, euro, trade mark, arrows, minus, comparisons, shapes,
        // stars, checks, warning; then Latin-1's signs the game uses (section, degree, plus-minus, squared, middle dot, times).
        text.Append("‐‑‒–—―‘’‚“”„†‡•…‰′″‹›");
        text.Append("€™←↑→↓↔⇄−≤≥≈≠■▲▶▼◀○●◆");
        text.Append("★☆♦✓✔✕✗⚠");
        const string used = "§°±²·×";
        text.Append(used);
        for (char c = ' '; c <= 'ÿ'; c++)
        {
            if (used.IndexOf(c) < 0)
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    /// <summary>Nothing (more) to warm: done, or in the Editor.</summary>
    public static bool Done => finished || Application.isEditor;

    /// <summary>One font a frame. The fonts are those loaded by now (the first scene's UI) and their fallbacks.</summary>
    public static void Step()
    {
        if (Done)
        {
            return;
        }

        if (pending == null)
        {
            startedAt = Time.realtimeSinceStartup;
            pending = new Queue<(TMP_FontAsset, string)>();
            seen = new HashSet<TMP_FontAsset>();
            // The UI's own faces, and any font nobody falls back to, get every character; a fallback only what those lack, as
            // text would ask it (warming TMP's fallback with everything grew it extra atlas pages: review 2026-11-30).
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            var fallbacks = new HashSet<TMP_FontAsset>();
            foreach (TMP_FontAsset font in fonts)
            {
                if (font.fallbackFontAssetTable != null)
                {
                    fallbacks.UnionWith(font.fallbackFontAssetTable);
                }
            }

            UIStyle style = UIStyle.Current;
            foreach (TMP_FontAsset font in fonts)
            {
                bool face = style != null && (font == style.BodyFont || font == style.TitleFont || font == style.DisplayFont);
                if (face || !fallbacks.Contains(font))
                {
                    Enqueue(font, Characters);
                }
            }
        }

        if (pending.Count == 0)
        {
            finished = true;
            Debug.Log($"[FontWarmup] {seen.Count} fonts warmed in {Time.realtimeSinceStartup - startedAt:0.00} s");
            return;
        }

        (TMP_FontAsset next, string characters) = pending.Dequeue();
        next.TryAddCharacters(characters, out _, next.getFontFeatures && TMP_Settings.getFontFeaturesAtRuntime);
        PassOnLacking(next, characters);
    }

    // What a font still lacks goes to its fallbacks, through static ones too (their atlas is fixed). Asked of the font itself:
    // TryAddCharacters names every character as missing when it had nothing to add.
    private static void PassOnLacking(TMP_FontAsset font, string characters)
    {
        if (font.fallbackFontAssetTable == null || font.HasCharacters(characters, out List<char> lacking) || lacking == null || lacking.Count == 0)
        {
            return;
        }

        string rest = new string(lacking.ToArray());
        foreach (TMP_FontAsset fallback in font.fallbackFontAssetTable)
        {
            if (fallback == null)
            {
                continue;
            }

            if (fallback.atlasPopulationMode == AtlasPopulationMode.Dynamic)
            {
                Enqueue(fallback, rest);
            }
            else if (seen.Add(fallback))
            {
                PassOnLacking(fallback, rest);
            }
        }
    }

    // A dynamic font, once. Not the Windows fonts SystemFontFallbacks adds for rare characters: those make only what is asked of them.
    private static void Enqueue(TMP_FontAsset font, string characters)
    {
        if (font != null && font.atlasPopulationMode == AtlasPopulationMode.Dynamic && !Contains(SystemFontFallbacks.Added, font) && seen.Add(font))
        {
            pending.Enqueue((font, characters));
        }
    }

    private static bool Contains(IReadOnlyList<TMP_FontAsset> fonts, TMP_FontAsset font)
    {
        for (int i = 0; i < fonts.Count; i++)
        {
            if (fonts[i] == font)
            {
                return true;
            }
        }

        return false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        finished = false;
        pending = null;
        seen = null;
        startedAt = -1f;
    }
}
