using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The Haven's lands painted on the ground at the Keeper's view's strategic step (the user's pick of 2026-12-01: "lands at map height").
/// Each region is tinted by its standing: home blue, Secure green, Held gold, Slipping amber, Wild faint, with a darker line where two
/// meet. It is one decal over the whole of the view's bounds, its picture worked out from the atlas's regions (Territory.RegionAt) and
/// made again as standings change. The decal's look is a copy of KeeperViewSettings › Lands Decal (a Decal shader graph material,
/// so the shader is in the build). Shown only on the map. A plain helper KeeperView owns.
/// </summary>
public sealed class KeeperLands
{
    private const int Size = 256;
    // Box-blur passes over the picture: the atlas's regions are grid cells, and their stairs showed as hard steps on the ground.
    private const int Blur = 3;
    private const float RedrawSeconds = 5f;

    private GameObject holder;
    private DecalProjector decal;
    private Material material;
    private Texture2D picture;
    private float drawnAt = float.NegativeInfinity;
    private string drawnKey;
    // The ground's regions (looked up once), each land's tint, and the buffers the picture is made in (kept).
    private string[] names;
    private Vector3 namesCentre;
    private float namesRadius;
    private readonly System.Collections.Generic.Dictionary<string, Color> tints = new System.Collections.Generic.Dictionary<string, Color>();
    private Color[] colours;
    private Color[] spare;
    private Color32[] pixels;

    /// <summary>Shows the lands (<paramref name="shown"/>: at the map step), fading with <paramref name="weight"/>.</summary>
    public void Update(Transform owner, bool shown, float weight)
    {
        KeeperViewSettings settings = KeeperViewSettings.Current;
        HomePortal portal = HomePortal.Current;
        if (!shown || portal == null || settings.LandsDecal == null || !Territory.Unlocked)
        {
            if (decal != null)
            {
                decal.enabled = false;
            }

            return;
        }

        if (decal == null)
        {
            Make(owner, settings);
        }

        float radius = settings.BoundsRadius;
        Vector3 centre = portal.transform.position;
        if (Time.unscaledTime - drawnAt >= RedrawSeconds)
        {
            drawnAt = Time.unscaledTime;
            string key = Key();
            if (key != drawnKey)
            {
                drawnKey = key;
                Draw(centre, radius);
            }
        }

        // From well above the highest ground down past the lowest: the whole Haven's ground in its box.
        const float depth = 260f;
        holder.transform.SetPositionAndRotation(new Vector3(centre.x, centre.y + 120f, centre.z), Quaternion.Euler(90f, 0f, 0f));
        decal.size = new Vector3(radius * 2f, radius * 2f, depth);
        decal.pivot = new Vector3(0f, 0f, depth * 0.5f);
        decal.fadeFactor = Mathf.Clamp01(weight);
        decal.enabled = true;
    }

    public void Release()
    {
        if (decal != null)
        {
            decal.enabled = false;
        }
    }

    public void Destroy()
    {
        if (material != null)
        {
            Object.Destroy(material);
        }

        if (picture != null)
        {
            Object.Destroy(picture);
        }
    }

    private void Make(Transform owner, KeeperViewSettings settings)
    {
        holder = new GameObject("Keeper Lands");
        holder.transform.SetParent(owner, false);
        decal = holder.AddComponent<DecalProjector>();
        material = new Material(settings.LandsDecal) { name = "Keeper Lands (copy)", hideFlags = HideFlags.DontSave };
        picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            name = "Keeper Lands", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
        };
        material.SetTexture("Base_Map", picture);
        // No relief of its own: the ground's stays as it is.
        if (material.HasProperty("Normal_Map"))
        {
            material.SetTexture("Normal_Map", Texture2D.normalTexture);
        }

