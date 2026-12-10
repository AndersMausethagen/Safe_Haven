using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A stack lying in the world, dropped from the bag (ItemInventory.Drop) and waiting to be picked up. It keeps the whole
/// ItemStack, wear and essence work included, in a one-slot container, so it is saved the way any other slot is. At home a
/// drop stays through saves and raids until it is picked up; one a player tossed goes after an hour of play (DroppedItemSettings),
/// while what fell for want of room stays. A raid scene isn't persistent, so what is dropped there stays behind with the raid.
/// <para>
/// Shows the item's own model, or a sack for the many items that have none. It has no collider on purpose: nobody trips on
/// it, nothing lands on it, and Interactable measures its reach from the object when there are no colliders.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "personal loot: a shared drop is claimed through the host (CoopDrops)")]
public sealed class DroppedItem : MonoBehaviour, ISaveable, IInteractionName, IInteractionVerb
{
    private const float HandHeight = 1.1f;
    private const float GroundSearch = 3f;
    private const float WaterReach = 1.5f;
    private const float ThrowSeconds = 0.3f;
    private const float ThrowArc = 0.5f;
    // How far from where something falls a like stack lying there still takes it (Heap): a drop lands Reach ahead (1.1 m) or at the feet,
    // scattered 0.45 m, so a player working one node finds the last fall within this.
    private const float HeapReach = 2.5f;

    [Serializable]
    private struct Saved
    {
        public List<SlotSaveData> slots;
        /// <summary>Newly had and not yet counted (a reward or a find the full bag and stash let fall). Missing in older saves: false.</summary>
        public bool unclaimed;
        /// <summary>Its ArrivalCause, when unclaimed.</summary>
        public int cause;
        /// <summary>Seconds of play it has lain there. Missing in older saves: 0.</summary>
        public float lying;
        /// <summary>Put down by a player on purpose (the bag's Drop), so it goes after the hour. Missing in older saves: false, kept.</summary>
        public bool tossed;
    }

    private static readonly List<DroppedItem> all = new List<DroppedItem>();

    [Tooltip("What moves when the stack is thrown down. The item's model is put in here.")]
    [SerializeField] private Transform visual;
    [Tooltip("Shown for items without a model of their own.")]
    [SerializeField] private GameObject sack;

    private Interactable interactable;
    private ItemContainer held;
    private Transform model;
    private Vector3 thrownFrom;
    private float thrown = 1f;
    // Why it came, while it is newly had and not yet counted (ItemDelivery: a reward or a find that fell for want of room). Picked up,
    // it is counted then, once; a drop put down by a player has none, so dropping and picking up again counts for nothing.
    private ArrivalCause? unclaimed;
    // Seconds of play it has lain (the user, 2026-12-02: "Tossed items on the ground should disappear after 1 hour").
    private float lying;
    // Tossed: put down by a player on purpose (DropByChoice). Only a tossed stack goes after the hour: what fell for want of room (a refund,
    // a salvage, a dead horse's saddle and load, a spirit's gift) is the player's and lay there for good before the hour came in, and went
    // unsaid with it (bug hunt 2026-12-03).
    private bool tossed;

    /// <summary>Seconds of play this stack has lain on the ground.</summary>
    public float LyingSeconds => lying;

    /// <summary>Put down by a player on purpose: it goes after DroppedItemSettings' time.</summary>
    public bool Tossed => tossed;

    /// <summary>Newly had and not yet counted: picking it up raises ItemObtained with this cause.</summary>
    public ArrivalCause? Unclaimed => unclaimed;

    private ItemContainer Held => held ??= new ItemContainer(1, 1);

    /// <summary>Every drop lying in the loaded scene.</summary>
    public static IReadOnlyList<DroppedItem> All => all;

    public ItemStack Stack => Held.GetSlot(0);
    public bool ShowsOwnModel => model != null;
    public string InteractionName => Stack.Count > 1 ? $"{Stack.Count} {Stack.DisplayName}" : Stack.DisplayName;
    public string Verb => "Pick up";
    public string SaveKey => "droppedItem";

