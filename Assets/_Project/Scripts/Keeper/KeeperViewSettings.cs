using UnityEngine;

/// <summary>
/// The Keeper's view (Docs/ColonyModeResearch_2026-11-21.md, approved by the user 2026-11-21): at home a key lifts the camera
/// off the player into a free view over the Haven, to read the town, click buildings and people and place buildings from
/// above. When it opens, how the camera moves, what can be picked and where it is heard from. Lives at
/// Resources/KeeperViewSettings; built-in defaults are used without it.
/// </summary>
[CreateAssetMenu(menuName = "Safe Haven/Settings/Keeper View Settings", fileName = "KeeperViewSettings")]
public sealed class KeeperViewSettings : GameSettings<KeeperViewSettings>
{
    [Header("Opening")]
    [Tooltip("The view opens once this quest has started: The Road North, when the Heartroot names the player Hearth-keeper. " +
             "Empty: it opens at home from the start.")]
    [SerializeField] private QuestDefinition unlockedBy;
    [Tooltip("Seconds the camera takes to rise from the player into the view, and to come back down.")]
    [SerializeField, Min(0.05f)] private float glideSeconds = 0.6f;
    [Tooltip("Seconds after the player is hurt in which the view won't open.")]
    [SerializeField, Min(0f)] private float hurtGraceSeconds = 4f;
    [Tooltip("A look laid over the Haven while the view is open (a Volume Profile), eased in and out. Left empty on purpose: the user, " +
             "2026-11-30, wants no tint, the Haven in its own colours.")]
    [SerializeField] private UnityEngine.Rendering.VolumeProfile look;
    [Tooltip("Seconds the look takes to come and go.")]
    [SerializeField, Min(0.05f)] private float lookFadeSeconds = 0.6f;
    [Tooltip("How solid the view's panels are (1 = solid walnut). Below 1 the Haven shows through them, so they take less of the eye " +
             "(the user, 2026-11-30: the solid brown took too much attention).")]
    // 0.82: 0.72 went olive over bright grass and its muted words lost their contrast (the review of 2026-11-30).
    [SerializeField, Range(0.3f, 1f)] private float panelAlpha = 0.82f;

    public UnityEngine.Rendering.VolumeProfile Look => look;
    public float LookFadeSeconds => lookFadeSeconds;
    public float PanelAlpha => panelAlpha;

    [Header("Camera")]
    [Tooltip("Metres from the camera to the ground it looks at, zoomed fully in.")]
    [SerializeField, Min(5f)] private float minDistance = 18f;
    [Tooltip("Metres from the camera to the ground it looks at, zoomed fully out. Measured in Phase 0 (rendering at 35-55 m).")]
    [SerializeField, Min(5f)] private float maxDistance = 50f;
    [Tooltip("Where the zoom starts, 0 (in) to 1 (out).")]
    [SerializeField, Range(0f, 1f)] private float startZoom = 0.35f;
    [Tooltip("Degrees down from level, zoomed fully in.")]
    [SerializeField, Range(20f, 89f)] private float pitchNear = 50f;
    [Tooltip("Degrees down from level, zoomed fully out: steeper from higher up, as in Gord.")]
    [SerializeField, Range(20f, 89f)] private float pitchFar = 64f;
    [SerializeField, Range(20f, 80f)] private float fieldOfView = 40f;
    [Tooltip("Metres a second the view pans zoomed fully in; it pans faster further out, in step with the distance.")]
    [SerializeField, Min(1f)] private float panSpeed = 16f;
    [Tooltip("Degrees a second the view turns on Q and E (or the right stick).")]
    [SerializeField, Min(1f)] private float turnSpeed = 100f;
    [Tooltip("Degrees per unit of mouse movement while the right button turns the view.")]
    [SerializeField, Min(0.01f)] private float dragTurnSensitivity = 0.2f;
    [Tooltip("How much one notch of the wheel zooms, of the whole range.")]
    [SerializeField, Range(0.01f, 0.5f)] private float zoomStep = 0.08f;
    [Tooltip("How fast the right stick zooms, of the whole range a second.")]
    [SerializeField, Min(0.01f)] private float stickZoomSpeed = 0.8f;
    [Tooltip("Seconds the view takes to settle on where it is sent (smoothing of pan and zoom).")]
    [SerializeField, Min(0f)] private float settleSeconds = 0.12f;
    [Tooltip("Metres from the portal the view may look: Haven Meadows and a margin.")]
    [SerializeField, Min(20f)] private float boundsRadius = 210f;

    [Header("The strategic step (the user, 2026-12-01: a map past ~50 m)")]
    [Tooltip("Metres from the camera to the ground, zoomed out past the usual range: the map's top. 0 or less than Max Distance: no step.")]
    [SerializeField, Min(0f)] private float strategicDistance = 100f;
    [Tooltip("Metres from which the view is the map: buildings as icons, bigger chips, lower detail (KeeperLook).")]
    [SerializeField, Min(5f)] private float strategicFrom = 55f;
    [Tooltip("Degrees down from level at the map's top.")]
    [SerializeField, Range(20f, 89f)] private float pitchStrategic = 74f;
    [Tooltip("The trees' LOD bias on the map, a share of the terrains' own (lower: simpler trees sooner).")]
    [SerializeField, Range(0.1f, 1f)] private float strategicTreeLod = 0.5f;
    [Tooltip("How much bigger the chips over the ground are on the map.")]
    [SerializeField, Range(1f, 2f)] private float strategicChipScale = 1.3f;

