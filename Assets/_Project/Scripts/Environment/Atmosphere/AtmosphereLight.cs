using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a point light light the volumetric fog as well as the ground: a torch's glow hanging in the mist, a beacon's
/// halo. Reads colour, intensity and range from the Light beside it every frame, so flicker carries over. The fog
/// shades the nearest few (AtmosphereFeature.MaxLights) to the camera. Point lights can also clear the participating
/// fog and terrain mist inside a soft sphere around the flame.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Light))]
[OnAFriendsCopy(CopyRule.Same, "a light dimmed by the atmosphere, in every game alike")]
public sealed class AtmosphereLight : MonoBehaviour
{
    private static readonly List<AtmosphereLight> active = new List<AtmosphereLight>();

    // Entering Play doesn't reload scripts in this project, so statics are cleared when it starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => active.Clear();

    [Tooltip("Multiplies how strongly this light glows in the fog.")]
    [SerializeField, Min(0f)] private float fogStrength = 1f;
    [Tooltip("Radius in metres where this point light pushes back fog, terrain mist and shaft particles. Limited to the Light's range. Zero disables clearing.")]
    [SerializeField, Min(0f)] private float clearingRadius = 4f;
    [Tooltip("Fraction of fog removed at the centre. Independent of Fog Strength; follows the Light's on/off state and fades out below intensity 1.")]
    [SerializeField, Range(0f, 1f)] private float clearingStrength = 1f;
    [Tooltip("Fraction of the clearing radius used for its soft outer edge.")]
    [SerializeField, Range(0.05f, 1f)] private float clearingSoftness = 0.6f;

    private Light source;

    public static IReadOnlyList<AtmosphereLight> Active => active;

    /// <summary>Colour × intensity × fog strength, linear; black while the light is off.</summary>
    public Color FogColor => source != null && source.isActiveAndEnabled
        ? source.color.linear * (source.intensity * fogStrength)
        : Color.black;

    public float Range => source != null ? source.range : 0f;
    public float ClearingRadius => Mathf.Min(Mathf.Max(0f, clearingRadius), Mathf.Max(0f, Range));
    /// <summary>How much fog and mist it clears at the heart of its clearing: a point light's round its flame, a shaft's only when
    /// set up to (SiteLight: round the place it shines on); an ordinary spot light clears nothing.</summary>
    public float ClearingStrength
    {
        get
        {
            if (source == null || !source.isActiveAndEnabled || source.color.maxColorComponent <= 0f)
            {
                return 0f;
            }

            if (source.type == LightType.Point)
            {
                return Mathf.Clamp01(clearingStrength) * Mathf.Clamp01(source.intensity);
            }

            return IsShaft ? Mathf.Clamp01(shaftClearing) : 0f;
        }
    }

    public float ClearingSoftness => Mathf.Clamp(clearingSoftness, 0.05f, 1f);

    /// <summary>Metres from the light along the way it shines to the heart of its clearing: 0 for a point light (round the flame), a
    /// shaft's down where it lands.</summary>
    public float ClearingDepth => IsShaft ? Mathf.Max(0f, shaftClearingDepth) : 0f;

    private float shaftClearing;
    private float shaftClearingDepth;

    /// <summary>Where it counts as being when the fog picks its nearest lights: a shaft where it lands, else the light itself.</summary>
    public Vector3 RankPosition => transform.position + (IsShaft ? Direction * Mathf.Max(ClearingDepth, shaftReach) : Vector3.zero);

    [Tooltip("A spot light only: how slowly its shaft fades along its length in the fog (lower: a longer shaft). A point light's " +
             "glow fades fast round the flame; a shaft of light from above has to reach the ground.")]
    [SerializeField, Range(0.0005f, 0.35f)] private float shaftFalloff = 0.004f;

    /// <summary>True for a spot light: it lights the fog in its cone only, as a shaft (god rays over a raid's places: SiteLight).</summary>
    public bool IsShaft => source != null && source.type == LightType.Spot;

    /// <summary>A shaft's cone for the fog: x cos of its inner angle, y cos of its outer, z its falloff along its length, w 1 for a shaft
    /// (0: a point light, lit all round).</summary>
    public Vector4 Cone
    {
        get
        {
            if (!IsShaft)
            {
                return Vector4.zero;
            }

            float outer = Mathf.Cos(source.spotAngle * 0.5f * Mathf.Deg2Rad);
            float inner = Mathf.Cos(Mathf.Max(0.5f, source.innerSpotAngle) * 0.5f * Mathf.Deg2Rad);
            return new Vector4(Mathf.Max(inner, outer + 0.0001f), outer, shaftFalloff, 1f);
        }
    }

    [Tooltip("A spot light only: metres along the shaft its glow in the fog reaches, fading over the lower half (0: all the way). " +
             "Ending short of the ground keeps the air over a lit place clear from above.")]
    [SerializeField, Min(0f)] private float shaftReach;

    /// <summary>The way a shaft shines (the light's forward), for the fog.</summary>
    public Vector3 Direction => transform.forward;

    /// <summary>How far down a shaft's glow in the fog reaches, in metres (0: all the way).</summary>
    public float ShaftReach => shaftReach;

    /// <summary>Set up from code (WorldLights gives a fire that has none its glow).</summary>
    public void Configure(float strength, float clearing)
    {
        fogStrength = Mathf.Max(0f, strength);
        clearingRadius = Mathf.Max(0f, clearing);
    }

    /// <summary>Set up from code as a shaft (SiteLight): how strongly it lights the fog, how slowly it fades along its length, and
    /// how far down its glow reaches (0: all the way).</summary>
    public void ConfigureShaft(float strength, float falloff, float reach = 0f)
    {
        fogStrength = Mathf.Max(0f, strength);
        clearingRadius = 0f;
        shaftFalloff = Mathf.Clamp(falloff, 0.0005f, 0.35f);
        shaftReach = Mathf.Max(0f, reach);
    }

    /// <summary>A shaft only (SiteLight): clears fog and mist in a soft ball of <paramref name="radius"/> metres,
    /// <paramref name="depth"/> metres down it (where it lands), by <paramref name="strength"/> (0 none, 1 all). Set it every frame to
    /// follow the place's state.</summary>
    public void SetShaftClearing(float strength, float radius, float depth)
    {
        shaftClearing = Mathf.Clamp01(strength);
        clearingRadius = Mathf.Max(0f, radius);
        shaftClearingDepth = Mathf.Max(0f, depth);
    }

    /// <summary>How strongly it glows in the fog, set from code (SiteLight: brighter seen from afar).</summary>
    public void SetFogStrength(float strength) => fogStrength = Mathf.Max(0f, strength);

    private void OnEnable()
    {
        source = GetComponent<Light>();
        active.Add(this);
    }

    private void OnDisable()
    {
        active.Remove(this);
    }
}
