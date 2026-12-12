using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// The Keeper's view (Docs/ColonyModeResearch_2026-11-21.md, the user's go-ahead 2026-11-21): at home, a key (`, System › Keeper
/// View), the Haven window's "Look over the Haven" or the controller's windows wheel lifts the camera off the player into a free
/// view over the Haven, to read the town, pick people and buildings and place buildings from above, the way Gord and RimWorld are
/// played. The player's character waits where it stands; the same key, Escape or the button in the corner brings the camera back
/// down to it.
/// <para>How it works: the camera stays the player's (PlayerCameraController); this is its overview (IOverview), which it glides
/// into and out of. While open the player's controls are held, keeping the window keys (PlayerControl.Kept.Windows), which this
/// routes itself since the input handler is off under a hold; the Keeper map (GameInput.Keeper*) and the Camera map's wheel, right
/// button and right stick move the view (KeeperCameraRig). Sounds are heard from over the middle of the view, the see-through and
/// the fog of war give way, and the player's HUD stands aside (HudGivesWay).</para>
/// <para>When: KeeperViewRules, from KeeperViewSettings (opens once The Road North has started; Cheats › No Requirements opens it
/// anyway). It gives the player back their feet the moment they are hunted or hurt, a breach's fight starts or a cinematic or a
/// conversation begins. On the HomePortal, added by it, so only in the Haven.</para>
/// </summary>
[DisallowMultipleComponent]
// After the player's camera (default order): its LateUpdate draws what is on the ground under the pointer once the camera has moved
// this frame (drawn in Update, against last frame's camera, the box trailed the view as it panned: the user, 2026-12-01).
[DefaultExecutionOrder(100)]
public sealed partial class KeeperView : MonoBehaviour, PlayerCameraController.IOverview
{
    // Escape closes a building being placed (300) and windows (200) first, then the view.
    private const int BackPriority = 60;

    /// <summary>The Haven's view, while the Haven is the scene.</summary>
    public static KeeperView Current { get; private set; }

