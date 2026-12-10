using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A place that leaves the player better off for a while: a hot sauna before a raid. Using it (its Interactable) gives its
/// bonuses as a boon, with a rest before it can be used again. By default the boon lasts until the next raid ends, as Well Rested
/// does (the user, 2026-12-10: the sauna's ten minutes ran out mid-raid, taking health away mid-fight); with Lasts Until Raid
/// Ends off it runs on its own clock (Seconds), as it did before. Where it belongs: on a building prefab, next to an Interactable
/// that doesn't deactivate.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Interactable))]
[InAFriendsHaven(HavenUse.Anyone, "a sauna's or a meal's boon is the visitor's own")]
public sealed class BoonSource : MonoBehaviour, IInteractionVerb
{
    [SerializeField] private string boonName = "Warmed Through";
    [SerializeField] private string verb = "Rest";
    [SerializeField] private List<StatBonus> bonuses = new List<StatBonus>();
    [Tooltip("The boon lasts until the next raid ends (the raid's end takes it off, as it does Well Rested), however long the wait " +
             "at home. Off: it lasts Seconds, as before 2026-12-10. Neither way is it kept in a save.")]
    [SerializeField] private bool lastsUntilRaidEnds = true;
    [Tooltip("How long the boon lasts with Lasts Until Raid Ends off.")]
    [SerializeField, Min(1f)] private float seconds = 600f;

    private Interactable interactable;

    public string Verb => verb;

    /// <summary>Whether its boon lasts until the next raid ends rather than for Seconds.</summary>
    public bool LastsUntilRaidEnds => lastsUntilRaidEnds;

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
        if (boons == null || !boons.Add("place_" + boonName, boonName, bonuses, seconds, false, untilRaidEnds: lastsUntilRaidEnds))
        {
            return false;
        }

        string lasts = !lastsUntilRaidEnds ? $"for {RaidStats.FormatTime(seconds)}" : Place.OnRaid ? "until this raid ends" : "until your next raid ends";
        GameMessages.Post($"{boonName}: {ItemTooltipView.DescribeBonuses(bonuses)} {lasts}", MessageKind.Gain);
        return true;
    }
}
