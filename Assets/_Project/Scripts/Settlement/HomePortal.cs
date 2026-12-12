using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The portal at the heart of Safe Haven (GDD §1.1, §6.1): the old stones that dropped the player here, and what protects the clearing.
/// The player wakes and revives beside it (put a PlayerArrivalPoint "HomePortal" next to it), its ward is the area where the player may
/// build (BuildPlacer asks Contains), and using it opens the one menu for all of it: what it says (the line for the active First Days
/// quest, so it guides the player one step at a time), planning a raid and everything else RaidPortal offers, strengthening the ward with
/// Purified Essence (GDD §6.4), Portal Sparks at its CraftingStation and, when the ward is weakening, the defense against a breach (GDD §6.6).
/// <para>
/// Where it belongs: on the portal in Safe Haven, beside its RaidPortal and a CraftingStation with Opens When Used off, next to an
/// Interactable that doesn't deactivate on completion. The ward radius and upgrade costs live in SettlementSettings; the ward level in
/// SettlementState; the ring shows the ward. The portal is the ward and the voice; what its menu offers is <see cref="HomePortalMenu"/>.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.ItsChoicesDecide, "the portal talks to a visitor; its raids and the Haven's work are the host's")]
public sealed class HomePortal : MonoBehaviour, IArea, IBuildArea
{
    /// <summary>What the portal says while a quest is active, so it points the way one step at a time.</summary>
    [System.Serializable]
    public struct QuestWhisper
    {
        public QuestDefinition quest;
        [TextArea(2, 5)] public string text;
        [Tooltip("Optional: the first time the player uses the portal during this quest, this Quest Event is raised instead of the menu opening. A Story Script listens for it (When Quest Event) and has the conversation; it raises Talked Event if a quest waits for that.")]
        public GameEventDefinition moment;
    }

    [Tooltip("What the portal says while each quest is active. The last active one in the list speaks first, so the main story goes last; Listen goes through the others. When none is active, it whispers the lines below.")]
    [SerializeField] private QuestWhisper[] questWhispers = System.Array.Empty<QuestWhisper>();
    [Tooltip("What the portal whispers when no quest whisper applies, one line per listen, in order.")]
    [SerializeField, TextArea(2, 5)] private string[] whispers =
    {
        "Warmth stirs in the old stone. <i>Little one... you are safe here, inside my light. But my strength is thin.</i>",
        "<i>Gather what the clearing offers. Wood, stone, berries, water. Build a fire, and a table to work at.</i>",
        "<i>Three stones still hold my light, choked by cursed roots. Free them, and I may wake.</i>",
        "<i>Beyond me the forest is sick. Go, take what you need, and come home before the way closes.</i>",
    };
    [Tooltip("For quests: what finishing a conversation at the portal counts as (Talk To), e.g. the Portal Quest Target.")]
    [SerializeField, QuestIdentity] private QuestTargetDefinition questTarget;

    /// <summary>What talking to the portal counts as for quests (Talk To).</summary>
    public QuestTargetDefinition QuestTarget => questTarget;
    [Tooltip("A story moment of its own, raised when a conversation with the portal ends. Optional: Talk To objectives need none.")]
    [SerializeField, RaisedByGame] private GameEventDefinition talkedEvent;
    [Tooltip("What is heard when it speaks: its whispers here, and the same sound on its lines in story graphs. Optional.")]
    [SerializeField] private SoundDefinition voice;
    [Tooltip("Draws the edge of the ward. Optional.")]
    [SerializeField] private LineRenderer wardRing;
    [SerializeField, Min(8)] private int ringSegments = 96;
    [Tooltip("The menu closes when the player walks further than this, in meters.")]
    [SerializeField, Min(1f)] private float menuRange = 7f;
    [Tooltip("How far from the portal building is open in a scene whose map has no Haven region (no World Atlas).")]
    [SerializeField, Min(10f)] private float buildReach = 165f;
    [Tooltip("The most the ground may rise or fall across a building's footprint, in metres: more is too uneven to build on.")]
    [SerializeField, Min(0.05f)] private float buildUnevenness = 0.5f;

    private WorldAtlas atlas;
    private WorldAtlas.Region homeRegion;
    private bool atlasRead;

    private Interactable interactable;
    private RaidPortal raid;
    private CraftingStation station;
    private HomePortalMenu menu;
    private int whisperIndex;
    private int questLineIndex;
    private readonly List<string> questLines = new List<string>();
    private Coroutine visit;

