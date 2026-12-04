using UnityEngine;

/// <summary>
/// How a monster answers being backstabbed, and what it has learned of it: a strike, a hop or a parry. Part of the state machine, in its own file.
/// </summary>
public sealed partial class MonsterAI
{
    // ----- Backstabs -----

    // It remembers, and so do those who saw; if it lives the blow has knocked it out of its strike, and it will answer.
    private void OnBackstabbed(bool killed)
    {
        // Open only because a companion called it out (IsCalledOut): one backstab, the opening used up. Its strike is at the companion
        // and goes on, and nobody learns from it: it wasn't caught out, it was held (review 2026-12-04: every swing at a called-out foe
        // was a backstab, broke its strike and taught the whole pack to read the earned ones).
        bool earned = CurrentState == State.Staggered || (CurrentState == State.Attacking && OpenWhileStriking);
        if (IsCalledOut)
        {
            calledOutUntil = -1f;
            if (!earned)
            {
                return;
            }
        }

        CombatTechniqueSettings rules = CombatTechniqueSettings.Current;
        backstabs.Learn(Time.time, rules.BackstabForgotAfter);
        foreach (MonsterAI other in active)
        {
            if (other != this && other.combatant.Faction == combatant.Faction
                && (other.transform.position - transform.position).sqrMagnitude <= rules.BackstabSeenWithin * rules.BackstabSeenWithin)
            {
                other.backstabs.Learn(Time.time, rules.BackstabForgotAfter);
            }
        }

        if (killed)
        {
            return;
        }

        // A strike that ends in a topple (Topple After) isn't broken off: it goes down for its Open After.
        if (CurrentState == State.Attacking && !ToppleInsteadOfBreakingOff())
        {
            attacks.Cancel();
            pose?.CancelAttack();
            SetState(State.Chasing);
        }

        answerAt = Time.time + rules.AnswerDelay;
    }

    // A strike at once, with its wind-up as usual, so it can still be read and dodged; attacks turn it as they wind up. Without a strike
    // that reaches, or some of the time anyway, it hops back. False when there is nobody near enough to answer.
    private bool AnswerBackstab()
    {
        // Held fast (Frozen, Roots): no answer and no hop; the blow that frees it is the player's.
        if (IsHeld || !CanTarget(target))
        {
            return false;
        }

        Vector3 toTarget = FlatToTarget();
        float distance = DistanceToTarget();
        if (distance > CombatTechniqueSettings.Current.ReadRange)
        {
            return false;
        }

        int action = definition.Attacks.Count > 0 ? attacks.ChooseAnswer(distance) : -1;
        bool canStrike = definition.Attacks.Count > 0 ? action >= 0 : definition.Attack != null && distance <= definition.Attack.Range;
        if (canStrike && UnityEngine.Random.value < CombatTechniqueSettings.Current.AnswerStrikeChance)
        {
            movement.Stop();
            BeginAttack(action, toTarget);
            return true;
        }

        BeginHop(toTarget.sqrMagnitude > 0.001f ? -toTarget.normalized : -transform.forward);
        return true;
    }

    // One that remembers watches for a swing from behind while it strikes. Each swing gets one chance to be seen, and what it sees it
    // breaks off for. True when it did. Being staggered ends this, so a parry stays the sure way in. A Watchful elite watches too (the
    // user, 2026-11-16: "reads rear swings"): it is never open while striking, so what it turns aside is a plain blow from behind, and
    // the answer is to beat it from the front or parry it.
    private bool SeesBackstabComing()
    {
        float chance = IsHeld ? 0f : BackstabReadChance;
        // Rooted in a strike that ends in a topple (Topple After), it doesn't turn: broken off, the strike's topple would never come.
        if (chance <= 0f || !(OpenWhileStriking || BackstabsForeknown > 0) || ToppleAfterNow > 0f || global::Player.Current == null
            || !global::Player.Current.TryGetComponent(out PlayerCombat swinger) || !swinger.IsWindingUp
            || Mathf.Approximately(swinger.SwingStartTime, lastSwingWatched))
        {
            return false;
        }

        CombatTechniqueSettings rules = CombatTechniqueSettings.Current;
        Vector3 position = swinger.transform.position;
        if (HorizontalDistance(position) > rules.ReadRange || !StrikeRules.IsBehind(transform.position, transform.forward, position, rules.BackstabArc))
        {
            return false;
        }

        lastSwingWatched = swinger.SwingStartTime;
        if (UnityEngine.Random.value >= chance)
        {
            return false;
        }

        attacks.Cancel();
        pose?.CancelAttack();
        SetState(State.Chasing);
        EnsureIndicator()?.ShowSpotted();
        AudioManager.Play(PerceptionSettings.Current.SpottedSound, transform.position);
        if (definition.ParriesBackstabs && UnityEngine.Random.value < rules.ReadParryChance)
        {
            movement.Stop();
            parryUntil = Time.time + rules.ReadParrySeconds;
            return true;
        }

        // Off to one side of the way the blow is coming.
        Vector3 away = transform.position - position;
        away.y = 0f;
        away = away.sqrMagnitude > 0.001f ? away.normalized : transform.forward;
        BeginHop((away + Vector3.Cross(Vector3.up, away) * (UnityEngine.Random.value < 0.5f ? -1f : 1f)).normalized);
        return true;
    }

    private void BeginHop(Vector3 direction)
    {
        CombatTechniqueSettings rules = CombatTechniqueSettings.Current;
        movement.Stop();
        hopDirection = direction;
        hopEndsAt = Time.time + rules.HopSeconds;
        damageable.AddInvulnerability(this);
        RockBody(direction, 0.6f);
        SetState(State.Hopping);
    }

    private void UpdateHop()
    {
        CombatTechniqueSettings rules = CombatTechniqueSettings.Current;
        if (targetComponent != null)
        {
            movement.TurnTowards(FlatToTarget());
        }

        if (!movement.EnsureOnNavMesh() || Time.time >= hopEndsAt
            || movement.Rush(hopDirection, rules.HopDistance / rules.HopSeconds * Time.deltaTime))
        {
            attacks.DelayAtLeast(0.2f);
            // Leaving the hop gives back its invulnerability (SetState).
            SetState(State.Chasing);
        }
    }

    private Vector3 FlatToTarget()
    {
        Vector3 toTarget = TargetPoint() - transform.position;
        toTarget.y = 0f;
        return toTarget.sqrMagnitude > 0.0001f ? toTarget : transform.forward;
    }
}
