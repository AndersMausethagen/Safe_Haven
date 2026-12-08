using UnityEngine;

/// <summary>
/// The player working and eating: an interaction's pose and stages, the work swings (chopping, mining) timed to their
/// contact, and eating. Part of PlayerAnimationController, in its own file.
/// </summary>
public sealed partial class PlayerAnimationController
{
    private void OnEatingStarted(ItemDefinition item) => CrossFadeUpper(ConsumeStateHash, 0.15f);

    private void OnEatingEnded(ItemDefinition item, bool eaten)
    {
        if (!eaten && upperBodyLayer >= 0 && animator.HasState(upperBodyLayer, EmptyStateHash))
        {
            animator.CrossFadeInFixedTime(EmptyStateHash, 0.12f, upperBodyLayer);
        }
    }

    /// <summary>
    /// Selects a phase of the current interaction for animations with several (Fish: 0 waiting, 1 fighting,
    /// 2 catch, 3 hauling). The stage persists until set again; return it to 0 when the phase is over.
    /// </summary>
    public void SetInteractionStage(int stage)
    {
        SetInt(InteractionStageHash, stage);
    }

    private void OnInteractionStarted(Interactable interactable)
    {
        workEndsAt = -1f;
        SetInt(InteractionHash, (int)interactable.AnimationType);
        SetInt(InteractionStageHash, 0);
        SetBool(InteractingHash, true);
    }

    private void OnInteractionEnded(Interactable interactable, InteractionResult result)
    {
        // The felling blow ended the work as it landed: its follow-through plays out (at the clip's own pace) before the pose goes.
        float left = workPlayThrough && workPhase == WorkPhase.Following ? WorkClipLeft() : 0f;
        if (left > 0f)
        {
            workEndsAt = Time.time + left;
            workEndsFor = animator.GetInteger(InteractionHash);
        }
        else
        {
            SetBool(InteractingHash, false);
        }

        workPlayThrough = false;
        workContact = 0f;
        SetFloat(WorkSpeedHash, 1f);
    }