    /// <summary>The portal in the loaded scene, or null outside Safe Haven.</summary>
    public static HomePortal Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    /// <summary>How far from the portal the player may build, at the current ward level.</summary>
    public float WardRadius => SettlementSettings.Current.WardRadiusAt(GameSession.Here.WardLevel)
        + HavenSettings.Current.WardBonusAt(GameSession.Here.HavenRank)
        - (GameSession.Here.WardStrain > 0 ? WardBreachSettings.Current.StrainRadius : 0f);

    /// <summary>True when a point (and a margin around it, such as a building's size) is inside the ward.</summary>
    public bool Contains(Vector3 position, float margin = 0f)
    {
        Vector3 offset = position - transform.position;
        offset.y = 0f;
        return offset.magnitude + margin <= WardRadius;
    }

    bool IArea.Contains(Vector3 position) => Contains(position);

    // ----- Building (IBuildArea): anywhere in the Haven's own land (its region on the map), on the ground as it lies -----

    /// <summary>
    /// True where the player may build: anywhere in the Haven's own region on the map (its meadows, the region the portal stands
    /// in), and always inside the ward. Without a map, within Build Reach of the portal.
    /// </summary>
    public bool InBuildLand(Vector3 position)
    {
        if (Contains(position))
        {
            return true;
        }

        ReadAtlas();
        if (homeRegion != null)
        {
            return atlas.RegionAt(position) == homeRegion;
        }

        Vector3 offset = position - transform.position;
        offset.y = 0f;
        return offset.magnitude <= buildReach;
    }

    /// <summary>What the land the player builds on is called (Haven Meadows).</summary>
    public string BuildLandName
    {
        get
        {
            ReadAtlas();
            return homeRegion != null && !string.IsNullOrEmpty(homeRegion.name) ? homeRegion.name : "the Haven's meadows";
        }
    }

    private void ReadAtlas()
    {
        if (atlasRead)
        {
            return;
        }

        atlasRead = true;
        atlas = WorldAtlas.For(gameObject.scene.name);
        homeRegion = atlas != null ? atlas.RegionAt(transform.position) : null;
    }

    string IBuildArea.WhyClosed => null;
    string IBuildArea.Guidance => $"Build anywhere in {BuildLandName}. Inside the portal's ward ({WardRadius:0} m) it is safe at night. ";
    bool IBuildArea.AllowsChanges => true;
    float IBuildArea.GroundHeight => transform.position.y;

    IEnumerable<BuildingDefinition> IBuildArea.Buildable(PlayerCrafting crafting)
    {
        foreach (BuildingDefinition building in crafting.Buildings)
        {
            if (building != null && building.ShowInBuildMenu && crafting.IsKnown(building) && BuildingUnlocks.IsOpen(building))
            {
                yield return building;
            }
        }
    }

    // The ground under the pointer: the terrain as it lies (the meadows rise and fall), else the portal's level.
    bool IBuildArea.TryGetGroundPoint(Camera view, out Vector3 point)
    {
        if (CameraPointer.TryGetRay(view, out Ray ray) && Terrains.RaycastLand(ray, 600f, out RaycastHit hit))
        {
            point = hit.point;
            return true;
        }

        return CameraPointer.TryGetPointOnPlane(view, new Plane(Vector3.up, transform.position), out point);
    }

    Vector3 IBuildArea.OnGround(Vector3 point) => OnGround(point);

    private Vector3 OnGround(Vector3 point)
    {
        if (Terrains.LandHeight(point, out float height))
        {
            point.y = height;
        }

        return point;
    }

    // In the Haven's land, out of the water, and on ground level enough for the footprint (its corners and middle).
    string IBuildArea.CheckSpot(FootprintRect footprint, Vector3 point)
    {
        Vector2 x = footprint.AxisX * footprint.HalfSize.x;
        Vector2 z = footprint.AxisZ * footprint.HalfSize.y;
        float highest = float.MinValue, lowest = float.MaxValue;
        for (int corner = 0; corner < 5; corner++)
        {
            Vector2 at = corner == 4 ? footprint.Center : footprint.Center + ((corner & 1) == 0 ? x : -x) + ((corner & 2) == 0 ? z : -z);
            Vector3 spot = OnGround(new Vector3(at.x, point.y, at.y));
            if (!InBuildLand(spot))
            {
                return $"Outside {BuildLandName}. Build nearer home.";
            }

            // Looked for from a little over the ground, so a deep pond's bed is under its water too.
            if (WaterSurface.At(spot + Vector3.up * 1.5f, 3.5f, out float surface) != null && surface > spot.y + 0.05f)
            {
                return "Not in the water.";
            }

            highest = Mathf.Max(highest, spot.y);
            lowest = Mathf.Min(lowest, spot.y);
        }

        return highest - lowest > buildUnevenness ? "The ground is too uneven here: find flatter ground." : null;
    }

