using UnityEngine;

/// <summary>
/// An ancestor called from the Barrow (RaidOathPowers): drawn as a shade (OathSettings › Ancestor Material), it fights beside the player
/// for Ancestor Seconds and fades back, as it came, in a wisp (Ancestor Effect). It can't be hurt and leaves nothing behind; the raid's
/// companion rules (bonds, bleeding out, coming home) never see it.
/// </summary>
public sealed class AncestorShade : MonoBehaviour
{
    private float leavesAt;

    public static void Make(GameObject body, OathSettings settings)
    {
        var shade = body.AddComponent<AncestorShade>();
        shade.leavesAt = Time.time + settings.AncestorSeconds;
        if (body.TryGetComponent(out Damageable health))
        {
            health.AddInvulnerability(shade);
        }

        if (settings.AncestorMaterial != null)
        {
            foreach (Renderer part in body.GetComponentsInChildren<Renderer>(true))
            {
                if (part is ParticleSystemRenderer || part is LineRenderer || part is TrailRenderer)
                {
                    continue;
                }

                var materials = new Material[part.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = settings.AncestorMaterial;
                }

                part.sharedMaterials = materials;
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        Wisp(body.transform.position, settings);
    }

    private static void Wisp(Vector3 at, OathSettings settings)
    {
        if (settings.AncestorEffect != null)
        {
            Destroy(Instantiate(settings.AncestorEffect, at, Quaternion.identity), 4f);
        }
    }

    private void Update()
    {
        if (Time.time < leavesAt)
        {
            return;
        }

        Wisp(transform.position, OathSettings.Current);
        Destroy(gameObject);
    }
}
