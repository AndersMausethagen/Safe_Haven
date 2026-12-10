using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// What the Haven's sworn oaths do on a raid (Docs/HavenOaths_2026-12-08.md), each only with its building standing at home (HavenOaths.OwnTier):
/// <list type="bullet">
/// <item><b>The Dovecote.</b> A stack in the bag can be sent home (the bag's right-click menu): a dove takes it up, as much of it as it can
/// carry, and it waits in the stash however the raid ends. Doves a raid by the Dovecote's tier.</item>
/// <item><b>The Hearth-Tree.</b> Once a raid, the blow that would fell the player leaves them standing in a column of light, unhurt, and
/// a moment later the raid ends as an extraction: home, bag and all. Decided a frame after the blow, so a Deathless relic that saved
/// them first keeps the charge; downed in co-op, the friends' turn comes first and the light reaches them only as they would bleed out
/// (CoopDowned.RescueAtBleedOut). Not in a boss encounter: its arena is all in.</item>
/// <item><b>The Barrow.</b> Horns Per Raid horns in the bag as the raid begins (any brought along are taken back first, so they are
/// the raid's own): each blown calls an ancestor, one at a time, who fights beside the player for a while, in the likeness of the
/// highest of the Lost laid to rest, or the First Keeper before any are.</item>
/// <item><b>The Mead Hall.</b> The sagas sung there go along as boons for the raid (MeadHallSagas).</item>
/// </list>
/// Added to the RaidDirector as the raid begins (BeginRaid); the doves are settled into the report and the stash as it ends (Finish).
/// Numbers and looks: OathSettings. Each player's own Haven's oaths, also in a friend's raid.
/// </summary>
public sealed class RaidOathPowers : MonoBehaviour
{
    private RaidDirector director;
    private GameObject player;
    private Damageable health;
    private readonly List<ItemStack> sent = new List<ItemStack>();
    private bool hearthReady;
    private bool hearthCheck;
    private bool floorHeld;
    private float pullAt = -1f;

    /// <summary>The raid's, while one runs.</summary>
    public static RaidOathPowers Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    /// <summary>Doves left to send this raid.</summary>
    public int DovesLeft { get; private set; }

    /// <summary>What the doves have taken home so far.</summary>
    public IReadOnlyList<ItemStack> Sent => sent;

    /// <summary>Sets the oaths to work for <paramref name="who"/> on this raid.</summary>
    public static RaidOathPowers Begin(RaidDirector director, GameObject who)
    {
        if (director == null || who == null)
        {
            return null;
        }

        if (!director.TryGetComponent(out RaidOathPowers powers))
        {
            powers = director.gameObject.AddComponent<RaidOathPowers>();
        }

        powers.Setup(director, who);
        return powers;
    }

    private void Setup(RaidDirector raid, GameObject who)
    {
        Current = this;
        director = raid;
        player = who;
        health = who.GetComponent<Damageable>();
        OathSettings settings = OathSettings.Current;
        DovesLeft = settings.DovesAt(HavenOaths.OwnTier(OathSettings.Dovecote));
        hearthReady = health != null && HavenOaths.OwnTier(OathSettings.HearthTree) > 0 && !raid.Session.Definition.IsEncounter;
        if (hearthReady)
        {
            // Held just above nothing: the killing blow leaves one point, and OnHurt turns it into the pull home.
            health.HoldFloor(this, 1f);
            floorHeld = true;
            health.Damaged += OnHurt;
            CoopDowned.RescueAtBleedOut = RescueAtBleedOut;
        }

        GiveHorns(who, settings.AncestorHorn, HavenOaths.OwnTier(OathSettings.Barrow) > 0 ? settings.HornsPerRaid : 0);

        if (HavenOaths.OwnTier(OathSettings.MeadHall) > 0)
        {
            MeadHallSagas.GoAlong(who);
        }

        var told = new List<string>();
        if (DovesLeft > 0)
        {
            told.Add($"{DovesLeft} dove{(DovesLeft == 1 ? "" : "s")} to send home (right-click a find)");
        }

        if (hearthReady)
        {
            told.Add("the Hearth-Tree watches over you once");
        }

        if (told.Count > 0)
        {
            GameMessages.Post("The Haven's oaths: " + string.Join("; ", told) + ".", MessageKind.Info);
        }
    }

    private void OnDestroy()
    {
        if (CoopDowned.RescueAtBleedOut == (System.Func<bool>)RescueAtBleedOut)
        {
            CoopDowned.RescueAtBleedOut = null;
        }

        if (health != null)
        {
            health.Damaged -= OnHurt;
            health.ReleaseFloor(this);
            health.RemoveInvulnerability(this);
        }

        if (Current == this)
        {
            Current = null;
        }
    }

    // ----- The Dovecote -----

