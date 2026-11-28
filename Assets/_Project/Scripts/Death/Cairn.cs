using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Where the player fell at home (the death rules, DeathRuleSet › Cairn): a pile of stones holding what the fall took from the bag
/// (and, under Harsh, what was worn), and the share of the lessons it gives back once it is emptied. It stays until it is emptied,
/// through saves and raids; a second fall makes a second cairn and nothing is destroyed. Marked on the map (MinimapHud). Only in the
/// player's own Haven: a fall in a friend's leaves nothing behind (HomeFalls). Taking back opens the loot window on it (LootWindow,
/// ILootSource; the user, 2026-11-28): a stack at a time, or Take all, which also puts gear back on.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.HostOnly, "the player's own: a visitor neither leaves one (HomeFalls) nor takes the host's")]
public sealed class Cairn : MonoBehaviour, ISaveable, IInteractionName, IInteractionVerb, IInteractionCondition, ILootSource
{
    private const int MostSlots = 96;
    private const float GroundSearch = 6f;

    [Serializable]
    private struct Saved
    {
        public List<SlotSaveData> slots;
        public List<AmountSaveData> lessons;
        public long fellUtc;
    }

    private static readonly List<Cairn> all = new List<Cairn>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => all.Clear();

    private readonly ItemContainer held = new ItemContainer(MostSlots, 1);
    private readonly List<AmountSaveData> lessons = new List<AmountSaveData>();
    private static readonly ResourceAmount[] NoResources = Array.Empty<ResourceAmount>();
    private Interactable interactable;
    private long fellUtc;
    private int before;
    private bool gone;

    /// <summary>Every cairn in the loaded scene.</summary>
    public static IReadOnlyList<Cairn> All => all;

    public string SaveKey => "cairn";
    public string InteractionName => "Your cairn";
    public string Verb => "Take back your things";
    public int Stacks => StacksIn(held);

    public string Title => InteractionName;
    public ItemContainer Items => held;
    public IReadOnlyList<ResourceAmount> Resources => NoResources;
    public int Version { get; private set; }
    public Vector3 Position => transform.position;
    public bool IsGone => this == null || gone;

    private void Awake() => interactable = GetComponent<Interactable>();

    private void OnEnable()
    {
        all.Add(this);
        interactable.Completed.AddListener(OnTaken);
    }

    private void OnDisable()
    {
        all.Remove(this);
        interactable.Completed.RemoveListener(OnTaken);
    }

    /// <summary>
    /// Leaves a cairn where <paramref name="player"/> fell with what the fall takes: the bag's contents but deployed gear (anything that
    /// wears) and the safe pocket; with <paramref name="takeGear"/>, the gear in the bag and what is worn too. Holds
    /// <paramref name="lessonsBack"/> to give back. Null when there is nothing to leave.
    /// </summary>
    public static Cairn Leave(GameObject player, Vector3 fellAt, bool takeGear, IReadOnlyDictionary<ProficiencyDefinition, int> lessonsBack)
    {
        DeathSettings assets = DeathSettings.Current;
        if (player == null || assets.CairnPrefab == null)
        {
            return null;
        }

        var taken = new ItemContainer(MostSlots, 1);
        if (player.TryGetComponent(out ItemInventory inventory))
        {
            ItemContainer bag = inventory.Container;
            for (int i = 0; i < bag.SlotCount; i++)
            {
                ItemStack stack = bag.GetSlot(i);
                if (!stack.IsEmpty && (takeGear || !stack.Item.HasDurability))
                {
                    bag.TransferTo(i, taken);
                }
            }
        }

        if (takeGear && player.TryGetComponent(out PlayerEquipment equipment) && equipment.Gear != null)
        {
            ItemContainer worn = equipment.Gear.Slots;
            for (int i = 0; i < worn.SlotCount; i++)
            {
                if (!worn.GetSlot(i).IsEmpty)
                {
                    worn.TransferTo(i, taken);
                }
            }
        }

        bool anyLessons = false;
        foreach (KeyValuePair<ProficiencyDefinition, int> lesson in lessonsBack)
        {
            anyLessons |= lesson.Value > 0;
        }

        if (StacksIn(taken) == 0 && !anyLessons)
        {
            return null;
        }

        Vector3 at = NavMesh.SamplePosition(fellAt, out NavMeshHit hit, GroundSearch, NavMesh.AllAreas) ? hit.position : fellAt;
        var cairn = SaveableEntity.Spawn(assets.CairnPrefab, at, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f)).GetComponent<Cairn>();
        for (int i = 0; i < taken.SlotCount; i++)
        {
            taken.TransferTo(i, cairn.held);
        }

        foreach (KeyValuePair<ProficiencyDefinition, int> lesson in lessonsBack)
        {
            if (lesson.Key != null && lesson.Value > 0)
            {
                cairn.lessons.Add(new AmountSaveData { id = lesson.Key.Id, amount = lesson.Value });
            }
        }

