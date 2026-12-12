using System.Collections.Generic;
using UnityEngine;

/// <summary>Lets "Safe Haven/Grass" take the colour of the ground it grows on: a top-down colour map of this terrain
/// (baked by Safe Haven › World › Grass and Plants, and again whenever the terrain's paint changes) goes to the grass shader
/// as a global, with the terrain's position and size. The shaders read one map, so terrains side by side (the world's tiles) are
/// laid together in one picture the size of them all; a terrain that stands alone is read from its own map. Where several places
/// are open at once, it is the last enabled one's and whatever joins it.
/// How much each grass material follows it: the material's Take Ground Colour / Ground Colour at the Tips.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Terrain))]
public sealed class GrassTerrainColour : MonoBehaviour
{
    [Tooltip("Top-down colour of the terrain (baked from its painted layers).")]
    [SerializeField] private Texture2D colourMap;

    private static readonly int MapId = Shader.PropertyToID("_GrassTerrainColor");
    private static readonly int RectId = Shader.PropertyToID("_GrassTerrainRect");
    private static readonly int OnId = Shader.PropertyToID("_GrassTerrainColorOn");

    /// <summary>Metres two terrains' edges may lie apart and still join in one picture.</summary>
    private const float JoinGap = 1f;
    /// <summary>The joined picture's longest side, in pixels.</summary>
    private const int LargestSide = 4096;
    // What lies in the joined picture where no terrain does (a world's missing corner): a middling ground. Its alpha says dry land.
    private static readonly Color NoGround = new Color(0.36f, 0.36f, 0.26f, 1f);

    // Every one switched on, the last enabled last.
    private static readonly List<GrassTerrainColour> active = new List<GrassTerrainColour>();
    private static readonly List<GrassTerrainColour> joined = new List<GrassTerrainColour>();
    private static RenderTexture together;

    // The map while the ground is being painted (GrassSetup), before its file is written. Never saved.
    private Texture painting;

    public Texture2D ColourMap
    {
        get => colourMap;
        set
        {
            colourMap = value;
            painting = null;
            Apply();
        }
    }

    /// <summary>Shown in place of the baked map while the ground is painted, until a map is baked (null: the baked one again).</summary>
    public Texture Painting
    {
        set
        {
            painting = value;
            Apply();
        }
    }

    /// <summary>The last enabled terrain with a colour map: the one the shaders' picture lies over, with whatever joins it.</summary>
    public static GrassTerrainColour Current { get; private set; }

    /// <summary>The picture the shaders read and the ground it lies over (x, z in metres): one terrain's map, or every joined one's.</summary>
    public static bool TryPicture(out Texture picture, out Rect area)
    {
        picture = shown;
        area = shownArea;
        return picture != null && area.width > 0f;
    }

    // What Bind last handed the shaders.
    private static Texture shown;
    private static Rect shownArea;

