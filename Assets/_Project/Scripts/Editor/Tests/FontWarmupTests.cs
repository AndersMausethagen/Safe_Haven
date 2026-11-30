using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

/// <summary>
/// The fonts' glyphs are made behind the first loading screen (FontWarmup), so a character the game's text shows that isn't in
/// FontWarmup.Characters is made mid-play again: a 30-46 ms hitch the first time it appears (2026-11-30). Every character in the
/// game's own text (string literals in game code, text in data, prefabs and UI) must be in the set.
/// </summary>
public sealed class FontWarmupTests
{
    private static readonly Regex Literal = new Regex("\"(?:[^\"\\\\\\n]|\\\\.)*\"|'(?:[^'\\\\\\n]|\\\\.)'");
    private static readonly Regex Escape = new Regex(@"\\u([0-9a-fA-F]{4})");

    [Test]
    public void EveryCharacterTheGameShowsIsWarmed()
    {
        var warmed = new HashSet<char>(FontWarmup.Characters);
        var missing = new SortedDictionary<char, string>();
        void Check(string text, string file)
        {
            foreach (char c in text)
            {
                if (c > '~' && !char.IsSurrogate(c) && c != '﻿' && !warmed.Contains(c) && !missing.ContainsKey(c))
                {
                    missing[c] = file;
                }
            }

            foreach (Match escape in Escape.Matches(text))
            {
                char c = (char)System.Convert.ToInt32(escape.Groups[1].Value, 16);
                if (c > '~' && !char.IsSurrogate(c) && !warmed.Contains(c) && !missing.ContainsKey(c))
                {
                    missing[c] = file;
                }
            }
        }

        foreach (string file in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories))
        {
            if (file.Replace('\\', '/').Contains("/Editor/"))
            {
                continue;
            }

            string code = File.ReadAllText(file);
            Check(string.Concat(Literal.Matches(code).Cast<Match>().Select(m => m.Value)), file);
        }

        foreach (string folder in new[] { "Assets/_Project/Data", "Assets/_Project/Prefabs", "Assets/_Project/UI", "Assets/_Project/Resources" })
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (string file in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                if (!file.EndsWith(".asset") && !file.EndsWith(".prefab"))
                {
                    continue;
                }

                string text = File.ReadAllText(file, Encoding.UTF8);
                if (text.StartsWith("%YAML"))
                {
                    Check(text, file);
                }
            }
        }

        Assert.IsEmpty(missing, "characters the game shows that FontWarmup doesn't make: " +
                                string.Join(", ", missing.Select(m => $"U+{(int)m.Key:X4} ({m.Value})")));
    }

    [Test]
    public void TheWarmedSetHasNoRepeats()
    {
        Assert.AreEqual(FontWarmup.Characters.Length, FontWarmup.Characters.Distinct().Count(), "each character once");
    }
}
