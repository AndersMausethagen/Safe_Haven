using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What kind of place a raid's light shines down on: its colour and strength (SiteLightSettings).</summary>
public enum SiteLightKind
{
    /// <summary>A way home: warm yellow-white.</summary>
    Extraction = 0,
    /// <summary>Someone of the lost expedition to bring home: teal, as their quest marks.</summary>
    Rescue = 1,
    /// <summary>A find, a rumour's place, a stranger met: pale gold.</summary>
    Find = 2,
    /// <summary>A legend, once a game: silver moonlight.</summary>
    Legend = 3,
    /// <summary>Danger waiting: a boss's door, what gathers against the Haven: cold ember red.</summary>
    Danger = 4,
}

/// <summary>
/// God rays over a raid's places (the user, 2026-12-01: "God rays shining down on the object ... extraction points can have a
/// yellow-white tuned light, while others could have a slightly different color", replacing the solid beams): for each kind its
/// colour, how strongly it lights the ground and the mist, how wide and high the shaft is, and how it breathes. Read by SiteLight.
/// Resources/SiteLightSettings.
/// </summary>
[CreateAssetMenu(fileName = "SiteLightSettings", menuName = "Safe Haven/Raids/Site Light Settings")]
public sealed class SiteLightSettings : GameSettings<SiteLightSettings>
{
    [Serializable]
    public sealed class Look
    {
        public SiteLightKind kind;
        [ColorUsage(false)] public Color colour = Color.white;
        [Tooltip("How bright the pool of light is on the ground (the spot light is set to give this at the place, from Height up; about 1 " +
                 "reads clearly by day and night). Its glow in the mist follows it, times Fog Strength.")]
        [Min(0f)] public float intensity = 0.8f;
        [Tooltip("How strongly the shaft lights the mist (AtmosphereLight › Fog Strength).")]
        [Min(0f)] public float fogStrength = 1.2f;
        [Tooltip("The cone's full angle in degrees: the pool's size on the ground with the height.")]
        [Range(5f, 80f)] public float angle = 26f;
    }

    [SerializeField] private List<Look> looks = new List<Look>
    {
        new Look { kind = SiteLightKind.Extraction, colour = new Color(1f, 0.9f, 0.68f), intensity = 0.5f, fogStrength = 0.65f, angle = 28f },
        new Look { kind = SiteLightKind.Rescue, colour = new Color(0.55f, 0.95f, 0.9f), intensity = 0.4f, fogStrength = 0.5f },
        new Look { kind = SiteLightKind.Find, colour = new Color(1f, 0.85f, 0.55f), intensity = 0.35f, fogStrength = 0.45f },
        new Look { kind = SiteLightKind.Legend, colour = new Color(0.75f, 0.85f, 1f), intensity = 0.4f, fogStrength = 0.55f },
        new Look { kind = SiteLightKind.Danger, colour = new Color(1f, 0.45f, 0.3f), intensity = 0.35f, fogStrength = 0.5f },
    };

    [Header("The shaft")]
    [Tooltip("Metres above the place the light shines down from.")]
    [SerializeField, Min(5f)] private float height = 26f;
    [Tooltip("How slowly the shaft fades along its length in the mist (lower: longer).")]
    [SerializeField, Range(0.0005f, 0.05f)] private float shaftFalloff = 0.003f;
    [Tooltip("Metres above the place where the shaft's glow in the mist has faded out (it fades over the lower half of the shaft): " +
             "the player looks down through this air at the place, so the place shows instead of a bright blur (the user, 2026-12-01: " +
             "\"too strong, making it hard to see the object\").")]
    [SerializeField, Min(0f)] private float clearAbove = 4f;
    [Tooltip("The shaft is a guide from afar and quiet up close (the user, 2026-12-01: \"some light beams or god rays coming from above, " +
             "making it easier to see from afar\"): its glow in the mist is the kind's Fog Strength from Far Away metres off, falling to " +
             "Glow Near of it within Near metres of the player.")]
    [SerializeField, Min(0f)] private float near = 8f;
    [SerializeField, Min(1f)] private float farAway = 24f;
    [SerializeField, Range(0f, 1f)] private float glowNear = 0.3f;
    [Tooltip("Fog and ground mist cleared over the place (the user, 2026-12-01: \"thin out the mist almost completely on the object " +
             "itself\"): how much at the heart (1: all), the clearing's radius in metres, and its height above the place.")]
    [SerializeField, Range(0f, 1f)] private float mistClearing = 0.9f;
    [SerializeField, Min(1f)] private float mistClearRadius = 9f;
    [SerializeField, Min(0f)] private float mistClearHeight = 1.5f;
    [Tooltip("A patch of mist high in the shaft, above the cleared place, so the shaft shows from afar in clear weather too: its density " +
             "(0: none), radius, and the share of the shaft's height its middle sits at.")]
    [SerializeField, Range(0f, 2f)] private float mistDensity = 0.15f;
    [SerializeField, Min(1f)] private float mistRadius = 9f;
    [SerializeField, Range(0.3f, 0.9f)] private float mistHeight = 0.6f;
    [Tooltip("Breathing: how much the light swells and how many seconds a breath takes.")]
    [SerializeField, Range(0f, 0.6f)] private float breath = 0.18f;
    [SerializeField, Min(0.5f)] private float breathSeconds = 4.5f;

