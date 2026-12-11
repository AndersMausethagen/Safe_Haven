using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The scene's weather (see Docs/Weather.md). Blends from one <see cref="WeatherDefinition"/> to the next and
/// applies the result: wind strength and gusts (the scene's <see cref="MossWind"/>), rain (<see cref="RainEffect"/>),
/// the gloomy Overcast volume, how wet the ground is (it soaks and dries slower than the rain comes and goes), and
/// lightning flashes that <see cref="DayNightCycle"/> shows. With a
/// <see cref="ClimateDefinition"/> it changes weather by itself; scripts can force one with <see cref="SetWeather"/>
/// (a storm before a ward breach). The weather is not saved: a loaded game starts with the start weather.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class WeatherSystem : MonoBehaviour
{
    [SerializeField] private ClimateDefinition climate;
    [Tooltip("Weather at start, and what the editor previews. Empty = the climate's start weather.")]
    [SerializeField] private WeatherDefinition startWeather;
    [Tooltip("Off: the weather stays until a script calls SetWeather.")]
    [SerializeField] private bool changesByItself = true;
    [Tooltip("Mist and fog follow the randomly selected weather only. Clear can remove both completely, even at dawn/dusk or in night volumes. Turn off to allow authored constant/golden-hour mist and partial fog weather influence.")]
    [SerializeField] private bool weatherOnlyAtmosphere = true;
    [SerializeField] private MossWind wind;
    [SerializeField] private RainEffect rain;
    [Tooltip("Global volume with the overcast / rain look; its weight follows clouds and rain.")]
    [SerializeField] private Volume overcastVolume;

    private static readonly int WetnessId = Shader.PropertyToID("_SafeHavenWetness");
    private static readonly int SnowId = Shader.PropertyToID("_SafeHavenSnow");
    private static readonly int DewId = Shader.PropertyToID("_SafeHavenDew");
    /// <summary>How much slower snow builds up on the ground than rain soaks it, and how much longer it lingers after a snowfall than it takes to thaw.</summary>
    private const float SnowSettleFactor = 1.5f, SnowLingerFactor = 6f;
    /// <summary>Snow that is no longer the season's thaws this much slower than wet ground dries, and wets the ground as it goes.</summary>
    private const float ThawFactor = 2f, MeltWater = 0.7f;

    private WeatherDefinition weather;
    private WeatherState from = WeatherState.Clear;
    private WeatherState current = WeatherState.Clear;
    private bool begun;
    private float blend = 1f;
    private float transition;
    private float timeLeft;
    private float flash;
    private float wetness;
    private bool snowing;
    private float lyingSnow;
    private float snow;
    // The climate's picks and how long each weather lasts: a raid seeds it so friends on one run share the weather.
    private System.Random random = new System.Random();
    // Lightning draws every frame, so it keeps its own (frame rates differ between games; the climate's course must not).
    private System.Random lightning = new System.Random();

    /// <summary>The weather being blended to (or that has arrived).</summary>
    public WeatherDefinition Weather => weather;

    /// <summary>The blended weather right now; before this has begun (a scene opening or scripts reloading enable the day-night
    /// cycle first, sometimes), the weather it will open with: never a stand-in clear sky that a moment later changes the scene's
    /// fog (the Haven was left with unsaved changes after every script reload).</summary>
    public WeatherState Current => begun ? current : Opening != null ? Opening.State : WeatherState.Clear;

    /// <summary>How wet the ground is, 0 dry to 1 soaked with full puddles. Lags behind the rain.</summary>
    public float Wetness => wetness;

    /// <summary>
    /// How wet the ground looks, as the surfaces are told (_SafeHavenWetness): <see cref="Wetness"/>, but never below the climate's
    /// Ground Wetness Floor, so a marsh's paths shine without rain (Docs/WorldLookPlan_2026-11-17.md B11).
    /// </summary>
    public float GroundWetness => LooksWet(wetness, climate != null ? climate.GroundWetnessFloor : 0f);

    /// <summary>The wetness the ground shows: the rain's, or the climate's floor when that is wetter.</summary>
    public static float LooksWet(float wetness, float floor) => Mathf.Max(Mathf.Clamp01(floor), wetness);

    /// <summary>Whether rain falls as snow (a snowing season: <see cref="SetSnowfall"/>).</summary>
    public bool Snowing => snowing;

    /// <summary>Snow on the ground, 0 none to 1 a full layer: the season's lying snow, deeper after a snowfall.</summary>
    public float Snow => snow;

    /// <summary>Lightning brightness, 1 at a strike and fading within a fraction of a second.</summary>
    public float LightningFlash => flash;

    public ClimateDefinition Climate => climate;

    /// <summary>The scene's weather, if it has one (the seasons change its climate).</summary>
    public static WeatherSystem Active { get; private set; }

    /// <summary>Changes the climate the next weather is picked from (a season's); the weather now carries on until then.</summary>
    public void SetClimate(ClimateDefinition next) => climate = next;

    /// <summary>Set by the seasons: whether rain falls as snow, and how much snow lies between snowfalls (0-1).</summary>
    public void SetSnowfall(bool falls, float lying)
    {
        snowing = falls;
        lyingSnow = Mathf.Clamp01(lying);
    }

    /// <summary>Whether the climate picks the next weather when one has lasted its time (developer tools can pause it).</summary>
    public bool ChangesByItself
    {
        get => changesByItself;
        set => changesByItself = value;
    }

    /// <summary>0..1 progress of the blend to <see cref="Weather"/>.</summary>
    public float Blend => blend;

    /// <summary>Seconds until the climate picks the next weather.</summary>
    public float TimeLeft => timeLeft;

    /// <summary>A lightning flash now (developer tools, scripted events).</summary>
    public void Strike()
    {
        flash = 1f;
        Struck?.Invoke();
    }

    public event Action<WeatherDefinition> Changed;

    /// <summary>Raised at every lightning strike (thunder follows it).</summary>
    public event Action Struck;

    private void OnEnable()
    {
        Active = this;
        Begin();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying && isActiveAndEnabled)
        {
            Begin();
        }
    }

    // Entering Play doesn't reload scripts in this project. The scene's weather enables again as Play starts (measured: edit-mode
    // registrations come back), so a stale one from the last session goes (EngineHazardTests).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Active = null;
    }

    private void OnDisable()
    {
        if (Active == this)
        {
            Active = null;
        }

        AtmosphereConditions.WeatherOnlyAtmosphere = false;
        AtmosphereConditions.WeatherFog = 1f;
        AtmosphereConditions.WeatherWind = 1f;
        AtmosphereConditions.WeatherMist = 0f;
        AtmosphereConditions.WeatherRain = 0f;
        Shader.SetGlobalFloat(WetnessId, 0f);
        Shader.SetGlobalFloat(SnowId, 0f);
        Shader.SetGlobalFloat(DewId, 0f);
        if (wind != null)
        {
            wind.SetWeather(1f, 0f);
        }

        if (rain != null)
        {
            rain.SetRain(0f);
        }
    }

    private void Update()
    {
        if (Application.isPlaying)
        {
            Tick(Time.deltaTime);
        }
    }

    /// <summary>Blends to <paramref name="next"/> over <paramref name="transitionSeconds"/> (the climate's by default);
    /// it then lasts its own duration before the climate picks again.</summary>
    public void SetWeather(WeatherDefinition next, float transitionSeconds = -1f)
    {
        if (next == null)
        {
            return;
        }

        from = current;
        weather = next;
        transition = transitionSeconds >= 0f ? transitionSeconds : climate != null ? climate.TransitionSeconds : 0f;
        blend = transition > 0f ? 0f : 1f;
        timeLeft = Duration(next);
        if (blend >= 1f)
        {
            current = next.State;
        }

        Apply();
        Changed?.Invoke(next);
    }

    /// <summary>The ground's wetness after <paramref name="deltaTime"/> seconds: it rises towards the rain's strength,
    /// as fast as the rain falls, and dries at its own pace.</summary>
    public static float AdvanceWetness(float wetness, float rain, float deltaTime, float soakSeconds, float drySeconds)
    {
        rain = Mathf.Clamp01(rain);
        return wetness < rain
            ? Mathf.Min(rain, wetness + rain * deltaTime / Mathf.Max(soakSeconds, 1e-3f))
            : Mathf.Max(rain, wetness - deltaTime / Mathf.Max(drySeconds, 1e-3f));
    }

    /// <summary>Snow on the ground after <paramref name="deltaTime"/> seconds. While snow falls it builds towards the
    /// snowfall's strength (never below what lies anyway) and lingers after; out of a snowing season it thaws away.</summary>
    public static float AdvanceSnow(float snow, float falling, float lying, bool snowing, float deltaTime, float settleSeconds, float thawSeconds)
    {
        if (!snowing)
        {
            return Mathf.Max(lying, snow - deltaTime / Mathf.Max(thawSeconds, 1e-3f));
        }

        // The season's own layer is simply there (the season's turn already brings it in over days); a snowfall builds on it.
        snow = Mathf.Max(snow, lying);
        float target = Mathf.Max(lying, Mathf.Clamp01(falling));
        return snow < target
            ? Mathf.Min(target, snow + Mathf.Max(falling, 0.1f) * deltaTime / Mathf.Max(settleSeconds, 1e-3f))
            : Mathf.Max(target, snow - deltaTime / Mathf.Max(thawSeconds * SnowLingerFactor, 1e-3f));
    }

    /// <summary>Advances the blend, the climate's timer and lightning by <paramref name="deltaTime"/> seconds.</summary>
    public void Tick(float deltaTime)
    {
        if (weather != null && blend < 1f)
        {
            blend = Mathf.Min(1f, blend + deltaTime / Mathf.Max(transition, 1e-3f));
            current = WeatherState.Lerp(from, weather.State, Mathf.SmoothStep(0f, 1f, blend));
        }

        if (changesByItself && climate != null)
        {
            timeLeft -= deltaTime;
            if (timeLeft <= 0f)
            {
                SetWeather(climate.Pick((float)random.NextDouble()));
            }
        }

        float soak = climate != null ? climate.SoakSeconds : 75f, dry = climate != null ? climate.DrySeconds : 240f;
        float before = snow;
        snow = AdvanceSnow(snow, current.Rain, lyingSnow, snowing, deltaTime, soak * SnowSettleFactor, dry * ThawFactor);
        // Snow doesn't soak the ground; snow thawing out of a snowing season does, a little.
        float soaking = snowing ? 0f : Mathf.Max(current.Rain, before > snow ? before * MeltWater : 0f);
        wetness = AdvanceWetness(wetness, soaking, deltaTime, soak, dry);
        flash = Mathf.Max(0f, flash - deltaTime * 5f);
        if (current.LightningPerMinute > 0f && lightning.NextDouble() < current.LightningPerMinute / 60f * deltaTime)
        {
            Strike();
        }

        Apply();
    }

    /// <summary>A weather this scene knows, by its asset name (another game's, in co-op): the climate's first, then any
    /// loaded (a corruption night's, a story's). Null when none is called that.</summary>
    public WeatherDefinition FindWeather(string weatherName)
    {
        if (string.IsNullOrEmpty(weatherName))
        {
            return null;
        }

        if (weather != null && weather.name == weatherName)
        {
            return weather;
        }

        if (climate != null)
        {
            if (climate.Start != null && climate.Start.name == weatherName)
            {
                return climate.Start;
            }

            foreach (ClimateDefinition.Entry entry in climate.Weathers)
            {
                if (entry.weather != null && entry.weather.name == weatherName)
                {
                    return entry.weather;
                }
            }
        }

        foreach (WeatherDefinition loaded in Resources.FindObjectsOfTypeAll<WeatherDefinition>())
        {
            if (loaded.name == weatherName)
            {
                return loaded;
            }
        }

        return null;
    }

    /// <summary>Makes the weather's course follow <paramref name="seed"/> (a raid's, so every game on the run has the same
    /// weather; tests); the weather now starts its time over.</summary>
    public void SetRandomSeed(int seed)
    {
        random = new System.Random(seed);
        lightning = new System.Random(unchecked(seed * 31 + 17));
        timeLeft = Duration(weather);
    }

    /// <summary>
    /// Starts over in <paramref name="opening"/> at once, as if the scene had begun in it (the ground as wet as its rain), for its own
    /// time before the climate picks again: a raid's run opening in its foretold weather (RaidWeather). Null: the start weather.
    /// Seed first (<see cref="SetRandomSeed"/>), so how long it lasts follows the run too.
    /// </summary>
    public void StartIn(WeatherDefinition opening)
    {
        Begin(opening);
        Changed?.Invoke(weather);
    }

    private void Begin() => Begin(null);

    // The weather a fresh start opens with: the scene's own start weather, else its climate's.
    private WeatherDefinition Opening => startWeather != null ? startWeather : climate != null ? climate.Start : null;

    private void Begin(WeatherDefinition opening)
    {
        begun = true;
        weather = opening != null ? opening : Opening;
        current = from = weather != null ? weather.State : WeatherState.Clear;
        blend = 1f;
        flash = 0f;
        wetness = Mathf.Clamp01(current.Rain);
        timeLeft = Duration(weather);
        Apply();
    }

    /// <summary>Dew on the grass (_SafeHavenDew, Grass.shader's SurfaceDew): it forms under a clear night sky and burns off through the
    /// morning, from about 04:30 to its full at 06:30, gone by 11:00; clouds hold most of it back, rain and snow none.</summary>
    public static float Dew(float hour, WeatherState state, bool snowing)
    {
        if (snowing)
        {
            return 0f;
        }

        float morning = Mathf.InverseLerp(4.5f, 6.5f, hour) * (1f - Mathf.InverseLerp(8.5f, 11f, hour));
        return morning * (1f - Mathf.Clamp01(state.Clouds) * 0.7f) * (1f - Mathf.Clamp01(state.Rain));
    }

    private float Duration(WeatherDefinition definition)
    {
        if (definition == null)
        {
            return float.PositiveInfinity;
        }

        return Mathf.Lerp(definition.MinMinutes, definition.MaxMinutes, (float)random.NextDouble()) * 60f;
    }

    private void Apply()
    {
        AtmosphereConditions.WeatherOnlyAtmosphere = weatherOnlyAtmosphere;
        AtmosphereConditions.WeatherFog = current.Fog;
        AtmosphereConditions.WeatherWind = Mathf.Max(0f, current.Wind);
        AtmosphereConditions.WeatherMist = Mathf.Clamp01(current.Mist);
        AtmosphereConditions.WeatherRain = Mathf.Clamp01(current.Rain);
        Shader.SetGlobalFloat(WetnessId, GroundWetness);
        Shader.SetGlobalFloat(SnowId, snow);
        Shader.SetGlobalFloat(DewId, Dew(AtmosphereConditions.Hour, current, snowing));
        if (wind != null)
        {
            wind.SetWeather(current.Wind, current.Gusts);
        }

        if (rain != null)
        {
            rain.SetRain(current.Rain, snowing);
        }

        if (overcastVolume != null)
        {
            overcastVolume.weight = Mathf.Clamp01(Mathf.Max(current.Clouds * 0.75f, current.Rain));
        }
    }
}
