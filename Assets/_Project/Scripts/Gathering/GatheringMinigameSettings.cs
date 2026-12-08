using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// How one swinging tool feels in the gathering minigame: how fast the marker runs, how wide the zones are and how loud
/// its swings are. A heavy axe is slow and loud; a sickle is quick, tight and quiet. Swings per node are set on the node.
/// </summary>
[Serializable]
public sealed class GatheringToolProfile
{
    [SerializeField] private ToolType tool = ToolType.Axe;
    [Tooltip("Seconds for the marker to rise to the top at node swing speed 1. There, with no press, the tool comes down as a normal swing.")]
    [FormerlySerializedAs("cycleSeconds")]
    [SerializeField, Range(0.3f, 4f)] private float riseSeconds = 2.2f;
    [Tooltip("Width of the yellow (normal) zone, as a share of the bar.")]
    [SerializeField, Range(0.05f, 1f)] private float normalZoneWidth = 0.35f;
    [Tooltip("Width of the critical zone with a tool of exactly the node's required tier.")]
    [SerializeField, Range(0.01f, 0.5f)] private float criticalZoneWidth = 0.08f;
    [Tooltip("Scales this tool's noise radius and the forest annoyance of each swing. 1 = as set below/on the raid.")]
    [SerializeField, Range(0f, 2f)] private float loudness = 1f;
    [Tooltip("Shows the timing bar for this tool even with hold to raise, whose cue is the glint on the tool: a small tool's glint " +
             "(the sickle in a plant) is no cue to see (the user, 2026-11-19: flax had no bar to show when to press).")]
    [SerializeField] private bool showBar;

    public GatheringToolProfile()
    {
    }

    public GatheringToolProfile(ToolType tool, float riseSeconds, float normalZoneWidth, float criticalZoneWidth, float loudness)
    {
        this.tool = tool;
        this.riseSeconds = riseSeconds;
        this.normalZoneWidth = normalZoneWidth;
        this.criticalZoneWidth = criticalZoneWidth;
        this.loudness = loudness;
    }

    public ToolType Tool => tool;
    public float RiseSeconds => riseSeconds;
    public float NormalZoneWidth => normalZoneWidth;
    public float CriticalZoneWidth => criticalZoneWidth;
    public float Loudness => loudness;
    public bool ShowBar => showBar;
}

/// <summary>
/// Rules of the gathering timing minigame (axe, pickaxe and sickle). By default the tool is raised by holding the button and swung by
/// letting go (see Hold and release); the older mode below is still here with it switched off: a marker rises up a bar and the tool comes down at the top by
/// itself as a normal swing, so timing is a reward and never a chore. A press in the critical zone gives one extra of the node's
/// main yield and is quiet; the yellow zone is a normal swing; a press well before it is a glancing blow that wears the tool and
/// is loud. In raids each
/// swing makes noise that wakes and draws nearby creatures (GatheringNoise) and annoys the forest (ForestAnnoyanceSystem).
/// How many swings a node takes is set per node (GatheringNodeDefinition.Swings); how each tool's bar feels is set by
/// its tool profile. Read by PlayerGathering.
/// </summary>
[CreateAssetMenu(fileName = "GatheringMinigameSettings", menuName = "Safe Haven/Settings/Gathering Minigame Settings")]
public sealed class GatheringMinigameSettings : GameSettings<GatheringMinigameSettings>
{
    [Tooltip("Turns the minigame on. Off: every node gathers by holding interact for its gather time.")]
    [SerializeField] private bool enabled = true;
    [Tooltip("Tools whose nodes use the minigame, and how each one's bar feels. Other nodes keep the timed gather.")]
    [SerializeField] private List<GatheringToolProfile> profiles = new List<GatheringToolProfile>
    {
        new GatheringToolProfile(ToolType.Axe, 2.2f, 0.4f, 0.14f, 1f),
        new GatheringToolProfile(ToolType.Pickaxe, 2.4f, 0.4f, 0.13f, 1.1f),
        new GatheringToolProfile(ToolType.Sickle, 1.5f, 0.4f, 0.18f, 0.35f),
    };

