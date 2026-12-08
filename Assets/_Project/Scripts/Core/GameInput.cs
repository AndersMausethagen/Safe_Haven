using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The game's input: the project-wide Input Actions asset (Project Settings › Input System Package ›
/// Assets/_Project/Input/InputSystem_Actions.inputactions), named here once so code never spells a binding or an action
/// path. Bindings live in the asset, per control scheme (Keyboard&amp;Mouse, Gamepad); change them there, not in code.
/// <para>
/// Maps: Player (moving, fighting, the hands, skills, the game's windows), Camera, Build, System (Escape menu, quick
/// save) and UI (the InputSystemUIInputModule's actions plus the game's own). The Input System enables the project-wide
/// actions when the game starts; PlayerInputHandler turns the Player map off while the game is paused. Listeners
/// subscribe in OnEnable and unsubscribe in OnDisable: the actions are shared, so a callback left behind outlives its
/// object.
/// </para>
/// </summary>
public static class GameInput
{
    public const string KeyboardMouse = "Keyboard&Mouse";
    public const string Gamepad = "Gamepad";

    public static InputActionMap PlayerMap => Map("Player");

    // Player
    public static InputAction Move => Find("Player/Move");
    public static InputAction Attack => Find("Player/Attack");
    public static InputAction Guard => Find("Player/Guard");
    public static InputAction Interact => Find("Player/Interact");
    public static InputAction CancelInteraction => Find("Player/CancelInteraction");
    public static InputAction Dodge => Find("Player/Dodge");
    public static InputAction Sneak => Find("Player/Sneak");
    public static InputAction ToggleCombat => Find("Player/ToggleCombat");
    public static InputAction SwapWeapon => Find("Player/SwapWeapon");
    public static InputAction ToggleTorch => Find("Player/ToggleTorch");
    public static InputAction CycleArrows => Find("Player/CycleArrows");
    public static InputAction Inventory => Find("Player/Inventory");
    public static InputAction Items => Find("Player/Items");
    public static InputAction Skills => Find("Player/Skills");
    public static InputAction Character => Find("Player/Character");
    public static InputAction Build => Find("Player/Build");
    public static InputAction Talents => Find("Player/Talents");
    public static InputAction Journal => Find("Player/Journal");
    public static InputAction Tutorial => Find("Player/Tutorial");
    public static InputAction Haven => Find("Player/Haven");
    public static InputAction WorldMap => Find("Player/WorldMap");
    public static InputAction CommandWheel => Find("Player/CommandWheel");
    /// <summary>Hold for the quickbar wheel; in the bag, tap over an item to put it on the quickbar or take it off.</summary>
    public static InputAction QuickItems => Find("Player/QuickItems");
    /// <summary>Co-op: mark what is under the crosshair for friends (CoopPings).</summary>
    public static InputAction Ping => Find("Player/Ping");
    /// <summary>Whistle for a horse of yours (HorseWhistle).</summary>
    public static InputAction Whistle => Find("Player/Whistle");

    /// <summary>Sends the player's raven to circle where they point (PlayerRaven).</summary>
    public static InputAction Raven => Find("Player/Raven");

    /// <summary>The player's hound: fetch what lies where they point; held, follow the trail (PlayerHound).</summary>
    public static InputAction Hound => Find("Player/Hound");

    /// <summary>Calls on the companion: their signature; held, an Oathbound companion's stand (CompanionSignatureCaster).</summary>
    public static InputAction CallCompanion => Find("Player/CallCompanion");
    /// <summary>Inside the ward: the bag's stacks onto the same items in the chests (StashQuickStack).</summary>
    public static InputAction StackOnStored => Find("Player/StackOnStored");
    /// <summary>In the saddle: a tap canters, a hold gallops (Shift, or the left stick's click). Space (Dodge) jumps.</summary>
    public static InputAction HorseGallop => Find("Player/HorseGallop");
    /// <summary>On foot, held: run (PlayerRunning). The same action as <see cref="HorseGallop"/>, one key to go faster mounted or
    /// not; only a keyboard's counts on foot, since a pad's is the stick click that sneaks there (a pad runs by holding Dodge).</summary>
    public static InputAction Run => HorseGallop;
    /// <summary>In the saddle: the horse rears and strikes out ahead (PlayerRiding).</summary>
    public static InputAction HorseKick => Find("Player/HorseKick");
    /// <summary>A controller only (hold View): the wheel of the game's windows. The keyboard has a key for each.</summary>
    public static InputAction WindowsWheel => Find("Player/WindowsWheel");

