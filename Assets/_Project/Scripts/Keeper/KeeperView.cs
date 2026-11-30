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
public sealed class KeeperView : MonoBehaviour, PlayerCameraController.IOverview
{
    // Escape closes a building being placed (300) and windows (200) first, then the view.
    private const int BackPriority = 60;

    /// <summary>The Haven's view, while the Haven is the scene.</summary>
    public static KeeperView Current { get; private set; }

    /// <summary>True while the Keeper's view is open.</summary>
    public static bool IsOpen => Current != null && Current.open;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    private readonly KeeperPicker picker = new KeeperPicker();
    private KeeperViewSettings settings;
    private KeeperCameraRig rig;
    private KeeperHud hud;
    private bool open;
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
    private bool orderPlacing;
    // Setting priorities (Priority): each click walks a workplace, scaffold or ring Normal, High, Now, Low.
    private bool priorityPlacing;
    private ResidentNpc orderFor;
    private float marksLookedAt;
    private System.Func<bool> back;

    // ----- IOverview: what the player's camera frames while open -----

    /// <summary>The ground point in the middle of the view.</summary>
    public Vector3 Focus => focus;
    public float Distance => Mathf.Lerp(Settings.MinDistance, Settings.MaxDistance, zoomNow);
    public float Pitch => Mathf.Lerp(Settings.PitchNear, Settings.PitchFar, zoomNow);
    public float Yaw => yawNow;
    public float FieldOfView => Settings.FieldOfView;

    private KeeperViewSettings Settings => settings != null ? settings : settings = KeeperViewSettings.Current;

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
        if (player.TryGetComponent(out PlayerInteractor interactor) && interactor.Current != null)
        {
            interactor.CancelInteraction();
        }

        Vector3 start = Ground(player.transform.position);
        rig = new KeeperCameraRig(start, view.ViewYaw, Settings.StartZoom);
        focus = start;
        focusVelocity = Vector3.zero;
        zoomNow = Settings.StartZoom;
        zoomVelocity = 0f;
        yawNow = view.ViewYaw;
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

        RouteWindowKeys(false);
        if (seeThrough != null)
        {
            seeThrough.Active = true;
        }

        AudioManager.HearFrom = null;
        // Every placing mode let go, the marking box with it.
        StopPlacing();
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

