using UnityEngine;

/// <summary>
/// Game-wide rules for how monsters notice things and how the player stays unnoticed (Resources/PerceptionSettings,
/// Systems Editor › World › Senses & Stealth). A monster's own eyes and ears (sight range and cone, close sense,
/// hearing) are on its MonsterDefinition; these are the shared timings, the player's visibility and the noise every
/// action makes.
/// </summary>
[CreateAssetMenu(fileName = "PerceptionSettings", menuName = "Safe Haven/Settings/Perception Settings")]
public sealed class PerceptionSettings : GameSettings<PerceptionSettings>
{
    public float ProvokedSeconds => provokedSeconds;
    public float CutOffSeconds => cutOffSeconds;
    public float CutOffForgetSeconds => cutOffForgetSeconds;

    [Header("Noticing")]
    [Tooltip("Awareness (0–1) at which a monster becomes suspicious: it shows '?' and goes to look. At 1 it has spotted you.")]
    [SerializeField, Range(0.05f, 0.95f)] private float suspiciousAt = 0.35f;
    [Tooltip("Seconds of full view it takes to spot a fully visible target right in front of it, just outside close range.")]
    [SerializeField, Min(0.05f)] private float nearNoticeSeconds = 0.6f;
    [Tooltip("Seconds of full view it takes to spot a fully visible target at the edge of its sight range.")]
    [SerializeField, Min(0.05f)] private float farNoticeSeconds = 3f;
    [Tooltip("Seconds it takes to notice something inside its close sense range, from any direction and through cover.")]
    [SerializeField, Min(0.05f)] private float closeNoticeSeconds = 0.35f;
    [Tooltip("Awareness lost per second while it sees nothing (until it is calm again).")]
    [SerializeField, Min(0f)] private float decayPerSecond = 0.15f;
    [Tooltip("Sight range is multiplied by the square root of the target's visibility, kept between these bounds: a sneaking target can come closer, a fighting one is seen from further away.")]
    [SerializeField, Range(0.1f, 1f)] private float minRangeScale = 0.45f;
    [SerializeField, Range(1f, 2f)] private float maxRangeScale = 1.3f;
    [Tooltip("Height of a monster's eyes and of the point on the target it looks at, for line of sight.")]
    [SerializeField, Min(0f)] private float eyeHeight = 1.4f;
    [SerializeField, Min(0f)] private float targetHeight = 1.1f;
    [Tooltip("A second point this far above the target point (the head) is also tried, so a bump in the ground doesn't hide a standing target.")]
    [SerializeField, Min(0f)] private float headAboveTarget = 0.6f;
    [Tooltip("What blocks sight: terrain, trees, rocks and buildings. Characters never block it.")]
    [SerializeField] private LayerMask sightBlockers = 1;

    [Tooltip("Seconds a monster that has been hit keeps after whoever hit it, however far off they stand or far from home it gets. Each hit starts it again.")]
    [SerializeField, Min(0f)] private float provokedSeconds = 12f;

    [Tooltip("Seconds a monster stands at the end of its path, with its target somewhere it can't reach, before it gives up and walks home. Those that can shoot stay.")]
    [SerializeField, Min(0f)] private float cutOffSeconds = 4f;
    [Tooltip("Seconds after that it notices nothing new, so it doesn't come straight back.")]
    [SerializeField, Min(0f)] private float cutOffForgetSeconds = 10f;

    [Header("Fog and Dark")]
    [Tooltip("Volumetric fog density (Atmospheric Fog, weather included) counted as dense fog.")]
    [SerializeField, Min(0.001f)] private float denseFog = 0.06f;
    [Tooltip("Share of their sight range monsters keep in dense fog; thinner fog costs proportionally less.")]
    [SerializeField, Range(0.2f, 1f)] private float sightInDenseFog = 0.55f;
    [Tooltip("Share of their sight range monsters keep at night (they still hear as well).")]
    [SerializeField, Range(0.2f, 1f)] private float sightAtNight = 0.75f;

