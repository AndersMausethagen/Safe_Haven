using System.Collections.Generic;

/// <summary>
/// What each graphics setting costs to run (the UX pass of 2026-11-28; the alpha notice tells testers to lower settings when it runs slowly,
/// so the Options screen says which ones matter): a level and a few words, shown in the setting's details. From what the game's own
/// measurements found (tessellated terrain, shadows and the raid forests' fog the most; Docs and the terrain performance notes).
/// </summary>
public static class OptionCosts
{
    public enum Level
    {
        None = 0,
        Low = 1,
        Medium = 2,
        High = 3,
    }

    // A table fixed in code, never changed: read-only, nothing to clear when Play starts.
    private static readonly IReadOnlyDictionary<GameOption, (Level level, string note)> Costs = new Dictionary<GameOption, (Level, string)>
    {
        [GameOptions.RenderScale] = (Level.High, "Every pixel costs: the first thing to lower when the game runs slowly."),
        [GameOptions.Upscaling] = (Level.Low, "Upscaling saves more than it costs: it draws fewer pixels and fills the rest."),
        [GameOptions.AntiAliasing] = (Level.Medium, "8x MSAA costs the most; TAA is cheap."),
        [GameOptions.Shadows] = (Level.High, "One of the biggest costs, in the forests most of all."),
        [GameOptions.AmbientOcclusion] = (Level.Medium, ""),
        [GameOptions.ContactShadows] = (Level.Medium, ""),
        [GameOptions.HavenSunBounce] = (Level.Medium, "Only at home."),
        [GameOptions.VolumetricFog] = (Level.High, "Heavy in the raid forests."),
        [GameOptions.TerrainDetail] = (Level.High, "The shaped ground is drawn several times over: Balanced keeps most of the look for less."),
        [GameOptions.GroundImpacts] = (Level.Low, ""),
        [GameOptions.GrassDensity] = (Level.Medium, "Most noticeable in the open meadows and Troll Valley."),
        [GameOptions.ViewDistance] = (Level.Medium, ""),
        [GameOptions.TextureQuality] = (Level.Low, "Uses video memory rather than speed: lower it if the game stutters on a card with little memory."),
        [GameOptions.Bloom] = (Level.Low, ""),
        [GameOptions.MotionBlur] = (Level.Low, ""),
        [GameOptions.FilmGrain] = (Level.None, ""),
    };

    /// <summary>The setting's cost, false for one that costs nothing worth saying (gameplay, sound, controls).</summary>
    public static bool TryGet(GameOption option, out Level level, out string note)
    {
        level = Level.None;
        note = "";
        if (option == null || !Costs.TryGetValue(option, out (Level level, string note) cost))
        {
            return false;
        }

        level = cost.level;
        note = cost.note;
        return true;
    }

    public static string Name(Level level) => level switch
    {
        Level.High => "High",
        Level.Medium => "Medium",
        Level.Low => "Low",
        _ => "Hardly any",
    };
}
