using TMPro;
using UnityEngine;

/// <summary>
/// One camera-facing marker above the player's nearby interaction target. Green means ready; red explains a missing
/// requirement; a soft white note (IInteractionNote) says something that isn't a problem, like "Come back when it's done". It observes the same target and readiness query used by the Interact key, without starting any work.
/// Authored as a child of PlayerArmature, so it follows the player's lifetime without scene-specific references.
/// Its images and text use always-on-top materials (Art/UI/Materials), so trees and buildings never hide it.
/// </summary>
[DisallowMultipleComponent]
public sealed class WorldInteractionIndicator : MonoBehaviour
{
    private const float RefreshInterval = 0.1f;

    [SerializeField] private CanvasGroup group;
    [SerializeField] private UnityEngine.UI.Image orb;
    [SerializeField] private UnityEngine.UI.Image halo;
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text status;
    [SerializeField] private Color readyColor = new Color(0.32f, 1f, 0.52f, 1f);
    [SerializeField] private Color blockedColor = new Color(1f, 0.3f, 0.25f, 1f);
    [Tooltip("For things that can't be used now but aren't a problem either, e.g. a quest giver waiting for you to finish.")]
    [SerializeField] private Color noteColor = new Color(0.85f, 0.87f, 0.92f, 1f);
    [Tooltip("Meters per canvas unit, independent of the player's scale.")]
    [SerializeField, Min(0.0001f)] private float unitSize = 0.012f;
    [Tooltip("Seconds to fade in when a target is found.")]
    [SerializeField, Min(0f)] private float fadeInTime = 0.15f;
    [Tooltip("Seconds to fade out when the target is lost.")]
    [SerializeField, Min(0f)] private float fadeOutTime = 0.25f;
    [Tooltip("Size the marker grows from while fading in, as a share of its full size.")]
    [SerializeField, Range(0.5f, 1f)] private float appearScale = 0.85f;
    [Tooltip("The prompt's size, times Unit Size: the user (2026-12-08) found it far too big (\"takes up way too much space\").")]
    [SerializeField, Range(0.3f, 1f)] private float compact = 0.7f;
    [Tooltip("Camera distance (metres) at and beyond which the prompt has its full size. Nearer, it shrinks with the distance, so it keeps " +
             "its size on screen instead of swelling as the view comes in (a close-up, the over-the-shoulder view).")]
    [SerializeField, Min(1f)] private float fullSizeFrom = 20f;
    [Tooltip("How see-through the dark plate behind the words is (0 = clear): the words stay solid.")]
    [SerializeField, Range(0f, 1f)] private float slateOpacity = 0.5f;

    private PlayerInteractor interactor;
    private PlayerStateMachine stateMachine;
    private Damageable health;
    private Camera viewCamera;
    private Vector3 localAnchor;
    private float nextRefreshAt = -1f;
    private Transform lastTarget;
    private float fade;

    public Interactable Target { get; private set; }
    public bool IsReady { get; private set; }

    private void Awake()
    {
        interactor = GetComponentInParent<PlayerInteractor>();
        stateMachine = GetComponentInParent<PlayerStateMachine>();
        health = GetComponentInParent<Damageable>();
        // A controller's button in the prompt is a sprite with a material of its own: the on-top copy, so trees don't hide it either.
        TMPro.TMP_SpriteAsset onTop = Resources.Load<TMPro.TMP_SpriteAsset>(ControllerGlyphs.SpriteAssetName + " On Top");
        if (onTop != null && status != null)
        {
            status.spriteAsset = onTop;
            // The glyph is a rich-text tag; the prefab's label had rich text off.
            status.richText = true;
        }

        // The UI review of 2026-12-07: "[E] Loot" sat at 16 under a 23-point name, small and grey (WoW, D4 and PoE2 make the key and
        // the verb the loudest part). Larger, still shrinking to fit a long reason.
        if (status != null)
        {
            status.enableAutoSizing = true;
            status.fontSizeMin = 14f;
            status.fontSizeMax = 23f;
        }
    }

    private void OnEnable()
    {
        nextRefreshAt = -1f;
        Hide();
        fade = 0f;
        lastTarget = null;
        SetFade(0f);
    }

    private void OnDisable()
    {
        Hide();
        fade = 0f;
        lastTarget = null;
        SetFade(0f);
    }