    /// <summary>Raised when a player puts something on the ground (co-op shares it with friends on the run: CoopDrops).</summary>
    public static event System.Action<DroppedItem> DroppedByPlayer;

    /// <summary>Co-op: the drop's name in every friend's game on the run, or null when it is only here.</summary>
    public string ShareId { get; set; }

    /// <summary>A friend's drop made here (co-op): at its spot, holding what it held (its saved state). Null when it can't be.</summary>
    public static DroppedItem PlaceAt(string state, Vector3 at, Quaternion facing)
    {
        DroppedItemSettings settings = DroppedItemSettings.Current;
        if (settings.Prefab == null || string.IsNullOrEmpty(state))
        {
            return null;
        }

        var dropped = SaveableEntity.Spawn(settings.Prefab, at, facing).GetComponent<DroppedItem>();
        ((ISaveable)dropped).RestoreState(state);
        return dropped != null && !dropped.Stack.IsEmpty ? dropped : null;
    }

    /// <summary>Taken by someone else (co-op): it goes, without a word.</summary>
    public void Vanish() => Remove();

    /// <summary>
    /// A player putting something down on purpose (the inventory's Drop): as <see cref="Drop"/>, and friends on a raid
    /// together see it too (<see cref="DroppedByPlayer"/>). What falls out of a full bag is not offered to friends.
    /// </summary>
    public static DroppedItem DropByChoice(Transform user, ItemStack stack)
    {
        DroppedItem dropped = Drop(user, stack);
        if (dropped != null)
        {
            dropped.tossed = true;
            DroppedByPlayer?.Invoke(dropped);
        }

        return dropped;
    }

    /// <summary>Puts a stack on the ground in front of someone. Null when it can't be, and then the stack is still theirs.
    /// <paramref name="newlyHad"/>: why it came, when it is a find or a reward not yet counted (ItemDelivery); counted when picked up.</summary>
    public static DroppedItem Drop(Transform user, ItemStack stack, ArrivalCause? newlyHad = null)
    {
        if (newlyHad.HasValue && !ArrivalCauses.IsNewlyHad(newlyHad.Value))
        {
            newlyHad = null;
        }

        DroppedItemSettings settings = DroppedItemSettings.Current;
        if (settings.Prefab == null)
        {
            Debug.LogWarning("DroppedItemSettings has no prefab, so nothing can be dropped.", settings);
            return null;
        }

        // More than one stack's worth goes down as several: a drop holds one slot, and the rest was cut off while the message said it
        // lay at the player's feet (90 pennies salvaged into a full bag left 50).
        int most = stack.IsEmpty ? 0 : Mathf.Max(1, stack.Item.MaximumStack);
        while (most > 0 && stack.Count > most)
        {
            Drop(user, stack.WithCount(most), newlyHad);
            stack = stack.WithCount(stack.Count - most);
        }

        Quaternion facing = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        var dropped = SaveableEntity.Spawn(settings.Prefab, FindSpot(user, settings), facing).GetComponent<DroppedItem>();
        dropped.Hold(stack);
        dropped.unclaimed = newlyHad;
        dropped.ThrowFrom(user.position + Vector3.up * HandHeight);
        AudioManager.Play(AudioManager.Sounds?.ItemDropped, dropped.transform.position);
        return dropped;
    }

    /// <summary>
    /// What falls for want of room (ItemDelivery: a full bag's find, a reward, a refund): onto a like stack that fell near here and still
    /// lies, as far as it holds (<see cref="Heap"/>), and the rest as <see cref="Drop"/>. A full bag gathering a vein left a sack for
    /// every swing (items-4). Never for a stack put down on purpose (DropByChoice), which keeps its own hour, and never in a Haven shared
    /// with friends, where each fall is a drop of its own (<see cref="Heap"/> says why).
    /// </summary>
    public static void Fall(Transform user, ItemStack stack, ArrivalCause? newlyHad)
    {
        if (user == null || stack.IsEmpty)
        {
            return;
        }

        int heaped = Heap(all, user.position, stack, newlyHad);
        if (heaped < stack.Count)
        {
            Drop(user, stack.WithCount(stack.Count - heaped), newlyHad);
        }
    }

