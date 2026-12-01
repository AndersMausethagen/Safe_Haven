using UnityEngine;

/// <summary>
/// Whether a spot is wrapped in mist or dark enough to hide in, for Sneaking's Mistborn (the user, 2026-12-01: "can only be used while
/// you stand in mist, ground mist or a fog bank, or at night"). Reads the mists as they are drawn: a placed Mist Volume, a terrain's
/// ground mist, a fog bank (Fog Area) and the scene's own volumetric fog, as thick as weather and hour make them. Thresholds are in
/// TechniqueSettings › Sneaking.
/// </summary>
public static class MistCover
{
    /// <summary>True where Mistborn may be cast: in mist at least Mistborn Mist thick, or from Mistborn Night on.</summary>
    public static bool Shelters(Vector3 point)
    {
        TechniqueSettings rules = TechniqueSettings.Current;
        return AtmosphereConditions.Night >= rules.MistbornNight || MistAt(point) >= rules.MistbornMist;
    }

    /// <summary>The thickest mist about <paramref name="point"/> (extinction per metre): the most of every mist that reaches it.</summary>
    public static float MistAt(Vector3 point)
    {
        // The scene's volumetric fog at its base, without the scene's own thinning for the eye (as monster sight reads it).
        float most = AtmosphereConditions.SceneFogScale > 0.01f ? AtmosphereConditions.FogDensity / AtmosphereConditions.SceneFogScale : AtmosphereConditions.FogDensity;
        foreach (MistVolume volume in MistVolume.Active)
        {
            // Not a shroud's own mist (MistShroud): Mistborn and Vanish bring it, it is nothing to hide in.
            if (volume != null && volume.DistanceSquared(point) <= Margin * Margin && !MistShroud.IsShroud(volume))
            {
                most = Mathf.Max(most, volume.EffectiveDensity);
            }
        }

        foreach (FogArea fog in FogArea.Active)
        {
            if (fog == null)
            {
                continue;
            }

            Vector3 apart = point - fog.transform.position;
            float above = apart.y;
            apart.y = 0f;
            if (apart.sqrMagnitude <= fog.Radius * fog.Radius && above >= -Margin && above <= fog.Height + Margin)
            {
                most = Mathf.Max(most, fog.Density * (fog.FollowsWeather ? AtmosphereConditions.FogMultiplier(1f) : 1f));
            }
        }

        foreach (TerrainMist mist in TerrainMist.Active)
        {
            Terrain terrain = mist != null ? mist.Terrain : null;
            if (terrain == null || terrain.terrainData == null)
            {
                continue;
            }

            Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
            if (point.x < origin.x || point.z < origin.z || point.x > origin.x + size.x || point.z > origin.z + size.z)
            {
                continue;
            }

            // Within the blanket's thickness above the ground (on a roof or a cliff top, out of it).
            float ground = terrain.SampleHeight(point) + origin.y;
            if (point.y - ground <= mist.Bottom + mist.Thickness + Margin)
            {
                most = Mathf.Max(most, mist.EffectiveDensity);
            }
        }

        return most;
    }

    // A little slack round a mist's edge: standing at its rim counts.
    private const float Margin = 0.5f;
}