    [Header("Hunting and searching")]
    [Tooltip("Seconds a hunting monster keeps after a target it can no longer see before it goes to where it last saw it.")]
    [SerializeField, Min(0f)] private float loseTrackSeconds = 3f;
    [Tooltip("A raid's hunters (a stage's or an alarm's group sent at the player) come all the way to the player, but once they have " +
             "found them and then lost sight of them this long, they hunt as any creature does and can be shaken off (the user, " +
             "2026-11-27: \"The player should be able to loose threat from all mobs in a raid\").")]
    [SerializeField, Min(1f)] private float huntShakenOffSeconds = 10f;
    [Tooltip("Seconds it looks around at the spot it went to check.")]
    [SerializeField, Min(0f)] private float searchSeconds = 6f;
    [Tooltip("Seconds it may walk toward a spot before it gives up and searches where it is.")]
    [SerializeField, Min(1f)] private float maxInvestigateSeconds = 15f;
    [Tooltip("A search for a target it lost (not a noise): seconds in all, over its first guess and up to two more points ahead along " +
             "where the target was going (Docs/EnemyAIReview_2026-11-19.md §5), looking Sweep Look Seconds at each but the last.")]
    [SerializeField, Min(1f)] private float lostSearchSeconds = 20f;
    [SerializeField, Min(0.5f)] private float sweepLookSeconds = 2f;
    [Tooltip("Movement speed while going to check something, as a share of its normal speed.")]
    [SerializeField, Range(0.2f, 1f)] private float investigateSpeedScale = 0.55f;
    [Tooltip("Degrees per second it turns while looking around.")]
    [SerializeField, Min(0f)] private float lookAroundSpeed = 70f;
    [Tooltip("Awareness right after losing track of a target: suspicious, and quick to spot it again.")]
    [SerializeField, Range(0f, 1f)] private float lostTrackAwareness = 0.8f;
    [Tooltip("Seconds between idle monsters glancing in a new direction (a random pick in this range).")]
    [SerializeField] private Vector2 idleGlanceSeconds = new Vector2(4f, 9f);
    [Tooltip("How far, in degrees, an idle monster glances away from the way it first faced.")]
    [SerializeField, Range(0f, 180f)] private float idleGlanceAngle = 75f;
    [Tooltip("A monster that spots a target calls out: other idle monsters within this radius come to look. 0 = no call.")]
    [SerializeField, Min(0f)] private float spottedCallRadius = 10f;

    [Header("Hearing")]
    [Tooltip("Awareness a sound gives at its very edge (it reaches the suspicious level, so they come to look)…")]
    [SerializeField, Range(0f, 1f)] private float heardAwarenessFar = 0.35f;
    [Tooltip("…and right at its source. Below 1, so a sound alone never spots you; they have to see you.")]
    [SerializeField, Range(0f, 0.99f)] private float heardAwarenessNear = 0.9f;
    [Tooltip("Share of a sound's reach left when terrain, trees, rocks or buildings stand between it and the listener.")]
    [SerializeField, Range(0.1f, 1f)] private float heardThroughCover = 0.6f;
    [Tooltip("How many metres off the real spot a monster places a sound heard at the very edge of its reach. Nearer sounds are placed better, the source itself exactly.")]
    [SerializeField, Min(0f)] private float heardSpreadAtEdge = 6f;

    [Header("Ambush")]
    [Tooltip("Damage an unaware monster takes (a hit from the shadows). 1 = no bonus.")]
    [SerializeField, Min(1f)] private float ambushDamageTaken = 1.5f;
    [Tooltip("Metres a blow that kills an unaware creature is heard (any other blow: Combat Noise). Equal to Combat Noise: no quieter.")]
    [SerializeField, Min(0f)] private float ambushKillNoise = 13f;
    [Tooltip("Share of its death cry a creature killed unaware lets out (1: all of it).")]
    [SerializeField, Range(0f, 1f)] private float ambushDeathCry = 1f;
    [Tooltip("A kill from the shadows makes the player stand out as fighting does (Fighting Visibility). Off: a clean kill leaves them hidden.")]
    [SerializeField] private bool ambushKillFighting = true;
    [Tooltip("A suspicious creature (a \"?\", not hunting anyone) struck from outside its sight cone is still caught unaware (Sekiro's rule).")]
    [SerializeField] private bool ambushFromBehindWhenSuspicious;
    [Tooltip("A creature that sees one of its side killed unaware within this many metres turns suspicious toward the body. 0: none do.")]
    [SerializeField, Min(0f)] private float seesKillRange;

