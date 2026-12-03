using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The defenders' side of a war band (2026-12-03, after the walls made the inside safe from everything): the guards without a post of the
/// player's stand just inside the wall the band will break (the breach point, worked out while it still gathers), where their blows and
/// arrows reach over the wall (HavenWalls); and while a wave gathers, the hurt wall pieces and gates get their repairs ordered (paid from
/// the stores, as any repair) and the nearest of those guards mend them with the builders' hammering, as the player and the player's hands
/// in the Keeper's view can. The band's shooters, for their part, throw over the walls at whoever stands behind them (MonsterAttacks
/// .OverWallsRadius). Part of WardBreachDirector.
/// </summary>
public sealed partial class WardBreachDirector
{
    // A guard stands this far inside the wall's middle, guards this far apart along it.
    private const float InsideTheWall = 2.2f;
    private const float GuardSpacing = 1.7f;
    // A mender hammers once this close to its spot beside the wall.
    private const float MendSpotReach = 1.3f;

    // Where each free guard stood on the ring, to go back to when there is no breach point.
    private readonly Dictionary<Companion, Vector3> ringPosts = new Dictionary<Companion, Vector3>();
    private readonly List<Companion> freeGuards = new List<Companion>();
    private readonly List<Mender> menders = new List<Mender>();
    private readonly List<Construction> wallRepairs = new List<Construction>();
    // Where this wave broke in, once its breach point fell: the guards hold the gap until the next wave gathers.
    private Vector3? heldGap;

    private sealed class Mender
    {
        public Companion Guard;
        public Construction Wall;
        public Vector3 Spot;
        public CharacterEmotes Emotes;
    }

    /// <summary>
    /// Where the band is to be shown on the screen: its gathering place while it gathers, the wall piece it breaks after, the gap once it
    /// falls. False when there is nothing to show (no breach on, or the way in was open from the start).
    /// </summary>
    public bool TryGetBandMark(out Vector3 at, out string label)
    {
        at = default;
        label = null;
        if (!IsActive || running == null || !running.ThreatensHome)
        {
            return false;
        }

        if (IsGathering)
        {
            at = BandMiddle();
            label = "They gather";
            return true;
        }

        Damageable point = BreachPoint;
        if (point == null)
        {
            // Broken through: where they come in, until the next wave gathers.
            if (heldGap.HasValue)
            {
                at = heldGap.Value;
                label = "The gap";
                return true;
            }

            return false;
        }

        at = point.transform.position;
        label = BreachLabel(point);
        return true;
    }

    // "Breach: Palisade", written once for each breach point (the HUD asks every frame).
    private Damageable labelFor;
    private string breachLabel;

    private string BreachLabel(Damageable point)
    {
        if (point != labelFor)
        {
            labelFor = point;
            breachLabel = point.TryGetComponent(out BuildingObject piece) && piece.Definition != null ? $"Breach: {piece.Definition.DisplayName}" : "Breach";
        }

        return breachLabel;
    }

    /// <summary>The guards mending a wall now (for tests and the HUD).</summary>
    public int Mending => menders.Count;

    // As a wave gathers: repairs for every hurt wall piece and gate, paid from the stores, for anyone to mend before it comes on.
    private void OrderWallRepairs()
    {
        GameObject payer = Player.Current != null ? Player.Current.gameObject : null;
        if (running == null || !running.ThreatensHome || !WardBreachSettings.Current.MendWhileGathering || payer == null || HavenVisit.IsVisiting)
        {
            return;
        }

        int ordered = 0, unpaid = 0;
        foreach (Construction construction in BuildingRepairs.NeedingRepair())
        {
            if (!HavenWalls.IsWall(construction.GetComponent<BuildingObject>()))
            {
                continue;
            }

            if (construction.TryOrderRepair(payer, quiet: true))
            {
                ordered++;
            }
            else
            {
                unpaid++;
            }
        }

        if (ordered > 0)
        {
            GameMessages.Post($"{ordered} wall repair{(ordered == 1 ? "" : "s")} ordered: the guards mend them while they gather, or hold {{key:Hammer}} at one yourself.",
                MessageKind.Info);
        }
        else if (unpaid > 0)
        {
            GameMessages.Post("The walls are hurt, but the stores hold too little to mend them.", MessageKind.Warning);
        }
    }