    private Texture Shown => painting != null ? painting : colourMap;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        active.Clear();
        Current = null;
        Bind();
    }

    private void OnEnable() => Apply();

    private void OnDisable()
    {
        active.Remove(this);
        Bind();
    }

    private void Update()
    {
        // The joined picture lives on the graphics card only: drawn again when the card has lost it.
        if (transform.hasChanged || (Current == this && together != null && !together.IsCreated()))
        {
            transform.hasChanged = false;
            Bind();
        }
    }

    /// <summary>Sends this terrain's colour map and placement to the grass shader.</summary>
    public void Apply()
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        if (!active.Contains(this))
        {
            active.Add(this);
        }

        Bind();
    }

    // x, z and size in metres; empty while the terrain has no data.
    private Rect Area()
    {
        TerrainData data = GetComponent<Terrain>().terrainData;
        Vector3 position = transform.position;
        return data != null ? new Rect(position.x, position.z, Mathf.Max(data.size.x, 1e-3f), Mathf.Max(data.size.z, 1e-3f)) : default;
    }

    private bool Ready => this != null && Shown != null && GetComponent<Terrain>().terrainData != null;

    // Hands the shaders the last enabled terrain's map, or it and its neighbours laid together.
    private static void Bind()
    {
        Current = active.FindLast(each => each.Ready);
        if (Current == null)
        {
            Shader.SetGlobalFloat(OnId, 0f);
            Release();
            shown = null;
            return;
        }

        Rect area = Join(Current, joined);
        Texture map = Current.Shown;
        if (joined.Count > 1)
        {
            map = Lay(area);
        }
        else
        {
            Release();
        }

        shown = map;
        shownArea = area;
        Shader.SetGlobalTexture(MapId, map);
        Shader.SetGlobalVector(RectId, new Vector4(area.xMin, area.yMin, 1f / area.width, 1f / area.height));
        Shader.SetGlobalFloat(OnId, 1f);
        joined.Clear();
    }

    // `from` and every terrain that touches it, or touches one that does; returns the rectangle round them.
    private static Rect Join(GrassTerrainColour from, List<GrassTerrainColour> into)
    {
        into.Clear();
        into.Add(from);
        Rect area = from.Area();
        for (int i = 0; i < into.Count; i++)
        {
            Rect near = into[i].Area();
            near = new Rect(near.x - JoinGap, near.y - JoinGap, near.width + 2f * JoinGap, near.height + 2f * JoinGap);
            foreach (GrassTerrainColour each in active)
            {
                if (!each.Ready || into.Contains(each) || !near.Overlaps(each.Area()))
                {
                    continue;
                }

                into.Add(each);
                Rect other = each.Area();
                area = Rect.MinMaxRect(Mathf.Min(area.xMin, other.xMin), Mathf.Min(area.yMin, other.yMin),
                                       Mathf.Max(area.xMax, other.xMax), Mathf.Max(area.yMax, other.yMax));
            }
        }

        // Drawn in the order they were enabled, so where two lie over each other the last one's shows.
        into.Sort((a, b) => active.IndexOf(a).CompareTo(active.IndexOf(b)));
        return area;
    }

    // The joined terrains' maps in one picture, as fine as the finest of them.
    private static RenderTexture Lay(Rect area)
    {
        float texel = float.PositiveInfinity;
        foreach (GrassTerrainColour each in joined)
        {
            texel = Mathf.Min(texel, each.Area().width / Mathf.Max(1, each.Shown.width));
        }

        int most = Mathf.Min(LargestSide, SystemInfo.maxTextureSize);
        texel = Mathf.Max(texel, Mathf.Max(area.width, area.height) / most);
        int width = Mathf.Clamp(Mathf.RoundToInt(area.width / texel), 1, most), height = Mathf.Clamp(Mathf.RoundToInt(area.height / texel), 1, most);
        if (together == null || together.width != width || together.height != height)
        {
            Release();
            together = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "Grass Colour (the world's tiles)", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
        }

        RenderTexture before = RenderTexture.active;
        Graphics.SetRenderTarget(together);
        GL.Clear(false, true, NoGround);
        foreach (GrassTerrainColour each in joined)
        {
            Rect own = each.Area();
            int x = Mathf.RoundToInt((own.xMin - area.xMin) / texel), y = Mathf.RoundToInt((own.yMin - area.yMin) / texel);
            int w = Mathf.Min(width, Mathf.RoundToInt((own.xMax - area.xMin) / texel)) - x, h = Mathf.Min(height, Mathf.RoundToInt((own.yMax - area.yMin) / texel)) - y;
            if (w <= 0 || h <= 0)
            {
                continue;
            }

            RenderTexture piece = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(each.Shown, piece);
            Graphics.CopyTexture(piece, 0, 0, 0, 0, w, h, together, 0, 0, x, y);
            RenderTexture.ReleaseTemporary(piece);
        }

        RenderTexture.active = before;
        return together;
    }

    private static void Release()
    {
        if (together == null)
        {
            return;
        }

        together.Release();
        if (Application.isPlaying)
        {
            Destroy(together);
        }
        else
        {
            DestroyImmediate(together);
        }

        together = null;
    }
}