    [Header("States")]
    [Tooltip("A place not yet found (a rumour's, until near), as a share of its full light. 0: dark until found, so neither its beam " +
             "nor the screen's edge gives away the spot a rumour only roughly points to (RumourWay.RoughSpot).")]
    [SerializeField, Range(0f, 1f)] private float unfound;
    [Tooltip("A way home that isn't open yet: a share of its full light.")]
    [SerializeField, Range(0f, 1f)] private float notYetOpen = 0.2f;
    [Tooltip("A way home calls louder as the raid's clock runs down: its light at the last of the time, as a multiple.")]
    [SerializeField, Range(1f, 3f)] private float callingHome = 1.8f;
    [Tooltip("The share of the raid's time left at which the call begins to grow.")]
    [SerializeField, Range(0f, 1f)] private float callFrom = 0.4f;
    [Header("The beam")]
    [Tooltip("A subtle hint that something is there, never a searchlight (the user, 2026-12-01: \"more subtle hints that there is " +
             "something there. Now it's like God is pointing a giant flash light on it\"). The visible god rays: a soft cone of light from above (God Rays shader), seen from afar in any weather, where the shaft in " +
             "the mist shows only where there is mist high up. Fades like the shaft (Glow Near up close) and is clear over the place " +
             "(Clear Above, and Beam Fade In metres more). None: no beam.")]
    [SerializeField] private Material beamMaterial;
    [SerializeField, Range(0f, 16f)] private float beamIntensity = 1f;
    [Tooltip("Its width where it lands, as a share of the pool of light, and up at the top, as a share of that.")]
    [SerializeField, Range(0.2f, 1.5f)] private float beamWidth = 0.85f;
    [SerializeField, Range(0.05f, 1f)] private float beamTop = 0.3f;
    [SerializeField, Min(0.5f)] private float beamFadeIn = 6f;
    [Tooltip("Degrees the beam leans toward the camera, as low sunlight falls: a place beyond the top of the picture then shows its " +
             "beam falling into it, where a straight one always leans out of a view from above (0: straight down).")]
    [SerializeField, Range(0f, 60f)] private float beamLean = 35f;

    [Header("Edge glow")]
    [Tooltip("A lit place off the screen shows as a soft glow of its colour at the screen's edge toward it (SiteEdgeGlow): how strong " +
             "(0: none), how big at 1080 lines, and the metres within which it shows, fading out over the last third.")]
    [SerializeField, Range(0f, 1f)] private float edgeGlow = 0.45f;
    [SerializeField, Min(16f)] private float edgeGlowSize = 360f;
    [SerializeField, Min(5f)] private float edgeGlowReach = 70f;

    [Header("Motes and ground")]
    [Tooltip("Slow motes drifting in the light: how many a second (0: none).")]
    [SerializeField, Min(0f)] private float motes = 6f;
    [Tooltip("Their look (Site Motes: the event sites' own).")]
    [SerializeField] private Material motesMaterial;
    [Tooltip("The ground round the pool darkened through a copy of this decal look (Site Ring), its picture made in code.")]
    [SerializeField] private Material surroundDecal;
    [Tooltip("How dark the ground round the pool goes (0: not at all).")]
    [SerializeField, Range(0f, 1f)] private float surroundDarkness = 0.35f;

    public float Height => height;
    public float ShaftFalloff => shaftFalloff;
    public float ClearAbove => clearAbove;

    /// <summary>How far down from the light its glow in the mist reaches: the shaft's height less the clear air over the place.</summary>
    public float ShaftReach => Mathf.Max(1f, height - clearAbove);
    public float MistDensity => mistDensity;
    public float MistRadius => mistRadius;
    public float MistHeight => mistHeight;
    public float MistClearing => mistClearing;
    public float MistClearRadius => mistClearRadius;
    public float MistClearHeight => mistClearHeight;

    /// <summary>The share of a kind's glow in the mist the shaft shows with the player <paramref name="metres"/> off (level): all of
    /// it from Far Away, Glow Near of it within Near.</summary>
    public float GlowAt(float metres) => Mathf.Lerp(glowNear, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near, Mathf.Max(near + 1f, farAway), metres)));
    public float Breath => breath;
    public float BreathSeconds => breathSeconds;
    public float Unfound => unfound;
    public float NotYetOpen => notYetOpen;
    public float CallingHome => callingHome;
    public float CallFrom => callFrom;
    public Material BeamMaterial => beamMaterial;
    public float BeamIntensity => beamIntensity;
    public float BeamWidth => beamWidth;
    public float BeamTop => beamTop;
    public float BeamFadeIn => beamFadeIn;
    public float BeamLean => beamLean;
    public float EdgeGlow => edgeGlow;
    public float EdgeGlowSize => edgeGlowSize;
    public float EdgeGlowReach => edgeGlowReach;

    /// <summary>How strongly a lit place <paramref name="metres"/> off (level) glows at the screen's edge: full out to two thirds of
    /// Edge Glow Reach, nothing past it.</summary>
    public float EdgeGlowAt(float metres) => edgeGlow * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edgeGlowReach * 0.66f, edgeGlowReach, metres)));
    public float Motes => motes;
    public Material MotesMaterial => motesMaterial;
    public Material SurroundDecal => surroundDecal;
    public float SurroundDarkness => surroundDarkness;

    /// <summary>The look for <paramref name="kind"/> (the first listed when it has none of its own).</summary>
    public Look For(SiteLightKind kind)
    {
        foreach (Look look in looks)
        {
            if (look != null && look.kind == kind)
            {
                return look;
            }
        }

        return looks.Count > 0 ? looks[0] : new Look();
    }

    public IReadOnlyList<Look> Looks => looks;
}