    string IBuildArea.CheckBuilding(BuildingDefinition building) => null;

    private void Awake()
    {
        if (!TryGetComponent(out HavenProgress _))
        {
            gameObject.AddComponent<HavenProgress>();
        }

        // Who lives in which house and works where, and the paths drawn between them (Docs/BuildingSystemResearch.md §3.4).
        if (!TryGetComponent(out HavenHomes _))
        {
            gameObject.AddComponent<HavenHomes>();
        }

        if (!TryGetComponent(out HavenPaths _))
        {
            gameObject.AddComponent<HavenPaths>();
        }

        // Its lights and motes grow with its tier (Docs/BaseProgressionReview_2026-12-08.md R2).
        if (!TryGetComponent(out PortalTierLook _))
        {
            gameObject.AddComponent<PortalTierLook>();
        }

        // The people gather here for a milestone (HavenMilestones).
        if (!TryGetComponent(out HavenCelebration _))
        {
            gameObject.AddComponent<HavenCelebration>();
        }

        if (!TryGetComponent(out Yards _))
        {
            gameObject.AddComponent<Yards>();
        }

        if (!TryGetComponent(out ResidentBuilders _))
        {
            gameObject.AddComponent<ResidentBuilders>();
        }

        if (!TryGetComponent(out Footpaths _))
        {
            gameObject.AddComponent<Footpaths>();
        }

        // The Keeper's view: running the Haven from above (Docs/ColonyModeResearch_2026-11-21.md). Only where the Haven is.
        if (!TryGetComponent(out KeeperView _))
        {
            gameObject.AddComponent<KeeperView>();
        }

        // Plans laid out before their materials are home, paid when the chests hold them (the Keeper's view).
        if (!TryGetComponent(out BuildPlans _))
        {
            gameObject.AddComponent<BuildPlans>();
        }

        // Wishes for a home, thanked for when met (the Keeper's view).
        if (!TryGetComponent(out HomeWishes _))
        {
            gameObject.AddComponent<HomeWishes>();
        }

        // Small scenes between friends in their free time (the Keeper's view, the people).
        if (!TryGetComponent(out SmallScenes _))
        {
            gameObject.AddComponent<SmallScenes>();
        }

        // Tidings: small things from the tales and the Haven's own troubles, now and then (HavenTidings).
        if (!TryGetComponent(out HavenTidingsDirector _))
        {
            gameObject.AddComponent<HavenTidingsDirector>();
        }

        interactable = GetComponent<Interactable>();
        raid = GetComponent<RaidPortal>();
        station = GetComponent<CraftingStation>();
        Current = this;
        BuildArea.Enter(this);
    }

    private void OnEnable()
    {
        interactable.Completed.AddListener(OnUsed);
        GameSession.Here.Changed += DrawWard;
        DrawWard();
    }

    private void OnDisable()
    {
        interactable.Completed.RemoveListener(OnUsed);
        GameSession.Here.Changed -= DrawWard;
    }

    private void OnDestroy()
    {
        BuildArea.Leave(this);
        if (Current == this)
        {
            Current = null;
        }
    }

    /// <summary>
    /// Its window from the Keeper's view (raids, the ward, the portal's tier) at any distance. A moment it has to tell (a story beat) is
    /// told in person: the player is asked to come to it instead.
    /// </summary>
    public void OpenFromAfar(GameObject user)
    {
        if (user == null)
        {
            return;
        }

        if (PendingMoment() != null)
        {
            GameMessages.Post("The portal has something to tell you: go to it.", MessageKind.Info);
            return;
        }

        if (raid != null && !raid.IsRepaired)
        {
            GameMessages.Post("The portal sleeps. Waking it is done by its side.", MessageKind.Info);
            return;
        }

        menu ??= new HomePortalMenu(this, raid, station);
        // Not talked to: looking over its window from the view is no visit (quest deeds that ask for one stay in person).
        PortalWindow.Show(() => menu.Build(user, fromAfar: true), user, transform, float.PositiveInfinity);
    }

