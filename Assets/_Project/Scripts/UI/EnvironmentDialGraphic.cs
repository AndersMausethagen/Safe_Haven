using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The day as a dial (the user, 2026-12-07: "the long line that shows the time of day into a circle, where each time zone is a part of
/// the circle. A line will point to what time of day it is"): the 24 hours round a circle with noon at the top and midnight at the
/// foot, so the hand climbs on the left through dawn and falls on the right through dusk as the sun does; night, dawn, day and dusk
/// each an arc in its colour (the one the hand is in brighter), and a hand from the middle to the hour. With the painted material
/// (UIStyle.DayDial, "Safe Haven/UI Day Dial": the user, 2026-12-07, "a better painted look on the inside") it is one quad the shader
/// paints, each part of the day looking like itself; without it, the same dial in flat colours as a mesh. The medallion's ring
/// (UIStyle.ClockFrame) lies over it as its frame. EnvironmentHudView makes and feeds it.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class EnvironmentDialGraphic : MaskableGraphic
{
    /// <summary>The share of the dial's half-width inside the frame's ring (ClockFrame: its rim starts at 0.82).</summary>
    public const float FaceShare = 0.84f;

    private static readonly Color Face = new Color(0.07f, 0.06f, 0.05f, 0.94f);
    private static readonly Color Hand = new Color(0.98f, 0.92f, 0.78f, 1f);
    private static readonly Color NightColour = new Color(0.43f, 0.5f, 0.7f);
    private static readonly Color DawnColour = new Color(0.87f, 0.63f, 0.51f);
    private static readonly Color DayColour = new Color(0.91f, 0.77f, 0.42f);
    private static readonly Color DuskColour = new Color(0.79f, 0.48f, 0.35f);

    private static readonly int HourId = Shader.PropertyToID("_Hour");
    private static readonly int SunriseId = Shader.PropertyToID("_Sunrise");
    private static readonly int SunsetId = Shader.PropertyToID("_Sunset");
    private static readonly int FaceId = Shader.PropertyToID("_Face");

    private float hour = 9f;
    private float sunrise = 6f;
    private float sunset = 20f;
    // The dial's own copy of the painted material, or null for the flat mesh.
    private Material painted;

    /// <summary>
    /// A dial <paramref name="size"/> across under <paramref name="parent"/>, painted (UIStyle.DayDial) and framed by the medallion's ring
    /// (UIStyle.ClockFrame) as the style gives them: the HUD's clock and the Keeper's view's. Takes no pointer itself.
    /// </summary>
    public static EnvironmentDialGraphic Make(Transform parent, float size)
    {
        var made = new GameObject("Day Dial", typeof(RectTransform), typeof(CanvasRenderer), typeof(EnvironmentDialGraphic));
        var rect = (RectTransform)made.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = Vector2.one * size;
        var dial = made.GetComponent<EnvironmentDialGraphic>();
        dial.raycastTarget = false;
        dial.UsePainted(UIStyle.Current.DayDial);
        Sprite ring = UIStyle.Current.ClockFrame;
        if (ring != null)
        {
            var frame = new GameObject("Frame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var frameRect = (RectTransform)frame.transform;
            frameRect.SetParent(rect, false);
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;
            var image = frame.GetComponent<Image>();
            image.sprite = ring;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        return dial;
    }

    /// <summary>Paints the dial with its own copy of <paramref name="template"/> (the shader draws it all on one quad).</summary>
    public void UsePainted(Material template)
    {
        if (template == null)
        {
            return;
        }

        painted = new Material(template) { name = template.name + " (Dial)" };
        painted.SetFloat(FaceId, FaceShare);
        material = painted;
        Feed();
        SetVerticesDirty();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (painted != null)
        {
            // Made in edit mode too (the Keeper's HUD built by a test).
            if (Application.isPlaying)
            {
                Destroy(painted);
            }
            else
            {
                DestroyImmediate(painted);
            }
        }
    }

    private void Feed()
    {
        if (painted != null)
        {
            painted.SetFloat(HourId, Mathf.Repeat(hour, 24f));
            painted.SetFloat(SunriseId, sunrise);
            painted.SetFloat(SunsetId, sunset);
        }
    }

    public void SetTime(float value, float rise, float set)
    {
        // To the in-game minute: every change rebuilds the mesh and its canvas.
        value = Mathf.Floor(value * 60f) / 60f;
        if (hour == value && sunrise == rise && sunset == set)
        {
            return;
        }

        hour = value;
        sunrise = rise;
        sunset = set;
        if (painted != null)
        {
            // The shader reads the hour: no mesh to build again.
            Feed();
            return;
        }

        SetVerticesDirty();
    }

    /// <summary>Where an hour points: clockwise from the top, noon up, midnight down, dawn on the left, dusk on the right.</summary>
    public static Vector2 Direction(float hour)
    {
        float angle = (Mathf.Repeat(hour, 24f) - 12f) / 24f * Mathf.PI * 2f;
        return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = GetPixelAdjustedRect();
        if (painted != null)
        {
            // One quad over the rect, its UVs 0 to 1: the shader paints the rest.
            Color32 tint = color;
            mesh.AddVert(new Vector3(rect.xMin, rect.yMin), tint, new Vector2(0f, 0f));
            mesh.AddVert(new Vector3(rect.xMin, rect.yMax), tint, new Vector2(0f, 1f));
            mesh.AddVert(new Vector3(rect.xMax, rect.yMax), tint, new Vector2(1f, 1f));
            mesh.AddVert(new Vector3(rect.xMax, rect.yMin), tint, new Vector2(1f, 0f));
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(2, 3, 0);
            return;
        }

        Vector2 centre = rect.center;
        float radius = Mathf.Min(rect.width, rect.height) * 0.5f * FaceShare;
        EnvironmentTimelineGraphic.Circle(mesh, centre, radius, Face);

        int now = Segment(hour);
        for (int i = 0; i < 5; i++)
        {
            Color tint = i == 1 ? DawnColour : i == 2 ? DayColour : i == 3 ? DuskColour : NightColour;
            tint.a = i == now || (now % 4 == 0 && i % 4 == 0) ? 1f : 0.45f;
            Arc(mesh, centre, radius * 0.5f, radius * 0.9f, EnvironmentHudView.Boundary(i, sunrise, sunset),
                EnvironmentHudView.Boundary(i + 1, sunrise, sunset), tint);
        }

        // A dark line where each part begins, so the arcs read as parts.
        for (int i = 1; i <= 4; i++)
        {
            Vector2 edge = Direction(EnvironmentHudView.Boundary(i, sunrise, sunset));
            Line(mesh, centre + edge * radius * 0.48f, centre + edge * radius * 0.92f, Mathf.Max(1f, radius * 0.045f), Face);
        }

        Vector2 towards = Direction(hour);
        Line(mesh, centre - towards * radius * 0.16f, centre + towards * radius * 0.94f, Mathf.Max(1.5f, radius * 0.07f), Hand);
        EnvironmentTimelineGraphic.Circle(mesh, centre, radius * 0.14f, Hand);
        EnvironmentTimelineGraphic.Circle(mesh, centre, radius * 0.07f, Face);
    }

    private int Segment(float at)
    {
        at = Mathf.Repeat(at, 24f);
        for (int i = 0; i < 5; i++)
        {
            if (at < EnvironmentHudView.Boundary(i + 1, sunrise, sunset))
            {
                return i;
            }
        }

        return 4;
    }

    // A ring's part from one hour to another, in steps of about six degrees.
    private static void Arc(VertexHelper mesh, Vector2 centre, float inner, float outer, float from, float to, Color tint)
    {
        if (to <= from)
        {
            return;
        }

        int steps = Mathf.Max(1, Mathf.CeilToInt((to - from) / 24f * 60f));
        int start = mesh.currentVertCount;
        for (int s = 0; s <= steps; s++)
        {
            Vector2 towards = Direction(Mathf.Lerp(from, to, s / (float)steps));
            mesh.AddVert(centre + towards * inner, tint, Vector2.zero);
            mesh.AddVert(centre + towards * outer, tint, Vector2.zero);
            if (s > 0)
            {
                int at = start + s * 2;
                mesh.AddTriangle(at - 2, at - 1, at + 1);
                mesh.AddTriangle(at + 1, at, at - 2);
            }
        }
    }

    private static void Line(VertexHelper mesh, Vector2 from, Vector2 to, float width, Color tint)
    {
        Vector2 side = Vector2.Perpendicular((to - from).normalized) * (width * 0.5f);
        int start = mesh.currentVertCount;
        mesh.AddVert(from - side, tint, Vector2.zero);
        mesh.AddVert(from + side, tint, Vector2.zero);
        mesh.AddVert(to + side, tint, Vector2.zero);
        mesh.AddVert(to - side, tint, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start + 2, start + 3, start);
    }
}
