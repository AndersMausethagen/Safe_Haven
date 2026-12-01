using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How Mistborn's mist looks on a body (the player's, or a friend's as their game says: "friends still see a faint shape"): the game's own
/// ground mist gathered about them while it lasts (a small Mist Volume that goes with them, so they show only faintly through its
/// billows), thickening as it wraps and thinning away as it lifts; and a burst of mist where it wraps or breaks, and at both ends of a
/// Shadowrun. The looks are TechniqueSettings › Mist Aura and Mist Burst.
/// </summary>
[DisallowMultipleComponent]
public sealed class MistShroud : MonoBehaviour
{
    private const float BurstSeconds = 4f;
    // Seconds to thicken as it wraps, and to thin away as it lifts.
    private const float FadeSeconds = 0.45f;
    private readonly List<ParticleSystem> systems = new List<ParticleSystem>();
    private readonly List<MistVolume> volumes = new List<MistVolume>();
    private GameObject aura;
    private bool shown;
    private float amount;

    /// <summary>Shows or lifts the shroud on <paramref name="body"/>; nothing is added to a body that was never shrouded.</summary>
    public static void Set(GameObject body, bool on)
    {
        if (body == null)
        {
            return;
        }

        if (!body.TryGetComponent(out MistShroud shroud))
        {
            if (!on)
            {
                return;
            }

            shroud = body.AddComponent<MistShroud>();
        }

        shroud.Show(on);
    }

    /// <summary>A burst of mist at <paramref name="at"/>: where the mist wraps or breaks, where Shadowrun leaves and lands.</summary>
    public static void Burst(Vector3 at)
    {
        GameObject prefab = TechniqueSettings.Current.MistBurst;
        if (prefab == null)
        {
            return;
        }

        GameObject burst = Instantiate(prefab, at, Quaternion.identity);
        Destroy(burst, BurstSeconds);
    }

    /// <summary>True while the shroud shows (lifting, it thins away a moment longer).</summary>
    public bool IsShown => shown;

    /// <summary>Whether <paramref name="volume"/> is a shroud's own mist (not mist to hide in: MistCover leaves it out).</summary>
    public static bool IsShroud(MistVolume volume) => volume != null && volume.GetComponentInParent<MistShroud>() != null;

    private void Show(bool on)
    {
        if (on == shown)
        {
            return;
        }

        shown = on;
        if (aura == null)
        {
            GameObject prefab = on ? TechniqueSettings.Current.MistAura : null;
            if (prefab == null)
            {
                return;
            }

            aura = Instantiate(prefab, transform);
            aura.transform.localPosition = Vector3.zero;
            aura.transform.localRotation = Quaternion.identity;
            aura.GetComponentsInChildren(true, systems);
            aura.GetComponentsInChildren(true, volumes);
            Thicken(0f);
        }

        if (on)
        {
            aura.SetActive(true);
        }

        // Lifting, the mist stops coming and what is out thins away by itself.
        foreach (ParticleSystem system in systems)
        {
            if (system == null)
            {
                continue;
            }

            if (on)
            {
                system.Play(false);
            }
            else
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private void Update()
    {
        if (aura == null || !aura.activeSelf)
        {
            return;
        }

        float target = shown ? 1f : 0f;
        if (!Mathf.Approximately(amount, target))
        {
            Thicken(Mathf.MoveTowards(amount, target, Time.deltaTime / FadeSeconds));
        }
        else if (!shown && volumes.Count > 0)
        {
            // Gone: off, so the mist renderer doesn't keep an empty volume.
            aura.SetActive(false);
        }
    }

    private void Thicken(float to)
    {
        amount = to;
        foreach (MistVolume volume in volumes)
        {
            if (volume != null)
            {
                volume.DensityScale = to;
            }
        }
    }

    private void OnDestroy()
    {
        if (aura != null)
        {
            Destroy(aura);
        }
    }
}
