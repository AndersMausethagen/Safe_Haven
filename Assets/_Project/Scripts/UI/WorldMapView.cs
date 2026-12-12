using UnityEngine;

/// <summary>
/// The part of the world the M map shows (WorldMapHud): all of it, or a closer look that the wheel brings to the pointer and a drag moves.
/// A kilometre is as far in as the map opens on a world larger than that, round the player, so the Haven reads as it did when it was the
/// whole of it (Docs/HavenWorldMapPlan_2026-12-11.md 3.6). Plain arithmetic, the world's x and z as x and y.
/// </summary>
public sealed class WorldMapView
{
    /// <summary>The least ground shown, in metres along the map's shorter side.</summary>
    public const float Closest = 250f;
    /// <summary>The ground shown as the map opens on a larger world, along its shorter side.</summary>
    public const float Opening = 1000f;
    /// <summary>One notch of the wheel.</summary>
    public const float Step = 1.25f;

    private readonly Rect area;
    private Rect wanted;

    public WorldMapView(Rect area, Vector2 round)
    {
        this.area = area;
        float shorter = Mathf.Min(area.width, area.height);
        float share = shorter > Opening ? Opening / shorter : 1f;
        wanted = Kept(new Rect(round.x - area.width * share * 0.5f, round.y - area.height * share * 0.5f, area.width * share, area.height * share));
        Shown = wanted;
    }

    /// <summary>The ground shown now, easing toward what was asked for.</summary>
    public Rect Shown { get; private set; }

    /// <summary>True while less than the whole world shows.</summary>
    public bool IsClose => Shown.width < area.width * 0.999f;

    /// <summary>Closer by <paramref name="notches"/> (negative: further), the ground at <paramref name="at"/> (0-1 on the map) kept under
    /// the pointer.</summary>
    public void Zoom(float notches, Vector2 at)
    {
        float shorter = Mathf.Min(area.width, area.height);
        float least = Mathf.Min(1f, Closest / shorter);
        float share = Mathf.Clamp(wanted.width / area.width / Mathf.Pow(Step, notches), least, 1f);
        var point = new Vector2(Shown.xMin + at.x * Shown.width, Shown.yMin + at.y * Shown.height);
        wanted = Kept(new Rect(point.x - at.x * area.width * share, point.y - at.y * area.height * share, area.width * share, area.height * share));
    }

    /// <summary>The ground dragged by a share of the map (0-1 each way), at once.</summary>
    public void Drag(Vector2 by)
    {
        wanted = Kept(new Rect(wanted.x - by.x * Shown.width, wanted.y - by.y * Shown.height, wanted.width, wanted.height));
        Shown = Kept(new Rect(Shown.x - by.x * Shown.width, Shown.y - by.y * Shown.height, Shown.width, Shown.height));
    }

    /// <summary>One frame of easing.</summary>
    public void Tick(float seconds)
    {
        float t = 1f - Mathf.Exp(-14f * Mathf.Max(0f, seconds));
        if (Mathf.Abs(Shown.width - wanted.width) < wanted.width * 0.001f && (Shown.position - wanted.position).sqrMagnitude < 0.01f)
        {
            t = 1f;
        }

        Shown = new Rect(Vector2.Lerp(Shown.position, wanted.position, t), Vector2.Lerp(Shown.size, wanted.size, t));
    }

    /// <summary>Where a point of the world lies on the map, 0-1 inside it.</summary>
    public Vector2 On(Vector2 world) => new Vector2((world.x - Shown.xMin) / Shown.width, (world.y - Shown.yMin) / Shown.height);

    /// <summary>The ground under a point of the map (0-1).</summary>
    public Vector2 Under(Vector2 at) => new Vector2(Shown.xMin + at.x * Shown.width, Shown.yMin + at.y * Shown.height);

    /// <summary>The shown part as a share of the world (offset x and y, scale z and w), for the map's shader.</summary>
    public Vector4 Share => new Vector4((Shown.xMin - area.xMin) / area.width, (Shown.yMin - area.yMin) / area.height,
        Shown.width / area.width, Shown.height / area.height);

    // Moved to lie within the world.
    private Rect Kept(Rect part)
    {
        part.x = Mathf.Clamp(part.x, area.xMin, Mathf.Max(area.xMin, area.xMax - part.width));
        part.y = Mathf.Clamp(part.y, area.yMin, Mathf.Max(area.yMin, area.yMax - part.height));
        return part;
    }
}
