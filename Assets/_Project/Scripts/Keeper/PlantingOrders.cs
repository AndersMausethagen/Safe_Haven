using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Saplings the Keeper asked to have planted (the user, 2026-12-02: "Give the player the ability to give the 'plant sapling' command from
/// the keepers view... right clicking on plantable terrain... or by dragging a square with the command 'plant saplings'"): one spot each,
/// laid only where a sapling would take root and never on top of another. Each is worked as the player would: someone free (ResidentLife
/// .PlantSapling) walks to a chest, carries a sapling to the spot and kneels to set it in, the sapling leaving the stores only then; or the
/// player's own hands do it in the Keeper's view (PlayerKeeperWork). <see cref="Tick"/> hands waiting ones out, from KeeperView's Update.
/// The spots belong to the home (SettlementState.Plantings) and are saved with it (2026-12-03); who has taken one is not, and is found
/// again. Only in one's own Haven.
/// </summary>
public static class PlantingOrders
{
    /// <summary>One spot to plant, the sapling for it, and who has taken it (a ResidentLife or the player's PlayerKeeperWork), if anyone.</summary>
    public sealed class Order
    {
        public Vector3 Spot;
        public ItemDefinition Sapling;
        // Not saved: whoever was at it starts again from the spot after a load.
        public object Taker;
        public float TakenAt;
    }

    // Spots are kept at least this far apart (a sapling's own spacing is checked against grown trees by PlantedTrees).
    private const float LeastApart = 3f;
    // A box's spots: a grid this far apart, each nudged by up to Jitter of it, so a planted wood isn't a parade ground.
    private const float BoxStep = 4.5f;
    private const float Jitter = 0.35f;
    // A taker who hasn't planted in this long gives it up.
    private const float TakenLongest = 240f;
    private const float TickSeconds = 2f;
    private const int SentPerTick = 2;

    private static readonly Dictionary<ItemDefinition, int> counted = new Dictionary<ItemDefinition, int>();
    private static readonly List<Order> none = new List<Order>();
    private static float nextTick;

    /// <summary>Every spot waiting or being planted, in one's own Haven (none in a friend's).</summary>
    public static IReadOnlyList<Order> All => HavenVisit.IsVisiting || GameSession.Home == null ? none : GameSession.Home.Plantings;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => ForgetGame();

    /// <summary>A new game or a load: the spots come with the home's state; only the pacing is forgotten here.</summary>
    public static void ForgetGame() => nextTick = 0f;

    private static ItemContainer Stores => GameSession.Stash != null ? GameSession.Stash.Items : null;

    /// <summary>The sapling the stores hold most of, and how many of it are not yet promised to a spot; null when there are none.</summary>
    public static ItemDefinition SaplingInStores(out int free)
    {
        free = 0;
        ItemContainer stores = Stores;
        ItemDefinition best = null;
        int most = 0;
        counted.Clear();
        for (int i = 0; stores != null && i < stores.SlotCount; i++)
        {
            ItemStack stack = stores.GetSlot(i);
            if (!stack.IsEmpty && stack.Item.IsSapling && stack.Item.Sapling != null)
            {
                counted[stack.Item] = (counted.TryGetValue(stack.Item, out int had) ? had : 0) + stack.Count;
            }
        }

        foreach (KeyValuePair<ItemDefinition, int> kind in counted)
        {
            int left = kind.Value - Promised(kind.Key);
            if (left > most)
            {
                most = left;
                best = kind.Key;
            }
        }

        counted.Clear();
        free = most;
        return best;
    }

    /// <summary>Spots waiting for <paramref name="sapling"/>.</summary>
    public static int Promised(ItemDefinition sapling)
    {
        int count = 0;
        foreach (Order order in All)
        {
            count += order.Sapling == sapling ? 1 : 0;
        }

        return count;
    }

    /// <summary>Why no planting can be ordered now, or null.</summary>
    public static string WhyNot()
    {
        if (HavenVisit.IsVisiting)
        {
            return "Saplings are planted in your own Haven.";
        }

        if (PlantedTrees.Current == null)
        {
            return "Nothing takes root here.";
        }

        SaplingInStores(out int free);
        if (free <= 0)
        {
            return "No saplings in the stores (a woodcutter's ring leaves some, and the Elder Sapling grows two).";
        }

        // A sapling is fetched from a chest (ResidentLife.PlantSapling): with none, the spots would wait for ever, saying nothing.
        Vector3 home = HomePortal.Current != null ? HomePortal.Current.transform.position : Vector3.zero;
        return StashChest.Nearest(home, float.MaxValue) == null ? "No chest to fetch a sapling from: build a Small Chest or a Storage Shed first." : null;
    }

    /// <summary>Lays a spot at <paramref name="at"/> for the sapling the stores hold most of. False, with why, where none can be.</summary>
    public static bool PlaceOne(Vector3 at, out string why)
    {
        why = WhyNot();
        if (why != null)
        {
            return false;
        }

        ItemDefinition sapling = SaplingInStores(out _);
        if (!Fits(at, sapling, out why))
        {
            return false;
        }

        GameSession.Home.AddPlanting(new Order { Spot = at, Sapling = sapling });
        return true;
    }

    /// <summary>
    /// Spots over the ground box from <paramref name="a"/> to <paramref name="b"/> (square to the view's <paramref name="yaw"/>): a grid nudged
    /// at random, only where a sapling would grow, as many as the stores hold. Returns how many were laid.
    /// </summary>
    public static int PlaceInBox(Vector3 a, Vector3 b, float yaw, out string why)
    {
        why = WhyNot();
        if (why != null)
        {
            return 0;
        }

        ItemDefinition sapling = SaplingInStores(out int free);
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
        Vector3 local = Quaternion.Inverse(turn) * (b - a);
        Vector3 middle = (a + b) * 0.5f;
        float halfX = Mathf.Abs(local.x) * 0.5f, halfZ = Mathf.Abs(local.z) * 0.5f;
        int laid = 0;
        string lastWhy = null;
        for (float z = -halfZ + BoxStep * 0.5f; z <= halfZ && laid < free; z += BoxStep)
        {
            for (float x = -halfX + BoxStep * 0.5f; x <= halfX && laid < free; x += BoxStep)
            {
                Vector2 nudge = Random.insideUnitCircle * BoxStep * Jitter;
                Vector3 spot = middle + turn * new Vector3(x + nudge.x, 0f, z + nudge.y);
                if (Fits(spot, sapling, out string not))
                {
                    GameSession.Home.AddPlanting(new Order { Spot = spot, Sapling = sapling });
                    laid++;
                }
                else
                {
                    lastWhy = not;
                }
            }
        }

        why = laid == 0 ? lastWhy ?? "The box is too small for a sapling." : null;
        return laid;
    }

    // Where a sapling would take root, and no other spot is close.
    private static bool Fits(Vector3 at, ItemDefinition sapling, out string why)
    {
        if (Near(at, LeastApart) != null)
        {
            why = "Another sapling is to go there.";
            return false;
        }

        return PlantedTrees.Current.CanPlant(at, sapling.Sapling, out why);
    }

    /// <summary>The spot within <paramref name="radius"/> of <paramref name="at"/> nearest it, or null.</summary>
    public static Order Near(Vector3 at, float radius)
    {
        Order best = null;
        float nearest = radius * radius;
        foreach (Order order in All)
        {
            Vector3 apart = order.Spot - at;
            apart.y = 0f;
            if (apart.sqrMagnitude < nearest)
            {
                nearest = apart.sqrMagnitude;
                best = order;
            }
        }

        return best;
    }

    /// <summary>Fills <paramref name="spots"/> with where every spot is (the Keeper's view draws them).</summary>
    public static void Spots(List<Vector3> spots)
    {
        spots.Clear();
        foreach (Order order in All)
        {
            spots.Add(order.Spot);
        }
    }

    /// <summary>Takes the waiting spot nearest <paramref name="near"/> for <paramref name="taker"/>, or null when none waits. Only a spot
    /// whose sapling is to be had: in the stores, or in <paramref name="bag"/> when given (the player's own).</summary>
    public static Order Take(Vector3 near, object taker, ItemContainer bag = null)
    {
        ItemContainer stores = Stores;
        Order best = null;
        float bestDistance = float.MaxValue;
        foreach (Order order in All)
        {
            float distance = (order.Spot - near).sqrMagnitude;
            bool toBeHad = order.Sapling != null && ((stores != null && stores.Count(order.Sapling) > 0) || (bag != null && bag.Count(order.Sapling) > 0));
            if (order.Taker == null && toBeHad && distance < bestDistance)
            {
                best = order;
                bestDistance = distance;
            }
        }

        if (best != null)
        {
            best.Taker = taker;
            best.TakenAt = Time.time;
        }

        return best;
    }

    /// <summary>True while <paramref name="order"/> is still to be planted: one taken away meanwhile ("Don't plant here", Clear Area) isn't
    /// planted by whoever was on the way to it.</summary>
    public static bool IsLaid(Order order)
    {
        if (order == null)
        {
            return false;
        }

        foreach (Order one in All)
        {
            if (one == order)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts a taken spot back to wait for someone else.</summary>
    public static void Release(Order order)
    {
        if (order != null)
        {
            order.Taker = null;
        }
    }

    /// <summary>The spot is planted, or can't be any more: it goes.</summary>
    public static void Done(Order order)
    {
        if (order != null && !HavenVisit.IsVisiting)
        {
            GameSession.Home.RemovePlantings(one => one == order);
        }
    }

    /// <summary>Takes away the spots whose places fall inside <paramref name="box"/> on the screen of <paramref name="camera"/> (Clear Area's
    /// drag). Returns how many.</summary>
    public static int RemoveInScreenBox(Rect box, Camera camera)
    {
        if (camera == null || HavenVisit.IsVisiting)
        {
            return 0;
        }

        return GameSession.Home.RemovePlantings(order =>
        {
            Vector3 screen = camera.WorldToScreenPoint(order.Spot);
            return screen.z > 0f && box.Contains(new Vector2(screen.x, screen.y));
        });
    }

    /// <summary>Takes away the spots within <paramref name="radius"/> of <paramref name="at"/>. Returns how many.</summary>
    public static int RemoveNear(Vector3 at, float radius)
    {
        if (HavenVisit.IsVisiting)
        {
            return 0;
        }

        return GameSession.Home.RemovePlantings(order =>
        {
            Vector3 apart = order.Spot - at;
            apart.y = 0f;
            return apart.sqrMagnitude <= radius * radius;
        });
    }

    /// <summary>
    /// A few times a second at most: spots whose taker has moved on wait again, and waiting ones go to someone free (the nearest, a couple
    /// at a time), who walks for a sapling and plants it.
    /// </summary>
    public static void Tick()
    {
        IReadOnlyList<Order> orders = All;
        if (orders.Count == 0 || Time.time < nextTick || HavenVisit.IsVisiting)
        {
            return;
        }

        nextTick = Time.time + TickSeconds;
        DropWhatTheStoresCantFill();
        int sent = 0;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            Order order = orders[i];
            if (order.Taker != null && (!StillPlanting(order) || Time.time - order.TakenAt > TakenLongest))
            {
                order.Taker = null;
            }

            if (order.Taker != null || sent >= SentPerTick)
            {
                continue;
            }

            ResidentLife who = ResidentLife.ForAnErrand(order.Spot);
            if (who != null && who.FreeForSharedWork() && who.PlantSapling(order))
            {
                sent++;
            }
        }
    }

    // Saplings sold or taken out since the spots were laid: the waiting spots past what the stores hold go (newest first), so the count is
    // true and new ones can be laid when saplings come in again. One being planted keeps its sapling.
    private static void DropWhatTheStoresCantFill()
    {
        ItemContainer stores = Stores;
        IReadOnlyList<Order> orders = All;
        if (stores == null)
        {
            return;
        }

        int dropped = 0;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            Order order = orders[i];
            if (order.Taker != null || order.Sapling == null)
            {
                continue;
            }

            if (Promised(order.Sapling) > stores.Count(order.Sapling))
            {
                GameSession.Home.RemovePlantings(one => one == order);
                dropped++;
            }
        }

        if (dropped > 0)
        {
            GameMessages.Post($"Not enough saplings in the stores: {dropped} {(dropped == 1 ? "spot" : "spots")} left unplanted.", MessageKind.Warning);
        }
    }

    private static bool StillPlanting(Order order) =>
        order.Taker is ResidentLife life ? life != null && life.Planting == order
        : order.Taker is PlayerKeeperWork hands ? hands != null && hands.Planting == order
        : false;
}