        decal.material = material;
        GroundDecals.Paint(decal);
    }

    // What the picture depends on: each claimable region's standing (and the push on one).
    private static string Key()
    {
        var key = new System.Text.StringBuilder();
        foreach (WorldAtlas.Region region in Territory.Claimable)
        {
            key.Append(region.name).Append((int)Territory.StandingOf(region.name)).Append(';');
        }

        return key.ToString();
    }

    private void Draw(Vector3 centre, float radius)
    {
        UIStyle style = UIStyle.Current;
        string home = Territory.HomeRegion;
        // The regions never move: looked up once for this ground (the review of 2026-12-01: 65 thousand lookups each redraw).
        if (names == null || namesCentre != centre || !Mathf.Approximately(namesRadius, radius))
        {
            names ??= new string[Size * Size];
            namesCentre = centre;
            namesRadius = radius;
            float step = radius * 2f / Size;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Vector3 at = centre + new Vector3(-radius + (x + 0.5f) * step, 0f, -radius + (y + 0.5f) * step);
                    WorldAtlas.Region region = Territory.RegionAt(at);
                    names[y * Size + x] = region != null ? region.name : null;
                }
            }
        }

        // Each land's tint once, not once a pixel.
        tints.Clear();
        colours ??= new Color[Size * Size];
        spare ??= new Color[Size * Size];
        pixels ??= new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                string name = names[y * Size + x];
                Color tint = Color.clear;
                if (name != null && !tints.TryGetValue(name, out tint))
                {
                    tint = TintOf(name, home, style);
                    tints[name] = tint;
                }
                // Where two lands meet, a darker, firmer line.
                bool edge = name != null && ((x > 0 && names[y * Size + x - 1] != name) || (x < Size - 1 && names[y * Size + x + 1] != name)
                                             || (y > 0 && names[(y - 1) * Size + x] != name) || (y < Size - 1 && names[(y + 1) * Size + x] != name));
                if (edge)
                {
                    // The edge in the land's own colour, firmer; between home and the wild, the style's gold.
                    Color line = tint.a > 0f ? tint : style.Accent;
                    tint = new Color(line.r * 0.7f, line.g * 0.7f, line.b * 0.7f, 0.45f);
                }

                colours[y * Size + x] = tint;
            }
        }

        // Softened: the steps of the region grid become a soft edge, and the edge line a gentle seam. Blurred premultiplied, so a
        // colour beside an empty pixel doesn't darken.
        for (int i = 0; i < colours.Length; i++)
        {
            Color c = colours[i];
            colours[i] = new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
        }

        for (int pass = 0; pass < Blur; pass++)
        {
            BoxBlur(colours, spare, true);
            BoxBlur(spare, colours, false);
        }

        for (int i = 0; i < pixels.Length; i++)
        {
            Color c = colours[i];
            pixels[i] = c.a > 0.001f ? new Color(c.r / c.a, c.g / c.a, c.b / c.a, c.a) : Color.clear;
        }

        picture.SetPixels32(pixels);
        picture.Apply(false);
    }

    // One pass of a 5-wide box blur, along rows or along columns, from one buffer into the other.
    private static void BoxBlur(Color[] from, Color[] to, bool rows)
    {
        const int reach = 2;
        for (int a = 0; a < Size; a++)
        {
            for (int b = 0; b < Size; b++)
            {
                Color sum = Color.clear;
                int count = 0;
                for (int k = -reach; k <= reach; k++)
                {
                    int c = b + k;
                    if (c < 0 || c >= Size)
                    {
                        continue;
                    }

                    sum += rows ? from[a * Size + c] : from[c * Size + a];
                    count++;
                }

                to[rows ? a * Size + b : b * Size + a] = sum / count;
            }
        }
    }

    private static Color TintOf(string region, string home, UIStyle style)
    {
        // Light washes only: the decal lays its colour over the ground's own, and a strong one turned the meadows grey. Home and the wild
        // keep the ground as it is; their edges still show.
        if (region == home)
        {
            return Color.clear;
        }

        return Territory.StandingOf(region) switch
        {
            RegionStanding.Secure => HearthKit.Faded(style.Good, 0.14f),
            RegionStanding.Held => HearthKit.Faded(style.AccentBright, 0.12f),
            RegionStanding.Slipping => HearthKit.Faded(style.Warning, 0.16f),
            _ => Color.clear,
        };
    }
}
