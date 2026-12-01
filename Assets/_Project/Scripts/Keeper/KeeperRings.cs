using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The rings of the Keeper's view on the ground (RingWork): each ring drawn for the woodcutters, and the one being drawn, as a thin
/// gold line laid over the terrain. Only while the view is open. A plain helper owned by KeeperView; its lines live under the portal.
/// </summary>
public sealed class KeeperRings
{
    private const int Points = 56;
    private const float Lift = 0.35f;
    private static Material lineMaterial;
    private readonly Transform root;
    private readonly List<LineRenderer> lines = new List<LineRenderer>();
    private readonly Color? tint;

    public KeeperRings(Transform owner) : this(owner, null, "Keeper's View Rings")
    {
    }

    /// <summary>Lines in <paramref name="colour"/> (the style's accent when null), under a holder called <paramref name="name"/>.</summary>
    public KeeperRings(Transform owner, Color? colour, string name)
    {
        tint = colour;
        var holder = new GameObject(name) { layer = KeeperLook.LineLayer };
        holder.transform.SetParent(owner, false);
        root = holder.transform;
    }

    /// <summary>Draws <paramref name="rings"/> and, when <paramref name="ghostRadius"/> is above 0, the one being drawn at <paramref name="ghost"/>
    /// (of <paramref name="ghostKind"/>): felling rings gold, quarry rings the pale of stone.</summary>
    public void Show(IReadOnlyList<RingOrder> rings, Vector3 ghost, float ghostRadius, RingKind ghostKind = RingKind.Fell, RingOrder ghostBox = null)
    {
        int used = 0;
        for (int i = 0; rings != null && i < rings.Count; i++)
        {
            // The keeper's priority (WorkRules) in the line: High bright, Low faded.
            Color colour = rings[i].Priority >= WorkPriority.High ? UIStyle.Current.AccentBright : ColourOf(rings[i].Kind);
            colour = rings[i].Priority == WorkPriority.Low ? new Color(colour.r, colour.g, colour.b, colour.a * 0.4f) : colour;
            if (rings[i].IsBox)
            {
                DrawBox(Line(used++), rings[i].Corners(), colour);
            }
            else
            {
                Draw(Line(used++), rings[i].Centre, rings[i].Radius, colour);
            }
        }

        if (ghostBox != null)
        {
            Color colour = ColourOf(ghostBox.Kind);
            DrawBox(Line(used++), ghostBox.Corners(), new Color(colour.r, colour.g, colour.b, 0.6f));
        }
        else if (ghostRadius > 0f)
        {
            Color colour = ColourOf(ghostKind);
            Draw(Line(used++), ghost, ghostRadius, new Color(colour.r, colour.g, colour.b, 0.6f));
        }

        for (int i = used; i < lines.Count; i++)
        {
            lines[i].enabled = false;
        }
    }

    /// <summary>Draws a small ring of <paramref name="radius"/> at each of <paramref name="points"/>, and the one being set when shown.</summary>
    public void ShowPoints(IReadOnlyList<Vector3> points, float radius, Vector3 ghost, bool ghostShown)
    {
        int used = 0;
        Color colour = tint ?? UIStyle.Current.Accent;
        for (int i = 0; points != null && i < points.Count; i++)
        {
            Draw(Line(used++), points[i], radius, colour);
        }

        if (ghostShown)
        {
            Draw(Line(used++), ghost, radius, new Color(colour.r, colour.g, colour.b, 0.6f));
        }

        for (int i = used; i < lines.Count; i++)
        {
            lines[i].enabled = false;
        }
    }

    private Color ColourOf(RingKind kind) => tint ?? (kind == RingKind.Quarry ? UIStyle.Current.Text : UIStyle.Current.Accent);

    /// <summary>Draws a circle for each of <paramref name="circles"/> (centre, radius, colour): an overlay's marks (KeeperOverlay); every
    /// line past them is hidden.</summary>
    public void ShowCircles(IReadOnlyList<(Vector3 centre, float radius, Color colour)> circles)
    {
        int used = 0;
        for (int i = 0; circles != null && i < circles.Count; i++)
        {
            Draw(Line(used++), circles[i].centre, circles[i].radius, circles[i].colour);
        }

        for (int i = used; i < lines.Count; i++)
        {
            lines[i].enabled = false;
        }
    }

