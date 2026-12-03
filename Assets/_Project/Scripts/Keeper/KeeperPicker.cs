using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the pointer is over in the Keeper's view: a resident or a building (KeeperView). A click picks it; the one under the
/// pointer and the one picked are outlined with the player's own interaction outline (OutlineCopies). On a controller there is no
/// pointer: the middle of the screen picks, and a person or building within KeeperViewSettings › Pad Snap Radius of that spot
/// on the ground is taken, so nothing has to be hit to the pixel.
/// </summary>
public sealed class KeeperPicker
{
    private readonly RaycastHit[] hits = new RaycastHit[48];
    private readonly Collider[] near = new Collider[48];
    private readonly Dictionary<Component, List<OutlineCopies.Entry>> outlines = new Dictionary<Component, List<OutlineCopies.Entry>>();
    private readonly List<Component> stale = new List<Component>();

    /// <summary>The person or building under the pointer now (a ResidentNpc or a BuildingObject), or null.</summary>
    public Component Hovered { get; private set; }

    /// <summary>The one picked last, or null.</summary>
    public Component Picked { get; set; }

    /// <summary>Finds what <paramref name="ray"/> meets first: a resident or a building, through the triggers of zones and yards.</summary>
    public Component Pick(Ray ray, float range, Vector3? snapAround, float snapRadius)
    {
        // The first solid thing (the ground, a building) first: the trigger cast then stops there, so the triggers of trees and zones
        // further along can't fill the buffer and crowd out the near one (Unity returns an arbitrary set when it is full).
        float reach = range;
        if (Physics.Raycast(ray, out RaycastHit solid, range, ~0, QueryTriggerInteraction.Ignore))
        {
            Component direct = Owner(solid.collider);
            if (direct != null)
            {
                return Hovered = direct;
            }

            reach = solid.distance + 0.5f;
        }

        int count = Physics.RaycastNonAlloc(ray, hits, reach, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, 0, count, HitOrder.Instance);
        for (int i = 0; i < count; i++)
        {
            Component found = Owner(hits[i].collider);
            if (found != null)
            {
                return Hovered = found;
            }
        }

        Hovered = snapAround.HasValue ? Nearest(snapAround.Value, snapRadius) : null;
        return Hovered;
    }

    /// <summary>Nothing under the pointer (a window is up, a building is being placed).</summary>
    public void ClearHover() => Hovered = null;

    /// <summary>Shows the outline on what is hovered and what is picked, and takes it off everything else.</summary>
    public void ShowOutlines(Material outline, Material mask)
    {
        if (outline == null || mask == null)
        {
            return;
        }

        stale.Clear();
        foreach (var pair in outlines)
        {
            bool shown = pair.Key != null && (pair.Key == Hovered || pair.Key == Picked);
            if (!shown || OutlineCopies.AllGone(pair.Value))
            {
                stale.Add(pair.Key);
            }
        }

        foreach (Component gone in stale)
        {
            OutlineCopies.Destroy(outlines[gone]);
            outlines.Remove(gone);
        }

        Outline(Hovered, outline, mask);
        Outline(Picked, outline, mask);
    }

    /// <summary>Takes every outline away and forgets what was hovered and picked (the view closing).</summary>
    public void Clear()
    {
        foreach (var pair in outlines)
        {
            OutlineCopies.Destroy(pair.Value);
        }

        outlines.Clear();
        Hovered = null;
        Picked = null;
    }

    private void Outline(Component thing, Material outline, Material mask)
    {
        if (thing == null || outlines.ContainsKey(thing))
        {
            return;
        }

        List<OutlineCopies.Entry> made = OutlineCopies.Create(thing.transform, outline, mask, "Keeper Outline", "Keeper Mask",
            source => source.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
        OutlineCopies.SetShown(made, true);
        outlines[thing] = made;
    }

    /// <summary>The resident or building a collider belongs to, or null.</summary>
    public static Component Owner(Collider collider)
    {
        if (collider == null)
        {
            return null;
        }

        ResidentNpc person = collider.GetComponentInParent<ResidentNpc>();
        if (person != null)
        {
            return person;
        }

        // The player's own character, a hand about the Haven while the view is open (PlayerKeeperWork).
        PlayerKeeperWork self = collider.GetComponentInParent<PlayerKeeperWork>();
        if (self != null && self.enabled)
        {
            return self;
        }

        HomePortal portal = collider.GetComponentInParent<HomePortal>();
        if (portal != null)
        {
            return portal;
        }

        // Everything else the view can point at (Docs/KeepersViewUX_2026-11-30.md step 2, "everything is a target"): horses and carts
        // before the building they stand in, a body to loot, a boundary stone.
        Horse horse = collider.GetComponentInParent<Horse>();
        if (horse != null && horse.IsAlive)
        {
            return horse;
        }

        Haulable cart = collider.GetComponentInParent<Haulable>();
        if (cart != null)
        {
            return cart;
        }

        BuildingObject building = collider.GetComponentInParent<BuildingObject>();
        if (building != null)
        {
            return building;
        }

        if (collider.GetComponentInParent<ILootSource>() is Component loot && !((ILootSource)loot).IsGone)
        {
            return loot;
        }

        BoundaryStone stone = collider.GetComponentInParent<BoundaryStone>();
        if (stone != null)
        {
            return stone;
        }

        // A node the woodcutters and masons can't take (a wild plant, brambles, ore beyond their pick): its own target. Trees and rocks
        // they can take are found from the ground point instead (KeeperView.TargetAt), so they get the marking commands.
        ResourceNode node = collider.GetComponentInParent<ResourceNode>();
        return node != null && !node.IsDepleted && IsPlantOrOther(node) ? node : null;
    }

    /// <summary>True for a resource node nobody at home works by a ring or mark: not a tree an axe fells, nor a rock the masons break.</summary>
    public static bool IsPlantOrOther(ResourceNode node)
    {
        GatheringNodeDefinition kind = node != null ? node.Definition : null;
        return kind != null && kind.GatherTool != ToolType.Axe && !RingWork.Quarries(node, WorkerSettings.Current);
    }

    private Component Nearest(Vector3 spot, float radius)
    {
        int count = Physics.OverlapSphereNonAlloc(spot, radius, near, ~0, QueryTriggerInteraction.Collide);
        Component best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Component found = Owner(near[i]);
            if (found == null)
            {
                continue;
            }

            Vector3 apart = found.transform.position - spot;
            apart.y = 0f;
            // People before buildings: a person stands in a building's yard, and is the smaller target.
            float distance = apart.magnitude - (found is ResidentNpc || found is PlayerKeeperWork ? radius : 0f);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = found;
            }
        }

        return best;
    }

    private sealed class HitOrder : IComparer<RaycastHit>
    {
        public static readonly HitOrder Instance = new HitOrder();

        public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
    }
}
