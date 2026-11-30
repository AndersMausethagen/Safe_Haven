using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CodeUI;

/// <summary>
/// The Haven's fighters' kit, as a window like the player's own gear (the user, 2026-11-30: giving kit in talk, "give sword to X", was
/// clumsy). Laid out the way party games do it well (Baldur's Gate 3 and Bannerlord: the party along the side, switched without
/// closing; Dragon Age: a slot shows only what fits it; every gear screen: the comparison before the choice):
/// <list type="bullet">
/// <item>left, who fights beside the player (everyone with a way to fight), each with what they carry; click to switch;</item>
/// <item>middle, the one chosen: how they fight, their weapon and body piece as big slots with wear and how long until the piece is
/// theirs by name, and what it does for them (their blow against their own weapon's, the kit's gear score);</item>
/// <item>right, only what suits them, from the bag and (at home) the chests, best first; hovered, the game's item tooltip with its
/// arrows against what they carry in that hand (ItemTooltipView.ComparedTo).</item>
/// </list>
/// Click or drag a piece onto them to give it (what they had goes back to the bag); right-click a slot or drag it back to take it back;
/// "Give the best" fills both hands at once (CompanionKit.GiveBest), the light way. A piece from the bag window can be dragged in too.
/// The rules are CompanionKit's, as in talk (which stays). In a friend's Haven it only shows. Opened from talk ("Your kit") and the
/// resident's page ("Their kit").
/// </summary>
public sealed class PeopleKitWindow : MonoBehaviour
{
    private const float Width = 1180f;
    private const float Height = 720f;
    private const float Margin = 34f;
    private const float Top = 116f;
    private const float PeopleWidth = 250f;
    private const float MiddleX = Margin + PeopleWidth + 24f;
    private const float MiddleWidth = 380f;
    private const float RightX = MiddleX + MiddleWidth + 24f;
    private const float RightWidth = Width - Margin - RightX;
    private const float Cell = 62f;
    private const float Gap = 4f;
    private const float BigSlot = 104f;
    private const int MostPerSource = 18;
    private const int MostPeople = 7;

    // A piece that could be given: where it lies, and what it was when shown (a bag sorted since, or a friend at the chests, moves it:
    // then it is refused and the offers read again, never another piece given in its place).
    private readonly struct Offer
    {
        public Offer(ItemContainer from, int slot)
        {
            From = from;
            Slot = slot;
            Item = from != null && slot >= 0 && slot < from.SlotCount ? from.GetSlot(slot).Item : null;
        }

        public ItemContainer From { get; }
        public int Slot { get; }
        public ItemDefinition Item { get; }
        public ItemStack Stack => From.GetSlot(Slot);
        public bool Still => From != null && Slot >= 0 && Slot < From.SlotCount && Item != null && From.GetSlot(Slot).Item == Item;
    }

    // One grid of offers (the bag's or the chests'). Click gives; drag onto a hand gives; a hand dropped here is taken back.
    private sealed class Offers : IItemSlotHandler
    {
        private readonly PeopleKitWindow owner;
        private readonly RectTransform root;
        private readonly List<ItemSlotView> views = new List<ItemSlotView>();
        public readonly List<Offer> Shown = new List<Offer>();

        public Offers(PeopleKitWindow owner, RectTransform root)
        {
            this.owner = owner;
            this.root = root;
        }

        public RectTransform Root => root;

        public void Show(List<Offer> offers)
        {
            Shown.Clear();
            Shown.AddRange(offers);
            while (views.Count < Shown.Count)
            {
                ItemSlotView view = Instantiate(TransportSettings.Current.SlotPrefab, root);
                view.name = "Offer " + views.Count;
                view.Bind(this, views.Count);
                views.Add(view);
            }

            for (int i = 0; i < views.Count; i++)
            {
                bool used = i < Shown.Count;
                views[i].gameObject.SetActive(used);
                if (used)
                {
                    views[i].Show(Shown[i].Stack);
                }
            }
        }

        public void OnSlotClicked(ItemSlotView slot, PointerEventData eventData)
        {
            if (!eventData.dragging && eventData.button == PointerEventData.InputButton.Left && slot.Index < Shown.Count)
            {
                owner.Give(Shown[slot.Index], null);
            }
        }

