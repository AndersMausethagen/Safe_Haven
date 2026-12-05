using UnityEngine;

/// <summary>
/// The player's animals beside the horse (Resources/BeastSettings; Docs/TamingResearch_2026-12-05.md §5): the raven that scouts from above.
/// Horses keep their own HorseSettings.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Beasts/Beast Settings", fileName = "BeastSettings")]
public sealed class BeastSettings : GameSettings<BeastSettings>
{
    [Header("The raven: courting it")]
    [Tooltip("What draws it and flies for the player: a single bird drawn as the flocks are (RavenFlight).")]
    [SerializeField] private RavenFlight ravenPrefab;
    [Tooltip("Its name once it is the player's.")]
    [SerializeField] private string ravenName = "Huginn";
    [Tooltip("Kills by the player in an outing (a raid, or a day at home) before the one-eyed raven comes down to the last body.")]
    [SerializeField, Min(1)] private int killsBeforeVisit = 2;
    [Tooltip("Shares left for it, each on a different outing, before it stays.")]
    [SerializeField, Min(1)] private int giftsToTame = 3;
    [Tooltip("Seconds it waits at the body for a share before it flies off.")]
    [SerializeField, Min(5f)] private float visitSeconds = 90f;
    [SerializeField, Range(0f, 100f)] private float bondWhenTamed = 10f;

    [Header("The raven: a flight")]
    [Tooltip("Metres from the player it flies to the pointed spot (farther is brought in); straight ahead this far when nothing is pointed at.")]
    [SerializeField, Min(10f)] private float ravenReach = 120f;
    [SerializeField, Min(1f)] private float flightSpeed = 18f;
    [Tooltip("Seconds it circles there, how wide, and how high over the ground (under the camera, 13 m over the player, so it is seen).")]
    [SerializeField, Min(1f)] private float circleSeconds = 20f;
    [SerializeField, Min(1f)] private float circleRadius = 10f;
    [SerializeField, Min(2f)] private float circleHeight = 8f;
    [Tooltip("Metres round the spot the map is uncovered, the creatures in it shown on the minimap, and for how many seconds.")]
    [SerializeField, Min(5f)] private float revealRadius = 40f;
    [SerializeField, Min(1f)] private float markSeconds = 30f;
    [Tooltip("Seconds after it is back before it can be sent again.")]
    [SerializeField, Min(1f)] private float cooldown = 90f;
    [SerializeField, Min(0f)] private float bondPerFlight = 4f;

    [Header("The raven: what its bond opens")]
    [Tooltip("Keen Eye: caches under its circle glint on the minimap (StageReveal's gold).")]
    [SerializeField, Range(0f, 100f)] private float keenEyeBond = 25f;
    [Tooltip("Watch: while it isn't flying, it calls when a creature comes at the player from behind (Watch Angle off the view), within Watch Reach.")]
    [SerializeField, Range(0f, 100f)] private float watchBond = 50f;
    [SerializeField, Min(5f)] private float watchReach = 25f;
    [SerializeField, Range(60f, 180f)] private float watchAngle = 110f;
    [Tooltip("Dive: sent at a creature within Dive Reach of the player (the pointed spot within Dive Aim of it), it stuns it for Dive Stagger seconds: a backstab's opening. Never an elite.")]
    [SerializeField, Range(0f, 100f)] private float diveBond = 75f;
    [SerializeField, Min(2f)] private float diveReach = 25f;
    [SerializeField, Min(0.5f)] private float diveAim = 3f;
    [SerializeField, Min(0.5f)] private float diveStagger = 2.5f;

    [Header("The raven: how it looks and sounds")]
    [SerializeField] private Color ravenColour = new Color(0.07f, 0.07f, 0.09f, 1f);
    [SerializeField, Min(0.1f)] private float ravenSize = 1.1f;
    [SerializeField] private SoundDefinition caw;
    [SerializeField] private SoundDefinition wings;

    public RavenFlight RavenPrefab => ravenPrefab;
    public string RavenName => string.IsNullOrWhiteSpace(ravenName) ? "the raven" : ravenName;
    public int KillsBeforeVisit => killsBeforeVisit;
    public int GiftsToTame => giftsToTame;
    public float VisitSeconds => visitSeconds;
    public float BondWhenTamed => bondWhenTamed;
    public float RavenReach => ravenReach;
    public float FlightSpeed => flightSpeed;
    public float CircleSeconds => circleSeconds;
    public float CircleRadius => circleRadius;
    public float CircleHeight => circleHeight;
    public float RevealRadius => revealRadius;
    public float MarkSeconds => markSeconds;
    public float Cooldown => cooldown;
    public float BondPerFlight => bondPerFlight;
    public float KeenEyeBond => keenEyeBond;
    public float WatchBond => watchBond;
    public float WatchReach => watchReach;
    public float WatchAngle => watchAngle;
    public float DiveBond => diveBond;
    public float DiveReach => diveReach;
    public float DiveAim => diveAim;
    public float DiveStagger => diveStagger;
    public Color RavenColour => ravenColour;
    public float RavenSize => ravenSize;
    public SoundDefinition Caw => caw;
    public SoundDefinition Wings => wings;
}