    /// <summary>The action that casts skill bar slot <paramref name="slot"/> (0-based).</summary>
    public static InputAction Skill(int slot) => Find(SkillPaths[slot]);

    // Camera
    public static InputAction CameraZoom => Find("Camera/Zoom");
    public static InputAction CameraLook => Find("Camera/Look");
    public static InputAction CameraOrbit => Find("Camera/Orbit");
    public static InputAction CameraToggleStyle => Find("Camera/ToggleStyle");
    /// <summary>The right stick: turns the camera at a rate, where Look is the mouse's movement since the last frame.</summary>
    public static InputAction CameraLookStick => Find("Camera/LookStick");

    // Build
    public static InputAction BuildPlace => Find("Build/Place");
    public static InputAction BuildCancel => Find("Build/Cancel");
    public static InputAction BuildRotate => Find("Build/Rotate");
    public static InputAction BuildFineRotate => Find("Build/FineRotate");
    public static InputAction BuildFreePlace => Find("Build/FreePlace");

    // Keeper's view (KeeperView): read only while the view is open, as the Build map is read only while building.
    /// <summary>Moves the view across the ground (WASD, the arrows, the left stick).</summary>
    public static InputAction KeeperPan => Find("Keeper/Pan");
    /// <summary>Turns the view about its middle (Q and E).</summary>
    public static InputAction KeeperTurn => Find("Keeper/Turn");
    /// <summary>Held, the mouse drags the ground (the middle button).</summary>
    public static InputAction KeeperDrag => Find("Keeper/Drag");
    /// <summary>Picks the person or building under the pointer (the left button, A).</summary>
    public static InputAction KeeperSelect => Find("Keeper/Select");
    /// <summary>Takes the view back to the player's own character (Space, Y).</summary>
    public static InputAction KeeperFindMe => Find("Keeper/FindMe");
    /// <summary>Follows the picked person with the view (F, X).</summary>
    public static InputAction KeeperFollow => Find("Keeper/Follow");
    /// <summary>On a controller, along the view's orders (the d-pad's left and right): -1 or 1 as it is pressed; A gives the one lit.</summary>
    public static InputAction KeeperCommand => Find("Keeper/Command");
    /// <summary>On a controller, through the Haven's people (the d-pad's up and down), the view following each.</summary>
    public static InputAction KeeperPerson => Find("Keeper/Person");
    /// <summary>On a controller, through what needs attention (the bumpers), the view flying to each.</summary>
    public static InputAction KeeperAlert => Find("Keeper/Alert");
    // The orders' own keys (the user, 2026-11-29: "Create key shortcuts for the different actions"); a pad has the d-pad along the bar.
    /// <summary>Draws a felling ring (1).</summary>
    public static InputAction KeeperFell => Find("Keeper/Fell");
    /// <summary>Draws a quarry ring (2).</summary>
    public static InputAction KeeperQuarry => Find("Keeper/Quarry");
    /// <summary>Marks one tree or rock to be taken (3).</summary>
    public static InputAction KeeperMark => Find("Keeper/Mark");
    /// <summary>Sets a guard post (4).</summary>
    public static InputAction KeeperPost => Find("Keeper/Post");
    /// <summary>Sounds the horn, or stands everyone down (5).</summary>
    public static InputAction KeeperHorn => Find("Keeper/Horn");
    /// <summary>Gives the picked person an order: the next thing clicked (O).</summary>
    public static InputAction KeeperOrder => Find("Keeper/Order");
    /// <summary>Moves the picked building, or picks one to move (R).</summary>
    public static InputAction KeeperMove => Find("Keeper/Move");
    /// <summary>Takes the picked building down, or picks one to take down (X, Delete).</summary>
    public static InputAction KeeperTakeDown => Find("Keeper/TakeDown");
    /// <summary>Held while giving an order: it waits behind the person's others, and the next click gives another (Shift).</summary>
    public static InputAction KeeperQueue => Find("Keeper/Queue");
    /// <summary>Starts or stops setting priorities on workplaces, scaffolds and rings (P).</summary>
    public static InputAction KeeperPriority => Find("Keeper/Priority");
    /// <summary>Shows or hides the "Ready for the next raid" card (Tab).</summary>
    public static InputAction KeeperReady => Find("Keeper/Ready");
    /// <summary>Walks the overlays: light, homes, none (V).</summary>
    public static InputAction KeeperOverlay => Find("Keeper/Overlay");
    /// <summary>Shows or hides the keeper's log (L).</summary>
    public static InputAction KeeperLog => Find("Keeper/Log");
    /// <summary>Starts or stops clearing an area: a drag takes away the rings, marks and posts in the box, a click the one under it (6).</summary>
    public static InputAction KeeperClearArea => Find("Keeper/ClearArea");
    /// <summary>A controller's context: tapped, the default command on what the reticle holds; held, a radial of its commands (RT).</summary>
    public static InputAction KeeperContext => Find("Keeper/Context");
    /// <summary>A controller's box: held at the reticle while a Work tool is on, the view panned to stretch it, let go to lay it (LT).</summary>
    public static InputAction KeeperBox => Find("Keeper/Box");
    /// <summary>Up to the map, or back down to the usual view (Z, the right stick's click).</summary>
    public static InputAction KeeperMap => Find("Keeper/Map");
    // More of the bar's buttons on keys (the user, 2026-12-01: "still a lot of buttons to press while navigating the Keeper's view").
    /// <summary>Orders a repair: the picked building, or every damaged one (U).</summary>
    public static InputAction KeeperRepair => Find("Keeper/Repair");
    /// <summary>Clears every ring and mark (Ctrl+6, beside Clear an area's 6).</summary>
    public static InputAction KeeperClearRings => Find("Keeper/ClearRings");
    /// <summary>Clears every guard post (Ctrl+4, beside the post's 4).</summary>
    public static InputAction KeeperClearPosts => Find("Keeper/ClearPosts");