    [Header("Player visibility (1 = plainly visible)")]
    [SerializeField, Min(0f)] private float movingVisibility = 1f;
    [SerializeField, Min(0f)] private float stillVisibility = 0.75f;
    [SerializeField, Min(0f)] private float sneakingVisibility = 0.45f;
    [Tooltip("While fighting (hitting or being hit) and for Fighting Seconds after.")]
    [SerializeField, Min(0f)] private float fightingVisibility = 1.4f;
    [SerializeField, Min(0f)] private float fightingSeconds = 3f;
    [Tooltip("Movement speed while sneaking (hold Left Ctrl / left bumper), as a share of normal speed.")]
    [SerializeField, Range(0.1f, 1f)] private float sneakSpeedScale = 0.5f;

    [Header("Player noise (radius in metres; monsters inside hear it)")]
    [SerializeField, Min(0f)] private float footstepNoise = 5f;
    [SerializeField, Min(0f)] private float sneakingFootstepNoise = 1.2f;
    [Tooltip("Seconds between footstep noises while moving.")]
    [SerializeField, Min(0.1f)] private float footstepInterval = 0.45f;
    [SerializeField, Min(0f)] private float dodgeNoise = 7f;
    [Tooltip("Every hit the player lands or takes.")]
    [SerializeField, Min(0f)] private float combatNoise = 13f;
    [Tooltip("Seconds between combat noises, so a long fight doesn't flood the forest with sounds.")]
    [SerializeField, Min(0f)] private float combatNoiseInterval = 0.6f;
    [Tooltip("Each stroke while swimming, every Footstep Interval.")]
    [SerializeField, Min(0f)] private float swimNoise = 4f;
    [Tooltip("A creature's death cry, for one of about a person's size (a bigger one carries further).")]
    [SerializeField, Min(0f)] private float deathCryNoise = 9f;
    [Tooltip("How loud a sound must reach game (deer, foxes) to send it running (0-1 of a sound heard right beside it).")]
    [SerializeField, Range(0.05f, 1f)] private float gameStartleLevel = 0.35f;
    [Tooltip("A sound heard at least this strongly (Heard Level, unmuffled) turns a monster to face it at once, nearly aware: walking " +
             "right up to one, dodging or fighting beside it. It then spots the player as soon as its eyes find them (the user's " +
             "playtest, 2026-11-21: \"They should discover us if we ... do something loud right next to them\"). 1: never.")]
    [SerializeField, Range(0.05f, 1f)] private float turnToSoundLevel = 0.75f;
    [Tooltip("Coming down hard.")]
    [SerializeField, Min(0f)] private float landingNoise = 6f;
    [Tooltip("Falling at least this fast (m/s) counts as coming down hard.")]
    [SerializeField, Min(0f)] private float landingSpeed = 3f;
    [Tooltip("Footsteps, strokes and landings are this many times louder at a Heavy Load of gear (Movement & Combat › Equipment load); at a Light Load they are as set above.")]
    [SerializeField, Min(1f)] private float heavyGearNoise = 1.4f;
    [Tooltip("Share of the player's noise that carries in the heaviest rain; lighter rain hides less.")]
    [SerializeField, Range(0.1f, 1f)] private float noiseInRain = 0.7f;

    [Header("Noise build-up (a run of sounds carries further than one)")]
    [Tooltip("Share of each sound that lingers and is added to the ones after it, so a long fight or a string of mistakes reaches further and further.")]
    [SerializeField, Range(0f, 1f)] private float noiseBuildShare = 0.15f;
    [Tooltip("Most metres the build-up can add.")]
    [SerializeField, Min(0f)] private float noiseBuildMax = 10f;
    [Tooltip("Metres of build-up lost per second. Above the build-up of walking, so only loud runs of sounds add up.")]
    [SerializeField, Min(0f)] private float noiseBuildDecay = 2f;

