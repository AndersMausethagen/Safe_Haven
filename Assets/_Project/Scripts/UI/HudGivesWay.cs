using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The HUD gives way to windows: while a window covers the screen (any but a conversation), the vitals, quest tracker,
/// noise meter, day line, skill bar, minimap, camp line and the rest fade out, and come back when it closes. Drawn over
/// windows, they covered their foot and sides (the user's workshop picture, 2026-11-13). Messages stay: they answer what
/// is done in a window ("Not enough materials").
/// <para>Each HUD part is moved into a holder of its own with a CanvasGroup (a part's own group runs its own showing and
/// hiding, and an object takes only one), stretched over its canvas so nothing moves. A part that shares a canvas with
/// windows is held alone; one with its own canvas has everything on that canvas held. Parts made later (built in code
/// when first needed) are held as they appear. Runs by itself from the first scene.</para>
/// <para>Each HUD part tells of itself as it is made (<see cref="Register"/>, from its Awake). Messages (MessageFeedView) and the
/// player's own item bar don't, on purpose, nor the skill bar, which stays up beside the bag and the character sheet so the player
/// sees what they put on it (SkillBarView fades itself). Until 2026-11-28 the parts were searched for over the whole scene, 15 types
/// once a second while any window was open: 77 ms each time in the Haven (27,000 scripts), a hitch every second under every window
/// (the user's playtest: "very low framerate with the Cauldron window open").</para>
/// </summary>
public sealed class HudGivesWay : MonoBehaviour
{
    private const string HolderName = "HUD Gives Way";
    private const float FadeSpeed = 7f;
    private const float ScanSeconds = 1f;