    // System
    public static InputAction Pause => Find("System/Pause");
    public static InputAction QuickSave => Find("System/QuickSave");
    public static InputAction QuickLoad => Find("System/QuickLoad");
    public static InputAction CheatMenu => Find("System/CheatMenu");
    /// <summary>A controller's back button (B): closes what Escape closes, but never opens the Escape menu.</summary>
    public static InputAction Back => Find("System/Back");
    /// <summary>Opens and closes the Keeper's view at home (`, the key left of 1). In the System map so it works while the view
    /// holds the player's own keys.</summary>
    public static InputAction KeeperView => Find("System/KeeperView");

    // UI
    public static InputAction Point => Find("UI/Point");
    public static InputAction Click => Find("UI/Click");
    public static InputAction Submit => Find("UI/Submit");
    public static InputAction Cancel => Find("UI/Cancel");
    public static InputAction Advance => Find("UI/Advance");
    public static InputAction SplitModifier => Find("UI/SplitModifier");
    public static InputAction DiscardModifier => Find("UI/DiscardModifier");

    /// <summary>The action that picks dialogue answer <paramref name="index"/> (0-based; the number keys 1-9).</summary>
    public static InputAction Answer(int index) => Find(AnswerPaths[index]);
    public const int AnswerCount = 9;

    // Built once: dialogue reads the answers every frame.
    private static readonly string[] SkillPaths =
        { "Player/Skill1", "Player/Skill2", "Player/Skill3", "Player/Skill4", "Player/Skill5", "Player/Skill6", "Player/Skill7", "Player/Skill8", "Player/Skill9" };
    private static readonly string[] AnswerPaths =
        { "UI/Answer1", "UI/Answer2", "UI/Answer3", "UI/Answer4", "UI/Answer5", "UI/Answer6", "UI/Answer7", "UI/Answer8", "UI/Answer9" };

    private static readonly List<InputActionMap> Suspended = new List<InputActionMap>();

    // Actions a wheel chose this frame (a controller reaches the whistle, the horse's kick and the ping through one).
    private static readonly Dictionary<InputAction, int> PressedBy = new Dictionary<InputAction, int>();

    /// <summary>Counts as a press of <paramref name="action"/> this frame, for code that asks <see cref="WasPressed"/>.</summary>
    public static void Press(InputAction action)
    {
        if (action != null)
        {
            PressedBy[action] = Time.frameCount;
        }
    }

    /// <summary>Forgets every <see cref="Press"/>. Out of Play the frame count stays 0, so a press made by one Edit Mode test still
    /// counted as "this frame" in every later one (InputActionsTests failed on a second run without a domain reload).</summary>
    internal static void ForgetPresses() => PressedBy.Clear();