    /// <summary>The circles, then a straight line over the ground for each of <paramref name="links"/> (from, to, colour): an overlay's
    /// marks and what joins them (KeeperOverlay's Reach); every line past them is hidden.</summary>
    public void ShowCircles(IReadOnlyList<(Vector3 centre, float radius, Color colour)> circles, IReadOnlyList<(Vector3 from, Vector3 to, Color colour)> links)
    {
        int used = 0;
        for (int i = 0; circles != null && i < circles.Count; i++)
        {
            Draw(Line(used++), circles[i].centre, circles[i].radius, circles[i].colour);
        }

        for (int i = 0; links != null && i < links.Count; i++)
        {
            LineRenderer line = Line(used++);
            line.loop = false;
            line.startColor = line.endColor = links[i].colour;
            const int steps = 12;
            line.positionCount = steps + 1;
            for (int s = 0; s <= steps; s++)
            {
                Vector3 point = KeeperView.Ground(Vector3.Lerp(links[i].from, links[i].to, s / (float)steps));
                point.y += Lift;
                line.SetPosition(s, point);
            }
        }

        for (int i = used; i < lines.Count; i++)
        {
            lines[i].enabled = false;
        }
    }

    /// <summary>Hides every line (the view closing).</summary>
    public void Hide()
    {
        foreach (LineRenderer line in lines)
        {
            line.enabled = false;
        }
    }

    private LineRenderer Line(int index)
    {
        while (lines.Count <= index)
        {
            // On the lines' layer: drawn after the tilt-shift's blur, never softened (KeeperLook).
            var go = new GameObject("Ring") { layer = KeeperLook.LineLayer };
            go.transform.SetParent(root, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.loop = true;
            line.positionCount = Points;
            line.widthMultiplier = 0.22f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.useWorldSpace = true;
            if (lineMaterial == null)
            {
                lineMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
            }

            line.sharedMaterial = lineMaterial;
            lines.Add(line);
        }

        lines[index].enabled = true;
        return lines[index];
    }

    /// <summary>Draws each of <paramref name="roads"/> as a line over the ground, from its first point to its last (a breach's lanes),
    /// after the rings and points last shown; every line past them is hidden.</summary>
    public void ShowRoads(IReadOnlyList<Vector3[]> roads)
    {
        int used = 0;
        Color colour = tint ?? UIStyle.Current.Danger;
        for (int r = 0; roads != null && r < roads.Count; r++)
        {
            Vector3[] road = roads[r];
            if (road == null || road.Length < 2)
            {
                continue;
            }

            LineRenderer line = Line(used++);
            line.loop = false;
            line.positionCount = road.Length;
            line.startColor = line.endColor = colour;
            for (int i = 0; i < road.Length; i++)
            {
                Vector3 point = KeeperView.Ground(road[i]);
                point.y += Lift;
                line.SetPosition(i, point);
            }
        }

        for (int i = used; i < lines.Count; i++)
        {
            lines[i].enabled = false;
        }
    }

    // A box's edge, each side cut into steps so the line follows the ground.
    private static void DrawBox(LineRenderer line, Vector3[] corners, Color colour)
    {
        const int perSide = Points / 4;
        line.loop = true;
        line.positionCount = perSide * 4;
        line.startColor = line.endColor = colour;
        for (int side = 0; side < 4 && corners.Length == 4; side++)
        {
            Vector3 from = corners[side];
            Vector3 to = corners[(side + 1) % 4];
            for (int s = 0; s < perSide; s++)
            {
                Vector3 point = KeeperView.Ground(Vector3.Lerp(from, to, s / (float)perSide));
                point.y += Lift;
                line.SetPosition(side * perSide + s, point);
            }
        }
    }

    private static void Draw(LineRenderer line, Vector3 centre, float radius, Color colour)
    {
        line.loop = true;
        line.positionCount = Points;
        line.startColor = line.endColor = colour;
        for (int i = 0; i < Points; i++)
        {
            float angle = i * Mathf.PI * 2f / Points;
            Vector3 point = centre + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            point = KeeperView.Ground(point);
            point.y += Lift;
            line.SetPosition(i, point);
        }
    }
}
