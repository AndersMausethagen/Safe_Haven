using System;

public enum MessageKind
{
    Info,
    /// <summary>Something was gained: "+3 Oak Wood".</summary>
    Gain,
    /// <summary>Something was refused or went wrong: "Needs a Tier II Pickaxe".</summary>
    Warning,
}

/// <summary>
/// A small channel for short on-screen messages. Gameplay posts ("+3 Oak Wood", "Needs a Tier II Pickaxe") and the HUD
/// shows them; neither knows the other, so systems can report to the player without referencing any UI.
/// <para>
/// Use this for text meant for the player to read. To report that something happened so other systems can react
/// (quests, audio, scene changes), raise a GameEvent instead; the two are kept apart so wording can change freely.
/// </para>
/// </summary>
public static class GameMessages
{
    public static event Action<string, MessageKind> Posted;

    /// <summary>A gain shown as a pickup (its picture, "+N Name"; more of the same while its line is up adds to it): a key telling
    /// the same thing again, its name, how many and its picture.</summary>
    public static event Action<object, string, int, UnityEngine.Sprite> Gained;

    /// <summary>Something gained, shown as a pickup rather than a sentence (the UI review of 2026-12-07: "The altar purified 1
    /// Purified Essence into storage." in the feed beside the pictured pickups). With nothing showing pickups, posted as words.</summary>
    public static void PostGain(object key, string name, int amount, UnityEngine.Sprite icon)
    {
        if (amount <= 0 || string.IsNullOrEmpty(name))
        {
            return;
        }

        if (Gained != null)
        {
            Gained.Invoke(key, name, amount, icon);
        }
        else
        {
            Post($"+{amount} {name}", MessageKind.Gain);
        }
    }

    public static void Post(string text, MessageKind kind = MessageKind.Info)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Posted?.Invoke(GameInput.WithRebinds(text), kind);
        }
    }
}