        public void OnSlotDragStarted(ItemSlotView slot, PointerEventData eventData)
        {
            if (slot.Index < Shown.Count && eventData.button == PointerEventData.InputButton.Left)
            {
                owner.BeginDrag(Shown[slot.Index], -1, Shown[slot.Index].Stack.Item);
            }
        }

        public void OnSlotDragged(PointerEventData eventData) => owner.MoveGhost();

        public void OnSlotDropped(ItemSlotView target) => owner.DroppedOnOffers();

        public void OnSlotDragEnded() => owner.EndDrag();

        public void OnSlotHovered(ItemSlotView slot)
        {
            if (slot.Index < Shown.Count)
            {
                owner.Describe(Shown[slot.Index].Stack, "Click, or drag it onto them, to give it.");
            }
        }

        public void OnSlotUnhovered(ItemSlotView slot) => owner.Describe(ItemStack.Empty, null);
    }

    // The two hands: 0 the weapon, 1 the body piece.
    private sealed class Hands : IItemSlotHandler
    {
        private readonly PeopleKitWindow owner;

        public Hands(PeopleKitWindow owner) => this.owner = owner;

        public void OnSlotClicked(ItemSlotView slot, PointerEventData eventData)
        {
            if (eventData.dragging)
            {
                return;
            }

            if (eventData.button == PointerEventData.InputButton.Right)
            {
                owner.TakeBack(slot.Index == 0);
            }
            else if (eventData.button == PointerEventData.InputButton.Left)
            {
                // A click on a hand shows only what fits it; again, everything that suits them.
                owner.Filter(slot.Index);
            }
        }

        public void OnSlotDragStarted(ItemSlotView slot, PointerEventData eventData)
        {
            ItemStack piece = owner.PieceIn(slot.Index == 0);
            if (!piece.IsEmpty && eventData.button == PointerEventData.InputButton.Left)
            {
                owner.BeginDrag(default, slot.Index, piece.Item);
            }
        }

        public void OnSlotDragged(PointerEventData eventData) => owner.MoveGhost();

        public void OnSlotDropped(ItemSlotView target) => owner.DroppedOnHand(target.Index);

        public void OnSlotDragEnded() => owner.EndDrag();

        public void OnSlotHovered(ItemSlotView slot)
        {
            ItemStack piece = owner.PieceIn(slot.Index == 0);
            owner.Describe(piece, owner.HandWords(slot.Index == 0));
        }

        public void OnSlotUnhovered(ItemSlotView slot) => owner.Describe(ItemStack.Empty, null);
    }

    public static PeopleKitWindow Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    private UIWindow window;
    private RectTransform panel;
    private ItemTooltipView tooltip;
    private readonly List<KitButton> people = new List<KitButton>();
    private readonly List<ResidentDefinition> peopleShown = new List<ResidentDefinition>();
    private TMP_Text nameLabel;
    private TMP_Text howLabel;
    private readonly ItemSlotView[] hands = new ItemSlotView[2];
    private readonly TMP_Text[] handNames = new TMP_Text[2];
    private readonly TMP_Text[] handLines = new TMP_Text[2];
    private readonly KitStatRow[] statRows = new KitStatRow[2];
    private readonly KitButton[] actionButtons = new KitButton[2];
    private KitButton pageButton;
    private TMP_Text offersNote;
    private TMP_Text bagHeading;
    private RectTransform chestsPart;
    private Offers bagOffers;
    private Offers chestOffers;
    private Image ghost;
    private ResidentDefinition who;
    // -1: both hands; 0 the weapon; 1 the body piece.
    private int filter = -1;
    private float nextRefresh;
    private string shownKey = "-";

    // What is being dragged: an offer, or a hand (0 weapon, 1 body; -1 for an offer).
    private Offer dragOffer;
    private int dragHand = -1;
    private bool dragging;

