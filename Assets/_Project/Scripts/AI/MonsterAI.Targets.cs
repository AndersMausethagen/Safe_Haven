using UnityEngine;

/// <summary>
/// Whom a monster fights: who it may target (MonsterTargeting, FactionRelations), switching to a nearer one, being
/// pointed at one, and where and how far its target is. Part of MonsterAI, in its own file.
/// </summary>
public sealed partial class MonsterAI
{
    // While hunting one target, looks for a better one it can see (MonsterTargeting: the player first while reachable).
    private void ScanForNearerTarget()
    {
        // A wall-breaker at a wall or a building stays at it until someone makes it angry (HomeAssault).
        if (definition.BreaksWalls && !IsProvoked && target is Damageable structure && structure != null
            && structure.Category == TargetCategory.Structure && structure.IsAlive && !structure.IsBroken)
        {
            return;
        }

        // Holding a grudge against a companion that struck it: the player doesn't pull it back until the grudge is done.
        if (HoldsGrudge)
        {
            return;
        }

        if (targeting.TryFindBetter(target, DistanceToTarget(), senses, home, Relentless, out IDamageable better, out Collider betterCollider))
        {
            SetTarget(better, betterCollider);
        }
    }

    private bool IsAvoided(Vector3 position) => targeting.IsAvoided(position);

    // Already after someone: a target, the search for one it lost, alerted, hurt lately, or sent relentless (a raid's hunters, a breach).
    // A forward camp keeps only the rest away (MonsterTargeting.IsKeptOutByCamp).
    private bool HuntsAlready() => Relentless || IsProvoked || searchingLostTarget || CanTarget(target)
                                   || (senses != null && senses.Awareness.IsAlerted);

    private bool CanTarget(IDamageable candidate) => targeting.CanTarget(candidate);

    /// <summary>Starts chasing a target right away, wherever it is. Returns false when it can't target it.</summary>
    public bool Engage(IDamageable newTarget)
    {
        if (definition == null || CurrentState == State.Dead || !CanTarget(newTarget))
        {
            return false;
        }

        SetTarget(newTarget, null);
        return true;
    }

    /// <summary>
    /// As <see cref="Engage"/>, for a target another told it of (its pack, a call, its summoner): never one Mistborn's mist hides from its
    /// own eyes. Only its sight or a blow finds them there (a pack's alert, a howl or kin summoned beside a cloaked player set the whole
    /// pack back on them, 2026-12-01). An order that sets it on someone (a raid's hunt, a boss fight, a breach) uses Engage.
    /// </summary>
    public bool EngageIfSeen(IDamageable newTarget) => !HiddenFromMe(newTarget) && Engage(newTarget);

    // Mistborn's mist hides this one from its eyes now (the same rule its senses go by: MonsterSenses.CanSee).
    private bool HiddenFromMe(IDamageable candidate) =>
        candidate is Component body && body != null && PlayerStealth.HiddenFrom(body.transform, KeenEyed);

    private void SetTarget(IDamageable newTarget, Collider hitCollider) => SetTarget(newTarget, hitCollider, true);

    // alertPack false: a target of its own (a grudge), not one its pack shares.
    private void SetTarget(IDamageable newTarget, Collider hitCollider, bool alertPack)
    {
        target = newTarget;
        targetComponent = (Component)newTarget;
        targetCollider = hitCollider != null ? hitCollider : targetComponent.GetComponentInChildren<Collider>();
        movement.RepathNow();
        lastSeenTargetAt = Time.time;
        lastKnownTargetPosition = targetComponent.transform.position;
        // Found again after losing it: its weapon is already in hand.
        bool refound = searchingLostTarget;
        searchingLostTarget = false;
        if (senses != null)
        {
            bool fresh = !senses.Awareness.IsAlerted;
            senses.Awareness.Alert(lastKnownTargetPosition);
            if (fresh)
            {
                if (!refound)
                {
                    BeginDrawIfUnaware();
                }

                OnSpotted();
            }
        }

        RefreshAmbush();
        // Raising the alarm, the pack waits for the call: break it and only the suspicion spreads (§8).
        if (alertPack && pack != null && !RaisesAlarm)
        {
            // Found by their blow, they are found for the pack too, mist or not: the struck one's pack came before the mist (review 2026-12-01).
            pack.Alert(newTarget, spottingByBlow);
        }
    }

    private void ClearTarget()
    {
        // A call planned for a target it no longer has is never raised later at someone else.
        alarmAction = -1;
        target = null;
        targetComponent = null;
        targetCollider = null;
    }

    private Vector3 TargetPoint()
    {
        if (targetCollider != null && targetCollider.enabled)
        {
            return HitDetector.NearestPoint(targetCollider, transform.position + Vector3.up * CenterHeight);
        }

        return targetComponent.transform.position;
    }

    private float DistanceToTarget()
    {
        return targetComponent != null ? HorizontalDistance(TargetPoint()) : float.MaxValue;
    }

    private float HorizontalDistance(Vector3 point)
    {
        Vector3 offset = point - transform.position;
        offset.y = 0f;
        return offset.magnitude;
    }

    /// <summary>Something has hurt it lately (Perception › Provoked Seconds).</summary>
    public bool IsProvoked => Time.time < provokedUntil;

    /// <summary>Who hurt it within Perception › Provoked Seconds and is still up, whether or not it turned on them (at a building it
    /// doesn't by itself).</summary>
    public bool HurtLately(out IDamageable by)
    {
        by = lastHurtBy;
        bool up = by is UnityEngine.Object unityObject ? unityObject != null && by.IsAlive : by != null && by.IsAlive;
        return up && Time.time - lastHurtAt < PerceptionSettings.Current.ProvokedSeconds;
    }

    private IDamageable lastHurtBy;
    private float lastHurtAt = float.NegativeInfinity;
}
