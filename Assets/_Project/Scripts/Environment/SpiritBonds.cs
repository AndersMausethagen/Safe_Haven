using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The spirits answer how they are treated (saved on SettlementState).
/// <list type="bullet">
/// <item>The Nøkk: once you have met the Nøkken (FishingSettings › Met Nokken; the user's answer 25, so the scare comes first), stand
/// quietly at the edge of still, open water at night and it plays to you from the dark; stay to the end of its air and it teaches it to
/// you, for good. Fish then come to your line half again as fast, and the Nøkken in the deep leaves you be (PlayerFishing). A perk can
/// teach it too (PerkDefinition › Grants Spirit Gift: Fishing 40's Nøkken's Respect).</item>
/// <item>The Huldra: let her watch you and go in her own time, twice, and she leaves a gift where she stood. Chase her
/// and she is gone, and won't show herself for days.</item>
/// </list>
/// <para>Where it belongs: once in the Haven scene (set up by AgentScripts/BuildSeasonalLife.cs).</para>
/// </summary>
public sealed class SpiritBonds : MonoBehaviour
{
    public const string NokkGift = "nokk";
    public const string Huldra = "huldra";

    [Header("The Nøkk")]
    [SerializeField] private SoundDefinition nokkAir;
    [Tooltip("Metres from still water's edge the player stands to be heard by it.")]
    [SerializeField, Min(1f)] private float nearWater = 5f;
    [Tooltip("Seconds of standing there before it begins to play, and until its air is learnt.")]
    [SerializeField] private Vector2 listen = new Vector2(6f, 28f);
    [Header("The Huldra")]
    [Tooltip("Times she must be let be before she leaves a gift.")]
    [SerializeField, Min(1)] private int respectForGift = 2;
    [Tooltip("Days she stays away once chased.")]
    [SerializeField, Min(0)] private int awayDays = 3;
    [SerializeField] private ItemDefinition gift;
    [SerializeField] private Vector2Int giftCount = new Vector2Int(2, 4);
    [SerializeField] private SoundDefinition giftSound;

    private Vector3 standing;
    private float stoodFor;
    private bool playing;
    private float nextCheck;

    public void Configure(SoundDefinition air, ItemDefinition left, SoundDefinition leftSound)
    {
        nokkAir = air;
        gift = left;
        giftSound = leftSound;
    }

    /// <summary>Whether this player has a spirit's gift: their own Haven's, also while visiting a friend's (co-op).</summary>
    public static bool HasGift(string id) =>
        GameSession.Home.HasSpiritGift(id);

    /// <summary>The gifts a spirit gives that last (a perk may name one: PerkDefinition › Grants Spirit Gift).</summary>
    public static bool IsGift(string id) => id == NokkGift;

    /// <summary>
    /// Whether the Nøkk may teach its air now: only to someone who has met the Nøkken (the user's answer 25: the scare comes before the
    /// gift that ends it), unless Fishing Settings › Nokk Air After Meeting is off. With no meeting event set there is nothing to wait for.
    /// </summary>
    public static bool MayTeachNokkAir(FishingSettings settings, QuestLog quests)
    {
        if (settings == null || !settings.NokkAirAfterMeeting || settings.MetNokken == null)
        {
            return true;
        }

        return quests != null && quests.HasHappened(settings.MetNokken);
    }

    /// <summary>
    /// Gives <paramref name="home"/> the lasting gifts the perks held teach and it lacks (Fishing 40's Nøkken's Respect: the Nøkk's air;
    /// the user's answer 25: one owner for "the water spirit lets you be"). The perks that gave one are added to <paramref name="gave"/>,
    /// for the message. Kept for good, as a gift learnt at the water is: a perk chosen again later doesn't take it back.
    /// </summary>
    public static void GiveFromPerks(IEnumerable<PerkDefinition> held, SettlementState home, List<PerkDefinition> gave)
    {
        if (held == null || home == null)
        {
            return;
        }

        foreach (PerkDefinition perk in held)
        {
            string gift = perk != null ? perk.GrantsSpiritGift : null;
            if (IsGift(gift) && !home.HasSpiritGift(gift))
            {
                home.GiveSpiritGift(gift);
                gave?.Add(perk);
            }
        }
    }