    [Header("Noise meter (the HUD)")]
    [Tooltip("Seconds the meter holds a sound before it falls. Above Footstep Interval, so walking reads steady.")]
    [SerializeField, Min(0f)] private float noiseHoldSeconds = 0.6f;
    [Tooltip("Metres per second the meter falls once the hold is over.")]
    [SerializeField, Min(0.1f)] private float noiseFallPerSecond = 10f;
    [Tooltip("Metres that fill the bar.")]
    [SerializeField, Min(1f)] private float noiseMeterMax = 24f;
    [Tooltip("Below this many metres the meter says Quiet, then Audible, Loud and at the last one Deafening.")]
    [SerializeField] private Vector3 noiseBands = new Vector3(3f, 10f, 18f);

    [Header("Presentation")]
    [Tooltip("Shows '?' over suspicious and searching monsters and '!' when one spots its target.")]
    [SerializeField] private bool showIndicators = true;
    [SerializeField, Min(0f)] private float indicatorHeight = 2.4f;
    [SerializeField, Min(0.5f)] private float indicatorFontSize = 6f;
    [SerializeField] private Color suspiciousColor = new Color(1f, 0.82f, 0.3f);
    [SerializeField] private Color searchingColor = new Color(0.8f, 0.8f, 0.75f);
    [SerializeField] private Color spottedColor = new Color(1f, 0.25f, 0.18f);
    [Tooltip("Seconds the '!' stays up after a monster spots its target.")]
    [SerializeField, Min(0f)] private float spottedShowSeconds = 1.4f;
    [Tooltip("Plays when a monster spots the player. Empty: none.")]
    [SerializeField] private SoundDefinition spottedSound;
    [Tooltip("Plays when a monster becomes suspicious of a noise or a glimpse. Empty: none.")]
    [SerializeField] private SoundDefinition suspiciousSound;

    [Header("Presentation: reading stealth from above (Docs/RangedStealthResearch.md §3.1-3.2)")]
    [Tooltip("Shows what is noticing the player before it is suspicious: a faint '?' filling over it, its sight cone on the ground, the " +
             "player's sounds as rings, a dark ring while sneaking unseen, and an arrow at the screen's edge for one noticing from off screen.")]
    [SerializeField] private bool showStealthReadout = true;
    [Tooltip("The faint '?' over a creature still filling toward suspicious.")]
    [SerializeField] private Color noticingColor = new Color(0.92f, 0.9f, 0.82f, 0.45f);
    [Tooltip("The noticing creature's sight cone and close-sense ring on the ground.")]
    [SerializeField] private Color coneColor = new Color(1f, 0.92f, 0.7f, 0.13f);
    [Tooltip("The ring at the player's feet while sneaking and noticed by nothing.")]
    [SerializeField] private Color unseenColor = new Color(0.12f, 0.16f, 0.3f, 0.35f);
    [Tooltip("The focus ring and the bow's outline on a creature that is still unaware: a blow now is an ambush.")]
    [SerializeField] private Color ambushColor = new Color(1f, 0.86f, 0.45f, 1f);
    [Tooltip("The focus ring on an unaware creature a Silent Takedown would finish.")]
    [SerializeField] private Color takedownColor = new Color(1f, 0.97f, 0.92f, 1f);

    [Header("Presentation: enemy outlines through cover (EnemyVisibility; Options › Gameplay › Enemy Outlines)")]
    [Tooltip("Metres from the player within which creatures show as an outline through trees, rocks and mist. Enemy Outlines' " +
             "All and Hunting only reach this far.")]
    [SerializeField, Min(0f)] private float outlineRange = 35f;
    [Tooltip("Metres for Enemy Outlines' Near choice (Docs/GameplaySystemsAnalysis_2026-12-10.md combat-3). The choice's name in the " +
             "Options says the distance (\"Near 18 m\" in GameOptions.EnemyOutlines): change both together; EnemyOutlinesTests checks they agree.")]
    [SerializeField, Min(0f)] private float outlineNearRange = 18f;

    public float SuspiciousAt => suspiciousAt;
    public float NearNoticeSeconds => nearNoticeSeconds;
    public float FarNoticeSeconds => Mathf.Max(nearNoticeSeconds, farNoticeSeconds);
    public float CloseNoticeSeconds => closeNoticeSeconds;
    public float DecayPerSecond => decayPerSecond;
    public float MinRangeScale => minRangeScale;
    public float MaxRangeScale => maxRangeScale;
    public float EyeHeight => eyeHeight;
    public float TargetHeight => targetHeight;
    public float HeadAboveTarget => headAboveTarget;
    public LayerMask SightBlockers => sightBlockers;
    public float DenseFog => denseFog;
    public float SightInDenseFog => sightInDenseFog;
    public float SightAtNight => sightAtNight;