    /// <summary>Opens it on <paramref name="resident"/> (one who fights; else the first who does), switching to them if it is open.</summary>
    public static void Show(ResidentDefinition resident)
    {
        if (Current == null)
        {
            var root = new GameObject("People Kit Window");
            root.SetActive(false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 206;
            UIRoot.ConfigureScaler(root.AddComponent<CanvasScaler>());
            root.AddComponent<GraphicRaycaster>();
            Current = root.AddComponent<PeopleKitWindow>();
            Current.Build(root.transform);
            root.SetActive(true);
        }

        Current.who = Fights(resident) ? resident : FirstFighter();
        Current.filter = -1;
        Current.shownKey = "-";
        Current.window.Open();
        HearthKit.FitToScreen(Current.panel, (RectTransform)Current.transform, Width, Height);
        Current.Refresh();
    }

    public static bool IsOpen => Current != null && Current.window != null && Current.window.IsOpen;

    /// <summary>True for someone of this Haven who fights beside the player (has a way to fight) and is at home.</summary>
    public static bool Fights(ResidentDefinition resident)
    {
        ResidentRecord record = resident != null ? GameSession.Here.Find(resident) : null;
        return record != null && resident.RaidCompanion != null && !record.IsAway;
    }

    private static ResidentDefinition FirstFighter()
    {
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record?.Resident != null && Fights(record.Resident))
            {
                return record.Resident;
            }
        }