    // Once a second: who stands where, and who mends what.
    private void PlaceGuards()
    {
        WardBreachSettings settings = WardBreachSettings.Current;
        if (running == null || !running.ThreatensHome || !settings.GuardsToTheBreach)
        {
            return;
        }

        freeGuards.Clear();
        foreach (ResidentLife life in ResidentLife.All)
        {
            // Every guard leaves the gathering band be until it comes on, unless it comes at them.
            if (life != null && life.Guard != null)
            {
                leavesTheBand ??= LeavesTheBand;
                life.Guard.LeavesBe = leavesTheBand;
            }

            Companion guard = life != null && life.GuardsFreely ? life.Guard : null;
            if (guard == null || guard.IsDowned)
            {
                continue;
            }

            if (!ringPosts.ContainsKey(guard))
            {
                ringPosts[guard] = guard.HoldPoint;
            }

            freeGuards.Add(guard);
        }

        AssignMenders(settings);
        Damageable point = ward != null ? FindBreachPoint() : null;
        if (point != null)
        {
            heldGap = point.transform.position;
        }

        int slot = 0;
        foreach (Companion guard in freeGuards)
        {
            // Given another order from the command wheel: the player's to place, not moved back every second.
            if (guard.Order != CompanionOrder.Stay)
            {
                continue;
            }

            Mender mending = MenderOf(guard);
            // At the breach point; through the gap once it falls, holding it; with neither, on the ring round the portal.
            Vector3? at = point != null ? point.transform.position : heldGap;
            Vector3 spot = mending != null ? mending.Spot : at.HasValue ? InsideOf(at.Value, slot++) : ringPosts[guard];
            // Told again only when the spot moves: each word made them think afresh.
            if ((guard.HoldPoint - spot).sqrMagnitude > 0.25f)
            {
                guard.Command(CompanionOrder.Stay, spot);
            }
        }
    }

    // While the band gathers: the nearest free guards (Guards At A Repair each) to each wall repair in reach.
    private void AssignMenders(WardBreachSettings settings)
    {
        bool gathering = IsGathering;
        for (int i = menders.Count - 1; i >= 0; i--)
        {
            Mender mender = menders[i];
            if (!gathering || mender.Guard == null || mender.Guard.IsDowned || mender.Wall == null || !mender.Wall.IsRepairing || !freeGuards.Contains(mender.Guard))
            {
                StopHammering(mender);
                menders.RemoveAt(i);
            }
        }

        if (!gathering)
        {
            return;
        }

        wallRepairs.Clear();
        foreach (BuildingObject building in BuildingObject.Active)
        {
            if (HavenWalls.IsWall(building) && building.TryGetComponent(out Construction construction) && construction.IsRepairing)
            {
                wallRepairs.Add(construction);
            }
        }

        float reach = settings.GuardMendReach;
        foreach (Construction wall in wallRepairs)
        {
            int at = 0;
            foreach (Mender mender in menders)
            {
                at += mender.Wall == wall ? 1 : 0;
            }

            while (at < settings.GuardsAtARepair)
            {
                Companion nearest = null;
                float best = reach * reach;
                foreach (Companion guard in freeGuards)
                {
                    float distance = (guard.transform.position - wall.transform.position).sqrMagnitude;
                    if (distance < best && MenderOf(guard) == null)
                    {
                        best = distance;
                        nearest = guard;
                    }
                }

                if (nearest == null)
                {
                    break;
                }

                menders.Add(new Mender { Guard = nearest, Wall = wall, Spot = InsideOf(wall.transform.position, at, 1.4f) });
                at++;
            }
        }
    }

