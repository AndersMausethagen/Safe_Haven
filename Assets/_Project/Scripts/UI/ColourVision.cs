using UnityEngine;

/// <summary>
/// Colours told apart with colour blindness (UI gap F8, the UI review of 2026-12-07; Diablo IV's and Path of Exile 2's colour-blind
/// modes): the Colour Vision option swaps the style's good, warning and danger colours, which everything built in code reads
/// (UIStyle.Good, Warning, Danger and their hex), and turns the green stamina bar amber beside the red health bar
/// (PlayerVitalsView). Red-green leans on blue against orange and vermilion (Okabe and Ito's palette); blue-yellow on teal against
/// pink and red. Normal keeps the colours as they were made.
/// </summary>
public static class ColourVision
{
    public enum Mode
    {
        Normal,
        RedGreen,
        BlueYellow,
    }

    public static Mode Current => (Mode)Mathf.Clamp(GameOptions.ColourVision.Index, 0, 2);

    public static Color Good(Color normal) => Current switch
    {
        Mode.RedGreen => new Color(0.36f, 0.71f, 0.95f, normal.a),
        Mode.BlueYellow => new Color(0.24f, 0.78f, 0.72f, normal.a),
        _ => normal,
    };

    public static Color Warning(Color normal) => Current switch
    {
        Mode.RedGreen => new Color(0.98f, 0.76f, 0.2f, normal.a),
        Mode.BlueYellow => new Color(0.96f, 0.52f, 0.7f, normal.a),
        _ => normal,
    };

    public static Color Danger(Color normal) => Current switch
    {
        Mode.RedGreen => new Color(0.9f, 0.36f, 0.1f, normal.a),
        Mode.BlueYellow => new Color(0.88f, 0.16f, 0.16f, normal.a),
        _ => normal,
    };

    /// <summary>The stamina bar's fill: amber with red-green, as made otherwise.</summary>
    public static Color Stamina(Color normal) => Current == Mode.RedGreen ? new Color(0.92f, 0.72f, 0.26f, normal.a) : normal;
}
