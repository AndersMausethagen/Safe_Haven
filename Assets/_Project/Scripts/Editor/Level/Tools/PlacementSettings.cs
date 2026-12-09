using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>How objects are put down in the Scene view (the World Tools' Place tab and overlay): kept per user in
/// EditorPrefs, so they survive restarts and are not shared through the project.</summary>
public static class PlacementSettings
{
    private const string Prefix = "SafeHaven.Place.";

    // The Place tab and the World tool panel assign every setting on each redraw, which while placing is every mouse
    // move, and the placer reads several per repaint: the values are kept in memory, and EditorPrefs (the registry on
    // Windows) is read once and written only when a value really changed.
    private static readonly System.Collections.Generic.Dictionary<string, bool> bools = new System.Collections.Generic.Dictionary<string, bool>();
    private static readonly System.Collections.Generic.Dictionary<string, float> floats = new System.Collections.Generic.Dictionary<string, float>();

    private static bool GetBool(string key, bool fallback)
    {
        if (!bools.TryGetValue(key, out bool value))
        {
            bools[key] = value = EditorPrefs.GetBool(key, fallback);
        }

        return value;
    }

    private static float GetFloat(string key, float fallback)
    {
        if (!floats.TryGetValue(key, out float value))
        {
            floats[key] = value = EditorPrefs.GetFloat(key, fallback);
        }

        return value;
    }

    private static void SetBool(string key, bool value)
    {
        if (!bools.TryGetValue(key, out bool known) || known != value)
        {
            bools[key] = value;
            EditorPrefs.SetBool(key, value);
        }
    }

    private static void SetFloat(string key, float value)
    {
        if (!floats.TryGetValue(key, out float known) || !Mathf.Approximately(known, value))
        {
            floats[key] = value;
            EditorPrefs.SetFloat(key, value);
        }
    }

    /// <summary>Objects dragged in from the Project window, duplicated or moved with the Move tool settle on the
    /// ground under them (by the bottom of their meshes).</summary>
    public static bool StickToGround
    {
        get => GetBool(Prefix + "Stick", true);
        set => SetBool(Prefix + "Stick", value);
    }

    /// <summary>Tilt placed objects with the slope they stand on.</summary>
    public static bool AlignToSlope
    {
        get => GetBool(Prefix + "Align", false);
        set => SetBool(Prefix + "Align", value);
    }

    /// <summary>Turn each placed object to a random direction.</summary>
    public static bool RandomTurn
    {
        get => GetBool(Prefix + "RandomTurn", true);
        set => SetBool(Prefix + "RandomTurn", value);
    }

    /// <summary>Random size between these for each placed object (1 = as made).</summary>
    public static Vector2 ScaleRange
    {
        get => new Vector2(GetFloat(Prefix + "ScaleMin", 0.9f), GetFloat(Prefix + "ScaleMax", 1.15f));
        set
        {
            SetFloat(Prefix + "ScaleMin", Mathf.Max(0.05f, Mathf.Min(value.x, value.y)));
            SetFloat(Prefix + "ScaleMax", Mathf.Max(0.05f, Mathf.Max(value.x, value.y)));
        }
    }

    /// <summary>Up to this many degrees of random lean each way: rocks that don't all stand straight.</summary>
    public static float RandomTilt
    {
        get => GetFloat(Prefix + "RandomTilt", 0f);
        set => SetFloat(Prefix + "RandomTilt", Mathf.Clamp(value, 0f, 45f));
    }

    /// <summary>Turn a piece's finished side (worked out from its mesh, as a Cliff Kit measures it) downhill, out of
    /// the slope it is set into: cliff faces and ledges along a wall. Random Turn then only varies it a little.</summary>
    public static bool FaceOutOfSlope
    {
        get => GetBool(Prefix + "FaceOut", false);
        set => SetBool(Prefix + "FaceOut", value);
    }

    /// <summary>A thing with several looks puts down a new random look after each placement (off: the look stays until
    /// Tab changes it).</summary>
    public static bool NewLookEachTime
    {
        get => GetBool(Prefix + "NewLook", false);
        set => SetBool(Prefix + "NewLook", value);
    }

    /// <summary>The placing keys shown in the Scene view's corner while placing (Place tab › Show the keys).</summary>
    public static bool ShowKeys
    {
        get => GetBool(Prefix + "ShowKeys", true);
        set => SetBool(Prefix + "ShowKeys", value);
    }

    /// <summary>Shift-drag paints a row: one piece every this many of its own widths (1 = edge to edge).</summary>
    public static float PaintSpacing
    {
        get => GetFloat(Prefix + "PaintSpacing", 1.2f);
        set => SetFloat(Prefix + "PaintSpacing", Mathf.Clamp(value, 0.3f, 5f));
    }

    /// <summary>Metres sunk into the ground, so nothing hovers over a bump (big rocks look set in at a metre or more).</summary>
    public static float Sink
    {
        get => GetFloat(Prefix + "Sink", 0.05f);
        set => SetFloat(Prefix + "Sink", Mathf.Max(0f, value));
    }

    private static string surface;

    /// <summary>The surface a generated prop is put down in (<see cref="PropSurfaces"/>): As made, one of its other surfaces
    /// (Original, Grey Stone...), or Mixed (a random one each time).</summary>
    public static string Surface
    {
        get => surface ??= EditorPrefs.GetString(Prefix + "Surface", PropSurfaces.AsMade);
        set
        {
            if (value != Surface)
            {
                surface = value;
                EditorPrefs.SetString(Prefix + "Surface", value);
            }
        }
    }

    private static HashSet<string> mixedSurfaces;

    /// <summary>The surfaces Mixed draws from (ticked in Place): the plain stones until the user ticks others.</summary>
    public static HashSet<string> MixedSurfaces
    {
        get
        {
            if (mixedSurfaces == null)
            {
                // Never set: the plain stones. Set to none (all unticked) stays none.
                mixedSurfaces = !EditorPrefs.HasKey(Prefix + "MixedSurfaces") ? new HashSet<string>(PropSurfaces.DefaultMix)
                    : new HashSet<string>(EditorPrefs.GetString(Prefix + "MixedSurfaces").Split('|').Where(name => name.Length > 0));
            }

            return mixedSurfaces;
        }
        set
        {
            mixedSurfaces = new HashSet<string>(value);
            EditorPrefs.SetString(Prefix + "MixedSurfaces", string.Join("|", mixedSurfaces));
        }
    }
}