    // Every frame: those at their spot hammer their wall whole, as a builder does (ResidentLife.BuildRate), playing the builders' work.
    private void MendFrame()
    {
        bool gathering = IsGathering;
        for (int i = 0; i < menders.Count; i++)
        {
            Mender mender = menders[i];
            if (mender.Guard == null || mender.Wall == null)
            {
                continue;
            }

            // Down, the band on its way, or off fighting: no hammering, not even for the second until AssignMenders looks again.
            Vector3 apart = mender.Guard.transform.position - mender.Spot;
            apart.y = 0f;
            if (!gathering || mender.Guard.IsDowned || apart.sqrMagnitude > MendSpotReach * MendSpotReach)
            {
                StopHammering(mender);
                continue;
            }

            Vector3 toWall = mender.Wall.transform.position - mender.Guard.transform.position;
            toWall.y = 0f;
            if (toWall.sqrMagnitude > 0.01f)
            {
                mender.Guard.transform.rotation = Quaternion.RotateTowards(mender.Guard.transform.rotation, Quaternion.LookRotation(toWall), 360f * Time.deltaTime);
            }

            Hammer(mender);
            // Only the game that keeps the Haven counts the work (a friend's copy shows them at it).
            if (!HavenVisit.IsVisiting)
            {
                ResidentRecord record = mender.Guard.Resident != null ? GameSession.Here.Find(mender.Guard.Resident) : null;
                float rate = record != null ? ResidentLife.BuildRate(record) : HomeLifeSettings.Current.BuilderWorkPerSecond;
                mender.Wall.AddWork(Time.deltaTime * rate);
            }
        }
    }

    private static void Hammer(Mender mender)
    {
        EmoteDefinition gesture = WardBreachSettings.Current.MendGesture;
        if (gesture == null)
        {
            return;
        }

        if (mender.Emotes == null)
        {
            Animator body = mender.Guard.GetComponentInChildren<Animator>();
            if (body == null)
            {
                return;
            }

            mender.Emotes = body.TryGetComponent(out CharacterEmotes emotes) ? emotes : body.gameObject.AddComponent<CharacterEmotes>();
        }

        if (!mender.Emotes.IsPlaying)
        {
            mender.Emotes.Play(gesture);
        }
    }

    private static void StopHammering(Mender mender)
    {
        if (mender.Emotes != null && mender.Emotes.IsPlaying)
        {
            mender.Emotes.Stop();
        }
    }

    private Mender MenderOf(Companion guard)
    {
        foreach (Mender mender in menders)
        {
            if (mender.Guard == guard)
            {
                return mender;
            }
        }

        return null;
    }

    // The <paramref name="slot"/>th place just inside the wall at <paramref name="wall"/> (toward the portal), spread along it either side.
    private static Vector3 InsideOf(Vector3 wall, int slot, float inside = InsideTheWall)
    {
        Vector3 portal = HomePortal.Current != null ? HomePortal.Current.transform.position : wall;
        Vector3 inward = portal - wall;
        inward.y = 0f;
        inward = inward.sqrMagnitude > 0.01f ? inward.normalized : Vector3.forward;
        Vector3 along = Vector3.Cross(Vector3.up, inward);
        int side = slot == 0 ? 0 : (slot % 2 == 1 ? (slot + 1) / 2 : -(slot / 2));
        return GuardPosts.Walkable(wall + inward * inside + along * (side * GuardSpacing));
    }

    private System.Predicate<MonsterAI> leavesTheBand;

    private bool LeavesTheBand(MonsterAI monster) => IsGathering && hunters.Contains(monster);

    // The breach is over: the guards' marks and orders go (they stand down with it).
    private void ForgetGuards()
    {
        foreach (Mender mender in menders)
        {
            StopHammering(mender);
        }

        menders.Clear();
        ringPosts.Clear();
        freeGuards.Clear();
        heldGap = null;
        labelFor = null;
    }

    // The nearest of the Haven's side within <paramref name="reach"/> of <paramref name="from"/>: the player, or a guard or companion up.
    private IDamageable NearestDefender(Vector3 from, float reach)
    {
        IDamageable best = null;
        float nearest = reach * reach;
        if (playerHealth != null && playerHealth.IsAlive)
        {
            float distance = (playerHealth.transform.position - from).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                best = playerHealth;
            }
        }

        foreach (Companion companion in Companion.Active)
        {
            if (companion == null || companion.IsDowned || !companion.TryGetComponent(out Damageable body) || !body.IsAlive)
            {
                continue;
            }

            float distance = (companion.transform.position - from).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                best = body;
            }
        }

        return best;
    }
}
