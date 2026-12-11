using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A place that leaves the player better off for a while: a hot sauna before a raid. Using it (its Interactable) gives its
/// bonuses as a boon, with a rest before it can be used again. How long the boon lasts is its Lasts (the user, 2026-12-10: the
/// sauna's ten minutes ran out mid-raid, taking health away mid-fight): by default Seconds at home, and a raid set out on before
/// they run out is lasted until it ends, as Well Rested is (PlayerBoons.SetOut); Seconds alone is the way before 2026-12-10, and
/// Until Raid Ends drops the home clock too, so the bonuses also work all through the stay at home. Where it belongs: on a building
/// prefab, next to an Interactable that doesn't deactivate.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "a sauna's or a meal's boon is the visitor's own")]
public sealed class BoonSource : MonoBehaviour, IInteractionVerb
{
    /// <summary>How long a BoonSource's boon lasts.</summary>
    public enum Lasting
    {
        /// <summary>Seconds on its own clock, at home and on a raid alike (the way before 2026-12-10).</summary>
        Seconds = 0,
        /// <summary>Seconds at home; still at work when a raid sets out, it lasts until that raid ends, as Well Rested does.</summary>
        SecondsThenTheRaid = 1,
        /// <summary>No clock at all: until the next raid ends, however long the stay at home, its bonuses working there throughout.</summary>
        UntilRaidEnds = 2,
    }

    [SerializeField] private string boonName = "Warmed Through";
    [SerializeField] private string verb = "Rest";
    [SerializeField] private List<StatBonus> bonuses = new List<StatBonus>();
    [Tooltip("Seconds Then The Raid: Seconds at home, and a raid set out on before they run out is lasted until it ends, as Well " +
             "Rested is (the user, 2026-12-10). Seconds: its own clock only, as before. Until Raid Ends: no clock, so the bonuses also " +
             "work all through the stay at home. None of them is kept in a save.")]
    [SerializeField] private Lasting lasts = Lasting.SecondsThenTheRaid;
    [Tooltip("How long the boon lasts on its clock (Seconds, and at home with Seconds Then The Raid).")]
    [SerializeField, Min(1f)] private float seconds = 600f;

    private Interactable interactable;

    public string Verb => verb;

    /// <summary>How long its boon lasts.</summary>
    public Lasting Lasts => lasts;

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
    }

    private void OnEnable()
    {
        interactable.Completed.AddListener(OnUsed);
    }

    private void OnDisable()
    {
        interactable.Completed.RemoveListener(OnUsed);
    }

    private void OnUsed()
    {
        PlayerBoons boons = interactable.Interactor != null ? interactable.Interactor.GetComponentInParent<PlayerBoons>() : null;
        GiveTo(boons);
    }

    /// <summary>Gives its boon to <paramref name="boons"/> and says so. False when there is nobody or it gives nothing. Public for tests.</summary>
    public bool GiveTo(PlayerBoons boons)
    {
        bool onRaid = Place.OnRaid;
        bool lastsTheRaid = lasts == Lasting.SecondsThenTheRaid;
        // Taken on a raid, a boon that lasts the raid lasts this one at once (its Seconds kept for a raid turned back from).
        bool untilRaidEnds = lasts == Lasting.UntilRaidEnds || (lastsTheRaid && onRaid);
        if (boons == null || !boons.Add("place_" + boonName, boonName, bonuses, seconds, false, untilRaidEnds: untilRaidEnds, lastsNextRaid: lastsTheRaid))
        {
            return false;
        }

        GameMessages.Post($"{boonName}: {ItemTooltipView.DescribeBonuses(bonuses)} {LastsLine(onRaid)}", MessageKind.Gain);
        return true;
    }

    private string LastsLine(bool onRaid)
    {
        string time = RaidStats.FormatTime(seconds);
        switch (lasts)
        {
            case Lasting.Seconds:
                return $"for {time}";
            case Lasting.UntilRaidEnds:
                return onRaid ? "until this raid ends" : "until your next raid ends";
            default:
                return onRaid ? "until this raid ends" : $"for {time}. Set out before then and it lasts the raid";
        }
    }
}