        if (ringPlacing || postPlacing || markPlacing || orderPlacing || priorityPlacing)
        {
            StopPlacing();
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
        HoldWar();
        Mood();
        if (!open)
        {
            return;
        }

        string leave = KeeperViewRules.WhyLeave(Situation());
        if (leave != null || player == null || PlayerCameraController.Current == null)
        {
            Close(leave);
            return;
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
            hud?.ShowBox(boxFrom, boxFrom, false, false);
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

        if (HomePortal.Current != null)
        {
            rig.KeepWithin(HomePortal.Current.transform.position, Settings.BoundsRadius);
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

        DrawRings(windowUp || placing || overUI);
        // Giving an order, what is under the pointer is what it is for: a building is outlined as anything picked.
        Point(windowUp || placing || ringPlacing || postPlacing || markPlacing, overUI);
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
        if (!placing && hud != null)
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

        // Marking: a click marks the tree or rock under it; a drag marks every one in the box, Shift-drag clears the marks in it (the
        // feature research of 2026-11-30: Banished's, Farthest Frontier's, ONI's boxes). A pad marks one at the middle.
        if (markPlacing && boxing)
        {
            ReadBox();
            return;
        }

        if ((markPlacing || orderPlacing || priorityPlacing) && !overUI)
        {
            if (GameInput.KeeperSelect != null && GameInput.KeeperSelect.WasPressedThisFrame())
            {
                if (markPlacing && !InputDevices.UsingGamepad)
                {
                    boxing = true;
                    boxFrom = GameInput.PointerPosition;
                }
                else if (markPlacing)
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

        foreach (ResidentRecord record in GameSession.Home.Residents)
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

        ResidentNpc.GiveJob(who, job, player.gameObject);
        ResidentLife life = ResidentLife.Of(who);
        if (life != null)
        {
            life.Refresh();
        }

        Raise(Settings.OrderedEvent);
        GameMessages.Post($"{who.DisplayName} is the {job.DisplayName} now, at the {building.Definition.DisplayName}.", MessageKind.Info);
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
        orderFor = null;
        orderKeptByQueue = false;
        if (boxing)
        {
            boxing = false;
            hud?.ShowBox(boxFrom, boxFrom, false, false);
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
        if (Tapped(GameInput.KeeperFell))
        {
            Give(WhyNoRing(RingKind.Fell), () => ToggleRing(RingKind.Fell));
        }
        else if (Tapped(GameInput.KeeperQuarry))
        {
            Give(WhyNoRing(RingKind.Quarry), () => ToggleRing(RingKind.Quarry));
        }
        else if (Tapped(GameInput.KeeperMark))
        {
            ToggleMark();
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
              $"free. {GameInput.KeyLabel(GameInput.Back)} stops."
            : "Click a tree or rock to mark it, or drag a box over many: a woodcutter or mason takes them, or anyone free. Shift-drag clears marks; " +
              "right-click stops.");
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
        foreach (RingOrder ring in GameSession.Home.Rings)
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
            LayMarkAt(at);
        }
    }

    // ----- Marking by box -----

    private const float BoxFrom = 8f;
    private bool boxing;
    private Vector2 boxFrom;

    // While the button is held: the box drawn once it is dragged; let go, the marks laid (or a click's one), or cleared with Shift.
    private void ReadBox()
    {
        Vector2 to = GameInput.PointerPosition;
        bool dragged = (to - boxFrom).sqrMagnitude > BoxFrom * BoxFrom;
        bool clearing = GameInput.KeeperQueue != null && GameInput.KeeperQueue.IsPressed();
        if (hud != null)
        {
            hud.ShowBox(boxFrom, to, dragged, clearing);
        }

        if (GameInput.KeeperSelect != null && GameInput.KeeperSelect.IsPressed())
        {
            return;
        }

        boxing = false;
        if (hud != null)
        {
            hud.ShowBox(boxFrom, to, false, false);
        }

        if (!dragged)
        {
            LayMark();
        }
        else if (clearing)
        {
            ClearMarksIn(BoxOf(boxFrom, to));
        }
        else
        {
            MarkIn(BoxOf(boxFrom, to));
        }
    }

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
                    || !RingWork.NearestTarget(ground, step * GroundPerPixel(camera, ground), out RingTarget target, out RingKind kind)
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
        foreach (RingOrder ring in GameSession.Home.Rings)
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

    // The tree or rock nearest at marked, as a click of the Mark tool does.
    private void LayMarkAt(Vector3 at)
    {
        string why = MarkAt(at, out RingOrder mark, out _);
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
    private static string MarkAt(Vector3 at, out RingOrder mark, out RingOrder inRing)
    {
        mark = null;
        inRing = null;
        if (HavenVisit.IsVisiting)
        {
            return "Marks are made in your own Haven.";
        }

        if (!RingWork.NearestTarget(at, MarkReach, out RingTarget target, out RingKind kind))
        {
            return "No tree or rock a woodcutter or mason can take stands there (or someone is at it already).";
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
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} lays the ring where {what}; zooming makes it larger or smaller. " +
              $"{GameInput.KeyLabel(GameInput.Back)} stops."
            : $"Click where {what}; the wheel makes the ring larger or smaller. Right-click to stop.");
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

    private void LayRing(Vector3 at)
    {
        ringPlacing = false;
        var ring = new RingOrder(at, ringRadius, ringKind);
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

                GameMessages.Post("That ring would cross another of its kind: draw it beside it, or clear the rings first.", MessageKind.Warning);
                return;
            }
        }

        int found = RingWork.Standing(ring);
        // An outcrop broken to the ground still makes a quarry: it grows back.
        if (found == 0 && !(ring.Kind == RingKind.Quarry && RingWork.Regrows(ring)))
        {
            GameMessages.Post(ring.Kind == RingKind.Quarry
                ? $"No rock a mason can break stands in that ring (boulders and stone, a Tier {Tiers.ToRoman(WorkerSettings.Current.QuarryPickTier)} pickaxe's)."
                : "No grown trees stand in that ring.", MessageKind.Warning);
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
        }

        Vector3 ghost = default;
        bool ghostShown = (ringPlacing || postPlacing) && !hidden && RingSpot(out ghost);
        ringLines.Show(GameSession.Here.Rings, ghost, ghostShown && ringPlacing ? ringRadius : 0f, ringKind);
        postLines.ShowPoints(GameSession.Here.Posts, PostMarkRadius, ghost, ghostShown && postPlacing);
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
            LayMarkAt(target.At);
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
        if (!target.IsSet)
        {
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
        if (selected.IsThing ? selected.Thing == null : selected.IsNode ? !selected.Node.Stands && selected.Ring == null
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

    private bool TryPointer(out Ray ray)
    {
        Camera camera = Camera.main;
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
        foreach (Terrain terrain in Terrains.Active)
        {
            if (terrain != null && terrain.TryGetComponent(out TerrainCollider collider) && collider.Raycast(ray, out RaycastHit hit, 1000f))
            {
                point = hit.point;
                return true;
            }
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
        Terrain terrain = Terrains.Under(point);
        if (terrain != null)
        {
            point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
        }

        return point;
    }
}
