using TMPro;
using UnityEngine;

/// <summary>
/// The Sparring Ring's straw warrior (the Sparring Ring's oath): it takes the player's blows and never falls, and over its head keeps the
/// tally of the last blow and the damage a second since the first of the run, so a kit can be tried at home. Quiet for Tally Rest
/// Seconds, it is mended and the tally starts again. Where it belongs: on the Ring's dummy, beside its Damageable; and on every dummy a
/// quest step counts hits on, so it can't be lost (Eirik's Dummy in the prologue meadow, whose hits A Morning by the Fire counts since
/// 2026-12-10: knocked down for good, it held the prologue up). The tally is optional: without one it only never falls.
/// </summary>
[RequireComponent(typeof(Damageable))]
public sealed class SparringDummy : MonoBehaviour
{
    [Tooltip("The words over its head (a world-space text).")]
    [SerializeField] private TMP_Text tally;

    private Damageable body;
    private float firstAt = -1f;
    private float lastAt;
    private float total;

    /// <summary>Damage a second over a run of blows from <paramref name="first"/> to <paramref name="now"/>. Pure, for tests.</summary>
    public static float PerSecond(float total, float first, float now) => total / Mathf.Max(1f, now - first);

    private void Awake()
    {
        body = GetComponent<Damageable>();
        // It never falls: worn to one point at most, and mended when left alone.
        body.HoldFloor(this, 1f);
    }

    private void OnEnable() => body.Damaged += OnHit;

    private void OnDisable() => body.Damaged -= OnHit;

    private void OnHit(DamageInfo hit, DamageResult result)
    {
        float now = Time.time;
        if (firstAt < 0f)
        {
            firstAt = now;
            total = 0f;
        }

        lastAt = now;
        total += result.Damage;
        if (tally != null)
        {
            tally.text = $"{result.Damage:0}   ·   {PerSecond(total, firstAt, now):0} a second";
        }
    }

    private void Update()
    {
        if (firstAt < 0f || Time.time - lastAt < OathSettings.Current.TallyRestSeconds)
        {
            return;
        }

        firstAt = -1f;
        body.Heal(body.MaxHealth);
        if (tally != null)
        {
            tally.text = "";
        }
    }
}