    /// <summary>The action's key or button went down this frame, or a wheel chose it (<see cref="Press"/>).</summary>
    public static bool WasPressed(InputAction action)
    {
        return action != null && (action.WasPressedThisFrame() || (PressedBy.TryGetValue(action, out int frame) && frame == Time.frameCount));
    }

    /// <summary>
    /// Turns off every map but UI until <see cref="ResumeGameplay"/>, for when a key means something else for a moment:
    /// choosing a new key, typing a name. The screen stays alive; everything that plays the game waits.
    /// </summary>
    /// <param name="owner">Who asks (the window typing, the rebind): the keys come back only once every owner has resumed. One
    /// shared switch let any resume turn everything back on: the world map closing gave the keys back under a horse's name being
    /// typed, and the letters opened windows behind it.</param>
    /// <summary>The same, keeping <paramref name="keep"/> working meanwhile (the world map's own key, which also closes it): kept here,
    /// with the suspension, so whatever switches the Player map meanwhile (a pause, a hold) can't switch it off.</summary>
    public static void SuspendGameplay(object owner, InputAction keep)
    {
        if (owner != null && keep != null)
        {
            KeptBy[owner] = keep;
        }

        SuspendGameplay(owner);
        ApplyPlayerKeys();
    }

    public static void SuspendGameplay(object owner)
    {
        if (owner == null || !Suspenders.Add(owner) || Suspenders.Count > 1)
        {
            return;
        }

        foreach (InputActionMap map in InputSystem.actions.actionMaps)
        {
            // The Player map is SetPlayerKeys' own: it stays off while suspended and comes back as it was asked for.
            if (map.enabled && map.name != "UI" && map.name != "Player")
            {
                Suspended.Add(map);
                map.Disable();
            }
        }

        ApplyPlayerKeys();
    }

    /// <summary>Gives back what <see cref="SuspendGameplay"/> took for <paramref name="owner"/>, once no other owner holds it.</summary>
    public static void ResumeGameplay(object owner)
    {
        if (owner != null && KeptBy.Remove(owner) && Suspenders.Count > 1)
        {
            ApplyPlayerKeys();
        }

        if (owner == null || !Suspenders.Remove(owner) || Suspenders.Count > 0)
        {
            return;
        }

        foreach (InputActionMap map in Suspended)
        {
            map.Enable();
        }

        Suspended.Clear();
        ApplyPlayerKeys();
    }

    // ----- The Player map's keys, switched in one place (Docs/BugPatterns.md, fifth round) -----

    private static bool playerKeysAll;
    private static readonly List<InputAction> PlayerKeysSome = new List<InputAction>();
    // Keys a suspension keeps working (SuspendGameplay(owner, keep)), by who suspended.
    private static readonly Dictionary<object, InputAction> KeptBy = new Dictionary<object, InputAction>();

    /// <summary>
    /// Which of the Player map's keys work: all (<paramref name="all"/>: the input handler, unpaused), only <paramref name="some"/> (a
    /// hold on the controls that keeps a few: crawling while down, watching friends, the Nøkken's struggle), or none. The only place
    /// the map is switched: before, the handler, the gameplay suspension and two holds each switched it, and the last undid the others'
    /// reasons (the map came back on under a name being typed; the Nøkken's struggle key was off for the whole grab, so it was never
    /// escaped). Applied unless gameplay is suspended, and again when it resumes.
    /// </summary>
    public static void SetPlayerKeys(bool all, IReadOnlyList<InputAction> some = null)
    {
        playerKeysAll = all;
        PlayerKeysSome.Clear();
        for (int i = 0; some != null && i < some.Count; i++)
        {
            if (some[i] != null)
            {
                PlayerKeysSome.Add(some[i]);
            }
        }

        ApplyPlayerKeys();
    }

    /// <summary>True while the Player map is being switched off: a key held then comes up as a cancel (the Input System cancels an
    /// action in progress as it goes off), which is the key taken away, not let go. Listeners of a release ignore it then.</summary>
    public static bool KeysGoing { get; private set; }

    /// <summary>Raised once the attack key has been taken away (the map switched off by a pause, a hold, a window that suspends gameplay):
    /// what the press was doing is given up (PlayerStateMachine.TakeAttackKey), not let go. The world map took the keys this way while the
    /// input handler stayed on, and its cancel loosed a drawn arrow behind the map (review 2026-11-27).</summary>
    public static event System.Action PlayerKeysTaken;

