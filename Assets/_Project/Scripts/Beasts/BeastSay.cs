/// <summary>
/// The animals' lines in the message feed: a kit icon, then a few words (Docs/TamingResearch_2026-12-05.md, the UI pass: no walls of text).
/// One place, so they read alike.
/// </summary>
public static class BeastSay
{
    public static void Post(string icon, string words, MessageKind kind = MessageKind.Info) =>
        GameMessages.Post(HearthKit.InlineIcon(icon) + " " + words, kind);
}