    [Header("Tilt-shift (GameOptions › Keeper's View Depth of Field)")]
    // On the screen, not in depth (the user, 2026-12-01: "barely noticeable"): the far edge of a steep view is only 1.3-1.5 times as
    // deep as its middle, so fixed depth shares never reached their softest. The depths are worked out from the camera's tilt.
    [Tooltip("How far up the screen the blur starts, 0.5 the middle to 1 the top edge (the middle and below always sharp).")]
    [SerializeField, Range(0.52f, 0.95f)] private float tiltFrom = 0.6f;
    [Tooltip("How far up the screen it is at its softest (1: the top edge).")]
    [SerializeField, Range(0.6f, 1.2f)] private float tiltFull = 1f;
    [Tooltip("URP Gaussian's largest blur radius (1.5 is its most).")]
    [SerializeField, Range(0.5f, 1.5f)] private float tiltRadius = 1.2f;

    public float StrategicDistance => strategicDistance;
    public float StrategicFrom => strategicFrom;
    public float PitchStrategic => pitchStrategic;
    public float StrategicTreeLod => strategicTreeLod;
    public float StrategicChipScale => strategicChipScale;
    public float TiltFrom => tiltFrom;
    public float TiltFull => Mathf.Max(tiltFrom + 0.05f, tiltFull);
    public float TiltRadius => tiltRadius;

    [Tooltip("The look the lands are painted with on the map (a Decal shader graph material: Site Ring), copied with their picture.")]
    [SerializeField] private Material landsDecal;

    public Material LandsDecal => landsDecal;

    /// <summary>True when the zoom goes on past Max Distance into the map (Strategic Distance beyond it).</summary>
    public bool HasStrategicStep => strategicDistance > MaxDistance + 1f;

    [Header("Picking")]
    [Tooltip("Metres along the view a click reaches.")]
    [SerializeField, Min(10f)] private float pickRange = 400f;
    [Tooltip("Controller: metres on the ground round the middle of the screen in which a person or building is picked.")]
    [SerializeField, Min(0f)] private float padSnapRadius = 4f;

    [Header("The home log (HavenLog: the keeper's log, the Chronicle's Lately, the journal's At home)")]
    [Tooltip("Lines the home log keeps, saved with the Haven, the oldest going first. Every home feed writes into it (the keeper's lines, " +
             "the people's news, the homecoming, the milestones), so a few days of a busy Haven: 40 was the keeper's log alone.")]
    [SerializeField, Min(10)] private int logLines = 60;
    [Tooltip("Haven days the Chronicle's Lately shelf shows of the home log, today among them.")]
    [SerializeField, Min(1)] private int latelyDays = 3;

    public int LogLines => logLines;
    public int LatelyDays => latelyDays;

    [Header("Hearing")]
    [Tooltip("Metres over the ground at the middle of the view that sounds are heard from while the view is open.")]
    [SerializeField, Min(0f)] private float earHeight = 7f;
    [Header("The HUD")]
    [Tooltip("The stores shown along the top of the view, each its picture and how many the chests hold: what building and work use.")]
    [SerializeField] private System.Collections.Generic.List<ItemDefinition> stores = new System.Collections.Generic.List<ItemDefinition>();

    public QuestDefinition UnlockedBy => unlockedBy;

    [Header("The Keeper's Eye (its quest's steps)")]
    [Tooltip("Raised when the view opens.")]
    [SerializeField] private GameEventDefinition openedEvent;
    [Tooltip("Raised when someone is picked: clicked, or chosen in the people column.")]
    [SerializeField] private GameEventDefinition pickedEvent;
    [Tooltip("Raised when a tree or rock is marked, or a ring drawn.")]
    [SerializeField] private GameEventDefinition markedEvent;
    [Tooltip("Raised when someone is given an order.")]
    [SerializeField] private GameEventDefinition orderedEvent;

    public GameEventDefinition OpenedEvent => openedEvent;
    public GameEventDefinition PickedEvent => pickedEvent;
    public GameEventDefinition MarkedEvent => markedEvent;
    public GameEventDefinition OrderedEvent => orderedEvent;
    public float GlideSeconds => glideSeconds;
    public float HurtGraceSeconds => hurtGraceSeconds;
    public float MinDistance => minDistance;
    public float MaxDistance => Mathf.Max(minDistance, maxDistance);
    public float StartZoom => startZoom;
    public float PitchNear => pitchNear;
    public float PitchFar => pitchFar;
    public float FieldOfView => fieldOfView;
    public float PanSpeed => panSpeed;
    public float TurnSpeed => turnSpeed;
    public float DragTurnSensitivity => dragTurnSensitivity;
    public float ZoomStep => zoomStep;
    public float StickZoomSpeed => stickZoomSpeed;
    public float SettleSeconds => settleSeconds;
    public float BoundsRadius => boundsRadius;
    public float PickRange => pickRange;
    public float PadSnapRadius => padSnapRadius;
    public float EarHeight => earHeight;
    public System.Collections.Generic.IReadOnlyList<ItemDefinition> Stores => stores;
}
