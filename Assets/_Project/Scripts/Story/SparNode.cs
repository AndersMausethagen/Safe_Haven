using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// A practice duel between a companion and the player (CompanionSpar): it waits until one of them yields. Neither can die.
/// Outputs: the player won, the companion won (both are healed either way). For lessons like Eirik's at the morning camp.
/// <para>
/// Ends At › A Parry makes it a drill: it ends at the player's first parry of the companion's blow, through a third output (Player
/// Parried), and the companion doesn't yield (Eirik's short lesson in A Morning by the Fire, Docs/DeepDive2_FirstTwoHours_2026-12-10.md
/// question 4). A duel that can't begin, or is cut short, leaves as passed (Player Won; Player Parried for a drill), so a lesson never
/// holds the story up.
/// </para>
/// <para>
/// A drill on the story's only road must end for a player who never lands the parry too: there a fall (Companion Won) leads to a second
/// go, Ends At › A Parry Or Dodge Through, whose fall ends the lesson anyway (raises the step's event). Eirik's morning lesson is wired
/// so, and PrologueMeadowTests checks that falls alone reach the end.
/// </para>
/// </summary>
[Serializable]
[WaitsForThePlayer]
public sealed class SparNode : StoryNode
{
    [Tooltip("Who duels the player: a companion with a melee attack.")]
    public Companion companion;
    [Tooltip("The share of health at which either yields: neither can be brought lower, so nobody dies.")]
    [Range(0.05f, 0.9f)] public float yieldAt = 0.25f;
    [Tooltip("What ends it. Someone Yields: whoever is worn down to Yield At first. A Parry: the player's first parry of the companion's " +
             "blow, through Player Parried (a drill: the companion fights on at its floor, the player still yields). A Parry Or Dodge " +
             "Through: a dodge through the blow counts too (a second go after a fall; on the story's only road, let that one's fall end " +
             "the lesson too).")]
    public CompanionSpar.Ending endsAt = CompanionSpar.Ending.Yield;

    public override string Title => endsAt == CompanionSpar.Ending.Yield ? "Spar"
        : endsAt == CompanionSpar.Ending.Parry ? "Spar Until A Parry" : "Spar Until A Parry Or Dodge";
    public override string Category => "World";
    public override bool IsFight => true;
    public override int OutputCount => endsAt == CompanionSpar.Ending.Yield ? 2 : 3;
    public override string OutputName(int index) => index == 0 ? "Player Won" : index == 1 ? "Companion Won" : "Player Parried";

    /// <summary>The output a duel that ended as <paramref name="result"/> leaves through. One that couldn't begin or was cut short
    /// (None, Stopped) passes: Player Won, or Player Parried for a drill.</summary>
    public int OutputFor(CompanionSpar.Outcome result)
    {
        switch (result)
        {
            case CompanionSpar.Outcome.PlayerWon:
                return 0;
            case CompanionSpar.Outcome.CompanionWon:
                return 1;
            case CompanionSpar.Outcome.PlayerParried:
                return 2;
            default:
                return endsAt == CompanionSpar.Ending.Yield ? 0 : 2;
        }
    }

    public override IEnumerator Run(StoryContext context)
    {
        Player player = context.Player;
        CompanionSpar spar = CompanionSpar.Begin(companion, player != null ? player.Health : null, yieldAt, endsAt);
        // Read while it is still there: the duel removes itself as it ends.
        CompanionSpar.Outcome result = CompanionSpar.Outcome.None;
        while (spar != null)
        {
            if (spar.IsOver)
            {
                result = spar.Result;
                break;
            }

            yield return null;
        }

        context.Output = OutputFor(result);
    }

    public override string FindProblem() =>
        companion == null ? "choose the companion" :
        companion.Definition == null || companion.Definition.Attack == null ? "the companion has no melee attack" : null;
}