    /// <summary>Whether a glimpse may show itself now: a spirit that was chased keeps away for a while.</summary>
    public static bool Welcome(Glimpse glimpse) =>
        // Her memory is the player's own Haven's (Answer keeps it there), so is the day it is judged by.
        glimpse == null || glimpse.Spirit != Huldra || GameSession.Home.DaysPassed >= GameSession.Home.HuldraAwayUntil;

    /// <summary>The Huldra's memory after a glimpse of her ends: (respect, away until, leaves a gift now).</summary>
    public static (int respect, int awayUntil, bool gift) AfterHuldra(int respect, int awayUntil, bool chased, int today, int needed, int away)
    {
        if (chased)
        {
            return (0, today + away, false);
        }

        respect++;
        return respect >= needed ? (0, awayUntil, true) : (respect, awayUntil, false);
    }

    private void OnEnable() => Glimpse.Left += OnGlimpseLeft;

    private void OnDisable() => Glimpse.Left -= OnGlimpseLeft;

    private void OnGlimpseLeft(Glimpse glimpse, bool chased)
    {
        if (glimpse == null || glimpse.Spirit != Huldra)
        {
            return;
        }

        // Her respect is for this player's own Haven: in a friend's, it goes home with them (as the Nøkk's air does).
        bool leaves = false;
        void Answer(SettlementState settlement)
        {
            (int respect, int awayUntil, bool gift) = AfterHuldra(settlement.HuldraRespect, settlement.HuldraAwayUntil, chased,
                settlement.DaysPassed, respectForGift, awayDays);
            settlement.SetHuldra(respect, awayUntil);
            leaves = gift;
        }

        Answer(GameSession.Home);
        if (chased)
        {
            GameMessages.Post("She is gone between the trees, and the woods feel colder for it.");
            return;
        }

        if (leaves && gift != null)
        {
            Transform at = glimpse.transform;
            AudioManager.Play(giftSound, at.position + Vector3.up);
            DroppedItem.Drop(at, new ItemStack(gift, Random.Range(giftCount.x, giftCount.y + 1)));
            GameMessages.Post("Where the Huldra stood, something has been left for you.", MessageKind.Gain);
        }
    }

    private void Update()
    {
        if (Time.time < nextCheck)
        {
            return;
        }

        const float tick = 0.5f;
        nextCheck = Time.time + tick;
        Player player = Player.Current;
        if (player == null || HasGift(NokkGift) || !MayTeachNokkAir(FishingSettings.Current, GameSession.Quests))
        {
            return;
        }

        Vector3 at = player.transform.position;
        WaterSurface water = OpenStillWaterBeside(at, out Vector3 edge);
        bool night = NightSettings.Darkness > 0.6f;
        if (water == null || !night || (at - standing).sqrMagnitude > 1.5f * 1.5f)
        {
            standing = at;
            stoodFor = 0f;
            playing = false;
            return;
        }

        stoodFor += tick;
        if (!playing && stoodFor >= listen.x)
        {
            playing = true;
            AudioManager.Play(nokkAir, edge + (edge - at).normalized * 6f);
        }

        if (stoodFor >= listen.y)
        {
            // Learnt for good: theirs, in their own Haven, wherever they stand.
            GameSession.Home.GiveSpiritGift(NokkGift);

            GameMessages.Post("A tune rises out of the dark water, and stays with you. The Nøkk has taught you its air: "
                + "fish will come to your line, and the Nøkken leaves you be.", MessageKind.Gain);
        }
    }

    private WaterSurface OpenStillWaterBeside(Vector3 at, out Vector3 edge)
    {
        edge = default;
        foreach (WaterSurface water in WaterSurface.Surfaces)
        {
            if (water == null || !water.IsStill || water.IsFrozen)
            {
                continue;
            }

            // The nearest point of its outline: on the player themselves when they stand in it (Contains only knows
            // the mesh's box, which takes in the shore round an oval pond).
            Vector3 point = water.NearestPoint(at);
            float away = new Vector2(point.x - at.x, point.z - at.z).sqrMagnitude;
            if (away > 0.4f * 0.4f && away <= nearWater * nearWater)
            {
                edge = point;
                return water;
            }
        }

        return null;
    }
}