    private void LateUpdate()
    {
        viewCamera = viewCamera != null && viewCamera.isActiveAndEnabled ? viewCamera : Camera.main;
        if (interactor == null || !interactor.isActiveAndEnabled || (health != null && !health.IsAlive) || IsOccupied
            || (UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen) || viewCamera == null || KeeperView.IsOpen)
        {
            Hide();
        }
        else
        {
            if (Time.unscaledTime >= nextRefreshAt)
            {
                RefreshTarget();
                nextRefreshAt = Time.unscaledTime + RefreshInterval;
            }

            if (Target != null && !Target.isActiveAndEnabled)
            {
                Hide();
            }
        }

        // A lost target fades out where it stood, still showing its last name and status.
        bool visible = Target != null;
        if (visible)
        {
            lastTarget = Target.transform;
        }

        float duration = visible ? fadeInTime : fadeOutTime;
        float step = duration > 0f ? Time.unscaledDeltaTime / duration : 1f;
        fade = Mathf.MoveTowards(fade, visible ? 1f : 0f, step);
        if (fade <= 0f || lastTarget == null || viewCamera == null)
        {
            SetFade(0f);
            return;
        }

        transform.position = lastTarget.TransformPoint(localAnchor);
        transform.rotation = viewCamera.transform.rotation;
        ApplyScale(Mathf.Lerp(appearScale, 1f, Mathf.SmoothStep(0f, 1f, fade)));
        SetFade(viewCamera.WorldToViewportPoint(transform.position).z > 0f ? fade : 0f);
    }

    // At the oars, or at work on something: the player already knows what they are doing.
    private bool IsOccupied => interactor.Current != null || (stateMachine != null && stateMachine.IsAboard);

    private void SetFade(float value)
    {
        if (group != null)
        {
            group.alpha = value;
        }
    }

    // The name players know the thing by (IInteractionName on the object), else the object's name.
    /// <summary>What a prompt calls the thing: its own name for itself (a node's "Pine"), or its object's.</summary>
    public static string NameOf(Interactable target)
    {
        if (target.TryGetComponent(out IInteractionName named) && !string.IsNullOrEmpty(named.InteractionName))
        {
            return named.InteractionName;
        }

        return target.name.Replace("(Clone)", "").Replace('_', ' ').Trim();
    }

    private void RefreshTarget()
    {
        Interactable next = interactor.FindFocus();
        if (next != Target)
        {
            Target = next;
            if (Target != null)
            {
                localAnchor = Target.transform.InverseTransformPoint(FindAnchor(Target));
                SetText(title, NameOf(Target));
            }
        }

        if (Target == null)
        {
            IsReady = false;
            return;
        }

        bool working = interactor.Current == Target;
        string reason = null;
        IsReady = working || interactor.CanInteractWith(Target, out reason);
        bool note = !IsReady && Target.TryGetComponent(out IInteractionNote source) && source.IsNote;
        // Only out of reach, on a Contextual HUD (HudRules): its name in the soft colour and nothing more. "Move closer to interact" in
        // red sat over the portal from across the clearing (the HUD review of 2026-11-18); a real refusal still says what is missing.
        bool onlyFar = !IsReady && !working && reason == PlayerInteractor.TooFar && !HudRules.ShowsEverything;
        note |= onlyFar;
        Color color = IsReady ? readyColor : note ? noteColor : blockedColor;
        if (orb != null)
        {
            orb.color = color;
        }

        if (halo != null)
        {
            halo.color = new Color(color.r, color.g, color.b, 0.25f);
        }

        if (status != null)
        {
            status.color = ReadableStatusColor(color, UIStyle.Current.Text);
            if (working && Target.HoldOpen)
            {
                // A minigame runs on its own bar, so there is no share of the work to report.
                SetText(status, "Working...");
            }
            else if (working)
            {
                status.SetText("Working... {0:0}%", Target.Progress * 100f);
            }
            else if (IsReady)
            {
                string tap = Target.TryGetComponent(out IInteractionVerb verb) ? Keycap() + " " + verb.Verb : Keycap() + " Interact";
                // What holding the key does instead, when it does something else (a horse: hold to get on).
                string held = Target.TryGetComponent(out IInteractionHold hold) && Player.Current != null ? hold.HoldVerb(Player.Current.gameObject) : null;
                SetText(status, GameInput.WithRebinds(held != null ? tap + "   Hold " + Keycap() + " " + held : tap));
            }
            else
            {
                SetText(status, onlyFar ? "" : string.IsNullOrEmpty(reason) ? "Cannot interact." : reason);
            }
        }

        FitSlate();
    }

    private const float SlatePad = 12f;
    private UnityEngine.UI.Image slate;

