using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What the player sees of their own Mistborn or Vanish mist (seen from far above, the shroud about the body reads small): a pale mist
/// gathering at the screen's edges while it hides them, thinning as it runs out, and a thin ring at their feet that empties with it,
/// turning amber once an elite's or a boss's keen eyes close by see through. Drawn under the HUD, hidden with it. Made by
/// PlayerSneakTechniques on the local player, its pictures its own (destroyed with it).
/// </summary>
public sealed class MistVeil : MonoBehaviour
{
    private const float Strength = 0.38f;
    private const float FadeSeconds = 0.35f;
    // The last stretch of the mist thins the veil away, so its end is felt before it comes.
    private const float ThinningSeconds = 1.25f;
    private const float RingSize = 92f;
    // Elites and bosses this near that see through the mist turn the ring amber.
    private const float KeenEyesNear = 30f;
    private static readonly Color Mist = new Color(0.82f, 0.87f, 0.93f);
    private static readonly Color Ring = new Color(0.86f, 0.91f, 0.97f);
    private static readonly Color Seen = new Color(1f, 0.68f, 0.3f);

    private PlayerStealth stealth;
    private Image veil;
    private Image ring;
    private Texture2D veilPicture;
    private Texture2D ringPicture;
    private float shown;

    /// <summary>Makes the veil for <paramref name="stealth"/>'s player, on an object of its own under them.</summary>
    public static MistVeil For(PlayerStealth stealth)
    {
        var holder = new GameObject("Mist Veil");
        holder.transform.SetParent(stealth.transform, false);
        var canvas = holder.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -15; // over the edge glow, under the HUD
        MistVeil made = holder.AddComponent<MistVeil>();
        made.stealth = stealth;
        made.Build((RectTransform)holder.transform);
        return made;
    }

    private void Build(RectTransform layer)
    {
        veilPicture = Vignette(128);
        ringPicture = Annulus(128, 0.82f, 0.96f);
        veil = new GameObject("Veil", typeof(RectTransform)).AddComponent<Image>();
        veil.rectTransform.SetParent(layer, false);
        veil.rectTransform.anchorMin = Vector2.zero;
        veil.rectTransform.anchorMax = Vector2.one;
        veil.rectTransform.offsetMin = Vector2.zero;
        veil.rectTransform.offsetMax = Vector2.zero;
        veil.sprite = Sprite.Create(veilPicture, new Rect(0, 0, veilPicture.width, veilPicture.height), new Vector2(0.5f, 0.5f));
        veil.raycastTarget = false;
        veil.enabled = false;

        ring = new GameObject("Ring", typeof(RectTransform)).AddComponent<Image>();
        ring.rectTransform.SetParent(layer, false);
        ring.rectTransform.anchorMin = ring.rectTransform.anchorMax = Vector2.zero;
        ring.sprite = Sprite.Create(ringPicture, new Rect(0, 0, ringPicture.width, ringPicture.height), new Vector2(0.5f, 0.5f));
        ring.type = Image.Type.Filled;
        ring.fillMethod = Image.FillMethod.Radial360;
        ring.fillOrigin = (int)Image.Origin360.Top;
        ring.fillClockwise = false;
        ring.raycastTarget = false;
        ring.enabled = false;
    }

    private void LateUpdate()
    {
        bool hidden = stealth != null && stealth.IsCloaked && !GamePause.HidesHud;
        shown = Mathf.MoveTowards(shown, hidden ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        bool any = shown > 0.001f;
        veil.enabled = any;
        ring.enabled = any && hidden;
        if (!any)
        {
            return;
        }

        float left = stealth != null ? stealth.CloakLeft : 0f;
        float thinning = Mathf.Clamp01(left / ThinningSeconds);
        veil.color = new Color(Mist.r, Mist.g, Mist.b, Strength * shown * Mathf.Lerp(0.35f, 1f, thinning));
        if (!ring.enabled)
        {
            return;
        }

        Camera camera = Camera.main;
        Vector3 screen = camera != null ? camera.WorldToScreenPoint(stealth.transform.position) : new Vector3(Screen.width * 0.5f, Screen.height * 0.4f, 1f);
        ring.enabled = screen.z > 0f;
        float scale = Screen.height / 1080f;
        ring.rectTransform.anchoredPosition = new Vector2(screen.x, screen.y);
        ring.rectTransform.sizeDelta = new Vector2(RingSize * scale, RingSize * 0.45f * scale);
        ring.fillAmount = stealth.CloakLength > 0f ? Mathf.Clamp01(left / stealth.CloakLength) : 0f;
        Color colour = KeenEyesSeeThrough() ? Seen : Ring;
        ring.color = new Color(colour.r, colour.g, colour.b, 0.85f * shown);
    }

    // An elite or a boss close by whose eyes see through the mist now.
    private bool KeenEyesSeeThrough()
    {
        if (stealth == null || stealth.HidesFrom(true))
        {
            return false;
        }

        Vector3 here = stealth.transform.position;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster != null && monster.KeenEyed && (monster.transform.position - here).sqrMagnitude <= KeenEyesNear * KeenEyesNear)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDestroy()
    {
        foreach (Image image in new[] { veil, ring })
        {
            if (image != null && image.sprite != null)
            {
                Destroy(image.sprite);
            }
        }

        if (veilPicture != null) Destroy(veilPicture);
        if (ringPicture != null) Destroy(ringPicture);
    }

    // Clear in the middle, mist gathering toward the edges and the corners.
    private static Texture2D Vignette(int size)
    {
        var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) * 0.55f + Mathf.Sqrt(u * u + v * v) * 0.45f;
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.05f, edge));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        picture.SetPixels32(pixels);
        picture.Apply(false, true);
        return picture;
    }

    // A thin ring (inner to outer, as shares of the half-width), its edges softened.
    private static Texture2D Annulus(int size, float inner, float outer)
    {
        var picture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        float soft = 1.5f / size * 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float alpha = Mathf.Clamp01((r - inner) / soft + 0.5f) * Mathf.Clamp01((outer - r) / soft + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        picture.SetPixels32(pixels);
        picture.Apply(false, true);
        return picture;
    }
}