    // Seconds of the work swing's clip still to play at its own pace, less the fade out; 0 when no work swing plays.
    private float WorkClipLeft()
    {
        int layer = animator != null ? animator.GetLayerIndex(InteractionLayer) : -1;
        if (layer < 0)
        {
            return 0f;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(layer);
        if (System.Array.IndexOf(WorkStates, state.shortNameHash) < 0)
        {
            return 0f;
        }

        float length = ClipLength(layer, state);
        return Mathf.Max(0f, length - Mathf.Repeat(state.normalizedTime, 1f) * length - 0.2f);
    }

    /// <summary>Hands this interaction's swings to the player: the tool rises and waits instead of swinging by itself.
    /// Does nothing for an animation that isn't a swing.</summary>
    public void HoldWorkSwings(InteractionAnimation animation)
    {
        GatheringMinigameSettings settings = GatheringMinigameSettings.Current;
        workContact = animator != null ? settings.SwingContact(animation) : 0f;
        workHold = Mathf.Max(0f, workContact - settings.SwingWindUp);
        workRecoil = settings.RecoilAfterContact(animation);
        workPhase = WorkPhase.Rising;
        workTime = 0f;
        workRaiseSpeed = 1f;
    }

    /// <summary>How fast the tool rises to the raised point (1 = as the clip was made, 0 = it waits where it is).</summary>
    public void SetWorkRaise(float speed)
    {
        workRaiseSpeed = Mathf.Max(0f, speed);
        if (workPhase == WorkPhase.Rising)
        {
            SetFloat(WorkSpeedHash, workRaiseSpeed);
        }
    }

    /// <summary>Let go before the tool was up: it goes back down to the ready pose (the clip played back to its start at
    /// <paramref name="speed"/>), and no blow follows.</summary>
    public void LowerWork(float speed)
    {
        if (workContact <= 0f || workPhase == WorkPhase.Following)
        {
            return;
        }

        workPhase = WorkPhase.Lowering;
        SetFloat(WorkSpeedHash, -Mathf.Max(0.1f, speed));
    }

    /// <summary>Brings the tool down. Returns the seconds until it lands, or 0 when swings aren't being held. <paramref name="playThrough"/>:
    /// this blow finishes the work (fells the tree), so it swings on through instead of stopping at the trunk.</summary>
    public float StrikeWork(bool playThrough = false)
    {
        if (workContact <= 0f)
        {
            return 0f;
        }

        workPlayThrough = playThrough;

        int layer = animator.GetLayerIndex(InteractionLayer);
        float strike = Mathf.Max(0.1f, GatheringMinigameSettings.Current.StrikeSpeed);
        float wait = (workContact - workHold) / strike;
        if (workPhase != WorkPhase.Holding && layer >= 0)
        {
            // Still on its way back up: to the raised point at once, so a quick swing isn't made to wait for the last one.
            int state = animator.GetCurrentAnimatorStateInfo(layer).shortNameHash;
            if (System.Array.IndexOf(WorkStates, state) >= 0)
            {
                animator.CrossFadeInFixedTime(state, WorkReturnFade, layer, workHold);
                wait += WorkReturnFade;
            }
        }

        SetFloat(WorkSpeedHash, strike);
        workPhase = WorkPhase.Following;
        workTime = workHold;
        return wait;
    }

    private float ClipLength(int layer, AnimatorStateInfo state)
    {
        animator.GetCurrentAnimatorClipInfo(layer, clipInfo);
        if (clipInfo.Count > 0 && clipInfo[0].clip != null)
        {
            return clipInfo[0].clip.length;
        }

        float speed = Mathf.Abs(state.speed * state.speedMultiplier);
        return speed > 1e-4f && !float.IsInfinity(state.length) ? state.length * speed : 1f;
    }

    private readonly System.Collections.Generic.List<AnimatorClipInfo> clipInfo = new System.Collections.Generic.List<AnimatorClipInfo>();

    private void UpdateWorkSwing()
    {
        // A held clip has stopped, and reports its length as infinite: there is nothing to watch until it is released.
        if (workContact <= 0f || workPhase == WorkPhase.Holding)
        {
            return;
        }

        int layer = animator.GetLayerIndex(InteractionLayer);
        if (layer < 0 || animator.IsInTransition(layer))
        {
            return;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(layer);
        if (System.Array.IndexOf(WorkStates, state.shortNameHash) < 0)
        {
            return;
        }

        // Back at the ready pose after a chop: rise again as any swing does, at the pace asked (hold to raise sets it each frame; the timing
        // bar and auto-gather rise by themselves at 1: setting it during the fade let the clip run on through a phantom swing).
        if (workPhase == WorkPhase.Returning)
        {
            workPhase = WorkPhase.Rising;
            SetFloat(WorkSpeedHash, workRaiseSpeed);
        }

        // Seconds into the clip itself. AnimatorStateInfo.length is divided by the state's speed, so while the tool waits
        // (speed 0) it is infinite and during a slow raise far too long: reading time from it put the tool "at the top"
        // before it moved, and every hold after that was ignored.
        float time = Mathf.Repeat(state.normalizedTime, 1f) * ClipLength(layer, state);
        if (workPhase == WorkPhase.Lowering)
        {
            if (time <= 0.02f || time > workHold + 0.05f)
            {
                // Back at the ready: wait there for the next hold.
                animator.Play(state.shortNameHash, layer, 0f);
                SetFloat(WorkSpeedHash, 0f);
                workPhase = WorkPhase.Rising;
                time = 0f;
            }

            workTime = time;
            return;
        }

        // A chop stops at the trunk (the user, 2026-12-08: "stop it right after it hits the tree"): a moment past contact it eases back to
        // the ready pose and waits there, so the next swing rises again under the player's hold, with its wind-up and its glint (going back to
        // the raised hold skipped both: the user's second note).
        if (workPhase == WorkPhase.Following && workRecoil >= 0f && !workPlayThrough && time >= workContact + workRecoil && time > workTime)
        {
            animator.CrossFadeInFixedTime(state.shortNameHash, GatheringMinigameSettings.Current.ReturnSeconds, layer, 0f);
            SetFloat(WorkSpeedHash, 0f);
            workPhase = WorkPhase.Returning;
            workTime = 0f;
            return;
        }

        if (workPhase == WorkPhase.Following && time < workTime)
        {
            workPhase = WorkPhase.Rising;
            SetFloat(WorkSpeedHash, workRaiseSpeed);
        }

        if (workPhase == WorkPhase.Rising && time >= workHold)
        {
            workPhase = WorkPhase.Holding;
            SetFloat(WorkSpeedHash, 0f);
        }

        workTime = time;
    }
}