    /// <summary>
    /// Adds as much of <paramref name="stack"/> as fits onto the stacks among <paramref name="lying"/> within reach of <paramref name="at"/>
    /// that hold the same and came the same way: fallen rather than tossed (a tossed stack goes after its hour, and would take a find with
    /// it), had for the same cause (a refund on a find would be counted as one when picked up), and only in this game (a friend's shared
    /// drop is claimed through the host). Never in a Haven shared with friends (<see cref="Place.InASharedHaven"/>): every drop there is
    /// kept in step between the games (HavenSync, whoever changed it last wins), so a heap racing a friend's pickup within a look could
    /// double the sack or delete it; each fall is a drop of its own there. Returns how many went.
    /// </summary>
    public static int Heap(IReadOnlyList<DroppedItem> lying, Vector3 at, ItemStack stack, ArrivalCause? newlyHad)
    {
        if (lying == null || stack.IsEmpty || Place.InASharedHaven)
        {
            return 0;
        }

        if (newlyHad.HasValue && !ArrivalCauses.IsNewlyHad(newlyHad.Value))
        {
            newlyHad = null;
        }

        int heaped = 0;
        float most = HeapReach * HeapReach;
        for (int i = 0; i < lying.Count && heaped < stack.Count; i++)
        {
            DroppedItem drop = lying[i];
            if (drop == null || drop.tossed || !string.IsNullOrEmpty(drop.ShareId) || drop.unclaimed != newlyHad || drop.Stack.IsEmpty
                || drop.Stack.Item != stack.Item || (drop.transform.position - at).sqrMagnitude > most)
            {
                continue;
            }

            int added = drop.Held.AddStack(stack.WithCount(stack.Count - heaped));
            if (added > 0)
            {
                heaped += added;
                AudioManager.Play(AudioManager.Sounds?.ItemDropped, drop.transform.position);
            }
        }

        return heaped;
    }

    /// <summary>
    /// What among <paramref name="lying"/> fell for want of room and was never picked up: newly had and not yet counted (a find or a reward
    /// the full bag let fall), by item. A stack put down on purpose is not among it. At a raid's end it is left behind (RaidDirector: the
    /// summary counts it, as loot that didn't fit was counted when it was deleted).
    /// </summary>
    public static List<ItemAmount> NeverPickedUp(IEnumerable<DroppedItem> lying)
    {
        var left = new List<ItemAmount>();
        if (lying == null)
        {
            return left;
        }

        foreach (DroppedItem drop in lying)
        {
            if (drop == null || !drop.unclaimed.HasValue || drop.Stack.IsEmpty)
            {
                continue;
            }

            ItemStack stack = drop.Stack;
            int at = left.FindIndex(entry => entry.Item == stack.Item);
            if (at >= 0)
            {
                left[at] = new ItemAmount(stack.Item, left[at].Amount + stack.Count);
            }
            else
            {
                left.Add(new ItemAmount(stack.Item, stack.Count));
            }
        }

        return left;
    }

    /// <summary>Moves what fits into a bag, and returns how many went. Raises nothing: dropping an item and picking it up again must not
    /// count towards a quest. A find that fell unclaimed is counted by <see cref="PickUp"/>.</summary>
    public int TakeInto(ItemContainer bag) => Held.TransferTo(0, bag);