    // The prompt's dark plate (always on top, as the words), fitted round the name and the key line: on blood, roofs and a lit
    // outline the bare words were hard to read (the UI review of 2026-12-07; WoW and D4 set theirs on a dark backing). Hearthline left
    // the prefab's slate off at a fixed size; it is lit here and sized to what is written.
    private void FitSlate()
    {
        if (slate == null)
        {
            Transform found = transform.Find("Slate");
            if (found == null || !found.TryGetComponent(out slate) || title == null)
            {
                return;
            }

            slate.gameObject.SetActive(true);
            slate.raycastTarget = false;
            var plate = slate.rectTransform;
            plate.anchorMin = plate.anchorMax = new Vector2(0.5f, 0.5f);
            plate.pivot = new Vector2(0f, 0.5f);
        }

        // Set each fit, so Slate Opacity can be tuned while playing.
        slate.color = new Color(0.06f, 0.05f, 0.04f, slateOpacity);
        RectTransform name = title.rectTransform;
        float left = name.anchoredPosition.x - name.rect.width * name.pivot.x;
        float wide = title.GetPreferredValues(title.text).x;
        bool line = status != null && !string.IsNullOrEmpty(status.text);
        if (line)
        {
            wide = Mathf.Max(wide, status.GetPreferredValues(status.text).x);
        }

        float top = name.anchoredPosition.y + name.rect.height * (1f - name.pivot.y);
        float bottom = line ? status.rectTransform.anchoredPosition.y - status.rectTransform.rect.height * status.rectTransform.pivot.y + 6f
                            : name.anchoredPosition.y - name.rect.height * name.pivot.y;
        var rect = slate.rectTransform;
        rect.sizeDelta = new Vector2(Mathf.Min(wide, name.rect.width + 60f) + SlatePad * 2f, top - bottom + 4f);
        rect.anchoredPosition = new Vector2(left - SlatePad, (top + bottom) * 0.5f);
    }

    // The key in the accent colour, bold, as the skill bar's keys (a highlight behind it, TMP's mark, doesn't draw with the prompt's
    // on-top material). A controller's button is a picture of the button already: as it was.
    private static string Keycap() =>
        ControllerGlyphs.IsGlyph(GameInput.KeyLabel(GameInput.Interact))
            ? "[{key:Interact}]"
            : "<color=" + UIStyle.Current.AccentHex + ">[{key:Interact}]</color>"; // no <b>: bold draws from another atlas, without the on-top material

    /// <summary>Keeps the state tint while making the words legible on the prompt's dark plate.</summary>
    public static Color ReadableStatusColor(Color signal, Color text) => Color.Lerp(signal, text, 0.55f);

    private void Hide()
    {
        Target = null;
        IsReady = false;
        nextRefreshAt = -1f;
    }

    private void ApplyScale(float factor)
    {
        Vector3 scale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        // Steady on screen as the view comes in: nearer than Full Size From, smaller in step with the distance (never below a third).
        float near = viewCamera != null ? Mathf.Clamp(Vector3.Distance(viewCamera.transform.position, transform.position) / fullSizeFrom, 0.33f, 1f) : 1f;
        float size = unitSize * compact * near * factor;
        transform.localScale = new Vector3(
            size / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            size / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
            size / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
    }

    private static Vector3 FindAnchor(Interactable target)
    {
        Collider[] parts = target.GetComponentsInChildren<Collider>();
        Bounds bounds = new Bounds(target.transform.position, Vector3.zero);
        bool found = false;
        foreach (Collider part in parts)
        {
            if (part == null || !part.enabled || part.isTrigger)
            {
                continue;
            }

            if (!found)
            {
                bounds = part.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(part.bounds);
            }
        }

        // Tall trees keep the marker at their trunk instead of losing it above the canopy. Something low (a body on the ground, a
        // dropped bundle) has it just over itself: lifted to 1.3 m it sat on the player's head beside it (the UI review of 2026-12-07).
        float baseY = target.transform.position.y;
        if (found && bounds.size.y < 0.8f)
        {
            return new Vector3(bounds.center.x, bounds.max.y + 0.35f, bounds.center.z);
        }

        return found
            ? new Vector3(bounds.center.x, Mathf.Clamp(bounds.max.y + 0.45f, baseY + 1.3f, baseY + 3f), bounds.center.z)
            : target.transform.position + Vector3.up * 1.5f;
    }

    private static void SetText(TMP_Text label, string text)
    {
        if (label != null && label.text != text)
        {
            label.text = text;
        }
    }
}
