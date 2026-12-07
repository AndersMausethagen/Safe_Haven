using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A small label over each body with loot near the player once a fight is over (the UI review of 2026-12-07: a glowing body said
/// nothing of what it held until the player stood on it; D4 and PoE2 put a label on every drop near): its name in the colour of its
/// best find, and the pictures of up to three of its finds, best first. Not on the body the interaction prompt already names, not in
/// a fight (HudRules.InAFight), not under a window. Only reads LootableRemains.All.
/// <para>Where it belongs: on the player, beside the station bars (PlayerInputHandler); it makes its own canvas, under the HUD.</para>
/// </summary>
public sealed class BodyLootLabels : MonoBehaviour
{
    private const float Reach = 12f;
    private const float AboveBody = 0.7f;
    private const int MostLabels = 8;
    private const int MostPictures = 3;
    private const float Picture = 22f;
    private const float LookSeconds = 0.25f;

    private sealed class Label
    {
        public RectTransform Root;
        public Image Shade;
        public TMP_Text Name;
        public readonly Image[] Pictures = new Image[MostPictures];
    }

    private readonly List<Label> labels = new List<Label>();
    private readonly List<LootableRemains> shown = new List<LootableRemains>();
    private readonly List<ItemStack> finds = new List<ItemStack>();
    private RectTransform area;
    private GameObject root;
    private WorldInteractionIndicator marker;
    private float nextLook;

    /// <summary>The one on the player, made the first time.</summary>
    public static BodyLootLabels For(GameObject player) =>
        player.TryGetComponent(out BodyLootLabels labels) ? labels : player.AddComponent<BodyLootLabels>();

    private void Awake()
    {
        root = new GameObject("Body Loot Labels", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Under the HUD, as the station bars: a label in the world never covers the quest list or the vitals.
        canvas.sortingOrder = 2;
        UIRoot.ConfigureScaler(root.GetComponent<CanvasScaler>());
        area = (RectTransform)root.transform;
    }

    private void OnDestroy()
    {
        if (root != null)
        {
            Destroy(root);
        }
    }

    private void OnDisable()
    {
        foreach (Label label in labels)
        {
            if (label.Root != null)
            {
                label.Root.gameObject.SetActive(false);
            }
        }
    }

    private void LateUpdate()
    {
        Camera view = Camera.main;
        bool quiet = view != null && !HudRules.InAFight && !(UIStateManager.Current != null && UIStateManager.Current.IsAnyWindowOpen);
        if (Time.unscaledTime >= nextLook)
        {
            nextLook = Time.unscaledTime + LookSeconds;
            Gather(quiet);
        }

        int used = 0;
        taken.Clear();
        for (int i = 0; quiet && i < shown.Count; i++)
        {
            LootableRemains body = shown[i];
            if (body == null || body.IsEmpty)
            {
                continue;
            }

            Vector3 screen = view.WorldToScreenPoint(body.Position + Vector3.up * AboveBody);
            if (screen.z <= 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, null, out Vector2 local))
            {
                continue;
            }

            Label label = LabelAt(used++);
            label.Root.gameObject.SetActive(true);
            Fill(label, body);
            label.Root.anchoredPosition = Clear(local, label.Shade.rectTransform.sizeDelta.x);
        }

        for (int i = used; i < labels.Count; i++)
        {
            labels[i].Root.gameObject.SetActive(false);
        }
    }

    private readonly List<Rect> taken = new List<Rect>();

    // Stepped up until clear of the station bars and the labels already placed this frame (bodies close together, a body by the
    // altar: they were drawn one over the other).
    private Vector2 Clear(Vector2 local, float width)
    {
        var mine = new Rect(local.x - width * 0.5f, local.y, width, 36f);
        for (int tries = 0; tries < 6; tries++)
        {
            bool moved = false;
            foreach (Rect other in StationProgressBars.Placed)
            {
                if (mine.Overlaps(other))
                {
                    mine.y = other.yMax + 4f;
                    moved = true;
                }
            }

            foreach (Rect other in taken)
            {
                if (mine.Overlaps(other))
                {
                    mine.y = other.yMax + 4f;
                    moved = true;
                }
            }

            if (!moved)
            {
                break;
            }
        }

        taken.Add(mine);
        return new Vector2(local.x, mine.y);
    }

    // The bodies near enough, nearest first, but not the one the prompt names (it says the same and more).
    private void Gather(bool quiet)
    {
        shown.Clear();
        if (!quiet)
        {
            return;
        }

        if (marker == null)
        {
            marker = FindAnyObjectByType<WorldInteractionIndicator>();
        }

        Interactable named = marker != null ? marker.Target : null;
        Vector3 from = transform.position;
        foreach (LootableRemains body in LootableRemains.All)
        {
            if (body == null || body.IsEmpty || (body.Position - from).sqrMagnitude > Reach * Reach)
            {
                continue;
            }

            if (named != null && (named.transform == body.transform || named.transform.IsChildOf(body.transform) || body.transform.IsChildOf(named.transform)))
            {
                continue;
            }

            shown.Add(body);
        }

        shown.Sort((a, b) => (a.Position - from).sqrMagnitude.CompareTo((b.Position - from).sqrMagnitude));
        if (shown.Count > MostLabels)
        {
            shown.RemoveRange(MostLabels, shown.Count - MostLabels);
        }
    }

    private void Fill(Label label, LootableRemains body)
    {
        finds.Clear();
        ItemContainer items = body.Items;
        for (int i = 0; items != null && i < items.SlotCount; i++)
        {
            ItemStack stack = items.GetSlot(i);
            if (!stack.IsEmpty)
            {
                finds.Add(stack);
            }
        }

        finds.Sort((a, b) => b.Item.Rarity.CompareTo(a.Item.Rarity));
        ItemRarity best = finds.Count > 0 ? finds[0].Item.Rarity : ItemRarity.Common;
        label.Name.text = body.Title;
        label.Name.color = best > ItemRarity.Common ? Rarity.ColorOf(best) : UIStyle.Current.Text;
        float namesWidth = label.Name.GetPreferredValues(body.Title).x;
        int pictures = 0;
        for (int i = 0; i < finds.Count && pictures < MostPictures; i++)
        {
            if (finds[i].Item.Icon != null)
            {
                label.Pictures[pictures++].sprite = finds[i].Item.Icon;
            }
        }

        // The name and its pictures as one group, centred over the body.
        float wide = namesWidth + (pictures > 0 ? 8f + pictures * (Picture + 3f) : 0f);
        float nameCentre = -(wide - namesWidth) * 0.5f;
        label.Name.rectTransform.anchoredPosition = new Vector2(nameCentre, 0f);
        for (int i = 0; i < MostPictures; i++)
        {
            Image picture = label.Pictures[i];
            picture.enabled = i < pictures;
            ((RectTransform)picture.transform).anchoredPosition =
                new Vector2(nameCentre + namesWidth * 0.5f + 8f + i * (Picture + 3f) + Picture * 0.5f, 0f);
        }

        label.Shade.rectTransform.sizeDelta = new Vector2(wide + 34f, 36f);
    }

    private Label LabelAt(int index)
    {
        while (labels.Count <= index)
        {
            labels.Add(Make());
        }

        return labels[index];
    }

    private Label Make()
    {
        UIStyle style = UIStyle.Current;
        var label = new Label { Root = CodeUI.Box("Body Label", area, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero) };
        label.Root.pivot = new Vector2(0.5f, 0f);
        label.Shade = CodeUI.Box("Shade", label.Root, new Vector2(0.5f, 0.5f), new Vector2(120f, 36f), Vector2.zero).gameObject.AddComponent<Image>();
        label.Shade.sprite = UISprites.Soft;
        label.Shade.type = Image.Type.Sliced;
        label.Shade.color = new Color(0.02f, 0.015f, 0.01f, 0.72f);
        label.Shade.raycastTarget = false;
        RectTransform name = CodeUI.Box("Name", label.Root, new Vector2(0.5f, 0.5f), new Vector2(320f, 24f), Vector2.zero);
        label.Name = name.gameObject.AddComponent<TextMeshProUGUI>();
        label.Name.fontSize = 16f;
        label.Name.alignment = TextAlignmentOptions.Center;
        label.Name.textWrappingMode = TextWrappingModes.NoWrap;
        label.Name.raycastTarget = false;
        style.OnWorld(label.Name, false);
        for (int i = 0; i < MostPictures; i++)
        {
            Image picture = CodeUI.Box("Find " + i, label.Root, new Vector2(0.5f, 0.5f), Vector2.one * Picture, Vector2.zero).gameObject.AddComponent<Image>();
            picture.preserveAspect = true;
            picture.raycastTarget = false;
            label.Pictures[i] = picture;
        }

        return label;
    }
}