    private void OnUsed()
    {
        GameObject user = interactable.Interactor;
        GameEventDefinition moment = PendingMoment();
        if (moment != null)
        {
            TellMoment(moment, user);
            return;
        }

        OpenWindow(user, true);
    }

    private void OpenWindow(GameObject user, bool speaks)
    {
        questLineIndex = 0;
        if (speaks)
        {
            Speak();
        }

        // Raised when the conversation ends, so the next quest doesn't appear while the portal is still speaking.
        menu ??= new HomePortalMenu(this, raid, station);
        // Its own window (PortalWindow: its painting, its words, what it offers), not the plain menu.
        PortalWindow.Show(() => menu.Build(user), user, transform, menuRange, () => RaiseTalked(user));
    }

    // A story moment at the portal, and the rest of the visit after it: what it can tell next is offered while the player still
    // stands here, rather than asking them to walk off and be called back (Docs/AfterHeartrootAndKeepersView_2026-12-12.md §3).
    private void TellMoment(GameEventDefinition moment, GameObject user)
    {
        QuestDefinition quest = null;
        foreach (QuestWhisper whisper in questWhispers)
        {
            if (whisper.moment == moment)
            {
                quest = whisper.quest;
            }
        }

        GameEvents.Raise(moment, user);
        if (visit != null)
        {
            StopCoroutine(visit);
        }

        visit = quest != null && isActiveAndEnabled ? StartCoroutine(GoOnWithVisit(quest, user)) : null;
    }

    private IEnumerator GoOnWithVisit(QuestDefinition told, GameObject user)
    {
        var moment = new WaitForSeconds(0.25f);
        while (GameSession.Quests.StatusOf(told) != QuestStatus.Completed)
        {
            yield return moment;
            if (!StillHere(user))
            {
                visit = null;
                yield break;
            }
        }

        // The last line heard out, and a breath after it.
        while (DialogueBox.IsSpeakingImportantly)
        {
            yield return moment;
        }

        yield return new WaitForSeconds(VisitBreath);
        visit = null;
        bool busy = UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen;
        if (StillHere(user) && !busy && !DialogueBox.IsSpeakingImportantly && !MonsterAI.AnyHuntingPlayerSide() && CanTell(out _, out _))
        {
            // Without its voice: it has just spoken, and what it can tell next stands as a choice.
            OpenWindow(user, false);
        }
    }

    private const float VisitBreath = 1f;

    private bool StillHere(GameObject user) =>
        user != null && (user.transform.position - transform.position).sqrMagnitude <= menuRange * menuRange;

    /// <summary>
    /// What the portal can tell next when asked (its window offers it): the moment of a quest the story gives at the portal
    /// (QuestStart.ByQuestGiver) whose prerequisites are done, also when the quest has begun some other way while the window stood open.
    /// False when there is none, and in a friend's Haven.
    /// </summary>
    public bool CanTell(out QuestDefinition quest, out GameEventDefinition moment)
    {
        quest = null;
        moment = null;
        return !HavenVisit.InHostsHaven && TryFindOffer(questWhispers, GameSession.Quests, out quest, out moment);
    }

    /// <summary>The offer among <paramref name="whispers"/>, the last in the list first as with everything the portal says. Plain, for
    /// tests.</summary>
    public static bool TryFindOffer(IReadOnlyList<QuestWhisper> whispers, QuestLog log, out QuestDefinition quest, out GameEventDefinition moment)
    {
        for (int i = whispers.Count - 1; i >= 0; i--)
        {
            QuestWhisper whisper = whispers[i];
            // Only a quest that waits for another: one with nothing before it is started by its own story, at its own time.
            if (whisper.quest != null && whisper.moment != null && whisper.quest.Start == QuestStart.ByQuestGiver && whisper.quest.Prerequisites.Count > 0
                && (log.StatusOf(whisper.quest) == QuestStatus.Active
                    || (log.StatusOf(whisper.quest) == QuestStatus.NotStarted && log.PrerequisitesMet(whisper.quest) && !log.IsClosed(whisper.quest)))
                && !log.HasHappened(whisper.moment))
            {
                quest = whisper.quest;
                moment = whisper.moment;
                return true;
            }
        }

        quest = null;
        moment = null;
        return false;
    }