    [Header("The swing")]
    [Tooltip("Seconds into the wall swing clip when the tool lands, measured from the clip (BuildWoodcutting).")]
    [SerializeField, Min(0f)] private float wallSwingContact = 0.367f;
    [Tooltip("Seconds into the ground swing clip when the tool lands, measured from the clip (BuildWoodcutting).")]
    [SerializeField, Min(0f)] private float groundSwingContact = 0.4f;
    [Tooltip("Seconds into the two-handed side chop (felling: Chop Tree, the Stylized pack's Combat_2H_Attack02) when the axe meets the " +
             "trunk, measured from the clip (AgentScripts/BuildTreeChop.cs).")]
    [SerializeField, Min(0f)] private float chopSwingContact = 0.4f;
    [Tooltip("Seconds of the chop played past contact before the axe comes back to the raised hold: it stops at the trunk instead of " +
             "swinging on over the shoulder (the user, 2026-12-08). Below 0: plays through, as the other swings do.")]
    [SerializeField] private float chopRecoilAfter = 0.1f;
    [Tooltip("How fast the swing plays back from the trunk to the raised hold (1 = the clip's own pace, backwards). At 1.6 the user found " +
             "the snap back far too fast (2026-12-08): the axe is worked free and lifted, not flung.")]
    [SerializeField, Range(0.2f, 4f)] private float recoilSpeed = 0.55f;
    [Tooltip("The tool waits this long before contact, raised, until the player swings: the delay from the press to the blow.")]
    [SerializeField, Range(0.02f, 0.4f)] private float swingWindUp = 0.15f;
    [Tooltip("How fast the blow plays from the raised point through contact and back (1 = as the clip was made). " +
             "The raise follows the tool's Rise Seconds; this is the strike itself.")]
    [SerializeField, Range(0.5f, 3f)] private float strikeSpeed = 1.35f;

    [Header("Bar")]
    [Tooltip("Where the zones sit up the bar. High, so the swing has time to build, and a press in time comes just before the blow would.")]
    [SerializeField, Range(0.2f, 0.9f)] private float sweetSpot = 0.8f;
    [Tooltip("Hold to raise: let go before the tool has risen this share of the way and it goes back down with no blow, " +
             "so tapping the button doesn't chop.")]
    [SerializeField, Range(0f, 0.8f)] private float minimumRaise = 0.35f;
    [Tooltip("Critical width added per tool tier above the node's required tier.")]
    [SerializeField, Range(0f, 0.2f)] private float criticalWidthPerTier = 0.03f;
    [Tooltip("How much quicker the tool rises per tool tier above the node's required tier (0.08: 8 % per tier), so a better tool is also a quicker rhythm.")]
    [SerializeField, Range(0f, 0.3f)] private float riseSpeedPerTier = 0.08f;
    [Tooltip("Critical width added per critical swing in a row (the combo). Any other result resets it.")]
    [SerializeField, Range(0f, 0.2f)] private float criticalWidthPerCombo = 0.02f;
    [Tooltip("Criticals in a row that still widen the zone.")]
    [SerializeField, Range(0, 10)] private int maxCombo = 3;
    [Tooltip("How far the zones may move from the sweet spot each swing. Zero lets the player feel it as a rhythm.")]
    [SerializeField, Range(0f, 0.4f)] private float zoneJitter;

    [Header("Hold and release")]
    [Tooltip("Hold the attack or interact button to raise the tool, release to swing. The best moment shows as a glint on " +
             "the tool with a small sound; too early, or held all the way up, is a glancing blow. Off: the marker rises by " +
             "itself and a press swings.")]
    [SerializeField] private bool holdToRaise = true;
    [Tooltip("Shows the timing bar while gathering. With hold to raise the glint on the tool is the cue, so it is off.")]
    [SerializeField] private bool showTimingBar;
    [Tooltip("Played at the tool when it reaches the critical moment.")]
    [SerializeField] private SoundDefinition glintSound;
    [SerializeField] private Color glintColour = Color.white;
    [Tooltip("Brightness of the glint's light at its peak.")]
    [SerializeField, Range(0f, 30f)] private float glintIntensity = 8f;
    [SerializeField, Range(0.2f, 6f)] private float glintRange = 2.5f;
    [Tooltip("Seconds the glint takes to flare and fade.")]
    [SerializeField, Range(0.05f, 1f)] private float glintSeconds = 0.3f;

    [Header("Rewards")]
    [Tooltip("Extra of the node's main yield each critical swing gives.")]
    [SerializeField, Range(0, 5)] private int bonusPerCritical = 1;
    [Tooltip("How much of a node's swings each result counts for: a critical cuts deeper, a glancing blow barely bites.")]
    [SerializeField, Range(0f, 4f)] private float criticalProgress = 2f;
    [SerializeField, Range(0f, 4f)] private float normalProgress = 1f;
    [SerializeField, Range(0f, 4f)] private float glancingProgress = 0.5f;

    [Header("Critical feel")]
    [Tooltip("Seconds the game nearly freezes on a critical swing. The node itself shakes (see Harvest Feedback).")]
    [SerializeField, Range(0f, 0.3f)] private float criticalHitStop = 0.06f;

    [Header("Interruption and accessibility")]
    [Tooltip("Taking damage cancels the gather (nothing is given for it).")]
    [SerializeField] private bool interruptOnHit = true;
    [Tooltip("Accessibility: swings happen by themselves, always as normal swings (no criticals, no glancing blows).")]
    [SerializeField] private bool autoGather;
    [Tooltip("Seconds between swings with auto-gather on.")]
    [SerializeField, Range(0.2f, 3f)] private float autoSwingSeconds = 0.9f;