        return null;
    }

    // Escape closes this window alone: it is opened over others (the raid window, whose plan Escape's close-all would end).
    private void OnEnable() => BackHandlers.Register(BackHandlers.WindowsPriority + 10, CloseOnBack);

    private void OnDisable()
    {
        BackHandlers.Unregister(CloseOnBack);
        if (Current == this)
        {
            ItemTooltipView.ComparedTo = null;
        }
    }

    private bool CloseOnBack()
    {
        if (window == null || !window.IsOpen)
        {
            return false;
        }

        window.Close();
        return true;
    }

    private void Update()
    {
        if (window == null || !window.IsOpen)
        {
            return;
        }

        tooltip.Follow(GameInput.PointerPosition);
        if (Time.unscaledTime >= nextRefresh)
        {
            Refresh();
        }
    }

    // ----- What it shows -----

    // The one chosen, while they still fight from here (one gone on a foray meanwhile isn't given kit).
    private ResidentRecord Record => who != null && Fights(who) ? GameSession.Here.Find(who) : null;

    // Changing kit is for the Haven's own keeper: in a friend's Haven it only shows.
    private static bool MayChange => !HavenVisit.InHostsHaven;

    private ItemContainer Bag => Player.Current != null && Player.Current.Bag != null ? Player.Current.Bag.Container : null;

    private static ItemContainer Chests => Place.StashUsable && GameSession.Stash != null ? GameSession.Stash.Items : null;

    private void Refresh()
    {
        nextRefresh = Time.unscaledTime + 0.4f;
        ResidentRecord record = Record;
        if (record == null)
        {
            who = FirstFighter();
            record = Record;
            if (record == null)
            {
                window.Close();
                return;
            }
        }

        // Read again only when something it shows changed (a piece moved, wear, the chosen one).
        string key = KeyOf(record);
        if (key == shownKey)
        {
            return;
        }

        shownKey = key;
        RefreshPeople();
        RefreshPerson(record);
        RefreshOffers(record);
    }

    private string KeyOf(ResidentRecord record)
    {
        var key = new System.Text.StringBuilder();
        key.Append(who.Id).Append('|').Append(filter).Append('|').Append(MayChange);
        // Everyone's kit, for the people column's lines too.
        foreach (ResidentRecord one in GameSession.Here.Residents)
        {
            if (one?.Resident != null && Fights(one.Resident))
            {
                key.Append('|').Append(one.Resident.Id).Append(Describe(one.KitWeapon)).Append(Describe(one.KitBody));
            }
        }
        foreach (ItemContainer container in new[] { Bag, Chests })
        {
            for (int i = 0; container != null && i < container.SlotCount; i++)
            {
                ItemStack stack = container.GetSlot(i);
                if (!stack.IsEmpty && (stack.Item.IsWeapon || stack.Item.IsArmor))
                {
                    key.Append(i).Append(Describe(stack));
                }
            }

            key.Append('#');
        }

        return key.ToString();
    }

    private static string Describe(ItemStack stack) => stack.IsEmpty ? "-" : $"{stack.Item.Id}:{stack.Durability:0.00}:{(int)stack.Quality}";

    private void RefreshPeople()
    {
        peopleShown.Clear();
        foreach (ResidentRecord record in GameSession.Here.Residents)
        {
            if (record?.Resident != null && Fights(record.Resident))
            {
                peopleShown.Add(record.Resident);
            }
        }

        // Seven rows fit above the foot (a row button needs its 62 for the second line); more fighters are reached from their own pages.
        while (people.Count < peopleShown.Count && people.Count < MostPeople)
        {
            int index = people.Count;
            people.Add(new KitButton(panel, Margin, Top + 40f + index * 68f, PeopleWidth, 62f, Choose, KitButtonShape.Row));
        }

        for (int i = 0; i < people.Count; i++)
        {
            ResidentDefinition person = i < peopleShown.Count ? peopleShown[i] : null;
            if (person == null)
            {
                people[i].Bind(null);
                continue;
            }

            ResidentRecord record = GameSession.Here.Find(person);
            string carries = record.KitWeapon.IsEmpty && record.KitBody.IsEmpty ? "Their own kit"
                : string.Join(", ", new[] { record.KitWeapon, record.KitBody }.Where(p => !p.IsEmpty).Select(p => p.Item.DisplayName));
            ResidentDefinition chosen = person;
            people[i].Bind(new MenuAction(person.DisplayName, carries, true, () => Select(chosen))
            {
                Icon = person.RaidCompanion.IsRanged ? "Crit" : "Sword",
                Current = person == who,
            });
        }
    }

    private void RefreshPerson(ResidentRecord record)
    {
        UIStyle style = UIStyle.Current;
        CompanionDefinition how = who.RaidCompanion;
        nameLabel.text = who.DisplayName;
        ResidentDefinition person = who;
        pageButton.Bind(new MenuAction("Their page", "Home, work and story", true, () =>
        {
            window.Close();
            ResidentWindow.Show(person);
        }) { Icon = "House" });
        howLabel.text = how.IsRanged ? "Fights with a bow: give them a bow." : "Fights up close: give them a blade or a maul.";
        for (int i = 0; i < 2; i++)
        {
            bool weapon = i == 0;
            ItemStack piece = weapon ? record.KitWeapon : record.KitBody;
            hands[i].Show(piece, isEquipped: filter == i);
            if (piece.IsEmpty)
            {
                hands[i].SetPlaceholder(weapon ? "Weapon" : "Body");
            }

            hands[i].SetDimmed(filter >= 0 && filter != i);
            handNames[i].text = piece.IsEmpty ? (weapon ? "Their own weapon" : "Their own clothes") : CompanionKit.NameOf(record, weapon);
            int raids = CompanionKit.RaidsWith(record, weapon);
            int named = PeopleSettings.Current.KitNamedAfter;
            handLines[i].text = piece.IsEmpty ? (weapon ? "Nothing given: they fight with their kind's own." : "Nothing given.")
                : (piece.IsBroken ? $"<color={style.DangerHex}>Broken: take it back and mend it.</color>"
                    // Nearly worn through (CompanionKit.Warning's rule): the warning colour, beside the hand it is in.
                    : piece.Item.HasDurability && piece.Durability < CompanionKit.WornBelow
                        ? $"<color={style.WarningHex}>{Mathf.RoundToInt(piece.Durability * 100f)}% sound: one more raid may break it</color>"
                        : $"{Mathf.RoundToInt(piece.Durability * 100f)}% sound")
                  + (CompanionKit.IsTheirs(record, weapon) ? " · theirs by name" : $" · theirs after {Mathf.Max(0, named - raids)} more raid{(named - raids == 1 ? "" : "s")}");
        }

        float scale = CompanionKit.DamageScale(record, how);
        statRows[0].Set(record.KitWeapon.IsEmpty ? "Their own" : $"×{scale:0.0#} of their own", Mathf.Clamp01(scale / 3f), style.Accent, style.Warning);
        int score = (record.KitWeapon.IsEmpty ? 0 : GearScore.Of(record.KitWeapon)) + (record.KitBody.IsEmpty ? 0 : GearScore.Of(record.KitBody));
        statRows[1].Set(score > 0 ? score.ToString() : "None given", 0f, style.Accent, style.Accent);

        bool may = MayChange;
        bool any = !record.KitWeapon.IsEmpty || !record.KitBody.IsEmpty;
        // Greyed when nothing better is at hand, so the light way says so before it is pressed.
        bool better = false;
        foreach (bool weapon in new[] { true, false })
        {
            float now = CompanionKit.Score(record, weapon ? record.KitWeapon : record.KitBody, weapon);
            CompanionKit.Best(record, Bag, weapon, out float inBag);
            CompanionKit.Best(record, Chests, weapon, out float inChests);
            better |= Mathf.Max(inBag, inChests) > now;
        }

        actionButtons[0].Bind(new MenuAction("Give the best", "From your bag and the chests, where better", may && better, () => GiveBest()) { Icon = "Star" });
        actionButtons[1].Bind(new MenuAction("Take all back", "Into your bag, to mend or pass on", may && any, () => TakeAllBack()) { Icon = "Return" });
    }

    private void RefreshOffers(ResidentRecord record)
    {
        bagOffers.Show(OffersIn(record, Bag));
        ItemContainer chests = Chests;
        chestOffers.Show(chests != null ? OffersIn(record, chests) : new List<Offer>());
        // The chests' part (its heading, icon and grid) only at home, where they can be reached.
        chestsPart.gameObject.SetActive(chests != null);

        string kind = filter == 0 ? (who.RaidCompanion.IsRanged ? "bows" : "blades and mauls") : filter == 1 ? "body pieces" : "pieces";
        bool none = bagOffers.Shown.Count == 0 && chestOffers.Shown.Count == 0;
        offersNote.text = !MayChange ? "Their kit is given in their own Haven."
            : none ? $"No {kind} that suit them in your bag{(chests != null ? " or the chests" : "")}. Make or find some: a smith's work goes far here."
            : filter >= 0 ? "Showing what fits that hand. Click it again to see everything."
            : "Only what suits them, best first. Click a hand to see what fits it alone.";
        bagHeading.text = Bag != null ? "In your bag" : "";
    }

    // What in <container> suits them (in the hand filtered, or either), best first, at most MostPerSource.
    private List<Offer> OffersIn(ResidentRecord record, ItemContainer container)
    {
        var offers = new List<(Offer offer, float score)>();
        for (int i = 0; container != null && i < container.SlotCount; i++)
        {
            ItemStack stack = container.GetSlot(i);
            if (stack.IsEmpty)
            {
                continue;
            }

            float score = Mathf.Max(filter == 1 ? -1f : CompanionKit.Score(record, stack, true), filter == 0 ? -1f : CompanionKit.Score(record, stack, false));
            if (score >= 0f)
            {
                offers.Add((new Offer(container, i), score));
            }
        }

        offers.Sort((a, b) => b.score.CompareTo(a.score));
        var shown = new List<Offer>();
        for (int i = 0; i < offers.Count && i < MostPerSource; i++)
        {
            shown.Add(offers[i].offer);
        }

        return shown;
    }

    // ----- What it does -----

    private void Choose(MenuAction action)
    {
        if (action != null && action.Enabled)
        {
            action.Chosen?.Invoke();
            if (window.IsOpen)
            {
                Changed();
            }
        }
    }

    private void Select(ResidentDefinition person)
    {
        who = person;
        filter = -1;
        shownKey = "-";
        Refresh();
    }

    private void Filter(int hand)
    {
        filter = filter == hand ? -1 : hand;
        shownKey = "-";
        Refresh();
    }

    private ItemStack PieceIn(bool weapon)
    {
        ResidentRecord record = Record;
        return record == null ? ItemStack.Empty : weapon ? record.KitWeapon : record.KitBody;
    }

    private string HandWords(bool weapon)
    {
        ItemStack piece = PieceIn(weapon);
        return piece.IsEmpty ? (weapon ? "Drop a weapon that suits them here. Click to see only what fits here." : "Drop a body piece here. Click to see only what fits here.")
            : "Right-click, or drag it back to the right, to take it back. Click to see only what fits here.";
    }

    // Gives the piece in `offer` (or a stack dragged in from the bag window): into the hand it suits; `hand` asks for one hand only.
    private void Give(Offer offer, int? hand)
    {
        ResidentRecord record = Record;
        ItemStack stack = offer.Still ? offer.Stack : ItemStack.Empty;
        if (record == null || !MayChange)
        {
            return;
        }

        if (stack.IsEmpty)
        {
            // Moved since it was shown (the bag sorted, a friend at the chests): read again, give nothing else in its place.
            Changed();
            return;
        }

        bool asWeapon = CompanionKit.Fits(record, stack.Item, true);
        bool asBody = CompanionKit.Fits(record, stack.Item, false);
        if (hand.HasValue && (hand.Value == 0 ? !asWeapon : !asBody))
        {
            GameMessages.Post(hand.Value == 0
                ? $"{who.DisplayName} {(who.RaidCompanion.IsRanged ? "fights with a bow" : "fights with a blade or a maul")}: the {stack.Item.DisplayName} won't suit them."
                : $"The {stack.Item.DisplayName} isn't a body piece.", MessageKind.Warning);
            return;
        }

        if (stack.IsBroken)
        {
            GameMessages.Post($"The {stack.Item.DisplayName} is broken. Mend it first.", MessageKind.Warning);
            return;
        }

        if (!CompanionKit.Give(record, offer.From, offer.Slot, Chests, Player.Current != null ? Player.Current.transform : null))
        {
            GameMessages.Post($"The {stack.Item.DisplayName} won't suit {who.DisplayName}.", MessageKind.Warning);
            return;
        }

        Changed();
    }

    private void TakeBack(bool weapon)
    {
        ResidentRecord record = Record;
        if (record == null || !MayChange)
        {
            return;
        }

        CompanionKit.TakeBack(record, weapon, Bag, Chests, Player.Current != null ? Player.Current.transform : null);
        Changed();
    }

    // A piece moved: the tooltip of what was under the pointer goes (its slot may now hold another, or none, and its comparison was
    // against the old kit), and everything is read again.
    private void Changed()
    {
        Describe(ItemStack.Empty, null);
        shownKey = "-";
        Refresh();
    }

    private void TakeAllBack()
    {
        TakeBack(true);
        TakeBack(false);
    }

    private void GiveBest()
    {
        ResidentRecord record = Record;
        if (record == null)
        {
            return;
        }

        ItemStack weaponBefore = record.KitWeapon, bodyBefore = record.KitBody;
        int given = CompanionKit.GiveBest(record, Bag, Chests, Player.Current != null ? Player.Current.transform : null);
        if (given == 0)
        {
            GameMessages.Post($"Nothing better for {who.DisplayName} in your bag{(Chests != null ? " or the chests" : "")}.", MessageKind.Info);
        }
        else
        {
            // What they took up, said once.
            var names = new List<string>();
            if (!record.KitWeapon.IsEmpty && (weaponBefore.IsEmpty || record.KitWeapon.Item != weaponBefore.Item || record.KitWeapon.Durability != weaponBefore.Durability))
            {
                names.Add(record.KitWeapon.DisplayName);
            }

            if (!record.KitBody.IsEmpty && (bodyBefore.IsEmpty || record.KitBody.Item != bodyBefore.Item || record.KitBody.Durability != bodyBefore.Durability))
            {
                names.Add(record.KitBody.DisplayName);
            }

            GameMessages.Post($"{who.DisplayName} takes up the {string.Join(" and the ", names)}.", MessageKind.Info);
        }

        Changed();
    }

    // ----- Dragging -----

    private void BeginDrag(Offer offer, int hand, ItemDefinition item)
    {
        if (!MayChange || item == null)
        {
            return;
        }

        dragOffer = offer;
        dragHand = hand;
        dragging = true;
        ghost.sprite = item.Icon;
        ghost.enabled = item.Icon != null;
        ghost.transform.SetAsLastSibling();
        MoveGhost();
    }

    private void MoveGhost()
    {
        if (dragging && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)ghost.transform.parent, GameInput.PointerPosition, null, out Vector2 at))
        {
            ghost.rectTransform.anchoredPosition = at;
        }
    }

    private void EndDrag()
    {
        dragging = false;
        dragHand = -1;
        dragOffer = default;
        ghost.enabled = false;
    }

    // Something dropped on a hand: an offer from here, or a stack dragged in from the bag window (ItemDrag).
    private void DroppedOnHand(int hand)
    {
        if (dragging && dragHand < 0 && dragOffer.From != null)
        {
            Give(dragOffer, hand);
        }
        else if (!dragging && ItemDrag.Active && (ItemDrag.Source == Bag || (Chests != null && ItemDrag.Source == Chests)))
        {
            // From the bag window, from the bag or the chests only: from the player's own gear slots their old piece would have gone back
            // into that slot, past its own rules (a broken blade worn).
            Give(new Offer(ItemDrag.Source, ItemDrag.Index), hand);
        }
        else if (!dragging && ItemDrag.Active)
        {
            GameMessages.Post("Take it off first: give them pieces from your bag or the chests.", MessageKind.Warning);
        }

        EndDrag();
    }

    // A hand dropped back on the offers: taken back into the bag.
    private void DroppedOnOffers()
    {
        if (dragging && dragHand >= 0)
        {
            TakeBack(dragHand == 0);
        }

        EndDrag();
    }

    // The game's item tooltip, its arrows against what they carry in the hand the piece would go to.
    private void Describe(ItemStack stack, string footer)
    {
        if (stack.IsEmpty)
        {
            tooltip.Hide();
            ItemTooltipView.ComparedTo = null;
            return;
        }

        ResidentRecord record = Record;
        ItemTooltipView.ComparedTo = item => record == null ? (ItemStack?)null
            : CompanionKit.Fits(record, item, true) ? record.KitWeapon
            : CompanionKit.Fits(record, item, false) ? record.KitBody : (ItemStack?)null;
        tooltip.Show(stack, footer);
    }

    // ----- Building it -----

    private void Build(Transform root)
    {
        UIStyle style = UIStyle.Current;
        panel = HearthKit.Window(root, Width, Height, () => window.Close(), out RectTransform content);
        // Clear of the gilded corners.
        TMP_Text kicker = Label("Kicker", panel, Margin + 40f, 26f, 500f, 24f, 17f, style.Accent);
        kicker.text = "THEIR KIT";
        kicker.characterSpacing = 12f;
        TMP_Text title = Label("Title", panel, Margin + 40f, 48f, 700f, 52f, 38f, style.Text);
        style.Title(title);
        title.text = "Who fights beside you";
        HearthKit.Rule(panel, Margin, 104f, Width - Margin * 2f);

        HearthKit.Section(panel, "People", "Lead", Margin, Top);

        // The chosen one: name, how they fight, the two hands, what the kit does.
        RectTransform card = HearthKit.Card(panel, "Person Card", MiddleX, Top, MiddleWidth, Height - Top - Margin);
        nameLabel = Label("Name", card, 22f, 16f, MiddleWidth - 44f - 166f, 40f, 30f, style.Text);
        style.Title(nameLabel);
        nameLabel.enableAutoSizing = true;
        nameLabel.fontSizeMin = 18f;
        nameLabel.fontSizeMax = 30f;
        // Back to their own page (the page's "Their kit" closed it on the way here).
        pageButton = new KitButton(card, MiddleWidth - 22f - 158f, 16f, 158f, 40f, Choose, KitButtonShape.Compact);
        howLabel = Label("How", card, 22f, 58f, MiddleWidth - 44f, 26f, 17f, style.Muted);
        howLabel.enableAutoSizing = true;
        howLabel.fontSizeMin = 12f;
        howLabel.fontSizeMax = 17f;
        var handler = new Hands(this);
        for (int i = 0; i < 2; i++)
        {
            float y = 100f + i * (BigSlot + 26f);
            ItemSlotView view = Instantiate(TransportSettings.Current.SlotPrefab, card);
            view.name = i == 0 ? "Weapon" : "Body";
            var rect = (RectTransform)view.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(BigSlot, BigSlot);
            rect.anchoredPosition = new Vector2(22f, -y);
            view.Bind(handler, i);
            hands[i] = view;
            handNames[i] = Label("Piece", card, 22f + BigSlot + 16f, y + 14f, MiddleWidth - BigSlot - 60f, 30f, 20f, style.Text);
            handNames[i].enableAutoSizing = true;
            handNames[i].fontSizeMin = 13f;
            handNames[i].fontSizeMax = 20f;
            handLines[i] = Paragraph("Line", card, 22f + BigSlot + 16f, y + 48f, MiddleWidth - BigSlot - 60f, 50f, 15f, style.Muted);
        }

        float statsY = 100f + 2f * (BigSlot + 26f);
        HearthKit.Rule(card, 22f, statsY, MiddleWidth - 44f);
        statRows[0] = new KitStatRow(card, 22f, statsY + 12f, MiddleWidth - 44f, "Blow", "Sword", true, 18f);
        statRows[1] = new KitStatRow(card, 22f, statsY + 60f, MiddleWidth - 44f, "Kit score", "Star", false, 18f);
        // Two pill buttons side by side (a row button's name had no room in half the card).
        float half = (MiddleWidth - 44f - 12f) * 0.5f;
        actionButtons[0] = new KitButton(card, 22f, Height - Top - Margin - 70f, half, 48f, Choose, KitButtonShape.Compact);
        actionButtons[1] = new KitButton(card, 22f + half + 12f, Height - Top - Margin - 70f, half, 48f, Choose, KitButtonShape.Compact);

        // What suits them: the bag's, then the chests'.
        // The whole right side takes a hand dragged back (even with no offer to drop it on); behind the grids, made first.
        RectTransform zone = At("Drop Zone", panel, RightX, Top, RightWidth, Height - Top - Margin);
        zone.gameObject.AddComponent<Image>().color = Color.clear;
        zone.gameObject.AddComponent<UIDropZone>().Dropped = DroppedOnOffers;

        // At most three rows each (MostPerSource), so the chests' part stands at a fixed place under the bag's.
        bagHeading = HearthKit.Section(panel, "In your bag", "Bags", RightX, Top);
        bagOffers = new Offers(this, OfferGrid(panel, "Bag Offers", RightX, Top + 40f));
        float chestsY = Top + 40f + 3f * (Cell + Gap) + 14f;
        chestsPart = At("Chests", panel, RightX, chestsY, RightWidth, 36f + 3f * (Cell + Gap));
        HearthKit.Section(chestsPart, "In the chests", "House", 0f, 0f);
        chestOffers = new Offers(this, OfferGrid(chestsPart, "Chest Offers", 0f, 36f));
        offersNote = Paragraph("Offers Note", panel, RightX, Height - Margin - 48f, RightWidth, 48f, 15f, style.Muted);
        offersNote.fontStyle = FontStyles.Italic;

        BuildTooltip(content, style);
        ghost = At("Drag Ghost", content, 0f, 0f, Cell, Cell).gameObject.AddComponent<Image>();
        ghost.rectTransform.anchorMin = ghost.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        ghost.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        ghost.preserveAspect = true;
        ghost.raycastTarget = false;
        ghost.enabled = false;

        window = root.gameObject.AddComponent<UIWindow>();
        window.Configure(UIWindowId.PeopleKit, content.gameObject);
        window.OpenChanged += open =>
        {
            PlayerHold.Set(this, open);
            if (!open)
            {
                tooltip.Hide();
                ItemTooltipView.ComparedTo = null;
                EndDrag();
            }
        };
    }

    private static RectTransform OfferGrid(RectTransform parent, string name, float x, float y)
    {
        RectTransform grid = At(name, parent, x, y, RightWidth, 3f * (Cell + Gap));
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(Cell, Cell);
        layout.spacing = new Vector2(Gap, Gap);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 6;
        return grid;
    }

    // The game's item tooltip, over the content so it keeps its size when a small screen shrinks the panel (as CargoWindow's).
    private void BuildTooltip(RectTransform content, UIStyle style)
    {
        var holder = new GameObject("Tooltip Holder", typeof(RectTransform));
        holder.SetActive(false);
        holder.transform.SetParent(content, false);
        RectTransform tip = Box("Tooltip", content, new Vector2(0.5f, 0.5f), new Vector2(380f, 100f), Vector2.zero);
        tip.pivot = new Vector2(0f, 1f);
        tip.gameObject.AddComponent<Image>().raycastTarget = false;
        tip.gameObject.AddComponent<UIRole>().Set(UIRole.Kind.Window);
        var layout = tip.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 10, 12);
        layout.spacing = 4f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        tip.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        TMP_Text title = Paragraph("Title", tip, 0f, 0f, 352f, 28f, 19f, style.Text);
        TMP_Text body = Paragraph("Body", tip, 0f, 0f, 352f, 28f, 16f, style.Text);
        tooltip = holder.AddComponent<ItemTooltipView>();
        tooltip.Configure(tip, title, body);
        holder.SetActive(true);
    }
}
