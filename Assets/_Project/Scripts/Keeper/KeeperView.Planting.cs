using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Keeper's view: the player's own hands (PlayerKeeperWork) and planting saplings (PlantingOrders; the user, 2026-12-02: "right
/// clicking on plantable terrain and choosing 'plant sapling'... or by dragging a square with the command 'plant saplings'"). A right-click
/// on bare ground offers a sapling there and sending one's own feet there; the Plant tool lays one spot a click or a box of them a drag.
/// Part of KeeperView, in its own file.
/// </summary>
public sealed partial class KeeperView
{
    private PlayerKeeperWork playerWork;

    /// <summary>The player's own hands while the view is open (null in a friend's Haven, or closed).</summary>
    public PlayerKeeperWork PlayerWork => open ? playerWork : null;

    /// <summary>The ground at the middle of the view.</summary>
    public Vector3 ViewMiddle => rig != null ? rig.Target : player != null ? player.transform.position : transform.position;

    /// <summary>True while the Plant tool is on.</summary>
    public bool IsPlanting => open && plantPlacing;

    /// <summary>The Plant tool's button: on (a click lays a sapling's spot, a drag a box of them), or off.</summary>
    public void TogglePlanting()
    {
        if (!open)
        {
            return;
        }

        if (plantPlacing)
        {
            StopPlacing();
            return;
        }

        string why = PlantingOrders.WhyNot();
        if (why != null)
        {
            GameMessages.Post(why, MessageKind.Warning);
            return;
        }

        StopPlacing();
        plantPlacing = true;
        PlantingOrders.SaplingInStores(out int free);
        GameMessages.Post(InputDevices.UsingGamepad
            ? $"{GameInput.KeyLabel(GameInput.KeeperSelect)} plants one at the middle; hold {GameInput.KeyLabel(GameInput.KeeperBox)} and pan to plant a box. " +
              $"{free} in the stores. {GameInput.KeyLabel(GameInput.Back)} stops."
            : $"Click where a sapling should go, or drag a box to plant it evenly ({free} in the stores). Right-click stops.");
    }

    // The button let go with the Plant tool: one spot where it was pressed, or a box of them to where it is now.
    private void ReleasePlanting(bool dragged)
    {
        string why;
        int laid;
        if (dragged && RingSpot(out Vector3 to))
        {
            laid = PlantingOrders.PlaceInBox(boxGroundFrom, to, yawNow, out why);
        }
        else
        {
            laid = PlantingOrders.PlaceOne(boxGroundFrom, out why) ? 1 : 0;
        }

        if (laid == 0)
        {
            GameMessages.Post(why ?? "No sapling would take root there.", MessageKind.Warning);
            return;
        }

        PlantingOrders.SaplingInStores(out int left);
        GameMessages.Post($"{laid} {(laid == 1 ? "sapling" : "saplings")} to plant: whoever is free fetches one from a chest. {left} more in the stores.",
            MessageKind.Info);
        if (left <= 0)
        {
            StopPlacing();
        }
    }

    // A right-click on bare ground: a sapling there, or one's own feet sent there.
    private void GroundChoices()
    {
        if (!RingSpot(out Vector3 ground))
        {
            return;
        }

        var choices = new List<MenuAction>();
        // On a sapling's spot: it can be taken away.
        PlantingOrders.Order planned = PlantingOrders.Near(ground, PlantMarkRadius * 2f);
        if (planned != null)
        {
            choices.Add(new MenuAction("Don't plant here", "Takes this sapling's spot away", true, () =>
            {
                PlantingOrders.Release(planned);
                PlantingOrders.Done(planned);
                GameMessages.Post("That sapling won't be planted.", MessageKind.Info);
            }) { Icon = "Cross" });
        }

        string plantWhy = PlantingOrders.WhyNot();
        ItemDefinition sapling = PlantingOrders.SaplingInStores(out int free);
        if (plantWhy == null && !PlantedTrees.CanPlantAt(ground, sapling.Sapling, out string groundWhy))
        {
            plantWhy = groundWhy;
        }

        // Only looking: no orders yet, but one's own feet go where they are sent.
        if (!IsLookOnly)
        {
            choices.Add(new MenuAction(sapling != null ? $"Plant a {sapling.DisplayName.ToLowerInvariant()}" : "Plant a sapling",
                plantWhy ?? $"{free} in the stores; someone free plants it", plantWhy == null, () =>
                {
                    if (PlantingOrders.PlaceOne(ground, out string why))
                    {
                        GameMessages.Post("A sapling to plant there: whoever is free fetches one from a chest.", MessageKind.Info);
                    }
                    else
                    {
                        GameMessages.Post(why, MessageKind.Warning);
                    }
                }) { Icon = "Wheat" });
            choices.Add(new MenuAction("Plant saplings by box", "Drag a box: planted evenly over it", plantWhy == null || sapling != null, TogglePlanting) { Icon = "Pencil" });
        }

        if (playerWork != null)
        {
            choices.Add(new MenuAction("Go there yourself", "Your own feet walk there and wait", true, () => playerWork.GoTo(ground)) { Icon = "Lead" });
        }

        if (choices.Count > 0)
        {
            ChoiceMenu.Show("Here", choices, gameObject);
        }
    }

    /// <summary>Sends the player's own hands to raise or mend <paramref name="construction"/> now.</summary>
    public void SendPlayerTo(Construction construction)
    {
        if (playerWork == null || construction == null || !open)
        {
            return;
        }

        playerWork.Build(construction);
        GameMessages.Post(construction.IsRepairing ? $"You go to mend the {construction.Definition.DisplayName}." : $"You go to raise the {construction.Definition.DisplayName}.",
            MessageKind.Info);
    }
}