    /// <summary>Gives this drop its stack and shows it.</summary>
    public void Hold(ItemStack stack)
    {
        Held.SetSlot(0, stack);
        Show();
    }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Completed.AddListener(OnPickedUp);
        all.Add(this);
    }

    private void OnDestroy()
    {
        all.Remove(this);
        interactable.Completed.RemoveListener(OnPickedUp);
    }

    // Entering play mode doesn't reload scripts in this project, so statics are reset here.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        all.Clear();
        DroppedByPlayer = null;
    }

    private void Update()
    {
        if (thrown < 1f)
        {
            thrown = Mathf.Min(1f, thrown + Time.deltaTime / ThrowSeconds);
            Vector3 offset = Vector3.Lerp(thrownFrom, Vector3.zero, thrown) + Vector3.up * (4f * ThrowArc * thrown * (1f - thrown));
            visual.localPosition = Quaternion.Inverse(transform.rotation) * offset;
        }

        if (Age(Time.deltaTime))
        {
            Remove();
        }
    }

    /// <summary>Lies <paramref name="seconds"/> longer. True once a tossed stack has lain DroppedItemSettings' time and should be gone.
    /// Anything that fell rather than was tossed (a reward or find, a refund, a salvage from a full bag) is never lost this way.</summary>
    public bool Age(float seconds)
    {
        if (!tossed || unclaimed.HasValue)
        {
            return false;
        }

        lying += seconds;
        float after = DroppedItemSettings.Current != null ? DroppedItemSettings.Current.VanishAfterSeconds : 0f;
        return after > 0f && lying >= after;
    }

    private void ThrowFrom(Vector3 position)
    {
        thrownFrom = position - transform.position;
        thrown = 0f;
    }

    private void OnPickedUp()
    {
        // Shared with friends on a raid together: the host decides who gets it (CoopDrops), then PickUp follows.
        if (CoopDrops.Current != null && CoopDrops.Current.Claim(this, interactable.Interactor))
        {
            return;
        }

        PickUp(interactable.Interactor);
    }

    /// <summary>Into the user's bag, as much as fits.</summary>
    public void PickUp(GameObject user)
    {
        ItemInventory bag = user != null ? user.GetComponentInParent<ItemInventory>() : null;
        if (bag == null)
        {
            return;
        }

        ItemStack stack = Stack;
        int moved = TakeInto(bag.Container);
        if (moved <= 0)
        {
            GameMessages.Post($"No room in your bag for {stack.DisplayName}.", MessageKind.Warning);
            return;
        }

        // A reward or a find that fell for want of room is had now: counted once, for what was taken (the rest stays unclaimed). Only
        // its owner's: in a friend's Haven (co-op) a drop lying there is the host's reward, never the guest's find.
        if (unclaimed.HasValue && !Place.InFriendsHaven)
        {
            // ItemObtained plays the pickup sound itself (AudioManager).
            GameEvents.Raise(new GameEvent(GameEventKind.ItemObtained, stack.Item, moved, bag.gameObject, cause: unclaimed.Value));
        }
        else
        {
            AudioManager.Play(Rarity.StyleOf(stack.Item.Rarity).PickupSound, transform.position);
        }
        if (Stack.IsEmpty)
        {
            GameMessages.Post($"Picked up {moved} {stack.DisplayName}.", MessageKind.Gain);
            Remove();
        }
        else
        {
            GameMessages.Post($"Bag full, still on the ground: {InteractionName}", MessageKind.Warning);
        }
    }

    private void Remove() => SaveableEntity.RemoveForGood(gameObject);

    // Ahead of the user. With a wall in the way, or a drop there too far to reach back from, it lands at their feet.
    private static Vector3 FindSpot(Transform user, DroppedItemSettings settings)
    {
        Vector3 hands = user.position + Vector3.up * HandHeight;
        Vector2 scatter = UnityEngine.Random.insideUnitCircle * settings.Scatter;
        Vector3 ahead = hands + user.forward * settings.Reach + new Vector3(scatter.x, 0f, scatter.y);
        bool clear = !Physics.Linecast(hands, ahead, Transport.GroundMask, QueryTriggerInteraction.Ignore);
        if (!(clear && TryFindGround(ahead, out Vector3 spot)) && !TryFindGround(hands, out spot))
        {
            spot = user.position;
        }

        // Floats instead of sinking out of sight.
        if (WaterSurface.TryFind(spot + Vector3.up * WaterReach, WaterReach, out float surface) && surface > spot.y)
        {
            spot.y = surface;
        }

        return spot;
    }

    // The first thing below that stays put: not the user, a creature or anything on wheels.
    private static bool TryFindGround(Vector3 from, out Vector3 point)
    {
        RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, GroundSearch, Transport.GroundMask, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.attachedRigidbody == null && !(hit.collider is CharacterController) && hit.collider.GetComponentInParent<NavMeshAgent>() == null)
            {
                point = hit.point;
                return true;
            }
        }

        point = default;
        return false;
    }

    private void Show()
    {
        ItemDefinition item = Stack.Item;
        GameObject source = item == null ? null : item.Prefab != null ? item.Prefab : item.HeldModel;
        if (model == null && source != null)
        {
            model = CopyModel(source);
        }

        if (sack != null)
        {
            sack.SetActive(model == null);
        }
    }

    // Only the meshes: a held model can carry lights, and a world model what makes it a world object. A skinned model has
    // no plain meshes, and is shown as a sack.
    private Transform CopyModel(GameObject source)
    {
        var copy = new GameObject("Model").transform;
        copy.SetParent(visual, false);
        Matrix4x4 toModel = Matrix4x4.Scale(source.transform.localScale) * source.transform.worldToLocalMatrix;
        foreach (MeshFilter part in source.GetComponentsInChildren<MeshFilter>(true))
        {
            if (part.sharedMesh == null || !part.TryGetComponent(out MeshRenderer look))
            {
                continue;
            }

            var piece = new GameObject(part.name, typeof(MeshFilter), typeof(MeshRenderer));
            Matrix4x4 place = toModel * part.transform.localToWorldMatrix;
            piece.transform.SetParent(copy, false);
            piece.transform.SetLocalPositionAndRotation(place.GetPosition(), place.rotation);
            piece.transform.localScale = place.lossyScale;
            piece.GetComponent<MeshFilter>().sharedMesh = part.sharedMesh;
            piece.GetComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
        }

        if (copy.childCount == 0)
        {
            DestroyImmediate(copy.gameObject);
            return null;
        }

        LayDown(copy);
        return copy;
    }

    // A held model stands however the hand holds it: turned to lie on its flattest side, resting on the spot.
    private void LayDown(Transform copy)
    {
        Quaternion facing = transform.rotation;
        transform.rotation = Quaternion.identity;
        Vector3 size = BoundsOf(copy).size;
        if (size.x < size.y && size.x <= size.z)
        {
            copy.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
        else if (size.z < size.y)
        {
            copy.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        Bounds bounds = BoundsOf(copy);
        Vector3 spot = transform.position;
        copy.position += new Vector3(spot.x - bounds.center.x, spot.y - bounds.min.y, spot.z - bounds.center.z);
        transform.rotation = facing;
    }

    private static Bounds BoundsOf(Transform copy)
    {
        var renderers = copy.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        return bounds;
    }

    public string CaptureState() => JsonUtility.ToJson(new Saved
    {
        slots = SaveMapper.ToSlots(Held),
        unclaimed = unclaimed.HasValue,
        cause = unclaimed.HasValue ? (int)unclaimed.Value : 0,
        lying = lying,
        tossed = tossed,
    });

    public void RestoreState(string state)
    {
        Saved saved = JsonUtility.FromJson<Saved>(state);
        unclaimed = saved.unclaimed ? (ArrivalCause)saved.cause : (ArrivalCause?)null;
        lying = saved.lying;
        tossed = saved.tossed;
        var content = ContentDatabase.Current;
        if (saved.slots != null && content != null)
        {
            Held.Clear();
            SaveMapper.ReadSlots(saved.slots, Held, content, new List<string>());
        }

        // An item taken out of the game since this was saved.
        if (Stack.IsEmpty)
        {
            Remove();
            return;
        }

        Show();
    }
}