    /// <summary>Tells what <see cref="CanTell"/> offers: its quest starts, and the story listening for the moment has the conversation.</summary>
    public void TellNext(GameObject user)
    {
        if (!CanTell(out QuestDefinition quest, out GameEventDefinition moment))
        {
            return;
        }

        if (GameSession.Quests.StatusOf(quest) == QuestStatus.Active
            || (QuestManager.Current != null && QuestManager.Current.TryStartQuest(quest, out _)))
        {
            TellMoment(moment, user);
        }
    }

    private void RaiseTalked(GameObject user)
    {
        // A friend's portal: what this player's own portal has to tell them (a quest's Talk To) waits for their own Haven.
        if (HavenVisit.InHostsHaven)
        {
            return;
        }

        QuestDeeds.Raise(GameEventKind.Talked, questTarget, user);
        if (talkedEvent != null)
        {
            GameEvents.Raise(talkedEvent, user);
        }
    }

    /// <summary>The story moment waiting for the player to use the portal, or null. It plays once, and only in the player's own
    /// Haven: a visitor's stories don't play in a friend's (StoryScript), so there it would be spent with nothing said.</summary>
    private GameEventDefinition PendingMoment()
    {
        if (HavenVisit.InHostsHaven)
        {
            return null;
        }

        for (int i = questWhispers.Length - 1; i >= 0; i--)
        {
            QuestWhisper whisper = questWhispers[i];
            if (whisper.quest != null && whisper.moment != null && GameSession.Quests.StatusOf(whisper.quest) == QuestStatus.Active
                && !GameSession.Quests.HasHappened(whisper.moment))
            {
                return whisper.moment;
            }
        }

        return null;
    }

    /// <summary>The portal's lines for the quests the player is on, the one that speaks first at the front (the last in
    /// the list: the main story). Empty when no quest whisper applies. The list is reused: read it, don't keep it.</summary>
    private List<string> QuestLines()
    {
        questLines.Clear();
        for (int i = questWhispers.Length - 1; i >= 0; i--)
        {
            QuestWhisper whisper = questWhispers[i];
            if (whisper.quest != null && !string.IsNullOrEmpty(whisper.text) && GameSession.Quests.StatusOf(whisper.quest) == QuestStatus.Active)
            {
                questLines.Add(whisper.text);
            }
        }

        return questLines;
    }

    /// <summary>What the portal says now: its line for a quest the player is on (the story's step first), or one of its
    /// whispers; null when it has nothing.</summary>
    public string SpokenLine()
    {
        List<string> lines = QuestLines();
        if (lines.Count > 0)
        {
            return lines[questLineIndex % lines.Count];
        }

        return whispers.Length > 0 ? whispers[Mathf.Clamp(whisperIndex, 0, whispers.Length - 1)] : null;
    }

    /// <summary>True when it has more to say: a line for another quest the player is on, or more whispers when no quest has one.</summary>
    public bool HasMoreToSay
    {
        get
        {
            int lines = QuestLines().Count;
            return lines > 1 || (lines == 0 && whispers.Length > 1);
        }
    }

    /// <summary>Its next line, aloud: the next open quest's, or its next whisper.</summary>
    public void SayNext()
    {
        int lines = QuestLines().Count;
        if (lines > 1)
        {
            questLineIndex = (questLineIndex + 1) % lines;
        }
        else if (lines == 0 && whispers.Length > 0)
        {
            whisperIndex = (whisperIndex + 1) % whispers.Length;
        }

        Speak();
    }

    // Its line in its recorded voice when it has one (VoiceBank, under the name its story lines use), else the sound of
    // its voice without words.
    private void Speak()
    {
        if (!VoicePlayer.Say(SpeakerName, SpokenLine()))
        {
            AudioManager.Play(voice, transform.position);
        }
    }

    /// <summary>The name the portal's lines are spoken under, in its menu and in story graphs alike.</summary>
    public const string SpeakerName = "The Portal";

    private void DrawWard()
    {
        if (wardRing == null)
        {
            return;
        }

        float radius = WardRadius;
        wardRing.useWorldSpace = true;
        wardRing.loop = true;
        wardRing.positionCount = ringSegments;
        Vector3 center = transform.position + Vector3.up * 0.06f;
        for (int i = 0; i < ringSegments; i++)
        {
            float angle = i * Mathf.PI * 2f / ringSegments;
            wardRing.SetPosition(i, center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
        }
    }
}