    /// <summary>True when a dove could take <paramref name="stack"/> home now: not a keepsake or a quest's thing (those come home by
    /// hand), not an oath's own item, and only what the stash at home has room for, so nothing arrives without its condition.</summary>
    public bool CanSend(ItemStack stack) => DovesLeft > 0 && !stack.IsEmpty && director != null && !director.IsDecided && Sendable(stack.Item)
        && Carried(stack) > 0;

    /// <summary>What a dove may carry at all. Pure, for tests.</summary>
    public static bool Sendable(ItemDefinition item) => item != null && !item.IsKeepsake && !item.IsOathItem;

    private static int Carried(ItemStack stack) => Mathf.Min(Carried(stack, OathSettings.Current.DoveLoad),
        GameSession.Stash != null ? GameSession.Stash.Items.SpaceFor(stack.Item) : 0);

    /// <summary>How many of <paramref name="stack"/> one dove carries (Dove Load). Pure, for tests.</summary>
    public static int Carried(ItemStack stack, float load)
    {
        if (stack.IsEmpty)
        {
            return 0;
        }

        float each = stack.Item.Weight;
        return each <= 0.0001f ? stack.Count : Mathf.Min(stack.Count, Mathf.FloorToInt(load / each + 0.0001f));
    }

    /// <summary>Sends as much of the stack in <paramref name="owner"/>'s slot <paramref name="index"/> home as a dove carries.</summary>
    public bool Send(ItemContainer owner, int index)
    {
        ItemStack stack = owner != null ? owner.GetSlot(index) : ItemStack.Empty;
        if (!CanSend(stack))
        {
            GameMessages.Post(DovesLeft <= 0 ? "No dove left this raid." : !Sendable(stack.Item) ? "That comes home with you, not by dove."
                : Carried(stack, OathSettings.Current.DoveLoad) <= 0 ? "Too heavy for a dove." : "The stash at home has no room for it.", MessageKind.Warning);
            return false;
        }

        int taking = Carried(stack);
        ItemStack bundle = stack.WithCount(taking);
        owner.RemoveAt(index, taking);
        sent.Add(bundle);
        DovesLeft--;
        OathSettings settings = OathSettings.Current;
        Vector3 at = player != null ? player.transform.position + Vector3.up * 1.6f : transform.position;
        AudioManager.Play(settings.DoveSound, at);
        if (settings.DoveEffect != null)
        {
            Destroy(Instantiate(settings.DoveEffect, at, Quaternion.identity), 4f);
        }

        GameMessages.Post($"A dove takes {bundle.DisplayName}{(taking > 1 ? $" x{taking}" : "")} home. {DovesLeft} left.", MessageKind.Gain);
        return true;
    }

    /// <summary>The raid is over: what the doves took goes into the stash (the rest waits at the portal) and the report says so.</summary>
    public void Settle(RaidReport report)
    {
        if (sent.Count == 0)
        {
            return;
        }

        var names = new StringBuilder();
        foreach (ItemStack bundle in sent)
        {
            // Room was there as it was sent; should the stash have filled since, the rest waits at the portal (as its item: rare).
            int kept = GameSession.Stash != null ? GameSession.Stash.Items.AddStack(bundle) : 0;
            if (kept < bundle.Count)
            {
                ItemDelivery.ToStores(bundle.Item, bundle.Count - kept);
            }

            names.Append(names.Length > 0 ? ", " : "").Append(bundle.DisplayName).Append(bundle.Count > 1 ? $" x{bundle.Count}" : "");
        }

        report?.AddTransportLine($"The doves carried home {names}.");
        sent.Clear();
    }

    // ----- The Hearth-Tree -----

    private void OnHurt(DamageInfo hit, DamageResult result)
    {
        // Looked at on the next frame (Update): a Deathless relic may answer the same blow, or co-op may put the player down.
        if (hearthReady && health != null && health.CurrentHealth <= 1.0001f)
        {
            hearthCheck = true;
        }
    }

    // As one would bleed out in co-op: pulled home instead, if the light hasn't been spent.
    private bool RescueAtBleedOut()
    {
        if (!hearthReady || health == null || director == null || director.IsDecided)
        {
            return false;
        }

        health.HoldFloor(this, 1f);
        floorHeld = true;
        Pull();
        return true;
    }

    private void Pull()
    {
        hearthReady = false;
        health.AddInvulnerability(this);
        OathSettings settings = OathSettings.Current;
        pullAt = Time.time + settings.HearthPullSeconds;
        AudioManager.Play(settings.HearthSound, player.transform.position);
        if (settings.HearthEffect != null)
        {
            Destroy(Instantiate(settings.HearthEffect, player.transform.position, Quaternion.identity), settings.HearthPullSeconds + 2f);
        }

        GameMessages.Post("The Hearth-Tree's light finds you. It pulls you home.", MessageKind.Gain);
    }