    public float LoseTrackSeconds => loseTrackSeconds;
    public float HuntShakenOffSeconds => huntShakenOffSeconds;
    public float SearchSeconds => searchSeconds;
    public float MaxInvestigateSeconds => maxInvestigateSeconds;
    public float LostSearchSeconds => lostSearchSeconds;
    public float SweepLookSeconds => sweepLookSeconds;
    public float InvestigateSpeedScale => investigateSpeedScale;
    public float LookAroundSpeed => lookAroundSpeed;
    public float LostTrackAwareness => Mathf.Max(lostTrackAwareness, suspiciousAt);
    public Vector2 IdleGlanceSeconds => idleGlanceSeconds;
    public float IdleGlanceAngle => idleGlanceAngle;
    public float SpottedCallRadius => spottedCallRadius;

    public float HeardAwarenessFar => heardAwarenessFar;
    public float HeardAwarenessNear => Mathf.Max(heardAwarenessFar, heardAwarenessNear);
    public float HeardThroughCover => heardThroughCover;
    public float HeardSpreadAtEdge => heardSpreadAtEdge;

    public float AmbushDamageTaken => ambushDamageTaken;

    public float MovingVisibility => movingVisibility;
    public float StillVisibility => stillVisibility;
    public float SneakingVisibility => sneakingVisibility;
    public float FightingVisibility => fightingVisibility;
    public float FightingSeconds => fightingSeconds;
    public float SneakSpeedScale => sneakSpeedScale;

    public float FootstepNoise => footstepNoise;
    public float DeathCryNoise => deathCryNoise;
    public float GameStartleLevel => gameStartleLevel;
    public float TurnToSoundLevel => turnToSoundLevel;
    public float SneakingFootstepNoise => sneakingFootstepNoise;
    public float FootstepInterval => footstepInterval;
    public float DodgeNoise => dodgeNoise;
    public float CombatNoise => combatNoise;
    public float CombatNoiseInterval => combatNoiseInterval;
    public float SwimNoise => swimNoise;
    public float LandingNoise => landingNoise;
    public float LandingSpeed => landingSpeed;
    public float HeavyGearNoise => heavyGearNoise;
    public float NoiseInRain => noiseInRain;

    public float NoiseBuildShare => noiseBuildShare;
    public float NoiseBuildMax => noiseBuildMax;
    public float NoiseBuildDecay => noiseBuildDecay;

    public float NoiseHoldSeconds => noiseHoldSeconds;
    public float NoiseFallPerSecond => noiseFallPerSecond;
    public float NoiseMeterMax => noiseMeterMax;
    public Vector3 NoiseBands => noiseBands;

    public bool ShowIndicators => showIndicators;
    public float IndicatorHeight => indicatorHeight;
    public float IndicatorFontSize => indicatorFontSize;
    public Color SuspiciousColor => suspiciousColor;
    public Color SearchingColor => searchingColor;
    public Color SpottedColor => spottedColor;
    public float SpottedShowSeconds => spottedShowSeconds;
    public SoundDefinition SpottedSound => spottedSound;
    public SoundDefinition SuspiciousSound => suspiciousSound;
    public float AmbushKillNoise => ambushKillNoise;
    public float AmbushDeathCry => ambushDeathCry;
    public bool AmbushKillFighting => ambushKillFighting;
    public bool AmbushFromBehindWhenSuspicious => ambushFromBehindWhenSuspicious;
    public float SeesKillRange => seesKillRange;
    public bool ShowStealthReadout => showStealthReadout;
    public Color NoticingColor => noticingColor;
    public Color ConeColor => coneColor;
    public Color UnseenColor => unseenColor;
    public Color AmbushColor => ambushColor;
    public Color TakedownColor => takedownColor;
    public float OutlineRange => outlineRange;
    /// <summary>Enemy Outlines' Near distance, never past <see cref="OutlineRange"/>.</summary>
    public float OutlineNearRange => Mathf.Min(outlineNearRange, outlineRange);
}