    [Header("Noise (raids only)")]
    [Tooltip("Metres a critical swing is heard: sleepers inside wake, idle creatures come to look.")]
    [SerializeField, Min(0f)] private float criticalNoiseRadius = 6f;
    [Tooltip("Metres a normal swing is heard.")]
    [SerializeField, Min(0f)] private float normalNoiseRadius = 14f;
    [Tooltip("Metres a glancing blow is heard.")]
    [SerializeField, Min(0f)] private float glancingNoiseRadius = 22f;

    [Header("Default feedback")]
    [Tooltip("Harvest feedback for nodes without their own profile, and the fallback for any sound or effect a node's " +
             "profile leaves empty. Also used by nodes gathered by hand.")]
    [SerializeField] private HarvestFeedbackProfile defaultFeedback;

    public bool Enabled => enabled;
    public IReadOnlyList<GatheringToolProfile> Profiles => profiles;
    public float CriticalWidthPerTier => criticalWidthPerTier;

    /// <summary>Seconds for the tool to rise with a tool tier on a node needing a tier, at node swing speed 1.</summary>
    public float RiseSecondsFor(GatheringToolProfile profile, int toolTier, int requiredTier) =>
        profile.RiseSeconds / (1f + riseSpeedPerTier * Mathf.Max(0, toolTier - requiredTier));
    public float CriticalWidthPerCombo => criticalWidthPerCombo;
    public int MaxCombo => maxCombo;
    public float SweetSpot => sweetSpot;
    public float MinimumRaise => minimumRaise;
    public float ZoneJitter => zoneJitter;
    public int BonusPerCritical => bonusPerCritical;
    public float CriticalHitStop => criticalHitStop;
    public bool InterruptOnHit => interruptOnHit;
    public bool AutoGather => autoGather || GameOptions.AutoGather.On;
    public float AutoSwingSeconds => autoSwingSeconds;
    public HarvestFeedbackProfile DefaultFeedback => defaultFeedback;
    public bool HoldToRaise => holdToRaise;
    public bool ShowTimingBar => showTimingBar || !holdToRaise;
    public SoundDefinition GlintSound => glintSound;
    public Color GlintColour => glintColour;
    public float GlintIntensity => glintIntensity;
    public float GlintRange => glintRange;
    public float GlintSeconds => glintSeconds;

    /// <summary>How many of a node's swings a swing with this result counts for.</summary>
    public float ProgressFor(SwingResult result)
    {
        switch (result)
        {
            case SwingResult.Critical: return criticalProgress;
            case SwingResult.Normal: return normalProgress;
            default: return glancingProgress;
        }
    }

    public bool UsesMinigame(ToolType tool)
    {
        return enabled && Profile(tool) != null;
    }

    /// <summary>The tool's bar profile, or null when the tool doesn't use the minigame.</summary>
    public GatheringToolProfile Profile(ToolType tool)
    {
        if (tool == ToolType.None || profiles == null)
        {
            return null;
        }

        foreach (GatheringToolProfile profile in profiles)
        {
            if (profile != null && profile.Tool == tool)
            {
                return profile;
            }
        }

        return null;
    }

    /// <summary>The critical zone width for a tool tier on a node needing a tier (before combo).</summary>
    public float CriticalWidthFor(GatheringToolProfile profile, int toolTier, int requiredTier)
    {
        return Mathf.Min(profile.CriticalZoneWidth + criticalWidthPerTier * Mathf.Max(0, toolTier - requiredTier), profile.NormalZoneWidth);
    }

    /// <summary>Seconds into a swing clip when the tool lands, or 0 for an animation that isn't a swing.</summary>
    public float SwingContact(InteractionAnimation animation)
    {
        switch (animation)
        {
            case InteractionAnimation.MineWall: return wallSwingContact;
            case InteractionAnimation.MineGround: return groundSwingContact;
            case InteractionAnimation.ChopTree: return chopSwingContact;
            default: return 0f;
        }
    }

    public float SwingWindUp => swingWindUp;

    /// <summary>Seconds past contact a swing plays before recoiling to its hold (a chop stops at the trunk), or below 0 to play through.</summary>
    public float RecoilAfterContact(InteractionAnimation animation) => animation == InteractionAnimation.ChopTree ? chopRecoilAfter : -1f;

    public float RecoilSpeed => recoilSpeed;
    public float StrikeSpeed => strikeSpeed;

    public float NoiseRadius(SwingResult result)
    {
        switch (result)
        {
            case SwingResult.Critical: return criticalNoiseRadius;
            case SwingResult.Normal: return normalNoiseRadius;
            default: return glancingNoiseRadius;
        }
    }
}