    /// <summary>True while the Keeper's view is open.</summary>
    public static bool IsOpen => Current != null && Current.open;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Current = null;
        remembered = false;
        lastFocus = Vector3.zero;
        lastZoom = 0f;
        lastYaw = 0f;
    }

    // Where the view was when it last closed (the session through): it opens there again.
    private static bool remembered;
    private static Vector3 lastFocus;
    private static float lastZoom;
    private static float lastYaw;

    /// <summary>Forgets where the view was left (a new game, a load: GameSession.Reset): it opens over the player again.</summary>
    public static void ForgetGame()
    {
        remembered = false;
    }

    private readonly KeeperPicker picker = new KeeperPicker();
    private readonly KeeperLook look = new KeeperLook();
    private readonly KeeperLands lands = new KeeperLands();
    private readonly Vector3[] nightLane = new Vector3[24];

    /// <summary>True while the view is at the strategic step (the map: buildings as icons, bigger chips, lower detail).</summary>
    public bool IsStrategic => open && look.IsStrategic;

    /// <summary>Puts the camera <paramref name="metres"/> from the middle of the view at once (benchmarks, probes).</summary>
    public void SetDistanceNow(float metres)
    {
        if (!open || rig == null)
        {
            return;
        }

        rig.Zoom = KeeperCameraRig.ZoomFor(Settings, metres);
        zoomNow = rig.Zoom;
        zoomVelocity = 0f;
    }

    private void OnDestroy()
    {
        look.Destroy();
        lands.Destroy();
    }

    /// <summary>The map key (Z, the right stick's click): up to the map, or back down to the usual view.</summary>
    public void ToggleMap()
    {
        if (!open || rig == null)
        {
            return;
        }

        if (!Settings.HasStrategicStep)
        {
            GameMessages.Post("There is no map step to go up to.", MessageKind.Warning);
            return;
        }

        if (Early != null)
        {
            GameMessages.Post("There is little to see from higher up yet.", MessageKind.Warning);
            return;
        }

        rig.Zoom = IsAtMap ? Settings.StartZoom : KeeperCameraRig.ZoomFor(Settings, Mathf.Lerp(Settings.StrategicFrom, Settings.StrategicDistance, 0.5f));
    }

    /// <summary>True while the view is up at the map (its step, as KeeperLook keeps it: the Map button and key agree with it).</summary>
    public bool IsAtMap => IsStrategic;
    private KeeperViewSettings settings;
    private KeeperCameraRig rig;
    private KeeperHud hud;
    private bool open;
    private bool wasEarly;
    private Player player;
    private SeeThrough seeThrough;
    private Material outlineMaterial;
    private Material maskMaterial;
    private Transform following;
    private float hurtAt = float.NegativeInfinity;
    private bool warHeld;

    private Vector3 focus;
    private Vector3 focusVelocity;
    private float zoomNow;
    private float zoomVelocity;
    private float yawNow;
    private float yawVelocity;
    private bool dragging;
    private Vector3 dragAnchor;
    // Drawing a ring for the woodcutters (RingWork): its radius, and the lines on the ground.
    private bool ringPlacing;
    private RingKind ringKind;
    private float ringRadius;
    private KeeperRings ringLines;
    // The overlay drawn on the ground (V: light; homes go in the chips).
    private KeeperOverlay overlay;
    // Setting a guard post (GuardPosts): its marks on the ground.
    private const float PostMarkRadius = 1.6f;
    private bool postPlacing;
    private KeeperRings postLines;
    private KeeperRings laneLines;
    // Saplings to be planted (PlantingOrders): a small ring on each, and where the Plant tool would lay one.
    private KeeperRings plantLines;
    private readonly System.Collections.Generic.List<Vector3> plantSpots = new System.Collections.Generic.List<Vector3>();
    private const float PlantMarkRadius = 0.7f;
    private readonly System.Collections.Generic.List<Vector3[]> laneRoads = new System.Collections.Generic.List<Vector3[]>();
    // Each person's orders as a line over the ground: from them to the order under way and on through those waiting (ResidentLife.OrderPath).
    private KeeperRings orderLines;
    private readonly System.Collections.Generic.List<Vector3[]> orderRoads = new System.Collections.Generic.List<Vector3[]>();
    private readonly System.Collections.Generic.List<Vector3> orderPath = new System.Collections.Generic.List<Vector3>();
    private readonly System.Collections.Generic.List<Vector3> orderPoints = new System.Collections.Generic.List<Vector3>();
    private float ordersDrawnAt;
    private const float OrderLineStep = 1.5f;
    private const int OrderLineMostPoints = 240;
    // Marking single trees and rocks (Mark), and an order for the person picked (Order): the next click says what.
    private const float MarkReach = 3f;
    /// <summary>Marks of a kind standing at once.</summary>
    // 24: a box marks a stand of trees at once (it was 12 a click at a time).
    public const int MostMarks = 24;
    private bool markPlacing;
    // Clear Area (6): a drag takes away the rings, marks and posts in the box, a click the one under it.
    private bool clearPlacing;
    // Plant saplings: a click lays one spot, a drag a box of them (PlantingOrders).
    private bool plantPlacing;
    /// <summary>What the Mark tool takes: trees and rocks, only trees, or only rocks (the filter on its hint; Docs/KeepersViewUX_2026-11-30.md
    /// step 5).</summary>
    public enum MarkFilter { Both, Trees, Rocks }
    private MarkFilter markFilter;
    private bool orderPlacing;
    // Setting priorities (Priority): each click walks a workplace, scaffold or ring Normal, High, Now, Low.
    private bool priorityPlacing;
    private ResidentNpc orderFor;
    private float marksLookedAt;
    private System.Func<bool> back;

    // ----- IOverview: what the player's camera frames while open -----

    /// <summary>The ground point in the middle of the view.</summary>
    public Vector3 Focus => focus;
    public float Distance => KeeperCameraRig.DistanceAt(Settings, zoomNow);
    public float Pitch => KeeperCameraRig.PitchAt(Settings, zoomNow);
    public float Yaw => yawNow;
    public float FieldOfView => Settings.FieldOfView;

    private KeeperViewSettings Settings => settings != null ? settings : settings = KeeperViewSettings.Current;

    // The view's early stage, or null when it reaches all it can (a cheat, a friend's Haven: no stage, its owner's to show).
    private KeeperViewSettings.EarlyReach Early =>
        Cheats.NoRequirements || HavenVisit.IsVisiting ? null : Settings.EarlyNow(GameSession.Quests);

    /// <summary>True while the view is only for looking (EarlyReach › Look Only): no orders' bar, no keys of theirs, no orders among the commands
    /// (KeeperAction.IsOwn).</summary>
    public bool IsLookOnly => Early is { lookOnly: true };

    private float Bounds(KeeperViewSettings.EarlyReach early) => early != null ? Mathf.Min(early.boundsRadius, Settings.BoundsRadius) : Settings.BoundsRadius;

    // ----- Opening and closing -----

    /// <summary>Why the view can't open now (said to the player; empty: nothing to say), or null when it can.</summary>
    public string WhyNot() => KeeperViewRules.WhyNot(Situation());

    /// <summary>Opens the view, or says why it can't. Nothing happens while it is open.</summary>
    public void Open()
    {
        if (open)
        {
            return;
        }

        string why = WhyNot();
        if (why != null)
        {
            if (why.Length > 0)
            {
                GameMessages.Post(why, MessageKind.Warning);
            }

            return;
        }

        player = Player.Current;
        PlayerCameraController view = PlayerCameraController.Current;
        // What the player was at goes on, and their hands help about the Haven while the view is up (the user, 2026-12-02: "the player
        // character should not stop doing what it's doing... act like an NPC"): PlayerKeeperWork. It was cancelled here before.
        // Not in a friend's Haven: their scaffolds are theirs (Construction.CanWork) and their stores too.
        playerWork = null;
        if (!HavenVisit.IsVisiting && !player.TryGetComponent(out playerWork))
        {
            playerWork = player.gameObject.AddComponent<PlayerKeeperWork>();
        }

        if (playerWork != null)
        {
            // Far out in the lands the character stays where it stands until told: it would set off home on its own for a scaffold.
            Vector3 fromHome = player.transform.position - HomePortal.Current.transform.position;
            fromHome.y = 0f;
            playerWork.Begin(fromHome.sqrMagnitude > Settings.BoundsRadius * Settings.BoundsRadius);
        }

        // Where it was left (the user's pick of 2026-12-01: re-open where you left it), else over the player. The spot is one's own
        // Haven's: in a friend's, it opens over the player and isn't kept (bug hunt 2026-12-01: the home spot was used there, and the
        // friend's taken home).
        bool remembered = KeeperView.remembered && !HavenVisit.IsVisiting;
        Vector3 start = remembered ? Ground(lastFocus) : Ground(player.transform.position);
        float zoomStart = remembered ? lastZoom : Settings.StartZoom;
        float yawStart = remembered ? lastYaw : view.ViewYaw;
        rig = new KeeperCameraRig(start, yawStart, zoomStart);
        focus = start;
        focusVelocity = Vector3.zero;
        zoomNow = zoomStart;
        zoomVelocity = 0f;
        yawNow = yawStart;
        yawVelocity = 0f;
        following = null;
        dragging = false;

        open = true;
        PlayerControl.Hold(player.gameObject, this, PlayerControl.Kept.Windows);
        RouteWindowKeys(true);
        view.BeginOverview(this, Settings.GlideSeconds);
        seeThrough = player.GetComponent<SeeThrough>();
        if (seeThrough != null)
        {
            seeThrough.Active = false;
        }

        if (player.TryGetComponent(out PlayerInteractionOutline outline))
        {
            outlineMaterial = outline.OutlineMaterial;
            maskMaterial = outline.MaskMaterial;
        }

        if (hud == null)
        {
            hud = KeeperHud.Create(transform);
        }

        hud.Show(true);
        warHeld = true;
        plantPlacing = false;
        wasEarly = Early != null;
        Raise(Settings.OpenedEvent);
    }

    /// <summary>Brings the camera back down to the player, saying <paramref name="why"/> if there is something to say.</summary>
    public void Close(string why)
    {
        if (!open)
        {
            return;
        }

        open = false;
        // Kept for the next opening, the session through; not while a scene is on its way out (the Haven being left: its spot
        // belongs to it, and the next game's view starts fresh).
        if (rig != null && !SceneTransition.IsBusy && !HavenVisit.IsVisiting)
        {
            remembered = true;
            lastFocus = rig.Target;
            lastZoom = rig.Zoom;
            lastYaw = rig.Yaw;
        }

        if (!string.IsNullOrEmpty(why))
        {
            GameMessages.Post(why, MessageKind.Warning);
        }

        if (PlayerCameraController.Current != null)
        {
            PlayerCameraController.Current.EndOverview(this);
        }

        if (player != null)
        {
            PlayerControl.Release(player.gameObject, this);
        }

        if (playerWork != null)
        {
            playerWork.End();
        }

        ChoiceMenu.Close();

        RouteWindowKeys(false);
        if (seeThrough != null)
        {
            seeThrough.Active = true;
        }

        AudioManager.HearFrom = null;
        // Every placing mode let go, the marking box with it; the pad's radial too (closed by danger with RT held, nothing else would).
        StopPlacing();
        if (contextWheel && player != null && player.TryGetComponent(out CommandWheel wheel) && wheel.IsOpen)
        {
            wheel.Cancel();
        }

        contextWheel = false;
        contextDownAt = -1f;
        if (ringLines != null)
        {
            ringLines.Hide();
        }

        if (postLines != null)
        {
            postLines.Hide();
        }

        if (laneLines != null)
        {
            laneLines.Hide();
        }

        plantLines?.Hide();

        orderLines?.Hide();
        overlay?.Hide();
        picker.Clear();
        selected = KeeperTarget.None;
        hoveredTarget = KeeperTarget.None;
        following = null;
        dragging = false;
        if (hud != null)
        {
            hud.Show(false);
        }
    }

    /// <summary>Opens it if it is shut, shuts it if it is open: the key, the wheel.</summary>
    public void Toggle()
    {
        if (open)
        {
            Close(null);
        }
        else
        {
            Open();
        }
    }

    private KeeperSituation Situation()
    {
        Player who = Player.Current;
        Damageable health = who != null ? who.Health : null;
        bool atHome = HomePortal.Current != null && who != null && health != null && health.IsAlive && PlayerCameraController.Current != null;
        if (!atHome)
        {
            return new KeeperSituation(false, false, false, false, false, false, false, false, false);
        }

        QuestDefinition unlock = Settings.UnlockedBy;
        bool unlocked = unlock == null || Cheats.NoRequirements || GameSession.Quests.StatusOf(unlock) != QuestStatus.NotStarted;
        bool breachFight = WardBreachDirector.Current != null && WardBreachDirector.Current.IsActive;
        bool cinematic = CinematicScreen.IsPlaying || InGameCinematic.IsPlaying;
        bool afloat = (who.TryGetComponent(out PlayerStateMachine state) && (state.IsSwimming || state.IsAboard))
            || (who.TryGetComponent(out PlayerRiding riding) && riding.IsRiding);
        bool hunted = MonsterAI.AnyEngaging(health);
        bool hurt = Time.time - hurtAt < Settings.HurtGraceSeconds;
        bool heldByOthers = PlayerControl.HeldOn(who.gameObject) && !PlayerControl.HeldBy(who.gameObject, this);
        return new KeeperSituation(true, unlocked, breachFight, cinematic, DialogueBox.IsOpen, afloat, hunted, hurt, heldByOthers);
    }

    // ----- Lifetime -----

    private void Awake() => back = OnBack;

    private void OnEnable()
    {
        Current = this;
        Damageable.AnyDamaged += OnAnyDamaged;
        BackHandlers.Register(BackPriority, back);
        if (GameInput.KeeperView != null)
        {
            GameInput.KeeperView.performed += OnToggleKey;
        }
    }

    private void OnDisable()
    {
        Close(null);
        look.Release();
        lands.Release();
        Damageable.AnyDamaged -= OnAnyDamaged;
        BackHandlers.Unregister(back);
        if (GameInput.KeeperView != null)
        {
            GameInput.KeeperView.performed -= OnToggleKey;
        }

        if (warHeld)
        {
            AtmosphereFeature.WarScale = 1f;
            warHeld = false;
        }

        if (Current == this)
        {
            Current = null;
        }
    }

    private void OnToggleKey(InputAction.CallbackContext context)
    {
        // Typing a name or choosing a key: the key is a letter there, not the view.
        if (GameInput.IsGameplaySuspended || InputRebinds.IsListening || GamePause.IsPaused)
        {
            return;
        }

        Toggle();
    }

    private bool OnBack()
    {
        if (!open)
        {
            return false;
        }

        if (ringPlacing || postPlacing || markPlacing || orderPlacing || priorityPlacing || clearPlacing)
        {
            StopPlacing();
            return true;
        }

        // A pick's portraits over the selection card: Back puts them away first.
        if (hud != null && hud.CloseChoices())
        {
            return true;
        }

        // An order lit on the bar with the d-pad: Back lets go of it first.
        if (hud != null && hud.ClearFocus())
        {
            return true;
        }

        // A selection: Back lets go of it before it closes the view.
        if (selected.IsSet)
        {
            Deselect();
            return true;
        }

        Close(null);
        return true;
    }

    private void OnAnyDamaged(Damageable hurt, DamageInfo info, DamageResult result)
    {
        // A blow struck by something: not a poison's or a burn's tick (nothing is after the player then), nor harm with no striker.
        if (Player.Current != null && hurt == Player.Current.Health && result.Landed && !info.IsOverTime && info.Source != null)
        {
            hurtAt = Time.time;
        }
    }

    private void Update()
    {
        // Saplings asked for go to whoever is free, the view open or not.
        PlantingOrders.Tick();
        HoldWar();
        Mood();
        // The tilt-shift and the strategic step follow the camera's rise and the zoom (KeeperLook), also while it glides back down.
        PlayerCameraController viewCamera = PlayerCameraController.Current;
        float risen = viewCamera != null ? viewCamera.OverviewWeight : 0f;
        look.Update(transform, Camera.main, risen, Distance, Settings);
        lands.Update(transform, open && look.IsStrategic, risen);
        if (!open)
        {
            return;
        }

        // A scene on its way out (a visit ending, the host leaving, a load): closed at once. Left open it kept working on the next
        // game's Home against this scene's world, clearing a guest's own marks as spent (review 2026-12-01).
        if (SceneTransition.IsBusy)
        {
            Close(null);
            return;
        }

        string leave = KeeperViewRules.WhyLeave(Situation());
        if (leave != null || player == null || PlayerCameraController.Current == null)
        {
            Close(leave);
            return;
        }

        // The pad's context radial is chosen as RT is let go (the wheel holds the view's input meanwhile, as any wheel does).
        if (contextWheel && (GameInput.KeeperContext == null || !GameInput.KeeperContext.IsPressed()))
        {
            contextWheel = false;
            if (player != null && player.TryGetComponent(out CommandWheel wheel) && wheel.IsOpen)
            {
                wheel.CloseAndExecute();
                if (hud != null)
                {
                    hud.RefreshCommands();
                }
            }
        }

        bool windowUp = (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen) || CommandWheel.IsHeld;
        bool placing = BuildPlacer.IsBusy;
        bool overUI = !InputDevices.UsingGamepad && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (!windowUp && !GamePause.IsPaused)
        {
            ReadInput(placing, overUI);
        }
        else if (boxing)
        {
            // A window or the pause over a box being dragged: the box is let go, never laid later from a stale corner (the review of
            // 2026-12-01).
            boxing = false;
            ringBoxGhost = null;
            if (hud != null)
            {
                hud.ShowBox(boxFrom, boxFrom, false, false);
            }
        }
        else
        {
            contextDownAt = -1f;
        }

        // Someone followed who left the Haven (a foray hides them) is let go, as the people column already shows.
        if (following != null && !following.gameObject.activeInHierarchy)
        {
            following = null;
        }

        if (following != null)
        {
            rig.Target = following.position;
        }

        KeeperViewSettings.EarlyReach early = Early;
        // Looked down from already as it comes to its full reach (The Keeper's Eye starts by itself): that is opening it too, or the quest's
        // first step asks for it to be closed and opened again.
        if (wasEarly && early == null)
        {
            Raise(Settings.OpenedEvent);
        }

        wasEarly = early != null;
        if (HomePortal.Current != null)
        {
            rig.KeepWithin(HomePortal.Current.transform.position, Bounds(early));
        }

        if (early != null)
        {
            rig.Zoom = Mathf.Min(rig.Zoom, Mathf.Min(1f, KeeperCameraRig.ZoomFor(Settings, early.maxDistance)));
        }

        rig.Target = Ground(rig.Target);
        float dt = Time.unscaledDeltaTime;
        focus = Vector3.SmoothDamp(focus, rig.Target, ref focusVelocity, Settings.SettleSeconds, Mathf.Infinity, dt);
        zoomNow = Mathf.SmoothDamp(zoomNow, rig.Zoom, ref zoomVelocity, Settings.SettleSeconds, Mathf.Infinity, dt);
        yawNow = Mathf.SmoothDampAngle(yawNow, rig.Yaw, ref yawVelocity, Settings.SettleSeconds, Mathf.Infinity, dt);
        AudioManager.HearFrom = focus + Vector3.up * Settings.EarHeight;

        // Marks whose tree or rock is gone (the player took it first) go, every couple of seconds.
        if (Time.unscaledTime >= marksLookedAt && !HavenVisit.IsVisiting)
        {
            marksLookedAt = Time.unscaledTime + 2f;
            RingWork.ClearSpentMarks(GameSession.Home);
        }

        drawHidden = windowUp || placing || overUI;
        drawn = true;
        // Giving an order, what is under the pointer is what it is for: a building is outlined as anything picked.
        Point(windowUp || placing || ringPlacing || postPlacing || markPlacing || clearPlacing, overUI);
    }

    // What Update found for the drawing, drawn in LateUpdate once the camera stands where it will be seen from.
    private bool drawHidden;
    private bool drawn;

    private void LateUpdate()
    {
        if (!open || !drawn)
        {
            return;
        }

        drawn = false;
        if (boxing)
        {
            BoxNow(out _, out _, out _, out _);
        }

        DrawRings(drawHidden);
    }

    // The fog of war is a flat plane at the player's height: from above it lay in bands over the hills. It fades as the camera rises,
    // as in a cinematic, and comes back as it comes down; written only while this view has it.
    private void HoldWar()
    {
        PlayerCameraController view = PlayerCameraController.Current;
        float weight = view != null ? view.OverviewWeight : 0f;
        // A cinematic that closed the view fades the fog of war itself (CinematicView): two writers made it flicker.
        if (!open && (CinematicScreen.IsPlaying || InGameCinematic.IsPlaying))
        {
            warHeld = false;
            return;
        }

        if (weight > 0f || warHeld)
        {
            AtmosphereFeature.WarScale = 1f - weight;
            warHeld = weight > 0f || open;
        }
    }

    // ----- Input -----

    // How far a wheel step in moves the middle toward the ground under the pointer.
    private const float ZoomTowardShare = 0.2f;

    private void ReadInput(bool placing, bool overUI)
    {
        KeeperViewSettings tuning = Settings;
        float dt = Time.unscaledDeltaTime;
        Vector2 pan = GameInput.KeeperPan != null ? GameInput.KeeperPan.ReadValue<Vector2>() : Vector2.zero;
        if (pan.sqrMagnitude > 0.0004f)
        {
            rig.Pan(pan, dt, tuning);
            following = null;
        }

        float turn = GameInput.KeeperTurn != null ? GameInput.KeeperTurn.ReadValue<float>() : 0f;
        Vector2 stick = GameInput.CameraLookStick != null ? GameInput.CameraLookStick.ReadValue<Vector2>() : Vector2.zero;
        if (stick.sqrMagnitude < 0.02f)
        {
            stick = Vector2.zero;
        }

        rig.Turn((turn + stick.x) * tuning.TurnSpeed * dt);
        rig.ZoomBy(-stick.y * tuning.StickZoomSpeed * dt);

        // The mouse: the wheel zooms, the right button turns, the middle button drags the ground (not over a window or while placing,
        // where the wheel turns the building and the buttons place it).
        if (!placing && !overUI)
        {
            float scroll = GameInput.CameraZoom != null ? GameInput.CameraZoom.ReadValue<float>() : 0f;
            if (Mathf.Abs(scroll) > 0.01f && ringPlacing)
            {
                ringRadius = Mathf.Clamp(ringRadius + Mathf.Sign(scroll) * 1.5f, 4f, 30f);
            }
            else if (Mathf.Abs(scroll) > 0.01f)
            {
                // In toward what the pointer is on, as overhead views zoom (Docs/KeepersViewUX_2026-11-30.md step 13); out from the middle.
                if (scroll > 0f && rig.Zoom > 0.01f && RingSpot(out Vector3 toward))
                {
                    toward.y = rig.Target.y;
                    rig.Target += (toward - rig.Target) * ZoomTowardShare;
                    following = null;
                }

                rig.ZoomBy(-Mathf.Sign(scroll) * tuning.ZoomStep);
            }

            if (GameInput.CameraOrbit != null && GameInput.CameraOrbit.IsPressed() && GameInput.CameraLook != null)
            {
                rig.Turn(GameInput.CameraLook.ReadValue<Vector2>().x * tuning.DragTurnSensitivity);
            }
        }

        Drag(placing || overUI);

        // A controller's way to the HUD: the d-pad along the orders and through the people, the bumpers through the alerts; A gives the
        // order lit instead of picking.
        if (!placing && hud != null && !IsLookOnly)
        {
            if (Pressed(GameInput.KeeperCommand, out int along))
            {
                hud.StepCommand(along);
            }

            if (Pressed(GameInput.KeeperPerson, out int down))
            {
                hud.StepPerson(down);
            }

            if (Pressed(GameInput.KeeperAlert, out int next))
            {
                hud.StepAlert(next);
            }

            if (hud.HasFocus && GameInput.KeeperSelect != null && GameInput.KeeperSelect.WasPressedThisFrame())
            {
                hud.RunFocused();
                return;
            }
        }

        // While placing a building its keys are the build map's (a pad's Y frees the placement).
        if (!placing && GameInput.KeeperFindMe != null && GameInput.KeeperFindMe.WasPressedThisFrame() && player != null)
        {
            following = null;
            rig.Target = player.transform.position;
        }

        if (!placing && GameInput.KeeperFollow != null && GameInput.KeeperFollow.WasPressedThisFrame())
        {
            following = following == null && picker.Picked is ResidentNpc person ? person.transform : null;
        }

        if (!placing && !GameInput.IsGameplaySuspended && Shortcuts())
        {
            return;
        }

        // Queuing orders lasts while Shift is held.
        if (orderPlacing && orderKeptByQueue && (GameInput.KeeperQueue == null || !GameInput.KeeperQueue.IsPressed()))
        {
            StopPlacing();
        }

        // The pad's RT: a tap gives the default command on what the reticle holds, a hold opens a radial of its commands (Frostpunk 2's
        // quick radial); in Mark, the radial picks what it takes.
        // Placing a building, RT is the build map's place: never a tap of the context too.
        if (placing)
        {
            contextDownAt = -1f;
        }
        else if (InputDevices.UsingGamepad && ReadContextPad())
        {
            return;
        }

        // Marking, rings and clearing by box: a click marks the tree or rock under it (lays a round ring, clears the one under it); a
        // drag marks every one in the box (lays a box-shaped ring, clears everything in it), Shift-drag clears the marks or rings in it
        // (the feature research of 2026-11-30: Banished's, Farthest Frontier's, ONI's boxes). A pad holds LT and pans to draw the box.
        if ((markPlacing || ringPlacing || clearPlacing || plantPlacing) && boxing)
        {
            ReadBox();
            return;
        }

        if ((markPlacing || ringPlacing || clearPlacing || plantPlacing) && !overUI && BeginBox())
        {
            return;
        }

        if (clearPlacing && !overUI)
        {
            if (GameInput.KeeperSelect != null && GameInput.KeeperSelect.WasPressedThisFrame())
            {
                ClearOneAt();
            }
            else if (GameInput.CameraOrbit != null && GameInput.CameraOrbit.WasPressedThisFrame())
            {
                StopPlacing();
            }

            return;
        }

        if ((markPlacing || orderPlacing || priorityPlacing) && !overUI)
        {
            if (GameInput.KeeperSelect != null && GameInput.KeeperSelect.WasPressedThisFrame())
            {
                if (markPlacing)
                {
                    LayMark();
                }
                else if (priorityPlacing)
                {
                    SetPriority(picker.Hovered);
                }
                else
                {
                    GiveOrder(picker.Hovered);
                }
            }
            else if (GameInput.CameraOrbit != null && GameInput.CameraOrbit.WasPressedThisFrame())
            {
                StopPlacing();
            }

            return;
        }

        if ((ringPlacing || postPlacing) && !overUI)
        {
            if (GameInput.KeeperSelect != null && GameInput.KeeperSelect.WasPressedThisFrame() && RingSpot(out Vector3 at))
            {
                if (ringPlacing)
                {
                    LayRing(at);
                }
                else
                {
                    LayPost(at);
                }
            }
            else if (GameInput.CameraOrbit != null && GameInput.CameraOrbit.WasPressedThisFrame())
            {
                ringPlacing = false;
                postPlacing = false;
            }

            return;
        }

        // A quick right-click on a thing: its default command, or an order for the one selected (a hold turns the view, as before).
        if (!placing)
        {
            ReadContextTap(overUI);
        }

        // A click selects (its card and commands); the same one again quickly opens it, as a click did before.
        if (!placing && !overUI && GameInput.KeeperSelect != null && GameInput.KeeperSelect.WasPressedThisFrame())
        {
            ClickSelect(hoveredTarget);
        }
    }

    // ----- From the HUD: the people, the alerts and the command bar (KeeperHud) -----

    /// <summary>Flies the view to <paramref name="at"/> (an alert); stops following anyone.</summary>
    public void LookAt(Vector3 at)
    {
        if (!open || rig == null)
        {
            return;
        }

        following = null;
        rig.Target = at;
    }

    /// <summary>Flies the view to <paramref name="who"/> and keeps them in the middle until the view is moved (a person's card); they
    /// are picked too, so an order can be given them.</summary>
    /// <summary>The resident who works at <paramref name="building"/> (their job's workplace, HavenHomes), at home now; null for none.</summary>
    public static ResidentNpc WorkerAt(BuildingObject building)
    {
        if (building == null || string.IsNullOrEmpty(building.Id))
        {
            return null;
        }

        // The Haven one is in: a guest's card shows the host's worker (review 2026-12-01).
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record != null && record.Resident != null && !record.IsAway && record.Job != null && record.Workplace == building.Id)
            {
                ResidentLife life = ResidentLife.Of(record.Resident);
                return life != null ? life.GetComponent<ResidentNpc>() : null;
            }
        }

        return null;
    }

    /// <summary>Who could take the work at <paramref name="building"/> (a job open to them whose workplace it is), the best at it first:
    /// their level in the job's skill.</summary>
    public static System.Collections.Generic.List<(ResidentRecord record, JobDefinition job)> WorkersFor(BuildingObject building)
    {
        var could = new System.Collections.Generic.List<(ResidentRecord record, JobDefinition job)>();
        if (building == null || building.Definition == null || HavenVisit.IsVisiting)
        {
            return could;
        }

        foreach (ResidentRecord record in GameSession.Home.Residents)
        {
            if (record == null || record.Resident == null || record.IsAway)
            {
                continue;
            }

            foreach (JobDefinition job in GameSession.Home.JobsOpenTo(record.Resident))
            {
                if (job != null && job.Workplace == building.Definition && record.Job != job)
                {
                    could.Add((record, job));
                    break;
                }
            }
        }

        could.Sort((a, b) => SkillAt(b).CompareTo(SkillAt(a)));
        return could;
    }

    private static int SkillAt((ResidentRecord record, JobDefinition job) one) =>
        one.job.Skill != null ? ResidentTalents.LevelOf(one.record, one.job.Skill) : 0;

    /// <summary>Gives <paramref name="who"/> the work at <paramref name="building"/> (the card's Assign), as an order from the view does.</summary>
    public void AssignWorker(BuildingObject building, ResidentDefinition who, JobDefinition job)
    {
        if (player == null || who == null || job == null || building == null)
        {
            return;
        }

        // Whoever works there is freed and the place is theirs, in one decision (bug hunt 2026-12-01: the job alone left the workplace
        // to distance and list order, and a refusal still said it was done). Refused, it says why.
        ResidentNpc working = WorkerAt(building);
        if (!ResidentNpc.GiveWorkAt(who, job, building.Id, player.gameObject))
        {
            return;
        }

        foreach (ResidentDefinition moved in new[] { who, working != null ? working.Resident : null })
        {
            ResidentLife life = moved != null ? ResidentLife.Of(moved) : null;
            if (life != null)
            {
                life.Refresh();
            }
        }

        Raise(Settings.OrderedEvent);
        GameMessages.Post(working != null && working.Resident != null && working.Resident != who
            ? $"{who.DisplayName} is the {job.DisplayName} now, at the {building.Definition.DisplayName}. {working.Resident.DisplayName} has free hands."
            : $"{who.DisplayName} is the {job.DisplayName} now, at the {building.Definition.DisplayName}.", MessageKind.Info);
    }

    /// <summary>Takes <paramref name="who"/> off the work at <paramref name="building"/> (the card's "Free the place"): no job, so they help
    /// where they are needed.</summary>
    public void FreeWorker(BuildingObject building, ResidentDefinition who)
    {
        if (player == null || who == null)
        {
            return;
        }

        // The strip may have gone stale: only the one working there now is freed (review 2026-12-01).
        if (building != null)
        {
            ResidentNpc working = WorkerAt(building);
            if (working == null || working.Resident != who)
            {
                return;
            }
        }

        ResidentNpc.GiveJob(who, null, player.gameObject);
        // Refused (the decision says why): nothing more to say.
        foreach (ResidentRecord record in GameSession.Home.Residents)
        {
            if (record != null && record.Resident == who && record.Job != null)
            {
                return;
            }
        }

        ResidentLife life = ResidentLife.Of(who);
        if (life != null)
        {
            life.Refresh();
        }

        GameMessages.Post(building != null && building.Definition != null
            ? $"{who.DisplayName} leaves the {building.Definition.DisplayName}: free hands now, they help where work waits."
            : $"{who.DisplayName} has no trade now.", MessageKind.Info);
    }

    /// <summary>Sends <paramref name="person"/> to <paramref name="target"/> now (a "Who…" pick): a tree or rock to take, a scaffold or repair.</summary>
    public void SendTo(ResidentNpc person, KeeperTarget target)
    {
        if (person == null || person.Resident == null || !person.TryGetComponent(out ResidentLife life) || HavenVisit.IsVisiting)
        {
            return;
        }

        bool queued = GameInput.KeeperQueue != null && GameInput.KeeperQueue.IsPressed();
        GiveOrder(target.Thing, person, life, queued, target.IsThing ? (Vector3?)null : target.At);
    }

    /// <summary>Flies the view to <paramref name="what"/> (a horse, a cart) and keeps it in the middle until the view is moved.</summary>
    public void FollowThing(Transform what)
    {
        if (!open || rig == null || what == null)
        {
            return;
        }

        following = what;
        rig.Target = what.position;
    }

    /// <summary>The Haven window at its Lands tab (a boundary stone's card).</summary>
    public void OpenLands()
    {
        if (HavenWindow.Current != null)
        {
            HavenWindow.Current.OpenAtLands();
        }
    }

    /// <summary>Takes the guard post at <paramref name="index"/> away.</summary>
    public void RemovePost(int index)
    {
        if (HavenVisit.IsVisiting || index < 0 || index >= GameSession.Home.Posts.Count)
        {
            return;
        }

        GameSession.Home.RemovePost(index);
        if (selected.IsPost)
        {
            Deselect();
        }

        GameMessages.Post("The post is gone; the guards after it move up one.");
    }

    public void FollowPerson(Transform who)
    {
        if (!open || rig == null || who == null)
        {
            return;
        }

        following = who;
        rig.Target = who.position;
        if (who.TryGetComponent(out ResidentNpc person))
        {
            // Selected too (their card and commands), so an order can be given them.
            Select(KeeperTarget.OfThing(person));
        }
    }

    // A moment of the Keeper's Eye (its quest's steps: KeeperViewSettings' events).
    private void Raise(GameEventDefinition moment)
    {
        if (moment != null && player != null && !HavenVisit.IsVisiting)
        {
            GameEvents.Raise(moment, player.gameObject);
        }
    }

    /// <summary>Who the view is following now, or null.</summary>
    public Transform Following => following;

    /// <summary>True while a ring of <paramref name="kind"/> is being drawn.</summary>
    public bool IsDrawing(RingKind kind) => open && ringPlacing && ringKind == kind;

    /// <summary>True while a guard post is being set.</summary>
    public bool IsSettingPost => open && postPlacing;

    /// <summary>True while single trees and rocks are being marked.</summary>
    public bool IsMarking => open && markPlacing;

    /// <summary>True while an order for the picked person waits for its click.</summary>
    public bool IsOrdering => open && orderPlacing;

    /// <summary>The person picked, whom an order is for; null when none (or a building is picked).</summary>
    public ResidentNpc PickedPerson => open ? picker.Picked as ResidentNpc : null;

    /// <summary>The building picked, which Move and Take Down act on; null when none.</summary>
    public BuildingObject PickedBuilding => open ? picker.Picked as BuildingObject : null;

    /// <summary>Stops drawing a ring, setting a post, marking or giving an order (the command's button pressed again).</summary>
    public void StopPlacing()
    {
        ringPlacing = false;
        postPlacing = false;
        markPlacing = false;
        orderPlacing = false;
        priorityPlacing = false;
        clearPlacing = false;
        plantPlacing = false;
        orderFor = null;
        orderKeptByQueue = false;
        ringBoxGhost = null;
        if (boxing)
        {
            boxing = false;
            if (hud != null)
            {
                hud.ShowBox(boxFrom, boxFrom, false, false);
            }
        }
    }

    /// <summary>A ring's button or key: begins drawing one, or stops when one is already being drawn.</summary>
    public void ToggleRing(RingKind kind)
    {
        if (IsDrawing(kind))
        {
            StopPlacing();
        }
        else
        {
            BeginRing(kind);
        }
    }

    /// <summary>The post's button or key: begins setting one, or stops.</summary>
    public void TogglePost()
    {
        if (IsSettingPost)
        {
            StopPlacing();
        }
        else
        {
            BeginPost();
        }
    }

    // The orders' own keys (GameInput.Keeper*): true when one was pressed this frame.
    private bool Shortcuts()
    {
        if (IsLookOnly)
        {
            return false;
        }

        // The Ctrl ones first: Ctrl+6 and Ctrl+4 press 6 and 4 too, which are Clear an area and the post.
        if (Tapped(GameInput.KeeperClearRings))
        {
            Give(HavenVisit.IsVisiting ? "Rings are your own Haven's, not a friend's." : GameSession.Here.Rings.Count == 0 ? "No rings are drawn." : null, ClearRings);
        }
        else if (Tapped(GameInput.KeeperClearPosts))
        {
            Give(HavenVisit.IsVisiting ? "Posts are your own Haven's, not a friend's." : GameSession.Here.Posts.Count == 0 ? "No posts are set." : null, ClearPosts);
        }
        else if (Tapped(GameInput.KeeperRepair))
        {
            KeeperHud.OrderRepair();
        }
        else if (Tapped(GameInput.KeeperFell))
        {
            Give(WhyNoRing(RingKind.Fell), () => ToggleRing(RingKind.Fell));
        }
        else if (Tapped(GameInput.KeeperQuarry))
        {
            Give(WhyNoRing(RingKind.Quarry), () => ToggleRing(RingKind.Quarry));
        }
        else if (Tapped(GameInput.KeeperMark))
        {
            StepMark();
        }
        else if (Tapped(GameInput.KeeperPost))
        {
            Give(WhyNoPost(), TogglePost);
        }
        else if (Tapped(GameInput.KeeperHorn))
        {
            Give(HavenHorn.IsSounding ? null : HavenHorn.WhyNot(), SoundHorn);
        }
        else if (Tapped(GameInput.KeeperOrder))
        {
            BeginOrder();
        }
        else if (Tapped(GameInput.KeeperMove))
        {
            MoveBuilding();
        }
        else if (Tapped(GameInput.KeeperTakeDown))
        {
            TakeDownBuilding();
        }
        else if (Tapped(GameInput.KeeperPriority))
        {
            TogglePriority();
        }
        else if (Tapped(GameInput.KeeperReady))
        {
            ToggleReadiness();
        }
        else if (Tapped(GameInput.KeeperOverlay))
        {
            KeeperOverlay.Next();
        }
        else if (Tapped(GameInput.KeeperLog))
        {
            ToggleLog();
        }
        else if (Tapped(GameInput.KeeperClearArea))
        {
            ToggleClearArea();
        }
        else if (Tapped(GameInput.KeeperMap))
        {
            ToggleMap();
        }
        else
        {
            return false;
        }

        if (hud != null)
        {
            hud.RefreshCommands();
        }

        return true;
    }

    private static bool Tapped(InputAction action) => action != null && action.WasPressedThisFrame();

    private static void Give(string why, System.Action run)
    {
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        run();
    }

    // ----- Single trees and rocks (a mark: RingOrder.IsMark) -----

    /// <summary>Starts marking single trees and rocks for the woodcutters and masons (each click one), or stops.</summary>
    public void ToggleMark()
    {
        if (!open)
        {
            return;
        }

        if (markPlacing)
        {
            StopPlacing();
            return;
        }

        string why = WhyNoMark();
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        markPlacing = true;
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} marks the tree or rock nearest the middle: a woodcutter or mason takes it, or anyone " +
              $"free. Hold {GameInput.KeyLabel(GameInput.KeeperBox)} and pan to mark a box; hold {GameInput.KeyLabel(GameInput.KeeperContext)} for trees or rocks only. " +
              $"{GameInput.KeyLabel(GameInput.Back)} stops."
            : $"Click a tree or rock to mark it, or drag a box over many: a woodcutter or mason takes them, or anyone free. Shift-drag clears marks; " +
              $"{GameInput.KeyLabel(GameInput.KeeperMark)} again for only trees, then only rocks; right-click stops.");
    }

    /// <summary>
    /// The Mark key: starts marking (trees and rocks), and each press after it steps the filter, only trees, only rocks, then stops (as the
    /// overlay key walks its overlays). The three buttons over the bar do the same by click.
    /// </summary>
    public void StepMark()
    {
        if (!markPlacing)
        {
            ToggleMark();
            if (markPlacing)
            {
                SetMarkFilter(MarkFilter.Both);
            }

            return;
        }

        if (markFilter == MarkFilter.Rocks)
        {
            StopPlacing();
            return;
        }

        SetMarkFilter(markFilter == MarkFilter.Both ? MarkFilter.Trees : MarkFilter.Rocks);
        GameMessages.Post(FilterWords(markFilter), MessageKind.Info);
    }

    /// <summary>Why no tree or rock can be marked now, or null.</summary>
    public static string WhyNoMark() => HavenVisit.IsVisiting ? "Marks are made in your own Haven." : null;

    // ----- Priorities (WorkRules; Docs/KeepersViewResearch_2026-11-30.md Step 2) -----

    /// <summary>Shows or hides the "Ready for the next raid" card (KeeperReadiness).</summary>
    public void ToggleReadiness()
    {
        if (hud != null)
        {
            hud.ToggleReadiness();
        }
    }

    /// <summary>True while the "Ready for the next raid" card is shown.</summary>
    public bool ReadinessShown => open && hud != null && hud.ReadinessShown;

    /// <summary>Shows or hides the keeper's log (KeeperLogCard).</summary>
    public void ToggleLog()
    {
        if (hud != null)
        {
            hud.ToggleLog();
        }
    }

    /// <summary>True while the keeper's log is shown.</summary>
    public bool LogShown => open && hud != null && hud.LogShown;

    /// <summary>Shows the customs card when it isn't shown (its alert), else hides it.</summary>
    public void ToggleCustoms()
    {
        if (hud != null)
        {
            hud.ToggleCustoms();
        }
    }

    /// <summary>True while the customs card is shown.</summary>
    public bool CustomsShown => open && hud != null && hud.CustomsShown;

    /// <summary>Shows the waiting tiding's card when it isn't shown (its alert), else hides it.</summary>
    public void ToggleTiding()
    {
        if (hud != null)
        {
            hud.ToggleTiding();
        }
    }

    /// <summary>True while the tiding's card is shown.</summary>
    public bool TidingShown => open && hud != null && hud.TidingShown;

    /// <summary>The waiting tiding's card, shown (or switched to from a story being read).</summary>
    public void ShowWaitingTiding()
    {
        if (open && hud != null)
        {
            hud.ShowWaitingTiding();
        }
    }

    /// <summary>True while clicks set priorities on workplaces, scaffolds and rings.</summary>
    public bool IsSettingPriority => open && priorityPlacing;

    /// <summary>Why no priority can be set now, or null.</summary>
    public static string WhyNoPriority() => HavenVisit.IsVisiting ? "Priorities are set in your own Haven." : null;

    /// <summary>Starts setting priorities (each click on a workplace, scaffold or ring walks it Normal, High, Now, Low), or stops.</summary>
    public void TogglePriority()
    {
        if (!open)
        {
            return;
        }

        if (priorityPlacing)
        {
            StopPlacing();
            return;
        }

        string why = WhyNoPriority();
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        priorityPlacing = true;
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} on a workplace, a scaffold or a ring: each press walks it Normal, High, Now, Low. {GameInput.KeyLabel(GameInput.Back)} stops."
            : "Click a workplace, a scaffold or a ring: each click walks it Normal, High, Now, Low. High work is done first, Now before everything (even a trade's own bench), Low last. Right-click stops.");
    }

    // One click while setting priorities: a scaffold or plan, a workplace, else the ring under the pointer.
    private void SetPriority(Component target) => SetPriority(target, null);

    // The same, for a ring already known (a selected one's card); else the one under the pointer.
    private void SetPriority(Component target, RingOrder knownRing)
    {
        string what;
        WorkPriority now;
        if (target is BuildingObject building && building.Definition != null && building.TryGetComponent(out Construction site))
        {
            StationQueue queue = KeeperReadouts.QueueOf(building);
            if (site.IsPlan || site.IsBuilding || !site.IsStanding || site.IsRepairing)
            {
                now = WorkRules.Next(GameSession.Home.ScaffoldPriority(building.Id));
                GameSession.Home.SetScaffoldPriority(building.Id, now);
                what = site.IsRepairing ? $"Repairing the {building.Definition.DisplayName}" : $"Raising the {building.Definition.DisplayName}";
            }
            else if (queue != null && KeeperReadouts.WorkerAt(queue) != null)
            {
                now = WorkRules.Next(queue.Rules.Priority);
                queue.Rules.Priority = now;
                what = $"The {building.Definition.DisplayName}'s work";
            }
            else
            {
                GameMessages.Post(queue != null ? $"Nobody works at the {building.Definition.DisplayName} on their own." : "Only workplaces, scaffolds and rings have a priority.",
                    MessageKind.Warning);
                return;
            }
        }
        else if ((knownRing ?? (RingSpot(out Vector3 at) ? RingAt(at) : null)) is RingOrder ring)
        {
            // A mark is the keeper's own pick and always comes first (ResidentLife.MarkWaiting): it has no priority to set.
            if (ring.IsMark)
            {
                GameMessages.Post($"A marked {(ring.Kind == RingKind.Quarry ? "rock" : "tree")} is always taken first. Clear it if it can wait.", MessageKind.Info);
                return;
            }

            now = WorkRules.Next(ring.Priority);
            ring.Priority = now;
            what = ring.Kind == RingKind.Quarry ? "The quarry ring" : "The felling ring";
        }
        else
        {
            GameMessages.Post("Click a workplace, a scaffold or a ring.", MessageKind.Warning);
            return;
        }

        GameMessages.Post($"{what}: {WorkRules.NameOf(now)} priority. " + (now == WorkPriority.Now ? "Everyone free comes to it first, even from their own trade (a tree under way is finished)."
            : now == WorkPriority.High ? "It comes before the usual work."
            : now == WorkPriority.Low ? "It waits until the usual work is done." : "Back in the usual order."), MessageKind.Info);
    }

    // The ring drawn round at: a ring before a mark inside it, and the smallest of the rings; a mark only when no ring is there.
    private static RingOrder RingAt(Vector3 at)
    {
        RingOrder found = null;
        // The Haven one is in (a guest sees the host's rings; review 2026-12-01).
        foreach (RingOrder ring in GameSession.Here.Rings)
        {
            if (ring.Contains(at) && (found == null || (found.IsMark && !ring.IsMark) || (found.IsMark == ring.IsMark && ring.Radius < found.Radius)))
            {
                found = ring;
            }
        }

        return found;
    }

    /// <summary>How many single trees or rocks of <paramref name="kind"/> are marked in the Haven one is in.</summary>
    public static int MarksOf(RingKind kind)
    {
        int count = 0;
        foreach (RingOrder ring in GameSession.Here.Rings)
        {
            count += ring.Kind == kind && ring.IsMark ? 1 : 0;
        }

        return count;
    }

    private void LayMark()
    {
        if (RingSpot(out Vector3 at))
        {
            LayMarkAt(at, FilterKind);
        }
    }

    // ----- Boxes: marking, rings and clearing by dragging -----

    private const float BoxFrom = 8f;
    // A pad's box is drawn on the ground from where LT went down to the reticle: past this many metres it is a box, not a press.
    private const float PadBoxFrom = 1.5f;
    private bool boxing;
    private bool boxByPad;
    private Vector2 boxFrom;
    private Vector3 boxGroundFrom;
    // The ring a drag would lay, drawn on the ground as it is dragged (and counted).
    private RingOrder ringBoxGhost;
    private int ringBoxCount = -1;
    private float ringBoxCountedAt;

    // A box begun this frame: the left button in Mark, a ring tool or Clear Area; on a pad, LT at the reticle.
    private bool BeginBox()
    {
        bool pad = InputDevices.UsingGamepad;
        InputAction press = pad ? GameInput.KeeperBox : GameInput.KeeperSelect;
        if (press == null || !press.WasPressedThisFrame() || !RingSpot(out Vector3 ground))
        {
            return false;
        }

        boxing = true;
        boxByPad = pad;
        boxGroundFrom = ground;
        boxFrom = pad && Camera.main != null ? (Vector2)Camera.main.WorldToScreenPoint(ground) : GameInput.PointerPosition;
        ringBoxGhost = null;
        ringBoxCount = -1;
        return true;
    }

    // The box's two corners on the screen now. Its start follows the ground it began on as the view pans, for the mouse as for a pad:
    // kept where it was pressed on the screen, it slid off that ground under a moving view (the user, 2026-12-01).
    private bool BoxCorners(out Vector2 from, out Vector2 to)
    {
        Camera camera = Camera.main;
        from = boxFrom;
        to = GameInput.PointerPosition;
        if (camera == null)
        {
            return !boxByPad;
        }

        Vector3 start = camera.WorldToScreenPoint(boxGroundFrom);
        from = start;
        if (boxByPad)
        {
            to = camera.ViewportToScreenPoint(new Vector3(0.5f, 0.5f, 0f));
        }

        return start.z > 0f;
    }

    // While the button (or LT) is held: the box drawn once it is dragged; let go, the deed done. A press without a drag is a click.
    private void ReadBox()
    {
        if (!BoxNow(out Vector2 from, out Vector2 to, out bool dragged, out bool shift))
        {
            boxing = false;
            ringBoxGhost = null;
            if (hud != null)
            {
                hud.ShowBox(boxFrom, boxFrom, false, false);
                hud.ShowBoxCount(null, null);
            }

            return;
        }

        InputAction held = boxByPad ? GameInput.KeeperBox : GameInput.KeeperSelect;
        if (held != null && held.IsPressed())
        {
            return;
        }

        boxing = false;
        RingOrder laid = ringBoxGhost;
        ringBoxGhost = null;
        if (hud != null)
        {
            hud.ShowBox(from, to, false, false);
            hud.ShowBoxCount(null, null);
        }

        Release(from, to, dragged, shift, laid);
    }

    // The box as it stands now: its corners, whether it is dragged yet, its ground ghost and its picture on the screen. Asked in Update for
    // the deed and again in LateUpdate, once the camera has moved, for the picture. False when its start is behind the view.
    private bool BoxNow(out Vector2 from, out Vector2 to, out bool dragged, out bool shift)
    {
        shift = GameInput.KeeperQueue != null && GameInput.KeeperQueue.IsPressed();
        dragged = false;
        if (!BoxCorners(out from, out to))
        {
            return false;
        }
        Vector3 groundTo = default;
        bool overGround = RingSpot(out groundTo);
        dragged = boxByPad ? overGround && Flat(groundTo - boxGroundFrom) > PadBoxFrom : (to - from).sqrMagnitude > BoxFrom * BoxFrom;
        // A ring tool draws its box on the ground (what it will be), unless Shift clears rings in a box on the screen.
        bool ringBox = ringPlacing && !shift;
        ringBoxGhost = ringBox && dragged && overGround ? GroundBox(boxGroundFrom, groundTo, ringKind) : null;
        if (ringBoxGhost != null && Time.unscaledTime >= ringBoxCountedAt)
        {
            ringBoxCountedAt = Time.unscaledTime + 0.25f;
            ringBoxCount = RingWork.Standing(ringBoxGhost);
        }

        if (hud != null)
        {
            hud.ShowBox(from, to, dragged && !ringBox, shift || clearPlacing);
            hud.ShowBoxCount(ringBoxGhost != null ? to : (Vector2?)null, ringBoxGhost != null ? BoxCountWords(ringBoxGhost, ringBoxCount) : null);
        }

        return true;
    }

    // The button let go: the deed for the box (or the click).
    private void Release(Vector2 from, Vector2 to, bool dragged, bool shift, RingOrder laid)
    {
        Rect box = BoxOf(from, to);
        if (plantPlacing)
        {
            ReleasePlanting(dragged);
        }
        else if (clearPlacing)
        {
            if (dragged)
            {
                ClearIn(box);
            }
            else
            {
                ClearOneAt();
            }
        }
        else if (ringPlacing)
        {
            if (!dragged)
            {
                LayRing(boxGroundFrom);
            }
            else if (shift)
            {
                ClearRingsIn(box, ringKind);
            }
            else if (laid != null)
            {
                LayBox(laid);
            }
            else
            {
                GameMessages.Post("Let go over the ground to lay the box.", MessageKind.Warning);
            }
        }
        else if (!dragged)
        {
            LayMark();
        }
        else if (shift)
        {
            ClearMarksIn(box);
        }
        else
        {
            MarkIn(box);
        }
    }

    private static float Flat(Vector3 apart)
    {
        apart.y = 0f;
        return apart.magnitude;
    }

    // The ground box from one corner to the other, square to the view (the camera's turn), as a ring of kind.
    private RingOrder GroundBox(Vector3 a, Vector3 b, RingKind kind)
    {
        Quaternion turn = Quaternion.Euler(0f, yawNow, 0f);
        Vector3 local = Quaternion.Inverse(turn) * (b - a);
        Vector3 middle = (a + b) * 0.5f;
        return RingOrder.Box(Ground(middle), Mathf.Abs(local.x) * 0.5f, Mathf.Abs(local.z) * 0.5f, yawNow, kind);
    }

    // "14 trees" beside a box being drawn, with the ring cap's word when it is full; "..." before the first count.
    private static string BoxCountWords(RingOrder ring, int count)
    {
        string what = ring.Kind == RingKind.Quarry ? (count == 1 ? "rock" : "rocks") : (count == 1 ? "tree" : "trees");
        return count < 0 ? "Counting" : $"{count} {what}";
    }

    // A box-shaped ring laid, as a round one is (marks inside taken in, never over another of its kind, something in it to work).
    private void LayBox(RingOrder ring)
    {
        ringPlacing = false;
        TryLay(ring);
    }

    // The rings of kind (not marks) whose middles fall inside the screen box taken away (Shift-drag with Fell or Quarry).
    private void ClearRingsIn(Rect box, RingKind kind)
    {
        Camera camera = Camera.main;
        if (camera == null || HavenVisit.IsVisiting)
        {
            return;
        }

        var gone = new System.Collections.Generic.List<RingOrder>();
        foreach (RingOrder ring in GameSession.Home.Rings)
        {
            Vector3 screen = camera.WorldToScreenPoint(ring.Centre);
            if (ring.Kind == kind && !ring.IsMark && screen.z > 0f && box.Contains(new Vector2(screen.x, screen.y)))
            {
                gone.Add(ring);
            }
        }

        foreach (RingOrder ring in gone)
        {
            GameSession.Home.RemoveRing(ring);
        }

        if (selected.Ring != null && gone.Contains(selected.Ring))
        {
            Deselect();
        }

        string what = kind == RingKind.Quarry ? "quarry" : "felling";
        GameMessages.Post(gone.Count > 0 ? $"Cleared {gone.Count} {what} {(gone.Count == 1 ? "ring" : "rings")}." : $"No {what} rings in the box.",
            gone.Count > 0 ? MessageKind.Info : MessageKind.Warning);
    }

    // ----- Clear Area (6): rings, marks and posts taken away by box or one by one -----

    /// <summary>True while Clear Area is on.</summary>
    public bool IsClearing => open && clearPlacing;

    /// <summary>Why nothing can be cleared now, or null.</summary>
    public static string WhyNoClear() =>
        HavenVisit.IsVisiting ? "Rings, marks and posts are cleared in your own Haven."
        : GameSession.Here.Rings.Count == 0 && GameSession.Here.Posts.Count == 0 && PlantingOrders.All.Count == 0 ? "No rings, marks, posts or saplings to clear." : null;

    /// <summary>Starts clearing an area (a drag takes away the rings, marks and posts in the box, a click the one under it), or stops.</summary>
    public void ToggleClearArea()
    {
        if (!open)
        {
            return;
        }

        if (clearPlacing)
        {
            StopPlacing();
            return;
        }

        string why = WhyNoClear();
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        clearPlacing = true;
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} clears the ring, mark or post at the middle; hold {GameInput.KeyLabel(GameInput.KeeperBox)} " +
              $"and pan to clear everything in a box. {GameInput.KeyLabel(GameInput.Back)} stops."
            : "Click a ring, mark or post to take it away, or drag a box over many. Right-click stops.");
    }

    // The ring, mark or post under the pointer (the middle on a pad) taken away.
    private void ClearOneAt()
    {
        if (HavenVisit.IsVisiting || !RingSpot(out Vector3 at))
        {
            return;
        }

        KeeperTarget target = TargetAt(at);
        if (PlantingOrders.RemoveNear(at, 1.6f) > 0)
        {
            GameMessages.Post("That sapling won't be planted.", MessageKind.Info);
        }
        else if (target.IsPost)
        {
            RemovePost(target.PostIndex);
        }
        else if (target.Ring != null)
        {
            RemoveRing(target.Ring);
        }
        else
        {
            GameMessages.Post("No ring, mark or post there.", MessageKind.Warning);
        }
    }

    // Every ring and mark whose middle, and every post, inside the screen box taken away.
    private void ClearIn(Rect box)
    {
        Camera camera = Camera.main;
        if (camera == null || HavenVisit.IsVisiting)
        {
            return;
        }

        bool Inside(Vector3 at)
        {
            Vector3 screen = camera.WorldToScreenPoint(at);
            return screen.z > 0f && box.Contains(new Vector2(screen.x, screen.y));
        }

        var rings = new System.Collections.Generic.List<RingOrder>();
        foreach (RingOrder ring in GameSession.Home.Rings)
        {
            if (Inside(ring.Centre))
            {
                rings.Add(ring);
            }
        }

        foreach (RingOrder ring in rings)
        {
            GameSession.Home.RemoveRing(ring);
        }

        int posts = 0;
        for (int i = GameSession.Home.Posts.Count - 1; i >= 0; i--)
        {
            if (Inside(GameSession.Home.Posts[i]))
            {
                GameSession.Home.RemovePost(i);
                posts++;
            }
        }

        if ((selected.Ring != null && rings.Contains(selected.Ring)) || (selected.IsPost && posts > 0))
        {
            Deselect();
        }

        int marks = rings.FindAll(ring => ring.IsMark).Count;
        var said = new System.Collections.Generic.List<string>();
        if (rings.Count - marks > 0)
        {
            said.Add($"{rings.Count - marks} {(rings.Count - marks == 1 ? "ring" : "rings")}");
        }

        if (marks > 0)
        {
            said.Add($"{marks} {(marks == 1 ? "mark" : "marks")}");
        }

        if (posts > 0)
        {
            said.Add($"{posts} {(posts == 1 ? "post" : "posts")}");
        }

        // Saplings asked for in the box go too (PlantingOrders).
        int spots = PlantingOrders.RemoveInScreenBox(box, camera);
        if (spots > 0)
        {
            said.Add($"{spots} sapling {(spots == 1 ? "spot" : "spots")}");
        }

        GameMessages.Post(said.Count > 0 ? $"Cleared {string.Join(", ", said)}." : "Nothing to clear in the box.",
            said.Count > 0 ? MessageKind.Info : MessageKind.Warning);
        if (WhyNoClear() != null)
        {
            StopPlacing();
        }
    }

    // ----- The pad's context: RT (Docs/KeepersViewUX_2026-11-30.md step 8) -----

    private const float ContextHoldSeconds = 0.25f;
    private float contextDownAt = -1f;
    private bool contextWheel;

    // True when RT did something this frame (so nothing else reads the frame).
    private bool ReadContextPad()
    {
        InputAction context = GameInput.KeeperContext;
        if (context == null)
        {
            return false;
        }

        if (context.WasPressedThisFrame())
        {
            contextDownAt = Time.unscaledTime;
            return true;
        }

        if (contextDownAt < 0f)
        {
            return false;
        }

        if (context.IsPressed() && Time.unscaledTime - contextDownAt >= ContextHoldSeconds)
        {
            contextDownAt = -1f;
            OpenContextWheel();
            return true;
        }

        if (!context.IsPressed())
        {
            contextDownAt = -1f;
            // In Mark the tap marks at the reticle, as A does; else the default command on what the reticle holds.
            if (markPlacing)
            {
                LayMark();
            }
            else if (!ringPlacing && !postPlacing && !clearPlacing && !orderPlacing && !priorityPlacing)
            {
                ContextTap(hoveredTarget.IsSet ? hoveredTarget : selected);
            }

            return true;
        }

        return false;
    }

    // The radial: in Mark, what it takes; else the commands of what the reticle holds (or what is selected), a pick's own page turned
    // to when hovered a moment.
    private void OpenContextWheel()
    {
        if (player == null || !player.TryGetComponent(out CommandWheel wheel))
        {
            return;
        }

        var entries = new System.Collections.Generic.List<CommandWheel.Entry>();
        string title;
        if (markPlacing)
        {
            title = "Mark";
            foreach (MarkFilter filter in new[] { MarkFilter.Both, MarkFilter.Trees, MarkFilter.Rocks })
            {
                MarkFilter chosen = filter;
                entries.Add(new CommandWheel.Entry { Label = FilterWords(chosen), Select = () => SetMarkFilter(chosen), Dimmed = markFilter == chosen });
            }
        }
        else
        {
            KeeperTarget target = hoveredTarget.IsSet ? hoveredTarget : selected;
            if (!target.IsSet)
            {
                return;
            }

            if (!selected.Same(target))
            {
                Select(target);
            }

            title = KeeperHud.NameOf(target);
            foreach (KeeperAction action in KeeperActions.For(target, this))
            {
                entries.Add(WheelEntry(action, wheel));
            }
        }

        if (entries.Count == 0)
        {
            return;
        }

        contextWheel = true;
        OpenPaged(wheel, title, entries);
    }

    // A wheel holds eight: past that, seven and a "More" that turns to the rest (a workplace's whole set, a long list of people).
    private static void OpenPaged(CommandWheel wheel, string title, System.Collections.Generic.List<CommandWheel.Entry> entries)
    {
        const int most = 8;
        if (entries.Count <= most)
        {
            wheel.OpenEntries(title, entries);
            return;
        }

        var page = entries.GetRange(0, most - 1);
        var rest = entries.GetRange(most - 1, entries.Count - (most - 1));
        page.Add(new CommandWheel.Entry { Label = "More", Opens = () => OpenPaged(wheel, title, rest) });
        wheel.OpenEntries(title, page);
    }

    private CommandWheel.Entry WheelEntry(KeeperAction action, CommandWheel wheel)
    {
        KeeperAction given = action;
        if (given.Choices == null)
        {
            return new CommandWheel.Entry
            {
                Label = given.Word,
                Dimmed = given.Why != null,
                Select = () =>
                {
                    if (given.Why != null)
                    {
                        GameMessages.Post(given.Why, MessageKind.Warning);
                        return;
                    }

                    given.Run?.Invoke();
                },
            };
        }

        // A pick: its page of people or work opens when it is pointed at a moment (CommandWheel's Opens).
        return new CommandWheel.Entry
        {
            Label = given.Word,
            Dimmed = given.Why != null,
            Opens = given.Why != null ? null : (System.Action)(() =>
            {
                var picks = new System.Collections.Generic.List<CommandWheel.Entry>();
                foreach (KeeperChoice choice in given.Choices)
                {
                    KeeperChoice picked = choice;
                    picks.Add(new CommandWheel.Entry
                    {
                        Label = picked.Name,
                        Dimmed = picked.Why != null,
                        Select = () =>
                        {
                            if (picked.Why != null)
                            {
                                GameMessages.Post(picked.Why, MessageKind.Warning);
                                return;
                            }

                            picked.Run?.Invoke();
                        },
                    });
                }

                OpenPaged(wheel, given.Word.TrimEnd('…'), picks);
            }),
            Select = given.Why != null ? () => GameMessages.Post(given.Why, MessageKind.Warning) : (System.Action)null,
        };
    }

    // ----- The Mark tool's filter -----

    /// <summary>What the Mark tool takes now.</summary>
    public MarkFilter Filter => markFilter;

    /// <summary>Sets what the Mark tool takes (its hint's three choices; the pad's radial in Mark).</summary>
    public void SetMarkFilter(MarkFilter filter)
    {
        markFilter = filter;
        GameMessages.Post($"Marking {FilterWords(filter).ToLowerInvariant()}.", MessageKind.Info);
    }

    /// <summary>"Trees and rocks", "Only trees", "Only rocks".</summary>
    public static string FilterWords(MarkFilter filter) => filter == MarkFilter.Trees ? "Only trees" : filter == MarkFilter.Rocks ? "Only rocks" : "Trees and rocks";

    private RingKind? FilterKind => markFilter == MarkFilter.Trees ? RingKind.Fell : markFilter == MarkFilter.Rocks ? RingKind.Quarry : (RingKind?)null;

    private static Rect BoxOf(Vector2 a, Vector2 b) => Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

    // Every tree and rock a woodcutter or mason can take inside the box marked, up to the most of each kind; said once.
    private void MarkIn(Rect box)
    {
        Camera camera = Camera.main;
        if (camera == null || HavenVisit.IsVisiting)
        {
            return;
        }

        // The ground under the box looked at on a grid (at most 20 by 20), each point's nearest tree or rock taken once.
        float step = Mathf.Max(22f, Mathf.Max(box.width, box.height) / 20f);
        var seen = new System.Collections.Generic.HashSet<Vector3Int>();
        int trees = 0;
        int rocks = 0;
        int already = 0;
        bool full = false;
        for (float x = box.xMin; x <= box.xMax; x += step)
        {
            for (float y = box.yMin; y <= box.yMax; y += step)
            {
                // Both kinds at their most: nothing more can be marked, so the rest isn't looked at (the review of 2026-12-01).
                if (MarksOf(RingKind.Fell) >= MostMarks && MarksOf(RingKind.Quarry) >= MostMarks)
                {
                    full = true;
                    break;
                }

                if (!TryGround(camera.ScreenPointToRay(new Vector3(x, y, 0f)), out Vector3 ground)
                    || !RingWork.NearestTarget(ground, step * GroundPerPixel(camera, ground), FilterKind, out RingTarget target, out RingKind kind)
                    || !seen.Add(Vector3Int.RoundToInt(target.Foot * 2f)))
                {
                    continue;
                }

                Vector3 screen = camera.WorldToScreenPoint(target.Foot);
                if (screen.z <= 0f || !box.Contains(new Vector2(screen.x, screen.y)))
                {
                    continue;
                }

                // Marked or in a ring already: counted, never in the way of a neighbour.
                if (InRingOrMark(target.Foot, kind))
                {
                    already++;
                    continue;
                }

                if (MarksOf(kind) >= MostMarks)
                {
                    full = true;
                    continue;
                }

                string why = MarkAt(target.Foot, out RingOrder mark, out _);
                if (why != null || mark == null)
                {
                    continue;
                }

                trees += mark.Kind == RingKind.Fell ? 1 : 0;
                rocks += mark.Kind == RingKind.Quarry ? 1 : 0;
            }

            if (full && MarksOf(RingKind.Fell) >= MostMarks && MarksOf(RingKind.Quarry) >= MostMarks)
            {
                break;
            }
        }

        string most = $"At most {MostMarks} trees and {MostMarks} rocks are marked at once.";
        if (trees + rocks == 0)
        {
            GameMessages.Post(full ? most : already > 0 ? "Everything in the box is marked or in a ring already."
                : "No tree or rock a woodcutter or mason can take stands in the box.", MessageKind.Warning);
            return;
        }

        Raise(Settings.MarkedEvent);
        string what = trees > 0 && rocks > 0 ? $"{trees} {(trees == 1 ? "tree" : "trees")} and {rocks} {(rocks == 1 ? "rock" : "rocks")}"
            : trees > 0 ? $"{trees} {(trees == 1 ? "tree" : "trees")}" : $"{rocks} {(rocks == 1 ? "rock" : "rocks")}";
        GameMessages.Post($"Marked {what}: the woodcutters and masons take them, or anyone free." + (full ? " " + most : ""), MessageKind.Info);
    }

    // Whether that tree or rock stands in a ring or a mark of its kind already.
    private static bool InRingOrMark(Vector3 foot, RingKind kind)
    {
        foreach (RingOrder ring in GameSession.Here.Rings)
        {
            if (ring.Kind == kind && ring.Contains(foot))
            {
                return true;
            }
        }

        return false;
    }

    // Roughly how many metres of ground one pixel covers at that point (the box's grid reaches the ground between its points).
    private static float GroundPerPixel(Camera camera, Vector3 ground)
    {
        float distance = Vector3.Distance(camera.transform.position, ground);
        return 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, camera.pixelHeight);
    }

    // The marks standing inside the box taken away (Shift-drag).
    private void ClearMarksIn(Rect box)
    {
        Camera camera = Camera.main;
        if (camera == null || HavenVisit.IsVisiting)
        {
            return;
        }

        var gone = new System.Collections.Generic.List<RingOrder>();
        foreach (RingOrder ring in GameSession.Home.Rings)
        {
            Vector3 screen = camera.WorldToScreenPoint(ring.Centre);
            if (ring.IsMark && screen.z > 0f && box.Contains(new Vector2(screen.x, screen.y)))
            {
                gone.Add(ring);
            }
        }

        foreach (RingOrder ring in gone)
        {
            GameSession.Home.RemoveRing(ring);
        }

        // A cleared mark's card goes with it (the review of 2026-12-01).
        if (selected.Ring != null && gone.Contains(selected.Ring))
        {
            Deselect();
        }

        GameMessages.Post(gone.Count > 0 ? $"Cleared {gone.Count} {(gone.Count == 1 ? "mark" : "marks")}." : "No marks in the box.",
            gone.Count > 0 ? MessageKind.Info : MessageKind.Warning);
    }

    // The tree or rock nearest at marked (of only that kind, when given), as a click of the Mark tool does.
    private void LayMarkAt(Vector3 at, RingKind? only = null)
    {
        string why = MarkAt(at, out RingOrder mark, out _, only);
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        bool worker = false;
        foreach (ResidentRecord record in GameSession.Home.Residents)
        {
            worker |= RingWork.Works(record, mark.Kind, WorkerSettings.Current);
        }

        Raise(Settings.MarkedEvent);
        string what = mark.Kind == RingKind.Quarry ? "rock" : "tree";
        // Whoever is free takes it when the trade can't (ResidentLife.HelpAtRings; WorkPriorities_2026-11-30).
        GameMessages.Post(worker
            ? $"Marked the {what}: a {(mark.Kind == RingKind.Quarry ? "mason" : "woodcutter")} takes it, or anyone free while they are busy."
            : $"Marked the {what}: whoever is free takes it. To send someone now, pick them and give the order ({GameInput.KeyLabel(GameInput.KeeperOrder)}).",
            MessageKind.Info);
    }

    // The mark for the tree or rock nearest at (made and added, or the one already there); null, or why not. inRing: the ring it
    // already stands in, if it does (an order then sends someone to that ring).
    private static string MarkAt(Vector3 at, out RingOrder mark, out RingOrder inRing, RingKind? only = null)
    {
        mark = null;
        inRing = null;
        if (HavenVisit.IsVisiting)
        {
            return "Marks are made in your own Haven.";
        }

        if (!RingWork.NearestTarget(at, MarkReach, only, out RingTarget target, out RingKind kind))
        {
            return only == RingKind.Fell ? "No tree a woodcutter can take stands there (or someone is at it already)."
                : only == RingKind.Quarry ? "No rock a mason can break stands there (or someone is at it already)."
                : "No tree or rock a woodcutter or mason can take stands there (or someone is at it already).";
        }

        foreach (RingOrder ring in GameSession.Home.Rings)
        {
            if (ring.Kind == kind && ring.Contains(target.Foot))
            {
                inRing = ring;
                return ring.IsMark ? "That one is marked already." : "That one stands in a ring already.";
            }
        }

        if (MarksOf(kind) >= MostMarks)
        {
            return $"At most {MostMarks} {(kind == RingKind.Quarry ? "rocks" : "trees")} marked at once.";
        }

        mark = RingWork.MarkFor(target, kind);
        GameSession.Home.AddRing(mark);
        return null;
    }

    // ----- Orders for the person picked (ResidentLife.OrderToTake, OrderToBuild; a job through ResidentNpc.GiveJob) -----

    /// <summary>Why the picked person can't be given an order now, or null.</summary>
    public string WhyNoOrder()
    {
        if (HavenVisit.IsVisiting)
        {
            return "Orders are given in your own Haven.";
        }

        if (IsLookOnly)
        {
            return "You can only look for now.";
        }

        ResidentNpc person = PickedPerson;
        if (person == null || person.Resident == null)
        {
            return "Pick someone first: click them, or choose them in the people column.";
        }

        return person.TryGetComponent(out ResidentLife _) ? null : $"{person.Resident.DisplayName} can't be sent anywhere now.";
    }

    /// <summary>Starts an order for the picked person: the next click is what it is for. Pressed again, it stops.</summary>
    public void BeginOrder()
    {
        if (!open)
        {
            return;
        }

        if (orderPlacing)
        {
            StopPlacing();
            return;
        }

        string why = WhyNoOrder();
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        orderPlacing = true;
        orderFor = PickedPerson;
        string name = orderFor.Resident.DisplayName;
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"Send {name}: {GameInput.KeyLabel(GameInput.KeeperSelect)} on a tree or rock (they take it), a scaffold (they raise it) or a workplace " +
              $"(they take its work). {GameInput.KeyLabel(GameInput.Back)} stops."
            : $"Send {name}: click a tree or rock (they take it), a scaffold (they raise it) or a workplace (they take its work). " +
              $"Hold {GameInput.KeyLabel(GameInput.KeeperQueue)} to give several, one after another. Right-click stops.");
    }

    private void GiveOrder(Component target)
    {
        ResidentNpc person = orderFor;
        StopPlacing();
        if (person == null || person.Resident == null || !person.TryGetComponent(out ResidentLife life) || player == null)
        {
            return;
        }

        // Held Shift (Keeper/Queue): the order waits behind theirs, and the next click gives another (the user, 2026-11-30); a click
        // that gives nothing doesn't end it either.
        bool queued = GameInput.KeeperQueue != null && GameInput.KeeperQueue.IsPressed();
        GiveOrder(target, person, life, queued);
        if (queued)
        {
            KeepOrdering(person);
        }
    }

    private void GiveOrder(Component target, ResidentNpc person, ResidentLife life, bool queued) => GiveOrder(target, person, life, queued, null);

    // The same, at a known ground point (a tree or rock selected or right-clicked) instead of the pointer's.
    private void GiveOrder(Component target, ResidentNpc person, ResidentLife life, bool queued, Vector3? ground)
    {
        string name = person.Resident.DisplayName;
        bool waits = queued && life.HasOrder;
        if (waits && life.OrdersWaiting >= ResidentLife.MostOrders)
        {
            GameMessages.Post($"{name} has {ResidentLife.MostOrders} orders waiting already.", MessageKind.Warning);
            return;
        }

        if (target is BuildingObject building && building.Definition != null)
        {
            string place = building.Definition.DisplayName;
            if (building.TryGetComponent(out Construction site) && (site.IsPlan || site.IsBuilding || site.IsRepairing))
            {
                if (!site.Paid)
                {
                    GameMessages.Post($"The {place} is a plan: nobody can raise it before the chests hold its materials.", MessageKind.Warning);
                    return;
                }

                // An ordered repair is hammered as a scaffold is (Construction.AddWork mends it).
                string verb = site.IsRepairing ? "repair" : "raise";
                life.OrderToBuild(site, queued);
                Raise(Settings.OrderedEvent);
                GameMessages.Post(waits ? $"{name} {verb}s the {place} after that ({life.OrdersWaiting} waiting)." : $"{name} goes to {verb} the {place}.",
                    MessageKind.Info);
                return;
            }

            JobDefinition job = null;
            foreach (JobDefinition offered in GameSession.Home.JobsOpenTo(person.Resident))
            {
                job = job == null && offered != null && offered.Workplace == building.Definition ? offered : job;
            }

            if (job == null)
            {
                GameMessages.Post($"There is no work at the {place} for {name}.", MessageKind.Warning);
                return;
            }

            if (person.Job == job)
            {
                GameMessages.Post($"{name} works at the {place} already.");
                return;
            }

            ResidentNpc.GiveJob(person.Resident, job, player.gameObject);
            life.Refresh();
            Raise(Settings.OrderedEvent);
            GameMessages.Post($"{name} is the {job.DisplayName} now, at the {place}.", MessageKind.Info);
            return;
        }

        if (target != null)
        {
            GameMessages.Post("Click a tree or rock, a scaffold or a workplace.", MessageKind.Warning);
            return;
        }

        Vector3 at;
        if (ground.HasValue)
        {
            at = ground.Value;
        }
        else if (!RingSpot(out at))
        {
            return;
        }

        string why = MarkAt(at, out RingOrder mark, out RingOrder inRing);
        mark ??= inRing;
        if (mark == null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        life.OrderToTake(mark, queued);
        Raise(Settings.OrderedEvent);
        string what = mark.Kind == RingKind.Quarry ? "rock" : "tree";
        GameMessages.Post(waits
            ? (mark.IsMark ? $"{name} takes the {what} after that" : $"{name} takes a {what} from that ring after that") + $" ({life.OrdersWaiting} waiting)."
            : mark.IsMark ? $"{name} goes to take the {what}." : $"{name} goes to take a {what} from the ring it stands in.", MessageKind.Info);
    }

    // Shift held: still giving orders to the same person, the next click another one, until Shift is let go (Update): a plain click
    // after queuing would otherwise start their orders afresh and lose the queue (the review of 2026-11-30).
    private bool orderKeptByQueue;

    private void KeepOrdering(ResidentNpc person)
    {
        orderPlacing = true;
        orderFor = person;
        orderKeptByQueue = true;
    }

    // ----- Buildings: moved or taken down from above (BuildPlacer) -----

    /// <summary>Sends the nearest free hand to water <paramref name="building"/>'s field, or to carry what waits at it to the chests.</summary>
    public void SendOnErrand(BuildingObject building, bool water)
    {
        if (building == null || !building.TryGetComponent(out CraftingStation station))
        {
            return;
        }

        // A friend's Haven: errands are theirs to send (not "everyone is busy": review 2026-12-01).
        if (HavenVisit.IsVisiting)
        {
            GameMessages.Post("Your friend's Haven is theirs to run.", MessageKind.Warning);
            return;
        }

        ResidentLife life = ResidentLife.ForAnErrand(building.transform.position);
        if (life == null)
        {
            GameMessages.Post("Everyone is busy, asleep or away just now.", MessageKind.Warning);
            return;
        }

        bool sent = water ? life.WaterNow(station) : life.BringIn(station);
        string name = life.TryGetComponent(out ResidentNpc npc) && npc.Resident != null ? npc.Resident.DisplayName : "Someone";
        GameMessages.Post(!sent ? (water ? "No water within reach of it." : "Nothing to carry, or no chest within reach.")
            : water ? $"{name} goes for water for it." : $"{name} goes to carry it to the chests.", sent ? MessageKind.Info : MessageKind.Warning);
        if (sent)
        {
            Raise(Settings.OrderedEvent);
        }
    }

    /// <summary>Starts placing another of <paramref name="building"/>'s kind (the card's Build another; ONI's and RimWorld's copy), held to
    /// what the build menu offers (BuildPlacer.Place).</summary>
    public void BuildAnother(BuildingObject building)
    {
        if (!open || player == null || building == null || building.Definition == null || !player.TryGetComponent(out BuildPlacer placer))
        {
            return;
        }

        StopPlacing();
        Deselect();
        placer.Place(building.Definition);
    }

    /// <summary>Moves the picked building; with none picked, the next building clicked.</summary>
    public void MoveBuilding()
    {
        if (!open || player == null || !player.TryGetComponent(out BuildPlacer placer))
        {
            return;
        }

        StopPlacing();
        BuildingObject building = PickedBuilding;
        if (building != null)
        {
            if (placer.BeginMove(building))
            {
                Deselect();
            }
        }
        else
        {
            placer.PickBuilding(false);
        }
    }

    /// <summary>Takes the picked building down (asked first, everything it cost coming back); with none picked, the next one clicked.</summary>
    public void TakeDownBuilding()
    {
        if (!open || player == null || !player.TryGetComponent(out BuildPlacer placer))
        {
            return;
        }

        StopPlacing();
        BuildingObject building = PickedBuilding;
        if (building != null)
        {
            placer.TakeDown(building);
        }
        else
        {
            placer.PickToDemolish();
        }
    }

    /// <summary>Why buildings can't be moved or taken down now, or null.</summary>
    public static string WhyNoBuildingChange() =>
        HavenVisit.IsVisiting && !HavenVisit.MayBuild ? "Your friend's buildings are theirs to change."
        : WardBreachDirector.UnderWay ? "Not while the ward is breached." : null;

    /// <summary>The build menu, as at home on foot (placing works from the view).</summary>
    public void OpenBuildMenu()
    {
        if (!open || player == null)
        {
            return;
        }

        StopPlacing();
        if (player.TryGetComponent(out BuildPlacer placer))
        {
            placer.ToggleMenu();
        }
    }

    // An axis pressed this frame (a d-pad or bumper), as -1 or 1.
    private static bool Pressed(UnityEngine.InputSystem.InputAction action, out int sign)
    {
        sign = 0;
        if (action == null || !action.WasPressedThisFrame())
        {
            return false;
        }

        float value = action.ReadValue<float>();
        sign = value > 0f ? 1 : value < 0f ? -1 : 0;
        return sign != 0;
    }

    // The ground point under the pointer when the middle button went down stays under it as the mouse moves.
    private void Drag(bool blocked)
    {
        bool held = !blocked && GameInput.KeeperDrag != null && GameInput.KeeperDrag.IsPressed();
        if (!held || !TryPointer(out Ray ray) || !TryGround(ray, out Vector3 under))
        {
            dragging = false;
            return;
        }

        if (!dragging)
        {
            dragging = true;
            dragAnchor = under;
            following = null;
            return;
        }

        Vector3 moved = dragAnchor - under;
        moved.y = 0f;
        rig.Target += moved;
        // At once, not smoothed: a drag that lags the hand slides.
        focus += moved;
    }

    // ----- Rings for the woodcutters (RingWork) -----

    /// <summary>Starts drawing a ring for the woodcutters to fell, or says why not (no woodcutter, too many rings, a friend's Haven).</summary>
    public void BeginRing() => BeginRing(RingKind.Fell);

    /// <summary>Starts drawing a ring of <paramref name="kind"/> (trees for the woodcutters, stone for the masons), or says why not.</summary>
    public void BeginRing(RingKind kind)
    {
        if (!open)
        {
            return;
        }

        string why = WhyNoRing(kind);
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        ringPlacing = true;
        ringKind = kind;
        ringRadius = WorkerSettings.Current.RingRadius;
        string what = kind == RingKind.Quarry ? "the masons should break stone" : "the woodcutters should fell";
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} lays the ring where {what}; zooming makes it larger or smaller. Hold " +
              $"{GameInput.KeyLabel(GameInput.KeeperBox)} and pan for a box instead. {GameInput.KeyLabel(GameInput.Back)} stops."
            : $"Click where {what}, or drag a box over the ground; the wheel makes the round ring larger or smaller. Shift-drag clears rings in a box. Right-click to stop.");
    }

    /// <summary>Takes every ring away (the woodcutters go back to their own work).</summary>
    public void ClearRings()
    {
        if (HavenVisit.IsVisiting)
        {
            return;
        }

        var all = new System.Collections.Generic.List<RingOrder>(GameSession.Home.Rings);
        foreach (RingOrder ring in all)
        {
            GameSession.Home.RemoveRing(ring);
        }
    }

    /// <summary>Why no felling ring can be drawn now, or null.</summary>
    public static string WhyNoRing() => WhyNoRing(RingKind.Fell);

    /// <summary>Why no ring of <paramref name="kind"/> can be drawn now, or null.</summary>
    public static string WhyNoRing(RingKind kind)
    {
        if (HavenVisit.IsVisiting)
        {
            return "Rings are drawn in your own Haven.";
        }

        bool worker = false;
        foreach (ResidentRecord record in GameSession.Home.Residents)
        {
            worker |= RingWork.Works(record, kind, WorkerSettings.Current);
        }

        if (!worker)
        {
            return kind == RingKind.Quarry
                ? "Nobody here breaks stone yet: a mason's work."
                : "Nobody here fells trees yet: a woodcutter's work at the Woodcutter's Lodge.";
        }

        return RingsOf(kind) >= WorkerSettings.Current.MostRings ? $"At most {WorkerSettings.Current.MostRings} rings of a kind at once." : null;
    }

    /// <summary>How many rings of <paramref name="kind"/> stand in the Haven one is in (not marks: MarksOf).</summary>
    public static int RingsOf(RingKind kind)
    {
        int count = 0;
        foreach (RingOrder ring in GameSession.Here.Rings)
        {
            count += ring.Kind == kind && !ring.IsMark ? 1 : 0;
        }

        return count;
    }

    private bool RingSpot(out Vector3 at)
    {
        at = default;
        return TryPointer(out Ray ray) && TryGround(ray, out at);
    }

    // A click with a ring tool: the square under the pointer, as its preview shows (the user, 2026-12-01: a circle that turned into a
    // square on dragging was "inconsistent and weird"; a square to begin with). The wheel still sizes it.
    private void LayRing(Vector3 at)
    {
        ringPlacing = false;
        TryLay(SquareAt(at));
    }

    // The square a ring tool lays at a spot: as wide as the ring was, square to the view.
    private RingOrder SquareAt(Vector3 at) => RingOrder.Box(Ground(at), ringRadius, ringRadius, yawNow, ringKind);

    // A ring (round, or a box drawn by dragging) laid if it can be.
    private void TryLay(RingOrder ring)
    {
        // Rings of a kind never share ground: a tree or rock in two would be worked twice over while away. Marks it covers are taken
        // into it (no longer counted on their own).
        var absorbed = new System.Collections.Generic.List<RingOrder>();
        foreach (RingOrder other in GameSession.Home.Rings)
        {
            if (other.Kind == ring.Kind && other.IsMark)
            {
                // A mark stands on its tree or rock: inside the ring, the ring takes it; outside, it keeps its own.
                if (ring.Contains(other.Centre))
                {
                    absorbed.Add(other);
                }

                continue;
            }

            if (other.Kind == ring.Kind && other.Overlaps(ring))
            {

                GameMessages.Post(ring.IsBox ? "That box would cross a ring of its kind: draw it beside it, or clear the ring first."
                    : "That ring would cross another of its kind: draw it beside it, or clear the rings first.", MessageKind.Warning);
                return;
            }
        }

        int found = RingWork.Standing(ring);
        // An outcrop broken to the ground still makes a quarry: it grows back.
        if (found == 0 && !(ring.Kind == RingKind.Quarry && RingWork.Regrows(ring)))
        {
            GameMessages.Post(ring.Kind == RingKind.Quarry
                ? $"No rock a mason can break stands in that {(ring.IsBox ? "box" : "ring")} (boulders and stone, a Tier {Tiers.ToRoman(WorkerSettings.Current.QuarryPickTier)} pickaxe's)."
                : $"No grown trees stand in that {(ring.IsBox ? "box" : "ring")}.", MessageKind.Warning);
            return;
        }

        foreach (RingOrder mark in absorbed)
        {
            GameSession.Home.RemoveRing(mark);
        }

        ring.StandingSeen = found;
        GameSession.Home.AddRing(ring);
        Raise(Settings.MarkedEvent);
        GameMessages.Post(ring.Kind == RingKind.Quarry
            ? $"A quarry ring of {found} rock{(found == 1 ? "" : "s")} for the masons: in working hours, when their bench has nothing to work on, " +
              (RingWork.Regrows(ring) ? "they break it and take the stone to the chests, and come back as the stone grows back." : "they break it and take the stone to the chests.")
            : $"A ring of {found} tree{(found == 1 ? "" : "s")} for the woodcutters: in working hours, when their bench has nothing " +
              "to work on, they fell it, take the logs to the chests and plant saplings where there is room.", MessageKind.Info);
    }

    private void DrawRings(bool hidden)
    {
        if (ringLines == null)
        {
            ringLines = new KeeperRings(transform);
            postLines = new KeeperRings(transform, UIStyle.Current.Danger, "Keeper's View Posts");
            laneLines = new KeeperRings(transform, UIStyle.Current.Warning, "Keeper's View Lanes");
            plantLines = new KeeperRings(transform, UIStyle.Current.Good, "Keeper's View Saplings");
        }

        Vector3 ghost = default;
        bool ghostShown = (ringPlacing || postPlacing || plantPlacing) && !hidden && RingSpot(out ghost);
        // While a box is dragged its ground box is the ghost; before that, the square a click would lay stays under the pointer.
        RingOrder shown = ringBoxGhost;
        if (shown == null && ghostShown && ringPlacing && !boxing)
        {
            shown = SquareAt(ghost);
        }

        ringLines.Show(GameSession.Here.Rings, ghost, 0f, ringKind, hidden ? null : shown);
        postLines.ShowPoints(GameSession.Here.Posts, PostMarkRadius, ghost, ghostShown && postPlacing);
        PlantingOrders.Spots(plantSpots);
        plantLines.ShowPoints(hidden ? null : plantSpots, PlantMarkRadius, ghost, ghostShown && plantPlacing && !boxing);
        // A ward breach coming or under way: the roads its creatures will take (WardBreachDirector's lanes), so posts can be set on them.
        laneRoads.Clear();
        WardBreachDirector breach = WardBreachDirector.Current;
        if (breach != null && (breach.IsPending || breach.IsActive))
        {
            foreach (BreachLane lane in breach.Lanes)
            {
                laneRoads.Add(lane.Road);
            }
        }

        // A corruption night foretold: the way it will come, from its side to the portal (the user's pick of 2026-12-01).
        // One's own night only (a guest's foretold night isn't the host's Haven's).
        if (CorruptionNights.IsForetold && Place.InOwnHaven)
        {
            Vector3 portal = HomePortal.Current.transform.position;
            Vector3 from = portal + CorruptionNights.DirectionOf(CorruptionNights.ForetoldBearing) * CorruptionSettings.Current.Distance.x;
            for (int i = 0; i < nightLane.Length; i++)
            {
                // On the ground at every point, over hills and dips.
                nightLane[i] = Ground(Vector3.Lerp(from, portal, i / (nightLane.Length - 1f) * 0.85f));
            }

            laneRoads.Add(nightLane);
        }

        laneLines.ShowRoads(laneRoads);
        overlay ??= new KeeperOverlay(transform);
        overlay.Draw(hidden);

        // Five times a second is enough for people on foot; a whole Haven of orders costs nothing between.
        orderLines ??= new KeeperRings(transform, UIStyle.Current.Info, "Keeper's View Orders");
        if (Time.unscaledTime >= ordersDrawnAt)
        {
            ordersDrawnAt = Time.unscaledTime + 0.2f;
            OrderRoads();
            orderLines.ShowRoads(orderRoads);
        }
    }

    // The orders' lines, cut into short steps so each one follows the ground (KeeperRings lays every point on it).
    private void OrderRoads()
    {
        orderRoads.Clear();
        foreach (ResidentLife life in ResidentLife.All)
        {
            if (life == null)
            {
                continue;
            }

            life.OrderPath(orderPath);
            if (orderPath.Count < 2)
            {
                continue;
            }

            orderPoints.Clear();
            orderPoints.Add(orderPath[0]);
            for (int i = 1; i < orderPath.Count && orderPoints.Count < OrderLineMostPoints; i++)
            {
                Vector3 from = orderPath[i - 1];
                Vector3 to = orderPath[i];
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, to) / OrderLineStep), 1, OrderLineMostPoints);
                for (int s = 1; s <= steps && orderPoints.Count < OrderLineMostPoints; s++)
                {
                    orderPoints.Add(Vector3.Lerp(from, to, s / (float)steps));
                }
            }

            orderRoads.Add(orderPoints.ToArray());
        }
    }

    // ----- Guard posts (GuardPosts) -----

    /// <summary>Starts setting a guard post, or says why not (nobody keeps guard, as many posts as the defences hold, a friend's Haven).</summary>
    public void BeginPost()
    {
        if (!open)
        {
            return;
        }

        string why = WhyNoPost();
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        postPlacing = true;
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} sets where a guard stands when the ward breaks or a corruption night comes. " +
              $"{GameInput.KeyLabel(GameInput.Back)} stops."
            : "Click where a guard should stand when the ward breaks or a corruption night comes. Right-click to stop.");
    }

    /// <summary>Takes every post away (the guards stand where they did before).</summary>
    public void ClearPosts()
    {
        if (!HavenVisit.IsVisiting)
        {
            GameSession.Home.ClearPosts();
        }
    }

    /// <summary>The horn (HavenHorn): sounds it, or stands everyone down while it holds.</summary>
    public void SoundHorn()
    {
        if (HavenHorn.IsSounding)
        {
            HavenHorn.StandDown();
        }
        else
        {
            HavenHorn.Sound();
        }
    }

    /// <summary>Why no post can be set now, or null.</summary>
    public static string WhyNoPost() => GuardPosts.WhyNoPost(GameSession.Here, DefenceSettings.Current, HavenVisit.IsVisiting);

    private void LayPost(Vector3 at)
    {
        postPlacing = false;
        if (HomePortal.Current == null || !HomePortal.Current.InBuildLand(at))
        {
            GameMessages.Post("Posts go inside the Haven's lands.", MessageKind.Warning);
            return;
        }

        // On ground a guard can walk to, out of deep water (the nearest within a couple of metres).
        if (!UnityEngine.AI.NavMesh.SamplePosition(at, out UnityEngine.AI.NavMeshHit ground, 2f, DeepWater.MaskFor(UnityEngine.AI.NavMesh.AllAreas, false)))
        {
            GameMessages.Post("A guard can't stand there.", MessageKind.Warning);
            return;
        }

        GameSession.Home.AddPost(ground.position);
        int posts = GameSession.Home.Posts.Count;
        string guard = GuardPosts.GuardFor(GameSession.Home, posts - 1);
        GameMessages.Post($"Guard post {posts} set: when the ward breaks, {guard ?? $"the {Ordinal(posts)} guard"} stands here; on a corruption " +
            "night, the posts on its side are kept.", MessageKind.Info);
    }

    private static string Ordinal(int n) => n switch { 1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", _ => $"{n}th" };

    // ----- The view's own look (KeeperViewSettings › Look): eased in as it opens, out as it closes -----

    private UnityEngine.Rendering.Volume mood;

    private void Mood()
    {
        UnityEngine.Rendering.VolumeProfile look = Settings.Look;
        float wanted = open ? 1f : 0f;
        if (mood == null)
        {
            if (wanted <= 0f || look == null)
            {
                return;
            }

            var holder = new GameObject("Keeper Look");
            holder.transform.SetParent(transform, false);
            mood = holder.AddComponent<UnityEngine.Rendering.Volume>();
            mood.isGlobal = true;
            // Under a breach's look (50): a fight's mood wins.
            mood.priority = 40f;
            mood.sharedProfile = look;
            mood.weight = 0f;
        }

        mood.weight = Mathf.MoveTowards(mood.weight, wanted, Time.unscaledDeltaTime / Mathf.Max(0.05f, Settings.LookFadeSeconds));
        mood.enabled = mood.weight > 0.001f;
    }

    // ----- Targets, selection and context commands (Docs/KeepersViewUX_2026-11-30.md, steps 1-4: the user, 2026-11-30, "Hovering over
    // an object should display a small window that says what it is. Clicking a command button ... will prompt a harvest command on a
    // resource node or other relatable command to that object") -----

    private KeeperTarget hoveredTarget;
    private KeeperTarget selected;
    private float nextTargetLook;
    private float lastClickAt = -1f;
    private float rightDownAt = -1f;
    private Vector2 rightDownAtScreen;
    private const float DoubleClickSeconds = 0.4f;
    private const float ContextTapSeconds = 0.25f;
    private const float ContextTapPixels = 8f;

    /// <summary>What the pointer is on: a thing, a tree or rock, a ring or mark.</summary>
    public KeeperTarget HoveredTarget => open ? hoveredTarget : KeeperTarget.None;

    /// <summary>What is selected (its card shown with its commands), or none.</summary>
    public KeeperTarget Selected => open ? selected : KeeperTarget.None;

    /// <summary>The player whose view this is (their materials pay for orders), or null.</summary>
    public Player Player => player;

    // A tree or rock near the ground point (as a mark takes it), else the ring or mark the point lies in.
    private static KeeperTarget TargetAt(Vector3 at)
    {
        // A guard post's mark first: it stands on open ground, nothing else is clicked there.
        System.Collections.Generic.IReadOnlyList<Vector3> posts = GameSession.Here.Posts;
        for (int i = 0; i < posts.Count; i++)
        {
            Vector3 apart = posts[i] - at;
            apart.y = 0f;
            if (apart.sqrMagnitude <= PostMarkRadius * PostMarkRadius)
            {
                return KeeperTarget.OfPost(i, posts[i]);
            }
        }

        RingOrder ring = RingAt(at);
        if (RingWork.NearestTarget(at, MarkReach, out RingTarget node, out RingKind kind))
        {
            RingOrder holds = null;
            foreach (RingOrder one in GameSession.Here.Rings)
            {
                if (one.Kind == kind && one.Contains(node.Foot) && (holds == null || one.IsMark))
                {
                    holds = one;
                }
            }

            return KeeperTarget.OfNode(node, kind, holds);
        }

        // A marked tree or rock already claimed (NearestTarget leaves those out): the mark itself.
        return ring != null ? KeeperTarget.OfRing(ring) : KeeperTarget.None;
    }

    /// <summary>Selects <paramref name="target"/>: outlined, its card with its commands shown (none: deselects).</summary>
    public void Select(KeeperTarget target)
    {
        // A pick's portraits belong to what was selected: another target puts them away (they would act on the old one).
        if (!selected.Same(target))
        {
            if (hud != null)
            {
                hud.CloseChoices();
            }
        }

        selected = target;
        picker.Picked = target.Thing;
        if (target.Thing is ResidentNpc)
        {
            Raise(Settings.PickedEvent);
        }
    }

    /// <summary>Opens what <paramref name="target"/> is about: a person's page, a station's window, the portal's, a building's upgrades.</summary>
    public void OpenTarget(KeeperTarget target)
    {
        if (target.IsThing)
        {
            Pick(target.Thing);
        }
    }

    /// <summary>Marks a tree or rock for the woodcutters or masons (as the Mark tool does).</summary>
    public void MarkNode(KeeperTarget target)
    {
        if (target.IsNode)
        {
            LayMarkAt(target.At, target.NodeKind);
        }
    }

    /// <summary>Takes a ring or mark away; its workers go back to their own work.</summary>
    public void RemoveRing(RingOrder ring)
    {
        if (ring == null || HavenVisit.IsVisiting)
        {
            return;
        }

        GameSession.Home.RemoveRing(ring);
        if (selected.Ring == ring)
        {
            Deselect();
        }

        GameMessages.Post(ring.IsMark ? "The mark is off." : (ring.Kind == RingKind.Quarry ? "The quarry ring is gone." : "The felling ring is gone."));
    }

    /// <summary>Lays a ring of <paramref name="kind"/> round <paramref name="at"/>, of the usual size.</summary>
    public void RingHere(RingKind kind, Vector3 at)
    {
        if (WhyNoRing(kind) is string why)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        ringKind = kind;
        ringRadius = WorkerSettings.Current.RingRadius;
        LayRing(at);
    }

    /// <summary>Walks a workplace's, scaffold's or ring's priority on: Normal, High, Now, Low.</summary>
    public void CyclePriority(KeeperTarget target) => SetPriority(target.Thing, target.IsRing ? target.Ring : null);

    /// <summary>Sends the picked person to <paramref name="target"/>: a tree or rock to take, a scaffold or repair, a workplace's work.</summary>
    public void SendPickedTo(KeeperTarget target)
    {
        ResidentNpc person = PickedPerson;
        if (person == null || !person.TryGetComponent(out ResidentLife life) || WhyNoOrder() != null)
        {
            return;
        }

        bool queued = GameInput.KeeperQueue != null && GameInput.KeeperQueue.IsPressed();
        GiveOrder(target.Thing, person, life, queued, target.IsThing ? (Vector3?)null : target.At);
    }

    /// <summary>Orders a repair of a hurt building, paid from the chests (Construction.TryOrderRepair).</summary>
    public void RepairTarget(KeeperTarget target)
    {
        if (player != null && target.Thing != null && target.Thing.TryGetComponent(out Construction construction))
        {
            construction.TryOrderRepair(player.gameObject);
        }
    }

    /// <summary>Every repair waiting, ordered (BuildingRepairs.OrderAll).</summary>
    public void RepairAll()
    {
        if (player != null)
        {
            BuildingRepairs.OrderAll(player.gameObject);
        }
    }

    /// <summary>What the next tier of a building costs and brings, offered (ConstructionUpgradeOffer).</summary>
    public void UpgradeTarget(KeeperTarget target)
    {
        if (player != null && target.Thing is BuildingObject building)
        {
            ConstructionUpgradeOffer.Show(building, player.gameObject);
        }
    }

    /// <summary>Lets go of the selection (Esc, a click on empty ground).</summary>
    public void Deselect()
    {
        if (hud != null)
        {
            hud.CloseChoices();
        }
        selected = KeeperTarget.None;
        picker.Picked = null;
    }

    // A left click (no tool): the thing under it selected, its card up; the same one again quickly opens it, as a click did before.
    private void ClickSelect(KeeperTarget target)
    {
        bool again = target.IsSet && selected.Same(target) && Time.unscaledTime - lastClickAt <= DoubleClickSeconds;
        lastClickAt = Time.unscaledTime;
        if (again)
        {
            OpenTarget(target);
            return;
        }

        if (!target.IsSet)
        {
            Deselect();
            return;
        }

        Select(target);
    }

    // A tap of the right button on a target (a hold still turns the view): with a person selected, an order for them; else the target's
    // default command (KeeperActions.Default).
    private void ContextTap(KeeperTarget target)
    {
        // Bare ground: plant a sapling there, or send one's own feet there (GroundChoices).
        if (!target.IsSet)
        {
            GroundChoices();
            return;
        }

        ResidentNpc person = PickedPerson;
        if (person != null && !(target.Thing is ResidentNpc) && WhyNoOrder() == null)
        {
            SendPickedTo(target);
            return;
        }

        KeeperAction action = KeeperActions.Default(target, this);
        if (action == null)
        {
            return;
        }

        if (action.Why != null)
        {
            GameMessages.Post(action.Why, MessageKind.Warning);
            return;
        }

        action.Run?.Invoke();
        if (hud != null)
        {
            hud.RefreshCommands();
        }
    }

    // The right button: when it went down (and where), so a quick tap that hardly moved is a command, a hold a turn of the view.
    private void ReadContextTap(bool overUI)
    {
        if (GameInput.CameraOrbit == null)
        {
            return;
        }

        if (GameInput.CameraOrbit.WasPressedThisFrame() && !overUI)
        {
            rightDownAt = Time.unscaledTime;
            rightDownAtScreen = GameInput.PointerPosition;
        }
        else if (GameInput.CameraOrbit.WasReleasedThisFrame() && rightDownAt >= 0f)
        {
            bool tap = Time.unscaledTime - rightDownAt <= ContextTapSeconds && (GameInput.PointerPosition - rightDownAtScreen).magnitude <= ContextTapPixels;
            rightDownAt = -1f;
            if (tap && !overUI)
            {
                ContextTap(hoveredTarget);
            }
        }
    }

    // ----- Picking -----

    // Blocked (a window, a placement): nothing is pointed at and the selection card is put away. Over the view's own panels only the
    // world under them isn't pointed at: the selection card stays (hiding it there made it blink, the pointer then off the panel).
    private void Point(bool blocked, bool overPanel)
    {
        Camera camera = Camera.main;
        bool pad = InputDevices.UsingGamepad;
        bool noHover = blocked || overPanel;
        if (noHover || camera == null)
        {
            picker.ClearHover();
        }
        else if (pad)
        {
            Ray middle = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            picker.Pick(middle, Settings.PickRange, focus, Settings.PadSnapRadius);
        }
        else if (TryPointer(out Ray ray))
        {
            picker.Pick(ray, Settings.PickRange, null, 0f);
        }

        picker.ShowOutlines(outlineMaterial, maskMaterial);
        // What it is on: the thing hit, else a tree, rock, ring or mark at the ground point (looked up ten times a second).
        if (noHover)
        {
            hoveredTarget = KeeperTarget.None;
        }
        else if (picker.Hovered != null)
        {
            hoveredTarget = KeeperTarget.OfThing(picker.Hovered);
        }
        else if (Time.unscaledTime >= nextTargetLook)
        {
            nextTargetLook = Time.unscaledTime + 0.1f;
            hoveredTarget = RingSpot(out Vector3 ground) ? TargetAt(ground) : KeeperTarget.None;
        }

        // A selection whose thing went (felled, taken down, gone home): let go.
        if (selected.IsThing ? selected.Thing == null || (selected.Thing is ILootSource loot && loot.IsGone)
            : selected.IsNode ? !selected.Node.Stands && selected.Ring == null
            : selected.IsPost ? selected.PostIndex >= GameSession.Here.Posts.Count
            : selected.IsRing && !Contains(GameSession.Here.Rings, selected.Ring))
        {
            Deselect();
        }

        Vector2 screen = pad && camera != null ? (Vector2)camera.ViewportToScreenPoint(new Vector3(0.5f, 0.5f, 0f)) : GameInput.PointerPosition;
        if (hud != null)
        {
            hud.Point(hoveredTarget, screen, pad && !noHover);
            hud.ShowSelection(selected, camera, !blocked);
            hud.ShowMarks(camera, !blocked);
        }
    }

    private static bool Contains(System.Collections.Generic.IReadOnlyList<RingOrder> rings, RingOrder ring)
    {
        foreach (RingOrder one in rings)
        {
            if (one == ring)
            {
                return true;
            }
        }

        return false;
    }

    // A person: their page. A station: its window, to queue and watch. A scaffold: how far it has come. Any other building: its
    // upgrades and fittings.
    private void Pick(Component thing)
    {
        picker.Picked = thing;
        if (thing == null || player == null)
        {
            return;
        }

        // The portal: raids, the ward and its tier, planned from here.
        if (thing is HomePortal portal)
        {
            portal.OpenFromAfar(player.gameObject);
            return;
        }

        if (thing is ResidentNpc person)
        {
            Raise(Settings.PickedEvent);
            if (person.Resident != null)
            {
                ResidentWindow.Show(person.Resident);
            }

            return;
        }

        if (thing is BuildingObject building)
        {
            if (building.TryGetComponent(out Construction construction) && construction.IsPlan)
            {
                GameMessages.Post($"The {KeeperHud.NameOf(building)} is a plan: the builders start once the chests hold its materials.");
                return;
            }

            if (construction != null && construction.IsBuilding)
            {
                GameMessages.Post($"The {KeeperHud.NameOf(building)}: {Mathf.RoundToInt(construction.Share * 100f)}% built. " +
                    "Hammer it yourself, or the builders will see to it.");
                return;
            }

            if (building.TryGetComponent(out CraftingStation station) && station.Usable && station.OpenFromAfar(player.gameObject))
            {
                return;
            }

            BuildingUpgradeWindow.Show(building, player.gameObject);
        }
    }

    // ----- The window keys, kept while the controls are held: the input handler is off, so they are answered here -----

    private void RouteWindowKeys(bool on)
    {
        foreach (string path in PlayerControl.WindowKeyPaths)
        {
            InputAction action = InputSystem.actions != null ? InputSystem.actions.FindAction(path) : null;
            if (action == null)
            {
                continue;
            }

            action.performed -= OnWindowKey;
            action.canceled -= OnWindowKeyUp;
            if (on)
            {
                action.performed += OnWindowKey;
                action.canceled += OnWindowKeyUp;
            }
        }
    }

    // The controller's windows wheel closes, choosing, when its button is let go.
    private void OnWindowKeyUp(InputAction.CallbackContext context)
    {
        if (open && player != null && context.action == GameInput.WindowsWheel && player.TryGetComponent(out CommandWheel wheel) && wheel.IsOpen)
        {
            wheel.CloseAndExecute();
        }
    }

    private void OnWindowKey(InputAction.CallbackContext context)
    {
        if (!open || player == null)
        {
            return;
        }

        WindowKeys.Press(context.action, player.gameObject);
    }

    // ----- The ground -----

    // The pointer's ray; on a pad the middle of the screen's, where the reticle is (a mark, a ring or a post is laid there).
    private bool TryPointer(out Ray ray)
    {
        Camera camera = Camera.main;
        if (camera != null && InputDevices.UsingGamepad)
        {
            ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return true;
        }

        if (camera == null || Mouse.current == null)
        {
            ray = default;
            return false;
        }

        ray = camera.ScreenPointToRay(GameInput.PointerPosition);
        return true;
    }

    private static bool TryGround(Ray ray, out Vector3 point)
    {
        // The nearest terrain the ray meets: over an overpass both the deck and the valley under it are hit, and the deck is the one seen.
        float nearest = float.PositiveInfinity;
        point = default;
        foreach (Terrain terrain in Terrains.Active)
        {
            if (terrain != null && terrain.TryGetComponent(out TerrainCollider collider) && collider.Raycast(ray, out RaycastHit hit, 1000f)
                && hit.distance < nearest)
            {
                nearest = hit.distance;
                point = hit.point;
            }
        }

        if (nearest < float.PositiveInfinity)
        {
            return true;
        }

        var plane = new Plane(Vector3.up, Current != null ? Current.focus : Vector3.zero);
        if (plane.Raycast(ray, out float distance))
        {
            point = ray.GetPoint(distance);
            return true;
        }

        point = default;
        return false;
    }

    /// <summary>The point on the terrain under <paramref name="point"/> (its height kept where there is none).</summary>
    public static Vector3 Ground(Vector3 point)
    {
        if (Terrains.HeightUnder(point, out float height))
        {
            point.y = height;
        }

        return point;
    }
}
