using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Sneaking's techniques on the local player (the user's redesign, 2026-12-01; numbers in TechniqueSettings › Sneaking):
/// after an ambush, Thrill of the Kill (stamina comes back faster) and Blood Crazed (health comes back); an ambush kill carries on to the
/// next unaware foe (Chain Ambush); a fight begun from hiding cows the creatures about (Ghost of the Woods, once a fight, ready again when
/// the fight ends or Mistborn is cast); a perfect dodge wraps the player in mist (Vanish); a dodge while sneaking slips ahead through the
/// mist (Shadowrun, asked by PlayerDodge). Backstabber and Headshot are judged with the blow (PlayerBlows). Added by PlayerStealth.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerSneakTechniques : MonoBehaviour
{
    private Combatant combatant;
    private Damageable health;
    private PlayerStamina stamina;
    private PlayerStealth stealth;
    private PlayerCombat combat;
    private PlayerSkills skills;
    private PlayerMovement movement;

    private float bloodUntil = float.NegativeInfinity;
    private float bloodPerSecond;
    private bool ghostSpent;
    private float vanishReadyAt = float.NegativeInfinity;
    private float shadowrunReadyAt = float.NegativeInfinity;
    private Coroutine chain;

    // The creature this player's last blow on it caught unaware, and when: a co-op copy's death comes from the host a moment later.
    private MonsterAI lastAmbushed;
    private float lastAmbushedAt = float.NegativeInfinity;
    private const float CopyDeathSeconds = 2f;

    /// <summary>Whether Ghost of the Woods has been spent in this fight (ready again when it ends, or Mistborn is cast).</summary>
    public bool GhostSpent => ghostSpent;

    /// <summary>Seconds until Shadowrun can be used again.</summary>
    public float ShadowrunCooldown => Mathf.Max(0f, shadowrunReadyAt - Time.time);

    private void Awake()
    {
        combatant = GetComponent<Combatant>();
        health = GetComponent<Damageable>();
        stamina = GetComponent<PlayerStamina>();
        stealth = GetComponent<PlayerStealth>();
        combat = GetComponent<PlayerCombat>();
        skills = GetComponent<PlayerSkills>();
        movement = GetComponent<PlayerMovement>();
        // The mist as the player sees it from above: a veil at the screen's edges and a ring at their feet (goes with the player).
        if (stealth != null)
        {
            MistVeil.For(stealth);
        }
    }

    private void OnEnable()
    {
        Damageable.AnyDamaged += OnAnyDamaged;
        if (combat != null) combat.PerfectDodge += OnPerfectDodge;
        if (skills != null) skills.SkillCast += OnSkillCast;
        if (stealth != null) stealth.CloakChanged += OnCloakChanged;
        if (stealth != null) stealth.SneakChanged += OnSneakChanged;
    }

    private void OnDisable()
    {
        Damageable.AnyDamaged -= OnAnyDamaged;
        if (combat != null) combat.PerfectDodge -= OnPerfectDodge;
        if (skills != null) skills.SkillCast -= OnSkillCast;
        if (stealth != null) stealth.CloakChanged -= OnCloakChanged;
        if (stealth != null) stealth.SneakChanged -= OnSneakChanged;
        MistShroud.Set(gameObject, false);
        chain = null;
    }

    private void Update()
    {
        // Blood Crazed: health back over its seconds (not while down in co-op: a friend's hand gets them up).
        if (Time.time < bloodUntil && health != null && health.IsAlive && !CoopDowned.IsDown)
        {
            health.Heal(bloodPerSecond * Time.deltaTime);
        }

        // The fight is over: Ghost of the Woods is ready for the next.
        if (ghostSpent && !GameStateManager.InCombat)
        {
            ghostSpent = false;
        }
    }

    // A blow of the player's that caught a creature unaware (it knows, as the blow lands: MonsterAI.LastHitAmbushed).
    private void OnAnyDamaged(Damageable victim, DamageInfo damage, DamageResult result)
    {
        if (combatant == null || damage.Source != combatant || damage.IsOverTime || victim == null
            || !victim.TryGetComponent(out MonsterAI monster))
        {
            return;
        }

        // Co-op: a copy of the host's creature dies only when the host's game says so (CreaturePuppets: Finish, in this player's name when
        // they had a hand in it), a blow of nobody's: no reward again, and Chain goes on from the ambush of theirs that felled it.
        if (monster.IsRemote && result.Killed)
        {
            if (monster == lastAmbushed && Time.time - lastAmbushedAt <= CopyDeathSeconds)
            {
                StartChain(monster, TechniqueSettings.Current);
            }

            return;
        }

        if (!monster.LastHitAmbushed)
        {
            if (monster == lastAmbushed)
            {
                lastAmbushed = null;
            }

            return;
        }

        // On a copy, only a blow that would have killed it (held at its floor till the host's word) carries Chain on: as at home, where
        // Chain needs the ambush itself to kill (review 2026-12-01: the host's kill a moment later chained from the guest's scratch).
        lastAmbushed = !monster.IsRemote || victim.CurrentHealth <= victim.HealthFloor + 0.01f ? monster : null;
        lastAmbushedAt = Time.time;
        TechniqueSettings rules = TechniqueSettings.Current;
        // Out of hiding: sneaking, or out of the mist with this very blow (PlayerStealth.HidesFrom holds through its frame).
        bool fromHiding = stealth != null && (stealth.IsSneaking || stealth.HidesFrom(false));
        if (fromHiding && !ghostSpent && Techniques.Has(PerkTechnique.GhostOfTheWoods))
        {
            ghostSpent = true;
            Cow(rules);
        }

        if (Techniques.Has(PerkTechnique.ThrillOfTheKill) && stamina != null)
        {
            stamina.BoostRegeneration(rules.ThrillRegen, rules.ThrillSeconds);
            Techniques.Used(PerkTechnique.ThrillOfTheKill);
        }

        if (Techniques.Has(PerkTechnique.BloodCrazed) && health != null)
        {
            bloodUntil = Time.time + rules.BloodCrazedSeconds;
            bloodPerSecond = health.MaxHealth * rules.BloodCrazedHeal / rules.BloodCrazedSeconds;
            Techniques.Used(PerkTechnique.BloodCrazed);
        }

        if (result.Killed)
        {
            StartChain(monster, rules);
        }
    }

    // Chain Ambush: on from a kill out of an ambush to the next unaware foe.
    private void StartChain(MonsterAI felled, TechniqueSettings rules)
    {
        if (Techniques.Has(PerkTechnique.ChainAmbush) && chain == null && combat != null)
        {
            MonsterAI next = NextUnaware(felled, rules.ChainReach);
            if (next != null)
            {
                chain = StartCoroutine(ChainTo(next, rules.ChainReach));
            }
        }
    }

    // Ghost of the Woods: every creature about but a boss is shaken (Ghost-Struck: its blows deal less).
    private void Cow(TechniqueSettings rules)
    {
        if (rules.GhostStatus == null)
        {
            return;
        }

        int count = 0;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster == null || monster.InBossFight || !monster.TryGetComponent(out Damageable body) || !body.IsAlive
                || (monster.transform.position - transform.position).sqrMagnitude > rules.GhostRadius * rules.GhostRadius)
            {
                continue;
            }

            if (StatusEffects.Apply(body, rules.GhostStatus, combatant) != null)
            {
                count++;
            }
        }

        if (count > 0)
        {
            GameMessages.Post("Ghost of the Woods: they shrink from you.", MessageKind.Gain);
            Techniques.Used(PerkTechnique.GhostOfTheWoods);
        }
    }

    // The nearest other creature within reach that would be caught unaware by a blow from here.
    private MonsterAI NextUnaware(MonsterAI after, float reach)
    {
        MonsterAI best = null;
        float bestDistance = reach * reach;
        foreach (MonsterAI monster in MonsterAI.Active)
        {
            if (monster == null || monster == after || !monster.TryGetComponent(out Damageable body) || !body.IsAlive)
            {
                continue;
            }

            float distance = (monster.transform.position - transform.position).sqrMagnitude;
            if (distance < bestDistance && monster.IsUnawareOf(transform.position))
            {
                best = monster;
                bestDistance = distance;
            }
        }

        return best;
    }

    // Once the killing swing is done: out of the shadows behind the next, and a swing at it (still unaware, it is an ambush too).
    private IEnumerator ChainTo(MonsterAI next, float reach)
    {
        float giveUpAt = Time.time + 1.5f;
        while (combat != null && combat.IsAttacking && Time.time < giveUpAt)
        {
            yield return null;
        }

        if (next != null && next.TryGetComponent(out Damageable body) && body.IsAlive && next.IsUnawareOf(transform.position)
            && health != null && health.IsAlive)
        {
            Vector3 from = transform.position;
            // A step further than its reach: it stands behind the creature, a body's width past where it was judged.
            if (combat.StrikeFromBehind(body, reach + 1.5f))
            {
                MistShroud.Burst(from);
                MistShroud.Burst(transform.position);
                Techniques.Used(PerkTechnique.ChainAmbush);
            }
        }

        chain = null;
    }

    // Vanish: a perfect dodge wraps the player in mist, now and then.
    private void OnPerfectDodge(DamageInfo damage)
    {
        if (stealth == null || !Techniques.Has(PerkTechnique.Vanish) || Time.time < vanishReadyAt)
        {
            return;
        }

        TechniqueSettings rules = TechniqueSettings.Current;
        vanishReadyAt = Time.time + rules.VanishCooldown;
        stealth.Cloak(rules.VanishSeconds, rules.KeenEyesAfter);
        GameMessages.Post("Vanish: gone into the mist.", MessageKind.Gain);
        Techniques.Used(PerkTechnique.Vanish);
    }

    // Mistborn cast: Ghost of the Woods is ready again (the user, 2026-12-01).
    private void OnSkillCast(int slot, SkillDefinition skill)
    {
        if (skill != null && skill.CloakSeconds > 0f)
        {
            ghostSpent = false;
        }
    }

    private void OnCloakChanged(bool on)
    {
        MistShroud.Set(gameObject, on);
        MistShroud.Burst(transform.position);
        AudioSettingsDefinition sounds = AudioManager.Sounds;
        if (sounds != null)
        {
            AudioManager.Play(on ? sounds.MistbornOn : sounds.MistbornOff, transform.position);
        }
    }

    // Slipping into a sneak and rising out of it are heard (the user's picks, 2026-12-01); not while the mist wraps the player.
    private void OnSneakChanged(bool sneaking)
    {
        AudioSettingsDefinition sounds = AudioManager.Sounds;
        if (sounds != null && health != null && health.IsAlive && isActiveAndEnabled && (stealth == null || !stealth.IsCloaked))
        {
            AudioManager.Play(sneaking ? sounds.StealthEnter : sounds.StealthExit, transform.position);
        }
    }

    /// <summary>
    /// Shadowrun: a dodge while sneaking slips <c>Shadowrun Distance</c> ahead through the mist instead, onto ground the creatures could
    /// walk to without a wall, an edge or a drop between (the raid's NavMesh), as far as it goes but no shorter than Shadowrun Shortest.
    /// False, and nothing done, when it can't (no technique, not sneaking, cooling down, no way ahead): a plain dodge then.
    /// </summary>
    public bool TryShadowrun(Vector3 direction)
    {
        if (!Techniques.Has(PerkTechnique.Shadowrun) || stealth == null || !stealth.IsSneaking || combat == null || Time.time < shadowrunReadyAt)
        {
            return false;
        }

        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        direction.Normalize();
        TechniqueSettings rules = TechniqueSettings.Current;
        Vector3 from = transform.position;
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, 1.5f, NavMesh.AllAreas))
        {
            return false;
        }

        for (float distance = rules.ShadowrunDistance; distance >= rules.ShadowrunShortest - 0.01f; distance -= ShadowrunStep)
        {
            Vector3 aim = from + direction * distance;
            // An edge, a wall or a drop on the way stops the NavMesh ray short of the spot.
            if (!NavMesh.SamplePosition(aim, out NavMeshHit end, 1f, NavMesh.AllAreas)
                || NavMesh.Raycast(start.position, end.position, out _, NavMesh.AllAreas)
                || !combat.BlinkTo(end.position, out Vector3 landed))
            {
                continue;
            }

            shadowrunReadyAt = Time.time + rules.ShadowrunCooldown;
            if (movement != null)
            {
                movement.SnapFacing(direction);
            }

            MistShroud.Burst(from);
            MistShroud.Burst(landed);
            Techniques.Used(PerkTechnique.Shadowrun);
            Shadowran?.Invoke(from, landed);
            return true;
        }

        return false;
    }

    /// <summary>Raised when Shadowrun slips the player from one spot to another.</summary>
    public event System.Action<Vector3, Vector3> Shadowran;

    private const float ShadowrunStep = 1.5f;
}