    private static void ApplyPlayerKeys()
    {
        InputActionMap map = PlayerMap;
        if (map == null)
        {
            return;
        }

        if (playerKeysAll && !IsGameplaySuspended)
        {
            map.Enable();
            return;
        }

        InputAction attack = Attack;
        bool attackWasOn = attack != null && attack.enabled;
        KeysGoing = true;
        try
        {
            map.Disable();
            if (IsGameplaySuspended)
            {
                foreach (InputAction kept in KeptBy.Values)
                {
                    kept?.Enable();
                }
            }
            else
            {
                foreach (InputAction action in PlayerKeysSome)
                {
                    action.Enable();
                }
            }
        }
        finally
        {
            KeysGoing = false;
        }

        if (attackWasOn && !attack.enabled)
        {
            PlayerKeysTaken?.Invoke();
        }
    }

    /// <summary>True while anything has the gameplay keys suspended.</summary>
    public static bool IsGameplaySuspended => Suspenders.Count > 0;

    private static readonly HashSet<object> Suspenders = new HashSet<object>();

    /// <summary>Who holds the gameplay keys off now (a window, a cinematic, a name being typed): what LeaseWatch looks at.</summary>
    public static IEnumerable<object> GameplaySuspenders => Suspenders;

    /// <summary>Where the pointer (mouse, pen, touch) is on the screen.</summary>
    public static Vector2 PointerPosition => Point.ReadValue<Vector2>();

    // What a line of text may name a key by, besides an action's own name ({key:Interact}): the thing it does. Text says
    // "{key:Dismount}", and which action gets the rider down is decided here, once, not in every journal page and line.
    // Read-only tables (this and PadVerbs), not state: nothing for the play-session reset to clear.
    private static readonly IReadOnlyDictionary<string, string> Verbs = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
    {
        { "Dismount", "Whistle" }, { "GetDown", "Whistle" }, { "Gallop", "Dodge" }, { "Canter", "Dodge" }, { "Rear", "Dodge" },
        { "Walk", "Sneak" }, { "Crouch", "Sneak" }, { "Feed", "Interact" }, { "Mount", "Interact" }, { "Use", "Interact" },
        { "Hammer", "Interact" }, { "PickUp", "Interact" }, { "Talk", "Interact" }, { "Kick", "HorseKick" }, { "Bag", "Items" },
        { "BuildMenu", "Build" }, { "Map", "WorldMap" }, { "Perks", "Talents" }, { "Abilities", "Skills" }, { "Light", "ToggleTorch" },
        { "Lasso", "Attack" }, { "Roll", "Dodge" }, { "Dodge", "Dodge" }, { "Guard", "Guard" }, { "Attack", "Attack" },
        { "Run", "HorseGallop" }, { "Sprint", "HorseGallop" },
    };

    // A verb that is another button on a controller: in the saddle, B gets you down (PlayerRiding).
    private static readonly IReadOnlyDictionary<string, string> PadVerbs = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
    {
        { "Dismount", "System/Back" }, { "GetDown", "System/Back" },
        // On foot a pad runs by clicking the move stick pushed far (PlayerRunning.PadClick): the Sneak action's button, the gallop's too.
        { "Run", "Sneak" }, { "Sprint", "Sneak" },
    };

    private static readonly System.Text.RegularExpressions.Regex KeyToken = new System.Text.RegularExpressions.Regex(@"\{key:([A-Za-z0-9/]+)\}");
    // A token with the brackets round it, if any: "[{key:Interact}] Talk" shows a controller's button without them.
    private static readonly System.Text.RegularExpressions.Regex BracketedKeyToken =
        new System.Text.RegularExpressions.Regex(@"([\[(]?)\{key:([A-Za-z0-9/]+)\}([\])]?)");

    // "{key:Back}": what goes back or closes, Esc on the keyboard and B on a controller (System › Back).
    private const string BackToken = "Back";

    /// <summary>Raised when the keys shown change: a rebinding, or the player switching between keyboard and controller.</summary>
    public static event System.Action KeysChanged;

    /// <summary>Goes up whenever the keys shown change, for text that checks rather than listens.</summary>
    public static int KeysVersion => InputRebinds.Changes + InputDevices.Changes;

    /// <summary>True while the player is on a controller (see <see cref="InputDevices"/>).</summary>
    public static bool UsingGamepad => InputDevices.UsingGamepad;

    internal static void NotifyKeysChanged() => KeysChanged?.Invoke();

