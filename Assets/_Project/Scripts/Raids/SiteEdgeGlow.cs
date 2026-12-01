using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A lit raid place off the screen shows as a soft glow of its colour at the screen's edge toward it, as its light would spill in
/// from beyond (the user, 2026-12-01, picking "slanted beams + edge glow": the view from above shows little more than 14 m to the
/// sides, so a beam alone can't lead the way from afar). Strongest close by, gone past SiteLightSettings › Edge Glow Reach; faint for
/// a place not yet found or a way home not yet open (its SiteLight's Strength). Drawn under every HUD canvas, hidden with the HUD.
/// Made by the first SiteLight in a scene.
/// </summary>
public sealed class SiteEdgeGlow : MonoBehaviour
{
    private static SiteEdgeGlow current;
    private static Sprite glowSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        current = null;
        // Made in code and kept out of saves: destroyed, not only forgotten, or each play session in the Editor leaks them.
        if (glowSprite != null)
        {
            Texture2D picture = glowSprite.texture;
            DestroyImmediate(glowSprite);
            if (picture != null)
            {
                DestroyImmediate(picture);
            }
        }

        glowSprite = null;
    }

    private readonly List<Image> glows = new List<Image>();
    private RectTransform layer;

    /// <summary>The scene's edge glow, made on first need.</summary>
    public static void Ensure()
    {
        if (current != null)
        {
            return;
        }

        var holder = new GameObject("Site Edge Glow");
        current = holder.AddComponent<SiteEdgeGlow>();
        var canvas = holder.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -20; // under the HUD
        current.layer = (RectTransform)holder.transform;
    }

    private void OnDestroy()
    {
        if (current == this)
        {
            current = null;
        }
    }

    private void LateUpdate()
    {
        int used = 0;
        Camera camera = Camera.main;
        Player player = Player.Current;
        SiteLightSettings settings = SiteLightSettings.Current;
        if (camera != null && player != null && !GamePause.HidesHud && settings.EdgeGlow > 0f)
        {
            float size = settings.EdgeGlowSize * Screen.height / 1080f;
            Vector3 feet = player.transform.position;
            IReadOnlyList<SiteLight> all = SiteLight.All;
            for (int index = 0; index < all.Count; index++)
            {
                SiteLight light = all[index];
                if (light == null || light.Strength <= 0.01f)
                {
                    continue;
                }

                Vector3 at = light.transform.position;
                float metres = Vector2.Distance(new Vector2(at.x, at.z), new Vector2(feet.x, feet.z));
                float alpha = settings.EdgeGlowAt(metres) * Mathf.Clamp01(light.Strength);
                if (alpha <= 0.01f || !TryEdge(camera, at + Vector3.up * 1.5f, out Vector2 edge))
                {
                    continue;
                }

                Image glow = Glow(used++);
                glow.rectTransform.anchoredPosition = new Vector2(edge.x * Screen.width, edge.y * Screen.height);
                glow.rectTransform.sizeDelta = new Vector2(size, size);
                Color colour = light.Colour;
                glow.color = new Color(colour.r, colour.g, colour.b, alpha);
            }
        }

        for (int i = used; i < glows.Count; i++)
        {
            if (glows[i].enabled)
            {
                glows[i].enabled = false;
            }
        }
    }

    /// <summary>Where on the screen's edge (0-1 each way) a point off the screen glows: along the line from the middle toward it. False
    /// for a point on the screen (it shows itself).</summary>
    public static bool TryEdge(Camera camera, Vector3 point, out Vector2 edge)
    {
        Vector3 viewport = camera.WorldToViewportPoint(point);
        bool behind = viewport.z < 0f;
        edge = default;
        if (!behind && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f)
        {
            return false;
        }

        var toward = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
        if (behind)
        {
            toward = -toward;
        }

        float most = Mathf.Max(Mathf.Abs(toward.x), Mathf.Abs(toward.y));
        if (most < 1e-4f)
        {
            return false;
        }

        edge = new Vector2(0.5f, 0.5f) + toward * (0.5f / most);
        return true;
    }

    private Image Glow(int index)
    {
        while (glows.Count <= index)
        {
            var go = new GameObject("Glow", typeof(RectTransform));
            go.transform.SetParent(layer, false);
            var image = go.AddComponent<Image>();
            image.sprite = GlowSprite();
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            glows.Add(image);
        }

        Image glow = glows[index];
        glow.enabled = true;
        return glow;
    }

    // A soft round light, brightest in the middle, gone at the rim.
    private static Sprite GlowSprite()
    {
        if (glowSprite != null)
        {
            return glowSprite;
        }

        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Site Edge Glow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float fall = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(fall * fall * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        glowSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        glowSprite.hideFlags = HideFlags.DontSave;
        return glowSprite;
    }
}
