using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The scene's ambient loops and interface sounds, owned by AudioManager: rain and wind loops that follow the
/// WeatherSystem (as loud as the rain is heavy and the wind strong), thunder a moment after each lightning flash, a
/// stream loop at every water surface (placed at the surface's point nearest the listener, so a long river sounds
/// right along its length), a click when a button is pressed and a sound when windows open or close. Sounds are the
/// Audio Settings' Weather and Water and Interface slots; empty slots play nothing.
/// </summary>
public sealed class WorldAudio
{
    private const float WaterRefresh = 0.2f;

    private readonly GameObject owner;
    private readonly AudioSource rain;
    private readonly AudioSource wind;
    private readonly List<(WaterSurface surface, AudioSource source)> water = new List<(WaterSurface, AudioSource)>();
    private readonly List<float> thunderAt = new List<float>();
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private WeatherSystem weather;
    private UIStateManager uiState;
    private float nextWaterRefresh;
    private float nextWaterScan;

    public WorldAudio(GameObject owner)
    {
        this.owner = owner;
        rain = Loop("Rain");
        wind = Loop("Wind");
    }

    private AudioSource Loop(string name)
    {
        var go = new GameObject(name + " Loop");
        go.transform.SetParent(owner.transform, false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = true;
        // Flat weather and water beds: kept out of the place's reverb (AudioSpace).
        source.bypassReverbZones = true;
        return source;
    }

    public void OnSceneEntered()
    {
        if (weather != null)
        {
            weather.Struck -= OnStruck;
        }

        weather = Object.FindAnyObjectByType<WeatherSystem>();
        if (weather != null)
        {
            weather.Struck += OnStruck;
        }

        if (uiState != null)
        {
            uiState.AnyWindowOpenChanged -= OnWindowsChanged;
        }

        uiState = UIStateManager.Current;
        if (uiState != null)
        {
            uiState.AnyWindowOpenChanged += OnWindowsChanged;
        }

        foreach ((WaterSurface _, AudioSource source) in water)
        {
            if (source != null)
            {
                Object.Destroy(source.gameObject);
            }
        }

        water.Clear();
        thunderAt.Clear();
        nextWaterScan = 0f;
    }

    public void Update(AudioSettingsDefinition sounds)
    {
        WeatherState state = weather != null && weather.isActiveAndEnabled ? weather.Current : default;
        bool snowing = weather != null && weather.isActiveAndEnabled && weather.Snowing;
        // Under a painted cinematic (it holds the music) the world's loops fade too: rain and wind played over the narration.
        float heard = AudioManager.MusicHeld ? 0f : 1f;
        Follow(rain, sounds.RainLoop, (snowing ? 0f : state.Rain) * heard); // snow falls quietly
        // The wind swells as a gust front passes the player, the fronts the grass and trees move in (WindGusts).
        Vector3 listener = Player.Current != null ? Player.Current.transform.position : owner.transform.position;
        float swell = Mathf.Lerp(0.6f, 1.4f, WindGusts.Now(listener));
        Follow(wind, sounds.WindLoop, Mathf.Clamp01(((state.Wind - 0.8f) / 2.2f + state.Gusts * 0.4f) * swell) * heard);
        for (int i = thunderAt.Count - 1; i >= 0; i--)
        {
            if (Time.unscaledTime >= thunderAt[i])
            {
                thunderAt.RemoveAt(i);
                AudioManager.Play(sounds.Thunder, owner.transform.position);
            }
        }

        UpdateWater(sounds.WaterLoop);
        UpdateClicks(sounds.Click);
    }

    // A loop plays while its amount is above nothing, at the sound's volume times the amount.
    private static void Follow(AudioSource source, SoundDefinition sound, float amount)
    {
        AudioClip clip = sound != null ? sound.Clips.Count > 0 ? sound.Clips[0] : null : null;
        if (clip == null || amount <= 0.01f)
        {
            if (source.isPlaying)
            {
                source.volume = Mathf.MoveTowards(source.volume, 0f, Time.unscaledDeltaTime);
                if (source.volume <= 0f)
                {
                    source.Stop();
                }
            }

            return;
        }

        if (source.clip != clip)
        {
            source.clip = clip;
        }

        if (!source.isPlaying)
        {
            source.volume = 0f;
            source.Play();
        }

        float target = sound.Volume * Mathf.Clamp01(amount) * AudioManager.ChannelVolume(sound.Channel);
        source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * 0.5f);
    }