    private void Update()
    {
        // Helped up again in co-op: the light holds once more.
        if (hearthReady && !floorHeld && !CoopDowned.IsDown && health != null && health.IsAlive)
        {
            health.HoldFloor(this, 1f);
            floorHeld = true;
        }

        if (hearthCheck)
        {
            hearthCheck = false;
            if (!hearthReady || director == null || director.IsDecided || health.CurrentHealth > 1.0001f)
            {
                // Saved by something else (a relic), or the raid is over: the light waits.
            }
            else if (CoopDowned.IsDown)
            {
                // Down in co-op: the friends' turn. The hold goes, so a bleed-out can end it; the light answers then (RescueAtBleedOut).
                health.ReleaseFloor(this);
                floorHeld = false;
            }
            else
            {
                Pull();
            }
        }

        if (pullAt < 0f || Time.time < pullAt)
        {
            return;
        }

        pullAt = -1f;
        health.ReleaseFloor(this);
        // Home as an extraction, bag and all. Downed in co-op it can't be: the light lets go, and the fall is the friends' to answer.
        if (!director.Extract(player))
        {
            health.RemoveInvulnerability(this);
        }
    }

    // ----- The Barrow -----

    // The raid's own horns: any brought along are taken back, then the Barrow's are given.
    private static void GiveHorns(GameObject who, ItemDefinition horn, int count)
    {
        if (horn == null || !who.TryGetComponent(out ItemInventory bag))
        {
            return;
        }

        bag.Container.Remove(horn, bag.Container.Count(horn));
        if (count > 0 && bag.Container.Add(horn, count) <= 0)
        {
            GameMessages.Post($"No room in the bag for the {horn.DisplayName}.", MessageKind.Warning);
        }
    }

    /// <summary>An oath's item used (the bag, the skill bar): the Barrow's horn or a Briar Seed. False when it does nothing here.</summary>
    public static bool UseItem(GameObject user, ItemContainer from, int slot, ItemDefinition item)
    {
        OathSettings settings = OathSettings.Current;
        bool used;
        if (item == settings.AncestorHorn)
        {
            if (Current == null)
            {
                GameMessages.Post("The horn calls the dead only out in the woods.", MessageKind.Warning);
                return false;
            }

            used = Current.CallAncestor();
        }
        else if (item == settings.BriarSeed)
        {
            // Following a friend's raid, the creatures are the host's to hold: the thorns answer only in a game that runs them.
            if (CreatureSource.Remote != null)
            {
                GameMessages.Post("The thorns answer only where your own Haven's ward reaches: not in a friend's raid.", MessageKind.Warning);
                return false;
            }

            used = BriarWard.Burst(user);
        }
        else
        {
            return false;
        }

        if (used)
        {
            from.RemoveAt(slot, 1);
            GameEvents.Raise(new GameEvent(GameEventKind.Consumed, item, 1, user));
        }

        return used;
    }

    private bool CallAncestor()
    {
        OathSettings settings = OathSettings.Current;
        Companion prefab = SettlementSettings.Current.RaidCompanionPrefab;
        if (player == null || prefab == null || settings.FirstKeeper == null || settings.AncestorFights == null)
        {
            return false;
        }

        if (FindAnyObjectByType<AncestorShade>() != null)
        {
            GameMessages.Post("An ancestor already stands beside you.", MessageKind.Warning);
            return false;
        }

        LostOneRecord honoured = Honoured();
        Vector3 at = player.transform.position - player.transform.forward * 1.5f;
        Companion ancestor = Companion.SpawnAs(prefab, settings.FirstKeeper, settings.AncestorFights, at, false, false);
        string name = honoured != null ? $"the shade of {honoured.GivenName}{(string.IsNullOrEmpty(honoured.Epithet) ? "" : " " + honoured.Epithet)}" : settings.FirstKeeper.DisplayName;
        ancestor.name = name;
        // Its shade first, so nothing below can leave a lasting ally behind.
        AncestorShade.Make(ancestor.gameObject, settings);
        if (ancestor.Weapon != null)
        {
            ancestor.Weapon.DamageScale *= 1f + settings.AncestorPerRank * (honoured != null ? Mathf.Max(0, honoured.Rank) : 0);
        }

        AudioManager.Play(settings.AncestorSound, at);
        GameMessages.Post($"From the Barrow, {name} answers.", MessageKind.Gain);
        return true;
    }

    // The highest of the Lost laid to rest (the first laid to rest of equals), or null.
    private static LostOneRecord Honoured()
    {
        LostOneRecord best = null;
        foreach (LostOneRecord record in GameSession.Progress.LostOnes.All)
        {
            if (record != null && record.Status == LostOneStatus.LaidToRest && (best == null || record.Rank > best.Rank))
            {
                best = record;
            }
        }

        return best;
    }
}
