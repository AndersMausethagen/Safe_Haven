using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Moves a HUD part pinned to a side of the screen in toward the middle on a screen wider than Options › Gameplay › HUD
/// Width (21:9 by default), so on an ultrawide screen the quest list, the Haven's bar and the minimap stay within reach of
/// the eye instead of the far edges (the UI review of 2026-12-07; WoW, D4 and PoE2 keep the HUD in a narrower middle). A
/// part pinned to the middle or stretched across is left as it is. On a 16:9 screen nothing moves.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class HudSideInset : MonoBehaviour
{
    private RectTransform self;
    private RectTransform canvas;
    private Vector2 home;
    private bool captured;
    private float written = float.NaN;

    /// <summary>The widest the HUD may be, as width over height (infinity: the whole screen).</summary>
    public static float WidestAspect
    {
        get
        {
            switch (GameOptions.HudWidth.Index)
            {
                case 1: return 21f / 9f;
                case 2: return 16f / 9f;
                default: return float.PositiveInfinity;
            }
        }
    }

    /// <summary>How far in a side-pinned part moves on a canvas of this size (0 when it is no wider than allowed).</summary>
    public static float InsetFor(Vector2 canvasSize, float widestAspect) =>
        float.IsInfinity(widestAspect) ? 0f : Mathf.Max(0f, (canvasSize.x - UIAspectLimit.WidthFor(canvasSize, widestAspect)) * 0.5f);

    /// <summary>Puts one on every child of <paramref name="root"/> that is pinned to a side, looking one level into a
    /// child stretched over the whole canvas (the shared Screen Canvas holds each HUD prefab that way, its panel inside).</summary>
    public static void OnSideChildren(Transform root)
    {
        foreach (Transform child in root)
        {
            if (!(child is RectTransform rect))
            {
                continue;
            }

            if (Side(rect) != 0)
            {
                Add(rect);
            }
            else if (rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one)
            {
                foreach (Transform inner in child)
                {
                    if (inner is RectTransform part && Side(part) != 0)
                    {
                        Add(part);
                    }
                }
            }
        }
    }

    private static void Add(RectTransform part)
    {
        if (!part.TryGetComponent(out HudSideInset _))
        {
            part.gameObject.AddComponent<HudSideInset>();
        }
    }

    // HUD parts told of (HudGivesWay.Register, from their Awake) and the frame they were: looked over two frames on, when what they
    // build in code (their Start, a Create after Awake) is there. The review of 2026-12-07: the inset was only put on the three parts
    // that asked for it, so the party list, the raid's lines and anything made later stayed at the far edges.
    private static readonly List<(Component part, int frame)> pending = new List<(Component, int)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPending() => pending.Clear();

    /// <summary>A HUD part made: its side-pinned panels move in with the HUD width once it is built.</summary>
    public static void Later(Component part)
    {
        if (part != null)
        {
            pending.Add((part, Time.frameCount));
        }
    }

    /// <summary>Puts the inset on the parts told of two or more frames ago (HudGivesWay runs it every frame).</summary>
    public static void ApplyPending()
    {
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            (Component part, int frame) = pending[i];
            if (part == null)
            {
                pending.RemoveAt(i);
            }
            else if (Time.frameCount - frame >= 2)
            {
                pending.RemoveAt(i);
                if (part.transform is RectTransform own && Side(own) != 0)
                {
                    Add(own);
                }
                else
                {
                    OnSideChildren(part.transform);
                }
            }
        }
    }

    // +1 pinned to the left edge, -1 to the right, 0 in the middle or stretched.
    private static int Side(RectTransform rect) => rect.anchorMax.x <= 0.01f ? 1 : rect.anchorMin.x >= 0.99f ? -1 : 0;

    private void LateUpdate()
    {
        if (self == null)
        {
            self = (RectTransform)transform;
            Canvas root = GetComponentInParent<Canvas>();
            canvas = root != null ? (RectTransform)root.rootCanvas.transform : null;
        }

        if (canvas == null)
        {
            return;
        }

        if (!captured)
        {
            home = self.anchoredPosition;
            captured = true;
        }

        float inset = InsetFor(canvas.rect.size, WidestAspect) * Side(self);
        if (inset != written)
        {
            written = inset;
            self.anchoredPosition = home + new Vector2(inset, 0f);
        }
    }
}