    private void OnStruck()
    {
        // Light arrives first; the roll follows after a moment, as if from a few hundred metres to a kilometre away.
        thunderAt.Add(Time.unscaledTime + Random.Range(0.6f, 2.8f));
    }

    // True when no water is heard yet, one heard is gone, or there is water not heard.
    private bool WaterChanged()
    {
        int live = 0;
        foreach (WaterSurface surface in WaterSurface.Surfaces)
        {
            live += surface != null && surface.TakesRipples ? 1 : 0;
        }

        if (water.Count == 0)
        {
            nextWaterScan = Time.unscaledTime + 2f;
            return live > 0;
        }

        foreach ((WaterSurface surface, AudioSource _) in water)
        {
            if (surface == null)
            {
                return true;
            }
        }

        if (live != water.Count)
        {
            return true;
        }

        nextWaterScan = Time.unscaledTime + 2f;
        return false;
    }

    private void UpdateWater(SoundDefinition sound)
    {
        AudioClip clip = sound != null ? sound.PickClip() : null;
        if (clip == null)
        {
            return;
        }

        if (Time.unscaledTime >= nextWaterScan && WaterChanged())
        {
            // Look again later for surfaces that wake up after the scene starts, or are laid anew (a raid map laid out a second time).
            nextWaterScan = Time.unscaledTime + 2f;
            foreach ((WaterSurface _, AudioSource old) in water)
            {
                if (old != null)
                {
                    Object.Destroy(old.gameObject);
                }
            }

            water.Clear();
            foreach (WaterSurface surface in WaterSurface.Surfaces)
            {
                if (surface == null || !surface.TakesRipples)
                {
                    continue;
                }

                AudioSource source = Loop("Water " + surface.name);
                AudioManager.Configure(source, sound);
                source.spatialBlend = 1f;
                // Hushed with the world when the game pauses (the menu, a cinematic), as every other world sound is.
                source.ignoreListenerPause = false;
                source.clip = clip;
                source.time = Random.Range(0f, clip.length);
                source.Play();
                water.Add((surface, source));
            }

        }

        if (Time.unscaledTime < nextWaterRefresh)
        {
            return;
        }

        nextWaterRefresh = Time.unscaledTime + WaterRefresh;
        Vector3 ear = AudioManager.EarPosition;
        foreach ((WaterSurface surface, AudioSource source) in water)
        {
            if (surface != null && source != null)
            {
                source.transform.position = surface.NearestPoint(ear);
                source.volume = surface.IsFrozen ? 0f : AudioManager.SteadyVolume(sound); // ice is silent
            }
        }
    }

    private void OnWindowsChanged(bool open)
    {
        AudioSettingsDefinition sounds = AudioManager.Sounds;
        if (sounds != null)
        {
            AudioManager.Play(open ? sounds.WindowOpen : sounds.WindowClose, owner.transform.position);
        }
    }

    // A click on an interactable button, toggle or slider under the pointer (UI › Click), or a submit on a selected one
    // (UI › Submit: the gamepad's south button, Enter).
    private void UpdateClicks(SoundDefinition click)
    {
        if (click == null || EventSystem.current == null)
        {
            return;
        }

        GameObject pressed = null;
        if (GameInput.Click.WasPressedThisFrame())
        {
            var pointer = new PointerEventData(EventSystem.current) { position = GameInput.PointerPosition };
            uiHits.Clear();
            EventSystem.current.RaycastAll(pointer, uiHits);
            pressed = uiHits.Count > 0 ? uiHits[0].gameObject : null;
        }
        else if (GameInput.Submit.WasPressedThisFrame())
        {
            pressed = EventSystem.current.currentSelectedGameObject;
        }

        Selectable selectable = pressed != null ? pressed.GetComponentInParent<Selectable>() : null;
        if (selectable != null && selectable.IsInteractable())
        {
            AudioManager.Play(click, owner.transform.position);
        }
    }
}
