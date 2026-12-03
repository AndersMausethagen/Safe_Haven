using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Dropping from the bag: the stack lies in the world, whole, until it is picked up again.</summary>
public sealed class DroppedItemTests
{
    private static ItemDefinition Find(System.Func<ItemDefinition, bool> wanted) => AssetDatabase.FindAssets("t:ItemDefinition")
        .Select(g => AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(g))).First(wanted);

    private static ItemDefinition Gear => Find(i => i.HasDurability && i.MaximumStack == 1);
    private static ItemDefinition Material => Find(i => !i.HasDurability && i.MaximumStack >= 10 && i.Prefab == null && i.HeldModel == null);

    private static DroppedItem NewDrop(ItemStack stack)
    {
        var drop = Object.Instantiate(DroppedItemSettings.Current.Prefab).GetComponent<DroppedItem>();
        drop.Hold(stack);
        return drop;
    }

    [Test]
    public void ThePrefab_IsWiredAndCanBeRecreatedFromASave()
    {
        SaveableEntity prefab = DroppedItemSettings.Current.Prefab;
        Assert.IsNotNull(prefab);
        Assert.IsNotEmpty(prefab.PrefabId);
        Assert.AreEqual(prefab, Resources.Load<ContentDatabase>(ContentDatabase.ResourceName).FindPrefab(prefab.PrefabId));
        var interactable = prefab.GetComponent<Interactable>();
        Assert.AreEqual(InteractionKind.Use, interactable.Kind);
        Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true), "nothing should trip on it");
        var saved = new SerializedObject(interactable);
        Assert.IsFalse(saved.FindProperty("deactivateOnComplete").boolValue, "what doesn't fit has to stay there");
    }

    [Test]
    public void DroppingFromTheBag_PutsTheWholeStackOnTheGround()
    {
        var player = new GameObject("Dropper");
        ItemDefinition material = Material;
        DroppedItem drop = null;
        try
        {
            var bag = player.AddComponent<ItemInventory>();
            bag.Container.SetSlot(0, new ItemStack(material, 7));
            Assert.IsTrue(bag.Drop(bag.Container, 0));
            Assert.IsTrue(bag.Container.GetSlot(0).IsEmpty);
            drop = Object.FindAnyObjectByType<DroppedItem>();
            Assert.IsNotNull(drop, "it has to land somewhere");
            Assert.AreEqual(material, drop.Stack.Item);
            Assert.AreEqual(7, drop.Stack.Count);
            StringAssert.Contains(material.DisplayName, drop.InteractionName);
            StringAssert.Contains("7", drop.InteractionName);
        }
        finally
        {
            Object.DestroyImmediate(player);
            if (drop != null)
            {
                Object.DestroyImmediate(drop.gameObject);
            }
        }
    }

    // The user, 2026-12-02: "Tossed items on the ground should disappear after 1 hour". The hour is play time and goes on through a save.
    [Test]
    public void ATossedStack_IsGoneAfterAnHourOfPlay_ThroughASave_ButWhatFellStays()
    {
        Assert.AreEqual(3600f, DroppedItemSettings.Current.VanishAfterSeconds, 1f, "an hour");
        var player = new GameObject("Tosser");
        DroppedItem drop = DroppedItem.DropByChoice(player.transform, new ItemStack(Material, 3));
        // What falls for want of room comes down the same way without a choice (ItemDelivery: a refund, a salvage; a dead horse's load).
        DroppedItem fell = DroppedItem.Drop(player.transform, new ItemStack(Material, 2));
        DroppedItem loaded = Object.Instantiate(DroppedItemSettings.Current.Prefab).GetComponent<DroppedItem>();
        DroppedItem reward = Object.Instantiate(DroppedItemSettings.Current.Prefab).GetComponent<DroppedItem>();
        try
        {
            Assert.IsTrue(drop.Tossed);
            Assert.IsFalse(drop.Age(3000f), "50 minutes: still there");
            loaded.RestoreState(drop.CaptureState());
            Assert.AreEqual(3000f, loaded.LyingSeconds, 0.01f, "the time it has lain is saved");
            Assert.IsTrue(loaded.Tossed, "tossed is saved");
            Assert.IsTrue(loaded.Age(601f), "past the hour: gone");

            // Bug hunt 2026-12-03: everything without a find's cause went after the hour, a refund into a full bag among it.
            Assert.IsFalse(fell.Tossed);
            Assert.IsFalse(fell.Age(100000f), "what fell for want of room is the player's: it waits");

            // A find that fell from a full bag is the player's, not tossed: it waits.
            ArrivalCause found = System.Enum.GetValues(typeof(ArrivalCause)).Cast<ArrivalCause>().First(ArrivalCauses.IsNewlyHad);
            string state = JsonUtility.ToJson(new FallenReward { slots = SaveMapper.ToSlots(Single(new ItemStack(Material, 2))), unclaimed = true, cause = (int)found });
            reward.RestoreState(state);
            Assert.AreEqual(found, reward.Unclaimed);
            Assert.IsFalse(reward.Age(100000f), "a fallen reward never vanishes");
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(drop.gameObject);
            Object.DestroyImmediate(fell.gameObject);
            Object.DestroyImmediate(loaded.gameObject);
            Object.DestroyImmediate(reward.gameObject);
        }
    }

    // What the full chests couldn't take while the player was away waits in the home until they are back (ItemDelivery.ToStores): saved
    // with it, as the same item held twice is one heap (the save guard had no probe for it: bug hunt 2026-12-03).
    [Test]
    public void WhatWaitsAtThePortal_IsSavedWithTheHome()
    {
        var content = Resources.Load<ContentDatabase>(ContentDatabase.ResourceName);
        var home = new SettlementState();
        home.HoldAtThePortal(Material, 3);
        home.HoldAtThePortal(Material, 4);
        SettlementState back = SaveMapper.SettlementFrom(JsonUtility.FromJson<SettlementSaveData>(JsonUtility.ToJson(SaveMapper.ToData(home))), content);
        Assert.AreEqual(1, back.AtThePortal.Count, "one heap of it");
        Assert.AreSame(Material, back.AtThePortal[0].Item);
        Assert.AreEqual(7, back.AtThePortal[0].Amount);
        Assert.AreEqual(7, back.TakeAtThePortal()[0].Amount);
        Assert.AreEqual(0, back.AtThePortal.Count, "taken to be set down: gone from the home");
    }

    // DroppedItem's saved form, as its save writes it.
    [System.Serializable]
    private struct FallenReward
    {
        public System.Collections.Generic.List<SlotSaveData> slots;
        public bool unclaimed;
        public int cause;
    }

    private static ItemContainer Single(ItemStack stack)
    {
        var container = new ItemContainer(1, 1);
        container.SetSlot(0, stack);
        return container;
    }

    [Test]
    public void ASavedDrop_KeepsWearAndEssenceWork()
    {
        EnchantmentDefinition enchantment = EssenceSettings.Current.Enchantments[0];
        DroppedItem drop = NewDrop(new ItemStack(Gear, 1, 0.4f, 2, enchantment));
        DroppedItem loaded = Object.Instantiate(DroppedItemSettings.Current.Prefab).GetComponent<DroppedItem>();
        try
        {
            loaded.RestoreState(drop.CaptureState());
            Assert.AreEqual(Gear, loaded.Stack.Item);
            Assert.AreEqual(0.4f, loaded.Stack.Durability, 0.001f);
            Assert.AreEqual(2, loaded.Stack.Empower);
            Assert.AreEqual(enchantment, loaded.Stack.Enchantment);
        }
        finally
        {
            Object.DestroyImmediate(drop.gameObject);
            Object.DestroyImmediate(loaded.gameObject);
        }
    }

    [Test]
    public void PickingUp_ReturnsTheSameStack()
    {
        EnchantmentDefinition enchantment = EssenceSettings.Current.Enchantments[0];
        DroppedItem drop = NewDrop(new ItemStack(Gear, 1, 0.4f, 2, enchantment));
        try
        {
            var bag = new ItemContainer(2, 1);
            Assert.AreEqual(1, drop.TakeInto(bag));
            Assert.IsTrue(drop.Stack.IsEmpty);
            ItemStack back = bag.GetSlot(0);
            Assert.AreEqual(0.4f, back.Durability, 0.001f);
            Assert.AreEqual(2, back.Empower);
            Assert.AreEqual(enchantment, back.Enchantment);
        }
        finally
        {
            Object.DestroyImmediate(drop.gameObject);
        }
    }

    [Test]
    public void WhatDoesntFit_StaysOnTheGround()
    {
        ItemDefinition material = Material;
        DroppedItem drop = NewDrop(new ItemStack(material, material.MaximumStack));
        try
        {
            var bag = new ItemContainer(1, 1);
            bag.SetSlot(0, new ItemStack(material, material.MaximumStack - 3));
            Assert.AreEqual(3, drop.TakeInto(bag));
            Assert.AreEqual(material.MaximumStack - 3, drop.Stack.Count);
            Assert.AreEqual(0, drop.TakeInto(bag));
            Assert.AreEqual(material.MaximumStack - 3, drop.Stack.Count, "a full bag loses nothing");
        }
        finally
        {
            Object.DestroyImmediate(drop.gameObject);
        }
    }

    [Test]
    public void PickingUp_IsNotANewFind()
    {
        int found = 0;
        void Count(GameEvent happened)
        {
            if (happened.Kind == GameEventKind.ItemObtained)
            {
                found++;
            }
        }

        DroppedItem drop = NewDrop(new ItemStack(Material, 5));
        GameEvents.Raised += Count;
        try
        {
            drop.TakeInto(new ItemContainer(2, 1));
            Assert.AreEqual(0, found, "dropping and picking up again would fill any collect quest");
        }
        finally
        {
            GameEvents.Raised -= Count;
            Object.DestroyImmediate(drop.gameObject);
        }
    }

    // Guard 8 (Docs/BugPatterns.md): a reward with no room in the bag or the stash fell to the ground and was never counted by a collect
    // quest, as a drop picked up is no find. Now the drop carries the reward's cause and is counted once, when picked up; a refund that
    // falls carries none.
    [Test]
    public void ARewardThatFalls_IsCountedOnceWhenPickedUp_AndARefundThatFallsIsNot()
    {
        var player = new GameObject("Rewarded");
        ItemDefinition material = Material;
        var counted = new System.Collections.Generic.List<GameEvent>();
        void Count(GameEvent happened)
        {
            if (happened.Kind == GameEventKind.ItemObtained)
            {
                counted.Add(happened);
            }
        }

        var before = new System.Collections.Generic.HashSet<DroppedItem>(Object.FindObjectsByType<DroppedItem>());
        var made = new System.Collections.Generic.List<DroppedItem>();
        GameEvents.Raised += Count;
        try
        {
            var bag = player.AddComponent<ItemInventory>();
            bag.SetTorn(true); // takes nothing new: everything falls
            ItemDelivery.Give(bag, new ItemStack(material, 4), ArrivalCause.Rewarded, toStash: false, player.transform);
            DroppedItem reward = Object.FindObjectsByType<DroppedItem>().Single(d => !before.Contains(d));
            made.Add(reward);
            ItemDelivery.Give(bag, new ItemStack(material, 2), ArrivalCause.Refunded, toStash: false, player.transform);
            DroppedItem refund = Object.FindObjectsByType<DroppedItem>().Single(d => !before.Contains(d) && d != reward);
            made.Add(refund);
            Assert.AreEqual(4, reward.Stack.Count);
            Assert.AreEqual(2, refund.Stack.Count);
            Assert.AreEqual(ArrivalCause.Rewarded, reward.Unclaimed);
            Assert.IsNull(refund.Unclaimed, "given back, never a find");
            Assert.IsEmpty(counted, "nothing reached the player yet");

            DroppedItem loaded = Object.Instantiate(DroppedItemSettings.Current.Prefab).GetComponent<DroppedItem>();
            try
            {
                loaded.RestoreState(reward.CaptureState());
                Assert.AreEqual(ArrivalCause.Rewarded, loaded.Unclaimed, "still unclaimed after a save");
            }
            finally
            {
                Object.DestroyImmediate(loaded.gameObject);
            }

            bag.SetTorn(false);
            // Picked up whole, the drop removes itself (Destroy, which edit mode refuses with an error: the drop is cleared below).
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Destroy may not be called from edit mode"));
            reward.PickUp(player);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Destroy may not be called from edit mode"));
            refund.PickUp(player);
            Assert.AreEqual(1, counted.Count, "the reward is counted, the refund is not");
            Assert.AreEqual(4, counted[0].Amount);
            Assert.AreEqual(ArrivalCause.Rewarded, counted[0].Cause);
            Assert.AreEqual(6, bag.Container.Count(material));
        }
        finally
        {
            GameEvents.Raised -= Count;
            Object.DestroyImmediate(player);
            foreach (DroppedItem left in made)
            {
                if (left != null)
                {
                    Object.DestroyImmediate(left.gameObject);
                }
            }
        }
    }

    [Test]
    public void AnItemWithoutAModel_ShowsTheSack_AndOneWithAModelLiesOnTheGround()
    {
        DroppedItem plain = NewDrop(new ItemStack(Material, 1));
        DroppedItem spear = NewDrop(new ItemStack(Find(i => i.HeldModel != null && i.HeldModel.GetComponentsInChildren<MeshFilter>(true).Length > 0 && i.name == "IronSpear"), 1));
        spear.transform.SetPositionAndRotation(new Vector3(3f, 2f, 3f), Quaternion.identity);
        try
        {
            Assert.IsFalse(plain.ShowsOwnModel);
            Assert.IsTrue(plain.transform.Find("Visual/Sack").gameObject.activeSelf);
            Assert.IsTrue(spear.ShowsOwnModel);
            Assert.IsFalse(spear.transform.Find("Visual/Sack").gameObject.activeSelf);
            Renderer[] look = spear.GetComponentsInChildren<Renderer>();
            Assert.IsNotEmpty(look);
            Assert.IsEmpty(spear.GetComponentsInChildren<Light>(true));
            float height = look.Max(r => r.bounds.max.y) - look.Min(r => r.bounds.min.y);
            float length = look.Max(r => r.bounds.size.magnitude);
            Assert.Less(height, length * 0.5f, "a spear lies down");
        }
        finally
        {
            Object.DestroyImmediate(plain.gameObject);
            Object.DestroyImmediate(spear.gameObject);
        }
    }
}