    // HUD parts made and not yet held: held at the next look under a window, when the windows they may share a canvas with exist.
    private static readonly List<Component> waiting = new List<Component>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        waiting.Clear();
        madeSince = false;
    }

    /// <summary>A HUD part, made: it fades out while a window covers the screen. Called from the part's Awake.</summary>
    public static void Register(Component part)
    {
        if (part != null && !waiting.Contains(part))
        {
            waiting.Add(part);
            madeSince = true;
            HudSideInset.Later(part); // and within the HUD width on an ultrawide screen
        }
    }

    // A part was made since the last look: the next frame under a window looks (one not yet on a canvas waits for the next second).
    private static bool madeSince;

    private readonly List<CanvasGroup> holders = new List<CanvasGroup>();
    // The HUD's own canvases, held whole: looked over again under a window for what they made since (markers, notices).
    private readonly List<RectTransform> ownCanvases = new List<RectTransform>();
    // Per look: whether a root canvas holds windows (searching the shared UI root for one, part by part, was most of a look).
    private readonly Dictionary<Canvas, bool> sharesWithWindows = new Dictionary<Canvas, bool>();
    private float shown = 1f;
    private float written = -1f;
    private int writtenTo = -1;
    private float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var host = new GameObject("HUD Gives Way");
        host.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(host);
        host.AddComponent<HudGivesWay>();
    }

    /// <summary>True while a window covers the screen, so the HUD stands aside (a conversation doesn't), and while the Keeper's view
    /// is open: the character's vitals, bars and tracker are for playing them, and the view shows its own strip.</summary>
    public static bool Covered
    {
        get
        {
            UIStateManager ui = UIStateManager.Current;
            // Nor a body's loot alone: a quick look in the middle of the screen, and the fight may go on (the UI review of 2026-12-07:
            // the vitals and the minimap vanished while looting; WoW keeps its HUD up behind its loot window).
            return (ui != null && ui.IsAnyWindowOpen && !ui.OnlyOpen(UIWindowId.Dialogue) && !ui.OnlyOpen(UIWindowId.Loot)) || KeeperView.IsOpen;
        }
    }

    private void Update()
    {
        HudSideInset.ApplyPending();

        // The parts are only held while a window covers the HUD (new ones the moment they come, the HUD's own canvases the
        // moment one opens, then every second): uncovered, a part not yet held shows as it is, which is what showing means. And
        // by then the windows a part may share its canvas with are there, which decides how it is held.
        bool covered = Covered;
        if (!covered)
        {
            nextScan = 0f;
        }
        else if (madeSince || Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + ScanSeconds;
            madeSince = false;
            Look();
        }

        shown = Mathf.MoveTowards(shown, covered ? 0f : 1f, Time.unscaledDeltaTime * FadeSpeed);
        if (shown == written && holders.Count == writtenTo)
        {
            return;
        }

        for (int i = holders.Count - 1; i >= 0; i--)
        {
            if (holders[i] == null)
            {
                holders.RemoveAt(i);
                continue;
            }

            holders[i].alpha = shown;
            holders[i].blocksRaycasts = shown > 0.5f;
        }

        written = shown;
        writtenTo = holders.Count;
    }

    private void Look()
    {
        sharesWithWindows.Clear();
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            Component part = waiting[i];
            if (part == null)
            {
                waiting.RemoveAt(i);
                continue;
            }

            // Made in code and not yet put on its canvas: held at a later look.
            if (part.GetComponentInParent<Canvas>(true) is Canvas canvas)
            {
                Hold(part.transform, canvas.rootCanvas);
                waiting.RemoveAt(i);
            }
        }

        for (int i = ownCanvases.Count - 1; i >= 0; i--)
        {
            if (ownCanvases[i] == null)
            {
                ownCanvases.RemoveAt(i);
                continue;
            }

            HoldCanvas(ownCanvases[i]);
        }
    }

    private void Hold(Transform part, Canvas root)
    {
        var rootRect = (RectTransform)root.transform;
        if (!sharesWithWindows.TryGetValue(root, out bool shared))
        {
            shared = root.GetComponentInChildren<UIWindow>(true) != null;
            sharesWithWindows[root] = shared;
        }
        if (!shared)
        {
            HoldCanvas(rootRect);
            return;
        }

        if (IsHeld(part))
        {
            return;
        }

        RectTransform holder = MakeHolder(rootRect);
        {
            // Only this part: its own branch under the canvas, where the windows are too.
            Transform branch = part;
            while (branch.parent != null && branch.parent != rootRect)
            {
                branch = branch.parent;
            }

            if (branch.parent != rootRect || IsHeld(branch))
            {
                Destroy(holder.gameObject);
                return;
            }

            holder.SetSiblingIndex(branch.GetSiblingIndex());
            branch.SetParent(holder, false);
        }

        holders.Add(holder.GetComponent<CanvasGroup>());
    }

    // A canvas of its own: one holder for everything on it, and whatever it makes later (markers, notices) is moved in
    // at the next look.
    private void HoldCanvas(RectTransform root)
    {
        Transform existing = root.Find(HolderName);
        RectTransform holder = existing != null ? (RectTransform)existing : MakeHolder(root);
        if (existing == null)
        {
            holders.Add(holder.GetComponent<CanvasGroup>());
        }

        if (!ownCanvases.Contains(root))
        {
            ownCanvases.Add(root);
        }

        var loose = new List<Transform>();
        foreach (Transform child in root)
        {
            if (child != holder)
            {
                loose.Add(child);
            }
        }

        foreach (Transform child in loose)
        {
            child.SetParent(holder, false);
        }
    }

    private static bool IsHeld(Transform part)
    {
        for (Transform t = part; t != null; t = t.parent)
        {
            if (t.name == HolderName)
            {
                return true;
            }
        }

        return false;
    }

    private static RectTransform MakeHolder(RectTransform canvas)
    {
        var holder = (RectTransform)new GameObject(HolderName, typeof(RectTransform), typeof(CanvasGroup)).transform;
        holder.SetParent(canvas, false);
        holder.anchorMin = Vector2.zero;
        holder.anchorMax = Vector2.one;
        holder.offsetMin = holder.offsetMax = Vector2.zero;
        holder.gameObject.layer = canvas.gameObject.layer;
        var group = holder.GetComponent<CanvasGroup>();
        group.interactable = true;
        return holder;
    }
}
