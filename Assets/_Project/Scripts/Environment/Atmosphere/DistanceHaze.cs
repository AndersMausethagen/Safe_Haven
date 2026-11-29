using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Aerial perspective in the action view (the user, 2026-11-29: "add some distant fog, so the player can't see to the end of the
/// map; distant objects visible, but details foggy"). Built like Unreal's Exponential Height Fog and Quilez's "better fog": clear
/// near the player (Start Distance), then the air thickens exponentially with distance and more in the low ground than on the
/// heights (Height Falloff, from the player's feet), never past Max Opacity, so far hills stay as pale shapes. It takes the hour's
/// and weather's fog colour (RenderSettings.fogColor, DayNightCycle), glows warm towards the sun (directional inscattering), runs
/// into the sky at the horizon, and softens far detail a little. Drawn by AtmosphereFeature before anything transparent, weighed by
/// how far the camera is in the action view (AtmosphereFeature.ActionView): the top-down view looks down onto near ground and has none. Every scene gets
/// these defaults; a volume profile overrides them (Add Override › Safe Haven › Distance Haze) for a raid's own air.
/// </summary>
[Serializable]
[VolumeComponentMenu("Safe Haven/Distance Haze")]
[SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
public sealed class DistanceHaze : VolumeComponent
{
    [Tooltip("How thick the air is at the player's height (extinction per metre). 0 switches the haze off.")]
    public ClampedFloatParameter density = new ClampedFloatParameter(0.0032f, 0f, 0.05f);
    [Tooltip("Metres from the camera that stay clear.")]
    public ClampedFloatParameter startDistance = new ClampedFloatParameter(35f, 0f, 300f);
    [Tooltip("How quickly the air thins with height above the player's feet (per metre): the valleys hazier than the peaks.")]
    public ClampedFloatParameter heightFalloff = new ClampedFloatParameter(0.012f, 0f, 0.2f);
    [Tooltip("Where the haze is as thick as Density, in metres above (or below) the player's feet.")]
    public FloatParameter baseOffset = new FloatParameter(0f);
    [Tooltip("The most the haze covers anything: below 1 the farthest hills still show as pale shapes.")]
    public ClampedFloatParameter maxOpacity = new ClampedFloatParameter(0.82f, 0f, 1f);
    [Tooltip("Tint over the hour's fog colour (RenderSettings.fogColor). HDR: brighter than white lightens the haze.")]
    public ColorParameter tint = new ColorParameter(new Color(1.05f, 1.08f, 1.15f), true, false, true);
    [Tooltip("How strongly the haze glows towards the sun or moon (directional inscattering).")]
    public ClampedFloatParameter sunGlow = new ClampedFloatParameter(0.6f, 0f, 4f);
    [Tooltip("How tight that glow is around the sun: higher is a smaller patch.")]
    public ClampedFloatParameter sunGlowExponent = new ClampedFloatParameter(6f, 1f, 64f);
    [Tooltip("How much of the sky the haze covers near the horizon, so the land's far edge runs into the sky.")]
    public ClampedFloatParameter skyBlend = new ClampedFloatParameter(0.75f, 0f, 1f);
    [Tooltip("How far the sky is taken to be for the haze, in metres.")]
    public ClampedFloatParameter skyDistance = new ClampedFloatParameter(1500f, 200f, 5000f);
    [Tooltip("How much the haze softens far detail (a slight blur, × the haze).")]
    public ClampedFloatParameter detailSoftening = new ClampedFloatParameter(0.6f, 0f, 1f);
    [Tooltip("The hue the farthest air takes (aerial perspective: distance turns blue). Only its hue counts: its brightness is the " +
             "hour's fog colour's, so the night stays dark.")]
    public ColorParameter farColor = new ColorParameter(new Color(0.56f, 0.68f, 0.88f), false, false, true);
    [Tooltip("How far toward Far Color the thickest haze goes (0: the fog colour all the way).")]
    public ClampedFloatParameter farColorBlend = new ClampedFloatParameter(0.6f, 0f, 1f);
    [Tooltip("How much bad weather thickens it: × (1 + this × the weather's fog above clear). Fog and storms close the view.")]
    public ClampedFloatParameter weatherThickening = new ClampedFloatParameter(1.2f, 0f, 4f);
    [Tooltip("The most it covers in thick weather (Max Opacity in clear air).")]
    public ClampedFloatParameter weatherMaxOpacity = new ClampedFloatParameter(0.95f, 0f, 1f);

    public bool IsActive() => active && density.value > 0f && maxOpacity.value > 0f;

    /// <summary>How much worse than clear the weather is for the haze, 0 in clear air: the weather's fog above neutral (WeatherSystem:
    /// Fog 2.2, Rain 1.8, Storm 2.2) and half its mist.</summary>
    public static float WeatherShare(float weatherFog, float weatherMist) => Mathf.Max(0f, weatherFog - 1f) + 0.5f * Mathf.Max(0f, weatherMist);

    /// <summary>Density and most cover in this weather.</summary>
    public (float density, float maxOpacity) InWeather(float weatherFog, float weatherMist)
    {
        float share = WeatherShare(weatherFog, weatherMist);
        return (density.value * (1f + weatherThickening.value * share),
            Mathf.Lerp(maxOpacity.value, Mathf.Max(maxOpacity.value, weatherMaxOpacity.value), Mathf.Clamp01(share)));
    }

    /// <summary>The far air's colour: Far Color's hue at the brightness of <paramref name="fog"/> (linear).</summary>
    public Color FarAt(Color fog)
    {
        Color far = farColor.value.linear;
        float fogLight = Luminance(fog);
        float farLight = Mathf.Max(Luminance(far), 1e-4f);
        Color result = far * (fogLight / farLight);
        result.a = 1f;
        return result;
    }

    private static float Luminance(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
}