        cairn.fellUtc = DateTime.UtcNow.Ticks;
        return cairn;
    }

    public bool CanInteract(GameObject user, out string reason)
    {
        reason = HavenVisit.IsVisiting || user == null || user.GetComponent<ItemInventory>() == null ? "Only the one who fell here can take these back." : null;
        return reason == null;
    }

    // Opens the loot window on what lies here; a cairn holding only lessons gives them back at once.
    private void OnTaken()
    {
        GameObject user = interactable.Interactor;
        if (user == null || !user.TryGetComponent(out ItemInventory _))
        {
            return;
        }

        before = Mathf.Max(before, StacksIn(held));
        if (StacksIn(held) == 0)
        {
            Emptied();
            return;
        }

        LootWindow.Show(this, user);
    }

    /// <summary>Takes one stack back into the bag, as much as fits.</summary>
    public bool Take(int index, GameObject looter)
    {
        if (gone || looter == null || !looter.TryGetComponent(out ItemInventory inventory) || held.GetSlot(index).IsEmpty)
        {
            return false;
        }

        // Gear goes back on where its slot is free, as taking everything back always did: this very piece, from the cairn (tenth round:
        // equipping "the first of its kind in the bag" put an older spare on instead).
        if (looter.TryGetComponent(out PlayerEquipment equipment) && equipment.Gear != null && GearSet.CanEquip(held.GetSlot(index), out _)
            && GearSlots.TryFindSlot(held.GetSlot(index).Item, equipment.Gear.Slots, out GearSlot slot) && equipment.Gear.Get(slot).IsEmpty
            && equipment.Gear.EquipTo(held, index, slot, out _))
        {
            Version++;
            AfterTaking();
            return true;
        }

        int moved = held.TransferTo(index, inventory.Container);

        Version++;
        AfterTaking();
        return moved > 0;
    }

    public bool TakeResource(int index, GameObject looter) => false;

    /// <summary>Everything that fits goes back into the bag, gear put on again where its slot is free.</summary>
    public int TakeAll(GameObject looter, bool tell)
    {
        if (gone || looter == null || !looter.TryGetComponent(out ItemInventory inventory))
        {
            return StacksIn(held);
        }

        if (looter.TryGetComponent(out PlayerEquipment equipment) && equipment.Gear != null)
        {
            equipment.Gear.AutoEquipFrom(held);
        }

        for (int i = 0; i < held.SlotCount; i++)
        {
            held.TransferTo(i, inventory.Container);
        }

        Version++;
        int left = StacksIn(held);
        if (left > 0 && tell)
        {
            GameMessages.Post($"Your bag can't hold the rest: {left} stack{(left == 1 ? "" : "s")} still lie in the cairn.", MessageKind.Warning);
        }

        AfterTaking();
        return left;
    }

    private void AfterTaking()
    {
        if (StacksIn(held) == 0)
        {
            Emptied();
        }
    }

    // Once the cairn is empty, half the lessons come back with it and it is gone.
    private void Emptied()
    {
        if (gone)
        {
            return;
        }

        gone = true;
        var back = new List<string>();
        LevelingSettings settings = LevelingSettings.Current;
        foreach (AmountSaveData lesson in lessons)
        {
            ProficiencyDefinition skill = settings.FindSkill(lesson.id);
            if (skill != null && lesson.amount > 0 && GameSession.Progress.AddExperience(skill, lesson.amount, settings) >= 0)
            {
                back.Add($"{skill.DisplayName} +{lesson.amount}");
            }
        }

        string lines = back.Count > 0 ? $" Some of what you forgot comes back: {string.Join(", ", back)}." : "";
        GameMessages.Post($"You take back what you left{(before > 0 ? "" : " here")}.{lines}", MessageKind.Gain);
        double minutes = fellUtc > 0 ? (DateTime.UtcNow - new DateTime(fellUtc, DateTimeKind.Utc)).TotalMinutes : 0;
        PlaytestLogger.Note(PlaytestLog.CairnRecovered, before.ToString(), Mathf.RoundToInt((float)minutes * 60f), string.Join(", ", back));
        SaveableEntity.RemoveForGood(gameObject);
    }

    private static int StacksIn(ItemContainer container)
    {
        int stacks = 0;
        for (int i = 0; i < container.SlotCount; i++)
        {
            stacks += container.GetSlot(i).IsEmpty ? 0 : 1;
        }

        return stacks;
    }

    public string CaptureState() => JsonUtility.ToJson(new Saved { slots = SaveMapper.ToSlots(held), lessons = lessons, fellUtc = fellUtc });

    public void RestoreState(string state)
    {
        Saved saved = JsonUtility.FromJson<Saved>(state);
        var content = UnityEngine.Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        held.Clear();
        if (saved.slots != null && content != null)
        {
            SaveMapper.ReadSlots(saved.slots, held, content, new List<string>());
        }

        lessons.Clear();
        if (saved.lessons != null)
        {
            lessons.AddRange(saved.lessons);
        }

        fellUtc = saved.fellUtc;
        if (StacksIn(held) == 0 && lessons.Count == 0)
        {
            SaveableEntity.RemoveForGood(gameObject);
        }
    }
}
