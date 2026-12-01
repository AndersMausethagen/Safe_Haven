using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// God rays over a raid's place (the user, 2026-12-01, replacing the solid beams): a spot light shining down from above through a
/// dappled pattern (light through branches) makes a bright pool on the ground; a soft beam of light leaning toward the camera (God Rays
/// shader, drawn over the mist by AtmosphereFeature) leads the eye to it; its shaft lights the mist high up (AtmosphereLight as a shaft)
/// and clears the fog and ground mist over the place itself, so the place shows; slow motes drift in the light, and the ground just
/// round the pool is a little darker. The beam and the shaft are strong from afar and quiet up close; a place off the screen glows at
/// its edge (SiteEdgeGlow). Its colour and strength are its kind's (SiteLightSettings), and it breathes slowly. How strongly it shines
/// now is asked each frame (its place's state: found, open, done, the clock). Added by ExtractionPoint and RaidEventSite; builds its
/// parts as children.
/// </summary>
[DisallowMultipleComponent]
public sealed class SiteLight : MonoBehaviour
{
    private static Texture2D cookie;
    private static Texture2D surroundPicture;
    private static Material surroundMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        // Made in code and kept out of saves: destroyed, not only forgotten, or each play session in the Editor leaks them.
        Forget(ref cookie);
        Forget(ref surroundPicture);
        Forget(ref surroundMaterial);
        Forget(ref beamMesh);
        lit.Clear();
    }

    private static void Forget<T>(ref T thing) where T : Object
    {
        if (thing != null)
        {
            DestroyImmediate(thing);
        }

        thing = null;
    }

    // The fog glow of a shaft for each unit of light on the ground (the shaft's old look: intensity 9 × its fog strength).
    private const float FogPerGround = 8f;

    private void OnEnable() => lit.Add(this);

    private void OnDisable()
    {
        lit.Remove(this);
        BeamShown = false;
    }

    // Real god rays fall at a slant. Leant toward the camera, a place's beam falls into the picture from beyond its top edge and
    // stands in it from the sides; straight up, it always leans out of a view from above.
    private static Quaternion Leaning(float degrees)
    {
        Camera camera = Camera.main;
        if (camera == null || degrees <= 0f)
        {
            return Quaternion.identity;
        }

        Vector3 back = -camera.transform.forward;
        back.y = 0f;
        if (back.sqrMagnitude < 1e-4f)
        {
            return Quaternion.identity;
        }

        Vector3 up = Vector3.up + back.normalized * Mathf.Tan(degrees * Mathf.Deg2Rad);
        return Quaternion.FromToRotation(Vector3.up, up.normalized);
    }

    private SiteLightKind kind;
    private System.Func<float> strength;
    private SiteLightSettings.Look look;
    private static readonly int BeamColour = Shader.PropertyToID("_Color");
    private static readonly int BeamIntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int BeamFade = Shader.PropertyToID("_Fade");
    private static readonly int BeamClearBelow = Shader.PropertyToID("_ClearBelow");
    private static readonly int BeamFadeInId = Shader.PropertyToID("_FadeIn");
    private static Mesh beamMesh;

    private static readonly System.Collections.Generic.List<SiteLight> lit = new System.Collections.Generic.List<SiteLight>();

    /// <summary>Every site light in the scene (AtmosphereFeature draws their beams; SiteEdgeGlow points to those off screen).</summary>
    public static System.Collections.Generic.IReadOnlyList<SiteLight> All => lit;

    private Light spot;
    private AtmosphereLight air;
    private MaterialPropertyBlock beamLook;
    private float beamFoot;

    /// <summary>Its beam's look, shape and where it stands this frame (leaning toward the camera); shown only while BeamShown.</summary>
    public Material BeamMaterial { get; private set; }
    public Mesh BeamShape { get; private set; }
    public MaterialPropertyBlock BeamLook => beamLook;
    public Matrix4x4 BeamMatrix { get; private set; }
    public bool BeamShown { get; private set; }

    /// <summary>Its kind's colour.</summary>
    public Color Colour => look != null ? look.colour : Color.white;
    private FogArea mist;
    private ParticleSystem motes;
    private DecalProjector surround;
    private HazeLandmark landmark;
    private float phase;
    private float poolRadius;

    /// <summary>The kind it shows (its colour).</summary>
    public SiteLightKind Kind => kind;

    /// <summary>How strongly it shines now, its kind's light × this (1 full, 0 out).</summary>
    public float Strength { get; private set; }

    /// <summary>Sets it up: its kind, and what says how strongly it shines now (null: always fully).</summary>
    public void Configure(SiteLightKind lightKind, System.Func<float> strengthNow)
    {
        kind = lightKind;
        strength = strengthNow;
        look = SiteLightSettings.Current.For(kind);
        if (spot != null)
        {
            spot.color = look.colour;
            spot.spotAngle = look.angle;
        }
    }

    private void Start()
    {
        SiteLightSettings settings = SiteLightSettings.Current;
        look ??= settings.For(kind);
        phase = Mathf.Repeat(transform.position.x * 0.37f + transform.position.z * 0.11f, Mathf.PI * 2f);
        poolRadius = settings.Height * Mathf.Tan(look.angle * 0.5f * Mathf.Deg2Rad);
        Build(settings);
        SiteEdgeGlow.Ensure();
    }

    private void Build(SiteLightSettings settings)
    {
        // The light, high above, shining straight down.
        var above = new GameObject("God Rays");
        above.transform.SetParent(transform, false);
        above.transform.localPosition = Vector3.up * settings.Height;
        above.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        spot = above.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = look.colour;
        spot.spotAngle = look.angle;
        spot.innerSpotAngle = look.angle * 0.55f;
        spot.range = settings.Height * 1.6f;
        spot.shadows = LightShadows.None;
        spot.cookie = Cookie();
        spot.renderMode = LightRenderMode.ForcePixel;
        air = above.AddComponent<AtmosphereLight>();
        air.ConfigureShaft(look.fogStrength, settings.ShaftFalloff, settings.ShaftReach);

        // A patch of mist high in the shaft for it to show in from afar, above the cleared air over the place.
        if (settings.MistDensity > 0f)
        {
            var haze = new GameObject("God Rays Mist");
            haze.transform.SetParent(transform, false);
            haze.transform.localPosition = Vector3.up * (settings.Height * settings.MistHeight);
            mist = haze.AddComponent<FogArea>();
            mist.Configure(Mathf.Min(0.5f, settings.MistDensity), Mathf.Max(settings.MistRadius, poolRadius * 1.2f), settings.Height * 0.35f);
        }

        // The god rays seen: a soft cone of light from above, clear over the place, drawn over the mist by AtmosphereFeature's God Rays
        // pass (anything see-through drawn the usual way lies under the fog, and the beams were lost in it).
        if (settings.BeamMaterial != null && settings.BeamIntensity > 0f)
        {
            BeamMaterial = settings.BeamMaterial;
            BeamShape = BeamMesh(settings.BeamTop);
            beamFoot = poolRadius * settings.BeamWidth;
            beamLook = new MaterialPropertyBlock();
            beamLook.SetColor(BeamColour, look.colour);
            beamLook.SetFloat(BeamIntensityId, settings.BeamIntensity);
            beamLook.SetFloat(BeamClearBelow, Mathf.Clamp01(settings.ClearAbove / settings.Height));
            beamLook.SetFloat(BeamFadeInId, Mathf.Clamp(settings.BeamFadeIn / settings.Height, 0.01f, 0.6f));
        }

        // The distance haze thins over it too, so it is found from afar (a way out has its own already).
        // Only while it shines (review 2026-12-01): a rumour's place still dark, or one done, kept a clear patch over its exact spot and
        // took one of the few landmark places from the ways home.
        landmark = HazeLandmark.Ensure(gameObject, 12f, 3f);

        // Slow motes in the light.
        if (settings.Motes > 0f && settings.MotesMaterial != null)
        {
            motes = MakeMotes(settings);
        }

        // The ground round the pool a little darker: the pool reads brighter without more light.
        if (settings.SurroundDecal != null && settings.SurroundDarkness > 0f)
        {
            var ring = new GameObject("God Rays Surround");
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = Vector3.up * 4f;
            ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            surround = ring.AddComponent<DecalProjector>();
            float across = poolRadius * 4f;
            surround.size = new Vector3(across, across, 10f);
            surround.pivot = new Vector3(0f, 0f, 5f);
            surround.material = SurroundMaterial(settings);
            GroundDecals.Paint(surround);
        }
    }

    private ParticleSystem MakeMotes(SiteLightSettings settings)
    {
        var holder = new GameObject("God Rays Motes");
        holder.transform.SetParent(transform, false);
        holder.transform.localPosition = Vector3.up * 0.3f;
        var system = holder.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = system.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
        main.startColor = new Color(look.colour.r, look.colour.g, look.colour.b, 0.85f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = settings.Motes;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = poolRadius * 0.8f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.4f;
        ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var renderer = holder.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = settings.MotesMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    private void Update()
    {
        if (spot == null)
        {
            return;
        }

        SiteLightSettings settings = SiteLightSettings.Current;
        Strength = strength != null ? Mathf.Max(0f, strength()) : 1f;
        float breath = 1f + settings.Breath * Mathf.Sin(Time.time * Mathf.PI * 2f / settings.BreathSeconds + phase);
        bool on = Strength > 0.01f;
        spot.enabled = on;
        // A Look's Intensity is the light wanted on the ground: a punctual light fades with the square of its distance, and this one
        // shines from Height up (at Intensity alone the pool was about a hundredth, unseen).
        float toGround = settings.Height * settings.Height;
        spot.intensity = look.intensity * Strength * breath * toGround;
        // A guide from afar, quiet up close; the mist over the place cleared while it shines. The fog glow reads the light's own
        // intensity, so it is taken back out of it.
        float metres = TryViewer(out Vector3 viewer) ? Vector2.Distance(Flat(viewer), Flat(transform.position)) : settings.Height;
        float glow = settings.GlowAt(metres);
        air.SetFogStrength(look.fogStrength * glow * FogPerGround / toGround);
        if (beamLook != null)
        {
            BeamShown = on && glow > 0f;
            beamLook.SetFloat(BeamFade, Mathf.Clamp01(Strength * breath * glow));
            BeamMatrix = Matrix4x4.TRS(transform.position, Leaning(settings.BeamLean), new Vector3(beamFoot, settings.Height, beamFoot));
        }

        air.SetShaftClearing(settings.MistClearing * Mathf.Clamp01(Strength), settings.MistClearRadius, settings.Height - settings.MistClearHeight);
        // The patch high in the shaft only while it is seen from afar and fully lit: the fog takes its 8 nearest areas, and these
        // would crowd out real fog (an elite's cloak, a fog bank) round the player.
        bool hazeOn = on && Strength >= 0.5f && glow > settings.GlowAt(0f) + 0.05f;
        if (mist != null && mist.enabled != hazeOn)
        {
            mist.enabled = hazeOn;
        }

        if (motes != null)
        {
            ParticleSystem.EmissionModule emission = motes.emission;
            emission.rateOverTime = on ? settings.Motes * Mathf.Min(1.5f, Strength) : 0f;
        }

        if (surround != null)
        {
            // Set only when it changes: each set re-uploads the decal.
            float dark = Mathf.Round(Mathf.Clamp01(Strength) * settings.SurroundDarkness * 100f) / 100f;
            if (!Mathf.Approximately(surround.fadeFactor, dark))
            {
                surround.fadeFactor = dark;
            }

            if (surround.enabled != on)
            {
                surround.enabled = on;
            }
        }

        if (landmark != null && landmark.enabled != on)
        {
            landmark.enabled = on;
        }
    }

    private static Vector2 Flat(Vector3 at) => new Vector2(at.x, at.z);

    /// <summary>Where the view is: the friend watched after a fall in co-op (CoopSpectate), else this player; false with neither.
    /// Near and far are measured from it (review 2026-12-01: they were measured from the fallen body).</summary>
    public static bool TryViewer(out Vector3 at)
    {
        if (CoopSpectate.IsWatching && CoopSpectate.Watched != null)
        {
            at = CoopSpectate.Watched.transform.position;
            return true;
        }

        if (Player.Current != null)
        {
            at = Player.Current.transform.position;
            return true;
        }

        at = default;
        return false;
    }

    // An open cone one unit high, radius 1 at the foot and topShare at the top, its normals pointing out from the axis; u round it,
    // v up it (the God Rays shader's clear foot and fading top).
    private static Mesh BeamMesh(float topShare)
    {
        if (beamMesh != null)
        {
            return beamMesh;
        }

        const int sides = 32;
        var vertices = new Vector3[(sides + 1) * 2];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[sides * 6];
        for (int i = 0; i <= sides; i++)
        {
            float share = i / (float)sides;
            float angle = share * Mathf.PI * 2f;
            var round = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            vertices[i * 2] = round;
            vertices[i * 2 + 1] = round * topShare + Vector3.up;
            normals[i * 2] = round;
            normals[i * 2 + 1] = round;
            uvs[i * 2] = new Vector2(share, 0f);
            uvs[i * 2 + 1] = new Vector2(share, 1f);
            if (i < sides)
            {
                int t = i * 6;
                int a = i * 2;
                triangles[t] = a;
                triangles[t + 1] = a + 1;
                triangles[t + 2] = a + 2;
                triangles[t + 3] = a + 1;
                triangles[t + 4] = a + 3;
                triangles[t + 5] = a + 2;
            }
        }

        beamMesh = new Mesh { name = "God Rays Beam", hideFlags = HideFlags.DontSave, vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
        beamMesh.RecalculateBounds();
        return beamMesh;
    }

    // A soft round light with dappled gaps (light through branches), white on the inside: the pool's pattern on the ground.
    private static Texture2D Cookie()
    {
        if (cookie != null)
        {
            return cookie;
        }

        const int size = 128;
        cookie = new Texture2D(size, size, TextureFormat.R8, false) { name = "God Rays Cookie", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float round = 1f - Mathf.SmoothStep(0.55f, 1f, r);
                float dapple = Mathf.Lerp(0.55f, 1f, Mathf.PerlinNoise(x * 0.09f + 3.1f, y * 0.09f + 7.7f));
                dapple *= Mathf.Lerp(0.75f, 1f, Mathf.PerlinNoise(x * 0.27f + 11f, y * 0.27f + 5f));
                byte value = (byte)Mathf.RoundToInt(Mathf.Clamp01(round * dapple) * 255f);
                pixels[y * size + x] = new Color32(value, value, value, 255);
            }
        }

        cookie.SetPixels32(pixels);
        cookie.Apply(false, true);
        return cookie;
    }

    // Clear in the middle (the pool), a soft dark band round it, clear again at the edge.
    private static Material SurroundMaterial(SiteLightSettings settings)
    {
        if (surroundMaterial != null)
        {
            return surroundMaterial;
        }

        const int size = 64;
        surroundPicture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "God Rays Surround", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float band = Mathf.SmoothStep(0.22f, 0.4f, r) * (1f - Mathf.SmoothStep(0.55f, 1f, r));
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(band * 255f));
            }
        }

        surroundPicture.SetPixels32(pixels);
        surroundPicture.Apply(false, true);
        surroundMaterial = new Material(settings.SurroundDecal) { name = "God Rays Surround (copy)", hideFlags = HideFlags.DontSave };
        surroundMaterial.SetTexture("Base_Map", surroundPicture);
        if (surroundMaterial.HasProperty("Normal_Map"))
        {
            surroundMaterial.SetTexture("Normal_Map", Texture2D.normalTexture);
        }

        return surroundMaterial;
    }
}
