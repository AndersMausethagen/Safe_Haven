using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Is this the newest build? (the user, 2026-12-01: a friend started an old build from the itch app and nothing told him to update.)
/// A published build carries its version, its itch target and its download page in StreamingAssets/build-version.txt (written by
/// AgentScripts/PublishBuild.ps1, never in the project), and asks itch's public endpoint for the newest version pushed to the windows
/// channel, once each time the game starts. The Editor and builds not published have no stamp and never ask. A failed ask says nothing.
/// Versions are "yyyy-MM-dd-commit".
/// </summary>
public static class BuildUpdate
{
    private const string StampFile = "build-version.txt";
    private const string Channel = "windows";
    private const int TimeoutSeconds = 8;

    /// <summary>This build's version, its butler target ("user/project") and its download page, or null without a stamp.</summary>
    public sealed class Stamp
    {
        public string Version;
        public string Target;
        public string Page;
    }

    private static bool asked;
    private static string newest;

    /// <summary>True once the ask has an answer (or failed, or there is nothing to ask).</summary>
    public static bool Answered { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        asked = false;
        newest = null;
        Answered = false;
        waiting = null;
    }

    /// <summary>This build's stamp, or null (the Editor, a build not published, a stamp that can't be read).</summary>
    public static Stamp Mine()
    {
#if UNITY_EDITOR
        return null;
#else
        try
        {
            string file = Path.Combine(Application.streamingAssetsPath, StampFile);
            return File.Exists(file) ? Parse(File.ReadAllText(file)) : null;
        }
        catch (Exception)
        {
            return null;
        }
#endif
    }

    /// <summary>A stamp from its three lines (version, target, page), or null when the version or the target is missing. Pure, for tests.</summary>
    public static Stamp Parse(string text)
    {
        string[] lines = (text ?? "").Replace("\r", "").Split('\n');
        string version = lines.Length > 0 ? lines[0].Trim() : "";
        string target = lines.Length > 1 ? lines[1].Trim() : "";
        string page = lines.Length > 2 ? lines[2].Trim() : "";
        return version.Length == 0 || !Regex.IsMatch(target, @"^[\w.-]+/[\w.-]+$") ? null
            : new Stamp { Version = version, Target = target, Page = page.StartsWith("https://", StringComparison.Ordinal) ? page : "" };
    }

    /// <summary>The newest version in itch's answer ({"latest":"…"}), or null. Pure, for tests.</summary>
    public static string LatestIn(string json)
    {
        Match found = Regex.Match(json ?? "", "\"latest\"\\s*:\\s*\"([^\"]+)\"");
        return found.Success ? found.Groups[1].Value.Trim() : null;
    }

    /// <summary>
    /// Whether <paramref name="mine"/> is older than <paramref name="latest"/>: a different version, not from a later day (a build made
    /// after the last push, from the same stamp, is never told to go back). Pure, for tests.
    /// </summary>
    public static bool IsBehind(string mine, string latest)
    {
        if (string.IsNullOrEmpty(mine) || string.IsNullOrEmpty(latest) || mine == latest)
        {
            return false;
        }

        string mineDay = DayOf(mine), latestDay = DayOf(latest);
        return mineDay == null || latestDay == null || string.CompareOrdinal(mineDay, latestDay) <= 0;
    }

    // "2026-12-01" from "2026-12-01-fb52f2a4b", or null for another form.
    private static string DayOf(string version) =>
        version.Length >= 10 && Regex.IsMatch(version.Substring(0, 10), @"^\d{4}-\d{2}-\d{2}$") ? version.Substring(0, 10) : null;

    /// <summary>The newest version itch knows when this build is behind it, or null (up to date, not asked yet, or no answer).</summary>
    public static string NewerThanMine
    {
        get
        {
            Stamp mine = Mine();
            return mine != null && IsBehind(mine.Version, newest) ? newest : null;
        }
    }

    /// <summary>
    /// Asks itch once each time the game starts; <paramref name="answered"/> runs when it knows (at once when it already does). The ask
    /// needs no object to run on (the request's own completion), so leaving the menu before the answer loses nothing.
    /// </summary>
    public static void Ask(Action answered)
    {
        if (Answered)
        {
            answered?.Invoke();
            return;
        }

        waiting += answered;
        if (asked)
        {
            return;
        }

        Stamp mine = Mine();
        asked = true;
        if (mine == null)
        {
            Answer(null);
            return;
        }

        string url = $"https://itch.io/api/1/x/wharf/latest?target={mine.Target}&channel_name={Channel}";
        UnityWebRequest request = UnityWebRequest.Get(url);
        request.timeout = TimeoutSeconds;
        request.SendWebRequest().completed += _ =>
        {
            string found = request.result == UnityWebRequest.Result.Success ? LatestIn(request.downloadHandler.text) : null;
            request.Dispose();
            if (found != null)
            {
                Debug.Log($"[BuildUpdate] This build {mine.Version}, the newest {found}.");
            }

            Answer(found);
        };
    }

    // Who waits for the answer: each told once.
    private static Action waiting;

    private static void Answer(string found)
    {
        newest = found;
        Answered = true;
        Action told = waiting;
        waiting = null;
        told?.Invoke();
    }
}
