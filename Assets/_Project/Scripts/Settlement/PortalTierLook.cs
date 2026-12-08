using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The portal shows its tier (Docs/BaseProgressionReview_2026-12-08.md R2): its lights grow brighter and reach further, and more motes
/// rise from it, with each tier from Awakened to Reclaimed (SettlementSettings › Portal Looks), so a glance tells how far the Haven has
/// come, as Enshrouded's flame and V Rising's castle heart do. Raised, it flares (<see cref="Flare"/>) and eases down to its new look.
/// The raise's "the portal glows brighter" had been words only.
/// <para>Where it belongs: added to the home portal by HomePortal. It reads the lights and motes under the portal as they were made.</para>
/// </summary>
[DisallowMultipleComponent]
public sealed class PortalTierLook : MonoBehaviour
{
    private const float FlareSeconds = 3f;
    private const float FlareLight = 2.5f;
    private const int FlareMotes = 80;

    private readonly List<(Light light, float intensity, float range)> lights = new List<(Light, float, float)>();
    private readonly List<(ParticleSystem motes, float rate)> motes = new List<(ParticleSystem, float)>();
    private int shownTier = -1;
    // The Haven it listens to, kept so the one subscribed to is the one let go (GameSession.Here may have changed by OnDisable).
    private IHavenView watched;
    private float flareAt = float.NegativeInfinity;

    private void Awake()
    {
        foreach (Light light in GetComponentsInChildren<Light>(true))
        {
            lights.Add((light, light.intensity, light.range));
        }

        foreach (ParticleSystem system in GetComponentsInChildren<ParticleSystem>(true))
        {
            motes.Add((system, system.emission.rateOverTimeMultiplier));
        }
    }

    private void OnEnable()
    {
        watched = GameSession.Here;
        watched.Changed += Show;
        Show();
    }

    private void OnDisable()
    {
        if (watched != null)
        {
            watched.Changed -= Show;
            watched = null;
        }
    }

    /// <summary>A flare as the tier is raised: the lights surge and ease back to the tier's look over a few seconds, a burst of motes.</summary>
    public void Flare()
    {
        flareAt = Time.time;
        foreach ((ParticleSystem system, float _) in motes)
        {
            if (system != null && system.gameObject.activeInHierarchy)
            {
                system.Emit(FlareMotes);
            }
        }

        enabled = true;
        Apply(PortalTiers.Current, 1f);
    }

    private void Show()
    {
        int tier = PortalTiers.Current;
        if (tier != shownTier)
        {
            shownTier = tier;
            Apply(tier, FlareLeft());
        }
    }

    private float FlareLeft() => Mathf.Clamp01(1f - (Time.time - flareAt) / FlareSeconds);

    private void Update()
    {
        float left = FlareLeft();
        if (left <= 0f && Time.time - flareAt > FlareSeconds + 0.1f)
        {
            return;
        }

        Apply(PortalTiers.Current, left);
    }

    // The tier's look, with a flare's surge on top while one lasts (left: 1 at the raise, eased out to 0).
    private void Apply(int tier, float left)
    {
        SettlementSettings.PortalLook look = SettlementSettings.Current.PortalLookAt(tier);
        float surge = 1f + (FlareLight - 1f) * left * left;
        foreach ((Light light, float intensity, float range) in lights)
        {
            if (light != null)
            {
                light.intensity = intensity * look.light * surge;
                light.range = range * look.reach;
            }
        }

        foreach ((ParticleSystem system, float rate) in motes)
        {
            if (system != null)
            {
                ParticleSystem.EmissionModule emission = system.emission;
                emission.rateOverTimeMultiplier = rate * look.motes;
            }
        }
    }
}