    /// <summary>
    /// Text that names keys by what they do ("Open your bag ({key:Items})", "{key:Dismount} gets you down"): each token becomes the
    /// key bound to that action now ("B", "X"), so a rebinding, or a change of which action does a thing, never needs the text
    /// changed. An action is named as in the Input Actions ("Interact", "Player/Whistle") or by a verb (Verbs: "Dismount").
    /// </summary>
    public static string Keys(string text) => Resolve(text, asShipped: false);

    /// <summary>
    /// The same text with each token as the key the game ships with, whatever the player has rebound: how the words were
    /// spoken for a voice line ("press L to swap them"), so a line keeps its recording after a rebind.
    /// </summary>
    public static string DefaultKeys(string text) => Resolve(text, asShipped: true);

    private static string Resolve(string text, bool asShipped)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf("{key:", System.StringComparison.Ordinal) < 0)
        {
            return text;
        }

        // A voice line was recorded saying the keyboard's keys, so the shipped keys are always the keyboard's.
        string scheme = asShipped ? KeyboardMouse : InputDevices.Scheme;
        return BracketedKeyToken.Replace(text, match =>
        {
            string name = match.Groups[2].Value;
            string label = LabelForToken(name, asShipped, scheme);
            if (label.Length == 0)
            {
                label = name;
            }

            string open = match.Groups[1].Value, close = match.Groups[3].Value;
            bool paired = (open == "[" && close == "]") || (open == "(" && close == ")");
            return paired && ControllerGlyphs.IsGlyph(label) ? label : open + label + close;
        });
    }

    private static string LabelForToken(string name, bool asShipped, string scheme)
    {
        if (string.Equals(name, BackToken, System.StringComparison.OrdinalIgnoreCase))
        {
            return scheme == Gamepad ? KeyLabel(Back, asShipped, scheme) : "Esc";
        }

        if (scheme == Gamepad && PadVerbs.TryGetValue(name, out string padAction))
        {
            return KeyLabel(Find(padAction, quiet: true), asShipped, scheme);
        }

        InputAction action = ActionNamed(Verbs.TryGetValue(name, out string verb) ? verb : name);
        return action != null ? KeyLabel(action, asShipped, scheme) : "";
    }

    /// <summary>The first key token in the text that names no action or verb (a typo), or null when they all do.</summary>
    public static string UnknownKey(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        foreach (System.Text.RegularExpressions.Match match in KeyToken.Matches(text))
        {
            string name = match.Groups[1].Value;
            if (!string.Equals(name, BackToken, System.StringComparison.OrdinalIgnoreCase) && ActionNamed(Verbs.TryGetValue(name, out string verb) ? verb : name) == null)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>The action a key token names ("Guard", or a verb such as "Feed"), as the text shows it on what the player is using now;
    /// null when it names none.</summary>
    public static InputAction ActionForToken(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (string.Equals(name, BackToken, System.StringComparison.OrdinalIgnoreCase))
        {
            return Back;
        }

        if (InputDevices.UsingGamepad && PadVerbs.TryGetValue(name, out string padAction))
        {
            return Find(padAction, quiet: true);
        }

        return ActionNamed(Verbs.TryGetValue(name, out string verb) ? verb : name);
    }

    private static InputAction ActionNamed(string name)
    {
        if (name.IndexOf('/') >= 0)
        {
            return Find(name, quiet: true);
        }

        InputAction action = Find("Player/" + name, quiet: true);
        if (action != null)
        {
            return action;
        }

        foreach (string map in new[] { "Camera", "Build", "System", "UI" })
        {
            action = Find(map + "/" + name, quiet: true);
            if (action != null)
            {
                return action;
            }
        }

        return null;
    }

    /// <summary>
    /// Text with keys in it as they are for this player: tokens ({key:Interact}, see <see cref="Keys"/>) become the bound key, and a
    /// key written out the old way ("Open your bag (B)", "[E] Interact") shows as the new one when it has been rebound. Costs
    /// nothing without either.
    /// </summary>
    public static string WithRebinds(string text)
    {
        text = Keys(text);
        // Keys written out the old way are keyboard keys: on a controller they stay as written.
        if (string.IsNullOrEmpty(text) || InputDevices.UsingGamepad || (text.IndexOf('(') < 0 && text.IndexOf('[') < 0))
        {
            return text;
        }

        // Through a stand-in, as two keys can swap: E to Q must not then go on to Q's new key.
        InputBinding group = InputBinding.MaskByGroup(KeyboardMouse);
        foreach (InputAction action in PlayerMap.actions)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (string.IsNullOrEmpty(binding.overridePath) || binding.isComposite || binding.isPartOfComposite || !group.Matches(binding))
                {
                    continue;
                }

                string was = InputControlPath.ToHumanReadableString(binding.path, InputControlPath.HumanReadableStringOptions.OmitDevice);
                string now = action.GetBindingDisplayString(i, InputBinding.DisplayStringOptions.DontIncludeInteractions);
                text = text.Replace($"({was})", $"(\u0001{now})").Replace($"[{was}]", $"[\u0001{now}]");
            }
        }

        return text.Replace("\u0001", "");
    }

    /// <summary>
    /// The key or button that triggers <paramref name="action"/> on what the player is using now (<see cref="InputDevices"/>):
    /// a key for keyboard and mouse ("Q", "MMB"), a button glyph for a controller, of the kind in their hands. Its first
    /// binding in that scheme, so it follows a rebinding. An action no controller button reaches shows its key. Empty when
    /// there is none.
    /// </summary>
    public static string KeyLabel(InputAction action) => KeyLabel(action, asShipped: false, InputDevices.Scheme);

    /// <summary>The label in a given control scheme (GameInput.KeyboardMouse or GameInput.Gamepad), whatever is in use.</summary>
    public static string KeyLabel(InputAction action, string scheme) => KeyLabel(action, asShipped: false, scheme);

    private static string KeyLabel(InputAction action, bool asShipped, string scheme)
    {
        if (action == null)
        {
            return "";
        }

        if (scheme == Gamepad)
        {
            string button = PadLabel(action, asShipped);
            if (button.Length > 0)
            {
                return button;
            }
        }

        InputBinding group = InputBinding.MaskByGroup(KeyboardMouse);
        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding binding = action.bindings[i];
            if (!binding.isComposite && !binding.isPartOfComposite && group.Matches(binding))
            {
                return Readable(action.GetBindingDisplayString(i, InputBinding.DisplayStringOptions.DontIncludeInteractions
                                                          | (asShipped ? InputBinding.DisplayStringOptions.IgnoreBindingOverrides : 0)),
                    asShipped ? binding.path : binding.effectivePath);
            }
        }

        // No single key: a key with a modifier ("Ctrl+6", the Keeper's Clear the rings), named whole. Axes and sticks (WASD, Q/E) are
        // named by their callers, part by part.
        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding binding = action.bindings[i];
            if (binding.isComposite && (binding.path == "OneModifier" || binding.path == "ButtonWithOneModifier")
                && i + 1 < action.bindings.Count && group.Matches(action.bindings[i + 1]))
            {
                // "Ctrl+6", short enough for a button's corner (the Input System says "Control+6").
                return action.GetBindingDisplayString(i, InputBinding.DisplayStringOptions.DontIncludeInteractions
                                                          | (asShipped ? InputBinding.DisplayStringOptions.IgnoreBindingOverrides : 0))
                    .Replace("Control", "Ctrl");
            }
        }

        return "";
    }

    // The names keys go by in the game's own words. The Input System names a key as the keyboard's layout does, so a Norwegian
    // keyboard put "Mellomrom" and "Tødler" into English lines (the UI review of 2026-12-07): the keys everyone knows by an English
    // name keep it, and a dead key shows the mark printed on it. A letter key shows what is printed on it (Å stays Å).
    private static readonly Dictionary<string, string> NamedKeys = new Dictionary<string, string>
    {
        { "<Keyboard>/space", "Space" }, { "<Keyboard>/enter", "Enter" }, { "<Keyboard>/numpadEnter", "Enter" },
        { "<Keyboard>/tab", "Tab" }, { "<Keyboard>/escape", "Esc" }, { "<Keyboard>/backspace", "Backspace" },
        { "<Keyboard>/leftShift", "Shift" }, { "<Keyboard>/rightShift", "Shift" }, { "<Keyboard>/shift", "Shift" },
        { "<Keyboard>/leftCtrl", "Ctrl" }, { "<Keyboard>/rightCtrl", "Ctrl" }, { "<Keyboard>/ctrl", "Ctrl" },
        { "<Keyboard>/leftAlt", "Alt" }, { "<Keyboard>/rightAlt", "Alt Gr" }, { "<Keyboard>/alt", "Alt" },
        { "<Keyboard>/capsLock", "Caps Lock" }, { "<Keyboard>/delete", "Del" }, { "<Keyboard>/insert", "Ins" },
        { "<Keyboard>/home", "Home" }, { "<Keyboard>/end", "End" }, { "<Keyboard>/pageUp", "PgUp" }, { "<Keyboard>/pageDown", "PgDn" },
    };

    private static readonly Dictionary<string, string> DeadKeys = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
    {
        { "Tødler", "¨" }, { "Trema", "¨" }, { "Diaeresis", "¨" }, { "Akutt", "´" }, { "Acute", "´" },
        { "Grav", "`" }, { "Grave", "`" }, { "Cirkumfleks", "^" }, { "Circumflex", "^" }, { "Tilde", "~" },
    };

    /// <summary>A key's label as shown: <paramref name="shown"/> (the Input System's, in the keyboard's language) in the game's words
    /// where it is a named key or a dead key. Pure, for tests.</summary>
    public static string Readable(string shown, string path)
    {
        if (!string.IsNullOrEmpty(path) && NamedKeys.TryGetValue(path, out string named))
        {
            return named;
        }

        return !string.IsNullOrEmpty(shown) && DeadKeys.TryGetValue(shown, out string mark) ? mark : shown;
    }

    /// <summary>A controller button's label for one binding (see <see cref="ControllerGlyphs"/>): the glyph, or the button's name.</summary>
    public static string PadLabel(InputAction action, int bindingIndex)
    {
        if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
        {
            return "";
        }

        InputBinding binding = action.bindings[bindingIndex];
        return ControllerGlyphs.For(binding.effectivePath, InputDevices.Family)
               ?? action.GetBindingDisplayString(bindingIndex, InputBinding.DisplayStringOptions.DontIncludeInteractions);
    }

    private static string PadLabel(InputAction action, bool asShipped)
    {
        InputBinding group = InputBinding.MaskByGroup(Gamepad);
        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding binding = action.bindings[i];
            if (binding.isComposite || !group.Matches(binding))
            {
                continue;
            }

            string glyph = ControllerGlyphs.For(asShipped ? binding.path : binding.effectivePath, InputDevices.Family);
            if (glyph != null)
            {
                return glyph;
            }
        }

        // Every pad button has a meaning: the companion is called with both bumpers together (PadChord), not a binding of its own.
        return action == CallCompanion ? PadChord.Label : "";
    }

    // Lookups are by name, and some actions are read every frame, so each is found once per asset.
    private static readonly Dictionary<string, InputAction> Found = new Dictionary<string, InputAction>();
    private static InputActionAsset foundIn;
    private static InputActionMap foundFirstMap;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        Found.Clear();
        foundIn = null;
        foundFirstMap = null;
        Suspended.Clear();
        Suspenders.Clear();
        PressedBy.Clear();
        playerKeysAll = false;
        PlayerKeysSome.Clear();
        KeptBy.Clear();
        KeysGoing = false;
        PlayerKeysTaken = null;
    }

    // Quiet when only looking: a key token's action is searched for in each map in turn.
    private static InputAction Find(string path, bool quiet = false)
    {
        InputActionAsset asset = InputSystem.actions;
        // The same asset can be given new maps (the Input System reloads the project-wide actions around Play and its test
        // fixture): actions cached from the old ones never resolve again, and every key label threw (TutorialTests after
        // InputActionsTests and a Play session, in a whole-suite run).
        InputActionMap first = asset != null && asset.actionMaps.Count > 0 ? asset.actionMaps[0] : null;
        if (asset != foundIn || first != foundFirstMap)
        {
            Found.Clear();
            foundIn = asset;
            foundFirstMap = first;
        }

        if (Found.TryGetValue(path, out InputAction cached))
        {
            return cached;
        }

        InputAction action = asset != null ? asset.FindAction(path) : null;
        if (action == null)
        {
            if (quiet)
            {
                return null;
            }

            Debug.LogError($"Input action \"{path}\" is missing: check the project-wide Input Actions asset (Project Settings › Input System Package).");
            return null;
        }

        Found[path] = action;
        return action;
    }

    private static InputActionMap Map(string name)
    {
        InputActionAsset asset = InputSystem.actions;
        InputActionMap map = asset != null ? asset.FindActionMap(name) : null;
        if (map == null)
        {
            Debug.LogError($"Input action map \"{name}\" is missing from the project-wide Input Actions asset.");
        }

        return map;
    }
}
