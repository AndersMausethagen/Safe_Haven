using UnityEngine;

/// <summary>
/// Seed fluff and pollen drifting over an open meadow round what the camera looks at, carried by the shared wind (MossWind's direction
/// and strength): a few in still air, many more in a gale, fewer by night. The open valley's counterpart of the forest's CanopyDebris
/// (Troll Valley, the user 2026-12-02: "the valley should be covered in swaying grass"). Purely visual.
/// <para>Where it belongs: the Meadow Fluff prefab in an open raid's scene (Troll Valley).</para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ParticleSystem))]
public sealed class MeadowFluff : MonoBehaviour
{
    private static readonly int WindId = Shader.PropertyToID("_SafeHavenWind");
    private static readonly int TreeWindId = Shader.PropertyToID("_SafeHavenTreeWind");
    private const int MostPerFrame = 6;

    [Tooltip("Tufts in the air at once in an ordinary breeze.")]
    [SerializeField, Min(0)] private int aloft = 70;
    [Tooltip("Metres round what the camera looks at where they drift.")]
    [SerializeField, Min(4f)] private float radius = 22f;
    [Tooltip("Metres above the ground they are born, least and most.")]
    [SerializeField] private Vector2 height = new Vector2(0.4f, 3f);
    [Tooltip("Metres a second a tuft is carried per unit of wind.")]
    [SerializeField, Min(0f)] private float drift = 1.6f;
    [Tooltip("Share of Aloft in still air (wind 0), and how many times Aloft in a gale (wind 2.8).")]
    [SerializeField, Range(0f, 1f)] private float stillShare = 0.35f;
    [SerializeField, Min(1f)] private float galeMultiplier = 2f;
    [Tooltip("Share of Aloft that drift by night.")]
    [SerializeField, Range(0f, 1f)] private float nightShare = 0.25f;
    [Tooltip("Only within this many metres of where this object stands (0: wherever the camera looks): the Haven's butterflies keep to " +
             "its meadows, out of the woods round them.")]
    [SerializeField, Min(0f)] private float onlyWithin;

    private ParticleSystem system;
    private ParticleSystem.EmitParams emit;
    private DayNightCycle cycle;

    private void Awake()
    {
        cycle = FindAnyObjectByType<DayNightCycle>();
        system = GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = Mathf.RoundToInt(aloft * galeMultiplier) + MostPerFrame;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        system.Play();
    }

    private void Update()
    {
        Camera camera = Camera.main;
        Terrain terrain = Terrain.activeTerrain;
        if (camera == null || terrain == null)
        {
            return;
        }

        float wind = Mathf.Max(0f, Shader.GetGlobalFloat(TreeWindId));
        Vector4 globalWind = Shader.GetGlobalVector(WindId);
        var direction = new Vector3(globalWind.x, 0f, globalWind.y);
        direction = direction.sqrMagnitude > 1e-4f ? direction.normalized : new Vector3(0.7f, 0f, 0.7f);
        float night = cycle != null && cycle.IsNight ? 1f : 0f;
        float wanted = aloft * Mathf.Lerp(stillShare, galeMultiplier, Mathf.Clamp01(wind / 2.8f)) * Mathf.Lerp(1f, nightShare, night);
        int missing = Mathf.Min(MostPerFrame, Mathf.RoundToInt(wanted) - system.particleCount);
        if (missing <= 0)
        {
            return;
        }

        // Round the ground the camera looks at (where its view meets the ground, or a little ahead of it).
        Vector3 focus = camera.transform.position + camera.transform.forward * 18f;
        if (Physics.Raycast(camera.transform.position, camera.transform.forward, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
        {
            focus = hit.point;
        }

        Vector3 velocity = direction * (drift * Mathf.Max(0.25f, wind)) + Vector3.up * 0.05f;
        for (int i = 0; i < missing; i++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            var at = new Vector3(focus.x + offset.x, 0f, focus.z + offset.y);
            if (onlyWithin > 0f && new Vector2(at.x - transform.position.x, at.z - transform.position.z).sqrMagnitude > onlyWithin * onlyWithin)
            {
                continue;
            }

            at.y = terrain.SampleHeight(at) + terrain.transform.position.y + Random.Range(height.x, height.y);
            emit.position = at;
            emit.velocity = velocity * Random.Range(0.7f, 1.3f);
            system.Emit(emit, 1);
        }
    }
}
